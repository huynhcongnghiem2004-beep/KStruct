using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairDrawingAnalysis
    {
        public Element HostElement { get; set; }
        public string Note { get; set; }
        public List<StairRunDrawingInfo> Runs { get; } = new List<StairRunDrawingInfo>();
        public List<string> Warnings { get; } = new List<string>();
    }

    public sealed class StairDrawingExecutionResult
    {
        public List<ViewDrafting> DraftingViews { get; } = new List<ViewDrafting>();
        public List<ViewSection> SectionViews { get; } = new List<ViewSection>();
        public List<ViewSheet> Sheets { get; } = new List<ViewSheet>();
        public ViewSchedule RebarSchedule { get; set; }
        public int CreatedRebarSets { get; set; }
        public int ViewsCreated { get; set; }
        public int ViewsUpdated { get; set; }
        public int DimensionsCreated { get; set; }
        public int SpotElevationsCreated { get; set; }
        public int TagsCreated { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Dịch vụ triển khai bản vẽ cầu thang BTCT (KL Stair Detailer) trong module KStruct.Stair:
    /// Nhận diện -> Mặt cắt thuận tay phải (đầu thấp bên trái) -> Dim / Spot / Tag -> Bảng thép -> Dàn trang Sheet.
    /// </summary>
    public static class StairDrawingService
    {
        private const double MmToFt = 1.0 / 304.8;
        private const double FtToMm = 304.8;

        public static StairDrawingAnalysis Analyze(Document doc, Element selectedElement, string runPrefix = "THANG-")
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (selectedElement == null) throw new ArgumentNullException(nameof(selectedElement));

            var analysis = new StairDrawingAnalysis();
            StairExtractionResult ext = RevitStairSolidExtractor.Extract(doc, selectedElement);
            analysis.HostElement = ext.HostElement;
            analysis.Note = ext.Note;

            if (ext.HostElement == null || ext.Flights.Count == 0)
            {
                analysis.Warnings.Add(ext.Note ?? "Không nhận diện được vế thang BTCT có mặt đáy nghiêng.");
                return analysis;
            }

            var hostData = RebarHostData.GetRebarHostData(ext.HostElement);
            bool validHost = hostData != null && hostData.IsValidHost();
            int existingRebars = new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Count(r => r.GetHostId() == ext.HostElement.Id);

            foreach (StairFlightGeometry flight in ext.Flights)
            {
                var runInfo = StairRunDrawingInfo.FromFlight(
                    flight,
                    runPrefix,
                    ext.HostElement.UniqueId,
                    validHost,
                    existingRebars);
                analysis.Runs.Add(runInfo);
                analysis.Warnings.AddRange(runInfo.Warnings);
            }

            return analysis;
        }

        public static ViewFamilyType FindSectionOrDetailViewType(Document doc, bool preferSection)
        {
            var types = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .ToList();

            ViewFamily primary = preferSection ? ViewFamily.Section : ViewFamily.Detail;
            ViewFamily fallback = preferSection ? ViewFamily.Detail : ViewFamily.Section;

            var primaryTypes = types.Where(t => t.ViewFamily == primary).ToList();
            var match = primaryTypes.FirstOrDefault(t => t.Name.IndexOf("Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? primaryTypes.FirstOrDefault(t => t.Name.IndexOf("BS-17", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? primaryTypes.FirstOrDefault();

            if (match != null) return match;

            var fallbackTypes = types.Where(t => t.ViewFamily == fallback).ToList();
            return fallbackTypes.FirstOrDefault(t => t.Name.IndexOf("Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? fallbackTypes.FirstOrDefault();
        }

        public static List<View> GetAvailableSectionTemplates(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate && (v.ViewType == ViewType.Section || v.ViewType == ViewType.Detail))
                .OrderBy(v => v.Name)
                .ToList();
        }

        public static List<FamilySymbol> GetAvailableTitleBlocks(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .WhereElementIsElementType()
                .Cast<FamilySymbol>()
                .OrderBy(s => s.FamilyName)
                .ThenBy(s => s.Name)
                .ToList();
        }

        public static StairDrawingExecutionResult Execute(
            Document doc,
            StairDrawingAnalysis analysis,
            IReadOnlyList<StairRunDrawingInfo> selectedRuns,
            StairDrawingOptions options,
            View viewTemplate,
            FamilySymbol titleBlock,
            View activeView)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (analysis == null || analysis.HostElement == null)
                throw new ArgumentException("Thiếu đối tượng cầu thang hợp lệ.", nameof(analysis));
            if (selectedRuns == null || selectedRuns.Count == 0)
                throw new ArgumentException("Cần chọn ít nhất một vế thang để triển khai.", nameof(selectedRuns));
            options = options ?? new StairDrawingOptions();

            var result = new StairDrawingExecutionResult();
            string cluster = string.IsNullOrWhiteSpace(options.ClusterCode) ? "CT-01" : options.ClusterCode.Trim();

            using (var txGroup = new TransactionGroup(doc, $"KStruct - Bản vẽ cầu thang {cluster}"))
            {
                txGroup.Start();
                try
                {
                    // 1. Tạo cốt thép 3D nếu người dùng chọn chế độ tạo thép trước khi triển khai
                    if (options.RebarMode == StairDrawingRebarMode.CreateApprovedRebar)
                    {
                        try
                        {
                            CreateApprovedRebarStep(doc, analysis.HostElement, selectedRuns, activeView, result);
                        }
                        catch (Exception ex)
                        {
                            result.Warnings.Add("Bước tạo thép 3D gặp lỗi: " + ex.Message);
                        }
                    }

                    // 2. Tạo bộ 3 bản vẽ 2D chuẩn PDF mẫu (KC-01 Mặt bằng, KC-02 Mặt cắt khai triển, KC-03 Sơ đồ thép & Bảng thống kê)
                    var observedBars = ReadObservedBars(doc, analysis.HostElement.Id);
                    var spec = StairDrawingSpecBuilder.Build(
                        cluster,
                        analysis.HostElement.Name,
                        selectedRuns.Select(r => r.Geometry).ToList(),
                        observedBars);

                    var draftingByCode = new Dictionary<string, (ViewDrafting view, string title)>(StringComparer.OrdinalIgnoreCase);
                    using (var txDraft = new Transaction(doc, $"Vẽ bản vẽ 2D cầu thang {cluster}"))
                    {
                        txDraft.Start();
                        if (options.CreatePlanDraftingView)
                        {
                            var vPlan = StairDraftingViewRenderer.RenderPlanView(doc, spec, options.PlanViewScale, out bool upd);
                            if (vPlan != null)
                            {
                                result.DraftingViews.Add(vPlan);
                                if (upd) result.ViewsUpdated++; else result.ViewsCreated++;
                                draftingByCode["KC-01"] = (vPlan, "MẶT BẰNG ĐỊNH VỊ CẦU THANG");
                            }
                        }
                        if (options.CreateDevelopedSectionDraftingView)
                        {
                            var vSec = StairDraftingViewRenderer.RenderDevelopedSectionView(doc, spec, options.ViewScale, out bool upd);
                            if (vSec != null)
                            {
                                result.DraftingViews.Add(vSec);
                                if (upd) result.ViewsUpdated++; else result.ViewsCreated++;
                                draftingByCode["KC-02"] = (vSec, "MẶT CẮT KHAI TRIỂN THEO ĐƯỜNG ĐI");
                            }
                        }
                        if (options.CreateRebarDiagramDraftingView)
                        {
                            var vReb = StairDraftingViewRenderer.RenderRebarDiagramView(doc, spec, options.ViewScale, out bool upd);
                            if (vReb != null)
                            {
                                result.DraftingViews.Add(vReb);
                                if (upd) result.ViewsUpdated++; else result.ViewsCreated++;
                                draftingByCode["KC-03"] = (vReb, "SƠ ĐỒ CỐT THÉP VÀ BẢNG THỐNG KÊ");
                            }
                        }
                        doc.Regenerate();
                        txDraft.Commit();
                    }

                    // 3. Tùy chọn: tạo thêm mặt cắt 3D thật (ViewSection) — cô lập lỗi để không làm hỏng bộ 3 bản vẽ chính
                    var runViews = new Dictionary<string, ViewSection>(StringComparer.OrdinalIgnoreCase);
                    if (options.CreateModel3DSections)
                    {
                        ViewFamilyType viewType = FindSectionOrDetailViewType(doc, options.UseSectionViewInsteadOfDetail);
                        if (viewType != null)
                        {
                            using (var txViews = new Transaction(doc, $"Tạo mặt cắt 3D cầu thang {cluster}"))
                            {
                                txViews.Start();
                                foreach (var run in selectedRuns)
                                {
                                    try
                                    {
                                        ViewSection sec = CreateOrUpdateRunSection(doc, cluster, run, options, viewType, viewTemplate, result);
                                        if (sec != null)
                                        {
                                            runViews[run.RunKey] = sec;
                                            result.SectionViews.Add(sec);
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        result.Warnings.Add($"{run.RunKey} (Section 3D): {ex.Message}");
                                    }
                                }
                                doc.Regenerate();
                                txViews.Commit();
                            }

                            using (var txAnno = new Transaction(doc, $"Ghi chú mặt cắt 3D cầu thang {cluster}"))
                            {
                                txAnno.Start();
                                foreach (var run in selectedRuns)
                                {
                                    if (!runViews.TryGetValue(run.RunKey, out ViewSection sec)) continue;
                                    try
                                    {
                                        var basis = StairSectionBasis.Compute(run.Geometry, options);
                                        if (options.CreateDimensions)
                                            result.DimensionsCreated += CreateRunDimensions(doc, sec, run.Geometry, basis);
                                        if (options.CreateSpotElevations)
                                            result.SpotElevationsCreated += CreateRunSpotElevations(doc, sec, analysis.HostElement, run.Geometry, result.Warnings);
                                        if (options.CreateRebarTags && options.RebarMode != StairDrawingRebarMode.SkipRebar)
                                            result.TagsCreated += CreateRunRebarTags(doc, sec, analysis.HostElement.Id, run.Geometry, basis, result.Warnings);
                                    }
                                    catch (Exception ex)
                                    {
                                        result.Warnings.Add($"{run.RunKey} (Ghi chú): {ex.Message}");
                                    }
                                }
                                txAnno.Commit();
                            }
                        }
                        else
                        {
                            result.Warnings.Add("Không tìm thấy ViewFamilyType dạng Section/Detail cho mặt cắt 3D.");
                        }
                    }

                    // 4. Tạo bảng thống kê cốt thép (ViewSchedule) nếu được chọn
                    if (options.CreateRebarSchedule && options.RebarMode != StairDrawingRebarMode.SkipRebar)
                    {
                        using (var txSched = new Transaction(doc, $"Tạo bảng thống kê thép {cluster}"))
                        {
                            txSched.Start();
                            result.RebarSchedule = CreateOrGetRebarSchedule(doc, cluster, result.Warnings);
                            txSched.Commit();
                        }
                    }

                    // 5. Dàn trang lên ViewSheet (3 tờ A3 riêng KC-01/KC-02/KC-03 hoặc gom tờ A1)
                    if (options.CreateSheet && (draftingByCode.Count > 0 || runViews.Count > 0))
                    {
                        using (var txSheet = new Transaction(doc, $"Dàn trang bản vẽ cầu thang {cluster}"))
                        {
                            txSheet.Start();
                            if (options.SplitIntoThreeA3Sheets && draftingByCode.Count > 0)
                                PlaceDraftingOnSeparateSheets(doc, cluster, draftingByCode, result.RebarSchedule, titleBlock, result);
                            else if (draftingByCode.Count > 0)
                                PlaceDraftingOnCombinedSheet(doc, options, draftingByCode, result.RebarSchedule, titleBlock, result);
                            else
                                PlaceOnSheets(doc, selectedRuns, runViews, result.RebarSchedule, options, titleBlock, result);
                            txSheet.Commit();
                        }
                    }

                    txGroup.Assimilate();
                }
                catch (Exception ex)
                {
                    if (txGroup.GetStatus() == TransactionStatus.Started)
                        txGroup.RollBack();
                    result.Warnings.Add("Lỗi khi triển khai bản vẽ cầu thang: " + ex.Message);
                    throw;
                }
            }

            return result;
        }

        private static void CreateApprovedRebarStep(
            Document doc,
            Element host,
            IReadOnlyList<StairRunDrawingInfo> selectedRuns,
            View activeView,
            StairDrawingExecutionResult result)
        {
            var hostData = RebarHostData.GetRebarHostData(host);
            if (hostData == null || !hostData.IsValidHost())
            {
                result.Warnings.Add("Bỏ qua bước tạo thép: đối tượng không phải RebarHost hợp lệ.");
                return;
            }

            var barTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .Select(t =>
                {
                    Parameter p = t.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                    double mm = p != null && p.HasValue ? p.AsDouble() * FtToMm : 0.0;
                    return (type: t, mm: mm);
                })
                .Where(x => x.mm > 0)
                .ToList();

            if (barTypes.Count == 0)
            {
                result.Warnings.Add("Bỏ qua bước tạo thép: dự án chưa có RebarBarType.");
                return;
            }

            RebarBarType Pick(double targetMm) => barTypes.OrderBy(x => Math.Abs(x.mm - targetMm)).First().type;
            RebarBarType mainType = Pick(12.0);
            RebarBarType topType = Pick(10.0);
            RebarBarType distType = Pick(8.0);

            var planner = new StairRebarPlanner();
            var opt = new StairRebarOptions();

            using (var txRebar = new Transaction(doc, "KStruct - Tạo cốt thép cầu thang trước khi xuất bản vẽ"))
            {
                txRebar.Start();
                foreach (var run in selectedRuns)
                {
                    var plan = planner.BuildPlan(run.Geometry, opt);
                    var summary = RevitStairRebarBuilder.BuildFlightRebar(doc, host, plan, mainType, topType, distType, distType, activeView);
                    result.CreatedRebarSets += summary.CreatedRebarSets;
                    result.Warnings.AddRange(summary.Warnings);
                }

                for (int i = 0; i < selectedRuns.Count - 1; i++)
                {
                    var transPlan = planner.BuildTransitionPlan(selectedRuns[i].Geometry, selectedRuns[i + 1].Geometry, opt);
                    if (transPlan == null) continue;
                    var summary = RevitStairRebarBuilder.BuildFlightRebar(doc, host, transPlan, mainType, topType, distType, distType, activeView);
                    result.CreatedRebarSets += summary.CreatedRebarSets;
                    result.Warnings.AddRange(summary.Warnings);
                }

                txRebar.Commit();
            }
        }

        private static ViewSection CreateOrUpdateRunSection(
            Document doc,
            string cluster,
            StairRunDrawingInfo run,
            StairDrawingOptions options,
            ViewFamilyType viewType,
            View viewTemplate,
            StairDrawingExecutionResult result)
        {
            var basis = StairSectionBasis.Compute(run.Geometry, options);
            if (!basis.IsRightHanded || !basis.HasValidBounds)
            {
                result.Warnings.Add($"{run.RunKey}: Hệ trục hoặc hộp cắt không hợp lệ.");
                return null;
            }

            BoundingBoxXYZ box = BuildBoundingBox(basis);
            string targetViewName = SanitizeViewName($"{cluster} - {run.RunKey}");

            // Kiểm tra idempotent: nếu đã có mặt cắt cùng mã cụm + mã vế thì cập nhật lại CropBox thay vì tạo trùng
            ViewSection existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSection))
                .Cast<ViewSection>()
                .FirstOrDefault(v => !v.IsTemplate && string.Equals(v.Name, targetViewName, StringComparison.OrdinalIgnoreCase));

            ViewSection section;
            if (existing != null)
            {
                section = existing;
                section.CropBox = box;
                section.CropBoxActive = true;
                result.ViewsUpdated++;
            }
            else
            {
                section = viewType.ViewFamily == ViewFamily.Detail
                    ? ViewSection.CreateDetail(doc, viewType.Id, box)
                    : ViewSection.CreateSection(doc, viewType.Id, box);
                if (section == null)
                {
                    result.Warnings.Add($"{run.RunKey}: Không tạo được ViewSection.");
                    return null;
                }
                section.Name = targetViewName;
                result.ViewsCreated++;
            }

            ApplySectionAppearance(section, options, viewTemplate, result.Warnings);
            doc.Regenerate();

            // Kiểm tra hướng nhìn theo đặc tả: RightDirection · U > 0 (đầu thấp bên trái)
            XYZ expectedU = new XYZ(basis.BasisX.X, basis.BasisX.Y, 0.0).Normalize();
            if (section.RightDirection.DotProduct(expectedU) < 0)
            {
                var flippedOpt = new StairDrawingOptions
                {
                    InvertViewDirection = !options.InvertViewDirection,
                    HorizontalMarginMm = options.HorizontalMarginMm,
                    VerticalBottomMarginMm = options.VerticalBottomMarginMm,
                    VerticalTopMarginMm = options.VerticalTopMarginMm,
                    CropDepthFactor = options.CropDepthFactor
                };
                var flippedBasis = StairSectionBasis.Compute(run.Geometry, flippedOpt);
                section.CropBox = BuildBoundingBox(flippedBasis);
                doc.Regenerate();
            }

            return section;
        }

        private static BoundingBoxXYZ BuildBoundingBox(StairSectionBasis basis)
        {
            Transform t = Transform.Identity;
            t.Origin = new XYZ(basis.OriginMm.X * MmToFt, basis.OriginMm.Y * MmToFt, basis.OriginMm.Z * MmToFt);
            t.BasisX = new XYZ(basis.BasisX.X, basis.BasisX.Y, basis.BasisX.Z).Normalize();
            t.BasisY = new XYZ(basis.BasisY.X, basis.BasisY.Y, basis.BasisY.Z).Normalize();
            t.BasisZ = new XYZ(basis.BasisZ.X, basis.BasisZ.Y, basis.BasisZ.Z).Normalize();

            return new BoundingBoxXYZ
            {
                Transform = t,
                Min = new XYZ(basis.LocalMinMm.X * MmToFt, basis.LocalMinMm.Y * MmToFt, basis.LocalMinMm.Z * MmToFt),
                Max = new XYZ(basis.LocalMaxMm.X * MmToFt, basis.LocalMaxMm.Y * MmToFt, basis.LocalMaxMm.Z * MmToFt)
            };
        }

        private static void ApplySectionAppearance(ViewSection section, StairDrawingOptions options, View viewTemplate, List<string> warnings)
        {
            if (viewTemplate != null)
            {
                try
                {
                    section.ViewTemplateId = viewTemplate.Id;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không gắn được View Template cho '{section.Name}': {ex.Message}");
                }
            }

            try
            {
                if (options.ViewScale > 0)
                    section.Scale = options.ViewScale;
            }
            catch { }

            try { section.DetailLevel = ViewDetailLevel.Fine; } catch { }
            try { section.DisplayStyle = DisplayStyle.HLR; } catch { }
        }

        private static int CreateRunDimensions(Document doc, ViewSection view, StairFlightGeometry g, StairSectionBasis basis)
        {
            int count = 0;
            XYZ origin = new XYZ(basis.OriginMm.X * MmToFt, basis.OriginMm.Y * MmToFt, basis.OriginMm.Z * MmToFt);
            XYZ rightDir = new XYZ(basis.BasisX.X, basis.BasisX.Y, 0.0).Normalize();
            XYZ upDir = XYZ.BasisZ;
            XYZ viewDir = new XYZ(basis.BasisZ.X, basis.BasisZ.Y, basis.BasisZ.Z).Normalize();

            Plane sketchPlaneDef = Plane.CreateByNormalAndOrigin(viewDir, origin);
            view.SketchPlane = SketchPlane.Create(doc, sketchPlaneDef);

            double dirSign = rightDir.DotProduct(new XYZ(g.RunDir.X, g.RunDir.Y, 0.0)) >= 0 ? 1.0 : -1.0;
            double L = g.HorizontalRunLengthMm * MmToFt;
            double startLand = g.StartLandingLengthMm > 100.0 ? g.StartLandingLengthMm * MmToFt : 0.0;
            double endLand = g.EndLandingLengthMm > 100.0 ? g.EndLandingLengthMm * MmToFt : 0.0;
            double zTopMax = Math.Max(g.RiseHeightMm, g.EndTopZMm - g.SoffitStartCenterMm.Z) * MmToFt;

            var uMarks = new List<double>();
            if (startLand > 0) uMarks.Add(-startLand * dirSign);
            uMarks.Add(0.0);
            uMarks.Add(L * dirSign);
            if (endLand > 0) uMarks.Add((L + endLand) * dirSign);
            uMarks.Sort();

            // Chuỗi ngang đặt bên dưới bản thang (đúng mẫu THANG-02 trong tài liệu)
            double zLineTop = zTopMax + 80.0 * MmToFt;
            double zLineBot = -120.0 * MmToFt;
            double zDimTier1 = -240.0 * MmToFt;
            double zDimTier2 = -380.0 * MmToFt;

            var refsChain = new ReferenceArray();
            var refsTotal = new ReferenceArray();
            for (int i = 0; i < uMarks.Count; i++)
            {
                double u = uMarks[i];
                XYZ p1 = origin + rightDir * u + upDir * zLineBot;
                XYZ p2 = origin + rightDir * u + upDir * zLineTop;
                DetailCurve dc = doc.Create.NewDetailCurve(view, Line.CreateBound(p1, p2));
                if (dc?.GeometryCurve?.Reference != null)
                {
                    refsChain.Append(dc.GeometryCurve.Reference);
                    if (i == 0 || i == uMarks.Count - 1)
                        refsTotal.Append(dc.GeometryCurve.Reference);
                }
            }

            if (refsChain.Size >= 2)
            {
                Line dimLine1 = Line.CreateBound(
                    origin + rightDir * uMarks.First() + upDir * zDimTier1,
                    origin + rightDir * uMarks.Last() + upDir * zDimTier1);
                if (doc.Create.NewDimension(view, dimLine1, refsChain) != null) count++;
            }

            if (refsTotal.Size >= 2 && uMarks.Count > 2)
            {
                Line dimLine2 = Line.CreateBound(
                    origin + rightDir * uMarks.First() + upDir * zDimTier2,
                    origin + rightDir * uMarks.Last() + upDir * zDimTier2);
                if (doc.Create.NewDimension(view, dimLine2, refsTotal) != null) count++;
            }

            // Dim chênh cao hai đầu vế (bên phải)
            double uRightMost = uMarks.Last() + 180.0 * MmToFt;
            DetailCurve dcZBot = doc.Create.NewDetailCurve(view, Line.CreateBound(
                origin + rightDir * (uMarks.Last() + 60.0 * MmToFt),
                origin + rightDir * (uMarks.Last() + 150.0 * MmToFt)));
            DetailCurve dcZTop = doc.Create.NewDetailCurve(view, Line.CreateBound(
                origin + rightDir * (uMarks.Last() + 60.0 * MmToFt) + upDir * zTopMax,
                origin + rightDir * (uMarks.Last() + 150.0 * MmToFt) + upDir * zTopMax));
            if (dcZBot?.GeometryCurve?.Reference != null && dcZTop?.GeometryCurve?.Reference != null && zTopMax > 50.0 * MmToFt)
            {
                var zRefs = new ReferenceArray();
                zRefs.Append(dcZBot.GeometryCurve.Reference);
                zRefs.Append(dcZTop.GeometryCurve.Reference);
                Line zDimLine = Line.CreateBound(
                    origin + rightDir * uRightMost,
                    origin + rightDir * uRightMost + upDir * zTopMax);
                if (doc.Create.NewDimension(view, zDimLine, zRefs) != null) count++;
            }

            // Dim chiều dày bản dốc hb vuông góc mặt nghiêng
            double uMid = 0.5 * L * dirSign;
            double zSoffitMid = 0.5 * g.RiseHeightMm * MmToFt;
            XYZ nSlab = new XYZ(g.SlabUpNormal.X, g.SlabUpNormal.Y, g.SlabUpNormal.Z).Normalize();
            XYZ pBot = origin + rightDir * uMid + upDir * zSoffitMid;
            XYZ pTop = pBot + nSlab * (g.WaistThicknessMm * MmToFt);
            XYZ slopeTan = new XYZ(g.RunDir.X * g.SlopeCos, g.RunDir.Y * g.SlopeCos, g.SlopeSin).Normalize();

            DetailCurve dcBot = doc.Create.NewDetailCurve(view, Line.CreateBound(pBot - slopeTan * 0.12, pBot + slopeTan * 0.12));
            DetailCurve dcTop = doc.Create.NewDetailCurve(view, Line.CreateBound(pTop - slopeTan * 0.12, pTop + slopeTan * 0.12));
            if (dcBot?.GeometryCurve?.Reference != null && dcTop?.GeometryCurve?.Reference != null)
            {
                var thickRefs = new ReferenceArray();
                thickRefs.Append(dcBot.GeometryCurve.Reference);
                thickRefs.Append(dcTop.GeometryCurve.Reference);
                Line thickLine = Line.CreateBound(pBot + slopeTan * 0.25, pTop + slopeTan * 0.25);
                if (doc.Create.NewDimension(view, thickLine, thickRefs) != null) count++;
            }

            return count;
        }

        private static int CreateRunSpotElevations(
            Document doc,
            ViewSection view,
            Element host,
            StairFlightGeometry g,
            List<string> warnings)
        {
            int count = 0;
            var opt = new Options
            {
                ComputeReferences = true,
                DetailLevel = ViewDetailLevel.Fine,
                IncludeNonVisibleObjects = false
            };

            GeometryElement geom = host.get_Geometry(opt);
            if (geom == null) return 0;

            var topFaces = new List<PlanarFace>();
            CollectTopHorizontalFaces(geom, topFaces);
            if (topFaces.Count == 0)
            {
                warnings.Add($"Vế {g.FlightIndex}: Không tìm thấy mặt ngang có Reference để đặt Spot Elevation.");
                return 0;
            }

            var targets = new List<(double uOffsetMm, double targetZMm)>();
            if (g.StartLandingLengthMm > 100.0)
                targets.Add((-0.5 * g.StartLandingLengthMm, g.StartTopZMm));
            if (g.EndLandingLengthMm > 100.0)
                targets.Add((g.HorizontalRunLengthMm + 0.5 * g.EndLandingLengthMm, g.EndTopZMm));
            if (targets.Count == 0)
                targets.Add((g.HorizontalRunLengthMm, g.EndTopZMm));

            foreach (var tgt in targets)
            {
                XYZ probe = new XYZ(
                    (g.SoffitStartCenterMm.X + g.RunDir.X * tgt.uOffsetMm) * MmToFt,
                    (g.SoffitStartCenterMm.Y + g.RunDir.Y * tgt.uOffsetMm) * MmToFt,
                    tgt.targetZMm * MmToFt);

                PlanarFace best = topFaces
                    .Where(f => f.Reference != null && Math.Abs(f.Origin.Z * FtToMm - tgt.targetZMm) < 120.0)
                    .OrderBy(f => f.Project(probe)?.Distance ?? double.MaxValue)
                    .FirstOrDefault();

                if (best == null) continue;

                IntersectionResult proj = best.Project(probe);
                XYZ origin = proj != null ? proj.XYZPoint : best.Origin;
                XYZ bend = origin + XYZ.BasisZ * (220.0 * MmToFt);
                XYZ end = bend + new XYZ(g.RunDir.X, g.RunDir.Y, 0.0).Normalize() * (320.0 * MmToFt);

                try
                {
                    SpotDimension spot = doc.Create.NewSpotElevation(view, best.Reference, origin, bend, end, origin, true);
                    if (spot != null) count++;
                }
                catch
                {
                    warnings.Add($"Vế {g.FlightIndex}: Không đặt được Spot Elevation tại cao độ {tgt.targetZMm:0} mm.");
                }
            }

            return count;
        }

        private static void CollectTopHorizontalFaces(GeometryElement geom, List<PlanarFace> output)
        {
            foreach (GeometryObject obj in geom)
            {
                if (obj is GeometryInstance gi)
                {
                    var inst = gi.GetInstanceGeometry();
                    if (inst != null) CollectTopHorizontalFaces(inst, output);
                }
                else if (obj is Solid s && s.Volume > 1e-6)
                {
                    foreach (Face f in s.Faces)
                    {
                        if (f is PlanarFace pf && pf.FaceNormal.Z > 0.95 && pf.Reference != null)
                            output.Add(pf);
                    }
                }
            }
        }

        private static int CreateRunRebarTags(
            Document doc,
            ViewSection view,
            ElementId hostId,
            StairFlightGeometry g,
            StairSectionBasis basis,
            List<string> warnings)
        {
            bool hasTagType = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .WhereElementIsElementType()
                .Any();
            if (!hasTagType)
            {
                warnings.Add("Dự án chưa có Family Rebar Tag (OST_RebarTags) nên chưa gắn nhãn thép.");
                return 0;
            }

            var rebars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(r => r.GetHostId() == hostId)
                .ToList();

            if (rebars.Count == 0) return 0;

            int tagged = 0;
            double legFt = 9.0 * view.Scale * MmToFt;
            XYZ rightDir = new XYZ(basis.BasisX.X, basis.BasisX.Y, 0.0).Normalize();

            int slot = 0;
            foreach (Rebar rebar in rebars)
            {
                BoundingBoxXYZ rbb = rebar.get_BoundingBox(view);
                if (rbb == null) continue;

                XYZ anchor = 0.5 * (rbb.Min + rbb.Max);
                double zSign = (slot % 2 == 0) ? 1.0 : -1.0;
                double offsetMm = 280.0 + (slot / 2) * 140.0;
                XYZ elbow = anchor + XYZ.BasisZ * (zSign * offsetMm * MmToFt);
                XYZ head = elbow + rightDir * legFt;

                try
                {
                    IndependentTag tag = IndependentTag.Create(
                        doc,
                        view.Id,
                        new Reference(rebar),
                        true,
                        TagMode.TM_ADDBY_CATEGORY,
                        TagOrientation.Horizontal,
                        head);

                    if (tag != null)
                    {
                        tag.LeaderEndCondition = LeaderEndCondition.Free;
                        tag.SetLeaderElbow(new Reference(rebar), elbow);
                        tag.SetLeaderEnd(new Reference(rebar), anchor);
                        tagged++;
                    }
                }
                catch
                {
                    // Thanh không hiển thị cắt qua mặt cắt hiện tại
                }
                slot++;
            }

            return tagged;
        }

        private static ViewSchedule CreateOrGetRebarSchedule(Document doc, string cluster, List<string> warnings)
        {
            string schedName = SanitizeViewName($"{cluster} - THỐNG KÊ THÉP CẦU THANG");
            ViewSchedule existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(s => !s.IsTemplate && string.Equals(s.Name, schedName, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;

            try
            {
                ViewSchedule sched = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Rebar));
                sched.Name = schedName;

                ScheduleDefinition def = sched.Definition;
                var availFields = def.GetSchedulableFields();
                var desiredParams = new[]
                {
                    BuiltInParameter.NUMBER_PARTITION_PARAM,
                    BuiltInParameter.REBAR_NUMBER,
                    BuiltInParameter.REBAR_BAR_DIAMETER,
                    BuiltInParameter.REBAR_ELEM_QUANTITY_OF_BARS,
                    BuiltInParameter.REBAR_ELEM_LENGTH
                };

                foreach (BuiltInParameter bip in desiredParams)
                {
                    ElementId paramId = new ElementId(bip);
                    SchedulableField sf = availFields.FirstOrDefault(f => f.ParameterId == paramId);
                    if (sf != null)
                    {
                        try { def.AddField(sf); } catch { }
                    }
                }

                SchedulableField totalLenField = availFields.FirstOrDefault(f =>
                {
                    string n = f.GetName(doc) ?? string.Empty;
                    return n.IndexOf("Total Bar Length", StringComparison.OrdinalIgnoreCase) >= 0;
                });
                if (totalLenField != null)
                {
                    try { def.AddField(totalLenField); } catch { }
                }

                return sched;
            }
            catch (Exception ex)
            {
                warnings.Add("Không tạo được bảng thống kê thép: " + ex.Message);
                return null;
            }
        }

        private static void PlaceOnSheets(
            Document doc,
            IReadOnlyList<StairRunDrawingInfo> selectedRuns,
            Dictionary<string, ViewSection> runViews,
            ViewSchedule schedule,
            StairDrawingOptions options,
            FamilySymbol titleBlock,
            StairDrawingExecutionResult result)
        {
            ElementId tbId = titleBlock != null ? titleBlock.Id : ElementId.InvalidElementId;
            double paperW = 841.0;
            double paperH = 594.0;

            var runKeys = selectedRuns.Select(r => r.RunKey).Where(k => runViews.ContainsKey(k)).ToList();
            var placements = StairSheetLayoutPlanner.PlanLayout(
                runKeys,
                includeSchedule: schedule != null,
                paperWidthMm: paperW,
                paperHeightMm: paperH);

            int maxSheetIdx = placements.Count > 0 ? placements.Max(p => p.SheetIndex) : 0;
            var sheetsByIndex = new Dictionary<int, ViewSheet>();

            for (int sIdx = 0; sIdx <= maxSheetIdx; sIdx++)
            {
                string sheetNum = BuildUniqueSheetNumber(doc, options.SheetNumber, sIdx);
                ViewSheet sheet = ViewSheet.Create(doc, tbId);
                sheet.SheetNumber = sheetNum;
                sheet.Name = sIdx == 0 ? options.SheetName : $"{options.SheetName} ({sIdx + 1})";

                // Đọc kích thước thực của khung tên nếu có để điều chỉnh tọa độ đặt giấy
                if (sIdx == 0 && tbId != ElementId.InvalidElementId)
                {
                    var tbInst = new FilteredElementCollector(doc, sheet.Id)
                        .OfCategory(BuiltInCategory.OST_TitleBlocks)
                        .WhereElementIsNotElementType()
                        .FirstOrDefault();
                    BoundingBoxXYZ tbb = tbInst?.get_BoundingBox(sheet);
                    if (tbb != null && (tbb.Max.X - tbb.Min.X) > 0.5 && (tbb.Max.Y - tbb.Min.Y) > 0.5)
                    {
                        paperW = (tbb.Max.X - tbb.Min.X) * FtToMm;
                        paperH = (tbb.Max.Y - tbb.Min.Y) * FtToMm;
                        placements = StairSheetLayoutPlanner.PlanLayout(
                            runKeys,
                            includeSchedule: schedule != null,
                            paperWidthMm: paperW,
                            paperHeightMm: paperH);
                    }
                }

                sheetsByIndex[sIdx] = sheet;
                result.Sheets.Add(sheet);
            }

            foreach (var slot in placements)
            {
                if (!sheetsByIndex.TryGetValue(slot.SheetIndex, out ViewSheet sheet)) continue;
                XYZ pt = new XYZ(slot.CenterXMm * MmToFt, slot.CenterYMm * MmToFt, 0.0);

                if (slot.IsSchedule && schedule != null)
                {
                    try
                    {
                        ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, pt);
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add("Không đặt được bảng thống kê thép lên tờ: " + ex.Message);
                    }
                    continue;
                }

                if (runViews.TryGetValue(slot.Key, out ViewSection sec))
                {
                    if (Viewport.CanAddViewToSheet(doc, sheet.Id, sec.Id))
                    {
                        Viewport.Create(doc, sheet.Id, sec.Id, pt);
                    }
                    else
                    {
                        result.Warnings.Add($"Mặt cắt '{sec.Name}' đã nằm trên tờ bản vẽ khác, bỏ qua đặt trùng.");
                    }
                }
            }
        }

        private static List<StairObservedBarInfo> ReadObservedBars(Document doc, ElementId hostId)
        {
            var list = new List<StairObservedBarInfo>();
            var rebars = new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(r => r.GetHostId() == hostId)
                .ToList();

            foreach (Rebar rb in rebars)
            {
                var rbt = doc.GetElement(rb.GetTypeId()) as RebarBarType;
                double dMm = 0;
                if (rbt != null)
                {
                    Parameter p = rbt.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                    if (p != null && p.HasValue) dMm = Math.Round(p.AsDouble() * FtToMm, 1);
                }
                double spMm = 0;
                try { spMm = Math.Round(rb.MaxSpacing * FtToMm, 0); } catch { }
                string cmt = rb.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? string.Empty;
                list.Add(new StairObservedBarInfo
                {
                    RoleHint = cmt,
                    DiameterMm = dMm,
                    SpacingMm = spMm,
                    Quantity = rb.Quantity
                });
            }
            return list;
        }

        private static void PlaceDraftingOnSeparateSheets(
            Document doc,
            string cluster,
            Dictionary<string, (ViewDrafting view, string title)> draftingByCode,
            ViewSchedule schedule,
            FamilySymbol titleBlock,
            StairDrawingExecutionResult result)
        {
            ElementId tbId = titleBlock != null ? titleBlock.Id : ElementId.InvalidElementId;
            foreach (var code in new[] { "KC-01", "KC-02", "KC-03" })
            {
                if (!draftingByCode.TryGetValue(code, out var entry)) continue;
                string sheetNum = BuildUniqueSheetNumber(doc, $"{cluster}-{code}", 0);
                ViewSheet sheet = ViewSheet.Create(doc, tbId);
                sheet.SheetNumber = sheetNum;
                sheet.Name = $"{cluster} - {entry.title}";

                XYZ center = ResolveSheetCenter(doc, sheet, tbId);
                if (Viewport.CanAddViewToSheet(doc, sheet.Id, entry.view.Id))
                {
                    Viewport.Create(doc, sheet.Id, entry.view.Id, center);
                }
                else
                {
                    result.Warnings.Add($"View '{entry.view.Name}' đã nằm trên tờ khác, giữ nguyên vị trí cũ.");
                }

                result.Sheets.Add(sheet);
            }
        }

        private static void PlaceDraftingOnCombinedSheet(
            Document doc,
            StairDrawingOptions options,
            Dictionary<string, (ViewDrafting view, string title)> draftingByCode,
            ViewSchedule schedule,
            FamilySymbol titleBlock,
            StairDrawingExecutionResult result)
        {
            ElementId tbId = titleBlock != null ? titleBlock.Id : ElementId.InvalidElementId;
            ViewSheet sheet = ViewSheet.Create(doc, tbId);
            sheet.SheetNumber = BuildUniqueSheetNumber(doc, options.SheetNumber, 0);
            sheet.Name = options.SheetName;

            double paperW = 841.0, paperH = 594.0;
            if (tbId != ElementId.InvalidElementId)
            {
                var tbInst = new FilteredElementCollector(doc, sheet.Id)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .WhereElementIsNotElementType()
                    .FirstOrDefault();
                BoundingBoxXYZ tbb = tbInst?.get_BoundingBox(sheet);
                if (tbb != null && (tbb.Max.X - tbb.Min.X) > 0.5 && (tbb.Max.Y - tbb.Min.Y) > 0.5)
                {
                    paperW = (tbb.Max.X - tbb.Min.X) * FtToMm;
                    paperH = (tbb.Max.Y - tbb.Min.Y) * FtToMm;
                }
            }

            var keys = draftingByCode.Keys.ToList();
            var placements = StairSheetLayoutPlanner.PlanLayout(keys, includeSchedule: schedule != null, paperWidthMm: paperW, paperHeightMm: paperH);
            foreach (var slot in placements.Where(p => p.SheetIndex == 0))
            {
                XYZ pt = new XYZ(slot.CenterXMm * MmToFt, slot.CenterYMm * MmToFt, 0);
                if (slot.IsSchedule && schedule != null)
                {
                    try { ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, pt); } catch { }
                    continue;
                }
                if (draftingByCode.TryGetValue(slot.Key, out var entry) && Viewport.CanAddViewToSheet(doc, sheet.Id, entry.view.Id))
                    Viewport.Create(doc, sheet.Id, entry.view.Id, pt);
            }
            result.Sheets.Add(sheet);
        }

        private static XYZ ResolveSheetCenter(Document doc, ViewSheet sheet, ElementId tbId)
        {
            if (tbId != ElementId.InvalidElementId)
            {
                var tbInst = new FilteredElementCollector(doc, sheet.Id)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .WhereElementIsNotElementType()
                    .FirstOrDefault();
                BoundingBoxXYZ tbb = tbInst?.get_BoundingBox(sheet);
                if (tbb != null && (tbb.Max.X - tbb.Min.X) > 0.5 && (tbb.Max.Y - tbb.Min.Y) > 0.5)
                {
                    return new XYZ(0.5 * (tbb.Min.X + tbb.Max.X), 0.5 * (tbb.Min.Y + tbb.Max.Y), 0.0);
                }
            }
            return new XYZ(210.0 * MmToFt, 148.5 * MmToFt, 0.0);
        }

        private static string BuildUniqueSheetNumber(Document doc, string baseNumber, int sheetOffset)
        {
            string seed = string.IsNullOrWhiteSpace(baseNumber) ? "KC-CT-01" : baseNumber.Trim();
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber),
                StringComparer.OrdinalIgnoreCase);

            string candidate = sheetOffset == 0 ? seed : $"{seed}-{sheetOffset + 1}";
            if (!existing.Contains(candidate)) return candidate;

            for (int i = 2; i < 200; i++)
            {
                string next = $"{seed}-{i:00}";
                if (!existing.Contains(next)) return next;
            }
            return seed + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static string SanitizeViewName(string name)
        {
            char[] invalid = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };
            string clean = name ?? "THANG";
            foreach (char c in invalid)
                clean = clean.Replace(c, '-');
            return clean.Trim();
        }
    }
}

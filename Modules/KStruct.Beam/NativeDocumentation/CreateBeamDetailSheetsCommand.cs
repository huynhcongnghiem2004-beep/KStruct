using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class CreateBeamDetailSheetsCommand : IExternalCommand
    {
        private sealed class BeamFilter : ISelectionFilter
        {
            public bool AllowElement(Element element)
            {
                FamilyInstance beam = element as FamilyInstance;
                return beam != null && beam.Category != null &&
                    beam.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
            }
            public bool AllowReference(Reference reference, XYZ position) { return false; }
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;
            try
            {
                List<FamilyInstance> beams = ui.Selection.GetElementIds().Select(doc.GetElement).OfType<FamilyInstance>()
                    .Where(IsFraming).Distinct().ToList();
                if (beams.Count == 0)
                {
                    IList<Reference> picked = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(),
                        "Chọn dầm thẳng cần tạo bản vẽ chi tiết");
                    beams = picked.Select(x => doc.GetElement(x)).OfType<FamilyInstance>().Where(IsFraming).Distinct().ToList();
                }
                if (beams.Count == 0) return Result.Cancelled;
                var documentedBeamIds = new HashSet<ElementId>();
                beams = beams.Where(beam =>
                {
                    if (documentedBeamIds.Contains(beam.Id)) return false;
                    documentedBeamIds.UnionWith(CollectContinuousBeamIds(doc, beam));
                    return true;
                }).ToList();
                var catalog = BuildCatalog(doc);
                catalog.SelectedBeamPreview = BuildSelectedBeamPreview(doc, beams[0], beams.Count);
                BeamDocumentationOptions options = BeamDocumentationOptionsWindow.Show(data.Application.MainWindowHandle, catalog);
                if (options == null) return Result.Cancelled;
                if (options.ExistingSheetId != null && beams.Count > 1)
                    throw new InvalidOperationException("KStruct hiện chỉ gắn chi tiết vào một bản vẽ hiện có cho mỗi lần chạy. Chọn một dầm rồi chạy lại.");
                if (options.PickSupportsForDim)
                {
                    try
                    {
                        IList<Reference> pickedSupports = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(),
                            "Pick gối tựa muốn dim (bấm Esc để bỏ qua)");
                        if (pickedSupports != null)
                        {
                            // Collected for future support-aware dimension chains without blocking creation.
                            _ = pickedSupports.Count;
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException) { /* Optional step */ }
                }
                FamilySymbol titleBlock = options.TitleBlock;
                var rebarTagSymbols = catalog.RebarTagSymbols;
                HashSet<string> names = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                    .Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                HashSet<string> numbers = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                    .Select(x => x.SheetNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var sheets = new List<ElementId>();
                var skipped = new List<string>();
                var dimWarnings = new List<string>();
                var tagWarnings = new List<string>();
                var scheduleWarnings = new List<string>();
                int createdTagsCount = 0;
                int createdCrossCount = 0;
                int created3DCount = 0;
                int createdScheduleCount = 0;
                FamilySymbol rebarTagSymbol = options.AddRebarTags
                    ? (options.RebarTagSymbol ?? rebarTagSymbols.FirstOrDefault())
                    : null;
                ViewFamilyType view3DType = options.Create3D
                    ? new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                        .Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional)
                    : null;
                if (options.AddRebarTags && rebarTagSymbol == null)
                    tagWarnings.Add("Dự án chưa nạp family Rebar Tag (OST_RebarTags).");
                if (options.Create3D && view3DType == null)
                    skipped.Add("View 3D: dự án chưa có 3D View Family Type.");
                using (Transaction tx = new Transaction(doc, "KStruct - Bản vẽ chi tiết dầm"))
                {
                    tx.Start();
                    if (!titleBlock.IsActive)
                    {
                        titleBlock.Activate();
                        doc.Regenerate();
                    }
                    if (rebarTagSymbol != null && !rebarTagSymbol.IsActive)
                    {
                        rebarTagSymbol.Activate();
                        doc.Regenerate();
                    }
                    foreach (FamilyInstance beam in beams)
                    {
                        using (SubTransaction sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                CreatedBeamViews created = CreateBeamViews(doc, beam, options, view3DType, names, dimWarnings);
                                List<View> views = created.AllViews;
                                doc.Regenerate();
                                if (options.AddDimensions)
                                {
                                    if (created.LongitudinalView != null)
                                    {
                                        try
                                        {
                                            DimensionBeamDetailCommand.CreateLengthDimension(
                                                doc, created.LongitudinalView, beam,
                                                options.DetailDimensionStyle, options.DetailBottomDimOffsetMm,
                                                options.DetailDimSpacingPaperMm, options.DetailTopDimOffsetMm);
                                        }
                                        catch (Exception dimEx)
                                        {
                                            dimWarnings.Add(created.LongitudinalView.Name + ": " + dimEx.Message);
                                        }
                                    }
                                    foreach (ViewSection crossView in created.CrossViews)
                                    {
                                        try
                                        {
                                            DimensionBeamSectionCommand.CreateDimensions(
                                                doc, crossView, beam,
                                                options.SectionDimensionStyle, options.SectionSideDimOffsetMm, options.SectionBottomDimOffsetMm);
                                        }
                                        catch (Exception dimEx)
                                        {
                                            dimWarnings.Add(crossView.Name + ": " + dimEx.Message);
                                        }
                                    }
                                }
                                if (options.AddRebarTags && rebarTagSymbol != null)
                                {
                                    if (created.LongitudinalView != null && options.DetailTagReinforcement)
                                    {
                                        FamilySymbol longMainLeft = PickSideTagSymbol(rebarTagSymbols, options.DetailMainBarTagLeft, options.DetailMainBarTagRight, rebarTagSymbol, -1);
                                        FamilySymbol longMainRight = PickSideTagSymbol(rebarTagSymbols, options.DetailMainBarTagRight, options.DetailMainBarTagLeft, rebarTagSymbol, 1);
                                        // Rule 7: Strictly honor the stirrup tag selected in the longitudinal dialog (e.g., A3_T_RT_DK&KC_MID).
                                        // Do not replace it with SectionStirrupTagRight or a _BOT sibling.
                                        FamilySymbol longStirrupLeft = options.DetailStirrupTagLeft ?? longMainLeft;
                                        FamilySymbol longStirrupRight = options.DetailStirrupTagLeft ?? longMainRight;
                                        // Respect exact dialog values; do not inflate DetailTagOffsetAboveMm=0 to 220mm.
                                        double longBelowMm = options.DetailTagOffsetBelowMm;
                                        double longAboveMm = options.DetailTagOffsetAboveMm;
                                        createdTagsCount += TryTagBeamLongitudinalRebar(
                                            doc, created.LongitudinalView, beam,
                                            longMainLeft, longMainRight, longStirrupLeft, longStirrupRight,
                                            longAboveMm, longBelowMm,
                                            options.TagRowAOffsetMm, options.TagRowBOffsetMm, options.TagRowCOffsetMm, options.TagRowDOffsetMm,
                                            tagWarnings);
                                    }
                                    if (options.SectionTagReinforcement)
                                    {
                                        FamilySymbol crossMainLeft = PickSideTagSymbol(rebarTagSymbols, options.SectionSingleBarTagLeft, options.SectionSingleBarTagRight, rebarTagSymbol, -1);
                                        FamilySymbol crossMainRight = PickSideTagSymbol(rebarTagSymbols, options.SectionSingleBarTagRight, options.SectionSingleBarTagLeft, rebarTagSymbol, 1);
                                        FamilySymbol crossStirrupLeft = PickSideTagSymbol(rebarTagSymbols, options.SectionStirrupTagLeft, options.SectionStirrupTagRight, crossMainLeft, -1);
                                        FamilySymbol crossStirrupRight = PickSideTagSymbol(rebarTagSymbols, options.SectionStirrupTagRight, options.SectionStirrupTagLeft, crossMainRight, 1);
                                        double crossOffsetMm = Math.Max(4.0, Math.Min(12.0, options.SectionTagOffsetMm / Math.Max(1, options.SectionScale)));
                                        double crossGapMm = Math.Max(5.0, options.SectionTagRowGapPaperMm + 3.0);
                                        foreach (ViewSection crossView in created.CrossViews)
                                        {
                                            createdTagsCount += TryTagBeamRebar(doc, crossView, beam, crossMainLeft, crossMainRight, crossStirrupLeft, crossStirrupRight, crossOffsetMm, crossGapMm, tagWarnings);
                                        }
                                    }
                                }
                                if (created.LongitudinalView != null && (options.DetailRebarBreakSymbols || options.DetailBreakLineFamily != null))
                                {
                                    TryPlaceBeamBreakLines(doc, created.LongitudinalView, beam, options.DetailBreakLineFamily, dimWarnings);
                                }
                                if (options.SectionDrawBreakLines)
                                {
                                    FamilySymbol sectionBreakSym = options.DetailBreakLineFamily ?? FindBreakLineSymbolForView(doc, options.SectionScale);
                                    double breakOffsetMm = options.BreakLineOffsetMm > 0 ? options.BreakLineOffsetMm : 120.0;
                                    foreach (ViewSection crossView in created.CrossViews)
                                        TryPlaceCrossSectionSlabBreakLines(doc, crossView, beam, sectionBreakSym, breakOffsetMm, dimWarnings);
                                }
                                if (options.SpotElevationStyle != null)
                                {
                                    if (created.LongitudinalView != null)
                                        TryPlaceBeamSpotElevation(doc, created.LongitudinalView, beam, options.SpotElevationStyle, dimWarnings);
                                    foreach (ViewSection crossView in created.CrossViews)
                                        TryPlaceBeamSpotElevation(doc, crossView, beam, options.SpotElevationStyle, dimWarnings);
                                }
                                if (created.LongitudinalView != null)
                                {
                                    // Rule 1: Auto-crop longitudinal view 10mm on paper from beam faces, and snap grid heads to crop boundary.
                                    AutoCropAndSnapGridsToCrop(doc, created.LongitudinalView, beam, 10.0);
                                }
                                createdCrossCount += created.CrossViews.Count;
                                created3DCount += created.View3D != null ? 1 : 0;
                                ViewSheet sheet = options.ExistingSheetId == null ? ViewSheet.Create(doc, titleBlock.Id) : doc.GetElement(options.ExistingSheetId) as ViewSheet;
                                if (sheet == null) throw new InvalidOperationException("Không tìm thấy bản vẽ được chọn.");
                                if (options.ExistingSheetId == null)
                                {
                                    string requestedNumber = SanitizeRevitName(options.SheetNumber, "KC-D01");
                                    if (beams.Count > 1) requestedNumber += "-" + (sheets.Count + 1).ToString("00");
                                    sheet.SheetNumber = UniqueSheetNumber(requestedNumber, numbers);
                                    sheet.Name = SanitizeRevitName(options.SheetName + " - " + BeamMark(beam), "Chi tiết dầm");
                                }
                                PlaceViewsOnSheet(doc, sheet, created, options);
                                if (options.AddRebarSchedule && TryCreateAndPlaceBeamRebarSchedule(doc, sheet, beam, names, scheduleWarnings))
                                    createdScheduleCount++;
                                if (sub.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận sheet và viewport.");
                                foreach (View view in views) names.Add(view.Name);
                                numbers.Add(sheet.SheetNumber);
                                sheets.Add(sheet.Id);
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                skipped.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (sheets.Count == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Bản vẽ chi tiết dầm", "Không tạo được sheet. Hỗ trợ hiện tại yêu cầu trục thẳng không đứng.\n" + string.Join("\n", skipped.Take(8)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận các sheet mới.");
                }
                ui.Selection.SetElementIds(sheets);
                string report = "Đã tạo " + sheets.Count + "/" + beams.Count + " sheet chi tiết dầm" +
                    (createdCrossCount > 0 ? " · " + createdCrossCount + " mặt cắt ngang" : "") +
                    (createdTagsCount > 0 ? " · " + createdTagsCount + " tag thép" : "") +
                    (createdScheduleCount > 0 ? " · " + createdScheduleCount + " bảng thống kê" : "") +
                    (created3DCount > 0 ? " · " + created3DCount + " view 3D" : "") + ".";
                if (dimWarnings.Count > 0) report += "\nCảnh báo Dim (" + dimWarnings.Count + "):\n" + string.Join("\n", dimWarnings.Take(6));
                if (tagWarnings.Count > 0) report += "\nCảnh báo Tag (" + tagWarnings.Count + "):\n" + string.Join("\n", tagWarnings.Take(6));
                if (scheduleWarnings.Count > 0) report += "\nCảnh báo Thống kê (" + scheduleWarnings.Count + "):\n" + string.Join("\n", scheduleWarnings.Take(6));
                if (skipped.Count > 0) report += "\nBỏ qua " + skipped.Count + " dầm:\n" + string.Join("\n", skipped.Take(8));
                TaskDialog.Show("KStruct - Bản vẽ chi tiết dầm", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Bản vẽ chi tiết dầm", ex.Message);
                return Result.Failed;
            }
        }

        private static SDK_HD.KStruct.RevitPreview.BeamPreviewModelSnapshot BuildSelectedBeamPreview(
            Document doc, FamilyInstance beam, int selectedCount)
        {
            if (doc == null || beam == null) return null;
            try
            {
                var location = beam.Location as LocationCurve;
                var axis = location?.Curve as Line;
                var beamBox = beam.get_BoundingBox(null);
                if (axis == null || beamBox == null) return null;

                XYZ startPt = axis.GetEndPoint(0);
                XYZ dir = axis.Direction.Normalize();
                double beamLen = Math.Max(0.01, axis.Length);
                double beamMinZ = beamBox.Min.Z;
                double beamMaxZ = beamBox.Max.Z;
                double beamH = Math.Max(0.01, beamMaxZ - beamMinZ);

                double widthMm = 200;
                var sym = beam.Symbol;
                if (sym != null)
                {
                    Parameter bp = sym.LookupParameter("b") ?? sym.LookupParameter("Width") ?? sym.get_Parameter(BuiltInParameter.FAMILY_WIDTH_PARAM);
                    if (bp != null && bp.HasValue && bp.AsDouble() > 0)
                        widthMm = UnitUtils.ConvertFromInternalUnits(bp.AsDouble(), UnitTypeId.Millimeters);
                }
                double heightMm = UnitUtils.ConvertFromInternalUnits(beamH, UnitTypeId.Millimeters);
                double lengthMm = UnitUtils.ConvertFromInternalUnits(beamLen, UnitTypeId.Millimeters);

                var supportNodes = new List<double> { 0.0, beamLen };
                double minSupportGap = UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters);
                var outline = new Outline(beamBox.Min, beamBox.Max);
                var filter = new BoundingBoxIntersectsFilter(outline);
                var cats = new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFoundation });
                foreach (Element sup in new FilteredElementCollector(doc).WherePasses(cats).WherePasses(filter).WhereElementIsNotElementType())
                {
                    BoundingBoxXYZ sb = sup.get_BoundingBox(null);
                    if (sb == null) continue;
                    double s = ((sb.Min + sb.Max) * 0.5 - startPt).DotProduct(dir);
                    if (s > minSupportGap && s < beamLen - minSupportGap && supportNodes.All(x => Math.Abs(x - s) > minSupportGap))
                        supportNodes.Add(s);
                }
                supportNodes.Sort();

                var chainBeamIds = CollectContinuousBeamIds(doc, beam);
                var rebars = new FilteredElementCollector(doc)
                    .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                    .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                    .Where(r => chainBeamIds.Contains(r.GetHostId()))
                    .ToList();

                var stirrupZones = new List<SDK_HD.KStruct.RevitPreview.BeamPreviewStirrupZone>();
                var barMeta = new List<Tuple<bool, string, double, double?, int, double, double>>();
                foreach (var r in rebars)
                {
                    BoundingBoxXYZ rb = r.get_BoundingBox(null);
                    if (rb == null) continue;
                    var cs = WorldCorners(rb);
                    double minS = cs.Min(c => (c - startPt).DotProduct(dir));
                    double maxS = cs.Max(c => (c - startPt).DotProduct(dir));
                    bool isStir = IsStirrupRebar(doc, r);
                    double dia = GetRebarDiameterMm(doc, r);
                    double? sp = isStir ? GetStirrupSpacingMm(r, minS, maxS) : (double?)null;
                    string layer = "S";
                    if (!isStir)
                    {
                        double z = (rb.Min.Z + rb.Max.Z) * 0.5;
                        try
                        {
                            var curves = r.GetCenterlineCurves(false, false, false, Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                            double bestLen = -1.0;
                            foreach (Curve c in curves)
                            {
                                if (c == null || c.Length < 1e-6) continue;
                                XYZ cd = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                                if (Math.Abs(cd.DotProduct(dir)) < 0.85) continue;
                                if (c.Length > bestLen) { bestLen = c.Length; z = c.Evaluate(0.5, true).Z; }
                            }
                        }
                        catch { }
                        double relZ = (z - beamMinZ) / beamH;
                        layer = relZ > 0.65 ? "T" : (relZ < 0.35 ? "B" : "M");
                    }
                    else
                    {
                        double sf = Math.Max(0.0, Math.Min(1.0, minS / beamLen));
                        double ef = Math.Max(0.0, Math.Min(1.0, maxS / beamLen));
                        string spTxt = sp.HasValue && sp.Value > 0 ? Math.Round(sp.Value).ToString("0") : "?";
                        stirrupZones.Add(new SDK_HD.KStruct.RevitPreview.BeamPreviewStirrupZone
                        {
                            StartFraction = sf,
                            EndFraction = ef,
                            Label = $"\u00D8{Math.Round(dia):0}a{spTxt}"
                        });
                    }
                    barMeta.Add(Tuple.Create(isStir, layer, dia, sp, r.Quantity, minS, maxS));
                }
                stirrupZones = stirrupZones.OrderBy(z => z.StartFraction).ToList();

                var cuts = ComputeBeamCrossSectionCuts(doc, beam, axis, dir);
                var previewCuts = new List<SDK_HD.KStruct.RevitPreview.BeamPreviewCutItem>();
                var primarySections = new List<SDK_HD.KStruct.RevitPreview.BeamPreviewCutItem>();
                foreach (var cut in cuts)
                {
                    var topGroups = barMeta.Where(b => !b.Item1 && b.Item2 == "T" && cut.StationFeet >= b.Item6 && cut.StationFeet <= b.Item7)
                        .GroupBy(b => Math.Round(b.Item3))
                        .OrderByDescending(g => g.Key)
                        .Select(g => g.Sum(x => x.Item5) + "\u00D8" + g.Key.ToString("0"))
                        .ToList();
                    var botGroups = barMeta.Where(b => !b.Item1 && b.Item2 == "B" && cut.StationFeet >= b.Item6 && cut.StationFeet <= b.Item7)
                        .GroupBy(b => Math.Round(b.Item3))
                        .OrderByDescending(g => g.Key)
                        .Select(g => g.Sum(x => x.Item5) + "\u00D8" + g.Key.ToString("0"))
                        .ToList();
                    var stir = barMeta.FirstOrDefault(b => b.Item1 && cut.StationFeet >= b.Item6 && cut.StationFeet <= b.Item7);
                    string stirLbl = stir != null
                        ? $"\u00D8{Math.Round(stir.Item3):0}" + (stir.Item4.HasValue ? $"a{Math.Round(stir.Item4.Value):0}" : "")
                        : "-";
                    int topCnt = barMeta.Where(b => !b.Item1 && b.Item2 == "T" && cut.StationFeet >= b.Item6 && cut.StationFeet <= b.Item7).Sum(b => b.Item5);
                    int botCnt = barMeta.Where(b => !b.Item1 && b.Item2 == "B" && cut.StationFeet >= b.Item6 && cut.StationFeet <= b.Item7).Sum(b => b.Item5);

                    var item = new SDK_HD.KStruct.RevitPreview.BeamPreviewCutItem
                    {
                        Label = cut.Label,
                        ShortMark = cut.Index.ToString(),
                        PositionLabel = cut.PositionLabel,
                        StationFraction = Math.Max(0.0, Math.Min(1.0, cut.StationFeet / beamLen)),
                        IsPrimary = cut.IsPrimary,
                        TopBarsLabel = topGroups.Count > 0 ? string.Join("+", topGroups) : "-",
                        BottomBarsLabel = botGroups.Count > 0 ? string.Join("+", botGroups) : "-",
                        StirrupLabel = stirLbl,
                        TopBarCount = topCnt,
                        BottomBarCount = botCnt
                    };
                    previewCuts.Add(item);
                    if (cut.IsPrimary) primarySections.Add(item);
                }

                var topMainBar = barMeta.Where(b => !b.Item1 && b.Item2 == "T").OrderByDescending(b => b.Item7 - b.Item6).FirstOrDefault();
                var botMainBar = barMeta.Where(b => !b.Item1 && b.Item2 == "B").OrderByDescending(b => b.Item7 - b.Item6).FirstOrDefault();

                return new SDK_HD.KStruct.RevitPreview.BeamPreviewModelSnapshot
                {
                    BeamMark = BeamMark(beam),
                    SelectedBeamCount = Math.Max(1, selectedCount),
                    WidthMm = widthMm,
                    HeightMm = heightMm,
                    LengthMm = lengthMm,
                    SpanCount = Math.Max(1, supportNodes.Count - 1),
                    SupportFractions = supportNodes.Select(s => Math.Max(0.0, Math.Min(1.0, s / beamLen))).ToList(),
                    StirrupZones = stirrupZones,
                    Cuts = previewCuts,
                    PrimarySections = primarySections,
                    TopMainLabel = topMainBar != null ? $"{topMainBar.Item5}\u00D8{Math.Round(topMainBar.Item3):0}" : null,
                    BottomMainLabel = botMainBar != null ? $"{botMainBar.Item5}\u00D8{Math.Round(botMainBar.Item3):0}" : null
                };
            }
            catch
            {
                return null;
            }
        }

        private sealed class CreatedBeamViews
        {
            public ViewSection LongitudinalView { get; set; }
            public List<ViewSection> CrossViews { get; set; } = new List<ViewSection>();
            public View3D View3D { get; set; }
            public List<View> AllViews { get; set; } = new List<View>();
        }

        private sealed class BeamCrossCutSpec
        {
            public int Index { get; set; }
            public string Label { get; set; }
            public string PositionLabel { get; set; }
            public double StationFeet { get; set; }
            public bool IsPrimary { get; set; }
        }

        private static ViewFamilyType ResolveDetailViewType(Document doc, ViewFamilyType requested, bool isLongitudinal, List<string> warnings)
        {
            if (requested != null)
                return requested;

            var detailTypes = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .Where(x => x.ViewFamily == ViewFamily.Detail)
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (detailTypes.Count == 0)
            {
                warnings?.Add("Dự án chưa có ViewFamilyType kiểu Detail; dùng tạm kiểu " + (requested?.Name ?? "mặc định") + ".");
                return requested;
            }

            string[] prefs = isLongitudinal
                ? new[] { "MCD-CT-Beam", "MCD-CT-Dầm", "MCD", "Beam", "Detail" }
                : new[] { "MCN-CT-Beam", "MCN-CT-Dầm", "MCN", "Beam", "Detail" };
            foreach (string kw in prefs)
            {
                var match = detailTypes.FirstOrDefault(t => t.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null) return match;
            }
            return detailTypes[0];
        }

        private static CreatedBeamViews CreateBeamViews(Document doc, FamilyInstance beam, BeamDocumentationOptions options, ViewFamilyType view3DType, HashSet<string> names, List<string> warnings)
        {
            LocationCurve location = beam.Location as LocationCurve;
            Line axis = location == null ? null : location.Curve as Line;
            BoundingBoxXYZ box = beam.get_BoundingBox(null);
            if (axis == null || box == null) throw new InvalidOperationException("Chỉ hỗ trợ dầm thẳng có bounding box.");
            XYZ direction = axis.Direction.Normalize();
            XYZ projected = new XYZ(direction.X, direction.Y, 0);
            if (projected.GetLength() < 1e-6) throw new InvalidOperationException("Không hỗ trợ trục dầm đứng.");
            projected = projected.Normalize();
            XYZ sectionUp = XYZ.BasisZ - direction * direction.DotProduct(XYZ.BasisZ);
            if (sectionUp.GetLength() < 1e-6) throw new InvalidOperationException("Không xác định được mặt cắt dầm.");
            sectionUp = sectionUp.Normalize();
            XYZ sectionRight = sectionUp.CrossProduct(direction).Normalize();
            double elevShift = UnitUtils.ConvertToInternalUnits(options.ElevationOffsetMm, UnitTypeId.Millimeters);
            XYZ startPt = axis.GetEndPoint(0);
            XYZ center = axis.Evaluate(0.5, true) + XYZ.BasisZ * elevShift;
            var chainBeamIds = CollectContinuousBeamIds(doc, beam);
            List<XYZ> corners = new List<XYZ>();
            foreach (ElementId cid in chainBeamIds)
            {
                if (doc.GetElement(cid) is FamilyInstance seg)
                {
                    var segVerts = BeamSolidVertices(seg);
                    if (segVerts.Count > 0) corners.AddRange(segVerts);
                    else
                    {
                        BoundingBoxXYZ sb = seg.get_BoundingBox(null);
                        if (sb != null) corners.AddRange(WorldCorners(sb));
                    }
                }
            }
            if (corners.Count == 0) corners = WorldCorners(box);
            // Expand center and axis along the full continuous beam span.
            double minProj = corners.Min(p => (p - startPt).DotProduct(direction));
            double maxProj = corners.Max(p => (p - startPt).DotProduct(direction));
            XYZ fullStart = startPt + direction * minProj;
            XYZ fullEnd = startPt + direction * maxProj;
            if (fullEnd.DistanceTo(fullStart) > doc.Application.ShortCurveTolerance)
            {
                axis = Line.CreateBound(fullStart, fullEnd);
                startPt = fullStart;
                center = axis.Evaluate(0.5, true) + XYZ.BasisZ * elevShift;
            }
            double margin = UnitUtils.ConvertToInternalUnits(300, UnitTypeId.Millimeters);
            var created = new CreatedBeamViews();
            string beamMark = BeamMark(beam);
            if (options.CreateLongitudinal)
            {
                string longBase = FormatViewName(options.DetailViewName, beamMark, 1, beam.Id.Value, "KStruct - DD " + beam.Id.Value + " - Doc");
                ViewFamilyType detailLongType = ResolveDetailViewType(doc, options.DetailSectionType ?? options.SectionType, true, warnings);
                double longScale = Math.Max(1, options.DetailScale > 0 ? options.DetailScale : 25);
                // 1 cm (10 mm) paper margin around the beam on longitudinal detail view.
                double longMargin = UnitUtils.ConvertToInternalUnits(10.0 * longScale, UnitTypeId.Millimeters);
                ViewSection longView = MakeSection(doc, detailLongType, center, projected, XYZ.BasisZ,
                    corners, names, longBase, longMargin);
                ApplyViewSettings(longView, options.DetailViewTemplate, options.DetailScale, warnings);
                created.LongitudinalView = longView;
                created.AllViews.Add(longView);
            }
            if (options.CreateCross)
            {
                // 3 cuts per span: Gối trái (0.12) - Bụng (0.50) - Gối phải (0.88).
                // Cuts with identical steel counts share the same MC-x label via ReferenceSection marks.
                List<BeamCrossCutSpec> cuts = ComputeBeamCrossSectionCuts(doc, beam, axis, direction);
                ViewFamilyType detailCrossType = ResolveDetailViewType(doc, options.SectionViewType ?? options.SectionType, false, warnings);
                double sliceHalfDepth = UnitUtils.ConvertToInternalUnits(150, UnitTypeId.Millimeters);
                var primaryByLabel = new Dictionary<string, ViewSection>(StringComparer.OrdinalIgnoreCase);
                double cutLinePad = UnitUtils.ConvertToInternalUnits(220, UnitTypeId.Millimeters);
                double beamMinZ = corners.Min(p => p.Z);
                double beamMaxZ = corners.Max(p => p.Z);

                foreach (BeamCrossCutSpec cut in cuts)
                {
                    XYZ cutOrigin = startPt + direction * cut.StationFeet + XYZ.BasisZ * elevShift;
                    if (cut.IsPrimary || !primaryByLabel.ContainsKey(cut.Label))
                    {
                        string fallbackName = "KStruct - DD " + beam.Id.Value + " - " + cut.Label;
                        string crossBase = FormatViewName(options.SectionViewName, beamMark, cut.Index, beam.Id.Value, fallbackName);
                        if (cuts.Count > 1 && string.Equals(options.SectionViewName?.Contains("{Index}"), false))
                            crossBase += " (" + cut.Label + ")";
                        double crossMargin = UnitUtils.ConvertToInternalUnits(150, UnitTypeId.Millimeters);
                        ViewSection crossView = MakeSection(doc, detailCrossType, cutOrigin, sectionRight, sectionUp,
                            corners, names, crossBase, crossMargin, sliceHalfDepth);
                        ApplyViewSettings(crossView, options.SectionViewTemplate, options.SectionScale, warnings);
                        primaryByLabel[cut.Label] = crossView;
                        created.CrossViews.Add(crossView);
                        created.AllViews.Add(crossView);

                        // Equalize section cut marker height on the longitudinal view by hiding the oversized primary
                        // viewer line and placing a ReferenceSection matching cutLinePad.
                        if (created.LongitudinalView != null)
                        {
                            try
                            {
                                doc.Regenerate();
                                var primaryViewer = new FilteredElementCollector(doc, created.LongitudinalView.Id)
                                    .OfCategory(BuiltInCategory.OST_Viewers)
                                    .WhereElementIsNotElementType()
                                    .FirstOrDefault(v => string.Equals(v.Name, crossView.Name, StringComparison.OrdinalIgnoreCase));
                                XYZ headPt = new XYZ(cutOrigin.X, cutOrigin.Y, beamMaxZ + cutLinePad);
                                XYZ tailPt = new XYZ(cutOrigin.X, cutOrigin.Y, beamMinZ - cutLinePad);
                                ViewSection.CreateReferenceSection(doc, created.LongitudinalView.Id, crossView.Id, headPt, tailPt);
                                if (primaryViewer != null)
                                    created.LongitudinalView.HideElements(new[] { primaryViewer.Id });
                            }
                            catch { }
                        }
                    }
                    else if (created.LongitudinalView != null)
                    {
                        // Mark duplicate steel-count station on the longitudinal view referencing the same detail view.
                        ViewSection targetView = primaryByLabel[cut.Label];
                        XYZ headPt = new XYZ(cutOrigin.X, cutOrigin.Y, beamMaxZ + cutLinePad);
                        XYZ tailPt = new XYZ(cutOrigin.X, cutOrigin.Y, beamMinZ - cutLinePad);
                        try
                        {
                            ViewSection.CreateReferenceSection(doc, created.LongitudinalView.Id, targetView.Id, headPt, tailPt);
                        }
                        catch (Exception refEx)
                        {
                            warnings?.Add(created.LongitudinalView.Name + " (" + cut.Label + " - " + cut.PositionLabel + "): không tạo được ký hiệu mặt cắt tham chiếu: " + refEx.Message);
                        }
                    }
                }
            }
            if (options.Create3D && view3DType != null)
            {
                View3D view3D = View3D.CreateIsometric(doc, view3DType.Id);
                view3D.Name = UniqueName(SanitizeRevitName("KStruct - DD " + beam.Id.Value + " - 3D", "KStruct-Beam-3D"), names);
                var pad = new XYZ(margin, margin, margin);
                var sectionBox = new BoundingBoxXYZ { Min = box.Min - pad, Max = box.Max + pad };
                view3D.SetSectionBox(sectionBox);
                view3D.IsSectionBoxActive = true;
                try { view3D.DetailLevel = ViewDetailLevel.Fine; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                created.View3D = view3D;
                created.AllViews.Add(view3D);
            }
            if (created.AllViews.Count == 0) throw new InvalidOperationException("Chọn ít nhất một mặt cắt dầm hoặc view 3D.");
            return created;
        }

        private static List<BeamCrossCutSpec> ComputeBeamCrossSectionCuts(Document doc, FamilyInstance beam, Line axis, XYZ direction)
        {
            double beamLength = Math.Max(0.01, axis.Length);
            XYZ startPt = axis.GetEndPoint(0);
            BoundingBoxXYZ beamBox = beam.get_BoundingBox(null);
            double beamMinZ = beamBox != null ? beamBox.Min.Z : 0.0;
            double beamMaxZ = beamBox != null ? beamBox.Max.Z : 1.0;
            double beamH = Math.Max(0.01, beamMaxZ - beamMinZ);

            var chainBeamIds = CollectContinuousBeamIds(doc, beam);
            var rebars = new FilteredElementCollector(doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .Where(r => chainBeamIds.Contains(r.GetHostId()))
                .ToList();

            // Capture each rebar's span along the beam axis, role (stirrup vs longitudinal layer), type, quantity, and rounded stirrup spacing.
            var rebarEntries = new List<Tuple<bool, string, long, int, double, double, int>>();
            foreach (var r in rebars)
            {
                BoundingBoxXYZ rb = r.get_BoundingBox(null);
                if (rb == null) continue;
                var corners = WorldCorners(rb);
                double minS = corners.Min(c => (c - startPt).DotProduct(direction));
                double maxS = corners.Max(c => (c - startPt).DotProduct(direction));
                bool isStirrup = IsStirrupRebar(doc, r);
                string layer = "S";
                int roundedSpacing = 0;
                if (isStirrup)
                {
                    double? spMm = GetStirrupSpacingMm(r, minS, maxS);
                    if (spMm.HasValue && spMm.Value > 0)
                        roundedSpacing = (int)Math.Round(spMm.Value / 10.0) * 10;
                }
                else
                {
                    double z = (rb.Min.Z + rb.Max.Z) * 0.5;
                    try
                    {
                        var curves = r.GetCenterlineCurves(false, false, false, Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                        double bestLen = -1.0;
                        foreach (Curve c in curves)
                        {
                            if (c == null || c.Length < 1e-6) continue;
                            XYZ cd = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                            if (Math.Abs(cd.DotProduct(direction)) < 0.85) continue;
                            if (c.Length > bestLen) { bestLen = c.Length; z = c.Evaluate(0.5, true).Z; }
                        }
                    }
                    catch { }
                    double relZ = (z - beamMinZ) / beamH;
                    layer = relZ > 0.65 ? "T" : (relZ < 0.35 ? "B" : "M");
                }
                rebarEntries.Add(Tuple.Create(isStirrup, layer, r.GetTypeId().Value, r.Quantity, minS, maxS, roundedSpacing));
            }

            // Detect intermediate column/foundation support stations AND keep their full [minS, maxS] intervals
            // so section cut markers are NEVER placed inside a column-beam intersection.
            var supportNodes = new List<double> { 0.0, beamLength };
            var columnIntervals = new List<Tuple<double, double>>();
            if (beamBox != null)
            {
                double minSupportGap = UnitUtils.ConvertToInternalUnits(400, UnitTypeId.Millimeters);
                var outline = new Outline(beamBox.Min, beamBox.Max);
                var filter = new BoundingBoxIntersectsFilter(outline);
                var cats = new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFoundation });
                var supports = new FilteredElementCollector(doc).WherePasses(cats).WherePasses(filter).WhereElementIsNotElementType();
                foreach (Element sup in supports)
                {
                    BoundingBoxXYZ sb = sup.get_BoundingBox(null);
                    if (sb == null) continue;
                    var sc = WorldCorners(sb);
                    double sMin = sc.Min(p => (p - startPt).DotProduct(direction));
                    double sMax = sc.Max(p => (p - startPt).DotProduct(direction));
                    if (sMax > sMin + 1e-4)
                        columnIntervals.Add(Tuple.Create(sMin, sMax));
                    XYZ center = (sb.Min + sb.Max) * 0.5;
                    double s = (center - startPt).DotProduct(direction);
                    if (s > minSupportGap && s < beamLength - minSupportGap &&
                        supportNodes.All(existing => Math.Abs(existing - s) > minSupportGap))
                    {
                        supportNodes.Add(s);
                    }
                }
                supportNodes.Sort();
            }

            if (rebarEntries.Count == 0)
            {
                return new List<BeamCrossCutSpec>
                {
                    new BeamCrossCutSpec { Index = 1, Label = "MC-1", PositionLabel = "Bụng", StationFeet = beamLength * 0.5, IsPrimary = true }
                };
            }

            var result = new List<BeamCrossCutSpec>();
            var labelsByKey = new Dictionary<string, Tuple<int, string>>(StringComparer.Ordinal);
            double[] fractions = { 0.12, 0.50, 0.88 };
            string[] posLabels = { "Gối trái", "Bụng", "Gối phải" };
            double colPadFt = UnitUtils.ConvertToInternalUnits(25.0, UnitTypeId.Millimeters);
            for (int i = 0; i < supportNodes.Count - 1; i++)
            {
                double s0 = supportNodes[i];
                double s1 = supportNodes[i + 1];
                // Narrow span to clear face-to-face span outside intersecting columns/foundations.
                double clearStart = s0;
                double clearEnd = s1;
                foreach (var ci in columnIntervals)
                {
                    if (ci.Item1 <= s0 + colPadFt && ci.Item2 > clearStart && ci.Item2 < s1)
                        clearStart = ci.Item2 + colPadFt;
                    if (ci.Item2 >= s1 - colPadFt && ci.Item1 < clearEnd && ci.Item1 > s0)
                        clearEnd = ci.Item1 - colPadFt;
                }
                if (clearEnd <= clearStart + colPadFt)
                {
                    clearStart = s0;
                    clearEnd = s1;
                }
                var spanKeys = new string[fractions.Length];
                var spanStations = new double[fractions.Length];
                double stirrupZoneTolFt = UnitUtils.ConvertToInternalUnits(150.0, UnitTypeId.Millimeters);
                for (int f = 0; f < fractions.Length; f++)
                {
                    double station = clearStart + (clearEnd - clearStart) * fractions[f];
                    spanStations[f] = station;
                    var longCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                    var stirrupSpecs = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var e in rebarEntries)
                    {
                        if (e.Item1)
                        {
                            // Include tolerance so a cut station falling between two adjacent stirrup bars
                            // of the same zone does not falsely trigger extra cuts on a uniform span.
                            if (station >= e.Item5 - stirrupZoneTolFt && station <= e.Item6 + stirrupZoneTolFt)
                                stirrupSpecs.Add(e.Item3 + "@" + e.Item7);
                        }
                        else
                        {
                            if (station < e.Item5 || station > e.Item6) continue;
                            string k = e.Item2 + ":" + e.Item3;
                            longCounts[k] = (longCounts.ContainsKey(k) ? longCounts[k] : 0) + e.Item4;
                        }
                    }
                    spanKeys[f] = string.Join("|", longCounts.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value))
                                  + ";S:" + string.Join(",", stirrupSpecs.OrderBy(x => x, StringComparer.Ordinal));
                }

                // Rule 8: If a span has identical steel at left/mid/right, emit only ONE cut at mid-span (0.50).
                bool uniformSpan = spanKeys.Distinct(StringComparer.Ordinal).Count() == 1;
                int[] emitIndices = uniformSpan ? new[] { 1 } : new[] { 0, 1, 2 };
                foreach (int f in emitIndices)
                {
                    double st = spanStations[f];
                    // Never emit a section cut inside a column/beam intersection zone.
                    bool insideCol = columnIntervals.Any(ci => st >= ci.Item1 - colPadFt && st <= ci.Item2 + colPadFt);
                    if (insideCol && !uniformSpan) continue;
                    string qtyKey = spanKeys[f];
                    bool isPrimary = !labelsByKey.ContainsKey(qtyKey);
                    Tuple<int, string> meta;
                    if (isPrimary)
                    {
                        int idx = labelsByKey.Count + 1;
                        meta = Tuple.Create(idx, "MC-" + idx);
                        labelsByKey[qtyKey] = meta;
                    }
                    else
                    {
                        meta = labelsByKey[qtyKey];
                    }
                    string posLabel = uniformSpan ? "Giữa nhịp" : posLabels[f];
                    result.Add(new BeamCrossCutSpec
                    {
                        Index = meta.Item1,
                        Label = meta.Item2,
                        PositionLabel = "Nhịp " + (i + 1) + " " + posLabel,
                        StationFeet = spanStations[f],
                        IsPrimary = isPrimary
                    });
                }
            }

            if (result.Count == 0)
            {
                result.Add(new BeamCrossCutSpec { Index = 1, Label = "MC-1", PositionLabel = "Bụng", StationFeet = beamLength * 0.5, IsPrimary = true });
            }
            return result;
        }

        private static bool TryCreateAndPlaceBeamRebarSchedule(Document doc, ViewSheet sheet, FamilyInstance beam, HashSet<string> names, List<string> warnings)
        {
            try
            {
                string mark = BeamMark(beam);
                ViewSchedule schedule = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Rebar));
                schedule.Name = UniqueName(SanitizeRevitName("KStruct - TK Thep Dam - " + mark, "KStruct-TK-ThepDam"), names);
                ScheduleDefinition def = schedule.Definition;
                var available = def.GetSchedulableFields().ToList();
                SchedulableField FindField(BuiltInParameter bip)
                {
                    long targetId = (long)bip;
                    return available.FirstOrDefault(f => f.ParameterId != null && f.ParameterId.Value == targetId);
                }

                ScheduleField hostMarkField = null;
                var hostMarkSf = FindField(BuiltInParameter.REBAR_ELEM_HOST_MARK);
                if (hostMarkSf != null) hostMarkField = def.AddField(hostMarkSf);

                var wantedParams = new[]
                {
                    BuiltInParameter.ALL_MODEL_MARK,
                    BuiltInParameter.ELEM_TYPE_PARAM,
                    BuiltInParameter.REBAR_ELEM_QUANTITY_OF_BARS,
                    BuiltInParameter.REBAR_ELEM_LENGTH,
                    BuiltInParameter.REBAR_ELEM_TOTAL_LENGTH
                };
                foreach (var bip in wantedParams)
                {
                    var sf = FindField(bip);
                    if (sf != null) def.AddField(sf);
                }

                Parameter beamMarkParam = beam.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                string explicitBeamMark = beamMarkParam != null && beamMarkParam.HasValue ? beamMarkParam.AsString()?.Trim() : null;
                if (hostMarkField != null && !string.IsNullOrWhiteSpace(explicitBeamMark))
                {
                    def.AddFilter(new ScheduleFilter(hostMarkField.FieldId, ScheduleFilterType.Equal, explicitBeamMark));
                }
                def.IsItemized = false;

                BoundingBoxUV outline = sheet.Outline;
                XYZ point = outline != null
                    ? new XYZ(outline.Min.U + (outline.Max.U - outline.Min.U) * 0.52,
                              outline.Min.V + (outline.Max.V - outline.Min.V) * 0.28, 0)
                    : XYZ.Zero;
                ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, point);
                names.Add(schedule.Name);
                return true;
            }
            catch (Exception ex)
            {
                warnings.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                return false;
            }
        }

        // Policy-driven longitudinal rebar tag layout complying with the beam longitudinal tag standard:
        // - Reads all hosted rebars directly from Revit API (no truncation cap).
        // - Preserves EVERY stirrup distribution zone separately (e.g. Ø8a100, Ø8a200, Ø8a100).
        // - Separates TopMain, TopExtraSupport, BottomMain, BottomExtraMidSpan, and StructuralSkin.
        // - Avoids overlapping beam outline, dimensions, grids, section marks, and other tags by shifting vertically.
        // - Validates post-placement coverage, duplicates, overlaps, and missing Revit parameters.
        // Reuse the column documentation T (Trái / Left) & P (Phải / Right) naming rule.
        private static FamilySymbol PickSideTagSymbol(
            IList<FamilySymbol> catalogSymbols,
            FamilySymbol preferred,
            FamilySymbol opposite,
            FamilySymbol fallback,
            int desiredSide)
        {
            int want = desiredSide < 0 ? -1 : 1;
            if (preferred != null &&
                global::KStruct.Core.RebarTagPlacement.ResolveSide(preferred.FamilyName, preferred.Name, want) == want)
                return preferred;
            if (opposite != null &&
                global::KStruct.Core.RebarTagPlacement.ResolveSide(opposite.FamilyName, opposite.Name, -want) == want)
                return opposite;
            // Try matching the EXACT mirrored sibling type name first (e.g. A3_P_RT_SL&DK_BOT <-> A3_T_RT_SL&DK_BOT)
            // so we NEVER accidentally switch from SL&DK to BS Rebar Group!
            FamilySymbol basis = preferred ?? opposite ?? fallback;
            if (basis != null && catalogSymbols != null)
            {
                string mirroredName = MirrorSideToken(basis.Name, want);
                if (!string.IsNullOrEmpty(mirroredName))
                {
                    FamilySymbol exactMirror = catalogSymbols.FirstOrDefault(s =>
                        s != null &&
                        string.Equals(s.FamilyName, basis.FamilyName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(s.Name, mirroredName, StringComparison.OrdinalIgnoreCase));
                    if (exactMirror != null) return exactMirror;
                }
                FamilySymbol sameFamilyMatch = catalogSymbols.FirstOrDefault(s =>
                    s != null &&
                    string.Equals(s.FamilyName, basis.FamilyName, StringComparison.OrdinalIgnoreCase) &&
                    global::KStruct.Core.RebarTagPlacement.ResolveSide(s.FamilyName, s.Name, -want) == want);
                if (sameFamilyMatch != null) return sameFamilyMatch;
            }
            return preferred ?? fallback ?? opposite;
        }

        private static string MirrorSideToken(string typeName, int desiredSide)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;
            string from = desiredSide < 0 ? "P" : "T";
            string to = desiredSide < 0 ? "T" : "P";
            return System.Text.RegularExpressions.Regex.Replace(
                typeName,
                @"(?<![\p{L}\p{N}])" + from + @"(?![\p{L}\p{N}])",
                to,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static int TryTagBeamLongitudinalRebar(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol mainLeftTag, FamilySymbol mainRightTag, FamilySymbol stirrupLeftTag, FamilySymbol stirrupRightTag,
            double aboveModelMm, double belowModelMm,
            double rowAModelMm, double rowBModelMm, double rowCModelMm, double rowDModelMm,
            List<string> warnings)
        {
            int count = 0;
            try
            {
                var chainBeamIds = CollectContinuousBeamIds(doc, beam);
                var rebars = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                    .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                    .Where(r => chainBeamIds.Contains(r.GetHostId()))
                    .ToList();
                if (rebars.Count == 0) return 0;

                XYZ right = view.RightDirection.Normalize();
                XYZ up = view.UpDirection.Normalize();
                XYZ viewNormal = view.ViewDirection.Normalize();
                double viewPlaneD = view.Origin.DotProduct(viewNormal);

                BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                if (bb == null) return 0;
                var beamPts = WorldCorners(bb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                double beamMinU = beamPts.Min(p => p.DotProduct(right));
                double beamMaxU = beamPts.Max(p => p.DotProduct(right));
                double beamMinV = beamPts.Min(p => p.DotProduct(up));
                double beamMaxV = beamPts.Max(p => p.DotProduct(up));

                var candidates = new List<global::KStruct.Core.BeamRebarCandidate2D>();
                var rebarById = new Dictionary<long, Autodesk.Revit.DB.Structure.Rebar>();
                var supportIntervals = CollectSupportIntervalsU(doc, view, beam, right);
                var longIntervals = new List<global::KStruct.Core.BeamRebarInterval1D>();
                foreach (var r in rebars)
                {
                    if (IsStirrupRebar(doc, r)) continue;
                    BoundingBoxXYZ rBox = r.get_BoundingBox(view) ?? r.get_BoundingBox(null);
                    if (rBox == null) continue;
                    var pts = WorldCorners(rBox).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    longIntervals.Add(new global::KStruct.Core.BeamRebarInterval1D
                    {
                        ElementId = r.Id.Value,
                        MinU = pts.Min(p => p.DotProduct(right)),
                        MaxU = pts.Max(p => p.DotProduct(right))
                    });
                }
                double supportTolFt = UnitUtils.ConvertToInternalUnits(100.0, UnitTypeId.Millimeters);
                double spliceTolFt = UnitUtils.ConvertToInternalUnits(200.0, UnitTypeId.Millimeters);

                foreach (var r in rebars)
                {
                    BoundingBoxXYZ rb = r.get_BoundingBox(view) ?? r.get_BoundingBox(null);
                    if (rb == null) continue;
                    var rPts = WorldCorners(rb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    double minU = rPts.Min(p => p.DotProduct(right));
                    double maxU = rPts.Max(p => p.DotProduct(right));
                    double minV = rPts.Min(p => p.DotProduct(up));
                    double maxV = rPts.Max(p => p.DotProduct(up));

                    bool isStirrup = IsStirrupRebar(doc, r);
                    double diameterMm = GetRebarDiameterMm(doc, r);
                    double? spacingMm = isStirrup ? GetStirrupSpacingMm(r, minU, maxU) : (double?)null;
                    int quantity = r.Quantity;

                    double anchorU = (minU + maxU) * 0.5;
                    double anchorV = isStirrup ? maxV : (minV + maxV) * 0.5;
                    double classMinV = minV;
                    double classMaxV = maxV;
                    int freeEndSide = 0;
                    double freeEndU = anchorU;
                    string freeEndReason = null;

                    if (!isStirrup)
                    {
                        if (TryGetMainHorizontalBarElevation(r, view, right, up, out double horizV))
                        {
                            anchorV = horizV;
                            classMinV = horizV;
                            classMaxV = horizV;
                        }
                        TryGetRebarEndsU(r, view, right, out double startU, out double endU, minU, maxU);
                        bool hasHook0 = r.GetHookTypeId(0) != ElementId.InvalidElementId;
                        bool hasHook1 = r.GetHookTypeId(1) != ElementId.InvalidElementId;
                        var fe = global::KStruct.Core.BeamRebarFreeEndDetector.Detect(new global::KStruct.Core.BeamRebarFreeEndInput
                        {
                            RebarId = r.Id.Value,
                            BeamMinU = beamMinU,
                            BeamMaxU = beamMaxU,
                            BarStartU = startU,
                            BarEndU = endU,
                            HasHookAtStart = hasHook0,
                            HasHookAtEnd = hasHook1,
                            SupportTolerance = supportTolFt,
                            SpliceOverlapTolerance = spliceTolFt,
                            SupportIntervals = supportIntervals,
                            OtherBarIntervals = longIntervals
                        });
                        freeEndReason = fe.Reason;
                        if (fe.HasUniqueFreeEnd)
                        {
                            freeEndSide = fe.Side;
                            freeEndU = fe.FreeEndU;
                        }
                        else if (warnings.Count < 16)
                        {
                            warnings.Add(view.Name + " [FreeEnd Rebar " + r.Id.Value + "]: " + fe.Reason);
                        }
                    }

                    rebarById[r.Id.Value] = r;
                    candidates.Add(new global::KStruct.Core.BeamRebarCandidate2D
                    {
                        RebarId = r.Id.Value,
                        IsStirrupShape = isStirrup,
                        DiameterMm = diameterMm,
                        SpacingMm = spacingMm,
                        Quantity = quantity,
                        MinU = minU,
                        MaxU = maxU,
                        MinV = classMinV,
                        MaxV = classMaxV,
                        AnchorU = anchorU,
                        AnchorV = anchorV,
                        FreeEndSide = freeEndSide,
                        FreeEndU = freeEndU,
                        FreeEndReason = freeEndReason,
                        Mark = r.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
                        Comments = r.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString()
                    });
                }

                if (candidates.Count == 0) return 0;

                // Respect dialog offsets in paper-space without inflating 0 to 6mm.
                double scaleVal = Math.Max(1, view.Scale);
                double abovePaperMm = rowBModelMm > 0
                    ? rowBModelMm / scaleVal
                    : (aboveModelMm > 0 ? aboveModelMm / scaleVal : 2.5);
                double belowPaperMm = rowCModelMm > 0
                    ? rowCModelMm / scaleVal
                    : (belowModelMm > 0 ? belowModelMm / scaleVal : 4.0);
                double aboveFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, Math.Max(1.0, Math.Min(16.0, abovePaperMm)));
                double belowFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, Math.Max(1.0, Math.Min(16.0, belowPaperMm)));
                double rowGapFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 5.5);
                double tagWidthFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 16.0);
                double tagHeightFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 4.0);
                double horizGapFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 2.0);
                double freeEndOutsetFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 8.0);
                double bottomDimClearanceFt = rowDModelMm > 0
                    ? UnitUtils.ConvertToInternalUnits(rowDModelMm, UnitTypeId.Millimeters)
                    : belowFt;
                double stirrupMergeTolFt = UnitUtils.ConvertToInternalUnits(25.0, UnitTypeId.Millimeters);

                var obstacles = CollectLongitudinalTagObstacles(doc, view, right, up);
                var policyOptions = new global::KStruct.Core.BeamLongitudinalTagOptions
                {
                    BeamMinU = beamMinU,
                    BeamMaxU = beamMaxU,
                    BeamMinV = beamMinV,
                    BeamMaxV = beamMaxV,
                    AboveOffset = aboveFt,
                    BelowOffset = belowFt,
                    BottomDimensionClearance = bottomDimClearanceFt,
                    TopDimensionClearance = 0.0,
                    RowGap = rowGapFt,
                    TagWidth = tagWidthFt,
                    TagHeight = tagHeightFt,
                    HorizontalGap = horizGapFt,
                    FreeEndOutset = freeEndOutsetFt,
                    StirrupZoneGapTolerance = stirrupMergeTolFt,
                    Obstacles = obstacles
                };

                var plan = global::KStruct.Core.BeamLongitudinalTagPolicy.PlanLayout(candidates, policyOptions);
                var placedGroupKeys = new List<string>();
                var placedTagEntries = new List<Tuple<IndependentTag, global::KStruct.Core.BeamLongitudinalTagTarget>>();

                if (mainLeftTag != null && !mainLeftTag.IsActive) { mainLeftTag.Activate(); doc.Regenerate(); }
                if (mainRightTag != null && !mainRightTag.IsActive) { mainRightTag.Activate(); doc.Regenerate(); }
                if (stirrupLeftTag != null && !stirrupLeftTag.IsActive) { stirrupLeftTag.Activate(); doc.Regenerate(); }
                if (stirrupRightTag != null && !stirrupRightTag.IsActive) { stirrupRightTag.Activate(); doc.Regenerate(); }

                double onePaperMmFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 1.0);
                double paper10Ft = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 10.0); // 10mm on paper
                double hLegFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(
                    view, global::KStruct.Core.BeamLongitudinalTagPolicy.StandardLeaderHorizontalPaperMm); // 10 * ViewScale
                double barEndInsetFt = UnitUtils.ConvertToInternalUnits(100.0, UnitTypeId.Millimeters);
                double colClearanceFt = paper10Ft; // stay at least 10mm on paper away from column faces
                double gridHalfNoGoFt = paper10Ft; // stay at least 10mm on paper away from grid lines
                double colHalfNoGoFt = paper10Ft;  // avoid column + 10mm on paper on either side
                double secHalfNoGoFt = UnitUtils.ConvertToInternalUnits(80.0, UnitTypeId.Millimeters);
                double beamMidU = (beamMinU + beamMaxU) * 0.5;

                // Collect no-go U intervals (Grids +-50mm, Columns +-50mm, Section marks +-80mm) for LeaderEnd.X
                var noGoIntervals = new List<global::KStruct.Core.BeamTagRect2D>();
                foreach (var sup in supportIntervals)
                {
                    noGoIntervals.Add(new global::KStruct.Core.BeamTagRect2D
                    {
                        MinU = sup.MinU - colHalfNoGoFt,
                        MaxU = sup.MaxU + colHalfNoGoFt,
                        Kind = "Column"
                    });
                }
                foreach (Grid g in new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_Grids)
                    .WhereElementIsNotElementType()
                    .Cast<Grid>())
                {
                    if (g.Curve == null) continue;
                    double gu = g.Curve.Evaluate(0.5, true).DotProduct(right);
                    noGoIntervals.Add(new global::KStruct.Core.BeamTagRect2D
                    {
                        MinU = gu - gridHalfNoGoFt,
                        MaxU = gu + gridHalfNoGoFt,
                        Kind = "Grid"
                    });
                }
                foreach (var cm in CollectSectionCutMarkerRects(doc, view, right, up))
                {
                    double cMid = (cm.MinU + cm.MaxU) * 0.5;
                    noGoIntervals.Add(new global::KStruct.Core.BeamTagRect2D
                    {
                        MinU = cMid - secHalfNoGoFt,
                        MaxU = cMid + secHalfNoGoFt,
                        Kind = "SectionMark"
                    });
                }

                // Build clear spans strictly outside intersecting column/foundation support intervals.
                // Continuous TopMain & BottomMain bars are tagged ONCE (at 0.35 * L_span in the first valid clear span).
                var clearSpans = BuildClearSpansU(beamMinU, beamMaxU, supportIntervals);
                var effectiveTargets = new List<global::KStruct.Core.BeamLongitudinalTagTarget>();
                // Resolve TopExtraSupport FIRST so TopMain can keep >= 10mm paper clearance from TopExtra tags (no #1 over #4).
                var supportSideByRebar = new Dictionary<long, int>();
                var extraNoGoForTopMain = new List<global::KStruct.Core.BeamTagRect2D>(noGoIntervals);
                foreach (var target in plan.Targets.Where(t => t.Role == global::KStruct.Core.BeamRebarRole.TopExtraSupport))
                {
                    if (supportIntervals.Count > 0)
                    {
                        var crossedCol = supportIntervals.FirstOrDefault(s =>
                            target.ZoneMinU <= s.MaxU + colHalfNoGoFt && target.ZoneMaxU >= s.MinU - colHalfNoGoFt);
                        double safeMin = target.ZoneMinU + barEndInsetFt;
                        double safeMax = target.ZoneMaxU - barEndInsetFt;
                        int side = 1; // prefer RIGHT of support by default
                        if (crossedCol != null)
                        {
                            bool isLeftEdge = (crossedCol.MinU - beamMinU) < UnitUtils.ConvertToInternalUnits(300.0, UnitTypeId.Millimeters);
                            bool isRightEdge = (beamMaxU - crossedCol.MaxU) < UnitUtils.ConvertToInternalUnits(300.0, UnitTypeId.Millimeters);
                            if (isLeftEdge && !isRightEdge)
                            {
                                side = 1; // Left edge support -> RIGHT of column
                                safeMin = Math.Max(safeMin, crossedCol.MaxU + colClearanceFt);
                            }
                            else if (isRightEdge && !isLeftEdge)
                            {
                                side = -1; // Right edge support / cantilever -> LEFT of column
                                safeMax = Math.Min(safeMax, crossedCol.MinU - colClearanceFt);
                            }
                            else
                            {
                                // Interior support: prefer RIGHT of column (10mm paper clearance) when room exists,
                                // otherwise fall back to LEFT of column (10mm paper clearance).
                                double rightMin = Math.Max(safeMin, crossedCol.MaxU + colClearanceFt);
                                double leftMax = Math.Min(safeMax, crossedCol.MinU - colClearanceFt);
                                double rightAvail = safeMax - rightMin;
                                double leftAvail = leftMax - safeMin;
                                if (rightAvail >= UnitUtils.ConvertToInternalUnits(150.0, UnitTypeId.Millimeters))
                                {
                                    side = 1;
                                    safeMin = rightMin;
                                }
                                else if (leftAvail >= UnitUtils.ConvertToInternalUnits(150.0, UnitTypeId.Millimeters))
                                {
                                    side = -1;
                                    safeMax = leftMax;
                                }
                                else
                                {
                                    side = global::KStruct.Core.BeamLongitudinalTagPolicy.ChooseInteriorSupportSide(
                                        target.ZoneMinU, target.ZoneMaxU, crossedCol.MinU, crossedCol.MaxU);
                                    if (side < 0) safeMax = leftMax;
                                    else safeMin = rightMin;
                                }
                            }
                        }
                        if (safeMax < safeMin)
                        {
                            // Keep outside column face even if bar extension is tight.
                            if (crossedCol != null && target.ZoneMaxU - crossedCol.MaxU >= crossedCol.MinU - target.ZoneMinU)
                            {
                                side = 1;
                                safeMin = Math.Min(target.ZoneMaxU - barEndInsetFt, crossedCol.MaxU + colClearanceFt);
                                safeMax = target.ZoneMaxU - barEndInsetFt;
                            }
                            else
                            {
                                safeMin = target.ZoneMinU + barEndInsetFt;
                                safeMax = target.ZoneMaxU - barEndInsetFt;
                            }
                        }
                        double desiredU = crossedCol != null
                            ? (side >= 0 ? safeMin : safeMax)
                            : target.AnchorU;
                        double anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ResolveSafeAnchorU(
                            desiredU, safeMin, safeMax, noGoIntervals);
                        anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ClampAnchorToBar(
                            anchorU, target.ZoneMinU, target.ZoneMaxU, barEndInsetFt);
                        target.AnchorU = anchorU;
                        target.HeadU = anchorU;
                        supportSideByRebar[target.RebarId] = side;
                        // Reserve the tag leader + text span + 10mm paper gap so TopMain never crosses over TopExtra.
                        double tagMinU = side >= 0 ? anchorU - paper10Ft : anchorU - hLegFt - paper10Ft;
                        double tagMaxU = side >= 0 ? anchorU + hLegFt + paper10Ft : anchorU + paper10Ft;
                        extraNoGoForTopMain.Add(new global::KStruct.Core.BeamTagRect2D
                        {
                            MinU = tagMinU,
                            MaxU = tagMaxU,
                            Kind = "TopExtraTag"
                        });
                    }
                    effectiveTargets.Add(target);
                }

                // Now resolve TopMain / BottomMain / BottomExtra / Skin / Stirrup.
                foreach (var target in plan.Targets.Where(t => t.Role != global::KStruct.Core.BeamRebarRole.TopExtraSupport))
                {
                    if ((target.Role == global::KStruct.Core.BeamRebarRole.TopMain ||
                         target.Role == global::KStruct.Core.BeamRebarRole.BottomMain) &&
                        clearSpans.Count > 0)
                    {
                        var activeNoGo = target.Role == global::KStruct.Core.BeamRebarRole.TopMain
                            ? extraNoGoForTopMain
                            : noGoIntervals;
                        var coveredSpans = clearSpans
                            .Where(sp => sp.Item2 > target.ZoneMinU + barEndInsetFt && sp.Item1 < target.ZoneMaxU - barEndInsetFt)
                            .ToList();
                        if (coveredSpans.Count > 0)
                        {
                            var sp = coveredSpans[0];
                            double desiredU = sp.Item1 + 0.35 * (sp.Item2 - sp.Item1);
                            double safeMin = Math.Max(sp.Item1 + colClearanceFt, target.ZoneMinU + barEndInsetFt);
                            double safeMax = Math.Min(sp.Item2 - colClearanceFt, target.ZoneMaxU - barEndInsetFt);
                            if (safeMax < safeMin)
                            {
                                safeMin = target.ZoneMinU + barEndInsetFt;
                                safeMax = target.ZoneMaxU - barEndInsetFt;
                            }
                            double anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ResolveSafeAnchorU(
                                desiredU, safeMin, safeMax, activeNoGo);
                            anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ClampAnchorToBar(
                                anchorU, target.ZoneMinU, target.ZoneMaxU, barEndInsetFt);
                            target.AnchorU = anchorU;
                            target.HeadU = anchorU;
                        }
                        effectiveTargets.Add(target);
                    }
                    else if (target.Role != global::KStruct.Core.BeamRebarRole.Stirrup)
                    {
                        double anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ResolveSafeAnchorU(
                            target.AnchorU,
                            target.ZoneMinU + barEndInsetFt,
                            target.ZoneMaxU - barEndInsetFt,
                            noGoIntervals);
                        anchorU = global::KStruct.Core.BeamLongitudinalTagPolicy.ClampAnchorToBar(
                            anchorU, target.ZoneMinU, target.ZoneMaxU, barEndInsetFt);
                        target.AnchorU = anchorU;
                        target.HeadU = anchorU;
                        effectiveTargets.Add(target);
                    }
                    else
                    {
                        effectiveTargets.Add(target);
                    }
                }

                // Link "Tag cách dầm - phía trên (mm, 0 = tự động)" (aboveModelMm) strictly to longitudinal stirrup tags.
                // All other longitudinal tags remain on their standardized Y rays.
                double? explicitStirrupV = aboveModelMm > 0
                    ? (double?)(beamMaxV + UnitUtils.ConvertToInternalUnits(aboveModelMm, UnitTypeId.Millimeters))
                    : (rowAModelMm > 0
                        ? (double?)(beamMaxV + UnitUtils.ConvertToInternalUnits(rowAModelMm, UnitTypeId.Millimeters))
                        : null);

                foreach (var target in effectiveTargets)
                {
                    if (!rebarById.TryGetValue(target.RebarId, out var rebar))
                        continue;
                    bool isStirrup = target.Role == global::KStruct.Core.BeamRebarRole.Stirrup;
                    bool isLeft = false; // Default mid-span direction: RIGHT (_P_)
                    if (!isStirrup && target.Role == global::KStruct.Core.BeamRebarRole.TopExtraSupport &&
                        supportSideByRebar.TryGetValue(target.RebarId, out int supSide))
                    {
                        isLeft = supSide < 0;
                    }
                    else if (!isStirrup && target.FreeEndSide != 0)
                    {
                        isLeft = target.FreeEndSide < 0;
                    }
                    else if (!isStirrup && (target.ZoneMaxU - target.AnchorU) < (hLegFt * 1.5))
                    {
                        isLeft = true;
                    }

                    FamilySymbol sym = isStirrup
                        ? (isLeft ? (stirrupLeftTag ?? stirrupRightTag ?? mainLeftTag) : (stirrupRightTag ?? stirrupLeftTag ?? mainRightTag))
                        : (isLeft ? (mainLeftTag ?? mainRightTag) : (mainRightTag ?? mainLeftTag));
                    XYZ anchor = right * target.AnchorU + up * target.AnchorV + viewNormal * viewPlaneD;
                    double rayV = isStirrup && explicitStirrupV.HasValue
                        ? explicitStirrupV.Value
                        : global::KStruct.Core.BeamLongitudinalTagPolicy.StandardTagRayV(
                            target.Role, beamMaxV, beamMinV, onePaperMmFt, stirrupAbove: true);
                    XYZ head;
                    if (!isStirrup && target.NeedsLeader && sym != null)
                    {
                        int symSide = global::KStruct.Core.RebarTagPlacement.ResolveSide(sym.FamilyName, sym.Name, isLeft ? -1 : 1);
                        double headU = global::KStruct.Core.BeamLongitudinalTagPolicy.StandardLeaderHeadU(
                            target.AnchorU, symSide, onePaperMmFt, global::KStruct.Core.BeamLongitudinalTagPolicy.StandardLeaderHorizontalPaperMm);
                        // Exact 90-degree L-leader:
                        //   LeaderEnd.Y = Bar_Y, LeaderElbow.X = LeaderEnd.X,
                        //   LeaderElbow.Y = TagHead.Y = rayV, TagHead.X = LeaderEnd.X +/- 10 * ViewScale.
                        head = right * headU + up * rayV + viewNormal * viewPlaneD;
                    }
                    else
                    {
                        head = right * target.HeadU + up * rayV + viewNormal * viewPlaneD;
                    }
                    IndependentTag createdTag = TryCreateRebarTagWithSubelementFallback(
                        doc, view, rebar, sym, anchor, head, warnings, target.NeedsLeader);
                    if (createdTag != null)
                    {
                        count++;
                        placedGroupKeys.Add(target.GroupKey);
                        placedTagEntries.Add(Tuple.Create(createdTag, target));
                    }
                }

                // Post-Regenerate head-only collision refinement (at most 1 secondary row of 5mm on paper).
                if (placedTagEntries.Count > 1)
                {
                    doc.Regenerate();
                    double secondaryRowStepFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 5.0);
                    RefinePlacedTagPositions(view, placedTagEntries, obstacles, right, up,
                        secondaryRowStepFt, tagWidthFt, tagHeightFt, horizGapFt * 0.5,
                        lockStirrupY: explicitStirrupV.HasValue);
                }

                // Rule 6: If any rebar tag overlaps a section cut marker symbol, shift it backward or forward by 5mm on paper.
                if (placedTagEntries.Count > 0)
                {
                    var cutMarkers = CollectSectionCutMarkerRects(doc, view, right, up);
                    if (cutMarkers.Count > 0)
                    {
                        doc.Regenerate();
                        ShiftTagsOffSectionMarkers(view, placedTagEntries, cutMarkers, right, up, 5.0);
                    }
                }

                // Post-placement audit required by section E of the beam longitudinal tag standard.
                var audit = global::KStruct.Core.BeamLongitudinalTagPolicy.Validate(plan, placedGroupKeys, horizGapFt * 0.25);
                foreach (string w in audit.ParameterWarnings.Take(4))
                    warnings.Add(view.Name + " [Kiểm tra thông số]: " + w);
                foreach (string m in audit.MissingGroups.Take(4))
                    warnings.Add(view.Name + " [Thiếu Tag]: " + m);
                foreach (string d in audit.DuplicateWarnings.Take(4))
                    warnings.Add(view.Name + " [Trùng Tag]: " + d);
                foreach (string o in audit.OverlapWarnings.Take(4))
                    warnings.Add(view.Name + " [Chồng lấn Tag]: " + o);
            }
            catch (Exception ex)
            {
                warnings.Add(view.Name + ": " + ex.Message);
            }
            return count;
        }

        private static double GetRebarDiameterMm(Document doc, Autodesk.Revit.DB.Structure.Rebar rebar)
        {
            try
            {
                var barType = doc.GetElement(rebar.GetTypeId()) as Autodesk.Revit.DB.Structure.RebarBarType;
                if (barType != null)
                {
                    double diaFt = barType.BarNominalDiameter > 0 ? barType.BarNominalDiameter : barType.BarModelDiameter;
                    if (diaFt > 0)
                        return UnitUtils.ConvertFromInternalUnits(diaFt, UnitTypeId.Millimeters);
                }
            }
            catch { }
            return 0.0;
        }

        private static double? GetStirrupSpacingMm(Autodesk.Revit.DB.Structure.Rebar rebar, double minU, double maxU)
        {
            try
            {
                Parameter spacingParam = rebar.get_Parameter(BuiltInParameter.REBAR_ELEM_BAR_SPACING);
                if (spacingParam != null && spacingParam.HasValue)
                {
                    double ft = spacingParam.AsDouble();
                    if (ft > 1e-6)
                        return UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Millimeters);
                }
                if (rebar.MaxSpacing > 1e-6)
                    return UnitUtils.ConvertFromInternalUnits(rebar.MaxSpacing, UnitTypeId.Millimeters);
                if (rebar.Quantity > 1 && maxU > minU)
                {
                    double avgFt = (maxU - minU) / (rebar.Quantity - 1);
                    if (avgFt > 1e-6)
                        return UnitUtils.ConvertFromInternalUnits(avgFt, UnitTypeId.Millimeters);
                }
            }
            catch { }
            return null;
        }

        private static List<global::KStruct.Core.BeamTagRect2D> CollectLongitudinalTagObstacles(
            Document doc, ViewSection view, XYZ right, XYZ up)
        {
            var obstacles = new List<global::KStruct.Core.BeamTagRect2D>();
            try
            {
                var dims = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Dimension))
                    .Cast<Dimension>()
                    .ToList();
                foreach (var dim in dims)
                {
                    BoundingBoxXYZ db = dim.get_BoundingBox(view);
                    if (db == null) continue;
                    var pts = WorldCorners(db).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    obstacles.Add(new global::KStruct.Core.BeamTagRect2D
                    {
                        MinU = pts.Min(p => p.DotProduct(right)),
                        MaxU = pts.Max(p => p.DotProduct(right)),
                        MinV = pts.Min(p => p.DotProduct(up)),
                        MaxV = pts.Max(p => p.DotProduct(up)),
                        Kind = "Dimension"
                    });
                }

                // Keep section cut lines (OST_Viewers) out of obstacle inflation so a vertical cut line
                // does not kick a single stirrup tag hundreds of mm above its aligned horizontal row.
            }
            catch { }
            return obstacles;
        }

        private static List<global::KStruct.Core.BeamRebarInterval1D> CollectSupportIntervalsU(
            Document doc, ViewSection view, FamilyInstance beam, XYZ right)
        {
            var result = new List<global::KStruct.Core.BeamRebarInterval1D>();
            try
            {
                BoundingBoxXYZ bb = beam.get_BoundingBox(null);
                if (bb == null) return result;
                var filter = new BoundingBoxIntersectsFilter(new Outline(bb.Min, bb.Max));
                var cats = new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFoundation });
                foreach (Element sup in new FilteredElementCollector(doc).WherePasses(cats).WherePasses(filter).WhereElementIsNotElementType())
                {
                    BoundingBoxXYZ sb = sup.get_BoundingBox(view) ?? sup.get_BoundingBox(null);
                    if (sb == null) continue;
                    var pts = WorldCorners(sb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    result.Add(new global::KStruct.Core.BeamRebarInterval1D
                    {
                        ElementId = sup.Id.Value,
                        MinU = pts.Min(p => p.DotProduct(right)),
                        MaxU = pts.Max(p => p.DotProduct(right))
                    });
                }
            }
            catch { }
            return result;
        }

        private static void TryGetRebarEndsU(
            Autodesk.Revit.DB.Structure.Rebar rebar, ViewSection view, XYZ right,
            out double startU, out double endU, double fallbackMinU, double fallbackMaxU)
        {
            startU = fallbackMinU;
            endU = fallbackMaxU;
            try
            {
                var curves = rebar.GetCenterlineCurves(
                    false, false, false, Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                if (curves != null && curves.Count > 0)
                {
                    XYZ pStart = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, curves[0].GetEndPoint(0));
                    XYZ pEnd = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, curves[curves.Count - 1].GetEndPoint(1));
                    startU = pStart.DotProduct(right);
                    endU = pEnd.DotProduct(right);
                }
            }
            catch { }
        }

        private static bool TryGetMainHorizontalBarElevation(
            Autodesk.Revit.DB.Structure.Rebar rebar, ViewSection view, XYZ right, XYZ up, out double elevV)
        {
            elevV = 0.0;
            try
            {
                var curves = rebar.GetCenterlineCurves(
                    false, false, false, Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                if (curves == null || curves.Count == 0) return false;
                double bestLen = -1.0;
                foreach (Curve c in curves)
                {
                    if (c == null || c.Length < 1e-6) continue;
                    XYZ dir = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                    if (Math.Abs(dir.DotProduct(right)) < 0.85) continue;
                    if (c.Length > bestLen)
                    {
                        bestLen = c.Length;
                        elevV = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, c.Evaluate(0.5, true)).DotProduct(up);
                    }
                }
                return bestLen > 0.0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsStirrupRebar(Document doc, Autodesk.Revit.DB.Structure.Rebar rebar)
        {
            try
            {
                var shape = doc.GetElement(rebar.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                if (shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie)
                    return true;
                return rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.MaximumSpacing ||
                       rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.NumberWithSpacing ||
                       rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.MinimumClearSpacing;
            }
            catch { return false; }
        }

        private static void RefinePlacedTagPositions(
            ViewSection view,
            List<Tuple<IndependentTag, global::KStruct.Core.BeamLongitudinalTagTarget>> entries,
            List<global::KStruct.Core.BeamTagRect2D> obstacles,
            XYZ right, XYZ up, double rowGapFt, double headWidthFt, double headHeightFt, double paddingFt,
            bool lockStirrupY = false)
        {
            var occupied = new List<global::KStruct.Core.BeamTagRect2D>();
            if (obstacles != null) occupied.AddRange(obstacles);

            double halfW = Math.Max(1e-6, headWidthFt * 0.5);
            double halfH = Math.Max(1e-6, headHeightFt * 0.5);

            // Measure ONLY the tag head box (NOT IndependentTag.get_BoundingBox, which includes
            // the full vertical leader reaching back into the beam web and causes false collisions
            // that kick tags far off their standardized Y rails).
            global::KStruct.Core.BeamTagRect2D MeasureHeadBox(IndependentTag tag)
            {
                if (tag == null || tag.TagHeadPosition == null) return null;
                XYZ head = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, tag.TagHeadPosition);
                double u = head.DotProduct(right);
                double v = head.DotProduct(up);
                return new global::KStruct.Core.BeamTagRect2D
                {
                    MinU = u - halfW,
                    MaxU = u + halfW,
                    MinV = v - halfH,
                    MaxV = v + halfH,
                    Kind = "Tag:" + tag.Id.Value
                };
            }

            // Cap longitudinal tag shifting at MAX 1 secondary row (5 * ViewScale) so tags stay
            // tightly aligned with the standardized Y rails across the entire beam.
            const int maxLongitudinalShifts = 1;
            foreach (var entry in entries.Where(e => e.Item2.Role != global::KStruct.Core.BeamRebarRole.Stirrup)
                                         .OrderBy(e => e.Item2.Tier).ThenBy(e => e.Item2.HeadU))
            {
                var tag = entry.Item1;
                var box = MeasureHeadBox(tag);
                if (box == null) continue;
                double sign = entry.Item2.PlaceAbove ? 1.0 : -1.0;
                int shift = 0;
                while (shift < maxLongitudinalShifts && occupied.Any(o => o.Overlaps(box, paddingFt)))
                {
                    XYZ delta = up * (sign * rowGapFt);
                    try
                    {
                        var refs = tag.GetTaggedReferences();
                        if (tag.HasLeader && refs.Count > 0 && tag.HasLeaderElbow(refs[0]))
                            tag.SetLeaderElbow(refs[0], tag.GetLeaderElbow(refs[0]) + delta);
                    }
                    catch { }
                    tag.TagHeadPosition = tag.TagHeadPosition + delta;
                    box.MinV += sign * rowGapFt;
                    box.MaxV += sign * rowGapFt;
                    shift++;
                }
                occupied.Add(box);
            }

            var stirrups = entries.Where(e => e.Item2.Role == global::KStruct.Core.BeamRebarRole.Stirrup).ToList();
            if (stirrups.Count > 0 && !lockStirrupY)
            {
                var sBoxes = stirrups.Select(s => MeasureHeadBox(s.Item1)).ToList();
                int lift = 0;
                while (lift < 4 && sBoxes.Where(b => b != null).Any(b => occupied.Any(o => o.Overlaps(b, paddingFt))))
                {
                    foreach (var s in stirrups) s.Item1.TagHeadPosition = s.Item1.TagHeadPosition + up * rowGapFt;
                    foreach (var b in sBoxes.Where(b => b != null)) { b.MinV += rowGapFt; b.MaxV += rowGapFt; }
                    lift++;
                }
                foreach (var b in sBoxes.Where(b => b != null)) occupied.Add(b);
            }
        }

        private static List<global::KStruct.Core.BeamTagRect2D> CollectSectionCutMarkerRects(
            Document doc, ViewSection view, XYZ right, XYZ up)
        {
            var rects = new List<global::KStruct.Core.BeamTagRect2D>();
            try
            {
                double halfPad = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 1.5);
                var viewers = new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_Viewers)
                    .WhereElementIsNotElementType()
                    .ToList();
                foreach (var el in viewers)
                {
                    BoundingBoxXYZ bb = el.get_BoundingBox(view);
                    if (bb == null) continue;
                    var pts = WorldCorners(bb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    double minU = pts.Min(p => p.DotProduct(right));
                    double maxU = pts.Max(p => p.DotProduct(right));
                    double minV = pts.Min(p => p.DotProduct(up));
                    double maxV = pts.Max(p => p.DotProduct(up));
                    rects.Add(new global::KStruct.Core.BeamTagRect2D
                    {
                        MinU = minU - halfPad,
                        MaxU = maxU + halfPad,
                        MinV = minV,
                        MaxV = maxV,
                        Kind = "SectionMarker:" + el.Id.Value
                    });
                }
            }
            catch { }
            return rects;
        }

        private static void ShiftTagsOffSectionMarkers(
            ViewSection view,
            List<Tuple<IndependentTag, global::KStruct.Core.BeamLongitudinalTagTarget>> entries,
            List<global::KStruct.Core.BeamTagRect2D> sectionMarkers,
            XYZ right, XYZ up, double shiftPaperMm)
        {
            if (entries == null || sectionMarkers == null || sectionMarkers.Count == 0) return;
            double shiftFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, shiftPaperMm);
            if (shiftFt <= 1e-6) return;

            global::KStruct.Core.BeamTagRect2D MeasureBox(IndependentTag tag)
            {
                BoundingBoxXYZ bb = tag.get_BoundingBox(view);
                if (bb == null) return null;
                var pts = WorldCorners(bb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                return new global::KStruct.Core.BeamTagRect2D
                {
                    MinU = pts.Min(p => p.DotProduct(right)),
                    MaxU = pts.Max(p => p.DotProduct(right)),
                    MinV = pts.Min(p => p.DotProduct(up)),
                    MaxV = pts.Max(p => p.DotProduct(up)),
                    Kind = "Tag:" + tag.Id.Value
                };
            }

            var otherBoxes = new List<global::KStruct.Core.BeamTagRect2D>();
            foreach (var entry in entries)
            {
                var b = MeasureBox(entry.Item1);
                if (b != null) otherBoxes.Add(b);
            }

            foreach (var entry in entries)
            {
                var tag = entry.Item1;
                var box = MeasureBox(tag);
                if (box == null) continue;
                if (!sectionMarkers.Any(m => m.Overlaps(box, 0.0))) continue;

                // Remove this tag's own box when testing candidate shifts against sibling tags.
                string selfKind = "Tag:" + tag.Id.Value;
                var siblings = otherBoxes.Where(o => o.Kind != selfKind).ToList();

                double chosenDeltaU = 0.0;
                bool found = false;
                for (int step = 1; step <= 6 && !found; step++)
                {
                    double mag = step * shiftFt;
                    foreach (double dir in new[] { -1.0, 1.0 })
                    {
                        double dU = dir * mag;
                        var candidate = new global::KStruct.Core.BeamTagRect2D
                        {
                            MinU = box.MinU + dU,
                            MaxU = box.MaxU + dU,
                            MinV = box.MinV,
                            MaxV = box.MaxV,
                            Kind = selfKind
                        };
                        bool hitsMarker = sectionMarkers.Any(m => m.Overlaps(candidate, 0.0));
                        bool hitsSibling = siblings.Any(s => s.Overlaps(candidate, 0.0));
                        if (!hitsMarker && !hitsSibling)
                        {
                            chosenDeltaU = dU;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found)
                {
                    // Fallback: shift backward 5mm on paper to clear the section marker line.
                    chosenDeltaU = -shiftFt;
                }
                try
                {
                    // Shift end, elbow, AND head together so the exact 90° L-leader shape (10mm x 10mm) is never stretched.
                    XYZ delta = right * chosenDeltaU;
                    var refs = tag.GetTaggedReferences();
                    if (tag.HasLeader && refs.Count > 0)
                    {
                        Reference r = refs[0];
                        try
                        {
                            if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                                tag.LeaderEndCondition = LeaderEndCondition.Free;
                            tag.SetLeaderEnd(r, tag.GetLeaderEnd(r) + delta);
                        }
                        catch { }
                        try
                        {
                            if (tag.HasLeaderElbow(r))
                                tag.SetLeaderElbow(r, tag.GetLeaderElbow(r) + delta);
                        }
                        catch { }
                    }
                    tag.TagHeadPosition = tag.TagHeadPosition + delta;
                    var selfBox = otherBoxes.FirstOrDefault(o => o.Kind == selfKind);
                    if (selfBox != null)
                    {
                        selfBox.MinU += chosenDeltaU;
                        selfBox.MaxU += chosenDeltaU;
                    }
                }
                catch { }
            }
        }

        private static List<Tuple<double, double>> BuildClearSpansU(
            double beamMinU, double beamMaxU, List<global::KStruct.Core.BeamRebarInterval1D> supports)
        {
            var spans = new List<Tuple<double, double>>();
            if (beamMaxU <= beamMinU + 1e-4) return spans;
            var merged = (supports ?? new List<global::KStruct.Core.BeamRebarInterval1D>())
                .Where(s => s != null && s.MaxU > beamMinU && s.MinU < beamMaxU)
                .OrderBy(s => s.MinU)
                .ToList();

            double cur = beamMinU;
            foreach (var sup in merged)
            {
                if (sup.MinU > cur + 0.5) // skip tiny slivers < ~150mm
                    spans.Add(Tuple.Create(cur, sup.MinU));
                if (sup.MaxU > cur)
                    cur = sup.MaxU;
            }
            if (beamMaxU > cur + 0.5)
                spans.Add(Tuple.Create(cur, beamMaxU));
            return spans;
        }

        private static IndependentTag TryCreateRebarTagWithSubelementFallback(Document doc, ViewSection view,
            Autodesk.Revit.DB.Structure.Rebar rebar, FamilySymbol symbol, XYZ anchor, XYZ head, List<string> warnings,
            bool hasLeader = true)
        {
            var referenceCandidates = new List<Reference>();
            try
            {
                referenceCandidates.AddRange(rebar.GetSubelements()
                    .Select(sub => sub.GetReference())
                    .Where(r => r != null));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            referenceCandidates.Add(new Reference(rebar));

            Exception lastEx = null;
            foreach (Reference candidateRef in referenceCandidates)
            {
                using (var tagAttempt = new SubTransaction(doc))
                {
                    tagAttempt.Start();
                    try
                    {
                        IndependentTag tag = IndependentTag.Create(
                            doc, symbol.Id, view.Id, candidateRef, hasLeader, TagOrientation.Horizontal, anchor);
                        if (tag == null)
                            throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
                        Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? candidateRef;
                        if (hasLeader && tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                            global::KStruct.Core.RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, taggedRef, anchor, head);
                        else
                        {
                            tag.HasLeader = hasLeader;
                            tag.TagHeadPosition = head;
                        }
                        if (tagAttempt.Commit() == TransactionStatus.Committed)
                            return tag;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        if (tagAttempt.GetStatus() == TransactionStatus.Started)
                            tagAttempt.RollBack();
                    }
                }
            }
            if (lastEx != null && warnings.Count < 8)
                warnings.Add(view.Name + " (rebar " + rebar.Id.Value + "): " + lastEx.Message);
            return null;
        }

        private static void TryPlaceBeamBreakLines(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol breakSymbol, List<string> warnings)
        {
            if (view == null || beam == null) return;
            if (breakSymbol == null)
            {
                warnings?.Add(view.Name + " (Đường ngắt): chưa chọn hoặc chưa nạp family Break Line.");
                return;
            }
            using (var sub = new SubTransaction(doc))
            {
                sub.Start();
                try
                {
                    if (!breakSymbol.IsActive) { breakSymbol.Activate(); doc.Regenerate(); }
                    XYZ right = view.RightDirection.Normalize();
                    XYZ up = view.UpDirection.Normalize();
                    XYZ normal = view.ViewDirection.Normalize();
                    double planeD = view.Origin.DotProduct(normal);
                    BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                    if (bb == null) { sub.RollBack(); return; }
                    var pts = WorldCorners(bb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    double minU = pts.Min(p => p.DotProduct(right));
                    double maxU = pts.Max(p => p.DotProduct(right));
                    double minV = pts.Min(p => p.DotProduct(up));
                    double maxV = pts.Max(p => p.DotProduct(up));
                    double midV = (minV + maxV) * 0.5;
                    double padH = UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
                    double beamH = Math.Max(UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters), maxV - minV);

                    // Rule 2: Do NOT place vertical break lines at the two outer ends of the beam.
                    // Keep only horizontal break lines on intersecting columns, foundations, and walls extending past beam top/bottom.
                    bool isCurveBased = breakSymbol.Family != null &&
                        breakSymbol.Family.FamilyPlacementType == FamilyPlacementType.CurveBasedDetail;
                    double beamMinVWorld = WorldCorners(bb).Min(p => p.DotProduct(up));
                    double beamMaxVWorld = WorldCorners(bb).Max(p => p.DotProduct(up));

                    if (isCurveBased)
                    {
                        double searchPad = UnitUtils.ConvertToInternalUnits(300, UnitTypeId.Millimeters);
                        double extV = UnitUtils.ConvertToInternalUnits(220, UnitTypeId.Millimeters);
                        double padU = UnitUtils.ConvertToInternalUnits(80, UnitTypeId.Millimeters);
                        var outline = new Outline(bb.Min - new XYZ(searchPad, searchPad, searchPad), bb.Max + new XYZ(searchPad, searchPad, searchPad));
                        var cats = new ElementMulticategoryFilter(new[]
                        {
                            BuiltInCategory.OST_StructuralColumns,
                            BuiltInCategory.OST_StructuralFoundation,
                            BuiltInCategory.OST_Walls
                        });
                        var intersecting = new FilteredElementCollector(doc, view.Id)
                            .WherePasses(cats)
                            .WherePasses(new BoundingBoxIntersectsFilter(outline))
                            .WhereElementIsNotElementType()
                            .ToList();
                        foreach (Element el in intersecting)
                        {
                            BoundingBoxXYZ eb = el.get_BoundingBox(view) ?? el.get_BoundingBox(null);
                            if (eb == null) continue;
                            var ePts = WorldCorners(eb);
                            double eMinU = ePts.Min(p => p.DotProduct(right));
                            double eMaxU = ePts.Max(p => p.DotProduct(right));
                            double eMinV = ePts.Min(p => p.DotProduct(up));
                            double eMaxV = ePts.Max(p => p.DotProduct(up));
                            if (eMaxU - eMinU < 0.1) continue;

                            if (eMaxV > beamMaxVWorld + 0.05)
                            {
                                double vTop = beamMaxVWorld + extV;
                                XYZ pA = right * (eMinU - padU) + up * vTop + normal * planeD;
                                XYZ pB = right * (eMaxU + padU) + up * vTop + normal * planeD;
                                PlaceOrientedCurveBreakLine(doc, view, breakSymbol, pA, pB, up);
                            }
                            if (eMinV < beamMinVWorld - 0.05)
                            {
                                double vBot = beamMinVWorld - extV;
                                XYZ pA = right * (eMinU - padU) + up * vBot + normal * planeD;
                                XYZ pB = right * (eMaxU + padU) + up * vBot + normal * planeD;
                                PlaceOrientedCurveBreakLine(doc, view, breakSymbol, pA, pB, -up);
                            }
                        }
                    }
                    sub.Commit();
                }
                catch (Exception ex)
                {
                    if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    warnings?.Add(view.Name + " (Đường ngắt): " + ex.Message);
                }
            }
        }

        // Places a CurveBasedDetail break line and automatically flips its direction if its
        // masking region bounding box faces inward toward the beam instead of outward.
        private static void PlaceOrientedCurveBreakLine(
            Document doc, ViewSection view, FamilySymbol breakSymbol, XYZ pA, XYZ pB, XYZ desiredOutward)
        {
            FamilyInstance inst = doc.Create.NewFamilyInstance(Line.CreateBound(pA, pB), breakSymbol, view);
            if (inst == null) return;
            doc.Regenerate();
            BoundingBoxXYZ bb = inst.get_BoundingBox(view);
            if (bb != null && desiredOutward != null)
            {
                XYZ mid = (pA + pB) * 0.5;
                XYZ bbMid = (bb.Min + bb.Max) * 0.5;
                if ((bbMid - mid).DotProduct(desiredOutward.Normalize()) < 0.0)
                {
                    doc.Delete(inst.Id);
                    doc.Create.NewFamilyInstance(Line.CreateBound(pB, pA), breakSymbol, view);
                }
            }
        }

        private static void TryPlaceBeamSpotElevation(Document doc, ViewSection view, FamilyInstance beam,
            SpotDimensionType spotType, List<string> warnings)
        {
            if (view == null || beam == null || spotType == null) return;
            using (var sub = new SubTransaction(doc))
            {
                sub.Start();
                try
                {
                    XYZ right = view.RightDirection.Normalize();
                    XYZ up = view.UpDirection.Normalize();
                    PlanarFace topFace = null;
                    XYZ topFaceOriginWorld = null;
                    double bestUp = double.MinValue;
                    void FindTop(GeometryElement g, Transform tr)
                    {
                        foreach (GeometryObject obj in g)
                        {
                            if (obj is GeometryInstance gi) { var sg = gi.GetSymbolGeometry(); if (sg != null) FindTop(sg, tr.Multiply(gi.Transform)); continue; }
                            if (obj is Solid sol && !sol.Faces.IsEmpty)
                            {
                                foreach (Face f in sol.Faces)
                                {
                                    if (f is PlanarFace pf && pf.Reference != null && tr.OfVector(pf.FaceNormal).Normalize().DotProduct(up) > 0.90)
                                    {
                                        XYZ worldPt = tr.OfPoint(pf.Origin);
                                        double val = worldPt.DotProduct(up);
                                        if (val > bestUp) { bestUp = val; topFace = pf; topFaceOriginWorld = worldPt; }
                                    }
                                }
                            }
                        }
                    }
                    GeometryElement ge = beam.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view });
                    if (ge != null) FindTop(ge, Transform.Identity);
                    if (topFace == null)
                    {
                        GeometryElement ge2 = beam.get_Geometry(new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine });
                        if (ge2 != null) FindTop(ge2, Transform.Identity);
                    }
                    if (topFace == null || topFaceOriginWorld == null) { sub.RollBack(); return; }

                    // Keep the spot elevation origin strictly ON the actual 3D topFace surface.
                    XYZ origin = topFaceOriginWorld;
                    LocationCurve lc = beam.Location as LocationCurve;
                    if (lc?.Curve != null)
                    {
                        bool isCrossSection = Math.Abs((lc.Curve.GetEndPoint(1) - lc.Curve.GetEndPoint(0)).Normalize().DotProduct(right)) < 0.5;
                        XYZ candidate = isCrossSection
                            ? new XYZ(view.Origin.X, view.Origin.Y, topFaceOriginWorld.Z)
                            : new XYZ(lc.Curve.Evaluate(0.15, true).X, lc.Curve.Evaluate(0.15, true).Y, topFaceOriginWorld.Z);
                        IntersectionResult proj = topFace.Project(candidate);
                        if (proj != null && proj.XYZPoint != null)
                            origin = proj.XYZPoint;
                        if (isCrossSection)
                        {
                            // Place spot elevation cleanly at the left top edge of the cross-section.
                            BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                            if (bb != null)
                            {
                                double minU = Math.Min((bb.Min - view.Origin).DotProduct(right), (bb.Max - view.Origin).DotProduct(right));
                                XYZ leftEdge = view.Origin + right * minU;
                                origin = origin + right * ((leftEdge - origin).DotProduct(right));
                            }
                        }
                    }
                    // Spot elevation leader pulls straight horizontally to the left of the origin.
                    XYZ bend = origin - right * global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 8.0);
                    XYZ end = bend - right * global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 6.0);
                    SpotDimension sd = doc.Create.NewSpotElevation(view, topFace.Reference, origin, bend, end, origin, true);
                    if (sd != null) sd.ChangeTypeId(spotType.Id);
                    sub.Commit();
                }
                catch (Exception ex)
                {
                    if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    if (warnings.Count < 8) warnings.Add(view.Name + " (Spot Elevation): " + ex.Message);
                }
            }
        }

        private static FamilySymbol FindBreakLineSymbolForView(Document doc, int viewScale)
        {
            try
            {
                string scaleTag = "1-" + Math.Max(1, viewScale);
                var candidates = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_DetailComponents)
                    .OfClass(typeof(FamilySymbol))
                    .Cast<FamilySymbol>()
                    .Where(x => x.FamilyName.IndexOf("Break", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                x.Name.IndexOf("Break", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
                if (candidates.Count == 0) return null;

                return candidates.FirstOrDefault(x =>
                           x.FamilyName.IndexOf("BS_BreakLine", StringComparison.OrdinalIgnoreCase) >= 0 &&
                           x.Name.IndexOf(scaleTag, StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? candidates.FirstOrDefault(x =>
                           x.FamilyName.IndexOf("BS_BreakLine", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? candidates.FirstOrDefault(x =>
                           x.Name.IndexOf(scaleTag, StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? candidates[0];
            }
            catch { return null; }
        }

        private static void TryPlaceCrossSectionSlabBreakLines(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol breakSymbol, double offsetMm, List<string> warnings)
        {
            if (view == null || beam == null) return;
            if (breakSymbol == null)
            {
                if (warnings != null && warnings.Count < 8)
                    warnings.Add(view.Name + " (BreakLine sàn): không tìm thấy family BreakLine trong dự án.");
                return;
            }
            using (var sub = new SubTransaction(doc))
            {
                sub.Start();
                try
                {
                    if (!breakSymbol.IsActive) { breakSymbol.Activate(); doc.Regenerate(); }
                    BoundingBoxXYZ beamBox = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                    if (beamBox == null) { sub.RollBack(); return; }

                    XYZ right = view.RightDirection.Normalize();
                    XYZ up = view.UpDirection.Normalize();
                    XYZ origin = view.Origin;
                    double bMinU = double.MaxValue, bMaxU = double.MinValue;
                    foreach (XYZ c in WorldCorners(beamBox))
                    {
                        double u = (c - origin).DotProduct(right);
                        if (u < bMinU) bMinU = u;
                        if (u > bMaxU) bMaxU = u;
                    }
                    double outsetFt = UnitUtils.ConvertToInternalUnits(Math.Max(40.0, offsetMm), UnitTypeId.Millimeters);
                    double overhangFt = UnitUtils.ConvertToInternalUnits(60.0, UnitTypeId.Millimeters);
                    double planeD = origin.DotProduct(view.ViewDirection.Normalize());
                    XYZ normal = view.ViewDirection.Normalize();

                    var floors = new FilteredElementCollector(doc, view.Id)
                        .OfCategory(BuiltInCategory.OST_Floors)
                        .WhereElementIsNotElementType()
                        .ToElements();
                    if (floors.Count == 0)
                    {
                        double padFt = UnitUtils.ConvertToInternalUnits(300.0, UnitTypeId.Millimeters);
                        var outline = new Outline(
                            beamBox.Min - new XYZ(padFt, padFt, padFt),
                            beamBox.Max + new XYZ(padFt, padFt, padFt));
                        floors = new FilteredElementCollector(doc)
                            .OfCategory(BuiltInCategory.OST_Floors)
                            .WherePasses(new BoundingBoxIntersectsFilter(outline))
                            .WhereElementIsNotElementType()
                            .ToElements();
                    }

                    bool placedLeft = false, placedRight = false;
                    foreach (Element floor in floors)
                    {
                        BoundingBoxXYZ fb = floor.get_BoundingBox(view);
                        if (fb == null) continue;
                        double fMinU = double.MaxValue, fMaxU = double.MinValue;
                        double fMinV = double.MaxValue, fMaxV = double.MinValue;
                        foreach (XYZ c in WorldCorners(fb))
                        {
                            double u = (c - origin).DotProduct(right);
                            double v = (c - origin).DotProduct(up);
                            if (u < fMinU) fMinU = u;
                            if (u > fMaxU) fMaxU = u;
                            if (v < fMinV) fMinV = v;
                            if (v > fMaxV) fMaxV = v;
                        }
                        if (fMaxV <= fMinV) continue;

                        if (!placedLeft && fMinU < bMinU)
                        {
                            double xU = bMinU - outsetFt;
                            // Top -> Bottom points masking region LEFT (outward away from beam).
                            XYZ pTop = origin + right * xU + up * (fMaxV + overhangFt);
                            XYZ pBot = origin + right * xU + up * (fMinV - overhangFt);
                            PlaceOrientedCurveBreakLine(doc, view, breakSymbol, pTop, pBot, -right);
                            placedLeft = true;
                        }
                        if (!placedRight && fMaxU > bMaxU)
                        {
                            double xU = bMaxU + outsetFt;
                            // Bottom -> Top points masking region RIGHT (outward away from beam).
                            XYZ pBot = origin + right * xU + up * (fMinV - overhangFt);
                            XYZ pTop = origin + right * xU + up * (fMaxV + overhangFt);
                            PlaceOrientedCurveBreakLine(doc, view, breakSymbol, pBot, pTop, right);
                            placedRight = true;
                        }
                    }
                    sub.Commit();
                }
                catch (Exception ex)
                {
                    if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    if (warnings != null && warnings.Count < 8)
                        warnings.Add(view.Name + " (BreakLine sàn): " + ex.Message);
                }
            }
        }

        private static void AutoCropAndSnapGridsToCrop(Document doc, ViewSection view, FamilyInstance beam, double paperPadMm)
        {
            if (view == null || beam == null) return;
            try
            {
                doc.Regenerate();
                BoundingBoxXYZ currentCrop = view.CropBox;
                if (currentCrop == null) return;
                Transform tr = currentCrop.Transform;
                Transform inv = tr.Inverse;

                double minX = double.MaxValue, maxX = double.MinValue;
                double minY = double.MaxValue, maxY = double.MinValue;

                void Expand(BoundingBoxXYZ bb)
                {
                    if (bb == null) return;
                    foreach (XYZ corner in WorldCorners(bb))
                    {
                        XYZ local = inv.OfPoint(corner);
                        if (local.X < minX) minX = local.X;
                        if (local.X > maxX) maxX = local.X;
                        if (local.Y < minY) minY = local.Y;
                        if (local.Y > maxY) maxY = local.Y;
                    }
                }

                foreach (ElementId cid in CollectContinuousBeamIds(doc, beam))
                {
                    Element seg = doc.GetElement(cid);
                    if (seg != null)
                        Expand(seg.get_BoundingBox(view) ?? seg.get_BoundingBox(null));
                }

                if (minX >= maxX || minY >= maxY) return;

                double padFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, paperPadMm);
                var newCrop = new BoundingBoxXYZ
                {
                    Transform = tr,
                    Min = new XYZ(minX - padFt, minY - padFt, currentCrop.Min.Z),
                    Max = new XYZ(maxX + padFt, maxY + padFt, currentCrop.Max.Z)
                };
                try
                {
                    view.CropBox = newCrop;
                    view.CropBoxActive = true;
                    view.CropBoxVisible = false;
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }

                doc.Regenerate();

                // Place grid datum ends outside the crop view vertical boundaries:
                // 20mm (2cm) on paper for the end with the visible bubble/number, 5mm otherwise.
                double gridExtPlainFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 5.0);
                double gridExtBubbleFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 20.0);
                foreach (Grid grid in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>())
                {
                    try
                    {
                        var curves = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view);
                        if (curves == null || curves.Count == 0)
                            curves = grid.GetCurvesInView(DatumExtentType.Model, view);
                        if (curves == null || curves.Count == 0) continue;
                        Curve c = curves[0];
                        XYZ p0 = inv.OfPoint(c.GetEndPoint(0));
                        XYZ p1 = inv.OfPoint(c.GetEndPoint(1));
                        // Only snap roughly vertical grid lines in longitudinal elevation/section views.
                        if (Math.Abs(p1.Y - p0.Y) < Math.Abs(p1.X - p0.X) * 2.0) continue;

                        bool end0HasBubble = false;
                        bool end1HasBubble = false;
                        try { end0HasBubble = grid.IsBubbleVisibleInView(DatumEnds.End0, view); } catch { }
                        try { end1HasBubble = grid.IsBubbleVisibleInView(DatumEnds.End1, view); } catch { }

                        double ext0 = end0HasBubble ? gridExtBubbleFt : gridExtPlainFt;
                        double ext1 = end1HasBubble ? gridExtBubbleFt : gridExtPlainFt;

                        double xLocal = (p0.X + p1.X) * 0.5;
                        double zLocal = (p0.Z + p1.Z) * 0.5;
                        bool p0IsBottom = p0.Y <= p1.Y;
                        double y0 = p0IsBottom ? (newCrop.Min.Y - ext0) : (newCrop.Max.Y + ext0);
                        double y1 = p0IsBottom ? (newCrop.Max.Y + ext1) : (newCrop.Min.Y - ext1);
                        XYZ newP0 = tr.OfPoint(new XYZ(xLocal, y0, zLocal));
                        XYZ newP1 = tr.OfPoint(new XYZ(xLocal, y1, zLocal));
                        grid.SetDatumExtentType(DatumEnds.End0, view, DatumExtentType.ViewSpecific);
                        grid.SetDatumExtentType(DatumEnds.End1, view, DatumExtentType.ViewSpecific);
                        grid.SetCurveInView(DatumExtentType.ViewSpecific, view, Line.CreateBound(newP0, newP1));
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static int TryTagBeamRebar(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol mainLeftTag, FamilySymbol mainRightTag, FamilySymbol stirrupLeftTag, FamilySymbol stirrupRightTag,
            double offsetPaperMm, double minGapPaperMm, List<string> warnings)
        {
            int count = 0;
            try
            {
                var chainBeamIds = CollectContinuousBeamIds(doc, beam);
                var rebars = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                    .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                    .Where(r => chainBeamIds.Contains(r.GetHostId()))
                    .Take(20)
                    .ToList();
                if (rebars.Count == 0) return 0;

                XYZ right = view.RightDirection.Normalize();
                XYZ up = view.UpDirection.Normalize();
                XYZ normal = view.ViewDirection.Normalize();
                BoundingBoxXYZ beamBox = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                if (beamBox == null) return 0;

                double beamMinU = double.MaxValue, beamMaxU = double.MinValue;
                double beamMinV = double.MaxValue, beamMaxV = double.MinValue;
                foreach (XYZ corner in WorldCorners(beamBox))
                {
                    XYZ p = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, corner);
                    double cu = p.DotProduct(right);
                    double cv = p.DotProduct(up);
                    if (cu < beamMinU) beamMinU = cu;
                    if (cu > beamMaxU) beamMaxU = cu;
                    if (cv < beamMinV) beamMinV = cv;
                    if (cv > beamMaxV) beamMaxV = cv;
                }
                if (beamMaxU <= beamMinU) beamMaxU = beamMinU + UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
                if (beamMaxV <= beamMinV) beamMaxV = beamMinV + UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
                double beamCenterU = (beamMinU + beamMaxU) * 0.5;
                double beamMidV = (beamMinV + beamMaxV) * 0.5;

                // Rule 1: Detect vertical height Dimension (Dim_H) / SpotElevation side,
                // and ALWAYS place ALL cross-section tags on the OPPOSITE side.
                int side = 1; // default RIGHT (A3_P_RT_SL&DK_BOT)
                try
                {
                    foreach (Dimension dim in new FilteredElementCollector(doc, view.Id)
                        .OfClass(typeof(Dimension))
                        .Cast<Dimension>())
                    {
                        if (dim == null || dim.OwnerViewId != view.Id) continue;
                        BoundingBoxXYZ db = dim.get_BoundingBox(view);
                        if (db == null) continue;
                        XYZ mid = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, (db.Min + db.Max) * 0.5);
                        double dimU = mid.DotProduct(right);
                        // Pick the height dimension sitting outside either left or right beam face.
                        if (dimU < beamMinU) { side = 1; break; }
                        if (dimU > beamMaxU) { side = -1; break; }
                        if (dimU < beamCenterU) side = 1;
                        else side = -1;
                    }
                }
                catch { }
                bool isLeft = side < 0;

                // Rule 2: Lock ALL tag heads on one vertical alignment line outside the beam edge.
                double headOutsetFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 10.0);
                double elbowOutsetFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 3.0);
                double headU = isLeft ? (beamMinU - headOutsetFt) : (beamMaxU + headOutsetFt);
                double elbowU = isLeft ? (beamMinU - elbowOutsetFt) : (beamMaxU + elbowOutsetFt);
                double viewPlaneD = view.Origin.DotProduct(normal);

                // Collect unique cross-section bar anchors, choosing outermost bar/leg nearest to the tag side.
                var entries = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, bool, double, double>>();
                foreach (var rebar in rebars)
                {
                    bool isStirrup = IsStirrupRebar(doc, rebar);
                    BoundingBoxXYZ rb = rebar.get_BoundingBox(view) ?? rebar.get_BoundingBox(null);
                    if (rb == null) continue;

                    double rMinU = double.MaxValue, rMaxU = double.MinValue;
                    double rMinV = double.MaxValue, rMaxV = double.MinValue;
                    foreach (XYZ corner in WorldCorners(rb))
                    {
                        XYZ p = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, corner);
                        double cu = p.DotProduct(right);
                        double cv = p.DotProduct(up);
                        if (cu < rMinU) rMinU = cu;
                        if (cu > rMaxU) rMaxU = cu;
                        if (cv < rMinV) rMinV = cv;
                        if (cv > rMaxV) rMaxV = cv;
                    }

                    double anchorU;
                    double anchorV;
                    if (isStirrup)
                    {
                        // Stirrup: vertical leg on the tag side, mid-height of beam.
                        anchorU = isLeft ? rMinU : rMaxU;
                        anchorV = beamMidV;
                    }
                    else
                    {
                        // Longitudinal bars: outermost bar closest to the tag side, at its actual elevation.
                        anchorU = isLeft ? rMinU : rMaxU;
                        anchorV = (rMinV + rMaxV) * 0.5;
                        try
                        {
                            // If a multi-bar set is cut in cross-section, pick the exact bar center closest to tag side.
                            var barCenters = new List<XYZ>();
                            int qty = Math.Max(1, rebar.NumberOfBarPositions);
                            for (int bi = 0; bi < qty; bi++)
                            {
                                // If a multi-bar set is cut in cross-section, pick the longest longitudinal segment
                                // (perpendicular to the view plane) so hooked bars never resolve to their vertical hook.
                                var curves = rebar.GetCenterlineCurves(false, false, false,
                                    Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, bi);
                                if (curves != null && curves.Count > 0)
                                {
                                    Curve best = curves[0];
                                    double bestScore = -1.0;
                                    foreach (Curve c in curves)
                                    {
                                        if (c == null || c.Length < 1e-6) continue;
                                        XYZ dir = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                                        double perpScore = Math.Abs(dir.DotProduct(normal)) * c.Length;
                                        if (perpScore > bestScore) { bestScore = perpScore; best = c; }
                                    }
                                    barCenters.Add(global::KStruct.Core.RebarTagPlacement.ProjectToView(view, best.Evaluate(0.5, true)));
                                }
                            }
                            if (barCenters.Count > 0)
                            {
                                XYZ chosen = isLeft
                                    ? barCenters.OrderBy(p => p.DotProduct(right)).First()
                                    : barCenters.OrderByDescending(p => p.DotProduct(right)).First();
                                anchorU = chosen.DotProduct(right);
                                anchorV = chosen.DotProduct(up);
                            }
                        }
                        catch { }
                    }
                    entries.Add(Tuple.Create(rebar, isStirrup, anchorU, anchorV));
                }
                if (entries.Count == 0) return 0;

                // Rule 3: Sort strictly TOP -> BOTTOM by actual Bar_Y (anchorV descending).
                entries = entries
                    .OrderByDescending(e => e.Item4)
                    .ThenBy(e => e.Item2 ? 1 : 0)
                    .ToList();

                // Vertical spreading with Min_Gap_Y = 7 * ViewScale (and 10 * ViewScale below a Stirrup tag).
                double gapDefaultFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 7.0);
                double gapBelowStirrupFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 10.0);
                var headVs = entries.Select(e => e.Item4).ToArray();
                for (int i = 1; i < headVs.Length; i++)
                {
                    double minGap = entries[i - 1].Item2 ? gapBelowStirrupFt : gapDefaultFt;
                    if (headVs[i - 1] - headVs[i] < minGap)
                        headVs[i] = headVs[i - 1] - minGap;
                }

                // Prefer native MultiReferenceAnnotation (MRA) for longitudinal bars in cross-section,
                // matching the classic vertical-ticks-to-horizontal-tag layout (MC 3-3).
                MultiReferenceAnnotationType mraType = FindCrossSectionMraType(doc, isLeft);
                double stepFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 6.0);
                double topRayV = beamMaxV + global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 5.0);
                double botRayV = beamMinV - global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 5.0);
                int topIdx = 0, botIdx = 0;

                // Separate top bars (ascending from beam top), stirrups (flat at mid-height), bottom bars (descending from beam bottom).
                var topBars = entries.Where(e => !e.Item2 && e.Item4 >= beamMidV).OrderByDescending(e => e.Item4).ToList();
                var botBars = entries.Where(e => !e.Item2 && e.Item4 < beamMidV).OrderByDescending(e => e.Item4).ToList();
                var stirrupBars = entries.Where(e => e.Item2).ToList();

                // Assign clean target Y positions: top bars above top face, stirrups flat at beamMidV, bottom bars below bottom face.
                var orderedWithY = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, bool, double, double, double>>();
                foreach (var e in topBars)
                    orderedWithY.Add(Tuple.Create(e.Item1, false, e.Item3, e.Item4, topRayV + (topIdx++) * stepFt));
                foreach (var e in stirrupBars)
                    orderedWithY.Add(Tuple.Create(e.Item1, true, e.Item3, beamMidV, beamMidV));
                foreach (var e in botBars)
                    orderedWithY.Add(Tuple.Create(e.Item1, false, e.Item3, e.Item4, botRayV - (botIdx++) * stepFt));

                FamilySymbol mainSym = isLeft ? (mainLeftTag ?? mainRightTag) : (mainRightTag ?? mainLeftTag);
                FamilySymbol stirrupSym = isLeft
                    ? (stirrupLeftTag ?? stirrupRightTag ?? mainSym)
                    : (stirrupRightTag ?? stirrupLeftTag ?? mainSym);
                if (mainSym != null && !mainSym.IsActive) { mainSym.Activate(); doc.Regenerate(); }
                if (stirrupSym != null && !stirrupSym.IsActive) { stirrupSym.Activate(); doc.Regenerate(); }

                foreach (var item in orderedWithY)
                {
                    var rebar = item.Item1;
                    bool isStirrup = item.Item2;
                    double anchorU = item.Item3;
                    double anchorV = item.Item4;
                    double headV = item.Item5;

                    // Longitudinal bars: try MRA first!
                    if (!isStirrup && mraType != null)
                    {
                        using (var mraAttempt = new SubTransaction(doc))
                        {
                            mraAttempt.Start();
                            try
                            {
                                var mraOpts = new MultiReferenceAnnotationOptions(mraType);
                                mraOpts.TagHeadPosition = right * headU + up * headV + normal * viewPlaneD;
                                mraOpts.DimensionLineOrigin = right * beamCenterU + up * headV + normal * viewPlaneD;
                                mraOpts.DimensionLineDirection = right;
                                mraOpts.DimensionPlaneNormal = normal;
                                mraOpts.SetElementsToDimension(new List<ElementId> { rebar.Id });
                                var mra = MultiReferenceAnnotation.Create(doc, view.Id, mraOpts);
                                if (mra != null && mraAttempt.Commit() == TransactionStatus.Committed)
                                {
                                    count++;
                                    continue;
                                }
                                if (mraAttempt.GetStatus() == TransactionStatus.Started)
                                    mraAttempt.RollBack();
                            }
                            catch
                            {
                                if (mraAttempt.GetStatus() == TransactionStatus.Started)
                                    mraAttempt.RollBack();
                            }
                        }
                    }

                    FamilySymbol activeSymbol = isStirrup ? stirrupSym : mainSym;
                    if (activeSymbol == null) continue;

                    XYZ anchor = right * anchorU + up * anchorV + normal * viewPlaneD;
                    // For cross-section stirrups: pull tag head out 20mm on paper from beam edge
                    // and keep LeaderEndCondition.Attached.
                    double stirrupOutsetFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 20.0);
                    double effectiveHeadU = isStirrup
                        ? (isLeft ? (beamMinU - stirrupOutsetFt) : (beamMaxU + stirrupOutsetFt))
                        : headU;
                    XYZ head = right * effectiveHeadU + up * headV + normal * viewPlaneD;
                    XYZ elbow = isStirrup
                        ? (right * elbowU + up * anchorV + normal * viewPlaneD)
                        : (right * anchorU + up * headV + normal * viewPlaneD);
                    bool needsElbow = !isStirrup && Math.Abs(headV - anchorV) > UnitUtils.ConvertToInternalUnits(0.5, UnitTypeId.Millimeters);

                    var referenceCandidates = new List<Reference>();
                    try
                    {
                        var subRefs = rebar.GetSubelements()
                            .Select(sub => sub.GetReference())
                            .Where(r => r != null)
                            .ToList();
                        referenceCandidates.AddRange(subRefs);
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException) { }
                    referenceCandidates.Add(new Reference(rebar));

                    bool tagged = false;
                    Exception lastEx = null;
                    foreach (Reference candidateRef in referenceCandidates)
                    {
                        using (var tagAttempt = new SubTransaction(doc))
                        {
                            tagAttempt.Start();
                            try
                            {
                                IndependentTag tag = IndependentTag.Create(
                                    doc, activeSymbol.Id, view.Id, candidateRef, true, TagOrientation.Horizontal, head);
                                if (tag == null)
                                    throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
                                Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? candidateRef;
                                if (isStirrup)
                                {
                                    tag.HasLeader = true;
                                    if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Attached))
                                        tag.LeaderEndCondition = LeaderEndCondition.Attached;
                                    tag.TagHeadPosition = head;
                                    doc.Regenerate();
                                    tag.TagHeadPosition = head;
                                }
                                else if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                                {
                                    tag.HasLeader = true;
                                    tag.LeaderEndCondition = LeaderEndCondition.Free;
                                    tag.SetLeaderEnd(taggedRef, anchor);
                                    tag.TagHeadPosition = head;
                                    doc.Regenerate();
                                    if (needsElbow)
                                        tag.SetLeaderElbow(taggedRef, elbow);
                                    tag.SetLeaderEnd(taggedRef, anchor);
                                    tag.TagHeadPosition = head;
                                }
                                else
                                {
                                    tag.TagHeadPosition = head;
                                }
                                if (tagAttempt.Commit() == TransactionStatus.Committed)
                                {
                                    count++;
                                    tagged = true;
                                    break;
                                }
                            }
                            catch (Exception ex)
                            {
                                lastEx = ex;
                                if (tagAttempt.GetStatus() == TransactionStatus.Started)
                                    tagAttempt.RollBack();
                            }
                        }
                    }
                    if (!tagged && lastEx != null && warnings.Count < 8)
                    {
                        warnings.Add(view.Name + " (rebar " + rebar.Id.Value + "): " + lastEx.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                warnings.Add(view.Name + ": " + ex.Message);
            }
            return count;
        }

        /// <summary>
        /// Collects all structural framing segments belonging to the same continuous beam as <paramref name="beam"/>
        /// (compatible segments with the same non-empty Mark, or adjacent segments on the same axis),
        /// so continuous rebar hosted on one segment
        /// is included when documenting, tagging, or dimensioning any segment in that chain (e.g. dx2-1a).
        /// </summary>
        internal static HashSet<ElementId> CollectContinuousBeamIds(Document doc, FamilyInstance beam)
        {
            var ids = new HashSet<ElementId>();
            if (doc == null || beam == null) return ids;
            ids.Add(beam.Id);

            string targetMark = (beam.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "").Trim();
            Line baseLine = (beam.Location as LocationCurve)?.Curve as Line;
            XYZ baseDir = baseLine != null ? baseLine.Direction.Normalize() : null;
            XYZ baseMid = baseLine != null ? baseLine.Evaluate(0.5, true) : null;
            double perpTolFt = UnitUtils.ConvertToInternalUnits(350.0, UnitTypeId.Millimeters);
            double zTolFt = UnitUtils.ConvertToInternalUnits(150.0, UnitTypeId.Millimeters);
            double axisTolFt = UnitUtils.ConvertToInternalUnits(10.0, UnitTypeId.Millimeters);
            double jointGapFt = UnitUtils.ConvertToInternalUnits(600.0, UnitTypeId.Millimeters);

            var allBeams = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .Where(other => other.StructuralType == Autodesk.Revit.DB.Structure.StructuralType.Beam)
                .ToList();
            var alignedSpans = new List<(ElementId Id, double Start, double End)>();

            foreach (var other in allBeams)
            {
                if (other == null || other.Id == beam.Id) continue;
                bool matchedByMark = false;
                if (!string.IsNullOrEmpty(targetMark))
                {
                    string otherMark = (other.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "").Trim();
                    matchedByMark = string.Equals(targetMark, otherMark, StringComparison.OrdinalIgnoreCase);
                }

                Line oLine = (other.Location as LocationCurve)?.Curve as Line;
                if (baseLine != null && oLine != null)
                {
                    XYZ origin = baseLine.GetEndPoint(0);
                    XYZ first = oLine.GetEndPoint(0) - origin;
                    XYZ last = oLine.GetEndPoint(1) - origin;
                    if (first.CrossProduct(baseDir).GetLength() <= axisTolFt &&
                        last.CrossProduct(baseDir).GetLength() <= axisTolFt)
                    {
                        double a = first.DotProduct(baseDir);
                        double b = last.DotProduct(baseDir);
                        alignedSpans.Add((other.Id, Math.Min(a, b), Math.Max(a, b)));
                    }
                }

                if (matchedByMark)
                {
                    if (baseLine == null)
                    {
                        ids.Add(other.Id);
                        continue;
                    }
                    if (oLine == null) continue;
                    XYZ oDir = oLine.Direction.Normalize();
                    XYZ oMid = oLine.Evaluate(0.5, true);
                    if (Math.Abs(baseDir.DotProduct(oDir)) < 0.95) continue;
                    if (Math.Abs(oMid.Z - baseMid.Z) > zTolFt) continue;
                    XYZ diff = oMid - baseMid;
                    XYZ horizDiff = new XYZ(diff.X, diff.Y, 0);
                    XYZ horizDir = new XYZ(baseDir.X, baseDir.Y, 0);
                    if (horizDir.GetLength() > 1e-6)
                    {
                        horizDir = horizDir.Normalize();
                        double perp = Math.Abs(horizDiff.CrossProduct(horizDir).Z);
                        if (perp <= perpTolFt)
                            ids.Add(other.Id);
                    }
                }
            }

            // Admit adjacent collinear spans regardless of Mark, including chains of more than two.
            // Keep remote spans on the same infinite axis out unless connected through a joint.
            if (baseLine != null)
            {
                double start = 0;
                double end = baseLine.Length;
                bool extended;
                do
                {
                    extended = false;
                    foreach (var span in alignedSpans)
                    {
                        if (span.Start > end + jointGapFt || span.End < start - jointGapFt) continue;
                        ids.Add(span.Id);
                        if (span.Start >= start && span.End <= end) continue;
                        start = Math.Min(start, span.Start);
                        end = Math.Max(end, span.End);
                        extended = true;
                    }
                } while (extended);
            }
            return ids;
        }

        private static MultiReferenceAnnotationType FindCrossSectionMraType(Document doc, bool isLeft)
        {
            try
            {
                var all = new FilteredElementCollector(doc)
                    .OfClass(typeof(MultiReferenceAnnotationType))
                    .Cast<MultiReferenceAnnotationType>()
                    .ToList();
                if (all.Count == 0) return null;

                string sideSuffix = isLeft ? "-T" : "-P";
                var preferred = all.FirstOrDefault(t =>
                    t.Name.IndexOf("SL & DK", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.Name.IndexOf("A3", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.Name.EndsWith(sideSuffix, StringComparison.OrdinalIgnoreCase));
                if (preferred != null) return preferred;

                preferred = all.FirstOrDefault(t =>
                    t.Name.IndexOf("SL & DK", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.Name.EndsWith(sideSuffix, StringComparison.OrdinalIgnoreCase));
                if (preferred != null) return preferred;

                return all.FirstOrDefault(t => t.Name.IndexOf("MCN", StringComparison.OrdinalIgnoreCase) >= 0) ?? all[0];
            }
            catch { return null; }
        }

        private static ViewSection MakeSection(Document doc, ViewFamilyType type, XYZ origin, XYZ right, XYZ up,
            IList<XYZ> points, HashSet<string> names, string baseName, double margin, double? sliceHalfDepth = null)
        {
            XYZ x = right.Normalize(), y = up.Normalize(), z = x.CrossProduct(y).Normalize();
            Transform transform = Transform.Identity;
            transform.Origin = origin; transform.BasisX = x; transform.BasisY = y; transform.BasisZ = z;
            double minX = points.Min(p => (p - origin).DotProduct(x)) - margin;
            double maxX = points.Max(p => (p - origin).DotProduct(x)) + margin;
            double minY = points.Min(p => (p - origin).DotProduct(y)) - margin;
            double maxY = points.Max(p => (p - origin).DotProduct(y)) + margin;
            double minZ = sliceHalfDepth.HasValue ? -sliceHalfDepth.Value : points.Min(p => (p - origin).DotProduct(z)) - margin;
            double maxZ = sliceHalfDepth.HasValue ? sliceHalfDepth.Value : points.Max(p => (p - origin).DotProduct(z)) + margin;
            var crop = new BoundingBoxXYZ
            {
                Transform = transform,
                Min = new XYZ(minX, minY, minZ),
                Max = new XYZ(maxX, maxY, maxZ)
            };
            ViewSection view = type != null && type.ViewFamily == ViewFamily.Detail
                ? ViewSection.CreateDetail(doc, type.Id, crop)
                : ViewSection.CreateSection(doc, type.Id, crop);
            view.Name = UniqueName(SanitizeRevitName(baseName, "KStruct-Beam"), names);
            try { view.CropBoxActive = true; view.CropBoxVisible = false; }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Locked by default View Template */ }
            return view;
        }

        private static void PlaceViewsOnSheet(Document doc, ViewSheet sheet, CreatedBeamViews created, BeamDocumentationOptions options)
        {
            var views = created.AllViews;
            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            if (outline == null) throw new InvalidOperationException("Không đọc được khung khổ giấy của Sheet.");
            UV min = outline.Min, max = outline.Max;
            double width = max.U - min.U, height = max.V - min.V;
            if (width <= 1e-6 || height <= 1e-6) throw new InvalidOperationException("Khổ giấy Sheet không hợp lệ.");
            double targetWidth = width * (views.Count == 1 ? 0.72 : 0.55);
            double targetHeight = height * 0.60;
            foreach (ViewSection view in views.OfType<ViewSection>())
            {
                bool isLong = view.Id == created.LongitudinalView?.Id;
                int explicitScale = isLong ? options.DetailScale : options.SectionScale;
                if (explicitScale > 0)
                {
                    try { view.Scale = Math.Max(1, Math.Min(24000, explicitScale)); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                }
                else
                {
                    FitViewToSheet(view, targetWidth / views.Count, targetHeight);
                }
            }
            doc.Regenerate();
            var createdViewports = new List<Viewport>();
            double spacing = width / (views.Count + 1.0);
            for (int i = 0; i < views.Count; i++)
            {
                if (!Viewport.CanAddViewToSheet(doc, sheet.Id, views[i].Id))
                    throw new InvalidOperationException("View '" + views[i].Name + "' không thể đặt lên Sheet này.");
                XYZ center = new XYZ(min.U + spacing * (i + 1), min.V + height * 0.53, 0);
                Viewport vp = Viewport.Create(doc, sheet.Id, views[i].Id, center);
                bool isLong = views[i].Id == created.LongitudinalView?.Id;
                ElementType vpType = isLong ? options.DetailViewportType : options.SectionViewportType;
                if (isLong && vpType == null)
                {
                    var validIds = vp.GetValidTypes();
                    ElementId preferredId = validIds
                        .Select(id => doc.GetElement(id) as ElementType)
                        .FirstOrDefault(t => t != null &&
                            t.Name.IndexOf("BS - Tên view MB, MĐ", StringComparison.OrdinalIgnoreCase) >= 0)?.Id;
                    if (preferredId != null)
                        vpType = doc.GetElement(preferredId) as ElementType;
                }
                if (vpType != null)
                {
                    try { vp.ChangeTypeId(vpType.Id); }
                    catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                }
                createdViewports.Add(vp);
            }
            SDK_HD.KStruct.Core.Layout.TightSheetPacker.PackViewports(
                doc, sheet, createdViewports, preserveExistingTypes: true);
        }

        private static BeamDocumentationCatalog BuildCatalog(Document doc)
        {
            var sectionTypes = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .Where(x => x.ViewFamily == ViewFamily.Detail || x.ViewFamily == ViewFamily.Section)
                .OrderBy(x => x.ViewFamily == ViewFamily.Detail ? 0 : 1)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var titleBlocks = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .OrderBy(x => x.FamilyName).ThenBy(x => x.Name).ToList();
            var existingSheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .Where(x => !x.IsPlaceholder).OrderBy(x => x.SheetNumber).ToList();
            var spotTypes = new FilteredElementCollector(doc).OfClass(typeof(SpotDimensionType))
                .Cast<SpotDimensionType>()
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var dimTypes = new FilteredElementCollector(doc).OfClass(typeof(DimensionType))
                .Cast<DimensionType>().Where(x => x.StyleType == DimensionStyleType.Linear)
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var viewTemplates = new FilteredElementCollector(doc).OfClass(typeof(ViewSection))
                .Cast<ViewSection>().Where(x => x.IsTemplate)
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            // In Revit API, Viewport types do NOT have Category == OST_Viewports.
            // Prefer Viewport.GetValidTypes() from an existing Viewport, falling back to ElementType family "Viewport".
            var viewportTypeMap = new Dictionary<long, ElementType>();
            Viewport sampleVp = new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().FirstOrDefault();
            if (sampleVp != null)
            {
                foreach (ElementId tid in sampleVp.GetValidTypes())
                {
                    if (doc.GetElement(tid) is ElementType et)
                        viewportTypeMap[et.Id.Value] = et;
                }
            }
            if (viewportTypeMap.Count == 0)
            {
                foreach (ElementType et in new FilteredElementCollector(doc).OfClass(typeof(ElementType)).Cast<ElementType>())
                {
                    if (string.Equals(et.FamilyName, "Viewport", StringComparison.OrdinalIgnoreCase))
                        viewportTypeMap[et.Id.Value] = et;
                }
            }
            var viewportTypes = viewportTypeMap.Values
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var allDetails = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .OrderBy(x => x.FamilyName).ThenBy(x => x.Name).ToList();
            var breakLines = allDetails
                .Where(x => SDK_HD.KStruct.RevitPreview.RevitProjectBreakLineCatalog.IsBreakLineName(x.FamilyName) ||
                            SDK_HD.KStruct.RevitPreview.RevitProjectBreakLineCatalog.IsBreakLineName(x.Name))
                .ToList();
            var rebarTags = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .OrderBy(x => x.FamilyName).ThenBy(x => x.Name).ToList();
            var mraTypes = new FilteredElementCollector(doc).OfClass(typeof(MultiReferenceAnnotationType))
                .Cast<MultiReferenceAnnotationType>()
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            return new BeamDocumentationCatalog
            {
                SectionTypes = sectionTypes,
                TitleBlocks = titleBlocks,
                ExistingSheets = existingSheets,
                SpotElevationTypes = spotTypes,
                DimensionTypes = dimTypes,
                ViewTemplates = viewTemplates,
                ViewportTypes = viewportTypes,
                BreakLineFamilies = breakLines.Count > 0 ? breakLines : allDetails,
                RebarTagSymbols = rebarTags,
                MultiRebarTagTypes = mraTypes
            };
        }

        private static void ApplyViewSettings(ViewSection view, ViewSection template, int scale, List<string> warnings)
        {
            if (view == null) return;
            if (template != null)
            {
                try { view.ViewTemplateId = template.Id; }
                catch (Exception ex) { warnings?.Add(view.Name + " (View Template '" + template.Name + "'): " + ex.Message); }
            }
            if (scale > 0)
            {
                try { view.Scale = Math.Max(1, Math.Min(24000, scale)); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    if (template != null)
                        warnings?.Add(view.Name + ": tỷ lệ 1:" + scale + " đang bị khóa bởi View Template '" + template.Name + "'.");
                }
            }
        }

        private static string FormatViewName(string pattern, string mark, int index, long beamId, string fallback)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return fallback;
            return pattern
                .Replace("{Mark}", string.IsNullOrWhiteSpace(mark) ? beamId.ToString() : mark)
                .Replace("{Index}", index.ToString())
                .Replace("{BeamId}", beamId.ToString());
        }

        private static void FitViewToSheet(ViewSection view, double targetPaperWidth, double targetPaperHeight)
        {
            BoundingBoxXYZ crop = view.CropBox;
            if (crop == null || targetPaperWidth <= 0 || targetPaperHeight <= 0) return;
            double modelWidth = crop.Max.X - crop.Min.X;
            double modelHeight = crop.Max.Y - crop.Min.Y;
            if (modelWidth <= 0 && modelHeight <= 0) return;
            int scaleW = modelWidth > 0 ? (int)Math.Ceiling(modelWidth / targetPaperWidth) : 1;
            int scaleH = modelHeight > 0 ? (int)Math.Ceiling(modelHeight / targetPaperHeight) : 1;
            int targetScale = Math.Max(1, Math.Min(24000, Math.Max(scaleW, scaleH)));
            try { view.Scale = targetScale; }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Locked by View Template */ }
        }

        private static List<XYZ> BeamSolidVertices(FamilyInstance beam)
        {
            var pts = new List<XYZ>();
            try
            {
                GeometryElement ge = beam.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine });
                CollectVertices(ge, pts);
            }
            catch { }
            return pts;
        }

        private static void CollectVertices(GeometryElement geometry, List<XYZ> pts)
        {
            if (geometry == null) return;
            foreach (GeometryObject obj in geometry)
            {
                if (obj is Solid solid && solid.Volume > 1e-9)
                {
                    foreach (Face face in solid.Faces)
                    {
                        Mesh mesh = face.Triangulate();
                        if (mesh == null) continue;
                        foreach (XYZ v in mesh.Vertices) pts.Add(v);
                    }
                }
                else if (obj is GeometryInstance gi)
                    CollectVertices(gi.GetInstanceGeometry(), pts);
            }
        }

        private static List<XYZ> WorldCorners(BoundingBoxXYZ box)
        {
            Transform transform = box.Transform ?? Transform.Identity;
            var points = new List<XYZ>();
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++)
                points.Add(transform.OfPoint(new XYZ(x == 0 ? box.Min.X : box.Max.X,
                    y == 0 ? box.Min.Y : box.Max.Y, z == 0 ? box.Min.Z : box.Max.Z)));
            return points;
        }

        private static bool IsFraming(FamilyInstance beam) => beam.Category != null &&
            beam.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;

        private static string BeamMark(Element beam)
        {
            Parameter parameter = beam.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            return parameter == null || !parameter.HasValue || string.IsNullOrWhiteSpace(parameter.AsString())
                ? beam.Id.Value.ToString() : parameter.AsString().Trim();
        }

        private static readonly char[] RevitProhibitedChars = new[] { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };

        internal static string SanitizeRevitName(string raw, string fallback = "KStruct")
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            char[] chars = raw.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (char.IsControl(chars[i]) || Array.IndexOf(RevitProhibitedChars, chars[i]) >= 0)
                    chars[i] = '-';
            string cleaned = new string(chars).Trim();
            while (cleaned.Contains("  ")) cleaned = cleaned.Replace("  ", " ");
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

        private static string UniqueName(string baseName, HashSet<string> names)
        {
            if (!names.Contains(baseName)) return baseName;
            for (int i = 2; ; i++) { string candidate = baseName + " (" + i + ")"; if (!names.Contains(candidate)) return candidate; }
        }

        private static string UniqueSheetNumber(string baseNumber, HashSet<string> numbers)
        {
            string candidate = baseNumber;
            for (int i = 2; numbers.Contains(candidate); i++) candidate = baseNumber + "-" + i;
            return candidate;
        }
    }
}

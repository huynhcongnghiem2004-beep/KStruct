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
                var catalog = BuildCatalog(doc);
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
                                            double stirrupTagTopMm = (options.DetailTagOffsetAboveMm > 0 ? options.DetailTagOffsetAboveMm : 220) + 12.0 * Math.Max(1, options.DetailScale);
                                            DimensionBeamDetailCommand.CreateLengthDimension(
                                                doc, created.LongitudinalView, beam,
                                                options.DetailDimensionStyle, options.DetailBottomDimOffsetMm, options.DetailDimSpacingPaperMm,
                                                topOffsetModelMm: stirrupTagTopMm, addTopDims: true);
                                        }
                                        catch (Exception dimEx)
                                        {
                                            dimWarnings.Add(created.LongitudinalView.Name + ": " + dimEx.Message);
                                        }
                                        TryPlaceColumnBreakLines(doc, created.LongitudinalView, beam, options.DetailBreakLineFamily, dimWarnings);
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
                                        FamilySymbol longMainTag = options.DetailMainBarTagLeft ?? options.DetailMainBarTagRight ?? rebarTagSymbol;
                                        FamilySymbol longStirrupTag = options.DetailStirrupTagLeft ?? longMainTag;
                                        double longBelowMm = options.DetailTagOffsetBelowMm > 0 ? options.DetailTagOffsetBelowMm : 200;
                                        double longAboveMm = options.DetailTagOffsetAboveMm > 0 ? options.DetailTagOffsetAboveMm : 220;
                                        createdTagsCount += TryTagBeamLongitudinalRebar(doc, created.LongitudinalView, beam, longMainTag, longStirrupTag, longAboveMm, longBelowMm, tagWarnings);
                                    }
                                    if (options.SectionTagReinforcement)
                                    {
                                        FamilySymbol crossMainTag = options.SectionSingleBarTagLeft ?? options.SectionSingleBarTagRight ?? rebarTagSymbol;
                                        FamilySymbol crossStirrupTag = options.SectionStirrupTagLeft ?? options.SectionStirrupTagRight ?? crossMainTag;
                                        double crossOffsetMm = Math.Max(4.0, Math.Min(12.0, options.SectionTagOffsetMm / Math.Max(1, options.SectionScale)));
                                        double crossGapMm = Math.Max(5.0, options.SectionTagRowGapPaperMm + 3.0);
                                        foreach (ViewSection crossView in created.CrossViews)
                                        {
                                            createdTagsCount += TryTagBeamRebar(doc, crossView, beam, crossMainTag, crossStirrupTag, crossOffsetMm, crossGapMm, tagWarnings);
                                        }
                                    }
                                }
                                if (options.SectionSpotElevations && options.SpotElevationStyle != null)
                                {
                                    if (created.LongitudinalView != null)
                                        TryPlaceBeamSpotElevation(doc, created.LongitudinalView, beam, options.SpotElevationStyle, dimWarnings);
                                    foreach (ViewSection crossView in created.CrossViews)
                                        TryPlaceBeamSpotElevation(doc, crossView, beam, options.SpotElevationStyle, dimWarnings);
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
            public double StationFeet { get; set; }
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
            List<XYZ> corners = BeamSolidVertices(beam);
            if (corners.Count == 0) corners = WorldCorners(box);
            double margin = UnitUtils.ConvertToInternalUnits(300, UnitTypeId.Millimeters);
            var created = new CreatedBeamViews();
            string beamMark = BeamMark(beam);
            if (options.CreateLongitudinal)
            {
                string longBase = FormatViewName(options.DetailViewName, beamMark, 1, beam.Id.Value, "KStruct - DD " + beam.Id.Value + " - Doc");
                ViewSection longView = MakeSection(doc, options.DetailSectionType ?? options.SectionType, center, projected, XYZ.BasisZ,
                    corners, names, longBase, margin);
                ApplyViewSettings(longView, options.DetailViewTemplate, options.DetailScale, warnings);
                created.LongitudinalView = longView;
                created.AllViews.Add(longView);
            }
            if (options.CreateCross)
            {
                // Synchronize cross-section cuts with the Beam Rebar review table:
                // 3 cuts per span (0.12, 0.50, 0.88), grouping identical reinforcement quantities (MC-1, MC-2, ...).
                List<BeamCrossCutSpec> cuts = ComputeBeamCrossSectionCuts(doc, beam, axis, direction);
                double sliceHalfDepth = UnitUtils.ConvertToInternalUnits(150, UnitTypeId.Millimeters);
                foreach (BeamCrossCutSpec cut in cuts)
                {
                    XYZ cutOrigin = startPt + direction * cut.StationFeet + XYZ.BasisZ * elevShift;
                    string fallbackName = "KStruct - DD " + beam.Id.Value + " - " + cut.Label;
                    string crossBase = FormatViewName(options.SectionViewName, beamMark, cut.Index, beam.Id.Value, fallbackName);
                    if (cuts.Count > 1 && string.Equals(options.SectionViewName?.Contains("{Index}"), false))
                        crossBase += " (" + cut.Label + ")";
                    ViewSection crossView = MakeSection(doc, options.SectionViewType ?? options.SectionType, cutOrigin, sectionRight, sectionUp,
                        corners, names, crossBase, margin, sliceHalfDepth);
                    ApplyViewSettings(crossView, options.SectionViewTemplate, options.SectionScale, warnings);
                    created.CrossViews.Add(crossView);
                    created.AllViews.Add(crossView);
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
            var rebars = new FilteredElementCollector(doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .Where(r => r.GetHostId() == beam.Id)
                .ToList();

            // Project each hosted rebar onto the beam axis [minS, maxS] in internal feet.
            var rebarIntervals = new List<Tuple<string, double, double>>();
            foreach (var r in rebars)
            {
                BoundingBoxXYZ rb = r.get_BoundingBox(null);
                if (rb == null) continue;
                var corners = WorldCorners(rb);
                double minS = corners.Min(c => (c - startPt).DotProduct(direction));
                double maxS = corners.Max(c => (c - startPt).DotProduct(direction));
                string barKey = r.GetTypeId().Value + "|" + (int)r.LayoutRule + "|" + r.Quantity;
                rebarIntervals.Add(Tuple.Create(barKey, minS, maxS));
            }

            // Detect intermediate column/foundation support stations to match multi-span review cuts.
            var supportNodes = new List<double> { 0.0, beamLength };
            BoundingBoxXYZ beamBox = beam.get_BoundingBox(null);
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

            if (rebarIntervals.Count == 0)
            {
                return new List<BeamCrossCutSpec>
                {
                    new BeamCrossCutSpec { Index = 1, Label = "MC-1", StationFeet = beamLength * 0.5 }
                };
            }

            var result = new List<BeamCrossCutSpec>();
            var labelsByKey = new Dictionary<string, string>(StringComparer.Ordinal);
            double[] fractions = { 0.12, 0.50, 0.88 };
            for (int i = 0; i < supportNodes.Count - 1; i++)
            {
                double s0 = supportNodes[i];
                double s1 = supportNodes[i + 1];
                foreach (double frac in fractions)
                {
                    double station = s0 + (s1 - s0) * frac;
                    var crossingKeys = rebarIntervals
                        .Where(x => x.Item2 <= station && x.Item3 >= station)
                        .GroupBy(x => x.Item1)
                        .OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => g.Key + "=" + g.Count());
                    string qtyKey = string.Join("|", crossingKeys);
                    if (!labelsByKey.ContainsKey(qtyKey))
                    {
                        int idx = labelsByKey.Count + 1;
                        string label = "MC-" + idx;
                        labelsByKey[qtyKey] = label;
                        result.Add(new BeamCrossCutSpec { Index = idx, Label = label, StationFeet = station });
                    }
                }
            }

            if (result.Count == 0)
            {
                result.Add(new BeamCrossCutSpec { Index = 1, Label = "MC-1", StationFeet = beamLength * 0.5 });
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

        // 3-tier longitudinal tag layout matching sample drawing DLX-1..3:
        // Stirrups high above top face, top main bars above top face, bottom main bars below bottom face.
        private static int TryTagBeamLongitudinalRebar(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol mainTagSymbol, FamilySymbol stirrupTagSymbol, double aboveModelMm, double belowModelMm, List<string> warnings)
        {
            int count = 0;
            try
            {
                var rebars = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                    .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                    .Where(r => r.GetHostId() == beam.Id)
                    .Take(16)
                    .ToList();
                if (rebars.Count == 0) return 0;

                XYZ right = view.RightDirection.Normalize();
                XYZ up = view.UpDirection.Normalize();
                BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                if (bb == null) return 0;
                var beamPts = WorldCorners(bb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                double topV = beamPts.Max(p => p.DotProduct(up));
                double botV = beamPts.Min(p => p.DotProduct(up));
                double midV = (topV + botV) * 0.5;
                // Reuse exact measured column section tag spacing constants (V3CompactTagPolicy)
                double colUpperEdgeFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.UpperEdgeOffsetPaperMm);
                double colLowerEdgeFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.LowerEdgeOffsetPaperMm);
                double upperRowGapFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.UpperRowSpacingPaperMm);
                double lowerRowGapFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.LowerRowSpacingPaperMm);
                double mainLegFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.HeadOffsetPaperMm);
                double aboveFt = Math.Max(colUpperEdgeFt, aboveModelMm > 0 ? UnitUtils.ConvertToInternalUnits(aboveModelMm, UnitTypeId.Millimeters) : 0);
                double belowFt = Math.Max(colLowerEdgeFt, belowModelMm > 0 ? UnitUtils.ConvertToInternalUnits(belowModelMm, UnitTypeId.Millimeters) : 0);

                var topMain = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, XYZ>>();
                var botMain = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, XYZ>>();
                var stirrups = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, XYZ>>();

                // Collect intersecting column X ranges so top rebar tags stay cleanly outside column supports.
                var colSupportRanges = new List<Tuple<double, double>>();
                double colClearFt = UnitUtils.ConvertToInternalUnits(4.0 * Math.Max(1, view.Scale), UnitTypeId.Millimeters);
                double colPadFt = UnitUtils.ConvertToInternalUnits(20.0, UnitTypeId.Millimeters);
                foreach (Element col in new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_StructuralColumns)
                    .WhereElementIsNotElementType())
                {
                    BoundingBoxXYZ cb = col.get_BoundingBox(view);
                    if (cb == null) continue;
                    var cPts = WorldCorners(cb).Select(p => global::KStruct.Core.RebarTagPlacement.ProjectToView(view, p)).ToList();
                    double cMin = cPts.Min(p => p.DotProduct(right));
                    double cMax = cPts.Max(p => p.DotProduct(right));
                    if (cMax > cMin) colSupportRanges.Add(Tuple.Create(cMin, cMax));
                }

                XYZ PushOutsideColumns(XYZ pt)
                {
                    double u = pt.DotProduct(right);
                    double origU = u;
                    foreach (var cr in colSupportRanges)
                    {
                        double hu = u + mainLegFt;
                        bool anchorIn = u >= cr.Item1 - colPadFt && u <= cr.Item2 + colPadFt;
                        bool headIn = hu >= cr.Item1 - colPadFt && hu <= cr.Item2 + colPadFt;
                        bool spans = u <= cr.Item1 && hu >= cr.Item2;
                        if (anchorIn || headIn || spans)
                            u = cr.Item2 + colClearFt;
                    }
                    return Math.Abs(u - origU) > 1e-6 ? pt + right * (u - origU) : pt;
                }

                foreach (var r in rebars)
                {
                    BoundingBoxXYZ rb = r.get_BoundingBox(view) ?? r.get_BoundingBox(null);
                    if (rb == null) continue;
                    XYZ anchor = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, (rb.Min + rb.Max) * 0.5);
                    if (IsStirrupRebar(doc, r)) stirrups.Add(Tuple.Create(r, anchor));
                    else if (anchor.DotProduct(up) >= midV) topMain.Add(Tuple.Create(r, PushOutsideColumns(anchor)));
                    else botMain.Add(Tuple.Create(r, anchor));
                }

                // Order left-to-right within each tier and stagger vertically using V3CompactTagPolicy row spacing.
                // Main longitudinal bars reuse the Column Section rule: Free-End 90° L leader
                // (vertical leg anchor -> elbow straight up/down, horizontal leg elbow -> head RIGHT by HeadOffsetPaperMm).
                int PlaceTier(List<Tuple<Autodesk.Revit.DB.Structure.Rebar, XYZ>> tier, FamilySymbol sym, double baseV, double stepSign, double tierRowGapFt, bool addLeader = true)
                {
                    if (sym != null && !sym.IsActive) { sym.Activate(); doc.Regenerate(); }
                    int placed = 0;
                    var ordered = tier.OrderBy(t => t.Item2.DotProduct(right)).ToList();
                    double prevU = double.MinValue;
                    int row = 0;
                    double minHorizGapFt = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, ColumnRebarPro.V3.V3CompactTagPolicy.HeadOffsetPaperMm + 4.0);
                    foreach (var item in ordered)
                    {
                        double u = item.Item2.DotProduct(right);
                        if (prevU > double.MinValue && Math.Abs(u - prevU) < minHorizGapFt) row++;
                        else row = 0;
                        prevU = u;
                        double headV = baseV + stepSign * row * tierRowGapFt;
                        XYZ head = item.Item2 + up * (headV - item.Item2.DotProduct(up));
                        if (addLeader)
                            head += right * mainLegFt;
                        if (TryCreateRebarTagWithSubelementFallback(doc, view, item.Item1, sym, item.Item2, head, warnings, addLeader))
                            placed++;
                    }
                    return placed;
                }

                count += PlaceTier(topMain, mainTagSymbol, topV + aboveFt, 1.0, upperRowGapFt, addLeader: true);
                count += PlaceTier(stirrups, stirrupTagSymbol ?? mainTagSymbol, topV + aboveFt + upperRowGapFt * 2.2, 1.0, upperRowGapFt, addLeader: false);
                count += PlaceTier(botMain, mainTagSymbol, botV - belowFt, -1.0, lowerRowGapFt, addLeader: true);
            }
            catch (Exception ex)
            {
                warnings.Add(view.Name + ": " + ex.Message);
            }
            return count;
        }

        private static bool IsStirrupRebar(Document doc, Autodesk.Revit.DB.Structure.Rebar rebar)
        {
            try
            {
                var shape = doc.GetElement(rebar.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                if (shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie)
                    return true;
                return rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.MaximumSpacing;
            }
            catch { return false; }
        }

        private static bool TryCreateRebarTagWithSubelementFallback(Document doc, ViewSection view,
            Autodesk.Revit.DB.Structure.Rebar rebar, FamilySymbol symbol, XYZ anchor, XYZ head, List<string> warnings, bool addLeader = true)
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
                            doc, symbol.Id, view.Id, candidateRef, addLeader, TagOrientation.Horizontal, anchor);
                        if (tag == null)
                            throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
                        Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? candidateRef;
                        if (addLeader && tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                            global::KStruct.Core.RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, taggedRef, anchor, head);
                        else
                        {
                            tag.HasLeader = addLeader;
                            tag.TagHeadPosition = head;
                        }
                        if (tagAttempt.Commit() == TransactionStatus.Committed)
                            return true;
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
            return false;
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
                    var opts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
                    GeometryElement ge = beam.get_Geometry(opts);
                    PlanarFace topFace = null;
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
                                    if (f is PlanarFace pf && pf.Reference != null && tr.OfVector(pf.FaceNormal).Normalize().DotProduct(up) > 0.95)
                                    {
                                        double val = tr.OfPoint(pf.Origin).DotProduct(up);
                                        if (val > bestUp) { bestUp = val; topFace = pf; }
                                    }
                                }
                            }
                        }
                    }
                    if (ge != null) FindTop(ge, Transform.Identity);
                    if (topFace == null) { sub.RollBack(); return; }

                    BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                    XYZ origin = topFace.Origin;
                    if (bb != null)
                    {
                        var pts = WorldCorners(bb);
                        double minU = pts.Min(p => p.DotProduct(right));
                        double maxU = pts.Max(p => p.DotProduct(right));
                        double topV = pts.Max(p => p.DotProduct(up));
                        // Place spot elevation near left-mid span clear of first top bar tag over support
                        double sampleU = minU + (maxU - minU) * 0.14;
                        XYZ candidate = right * sampleU + up * topV + view.ViewDirection.Normalize() * view.Origin.DotProduct(view.ViewDirection.Normalize());
                        IntersectionResult proj = topFace.Project(candidate);
                        if (proj != null && proj.XYZPoint != null)
                            origin = proj.XYZPoint;
                    }
                    double lift = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 9.5);
                    XYZ bend = origin + up * lift + right * global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 4.0);
                    XYZ end = bend + right * global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, 8.0);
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

        private static void TryPlaceColumnBreakLines(Document doc, ViewSection view, FamilyInstance beam,
            FamilySymbol preferredBreakLine, List<string> warnings)
        {
            if (view == null || beam == null) return;
            FamilySymbol blSym = preferredBreakLine;
            if (blSym == null || blSym.Family.FamilyPlacementType != FamilyPlacementType.CurveBasedDetail)
            {
                string scaleToken = "1-" + Math.Max(1, view.Scale);
                var candidates = new FilteredElementCollector(doc)
                    .OfClass(typeof(FamilySymbol))
                    .Cast<FamilySymbol>()
                    .Where(fs => fs.Family.FamilyPlacementType == FamilyPlacementType.CurveBasedDetail &&
                                 SDK_HD.KStruct.RevitPreview.RevitProjectBreakLineCatalog.IsBreakLineName(fs.FamilyName + " " + fs.Name))
                    .ToList();
                blSym = candidates.FirstOrDefault(x => x.Name.Contains(scaleToken))
                    ?? candidates.FirstOrDefault();
            }
            if (blSym == null) return;

            using (var sub = new SubTransaction(doc))
            {
                sub.Start();
                try
                {
                    if (!blSym.IsActive) { blSym.Activate(); doc.Regenerate(); }
                    XYZ right = view.RightDirection.Normalize();
                    XYZ up = view.UpDirection.Normalize();
                    XYZ vOrigin = view.Origin;
                    BoundingBoxXYZ beamBb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                    if (beamBb == null) { sub.RollBack(); return; }
                    var beamPts = WorldCorners(beamBb);
                    double beamTopV = beamPts.Max(p => (p - vOrigin).DotProduct(up));
                    double beamBotV = beamPts.Min(p => (p - vOrigin).DotProduct(up));
                    double cropTopV = view.CropBox.Max.Y;
                    double cropBotV = view.CropBox.Min.Y;
                    double overhang = UnitUtils.ConvertToInternalUnits(80.0, UnitTypeId.Millimeters);

                    var cols = new FilteredElementCollector(doc, view.Id)
                        .OfCategory(BuiltInCategory.OST_StructuralColumns)
                        .WhereElementIsNotElementType()
                        .ToList();
                    foreach (Element col in cols)
                    {
                        BoundingBoxXYZ cb = col.get_BoundingBox(view);
                        if (cb == null) continue;
                        var pts = WorldCorners(cb);
                        double minU = pts.Min(p => (p - vOrigin).DotProduct(right));
                        double maxU = pts.Max(p => (p - vOrigin).DotProduct(right));
                        double minV = pts.Min(p => (p - vOrigin).DotProduct(up));
                        double maxV = pts.Max(p => (p - vOrigin).DotProduct(up));
                        if (maxU - minU < doc.Application.ShortCurveTolerance) continue;

                        // Bottom breakline only if column continues below beam bottom
                        if (minV < beamBotV - overhang)
                        {
                            XYZ p1 = vOrigin + right * (minU - overhang) + up * cropBotV;
                            XYZ p2 = vOrigin + right * (maxU + overhang) + up * cropBotV;
                            doc.Create.NewFamilyInstance(Line.CreateBound(p1, p2), blSym, view);
                        }
                        // Top breakline only if column continues above beam top
                        if (maxV > beamTopV + overhang)
                        {
                            XYZ p1 = vOrigin + right * (maxU + overhang) + up * cropTopV;
                            XYZ p2 = vOrigin + right * (minU - overhang) + up * cropTopV;
                            doc.Create.NewFamilyInstance(Line.CreateBound(p1, p2), blSym, view);
                        }
                    }
                    sub.Commit();
                }
                catch (Exception ex)
                {
                    if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    if (warnings.Count < 8) warnings.Add(view.Name + " (BreakLine): " + ex.Message);
                }
            }
        }

        private static int TryTagBeamRebar(Document doc, ViewSection view, FamilyInstance beam, FamilySymbol mainTagSymbol, FamilySymbol stirrupTagSymbol, double offsetPaperMm, double minGapPaperMm, List<string> warnings)
        {
            int count = 0;
            try
            {
                var rebars = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                    .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                    .Where(r => r.GetHostId() == beam.Id)
                    .Take(12)
                    .ToList();
                if (rebars.Count == 0) return 0;

                // Reuse the exact same Free-End 90° L-leader layout policy as Columns & Footings.
                XYZ right = view.RightDirection.Normalize();
                XYZ up = view.UpDirection.Normalize();
                BoundingBoxXYZ beamBox = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                double minU = double.MaxValue, maxU = double.MinValue;
                if (beamBox != null)
                {
                    foreach (XYZ corner in WorldCorners(beamBox))
                    {
                        double cu = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, corner).DotProduct(right);
                        minU = Math.Min(minU, cu);
                        maxU = Math.Max(maxU, cu);
                    }
                }

                var items = new List<Tuple<Autodesk.Revit.DB.Structure.Rebar, XYZ, global::KStruct.Core.RebarTagAnchor2D>>();
                foreach (var rebar in rebars)
                {
                    BoundingBoxXYZ rb = rebar.get_BoundingBox(view) ?? rebar.get_BoundingBox(null);
                    if (rb == null) continue;
                    XYZ anchor = global::KStruct.Core.RebarTagPlacement.ProjectToView(view, (rb.Min + rb.Max) * 0.5);
                    double au = anchor.DotProduct(right);
                    double av = anchor.DotProduct(up);
                    if (au < minU) minU = au;
                    if (au > maxU) maxU = au;
                    items.Add(Tuple.Create(rebar, anchor, new global::KStruct.Core.RebarTagAnchor2D
                    {
                        Key = rebar.Id.Value.ToString(),
                        U = au,
                        V = av
                    }));
                }
                if (items.Count == 0) return 0;
                if (maxU <= minU) maxU = minU + UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);

                // Match Column V3CompactTagPolicy measured paper-space dimensions (MC-2-2, scale 1:25).
                double colHeadOffsetPaperMm = Math.Max(offsetPaperMm, ColumnRebarPro.V3.V3CompactTagPolicy.HeadOffsetPaperMm);
                double colRowSpacingPaperMm = Math.Max(minGapPaperMm, Math.Max(
                    ColumnRebarPro.V3.V3CompactTagPolicy.UpperRowSpacingPaperMm,
                    ColumnRebarPro.V3.V3CompactTagPolicy.LowerRowSpacingPaperMm));
                double paperOffset = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, colHeadOffsetPaperMm);
                double paperSpacing = global::KStruct.Core.RebarTagPlacement.PaperMillimetres(view, colRowSpacingPaperMm);
                var layouts = global::KStruct.Core.RebarTagLayoutPolicy.Create(
                    items.Select(x => x.Item3), minU, maxU, paperOffset, paperSpacing, global::KStruct.Core.RebarTagSideMode.Auto);

                for (int i = 0; i < items.Count; i++)
                {
                    var rebar = items[i].Item1;
                    bool isStirrup = rebar.LayoutRule != Autodesk.Revit.DB.Structure.RebarLayoutRule.Single &&
                                     rebar.GetTypeId() != ElementId.InvalidElementId;
                    FamilySymbol activeSymbol = mainTagSymbol;
                    try
                    {
                        var shape = doc.GetElement(rebar.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                        if (shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie && stirrupTagSymbol != null)
                            activeSymbol = stirrupTagSymbol;
                        else if (isStirrup && stirrupTagSymbol != null &&
                                 rebar.get_Parameter(BuiltInParameter.REBAR_ELEM_BAR_SPACING) != null &&
                                 rebar.LayoutRule == Autodesk.Revit.DB.Structure.RebarLayoutRule.MaximumSpacing)
                            activeSymbol = stirrupTagSymbol;
                    }
                    catch { }
                    if (activeSymbol != null && !activeSymbol.IsActive) { activeSymbol.Activate(); doc.Regenerate(); }
                    XYZ anchor = items[i].Item2;
                    var layout = layouts[i];
                    XYZ head = anchor + right * (layout.HeadU - layout.AnchorU) + up * (layout.HeadV - layout.AnchorV);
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
                                    doc, activeSymbol.Id, view.Id, candidateRef, true, TagOrientation.Horizontal, anchor);
                                if (tag == null)
                                    throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
                                Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? candidateRef;
                                if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                                    global::KStruct.Core.RebarTagPlacement.ApplyHorizontalFreeEnd(doc, view, tag, taggedRef, anchor, head);
                                else
                                    tag.TagHeadPosition = head;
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
            ViewSection view = type.ViewFamily == ViewFamily.Detail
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
                if (vpType != null)
                {
                    try { vp.ChangeTypeId(vpType.Id); }
                    catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                }
                createdViewports.Add(vp);
            }
            SDK_HD.KStruct.Core.Layout.TightSheetPacker.PackViewports(doc, sheet, createdViewports);
        }

        private static BeamDocumentationCatalog BuildCatalog(Document doc)
        {
            var sectionTypes = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .Where(x => x.ViewFamily == ViewFamily.Detail || x.ViewFamily == ViewFamily.Section)
                .OrderBy(x => x.ViewFamily == ViewFamily.Detail ? 0 : 1)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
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
            var viewTemplates = new FilteredElementCollector(doc).OfClass(typeof(View))
                .Cast<View>().Where(x => x.IsTemplate && (x.ViewType == ViewType.Detail || x.ViewType == ViewType.Section))
                .OrderBy(x => x.ViewType == ViewType.Detail ? 0 : 1)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var viewportTypes = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Viewports)
                .WhereElementIsElementType().Cast<ElementType>()
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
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

        private static void ApplyViewSettings(ViewSection view, View template, int scale, List<string> warnings)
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

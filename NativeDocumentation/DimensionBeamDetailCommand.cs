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
    public sealed class DimensionBeamDetailCommand : IExternalCommand
    {
        private sealed class BeamFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) => element is FamilyInstance fi &&
                fi.Category != null && fi.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        private sealed class FaceEnd
        {
            public Reference Reference;
            public XYZ Point;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly) return Result.Cancelled;
            Document doc = ui.Document;
            View view = ui.ActiveView;
            if (view == null) return Result.Cancelled;
            try
            {
                List<FamilyInstance> beams = ui.Selection.GetElementIds().Select(doc.GetElement)
                    .OfType<FamilyInstance>().Where(IsFraming).Distinct().ToList();
                if (beams.Count == 0)
                {
                    IList<Reference> picked = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(),
                        "Chọn dầm cần ghi kích thước chiều dài trong view dọc");
                    beams = picked.Select(doc.GetElement).OfType<FamilyInstance>().Where(IsFraming).Distinct().ToList();
                }
                if (beams.Count == 0) return Result.Cancelled;
                if (view.IsTemplate || (view.ViewType != ViewType.Section && view.ViewType != ViewType.Elevation &&
                    view.ViewType != ViewType.Detail && view.ViewType != ViewType.FloorPlan &&
                    view.ViewType != ViewType.EngineeringPlan && view.ViewType != ViewType.CeilingPlan))
                    throw new InvalidOperationException("View hiện tại không hỗ trợ đặt kích thước dọc dầm.");

                int created = 0;
                var skipped = new List<string>();
                using (Transaction tx = new Transaction(doc, "KStruct - Dim chi tiết dầm"))
                {
                    tx.Start();
                    foreach (FamilyInstance beam in beams)
                    {
                        using (SubTransaction sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                int count = CreateLengthDimension(doc, view, beam);
                                if (count == 0) throw new InvalidOperationException("Không tìm được hai mặt đầu dầm phù hợp với view.");
                                if (sub.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận kích thước.");
                                created += count;
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                skipped.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (created == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Dim chi tiết dầm", "Không tạo được kích thước nào. Mở view đứng dọc theo dầm rồi chạy lại.\n" + string.Join("\n", skipped.Take(8)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận các kích thước mới.");
                }

                string report = "Đã tạo " + created + " kích thước chiều dài cho " + beams.Count + " dầm.";
                if (skipped.Count > 0) report += "\nBỏ qua " + skipped.Count + " dầm:\n" + string.Join("\n", skipped.Take(8));
                TaskDialog.Show("KStruct - Dim chi tiết dầm", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Dim chi tiết dầm", ex.Message);
                return Result.Failed;
            }
        }

        internal static int CreateLengthDimension(Document doc, View view, FamilyInstance beam,
            DimensionType dimType = null, double? bottomOffsetModelMm = null, double? dimSpacingPaperMm = null,
            double? topOffsetModelMm = null)
        {
            LocationCurve location = beam.Location as LocationCurve;
            Line axis = location?.Curve as Line;
            if (axis == null) throw new InvalidOperationException("Chỉ hỗ trợ dầm có trục thẳng.");
            XYZ beamAxis = axis.Direction.Normalize();
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            if (Math.Abs(beamAxis.DotProduct(right)) < 0.90)
                throw new InvalidOperationException("Hướng nhìn chưa song song với trục dầm.");

            var ends = new List<FaceEnd>();
            var vFaces = new List<FaceEnd>();
            // Revit API throws InvalidOperationException if both DetailLevel and View are set on Options.
            var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
            GeometryElement geometry = beam.get_Geometry(options);
            if (geometry != null)
            {
                CollectEndFaces(geometry, Transform.Identity, right, ends);
                CollectEndFaces(geometry, Transform.Identity, up, vFaces);
            }
            // Fallback without View filter if view-scoped geometry omits end faces.
            if (ends.Count < 2)
            {
                var fallbackOpts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine };
                GeometryElement g2 = beam.get_Geometry(fallbackOpts);
                if (g2 != null)
                {
                    CollectEndFaces(g2, Transform.Identity, right, ends);
                    if (vFaces.Count < 2) CollectEndFaces(g2, Transform.Identity, up, vFaces);
                }
            }
            // Collect intersecting column/foundation support faces BEFORE checking ends.Count < 2:
            // joined beams often omit one or both end faces from their own Solid geometry.
            var supportFaces = CollectIntersectingColumnFaces(doc, view, beam, right);
            var gridRefs = CollectVerticalGridReferences(doc, view, beam, right);

            var allHorizontalFaces = new List<FaceEnd>();
            allHorizontalFaces.AddRange(ends);
            allHorizontalFaces.AddRange(supportFaces);

            XYZ origin = view.Origin;
            double scale = Math.Max(1, view.Scale);
            double dedupTol = Math.Max(doc.Application.ShortCurveTolerance * 5, UnitUtils.ConvertToInternalUnits(10.0, UnitTypeId.Millimeters));

            List<FaceEnd> Deduplicate(IEnumerable<FaceEnd> items)
            {
                return items
                    .Where(x => x != null && x.Reference != null && x.Point != null)
                    .OrderBy(x => (x.Point - origin).DotProduct(right))
                    .Aggregate(new List<FaceEnd>(), (acc, item) =>
                    {
                        double u = (item.Point - origin).DotProduct(right);
                        if (acc.Count == 0 || Math.Abs(u - (acc[acc.Count - 1].Point - origin).DotProduct(right)) > dedupTol)
                            acc.Add(item);
                        return acc;
                    });
            }

            var dedupAll = Deduplicate(allHorizontalFaces);
            var dedupGrids = Deduplicate(gridRefs);

            // Prefer reliable vertical Grid references when fewer than 2 solid faces are found.
            if (dedupAll.Count < 2 && dedupGrids.Count < 2) return 0;

            double min = dedupAll.Count >= 2
                ? (dedupAll[0].Point - origin).DotProduct(right)
                : (dedupGrids[0].Point - origin).DotProduct(right);
            double max = dedupAll.Count >= 2
                ? (dedupAll[dedupAll.Count - 1].Point - origin).DotProduct(right)
                : (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right);
            if (dedupGrids.Count >= 2)
            {
                min = Math.Min(min, (dedupGrids[0].Point - origin).DotProduct(right));
                max = Math.Max(max, (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right));
            }
            if (max - min < doc.Application.ShortCurveTolerance) return 0;

            double low = vFaces.Count >= 2
                ? vFaces.Min(x => (x.Point - origin).DotProduct(up))
                : (ends.Count > 0 ? ends.Min(x => (x.Point - origin).DotProduct(up)) : 0.0);
            double high = vFaces.Count >= 2 ? vFaces.Max(x => (x.Point - origin).DotProduct(up)) : low;
            if (vFaces.Count < 2)
            {
                BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
                if (bb != null)
                {
                    low = (bb.Min - origin).DotProduct(up);
                    high = (bb.Max - origin).DotProduct(up);
                }
            }

            double baseOffset = bottomOffsetModelMm.HasValue && bottomOffsetModelMm.Value > 0
                ? UnitUtils.ConvertToInternalUnits(bottomOffsetModelMm.Value, UnitTypeId.Millimeters)
                : UnitUtils.ConvertToInternalUnits(10.0 * scale, UnitTypeId.Millimeters);
            double dimGap = UnitUtils.ConvertToInternalUnits(Math.Max(5.0, dimSpacingPaperMm ?? 6.0) * scale, UnitTypeId.Millimeters);

            // Disable Annotation Crop so top/bottom dimension chains outside the tight crop box remain visible.
            try
            {
                Parameter ac = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if (ac != null && !ac.IsReadOnly && ac.AsInteger() != 0)
                    ac.Set(0);
            }
            catch { }

            GraphicsStyle invisibleStyle = FindInvisibleLineStyle(doc);

            int created = 0;
            var errors = new List<string>();
            Dimension TryCreateDim(Line dimLine, ReferenceArray refs, string label)
            {
                if (refs == null || refs.Size < 2) return null;
                Dimension dim = null;
                if (dimType != null)
                {
                    try
                    {
                        dim = doc.Create.NewDimension(view, dimLine, refs, dimType);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(label + " (style '" + dimType.Name + "'): " + ex.Message);
                    }
                }
                if (dim == null)
                {
                    try
                    {
                        dim = doc.Create.NewDimension(view, dimLine, refs);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(label + ": " + ex.Message);
                    }
                }
                if (dim != null) created++;
                return dim;
            }

            Reference MakeVerticalAnchorRef(double u, double vCenter)
            {
                double halfLen = UnitUtils.ConvertToInternalUnits(1.0 * scale, UnitTypeId.Millimeters);
                XYZ p0 = origin + right * u + up * (vCenter - halfLen);
                XYZ p1 = origin + right * u + up * (vCenter + halfLen);
                DetailCurve dc = doc.Create.NewDetailCurve(view, Line.CreateBound(p0, p1));
                if (dc != null && invisibleStyle != null)
                {
                    try { dc.LineStyle = invisibleStyle; } catch { }
                }
                return dc?.GeometryCurve?.Reference;
            }

            // Use Grid references directly for exact grid stations; use invisible anchor detail lines for rebar ends.
            double beamU0 = min;
            double beamU1 = max;
            BoundingBoxXYZ beamViewBox = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
            if (beamViewBox != null)
            {
                double bu0 = (beamViewBox.Min - origin).DotProduct(right);
                double bu1 = (beamViewBox.Max - origin).DotProduct(right);
                beamU0 = Math.Min(bu0, bu1);
                beamU1 = Math.Max(bu0, bu1);
                min = Math.Min(min, beamU0);
                max = Math.Max(max, beamU1);
            }

            List<double> DeduplicateU(IEnumerable<double> values, double tolFt)
            {
                var sorted = values.Where(v => !double.IsNaN(v) && !double.IsInfinity(v)).OrderBy(v => v).ToList();
                var outList = new List<double>();
                foreach (double v in sorted)
                {
                    if (outList.Count == 0 || v - outList[outList.Count - 1] > tolFt)
                        outList.Add(v);
                }
                return outList;
            }

            double mergeTolFt = UnitUtils.ConvertToInternalUnits(25.0, UnitTypeId.Millimeters);
            double beamMidV = (low + high) * 0.5;
            double bottomInnerV = low - baseOffset;
            double bottomOuterV = low - baseOffset - dimGap;
            // Top stirrup-zone dim offset from beam top edge (honors "Dim trên cách dầm (mm)" when provided).
            double topStirrupDimV = topOffsetModelMm.HasValue && topOffsetModelMm.Value > 0
                ? high + UnitUtils.ConvertToInternalUnits(topOffsetModelMm.Value, UnitTypeId.Millimeters)
                : high + UnitUtils.ConvertToInternalUnits(20.0 * scale, UnitTypeId.Millimeters);

            // 1. TOP CHAIN: Stirrup-zone dimensions wherever spacing/diameter changes.
            // Anchor DetailLines MUST sit INSIDE the beam crop box (beamMidV) so Revit renders the dimension graphics.
            var stirrupTransitions = CollectStirrupZoneBoundariesU(doc, view, beam, origin, right, beamU0, beamU1);
            if (stirrupTransitions.Count >= 2)
            {
                var topStations = DeduplicateU(stirrupTransitions, mergeTolFt);
                if (topStations.Count >= 2)
                {
                    var topRefs = new ReferenceArray();
                    foreach (double u in topStations)
                    {
                        Reference rf = MatchGridReference(dedupGrids, origin, right, u, mergeTolFt)
                            ?? MakeVerticalAnchorRef(u, beamMidV);
                        if (rf != null) topRefs.Append(rf);
                    }
                    if (topRefs.Size >= 2)
                    {
                        XYZ sTop = origin + right * topStations[0] + up * topStirrupDimV;
                        XYZ eTop = origin + right * topStations[topStations.Count - 1] + up * topStirrupDimV;
                        TryCreateDim(Line.CreateBound(sTop, eTop), topRefs, "Dim vùng thép đai");
                    }
                }
            }

            // 2. BOTTOM INNER CHAIN: Extra bottom rebar ends measured to Grids (and beam end if cantilevered past last grid).
            var extraStations = new List<double>();
            foreach (var g in dedupGrids)
                extraStations.Add((g.Point - origin).DotProduct(right));
            var bottomExtraEnds = CollectBottomExtraBarEndsU(doc, view, beam, origin, right, up, low, high);
            extraStations.AddRange(bottomExtraEnds);
            if (dedupGrids.Count > 0)
            {
                double lastGridU = (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right);
                if (beamU1 - lastGridU > UnitUtils.ConvertToInternalUnits(100.0, UnitTypeId.Millimeters))
                    extraStations.Add(beamU1);
                double firstGridU = (dedupGrids[0].Point - origin).DotProduct(right);
                if (firstGridU - beamU0 > UnitUtils.ConvertToInternalUnits(100.0, UnitTypeId.Millimeters))
                    extraStations.Add(beamU0);
            }
            var innerStations = DeduplicateU(extraStations, mergeTolFt);
            if (innerStations.Count < 2 && dedupAll.Count >= 2)
                innerStations = DeduplicateU(dedupAll.Select(x => (x.Point - origin).DotProduct(right)), mergeTolFt);

            if (innerStations.Count >= 2)
            {
                var innerRefs = new ReferenceArray();
                foreach (double u in innerStations)
                {
                    Reference rf = MatchGridReference(dedupGrids, origin, right, u, mergeTolFt)
                        ?? MakeVerticalAnchorRef(u, beamMidV);
                    if (rf != null) innerRefs.Append(rf);
                }
                if (innerRefs.Size >= 2)
                {
                    XYZ sInner = origin + right * innerStations[0] + up * bottomInnerV;
                    XYZ eInner = origin + right * innerStations[innerStations.Count - 1] + up * bottomInnerV;
                    TryCreateDim(Line.CreateBound(sInner, eInner), innerRefs, "Dim thép gia cường tới trục");
                }
            }

            // 3. BOTTOM OUTER CHAIN: Overall length between outer Grids (or beam ends if < 2 grids).
            if (dedupGrids.Count >= 2)
            {
                double g0 = (dedupGrids[0].Point - origin).DotProduct(right);
                double g1 = (dedupGrids[dedupGrids.Count - 1].Point - origin).DotProduct(right);
                var gridTotalRefs = new ReferenceArray();
                gridTotalRefs.Append(dedupGrids[0].Reference);
                gridTotalRefs.Append(dedupGrids[dedupGrids.Count - 1].Reference);
                XYZ sOuter = origin + right * g0 + up * bottomOuterV;
                XYZ eOuter = origin + right * g1 + up * bottomOuterV;
                TryCreateDim(Line.CreateBound(sOuter, eOuter), gridTotalRefs, "Tổng dài giữa trục biên");
            }
            else
            {
                Reference r0 = MakeVerticalAnchorRef(beamU0, beamMidV);
                Reference r1 = MakeVerticalAnchorRef(beamU1, beamMidV);
                if (r0 != null && r1 != null)
                {
                    var totalRefs = new ReferenceArray();
                    totalRefs.Append(r0);
                    totalRefs.Append(r1);
                    XYZ sOuter = origin + right * beamU0 + up * bottomOuterV;
                    XYZ eOuter = origin + right * beamU1 + up * bottomOuterV;
                    TryCreateDim(Line.CreateBound(sOuter, eOuter), totalRefs, "Tổng dài dầm");
                }
            }

            // 4. LEFT VERTICAL CHAIN: Beam height dimension (400).
            if (vFaces.Count >= 2 && high - low > doc.Application.ShortCurveTolerance)
            {
                FaceEnd bot = vFaces.OrderBy(x => (x.Point - origin).DotProduct(up)).First();
                FaceEnd top = vFaces.OrderByDescending(x => (x.Point - origin).DotProduct(up)).First();
                double leftOffset = UnitUtils.ConvertToInternalUnits(5.0 * scale, UnitTypeId.Millimeters);
                XYZ vStart = origin + right * (min - leftOffset) + up * low;
                XYZ vEnd = origin + right * (min - leftOffset) + up * high;
                var vRefs = new ReferenceArray();
                vRefs.Append(bot.Reference);
                vRefs.Append(top.Reference);
                TryCreateDim(Line.CreateBound(vStart, vEnd), vRefs, "Chiều cao dầm");
            }

            if (created == 0 && errors.Count > 0)
                throw new InvalidOperationException(string.Join(" | ", errors.Take(2)));
            return created;
        }

        private static GraphicsStyle FindInvisibleLineStyle(Document doc)
        {
            try
            {
                return new FilteredElementCollector(doc)
                    .OfClass(typeof(GraphicsStyle))
                    .Cast<GraphicsStyle>()
                    .FirstOrDefault(gs => gs.GraphicsStyleCategory != null &&
                        (string.Equals(gs.Name, "<Invisible lines>", StringComparison.OrdinalIgnoreCase) ||
                         gs.Name.IndexOf("Invisible", StringComparison.OrdinalIgnoreCase) >= 0));
            }
            catch { return null; }
        }

        private static Reference MatchGridReference(List<FaceEnd> grids, XYZ origin, XYZ right, double u, double tolFt)
        {
            foreach (var g in grids)
            {
                double gu = (g.Point - origin).DotProduct(right);
                if (Math.Abs(gu - u) <= tolFt)
                    return g.Reference;
            }
            return null;
        }

        private static List<double> CollectStirrupZoneBoundariesU(
            Document doc, View view, FamilyInstance beam, XYZ origin, XYZ right, double beamU0, double beamU1)
        {
            var boundaries = new List<double>();
            var zones = new List<Tuple<double, double, string>>();
            var chainBeamIds = CreateBeamDetailSheetsCommand.CollectContinuousBeamIds(doc, beam);
            var rebars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .Where(r => chainBeamIds.Contains(r.GetHostId()))
                .ToList();

            foreach (var r in rebars)
            {
                var shape = doc.GetElement(r.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                bool isStirrup = shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie;
                if (!isStirrup) continue;
                BoundingBoxXYZ rb = r.get_BoundingBox(view) ?? r.get_BoundingBox(null);
                if (rb == null) continue;
                double u0 = Math.Min((rb.Min - origin).DotProduct(right), (rb.Max - origin).DotProduct(right));
                double u1 = Math.Max((rb.Min - origin).DotProduct(right), (rb.Max - origin).DotProduct(right));
                int roundedSp = 0;
                try
                {
                    Parameter sp = r.get_Parameter(BuiltInParameter.REBAR_ELEM_BAR_SPACING);
                    double spFt = (sp != null && sp.HasValue && sp.AsDouble() > 1e-6) ? sp.AsDouble() : r.MaxSpacing;
                    if (spFt > 1e-6)
                        roundedSp = (int)Math.Round(UnitUtils.ConvertFromInternalUnits(spFt, UnitTypeId.Millimeters) / 10.0) * 10;
                }
                catch { }
                zones.Add(Tuple.Create(u0, u1, r.GetTypeId().Value + "@" + roundedSp));
            }

            if (zones.Count == 0) return boundaries;
            zones.Sort((a, b) => a.Item1.CompareTo(b.Item1));

            // Merge adjacent stirrup zones that share the exact same diameter & spacing (e.g. a100 across interior support).
            var merged = new List<Tuple<double, double, string>>();
            foreach (var z in zones)
            {
                if (merged.Count > 0 && string.Equals(merged[merged.Count - 1].Item3, z.Item3, StringComparison.Ordinal))
                {
                    var prev = merged[merged.Count - 1];
                    merged[merged.Count - 1] = Tuple.Create(Math.Min(prev.Item1, z.Item1), Math.Max(prev.Item2, z.Item2), prev.Item3);
                }
                else
                {
                    merged.Add(z);
                }
            }

            boundaries.Add(beamU0);
            for (int i = 0; i < merged.Count - 1; i++)
            {
                // Snap directly to the actual end of the stirrup zone where spacing/diameter changes.
                boundaries.Add(merged[i].Item2);
            }
            boundaries.Add(beamU1);
            return boundaries;
        }

        private static List<double> CollectBottomExtraBarEndsU(
            Document doc, View view, FamilyInstance beam, XYZ origin, XYZ right, XYZ up, double low, double high)
        {
            var result = new List<double>();
            double beamH = Math.Max(1e-4, high - low);
            double beamLen = 0.0;
            BoundingBoxXYZ beamBox = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
            if (beamBox != null)
            {
                double bu0 = (beamBox.Min - origin).DotProduct(right);
                double bu1 = (beamBox.Max - origin).DotProduct(right);
                beamLen = Math.Abs(bu1 - bu0);
            }
            if (beamLen < 1e-4) return result;

            var chainBeamIds = CreateBeamDetailSheetsCommand.CollectContinuousBeamIds(doc, beam);
            var rebars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .Where(r => chainBeamIds.Contains(r.GetHostId()))
                .ToList();

            foreach (var r in rebars)
            {
                var shape = doc.GetElement(r.GetShapeId()) as Autodesk.Revit.DB.Structure.RebarShape;
                if (shape != null && shape.RebarStyle == Autodesk.Revit.DB.Structure.RebarStyle.StirrupTie) continue;

                double minU = double.MaxValue, maxU = double.MinValue;
                double barV = double.NaN;
                double bestLen = -1.0;
                try
                {
                    var curves = r.GetCenterlineCurves(false, false, false, Autodesk.Revit.DB.Structure.MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                    foreach (Curve c in curves)
                    {
                        if (c == null || c.Length < 1e-6) continue;
                        XYZ p0 = c.GetEndPoint(0);
                        XYZ p1 = c.GetEndPoint(1);
                        double u0 = (p0 - origin).DotProduct(right);
                        double u1 = (p1 - origin).DotProduct(right);
                        minU = Math.Min(minU, Math.Min(u0, u1));
                        maxU = Math.Max(maxU, Math.Max(u0, u1));
                        XYZ dir = (p1 - p0).Normalize();
                        if (Math.Abs(dir.DotProduct(right)) >= 0.85 && c.Length > bestLen)
                        {
                            bestLen = c.Length;
                            barV = (c.Evaluate(0.5, true) - origin).DotProduct(up);
                        }
                    }
                }
                catch { }

                if (double.IsNaN(barV) || maxU <= minU) continue;
                double relV = (barV - low) / beamH;
                double coverage = (maxU - minU) / beamLen;
                // Bottom extra mid-span bars: lower band (relV < 0.35) and shorter than continuous main bar (< 80% beam length).
                if (relV < 0.35 && coverage < 0.80)
                {
                    result.Add(minU);
                    result.Add(maxU);
                }
            }
            return result;
        }

        private static List<FaceEnd> CollectVerticalGridReferences(Document doc, View view, FamilyInstance beam, XYZ right)
        {
            var result = new List<FaceEnd>();
            BoundingBoxXYZ bb = beam.get_BoundingBox(view) ?? beam.get_BoundingBox(null);
            if (bb == null) return result;
            XYZ origin = view.Origin;
            double pad = UnitUtils.ConvertToInternalUnits(500.0, UnitTypeId.Millimeters);
            double beamMinU = Math.Min((bb.Min - origin).DotProduct(right), (bb.Max - origin).DotProduct(right)) - pad;
            double beamMaxU = Math.Max((bb.Min - origin).DotProduct(right), (bb.Max - origin).DotProduct(right)) + pad;
            XYZ viewUp = view.UpDirection.Normalize();

            foreach (Grid grid in new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_Grids)
                .WhereElementIsNotElementType()
                .Cast<Grid>())
            {
                try
                {
                    Curve c = grid.Curve;
                    if (c == null) continue;
                    XYZ dir = (c.GetEndPoint(1) - c.GetEndPoint(0)).Normalize();
                    // Only vertical grid planes perpendicular to the longitudinal beam axis.
                    if (Math.Abs(dir.DotProduct(right)) > 0.25 && Math.Abs(dir.DotProduct(viewUp)) < 0.75) continue;
                    XYZ mid = c.Evaluate(0.5, true);
                    double u = (mid - origin).DotProduct(right);
                    if (u < beamMinU || u > beamMaxU) continue;
                    result.Add(new FaceEnd { Reference = new Reference(grid), Point = mid });
                }
                catch { }
            }
            return result;
        }

        private static List<FaceEnd> CollectIntersectingColumnFaces(Document doc, View view, FamilyInstance beam, XYZ right)
        {
            var result = new List<FaceEnd>();
            BoundingBoxXYZ bb = beam.get_BoundingBox(null);
            if (bb == null) return result;
            double pad = UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
            var cols = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WherePasses(new BoundingBoxIntersectsFilter(new Outline(bb.Min - new XYZ(pad, pad, pad), bb.Max + new XYZ(pad, pad, pad))))
                .WhereElementIsNotElementType()
                .ToList();
            var opts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, View = view };
            var fineOpts = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine };
            foreach (Element col in cols)
            {
                int before = result.Count;
                GeometryElement g = col.get_Geometry(opts);
                if (g != null) CollectEndFaces(g, Transform.Identity, right, result);
                if (result.Count == before)
                {
                    GeometryElement g2 = col.get_Geometry(fineOpts);
                    if (g2 != null) CollectEndFaces(g2, Transform.Identity, right, result);
                }
            }
            return result;
        }

        private static void CollectEndFaces(GeometryElement geometry, Transform transform, XYZ axis, List<FaceEnd> ends)
        {
            foreach (GeometryObject obj in geometry)
            {
                GeometryInstance instance = obj as GeometryInstance;
                if (instance != null)
                {
                    GeometryElement symbol = instance.GetSymbolGeometry();
                    if (symbol != null) CollectEndFaces(symbol, transform.Multiply(instance.Transform), axis, ends);
                    continue;
                }
                Solid solid = obj as Solid;
                if (solid == null || solid.Faces.IsEmpty) continue;
                foreach (Face face in solid.Faces)
                {
                    PlanarFace planar = face as PlanarFace;
                    if (planar == null || planar.Reference == null) continue;
                    XYZ normal = transform.OfVector(planar.FaceNormal).Normalize();
                    if (Math.Abs(normal.DotProduct(axis)) < 0.90) continue;
                    ends.Add(new FaceEnd { Reference = planar.Reference, Point = transform.OfPoint(planar.Origin) });
                }
            }
        }

        private static bool IsFraming(FamilyInstance instance) => instance.Category != null &&
            instance.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
    }
}

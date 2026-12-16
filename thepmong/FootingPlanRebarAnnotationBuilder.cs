using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    // Notes are based on actual hosted Rebar, never inferred from the drawn 2D Family.
    internal static class FootingPlanRebarAnnotationBuilder
    {
        internal const string Kind = "FootingPlanRebarNote2D";
        internal const string InlineTagKind = "FootingPlanInlineRebarTag";
        private const string PreferredTagFamily = "@BSA3-RT_MID";
        private const string PreferredTagType = "A3_P_RT_DK&KC_MID";
        private sealed class BarNote
        {
            internal string Text;
            internal string Source;
            internal string Direction;
        }
        private static string Direction(Rebar bar, FamilyInstance host)
        {
            try
            {
                int index = Enumerable.Range(0, bar.NumberOfBarPositions).First(i => bar.DoesBarExistAtPosition(i));
                var axes = FootingDrawingGeometry.Axes(host);
                XYZ longest = XYZ.Zero;
                foreach (Curve curve in bar.GetTransformedCenterlineCurves(false, false, true,
                    MultiplanarOption.IncludeAllMultiplanarCurves, index))
                {
                    var points = curve.Tessellate();
                    for (int i = 1; i < points.Count; i++)
                    {
                        XYZ d = points[i] - points[i - 1];
                        d = new XYZ(d.X, d.Y, 0);
                        if (d.GetLength() > longest.GetLength()) longest = d;
                    }
                }
                if (longest.GetLength() < 1e-8) return bar.UniqueId;
                return Math.Abs(longest.Normalize().DotProduct(axes.BasisX.Normalize())) >=
                    Math.Abs(longest.Normalize().DotProduct(axes.BasisY.Normalize())) ? "X" : "Y";
            }
            catch { return bar.UniqueId; }
        }
        internal static void RefreshRing(Document doc, View view, FamilyInstance host,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            if (doc == null || view == null || host == null || profile == null) return;
            if (!profile.CreateTags)
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                FootingDrawingDetailState.Clear(view, host, InlineTagKind);
                return;
            }
            BoundingBoxXYZ box = host.get_BoundingBox(null);
            var ringBars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(r => r.GetHostId() == host.Id && FootingDrawingVisibility.IsRingBar(r, box))
                .OrderBy(r => r.Id.Value)
                .ToList();
            if (ringBars.Count == 0)
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                FootingDrawingDetailState.Clear(view, host, InlineTagKind);
                return;
            }

            FamilySymbol tagSymbol = ResolvePlanTagSymbol(doc, profile);
            if (tagSymbol != null)
            {
                if (!tagSymbol.IsActive) tagSymbol.Activate();
                FootingDrawingDetailState.Clear(view, host, InlineTagKind);
                FootingDrawingDetailState.Clear(view, host, Kind);

                var vertices = FootingDrawingGeometry.Rectangle(host, 0);
                XYZ right = view.RightDirection.Normalize();
                XYZ up = view.UpDirection.Normalize();
                XYZ normal = view.ViewDirection.Normalize();
                XYZ origin = view.Origin;
                double minR = vertices.Min(p => p.DotProduct(right));
                double maxR = vertices.Max(p => p.DotProduct(right));
                double minU = vertices.Min(p => p.DotProduct(up));
                double maxU = vertices.Max(p => p.DotProduct(up));
                double midR = (minR + maxR) * 0.5;
                double midU = (minU + maxU) * 0.5;
                double step = UnitUtils.ConvertToInternalUnits(4.5 * Math.Max(1, view.Scale), UnitTypeId.Millimeters);

                int placed = 0;
                for (int i = 0; i < ringBars.Count; i++)
                {
                    Rebar bar = ringBars[i];
                    XYZ point = origin + right * (midR - origin.DotProduct(right)) + up * ((midU + i * step) - origin.DotProduct(up));
                    point = point - normal * (point - origin).DotProduct(normal);

                    var refs = new List<Reference> { new Reference(bar) };
                    try { refs.AddRange(bar.GetSubelements().Select(s => s.GetReference()).Where(r => r != null)); }
                    catch (Autodesk.Revit.Exceptions.ApplicationException) { }

                    foreach (Reference rf in refs)
                    {
                        using (var attempt = new SubTransaction(doc))
                        {
                            attempt.Start();
                            try
                            {
                                IndependentTag tag = IndependentTag.Create(doc, tagSymbol.Id, view.Id, rf, true, TagOrientation.Horizontal, point);
                                if (tag != null)
                                {
                                    tag.TagHeadPosition = point;
                                    FootingDrawingDetailState.Mark(tag, host, view, InlineTagKind, bar.UniqueId);
                                    attempt.Commit();
                                    placed++;
                                    break;
                                }
                                attempt.RollBack();
                            }
                            catch
                            {
                                if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                            }
                        }
                    }
                }
                if (placed > 0) return;
            }
        }

        internal static void Refresh(Document doc, View view, FamilyInstance host, bool top,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            var previous = FootingDrawingDetailState.Annotations(view, host, Kind).OfType<TextNote>().ToList();
            bool pileCap = FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode,
                FootingDrawingBuilder.IsPileCapForPolicy(host));
            if (!FootingDrawingLayerPolicy.CreateNote(profile.CreateTags, profile.AnnotateTop,
                profile.AnnotateBot, top, pileCap))
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                FootingDrawingDetailState.Clear(view, host, InlineTagKind);
                return;
            }
            var box = host.get_BoundingBox(null);
            var bars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(r => r.GetHostId() == host.Id &&
                    FootingDrawingVisibility.IsPrincipalBarInLayer(r, box, top)).OrderBy(r => r.Id.Value).ToList();
            if (bars.Count == 0)
            {
                bars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Where(r => r.GetHostId() == host.Id &&
                        FootingDrawingVisibility.InLayer(r, box, top)).OrderBy(r => r.Id.Value).ToList();
            }

            // Preferred sample standard: inline Rebar IndependentTag (Leader=False, Horizontal/Vertical inside footing cap)
            if (TryRefreshInlineRebarTags(doc, view, host, bars, profile, warnings))
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                return;
            }
            FootingDrawingDetailState.Clear(view, host, InlineTagKind);
            var notes = new List<BarNote>();
            foreach (Rebar bar in bars)
            {
                var type = doc.GetElement(bar.GetTypeId()) as RebarBarType;
                Parameter diameter = type?.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                if (diameter == null || !diameter.HasValue || diameter.AsDouble() <= 0)
                { warnings.Add("Rebar " + bar.Id.Value + ": không đọc được đường kính."); continue; }
                double d = UnitUtils.ConvertFromInternalUnits(diameter.AsDouble(), UnitTypeId.Millimeters);
                string name = "Ø" + Math.Round(d, 1).ToString("0.#", CultureInfo.InvariantCulture);
                int count = Math.Max(0, Enumerable.Range(0, bar.NumberOfBarPositions).Count(i => bar.DoesBarExistAtPosition(i)));
                Parameter spacing = bar.get_Parameter(BuiltInParameter.REBAR_ELEM_BAR_SPACING);
                if (spacing != null && spacing.StorageType == StorageType.Double && spacing.AsDouble() > 1e-8 && count > 1)
                {
                    double millimeters = UnitUtils.ConvertFromInternalUnits(spacing.AsDouble(), UnitTypeId.Millimeters);
                    name += "a" + Math.Round(millimeters).ToString("0", CultureInfo.InvariantCulture);
                }
                else if (count > 0) name += " (" + count.ToString(CultureInfo.InvariantCulture) + " thanh)";
                else { warnings.Add("Rebar " + bar.Id.Value + ": không có vị trí thanh hợp lệ."); continue; }
                Parameter number = bar.get_Parameter(BuiltInParameter.REBAR_NUMBER);
                string rebarNumber = number?.AsValueString() ?? number?.AsString();
                if (!string.IsNullOrWhiteSpace(rebarNumber))
                    name = "[" + rebarNumber.Trim() + "] " + name;
                notes.Add(new BarNote { Text = name, Source = bar.UniqueId, Direction = Direction(bar, host) });
            }
            // One note per Rebar Set. Same label may still represent distinct bar geometry/regions.
            // Do not truncate notes: missing reinforcement information is worse than a crowded view.
            notes = notes.OrderBy(x => x.Direction).ThenBy(x => x.Text, StringComparer.Ordinal)
                .ThenBy(x => x.Source, StringComparer.Ordinal).ToList();
            if (notes.Count == 0)
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                warnings.Add(view.Name + ": không có dữ liệu Rebar hợp lệ để tạo chú thích thép 2D.");
                return;
            }
            if (notes.Count > 12)
                warnings.Add(view.Name + ": có " + notes.Count + " nhóm thép; kiểm tra hoặc chia bố cục ghi chú trên Sheet.");
            TextNoteType textType = SelectTextNoteType(doc);
            if (textType == null) throw new InvalidOperationException("Không có TextNoteType để ghi chú thép trên mặt bằng.");
            var vertices = FootingDrawingGeometry.Rectangle(host, 0);
            double minRight = vertices.Min(p => p.DotProduct(view.RightDirection));
            double maxRight = vertices.Max(p => p.DotProduct(view.RightDirection));
            double minUp = vertices.Min(p => p.DotProduct(view.UpDirection));
            double maxUp = vertices.Max(p => p.DotProduct(view.UpDirection));
            double centerRight = (minRight + maxRight) * 0.5;
            double centerUp = (minUp + maxUp) * 0.5;
            XYZ origin = view.Origin;
            // TextNote position is in model units, scaled from a paper annotation offset.
            double step = UnitUtils.ConvertToInternalUnits(4.5 * view.Scale, UnitTypeId.Millimeters);
            double offset = UnitUtils.ConvertToInternalUnits(3.5 * view.Scale, UnitTypeId.Millimeters);
            if (view.AreAnnotationCategoriesHidden)
                throw new InvalidOperationException("View/template đang ẩn toàn bộ Annotation; không thể ghi chú thép.");
            var newly = new List<TextNote>();
            int xIndex = 0, yIndex = 0;
            for (int i = 0; i < notes.Count; i++)
            {
                // Place X-bar notes near the bottom edge and Y-bar notes near the right edge, right beside the 2D detail.
                bool isY = notes[i].Direction == "Y";
                double rCoord = isY ? (maxRight + offset) : centerRight;
                double uCoord = isY ? (centerUp - yIndex++ * step) : (minUp - offset - xIndex++ * step);
                XYZ p = origin + view.RightDirection * (rCoord - origin.DotProduct(view.RightDirection)) +
                    view.UpDirection * (uCoord - origin.DotProduct(view.UpDirection));
                p = p - view.ViewDirection * (p - origin).DotProduct(view.ViewDirection);
                TextNote existing = previous.FirstOrDefault(t => FootingDrawingDetailState.SourceId(t) == notes[i].Source);
                if (existing != null)
                {
                    if (existing.Text != notes[i].Text) existing.Text = notes[i].Text;
                    XYZ old = existing.Coord;
                    if ((old - p).GetLength() > 1e-7) ElementTransformUtils.MoveElement(doc, existing.Id, p - old);
                    newly.Add(existing);
                }
                else
                {
                    TextNote created = TextNote.Create(doc, view.Id, p, notes[i].Text, textType.Id);
                    FootingDrawingDetailState.Mark(created, host, view, Kind, notes[i].Source);
                    newly.Add(created);
                }
            }
            var retain = new HashSet<ElementId>(newly.Select(t => t.Id));
            var obsolete = previous.Where(t => !retain.Contains(t.Id)).Select(t => t.Id).ToList();
            if (obsolete.Count > 0)
            {
                var deleted = doc.Delete(obsolete);
                if (deleted.Any(id => !obsolete.Contains(id)))
                    throw new InvalidOperationException("Xóa TextNote cũ ảnh hưởng annotation khác; đã hủy cập nhật.");
            }
            var crop = view.GetCropRegionShapeManager();
            if (crop != null && crop.CanHaveAnnotationCrop)
            {
                try
                {
                    Parameter active = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                    if (active != null && !active.IsReadOnly) active.Set(1);
                    crop.RightAnnotationCropOffset = Math.Max(crop.RightAnnotationCropOffset,
                        UnitUtils.ConvertToInternalUnits(65, UnitTypeId.Millimeters));
                    crop.BottomAnnotationCropOffset = Math.Max(crop.BottomAnnotationCropOffset,
                        UnitUtils.ConvertToInternalUnits(Math.Max(24.0, notes.Count * 5.5 + 12.0), UnitTypeId.Millimeters));
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    warnings?.Add(view.Name + ": View Template đang khóa Annotation Crop; giữ theo template.");
                }
            }
        }

        private static bool TryRefreshInlineRebarTags(Document doc, View view, FamilyInstance host,
            IList<Rebar> bars, FootingDrawingProfile profile, IList<string> warnings)
        {
            if (bars == null || bars.Count == 0) return false;
            FamilySymbol tagSymbol = ResolvePlanTagSymbol(doc, profile);
            if (tagSymbol == null) return false;
            if (!tagSymbol.IsActive) tagSymbol.Activate();

            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return false; }
            }
            ElementId tagCat = new ElementId(BuiltInCategory.OST_RebarTags);
            if (view.CanCategoryBeHidden(tagCat) && view.GetCategoryHidden(tagCat))
            {
                try { view.SetCategoryHidden(tagCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return false; }
            }

            FootingDrawingDetailState.Clear(view, host, InlineTagKind);

            var capBox = FootingDrawingGeometry.ConcreteCapLocalBounds(host);
            var vertices = new[]
            {
                capBox.Transform.OfPoint(new XYZ(capBox.Min.X, capBox.Min.Y, 0)),
                capBox.Transform.OfPoint(new XYZ(capBox.Max.X, capBox.Min.Y, 0)),
                capBox.Transform.OfPoint(new XYZ(capBox.Max.X, capBox.Max.Y, 0)),
                capBox.Transform.OfPoint(new XYZ(capBox.Min.X, capBox.Max.Y, 0))
            };
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ normal = view.ViewDirection.Normalize();
            XYZ origin = view.Origin;
            double minR = vertices.Min(p => p.DotProduct(right));
            double maxR = vertices.Max(p => p.DotProduct(right));
            double minU = vertices.Min(p => p.DotProduct(up));
            double maxU = vertices.Max(p => p.DotProduct(up));
            double midR = (minR + maxR) * 0.5;
            double midU = (minU + maxU) * 0.5;
            double spanR = Math.Max(UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters), maxR - minR);
            double spanU = Math.Max(UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters), maxU - minU);
            double scale = Math.Max(1, view.Scale);
            double paper2Mm = UnitUtils.ConvertToInternalUnits(2.0 * scale, UnitTypeId.Millimeters);
            double step = UnitUtils.ConvertToInternalUnits(4.0 * scale, UnitTypeId.Millimeters);

            // Detect actual L1 (longest horizontal) and L2 (longest vertical) lines from the placed 2D rebar detail family.
            bool hasL1Line = TryFindPlan2DRebarLines(doc, view, host, right, up,
                out double l1MidR, out double l1U, out bool hasL2Line, out double l2R, out double l2MidU);

            int placed = 0, xIdx = 0, yIdx = 0;
            foreach (Rebar bar in bars)
            {
                string dir = Direction(bar, host);
                bool isVerticalBar = dir == "Y";
                double targetR, targetU;
                if (isVerticalBar)
                {
                    if (hasL2Line)
                    {
                        double sideSign = l2R >= midR ? -1.0 : 1.0;
                        targetR = l2R + sideSign * (paper2Mm + yIdx * step);
                        targetU = l2MidU;
                    }
                    else
                    {
                        targetR = maxR - spanR * 0.16 - yIdx * step;
                        targetU = midU;
                    }
                    yIdx++;
                }
                else
                {
                    if (hasL1Line)
                    {
                        targetR = l1MidR;
                        targetU = l1U + (paper2Mm + xIdx * step);
                    }
                    else
                    {
                        targetR = midR;
                        targetU = minU + spanU * 0.28 + xIdx * step;
                    }
                    xIdx++;
                }

                XYZ point = origin + right * (targetR - origin.DotProduct(right)) + up * (targetU - origin.DotProduct(up));
                point = point - normal * (point - origin).DotProduct(normal);

                TagOrientation orient = isVerticalBar ? TagOrientation.Vertical : TagOrientation.Horizontal;
                var refs = new List<Reference> { new Reference(bar) };
                try { refs.AddRange(bar.GetSubelements().Select(s => s.GetReference()).Where(r => r != null)); }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { }

                foreach (Reference rf in refs)
                {
                    using (var attempt = new SubTransaction(doc))
                    {
                        attempt.Start();
                        try
                        {
                            IndependentTag tag = IndependentTag.Create(doc, tagSymbol.Id, view.Id, rf, false, orient, point);
                            if (tag != null)
                            {
                                tag.TagHeadPosition = point;
                                FootingDrawingDetailState.Mark(tag, host, view, InlineTagKind, bar.UniqueId);
                                attempt.Commit();
                                placed++;
                                break;
                            }
                            attempt.RollBack();
                        }
                        catch
                        {
                            if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                        }
                    }
                }
            }
            return placed > 0;
        }

        private static bool TryFindPlan2DRebarLines(
            Document doc,
            View view,
            FamilyInstance host,
            XYZ right,
            XYZ up,
            out double l1MidR,
            out double l1U,
            out bool hasL2,
            out double l2R,
            out double l2MidU)
        {
            l1MidR = 0; l1U = 0; hasL2 = false; l2R = 0; l2MidU = 0;
            FamilyInstance det = FootingDrawingDetailState.Annotations(view, host, FootingPlanDetailComponentBuilder.Kind)
                .OfType<FamilyInstance>()
                .FirstOrDefault()
                ?? new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_DetailComponents)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .FirstOrDefault(x => x.Symbol != null &&
                        x.Symbol.FamilyName.IndexOf("Detail Rebar 2D", StringComparison.OrdinalIgnoreCase) >= 0);
            if (det == null) return false;

            double bestHorizLen = 0;
            double bestVertLen = 0;
            bool hasL1 = false;
            var lines = new List<Tuple<XYZ, XYZ>>();
            CollectDetailLines(det.get_Geometry(new Options { View = view }), Transform.Identity, lines);
            foreach (var seg in lines)
            {
                XYZ a = seg.Item1, b = seg.Item2;
                double len = a.DistanceTo(b);
                if (len < 1e-4) continue;
                XYZ d = (b - a) / len;
                if (Math.Abs(d.DotProduct(right)) > 0.9)
                {
                    if (len > bestHorizLen)
                    {
                        bestHorizLen = len;
                        l1MidR = (a.DotProduct(right) + b.DotProduct(right)) * 0.5;
                        l1U = (a.DotProduct(up) + b.DotProduct(up)) * 0.5;
                        hasL1 = true;
                    }
                }
                else if (Math.Abs(d.DotProduct(up)) > 0.9)
                {
                    if (len > bestVertLen)
                    {
                        bestVertLen = len;
                        l2R = (a.DotProduct(right) + b.DotProduct(right)) * 0.5;
                        l2MidU = (a.DotProduct(up) + b.DotProduct(up)) * 0.5;
                        hasL2 = true;
                    }
                }
            }
            return hasL1;
        }

        private static void CollectDetailLines(GeometryElement geom, Transform tr, List<Tuple<XYZ, XYZ>> result)
        {
            if (geom == null) return;
            foreach (GeometryObject obj in geom)
            {
                if (obj is Line line)
                    result.Add(Tuple.Create(tr.OfPoint(line.GetEndPoint(0)), tr.OfPoint(line.GetEndPoint(1))));
                else if (obj is GeometryInstance gi)
                    CollectDetailLines(gi.GetSymbolGeometry(), tr.Multiply(gi.Transform), result);
            }
        }

        private static FamilySymbol ResolvePlanTagSymbol(Document doc, FootingDrawingProfile profile)
        {
            var allTags = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();
            if (allTags.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(profile?.RebarTagType))
            {
                FamilySymbol fromProfile = allTags.FirstOrDefault(t =>
                    string.Equals(t.Name, profile.RebarTagType, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(profile.RebarTagFamily) ||
                     string.Equals(t.FamilyName, profile.RebarTagFamily, StringComparison.OrdinalIgnoreCase)));
                if (fromProfile != null) return fromProfile;
            }

            return allTags.FirstOrDefault(t =>
                string.Equals(t.FamilyName, PreferredTagFamily, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Name, PreferredTagType, StringComparison.OrdinalIgnoreCase));
        }

        private static TextNoteType SelectTextNoteType(Document doc)
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>().ToList();
            if (types.Count == 0) return null;
            double targetFt = UnitUtils.ConvertToInternalUnits(2.5, UnitTypeId.Millimeters);
            return types
                .OrderBy(t =>
                {
                    Parameter size = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                    if (size == null || !size.HasValue) return double.MaxValue;
                    return Math.Abs(size.AsDouble() - targetFt);
                })
                .ThenBy(t => t.Id.Value)
                .FirstOrDefault();
        }
    }
}

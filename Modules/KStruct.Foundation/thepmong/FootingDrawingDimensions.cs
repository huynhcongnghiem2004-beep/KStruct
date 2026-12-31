using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingDimensions
    {
        private const string SectionKind = "SectionDimension";
        private const string PlanKind = "PlanDimension";

        internal static DimensionType ResolveDimensionType(Document doc, FootingDrawingProfile profile,
            IList<string> warnings, string viewName)
        {
            var linearTypes = new FilteredElementCollector(doc).OfClass(typeof(DimensionType))
                .Cast<DimensionType>().Where(t => t.StyleType == DimensionStyleType.Linear)
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (linearTypes.Count == 0) return null;
            if (!string.IsNullOrWhiteSpace(profile?.DimensionTypeName))
            {
                var exact = linearTypes.FirstOrDefault(t => string.Equals(t.Name, profile.DimensionTypeName, StringComparison.Ordinal));
                if (exact != null) return exact;
                warnings?.Add(viewName + ": không tìm thấy kiểu kích thước '" + profile.DimensionTypeName +
                    "'; dùng tạm kiểu '" + linearTypes[0].Name + "'.");
            }
            return linearTypes.FirstOrDefault(t => string.Equals(t.Name, "IR_ 2.0", StringComparison.OrdinalIgnoreCase))
                ?? linearTypes.FirstOrDefault(t => (t.Name ?? string.Empty).IndexOf("IR_", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? linearTypes[0];
        }

        internal static void RefreshSection(Document doc, FamilyInstance host, View view, DimensionType type,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            if (!profile.CreateDimensions)
            {
                FootingDrawingDetailState.Clear(view, host, SectionKind);
                return;
            }
            if (type == null)
            {
                warnings.Add(view.Name + ": thiếu kiểu kích thước mặt cắt.");
                return;
            }
            using (var attempt = new SubTransaction(doc))
            {
                attempt.Start();
                try
                {
                    FootingDrawingDetailState.Clear(view, host, SectionKind);
                    var bounds = FootingDrawingGeometry.LocalBounds(host);
                    var vertices = FootingDrawingGeometry.WorldVertices(host);
                    var faces = new List<PlaneReference>();
                    var geometryOptions = new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine };
                    Collect(host.get_Geometry(geometryOptions), Transform.Identity, faces);
                    if (faces.Count == 0)
                        Collect(host.get_Geometry(new Options { ComputeReferences = true, View = view }), Transform.Identity, faces);
                    XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
                    foreach (XYZ axis in new[] { right, up })
                    {
                        // Standard structural section convention: horizontal dims below (-up), vertical dims on the left (-right).
                        XYZ outward = axis == right ? -up : -right;
                        var chain = faces.Where(f => f.Reference != null && Math.Abs(f.Normal.DotProduct(axis)) > 0.9999)
                            .Select(f => new MeasuredReference { Reference = f.Reference, Coordinate = f.Point.DotProduct(axis) })
                            .OrderBy(f => f.Coordinate).ToList();
                        if (chain.Count < 2) throw new InvalidOperationException("Thiếu reference mép móng.");
                        var first = chain.First();
                        var last = chain.Last();
                        bool usedSideFaceFallback = false;
                        var pileSymbolRefs = new HashSet<string>(StringComparer.Ordinal);
                        if (axis == right)
                        {
                            var related = new FilteredElementCollector(doc, view.Id).OfClass(typeof(FamilyInstance))
                                .Cast<FamilyInstance>().Where(f => f.Id != host.Id &&
                                    (f.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns ||
                                     f.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation) && TouchesHost(f, bounds))
                                .ToList();
                            var pileSymbols = FootingDrawingDetailState.Annotations(view, host, FootingPileSectionDetailBuilder.Kind)
                                .OfType<FamilyInstance>()
                                .Where(f => !f.IsHidden(view))
                                .ToList();
                            foreach (var item in related.Concat(pileSymbols))
                            {
                                bool addedCenter = false;
                                if (item.Location is LocationPoint location)
                                {
                                    bool isPileSymbol = item.Category?.Id.Value == (long)BuiltInCategory.OST_DetailComponents;
                                    Transform axes = item.GetTransform();
                                    FamilyInstanceReferenceType? referenceType = null;
                                    if (isPileSymbol)
                                        referenceType = FamilyInstanceReferenceType.CenterLeftRight;
                                    else if (Math.Abs(axes.BasisX.Normalize().DotProduct(axis)) > 0.9999)
                                        referenceType = FamilyInstanceReferenceType.CenterLeftRight;
                                    else if (Math.Abs(axes.BasisY.Normalize().DotProduct(axis)) > 0.9999)
                                        referenceType = FamilyInstanceReferenceType.CenterFrontBack;
                                    if (referenceType.HasValue)
                                    {
                                        var reference = item.GetReferences(referenceType.Value).FirstOrDefault();
                                        double coordinate = location.Point.DotProduct(axis);
                                        if (reference != null && coordinate > first.Coordinate + 1e-6 && coordinate < last.Coordinate - 1e-6)
                                        {
                                            chain.Add(new MeasuredReference { Reference = reference, Coordinate = coordinate });
                                            if (isPileSymbol) pileSymbolRefs.Add(reference.ConvertToStableRepresentation(doc));
                                            addedCenter = true;
                                        }
                                    }
                                }
                                if (!addedCenter && item.Category?.Id.Value != (long)BuiltInCategory.OST_DetailComponents)
                                {
                                    var detailFaces = new List<PlaneReference>();
                                    Collect(item.get_Geometry(geometryOptions), Transform.Identity, detailFaces);
                                    foreach (PlaneReference face in detailFaces.Where(f => f.Reference != null && Math.Abs(f.Normal.DotProduct(axis)) > 0.9999))
                                    {
                                        double coordinate = face.Point.DotProduct(axis);
                                        if (coordinate > first.Coordinate + 1e-6 && coordinate < last.Coordinate - 1e-6)
                                        {
                                            chain.Add(new MeasuredReference { Reference = face.Reference, Coordinate = coordinate });
                                            usedSideFaceFallback = true;
                                        }
                                    }
                                }
                            }
                        }
                        if (usedSideFaceFallback)
                            warnings.Add(view.Name + ": dim mặt cắt dùng mép cột/cọc do không đọc được reference tim; cần đối chiếu bản vẽ.");
                        double tolerance = Math.Max(doc.Application.ShortCurveTolerance, 0.003);
                        var inner = new List<MeasuredReference> { first };
                        foreach (var item in chain.OrderBy(x => x.Coordinate))
                            if (item.Coordinate - inner.Last().Coordinate > tolerance && last.Coordinate - item.Coordinate > tolerance)
                                inner.Add(item);
                        inner.Add(last);
                        if (inner.Count == 2)
                            warnings.Add(view.Name + ": không có reference trung gian cho dim " + (axis == right ? "ngang" : "đứng") + ".");
                        double edge = vertices.Max(p => p.DotProduct(outward));
                        if (axis == right)
                        {
                            // Keep horizontal section dimensions clear below 2D pile symbols when present.
                            foreach (FamilyInstance pileSym in FootingDrawingDetailState.Annotations(view, host, FootingPileSectionDetailBuilder.Kind)
                                .OfType<FamilyInstance>().Where(f => !f.IsHidden(view)))
                            {
                                BoundingBoxXYZ symBox = pileSym.get_BoundingBox(view);
                                if (symBox == null) continue;
                                double symEdge = Math.Max(symBox.Min.DotProduct(outward), symBox.Max.DotProduct(outward));
                                if (symEdge > edge) edge = symEdge;
                            }
                        }
                        double offset = UnitUtils.ConvertToInternalUnits(profile.DimensionOffsetPaperMm * view.Scale, UnitTypeId.Millimeters);
                        double gap = UnitUtils.ConvertToInternalUnits(Math.Max(1, profile.DimensionGapPaperMm) * view.Scale, UnitTypeId.Millimeters);
                        if (inner.Count > 2)
                        {
                            if (!TryAddSectionDimension(doc, host, view, type, axis, outward, edge + offset, inner, out string innerError))
                            {
                                var withoutSymbols = inner.Where(x => !pileSymbolRefs.Contains(x.Reference.ConvertToStableRepresentation(doc))).ToList();
                                if (withoutSymbols.Count <= 2 || !TryAddSectionDimension(doc, host, view, type, axis, outward, edge + offset, withoutSymbols, out _))
                                    warnings.Add(view.Name + ": bỏ qua dim chi tiết " + (axis == right ? "ngang" : "đứng") + " (" + innerError + ").");
                            }
                        }
                        if (!TryAddSectionDimension(doc, host, view, type, axis, outward, edge + offset + gap, new[] { first, last }, out string overallError))
                            warnings.Add(view.Name + ": bỏ qua dim tổng thể " + (axis == right ? "ngang" : "đứng") + " (" + overallError + ").");
                    }
                    if (attempt.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Revit không lưu kích thước.");
                }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Exception ex)
                {
                    if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                    warnings.Add(view.Name + ": không làm mới dim mặt cắt; giữ dim cũ nếu có. " + ex.Message);
                }
            }
        }

        internal static void RefreshPlan(Document doc, FamilyInstance host, View view, DimensionType type,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            if (!profile.CreateDimensions)
            {
                FootingDrawingDetailState.Clear(view, host, PlanKind);
                return;
            }
            if (type == null)
            {
                warnings.Add(view.Name + ": thiếu kiểu kích thước mặt bằng.");
                return;
            }
            using (var attempt = new SubTransaction(doc))
            {
                attempt.Start();
                try
                {
                    FootingDrawingDetailState.Clear(view, host, PlanKind);
                    if (profile.UseDetailedLayout && profile.DimensionFourSides)
                        Create(doc, host, view, type, profile, warnings);
                    else
                        CreatePlanTwoSides(doc, host, view, type, profile, warnings);
                    if (attempt.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không lưu kích thước mặt bằng.");
                }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Exception ex)
                {
                    if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                    warnings.Add(view.Name + ": không làm mới dim mặt bằng; giữ dim cũ nếu có. " + ex.Message);
                }
            }
        }

        private static bool AlreadyMeasured(Document doc, View view, IList<Reference> references)
        {
            var keys = new HashSet<string>(references.Select(r => r.ConvertToStableRepresentation(doc)), StringComparer.Ordinal);
            return new FilteredElementCollector(doc).OwnedByView(view.Id).OfClass(typeof(Dimension))
                .Cast<Dimension>().Any(d => d.References != null && d.References.Size == references.Count &&
                    keys.SetEquals(d.References.Cast<Reference>().Select(r => r.ConvertToStableRepresentation(doc))));
        }

        private static bool TryAddSectionDimension(Document doc, FamilyInstance host, View view, DimensionType type,
            XYZ axis, XYZ outward, double ordinate, IList<MeasuredReference> items, out string error)
        {
            error = null;
            using (var sub = new SubTransaction(doc))
            {
                sub.Start();
                try
                {
                    AddSectionDimension(doc, host, view, type, axis, outward, ordinate, items);
                    if (sub.Commit() != TransactionStatus.Committed)
                    {
                        error = "Revit không commit được dim mặt cắt.";
                        return false;
                    }
                    return true;
                }
                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                catch (Exception ex)
                {
                    if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    error = ex.Message;
                    return false;
                }
            }
        }

        private static void AddSectionDimension(Document doc, FamilyInstance host, View view, DimensionType type,
            XYZ axis, XYZ outward, double ordinate, IList<MeasuredReference> items)
        {
            var refList = items.Select(item => item.Reference).ToList();
            if (AlreadyMeasured(doc, view, refList)) return;
            XYZ normal = view.ViewDirection.Normalize();
            XYZ origin = outward * ordinate + normal * view.Origin.DotProduct(normal);
            var references = new ReferenceArray();
            foreach (var item in items) references.Append(item.Reference);
            var dimension = doc.Create.NewDimension(view, Line.CreateBound(origin + axis * items.First().Coordinate,
                origin + axis * items.Last().Coordinate), references, type);
            if (dimension == null) throw new InvalidOperationException("Revit không tạo được dim mặt cắt.");
            FootingDrawingDetailState.Mark(dimension, host, view, SectionKind, host.UniqueId);
        }
        private sealed class PlaneReference
        {
            internal Reference Reference;
            internal XYZ Normal;
            internal XYZ Point;
        }
        private sealed class MeasuredReference
        {
            internal Reference Reference;
            internal double Coordinate;
        }
        internal static void Create(Document doc, FamilyInstance host, View view, DimensionType type,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            BoundingBoxXYZ bounds = FootingDrawingGeometry.LocalBounds(host);
            XYZ center = bounds.Transform.OfPoint((bounds.Min + bounds.Max) * 0.5);
            var faces = new List<PlaneReference>();
            Collect(host.get_Geometry(new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity, faces);
            var related = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .Where(f => f.Id != host.Id && f.Category != null &&
                    (f.Category.Id.Value == (long)BuiltInCategory.OST_StructuralColumns || f.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation))
                .Where(f => TouchesHost(f, bounds)).ToList();
            var grids = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>().ToList();
            XYZ[] axes = { bounds.Transform.BasisX.Normalize(), bounds.Transform.BasisY.Normalize() };
            for (int axisIndex = 0; axisIndex < 2; axisIndex++)
            {
                XYZ axis = axes[axisIndex], perpendicular = axes[1 - axisIndex];
                var candidates = faces.Where(f => f.Reference != null && Math.Abs(f.Normal.DotProduct(axis)) > 0.9999)
                    .OrderBy(f => f.Point.DotProduct(axis)).ToList();
                if (candidates.Count < 2)
                {
                    warnings.Add("Thiếu reference mép móng theo phương " + (axisIndex == 0 ? "X" : "Y") + " trong " + view.Name + "; bỏ qua dim phương này.");
                    continue;
                }
                PlaneReference low = candidates.First(), high = candidates.Last();
                double a = low.Point.DotProduct(axis), b = high.Point.DotProduct(axis);
                var inner = new List<MeasuredReference> { new MeasuredReference { Reference = low.Reference, Coordinate = a } };
                // Include intermediate footing/blinding step faces (e.g., 100 mm blinding concrete overhang)
                foreach (PlaneReference midFace in candidates.Skip(1).Take(Math.Max(0, candidates.Count - 2)))
                {
                    double c = midFace.Point.DotProduct(axis);
                    if (c > a + 1e-6 && c < b - 1e-6)
                        inner.Add(new MeasuredReference { Reference = midFace.Reference, Coordinate = c });
                }
                foreach (Grid grid in grids)
                {
                    if (!(grid.Curve is Line gridLine)) continue;
                    if (Math.Abs(gridLine.Direction.Normalize().DotProduct(perpendicular)) < 0.999) continue;
                    double coordinate = gridLine.Origin.DotProduct(axis);
                    if (coordinate > a + 1e-6 && coordinate < b - 1e-6)
                        inner.Add(new MeasuredReference { Reference = new Reference(grid), Coordinate = coordinate });
                }
                bool usedSideFaceFallback = false;
                foreach (FamilyInstance instance in related)
                {
                    bool addedCenter = false;
                    if (instance.Location is LocationPoint point)
                    {
                        Transform t = instance.GetTransform();
                        FamilyInstanceReferenceType? kind = Math.Abs(t.BasisX.Normalize().DotProduct(axis)) > 0.9999 ? FamilyInstanceReferenceType.CenterLeftRight :
                            Math.Abs(t.BasisY.Normalize().DotProduct(axis)) > 0.9999 ? (FamilyInstanceReferenceType?)FamilyInstanceReferenceType.CenterFrontBack : null;
                        if (kind.HasValue)
                        {
                            Reference reference = instance.GetReferences(kind.Value).FirstOrDefault();
                            if (reference != null)
                            {
                                // Coordinate is only a sort key; the measured value comes from the actual family reference in Revit.
                                // No model line or TextNote is created at the insertion point.
                                double coordinate = point.Point.DotProduct(axis);
                                if (coordinate > a + 1e-6 && coordinate < b - 1e-6)
                                {
                                    inner.Add(new MeasuredReference { Reference = reference, Coordinate = coordinate });
                                    addedCenter = true;
                                }
                            }
                        }
                    }
                    // Add physical side faces of intersecting columns/piles if center references aren't exposed as geometry.
                    if (!addedCenter)
                    {
                        var detailFaces = new List<PlaneReference>();
                        Collect(instance.get_Geometry(new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity, detailFaces);
                        foreach (PlaneReference face in detailFaces.Where(f => f.Reference != null && Math.Abs(f.Normal.DotProduct(axis)) > 0.9999))
                        {
                            double c = face.Point.DotProduct(axis);
                            if (c > a + 1e-6 && c < b - 1e-6)
                            {
                                inner.Add(new MeasuredReference { Reference = face.Reference, Coordinate = c });
                                usedSideFaceFallback = true;
                            }
                        }
                    }
                }
                if (usedSideFaceFallback)
                    warnings.Add("Dim chi tiết " + view.Name + " dùng mép cột/cọc do không đọc được reference tim; cần đối chiếu bản vẽ.");
                inner.Add(new MeasuredReference { Reference = high.Reference, Coordinate = b });
                double minGap = Math.Max(doc.Application.ShortCurveTolerance, 0.003);
                var deduped = new List<MeasuredReference>();
                foreach (MeasuredReference item in inner.OrderBy(r => r.Coordinate))
                {
                    if (deduped.Count == 0 || item.Coordinate - deduped[deduped.Count - 1].Coordinate > minGap)
                        deduped.Add(item);
                }
                if (deduped.Count >= 2 && Math.Abs(deduped[deduped.Count - 1].Coordinate - b) > 1e-6)
                    deduped[deduped.Count - 1] = new MeasuredReference { Reference = high.Reference, Coordinate = b };
                inner = deduped;
                if (inner.Count == 2)
                    warnings.Add("Không có reference trung gian phương " + (axisIndex == 0 ? "X" : "Y") + ": lớp dim trong dùng hai mép móng trong " + view.Name + ".");
                double extent = axisIndex == 0 ? (bounds.Max.Y - bounds.Min.Y) / 2 : (bounds.Max.X - bounds.Min.X) / 2;
                foreach (int side in new[] { -1, 1 })
                {
                    double offset = UnitUtils.ConvertToInternalUnits(profile.DimensionOffsetPaperMm * view.Scale, UnitTypeId.Millimeters);
                    double gap = UnitUtils.ConvertToInternalUnits(Math.Max(1, profile.DimensionGapPaperMm) * view.Scale, UnitTypeId.Millimeters);
                    XYZ origin = center + perpendicular * (side * (extent + offset));
                    TryCreate(doc, host, view, type, axis, origin, a, b, inner.Select(r => r.Reference).ToList(), warnings, "chi tiết");
                    TryCreate(doc, host, view, type, axis, origin + perpendicular * (side * gap), a, b,
                        new[] { low.Reference, high.Reference }, warnings, "tổng thể");
                }
            }
        }

        private static void CreatePlanTwoSides(Document doc, FamilyInstance host, View view, DimensionType type,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            BoundingBoxXYZ bounds = FootingDrawingGeometry.LocalBounds(host);
            XYZ center = bounds.Transform.OfPoint((bounds.Min + bounds.Max) * 0.5);
            var faces = new List<PlaneReference>();
            Collect(host.get_Geometry(new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity, faces);
            XYZ[] axes = { bounds.Transform.BasisX.Normalize(), bounds.Transform.BasisY.Normalize() };
            for (int axisIndex = 0; axisIndex < 2; axisIndex++)
            {
                XYZ axis = axes[axisIndex], perpendicular = axes[1 - axisIndex];
                var candidates = faces.Where(f => f.Reference != null && Math.Abs(f.Normal.DotProduct(axis)) > 0.9999)
                    .OrderBy(f => f.Point.DotProduct(axis)).ToList();
                if (candidates.Count < 2)
                {
                    warnings.Add("Thiếu reference mép móng theo phương " + (axisIndex == 0 ? "X" : "Y") + " trong " + view.Name + "; bỏ qua dim phương này.");
                    continue;
                }
                PlaneReference low = candidates.First(), high = candidates.Last();
                double a = low.Point.DotProduct(axis), b = high.Point.DotProduct(axis);
                if (b - a <= doc.Application.ShortCurveTolerance) continue;
                double extent = axisIndex == 0 ? (bounds.Max.Y - bounds.Min.Y) / 2 : (bounds.Max.X - bounds.Min.X) / 2;
                double offset = UnitUtils.ConvertToInternalUnits(profile.DimensionOffsetPaperMm * view.Scale, UnitTypeId.Millimeters);
                XYZ origin = center + perpendicular * (extent + offset);
                TryCreate(doc, host, view, type, axis, origin, a, b, new[] { low.Reference, high.Reference }, warnings, axisIndex == 0 ? "X" : "Y");
            }
        }
        private static bool TouchesHost(FamilyInstance candidate, BoundingBoxXYZ host)
        {
            BoundingBoxXYZ box = candidate.get_BoundingBox(null);
            if (box == null) return false;
            Transform inverse = host.Transform.Inverse;
            var points = new List<XYZ>();
            for (int x=0;x<2;x++) for(int y=0;y<2;y++) for(int z=0;z<2;z++)
                points.Add(inverse.OfPoint(box.Transform.OfPoint(new XYZ(x==0?box.Min.X:box.Max.X,y==0?box.Min.Y:box.Max.Y,z==0?box.Min.Z:box.Max.Z))));
            double tolerance = UnitUtils.ConvertToInternalUnits(20, UnitTypeId.Millimeters);
            XYZ center = inverse.OfPoint(candidate.Location is LocationPoint location ? location.Point : (box.Min+box.Max)*0.5);
            return center.X > host.Min.X && center.X < host.Max.X && center.Y > host.Min.Y && center.Y < host.Max.Y &&
                points.Max(p=>p.Z) >= host.Min.Z-tolerance && points.Min(p=>p.Z) <= host.Max.Z+tolerance;
        }
        private static void TryCreate(Document doc, FamilyInstance host, View view, DimensionType type, XYZ axis, XYZ origin, double a, double b,
            IList<Reference> references, IList<string> warnings, string label)
        {
            var array = new ReferenceArray(); foreach (Reference reference in references) array.Append(reference);
            XYZ start = origin + axis * (a-origin.DotProduct(axis)), end = origin + axis * (b-origin.DotProduct(axis));
            // Project the dimension line into the view plane without changing its measured direction.
            XYZ n = view.ViewDirection.Normalize(); start -= n * (start-view.Origin).DotProduct(n); end -= n * (end-view.Origin).DotProduct(n);
            try
            {
                Dimension dim = doc.Create.NewDimension(view, Line.CreateBound(start,end), array, type);
                if (dim != null) FootingDrawingDetailState.Mark(dim, host, view, PlanKind, host.UniqueId);
            }
            catch (Exception ex) { warnings.Add("Bỏ qua dim " + label + " trong " + view.Name + ": " + ex.Message); }
        }
        private static void Collect(GeometryElement geometry, Transform transform, List<PlaneReference> result)
        {
            if (geometry == null) return;
            foreach (GeometryObject obj in geometry)
            {
                if (obj is Solid solid && solid.Volume > 1e-9)
                {
                    foreach (Face face in solid.Faces)
                        if (face is PlanarFace plane)
                            result.Add(new PlaneReference { Reference = plane.Reference, Normal = transform.OfVector(plane.FaceNormal).Normalize(), Point = transform.OfPoint(plane.Origin) });
                }
                else if (obj is GeometryInstance instance)
                    Collect(instance.GetSymbolGeometry(), transform.Multiply(instance.Transform), result);
            }
        }
    }
}

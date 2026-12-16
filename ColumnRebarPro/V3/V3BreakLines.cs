using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace ColumnRebarPro.V3
{
    // Break Line của mặt cắt dọc dùng để che các cấu kiện khác giao với cột:
    //  - Dầm: cắt ở mỗi phía dầm kéo ra khỏi cột (dầm hai bên cắt hai bên, dầm một bên cắt một bên).
    //  - Móng: cắt phía dưới móng đỡ cột (che phần cọc/móng bên dưới).
    internal sealed partial class V3DrawingBuilder
    {
        private const double BeamBreakOffsetMm = 600;   // vị trí cắt dầm tính từ mép cột
        // true: phần được che của family Break Line nằm bên PHẢI hướng vẽ đường. Nếu thử thấy che ngược phía, đổi thành false.
        private const bool BreakMaskOnRight = true;

        private void BreakLines(Document doc, IList<V3SegmentWork> works, ViewSection view)
        {
            ElementId id = Id("LongBreakLine");
            if (id == ElementId.InvalidElementId) return;
            var symbol = doc.GetElement(id) as FamilySymbol;
            if (symbol == null) throw new InvalidOperationException("Break Line không phải Detail Item.");
            var placement = symbol.Family.FamilyPlacementType;
            if (placement != FamilyPlacementType.CurveBasedDetail && placement != FamilyPlacementType.ViewBased)
                throw new InvalidOperationException("Break Line phải là Detail Item đặt theo đường hoặc theo điểm.");
            if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }

            XYZ right = view.RightDirection;
            double tol = V3Units.Ft(50), pad = V3Units.Ft(100), off = V3Units.Ft(BeamBreakOffsetMm);
            XYZ baseP = Project(view, works[0].Geometry.At(0, 0, 0));
            double baseR = baseP.DotProduct(right);
            Func<double, double, XYZ> P = (r, z) => baseP + right * (r - baseR) + XYZ.BasisZ * z;
            var touched = new List<XYZ>();
            var done = new HashSet<string>();

            // Khoảng chiếu của phần tử lên phương ngang và đứng của view: {minR, maxR, minZ, maxZ}.
            Func<Element, double[]> extent = e =>
            {
                BoundingBoxXYZ bb = e.get_BoundingBox(view);
                if (bb == null) return null;
                double r0 = double.MaxValue, r1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
                foreach (double x in new[] { bb.Min.X, bb.Max.X })
                    foreach (double y in new[] { bb.Min.Y, bb.Max.Y })
                        foreach (double z in new[] { bb.Min.Z, bb.Max.Z })
                        {
                            XYZ w = bb.Transform.OfPoint(new XYZ(x, y, z));
                            double r = w.DotProduct(right);
                            r0 = Math.Min(r0, r); r1 = Math.Max(r1, r);
                            z0 = Math.Min(z0, w.Z); z1 = Math.Max(z1, w.Z);
                        }
                return new[] { r0, r1, z0, z1 };
            };
            Func<V3SegmentWork, double[]> columnSpan = w =>
            {
                double c = Project(view, w.Geometry.At(0, 0, 0)).DotProduct(right);
                return new[] { c - w.Geometry.Width / 2, c + w.Geometry.Width / 2 };
            };

            // 1) Dầm giao với cột.
            foreach (Element beam in new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType())
            {
                double[] ext = extent(beam);
                if (ext == null) continue;
                foreach (var w in works)
                {
                    double[] col = columnSpan(w);
                    bool touchesZ = ext[3] >= w.Geometry.Bottom - tol && ext[2] <= w.Geometry.Top + tol;
                    bool touchesR = ext[1] >= col[0] - tol && ext[0] <= col[1] + tol;
                    if (!touchesZ || !touchesR) continue;

                    double z0 = ext[2] - pad, z1 = ext[3] + pad;
                    if (col[0] - ext[0] > off + tol && done.Add("L|" + Math.Round(V3Units.Mm(z0)) + "|" + Math.Round(V3Units.Mm(z1))))
                    {   // dầm kéo ra bên trái: che phía trái đường cắt
                        XYZ a = P(col[0] - off, z1), b = P(col[0] - off, z0);   // hướng xuống: phía phải của hướng vẽ = bên trái màn hình
                        PlaceBreak(doc, view, symbol, BreakMaskOnRight ? a : b, BreakMaskOnRight ? b : a, true, touched);
                    }
                    if (ext[1] - col[1] > off + tol && done.Add("R|" + Math.Round(V3Units.Mm(z0)) + "|" + Math.Round(V3Units.Mm(z1))))
                    {   // dầm kéo ra bên phải: che phía phải đường cắt
                        XYZ a = P(col[1] + off, z0), b = P(col[1] + off, z1);   // hướng lên
                        PlaceBreak(doc, view, symbol, BreakMaskOnRight ? a : b, BreakMaskOnRight ? b : a, true, touched);
                    }
                    break;
                }
            }

            // 2) Móng đỡ cột: cắt ngay tại đáy đài móng (loại trừ cọc lồng bên dưới để không kéo crop xuống đáy cọc).
            V3SegmentWork lowest = works.OrderBy(w => w.Geometry.Bottom).First();
            double[] lowCol = columnSpan(lowest);
            double? cutZ = ResolveFootingBottomZ(doc, lowest);
            if (cutZ.HasValue)
            {
                XYZ a = P(lowCol[0] - off, cutZ.Value), b = P(lowCol[1] + off, cutZ.Value);   // hướng sang phải: phía phải của hướng vẽ = phía dưới
                PlaceBreak(doc, view, symbol, BreakMaskOnRight ? a : b, BreakMaskOnRight ? b : a, false, touched);
            }

            if (touched.Count == 0) return;
            // Mở rộng crop để chứa phần dầm còn lại, móng và đường cắt; không hạ đáy crop quá đáy đài móng.
            var box = view.CropBox; Transform inv = box.Transform.Inverse;
            var local = touched.Select(p => inv.OfPoint(p)).ToList();
            double minLocalY = Math.Min(box.Min.Y, local.Min(p => p.Y) - pad);
            if (cutZ.HasValue)
            {
                double footingLocalY = inv.OfPoint(P(baseR, cutZ.Value)).Y;
                minLocalY = Math.Max(minLocalY, footingLocalY - V3Units.Ft(3 * view.Scale));
            }
            box.Min = new XYZ(Math.Min(box.Min.X, local.Min(p => p.X) - pad), minLocalY, box.Min.Z);
            box.Max = new XYZ(Math.Max(box.Max.X, local.Max(p => p.X) + pad), Math.Max(box.Max.Y, local.Max(p => p.Y) + pad), box.Max.Z);
            view.CropBox = box;
        }

        // Xác định cao độ đáy đài móng đỡ chân cột (tính theo solid đài + bê tông lót của móng chủ,
        // loại trừ cọc lồng/solid mảnh dài để mặt cắt dọc crop gọn ngay đáy móng).
        internal static double? ResolveFootingBottomZ(Document doc, V3SegmentWork lowest)
        {
            if (doc == null || lowest == null || lowest.Geometry == null) return null;
            XYZ center = lowest.Geometry.Center;
            double colBottom = lowest.Geometry.Bottom;
            double xyTol = V3Units.Ft(100);
            double zTol = V3Units.Ft(100);
            double maxCapHeight = V3Units.Ft(3000);
            double? bestBottom = null;

            foreach (FamilyInstance foundation in new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralFoundation)
                .WhereElementIsNotElementType()
                .OfType<FamilyInstance>())
            {
                if (foundation.SuperComponent != null) continue;
                BoundingBoxXYZ fbb = foundation.get_BoundingBox(null);
                if (fbb == null) continue;
                bool touchesXY = fbb.Max.X >= center.X - lowest.Geometry.Width / 2 - xyTol &&
                                 fbb.Min.X <= center.X + lowest.Geometry.Width / 2 + xyTol &&
                                 fbb.Max.Y >= center.Y - lowest.Geometry.Depth / 2 - xyTol &&
                                 fbb.Min.Y <= center.Y + lowest.Geometry.Depth / 2 + xyTol;
                bool holdsBase = colBottom >= fbb.Min.Z - zTol && colBottom <= fbb.Max.Z + zTol;
                if (!touchesXY || !holdsBase) continue;

                double? capMinZ = ResolveOwnCapSolidsMinZ(foundation, colBottom, maxCapHeight);
                if (!capMinZ.HasValue)
                {
                    double thickness = ReadFootingThickness(foundation);
                    if (thickness > 0 && thickness <= maxCapHeight)
                        capMinZ = colBottom - thickness;
                    else if (colBottom - fbb.Min.Z <= maxCapHeight)
                        capMinZ = fbb.Min.Z;
                }
                if (capMinZ.HasValue)
                    bestBottom = bestBottom.HasValue ? Math.Min(bestBottom.Value, capMinZ.Value) : capMinZ.Value;
            }
            return bestBottom;
        }

        private static double? ResolveOwnCapSolidsMinZ(FamilyInstance foundation, double colBottom, double maxCapHeight)
        {
            GeometryElement geo = foundation.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false });
            if (geo == null) return null;
            double? minZ = null;
            Action<GeometryElement, Transform> visit = null;
            visit = (g, tr) =>
            {
                foreach (GeometryObject obj in g)
                {
                    Solid solid = obj as Solid;
                    if (solid != null && solid.Volume > 1e-6)
                    {
                        BoundingBoxXYZ sbb = solid.GetBoundingBox();
                        if (sbb != null)
                        {
                            Transform t = tr.Multiply(sbb.Transform);
                            double x0 = double.MaxValue, x1 = double.MinValue;
                            double y0 = double.MaxValue, y1 = double.MinValue;
                            double z0 = double.MaxValue, z1 = double.MinValue;
                            foreach (double x in new[] { sbb.Min.X, sbb.Max.X })
                                foreach (double y in new[] { sbb.Min.Y, sbb.Max.Y })
                                    foreach (double z in new[] { sbb.Min.Z, sbb.Max.Z })
                                    {
                                        XYZ p = t.OfPoint(new XYZ(x, y, z));
                                        if (p.X < x0) x0 = p.X; if (p.X > x1) x1 = p.X;
                                        if (p.Y < y0) y0 = p.Y; if (p.Y > y1) y1 = p.Y;
                                        if (p.Z < z0) z0 = p.Z; if (p.Z > z1) z1 = p.Z;
                                    }
                            double h = z1 - z0;
                            double planSpan = Math.Max(x1 - x0, y1 - y0);
                            bool looksLikeDeepPile = h > maxCapHeight || (h > V3Units.Ft(1500) && h > planSpan * 2.5);
                            if (!looksLikeDeepPile && z0 <= colBottom + V3Units.Ft(50) && colBottom - z0 <= maxCapHeight)
                                minZ = minZ.HasValue ? Math.Min(minZ.Value, z0) : z0;
                        }
                    }
                    GeometryInstance gi = obj as GeometryInstance;
                    if (gi != null) visit(gi.GetInstanceGeometry(), tr);
                }
            };
            visit(geo, Transform.Identity);
            return minZ;
        }

        private static double ReadFootingThickness(FamilyInstance foundation)
        {
            foreach (string name in new[] { "High Foundation", "Foundation Thickness", "Thickness", "H" })
            {
                Parameter p = foundation.LookupParameter(name) ?? foundation.Symbol?.LookupParameter(name);
                if (p != null && p.StorageType == StorageType.Double && p.AsDouble() > 1e-6)
                    return p.AsDouble();
            }
            Parameter builtIn = foundation.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS)
                ?? foundation.Symbol?.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS);
            return builtIn != null && builtIn.StorageType == StorageType.Double ? builtIn.AsDouble() : 0;
        }

        private void PlaceBreak(Document doc, ViewSection view, FamilySymbol symbol, XYZ a, XYZ b, bool vertical, List<XYZ> touched)
        {
            if (symbol.Family.FamilyPlacementType == FamilyPlacementType.CurveBasedDetail)
                doc.Create.NewFamilyInstance(Line.CreateBound(a, b), symbol, view);
            else
            {   // Break Line đặt theo điểm: đặt tại giữa đường cắt, xoay 90° khi cắt đứng (giả định family mặc định nằm ngang)
                XYZ mid = (a + b) / 2;
                var instance = doc.Create.NewFamilyInstance(mid, symbol, view);
                if (vertical)
                    ElementTransformUtils.RotateElement(doc, instance.Id, Line.CreateBound(mid, mid + view.ViewDirection), Math.PI / 2);
            }
            touched.Add(a); touched.Add(b);
        }
    }
}

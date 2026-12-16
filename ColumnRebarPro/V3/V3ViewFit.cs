using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace ColumnRebarPro.V3
{
    internal sealed partial class V3DrawingBuilder
    {
        // Các đối tượng không tính vào khung nội dung (đường extent của lưới/cao độ rất dài).
        private static readonly long[] FitIgnoredCategories =
        {
            (long)BuiltInCategory.OST_Levels, (long)BuiltInCategory.OST_Grids,
            (long)BuiltInCategory.OST_Cameras, (long)BuiltInCategory.OST_Viewports,
            (long)BuiltInCategory.OST_Viewers, (long)BuiltInCategory.OST_Views
        };

        // Thu CropBox ôm sát nội dung thật trong view (thép, kích thước, text, detail...), chỉ thu nhỏ,
        // không bao giờ mở rộng quá khung hiện tại. Gọi sau khi view đã có đủ annotation.
        // Nếu có minWorldZ (ví dụ đáy đài móng ở mặt cắt đứng), bỏ qua bounding box cọc/móng lồng và cắt đáy crop ngay tại minWorldZ.
        private void FitCrop(Document doc, View view, FamilyInstance table = null, double? minWorldZ = null)
        {
            if (!view.CropBoxActive) return;
            doc.Regenerate();
            BoundingBoxXYZ box = view.CropBox;
            Transform inverse = box.Transform.Inverse;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (Element e in new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType())
            {
                if (e.Category == null || FitIgnoredCategories.Contains(e.Category.Id.Value)) continue;
                if (minWorldZ.HasValue && e.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation) continue;
                BoundingBoxXYZ bb = e.get_BoundingBox(view);
                if (bb == null) continue;
                foreach (double x in new[] { bb.Min.X, bb.Max.X })
                    foreach (double y in new[] { bb.Min.Y, bb.Max.Y })
                        foreach (double z in new[] { bb.Min.Z, bb.Max.Z })
                        {
                            XYZ p = inverse.OfPoint(bb.Transform.OfPoint(new XYZ(x, y, z)));
                            if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                            if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                        }
            }
            bool hasVisibleBounds = minX <= maxX && minY <= maxY;
            double pad = V3Units.Ft(3 * view.Scale);   // chừa 3 mm trên giấy
            double tol = doc.Application.ShortCurveTolerance;
            var fitted = new BoundingBoxXYZ { Transform = box.Transform };
            double fitMinY = hasVisibleBounds ? Math.Max(box.Min.Y, minY - pad) : box.Min.Y;
            if (minWorldZ.HasValue)
            {
                XYZ worldFloor = new XYZ(view.Origin.X, view.Origin.Y, minWorldZ.Value);
                double floorLocalY = inverse.OfPoint(worldFloor).Y;
                // Cắt đáy mặt cắt đứng đúng tại vị trí đáy đài móng (không kéo xuống cọc bên dưới).
                fitMinY = floorLocalY;
            }
            fitted.Min = hasVisibleBounds
                ? new XYZ(Math.Max(box.Min.X, minX - pad), fitMinY, box.Min.Z) : new XYZ(box.Min.X, fitMinY, box.Min.Z);
            fitted.Max = hasVisibleBounds
                ? new XYZ(Math.Min(box.Max.X, maxX + pad), Math.Min(box.Max.Y, maxY + pad), box.Max.Z) : box.Max;
            if (table != null)
            {
                // A detail item outside the original crop may not appear in the view collector.
                var bounds = table.get_BoundingBox(view);
                if (bounds == null)
                    throw new InvalidOperationException("Không xác định được phạm vi bảng thép để mở rộng khung crop.");
                var corners = from x in new[] { bounds.Min.X, bounds.Max.X }
                              from y in new[] { bounds.Min.Y, bounds.Max.Y }
                              from z in new[] { bounds.Min.Z, bounds.Max.Z }
                              select inverse.OfPoint(bounds.Transform.OfPoint(new XYZ(x, y, z)));
                var points = corners.ToList();
                fitted.Min = new XYZ(Math.Min(fitted.Min.X, points.Min(p => p.X) - pad),
                    Math.Min(fitted.Min.Y, points.Min(p => p.Y) - pad), box.Min.Z);
                fitted.Max = new XYZ(Math.Max(fitted.Max.X, points.Max(p => p.X) + pad),
                    Math.Max(fitted.Max.Y, points.Max(p => p.Y) + pad), box.Max.Z);
            }
            else if (!hasVisibleBounds) return;
            if (fitted.Max.X - fitted.Min.X < tol || fitted.Max.Y - fitted.Min.Y < tol) return;
            view.CropBox = fitted;
            if (minWorldZ.HasValue)
            {
                // Bật Annotation Crop cho mặt cắt đứng để đường Trục/Cao độ không thò xuống dưới đáy móng làm tràn khổ A3.
                var annotCrop = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if (annotCrop != null && !annotCrop.IsReadOnly)
                {
                    annotCrop.Set(1);
                    try
                    {
                        var mgr = view.GetCropRegionShapeManager();
                        if (mgr != null)
                        {
                            double paperPad = V3Units.Ft(4);
                            mgr.BottomAnnotationCropOffset = paperPad;
                            mgr.TopAnnotationCropOffset = paperPad;
                            mgr.LeftAnnotationCropOffset = V3Units.Ft(8);
                            mgr.RightAnnotationCropOffset = V3Units.Ft(8);
                        }
                    }
                    catch { /* Một số template khóa kích thước annotation crop */ }
                }
                TrimVerticalGridsToCrop(doc, view, fitted);
            }
        }

        // Cắt ngắn đường Trục (Grid) 2D trong mặt cắt đứng theo đúng đáy móng và đỉnh crop,
        // tránh đường Trục 3D thò xuống dưới đáy móng làm tăng chiều cao viewport tràn khổ A3.
        private static void TrimVerticalGridsToCrop(Document doc, View view, BoundingBoxXYZ fitted)
        {
            if (doc == null || view == null || fitted == null) return;
            XYZ worldMin = fitted.Transform.OfPoint(fitted.Min);
            XYZ worldMax = fitted.Transform.OfPoint(fitted.Max);
            double zMin = Math.Min(worldMin.Z, worldMax.Z);
            double zMax = Math.Max(worldMin.Z, worldMax.Z);
            if (zMax - zMin <= V3Units.Ft(100)) return;

            foreach (Grid grid in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>())
            {
                try
                {
                    IList<Curve> curves = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view);
                    if (curves == null || curves.Count == 0)
                        curves = grid.GetCurvesInView(DatumExtentType.Model, view);
                    if (curves == null || curves.Count == 0) continue;
                    Line line = curves[0] as Line;
                    if (line == null) continue;
                    XYZ a = line.GetEndPoint(0), b = line.GetEndPoint(1);
                    if (Math.Abs(b.Z - a.Z) < 1e-4) continue;
                    bool aLower = a.Z < b.Z;
                    XYZ lowPt = aLower ? new XYZ(a.X, a.Y, zMin) : new XYZ(b.X, b.Y, zMin);
                    XYZ highPt = aLower ? new XYZ(b.X, b.Y, zMax) : new XYZ(a.X, a.Y, zMax);
                    Line trimmed = aLower ? Line.CreateBound(lowPt, highPt) : Line.CreateBound(highPt, lowPt);
                    grid.SetDatumExtentType(DatumEnds.End0, view, DatumExtentType.ViewSpecific);
                    grid.SetDatumExtentType(DatumEnds.End1, view, DatumExtentType.ViewSpecific);
                    grid.SetCurveInView(DatumExtentType.ViewSpecific, view, trimmed);
                }
                catch { /* Giữ nguyên nếu trục bị khóa bởi scope box hoặc template */ }
            }
        }

        // Canh giữa tiêu đề viewport (số hiệu view + tên + tỷ lệ) dưới khung view,
        // và kéo đường gạch dưới tiêu đề dài đúng bằng bề rộng viewport.
        private void CenterViewportTitle(Document doc, Viewport port)
        {
            Outline box = port.GetBoxOutline();
            double boxWidth = box.MaximumPoint.X - box.MinimumPoint.X;
            try { port.LabelLineLength = boxWidth; } catch { /* loại tiêu đề không có đường gạch */ }
            doc.Regenerate();
            Outline label = port.GetLabelOutline();
            double shift = (box.MinimumPoint.X + box.MaximumPoint.X) / 2 - (label.MinimumPoint.X + label.MaximumPoint.X) / 2;
            if (Math.Abs(shift) > 1e-6)
                port.LabelOffset = port.LabelOffset + new XYZ(shift, 0, 0);
        }
    }
}

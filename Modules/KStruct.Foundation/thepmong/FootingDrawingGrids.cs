using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    /// <summary>
    /// Adjusts 2D view-specific Grid extents on generated footing views (plans & sections)
    /// so every grid line extends cleanly to 4 mm (paper) beyond the outermost dimension line.
    /// </summary>
    internal static class FootingDrawingGrids
    {
        internal const double GridPastOuterDimPaperMm = 4.0;

        internal static void AdjustInView(
            Document doc,
            FamilyInstance footing,
            View view,
            FootingDrawingProfile profile,
            IList<string> warnings)
        {
            if (doc == null || footing == null || view == null || profile == null) return;

            var grids = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Grid))
                .Cast<Grid>()
                .ToList();
            if (grids.Count == 0) return;

            List<XYZ> vertices;
            try { vertices = FootingDrawingGeometry.WorldVertices(footing); }
            catch { return; }
            if (vertices == null || vertices.Count == 0) return;

            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ normal = view.ViewDirection.Normalize();
            double scale = Math.Max(1, view.Scale);

            double dimOffMm = Math.Max(1.0, profile.DimensionOffsetPaperMm);
            double dimGapMm = Math.Max(1.0, profile.DimensionGapPaperMm);
            double outerPaperMm = dimOffMm + dimGapMm + GridPastOuterDimPaperMm;
            double marginFeet = UnitUtils.ConvertToInternalUnits(outerPaperMm * scale, UnitTypeId.Millimeters);
            double sectionTopMarginFeet = UnitUtils.ConvertToInternalUnits(10.0 * scale, UnitTypeId.Millimeters);

            double minR = vertices.Min(p => p.DotProduct(right));
            double maxR = vertices.Max(p => p.DotProduct(right));
            double minU = vertices.Min(p => p.DotProduct(up));
            double maxU = vertices.Max(p => p.DotProduct(up));

            bool isSection = view is ViewSection && !view.IsCallout;
            if (isSection)
            {
                // Include 2D pile symbols so bottom grid end clears below the horizontal section dims too.
                foreach (FamilyInstance pileSym in FootingDrawingDetailState.Annotations(view, footing, FootingPileSectionDetailBuilder.Kind)
                    .OfType<FamilyInstance>().Where(f => !f.IsHidden(view)))
                {
                    BoundingBoxXYZ symBox = pileSym.get_BoundingBox(view);
                    if (symBox == null) continue;
                    double symMinU = Math.Min(symBox.Min.DotProduct(up), symBox.Max.DotProduct(up));
                    if (symMinU < minU) minU = symMinU;
                }
            }

            foreach (Grid grid in grids)
            {
                try
                {
                    grid.SetDatumExtentType(DatumEnds.End0, view, DatumExtentType.ViewSpecific);
                    grid.SetDatumExtentType(DatumEnds.End1, view, DatumExtentType.ViewSpecific);
                    IList<Curve> curves = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view);
                    if (curves == null || curves.Count == 0) continue;
                    if (!(curves[0] is Line line)) continue;

                    XYZ p0 = line.GetEndPoint(0);
                    XYZ p1 = line.GetEndPoint(1);
                    XYZ dir = (p1 - p0).Normalize();

                    double alongRight = Math.Abs(dir.DotProduct(right));
                    double alongUp = Math.Abs(dir.DotProduct(up));
                    if (alongRight < 0.7 && alongUp < 0.7) continue;

                    XYZ axis = alongRight >= alongUp ? right : up;
                    double targetMin, targetMax;
                    if (alongRight >= alongUp)
                    {
                        targetMin = minR - marginFeet;
                        targetMax = maxR + marginFeet;
                    }
                    else if (isSection)
                    {
                        targetMin = minU - marginFeet;
                        targetMax = maxU + sectionTopMarginFeet;
                    }
                    else
                    {
                        targetMin = minU - marginFeet;
                        targetMax = maxU + marginFeet;
                    }

                    // Preserve original direction orientation (End0 -> End1)
                    bool forward = dir.DotProduct(axis) >= 0;
                    double cur0 = p0.DotProduct(axis);
                    double cur1 = p1.DotProduct(axis);
                    XYZ newP0 = p0 + axis * ((forward ? targetMin : targetMax) - cur0);
                    XYZ newP1 = p1 + axis * ((forward ? targetMax : targetMin) - cur1);

                    // Keep points on the grid's original plane along view normal
                    double n0 = p0.DotProduct(normal);
                    newP0 += normal * (n0 - newP0.DotProduct(normal));
                    newP1 += normal * (n0 - newP1.DotProduct(normal));

                    if (newP0.DistanceTo(newP1) <= doc.Application.ShortCurveTolerance) continue;
                    grid.SetCurveInView(DatumExtentType.ViewSpecific, view, Line.CreateBound(newP0, newP1));
                }
                catch
                {
                    // Skip grids locked or non-linear in this view without failing the drawing creation.
                }
            }

            // Ensure Annotation Crop allows Grid bubbles sitting 4 mm outside the outer dimension lines.
            try
            {
                var crop = view.GetCropRegionShapeManager();
                if (crop != null && crop.CanHaveAnnotationCrop)
                {
                    double bubbleClearance = UnitUtils.ConvertToInternalUnits(outerPaperMm + 10.0, UnitTypeId.Millimeters);
                    if (crop.LeftAnnotationCropOffset < bubbleClearance) crop.LeftAnnotationCropOffset = bubbleClearance;
                    if (crop.RightAnnotationCropOffset < bubbleClearance) crop.RightAnnotationCropOffset = bubbleClearance;
                    if (crop.TopAnnotationCropOffset < bubbleClearance) crop.TopAnnotationCropOffset = bubbleClearance;
                    if (crop.BottomAnnotationCropOffset < bubbleClearance) crop.BottomAnnotationCropOffset = bubbleClearance;
                }
            }
            catch { }
        }
    }
}

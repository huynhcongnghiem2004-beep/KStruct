using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    public sealed class GridAxisDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        /// <summary>True when grid line runs parallel to Y (measures along X).</summary>
        public bool IsVertical { get; set; }
        /// <summary>X coordinate (mm) for vertical grids, or Y coordinate (mm) for horizontal grids.</summary>
        public double CoordMm { get; set; }
        /// <summary>Minimum coordinate along the grid line (Y for vertical, X for horizontal), in mm.</summary>
        public double ExtentMinMm { get; set; }
        /// <summary>Maximum coordinate along the grid line (Y for vertical, X for horizontal), in mm.</summary>
        public double ExtentMaxMm { get; set; }
    }

    public enum GridDimSide
    {
        Bottom,
        Top,
        Left,
        Right
    }

    public sealed class GridDimChainPlan
    {
        public GridDimSide Side { get; set; }
        /// <summary>1 = span-by-span between consecutive grids; 2 = overall (first to last grid).</summary>
        public int Tier { get; set; }
        public List<string> GridIds { get; set; } = new List<string>();
        public Point2D StartMm { get; set; }
        public Point2D EndMm { get; set; }
    }

    public sealed class GridDimensionSettings
    {
        public double FirstOffsetPaperMm { get; set; } = 8.0;
        public double TierGapPaperMm { get; set; } = 7.0;
        public double BubbleClearancePaperMm { get; set; } = 12.0;
        public double CaptureToleranceMm { get; set; } = 6000.0;
        public double DuplicateToleranceMm { get; set; } = 1.0;
        public bool AllFourSides { get; set; } = true;
    }

    public static class GridDimensionPlanner
    {
        public static double RequiredCropMarginMm(int scale, GridDimensionSettings settings)
        {
            var s = settings ?? new GridDimensionSettings();
            int safeScale = Math.Max(1, scale);
            return (s.FirstOffsetPaperMm + s.TierGapPaperMm + s.BubbleClearancePaperMm) * safeScale;
        }

        public static List<GridDimChainPlan> Plan(
            IEnumerable<GridAxisDto> grids,
            BoundingBox2D slabBoundsMm,
            int scale,
            GridDimensionSettings settings)
        {
            var result = new List<GridDimChainPlan>();
            if (grids == null || slabBoundsMm.Width < 200.0 || slabBoundsMm.Height < 200.0)
                return result;

            var s = settings ?? new GridDimensionSettings();
            int safeScale = Math.Max(1, scale);
            double off1 = Math.Max(0.0, s.FirstOffsetPaperMm) * safeScale;
            double off2 = off1 + Math.Max(0.0, s.TierGapPaperMm) * safeScale;
            double tol = Math.Max(0.0, s.CaptureToleranceMm);
            double dupTol = Math.Max(1e-3, s.DuplicateToleranceMm);

            var vertGrids = FilterAndDeduplicate(
                grids.Where(g => g != null && g.IsVertical),
                coordMin: slabBoundsMm.MinX - tol,
                coordMax: slabBoundsMm.MaxX + tol,
                extentMin: slabBoundsMm.MinY - tol,
                extentMax: slabBoundsMm.MaxY + tol,
                dupTol);

            var horizGrids = FilterAndDeduplicate(
                grids.Where(g => g != null && !g.IsVertical),
                coordMin: slabBoundsMm.MinY - tol,
                coordMax: slabBoundsMm.MaxY + tol,
                extentMin: slabBoundsMm.MinX - tol,
                extentMax: slabBoundsMm.MaxX + tol,
                dupTol);

            // Anchor dimension lines outside the union of slab bounds and included grids
            // so dims never land inside a cantilever bay or cross another grid line.
            double anchorMinX = slabBoundsMm.MinX;
            double anchorMaxX = slabBoundsMm.MaxX;
            double anchorMinY = slabBoundsMm.MinY;
            double anchorMaxY = slabBoundsMm.MaxY;
            if (vertGrids.Count > 0)
            {
                anchorMinX = Math.Min(anchorMinX, vertGrids.First().CoordMm);
                anchorMaxX = Math.Max(anchorMaxX, vertGrids.Last().CoordMm);
            }
            if (horizGrids.Count > 0)
            {
                anchorMinY = Math.Min(anchorMinY, horizGrids.First().CoordMm);
                anchorMaxY = Math.Max(anchorMaxY, horizGrids.Last().CoordMm);
            }

            if (vertGrids.Count >= 2)
            {
                double x0 = vertGrids.First().CoordMm;
                double x1 = vertGrids.Last().CoordMm;
                var allIds = vertGrids.Select(g => g.Id).ToList();
                var overallIds = new List<string> { vertGrids.First().Id, vertGrids.Last().Id };

                // Bottom (always)
                double yBot1 = anchorMinY - off1;
                result.Add(new GridDimChainPlan
                {
                    Side = GridDimSide.Bottom,
                    Tier = 1,
                    GridIds = new List<string>(allIds),
                    StartMm = new Point2D(x0, yBot1),
                    EndMm = new Point2D(x1, yBot1)
                });
                if (vertGrids.Count > 2)
                {
                    double yBot2 = anchorMinY - off2;
                    result.Add(new GridDimChainPlan
                    {
                        Side = GridDimSide.Bottom,
                        Tier = 2,
                        GridIds = new List<string>(overallIds),
                        StartMm = new Point2D(x0, yBot2),
                        EndMm = new Point2D(x1, yBot2)
                    });
                }

                // Top (when AllFourSides)
                if (s.AllFourSides)
                {
                    double yTop1 = anchorMaxY + off1;
                    result.Add(new GridDimChainPlan
                    {
                        Side = GridDimSide.Top,
                        Tier = 1,
                        GridIds = new List<string>(allIds),
                        StartMm = new Point2D(x0, yTop1),
                        EndMm = new Point2D(x1, yTop1)
                    });
                    if (vertGrids.Count > 2)
                    {
                        double yTop2 = anchorMaxY + off2;
                        result.Add(new GridDimChainPlan
                        {
                            Side = GridDimSide.Top,
                            Tier = 2,
                            GridIds = new List<string>(overallIds),
                            StartMm = new Point2D(x0, yTop2),
                            EndMm = new Point2D(x1, yTop2)
                        });
                    }
                }
            }

            if (horizGrids.Count >= 2)
            {
                double y0 = horizGrids.First().CoordMm;
                double y1 = horizGrids.Last().CoordMm;
                var allIds = horizGrids.Select(g => g.Id).ToList();
                var overallIds = new List<string> { horizGrids.First().Id, horizGrids.Last().Id };

                // Left (always)
                double xLeft1 = anchorMinX - off1;
                result.Add(new GridDimChainPlan
                {
                    Side = GridDimSide.Left,
                    Tier = 1,
                    GridIds = new List<string>(allIds),
                    StartMm = new Point2D(xLeft1, y0),
                    EndMm = new Point2D(xLeft1, y1)
                });
                if (horizGrids.Count > 2)
                {
                    double xLeft2 = anchorMinX - off2;
                    result.Add(new GridDimChainPlan
                    {
                        Side = GridDimSide.Left,
                        Tier = 2,
                        GridIds = new List<string>(overallIds),
                        StartMm = new Point2D(xLeft2, y0),
                        EndMm = new Point2D(xLeft2, y1)
                    });
                }

                // Right (when AllFourSides)
                if (s.AllFourSides)
                {
                    double xRight1 = anchorMaxX + off1;
                    result.Add(new GridDimChainPlan
                    {
                        Side = GridDimSide.Right,
                        Tier = 1,
                        GridIds = new List<string>(allIds),
                        StartMm = new Point2D(xRight1, y0),
                        EndMm = new Point2D(xRight1, y1)
                    });
                    if (horizGrids.Count > 2)
                    {
                        double xRight2 = anchorMaxX + off2;
                        result.Add(new GridDimChainPlan
                        {
                            Side = GridDimSide.Right,
                            Tier = 2,
                            GridIds = new List<string>(overallIds),
                            StartMm = new Point2D(xRight2, y0),
                            EndMm = new Point2D(xRight2, y1)
                        });
                    }
                }
            }

            return result;
        }

        private static List<GridAxisDto> FilterAndDeduplicate(
            IEnumerable<GridAxisDto> candidates,
            double coordMin,
            double coordMax,
            double extentMin,
            double extentMax,
            double dupTol)
        {
            var filtered = new List<GridAxisDto>();
            foreach (var g in candidates)
            {
                if (g.CoordMm < coordMin || g.CoordMm > coordMax)
                    continue;

                double gMin = Math.Min(g.ExtentMinMm, g.ExtentMaxMm);
                double gMax = Math.Max(g.ExtentMinMm, g.ExtentMaxMm);
                if (gMax < extentMin || gMin > extentMax)
                    continue;

                filtered.Add(g);
            }

            filtered.Sort((a, b) => a.CoordMm.CompareTo(b.CoordMm));

            var deduped = new List<GridAxisDto>();
            foreach (var g in filtered)
            {
                if (deduped.Count == 0 || Math.Abs(g.CoordMm - deduped[deduped.Count - 1].CoordMm) > dupTol)
                {
                    deduped.Add(g);
                }
            }

            return deduped;
        }
    }
}

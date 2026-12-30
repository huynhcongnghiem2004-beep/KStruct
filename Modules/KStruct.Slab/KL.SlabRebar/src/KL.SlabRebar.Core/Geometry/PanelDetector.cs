using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Geometry
{
    public sealed class SupportLine2D
    {
        public string SupportId { get; set; } = string.Empty;
        public Segment2D Segment { get; set; }
    }

    /// <summary>
    /// Detects rectangular/orthogonal slab panels from slab outer bounds and support axes
    /// (supports simple grids and T-junctions). Complex non-orthogonal support graphs are
    /// flagged ReviewRequired.
    /// </summary>
    public sealed class PanelDetector
    {
        public List<PanelDto> DetectGridPanels(
            SlabGeometryDto slab,
            IReadOnlyList<SupportLine2D> supportLines,
            ToleranceConfig tol = null)
        {
            tol = tol ?? ToleranceConfig.Default;
            var panels = new List<PanelDto>();
            if (slab == null || slab.OuterLoops == null || slab.OuterLoops.Count == 0)
                return panels;

            var allOuterPts = slab.OuterLoops.SelectMany(l => l.Vertices).ToList();
            var bounds = Polygon2DMath.GetBounds(allOuterPts);
            if (bounds.Width < tol.ShortCurveMm || bounds.Height < tol.ShortCurveMm)
                return panels;

            var xCoords = new List<double> { bounds.MinX, bounds.MaxX };
            var yCoords = new List<double> { bounds.MinY, bounds.MaxY };
            bool hasSkewedSupport = false;

            if (supportLines != null)
            {
                foreach (var sup in supportLines)
                {
                    double dx = Math.Abs(sup.Segment.End.X - sup.Segment.Start.X);
                    double dy = Math.Abs(sup.Segment.End.Y - sup.Segment.Start.Y);
                    if (dx <= tol.PanelSnapMm && dy > tol.ShortCurveMm)
                    {
                        double x = 0.5 * (sup.Segment.Start.X + sup.Segment.End.X);
                        if (x >= bounds.MinX - tol.PanelSnapMm && x <= bounds.MaxX + tol.PanelSnapMm)
                            xCoords.Add(Math.Max(bounds.MinX, Math.Min(bounds.MaxX, x)));
                    }
                    else if (dy <= tol.PanelSnapMm && dx > tol.ShortCurveMm)
                    {
                        double y = 0.5 * (sup.Segment.Start.Y + sup.Segment.End.Y);
                        if (y >= bounds.MinY - tol.PanelSnapMm && y <= bounds.MaxY + tol.PanelSnapMm)
                            yCoords.Add(Math.Max(bounds.MinY, Math.Min(bounds.MaxY, y)));
                    }
                    else if (sup.Segment.Length > tol.ShortCurveMm)
                    {
                        hasSkewedSupport = true;
                    }
                }
            }

            var xs = DeduplicateSorted(xCoords, tol.PanelSnapMm);
            var ys = DeduplicateSorted(yCoords, tol.PanelSnapMm);

            int idx = 1;
            for (int ix = 0; ix < xs.Count - 1; ix++)
            {
                for (int iy = 0; iy < ys.Count - 1; iy++)
                {
                    double x0 = xs[ix], x1 = xs[ix + 1];
                    double y0 = ys[iy], y1 = ys[iy + 1];
                    var mid = new Point2D(0.5 * (x0 + x1), 0.5 * (y0 + y1));

                    bool insideOuter = slab.OuterLoops.Any(o => Polygon2DMath.ContainsPoint(o.Vertices, mid, tol.PointMergeMm));
                    bool insideHole = slab.InnerLoops.Any(h => Polygon2DMath.ContainsPoint(h.Vertices, mid, tol.PointMergeMm));
                    if (!insideOuter || insideHole) continue;

                    var boundary = new List<Point2D>
                    {
                        new Point2D(x0, y0),
                        new Point2D(x1, y0),
                        new Point2D(x1, y1),
                        new Point2D(x0, y1)
                    };

                    string stableId = $"{slab.HostUniqueId}:P{Math.Round(mid.X):0}_{Math.Round(mid.Y):0}";
                    panels.Add(new PanelDto
                    {
                        PanelId = stableId,
                        HostUniqueId = slab.HostUniqueId,
                        Label = $"O-{idx:00}",
                        Boundary = boundary,
                        AreaMm2 = (x1 - x0) * (y1 - y0),
                        SpanXMm = x1 - x0,
                        SpanYMm = y1 - y0,
                        ReviewRequired = hasSkewedSupport,
                        ReviewReason = hasSkewedSupport ? "Phát hiện cấu kiện gối xiên; cần kỹ sư kiểm tra ranh ô sàn." : string.Empty
                    });
                    idx++;
                }
            }

            return panels;
        }

        private static List<double> DeduplicateSorted(List<double> values, double snapTolMm)
        {
            values.Sort();
            var unique = new List<double>();
            foreach (var v in values)
            {
                if (unique.Count == 0 || Math.Abs(v - unique[unique.Count - 1]) > snapTolMm)
                    unique.Add(v);
            }
            return unique;
        }
    }
}

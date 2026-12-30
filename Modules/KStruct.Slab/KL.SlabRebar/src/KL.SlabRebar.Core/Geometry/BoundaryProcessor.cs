using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Geometry
{
    public sealed class ValidRegionResult
    {
        public bool IsValid { get; set; }
        public List<List<Point2D>> OuterRegionsCcw { get; set; } = new List<List<Point2D>>();
        public List<List<Point2D>> ExpandedHolesCw { get; set; } = new List<List<Point2D>>();
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public sealed class BoundaryProcessor
    {
        public (List<PolygonLoop> Outers, List<PolygonLoop> Holes, List<ReviewResult> Diagnostics) ClassifyLoops(
            IReadOnlyList<PolygonLoop> rawLoops,
            ToleranceConfig tol = null)
        {
            tol = tol ?? ToleranceConfig.Default;
            var outers = new List<PolygonLoop>();
            var holes = new List<PolygonLoop>();
            var diagnostics = new List<ReviewResult>();

            if (rawLoops == null || rawLoops.Count == 0)
            {
                diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "GEO_EMPTY_LOOPS",
                    Message = "Không tìm thấy đường bao sàn hợp lệ."
                });
                return (outers, holes, diagnostics);
            }

            var cleaned = new List<(PolygonLoop Loop, double Area, Point2D Probe)>();
            foreach (var raw in rawLoops)
            {
                var verts = Polygon2DMath.RemoveDuplicateVertices(raw.Vertices, tol.PointMergeMm);
                if (verts.Count < 3)
                {
                    diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "GEO_DEGENERATE_LOOP",
                        Message = $"Đường bao '{raw.Id}' suy biến (ít hơn 3 đỉnh)."
                    });
                    continue;
                }
                if (Polygon2DMath.HasSelfIntersection(verts, tol.PointMergeMm * 0.01))
                {
                    diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "GEO_SELF_INTERSECT",
                        Message = $"Đường bao '{raw.Id}' bị tự cắt nhau."
                    });
                    continue;
                }
                if (Polygon2DMath.Area(verts) < tol.AreaEpsilonMm2)
                {
                    diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "GEO_DEGENERATE_LOOP",
                        Message = $"Đường bao '{raw.Id}' suy biến (diện tích quá nhỏ)."
                    });
                    continue;
                }
                cleaned.Add((new PolygonLoop
                {
                    Id = raw.Id,
                    Vertices = verts,
                    IsFromArcTessellation = raw.IsFromArcTessellation
                }, Polygon2DMath.Area(verts), Polygon2DMath.Centroid(verts)));
            }

            // Sort descending by area so nesting depth can be determined by containment count.
            cleaned = cleaned.OrderByDescending(x => x.Area).ToList();
            for (int i = 0; i < cleaned.Count; i++)
            {
                var item = cleaned[i];
                int depth = 0;
                for (int j = 0; j < i; j++)
                {
                    if (Polygon2DMath.ContainsPoint(cleaned[j].Loop.Vertices, item.Probe, tol.PointMergeMm))
                        depth++;
                }

                bool isHole = (depth % 2) == 1;
                item.Loop.IsHole = isHole;
                item.Loop.Vertices = Polygon2DMath.EnsureWinding(item.Loop.Vertices, ccw: !isHole);
                if (isHole) holes.Add(item.Loop);
                else outers.Add(item.Loop);
            }

            return (outers, holes, diagnostics);
        }

        public ValidRegionResult BuildValidCenterRegion(
            SlabGeometryDto slab,
            double sideInsetMm)
        {
            var tol = slab.Tolerance ?? ToleranceConfig.Default;
            var result = new ValidRegionResult();

            if (slab.SupportStatus != SlabSupportStatus.Supported)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "HOST_UNSUPPORTED",
                    Message = $"Sàn không được hỗ trợ: {slab.SupportStatus}."
                });
                return result;
            }

            var allRaw = new List<PolygonLoop>();
            if (slab.OuterLoops != null) allRaw.AddRange(slab.OuterLoops);
            if (slab.InnerLoops != null) allRaw.AddRange(slab.InnerLoops);

            var classified = ClassifyLoops(allRaw, tol);
            result.Diagnostics.AddRange(classified.Diagnostics);

            if (classified.Outers.Count == 0 || result.Diagnostics.Any(d => d.Severity == ReviewSeverity.Error))
                return result;

            foreach (var outer in classified.Outers)
            {
                var inset = Polygon2DMath.OffsetPolygon(outer.Vertices, sideInsetMm, tol.PointMergeMm * 0.01);
                if (inset.Count < 3)
                {
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "OFFSET_COLLAPSE",
                        Message = $"Vùng hợp lệ bị triệt tiêu khi offset vào trong {sideInsetMm:F1} mm cho biên '{outer.Id}'.",
                        ExpectedValue = sideInsetMm,
                        Unit = "mm"
                    });
                    continue;
                }
                result.OuterRegionsCcw.Add(inset);
            }

            foreach (var hole in classified.Holes)
            {
                // Hole stored CW; ensure CCW before negative offset (expand outward into concrete).
                var holeCcw = Polygon2DMath.EnsureWinding(hole.Vertices, ccw: true);
                var expanded = Polygon2DMath.OffsetPolygon(holeCcw, -sideInsetMm, tol.PointMergeMm * 0.01);
                if (expanded.Count >= 3)
                {
                    result.ExpandedHolesCw.Add(Polygon2DMath.EnsureWinding(expanded, ccw: false));
                }
                else
                {
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Warning,
                        Code = "HOLE_OFFSET_WARNING",
                        Message = $"Không thể mở rộng lỗ mở '{hole.Id}' theo cover {sideInsetMm:F1} mm."
                    });
                }
            }

            result.IsValid = result.OuterRegionsCcw.Count > 0 && !result.Diagnostics.Any(d => d.Severity == ReviewSeverity.Error);
            return result;
        }
    }
}

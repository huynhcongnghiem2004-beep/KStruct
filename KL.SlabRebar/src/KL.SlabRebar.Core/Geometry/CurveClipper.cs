using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Geometry
{
    public sealed class ClipResult
    {
        public List<Segment2D> Segments { get; set; } = new List<Segment2D>();
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    /// <summary>
    /// Clips a finite 2D centerline segment against valid outer polygon(s) minus expanded hole polygon(s).
    /// Handles concave L-shapes, multiple holes, tangent grazing, duplicate intersections, and short slivers.
    /// </summary>
    public sealed class CurveClipper
    {
        public ClipResult ClipSegment(
            Segment2D line,
            ValidRegionResult validRegion,
            ToleranceConfig tol = null)
        {
            tol = tol ?? ToleranceConfig.Default;
            var output = new ClipResult();
            double len = line.Length;
            if (len < tol.ShortCurveMm)
            {
                output.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "CLIP_SHORT_INPUT",
                    Message = $"Đoạn đầu vào quá ngắn ({len:F2} mm < {tol.ShortCurveMm:F2} mm).",
                    ActualValue = len,
                    ExpectedValue = tol.ShortCurveMm,
                    Unit = "mm"
                });
                return output;
            }

            if (validRegion == null || !validRegion.IsValid)
            {
                output.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "CLIP_INVALID_REGION",
                    Message = "Không thể cắt thanh do vùng hợp lệ không khả dụng."
                });
                return output;
            }

            var tValues = new List<double> { 0.0, 1.0 };
            foreach (var outer in validRegion.OuterRegionsCcw)
                AddPolygonIntersections(line, outer, tValues, tol);
            foreach (var hole in validRegion.ExpandedHolesCw)
                AddPolygonIntersections(line, hole, tValues, tol);

            // Sort and deduplicate parameters within tolerance.
            tValues.Sort();
            double tTol = Math.Max(1e-7, (tol.PointMergeMm * 0.01) / len);
            var unique = new List<double> { tValues[0] };
            for (int i = 1; i < tValues.Count; i++)
            {
                if (tValues[i] - unique[unique.Count - 1] > tTol)
                    unique.Add(tValues[i]);
            }

            var d = line.End - line.Start;
            for (int i = 0; i < unique.Count - 1; i++)
            {
                double t0 = unique[i];
                double t1 = unique[i + 1];
                double segLen = (t1 - t0) * len;
                if (segLen < tol.ShortCurveMm)
                {
                    continue; // Short sliver skipped, check if any valid segments emitted below.
                }

                double tm = 0.5 * (t0 + t1);
                var mid = line.Start + d * tm;
                bool inOuter = validRegion.OuterRegionsCcw.Any(p => Polygon2DMath.ContainsPoint(p, mid, tol.PointMergeMm * 0.05));
                bool inHole = validRegion.ExpandedHolesCw.Any(h => IsStrictlyInsideHole(h, mid, tol.PointMergeMm * 0.05));

                if (inOuter && !inHole)
                {
                    var p0 = line.Start + d * t0;
                    var p1 = line.Start + d * t1;
                    // Merge adjacent collinear intervals if touching.
                    if (output.Segments.Count > 0 && output.Segments[output.Segments.Count - 1].End.DistanceTo(p0) <= tol.PointMergeMm * 0.1)
                    {
                        var prev = output.Segments[output.Segments.Count - 1];
                        output.Segments[output.Segments.Count - 1] = new Segment2D(prev.Start, p1);
                    }
                    else
                    {
                        output.Segments.Add(new Segment2D(p0, p1));
                    }
                }
            }

            // Re-validate final segment lengths and log skipped short segments.
            for (int i = output.Segments.Count - 1; i >= 0; i--)
            {
                if (output.Segments[i].Length < tol.ShortCurveMm)
                {
                    output.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Warning,
                        Code = "CLIP_SLIVER_SKIPPED",
                        Message = $"Bỏ qua đoạn thép vụn {output.Segments[i].Length:F2} mm (< {tol.ShortCurveMm:F2} mm).",
                        ActualValue = output.Segments[i].Length,
                        ExpectedValue = tol.ShortCurveMm,
                        Unit = "mm"
                    });
                    output.Segments.RemoveAt(i);
                }
            }

            return output;
        }

        private static bool IsStrictlyInsideHole(IReadOnlyList<Point2D> holePolygon, Point2D p, double tolMm)
        {
            // Points on the hole boundary are allowed (tangent/grazing cover edge); strictly inside is excluded.
            int n = holePolygon.Count;
            for (int i = 0; i < n; i++)
            {
                if (Polygon2DMath.IsPointOnSegment(p, holePolygon[i], holePolygon[(i + 1) % n], tolMm))
                    return false;
            }
            return Polygon2DMath.ContainsPoint(holePolygon, p, tolMm);
        }

        private static void AddPolygonIntersections(Segment2D line, IReadOnlyList<Point2D> polygon, List<double> tValues, ToleranceConfig tol)
        {
            var r = line.End - line.Start;
            int n = polygon.Count;
            for (int i = 0; i < n; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % n];
                var s = b - a;
                double denom = r.Cross(s);
                var qmp = a - line.Start;

                if (Math.Abs(denom) < 1e-9)
                {
                    // Collinear overlap: add projected endpoints if within [0,1].
                    if (Math.Abs(qmp.Cross(r)) < tol.PointMergeMm * r.Length)
                    {
                        double r2 = r.Dot(r);
                        if (r2 > 1e-12)
                        {
                            double ta = (a - line.Start).Dot(r) / r2;
                            double tb = (b - line.Start).Dot(r) / r2;
                            if (ta > 0 && ta < 1) tValues.Add(ta);
                            if (tb > 0 && tb < 1) tValues.Add(tb);
                        }
                    }
                    continue;
                }

                double t = qmp.Cross(s) / denom;
                double u = qmp.Cross(r) / denom;
                if (t >= -1e-7 && t <= 1.0 + 1e-7 && u >= -1e-7 && u <= 1.0 + 1e-7)
                {
                    double clampedT = Math.Max(0.0, Math.Min(1.0, t));
                    tValues.Add(clampedT);
                }
            }
        }
    }
}

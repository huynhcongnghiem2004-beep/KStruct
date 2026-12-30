using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Geometry
{
    public static class Polygon2DMath
    {
        public static double SignedArea(IReadOnlyList<Point2D> vertices)
        {
            if (vertices == null || vertices.Count < 3) return 0;
            double sum = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                var a = vertices[i];
                var b = vertices[(i + 1) % vertices.Count];
                sum += (a.X * b.Y - b.X * a.Y);
            }
            return sum * 0.5;
        }

        public static double Area(IReadOnlyList<Point2D> vertices) => Math.Abs(SignedArea(vertices));

        public static bool IsCounterClockwise(IReadOnlyList<Point2D> vertices) => SignedArea(vertices) > 0;

        public static List<Point2D> EnsureWinding(IReadOnlyList<Point2D> vertices, bool ccw)
        {
            var copy = vertices.ToList();
            if (IsCounterClockwise(copy) != ccw)
                copy.Reverse();
            return copy;
        }

        public static List<Point2D> RemoveDuplicateVertices(IReadOnlyList<Point2D> vertices, double tolMm)
        {
            var result = new List<Point2D>();
            if (vertices == null) return result;
            foreach (var p in vertices)
            {
                if (result.Count == 0 || result[result.Count - 1].DistanceTo(p) > tolMm)
                    result.Add(p);
            }
            if (result.Count > 1 && result[0].DistanceTo(result[result.Count - 1]) <= tolMm)
                result.RemoveAt(result.Count - 1);
            return result;
        }

        public static BoundingBox2D GetBounds(IReadOnlyList<Point2D> vertices)
        {
            if (vertices == null || vertices.Count == 0)
                return new BoundingBox2D(0, 0, 0, 0);
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in vertices)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new BoundingBox2D(minX, minY, maxX, maxY);
        }

        public static Point2D Centroid(IReadOnlyList<Point2D> vertices)
        {
            double a = SignedArea(vertices);
            if (Math.Abs(a) < 1e-9)
            {
                double sx = 0, sy = 0;
                foreach (var p in vertices) { sx += p.X; sy += p.Y; }
                return vertices.Count == 0 ? new Point2D(0, 0) : new Point2D(sx / vertices.Count, sy / vertices.Count);
            }
            double cx = 0, cy = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                var p0 = vertices[i];
                var p1 = vertices[(i + 1) % vertices.Count];
                double cross = p0.X * p1.Y - p1.X * p0.Y;
                cx += (p0.X + p1.X) * cross;
                cy += (p0.Y + p1.Y) * cross;
            }
            return new Point2D(cx / (6.0 * a), cy / (6.0 * a));
        }

        public static bool ContainsPoint(IReadOnlyList<Point2D> polygon, Point2D point, double edgeTolMm = 1e-6)
        {
            if (polygon == null || polygon.Count < 3) return false;
            bool inside = false;
            int n = polygon.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                var a = polygon[j];
                var b = polygon[i];
                if (IsPointOnSegment(point, a, b, edgeTolMm))
                    return true;

                bool intersects = ((a.Y > point.Y) != (b.Y > point.Y)) &&
                                  (point.X < (b.X - a.X) * (point.Y - a.Y) / ((b.Y - a.Y) + 1e-18) + a.X);
                if (intersects) inside = !inside;
            }
            return inside;
        }

        public static bool IsPointOnSegment(Point2D p, Point2D a, Point2D b, double tolMm)
        {
            double segLen = a.DistanceTo(b);
            if (segLen < tolMm) return p.DistanceTo(a) <= tolMm;
            double cross = Math.Abs((b - a).Cross(p - a));
            if (cross / segLen > tolMm) return false;
            double dot = (p - a).Dot(b - a);
            return dot >= -tolMm * segLen && dot <= segLen * segLen + tolMm * segLen;
        }

        public static bool HasSelfIntersection(IReadOnlyList<Point2D> polygon, double tolMm = 1e-6)
        {
            int n = polygon.Count;
            if (n < 4) return false;
            for (int i = 0; i < n; i++)
            {
                var a1 = polygon[i];
                var a2 = polygon[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    var b1 = polygon[j];
                    var b2 = polygon[(j + 1) % n];
                    if (SegmentsProperlyIntersect(a1, a2, b1, b2, tolMm))
                        return true;
                }
            }
            return false;
        }

        public static bool SegmentsProperlyIntersect(Point2D a1, Point2D a2, Point2D b1, Point2D b2, double tol = 1e-6)
        {
            double d1 = (a2 - a1).Cross(b1 - a1);
            double d2 = (a2 - a1).Cross(b2 - a1);
            double d3 = (b2 - b1).Cross(a1 - b1);
            double d4 = (b2 - b1).Cross(a2 - b1);
            return ((d1 > tol && d2 < -tol) || (d1 < -tol && d2 > tol)) &&
                   ((d3 > tol && d4 < -tol) || (d3 < -tol && d4 > tol));
        }

        /// <summary>
        /// Inward offset (>0 shrinks CCW polygon; <0 expands CCW polygon) with miter clamping.
        /// Returns empty list if the offset collapses the polygon.
        /// </summary>
        public static List<Point2D> OffsetPolygon(IReadOnlyList<Point2D> ccwPolygon, double inwardOffsetMm, double tolMm = 1e-3, double maxMiterFactor = 4.0)
        {
            var pts = RemoveDuplicateVertices(ccwPolygon, tolMm);
            if (pts.Count < 3) return new List<Point2D>();
            pts = EnsureWinding(pts, ccw: true);

            if (Math.Abs(inwardOffsetMm) < tolMm) return pts;

            int n = pts.Count;
            var offsetLines = new List<(Point2D p, Vector2D dir)>(n);
            for (int i = 0; i < n; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                var edge = b - a;
                if (edge.Length < tolMm) continue;
                var dir = edge.Normalize();
                var inwardNormal = dir.PerpLeft(); // For CCW polygon, left normal points inward.
                var shifted = a + inwardNormal * inwardOffsetMm;
                offsetLines.Add((shifted, dir));
            }

            if (offsetLines.Count < 3) return new List<Point2D>();

            var result = new List<Point2D>(offsetLines.Count);
            for (int i = 0; i < offsetLines.Count; i++)
            {
                var prev = offsetLines[(i - 1 + offsetLines.Count) % offsetLines.Count];
                var curr = offsetLines[i];
                double denom = prev.dir.Cross(curr.dir);
                if (Math.Abs(denom) < 1e-9)
                {
                    result.Add(curr.p);
                    continue;
                }

                double t = (curr.p - prev.p).Cross(curr.dir) / denom;
                var intersection = prev.p + prev.dir * t;
                var origVertex = pts[i % pts.Count];
                double dist = intersection.DistanceTo(origVertex);
                if (dist > Math.Abs(inwardOffsetMm) * maxMiterFactor && Math.Abs(inwardOffsetMm) > tolMm)
                {
                    var clampDir = (intersection - origVertex).Normalize();
                    intersection = origVertex + clampDir * (Math.Abs(inwardOffsetMm) * maxMiterFactor);
                }
                result.Add(intersection);
            }

            // Detect full collapse: any edge flipped backward or winding inverted / area vanished.
            if (inwardOffsetMm > 0)
            {
                for (int i = 0; i < result.Count && i < offsetLines.Count; i++)
                {
                    var seg = result[(i + 1) % result.Count] - result[i];
                    if (seg.Dot(offsetLines[i].dir) <= tolMm)
                        return new List<Point2D>();
                }
            }

            result = RemoveDuplicateVertices(result, tolMm);
            if (result.Count < 3) return new List<Point2D>();

            double origArea = Area(pts);
            double newSigned = SignedArea(result);
            if (inwardOffsetMm > 0)
            {
                if (newSigned <= tolMm * tolMm || newSigned > origArea + tolMm * tolMm)
                    return new List<Point2D>();

                // Verify offset edges didn't invert across opposite edges.
                var newBounds = GetBounds(result);
                var origBounds = GetBounds(pts);
                if (newBounds.Width < tolMm || newBounds.Height < tolMm ||
                    newBounds.MinX < origBounds.MinX - tolMm || newBounds.MaxX > origBounds.MaxX + tolMm ||
                    newBounds.MinY < origBounds.MinY - tolMm || newBounds.MaxY > origBounds.MaxY + tolMm)
                    return new List<Point2D>();
            }

            return result;
        }

        /// <summary>
        /// Tessellates a circular arc into polyline points respecting maximum sagitta error.
        /// </summary>
        public static List<Point2D> TessellateArc(Point2D center, double radiusMm, double startAngleRad, double sweepAngleRad, double maxSagittaMm)
        {
            var points = new List<Point2D>();
            if (radiusMm <= 0) return points;
            double sagitta = Math.Max(0.05, Math.Min(maxSagittaMm, radiusMm * 0.5));
            double maxStep = 2.0 * Math.Acos(Math.Max(-1.0, Math.Min(1.0, 1.0 - sagitta / radiusMm)));
            if (maxStep < 1e-4) maxStep = Math.PI / 36.0;
            int segments = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweepAngleRad) / maxStep));
            for (int i = 0; i <= segments; i++)
            {
                double ang = startAngleRad + sweepAngleRad * i / segments;
                points.Add(new Point2D(center.X + radiusMm * Math.Cos(ang), center.Y + radiusMm * Math.Sin(ang)));
            }
            return points;
        }
    }
}

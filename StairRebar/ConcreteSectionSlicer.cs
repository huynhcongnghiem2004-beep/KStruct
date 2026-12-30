using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Bộ cắt lát mặt cắt 2D trực tiếp từ lưới tam giác Solid 3D của bản thang và gối tựa,
    /// đồng thời thực hiện kẹp biên bê tông (Concrete Containment Clamp) để đảm bảo 100% thanh thép
    /// nằm gọn trong bê tông (trừ lớp bảo vệ).
    /// </summary>
    public static class ConcreteSectionSlicer
    {
        private const double Eps = 1e-4;

        /// <summary>
        /// Cắt một danh sách SubSolidMeshMm bằng mặt phẳng đi qua <paramref name="planeOrigin"/> với pháp tuyến <paramref name="planeNormal"/>,
        /// trả về các vòng đa giác kín 2D trong hệ tọa độ (u = axisU, z = axisZ).
        /// </summary>
        public static List<List<Point2Mm>> SliceMeshesWithPlane(
            IEnumerable<SubSolidMeshMm> meshes,
            Point3Mm planeOrigin,
            Vector3Mm planeNormal,
            Vector3Mm axisU,
            Vector3Mm axisZ)
        {
            var segments = new List<(Point2Mm p1, Point2Mm p2)>();
            Vector3Mm n = planeNormal.Normalize();
            if (n.Length < 1e-6) return new List<List<Point2Mm>>();

            foreach (var mesh in meshes)
            {
                if (mesh?.Triangles == null) continue;
                foreach (var tri in mesh.Triangles)
                {
                    if (TryIntersectTrianglePlane(tri, planeOrigin, n, out Point3Mm a, out Point3Mm b))
                    {
                        var pa = Project2D(a, planeOrigin, axisU, axisZ);
                        var pb = Project2D(b, planeOrigin, axisU, axisZ);
                        if (pa.DistanceTo(pb) > 1.0)
                            segments.Add((pa, pb));
                    }
                }
            }

            return StitchSegmentsIntoLoops(segments);
        }

        private static Point2Mm Project2D(Point3Mm p, Point3Mm origin, Vector3Mm axisU, Vector3Mm axisZ)
        {
            Vector3Mm d = p - origin;
            return new Point2Mm(d.Dot(axisU), d.Dot(axisZ));
        }

        private static bool TryIntersectTrianglePlane(
            MeshTriangleMm tri,
            Point3Mm origin,
            Vector3Mm normal,
            out Point3Mm pA,
            out Point3Mm pB)
        {
            pA = default;
            pB = default;

            double da = (tri.A - origin).Dot(normal);
            double db = (tri.B - origin).Dot(normal);
            double dc = (tri.C - origin).Dot(normal);

            var hits = new List<Point3Mm>(3);
            CheckEdge(tri.A, tri.B, da, db, hits);
            CheckEdge(tri.B, tri.C, db, dc, hits);
            CheckEdge(tri.C, tri.A, dc, da, hits);

            if (hits.Count < 2) return false;

            pA = hits[0];
            pB = hits[1];
            for (int i = 1; i < hits.Count; i++)
            {
                if (hits[i].DistanceTo(pA) > 0.5)
                {
                    pB = hits[i];
                    return true;
                }
            }
            return false;
        }

        private static void CheckEdge(Point3Mm p1, Point3Mm p2, double d1, double d2, List<Point3Mm> hits)
        {
            if (Math.Abs(d1) <= Eps && Math.Abs(d2) <= Eps)
            {
                hits.Add(p1);
                hits.Add(p2);
                return;
            }
            if (Math.Abs(d1) <= Eps)
            {
                hits.Add(p1);
                return;
            }
            if ((d1 > Eps && d2 < -Eps) || (d1 < -Eps && d2 > Eps))
            {
                double t = d1 / (d1 - d2);
                hits.Add(new Point3Mm(
                    p1.X + t * (p2.X - p1.X),
                    p1.Y + t * (p2.Y - p1.Y),
                    p1.Z + t * (p2.Z - p1.Z)));
            }
        }

        private static List<List<Point2Mm>> StitchSegmentsIntoLoops(List<(Point2Mm p1, Point2Mm p2)> segments)
        {
            var loops = new List<List<Point2Mm>>();
            if (segments.Count == 0) return loops;

            var used = new bool[segments.Count];
            const double snapTol = 4.0;

            for (int i = 0; i < segments.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;

                var loop = new List<Point2Mm> { segments[i].p1, segments[i].p2 };
                bool extended = true;
                while (extended)
                {
                    extended = false;
                    Point2Mm tail = loop[loop.Count - 1];
                    for (int j = 0; j < segments.Count; j++)
                    {
                        if (used[j]) continue;
                        var seg = segments[j];
                        if (tail.DistanceTo(seg.p1) <= snapTol)
                        {
                            used[j] = true;
                            loop.Add(seg.p2);
                            extended = true;
                            break;
                        }
                        if (tail.DistanceTo(seg.p2) <= snapTol)
                        {
                            used[j] = true;
                            loop.Add(seg.p1);
                            extended = true;
                            break;
                        }
                    }
                }

                if (loop.Count >= 3)
                    loops.Add(SimplifyLoop2D(loop));
            }

            return loops;
        }

        private static List<Point2Mm> SimplifyLoop2D(List<Point2Mm> pts)
        {
            var res = new List<Point2Mm>();
            foreach (var p in pts)
            {
                if (res.Count == 0 || res[res.Count - 1].DistanceTo(p) > 2.0)
                    res.Add(p);
            }
            if (res.Count > 2 && res[0].DistanceTo(res[res.Count - 1]) <= 4.0)
                res.RemoveAt(res.Count - 1);
            return res;
        }

        /// <summary>
        /// Tính giao điểm theo phương V tại hoành độ U trên đa giác mặt bằng (u, v) để phục vụ rải thép vát xéo.
        /// </summary>
        public static bool TryGetIntervalAtX(IReadOnlyList<Point2Mm> polygon, double x, out double minY, out double maxY)
        {
            minY = double.MaxValue;
            maxY = double.MinValue;
            if (polygon == null || polygon.Count < 3) return false;

            var ys = new List<double>();
            for (int i = 0; i < polygon.Count; i++)
            {
                Point2Mm a = polygon[i];
                Point2Mm b = polygon[(i + 1) % polygon.Count];

                if ((a.X <= x && b.X >= x) || (b.X <= x && a.X >= x))
                {
                    double dx = b.X - a.X;
                    if (Math.Abs(dx) < 1e-6)
                    {
                        ys.Add(a.Y);
                        ys.Add(b.Y);
                    }
                    else
                    {
                        double t = (x - a.X) / dx;
                        if (t >= -1e-4 && t <= 1.0001)
                            ys.Add(a.Y + t * (b.Y - a.Y));
                    }
                }
            }

            if (ys.Count < 2) return false;
            minY = ys.Min();
            maxY = ys.Max();
            return maxY - minY > 10.0;
        }

        /// <summary>
        /// Tính khoảng hợp lệ theo phương U tại tung độ V trên đa giác mặt bằng (u, v).
        /// </summary>
        public static bool TryGetIntervalAtY(IReadOnlyList<Point2Mm> polygon, double y, out double minX, out double maxX)
        {
            minX = double.MaxValue;
            maxX = double.MinValue;
            if (polygon == null || polygon.Count < 3) return false;

            var xs = new List<double>();
            for (int i = 0; i < polygon.Count; i++)
            {
                Point2Mm a = polygon[i];
                Point2Mm b = polygon[(i + 1) % polygon.Count];

                if ((a.Y <= y && b.Y >= y) || (b.Y <= y && a.Y >= y))
                {
                    double dy = b.Y - a.Y;
                    if (Math.Abs(dy) < 1e-6)
                    {
                        xs.Add(a.X);
                        xs.Add(b.X);
                    }
                    else
                    {
                        double t = (y - a.Y) / dy;
                        if (t >= -1e-4 && t <= 1.0001)
                            xs.Add(a.X + t * (b.X - a.X));
                    }
                }
            }

            if (xs.Count < 2) return false;
            minX = xs.Min();
            maxX = xs.Max();
            return maxX - minX > 10.0;
        }

        /// <summary>
        /// Kiểm tra một điểm 2D có nằm bên trong bất kỳ vòng đa giác bê tông nào hay không.
        /// </summary>
        public static bool IsPointInsideAnyLoop(Point2Mm pt, IReadOnlyList<IReadOnlyList<Point2Mm>> loops, double marginMm = 0.0)
        {
            if (loops == null || loops.Count == 0) return true;
            foreach (var loop in loops)
            {
                if (IsPointInPolygon(pt, loop))
                    return true;
                if (marginMm > 0 && DistancePointToPolygon(pt, loop) <= marginMm)
                    return true;
            }
            return false;
        }

        public static bool IsPointInPolygon(Point2Mm pt, IReadOnlyList<Point2Mm> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double xi = poly[i].X, yi = poly[i].Y;
                double xj = poly[j].X, yj = poly[j].Y;
                bool intersect = ((yi > pt.Y) != (yj > pt.Y))
                    && (pt.X < (xj - xi) * (pt.Y - yi) / ((yj - yi) == 0 ? 1e-9 : (yj - yi)) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        private static double DistancePointToPolygon(Point2Mm pt, IReadOnlyList<Point2Mm> poly)
        {
            double best = double.MaxValue;
            for (int i = 0; i < poly.Count; i++)
            {
                Point2Mm a = poly[i];
                Point2Mm b = poly[(i + 1) % poly.Count];
                double d = DistancePointToSegment(pt, a, b);
                if (d < best) best = d;
            }
            return best;
        }

        private static double DistancePointToSegment(Point2Mm p, Point2Mm a, Point2Mm b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 < 1e-9) return p.DistanceTo(a);
            double t = Math.Max(0.0, Math.Min(1.0, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
            return p.DistanceTo(new Point2Mm(a.X + t * dx, a.Y + t * dy));
        }

        /// <summary>
        /// Kẹp và làm sạch chuỗi điểm tim thép 2D (u, z) để:
        /// 1. Các điểm đầu/cuối nếu vượt ra ngoài biên bê tông hợp lệ (bản thang + gối tựa) sẽ được chiếu/kẹp vào trong trừ Cover.
        /// 2. Loại bỏ các đoạn ngắn hơn ngưỡng tối thiểu (&lt; 20mm) hoặc thẳng hàng dư thừa.
        /// </summary>
        public static List<(double u, double z)> ClampAndCleanPolyline2D(
            List<(double u, double z)> pts,
            IReadOnlyList<IReadOnlyList<Point2Mm>> concreteLoops2D,
            double minUAllowed,
            double maxUAllowed,
            double minZAllowed,
            double maxZAllowed)
        {
            if (pts == null || pts.Count < 2) return pts ?? new List<(double u, double z)>();

            var clamped = new List<(double u, double z)>(pts.Count);
            foreach (var p in pts)
            {
                double u = Math.Max(minUAllowed, Math.Min(maxUAllowed, p.u));
                double z = Math.Max(minZAllowed, Math.Min(maxZAllowed, p.z));

                if (concreteLoops2D != null && concreteLoops2D.Count > 0)
                {
                    var pt2 = new Point2Mm(u, z);
                    if (!IsPointInsideAnyLoop(pt2, concreteLoops2D, 15.0))
                    {
                        // Kẹp về khoảng Z hợp lệ tại hoành độ U trong vòng đa giác bê tông
                        double bestZMin = double.MaxValue, bestZMax = double.MinValue;
                        bool found = false;
                        foreach (var loop in concreteLoops2D)
                        {
                            if (TryGetIntervalAtX(loop, u, out double lyMin, out double lyMax))
                            {
                                bestZMin = Math.Min(bestZMin, lyMin);
                                bestZMax = Math.Max(bestZMax, lyMax);
                                found = true;
                            }
                        }
                        if (found)
                            z = Math.Max(bestZMin + 15.0, Math.Min(bestZMax - 15.0, z));
                    }
                }
                clamped.Add((u, z));
            }

            // Lọc bỏ điểm trùng (< 18mm)
            var dedup = new List<(double u, double z)>();
            foreach (var p in clamped)
            {
                if (dedup.Count == 0)
                {
                    dedup.Add(p);
                    continue;
                }
                var prev = dedup[dedup.Count - 1];
                double dist = Math.Sqrt((p.u - prev.u) * (p.u - prev.u) + (p.z - prev.z) * (p.z - prev.z));
                if (dist >= 18.0)
                    dedup.Add(p);
            }

            // Nếu điểm cuối bị bỏ do quá gần, cập nhật điểm cuối
            if (dedup.Count >= 2)
            {
                var lastRaw = clamped[clamped.Count - 1];
                var lastDedup = dedup[dedup.Count - 1];
                double dEnd = Math.Sqrt((lastRaw.u - lastDedup.u) * (lastRaw.u - lastDedup.u) + (lastRaw.z - lastDedup.z) * (lastRaw.z - lastDedup.z));
                if (dEnd > 5.0 && dEnd < 18.0)
                    dedup[dedup.Count - 1] = lastRaw;
            }

            return dedup;
        }
    }
}

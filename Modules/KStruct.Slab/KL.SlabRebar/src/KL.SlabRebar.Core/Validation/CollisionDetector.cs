using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Validation
{
    /// <summary>
    /// Broadphase + narrowphase bar-to-bar collision detector.
    /// Reports overlapping candidates for engineer review (never deletes/cuts bars automatically).
    /// </summary>
    public sealed class CollisionDetector
    {
        public List<ReviewResult> Detect(IReadOnlyList<BarCandidate> candidates, double clearanceTolMm = 0.5)
        {
            var issues = new List<ReviewResult>();
            if (candidates == null || candidates.Count < 2) return issues;

            for (int i = 0; i < candidates.Count; i++)
            {
                var a = candidates[i];
                if (a.Status != BarCandidateStatus.Valid || a.CenterlineCurves.Count == 0) continue;

                for (int j = i + 1; j < candidates.Count; j++)
                {
                    var b = candidates[j];
                    if (b.Status != BarCandidateStatus.Valid || b.CenterlineCurves.Count == 0) continue;
                    if (a.LogicalGroupId == b.LogicalGroupId && !string.IsNullOrEmpty(a.LogicalGroupId)) continue;

                    double minAllowed = (a.DiameterMm + b.DiameterMm) * 0.5 - clearanceTolMm;
                    if (SegmentsMayCollide(a.CenterlineCurves[0], b.CenterlineCurves[0], minAllowed))
                    {
                        issues.Add(new ReviewResult
                        {
                            Severity = ReviewSeverity.Warning,
                            Code = "REBAR_COLLISION",
                            Message = $"Nguy cơ giao cắt giữa thanh {a.CandidateId} ({a.Role}) và {b.CandidateId} ({b.Role}).",
                            AffectedIds = new List<string> { a.CandidateId, b.CandidateId },
                            ExpectedValue = minAllowed,
                            Unit = "mm"
                        });
                    }
                }
            }

            return issues;
        }

        private static bool SegmentsMayCollide(Segment3D s1, Segment3D s2, double minDistMm)
        {
            // Broadphase AABB check
            if (Math.Max(s1.Start.X, s1.End.X) + minDistMm < Math.Min(s2.Start.X, s2.End.X)) return false;
            if (Math.Max(s2.Start.X, s2.End.X) + minDistMm < Math.Min(s1.Start.X, s1.End.X)) return false;
            if (Math.Max(s1.Start.Y, s1.End.Y) + minDistMm < Math.Min(s2.Start.Y, s2.End.Y)) return false;
            if (Math.Max(s2.Start.Y, s2.End.Y) + minDistMm < Math.Min(s1.Start.Y, s1.End.Y)) return false;
            if (Math.Max(s1.Start.Z, s1.End.Z) + minDistMm < Math.Min(s2.Start.Z, s2.End.Z)) return false;
            if (Math.Max(s2.Start.Z, s2.End.Z) + minDistMm < Math.Min(s1.Start.Z, s1.End.Z)) return false;

            // Narrowphase segment-to-segment distance
            double dist = SegmentToSegmentDistance(s1.Start, s1.End, s2.Start, s2.End);
            return dist < minDistMm;
        }

        public static double SegmentToSegmentDistance(Point3D p1, Point3D q1, Point3D p2, Point3D q2)
        {
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;
            double a = d1.Dot(d1);
            double e = d2.Dot(d2);
            double f = d2.Dot(r);
            double s, t;

            if (a <= 1e-12 && e <= 1e-12) return p1.DistanceTo(p2);
            if (a <= 1e-12)
            {
                s = 0;
                t = Math.Max(0, Math.Min(1, f / e));
            }
            else
            {
                double c = d1.Dot(r);
                if (e <= 1e-12)
                {
                    t = 0;
                    s = Math.Max(0, Math.Min(1, -c / a));
                }
                else
                {
                    double b = d1.Dot(d2);
                    double denom = a * e - b * b;
                    s = Math.Abs(denom) > 1e-12 ? Math.Max(0, Math.Min(1, (b * f - c * e) / denom)) : 0;
                    t = (b * s + f) / e;
                    if (t < 0)
                    {
                        t = 0;
                        s = Math.Max(0, Math.Min(1, -c / a));
                    }
                    else if (t > 1)
                    {
                        t = 1;
                        s = Math.Max(0, Math.Min(1, (b - c) / a));
                    }
                }
            }

            var c1 = p1 + d1 * s;
            var c2 = p2 + d2 * t;
            return c1.DistanceTo(c2);
        }
    }
}

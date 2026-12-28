using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Validation
{
    public sealed class CoverValidator
    {
        public List<ReviewResult> Validate(SlabGeometryDto slab, BarSpec spec, IReadOnlyList<BarCandidate> candidates)
        {
            var results = new List<ReviewResult>();
            var tol = slab.Tolerance ?? ToleranceConfig.Default;
            double radius = spec.EffectiveDiameterMm * 0.5;

            foreach (var c in candidates)
            {
                if (c.Status != BarCandidateStatus.Valid) continue;

                foreach (var seg in c.CenterlineCurves)
                {
                    foreach (var pt in new[] { seg.Start, seg.End })
                    {
                        double zCenter = slab.LocalFrame.ToLocalNormal(pt);
                        double bottomClear = zCenter - radius;
                        double topClear = slab.ThicknessMm - (zCenter + radius);

                        if (bottomClear < spec.CoverBottomMm - tol.CoverCheckToleranceMm)
                        {
                            c.Status = BarCandidateStatus.InvalidCover;
                            c.DiagnosticMessage = $"Cover đáy thực {bottomClear:F2} mm < {spec.CoverBottomMm:F2} mm.";
                            results.Add(new ReviewResult
                            {
                                Severity = ReviewSeverity.Error,
                                Code = "COVER_BOTTOM_VIOLATION",
                                Message = c.DiagnosticMessage,
                                AffectedIds = new List<string> { c.CandidateId },
                                ExpectedValue = spec.CoverBottomMm,
                                ActualValue = bottomClear,
                                Unit = "mm"
                            });
                        }

                        if (topClear < spec.CoverTopMm - tol.CoverCheckToleranceMm)
                        {
                            c.Status = BarCandidateStatus.InvalidCover;
                            c.DiagnosticMessage = $"Cover trên thực {topClear:F2} mm < {spec.CoverTopMm:F2} mm.";
                            results.Add(new ReviewResult
                            {
                                Severity = ReviewSeverity.Error,
                                Code = "COVER_TOP_VIOLATION",
                                Message = c.DiagnosticMessage,
                                AffectedIds = new List<string> { c.CandidateId },
                                ExpectedValue = spec.CoverTopMm,
                                ActualValue = topClear,
                                Unit = "mm"
                            });
                        }
                    }
                }
            }

            return results;
        }
    }
}

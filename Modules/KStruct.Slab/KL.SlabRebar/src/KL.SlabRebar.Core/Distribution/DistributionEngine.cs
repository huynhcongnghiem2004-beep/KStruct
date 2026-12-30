using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Distribution
{
    public sealed class DistributionEngine
    {
        public DistributionResult Compute(
            double widthMm,
            SpacingRuleType rule,
            double spacingMm,
            int explicitCount = 0,
            bool includeFirst = true,
            bool includeLast = true,
            LayoutAlignment alignment = LayoutAlignment.Start,
            ToleranceConfig tol = null)
        {
            tol = tol ?? ToleranceConfig.Default;
            var result = new DistributionResult();

            if (spacingMm <= 0)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "DIST_INVALID_SPACING",
                    Message = $"Bước thép không hợp lệ ({spacingMm:F2} mm ≤ 0).",
                    ActualValue = spacingMm,
                    Unit = "mm"
                });
                return result;
            }

            if (widthMm < -tol.PointMergeMm)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "DIST_NEGATIVE_WIDTH",
                    Message = $"Bề rộng rải âm ({widthMm:F2} mm).",
                    ActualValue = widthMm,
                    Unit = "mm"
                });
                return result;
            }

            if (Math.Abs(widthMm) <= tol.PointMergeMm)
            {
                result.StationsMm.Add(0);
                result.ActualSpacingMm = 0;
                result.EffectiveWidthMm = 0;
                result.IsValid = true;
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "DIST_SINGLE_BAR",
                    Message = "Bề rộng rải xấp xỉ 0; bố trí 1 thanh duy nhất."
                });
                return result;
            }

            if (rule == SpacingRuleType.MaxSpacing)
            {
                // Avoid ceil floating-point overshoot at exact multiples.
                double ratio = widthMm / spacingMm;
                double eps = tol.FloatingBoundaryRatio;
                int nIntervals = (int)Math.Ceiling(ratio - eps);
                if (nIntervals < 1) nIntervals = 1;
                double actualSpacing = widthMm / nIntervals;

                int startIdx = includeFirst ? 0 : 1;
                int endIdx = includeLast ? nIntervals : nIntervals - 1;
                for (int i = startIdx; i <= endIdx; i++)
                    result.StationsMm.Add(i * actualSpacing);

                result.ActualSpacingMm = actualSpacing;
                result.EffectiveWidthMm = widthMm;
                result.RemainderMm = 0;
                result.IsValid = result.StationsMm.Count > 0;
                return result;
            }

            // NumberWithSpacing
            int count = explicitCount > 0
                ? explicitCount
                : (int)Math.Floor((widthMm / spacingMm) + tol.FloatingBoundaryRatio) + 1;

            if (count < 1) count = 1;
            double wSet = (count - 1) * spacingMm;
            if (wSet > widthMm + tol.PointMergeMm)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "DIST_EXCEEDS_WIDTH",
                    Message = $"Tổng bề rộng bố trí ({wSet:F1} mm) vượt quá vùng rải ({widthMm:F1} mm).",
                    ExpectedValue = widthMm,
                    ActualValue = wSet,
                    Unit = "mm"
                });
                return result;
            }

            double remainder = Math.Max(0, widthMm - wSet);
            double offset = 0;
            if (alignment == LayoutAlignment.Center) offset = remainder * 0.5;
            else if (alignment == LayoutAlignment.End) offset = remainder;

            int sIdx = includeFirst ? 0 : 1;
            int eIdx = includeLast ? count - 1 : count - 2;
            for (int i = sIdx; i <= eIdx; i++)
                result.StationsMm.Add(offset + i * spacingMm);

            result.ActualSpacingMm = spacingMm;
            result.EffectiveWidthMm = wSet;
            result.RemainderMm = remainder;
            result.IsValid = result.StationsMm.Count > 0;
            return result;
        }
    }
}

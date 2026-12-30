using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Shapes
{
    public sealed class ShapeBuildResult
    {
        public bool IsValid { get; set; }
        public List<Segment3D> Curves { get; set; } = new List<Segment3D>();
        public double TotalLengthMm { get; set; }
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public sealed class ShapeFactory
    {
        public ShapeBuildResult BuildCurves(
            Segment3D mainSpan,
            Vector3D slabNormal,
            BarSpec spec,
            double slabThicknessMm)
        {
            var result = new ShapeBuildResult();
            var def = ShapeCatalog.Get(spec.ShapeKey);
            var n = slabNormal.Normalize();

            if (def.ApprovalStatus == ShapeApprovalStatus.NeedsSpec && !spec.IsEngineerApproved)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "SHAPE_NEEDS_SPEC",
                    Message = $"Shape '{spec.ShapeKey}' đang ở trạng thái NEEDS_SPEC và chưa được kỹ sư phê duyệt."
                });
                return result;
            }

            double mainLen = mainSpan.Length;
            if (mainLen < 2.0)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "SHAPE_SHORT_SPAN",
                    Message = $"Chiều dài đoạn thép quá ngắn ({mainLen:F2} mm)."
                });
                return result;
            }

            if (def.UsesL1L2 && (spec.L1Mm < 0 || spec.L2Mm < 0 || (spec.L1Mm <= 0 && spec.L2Mm <= 0)))
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "SHAPE_MISSING_L1L2",
                    Message = $"Shape '{spec.ShapeKey}' yêu cầu ít nhất một chân bẻ L1 > 0 hoặc L2 > 0 (và không âm)."
                });
                return result;
            }

            double maxLeg = Math.Max(0, slabThicknessMm - spec.CoverTopMm - spec.CoverBottomMm - spec.EffectiveDiameterMm);
            if (def.UsesL1L2 && (spec.L1Mm > maxLeg + 1e-3 || spec.L2Mm > maxLeg + 1e-3))
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "SHAPE_LEG_EXCEEDS_SLAB",
                    Message = $"Chân bẻ L1/L2 ({spec.L1Mm:F1}/{spec.L2Mm:F1} mm) vượt quá chiều cao thông thủy sàn ({maxLeg:F1} mm).",
                    ExpectedValue = maxLeg,
                    Unit = "mm"
                });
                return result;
            }

            if (spec.BendRadiusMm < 0)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "SHAPE_INVALID_BEND",
                    Message = $"Bán kính uốn âm ({spec.BendRadiusMm:F2} mm)."
                });
                return result;
            }

            var (el1, el2) = ExtensionCalculator.Compute(spec);
            var u = (mainSpan.End - mainSpan.Start).Normalize();
            var start = def.UsesEL1 ? mainSpan.Start - u * el1 : mainSpan.Start;
            var end = def.UsesEL2 ? mainSpan.End + u * el2 : mainSpan.End;

            // Leg orientation: top hats bend downward (-n); bottom hats/hooks bend upward (+n).
            var legDir = spec.Position == BarPosition.Top ? n.Negate() : n;

            if (def.UsesL1L2)
            {
                var p1 = start;
                var p2 = end;
                if (spec.L1Mm > 0)
                {
                    var p0 = start + legDir * spec.L1Mm;
                    result.Curves.Add(new Segment3D(p0, p1));
                }
                result.Curves.Add(new Segment3D(p1, p2));
                if (spec.L2Mm > 0)
                {
                    var p3 = end + legDir * spec.L2Mm;
                    result.Curves.Add(new Segment3D(p2, p3));
                }
            }
            else if (def.UsesHook && spec.HookLengthMm > 0)
            {
                var p0 = start + legDir * spec.HookLengthMm;
                var p1 = start;
                var p2 = end;
                var p3 = end + legDir * spec.HookLengthMm;
                result.Curves.Add(new Segment3D(p0, p1));
                result.Curves.Add(new Segment3D(p1, p2));
                result.Curves.Add(new Segment3D(p2, p3));
            }
            else
            {
                result.Curves.Add(new Segment3D(start, end));
            }

            double total = 0;
            foreach (var c in result.Curves) total += c.Length;
            result.TotalLengthMm = total;
            result.IsValid = true;
            return result;
        }
    }
}

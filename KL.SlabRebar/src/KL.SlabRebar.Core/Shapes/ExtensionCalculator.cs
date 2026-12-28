using System;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Shapes
{
    /// <summary>
    /// Computes EL1/EL2 extensions from explicit values or span fractions (L/k, k in {4,5})
    /// with configurable rounding policy (Nearest / Ceil / Floor).
    /// </summary>
    public static class ExtensionCalculator
    {
        public static (double EL1Mm, double EL2Mm) Compute(BarSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            if (spec.ExtensionMode == ExtensionMode.Explicit)
                return (Math.Max(0, spec.EL1Mm), Math.Max(0, spec.EL2Mm));

            int kLeft = spec.SpanDivisorLeft > 0 ? spec.SpanDivisorLeft : 4;
            int kRight = spec.SpanDivisorRight > 0 ? spec.SpanDivisorRight : 4;

            double rawLeft = spec.SpanLeftMm > 0 ? spec.SpanLeftMm / kLeft : 0;
            double rawRight = spec.SpanRightMm > 0 ? spec.SpanRightMm / kRight : 0;

            return (
                ApplyRounding(rawLeft, spec.RoundingStepMm, spec.RoundingPolicy),
                ApplyRounding(rawRight, spec.RoundingStepMm, spec.RoundingPolicy));
        }

        public static double ApplyRounding(double valueMm, double stepMm, RoundingPolicy policy)
        {
            if (valueMm <= 0 || stepMm <= 0) return Math.Max(0, valueMm);
            double ratio = valueMm / stepMm;
            double rounded = policy switch
            {
                RoundingPolicy.Ceil => Math.Ceiling(ratio - 1e-9),
                RoundingPolicy.Floor => Math.Floor(ratio + 1e-9),
                _ => Math.Round(ratio, MidpointRounding.AwayFromZero)
            };
            return rounded * stepMm;
        }
    }
}

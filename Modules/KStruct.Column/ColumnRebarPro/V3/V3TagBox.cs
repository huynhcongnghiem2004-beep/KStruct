using System;

namespace ColumnRebarPro.V3
{
    internal sealed class V3TagBox
    {
        internal readonly double MinU, MinV, MaxU, MaxV;
        internal V3TagBox(double minU, double minV, double maxU, double maxV)
        {
            if (double.IsNaN(minU) || double.IsNaN(minV) || double.IsNaN(maxU) || double.IsNaN(maxV) ||
                double.IsInfinity(minU) || double.IsInfinity(minV) || double.IsInfinity(maxU) || double.IsInfinity(maxV) ||
                maxU < minU || maxV < minV) throw new ArgumentException("Invalid tag box.");
            MinU = minU; MinV = minV; MaxU = maxU; MaxV = maxV;
        }
        // For a box that is the union of stationary host geometry and a rigid
        // moving label, the negative probe exposes moving minima and positive
        // probe exposes moving maxima. Validate all three observed envelopes.
        internal static bool TryRecoverMovingLabel(V3TagBox original, V3TagBox positive,
            V3TagBox negative, double delta, double tol, out V3TagBox label)
        {
            label = null;
            if (!(delta > 0) || !(tol >= 0)) return false;
            double minU = negative.MinU + delta, minV = negative.MinV + delta;
            double maxU = positive.MaxU - delta, maxV = positive.MaxV - delta;
            if (minU > maxU || minV > maxV || maxU - minU > delta || maxV - minV > delta)
                return false;
            if (!AxisConsistent(original.MinU, original.MaxU, positive.MinU, positive.MaxU,
                negative.MinU, negative.MaxU, minU, maxU, delta, tol) ||
                !AxisConsistent(original.MinV, original.MaxV, positive.MinV, positive.MaxV,
                negative.MinV, negative.MaxV, minV, maxV, delta, tol)) return false;
            label = new V3TagBox(minU, minV, maxU, maxV);
            return true;
        }

        private static bool AxisConsistent(double lo, double hi, double posLo, double posHi,
            double negLo, double negHi, double movingLo, double movingHi, double delta, double tol)
        {
            // If both opposite extremes fail to move, the probe cannot resolve
            // the label. Reject rather than pretending a collision-free box.
            if (lo - negLo <= tol || posHi - hi <= tol) return false;
            double fixedLo = posLo, fixedHi = negHi;
            // The opposite extremes may themselves be moving (no fixed part).
            if (Math.Abs(posLo - lo - delta) <= tol &&
                Math.Abs(hi - negHi - delta) <= tol)
                return Math.Abs(movingLo - lo) <= tol && Math.Abs(movingHi - hi) <= tol;
            return Math.Abs(Math.Min(fixedLo, movingLo) - lo) <= tol &&
                Math.Abs(Math.Max(fixedHi, movingHi) - hi) <= tol &&
                Math.Abs(Math.Min(fixedLo, movingLo - delta) - negLo) <= tol &&
                Math.Abs(Math.Max(fixedHi, movingHi + delta) - posHi) <= tol;
        }

        internal bool Conflicts(V3TagBox other, double gap)
        {
            return MinU < other.MaxU + gap && MaxU > other.MinU - gap &&
                MinV < other.MaxV + gap && MaxV > other.MinV - gap;
        }
    }
}

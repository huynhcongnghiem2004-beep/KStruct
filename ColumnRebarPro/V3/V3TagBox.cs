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
        internal bool Conflicts(V3TagBox other, double gap)
        {
            return MinU < other.MaxU + gap && MaxU > other.MinU - gap &&
                MinV < other.MaxV + gap && MaxV > other.MinV - gap;
        }
    }
}

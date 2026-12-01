namespace ColumnRebarPro.V3
{
    internal static class V3CompactTagPolicy
    {
        // View coordinates, not family TOP/BOT tokens or project axes.
        internal static int VerticalDirection(double anchorV) => anchorV >= 0 ? 1 : -1;
        internal static bool IsOutward(double anchorV, double headV, int direction)
            => direction == VerticalDirection(anchorV) &&
                direction * (headV - anchorV) > 0 && direction * headV > 0;
    }
}

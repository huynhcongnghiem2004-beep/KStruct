using System;
using System.Collections.Generic;

namespace ColumnRebarPro.V3
{
    internal static class V3CompactTagPolicy
    {
        internal const double EdgeOffsetPaperMm = 6.0;
        internal const double RowSpacingPaperMm = 4.0;
        internal const double SpacingIncrementPaperMm = 1.0;

        internal static double LeaderSpacingPaperMm(int leaderIndex)
        {
            if (leaderIndex < 0) throw new ArgumentOutOfRangeException(nameof(leaderIndex));
            return leaderIndex == 0 ? EdgeOffsetPaperMm : RowSpacingPaperMm;
        }

        internal static double FirstRow(double centerV, double halfDepth, double offset, int direction)
            => centerV + direction * (halfDepth + offset);

        internal static bool IsLockedRow(double actual, double expected, double tolerance)
            => !double.IsNaN(actual) && !double.IsInfinity(actual) &&
                Math.Abs(actual - expected) <= tolerance;

        internal static double NextRow(double firstRow, double centerV, int direction,
            IEnumerable<double> placedRows, double step)
        {
            double result = firstRow;
            foreach (double row in placedRows)
            {
                if (VerticalDirection(row - centerV) != direction) continue;
                double candidate = row + direction * step;
                if (direction * (candidate - result) > 0) result = candidate;
            }
            return result;
        }

        // View coordinates, not family TOP/BOT tokens or project axes.
        internal static int VerticalDirection(double anchorV) => anchorV >= 0 ? 1 : -1;
        internal static bool IsOutward(double anchorV, double headV, int direction)
            => direction == VerticalDirection(anchorV) &&
                direction * (headV - anchorV) > 0 && direction * headV > 0;
    }
}

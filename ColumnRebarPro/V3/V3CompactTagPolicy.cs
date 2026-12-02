using System;
using System.Collections.Generic;
using System.Globalization;

namespace ColumnRebarPro.V3
{
    internal static class V3CompactTagPolicy
    {
        // MC-2-2, scale 1:25; measured from the actual Revit geometry.
        internal const double UpperEdgeOffsetPaperMm = 5.417513;
        internal const double LowerEdgeOffsetPaperMm = 5.836558;
        internal const double UpperRowSpacingPaperMm = 5.093721;
        internal const double LowerRowSpacingPaperMm = 5.126015;
        internal const double HeadOffsetPaperMm = 15.808164;
        internal const double SpacingIncrementPaperMm = 1.0;

        internal static double ParseEdgeGap(string value)
        {
            double result;
            if (string.IsNullOrWhiteSpace(value) ||
                !double.TryParse(value.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
                double.IsNaN(result) || double.IsInfinity(result) || result <= 0 || result > 100)
                throw new ArgumentException("Khoảng hở leader đến mép cột phải lớn hơn 0 và không quá 100 mm trên giấy.");
            return result;
        }

        internal static double EdgeOffsetPaperMm(int direction) => direction > 0 ? UpperEdgeOffsetPaperMm : LowerEdgeOffsetPaperMm;
        internal static double RowSpacingPaperMm(int direction) => direction > 0 ? UpperRowSpacingPaperMm : LowerRowSpacingPaperMm;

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

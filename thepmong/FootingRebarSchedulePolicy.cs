using System;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal enum HostMarkValidationStatus
    {
        Valid,
        MissingMark,
        DuplicateMark
    }

    internal sealed class HostMarkEvaluation
    {
        internal HostMarkValidationStatus Status { get; }
        internal string NormalizedMark { get; }
        internal int MatchingCount { get; }
        internal string Warning { get; }
        internal bool CanCreateSchedule => Status != HostMarkValidationStatus.MissingMark;

        internal HostMarkEvaluation(HostMarkValidationStatus status, string normalizedMark, int matchingCount, string warning)
        {
            Status = status;
            NormalizedMark = normalizedMark;
            MatchingCount = matchingCount;
            Warning = warning;
        }
    }

    internal sealed class SheetRegionSplit
    {
        internal double ViewportLeft { get; }
        internal double ViewportRight { get; }
        internal double ScheduleLeft { get; }
        internal double ScheduleRight { get; }
        internal bool HasDedicatedScheduleColumn { get; }

        internal SheetRegionSplit(double viewportLeft, double viewportRight, double scheduleLeft, double scheduleRight, bool hasDedicatedScheduleColumn)
        {
            ViewportLeft = viewportLeft;
            ViewportRight = viewportRight;
            ScheduleLeft = scheduleLeft;
            ScheduleRight = scheduleRight;
            HasDedicatedScheduleColumn = hasDedicatedScheduleColumn;
        }
    }

    internal static class FootingRebarSchedulePolicy
    {
        internal const string ScheduleRole = "RebarSchedule";
        internal const double DefaultScheduleWidthMm = 120.0;
        internal const double MinScheduleWidthMm = 50.0;
        internal const double MaxScheduleWidthMm = 300.0;

        internal static HostMarkEvaluation EvaluateHostMark(string rawMark, int matchingFoundationCount, string footingIdentifier)
        {
            string idLabel = string.IsNullOrWhiteSpace(footingIdentifier) ? "(không rõ ID)" : footingIdentifier.Trim();
            string normalized = rawMark == null ? string.Empty : rawMark.Trim();
            if (string.IsNullOrEmpty(normalized))
            {
                return new HostMarkEvaluation(
                    HostMarkValidationStatus.MissingMark,
                    string.Empty,
                    0,
                    "Móng " + idLabel + " chưa có tham số Mark; đã bỏ qua tạo bảng thống kê cốt thép để tránh thống kê nhầm toàn dự án. Hãy gán Mark cho móng rồi cập nhật hoặc tạo lại.");
            }

            if (matchingFoundationCount > 1)
            {
                return new HostMarkEvaluation(
                    HostMarkValidationStatus.DuplicateMark,
                    normalized,
                    matchingFoundationCount,
                    "Có " + matchingFoundationCount + " móng cùng Mark '" + normalized + "' trong dự án; bảng thống kê cốt thép lọc theo Host Mark sẽ gộp thép của tất cả móng mang Mark này.");
            }

            return new HostMarkEvaluation(
                HostMarkValidationStatus.Valid,
                normalized,
                Math.Max(1, matchingFoundationCount),
                null);
        }

        internal static string BuildBaseScheduleName(string normalizedMark, string footingIdentifier)
        {
            string key = !string.IsNullOrWhiteSpace(normalizedMark)
                ? normalizedMark.Trim()
                : (string.IsNullOrWhiteSpace(footingIdentifier) ? "Mong" : footingIdentifier.Trim());
            return FootingDrawingViewNameFormatter.SanitizeRevitName("TKCT - " + key, "TKCT - Mong");
        }

        internal static double ClampScheduleWidthMm(double requestedMm)
        {
            if (double.IsNaN(requestedMm) || double.IsInfinity(requestedMm) || requestedMm <= 0)
                return DefaultScheduleWidthMm;
            return Math.Max(MinScheduleWidthMm, Math.Min(MaxScheduleWidthMm, requestedMm));
        }

        internal static SheetRegionSplit SplitSheetForSchedule(
            double left,
            double right,
            double scheduleWidth,
            double gap,
            double minViewportRatio = 0.45)
        {
            double usableWidth = right - left;
            if (usableWidth <= 0 || scheduleWidth <= 0)
                return new SheetRegionSplit(left, right, right, right, false);

            double safeGap = Math.Max(0, gap);
            double candidateViewportRight = right - scheduleWidth - safeGap;
            double minViewportWidth = usableWidth * Math.Max(0.25, Math.Min(0.8, minViewportRatio));
            if (candidateViewportRight - left < minViewportWidth)
                return new SheetRegionSplit(left, right, right - scheduleWidth, right, false);

            return new SheetRegionSplit(left, candidateViewportRight, candidateViewportRight + safeGap, right, true);
        }
    }
}

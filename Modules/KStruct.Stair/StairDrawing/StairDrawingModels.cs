using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public enum StairDrawingRebarMode
    {
        /// <summary>Mặc định: chỉ đọc và gắn nhãn thép đã có trong mô hình.</summary>
        ReadExistingOnly = 0,
        /// <summary>Bỏ qua thép, chỉ triển khai hình học, mặt cắt, kích thước và cao độ.</summary>
        SkipRebar = 1,
        /// <summary>Tạo cốt thép 3D theo cấu hình chuẩn trước khi triển khai mặt cắt và bảng thép.</summary>
        CreateApprovedRebar = 2
    }

    public sealed class StairDrawingOptions
    {
        public string ClusterCode { get; set; } = "CT-01";
        public string RunCodePrefix { get; set; } = "THANG-";
        public int ViewScale { get; set; } = 20;
        public bool InvertViewDirection { get; set; } = false;
        public bool UseSectionViewInsteadOfDetail { get; set; } = true;

        public StairDrawingRebarMode RebarMode { get; set; } = StairDrawingRebarMode.ReadExistingOnly;
        public bool CreateDimensions { get; set; } = true;
        public bool CreateSpotElevations { get; set; } = true;
        public bool CreateRebarTags { get; set; } = true;

        public bool CreateSheet { get; set; } = true;
        public string SheetNumber { get; set; } = "KC-CT-01";
        public string SheetName { get; set; } = "CHI TIẾT CẦU THANG BỘ";
        public bool CreateRebarSchedule { get; set; } = true;

        public double HorizontalMarginMm { get; set; } = 350.0;
        public double VerticalBottomMarginMm { get; set; } = 500.0;
        public double VerticalTopMarginMm { get; set; } = 600.0;
        public double CropDepthFactor { get; set; } = 0.48;
    }

    public sealed class StairRunDrawingInfo
    {
        public string SourceUniqueId { get; set; } = string.Empty;
        public string RunKey { get; set; } = string.Empty;
        public int FlightIndex { get; set; }
        public StairFlightGeometry Geometry { get; set; }
        public List<double> HorizontalChainMm { get; } = new List<double>();
        public double TotalHorizontalSpanMm => HorizontalChainMm.Sum();
        public bool HasValidRebarHost { get; set; }
        public int ExistingRebarCount { get; set; }
        public List<string> Warnings { get; } = new List<string>();

        public string HorizontalChainLabel => HorizontalChainMm.Count > 0
            ? string.Join(" + ", HorizontalChainMm.Select(v => Math.Round(v).ToString("0"))) + $" = {Math.Round(TotalHorizontalSpanMm):0} mm"
            : $"{Math.Round(Geometry?.HorizontalRunLengthMm ?? 0):0} mm";

        public static StairRunDrawingInfo FromFlight(
            StairFlightGeometry flight,
            string runPrefix,
            string sourceUniqueId,
            bool hasValidHost,
            int existingRebarCount)
        {
            if (flight == null) throw new ArgumentNullException(nameof(flight));
            string prefix = string.IsNullOrWhiteSpace(runPrefix) ? "THANG-" : runPrefix.Trim();
            var info = new StairRunDrawingInfo
            {
                SourceUniqueId = sourceUniqueId ?? string.Empty,
                RunKey = $"{prefix}{flight.FlightIndex:00}",
                FlightIndex = flight.FlightIndex,
                Geometry = flight,
                HasValidRebarHost = hasValidHost,
                ExistingRebarCount = existingRebarCount
            };

            if (flight.StartLandingLengthMm > 100.0)
                info.HorizontalChainMm.Add(Math.Round(flight.StartLandingLengthMm, 1));
            info.HorizontalChainMm.Add(Math.Round(flight.HorizontalRunLengthMm, 1));
            if (flight.EndLandingLengthMm > 100.0)
                info.HorizontalChainMm.Add(Math.Round(flight.EndLandingLengthMm, 1));

            if (!hasValidHost)
                info.Warnings.Add("Cấu kiện không phải RebarHost hợp lệ.");
            if (flight.WaistThicknessMm <= 0)
                info.Warnings.Add("Chưa xác định được chiều dày bản dốc hb.");

            return info;
        }
    }

    /// <summary>
    /// Hệ trục mặt cắt dọc thuận tay phải cho vế thang:
    /// - BasisX (RightDirection) = U = normalize(XY(B - A)) đảm bảo đầu thấp bên trái, đầu cao bên phải.
    /// - BasisY (UpDirection) = Z = (0, 0, 1).
    /// - BasisZ (ViewDirection) = BasisX x BasisY (thuận tay phải, nhìn vuông góc vào mặt bên vế thang).
    /// </summary>
    public sealed class StairSectionBasis
    {
        public Point3Mm OriginMm { get; set; }
        public Vector3Mm BasisX { get; set; }
        public Vector3Mm BasisY { get; set; }
        public Vector3Mm BasisZ { get; set; }
        public Point3Mm LocalMinMm { get; set; }
        public Point3Mm LocalMaxMm { get; set; }

        public bool IsRightHanded => Math.Abs(BasisX.Cross(BasisY).Dot(BasisZ) - 1.0) < 1e-4;
        public bool HasValidBounds => LocalMinMm.X < LocalMaxMm.X && LocalMinMm.Y < LocalMaxMm.Y && LocalMinMm.Z < LocalMaxMm.Z;

        public static StairSectionBasis Compute(StairFlightGeometry g, StairDrawingOptions opt)
        {
            if (g == null) throw new ArgumentNullException(nameof(g));
            opt = opt ?? new StairDrawingOptions();

            var a = g.SoffitStartCenterMm;
            var b = g.SoffitEndCenterMm;
            var horiz = new Vector3Mm(b.X - a.X, b.Y - a.Y, 0.0);
            if (horiz.Length < 10.0)
                horiz = new Vector3Mm(g.RunDir.X, g.RunDir.Y, 0.0);

            var u = horiz.Normalize();
            if (u.Length < 1e-6)
                throw new InvalidOperationException("Chiều dài chiếu bằng của vế thang gần bằng 0, không thể dựng hệ trục mặt cắt.");

            if (opt.InvertViewDirection)
                u = -u;

            var z = new Vector3Mm(0.0, 0.0, 1.0);
            // Hệ thuận tay phải: BasisX x BasisY = BasisZ => BasisZ = u x z
            var viewDir = u.Cross(z).Normalize();

            double startSpan = g.StartLandingLengthMm > 100.0 ? g.StartLandingLengthMm : 0.0;
            double endSpan = g.EndLandingLengthMm > 100.0 ? g.EndLandingLengthMm : 0.0;

            double minX = -(startSpan + opt.HorizontalMarginMm);
            double maxX = g.HorizontalRunLengthMm + endSpan + opt.HorizontalMarginMm;
            if (opt.InvertViewDirection)
            {
                minX = -(g.HorizontalRunLengthMm + endSpan + opt.HorizontalMarginMm);
                maxX = startSpan + opt.HorizontalMarginMm;
            }

            double minY = -opt.VerticalBottomMarginMm;
            double maxY = Math.Max(g.RiseHeightMm, g.EndTopZMm - a.Z) + opt.VerticalTopMarginMm;
            double halfDepth = Math.Max(150.0, g.WidthMm * Math.Max(0.25, Math.Min(0.65, opt.CropDepthFactor)));

            return new StairSectionBasis
            {
                OriginMm = a,
                BasisX = u,
                BasisY = z,
                BasisZ = viewDir,
                LocalMinMm = new Point3Mm(minX, minY, -halfDepth),
                LocalMaxMm = new Point3Mm(maxX, maxY, halfDepth)
            };
        }
    }

    public sealed class StairSheetSlotPlacement
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public int SheetIndex { get; set; }
        public double CenterXMm { get; set; }
        public double CenterYMm { get; set; }
        public double SlotWidthMm { get; set; }
        public double SlotHeightMm { get; set; }
        public bool IsSchedule { get; set; }
    }

    /// <summary>
    /// Lập bố cục dàn trang trên khổ giấy (mặc định A1 ngang 841 x 594 mm, trừ khung tên &amp; lề):
    /// - Trên trái: THANG-01
    /// - Trên phải: THANG-03 (hoặc THANG-02 nếu có 2 vế)
    /// - Dưới trái: THANG-02
    /// - Dưới phải: Bảng thống kê thép / chi tiết bổ sung
    /// Nếu vượt quá 4 ô sẽ tự động tách sang tờ phụ (SheetIndex >= 1).
    /// </summary>
    public static class StairSheetLayoutPlanner
    {
        public static List<StairSheetSlotPlacement> PlanLayout(
            IReadOnlyList<string> runKeys,
            bool includeSchedule,
            double paperWidthMm = 841.0,
            double paperHeightMm = 594.0,
            double leftMarginMm = 30.0,
            double rightTitleBlockMarginMm = 140.0,
            double topMarginMm = 25.0,
            double bottomMarginMm = 25.0,
            double gapMm = 20.0)
        {
            var result = new List<StairSheetSlotPlacement>();
            if (runKeys == null) return result;

            double usableW = Math.Max(200.0, paperWidthMm - leftMarginMm - rightTitleBlockMarginMm);
            double usableH = Math.Max(200.0, paperHeightMm - topMarginMm - bottomMarginMm);
            double cellW = 0.5 * (usableW - gapMm);
            double cellH = 0.5 * (usableH - gapMm);

            double colLeftX = leftMarginMm + 0.5 * cellW;
            double colRightX = leftMarginMm + cellW + gapMm + 0.5 * cellW;
            double rowBotY = bottomMarginMm + 0.5 * cellH;
            double rowTopY = bottomMarginMm + cellH + gapMm + 0.5 * cellH;

            // Ánh xạ ưu tiên đúng theo tài liệu KL Stair Detailer:
            // Ô 0: trên trái (THANG-01), Ô 1: dưới trái (THANG-02), Ô 2: trên phải (THANG-03), Ô 3: dưới phải (Bảng thép / vế 4)
            var slotCoords = new[]
            {
                (x: colLeftX, y: rowTopY),
                (x: colLeftX, y: rowBotY),
                (x: colRightX, y: rowTopY),
                (x: colRightX, y: rowBotY)
            };

            var items = new List<(string key, string title, bool isSchedule)>();
            for (int i = 0; i < runKeys.Count; i++)
                items.Add((runKeys[i], runKeys[i], false));

            // Nếu có đúng 2 vế và có bảng thép: đặt vế 1 trên trái, vế 2 dưới trái, bảng thép dưới phải
            if (items.Count == 2 && includeSchedule)
            {
                result.Add(new StairSheetSlotPlacement
                {
                    Key = items[0].key, Title = items[0].title, SheetIndex = 0,
                    CenterXMm = slotCoords[0].x, CenterYMm = slotCoords[0].y,
                    SlotWidthMm = cellW, SlotHeightMm = cellH, IsSchedule = false
                });
                result.Add(new StairSheetSlotPlacement
                {
                    Key = items[1].key, Title = items[1].title, SheetIndex = 0,
                    CenterXMm = slotCoords[1].x, CenterYMm = slotCoords[1].y,
                    SlotWidthMm = cellW, SlotHeightMm = cellH, IsSchedule = false
                });
                result.Add(new StairSheetSlotPlacement
                {
                    Key = "SCHEDULE", Title = "BẢNG THỐNG KÊ THÉP CẦU THANG", SheetIndex = 0,
                    CenterXMm = slotCoords[3].x, CenterYMm = slotCoords[3].y,
                    SlotWidthMm = cellW, SlotHeightMm = cellH, IsSchedule = true
                });
                return result;
            }

            if (includeSchedule)
                items.Add(("SCHEDULE", "BẢNG THỐNG KÊ THÉP CẦU THANG", true));

            // Gom tất cả vào 1 tờ bản vẽ duy nhất (SheetIndex = 0)
            if (items.Count <= 4)
            {
                for (int idx = 0; idx < items.Count; idx++)
                {
                    result.Add(new StairSheetSlotPlacement
                    {
                        Key = items[idx].key,
                        Title = items[idx].title,
                        SheetIndex = 0,
                        CenterXMm = slotCoords[idx].x,
                        CenterYMm = slotCoords[idx].y,
                        SlotWidthMm = cellW,
                        SlotHeightMm = cellH,
                        IsSchedule = items[idx].isSchedule
                    });
                }
            }
            else
            {
                int cols = (int)Math.Ceiling(items.Count / 2.0);
                double dynW = (usableW - gapMm * (cols - 1)) / cols;
                for (int idx = 0; idx < items.Count; idx++)
                {
                    int col = idx % cols;
                    int row = idx / cols; // 0 = hàng trên, 1 = hàng dưới
                    double cx = leftMarginMm + col * (dynW + gapMm) + 0.5 * dynW;
                    double cy = row == 0 ? rowTopY : rowBotY;
                    result.Add(new StairSheetSlotPlacement
                    {
                        Key = items[idx].key,
                        Title = items[idx].title,
                        SheetIndex = 0,
                        CenterXMm = cx,
                        CenterYMm = cy,
                        SlotWidthMm = dynW,
                        SlotHeightMm = cellH,
                        IsSchedule = items[idx].isSchedule
                    });
                }
            }

            return result;
        }
    }
}

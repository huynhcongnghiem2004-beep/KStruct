using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairRebarSummaryRow
    {
        public string Code { get; set; }
        public string Member { get; set; }
        public string Position { get; set; }
        public string Notation { get; set; }
        public string Note { get; set; }
    }

    public sealed class StairFlightDrawingSpec
    {
        public int FlightIndex { get; set; }
        public string Label { get; set; }
        public double HorizontalRunLengthMm { get; set; }
        public double RiseHeightMm { get; set; }
        public double WidthMm { get; set; }
        public double WaistThicknessMm { get; set; }
        public int RiserCount { get; set; }
        public int TreadCount { get; set; }
        public double TreadDepthMm { get; set; }
        public double RiserHeightMm { get; set; }
        public double StartElevationMm { get; set; }
        public double EndElevationMm { get; set; }
        public double EndLandingLengthMm { get; set; }
        public double EndLandingThicknessMm { get; set; }
        public int FirstStepNumber { get; set; }
        public int LastStepNumber { get; set; }
        public double SlopeDeg => Math.Atan2(RiseHeightMm, Math.Max(1.0, HorizontalRunLengthMm)) * 180.0 / Math.PI;
    }

    public sealed class StairDrawingSpec
    {
        public string ClusterCode { get; set; } = "CT-01";
        public string HostName { get; set; } = "CẦU THANG BTCT";
        public List<StairFlightDrawingSpec> Flights { get; } = new List<StairFlightDrawingSpec>();
        public List<StairRebarSummaryRow> RebarRows { get; } = new List<StairRebarSummaryRow>();

        public double BaseElevationMm { get; set; }
        public double TopElevationMm { get; set; }
        public double TotalFloorHeightMm => Math.Max(0.0, TopElevationMm - BaseElevationMm);
        public int TotalRisers => Flights.Sum(f => f.RiserCount);
        public double TypicalWaistThicknessMm { get; set; } = 150.0;
        public double TypicalLandingThicknessMm { get; set; } = 120.0;
        public double LandingDepthMm { get; set; } = 1200.0;
        public double GapWidthMm { get; set; } = 100.0;
        public double TotalPlanLengthMm { get; set; }
        public double TotalPlanWidthMm { get; set; }
        public double BeamWidthMm { get; set; } = 200.0;
        public double BeamDepthMm { get; set; } = 400.0;
        public bool HasExistingModelRebar { get; set; }
        public int ExistingRebarCount { get; set; }
    }

    public sealed class StairObservedBarInfo
    {
        public string RoleHint { get; set; }
        public double DiameterMm { get; set; }
        public double SpacingMm { get; set; }
        public int Quantity { get; set; }
    }

    /// <summary>
    /// Chuẩn hóa hình học cầu thang và cốt thép hiện hữu thành StairDrawingSpec
    /// phục vụ vẽ bộ 3 bản vẽ chuẩn KC-01 (Mặt bằng), KC-02 (Mặt cắt khai triển), KC-03 (Sơ đồ thép &amp; Thống kê).
    /// </summary>
    public static class StairDrawingSpecBuilder
    {
        public static StairDrawingSpec Build(
            string clusterCode,
            string hostName,
            IReadOnlyList<StairFlightGeometry> flights,
            IReadOnlyList<StairObservedBarInfo> observedBars = null)
        {
            var spec = new StairDrawingSpec
            {
                ClusterCode = string.IsNullOrWhiteSpace(clusterCode) ? "CT-01" : clusterCode.Trim(),
                HostName = string.IsNullOrWhiteSpace(hostName) ? "CẦU THANG BTCT" : hostName.Trim()
            };

            if (flights == null || flights.Count == 0)
                return spec;

            double baseZ = flights.Min(f => f.SoffitStartCenterMm.Z);
            double topZ = flights.Max(f => Math.Max(f.EndTopZMm, f.SoffitEndCenterMm.Z + f.WaistThicknessMm));
            spec.BaseElevationMm = Math.Round(baseZ, 1);
            spec.TopElevationMm = Math.Round(topZ, 1);

            int stepCursor = 1;
            for (int i = 0; i < flights.Count; i++)
            {
                var f = flights[i];
                double runLen = Math.Max(300.0, f.HorizontalRunLengthMm);
                double rise = Math.Max(150.0, f.RiseHeightMm);

                int risers = f.NumberOfSteps > 0
                    ? f.NumberOfSteps
                    : Math.Max(2, (int)Math.Round(rise / 165.0));
                int treads = Math.Max(1, risers - 1);
                double treadDepth = Math.Round(runLen / treads, 1);
                double riserHeight = Math.Round(rise / risers, 1);

                double startElev = i == 0
                    ? 0.0
                    : Math.Round(f.StartTopZMm - baseZ, 1);
                double endElev = Math.Round(Math.Max(f.EndTopZMm - baseZ, startElev + rise), 1);

                var fs = new StairFlightDrawingSpec
                {
                    FlightIndex = f.FlightIndex > 0 ? f.FlightIndex : (i + 1),
                    Label = $"VẾ {i + 1} / LÊN",
                    HorizontalRunLengthMm = Math.Round(runLen, 1),
                    RiseHeightMm = Math.Round(rise, 1),
                    WidthMm = Math.Round(Math.Max(600.0, f.WidthMm), 1),
                    WaistThicknessMm = Math.Round(Math.Max(80.0, f.WaistThicknessMm), 1),
                    RiserCount = risers,
                    TreadCount = treads,
                    TreadDepthMm = treadDepth,
                    RiserHeightMm = riserHeight,
                    StartElevationMm = startElev,
                    EndElevationMm = endElev,
                    EndLandingLengthMm = Math.Round(Math.Max(0.0, f.EndLandingLengthMm), 1),
                    EndLandingThicknessMm = Math.Round(f.EndLandingThicknessMm > 0 ? f.EndLandingThicknessMm : Math.Max(100.0, f.WaistThicknessMm), 1),
                    FirstStepNumber = stepCursor,
                    LastStepNumber = stepCursor + risers - 1
                };
                stepCursor += risers;
                spec.Flights.Add(fs);
            }

            spec.TypicalWaistThicknessMm = Math.Round(spec.Flights.Average(x => x.WaistThicknessMm), 0);
            var landings = spec.Flights.Where(x => x.EndLandingLengthMm > 100.0).ToList();
            spec.LandingDepthMm = landings.Count > 0 ? Math.Round(landings[0].EndLandingLengthMm, 0) : 1200.0;
            spec.TypicalLandingThicknessMm = landings.Count > 0 ? Math.Round(landings[0].EndLandingThicknessMm, 0) : spec.TypicalWaistThicknessMm;

            double maxRun = spec.Flights.Max(x => x.HorizontalRunLengthMm);
            spec.TotalPlanLengthMm = Math.Round(maxRun + (landings.Count > 0 ? spec.LandingDepthMm : 0.0), 0);

            if (flights.Count >= 2 && flights[0].RunDir.Dot(flights[1].RunDir) < -0.7)
            {
                // Thang chữ U: tính khe hở thực tế giữa 2 vế theo WidthDir
                double v0 = flights[0].WidthDir.Dot(flights[0].SoffitStartCenterMm);
                double v1 = flights[0].WidthDir.Dot(flights[1].SoffitStartCenterMm);
                double centerDist = Math.Abs(v1 - v0);
                double gap = Math.Max(0.0, centerDist - 0.5 * (flights[0].WidthMm + flights[1].WidthMm));
                spec.GapWidthMm = Math.Round(gap > 10.0 ? gap : 100.0, 0);
                spec.TotalPlanWidthMm = Math.Round(spec.Flights[0].WidthMm + spec.Flights[1].WidthMm + spec.GapWidthMm, 0);
            }
            else
            {
                spec.GapWidthMm = 0.0;
                spec.TotalPlanWidthMm = Math.Round(spec.Flights[0].WidthMm, 0);
            }

            var beamDepths = flights
                .SelectMany(f => new[] { f.StartBeamDepthMm, f.EndBeamDepthMm })
                .Where(d => d > 100.0)
                .ToList();
            if (beamDepths.Count > 0)
                spec.BeamDepthMm = Math.Round(beamDepths.Average(), 0);

            var bars = observedBars ?? Array.Empty<StairObservedBarInfo>();
            spec.HasExistingModelRebar = bars.Count > 0;
            spec.ExistingRebarCount = bars.Sum(b => Math.Max(1, b.Quantity));

            BuildRebarSummaryRows(spec, bars);
            return spec;
        }

        private static void BuildRebarSummaryRows(StairDrawingSpec spec, IReadOnlyList<StairObservedBarInfo> bars)
        {
            string flightRange = spec.Flights.Count > 1
                ? $"Vế 1 đến {spec.Flights.Count}"
                : "Vế 1";

            string PickNotation(string keyword, string fallback, out string detailNote)
            {
                var match = bars.FirstOrDefault(b =>
                    !string.IsNullOrEmpty(b.RoleHint) &&
                    b.RoleHint.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match != null && match.DiameterMm > 0)
                {
                    detailNote = $"Đọc từ mô hình: {match.Quantity} thanh";
                    return match.SpacingMm > 0
                        ? $"Ø{match.DiameterMm:0} a{match.SpacingMm:0}"
                        : $"Ø{match.DiameterMm:0}";
                }
                detailNote = spec.HasExistingModelRebar
                    ? "Cần đối chiếu cấu tạo thực tế trên mô hình"
                    : "Ký hiệu cấu tạo mẫu (chưa đặt Rebar 3D)";
                return fallback;
            }

            string n1 = PickNotation("đáy vế", "Ø12 a150", out string note1);
            string n2 = PickNotation("phân bố ngang lớp dưới vế", "Ø8 a200", out string note2);
            string n3 = PickNotation("mũ gối", "Ø10 a150", out string note3);
            string n4 = PickNotation("đáy chiếu nghỉ", "Ø12 a150", out string note4);
            string n5 = PickNotation("phân bố ngang", "Ø8 a200", out string note5);

            spec.RebarRows.Add(new StairRebarSummaryRow
            {
                Code = "T1", Member = flightRange, Position = "Dọc dốc, lớp dưới", Notation = n1, Note = note1
            });
            spec.RebarRows.Add(new StairRebarSummaryRow
            {
                Code = "T2", Member = flightRange, Position = "Ngang vế, trên T1", Notation = n2, Note = note2
            });
            spec.RebarRows.Add(new StairRebarSummaryRow
            {
                Code = "T3", Member = flightRange, Position = "Lớp trên tại gối (L/4)", Notation = n3, Note = note3
            });
            spec.RebarRows.Add(new StairRebarSummaryRow
            {
                Code = "T4", Member = "Chiếu nghỉ", Position = "Theo nhịp D2–D3, dưới", Notation = n4, Note = note4
            });
            spec.RebarRows.Add(new StairRebarSummaryRow
            {
                Code = "T5", Member = "Chiếu nghỉ", Position = "Vuông góc T4, trên T4", Notation = n5, Note = note5
            });
        }

        public static string FormatElevationMeters(double mm)
        {
            double m = mm / 1000.0;
            if (Math.Abs(m) < 0.0005) return "±0,000";
            string sign = m > 0 ? "+" : "-";
            return $"{sign}{Math.Abs(m):0.000}".Replace('.', ',');
        }
    }
}

using System;
using System.Collections.Generic;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Lập kế hoạch tọa độ 3D cốt thép cho từng vế thang theo chuẩn cấu tạo TCVN:
    /// - Tách thanh cắt chéo chữ X tại góc lõm cổ thang (chống bật lớp bê tông bảo vệ).
    /// - Thép mũ gối L/4 hoặc lưới 2 lớp.
    /// - Thép phân bố ngang dạng Rebar Set.
    /// </summary>
    public sealed class StairRebarPlanner
    {
        public StairFlightRebarPlan BuildPlan(StairFlightGeometry g, StairRebarOptions opt)
        {
            if (g == null) throw new ArgumentNullException(nameof(g));
            if (opt == null) throw new ArgumentNullException(nameof(opt));

            var plan = new StairFlightRebarPlan
            {
                FlightIndex = g.FlightIndex,
                Geometry = g
            };

            // Hệ tọa độ 2D mặt cắt dọc vế: (u, z)
            // u = 0 tại chân vế (SoffitStartCenterMm), u = L tại đỉnh vế (SoffitEndCenterMm)
            double L = g.HorizontalRunLengthMm;
            double zStartSoffit = g.SoffitStartCenterMm.Z;
            double zEndSoffit = g.SoffitEndCenterMm.Z;

            double cosA = Math.Max(0.25, g.SlopeCos);
            double sinA = g.SlopeSin;

            // Độ dịch thẳng đứng từ mặt đáy lên tim thép lớp dưới & từ mặt trên xuống tim thép lớp trên
            double offBotVert = (opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm) / cosA;
            double offTopVert = (opt.CoverTopMm + 0.5 * opt.TopHatDiameterMm) / cosA;

            double lNeoMain = opt.GetAnchorageLengthMm(opt.MainBarDiameterMm);
            double lNeoTop = opt.GetAnchorageLengthMm(opt.TopHatDiameterMm);

            double distWidth = Math.Max(100.0, g.WidthMm - 2.0 * opt.CoverSideMm);
            // Offset ra mép bắt đầu rải theo WidthDir
            double startVOffset = -0.5 * distWidth;

            // Giao điểm cổ dưới tại đầu dưới (góc lõm giữa mặt trên sàn dưới/chiếu tới và mặt trên bản vế)
            double zStartBotBar = zStartSoffit + offBotVert;
            double zEndBotBar = zEndSoffit + offBotVert;

            double startLandingLen = g.StartLandingLengthMm > 0 ? g.StartLandingLengthMm : 400.0;
            double endLandingLen = g.EndLandingLengthMm > 0 ? g.EndLandingLengthMm : 600.0;

            // =========================================================================
            // 1. THÉP CHỊU LỰC DỌC ĐÁY VẾ (BottomMainFlight) — Tách chữ X tại góc lõm cổ thang
            // =========================================================================
            var bottomFlightPts2D = new List<(double u, double z)>();

            // Đầu dưới (chân vế):
            // Góc giữa đáy sàn ngang và đáy vế nghiêng là GÓC LÕM chịu kéo nếu có chiếu tới phẳng!
            // Theo chuẩn TCVN: thanh đáy vế kéo thẳng xuyên lên vùng nén mặt trên chiếu tới/dầm chân thang
            // hoặc neo móc 90 độ xuống dầm chân thang.
            double uStartAnchor = -Math.Min(startLandingLen - opt.CoverSideMm, lNeoMain);
            if (g.HasStartBeam)
            {
                double hookDown = Math.Max(150.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                bottomFlightPts2D.Add((uStartAnchor, zStartBotBar - hookDown));
                bottomFlightPts2D.Add((uStartAnchor, zStartBotBar));
            }
            else
            {
                // Cắt chéo kéo lên vùng nén mặt trên chiếu tới (góc lõm)
                double zTopStartLandingBar = g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
                bottomFlightPts2D.Add((uStartAnchor, zTopStartLandingBar));
                bottomFlightPts2D.Add((0.0, zStartBotBar));
            }

            bottomFlightPts2D.Add((0.0, zStartBotBar));

            // Đầu trên (giao vế thang - chiếu nghỉ trên):
            // Mặt đáy giữa bản vế nghiêng và đáy chiếu nghỉ ngang tạo thành GÓC LÕM (tính từ phía dưới nhìn lên)!
            // Vì vậy thanh đáy vế TUYỆT ĐỐI KHÔNG uốn cong đi ngang vào đáy chiếu nghỉ,
            // mà phải đi thẳng xuyên qua cổ thang lên neo vào lớp trên chiếu nghỉ đoạn >= L_neo!
            double zTopEndLandingBar = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
            double deltaZCross = Math.Max(20.0, zTopEndLandingBar - zEndBotBar);
            double uCrossReach = deltaZCross * cosA / Math.Max(0.15, sinA);
            double uEndCross = L + uCrossReach;
            double uEndAnchor = uEndCross + Math.Min(Math.Max(250.0, endLandingLen - opt.CoverSideMm), lNeoMain);

            bottomFlightPts2D.Add((uEndCross, zTopEndLandingBar));
            bottomFlightPts2D.Add((uEndAnchor, zTopEndLandingBar));

            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.BottomMainFlight,
                Description = $"Thép dọc đáy vế {g.FlightIndex} (neo chéo chữ X cổ thang)",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                HasScissorCrossAnchorage = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, startVOffset, bottomFlightPts2D)
            });

            // =========================================================================
            // 2. THÉP ĐÁY CHIẾU NGHỈ ĐẦU TRÊN (BottomMainEndLanding) — Cắt chéo qua cổ thang
            // =========================================================================
            if (g.EndLandingLengthMm > 150.0)
            {
                double zLandingBotBar = (g.EndTopZMm - g.EndLandingThicknessMm) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                // Thanh đáy chiếu nghỉ đi từ mép ngoài chiếu nghỉ về cổ thang, rồi đi chéo lên mặt trên bản vế
                double uLandingOuter = L + g.EndLandingLengthMm - opt.CoverSideMm;
                double uLandingKink = L;
                double uBackIntoFlight = Math.Max(0.0, L - lNeoMain * cosA);
                double zTopFlightStart = zStartSoffit + (g.WaistThicknessMm / cosA) - offTopVert;
                double zTopFlightEnd = zEndSoffit + (g.WaistThicknessMm / cosA) - offTopVert;
                double zBackIntoFlight = zTopFlightStart + (uBackIntoFlight / Math.Max(1.0, L)) * (zTopFlightEnd - zTopFlightStart);

                var endLandingPts2D = new List<(double u, double z)>
                {
                    (uLandingOuter, zLandingBotBar + 100.0), // mỏ neo 90 độ tại mép ngoài/dầm chiếu nghỉ
                    (uLandingOuter, zLandingBotBar)
                };

                // Chỉ thêm điểm gãy tại cổ thang nếu đoạn kéo về bản vế không bị đồng phương ngang với đáy chiếu nghỉ
                if (Math.Abs(zBackIntoFlight - zLandingBotBar) > 15.0)
                    endLandingPts2D.Add((uLandingKink, zLandingBotBar));

                endLandingPts2D.Add((uBackIntoFlight, zBackIntoFlight));

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.BottomMainEndLanding,
                    Description = $"Thép đáy chiếu nghỉ vế {g.FlightIndex} (neo chéo chữ X lên mặt trên vế)",
                    BarDiameterMm = opt.MainBarDiameterMm,
                    SpacingMm = opt.MainSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    HasScissorCrossAnchorage = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, endLandingPts2D)
                });
            }

            // =========================================================================
            // 3. THÉP LỚP TRÊN (Thép mũ gối L/4 hoặc Lưới 2 lớp suốt vế)
            // =========================================================================
            double zStartTopFlight = zStartSoffit + (g.WaistThicknessMm / cosA) - offTopVert;
            double zEndTopFlight = zEndSoffit + (g.WaistThicknessMm / cosA) - offTopVert;

            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                var fullTopPts2D = new List<(double u, double z)>
                {
                    (-Math.Min(startLandingLen - opt.CoverSideMm, lNeoTop), zStartTopFlight),
                    (0.0, zStartTopFlight),
                    (L, zEndTopFlight),
                    (L + Math.Min(endLandingLen - opt.CoverSideMm, lNeoTop), zEndTopFlight)
                };

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.TopFullFlight,
                    Description = $"Thép dọc lớp trên suốt vế {g.FlightIndex}",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, fullTopPts2D)
                });
            }
            else
            {
                double hatHorizLen = Math.Max(opt.MinTopHatLengthMm, L * opt.TopHatLengthRatio);
                hatHorizLen = Math.Min(hatHorizLen, L * 0.45);
                double ratio = hatHorizLen / Math.Max(1.0, L);

                // Mũ gối đầu dưới
                double zHatStartEnd = zStartTopFlight + ratio * (zEndTopFlight - zStartTopFlight);
                double zStartHatAnchor = g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                double uStartHatOuter = -Math.Min(startLandingLen - opt.CoverSideMm, lNeoTop);
                double hookDownStart = g.HasStartBeam
                    ? Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                    : 100.0;

                var topHatStartPts = new List<(double u, double z)>
                {
                    (uStartHatOuter, zStartHatAnchor - hookDownStart),
                    (uStartHatOuter, zStartHatAnchor),
                    (0.0, zStartTopFlight),
                    (hatHorizLen, zHatStartEnd)
                };

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.TopHatStart,
                    Description = $"Thép mũ gối chân vế {g.FlightIndex} (L/4)",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, topHatStartPts)
                });

                // Mũ gối đầu trên
                double uEndHatStart = L - hatHorizLen;
                double zHatEndStart = zEndTopFlight - ratio * (zEndTopFlight - zStartTopFlight);
                double zEndHatAnchor = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                double uEndHatOuter = L + Math.Min(endLandingLen - opt.CoverSideMm, lNeoTop);
                double hookDownEnd = g.HasEndBeam
                    ? Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                    : Math.Max(80.0, g.EndLandingThicknessMm - 2 * opt.CoverBottomMm);

                var topHatEndPts = new List<(double u, double z)>
                {
                    (uEndHatStart, zHatEndStart),
                    (L, zEndTopFlight),
                    (uEndHatOuter, zEndHatAnchor),
                    (uEndHatOuter, zEndHatAnchor - hookDownEnd)
                };

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.TopHatEnd,
                    Description = $"Thép mũ gối đỉnh vế {g.FlightIndex} (L/4)",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, topHatEndPts)
                });
            }

            // =========================================================================
            // 4. THÉP PHÂN BỐ NGANG BẢN THANG (Rebar Set theo phương nghiêng)
            // =========================================================================
            double inclinedLength = Math.Sqrt(L * L + g.RiseHeightMm * g.RiseHeightMm);
            var flightSlopeDir = (g.SoffitEndCenterMm - g.SoffitStartCenterMm).Normalize();

            // Nằm ngay trên thép dọc lớp dưới
            double distBotOffsetVert = (opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm) / cosA;
            var distBotP1 = g.SoffitStartCenterMm + g.WidthDir * (-0.5 * distWidth) + new Vector3Mm(0, 0, distBotOffsetVert);
            var distBotP2 = g.SoffitStartCenterMm + g.WidthDir * (0.5 * distWidth) + new Vector3Mm(0, 0, distBotOffsetVert);

            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.DistBottomFlight,
                Description = $"Thép phân bố ngang lớp dưới vế {g.FlightIndex}",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                DistributionLengthMm = Math.Max(200.0, inclinedLength - 2.0 * opt.CoverSideMm),
                IsRebarSet = true,
                DistributionNormal = flightSlopeDir,
                PointsMm = new List<Point3Mm> { distBotP1, distBotP2 }
            });

            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                double distTopOffsetVert = (g.WaistThicknessMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm) / cosA;
                var distTopP1 = g.SoffitStartCenterMm + g.WidthDir * (-0.5 * distWidth) + new Vector3Mm(0, 0, distTopOffsetVert);
                var distTopP2 = g.SoffitStartCenterMm + g.WidthDir * (0.5 * distWidth) + new Vector3Mm(0, 0, distTopOffsetVert);

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.DistTopFlight,
                    Description = $"Thép phân bố ngang lớp trên vế {g.FlightIndex}",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = Math.Max(200.0, inclinedLength - 2.0 * opt.CoverSideMm),
                    IsRebarSet = true,
                    DistributionNormal = flightSlopeDir,
                    PointsMm = new List<Point3Mm> { distTopP1, distTopP2 }
                });
            }

            // =========================================================================
            // 5. THÉP CẤU TẠO MŨI BẬC (Tùy chọn)
            // =========================================================================
            if (opt.IncludeStepBars && g.NumberOfSteps > 0 && g.TreadDepthMm > 50 && g.RiserHeightMm > 50)
            {
                double zFirstRiserBot = zStartSoffit + (g.WaistThicknessMm / cosA) - opt.CoverTopMm;
                var stepPts = new List<(double u, double z)>
                {
                    (opt.CoverTopMm, zFirstRiserBot),
                    (opt.CoverTopMm, zFirstRiserBot + g.RiserHeightMm - opt.CoverTopMm),
                    (g.TreadDepthMm - opt.CoverTopMm, zFirstRiserBot + g.RiserHeightMm - opt.CoverTopMm)
                };

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.StepNosing,
                    Description = $"Thép cấu tạo mũi bậc vế {g.FlightIndex}",
                    BarDiameterMm = opt.StepBarDiameterMm,
                    SpacingMm = g.TreadDepthMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, stepPts)
                });
            }

            return plan;
        }

        private static List<Point3Mm> Convert2DListTo3D(
            StairFlightGeometry g,
            double vOffsetMm,
            List<(double u, double z)> pts2D)
        {
            var result = new List<Point3Mm>(pts2D.Count);
            double baseU = g.RunDir.Dot(g.SoffitStartCenterMm);
            double baseV = g.WidthDir.Dot(g.SoffitStartCenterMm) + vOffsetMm;

            foreach (var p in pts2D)
            {
                double u = baseU + p.u;
                double x = g.RunDir.X * u + g.WidthDir.X * baseV;
                double y = g.RunDir.Y * u + g.WidthDir.Y * baseV;
                result.Add(new Point3Mm(x, y, p.z));
            }
            return result;
        }
    }
}

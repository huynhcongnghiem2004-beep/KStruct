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

            if (opt.ShapePreset == StairShapePreset.LandingOnly)
                return BuildLandingOnlyPlan(g, opt);
            if (opt.ShapePreset == StairShapePreset.StairBeam)
                return BuildStairBeamPlan(g, opt);

            g = ApplyShapePreset(g, opt.ShapePreset, out bool forceFullTopMesh);
            if (forceFullTopMesh && opt.TopBarMode != StairTopBarMode.FullTopMesh)
            {
                opt = new StairRebarOptions
                {
                    ShapePreset = opt.ShapePreset,
                    MainBarDiameterMm = opt.MainBarDiameterMm,
                    MainSpacingMm = opt.MainSpacingMm,
                    TopHatDiameterMm = opt.TopHatDiameterMm,
                    TopHatSpacingMm = opt.TopHatSpacingMm,
                    TopHatLengthRatio = opt.TopHatLengthRatio,
                    MinTopHatLengthMm = opt.MinTopHatLengthMm,
                    TopBarMode = StairTopBarMode.FullTopMesh,
                    DistBarDiameterMm = opt.DistBarDiameterMm,
                    DistSpacingMm = opt.DistSpacingMm,
                    CoverBottomMm = opt.CoverBottomMm,
                    CoverTopMm = opt.CoverTopMm,
                    CoverSideMm = opt.CoverSideMm,
                    AnchorageMultiplier = opt.AnchorageMultiplier,
                    MinAnchorageLengthMm = opt.MinAnchorageLengthMm,
                    BendContinuousAtConvexCorner = opt.BendContinuousAtConvexCorner,
                    IncludeStepBars = opt.IncludeStepBars,
                    StepBarDiameterMm = opt.StepBarDiameterMm
                };
            }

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

            bool hasStartSupport = g.StartLandingLengthMm > 0 || g.HasStartBeam;
            bool hasEndSupport = g.EndLandingLengthMm > 0 || g.HasEndBeam;
            double startAvail = g.StartLandingLengthMm > 0
                ? g.StartLandingLengthMm
                : (g.HasStartBeam ? Math.Max(150.0, g.StartBeamWidthMm) : 0.0);
            double endAvail = g.EndLandingLengthMm > 0
                ? g.EndLandingLengthMm
                : (g.HasEndBeam ? Math.Max(150.0, g.EndBeamWidthMm) : 0.0);

            double zStartTopFlight = zStartSoffit + (g.WaistThicknessMm / cosA) - offTopVert;
            double zEndTopFlight = zEndSoffit + (g.WaistThicknessMm / cosA) - offTopVert;

            double slopeRatio = g.RiseHeightMm / Math.Max(1.0, L);
            double startLandingThick = g.StartLandingThicknessMm > 0 ? g.StartLandingThicknessMm : g.WaistThicknessMm;
            double endLandingThick = g.EndLandingThicknessMm > 0 ? g.EndLandingThicknessMm : g.WaistThicknessMm;
            bool hasStepRiserAtStart = g.StartLandingLengthMm > 0 && zStartSoffit > g.StartTopZMm + 50.0;

            // =========================================================================
            // 1. THÉP CHỊU LỰC DỌC ĐÁY VẾ (BottomMainFlight) — Tách chữ X tại góc lõm cổ thang
            // =========================================================================
            var bottomFlightPts2D = new List<(double u, double z)>();

            // Đầu dưới (chân vế):
            if (g.StartLandingLengthMm <= 0 || hasStepRiserAtStart)
            {
                // Không có chiếu tới nối thẳng (hoặc có bản đứng chuyển tiếp từ vế trước): neo tại chân vế / dầm chân thang
                if (g.HasStartBeam && !hasStepRiserAtStart)
                {
                    double uBeamHook = -Math.Min(opt.CoverSideMm, Math.Max(0.0, startAvail - opt.CoverSideMm));
                    double hookDown = Math.Max(150.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                    bottomFlightPts2D.Add((uBeamHook, zStartBotBar - hookDown));
                    bottomFlightPts2D.Add((uBeamHook, zStartBotBar));
                    bottomFlightPts2D.Add((0.0, zStartBotBar));
                }
                else
                {
                    double uStart = opt.CoverSideMm;
                    double zStartAtU = zStartBotBar + uStart * slopeRatio;
                    double zStartTopAtU = zStartTopFlight + uStart * slopeRatio;
                    double hookUp = Math.Max(0.0, Math.Min(100.0, zStartTopAtU - zStartAtU));
                    if (hookUp > 20.0)
                        bottomFlightPts2D.Add((uStart, zStartAtU + hookUp));
                    bottomFlightPts2D.Add((uStart, zStartAtU));
                }
            }
            else
            {
                double uStartOuter = -Math.Max(0.0, startAvail - opt.CoverSideMm);
                double zBotStartLandingBar = (g.StartTopZMm - startLandingThick) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                double zTopStartLandingBar = g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;

                if (zBotStartLandingBar <= zStartBotBar + 0.5 * g.WaistThicknessMm)
                {
                    // Kéo hết chiều dài chiếu tới, đi song song đáy chiếu tới rồi giao với đường thép đáy vế nghiêng
                    double uIntersectStart = (zBotStartLandingBar - zStartBotBar) / Math.Max(0.15, slopeRatio);
                    uIntersectStart = Math.Max(uStartOuter + 20.0, Math.Min(0.35 * L, uIntersectStart));
                    double zIntersectStart = zStartBotBar + uIntersectStart * slopeRatio;
                    double hookUpStart = Math.Max(0.0, zTopStartLandingBar - zBotStartLandingBar);
                    if (hookUpStart > 25.0)
                        bottomFlightPts2D.Add((uStartOuter, zBotStartLandingBar + Math.Min(100.0, hookUpStart)));
                    bottomFlightPts2D.Add((uStartOuter, zBotStartLandingBar));
                    bottomFlightPts2D.Add((uIntersectStart, zIntersectStart));
                }
                else
                {
                    bottomFlightPts2D.Add((uStartOuter, zTopStartLandingBar));
                    bottomFlightPts2D.Add((0.0, zStartBotBar));
                }
            }

            // Đầu trên (giao vế thang - chiếu nghỉ trên):
            if (g.EndLandingLengthMm <= 0)
            {
                // Không có chiếu nghỉ trên: kết thúc trong phạm vi đỉnh bản vế (u <= L - CoverSide), móc xuống nếu có dầm đỉnh
                double uEnd = Math.Max(opt.CoverSideMm + 10.0, L - opt.CoverSideMm);
                double zEndAtU = zStartBotBar + (uEnd / Math.Max(1.0, L)) * (zEndBotBar - zStartBotBar);
                double zEndTopAtU = zStartTopFlight + (uEnd / Math.Max(1.0, L)) * (zEndTopFlight - zStartTopFlight);
                bottomFlightPts2D.Add((uEnd, zEndAtU));
                if (g.HasEndBeam)
                {
                    double hookDownEnd = Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                    bottomFlightPts2D.Add((uEnd, zEndAtU - hookDownEnd));
                }
                else if (zEndTopAtU - zEndAtU > 20.0)
                {
                    bottomFlightPts2D.Add((uEnd, zEndTopAtU));
                }
            }
            else
            {
                // Mặt đáy giữa bản vế nghiêng và đáy chiếu nghỉ ngang tạo thành GÓC LÕM (tính từ phía dưới nhìn lên):
                // thanh đáy vế đi thẳng xuyên qua cổ thang lên neo vào lớp trên chiếu nghỉ, giới hạn trong endAvail.
                double zTopEndLandingBar = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
                double deltaZCross = Math.Max(20.0, zTopEndLandingBar - zEndBotBar);
                double uCrossReach = deltaZCross * cosA / Math.Max(0.15, sinA);
                double maxUAllowed = L + Math.Max(0.0, endAvail - opt.CoverSideMm);
                double uEndCross = Math.Min(maxUAllowed, L + uCrossReach);
                double uEndAnchor = Math.Min(maxUAllowed, uEndCross + lNeoMain);

                bottomFlightPts2D.Add((uEndCross, zTopEndLandingBar));
                if (uEndAnchor > uEndCross + 10.0)
                    bottomFlightPts2D.Add((uEndAnchor, zTopEndLandingBar));

                // Nếu đoạn neo ngang bị ngắn do chiếu nghỉ hẹp, bẻ móc xuống trong phạm vi chiều dày chiếu nghỉ/dầm ngoài
                if (uEndAnchor - uEndCross < lNeoMain * 0.7)
                {
                    double maxHook = g.HasEndOuterBeam
                        ? Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm))
                        : Math.Max(0.0, endLandingThick - opt.CoverTopMm - opt.CoverBottomMm - opt.MainBarDiameterMm);
                    if (maxHook > 25.0)
                        bottomFlightPts2D.Add((uEndAnchor, zTopEndLandingBar - maxHook));
                }
            }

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
            // 2. THÉP ĐÁY CHIẾU NGHỈ ĐẦU TRÊN (BottomMainEndLanding) — Song song đáy chiếu nghỉ & mặt trên vế
            // =========================================================================
            if (g.EndLandingLengthMm > 150.0)
            {
                double slopeRatioEnd = g.RiseHeightMm / Math.Max(1.0, L);
                double zLandingBotBar = (g.EndTopZMm - g.EndLandingThicknessMm) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                double uLandingOuter = L + g.EndLandingLengthMm - opt.CoverSideMm;
                // Giao điểm giữa đường thép đáy chiếu nghỉ (z = zLandingBotBar) và đường thép mặt trên vế
                double uIntersect = L + (zLandingBotBar - zEndTopFlight) / Math.Max(0.15, slopeRatioEnd);
                uIntersect = Math.Max(0.0, Math.Min(uLandingOuter - 20.0, uIntersect));
                double uBackIntoFlight = Math.Max(0.0, uIntersect - lNeoMain * cosA);
                double zBackIntoFlight = zEndTopFlight + (uBackIntoFlight - L) * slopeRatioEnd;

                var endLandingPts2D = new List<(double u, double z)>
                {
                    (uLandingOuter, zLandingBotBar + Math.Max(60.0, g.EndLandingThicknessMm - opt.CoverTopMm - opt.CoverBottomMm - opt.MainBarDiameterMm)),
                    (uLandingOuter, zLandingBotBar),
                    (uIntersect, zLandingBotBar)
                };

                if (uIntersect - uBackIntoFlight > 20.0)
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
            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                var fullTopPts2D = new List<(double u, double z)>();
                if (g.StartLandingLengthMm > 0 && !hasStepRiserAtStart)
                {
                    double zStartTopLandBar = g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                    double uStartOuter = -Math.Max(0.0, Math.Min(startAvail - opt.CoverSideMm, lNeoTop));
                    double uBendStart = (zStartTopLandBar - zStartTopFlight) / Math.Max(0.15, slopeRatio);
                    uBendStart = Math.Max(uStartOuter + 10.0, Math.Min(0.35 * L, uBendStart));
                    fullTopPts2D.Add((uStartOuter, zStartTopLandBar));
                    fullTopPts2D.Add((uBendStart, zStartTopLandBar));
                }
                else
                {
                    double uFullStart = opt.CoverSideMm;
                    fullTopPts2D.Add((uFullStart, zStartTopFlight + uFullStart * slopeRatio));
                }

                if (g.EndLandingLengthMm > 0)
                {
                    double zEndTopLandBar = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                    double uEndOuter = L + Math.Max(0.0, endAvail - opt.CoverSideMm);
                    double uBendEnd = L + (zEndTopLandBar - zEndTopFlight) / Math.Max(0.15, slopeRatio);
                    uBendEnd = Math.Max(0.5 * L, Math.Min(uEndOuter - 10.0, uBendEnd));
                    fullTopPts2D.Add((uBendEnd, zEndTopLandBar));
                    fullTopPts2D.Add((uEndOuter, zEndTopLandBar));
                }
                else
                {
                    double uFullEnd = Math.Max(opt.CoverSideMm + 10.0, L - opt.CoverSideMm);
                    fullTopPts2D.Add((uFullEnd, zStartTopFlight + uFullEnd * slopeRatio));
                }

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
                var topHatStartPts = new List<(double u, double z)>();
                if (g.StartLandingLengthMm <= 0 || hasStepRiserAtStart)
                {
                    double uStartHat = opt.CoverSideMm;
                    double zStartHat = zStartTopFlight + (uStartHat / Math.Max(1.0, L)) * (zEndTopFlight - zStartTopFlight);
                    double hookDown = Math.Max(0.0, Math.Min(80.0, zStartHat - (zStartSoffit + opt.CoverBottomMm)));
                    if (hookDown > 20.0)
                        topHatStartPts.Add((uStartHat, zStartHat - hookDown));
                    topHatStartPts.Add((uStartHat, zStartHat));
                    topHatStartPts.Add((hatHorizLen, zHatStartEnd));
                }
                else
                {
                    double zStartHatAnchor = g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                    double uStartHatOuter = -Math.Max(0.0, startAvail - opt.CoverSideMm);
                    double uBendStart = (zStartHatAnchor - zStartTopFlight) / Math.Max(0.15, slopeRatio);
                    uBendStart = Math.Max(uStartHatOuter + 10.0, Math.Min(hatHorizLen - 20.0, uBendStart));
                    double hookDownStart = g.HasStartOuterBeam
                        ? Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                        : Math.Max(0.0, Math.Min(100.0, startLandingThick - opt.CoverTopMm - opt.CoverBottomMm - opt.TopHatDiameterMm));

                    if (hookDownStart > 20.0)
                        topHatStartPts.Add((uStartHatOuter, zStartHatAnchor - hookDownStart));
                    topHatStartPts.Add((uStartHatOuter, zStartHatAnchor));
                    if (uBendStart - uStartHatOuter > 10.0)
                        topHatStartPts.Add((uBendStart, zStartHatAnchor));
                    topHatStartPts.Add((hatHorizLen, zHatStartEnd));
                }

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
                var topHatEndPts = new List<(double u, double z)>();
                if (g.EndLandingLengthMm <= 0)
                {
                    double uEndHat = Math.Max(uEndHatStart + 10.0, L - opt.CoverSideMm);
                    double zEndHat = zStartTopFlight + (uEndHat / Math.Max(1.0, L)) * (zEndTopFlight - zStartTopFlight);
                    double hookDown = Math.Max(0.0, Math.Min(80.0, zEndHat - (zEndSoffit + opt.CoverBottomMm)));
                    topHatEndPts.Add((uEndHatStart, zHatEndStart));
                    topHatEndPts.Add((uEndHat, zEndHat));
                    if (hookDown > 20.0)
                        topHatEndPts.Add((uEndHat, zEndHat - hookDown));
                }
                else
                {
                    double zEndHatAnchor = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                    double uEndHatOuter = L + Math.Max(0.0, endAvail - opt.CoverSideMm);
                    double uBendEnd = L + (zEndHatAnchor - zEndTopFlight) / Math.Max(0.15, slopeRatio);
                    uBendEnd = Math.Max(uEndHatStart + 20.0, Math.Min(uEndHatOuter, uBendEnd));
                    double hookDownEnd = g.HasEndOuterBeam
                        ? Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                        : Math.Max(0.0, Math.Min(100.0, endLandingThick - opt.CoverTopMm - opt.CoverBottomMm - opt.TopHatDiameterMm));

                    topHatEndPts.Add((uEndHatStart, zHatEndStart));
                    topHatEndPts.Add((uBendEnd, zEndHatAnchor));
                    if (uEndHatOuter - uBendEnd > 10.0)
                        topHatEndPts.Add((uEndHatOuter, zEndHatAnchor));
                    if (hookDownEnd > 20.0)
                        topHatEndPts.Add((uEndHatOuter, zEndHatAnchor - hookDownEnd));
                }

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
            // 4. THÉP PHÂN BỐ NGANG BẢN THANG & CHIẾU NGHỈ (Rebar Set)
            // =========================================================================
            double inclinedLength = Math.Sqrt(L * L + g.RiseHeightMm * g.RiseHeightMm);
            var flightSlopeDir = (g.SoffitEndCenterMm - g.SoffitStartCenterMm).Normalize();

            // Nằm ngay trên thép dọc lớp dưới, lùi vào CoverSideMm dọc theo phương nghiêng
            double distBotOffsetVert = (opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm) / cosA;
            var distBotOrigin = g.SoffitStartCenterMm + flightSlopeDir * opt.CoverSideMm + new Vector3Mm(0, 0, distBotOffsetVert);
            var distBotP1 = distBotOrigin + g.WidthDir * (-0.5 * distWidth);
            var distBotP2 = distBotOrigin + g.WidthDir * (0.5 * distWidth);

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
                var distTopOrigin = g.SoffitStartCenterMm + flightSlopeDir * opt.CoverSideMm + new Vector3Mm(0, 0, distTopOffsetVert);
                var distTopP1 = distTopOrigin + g.WidthDir * (-0.5 * distWidth);
                var distTopP2 = distTopOrigin + g.WidthDir * (0.5 * distWidth);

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
            else
            {
                double hatHorizLen = Math.Max(opt.MinTopHatLengthMm, L * opt.TopHatLengthRatio);
                hatHorizLen = Math.Min(hatHorizLen, L * 0.45);
                double hatInclinedLen = hatHorizLen / cosA;
                double distTopOffsetVert = (g.WaistThicknessMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm) / cosA;

                if (hatInclinedLen > 150.0)
                {
                    var hatStartDistOrigin = g.SoffitStartCenterMm + flightSlopeDir * opt.CoverSideMm + new Vector3Mm(0, 0, distTopOffsetVert);
                    plan.Groups.Add(new StairRebarGroupSpec
                    {
                        Role = StairBarRole.DistTopFlight,
                        Description = $"Thép phân bố giữ mũ gối chân vế {g.FlightIndex}",
                        BarDiameterMm = opt.DistBarDiameterMm,
                        SpacingMm = opt.DistSpacingMm,
                        DistributionLengthMm = Math.Max(100.0, hatInclinedLen - opt.CoverSideMm),
                        IsRebarSet = true,
                        DistributionNormal = flightSlopeDir,
                        PointsMm = new List<Point3Mm>
                        {
                            hatStartDistOrigin + g.WidthDir * (-0.5 * distWidth),
                            hatStartDistOrigin + g.WidthDir * (0.5 * distWidth)
                        }
                    });

                    double startEndHatSlope = Math.Max(opt.CoverSideMm, inclinedLength - hatInclinedLen);
                    var hatEndDistOrigin = g.SoffitStartCenterMm + flightSlopeDir * startEndHatSlope + new Vector3Mm(0, 0, distTopOffsetVert);
                    plan.Groups.Add(new StairRebarGroupSpec
                    {
                        Role = StairBarRole.DistTopFlight,
                        Description = $"Thép phân bố giữ mũ gối đỉnh vế {g.FlightIndex}",
                        BarDiameterMm = opt.DistBarDiameterMm,
                        SpacingMm = opt.DistSpacingMm,
                        DistributionLengthMm = Math.Max(100.0, hatInclinedLen - opt.CoverSideMm),
                        IsRebarSet = true,
                        DistributionNormal = flightSlopeDir,
                        PointsMm = new List<Point3Mm>
                        {
                            hatEndDistOrigin + g.WidthDir * (-0.5 * distWidth),
                            hatEndDistOrigin + g.WidthDir * (0.5 * distWidth)
                        }
                    });
                }
            }

            if (g.StartLandingLengthMm > 150.0 && !hasStepRiserAtStart && !g.HasSharedStartLandingWithPrev)
            {
                double zStartLandBotDist = (g.StartTopZMm - startLandingThick) + opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm;
                double zStartLandTopDist = g.StartTopZMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm;
                double distLenStart = Math.Max(100.0, g.StartLandingLengthMm - 2.0 * opt.CoverSideMm);
                double uStartDistOrigin = -g.StartLandingLengthMm + opt.CoverSideMm;

                double sMinV = (g.StartLandingOffsetMaxVMm > g.StartLandingOffsetMinVMm)
                    ? g.StartLandingOffsetMinVMm + opt.CoverSideMm
                    : -0.5 * distWidth;
                double sMaxV = (g.StartLandingOffsetMaxVMm > g.StartLandingOffsetMinVMm)
                    ? g.StartLandingOffsetMaxVMm - opt.CoverSideMm
                    : 0.5 * distWidth;

                var pBot1 = Convert2DListTo3D(g, sMinV, new List<(double u, double z)> { (uStartDistOrigin, zStartLandBotDist) })[0];
                var pBot2 = Convert2DListTo3D(g, sMaxV, new List<(double u, double z)> { (uStartDistOrigin, zStartLandBotDist) })[0];
                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.DistLandingStart,
                    Description = $"Thép phân bố ngang lớp dưới chiếu tới vế {g.FlightIndex}",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = distLenStart,
                    IsRebarSet = true,
                    DistributionNormal = g.RunDir,
                    PointsMm = new List<Point3Mm> { pBot1, pBot2 }
                });

                if (zStartLandTopDist > zStartLandBotDist + 15.0)
                {
                    var pTop1 = Convert2DListTo3D(g, sMinV, new List<(double u, double z)> { (uStartDistOrigin, zStartLandTopDist) })[0];
                    var pTop2 = Convert2DListTo3D(g, sMaxV, new List<(double u, double z)> { (uStartDistOrigin, zStartLandTopDist) })[0];
                    plan.Groups.Add(new StairRebarGroupSpec
                    {
                        Role = StairBarRole.DistLandingStart,
                        Description = $"Thép phân bố ngang lớp trên chiếu tới vế {g.FlightIndex}",
                        BarDiameterMm = opt.DistBarDiameterMm,
                        SpacingMm = opt.DistSpacingMm,
                        DistributionLengthMm = distLenStart,
                        IsRebarSet = true,
                        DistributionNormal = g.RunDir,
                        PointsMm = new List<Point3Mm> { pTop1, pTop2 }
                    });
                }
            }

            if (g.EndLandingLengthMm > 150.0)
            {
                double zEndLandDist = (g.EndTopZMm - endLandingThick) + opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm;
                double zEndLandTopDist = g.EndTopZMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm;
                double distLenEnd = Math.Max(100.0, g.EndLandingLengthMm - 2.0 * opt.CoverSideMm);

                double eMinV = (g.EndLandingOffsetMaxVMm > g.EndLandingOffsetMinVMm)
                    ? g.EndLandingOffsetMinVMm + opt.CoverSideMm
                    : -0.5 * distWidth;
                double eMaxV = (g.EndLandingOffsetMaxVMm > g.EndLandingOffsetMinVMm)
                    ? g.EndLandingOffsetMaxVMm - opt.CoverSideMm
                    : 0.5 * distWidth;

                var p1 = Convert2DListTo3D(g, eMinV, new List<(double u, double z)> { (L + opt.CoverSideMm, zEndLandDist) })[0];
                var p2 = Convert2DListTo3D(g, eMaxV, new List<(double u, double z)> { (L + opt.CoverSideMm, zEndLandDist) })[0];
                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.DistLandingEnd,
                    Description = $"Thép phân bố ngang lớp dưới chiếu nghỉ trên vế {g.FlightIndex}",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = distLenEnd,
                    IsRebarSet = true,
                    DistributionNormal = g.RunDir,
                    PointsMm = new List<Point3Mm> { p1, p2 }
                });

                if (zEndLandTopDist > zEndLandDist + 15.0)
                {
                    var pTop1 = Convert2DListTo3D(g, eMinV, new List<(double u, double z)> { (L + opt.CoverSideMm, zEndLandTopDist) })[0];
                    var pTop2 = Convert2DListTo3D(g, eMaxV, new List<(double u, double z)> { (L + opt.CoverSideMm, zEndLandTopDist) })[0];
                    plan.Groups.Add(new StairRebarGroupSpec
                    {
                        Role = StairBarRole.DistLandingEnd,
                        Description = $"Thép phân bố ngang lớp trên chiếu nghỉ trên vế {g.FlightIndex}",
                        BarDiameterMm = opt.DistBarDiameterMm,
                        SpacingMm = opt.DistSpacingMm,
                        DistributionLengthMm = distLenEnd,
                        IsRebarSet = true,
                        DistributionNormal = g.RunDir,
                        PointsMm = new List<Point3Mm> { pTop1, pTop2 }
                    });
                }

                // Nếu chiếu nghỉ chung mở rộng sang vế song song (có khe hở giếng thang), bổ sung thép dọc cho vùng khe hở chiếu nghỉ
                double zLandBotBar = (g.EndTopZMm - endLandingThick) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                double zLandTopBar = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                double uLandInner = L + opt.CoverSideMm;
                double uLandOuter = L + Math.Max(0.0, g.EndLandingLengthMm - opt.CoverSideMm);
                if (uLandOuter - uLandInner > 100.0)
                {
                    double gapPlusWidth = (eMaxV - 0.5 * distWidth) - g.WidthMm;
                    if (gapPlusWidth > 40.0)
                    {
                        double gapStartV = 0.5 * distWidth + 0.5 * opt.MainSpacingMm;
                        AddSharedLandingGapBars(plan, g, opt, gapStartV, gapPlusWidth, uLandInner, uLandOuter, zLandBotBar, zLandTopBar, endLandingThick);
                    }
                    double gapMinusWidth = (-0.5 * distWidth - eMinV) - g.WidthMm;
                    if (gapMinusWidth > 40.0)
                    {
                        double gapStartV = eMinV + g.WidthMm + 0.5 * opt.MainSpacingMm;
                        AddSharedLandingGapBars(plan, g, opt, gapStartV, gapMinusWidth, uLandInner, uLandOuter, zLandBotBar, zLandTopBar, endLandingThick);
                    }
                }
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

        /// <summary>
        /// Tạo thép cho bản thang đứng chuyển tiếp giữa chiếu nghỉ cuối vế trước và chân vế sau
        /// (khi cao độ chân vế sau cao hơn mặt trên chiếu nghỉ vế trước).
        /// </summary>
        public StairFlightRebarPlan BuildTransitionPlan(
            StairFlightGeometry prev,
            StairFlightGeometry next,
            StairRebarOptions opt)
        {
            if (prev == null) throw new ArgumentNullException(nameof(prev));
            if (next == null) throw new ArgumentNullException(nameof(next));
            if (opt == null) throw new ArgumentNullException(nameof(opt));

            if (prev.EndLandingLengthMm <= 100.0 || next.SoffitStartCenterMm.Z <= prev.EndTopZMm + 50.0)
                return null;

            double cosA = Math.Max(0.25, next.SlopeCos);
            double slopeRatio = next.RiseHeightMm / Math.Max(1.0, next.HorizontalRunLengthMm);
            double wallThick = Math.Max(80.0, next.WaistThicknessMm);
            double distWidth = Math.Max(100.0, next.WidthMm - 2.0 * opt.CoverSideMm);
            double startVOffset = -0.5 * distWidth;

            double uWallBack = -wallThick + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
            double uWallFront = -opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
            if (uWallFront <= uWallBack + 10.0)
            {
                uWallBack = -0.75 * wallThick;
                uWallFront = -0.25 * wallThick;
            }

            double zLandBotBar = (prev.EndTopZMm - prev.EndLandingThicknessMm) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
            double zLandTopBar = prev.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
            double zNextBotBar = next.SoffitStartCenterMm.Z + (opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm) / cosA;
            double zNextTopBar = next.SoffitStartCenterMm.Z + (next.WaistThicknessMm / cosA) - (opt.CoverTopMm + 0.5 * opt.MainBarDiameterMm) / cosA;

            double availBackU;
            if (next.StartLandingLengthMm > wallThick + 20.0)
            {
                availBackU = next.StartLandingLengthMm;
            }
            else
            {
                // Kiểm tra tâm chiếu nghỉ của prev nằm về phía -next.RunDir hay +next.RunDir
                var prevLandCenter = prev.SoffitEndCenterMm + prev.RunDir * (0.5 * prev.EndLandingLengthMm);
                double centerUInNext = next.RunDir.Dot(prevLandCenter - next.SoffitStartCenterMm);
                double halfSpanAlongNext = Math.Abs(prev.RunDir.Dot(next.RunDir)) * (0.5 * prev.EndLandingLengthMm)
                    + Math.Abs(prev.WidthDir.Dot(next.RunDir)) * (0.5 * prev.WidthMm);
                double backExtent = -centerUInNext + halfSpanAlongNext;
                availBackU = backExtent > wallThick + 20.0 ? backExtent : wallThick;
            }
            double uLandOuter = -availBackU + opt.CoverSideMm;
            double lNeoSlope = Math.Min(opt.GetAnchorageLengthMm(opt.MainBarDiameterMm), Math.Max(200.0, next.HorizontalRunLengthMm * 0.4));

            var plan = new StairFlightRebarPlan
            {
                FlightIndex = 100 + prev.FlightIndex,
                Geometry = next
            };

            // 1. Thép đứng mặt ngoài (từ đáy chiếu nghỉ -> thẳng đứng mặt ngoài -> song song mặt trên vế sau)
            double zTopAtWallBack = zNextTopBar + uWallBack * slopeRatio;
            var outerPts = new List<(double u, double z)>();
            if (uLandOuter < uWallBack - 20.0)
                outerPts.Add((uLandOuter, zLandBotBar));
            else
                outerPts.Add((Math.Min(lNeoSlope, prev.EndLandingLengthMm - wallThick), zLandBotBar));
            outerPts.Add((uWallBack, zLandBotBar));
            outerPts.Add((uWallBack, zTopAtWallBack));
            outerPts.Add((lNeoSlope, zNextTopBar + lNeoSlope * slopeRatio));
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.VerticalRiserOuter,
                Description = $"Thép bản đứng mặt ngoài nối vế {prev.FlightIndex}-{next.FlightIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = next.WidthDir,
                PointsMm = Convert2DListTo3D(next, startVOffset, outerPts)
            });

            // 2. Thép đứng mặt trong (từ mặt trên chiếu nghỉ -> mặt trong bản đứng -> đáy vế sau)
            double zBotAtWallFront = Math.Max(zLandTopBar + 20.0, zNextBotBar + uWallFront * slopeRatio);
            var innerPts = new List<(double u, double z)>();
            if (uLandOuter < uWallFront - 20.0)
                innerPts.Add((uLandOuter, zLandTopBar));
            else
                innerPts.Add((Math.Min(lNeoSlope, prev.EndLandingLengthMm - wallThick), zLandTopBar));
            innerPts.Add((uWallFront, zLandTopBar));
            innerPts.Add((uWallFront, zBotAtWallFront));
            innerPts.Add((lNeoSlope, zNextBotBar + lNeoSlope * slopeRatio));
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.VerticalRiserInner,
                Description = $"Thép bản đứng mặt trong nối vế {prev.FlightIndex}-{next.FlightIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = next.WidthDir,
                PointsMm = Convert2DListTo3D(next, startVOffset, innerPts)
            });

            // 3. Thép phân bố ngang bản đứng
            double zDistStart = prev.EndTopZMm + opt.CoverBottomMm;
            double zDistEnd = next.SoffitStartCenterMm.Z;
            double distHeight = zDistEnd - zDistStart;
            if (distHeight > 60.0)
            {
                double uMid = 0.5 * (uWallBack + uWallFront);
                var p1 = Convert2DListTo3D(next, startVOffset, new List<(double u, double z)> { (uMid, zDistStart) })[0];
                var p2 = Convert2DListTo3D(next, startVOffset + distWidth, new List<(double u, double z)> { (uMid, zDistStart) })[0];
                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.DistVerticalRiser,
                    Description = $"Thép phân bố ngang bản đứng nối vế {prev.FlightIndex}-{next.FlightIndex}",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = distHeight,
                    IsRebarSet = true,
                    DistributionNormal = new Vector3Mm(0, 0, 1),
                    PointsMm = new List<Point3Mm> { p1, p2 }
                });
            }

            return plan;
        }

        private static StairFlightGeometry ApplyShapePreset(StairFlightGeometry src, StairShapePreset preset, out bool forceFullTopMesh)
        {
            forceFullTopMesh = preset == StairShapePreset.Type5;
            if (preset == StairShapePreset.AutoDetect || preset == StairShapePreset.Type1Folded || preset == StairShapePreset.Type6)
                return src;

            var g = new StairFlightGeometry
            {
                FlightIndex = src.FlightIndex,
                SoffitStartCenterMm = src.SoffitStartCenterMm,
                SoffitEndCenterMm = src.SoffitEndCenterMm,
                RunDir = src.RunDir,
                WidthDir = src.WidthDir,
                SlabUpNormal = src.SlabUpNormal,
                SlopeAngleRad = src.SlopeAngleRad,
                WidthMm = src.WidthMm,
                HorizontalRunLengthMm = src.HorizontalRunLengthMm,
                RiseHeightMm = src.RiseHeightMm,
                WaistThicknessMm = src.WaistThicknessMm,
                StartTopZMm = src.StartTopZMm,
                EndTopZMm = src.EndTopZMm,
                StartLandingLengthMm = src.StartLandingLengthMm,
                StartLandingThicknessMm = src.StartLandingThicknessMm,
                StartLandingOffsetMinVMm = src.StartLandingOffsetMinVMm,
                StartLandingOffsetMaxVMm = src.StartLandingOffsetMaxVMm,
                HasSharedStartLandingWithPrev = src.HasSharedStartLandingWithPrev,
                HasStartBeam = src.HasStartBeam,
                HasStartOuterBeam = src.HasStartOuterBeam,
                StartBeamWidthMm = src.StartBeamWidthMm,
                StartBeamDepthMm = src.StartBeamDepthMm,
                EndLandingLengthMm = src.EndLandingLengthMm,
                EndLandingThicknessMm = src.EndLandingThicknessMm,
                EndLandingOffsetMinVMm = src.EndLandingOffsetMinVMm,
                EndLandingOffsetMaxVMm = src.EndLandingOffsetMaxVMm,
                HasEndBeam = src.HasEndBeam,
                HasEndOuterBeam = src.HasEndOuterBeam,
                EndBeamWidthMm = src.EndBeamWidthMm,
                EndBeamDepthMm = src.EndBeamDepthMm,
                NumberOfSteps = src.NumberOfSteps,
                RiserHeightMm = src.RiserHeightMm,
                TreadDepthMm = src.TreadDepthMm
            };

            if (preset == StairShapePreset.Type1Unfolded)
            {
                // Type 1 không gấp: bỏ đoạn chiếu nghỉ gập hai đầu, thép chạy gọn trong bản vế và neo gối
                g.StartLandingLengthMm = 0;
                g.EndLandingLengthMm = 0;
                g.HasSharedStartLandingWithPrev = false;
            }
            else if (preset == StairShapePreset.Type2)
            {
                // Type 2: chỉ có chiếu nghỉ đầu trên, đầu dưới tựa dầm/gối
                g.StartLandingLengthMm = 0;
                g.HasSharedStartLandingWithPrev = false;
            }
            else if (preset == StairShapePreset.Type3)
            {
                // Type 3: chỉ có chiếu tới đầu dưới, đầu trên tựa dầm/gối
                g.EndLandingLengthMm = 0;
            }

            return g;
        }

        /// <summary>
        /// Kiểu 7 — Chiếu nghỉ (LandingOnly): lưới thép 2 lớp 2 phương vuông góc có móc biên U gọn trong bản.
        /// </summary>
        private static StairFlightRebarPlan BuildLandingOnlyPlan(StairFlightGeometry g, StairRebarOptions opt)
        {
            var plan = new StairFlightRebarPlan { FlightIndex = g.FlightIndex, Geometry = g };
            double lenU = g.EndLandingLengthMm > 150.0
                ? g.EndLandingLengthMm
                : (g.StartLandingLengthMm > 150.0 ? g.StartLandingLengthMm : Math.Max(600.0, g.HorizontalRunLengthMm));
            double uOrigin = g.EndLandingLengthMm > 150.0
                ? g.HorizontalRunLengthMm
                : (g.StartLandingLengthMm > 150.0 ? -g.StartLandingLengthMm : 0.0);
            double thick = g.EndLandingThicknessMm > 60.0 ? g.EndLandingThicknessMm : Math.Max(100.0, g.WaistThicknessMm);
            double zTop = g.EndLandingLengthMm > 150.0 ? g.EndTopZMm : (g.StartLandingLengthMm > 150.0 ? g.StartTopZMm : g.SoffitStartCenterMm.Z + thick);
            double zBotBar = (zTop - thick) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
            double zTopBar = zTop - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;

            double vMin = (g.EndLandingOffsetMaxVMm > g.EndLandingOffsetMinVMm)
                ? g.EndLandingOffsetMinVMm + opt.CoverSideMm
                : -0.5 * Math.Max(100.0, g.WidthMm - 2.0 * opt.CoverSideMm);
            double vMax = (g.EndLandingOffsetMaxVMm > g.EndLandingOffsetMinVMm)
                ? g.EndLandingOffsetMaxVMm - opt.CoverSideMm
                : 0.5 * Math.Max(100.0, g.WidthMm - 2.0 * opt.CoverSideMm);
            double distV = Math.Max(100.0, vMax - vMin);

            double uStart = uOrigin + opt.CoverSideMm;
            double uEnd = uOrigin + Math.Max(opt.CoverSideMm + 100.0, lenU - opt.CoverSideMm);
            double hook = Math.Max(0.0, Math.Min(80.0, zTopBar - zBotBar));

            // 1. Thép phương chính (RunDir) lớp dưới & lớp trên
            var botPts = new List<(double u, double z)>
            {
                (uStart, zBotBar + hook),
                (uStart, zBotBar),
                (uEnd, zBotBar),
                (uEnd, zBotBar + hook)
            };
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.BottomMainEndLanding,
                Description = $"Chiếu nghỉ {g.FlightIndex}: Thép lớp dưới phương chính",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distV,
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, vMin, botPts)
            });

            var topPts = new List<(double u, double z)>
            {
                (uStart, zTopBar - hook),
                (uStart, zTopBar),
                (uEnd, zTopBar),
                (uEnd, zTopBar - hook)
            };
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.TopHatEnd,
                Description = $"Chiếu nghỉ {g.FlightIndex}: Thép lớp trên phương chính",
                BarDiameterMm = opt.TopHatDiameterMm,
                SpacingMm = opt.TopHatSpacingMm,
                DistributionLengthMm = distV,
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, vMin, topPts)
            });

            // 2. Thép phương vuông góc (WidthDir) lớp dưới & lớp trên
            double zDistBot = zBotBar + 0.5 * opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm;
            double zDistTop = zTopBar - 0.5 * opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm;
            double distLenU = Math.Max(100.0, uEnd - uStart);

            var pBot1 = Convert2DListTo3D(g, vMin, new List<(double u, double z)> { (uStart, zDistBot) })[0];
            var pBot2 = Convert2DListTo3D(g, vMax, new List<(double u, double z)> { (uStart, zDistBot) })[0];
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.DistLandingEnd,
                Description = $"Chiếu nghỉ {g.FlightIndex}: Thép phương ngang lớp dưới",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                DistributionLengthMm = distLenU,
                IsRebarSet = true,
                DistributionNormal = g.RunDir,
                PointsMm = new List<Point3Mm> { pBot1, pBot2 }
            });

            if (zDistTop > zDistBot + 15.0)
            {
                var pTop1 = Convert2DListTo3D(g, vMin, new List<(double u, double z)> { (uStart, zDistTop) })[0];
                var pTop2 = Convert2DListTo3D(g, vMax, new List<(double u, double z)> { (uStart, zDistTop) })[0];
                plan.Groups.Add(new StairRebarGroupSpec
                {
                    Role = StairBarRole.DistLandingEnd,
                    Description = $"Chiếu nghỉ {g.FlightIndex}: Thép phương ngang lớp trên",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = distLenU,
                    IsRebarSet = true,
                    DistributionNormal = g.RunDir,
                    PointsMm = new List<Point3Mm> { pTop1, pTop2 }
                });
            }

            return plan;
        }

        /// <summary>
        /// Kiểu 8 — Dầm thang (StairBeam): thép dọc chủ lực 2 lớp (trên/dưới) + thép đai khép kín rải dọc theo vế nghiêng.
        /// </summary>
        private static StairFlightRebarPlan BuildStairBeamPlan(StairFlightGeometry g, StairRebarOptions opt)
        {
            var plan = new StairFlightRebarPlan { FlightIndex = g.FlightIndex, Geometry = g };
            double L = Math.Max(200.0, g.HorizontalRunLengthMm);
            double cosA = Math.Max(0.25, g.SlopeCos);
            double beamH = Math.Max(g.WaistThicknessMm, 250.0);
            double beamW = Math.Max(150.0, Math.Min(g.WidthMm, 400.0));
            double coreW = Math.Max(80.0, beamW - 2.0 * opt.CoverSideMm - 2.0 * opt.DistBarDiameterMm);
            double startV = -0.5 * coreW;

            double zStartBot = g.SoffitStartCenterMm.Z + (opt.CoverBottomMm + opt.DistBarDiameterMm + 0.5 * opt.MainBarDiameterMm) / cosA;
            double zEndBot = g.SoffitEndCenterMm.Z + (opt.CoverBottomMm + opt.DistBarDiameterMm + 0.5 * opt.MainBarDiameterMm) / cosA;
            double zStartTop = g.SoffitStartCenterMm.Z + (beamH - opt.CoverTopMm - opt.DistBarDiameterMm - 0.5 * opt.TopHatDiameterMm) / cosA;
            double zEndTop = g.SoffitEndCenterMm.Z + (beamH - opt.CoverTopMm - opt.DistBarDiameterMm - 0.5 * opt.TopHatDiameterMm) / cosA;

            double u0 = opt.CoverSideMm;
            double u1 = Math.Max(u0 + 100.0, L - opt.CoverSideMm);
            double slopeRatio = g.RiseHeightMm / L;

            // 1. Thép dọc đáy dầm thang (móc lên 2 đầu)
            double zBot0 = zStartBot + u0 * slopeRatio;
            double zBot1 = zStartBot + u1 * slopeRatio;
            double hookH = Math.Max(60.0, Math.Min(120.0, zStartTop - zStartBot));
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.BottomMainFlight,
                Description = $"Dầm thang {g.FlightIndex}: Thép dọc chủ lực lớp dưới",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = Math.Max(60.0, Math.Min(opt.MainSpacingMm, coreW)),
                DistributionLengthMm = coreW,
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, startV, new List<(double u, double z)>
                {
                    (u0, zBot0 + hookH),
                    (u0, zBot0),
                    (u1, zBot1),
                    (u1, zBot1 + hookH)
                })
            });

            // 2. Thép dọc lớp trên dầm thang (móc xuống 2 đầu)
            double zTop0 = zStartTop + u0 * slopeRatio;
            double zTop1 = zStartTop + u1 * slopeRatio;
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.TopFullFlight,
                Description = $"Dầm thang {g.FlightIndex}: Thép dọc chủ lực lớp trên",
                BarDiameterMm = opt.TopHatDiameterMm,
                SpacingMm = Math.Max(60.0, Math.Min(opt.TopHatSpacingMm, coreW)),
                DistributionLengthMm = coreW,
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, startV, new List<(double u, double z)>
                {
                    (u0, zTop0 - hookH),
                    (u0, zTop0),
                    (u1, zTop1),
                    (u1, zTop1 - hookH)
                })
            });

            // 3. Thép đai khép kín vuông góc trục nghiêng dầm thang
            double inclinedLen = Math.Sqrt(L * L + g.RiseHeightMm * g.RiseHeightMm);
            var slopeDir = (g.SoffitEndCenterMm - g.SoffitStartCenterMm).Normalize();
            var upNorm = g.SlabUpNormal.Length > 1e-6 ? g.SlabUpNormal.Normalize() : new Vector3Mm(0, 0, 1);

            double stirrupW = Math.Max(80.0, beamW - 2.0 * opt.CoverSideMm);
            double stirrupH = Math.Max(80.0, beamH - opt.CoverBottomMm - opt.CoverTopMm);
            var baseCenter = g.SoffitStartCenterMm + slopeDir * opt.CoverSideMm + upNorm * (opt.CoverBottomMm + 0.5 * opt.DistBarDiameterMm);

            var c0 = baseCenter - g.WidthDir * (0.5 * stirrupW);
            var c1 = baseCenter + g.WidthDir * (0.5 * stirrupW);
            var c2 = c1 + upNorm * stirrupH;
            var c3 = c0 + upNorm * stirrupH;

            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.StairBeamStirrup,
                Description = $"Dầm thang {g.FlightIndex}: Thép đai kín dọc vế",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                DistributionLengthMm = Math.Max(150.0, inclinedLen - 2.0 * opt.CoverSideMm),
                IsRebarSet = true,
                DistributionNormal = slopeDir,
                PointsMm = new List<Point3Mm> { c0, c1, c2, c3, c0 }
            });

            return plan;
        }

        private static void AddSharedLandingGapBars(
            StairFlightRebarPlan plan,
            StairFlightGeometry g,
            StairRebarOptions opt,
            double gapStartVOffsetMm,
            double gapWidthMm,
            double uInner,
            double uOuter,
            double zBotBar,
            double zTopBar,
            double landingThick)
        {
            double hook = Math.Max(0.0, Math.Min(80.0, landingThick - opt.CoverTopMm - opt.CoverBottomMm - opt.MainBarDiameterMm));
            var botPts = new List<(double u, double z)>
            {
                (uOuter, zBotBar + hook),
                (uOuter, zBotBar),
                (uInner, zBotBar),
                (uInner, zBotBar + hook)
            };
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.BottomMainEndLanding,
                Description = $"Thép lớp dưới vùng khe hở chiếu nghỉ vế {g.FlightIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = Math.Max(20.0, gapWidthMm - opt.MainSpacingMm),
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, gapStartVOffsetMm, botPts)
            });

            var topPts = new List<(double u, double z)>
            {
                (uInner, zTopBar - hook),
                (uInner, zTopBar),
                (uOuter, zTopBar),
                (uOuter, zTopBar - hook)
            };
            plan.Groups.Add(new StairRebarGroupSpec
            {
                Role = StairBarRole.TopHatEnd,
                Description = $"Thép lớp trên vùng khe hở chiếu nghỉ vế {g.FlightIndex}",
                BarDiameterMm = opt.TopHatDiameterMm,
                SpacingMm = opt.TopHatSpacingMm,
                DistributionLengthMm = Math.Max(20.0, gapWidthMm - opt.TopHatSpacingMm),
                IsRebarSet = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, gapStartVOffsetMm, topPts)
            });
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

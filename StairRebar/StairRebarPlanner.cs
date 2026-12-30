using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Lập kế hoạch tọa độ 3D cốt thép cho toàn bộ hệ cầu thang theo TCVN 5574:2018 &amp; thực tế thi công VN:
    /// - Tách thanh cắt chéo chữ X tại góc lõm cổ thang (cổ trên lớp đáy, cổ dưới lớp trên).
    /// - Bám sát đa giác Solid thực tế &amp; kẹp biên bê tông (không đâm xuyên dầm/sàn/không khí).
    /// - Hỗ trợ vế vát xéo/biến thiên bề rộng, cổ giật cấp chữ Z (chẻ quạt), thép chờ chân thang 40d,
    ///   chiếu nghỉ 2 phương, dầm limon đúc liền, thang zig-zag và thang cong/xoắn ốc.
    /// </summary>
    public sealed class StairRebarPlanner
    {
        public StairSystemRebarPlan BuildSystemPlan(StairSystemModel system, StairRebarOptions opt)
        {
            if (system == null) throw new ArgumentNullException(nameof(system));
            if (opt == null) throw new ArgumentNullException(nameof(opt));

            var sysPlan = new StairSystemRebarPlan();

            foreach (var flight in system.Flights)
                sysPlan.FlightPlans.Add(BuildPlan(flight, opt));

            if (opt.IncludeTwoWayLandingMesh)
            {
                foreach (var landing in system.Landings)
                    AddLandingGroups(landing, opt, sysPlan.LandingGroups);
            }

            if (opt.IncludeStringerBeams)
            {
                foreach (var beam in system.StringerBeams)
                    AddStringerBeamGroups(beam, opt, sysPlan.StringerGroups);
            }

            foreach (var zz in system.ZigZagFlights)
                AddZigZagGroups(zz, opt, sysPlan.ZigZagGroups);

            foreach (var curved in system.CurvedFlights)
                AddCurvedGroups(curved, opt, sysPlan.CurvedGroups);

            return sysPlan;
        }

        public StairFlightRebarPlan BuildPlan(StairFlightGeometry g, StairRebarOptions opt)
        {
            if (g == null) throw new ArgumentNullException(nameof(g));
            if (opt == null) throw new ArgumentNullException(nameof(opt));

            var plan = new StairFlightRebarPlan
            {
                FlightIndex = g.FlightIndex,
                HostElementIdValue = g.HostElementIdValue,
                Geometry = g
            };

            double L = g.HorizontalRunLengthMm;
            double zStartSoffit = g.SoffitStartCenterMm.Z;
            double zEndSoffit = g.SoffitEndCenterMm.Z;

            double cosA = Math.Max(0.25, g.SlopeCos);
            double sinA = g.SlopeSin;

            double offBotVert = (opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm) / cosA;
            double offTopVert = (opt.CoverTopMm + 0.5 * opt.TopHatDiameterMm) / cosA;

            double lNeoMain = opt.GetAnchorageLengthMm(opt.MainBarDiameterMm);
            double lNeoTop = opt.GetAnchorageLengthMm(opt.TopHatDiameterMm);

            double distWidth = Math.Max(100.0, g.WidthMm - 2.0 * opt.CoverSideMm);
            double startVOffset = -0.5 * distWidth;

            double zStartBotBar = zStartSoffit + offBotVert;
            double zEndBotBar = zEndSoffit + offBotVert;
            double zStartTopFlight = zStartSoffit + (g.WaistThicknessMm / cosA) - offTopVert;
            double zEndTopFlight = zEndSoffit + (g.WaistThicknessMm / cosA) - offTopVert;

            // Tính khoảng neo hợp lệ thực tế tại đầu dưới & đầu trên dựa theo chiếu nghỉ / gối tựa thực
            double startEmbedLimit = ComputeEndEmbedLimit(
                isEnd: false,
                landingLen: g.StartLandingLengthMm,
                hasSupport: g.HasStartBeam,
                supportWidth: g.StartBeamWidthMm,
                coverSide: opt.CoverSideMm);

            double endEmbedLimit = ComputeEndEmbedLimit(
                isEnd: true,
                landingLen: g.EndLandingLengthMm,
                hasSupport: g.HasEndBeam,
                supportWidth: g.EndBeamWidthMm,
                coverSide: opt.CoverSideMm);

            // Tạo vùng giới hạn bê tông thực để kẹp thanh thép không lòi ra ngoài
            var concreteLoops = g.LongitudinalConcreteLoop2D != null && g.LongitudinalConcreteLoop2D.Count >= 3
                ? new List<IReadOnlyList<Point2Mm>> { g.LongitudinalConcreteLoop2D }
                : null;

            double minUAllowed = -startEmbedLimit;
            double maxUAllowed = L + endEmbedLimit;
            double minZAllowed = zStartSoffit - (g.HasStartBeam ? Math.Max(150.0, g.StartBeamDepthMm - opt.CoverBottomMm) : 50.0);
            double maxZAllowed = Math.Max(g.EndTopZMm, zEndTopFlight) + 50.0;

            // =========================================================================
            // 0. THÉP CHỜ CHÂN THANG (Starter Dowels 40d - khi bật thi công 2 đợt)
            // =========================================================================
            double starterLap = Math.Max(400.0, lNeoMain);
            if (opt.UseStarterDowelsAtBase)
            {
                double uStarterIn = -Math.Min(startEmbedLimit, lNeoMain);
                double hookDown = g.HasStartBeam
                    ? Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm))
                    : Math.Max(80.0, g.StartLandingThicknessMm - 2 * opt.CoverBottomMm);

                double uLapEnd = Math.Min(L * 0.45, starterLap * cosA);
                double zLapEnd = zStartBotBar + (uLapEnd / Math.Max(1.0, L)) * (zEndBotBar - zStartBotBar);

                var starterPts = new List<(double u, double z)>
                {
                    (uStarterIn, zStartBotBar - hookDown),
                    (uStarterIn, zStartBotBar),
                    (0.0, zStartBotBar),
                    (uLapEnd, zLapEnd)
                };
                starterPts = ClampIfNeeded(starterPts, concreteLoops, minUAllowed, maxUAllowed, minZAllowed, maxZAllowed);

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.StarterDowelStart,
                    Description = $"Thép chờ chân thang vế {g.FlightIndex} (nối chồng {starterLap:0}mm)",
                    BarDiameterMm = opt.MainBarDiameterMm,
                    SpacingMm = opt.MainSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, starterPts)
                });
            }

            // =========================================================================
            // 1. THÉP CHỊU LỰC DỌC ĐÁY VẾ (BottomMainFlight) — Chuẩn TCVN chữ X cổ trên
            // =========================================================================
            var bottomFlightPts2D = new List<(double u, double z)>();

            if (opt.UseStarterDowelsAtBase)
            {
                bottomFlightPts2D.Add((0.0, zStartBotBar));
            }
            else if (g.StartLandingLengthMm > 150.0)
            {
                // Cổ dưới có chiếu tới phẳng: đáy là góc lồi -> uốn liền vào đáy chiếu tới hoặc móc dầm
                double uStartAnchor = -Math.Min(startEmbedLimit, lNeoMain);
                double zStartBotLandingBar = (g.StartTopZMm - g.StartLandingThicknessMm) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                if (g.HasStartBeam)
                {
                    double hookDown = Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                    bottomFlightPts2D.Add((uStartAnchor, zStartBotLandingBar - hookDown));
                }
                bottomFlightPts2D.Add((uStartAnchor, zStartBotLandingBar));
                if (zStartBotBar - zStartBotLandingBar > 60.0)
                    bottomFlightPts2D.Add((0.0, zStartBotLandingBar));
                bottomFlightPts2D.Add((0.0, zStartBotBar));
            }
            else if (g.HasStartBeam)
            {
                double uStartAnchor = -Math.Min(startEmbedLimit, lNeoMain);
                if (g.StartSupportBox != null)
                {
                    double baseU = g.RunDir.Dot(g.SoffitStartCenterMm);
                    double bMinU = Math.Min(
                        g.RunDir.Dot(g.StartSupportBox.MinMm),
                        g.RunDir.Dot(g.StartSupportBox.MaxMm)) - baseU;
                    uStartAnchor = Math.Max(uStartAnchor, bMinU + opt.CoverSideMm);
                    uStartAnchor = Math.Min(0.0, uStartAnchor);
                }
                double hookDown = Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                if (uStartAnchor < -25.0)
                {
                    bottomFlightPts2D.Add((uStartAnchor, zStartBotBar - hookDown));
                    bottomFlightPts2D.Add((uStartAnchor, zStartBotBar));
                }
                else
                {
                    bottomFlightPts2D.Add((0.0, zStartBotBar - hookDown));
                }
                bottomFlightPts2D.Add((0.0, zStartBotBar));
            }
            else
            {
                // Chân vế cắt vát ngang trực tiếp trên mặt sàn: neo gọn trong sàn dưới không nhô cao hơn StartTopZMm
                double uStartAnchor = -Math.Min(startEmbedLimit, 250.0);
                double zFloorClamp = Math.Min(zStartBotBar, g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm);
                if (uStartAnchor < -30.0)
                {
                    bottomFlightPts2D.Add((uStartAnchor, zFloorClamp));
                    bottomFlightPts2D.Add((0.0, zStartBotBar));
                }
                else
                {
                    bottomFlightPts2D.Add((0.0, zStartBotBar));
                }
            }

            // Đầu trên vế:
            if (g.EndVerticalStepMm > 80.0)
            {
                // Cổ giật cấp đứng chữ Z (chiếu nghỉ chẻ quạt): thanh đáy vế đi thẳng tới cổ đứng và bẻ lên trong thân cổ đứng!
                double uNeck = Math.Max(50.0, L - opt.CoverSideMm);
                double zTopUpper = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
                bottomFlightPts2D.Add((uNeck, zEndBotBar));
                bottomFlightPts2D.Add((uNeck, zTopUpper));
                if (endEmbedLimit > 120.0)
                    bottomFlightPts2D.Add((uNeck + Math.Min(endEmbedLimit, lNeoMain), zTopUpper));
            }
            else if (g.EndLandingLengthMm > 150.0)
            {
                // Cổ trên có chiếu nghỉ phẳng: góc đáy là GÓC LÕM (<180°) -> bắt buộc cắt chéo chữ X lên lớp trên chiếu nghỉ!
                double zTopEndLandingBar = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;
                double deltaZCross = Math.Max(20.0, zTopEndLandingBar - zEndBotBar);
                double uCrossReach = deltaZCross * cosA / Math.Max(0.15, sinA);
                double uEndCross = Math.Min(L + endEmbedLimit, L + uCrossReach);
                double uEndAnchor = Math.Min(L + endEmbedLimit, uEndCross + lNeoMain);

                bottomFlightPts2D.Add((uEndCross, zTopEndLandingBar));
                if (uEndAnchor - uEndCross > 25.0)
                    bottomFlightPts2D.Add((uEndAnchor, zTopEndLandingBar));

                // Nếu neo ngang bị giới hạn bởi biên ngoài chiếu nghỉ chưa đủ L_neo -> bẻ mỏ 90° xuống
                if (uEndAnchor - uEndCross < lNeoMain - 50.0)
                {
                    double hookDown = g.HasEndBeam
                        ? Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm))
                        : Math.Max(70.0, g.EndLandingThicknessMm - 2 * opt.CoverBottomMm);
                    bottomFlightPts2D.Add((uEndAnchor, zTopEndLandingBar - hookDown));
                }
            }
            else
            {
                // Đỉnh vế kết thúc trực tiếp vào dầm tầng / sàn tầng (không có chiếu nghỉ phụ) -> neo gọn trong dầm/sàn!
                double zTopAnchor = Math.Min(g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm, zEndTopFlight);
                double uEndAnchor = L + Math.Min(endEmbedLimit, lNeoMain);
                bottomFlightPts2D.Add((L, zEndBotBar));
                if (uEndAnchor - L > 25.0)
                    bottomFlightPts2D.Add((uEndAnchor, zTopAnchor));

                if (g.HasEndBeam)
                {
                    double hookDown = Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.MainBarDiameterMm));
                    bottomFlightPts2D.Add((uEndAnchor, zTopAnchor - hookDown));
                }
            }

            bottomFlightPts2D = ClampIfNeeded(bottomFlightPts2D, concreteLoops, minUAllowed, maxUAllowed, minZAllowed, maxZAllowed);

            var botMainGroup = new StairRebarGroupSpec
            {
                HostElementIdValue = g.HostElementIdValue,
                Role = StairBarRole.BottomMainFlight,
                Description = $"Thép dọc đáy vế {g.FlightIndex} (neo chéo chữ X cổ thang)",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                HasScissorCrossAnchorage = true,
                DistributionNormal = g.WidthDir,
                PointsMm = Convert2DListTo3D(g, startVOffset, bottomFlightPts2D)
            };

            if (g.IsVaryingWidthOrSkewed)
                PopulateVaryingLongitudinalLoops(g, opt.MainSpacingMm, opt.CoverSideMm, bottomFlightPts2D, botMainGroup);

            plan.Groups.Add(botMainGroup);

            // =========================================================================
            // 2. THÉP ĐÁY CHIẾU NGHỈ ĐẦU TRÊN (BottomMainEndLanding) — Cắt chéo qua cổ thang
            // =========================================================================
            if (g.EndLandingLengthMm > 150.0 && g.EndVerticalStepMm <= 80.0)
            {
                double zLandingBotBar = (g.EndTopZMm - g.EndLandingThicknessMm) + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                double uLandingOuter = L + g.EndLandingLengthMm - opt.CoverSideMm;
                double uLandingKink = L;
                double uBackIntoFlight = Math.Max(0.0, L - lNeoMain * cosA);
                double zBackIntoFlight = zStartTopFlight + (uBackIntoFlight / Math.Max(1.0, L)) * (zEndTopFlight - zStartTopFlight);

                double endHookUp = Math.Max(70.0, g.EndLandingThicknessMm - 2 * opt.CoverBottomMm);
                var endLandingPts2D = new List<(double u, double z)>
                {
                    (uLandingOuter, zLandingBotBar + endHookUp),
                    (uLandingOuter, zLandingBotBar)
                };

                if (Math.Abs(zBackIntoFlight - zLandingBotBar) > 15.0)
                    endLandingPts2D.Add((uLandingKink, zLandingBotBar));

                endLandingPts2D.Add((uBackIntoFlight, zBackIntoFlight));
                endLandingPts2D = ClampIfNeeded(endLandingPts2D, concreteLoops, minUAllowed, uLandingOuter + 10.0, minZAllowed, maxZAllowed);

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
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
            else if (g.EndVerticalStepMm > 80.0)
            {
                // Cổ giật cấp đứng chữ Z (chiếu nghỉ chẻ quạt): thêm thép chữ U/Z ôm cổ đứng
                double uStem = Math.Max(50.0, L - opt.CoverSideMm);
                double zStemBot = zEndBotBar;
                double zStemTop = g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm;
                double uStemIn = Math.Max(0.0, L - lNeoTop * cosA);
                double zStemIn = zStartTopFlight + (uStemIn / Math.Max(1.0, L)) * (zEndTopFlight - zStartTopFlight);

                var stemPts = new List<(double u, double z)>
                {
                    (uStemIn, zStemIn),
                    (uStem, zStemTop),
                    (uStem, zStemBot),
                    (uStem + Math.Min(endEmbedLimit, 350.0), zStemBot)
                };

                plan.Groups.Add(new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.SteppedStemVerticalU,
                    Description = $"Thép cổ giật cấp chữ Z vế {g.FlightIndex}",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, stemPts)
                });
            }

            // =========================================================================
            // 3. THÉP LỚP TRÊN (Thép mũ gối L/4 hoặc Lưới 2 lớp suốt vế)
            // =========================================================================
            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                double uTopStart = -Math.Min(startEmbedLimit, lNeoTop);
                double uTopEnd = L + Math.Min(endEmbedLimit, lNeoTop);
                double zStartTopClamp = Math.Min(zStartTopFlight, g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm);
                double zEndTopClamp = Math.Min(zEndTopFlight, g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm);

                var fullTopPts2D = new List<(double u, double z)>
                {
                    (uTopStart, zStartTopClamp),
                    (0.0, zStartTopFlight),
                    (L, zEndTopFlight),
                    (uTopEnd, zEndTopClamp)
                };
                fullTopPts2D = ClampIfNeeded(fullTopPts2D, concreteLoops, minUAllowed, maxUAllowed, minZAllowed, maxZAllowed);

                var fullTopGroup = new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.TopFullFlight,
                    Description = $"Thép dọc lớp trên suốt vế {g.FlightIndex}",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, fullTopPts2D)
                };
                if (g.IsVaryingWidthOrSkewed)
                    PopulateVaryingLongitudinalLoops(g, opt.TopHatSpacingMm, opt.CoverSideMm, fullTopPts2D, fullTopGroup);

                plan.Groups.Add(fullTopGroup);
            }
            else
            {
                double hatHorizLen = Math.Max(opt.MinTopHatLengthMm, L * opt.TopHatLengthRatio);
                hatHorizLen = Math.Min(hatHorizLen, L * 0.45);
                double ratio = hatHorizLen / Math.Max(1.0, L);

                // Mũ gối đầu dưới: nếu có chiếu tới phẳng thì mặt trên là GÓC LÕM -> neo xuống dầm/đáy chiếu tới!
                double zHatStartEnd = zStartTopFlight + ratio * (zEndTopFlight - zStartTopFlight);
                double zStartHatAnchor = Math.Min(zStartTopFlight, g.StartTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm);
                double uStartHatOuter = -Math.Min(startEmbedLimit, lNeoTop);
                double hookDownStart = g.HasStartBeam
                    ? Math.Max(120.0, Math.Min(g.StartBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                    : Math.Max(70.0, g.StartLandingThicknessMm - 2 * opt.CoverBottomMm);

                var topHatStartPts = new List<(double u, double z)>();
                if (uStartHatOuter < -30.0)
                {
                    topHatStartPts.Add((uStartHatOuter, zStartHatAnchor - hookDownStart));
                    topHatStartPts.Add((uStartHatOuter, zStartHatAnchor));
                    if (zStartTopFlight - zStartHatAnchor > 60.0)
                        topHatStartPts.Add((0.0, zStartHatAnchor));
                }
                else
                {
                    topHatStartPts.Add((0.0, zStartTopFlight - Math.Min(80.0, g.WaistThicknessMm * 0.6)));
                }
                topHatStartPts.Add((0.0, zStartTopFlight));
                topHatStartPts.Add((hatHorizLen, zHatStartEnd));
                topHatStartPts = ClampIfNeeded(topHatStartPts, concreteLoops, minUAllowed, maxUAllowed, minZAllowed, maxZAllowed);

                var hatStartGroup = new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.TopHatStart,
                    Description = $"Thép mũ gối chân vế {g.FlightIndex} (L/4)",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    HasScissorCrossAnchorage = g.StartLandingLengthMm > 150.0,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, topHatStartPts)
                };
                if (g.IsVaryingWidthOrSkewed)
                    PopulateVaryingLongitudinalLoops(g, opt.TopHatSpacingMm, opt.CoverSideMm, topHatStartPts, hatStartGroup);

                plan.Groups.Add(hatStartGroup);

                // Mũ gối đầu trên
                double uEndHatStart = L - hatHorizLen;
                double zHatEndStart = zEndTopFlight - ratio * (zEndTopFlight - zStartTopFlight);
                double zEndHatAnchor = Math.Min(zEndTopFlight, g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm);
                double uEndHatOuter = L + Math.Min(endEmbedLimit, lNeoTop);
                double hookDownEnd = g.HasEndBeam
                    ? Math.Max(120.0, Math.Min(g.EndBeamDepthMm - 2 * opt.CoverBottomMm, 12 * opt.TopHatDiameterMm))
                    : Math.Max(70.0, g.EndLandingThicknessMm - 2 * opt.CoverBottomMm);

                var topHatEndPts = new List<(double u, double z)>
                {
                    (uEndHatStart, zHatEndStart),
                    (L, zEndTopFlight)
                };
                if (uEndHatOuter - L > 25.0)
                    topHatEndPts.Add((uEndHatOuter, zEndHatAnchor));
                topHatEndPts.Add((uEndHatOuter, zEndHatAnchor - hookDownEnd));
                topHatEndPts = ClampIfNeeded(topHatEndPts, concreteLoops, minUAllowed, maxUAllowed, minZAllowed, maxZAllowed);

                var hatEndGroup = new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.TopHatEnd,
                    Description = $"Thép mũ gối đỉnh vế {g.FlightIndex} (L/4)",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = distWidth,
                    IsRebarSet = true,
                    DistributionNormal = g.WidthDir,
                    PointsMm = Convert2DListTo3D(g, startVOffset, topHatEndPts)
                };
                if (g.IsVaryingWidthOrSkewed)
                    PopulateVaryingLongitudinalLoops(g, opt.TopHatSpacingMm, opt.CoverSideMm, topHatEndPts, hatEndGroup);

                plan.Groups.Add(hatEndGroup);
            }

            // =========================================================================
            // 4. THÉP PHÂN BỐ NGANG BẢN THANG (Rebar Set hoặc Varying cho vế xéo)
            // =========================================================================
            double inclinedLength = Math.Sqrt(L * L + g.RiseHeightMm * g.RiseHeightMm);
            var flightSlopeDir = (g.SoffitEndCenterMm - g.SoffitStartCenterMm).Normalize();

            double distBotOffsetVert = (opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm) / cosA;
            var distBotP1 = g.SoffitStartCenterMm + g.WidthDir * (-0.5 * distWidth) + new Vector3Mm(0, 0, distBotOffsetVert);
            var distBotP2 = g.SoffitStartCenterMm + g.WidthDir * (0.5 * distWidth) + new Vector3Mm(0, 0, distBotOffsetVert);

            var distBotGroup = new StairRebarGroupSpec
            {
                HostElementIdValue = g.HostElementIdValue,
                Role = StairBarRole.DistBottomFlight,
                Description = $"Thép phân bố ngang lớp dưới vế {g.FlightIndex}",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                DistributionLengthMm = Math.Max(200.0, inclinedLength - 2.0 * opt.CoverSideMm),
                IsRebarSet = true,
                DistributionNormal = flightSlopeDir,
                PointsMm = new List<Point3Mm> { distBotP1, distBotP2 }
            };
            if (g.IsVaryingWidthOrSkewed)
                PopulateVaryingTransverseLoops(g, opt.DistSpacingMm, opt.CoverSideMm, distBotOffsetVert, distBotGroup);

            plan.Groups.Add(distBotGroup);

            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                double distTopOffsetVert = (g.WaistThicknessMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm) / cosA;
                var distTopP1 = g.SoffitStartCenterMm + g.WidthDir * (-0.5 * distWidth) + new Vector3Mm(0, 0, distTopOffsetVert);
                var distTopP2 = g.SoffitStartCenterMm + g.WidthDir * (0.5 * distWidth) + new Vector3Mm(0, 0, distTopOffsetVert);

                var distTopGroup = new StairRebarGroupSpec
                {
                    HostElementIdValue = g.HostElementIdValue,
                    Role = StairBarRole.DistTopFlight,
                    Description = $"Thép phân bố ngang lớp trên vế {g.FlightIndex}",
                    BarDiameterMm = opt.DistBarDiameterMm,
                    SpacingMm = opt.DistSpacingMm,
                    DistributionLengthMm = Math.Max(200.0, inclinedLength - 2.0 * opt.CoverSideMm),
                    IsRebarSet = true,
                    DistributionNormal = flightSlopeDir,
                    PointsMm = new List<Point3Mm> { distTopP1, distTopP2 }
                };
                if (g.IsVaryingWidthOrSkewed)
                    PopulateVaryingTransverseLoops(g, opt.DistSpacingMm, opt.CoverSideMm, distTopOffsetVert, distTopGroup);

                plan.Groups.Add(distTopGroup);
            }

            // =========================================================================
            // 5. THÉP CẤU TẠO MŨI BẬC (Tùy chọn khi đổ bậc BTCT toàn khối)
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
                    HostElementIdValue = g.HostElementIdValue,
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

        private static double ComputeEndEmbedLimit(
            bool isEnd,
            double landingLen,
            bool hasSupport,
            double supportWidth,
            double coverSide)
        {
            if (landingLen > 150.0)
                return Math.Max(80.0, landingLen - coverSide);

            if (hasSupport && supportWidth > 60.0)
                return Math.Max(80.0, supportWidth - coverSide);

            if (hasSupport)
                return Math.Max(120.0, 200.0 - coverSide);

            return isEnd ? 120.0 : 80.0;
        }

        private static List<(double u, double z)> ClampIfNeeded(
            List<(double u, double z)> pts,
            IReadOnlyList<IReadOnlyList<Point2Mm>> concreteLoops,
            double minU,
            double maxU,
            double minZ,
            double maxZ)
        {
            return ConcreteSectionSlicer.ClampAndCleanPolyline2D(pts, concreteLoops, minU, maxU, minZ, maxZ);
        }

        private static void PopulateVaryingLongitudinalLoops(
            StairFlightGeometry g,
            double spacingMm,
            double coverSideMm,
            List<(double u, double z)> template2D,
            StairRebarGroupSpec spec)
        {
            if (g.PlanBoundaryPolygon2D == null || g.PlanBoundaryPolygon2D.Count < 3 || template2D.Count < 2)
                return;

            double halfW = 0.5 * g.WidthMm - coverSideMm;
            int nBars = Math.Max(2, (int)Math.Floor((2.0 * halfW) / Math.Max(50.0, spacingMm)) + 1);
            double uMinTpl = template2D.Min(p => p.u);
            double uMaxTpl = template2D.Max(p => p.u);

            for (int i = 0; i < nBars; i++)
            {
                double v = -halfW + (2.0 * halfW) * i / Math.Max(1, nBars - 1);
                if (!ConcreteSectionSlicer.TryGetIntervalAtY(g.PlanBoundaryPolygon2D, v, out double uPolyMin, out double uPolyMax))
                    continue;

                double uLow = Math.Max(uMinTpl, uPolyMin - 50.0);
                double uHigh = Math.Min(uMaxTpl, uPolyMax + 50.0);
                if (uHigh - uLow < 100.0) continue;

                var clipped = new List<(double u, double z)>();
                foreach (var p in template2D)
                {
                    double uClamped = Math.Max(uLow, Math.Min(uHigh, p.u));
                    clipped.Add((uClamped, p.z));
                }
                clipped = ConcreteSectionSlicer.ClampAndCleanPolyline2D(clipped, null, uLow, uHigh, -1e6, 1e6);
                if (clipped.Count >= 2)
                    spec.VaryingCurveLoopsMm.Add(Convert2DListTo3D(g, v, clipped));
            }
        }

        private static void PopulateVaryingTransverseLoops(
            StairFlightGeometry g,
            double spacingMm,
            double coverSideMm,
            double zOffsetVert,
            StairRebarGroupSpec spec)
        {
            if (g.PlanBoundaryPolygon2D == null || g.PlanBoundaryPolygon2D.Count < 3)
                return;

            double L = g.HorizontalRunLengthMm;
            double inclinedLen = Math.Sqrt(L * L + g.RiseHeightMm * g.RiseHeightMm);
            int nBars = Math.Max(2, (int)Math.Floor(inclinedLen / Math.Max(50.0, spacingMm)) + 1);

            for (int i = 0; i < nBars; i++)
            {
                double t = (double)i / Math.Max(1, nBars - 1);
                double u = coverSideMm + t * Math.Max(50.0, L - 2.0 * coverSideMm);
                if (!ConcreteSectionSlicer.TryGetIntervalAtX(g.PlanBoundaryPolygon2D, u, out double vMin, out double vMax))
                    continue;

                double v1 = vMin + coverSideMm;
                double v2 = vMax - coverSideMm;
                if (v2 - v1 < 80.0) continue;

                double z = g.SoffitStartCenterMm.Z + (u / Math.Max(1.0, L)) * g.RiseHeightMm + zOffsetVert;
                double baseU = g.RunDir.Dot(g.SoffitStartCenterMm) + u;
                double baseV = g.WidthDir.Dot(g.SoffitStartCenterMm);

                var p1 = new Point3Mm(g.RunDir.X * baseU + g.WidthDir.X * (baseV + v1), g.RunDir.Y * baseU + g.WidthDir.Y * (baseV + v1), z);
                var p2 = new Point3Mm(g.RunDir.X * baseU + g.WidthDir.X * (baseV + v2), g.RunDir.Y * baseU + g.WidthDir.Y * (baseV + v2), z);
                spec.VaryingCurveLoopsMm.Add(new List<Point3Mm> { p1, p2 });
            }
        }

        private static void AddLandingGroups(
            StairLandingGeometry landing,
            StairRebarOptions opt,
            List<StairRebarGroupSpec> output)
        {
            double zBot = landing.BottomZMm + opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm;
            double zTop = landing.TopZMm - opt.CoverTopMm - opt.TopHatDiameterMm - 0.5 * opt.DistBarDiameterMm;
            double halfU = Math.Max(100.0, 0.5 * landing.LengthUMm - opt.CoverSideMm);
            double halfV = Math.Max(100.0, 0.5 * landing.LengthVMm - opt.CoverSideMm);
            double maxHook = Math.Max(20.0, landing.TopZMm - opt.CoverTopMm - zBot);
            double hook = Math.Min(maxHook, Math.Max(50.0, landing.ThicknessMm - 2.0 * opt.CoverBottomMm));

            // Thép phương ngang chiếu nghỉ (dọc theo DirV, rải theo DirU)
            var p1 = landing.CenterMm - landing.DirU * halfU - landing.DirV * halfV;
            var p2 = landing.CenterMm - landing.DirU * halfU + landing.DirV * halfV;
            var botTransPts = new List<Point3Mm>
            {
                new Point3Mm(p1.X, p1.Y, zBot + hook),
                new Point3Mm(p1.X, p1.Y, zBot),
                new Point3Mm(p2.X, p2.Y, zBot),
                new Point3Mm(p2.X, p2.Y, zBot + hook)
            };

            output.Add(new StairRebarGroupSpec
            {
                HostElementIdValue = landing.HostElementIdValue,
                Role = StairBarRole.LandingBottomTransverse,
                Description = $"Thép lớp dưới phương ngang chiếu nghỉ {landing.LandingIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = 2.0 * halfU,
                IsRebarSet = true,
                DistributionNormal = landing.DirU,
                PointsMm = botTransPts
            });

            if (opt.TopBarMode == StairTopBarMode.FullTopMesh)
            {
                var topTransPts = new List<Point3Mm>
                {
                    new Point3Mm(p1.X, p1.Y, zTop - hook),
                    new Point3Mm(p1.X, p1.Y, zTop),
                    new Point3Mm(p2.X, p2.Y, zTop),
                    new Point3Mm(p2.X, p2.Y, zTop - hook)
                };
                output.Add(new StairRebarGroupSpec
                {
                    HostElementIdValue = landing.HostElementIdValue,
                    Role = StairBarRole.LandingTopTransverse,
                    Description = $"Thép lớp trên phương ngang chiếu nghỉ {landing.LandingIndex}",
                    BarDiameterMm = opt.TopHatDiameterMm,
                    SpacingMm = opt.TopHatSpacingMm,
                    DistributionLengthMm = 2.0 * halfU,
                    IsRebarSet = true,
                    DistributionNormal = landing.DirU,
                    PointsMm = topTransPts
                });
            }
        }

        private static void AddStringerBeamGroups(
            StairStringerBeamGeometry beam,
            StairRebarOptions opt,
            List<StairRebarGroupSpec> output)
        {
            if (beam.BottomSpinePointsMm.Count < 2 || beam.TopSpinePointsMm.Count < 2) return;

            double sideCover = opt.CoverSideMm + opt.StringerStirrupDiameterMm + 0.5 * opt.StringerMainDiameterMm;
            double distWidth = Math.Max(40.0, beam.WidthMm - 2.0 * sideCover);
            double vStart = -0.5 * distWidth;

            var botPts = beam.BottomSpinePointsMm
                .Select(p => p + beam.WidthDir * vStart + new Vector3Mm(0, 0, opt.CoverBottomMm + opt.StringerStirrupDiameterMm + 0.5 * opt.StringerMainDiameterMm))
                .ToList();
            var topPts = beam.TopSpinePointsMm
                .Select(p => p + beam.WidthDir * vStart - new Vector3Mm(0, 0, opt.CoverTopMm + opt.StringerStirrupDiameterMm + 0.5 * opt.StringerMainDiameterMm))
                .ToList();

            output.Add(new StairRebarGroupSpec
            {
                HostElementIdValue = beam.HostElementIdValue,
                Role = StairBarRole.StringerBottomLongitudinal,
                Description = $"Thép dọc đáy dầm limon {beam.BeamIndex}",
                BarDiameterMm = opt.StringerMainDiameterMm,
                SpacingMm = Math.Max(40.0, distWidth),
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = beam.WidthDir,
                PointsMm = botPts
            });

            output.Add(new StairRebarGroupSpec
            {
                HostElementIdValue = beam.HostElementIdValue,
                Role = StairBarRole.StringerTopLongitudinal,
                Description = $"Thép dọc đỉnh dầm limon {beam.BeamIndex}",
                BarDiameterMm = opt.StringerMainDiameterMm,
                SpacingMm = Math.Max(40.0, distWidth),
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = beam.WidthDir,
                PointsMm = topPts
            });

            // Cốt đai kín dầm limon rải theo trục dầm
            var stirrupSpec = new StairRebarGroupSpec
            {
                HostElementIdValue = beam.HostElementIdValue,
                Role = StairBarRole.StringerStirrup,
                Description = $"Cốt đai kín dầm limon {beam.BeamIndex}",
                BarDiameterMm = opt.StringerStirrupDiameterMm,
                SpacingMm = opt.StringerStirrupSpacingMm,
                IsRebarSet = true,
                IsStirrup = true
            };

            double halfW = Math.Max(30.0, 0.5 * beam.WidthMm - opt.CoverSideMm);
            for (int i = 0; i < beam.BottomSpinePointsMm.Count - 1; i++)
            {
                var b0 = beam.BottomSpinePointsMm[i];
                var b1 = beam.BottomSpinePointsMm[i + 1];
                var t0 = beam.TopSpinePointsMm[i];
                var t1 = beam.TopSpinePointsMm[i + 1];
                double segLen = b0.DistanceTo(b1);
                int nSt = Math.Max(2, (int)Math.Floor(segLen / Math.Max(50.0, opt.StringerStirrupSpacingMm)));

                for (int k = 0; k < nSt; k++)
                {
                    double frac = (double)k / nSt;
                    var bc = new Point3Mm(b0.X + frac * (b1.X - b0.X), b0.Y + frac * (b1.Y - b0.Y), b0.Z + frac * (b1.Z - b0.Z) + opt.CoverBottomMm);
                    var tc = new Point3Mm(t0.X + frac * (t1.X - t0.X), t0.Y + frac * (t1.Y - t0.Y), t0.Z + frac * (t1.Z - t0.Z) - opt.CoverTopMm);
                    if (tc.Z - bc.Z < 80.0) continue;

                    var loop = new List<Point3Mm>
                    {
                        bc - beam.WidthDir * halfW,
                        bc + beam.WidthDir * halfW,
                        tc + beam.WidthDir * halfW,
                        tc - beam.WidthDir * halfW,
                        bc - beam.WidthDir * halfW
                    };
                    stirrupSpec.VaryingCurveLoopsMm.Add(loop);
                }
            }

            if (stirrupSpec.VaryingCurveLoopsMm.Count > 0)
            {
                stirrupSpec.PointsMm = stirrupSpec.VaryingCurveLoopsMm[0];
                stirrupSpec.DistributionNormal = beam.RunDir;
                output.Add(stirrupSpec);
            }
        }

        private static void AddZigZagGroups(
            StairZigZagFlightGeometry zz,
            StairRebarOptions opt,
            List<StairRebarGroupSpec> output)
        {
            if (zz.Steps.Count < 2) return;

            double distWidth = Math.Max(100.0, zz.WidthMm - 2.0 * opt.CoverSideMm);
            double startV = -0.5 * distWidth;
            double baseU = zz.RunDir.Dot(zz.OriginMm);
            double baseV = zz.WidthDir.Dot(zz.OriginMm) + startV;

            // Khung thép uốn lồng theo mặt ngoài & mặt trong bản gấp khúc Zig-Zag
            var outerPts = new List<Point3Mm>();
            var innerPts = new List<Point3Mm>();

            foreach (var st in zz.Steps)
            {
                double uIn = baseU + st.UStartMm + opt.CoverSideMm;
                double uOut = baseU + st.UEndMm - opt.CoverSideMm;
                double zBot = st.ZBottomMm + opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm;
                double zTop = st.ZTopMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm;

                outerPts.Add(new Point3Mm(zz.RunDir.X * uIn + zz.WidthDir.X * baseV, zz.RunDir.Y * uIn + zz.WidthDir.Y * baseV, zBot));
                outerPts.Add(new Point3Mm(zz.RunDir.X * uOut + zz.WidthDir.X * baseV, zz.RunDir.Y * uOut + zz.WidthDir.Y * baseV, zBot));

                innerPts.Add(new Point3Mm(zz.RunDir.X * uIn + zz.WidthDir.X * baseV, zz.RunDir.Y * uIn + zz.WidthDir.Y * baseV, zTop));
                innerPts.Add(new Point3Mm(zz.RunDir.X * uOut + zz.WidthDir.X * baseV, zz.RunDir.Y * uOut + zz.WidthDir.Y * baseV, zTop));
            }

            output.Add(new StairRebarGroupSpec
            {
                HostElementIdValue = zz.HostElementIdValue,
                Role = StairBarRole.ZigZagStepLoopBar,
                Description = $"Thép dọc mặt ngoài bản thang Zig-Zag {zz.FlightIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = zz.WidthDir,
                PointsMm = outerPts
            });

            output.Add(new StairRebarGroupSpec
            {
                HostElementIdValue = zz.HostElementIdValue,
                Role = StairBarRole.ZigZagStepLoopBar,
                Description = $"Thép dọc mặt trong bản thang Zig-Zag {zz.FlightIndex}",
                BarDiameterMm = opt.TopHatDiameterMm,
                SpacingMm = opt.TopHatSpacingMm,
                DistributionLengthMm = distWidth,
                IsRebarSet = true,
                DistributionNormal = zz.WidthDir,
                PointsMm = innerPts
            });

            // Thép ngang phân bố tại mỗi góc gãy bậc Zig-Zag
            var distSpec = new StairRebarGroupSpec
            {
                HostElementIdValue = zz.HostElementIdValue,
                Role = StairBarRole.ZigZagCornerDistBar,
                Description = $"Thép ngang tại góc gãy thang Zig-Zag {zz.FlightIndex}",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                IsRebarSet = true
            };

            double vMin = zz.WidthDir.Dot(zz.OriginMm) - 0.5 * distWidth;
            double vMax = zz.WidthDir.Dot(zz.OriginMm) + 0.5 * distWidth;
            foreach (var st in zz.Steps)
            {
                double uMid = baseU + 0.5 * (st.UStartMm + st.UEndMm);
                double zMidBot = st.ZBottomMm + opt.CoverBottomMm + opt.MainBarDiameterMm + 0.5 * opt.DistBarDiameterMm;
                distSpec.VaryingCurveLoopsMm.Add(new List<Point3Mm>
                {
                    new Point3Mm(zz.RunDir.X * uMid + zz.WidthDir.X * vMin, zz.RunDir.Y * uMid + zz.WidthDir.Y * vMin, zMidBot),
                    new Point3Mm(zz.RunDir.X * uMid + zz.WidthDir.X * vMax, zz.RunDir.Y * uMid + zz.WidthDir.Y * vMax, zMidBot)
                });
            }
            if (distSpec.VaryingCurveLoopsMm.Count > 0)
            {
                distSpec.PointsMm = distSpec.VaryingCurveLoopsMm[0];
                distSpec.DistributionNormal = zz.RunDir;
                output.Add(distSpec);
            }
        }

        private static void AddCurvedGroups(
            StairCurvedFlightGeometry curved,
            StairRebarOptions opt,
            List<StairRebarGroupSpec> output)
        {
            if (curved.Stations.Count < 3) return;

            double halfW = Math.Max(100.0, 0.5 * curved.AverageWidthMm - opt.CoverSideMm);
            int nBars = Math.Max(3, (int)Math.Floor((2.0 * halfW) / Math.Max(50.0, opt.MainSpacingMm)) + 1);

            var botSpec = new StairRebarGroupSpec
            {
                HostElementIdValue = curved.HostElementIdValue,
                Role = StairBarRole.HelicalLongitudinalBottom,
                Description = $"Thép dọc lớp dưới thang cong/xoắn {curved.FlightIndex}",
                BarDiameterMm = opt.MainBarDiameterMm,
                SpacingMm = opt.MainSpacingMm,
                IsRebarSet = true
            };

            var topSpec = new StairRebarGroupSpec
            {
                HostElementIdValue = curved.HostElementIdValue,
                Role = StairBarRole.HelicalLongitudinalTop,
                Description = $"Thép dọc lớp trên thang cong/xoắn {curved.FlightIndex}",
                BarDiameterMm = opt.TopHatDiameterMm,
                SpacingMm = opt.TopHatSpacingMm,
                IsRebarSet = true
            };

            for (int b = 0; b < nBars; b++)
            {
                double v = -halfW + (2.0 * halfW) * b / Math.Max(1, nBars - 1);
                var botPts = new List<Point3Mm>();
                var topPts = new List<Point3Mm>();

                foreach (var st in curved.Stations)
                {
                    var pBot = st.CenterMm + st.RadialDir * v + new Vector3Mm(0, 0, opt.CoverBottomMm + 0.5 * opt.MainBarDiameterMm);
                    var pTop = st.CenterMm + st.RadialDir * v + new Vector3Mm(0, 0, st.ThicknessMm - opt.CoverTopMm - 0.5 * opt.TopHatDiameterMm);
                    botPts.Add(pBot);
                    topPts.Add(pTop);
                }

                botSpec.VaryingCurveLoopsMm.Add(botPts);
                topSpec.VaryingCurveLoopsMm.Add(topPts);
            }

            if (botSpec.VaryingCurveLoopsMm.Count > 0)
            {
                botSpec.PointsMm = botSpec.VaryingCurveLoopsMm[0];
                output.Add(botSpec);
            }
            if (topSpec.VaryingCurveLoopsMm.Count > 0)
            {
                topSpec.PointsMm = topSpec.VaryingCurveLoopsMm[0];
                output.Add(topSpec);
            }

            // Đai kín chống xoắn dọc trục cong
            var stirrupSpec = new StairRebarGroupSpec
            {
                HostElementIdValue = curved.HostElementIdValue,
                Role = StairBarRole.HelicalTorsionStirrup,
                Description = $"Đai kín chống xoắn thang cong/xoắn {curved.FlightIndex}",
                BarDiameterMm = opt.DistBarDiameterMm,
                SpacingMm = opt.DistSpacingMm,
                IsRebarSet = true,
                IsStirrup = true
            };

            foreach (var st in curved.Stations)
            {
                double hw = Math.Max(80.0, 0.5 * st.WidthMm - opt.CoverSideMm);
                double zB = st.CenterMm.Z + opt.CoverBottomMm;
                double zT = st.CenterMm.Z + st.ThicknessMm - opt.CoverTopMm;
                var p1 = new Point3Mm(st.CenterMm.X - st.RadialDir.X * hw, st.CenterMm.Y - st.RadialDir.Y * hw, zB);
                var p2 = new Point3Mm(st.CenterMm.X + st.RadialDir.X * hw, st.CenterMm.Y + st.RadialDir.Y * hw, zB);
                var p3 = new Point3Mm(p2.X, p2.Y, zT);
                var p4 = new Point3Mm(p1.X, p1.Y, zT);
                stirrupSpec.VaryingCurveLoopsMm.Add(new List<Point3Mm> { p1, p2, p3, p4, p1 });
            }

            if (stirrupSpec.VaryingCurveLoopsMm.Count > 0)
            {
                stirrupSpec.PointsMm = stirrupSpec.VaryingCurveLoopsMm[0];
                output.Add(stirrupSpec);
            }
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

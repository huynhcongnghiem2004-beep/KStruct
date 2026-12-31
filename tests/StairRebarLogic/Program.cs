using System;
using System.Collections.Generic;
using System.Linq;
using SDK_HD.KStruct.NativeRebar.StairRebar;

namespace StairRebarLogicTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static void Main()
        {
            TestSingleStraightFlightLikeFloors5();
            TestThreeFlightUStairLikeFloors2();
            TestTcvnScissorCrossAnchorageAtReEntrantCorner();
            TestTopHatLOver4AndFullTopMeshModes();
            TestDistributionBarsAreRebarSets();
            TestFiveVietnameseStairTypesAndBounds();

            Console.WriteLine($"StairRebarLogic tests: {_passed} passed, {_failed} failed.");
            if (_failed > 0)
                Environment.Exit(1);
        }

        private static void Assert(bool condition, string message)
        {
            if (condition)
            {
                _passed++;
            }
            else
            {
                _failed++;
                Console.Error.WriteLine("FAIL: " + message);
            }
        }

        private static void AssertClose(double actual, double expected, double tol, string message)
        {
            Assert(Math.Abs(actual - expected) <= tol, $"{message} (expected {expected:F2} ± {tol:F2}, actual {actual:F2})");
        }

        private static PlanarFaceSample MakeRectFace(Point3Mm p0, Point3Mm p1, Point3Mm p2, Point3Mm p3, Vector3Mm normal)
        {
            double lenA = p0.DistanceTo(p1);
            double lenB = p1.DistanceTo(p2);
            return new PlanarFaceSample
            {
                OriginMm = p0,
                Normal = normal.Normalize(),
                AreaMm2 = lenA * lenB,
                BoundaryPointsMm = new List<Point3Mm> { p0, p1, p2, p3 }
            };
        }

        private static void TestSingleStraightFlightLikeFloors5()
        {
            // Vế thẳng đi lên theo +X: từ (0, 0, 2962) đến (1440, 0, 3800), bề rộng Y=[0..950], dày 120mm
            var nBot = new Vector3Mm(0.53, 0, -0.85).Normalize();
            var nTop = -nBot;
            double dzVert = 120.0 / Math.Abs(nBot.Z);

            var faces = new List<PlanarFaceSample>
            {
                MakeRectFace(
                    new Point3Mm(0, 0, 2962),
                    new Point3Mm(1440, 0, 3860),
                    new Point3Mm(1440, 950, 3860),
                    new Point3Mm(0, 950, 2962),
                    nBot),
                MakeRectFace(
                    new Point3Mm(0, 0, 2962 + dzVert),
                    new Point3Mm(1440, 0, 3860 + dzVert),
                    new Point3Mm(1440, 950, 3860 + dzVert),
                    new Point3Mm(0, 950, 2962 + dzVert),
                    nTop)
            };

            var analyzer = new StairSolidAnalyzer();
            var flights = analyzer.Analyze(faces);

            Assert(flights.Count == 1, "Single straight flight should detect 1 flight");
            var f = flights[0];
            Assert(f.FlightIndex == 1, "FlightIndex should be 1");
            AssertClose(f.RunDir.X, 1.0, 0.01, "RunDir.X should point +X");
            AssertClose(f.WidthMm, 950.0, 1.0, "WidthMm");
            AssertClose(f.HorizontalRunLengthMm, 1440.0, 1.0, "HorizontalRunLengthMm");
            AssertClose(f.WaistThicknessMm, 120.0, 2.0, "WaistThicknessMm");
        }

        private static void TestThreeFlightUStairLikeFloors2()
        {
            // Thang chữ U 3 vế:
            // Vế 1: đi theo +Y (norm = (0, 0.59, -0.81)), Z=0..900, Y=0..1200, X=[0..900]
            // Chiếu nghỉ 1: Z_top=1040, Z_bot=900, Y=1200..2100, X=[0..2000]
            // Vế 2: đi theo -X (norm = (-0.59, 0, -0.81)), Z=900..1950, X=900..-900, Y=[1200..2100]
            // Vế 3: đi theo -Y (norm = (0, -0.59, -0.81)), Z=1950..2950
            var faces = new List<PlanarFaceSample>
            {
                MakeRectFace(
                    new Point3Mm(0, 0, 0), new Point3Mm(0, 1200, 874),
                    new Point3Mm(900, 1200, 874), new Point3Mm(900, 0, 0),
                    new Vector3Mm(0, 0.59, -0.81)),
                MakeRectFace(
                    new Point3Mm(0, 1200, 1020), new Point3Mm(2000, 1200, 1020),
                    new Point3Mm(2000, 2100, 1020), new Point3Mm(0, 2100, 1020),
                    new Vector3Mm(0, 0, 1)),
                MakeRectFace(
                    new Point3Mm(0, 1200, 900), new Point3Mm(2000, 1200, 900),
                    new Point3Mm(2000, 2100, 900), new Point3Mm(0, 2100, 900),
                    new Vector3Mm(0, 0, -1)),
                MakeRectFace(
                    new Point3Mm(900, 1200, 900), new Point3Mm(-900, 1200, 2211),
                    new Point3Mm(-900, 2100, 2211), new Point3Mm(900, 2100, 900),
                    new Vector3Mm(-0.59, 0, -0.81)),
                MakeRectFace(
                    new Point3Mm(0, 1200, 2211), new Point3Mm(0, 0, 3085),
                    new Point3Mm(900, 0, 3085), new Point3Mm(900, 1200, 2211),
                    new Vector3Mm(0, -0.59, -0.81))
            };

            var beams = new List<BeamSupportBoxMm>
            {
                new BeamSupportBoxMm
                {
                    ElementIdValue = 101,
                    MinMm = new Point3Mm(-100, 1950, 720),
                    MaxMm = new Point3Mm(2100, 2150, 1020)
                }
            };

            var analyzer = new StairSolidAnalyzer();
            var flights = analyzer.Analyze(faces, beams);

            Assert(flights.Count == 3, "U-stair should detect 3 flights");
            Assert(flights[0].SoffitStartCenterMm.Z < flights[1].SoffitStartCenterMm.Z
                && flights[1].SoffitStartCenterMm.Z < flights[2].SoffitStartCenterMm.Z,
                "Flights must be sorted in ascending elevation order");
            Assert(flights[0].EndLandingLengthMm >= 800.0, "Flight 1 should detect end landing");
            Assert(flights[0].HasEndBeam, "Flight 1 should detect landing beam");
        }

        private static void TestTcvnScissorCrossAnchorageAtReEntrantCorner()
        {
            var g = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(0, 450, 0),
                SoffitEndCenterMm = new Point3Mm(2400, 450, 1600),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                SlopeAngleRad = Math.Atan2(1600, 2400),
                WidthMm = 900,
                HorizontalRunLengthMm = 2400,
                RiseHeightMm = 1600,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 1744,
                StartLandingLengthMm = 600,
                StartLandingThicknessMm = 120,
                EndLandingLengthMm = 1000,
                EndLandingThicknessMm = 120,
                HasStartBeam = true,
                StartBeamWidthMm = 200,
                StartBeamDepthMm = 300,
                HasEndBeam = true,
                EndBeamWidthMm = 200,
                EndBeamDepthMm = 300
            };

            var opt = new StairRebarOptions
            {
                MainBarDiameterMm = 12,
                MainSpacingMm = 150,
                CoverBottomMm = 20,
                CoverTopMm = 20,
                AnchorageMultiplier = 40
            };

            var planner = new StairRebarPlanner();
            var plan = planner.BuildPlan(g, opt);

            var botFlight = plan.Groups.FirstOrDefault(x => x.Role == StairBarRole.BottomMainFlight);
            var botLanding = plan.Groups.FirstOrDefault(x => x.Role == StairBarRole.BottomMainEndLanding);

            Assert(botFlight != null && botLanding != null, "Both BottomMainFlight and BottomMainEndLanding must exist");
            Assert(botFlight.HasScissorCrossAnchorage && botLanding.HasScissorCrossAnchorage,
                "Scissor cross anchorage flags must be set");

            // Thanh đáy vế phải vươn qua X=2400 lên vùng trên chiếu nghỉ (Z gần EndTopZ - 26mm)
            var lastPt = botFlight.PointsMm.Last();
            Assert(lastPt.X > 2400 + 300, $"BottomMainFlight must anchor into top of landing (X={lastPt.X:F1})");
            AssertClose(lastPt.Z, g.EndTopZMm - opt.CoverTopMm - 0.5 * opt.MainBarDiameterMm, 1.0,
                "BottomMainFlight end Z must be at top compression zone of landing");

            // Thanh đáy chiếu nghỉ phải cắt chéo ngược về bản vế (X < 2400)
            var landingLastPt = botLanding.PointsMm.Last();
            Assert(landingLastPt.X < 2400 - 200, $"BottomMainEndLanding must cross back into flight (X={landingLastPt.X:F1})");
        }

        private static void TestTopHatLOver4AndFullTopMeshModes()
        {
            var g = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(0, 450, 0),
                SoffitEndCenterMm = new Point3Mm(3200, 450, 2000),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.53, 0, 0.85),
                SlopeAngleRad = Math.Atan2(2000, 3200),
                WidthMm = 900,
                HorizontalRunLengthMm = 3200,
                RiseHeightMm = 2000,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 2140,
                EndLandingLengthMm = 1000,
                EndLandingThicknessMm = 120
            };

            var planner = new StairRebarPlanner();

            var hatPlan = planner.BuildPlan(g, new StairRebarOptions { TopBarMode = StairTopBarMode.TopHatLOver4 });
            var hatStart = hatPlan.Groups.FirstOrDefault(x => x.Role == StairBarRole.TopHatStart);
            var hatEnd = hatPlan.Groups.FirstOrDefault(x => x.Role == StairBarRole.TopHatEnd);
            Assert(hatStart != null && hatEnd != null, "TopHatLOver4 must produce TopHatStart and TopHatEnd");
            Assert(hatStart.PointsMm.Last().X >= 3200 * 0.25 - 1.0, "TopHatStart must reach at least L/4 = 800mm");
            Assert(hatEnd.PointsMm.First().X <= 3200 * 0.75 + 1.0, "TopHatEnd must reach back at least L/4 = 800mm");
            Assert(hatPlan.Groups.Count(x => x.Role == StairBarRole.DistTopFlight) == 2,
                "TopHatLOver4 must produce 2 DistTopFlight groups to tie top hats");

            var fullPlan = planner.BuildPlan(g, new StairRebarOptions { TopBarMode = StairTopBarMode.FullTopMesh });
            Assert(fullPlan.Groups.Any(x => x.Role == StairBarRole.TopFullFlight), "FullTopMesh must produce TopFullFlight");
            Assert(fullPlan.Groups.Any(x => x.Role == StairBarRole.DistTopFlight), "FullTopMesh must produce DistTopFlight");
        }

        private static void TestDistributionBarsAreRebarSets()
        {
            var g = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(0, 500, 0),
                SoffitEndCenterMm = new Point3Mm(2400, 500, 1600),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                SlopeAngleRad = Math.Atan2(1600, 2400),
                WidthMm = 1000,
                HorizontalRunLengthMm = 2400,
                RiseHeightMm = 1600,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 1744
            };

            var plan = new StairRebarPlanner().BuildPlan(g, new StairRebarOptions { DistSpacingMm = 200 });
            var dist = plan.Groups.FirstOrDefault(x => x.Role == StairBarRole.DistBottomFlight);
            Assert(dist != null, "DistBottomFlight must exist");
            Assert(dist.IsRebarSet, "DistBottomFlight must be a Rebar Set");
            AssertClose(dist.SpacingMm, 200.0, 0.1, "DistBottomFlight spacing");
            Assert(dist.DistributionLengthMm > 2500.0, "DistBottomFlight distribution length should span inclined flight");
        }

        private static void TestFiveVietnameseStairTypesAndBounds()
        {
            var analyzer = new StairSolidAnalyzer();
            var planner = new StairRebarPlanner();
            var opt = new StairRebarOptions();

            // 1. Thang 1 ve thang co chieu toi & chieu nghi + 2 dam ngoai
            var f1 = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(0, 550, 0),
                SoffitEndCenterMm = new Point3Mm(3000, 550, 2000),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                SlopeAngleRad = Math.Atan2(2000, 3000),
                WidthMm = 1100,
                HorizontalRunLengthMm = 3000,
                RiseHeightMm = 2000,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 2140,
                StartLandingLengthMm = 1000,
                StartLandingThicknessMm = 120,
                EndLandingLengthMm = 1200,
                EndLandingThicknessMm = 120,
                HasStartBeam = true,
                HasStartOuterBeam = true,
                StartBeamWidthMm = 200,
                StartBeamDepthMm = 350,
                HasEndBeam = true,
                HasEndOuterBeam = false, // Dam nam o co thang, khong o mep ngoai chieu nghi
                EndBeamWidthMm = 200,
                EndBeamDepthMm = 350
            };
            var plan1 = planner.BuildPlan(f1, opt);
            var hatEnd1 = plan1.Groups.First(x => x.Role == StairBarRole.TopHatEnd);
            // Vi khong co dam o mep ngoai chieu nghi, moc xuong khong duoc loi khoi day chieu nghi (EndTopZ - EndLandingThickness = 2020)
            double lastHatEndZ = hatEnd1.PointsMm.Last().Z;
            Assert(lastHatEndZ >= f1.EndTopZMm - f1.EndLandingThicknessMm + opt.CoverBottomMm - 1.0,
                $"TopHatEnd hook must stay inside landing slab when beam is not at outer edge (lastZ={lastHatEndZ:F1})");
            Assert(plan1.Groups.Any(x => x.Role == StairBarRole.DistLandingEnd),
                "DistLandingEnd must be generated when EndLandingLengthMm > 150");

            // 2. Kiem tra FullTopMesh khong gap chu Z khi khong co chieu nghi
            var fNoLand = new StairFlightGeometry
            {
                FlightIndex = 5,
                SoffitStartCenterMm = new Point3Mm(0, 500, 0),
                SoffitEndCenterMm = new Point3Mm(2800, 500, 1900),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.561, 0, 0.827),
                SlopeAngleRad = Math.Atan2(1900, 2800),
                WidthMm = 1000,
                HorizontalRunLengthMm = 2800,
                RiseHeightMm = 1900,
                WaistThicknessMm = 130,
                StartTopZMm = 157,
                EndTopZMm = 2057,
                HasStartBeam = true,
                StartBeamWidthMm = 200,
                StartBeamDepthMm = 350,
                HasEndBeam = true,
                EndBeamWidthMm = 200,
                EndBeamDepthMm = 400
            };
            var fullMeshPlan = planner.BuildPlan(fNoLand, new StairRebarOptions { TopBarMode = StairTopBarMode.FullTopMesh });
            var topFull = fullMeshPlan.Groups.First(x => x.Role == StairBarRole.TopFullFlight);
            Assert(topFull.PointsMm.Count == 2, "TopFullFlight without landings should be a straight 2-point inclined bar");
            Assert(topFull.PointsMm[0].X >= 20.0 && topFull.PointsMm[1].X <= 2800.0 - 20.0,
                "TopFullFlight without landings must stay within flight span");

            // 3. Kiem tra DistBottomFlight lui vao CoverSideMm doc theo ban nghieng
            var distBot = fullMeshPlan.Groups.First(x => x.Role == StairBarRole.DistBottomFlight);
            Assert(distBot.PointsMm[0].X > 15.0, $"DistBottomFlight start must be inset by CoverSideMm (X={distBot.PointsMm[0].X:F1})");

            // 4. Kiem tra ban dung chuyen tiep (nhu Thang chu U 3 ve)
            var prev = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(1425, 0, 0),
                SoffitEndCenterMm = new Point3Mm(1425, 1800, 1200),
                RunDir = new Vector3Mm(0, 1, 0),
                WidthDir = new Vector3Mm(-1, 0, 0),
                SlopeAngleRad = Math.Atan2(1200, 1800),
                WidthMm = 950,
                HorizontalRunLengthMm = 1800,
                RiseHeightMm = 1200,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 1340,
                EndLandingLengthMm = 1100,
                EndLandingThicknessMm = 120
            };
            var next = new StairFlightGeometry
            {
                FlightIndex = 2,
                SoffitStartCenterMm = new Point3Mm(120, 2425, 1490),
                SoffitEndCenterMm = new Point3Mm(2180, 2425, 2890),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlopeAngleRad = Math.Atan2(1400, 2060),
                WidthMm = 950,
                HorizontalRunLengthMm = 2060,
                RiseHeightMm = 1400,
                WaistThicknessMm = 120,
                StartTopZMm = 1340,
                EndTopZMm = 3030,
                StartLandingLengthMm = 120,
                StartLandingThicknessMm = 120
            };
            var transPlan = planner.BuildTransitionPlan(prev, next, opt);
            Assert(transPlan != null && transPlan.Groups.Count >= 2, "Transition plan should be created when next flight starts higher than prev landing");
            var outerRiser = transPlan.Groups.First(x => x.Role == StairBarRole.VerticalRiserOuter);
            Assert(outerRiser.PointsMm.Min(p => p.X) >= 0.0,
                $"VerticalRiserOuter must stay within concrete (>= 0mm, minX={outerRiser.PointsMm.Min(p => p.X):F1})");

            // 4b. Kiem tra ban dung chuyen tiep khi chieu nghi nam phia sau chan ve sau nhung StartLandingLengthMm=0 (nhu 12955792)
            var prevHouse = new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(-4350, -5655, 4566),
                SoffitEndCenterMm = new Point3Mm(-1636, -5655, 6324),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlopeAngleRad = Math.Atan2(1758, 2714),
                WidthMm = 900,
                HorizontalRunLengthMm = 2714,
                RiseHeightMm = 1758,
                WaistThicknessMm = 100,
                StartTopZMm = 4686,
                EndTopZMm = 6410,
                EndLandingLengthMm = 846,
                EndLandingThicknessMm = 85
            };
            var nextHouse = new StairFlightGeometry
            {
                FlightIndex = 2,
                SoffitStartCenterMm = new Point3Mm(-1265, -5105, 6814),
                SoffitEndCenterMm = new Point3Mm(-1265, -4665, 7099),
                RunDir = new Vector3Mm(0, 1, 0),
                WidthDir = new Vector3Mm(-1, 0, 0),
                SlopeAngleRad = Math.Atan2(285, 440),
                WidthMm = 900,
                HorizontalRunLengthMm = 440,
                RiseHeightMm = 285,
                WaistThicknessMm = 100,
                StartTopZMm = 6933,
                EndTopZMm = 7218,
                StartLandingLengthMm = 0
            };
            var houseTrans = planner.BuildTransitionPlan(prevHouse, nextHouse, opt);
            var houseOuter = houseTrans.Groups.First(x => x.Role == StairBarRole.VerticalRiserOuter);
            Assert(houseOuter.PointsMm[0].Y < -5800.0,
                $"House transition bar must extend back into prev landing (Y={houseOuter.PointsMm[0].Y:F1})");

            // 5. Kiem tra ve 2 thang chu U: day chieu toi cao hon chan ve 20mm -> BottomMainFlight phai bam day chieu toi & keo het chieu nghi
            var uFlight2 = new StairFlightGeometry
            {
                FlightIndex = 2,
                SoffitStartCenterMm = new Point3Mm(14700, 1700, 1800),
                SoffitEndCenterMm = new Point3Mm(12000, 1700, 3600),
                RunDir = new Vector3Mm(-1, 0, 0),
                WidthDir = new Vector3Mm(0, -1, 0),
                SlabUpNormal = new Vector3Mm(0.5547, 0, 0.8320),
                SlopeAngleRad = Math.Atan2(1800, 2700),
                WidthMm = 1000,
                HorizontalRunLengthMm = 2700,
                RiseHeightMm = 1800,
                WaistThicknessMm = 120,
                StartTopZMm = 1940,
                EndTopZMm = 3740,
                StartLandingLengthMm = 1200,
                StartLandingThicknessMm = 120,
                HasStartBeam = true,
                HasStartOuterBeam = true,
                StartBeamWidthMm = 200,
                StartBeamDepthMm = 350
            };
            var uPlan2 = planner.BuildPlan(uFlight2, opt);
            var uBot2 = uPlan2.Groups.First(x => x.Role == StairBarRole.BottomMainFlight);
            Assert(uBot2.PointsMm[1].X >= 15870.0, $"U-stair flight 2 BottomMainFlight must extend to outer landing edge (X={uBot2.PointsMm[1].X:F1})");
            AssertClose(uBot2.PointsMm[1].Z, 1846.0, 2.0, "U-stair flight 2 BottomMainFlight must follow landing soffit bar level");
            Assert(uPlan2.Groups.Count(x => x.Role == StairBarRole.DistLandingStart) == 2,
                "DistLandingStart must generate both bottom and top distribution layers");

            // 6. Kiem tra ShapePreset: SingleFlightBeamSupported loai bo chieu nghi du input co chieu nghi
            var beamPresetPlan = planner.BuildPlan(uFlight2, new StairRebarOptions
            {
                ShapePreset = StairShapePreset.SingleFlightBeamSupported
            });
            Assert(!beamPresetPlan.Groups.Any(x => x.Role == StairBarRole.BottomMainEndLanding || x.Role == StairBarRole.DistLandingStart),
                "SingleFlightBeamSupported preset must omit landing bars");
            Assert(analyzer != null, "Analyzer sanity");
        }
    }
}

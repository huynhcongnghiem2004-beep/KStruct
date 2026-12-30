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
    }
}

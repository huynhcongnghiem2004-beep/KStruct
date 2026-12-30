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
            TestDirectBeamEndWithoutPhantomLandingClamped();
            TestZSteppedWinderNeckAndShortFlight();
            TestIntegralStringerBeamDetectionAndRebar();
            TestTwoWayLandingMeshAndStarterDowels();
            TestSkewedVaryingWidthFlightProducesVaryingLoops();
            TestZigZagFoldedPlateStair();
            TestCurvedHelicalStairFromCurvedFaces();

            Console.WriteLine($"StairRebarLogic tests: {_passed} passed, {_failed} failed.");
            if (_failed > 0)
                Environment.Exit(1);
        }

        private static void Assert(bool condition, string message)
        {
            if (condition)
                _passed++;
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

        private static PlanarFaceSample MakeRectFace(
            Point3Mm p0, Point3Mm p1, Point3Mm p2, Point3Mm p3,
            Vector3Mm normal, long hostId = 1, int subSolidIdx = 1)
        {
            double lenA = p0.DistanceTo(p1);
            double lenB = p1.DistanceTo(p2);
            return new PlanarFaceSample
            {
                HostElementIdValue = hostId,
                SubSolidIndex = subSolidIdx,
                OriginMm = p0,
                Normal = normal.Normalize(),
                AreaMm2 = lenA * lenB,
                BoundaryPointsMm = new List<Point3Mm> { p0, p1, p2, p3 }
            };
        }

        private static void TestSingleStraightFlightLikeFloors5()
        {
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

            var flights = new StairSolidAnalyzer().Analyze(faces);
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

            var flights = new StairSolidAnalyzer().Analyze(faces, beams);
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

            var plan = new StairRebarPlanner().BuildPlan(g, opt);
            var botFlight = plan.Groups.FirstOrDefault(x => x.Role == StairBarRole.BottomMainFlight);
            var botLanding = plan.Groups.FirstOrDefault(x => x.Role == StairBarRole.BottomMainEndLanding);

            Assert(botFlight != null && botLanding != null, "Both BottomMainFlight and BottomMainEndLanding must exist");
            Assert(botFlight.HasScissorCrossAnchorage && botLanding.HasScissorCrossAnchorage, "Scissor cross flags must be set");

            var lastPt = botFlight.PointsMm.Last();
            Assert(lastPt.X > 2400 + 300, $"BottomMainFlight must anchor into top of landing (X={lastPt.X:F1})");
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
            Assert(hatStart.PointsMm.Last().X >= 3200 * 0.25 - 1.0, "TopHatStart must reach at least L/4");
            Assert(hatEnd.PointsMm.First().X <= 3200 * 0.75 + 1.0, "TopHatEnd must reach back at least L/4");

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
            Assert(dist != null && dist.IsRebarSet, "DistBottomFlight must be a Rebar Set");
            AssertClose(dist.SpacingMm, 200.0, 0.1, "DistBottomFlight spacing");
        }

        private static void TestDirectBeamEndWithoutPhantomLandingClamped()
        {
            // Giả lập Vế 3 kết thúc trực tiếp vào dầm 200x400 tại X=350mm (EndLandingLengthMm = 0)
            var g = new StairFlightGeometry
            {
                FlightIndex = 3,
                SoffitStartCenterMm = new Point3Mm(0, 450, 3367),
                SoffitEndCenterMm = new Point3Mm(350, 450, 3633),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.606, 0, 0.795),
                SlopeAngleRad = Math.Atan2(266, 350),
                WidthMm = 900,
                HorizontalRunLengthMm = 350,
                RiseHeightMm = 266,
                WaistThicknessMm = 100,
                StartTopZMm = 3493,
                EndTopZMm = 3759,
                EndLandingLengthMm = 0,
                HasEndBeam = true,
                EndBeamWidthMm = 200,
                EndBeamDepthMm = 400
            };

            var plan = new StairRebarPlanner().BuildPlan(g, new StairRebarOptions { CoverSideMm = 25 });
            var bot = plan.Groups.First(x => x.Role == StairBarRole.BottomMainFlight);
            double maxX = bot.PointsMm.Max(p => p.X);
            Assert(maxX <= 350 + 200 - 20, $"Direct beam end bar must stay inside beam width (maxX={maxX:F1})");
        }

        private static void TestZSteppedWinderNeckAndShortFlight()
        {
            var g = new StairFlightGeometry
            {
                FlightIndex = 1,
                ComponentKind = StairComponentKind.SteppedWinderFlight,
                SoffitStartCenterMm = new Point3Mm(0, 450, 0),
                SoffitEndCenterMm = new Point3Mm(1000, 450, 742),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.606, 0, 0.795),
                SlopeAngleRad = Math.Atan2(742, 1000),
                WidthMm = 900,
                HorizontalRunLengthMm = 1000,
                RiseHeightMm = 742,
                WaistThicknessMm = 100,
                StartTopZMm = 125,
                EndTopZMm = 1100, // Cổ đứng giật cấp chữ Z cao ~230mm
                EndLandingLengthMm = 800,
                EndLandingThicknessMm = 100,
                EndVerticalStepMm = 230
            };

            var plan = new StairRebarPlanner().BuildPlan(g, new StairRebarOptions());
            Assert(plan.Groups.Any(x => x.Role == StairBarRole.SteppedStemVerticalU),
                "Z-stepped winder neck must generate SteppedStemVerticalU bars");
        }

        private static void TestIntegralStringerBeamDetectionAndRebar()
        {
            // SubSolid 1: Bản thang rộng 900mm, dày 100mm
            // SubSolid 2: Dầm limon đúc liền rộng 200mm, cao 300mm
            var faces = new List<PlanarFaceSample>
            {
                MakeRectFace(new Point3Mm(0, 0, 0), new Point3Mm(2000, 0, 1500), new Point3Mm(2000, 900, 1500), new Point3Mm(0, 900, 0),
                    new Vector3Mm(0.6, 0, -0.8), hostId: 10, subSolidIdx: 1),
                MakeRectFace(new Point3Mm(0, 0, 125), new Point3Mm(2000, 0, 1625), new Point3Mm(2000, 900, 1625), new Point3Mm(0, 900, 125),
                    new Vector3Mm(-0.6, 0, 0.8), hostId: 10, subSolidIdx: 1),

                MakeRectFace(new Point3Mm(0, 0, -200), new Point3Mm(2000, 0, 1300), new Point3Mm(2000, 200, 1300), new Point3Mm(0, 200, -200),
                    new Vector3Mm(0.6, 0, -0.8), hostId: 10, subSolidIdx: 2),
                MakeRectFace(new Point3Mm(0, 0, -200), new Point3Mm(2000, 0, 1300), new Point3Mm(2000, 0, 1600), new Point3Mm(0, 0, 100),
                    new Vector3Mm(0, -1, 0), hostId: 10, subSolidIdx: 2)
            };

            var sys = new StairSolidAnalyzer().AnalyzeSystem(faces);
            Assert(sys.StringerBeams.Count == 1, $"Should detect 1 integral stringer beam (actual {sys.StringerBeams.Count})");
            Assert(sys.Flights.Count == 1, "Should detect 1 main slab flight excluding stringer");

            var sysPlan = new StairRebarPlanner().BuildSystemPlan(sys, new StairRebarOptions());
            Assert(sysPlan.StringerGroups.Any(g => g.Role == StairBarRole.StringerBottomLongitudinal), "Stringer bottom bars must exist");
            Assert(sysPlan.StringerGroups.Any(g => g.Role == StairBarRole.StringerStirrup), "Stringer stirrups must exist");
        }

        private static void TestTwoWayLandingMeshAndStarterDowels()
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
                StartLandingLengthMm = 500,
                StartLandingThicknessMm = 120,
                EndLandingLengthMm = 1000,
                EndLandingThicknessMm = 120
            };

            var sys = new StairSystemModel();
            sys.Flights.Add(g);
            sys.Landings.Add(new StairLandingGeometry
            {
                LandingIndex = 1,
                TopZMm = 1744,
                BottomZMm = 1624,
                ThicknessMm = 120,
                CenterMm = new Point3Mm(2900, 1000, 1744),
                DirU = new Vector3Mm(1, 0, 0),
                DirV = new Vector3Mm(0, 1, 0),
                LengthUMm = 1000,
                LengthVMm = 2000
            });

            var sysPlan = new StairRebarPlanner().BuildSystemPlan(sys, new StairRebarOptions
            {
                UseStarterDowelsAtBase = true,
                IncludeTwoWayLandingMesh = true
            });

            Assert(sysPlan.FlightPlans[0].Groups.Any(x => x.Role == StairBarRole.StarterDowelStart), "Starter dowels must be created");
            Assert(sysPlan.LandingGroups.Any(x => x.Role == StairBarRole.LandingBottomTransverse), "Two-way landing transverse bars must be created");
        }

        private static void TestSkewedVaryingWidthFlightProducesVaryingLoops()
        {
            // Vế thang vát xéo: đầu dưới rộng 1200mm (Y=0..1200), đầu trên rộng 800mm (Y=200..1000)
            var faces = new List<PlanarFaceSample>
            {
                MakeRectFace(
                    new Point3Mm(0, 0, 0),
                    new Point3Mm(2000, 200, 1400),
                    new Point3Mm(2000, 1000, 1400),
                    new Point3Mm(0, 1200, 0),
                    new Vector3Mm(0.57, 0, -0.82))
            };

            var sys = new StairSolidAnalyzer().AnalyzeSystem(faces);
            Assert(sys.Flights.Count == 1 && sys.Flights[0].IsVaryingWidthOrSkewed, "Skewed trapezoidal flight must be flagged IsVaryingWidthOrSkewed");

            var plan = new StairRebarPlanner().BuildPlan(sys.Flights[0], new StairRebarOptions());
            var dist = plan.Groups.First(x => x.Role == StairBarRole.DistBottomFlight);
            Assert(dist.VaryingCurveLoopsMm.Count >= 3, "Skewed flight distribution bars must produce VaryingCurveLoopsMm");
        }

        private static void TestZigZagFoldedPlateStair()
        {
            // Thang Zig-Zag 3 bậc liên hoàn (chỉ có mặt ngang trên/dưới, không có mặt đáy nghiêng)
            var faces = new List<PlanarFaceSample>();
            for (int i = 0; i < 3; i++)
            {
                double x0 = i * 280.0;
                double z0 = i * 170.0;
                faces.Add(MakeRectFace(
                    new Point3Mm(x0, 0, z0 + 170), new Point3Mm(x0 + 280, 0, z0 + 170),
                    new Point3Mm(x0 + 280, 1000, z0 + 170), new Point3Mm(x0, 1000, z0 + 170),
                    new Vector3Mm(0, 0, 1), 20, 1));
                faces.Add(MakeRectFace(
                    new Point3Mm(x0, 0, z0 + 50), new Point3Mm(x0 + 280, 0, z0 + 50),
                    new Point3Mm(x0 + 280, 1000, z0 + 50), new Point3Mm(x0, 1000, z0 + 50),
                    new Vector3Mm(0, 0, -1), 20, 1));
            }

            var sys = new StairSolidAnalyzer().AnalyzeSystem(faces);
            Assert(sys.ZigZagFlights.Count == 1, "Zig-zag stair must be detected");
            var plan = new StairRebarPlanner().BuildSystemPlan(sys, new StairRebarOptions());
            Assert(plan.ZigZagGroups.Any(g => g.Role == StairBarRole.ZigZagStepLoopBar), "Zig-zag step loop bars must be generated");
            Assert(plan.ZigZagGroups.Any(g => g.Role == StairBarRole.ZigZagCornerDistBar), "Zig-zag corner dist bars must be generated");
        }

        private static void TestCurvedHelicalStairFromCurvedFaces()
        {
            var pts = new List<Point3Mm>();
            for (int i = 0; i <= 12; i++)
            {
                double ang = i * (Math.PI / 12.0);
                double z = i * 250.0;
                pts.Add(new Point3Mm(1000 * Math.Cos(ang), 1000 * Math.Sin(ang), z));
                pts.Add(new Point3Mm(2000 * Math.Cos(ang), 2000 * Math.Sin(ang), z));
            }

            var faces = new List<PlanarFaceSample>
            {
                new PlanarFaceSample
                {
                    HostElementIdValue = 30,
                    SubSolidIndex = 1,
                    OriginMm = pts[0],
                    Normal = new Vector3Mm(0.3, 0.3, -0.85).Normalize(),
                    AreaMm2 = 3500000.0,
                    IsCurvedFace = true,
                    SurfaceTypeName = "RuledFace",
                    BoundaryPointsMm = pts
                }
            };

            var sys = new StairSolidAnalyzer().AnalyzeSystem(faces);
            Assert(sys.CurvedFlights.Count == 1, "Curved/helical flight must be detected");
            var plan = new StairRebarPlanner().BuildSystemPlan(sys, new StairRebarOptions());
            Assert(plan.CurvedGroups.Any(g => g.Role == StairBarRole.HelicalLongitudinalBottom), "Helical bottom longitudinal bars must be generated");
            Assert(plan.CurvedGroups.Any(g => g.Role == StairBarRole.HelicalTorsionStirrup), "Helical torsion stirrups must be generated");
        }
    }
}

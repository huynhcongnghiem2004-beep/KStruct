using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Distribution;
using KL.SlabRebar.Core.Documentation;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Ownership;
using KL.SlabRebar.Core.Shapes;
using KL.SlabRebar.Core.Units;
using KL.SlabRebar.Core.Validation;

namespace KL.SlabRebar.Core.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("G01 Rectangle 5000x4000, cover 25, d=12", TestG01);
            Run("G02 MaxSpacing W=3938, a=200 => N=21, 196.9 mm", TestG02);
            Run("G03 NumberWithSpacing auto W=3938, a=200 => N=20, Wset=3800, rem=138", TestG03);
            Run("G04 Degenerate W=0, a<=0, duplicate points", TestG04);
            Run("G05 Exact multiple floating boundary", TestG05);
            Run("G06 Slab H=150, d=12, cover=25 => bottom 31, top 119", TestG06);
            Run("G07 Reversed u/v and rotated orientation", TestG07);
            Run("G08 L-shape concave clipping", TestG08);
            Run("G09 Opening cuts scanline into 2 segments with cover", TestG09);
            Run("G10 Multiple holes, tangent grazing, sliver skipped", TestG10);
            Run("G11 Offset collapse & self-intersecting loop diagnostics", TestG11);
            Run("G12 Arc tessellation within sagitta tolerance", TestG12);
            Run("G13 MaxSpacingLayoutHelper exact multiple & subgroup clamping", TestG13);
            Run("E01 Span 4000/5000, L/4 => 1000/1250", TestE01);
            Run("E02 Span 4000/5000, L/5 => 800/1000", TestE02);
            Run("E03 Rounding policies & explicit mode", TestE03);
            Run("S01 Shape catalog 11 keys & reversal consistency", TestS01);
            Run("S02 Missing L1/L2, NEEDS_SPEC & excess leg rejected", TestS02);
            Run("U01 mm <-> feet round trip", TestU01);
            Run("O01 Ownership hashing & idempotent diff preserving manual bars", TestO01);
            Run("P01 Grid panel detection & T-junction", TestP01);
            Run("D01 BBS grouping & estimated mass", TestD01);
            Run("D02 Tag layout non-overlap & ReviewRequired", TestD02);
            Run("D03 Sheet packing bounds check", TestD03);
            Run("PL01 SlabRebarClassifier bottom/top/hat/opening", TestPL01);
            Run("PL02 SlabRebarPlanBuilder per-level grouping & idempotency", TestPL02);
            Run("PL03 SlabRebarPlanBuilder tag layout non-overlap", TestPL03);
            Run("PL04 SlabRebarPlanBuilder disabled layers skipped", TestPL04);
            Run("PL05 SlabRebarPlanBuilder merges Top + Hat (M_17) into -TOP plan", TestPL05);
            Run("PL06 SlabRebarPlanBuilder packs BOT + TOP views on 1 sheet per level", TestPL06);
            Run("PL07 SlabRebarPlanBuilder orients tag along distribution line", TestPL07);
            Run("PL08 SlabRebarClassifier reads KStruct_Layer / shape M_17", TestPL08);
            Run("PL09 BbsCalculator.BuildFromExisting groups sets and computes mass", TestPL09);
            Run("PL10 SlabRebarPlanBuilder populates BBS without double counting", TestPL10);
            Run("PL11 GridDimensionPlanner 4x3 grid produces 8 chains and crop margin", TestPL11);
            Run("PL12 GridDimensionPlanner filters far, duplicate, out-of-extent, and 2-grid axes", TestPL12);
            Run("PL13 GridDimensionPlanner respects AllFourSides=false", TestPL13);
            Run("PL14 GridDimensionPlanner includes outer grids beyond slab and anchors outside them", TestPL14);
            Run("PL15 SlabLongSectionPlanner detects long-edge axis aligned with grids", TestPL15);
            Run("PL16 SlabLongSectionPlanner dimensions stepped slab transitions and thickness", TestPL16);
            Run("PL17 SlabLongSectionPlanner plans 2-tier section grid dims and per-step spot elevations", TestPL17);
            Run("PL18 SlabLongSectionPlanner applies beam tag anchors and 90-deg L-leaders", TestPL18);
            Run("PL19 UpdateExistingOnly refreshes only existing managed views", TestPL19);

            Console.WriteLine();
            Console.WriteLine($"TOTAL: {_passed} PASSED, {_failed} FAILED");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine($"FAIL  {name} -> {ex.Message}");
            }
        }

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        private static void AssertNear(double actual, double expected, double tol, string msg)
        {
            if (Math.Abs(actual - expected) > tol)
                throw new InvalidOperationException($"{msg}: expected {expected:F4}, actual {actual:F4}");
        }

        private static SlabGeometryDto MakeRectSlab(double w = 5000, double h = 4000, double t = 150)
        {
            return new SlabGeometryDto
            {
                HostUniqueId = "SLAB-1",
                ThicknessMm = t,
                LocalFrame = LocalFrame.WorldXY(0),
                OuterLoops = new List<PolygonLoop>
                {
                    new PolygonLoop
                    {
                        Id = "O1",
                        Vertices = new List<Point2D>
                        {
                            new Point2D(0, 0), new Point2D(w, 0), new Point2D(w, h), new Point2D(0, h)
                        }
                    }
                }
            };
        }

        private static void TestG01()
        {
            var slab = MakeRectSlab(5000, 4000, 150);
            var spec = new BarSpec { CoverSideMm = 25, ModelDiameterMm = 12, NominalDiameterMm = 12 };
            double inset = CoverCalculator.ComputeSideInsetMm(spec);
            AssertNear(inset, 31.0, 1e-6, "Side inset");

            var valid = new BoundaryProcessor().BuildValidCenterRegion(slab, inset);
            AssertTrue(valid.IsValid, "Valid region must succeed");
            var b = Polygon2DMath.GetBounds(valid.OuterRegionsCcw[0]);
            AssertNear(b.Width, 4938.0, 1e-3, "Valid length");
            AssertNear(b.Height, 3938.0, 1e-3, "Valid spread");
        }

        private static void TestG02()
        {
            var d = new DistributionEngine().Compute(3938, SpacingRuleType.MaxSpacing, 200);
            AssertTrue(d.IsValid && d.Count == 21, $"Expected N=21, got {d.Count}");
            AssertNear(d.ActualSpacingMm, 196.9, 1e-3, "Actual spacing");
        }

        private static void TestG03()
        {
            var d = new DistributionEngine().Compute(3938, SpacingRuleType.NumberWithSpacing, 200, explicitCount: 0, alignment: LayoutAlignment.Start);
            AssertTrue(d.IsValid && d.Count == 20, $"Expected N=20, got {d.Count}");
            AssertNear(d.EffectiveWidthMm, 3800.0, 1e-3, "Wset");
            AssertNear(d.RemainderMm, 138.0, 1e-3, "Remainder");
        }

        private static void TestG04()
        {
            var single = new DistributionEngine().Compute(0, SpacingRuleType.MaxSpacing, 200);
            AssertTrue(single.IsValid && single.Count == 1, "W=0 should yield single bar");

            var badSpacing = new DistributionEngine().Compute(1000, SpacingRuleType.MaxSpacing, 0);
            AssertTrue(!badSpacing.IsValid, "Spacing 0 must fail");

            bool threw = false;
            try { PickContextBuilder.Build("H", Vector3D.UnitZ, new Point3D(0, 0, 0), new Point3D(0, 0, 0), new Point3D(0, 0, 0), new Point3D(0, 1000, 0)); }
            catch (ArgumentException) { threw = true; }
            AssertTrue(threw, "Duplicate pick points must throw");
        }

        private static void TestG05()
        {
            var d = new DistributionEngine().Compute(4000, SpacingRuleType.MaxSpacing, 200);
            AssertTrue(d.Count == 21, $"Exact multiple 4000/200 should give 21 bars, got {d.Count}");
            AssertNear(d.ActualSpacingMm, 200.0, 1e-6, "Exact spacing");
        }

        private static void TestG06()
        {
            var slab = MakeRectSlab(5000, 4000, 150);
            var bot = new BarSpec { Position = BarPosition.Bottom, CoverBottomMm = 25, ModelDiameterMm = 12 };
            var top = new BarSpec { Position = BarPosition.Top, CoverTopMm = 25, ModelDiameterMm = 12 };
            AssertNear(CoverCalculator.ComputeCenterElevationFromBottomMm(slab, bot), 31.0, 1e-6, "Bottom center");
            AssertNear(CoverCalculator.ComputeCenterElevationFromBottomMm(slab, top), 119.0, 1e-6, "Top center");
        }

        private static void TestG07()
        {
            var ctx = PickContextBuilder.Build(
                "H1", Vector3D.UnitZ,
                new Point3D(0, 0, 0), new Point3D(1000, 1000, 0),
                new Point3D(0, 0, 0), new Point3D(1000, -1000, 0));
            AssertTrue(ctx.Frame.IsOrthonormal(), "Frame must be orthonormal");
            AssertTrue(ctx.DistributionWidthMm > 1000, "Width must be positive after normal reversal");
        }

        private static void TestG08()
        {
            var slab = new SlabGeometryDto
            {
                HostUniqueId = "L-SLAB",
                ThicknessMm = 150,
                OuterLoops = new List<PolygonLoop>
                {
                    new PolygonLoop
                    {
                        Id = "L",
                        Vertices = new List<Point2D>
                        {
                            new Point2D(0, 0), new Point2D(4000, 0), new Point2D(4000, 2000),
                            new Point2D(2000, 2000), new Point2D(2000, 4000), new Point2D(0, 4000)
                        }
                    }
                }
            };
            var valid = new BoundaryProcessor().BuildValidCenterRegion(slab, 30);
            AssertTrue(valid.IsValid, "L-shape valid region");
            var clip = new CurveClipper().ClipSegment(new Segment2D(new Point2D(0, 3000), new Point2D(4000, 3000)), valid);
            AssertTrue(clip.Segments.Count == 1 && clip.Segments[0].End.X <= 2000, "Must not bridge outside L notch");
        }

        private static void TestG09()
        {
            var slab = MakeRectSlab(5000, 4000, 150);
            slab.InnerLoops.Add(new PolygonLoop
            {
                Id = "H1",
                Vertices = new List<Point2D>
                {
                    new Point2D(2000, 1500), new Point2D(3000, 1500), new Point2D(3000, 2500), new Point2D(2000, 2500)
                }
            });
            var valid = new BoundaryProcessor().BuildValidCenterRegion(slab, 31);
            var clip = new CurveClipper().ClipSegment(new Segment2D(new Point2D(0, 2000), new Point2D(5000, 2000)), valid);
            AssertTrue(clip.Segments.Count == 2, $"Expected 2 clipped segments across hole, got {clip.Segments.Count}");
            AssertTrue(clip.Segments[0].End.X <= 2000 - 30.9, "Left segment must respect hole cover");
            AssertTrue(clip.Segments[1].Start.X >= 3000 + 30.9, "Right segment must respect hole cover");
        }

        private static void TestG10()
        {
            var slab = MakeRectSlab(6000, 3000, 150);
            slab.InnerLoops.Add(new PolygonLoop { Id = "H1", Vertices = new List<Point2D> { new Point2D(1500, 1000), new Point2D(2000, 1000), new Point2D(2000, 2000), new Point2D(1500, 2000) } });
            slab.InnerLoops.Add(new PolygonLoop { Id = "H2", Vertices = new List<Point2D> { new Point2D(3500, 1000), new Point2D(4000, 1000), new Point2D(4000, 2000), new Point2D(3500, 2000) } });
            var valid = new BoundaryProcessor().BuildValidCenterRegion(slab, 30);
            var clip = new CurveClipper().ClipSegment(new Segment2D(new Point2D(0, 1500), new Point2D(6000, 1500)), valid);
            AssertTrue(clip.Segments.Count == 3, $"Expected 3 segments across 2 holes, got {clip.Segments.Count}");
        }

        private static void TestG11()
        {
            var tiny = MakeRectSlab(50, 50, 150);
            var collapsed = new BoundaryProcessor().BuildValidCenterRegion(tiny, 31);
            AssertTrue(!collapsed.IsValid && collapsed.Diagnostics.Any(d => d.Code == "OFFSET_COLLAPSE"), "Should detect offset collapse");

            var bowTie = new SlabGeometryDto
            {
                HostUniqueId = "BAD",
                OuterLoops = new List<PolygonLoop>
                {
                    new PolygonLoop { Id = "B", Vertices = new List<Point2D> { new Point2D(0, 0), new Point2D(1000, 1000), new Point2D(1000, 0), new Point2D(0, 1000) } }
                }
            };
            var bad = new BoundaryProcessor().BuildValidCenterRegion(bowTie, 25);
            AssertTrue(!bad.IsValid && bad.Diagnostics.Any(d => d.Code == "GEO_SELF_INTERSECT"), "Should detect self-intersection");
        }

        private static void TestG12()
        {
            double r = 1000;
            double maxSag = 2.0;
            var pts = Polygon2DMath.TessellateArc(new Point2D(0, 0), r, 0, Math.PI * 0.5, maxSag);
            AssertTrue(pts.Count >= 3, "Arc should produce >=3 points");
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var mid = new Point2D((pts[i].X + pts[i + 1].X) * 0.5, (pts[i].Y + pts[i + 1].Y) * 0.5);
                double sag = r - mid.DistanceTo(new Point2D(0, 0));
                AssertTrue(sag <= maxSag + 0.01, $"Sagitta {sag:F3} exceeded {maxSag}");
            }
        }

        private static void TestG13()
        {
            // Exact multiple 4000 / 200 (21 bars) perturbed upward by floating-point noise.
            double clampedFull = MaxSpacingLayoutHelper.NormalizeArrayLength(4000.0 + 1e-7, 200.0, 21, 1.0);
            AssertTrue(MaxSpacingLayoutHelper.PredictMaxSpacingBarCount(clampedFull, 200.0) == 21,
                "Exact multiple 4000/200 with +1e-7 noise must yield 21 bars");

            // Clipped subgroup next to an opening: 1000 / 200 (6 bars).
            double clampedSub = MaxSpacingLayoutHelper.NormalizeArrayLength(1000.0 + 1e-7, 200.0, 6, 1.0);
            AssertTrue(MaxSpacingLayoutHelper.PredictMaxSpacingBarCount(clampedSub, 200.0) == 6,
                "Clipped subgroup 1000/200 with +1e-7 noise must yield 6 bars");

            // Non-exact spacing: 3938 / 200 => actual 196.9 mm, subgroup of 6 bars spans 984.5 mm.
            double actual = MaxSpacingLayoutHelper.NormalizeArrayLength(984.5, 200.0, 6, 1.0);
            AssertNear(actual, 984.5, 1e-9, "Non-exact subgroup length must stay unchanged");
            AssertTrue(MaxSpacingLayoutHelper.PredictMaxSpacingBarCount(actual, 200.0) == 6,
                "Non-exact subgroup 984.5/200 must yield 6 bars");

            // DistributionEngine with IncludeFirst=false, IncludeLast=false on 4000 / 200 => 19 bars spanning 3600 mm.
            var dist = new DistributionEngine().Compute(4000.0, SpacingRuleType.MaxSpacing, 200.0,
                includeFirst: false, includeLast: false);
            AssertTrue(dist.Count == 19, $"Expected 19 interior bars, got {dist.Count}");
            double interiorSpan = dist.StationsMm[dist.StationsMm.Count - 1] - dist.StationsMm[0];
            double clampedInterior = MaxSpacingLayoutHelper.NormalizeArrayLength(interiorSpan + 1e-7, 200.0, dist.Count, 1.0);
            AssertTrue(MaxSpacingLayoutHelper.PredictMaxSpacingBarCount(clampedInterior, 200.0) == 19,
                "Interior subgroup span 3600/200 must yield 19 bars");
        }

        private static void TestE01()
        {
            var spec = new BarSpec { ExtensionMode = ExtensionMode.SpanFraction, SpanLeftMm = 4000, SpanRightMm = 5000, SpanDivisorLeft = 4, SpanDivisorRight = 4, RoundingStepMm = 1 };
            var (el1, el2) = ExtensionCalculator.Compute(spec);
            AssertNear(el1, 1000, 1e-6, "EL1 L/4");
            AssertNear(el2, 1250, 1e-6, "EL2 L/4");
        }

        private static void TestE02()
        {
            var spec = new BarSpec { ExtensionMode = ExtensionMode.SpanFraction, SpanLeftMm = 4000, SpanRightMm = 5000, SpanDivisorLeft = 5, SpanDivisorRight = 5, RoundingStepMm = 1 };
            var (el1, el2) = ExtensionCalculator.Compute(spec);
            AssertNear(el1, 800, 1e-6, "EL1 L/5");
            AssertNear(el2, 1000, 1e-6, "EL2 L/5");
        }

        private static void TestE03()
        {
            AssertNear(ExtensionCalculator.ApplyRounding(823, 50, RoundingPolicy.Nearest), 800, 1e-6, "Nearest");
            AssertNear(ExtensionCalculator.ApplyRounding(823, 50, RoundingPolicy.Ceil), 850, 1e-6, "Ceil");
            AssertNear(ExtensionCalculator.ApplyRounding(823, 50, RoundingPolicy.Floor), 800, 1e-6, "Floor");
            var exp = new BarSpec { ExtensionMode = ExtensionMode.Explicit, EL1Mm = 650, EL2Mm = 720 };
            var (e1, e2) = ExtensionCalculator.Compute(exp);
            AssertNear(e1, 650, 1e-6, "Explicit EL1");
            AssertNear(e2, 720, 1e-6, "Explicit EL2");
        }

        private static void TestS01()
        {
            AssertTrue(ShapeCatalog.All.Count == 11, "Must define all 11 shape groups");
            var factory = new ShapeFactory();
            var spec = new BarSpec { ShapeKey = ShapeKey.TopHat01, Position = BarPosition.Top, L1Mm = 80, L2Mm = 80, CoverTopMm = 25, CoverBottomMm = 25, ModelDiameterMm = 10 };
            var a = factory.BuildCurves(new Segment3D(new Point3D(0, 0, 120), new Point3D(2000, 0, 120)), Vector3D.UnitZ, spec, 150);
            var b = factory.BuildCurves(new Segment3D(new Point3D(2000, 0, 120), new Point3D(0, 0, 120)), Vector3D.UnitZ, spec, 150);
            AssertTrue(a.IsValid && b.IsValid, "Hat shape must build in both directions");
            AssertNear(a.TotalLengthMm, b.TotalLengthMm, 1e-3, "Length invariant under reversal");
        }

        private static void TestS02()
        {
            var factory = new ShapeFactory();
            var needsSpec = factory.BuildCurves(new Segment3D(new Point3D(0, 0, 30), new Point3D(1000, 0, 30)), Vector3D.UnitZ,
                new BarSpec { ShapeKey = ShapeKey.TwoLayers }, 150);
            AssertTrue(!needsSpec.IsValid && needsSpec.Diagnostics.Any(d => d.Code == "SHAPE_NEEDS_SPEC"), "NEEDS_SPEC must block unapproved shape");

            var noL = factory.BuildCurves(new Segment3D(new Point3D(0, 0, 120), new Point3D(1000, 0, 120)), Vector3D.UnitZ,
                new BarSpec { ShapeKey = ShapeKey.TopHat01, L1Mm = 0, L2Mm = 0 }, 150);
            AssertTrue(!noL.IsValid, "Missing both L1 and L2 must fail");

            var oneLeg = factory.BuildCurves(new Segment3D(new Point3D(0, 0, 120), new Point3D(1000, 0, 120)), Vector3D.UnitZ,
                new BarSpec { ShapeKey = ShapeKey.TopHat01, L1Mm = 0, L2Mm = 60, CoverTopMm = 20, CoverBottomMm = 20, ModelDiameterMm = 10 }, 150);
            AssertTrue(oneLeg.IsValid && oneLeg.Curves.Count == 2, "1-leg L-hat (M_17A) must build 2 segments");

            var tooTall = factory.BuildCurves(new Segment3D(new Point3D(0, 0, 120), new Point3D(1000, 0, 120)), Vector3D.UnitZ,
                new BarSpec { ShapeKey = ShapeKey.TopHat01, L1Mm = 200, L2Mm = 80, CoverTopMm = 25, CoverBottomMm = 25, ModelDiameterMm = 10 }, 150);
            AssertTrue(!tooTall.IsValid, "Leg exceeding slab height must fail");
        }

        private static void TestU01()
        {
            double mm = 4938.125;
            double roundTrip = UnitConverter.FeetToMm(UnitConverter.MmToFeet(mm));
            AssertNear(roundTrip, mm, ToleranceConfig.Default.UnitRoundTripMm, "mm<->feet round trip");
        }

        private static void TestO01()
        {
            var spec1 = new BarSpec { BarTypeRef = "D10", SpacingMm = 200 };
            var spec2 = new BarSpec { BarTypeRef = "D10", SpacingMm = 150 };
            var h1 = OwnershipHasher.ComputeConfigHash(spec1);
            var h2 = OwnershipHasher.ComputeConfigHash(spec2);
            AssertTrue(h1 != h2, "Different specs must have different hashes");

            var existing = new List<OwnershipMetadata>
            {
                new OwnershipMetadata { PluginManaged = true, LogicalGroupId = "G1", ConfigHash = h1, GeometryHash = "GEO1" },
                new OwnershipMetadata { PluginManaged = false, LogicalGroupId = "MANUAL", ElementUniqueId = "M1" }
            };
            var desiredSame = new List<OwnershipMetadata>
            {
                new OwnershipMetadata { PluginManaged = true, LogicalGroupId = "G1", ConfigHash = h1, GeometryHash = "GEO1" }
            };
            var diffSame = new OwnershipDiffEngine().Diff(existing, desiredSame);
            AssertTrue(diffSame.Unchanged.Count == 1 && diffSame.ProtectedManual.Count == 1 && diffSame.ToCreate.Count == 0, "Idempotent rerun");

            var desiredChanged = new List<OwnershipMetadata>
            {
                new OwnershipMetadata { PluginManaged = true, LogicalGroupId = "G1", ConfigHash = h2, GeometryHash = "GEO1" }
            };
            var diffChanged = new OwnershipDiffEngine().Diff(existing, desiredChanged);
            AssertTrue(diffChanged.ToUpdate.Count == 1 && diffChanged.ProtectedManual.Count == 1, "Config change triggers update & protects manual");
        }

        private static void TestP01()
        {
            var slab = MakeRectSlab(8000, 4000, 150);
            var supports = new List<SupportLine2D>
            {
                new SupportLine2D { SupportId = "B1", Segment = new Segment2D(new Point2D(4000, 0), new Point2D(4000, 4000)) },
                new SupportLine2D { SupportId = "B2", Segment = new Segment2D(new Point2D(0, 2000), new Point2D(8000, 2000)) }
            };
            var panels = new PanelDetector().DetectGridPanels(slab, supports);
            AssertTrue(panels.Count == 4, $"Expected 4 grid panels, got {panels.Count}");
        }

        private static void TestD01()
        {
            var candidates = new List<BarCandidate>
            {
                new BarCandidate { BarTypeRef = "D10", ShapeKey = ShapeKey.BottomStraight01, DiameterMm = 10, ExpectedLengthMm = 4000, BarCountInSet = 10, Status = BarCandidateStatus.Valid },
                new BarCandidate { BarTypeRef = "D10", ShapeKey = ShapeKey.BottomStraight01, DiameterMm = 10, ExpectedLengthMm = 4000, BarCountInSet = 5, Status = BarCandidateStatus.Valid }
            };
            var rows = new BbsCalculator().Build(candidates, 7850);
            AssertTrue(rows.Count == 1 && rows[0].Quantity == 15, "BBS must group without double count");
            AssertNear(rows[0].TotalLengthM, 60.0, 1e-3, "Total length m");
            AssertTrue(rows[0].EstimatedMassKg > 36 && rows[0].EstimatedMassKg < 38, "Mass estimate ~36.99 kg");
        }

        private static void TestD02()
        {
            var reqs = new List<TagPlacement>
            {
                new TagPlacement { TargetElementId = "1", AnchorViewMm = new Point2D(0, 0), WidthViewMm = 300, HeightViewMm = 150 },
                new TagPlacement { TargetElementId = "2", AnchorViewMm = new Point2D(0, 0), WidthViewMm = 300, HeightViewMm = 150 }
            };
            var placed = new TagLayoutEngine().Layout(reqs, 50);
            AssertTrue(placed.Count == 2 && !placed[0].PlacedViewMm.Equals(placed[1].PlacedViewMm), "Overlapping tags must separate");
        }

        private static void TestD03()
        {
            var layout = new SheetPacker().Pack("KC-01", "Test", 841, 594, 20, 15, new List<ViewportItem>
            {
                new ViewportItem { ViewId = "V1", Title = "Bottom", WidthMm = 350, HeightMm = 250 },
                new ViewportItem { ViewId = "V2", Title = "Top", WidthMm = 350, HeightMm = 250 }
            });
            AssertTrue(layout.PlacedViewports.Count == 2 && layout.PlacedViewports.All(v => !v.OutOfBounds), "Viewports should fit A1");
        }

        private static void TestPL01()
        {
            var clf = new KL.SlabRebar.Core.Plans.SlabRebarClassifier();
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { SlabBottomZMm = 0, SlabThicknessMm = 150, BarCenterZMm = 30 }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Bottom, "Bottom by Z");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { SlabBottomZMm = 0, SlabThicknessMm = 150, BarCenterZMm = 120 }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Top, "Top by Z");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { SlabBottomZMm = 0, SlabThicknessMm = 150, BarCenterZMm = 120, HasVerticalLegDown = true }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Hat, "Hat by leg down");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ManagedRole = LayerRole.TopX }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Top, "Ownership role overrides geometry");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { NearOpening = true }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Opening, "Opening flag");
        }

        private static void TestPL02()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R1", LevelUniqueId = "L1", LevelName = "Tầng 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, DiameterMm = 10, SpacingMm = 200 },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R2", LevelUniqueId = "L1", LevelName = "Tầng 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, DiameterMm = 10, SpacingMm = 200 }
            };
            var existing = new HashSet<string> { "L1|Bottom" };
            var opt = new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { PackViewsByLevelOnSheet = false };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items, opt, existing);
            AssertTrue(preview.Views.Count == 2 && preview.Sheets.Count == 2, "Should create 2 views & 2 sheets when PackViewsByLevelOnSheet=false");
            AssertTrue(preview.Views.First(v => v.OwnershipKey == "L1|Bottom").WillUpdateExisting, "Existing Bottom view should update, not duplicate");
            AssertTrue(!preview.Views.First(v => v.OwnershipKey == "L1|Top").WillUpdateExisting, "New Top view should create");
        }

        private static void TestPL03()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R1", LevelUniqueId = "L1", LevelName = "Tầng 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, MidPointXYMm = new Point2D(0, 0), DiameterMm = 10, SpacingMm = 200 },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R2", LevelUniqueId = "L1", LevelName = "Tầng 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, MidPointXYMm = new Point2D(0, 0), DiameterMm = 10, SpacingMm = 150 }
            };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items, new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { ViewScale = 50, CreateTags = true });
            var tags = preview.Views[0].TagPlacements;
            AssertTrue(tags.Count == 2 && !tags[0].PlacedViewMm.Equals(tags[1].PlacedViewMm), "Overlapping tags must be separated");
        }

        private static void TestPL04()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R1", LevelUniqueId = "L1", LevelName = "Tầng 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25 }
            };
            var opt = new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { IncludeBottom = false };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items, opt);
            AssertTrue(preview.Views.Count == 0 && preview.Diagnostics.Any(d => d.Code == "PLANS_NO_REBAR"), "Disabled layer should produce warning and 0 views");
        }

        private static void TestPL05()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "T1", LevelUniqueId = "L2", LevelName = "Tầng 2", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, DiameterMm = 10, SpacingMm = 200 },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "H1", LevelUniqueId = "L2", LevelName = "Tầng 2", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, IsHatShape = true, RebarShapeName = "M_17", DiameterMm = 10, SpacingMm = 150 }
            };

            var merged = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items,
                new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { MergeHatIntoTopPlan = true });
            AssertTrue(merged.Views.Count == 1, "Top + Hat must merge into 1 TOP view by default");
            AssertTrue(merged.Views[0].ViewName == "MẶT BẰNG BỐ TRÍ THÉP SÀN TẦNG 2-TOP", $"Unexpected title: {merged.Views[0].ViewName}");
            AssertTrue(merged.Views[0].RebarItems.Count == 2, "Merged TOP view must contain both Top and Hat bars");

            var split = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items,
                new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { MergeHatIntoTopPlan = false });
            AssertTrue(split.Views.Count == 2 && split.Views.Any(v => v.ViewName.EndsWith("-MŨ GỐI")), "When MergeHatIntoTopPlan=false, Hat gets separate -MŨ GỐI view");
        }

        private static void TestPL06()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "B1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, MidPointXYMm = new Point2D(4000, 3000) },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "T1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, MidPointXYMm = new Point2D(4000, 3000) }
            };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items,
                new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { PackViewsByLevelOnSheet = true, ViewScale = 60 });
            AssertTrue(preview.Views.Count == 2 && preview.Sheets.Count == 1, $"Expected 2 views packed onto 1 level sheet, got {preview.Views.Count} views / {preview.Sheets.Count} sheets");
            AssertTrue(preview.Sheets[0].PlacedViewports.Count == 2, "Both BOT and TOP viewports should be placed on the level sheet");
        }

        private static void TestPL07()
        {
            // Bar runs along X (BarDirectionXY = (1,0)), distributed along Y => tag MUST be Horizontal (parallel to bar),
            // tucked below (or above) the bar and offset to the right (or left) of the vertical distribution line at X=2000.
            var xBar = new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
            {
                ElementUniqueId = "RX",
                Quantity = 20,
                RepresentativeStartXYMm = new Point2D(0, 2000),
                RepresentativeEndXYMm = new Point2D(4000, 2000),
                RepresentativeMidXYMm = new Point2D(2000, 2000),
                MidPointXYMm = new Point2D(2000, 2000),
                BarDirectionXY = new Vector2D(1, 0),
                DistributionStartXYMm = new Point2D(2000, 0),
                DistributionEndXYMm = new Point2D(2000, 4000)
            };
            var (xTag, xVert) = KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder.ComputeTagAnchorAlongDistribution(xBar, 50, 2.5);
            AssertTrue(!xVert, "Horizontal X-bar must produce Horizontal tag parallel to bar");
            AssertTrue(xTag.Y < 2000 && xTag.X > 2000, "Horizontal X-bar tag should default to Below-Right quadrant of bar × distribution cross");

            // Bar runs along Y (BarDirectionXY = (0,1)), distributed along X => tag MUST be Vertical (parallel to bar),
            // tucked immediately to the LEFT of the vertical bar and above (or below) the horizontal distribution line at Y=2000.
            var yBar = new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
            {
                ElementUniqueId = "RY",
                Quantity = 20,
                RepresentativeStartXYMm = new Point2D(2000, 0),
                RepresentativeEndXYMm = new Point2D(2000, 4000),
                RepresentativeMidXYMm = new Point2D(2000, 2000),
                MidPointXYMm = new Point2D(2000, 2000),
                BarDirectionXY = new Vector2D(0, 1),
                DistributionStartXYMm = new Point2D(0, 2000),
                DistributionEndXYMm = new Point2D(4000, 2000)
            };
            var (yTag, yVert) = KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder.ComputeTagAnchorAlongDistribution(yBar, 50, 2.5);
            AssertTrue(yVert, "Vertical Y-bar must produce Vertical tag parallel to bar");
            AssertTrue(yTag.X < 2000 && yTag.Y > 2000, "Vertical Y-bar tag should default to Left-Above quadrant hugging left of bar");

            // Crossing X + Y bars in same bay + isolated Qty=1 boundary sliver:
            // Y-bar tag must dodge X-bar (picking Left-Below when X-bar blocks Left-Above), and Qty=1 sliver must be skipped.
            var crossingItems = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
                {
                    ElementUniqueId = "SLIVER", LevelUniqueId = "L1", LevelName = "L1",
                    SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25,
                    Quantity = 1, SpacingMm = 0, DiameterMm = 10,
                    RepresentativeStartXYMm = new Point2D(0, 100), RepresentativeEndXYMm = new Point2D(4000, 100)
                },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
                {
                    ElementUniqueId = "HX", LevelUniqueId = "L1", LevelName = "L1",
                    SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25,
                    Quantity = 18, SpacingMm = 150, DiameterMm = 10,
                    BarDirectionXY = new Vector2D(1, 0),
                    RepresentativeStartXYMm = new Point2D(0, 2200), RepresentativeEndXYMm = new Point2D(4000, 2200),
                    RepresentativeMidXYMm = new Point2D(2000, 2200),
                    DistributionStartXYMm = new Point2D(2000, 200), DistributionEndXYMm = new Point2D(2000, 3800)
                },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
                {
                    ElementUniqueId = "VY", LevelUniqueId = "L1", LevelName = "L1",
                    SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 35,
                    Quantity = 18, SpacingMm = 150, DiameterMm = 10,
                    BarDirectionXY = new Vector2D(0, 1),
                    RepresentativeStartXYMm = new Point2D(1500, 0), RepresentativeEndXYMm = new Point2D(1500, 4000),
                    RepresentativeMidXYMm = new Point2D(1500, 2000),
                    DistributionStartXYMm = new Point2D(200, 2000), DistributionEndXYMm = new Point2D(3800, 2000)
                }
            };
            var tags = KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder.BuildSmartBarTagsForView(crossingItems, null, 50, 2.5);
            AssertTrue(tags.Count == 2, $"Expected 2 tags (skipping Qty=1 sliver), got {tags.Count}");
            var vyTag = tags.First(t => t.TargetElementId == "VY");
            AssertTrue(vyTag.IsVertical && vyTag.PlacedViewMm.X < 1500 && vyTag.PlacedViewMm.Y < 2000,
                "VY tag must dodge HX at Y=2200 by flipping cleanly to Left-Below quadrant");
        }

        private static void TestPL08()
        {
            var clf = new KL.SlabRebar.Core.Plans.SlabRebarClassifier();
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { LayerParamText = "SLAB_BOT" }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Bottom, "KStruct_Layer SLAB_BOT");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { LayerParamText = "SLAB_TOP" }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Top, "KStruct_Layer SLAB_TOP");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { LayerParamText = "SLAB_HAT" }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Hat, "KStruct_Layer SLAB_HAT");
            AssertTrue(clf.Classify(new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, RebarShapeName = "M_17A", IsHatShape = true }) == KL.SlabRebar.Core.Plans.SlabPlanLayer.Hat, "M_17A hat shape");
        }

        private static void TestPL09()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R1", LevelName = "Lầu 1", RebarShapeName = "M_00", DiameterMm = 10, BarLengthMm = 4000, Quantity = 15, RebarNumber = "1" },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R2", LevelName = "Lầu 1", RebarShapeName = "M_00", DiameterMm = 10, BarLengthMm = 4000, Quantity = 5, RebarNumber = "1" },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "R3", LevelName = "Lầu 1", RebarShapeName = "M_17", IsHatShape = true, DiameterMm = 12, BarLengthMm = 2000, Quantity = 10 }
            };
            var bbs = new BbsCalculator().BuildFromExisting(items, 7850);
            AssertTrue(bbs.Count == 2, $"Expected 2 BBS rows, got {bbs.Count}");
            AssertTrue(bbs[0].BarMark == "1" && bbs[0].Quantity == 20, "Matching RebarNumber should be preserved and quantities summed");
            AssertNear(bbs[0].TotalLengthM, 80.0, 1e-3, "80 m total for 20 x 4000mm");
            AssertTrue(bbs[1].ShapeKey == ShapeKey.TopHat01 && bbs[1].BarMark == "S02", "Hat shape should map to TopHat01 with fallback mark");
        }

        private static void TestPL10()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "B1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, DiameterMm = 10, BarLengthMm = 5000, Quantity = 10, MidPointXYMm = new Point2D(2000, 2000) },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "H1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, RebarShapeName = "M_17", IsHatShape = true, DiameterMm = 12, BarLengthMm = 2500, Quantity = 8, MidPointXYMm = new Point2D(2000, 2000) }
            };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items,
                new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { MergeHatIntoTopPlan = true });
            AssertTrue(preview.BbsRows.Count == 2, "Preview should populate BBS rows for included items");
            AssertTrue(preview.TotalEstimatedMassKg > 48 && preview.TotalEstimatedMassKg < 50, $"Unexpected mass: {preview.TotalEstimatedMassKg}");
        }

        private static void TestPL11()
        {
            var grids = new List<KL.SlabRebar.Core.Plans.GridAxisDto>
            {
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V1", Name = "1", IsVertical = true, CoordMm = 0, ExtentMinMm = -1000, ExtentMaxMm = 11000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V2", Name = "2", IsVertical = true, CoordMm = 4000, ExtentMinMm = -1000, ExtentMaxMm = 11000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V3", Name = "3", IsVertical = true, CoordMm = 8000, ExtentMinMm = -1000, ExtentMaxMm = 11000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V4", Name = "4", IsVertical = true, CoordMm = 12000, ExtentMinMm = -1000, ExtentMaxMm = 11000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "HA", Name = "A", IsVertical = false, CoordMm = 0, ExtentMinMm = -1000, ExtentMaxMm = 13000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "HB", Name = "B", IsVertical = false, CoordMm = 5000, ExtentMinMm = -1000, ExtentMaxMm = 13000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "HC", Name = "C", IsVertical = false, CoordMm = 10000, ExtentMinMm = -1000, ExtentMaxMm = 13000 }
            };
            var slab = new BoundingBox2D(-100, -100, 12100, 10100);
            var settings = new KL.SlabRebar.Core.Plans.GridDimensionSettings { AllFourSides = true };
            var chains = KL.SlabRebar.Core.Plans.GridDimensionPlanner.Plan(grids, slab, 50, settings);

            AssertTrue(chains.Count == 8, $"Expected 8 chains, got {chains.Count}");
            var bot1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Bottom && c.Tier == 1);
            AssertTrue(bot1.GridIds.Count == 4 && bot1.GridIds[0] == "V1" && bot1.GridIds[3] == "V4", "Bottom tier 1 should list all 4 vertical grids");
            AssertNear(bot1.StartMm.X, 0, 1e-6, "Bottom tier 1 start X");
            AssertNear(bot1.EndMm.X, 12000, 1e-6, "Bottom tier 1 end X");
            AssertNear(bot1.StartMm.Y, -500, 1e-6, "Bottom tier 1 Y = -100 - 8*50");

            var bot2 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Bottom && c.Tier == 2);
            AssertTrue(bot2.GridIds.Count == 2 && bot2.GridIds[0] == "V1" && bot2.GridIds[1] == "V4", "Bottom tier 2 should be overall");
            AssertNear(bot2.StartMm.Y, -850, 1e-6, "Bottom tier 2 Y = -100 - 15*50");

            var top1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Top && c.Tier == 1);
            AssertNear(top1.StartMm.Y, 10500, 1e-6, "Top tier 1 Y = 10100 + 8*50");
            var left1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Left && c.Tier == 1);
            AssertNear(left1.StartMm.X, -500, 1e-6, "Left tier 1 X = -100 - 8*50");
            var right2 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Right && c.Tier == 2);
            AssertNear(right2.StartMm.X, 12850, 1e-6, "Right tier 2 X = 12100 + 15*50");

            AssertNear(KL.SlabRebar.Core.Plans.GridDimensionPlanner.RequiredCropMarginMm(50, settings), 1350.0, 1e-6, "RequiredCropMarginMm(50)");
        }

        private static void TestPL12()
        {
            var grids = new List<KL.SlabRebar.Core.Plans.GridAxisDto>
            {
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V1", IsVertical = true, CoordMm = 0, ExtentMinMm = 0, ExtentMaxMm = 6000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V2", IsVertical = true, CoordMm = 4000, ExtentMinMm = 0, ExtentMaxMm = 6000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V2DUP", IsVertical = true, CoordMm = 4000.5, ExtentMinMm = 0, ExtentMaxMm = 6000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "VFAR", IsVertical = true, CoordMm = 30000, ExtentMinMm = 0, ExtentMaxMm = 6000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "VOUT", IsVertical = true, CoordMm = 2000, ExtentMinMm = 12000, ExtentMaxMm = 15000 },
                // Only 1 valid horizontal grid -> no horizontal chains
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "H1", IsVertical = false, CoordMm = 0, ExtentMinMm = 0, ExtentMaxMm = 6000 }
            };
            var slab = new BoundingBox2D(0, 0, 5000, 5000);
            var chains = KL.SlabRebar.Core.Plans.GridDimensionPlanner.Plan(grids, slab, 50,
                new KL.SlabRebar.Core.Plans.GridDimensionSettings { AllFourSides = true });

            AssertTrue(chains.Count == 2, $"Expected 2 tier-1 vertical chains (no tier 2, no horizontal), got {chains.Count}");
            AssertTrue(chains.All(c => c.Tier == 1 && c.GridIds.Count == 2), "Only tier-1 with 2 deduplicated grids");
            AssertTrue(chains.All(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Bottom || c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Top), "Vertical grids only");
        }

        private static void TestPL13()
        {
            var grids = new List<KL.SlabRebar.Core.Plans.GridAxisDto>
            {
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V1", IsVertical = true, CoordMm = 0, ExtentMinMm = 0, ExtentMaxMm = 10000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V2", IsVertical = true, CoordMm = 4000, ExtentMinMm = 0, ExtentMaxMm = 10000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "V3", IsVertical = true, CoordMm = 8000, ExtentMinMm = 0, ExtentMaxMm = 10000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "H1", IsVertical = false, CoordMm = 0, ExtentMinMm = 0, ExtentMaxMm = 10000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "H2", IsVertical = false, CoordMm = 5000, ExtentMinMm = 0, ExtentMaxMm = 10000 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "H3", IsVertical = false, CoordMm = 10000, ExtentMinMm = 0, ExtentMaxMm = 10000 }
            };
            var slab = new BoundingBox2D(0, 0, 8000, 10000);
            var chains = KL.SlabRebar.Core.Plans.GridDimensionPlanner.Plan(grids, slab, 50,
                new KL.SlabRebar.Core.Plans.GridDimensionSettings { AllFourSides = false });

            AssertTrue(chains.Count == 4, $"Expected 4 chains (Bottom+Left tiers 1&2), got {chains.Count}");
            AssertTrue(chains.All(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Bottom || c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Left),
                "AllFourSides=false must only generate Bottom and Left chains");
        }

        private static void TestPL14()
        {
            // Mirrors real House_MrsHuyen roof slab where grids 1 (-11079) and 6 (291) sit 1000-1200 mm beyond the rebar-hosting slab.
            var grids = new List<KL.SlabRebar.Core.Plans.GridAxisDto>
            {
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "1", Name = "1", IsVertical = true, CoordMm = -11079, ExtentMinMm = -8473, ExtentMaxMm = -951 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "2", Name = "2", IsVertical = true, CoordMm = -8679, ExtentMinMm = -8473, ExtentMaxMm = -951 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "3", Name = "3", IsVertical = true, CoordMm = -5559, ExtentMinMm = -8473, ExtentMaxMm = -951 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "5", Name = "5", IsVertical = true, CoordMm = -709, ExtentMinMm = -8473, ExtentMaxMm = -951 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "6", Name = "6", IsVertical = true, CoordMm = 291, ExtentMinMm = -8473, ExtentMaxMm = -951 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "A", Name = "A", IsVertical = false, CoordMm = -1503, ExtentMinMm = -12546, ExtentMaxMm = 784 },
                new KL.SlabRebar.Core.Plans.GridAxisDto { Id = "B", Name = "B", IsVertical = false, CoordMm = -6205, ExtentMinMm = -12546, ExtentMaxMm = 784 }
            };
            var slab = new BoundingBox2D(-9879, -6205, -709, -1503);
            var chains = KL.SlabRebar.Core.Plans.GridDimensionPlanner.Plan(grids, slab, 50,
                new KL.SlabRebar.Core.Plans.GridDimensionSettings { AllFourSides = true });

            var bot1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Bottom && c.Tier == 1);
            AssertTrue(bot1.GridIds.Count == 5 && bot1.GridIds[0] == "1" && bot1.GridIds[4] == "6",
                $"Expected all 5 vertical grids [1..6], got [{string.Join(",", bot1.GridIds)}]");
            var left1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Left && c.Tier == 1);
            AssertNear(left1.StartMm.X, -11079 - 400, 1e-6, "Left tier 1 must sit outside Grid 1 (-11079)");
            var right1 = chains.First(c => c.Side == KL.SlabRebar.Core.Plans.GridDimSide.Right && c.Tier == 1);
            AssertNear(right1.StartMm.X, 291 + 400, 1e-6, "Right tier 1 must sit outside Grid 6 (291)");
        }

        private static void TestPL15()
        {
            var floors = new List<KL.SlabRebar.Core.Section.SlabSectionFloorInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput
                {
                    FloorId = "F1",
                    PlanBoundsMm = new BoundingBox2D(-15750, -3700, -1650, 3800), // 14.1m along X, 7.5m along Y
                    BottomZMm = -150,
                    TopZMm = -50
                }
            };
            var grids = new List<KL.SlabRebar.Core.Section.SlabSectionGridInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "G1", Name = "1", StartXYMm = new Point2D(-15750, -5000), EndXYMm = new Point2D(-15750, 5000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "GA", Name = "A", StartXYMm = new Point2D(-17000, 3800), EndXYMm = new Point2D(0, 3800) }
            };
            var axis = KL.SlabRebar.Core.Section.SlabLongSectionPlanner.ComputeLongAxis(floors, grids);
            AssertNear(Math.Abs(axis.RightDirXY.X), 1.0, 1e-4, "Long axis must align with 14.1m X direction");
            AssertNear(axis.RightDirXY.Y, 0.0, 1e-4, "RightDir.Y == 0");
            // Right-handed ViewDir = (Right.Y, -Right.X) = (0, -1)
            AssertNear(axis.ViewDirXY.X, 0.0, 1e-4, "ViewDir.X == 0");
            AssertNear(axis.ViewDirXY.Y, -1.0, 1e-4, "ViewDir.Y == -1");
        }

        private static void TestPL16()
        {
            // Mirrors Mr.Khoa ground-floor stepped slabs: [-650..-550] -> [-150..-50] (+500mm step) -> [-250..-150] (-100mm step)
            var floors = new List<KL.SlabRebar.Core.Section.SlabSectionFloorInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F1", PlanBoundsMm = new BoundingBox2D(-7479, -3700, -3479, 3800), BottomZMm = -650, TopZMm = -550 },
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F2", PlanBoundsMm = new BoundingBox2D(-3479, -3700, 5821, 3800), BottomZMm = -150, TopZMm = -50 },
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F3", PlanBoundsMm = new BoundingBox2D(5821, -3700, 7521, 3800), BottomZMm = -250, TopZMm = -150 }
            };
            var plan = KL.SlabRebar.Core.Section.SlabLongSectionPlanner.BuildMasterPlan(
                floors, null, null, null, new KL.SlabRebar.Core.Section.SlabLongSectionPlanOptions { ViewScale = 50 });

            AssertTrue(plan.Segments.Count == 3, $"Expected 3 cut segments, got {plan.Segments.Count}");
            AssertTrue(plan.StepDims.Count == 3, $"Expected 1 outer thickness + 2 step transitions, got {plan.StepDims.Count}");
            var transitions = plan.StepDims.Where(d => d.IsStepTransition).ToList();
            AssertTrue(transitions.Count == 2, "Expected 2 step-transition vertical dim chains");
            AssertNear(transitions[0].StepDeltaMm, 500.0, 1e-6, "+500mm step transition");
            AssertTrue(transitions[0].ElevationsVMm.Count == 4, "4 distinct elevations at 500mm step (-650,-550,-150,-50)");
            AssertNear(transitions[1].StepDeltaMm, -100.0, 1e-6, "-100mm step transition");
            AssertTrue(transitions[1].ElevationsVMm.Count == 3, "Coplanar -150mm face deduplicated -> 3 distinct elevations (-250,-150,-50)");
        }

        private static void TestPL17()
        {
            var floors = new List<KL.SlabRebar.Core.Section.SlabSectionFloorInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F1", PlanBoundsMm = new BoundingBox2D(0, 0, 4000, 5000), BottomZMm = -550, TopZMm = -450 },
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F2", PlanBoundsMm = new BoundingBox2D(4000, 0, 12000, 5000), BottomZMm = -100, TopZMm = 0 }
            };
            var grids = new List<KL.SlabRebar.Core.Section.SlabSectionGridInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "1", Name = "1", StartXYMm = new Point2D(0, -1000), EndXYMm = new Point2D(0, 6000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "2", Name = "2", StartXYMm = new Point2D(4000, -1000), EndXYMm = new Point2D(4000, 6000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "3", Name = "3", StartXYMm = new Point2D(8000, -1000), EndXYMm = new Point2D(8000, 6000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "4", Name = "4", StartXYMm = new Point2D(12000, -1000), EndXYMm = new Point2D(12000, 6000) },
                // Parallel grid along X must be excluded from section grid dims
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "A", Name = "A", StartXYMm = new Point2D(-1000, 0), EndXYMm = new Point2D(13000, 0) }
            };
            var plan = KL.SlabRebar.Core.Section.SlabLongSectionPlanner.BuildMasterPlan(
                floors, grids, null, null,
                new KL.SlabRebar.Core.Section.SlabLongSectionPlanOptions { ViewScale = 50, GridDimensionsBothTopAndBottom = true });

            AssertTrue(plan.Grids.Count == 4, $"Expected 4 perpendicular grids, got {plan.Grids.Count}");
            AssertTrue(plan.GridDimChains.Count == 4, $"Expected 4 chains (2 bottom + 2 top), got {plan.GridDimChains.Count}");
            AssertTrue(plan.SpotElevations.Count == 2, $"Expected 2 spot elevations (1 per stepped level), got {plan.SpotElevations.Count}");
            AssertTrue(plan.SpotElevations[0].FormattedMeters == "-0.450" && plan.SpotElevations[1].FormattedMeters == "±0.000",
                "Spot elevation meter formatting must match Revit architectural elevation labels");
        }

        private static void TestPL18()
        {
            var floors = new List<KL.SlabRebar.Core.Section.SlabSectionFloorInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionFloorInput { FloorId = "F1", PlanBoundsMm = new BoundingBox2D(0, 0, 10000, 5000), BottomZMm = -120, TopZMm = 0 }
            };
            var grids = new List<KL.SlabRebar.Core.Section.SlabSectionGridInput>
            {
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "1", Name = "1", StartXYMm = new Point2D(0, -1000), EndXYMm = new Point2D(0, 6000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "2", Name = "2", StartXYMm = new Point2D(5000, -1000), EndXYMm = new Point2D(5000, 6000) },
                new KL.SlabRebar.Core.Section.SlabSectionGridInput { Id = "3", Name = "3", StartXYMm = new Point2D(10000, -1000), EndXYMm = new Point2D(10000, 6000) }
            };
            // Origin U=0 is at X=5000, so slab spans U in [-5000 .. +5000], Grid 2 is at U=0!
            var rebars = new List<KL.SlabRebar.Core.Section.SlabSectionRebarCandidate>
            {
                new KL.SlabRebar.Core.Section.SlabSectionRebarCandidate { RebarId = "T_LONG", HostFloorId = "F1", IsLongitudinalInView = true, DiameterMm = 10, SpacingMm = 150, Quantity = 32, MinUMm = -4950, MaxUMm = 4950, MinVMm = -30, MaxVMm = -20 },
                new KL.SlabRebar.Core.Section.SlabSectionRebarCandidate { RebarId = "T_DOTS", HostFloorId = "F1", IsLongitudinalInView = false, DiameterMm = 10, SpacingMm = 200, Quantity = 50, MinUMm = -4900, MaxUMm = 4900, MinVMm = -40, MaxVMm = -30 },
                new KL.SlabRebar.Core.Section.SlabSectionRebarCandidate { RebarId = "B_LONG", HostFloorId = "F1", IsLongitudinalInView = true, DiameterMm = 10, SpacingMm = 150, Quantity = 32, MinUMm = -4950, MaxUMm = 4950, MinVMm = -100, MaxVMm = -90 },
                // Duplicate bottom longitudinal bar set in same zone must be deduplicated
                new KL.SlabRebar.Core.Section.SlabSectionRebarCandidate { RebarId = "B_LONG_DUP", HostFloorId = "F1", IsLongitudinalInView = true, DiameterMm = 10, SpacingMm = 150, Quantity = 32, MinUMm = -4950, MaxUMm = 4950, MinVMm = -100, MaxVMm = -90 }
            };
            var plan = KL.SlabRebar.Core.Section.SlabLongSectionPlanner.BuildMasterPlan(
                floors, grids, null, rebars,
                new KL.SlabRebar.Core.Section.SlabLongSectionPlanOptions { ViewScale = 50, LeaderHorizontalPaperMm = 10.0 });

            AssertTrue(plan.RebarTags.Count == 3, $"Expected 3 deduplicated rebar tags, got {plan.RebarTags.Count}");
            var clearPlan = KL.SlabRebar.Core.Section.SlabLongSectionPlanner.BuildMasterPlan(
                floors, null, null, rebars,
                new KL.SlabRebar.Core.Section.SlabLongSectionPlanOptions { ViewScale = 50 });
            var topMain = clearPlan.RebarTags.Single(t => t.Role == KL.SlabRebar.Core.Section.SlabSectionRebarRole.TopMainLongitudinal);
            var topTransverse = clearPlan.RebarTags.Single(t => t.Role == KL.SlabRebar.Core.Section.SlabSectionRebarRole.TopTransverseDistribution);
            var bottomMain = clearPlan.RebarTags.Single(t => t.Role == KL.SlabRebar.Core.Section.SlabSectionRebarRole.BottomMainLongitudinal);
            AssertNear(topMain.AnchorUMm, 0.0, 1e-6,
                "Top-main tag must use beam Rule 4 (section midpoint)");
            AssertNear(bottomMain.AnchorUMm, -5000.0 + 10000.0 / 3.0, 1e-6,
                "Bottom-main tag must use beam Rule 5 (one-third section span)");
            AssertNear(topMain.HeadVMm, 16.0 * 50.0, 1e-6,
                "Top-main tag rail must use the beam 16mm paper offset");
            AssertNear(topTransverse.HeadVMm, (10.0 + 5.5) * 50.0, 1e-6,
                "Secondary top tag rail must use the beam 10mm offset plus one 5.5mm rail");
            AssertNear(bottomMain.HeadVMm, -120.0 - 10.0 * 50.0, 1e-6,
                "Bottom-main tag rail must use the beam 10mm paper offset");
            var blockedTopMain = plan.RebarTags.Single(t => t.Role == KL.SlabRebar.Core.Section.SlabSectionRebarRole.TopMainLongitudinal);
            AssertTrue(Math.Abs(blockedTopMain.AnchorUMm) >= 499.0,
                $"Tag anchor {blockedTopMain.AnchorUMm} must keep >=10mm paper clearance from Grid 2 at U=0");
            foreach (var t in plan.RebarTags)
            {
                // Exact 90-degree L-leader check: ElbowU == AnchorU, ElbowV == HeadV, |HeadU - AnchorU| == 10 * 50 = 500mm
                AssertNear(t.ElbowUMm, t.AnchorUMm, 1e-6, "L-leader vertical leg must have ElbowU == AnchorU");
                AssertNear(t.ElbowVMm, t.HeadVMm, 1e-6, "L-leader horizontal leg must have ElbowV == HeadV");
                AssertNear(Math.Abs(t.HeadUMm - t.AnchorUMm), 500.0, 1e-6, "Horizontal leg must equal 10 * ViewScale (500mm)");
                // Must dodge Grid 2 at U = 0 (+-500mm)
                AssertTrue(Math.Abs(t.AnchorUMm - 0.0) >= 499.0, $"Tag anchor {t.AnchorUMm} must keep >=10mm paper clearance from Grid 2 at U=0");
            }
        }

        private static void TestPL19()
        {
            var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
            {
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "B1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 25, DiameterMm = 10, SpacingMm = 200, Quantity = 12, MidPointXYMm = new Point2D(2000, 2000) },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "T1", LevelUniqueId = "L1", LevelName = "Lầu 1", SlabBottomZMm = 0, SlabThicknessMm = 120, BarCenterZMm = 95, DiameterMm = 10, SpacingMm = 200, Quantity = 12, MidPointXYMm = new Point2D(2000, 2000) },
                new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem { ElementUniqueId = "B2", LevelUniqueId = "L2", LevelName = "Lầu 2", SlabBottomZMm = 3600, SlabThicknessMm = 120, BarCenterZMm = 3625, DiameterMm = 10, SpacingMm = 200, Quantity = 12, MidPointXYMm = new Point2D(2000, 2000) }
            };
            var existingKeys = new HashSet<string> { "L1|Bottom" };
            var opt = new KL.SlabRebar.Core.Plans.SlabRebarPlansOptions { UpdateExistingOnly = true };
            var preview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items, opt, existingKeys);
            AssertTrue(preview.Views.Count == 1 && preview.Views[0].OwnershipKey == "L1|Bottom" && preview.Views[0].WillUpdateExisting,
                "UpdateExistingOnly must include only existing managed views without creating L1|Top or L2|Bottom");

            var emptyPreview = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder().BuildPreview(items, opt, new HashSet<string>());
            AssertTrue(emptyPreview.Views.Count == 0 && emptyPreview.Diagnostics.Any(d => d.Code == "PLANS_NO_EXISTING_VIEWS"),
                "UpdateExistingOnly with no existing views must return 0 views and PLANS_NO_EXISTING_VIEWS diagnostic");
        }
    }
}

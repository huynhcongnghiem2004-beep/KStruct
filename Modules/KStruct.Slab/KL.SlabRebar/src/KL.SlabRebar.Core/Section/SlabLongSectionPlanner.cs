using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Section
{
    public sealed class SlabSectionFloorInput
    {
        public string FloorId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public BoundingBox2D PlanBoundsMm { get; set; }
        public List<Point2D> PolygonVerticesMm { get; set; } = new List<Point2D>();
        public double BottomZMm { get; set; }
        public double TopZMm { get; set; }
    }

    public sealed class SlabSectionGridInput
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public Point2D StartXYMm { get; set; }
        public Point2D EndXYMm { get; set; }
    }

    public sealed class SlabSectionSupportInterval
    {
        public string ElementId { get; set; } = string.Empty;
        public double MinUMm { get; set; }
        public double MaxUMm { get; set; }
        public double BottomVMm { get; set; }
        public double TopVMm { get; set; }
        public bool IsBeam { get; set; }
    }

    public sealed class SlabLongSectionAxis
    {
        public Point2D OriginXYMm { get; set; }
        /// <summary>Unit 2D vector in plan corresponding to View.RightDirection (BasisX).</summary>
        public Vector2D RightDirXY { get; set; }
        /// <summary>Unit 2D vector in plan corresponding to View.ViewDirection (BasisZ = BasisX x WorldUp).</summary>
        public Vector2D ViewDirXY { get; set; }
        public double MinUMm { get; set; }
        public double MaxUMm { get; set; }
        public double MinVMm { get; set; }
        public double MaxVMm { get; set; }
        public double CutDepthMm { get; set; } = 300.0;

        public double ProjectU(Point2D worldXYMm)
        {
            var d = worldXYMm - OriginXYMm;
            return d.X * RightDirXY.X + d.Y * RightDirXY.Y;
        }

        public double ProjectDepth(Point2D worldXYMm)
        {
            var d = worldXYMm - OriginXYMm;
            return d.X * ViewDirXY.X + d.Y * ViewDirXY.Y;
        }

        public Point2D ToWorldXY(double uMm, double depthAlongViewDirMm = 0.0)
        {
            return new Point2D(
                OriginXYMm.X + RightDirXY.X * uMm + ViewDirXY.X * depthAlongViewDirMm,
                OriginXYMm.Y + RightDirXY.Y * uMm + ViewDirXY.Y * depthAlongViewDirMm);
        }
    }

    public sealed class SlabSectionSegmentDto
    {
        public string FloorId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public double MinUMm { get; set; }
        public double MaxUMm { get; set; }
        public double BottomVMm { get; set; }
        public double TopVMm { get; set; }
        public double ThicknessMm => Math.Max(0.0, TopVMm - BottomVMm);
    }

    public sealed class SlabSectionGridAxisDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public double CoordUMm { get; set; }
    }

    public sealed class SlabSectionGridDimChainPlan
    {
        public bool IsTop { get; set; }
        /// <summary>1 = span-by-span, 2 = overall.</summary>
        public int Tier { get; set; }
        public List<string> GridIds { get; set; } = new List<string>();
        public List<string> GridNames { get; set; } = new List<string>();
        public double StartUMm { get; set; }
        public double EndUMm { get; set; }
        public double LineVMm { get; set; }
    }

    public sealed class SlabStepDimPlan
    {
        public bool IsStepTransition { get; set; }
        public string LeftFloorId { get; set; } = string.Empty;
        public string RightFloorId { get; set; } = string.Empty;
        public double TransitionUMm { get; set; }
        public double DimLineUMm { get; set; }
        /// <summary>Sorted ascending distinct elevation references (mm) in the vertical chain.</summary>
        public List<double> ElevationsVMm { get; set; } = new List<double>();
        public double StepDeltaMm { get; set; }
    }

    public sealed class SlabSpotElevationPlan
    {
        public string FloorId { get; set; } = string.Empty;
        public double AtUMm { get; set; }
        public double TopVMm { get; set; }
        public double BendUMm { get; set; }
        public double BendVMm { get; set; }
        public double EndUMm { get; set; }
        public string FormattedMeters => FormatElevationMeters(TopVMm);

        public static string FormatElevationMeters(double elevMm)
        {
            if (Math.Abs(elevMm) < 0.5) return "±0.000";
            double m = elevMm / 1000.0;
            return (m > 0 ? "+" : "") + m.ToString("0.000", CultureInfo.InvariantCulture);
        }
    }

    public enum SlabSectionRebarRole
    {
        TopMainLongitudinal = 0,
        TopExtraSupport = 1,
        TopTransverseDistribution = 2,
        BottomMainLongitudinal = 3,
        BottomTransverseDistribution = 4
    }

    public sealed class SlabSectionRebarCandidate
    {
        public string RebarId { get; set; } = string.Empty;
        public string HostFloorId { get; set; } = string.Empty;
        public bool IsLongitudinalInView { get; set; }
        public bool IsHatOrTopExtra { get; set; }
        public string ExplicitLayerText { get; set; } = string.Empty;
        public double DiameterMm { get; set; }
        public double? SpacingMm { get; set; }
        public int Quantity { get; set; } = 1;
        public string RebarNumber { get; set; } = string.Empty;
        public double MinUMm { get; set; }
        public double MaxUMm { get; set; }
        public double MinVMm { get; set; }
        public double MaxVMm { get; set; }
    }

    public sealed class SlabSectionRebarTagPlan
    {
        public string GroupKey { get; set; } = string.Empty;
        public string TargetRebarId { get; set; } = string.Empty;
        public List<string> CoveredRebarIds { get; set; } = new List<string>();
        public SlabSectionRebarRole Role { get; set; }
        public bool PlaceAbove { get; set; }
        /// <summary>-1 = Left (_T_), +1 = Right (_P_).</summary>
        public int Side { get; set; } = 1;
        public int RailIndex { get; set; }
        public double SectionMinUMm { get; set; }
        public double SectionMaxUMm { get; set; }
        public double AnchorUMm { get; set; }
        public double AnchorVMm { get; set; }
        public double ElbowUMm { get; set; }
        public double ElbowVMm { get; set; }
        public double HeadUMm { get; set; }
        public double HeadVMm { get; set; }
        public string PreviewLabel { get; set; } = string.Empty;
    }

    public sealed class SlabLongSectionPlanOptions
    {
        public int ViewScale { get; set; } = 50;
        public bool FlipDirection { get; set; }
        public double PerpendicularOffsetMm { get; set; }
        public double CutDepthMm { get; set; } = 300.0;
        public bool CreateGridDimensions { get; set; } = true;
        public bool GridDimensionsBothTopAndBottom { get; set; } = true;
        public bool CreateStepDimensions { get; set; } = true;
        public bool CreateSpotElevations { get; set; } = true;
        public bool CreateRebarTags { get; set; } = true;
        public double GridCaptureToleranceMm { get; set; } = 6000.0;
        public double LeaderHorizontalPaperMm { get; set; } = 10.0;
    }

    public sealed class SlabLongSectionMasterPlan
    {
        public SlabLongSectionAxis Axis { get; set; }
        public List<SlabSectionSegmentDto> Segments { get; set; } = new List<SlabSectionSegmentDto>();
        public List<SlabSectionGridAxisDto> Grids { get; set; } = new List<SlabSectionGridAxisDto>();
        public List<SlabSectionSupportInterval> Supports { get; set; } = new List<SlabSectionSupportInterval>();
        public List<SlabSectionGridDimChainPlan> GridDimChains { get; set; } = new List<SlabSectionGridDimChainPlan>();
        public List<SlabStepDimPlan> StepDims { get; set; } = new List<SlabStepDimPlan>();
        public List<SlabSpotElevationPlan> SpotElevations { get; set; } = new List<SlabSpotElevationPlan>();
        public List<SlabSectionRebarTagPlan> RebarTags { get; set; } = new List<SlabSectionRebarTagPlan>();
        public double RecommendedCropMinUMm { get; set; }
        public double RecommendedCropMaxUMm { get; set; }
        public double RecommendedCropMinVMm { get; set; }
        public double RecommendedCropMaxVMm { get; set; }
    }

    /// <summary>
    /// Pure, Revit-independent geometric & annotation planner for longitudinal slab Detail sections.
    /// Computes long-edge cut axis, stepped slab profile, 2-tier grid dimensions, step-change vertical
    /// dimensions, top-surface spot elevations, and 90-degree L-leader rebar tags following the
    /// longitudinal beam tagging standard.
    /// </summary>
    public static class SlabLongSectionPlanner
    {
        public static SlabLongSectionAxis ComputeLongAxis(
            IReadOnlyList<SlabSectionFloorInput> floors,
            IReadOnlyList<SlabSectionGridInput> grids = null,
            bool flipDirection = false,
            double perpendicularOffsetMm = 0.0,
            double cutDepthMm = 300.0)
        {
            if (floors == null || floors.Count == 0)
                throw new ArgumentException("At least one floor is required to compute the slab long axis.", nameof(floors));

            var pts = new List<Point2D>();
            double minZ = double.MaxValue, maxZ = double.MinValue;

            foreach (var f in floors)
            {
                if (f == null) continue;
                minZ = Math.Min(minZ, f.BottomZMm);
                maxZ = Math.Max(maxZ, f.TopZMm);
                if (f.PolygonVerticesMm != null && f.PolygonVerticesMm.Count >= 3)
                {
                    pts.AddRange(f.PolygonVerticesMm);
                }
                else
                {
                    var b = f.PlanBoundsMm;
                    pts.Add(new Point2D(b.MinX, b.MinY));
                    pts.Add(new Point2D(b.MaxX, b.MinY));
                    pts.Add(new Point2D(b.MaxX, b.MaxY));
                    pts.Add(new Point2D(b.MinX, b.MaxY));
                }
            }

            if (pts.Count == 0)
                throw new InvalidOperationException("Selected floors have no valid plan geometry.");

            var gridDirs = new List<Vector2D>();
            if (grids != null)
            {
                foreach (var g in grids)
                {
                    if (g == null) continue;
                    var v = g.EndXYMm - g.StartXYMm;
                    if (v.Length > 100.0)
                    {
                        var u = v.Normalize();
                        gridDirs.Add(u);
                        gridDirs.Add(u.PerpLeft());
                    }
                }
            }

            // When project grids exist, strictly align the section plane with the dominant grid system
            // so perpendicular grids intersect the Revit ViewSection at an exact 90.000° angle (required by Revit to display & dimension Grids in sections).
            var candidateDirs = new List<Vector2D>();
            if (gridDirs.Count > 0)
            {
                candidateDirs.AddRange(gridDirs);
            }
            else
            {
                candidateDirs.Add(new Vector2D(1.0, 0.0));
                candidateDirs.Add(new Vector2D(0.0, 1.0));
                for (int i = 0; i < pts.Count; i++)
                {
                    var edge = pts[(i + 1) % pts.Count] - pts[i];
                    if (edge.Length > 200.0)
                        candidateDirs.Add(edge.Normalize());
                }
            }

            // Pick direction maximizing projected length (breaking ties in favor of orthogonal/grid axes).
            Vector2D bestDir = new Vector2D(1.0, 0.0);
            double bestSpan = -1.0;

            foreach (var rawDir in candidateDirs)
            {
                var dir = CanonicalizeReadingDir(rawDir);
                double minProj = double.MaxValue, maxProj = double.MinValue;
                foreach (var p in pts)
                {
                    double pr = p.X * dir.X + p.Y * dir.Y;
                    if (pr < minProj) minProj = pr;
                    if (pr > maxProj) maxProj = pr;
                }
                double span = maxProj - minProj;
                // Slight 1.5% preference for orthogonal/grid-aligned axes over diagonal bounding diagonals
                bool isOrtho = Math.Abs(dir.X) > 0.999 || Math.Abs(dir.Y) > 0.999;
                double score = isOrtho ? span * 1.02 : span;
                if (score > bestSpan)
                {
                    bestSpan = score;
                    bestDir = dir;
                }
            }

            if (flipDirection)
                bestDir = bestDir.Negate();

            // In Revit ViewSection: BasisX = RightDir, BasisY = WorldUp (0,0,1),
            // so BasisZ (ViewDirection, pointing toward viewer) = BasisX x BasisY = (RightDir.Y, -RightDir.X, 0).
            var viewDir = new Vector2D(bestDir.Y, -bestDir.X);

            // Compute bounding box in (bestDir, viewDir) frame so Origin sits at the transverse center of the slab group.
            double uMin = double.MaxValue, uMax = double.MinValue;
            double wMin = double.MaxValue, wMax = double.MinValue;
            foreach (var p in pts)
            {
                double u = p.X * bestDir.X + p.Y * bestDir.Y;
                double w = p.X * viewDir.X + p.Y * viewDir.Y;
                if (u < uMin) uMin = u;
                if (u > uMax) uMax = u;
                if (w < wMin) wMin = w;
                if (w > wMax) wMax = w;
            }

            double uMid = (uMin + uMax) * 0.5;
            double wCut = (wMin + wMax) * 0.5 + perpendicularOffsetMm;

            // Place Origin slightly in front of the cut center (+CutDepth/2 along ViewDir)
            // so Revit's section box [Min.Z = -CutDepth .. Max.Z = 0] straddles wCut symmetrically!
            double safeDepth = Math.Max(100.0, cutDepthMm);
            var cutCenterXY = new Point2D(
                bestDir.X * uMid + viewDir.X * wCut,
                bestDir.Y * uMid + viewDir.Y * wCut);

            return new SlabLongSectionAxis
            {
                OriginXYMm = cutCenterXY,
                RightDirXY = bestDir,
                ViewDirXY = viewDir,
                MinUMm = uMin - uMid,
                MaxUMm = uMax - uMid,
                MinVMm = minZ < maxZ ? minZ : 0.0,
                MaxVMm = minZ < maxZ ? maxZ : 150.0,
                CutDepthMm = safeDepth
            };
        }

        public static SlabLongSectionMasterPlan BuildMasterPlan(
            IReadOnlyList<SlabSectionFloorInput> floors,
            IReadOnlyList<SlabSectionGridInput> grids,
            IReadOnlyList<SlabSectionSupportInterval> supports,
            IReadOnlyList<SlabSectionRebarCandidate> rebars,
            SlabLongSectionPlanOptions options)
        {
            var opts = options ?? new SlabLongSectionPlanOptions();
            int scale = Math.Max(1, opts.ViewScale);
            var axis = ComputeLongAxis(floors, grids, opts.FlipDirection, opts.PerpendicularOffsetMm, opts.CutDepthMm);

            var plan = new SlabLongSectionMasterPlan
            {
                Axis = axis,
                Supports = supports != null ? supports.Where(s => s != null).OrderBy(s => s.MinUMm).ToList() : new List<SlabSectionSupportInterval>()
            };

            // 1. Build projected slab segments cut by (or nearest to) the section plane.
            plan.Segments = BuildCutSegments(floors, axis);
            if (plan.Segments.Count == 0)
            {
                // Fallback: include all selected floors projected along U even if offset moved past one panel
                plan.Segments = BuildProjectedSegmentsUnfiltered(floors, axis);
            }

            double segMinU = plan.Segments.Count > 0 ? plan.Segments.Min(s => s.MinUMm) : axis.MinUMm;
            double segMaxU = plan.Segments.Count > 0 ? plan.Segments.Max(s => s.MaxUMm) : axis.MaxUMm;
            double segMinV = plan.Segments.Count > 0 ? plan.Segments.Min(s => s.BottomVMm) : axis.MinVMm;
            double segMaxV = plan.Segments.Count > 0 ? plan.Segments.Max(s => s.TopVMm) : axis.MaxVMm;
            if (plan.Supports.Count > 0)
                segMinV = Math.Min(segMinV, plan.Supports.Min(s => s.BottomVMm));

            // 2. Collect perpendicular grids in section U coordinates.
            plan.Grids = FilterPerpendicularGrids(grids, axis, segMinU, segMaxU, opts.GridCaptureToleranceMm);

            // 3. Plan step-change & thickness vertical dimensions ("Dim giật cấp sàn thay đổi").
            if (opts.CreateStepDimensions && plan.Segments.Count > 0)
            {
                plan.StepDims = PlanStepDimensions(plan.Segments, plan.Supports, scale);
            }

            // 4. Plan top-surface Spot Elevations ("Có cao độ") on each distinct slab top elevation run.
            if (opts.CreateSpotElevations && plan.Segments.Count > 0)
            {
                plan.SpotElevations = PlanSpotElevations(plan.Segments, plan.Grids, plan.StepDims, scale);
            }

            // 5. Plan rebar tags following the longitudinal beam L-leader standard.
            if (opts.CreateRebarTags && rebars != null && rebars.Count > 0)
            {
                plan.RebarTags = PlanRebarTags(
                    rebars,
                    plan.Segments,
                    plan.Grids,
                    plan.Supports,
                    plan.StepDims,
                    plan.SpotElevations,
                    scale,
                    opts.LeaderHorizontalPaperMm);
            }

            // 6. Plan 2-tier Grid dimensions ("Dim 2 lớp từ trục qua trục, trục tổng") cleanly outside rebar tag rails!
            double topContentMaxV = segMaxV;
            double botContentMinV = segMinV;
            if (plan.SpotElevations.Count > 0)
                topContentMaxV = Math.Max(topContentMaxV, plan.SpotElevations.Max(s => s.BendVMm) + 4.0 * scale);
            foreach (var t in plan.RebarTags)
            {
                if (t.PlaceAbove)
                    topContentMaxV = Math.Max(topContentMaxV, t.HeadVMm + 4.5 * scale);
                else
                    botContentMinV = Math.Min(botContentMinV, t.HeadVMm - 4.5 * scale);
            }

            if (opts.CreateGridDimensions && plan.Grids.Count >= 2)
            {
                plan.GridDimChains = PlanGridDimensions(
                    plan.Grids,
                    topContentMaxV,
                    botContentMinV,
                    scale,
                    opts.GridDimensionsBothTopAndBottom);
            }

            // 7. Recommended crop bounds in section (U, V) mm.
            double anchorMinU = segMinU;
            double anchorMaxU = segMaxU;
            if (plan.Grids.Count > 0)
            {
                anchorMinU = Math.Min(anchorMinU, plan.Grids.First().CoordUMm);
                anchorMaxU = Math.Max(anchorMaxU, plan.Grids.Last().CoordUMm);
            }
            if (plan.StepDims.Count > 0)
            {
                anchorMinU = Math.Min(anchorMinU, plan.StepDims.Min(d => d.DimLineUMm));
                anchorMaxU = Math.Max(anchorMaxU, plan.StepDims.Max(d => d.DimLineUMm));
            }

            double minCropV = botContentMinV;
            double maxCropV = topContentMaxV;
            if (plan.GridDimChains.Count > 0)
            {
                minCropV = Math.Min(minCropV, plan.GridDimChains.Min(c => c.LineVMm));
                maxCropV = Math.Max(maxCropV, plan.GridDimChains.Max(c => c.LineVMm));
            }

            double sidePadMm = 18.0 * scale;
            double vertPadMm = 14.0 * scale;
            plan.RecommendedCropMinUMm = anchorMinU - sidePadMm;
            plan.RecommendedCropMaxUMm = anchorMaxU + sidePadMm;
            plan.RecommendedCropMinVMm = minCropV - vertPadMm;
            plan.RecommendedCropMaxVMm = maxCropV + vertPadMm;

            return plan;
        }

        public static List<SlabSectionSegmentDto> BuildCutSegments(
            IReadOnlyList<SlabSectionFloorInput> floors,
            SlabLongSectionAxis axis)
        {
            var result = new List<SlabSectionSegmentDto>();
            if (floors == null || axis == null) return result;
            double halfDepth = Math.Max(50.0, axis.CutDepthMm * 0.5);

            foreach (var f in floors)
            {
                if (f == null) continue;
                var pts = (f.PolygonVerticesMm != null && f.PolygonVerticesMm.Count >= 3)
                    ? f.PolygonVerticesMm
                    : new List<Point2D>
                    {
                        new Point2D(f.PlanBoundsMm.MinX, f.PlanBoundsMm.MinY),
                        new Point2D(f.PlanBoundsMm.MaxX, f.PlanBoundsMm.MinY),
                        new Point2D(f.PlanBoundsMm.MaxX, f.PlanBoundsMm.MaxY),
                        new Point2D(f.PlanBoundsMm.MinX, f.PlanBoundsMm.MaxY)
                    };

                double minD = double.MaxValue, maxD = double.MinValue;
                double minU = double.MaxValue, maxU = double.MinValue;
                foreach (var p in pts)
                {
                    double d = axis.ProjectDepth(p);
                    double u = axis.ProjectU(p);
                    if (d < minD) minD = d;
                    if (d > maxD) maxD = d;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                }

                // Floor must intersect the section depth slice [-halfDepth, +halfDepth]
                if (maxD < -halfDepth || minD > halfDepth)
                    continue;

                // Refine U interval by polygon intersection with depth == 0 line when polygon is non-trivial
                if (TryClipPolygonWithCutLine(pts, axis, out double clipMinU, out double clipMaxU) &&
                    clipMaxU - clipMinU >= 100.0)
                {
                    minU = clipMinU;
                    maxU = clipMaxU;
                }

                if (maxU - minU < 50.0) continue;

                result.Add(new SlabSectionSegmentDto
                {
                    FloorId = f.FloorId,
                    Name = f.Name,
                    MinUMm = minU,
                    MaxUMm = maxU,
                    BottomVMm = f.BottomZMm,
                    TopVMm = f.TopZMm
                });
            }

            return result.OrderBy(s => s.MinUMm).ThenBy(s => s.MaxUMm).ToList();
        }

        private static List<SlabSectionSegmentDto> BuildProjectedSegmentsUnfiltered(
            IReadOnlyList<SlabSectionFloorInput> floors,
            SlabLongSectionAxis axis)
        {
            var result = new List<SlabSectionSegmentDto>();
            foreach (var f in floors)
            {
                if (f == null) continue;
                var b = f.PlanBoundsMm;
                var corners = new[]
                {
                    new Point2D(b.MinX, b.MinY),
                    new Point2D(b.MaxX, b.MinY),
                    new Point2D(b.MaxX, b.MaxY),
                    new Point2D(b.MinX, b.MaxY)
                };
                double minU = corners.Min(c => axis.ProjectU(c));
                double maxU = corners.Max(c => axis.ProjectU(c));
                if (maxU - minU < 50.0) continue;
                result.Add(new SlabSectionSegmentDto
                {
                    FloorId = f.FloorId,
                    Name = f.Name,
                    MinUMm = minU,
                    MaxUMm = maxU,
                    BottomVMm = f.BottomZMm,
                    TopVMm = f.TopZMm
                });
            }
            return result.OrderBy(s => s.MinUMm).ThenBy(s => s.MaxUMm).ToList();
        }

        public static List<SlabSectionGridAxisDto> FilterPerpendicularGrids(
            IReadOnlyList<SlabSectionGridInput> grids,
            SlabLongSectionAxis axis,
            double slabMinUMm,
            double slabMaxUMm,
            double captureToleranceMm = 6000.0)
        {
            var list = new List<SlabSectionGridAxisDto>();
            if (grids == null || axis == null) return list;
            double tol = Math.Max(0.0, captureToleranceMm);

            foreach (var g in grids)
            {
                if (g == null) continue;
                var seg = g.EndXYMm - g.StartXYMm;
                if (seg.Length < 100.0) continue;
                var dir = seg.Normalize();

                // Grid line in plan must be roughly perpendicular to RightDir (parallel to ViewDir)
                double dotRight = Math.Abs(dir.X * axis.RightDirXY.X + dir.Y * axis.RightDirXY.Y);
                if (dotRight > 0.20) continue;

                double d0 = axis.ProjectDepth(g.StartXYMm);
                double d1 = axis.ProjectDepth(g.EndXYMm);
                if (Math.Max(d0, d1) < -tol || Math.Min(d0, d1) > tol)
                    continue;

                double uMid = 0.5 * (axis.ProjectU(g.StartXYMm) + axis.ProjectU(g.EndXYMm));
                if (uMid < slabMinUMm - tol || uMid > slabMaxUMm + tol)
                    continue;

                list.Add(new SlabSectionGridAxisDto
                {
                    Id = g.Id,
                    Name = g.Name ?? string.Empty,
                    CoordUMm = uMid
                });
            }

            list.Sort((a, b) => a.CoordUMm.CompareTo(b.CoordUMm));
            var deduped = new List<SlabSectionGridAxisDto>();
            foreach (var g in list)
            {
                if (deduped.Count == 0 || Math.Abs(g.CoordUMm - deduped[deduped.Count - 1].CoordUMm) > 1.0)
                    deduped.Add(g);
            }
            return deduped;
        }

        public static List<SlabSectionGridDimChainPlan> PlanGridDimensions(
            IReadOnlyList<SlabSectionGridAxisDto> grids,
            double topContentMaxVMm,
            double bottomContentMinVMm,
            int scale,
            bool bothTopAndBottom)
        {
            var chains = new List<SlabSectionGridDimChainPlan>();
            if (grids == null || grids.Count < 2) return chains;

            int safeScale = Math.Max(1, scale);
            double off1 = 7.0 * safeScale;
            double tierGap = 6.0 * safeScale;

            double u0 = grids.First().CoordUMm;
            double u1 = grids.Last().CoordUMm;
            var allIds = grids.Select(g => g.Id).ToList();
            var allNames = grids.Select(g => g.Name).ToList();
            var overallIds = new List<string> { grids.First().Id, grids.Last().Id };
            var overallNames = new List<string> { grids.First().Name, grids.Last().Name };

            // Bottom 2-tier chains (always)
            chains.Add(new SlabSectionGridDimChainPlan
            {
                IsTop = false,
                Tier = 1,
                GridIds = new List<string>(allIds),
                GridNames = new List<string>(allNames),
                StartUMm = u0,
                EndUMm = u1,
                LineVMm = bottomContentMinVMm - off1
            });
            if (grids.Count >= 3)
            {
                chains.Add(new SlabSectionGridDimChainPlan
                {
                    IsTop = false,
                    Tier = 2,
                    GridIds = new List<string>(overallIds),
                    GridNames = new List<string>(overallNames),
                    StartUMm = u0,
                    EndUMm = u1,
                    LineVMm = bottomContentMinVMm - off1 - tierGap
                });
            }

            // Top 2-tier chains (optional, default enabled matching MẶT CẮT THÉP SÀN TRỆT)
            if (bothTopAndBottom)
            {
                chains.Add(new SlabSectionGridDimChainPlan
                {
                    IsTop = true,
                    Tier = 1,
                    GridIds = new List<string>(allIds),
                    GridNames = new List<string>(allNames),
                    StartUMm = u0,
                    EndUMm = u1,
                    LineVMm = topContentMaxVMm + off1
                });
                if (grids.Count >= 3)
                {
                    chains.Add(new SlabSectionGridDimChainPlan
                    {
                        IsTop = true,
                        Tier = 2,
                        GridIds = new List<string>(overallIds),
                        GridNames = new List<string>(overallNames),
                        StartUMm = u0,
                        EndUMm = u1,
                        LineVMm = topContentMaxVMm + off1 + tierGap
                    });
                }
            }

            return chains;
        }

        public static List<SlabStepDimPlan> PlanStepDimensions(
            IReadOnlyList<SlabSectionSegmentDto> segments,
            IReadOnlyList<SlabSectionSupportInterval> supports,
            int scale)
        {
            var result = new List<SlabStepDimPlan>();
            if (segments == null || segments.Count == 0) return result;

            int safeScale = Math.Max(1, scale);
            double offsetMm = 6.0 * safeScale;
            var ordered = segments.OrderBy(s => s.MinUMm).ThenBy(s => s.MaxUMm).ToList();

            // 1. Leftmost outer slab thickness dimension (plus left edge beam soffit if present).
            var first = ordered[0];
            var firstElevs = new List<double> { first.BottomVMm, first.TopVMm };
            if (supports != null)
            {
                var leftBeam = supports.FirstOrDefault(b =>
                    b.IsBeam && b.MinUMm <= first.MinUMm + 350.0 && b.MaxUMm >= first.MinUMm - 150.0);
                if (leftBeam != null && leftBeam.BottomVMm < first.BottomVMm - 5.0)
                    firstElevs.Add(leftBeam.BottomVMm);
            }
            result.Add(new SlabStepDimPlan
            {
                IsStepTransition = false,
                LeftFloorId = first.FloorId,
                RightFloorId = first.FloorId,
                TransitionUMm = first.MinUMm,
                DimLineUMm = first.MinUMm - offsetMm,
                ElevationsVMm = DeduplicateElevations(firstElevs),
                StepDeltaMm = 0.0
            });

            // 2. Every elevation or thickness step transition between consecutive slab segments ("Dim giật cấp sàn thay đổi").
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                var left = ordered[i];
                var right = ordered[i + 1];

                double dTop = right.TopVMm - left.TopVMm;
                double dBot = right.BottomVMm - left.BottomVMm;
                if (Math.Abs(dTop) <= 5.0 && Math.Abs(dBot) <= 5.0)
                    continue;

                // If slabs meet or are separated only by a beam width (<= 1500 mm), dimension the step transition!
                double gap = right.MinUMm - left.MaxUMm;
                if (gap > 1500.0)
                    continue;

                double stepU = gap >= 0.0 ? (left.MaxUMm + right.MinUMm) * 0.5 : right.MinUMm;
                // Offset the vertical dim line slightly toward the lower-slab side so extension lines stay short & clean
                double dimSide = right.TopVMm >= left.TopVMm ? -1.0 : 1.0;
                double dimU = stepU + dimSide * offsetMm;

                var elevs = new List<double>
                {
                    left.BottomVMm,
                    left.TopVMm,
                    right.BottomVMm,
                    right.TopVMm
                };
                if (supports != null)
                {
                    var stepBeam = supports.FirstOrDefault(b =>
                        b.IsBeam && b.MinUMm <= stepU + 350.0 && b.MaxUMm >= stepU - 350.0);
                    if (stepBeam != null && stepBeam.BottomVMm < Math.Min(left.BottomVMm, right.BottomVMm) - 5.0)
                        elevs.Add(stepBeam.BottomVMm);
                }

                result.Add(new SlabStepDimPlan
                {
                    IsStepTransition = true,
                    LeftFloorId = left.FloorId,
                    RightFloorId = right.FloorId,
                    TransitionUMm = stepU,
                    DimLineUMm = dimU,
                    ElevationsVMm = DeduplicateElevations(elevs),
                    StepDeltaMm = dTop
                });
            }

            return result;
        }

        public static List<SlabSpotElevationPlan> PlanSpotElevations(
            IReadOnlyList<SlabSectionSegmentDto> segments,
            IReadOnlyList<SlabSectionGridAxisDto> grids,
            IReadOnlyList<SlabStepDimPlan> stepDims,
            int scale)
        {
            var spots = new List<SlabSpotElevationPlan>();
            if (segments == null || segments.Count == 0) return spots;

            int safeScale = Math.Max(1, scale);
            double noGoHalfMm = 9.0 * safeScale;
            double shoulderUpMm = 5.5 * safeScale;
            double shoulderHorizMm = 8.0 * safeScale;
            var ordered = segments.OrderBy(s => s.MinUMm).ToList();

            // Group consecutive segments that share the same TopVMm (+-3 mm) so each stepped level gets 1 spot elevation.
            int idx = 0;
            while (idx < ordered.Count)
            {
                var anchorSeg = ordered[idx];
                double runMinU = anchorSeg.MinUMm;
                double runMaxU = anchorSeg.MaxUMm;
                int next = idx + 1;
                while (next < ordered.Count &&
                       Math.Abs(ordered[next].TopVMm - anchorSeg.TopVMm) <= 3.0 &&
                       ordered[next].MinUMm - runMaxU <= 600.0)
                {
                    runMaxU = Math.Max(runMaxU, ordered[next].MaxUMm);
                    next++;
                }

                double span = Math.Max(100.0, runMaxU - runMinU);
                double inset = Math.Min(span * 0.20, 4.0 * safeScale);
                double desiredU = anchorSeg.MinUMm + Math.Min(anchorSeg.MaxUMm - anchorSeg.MinUMm - inset, Math.Max(inset, (anchorSeg.MaxUMm - anchorSeg.MinUMm) * 0.22));

                var blocked = new List<Tuple<double, double>>();
                if (grids != null)
                {
                    foreach (var g in grids)
                        blocked.Add(Tuple.Create(g.CoordUMm - noGoHalfMm, g.CoordUMm + noGoHalfMm));
                }
                if (stepDims != null)
                {
                    foreach (var sd in stepDims)
                        blocked.Add(Tuple.Create(sd.DimLineUMm - noGoHalfMm, sd.DimLineUMm + noGoHalfMm));
                }

                double safeU = PickSafeU(desiredU, anchorSeg.MinUMm + inset, anchorSeg.MaxUMm - inset, blocked);
                double dir = (anchorSeg.MaxUMm - safeU) >= (safeU - anchorSeg.MinUMm) ? 1.0 : -1.0;

                spots.Add(new SlabSpotElevationPlan
                {
                    FloorId = anchorSeg.FloorId,
                    AtUMm = safeU,
                    TopVMm = anchorSeg.TopVMm,
                    BendUMm = safeU + dir * (3.0 * safeScale),
                    BendVMm = anchorSeg.TopVMm + shoulderUpMm,
                    EndUMm = safeU + dir * (3.0 * safeScale + shoulderHorizMm)
                });

                idx = next;
            }

            return spots;
        }

        public static List<SlabSectionRebarTagPlan> PlanRebarTags(
            IReadOnlyList<SlabSectionRebarCandidate> candidates,
            IReadOnlyList<SlabSectionSegmentDto> segments,
            IReadOnlyList<SlabSectionGridAxisDto> grids,
            IReadOnlyList<SlabSectionSupportInterval> supports,
            IReadOnlyList<SlabStepDimPlan> stepDims,
            IReadOnlyList<SlabSpotElevationPlan> spots,
            int scale,
            double leaderHorizontalPaperMm = 10.0)
        {
            var result = new List<SlabSectionRebarTagPlan>();
            if (candidates == null || candidates.Count == 0) return result;

            int safeScale = Math.Max(1, scale);
            double hLegMm = Math.Max(6.0, leaderHorizontalPaperMm) * safeScale;
            double gridPadMm = 10.0 * safeScale;
            double supPadMm = 10.0 * safeScale;
            double endInsetMm = 120.0;
            double headHalfWMm = 9.0 * safeScale;
            double headHalfHMm = 2.4 * safeScale;
            double railStepMm = 5.5 * safeScale;

            var segByFloor = (segments ?? Enumerable.Empty<SlabSectionSegmentDto>())
                .GroupBy(s => s.FloorId ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            double globalTopV = segments != null && segments.Count > 0
                ? segments.Max(s => s.TopVMm)
                : candidates.Max(c => c.MaxVMm);
            double globalBotV = segments != null && segments.Count > 0
                ? segments.Min(s => s.BottomVMm)
                : candidates.Min(c => c.MinVMm);
            if (supports != null && supports.Count > 0)
                globalBotV = Math.Min(globalBotV, supports.Min(s => s.BottomVMm));

            double viewMinU = segments != null && segments.Count > 0
                ? segments.Min(s => s.MinUMm)
                : candidates.Min(c => c.MinUMm);
            double viewMaxU = segments != null && segments.Count > 0
                ? segments.Max(s => s.MaxUMm)
                : candidates.Max(c => c.MaxUMm);

            // Classify & deduplicate groups per floor/zone (never duplicate identical sets in the same slab panel).
            var groups = new List<SlabSectionRebarTagPlan>();
            var groupBounds = new List<Tuple<double, double>>();

            foreach (var c in candidates.Where(x => x != null).OrderBy(x => x.MinUMm).ThenBy(x => x.RebarId))
            {
                SlabSectionSegmentDto hostSeg = null;
                if (!string.IsNullOrEmpty(c.HostFloorId))
                    segByFloor.TryGetValue(c.HostFloorId, out hostSeg);
                if (hostSeg == null && segments != null && segments.Count > 0)
                {
                    double midU = (c.MinUMm + c.MaxUMm) * 0.5;
                    hostSeg = segments
                        .OrderBy(s => midU >= s.MinUMm && midU <= s.MaxUMm ? 0 : Math.Min(Math.Abs(midU - s.MinUMm), Math.Abs(midU - s.MaxUMm)))
                        .First();
                }

                double slabBot = hostSeg != null ? hostSeg.BottomVMm : globalBotV;
                double slabTop = hostSeg != null ? hostSeg.TopVMm : globalTopV;
                double slabMid = (slabBot + slabTop) * 0.5;
                double slabSpan = hostSeg != null ? Math.Max(1.0, hostSeg.MaxUMm - hostSeg.MinUMm) : Math.Max(1.0, viewMaxU - viewMinU);

                double barMidV = (c.MinVMm + c.MaxVMm) * 0.5;
                bool isTop = ClassifyIsTop(c, barMidV, slabMid);
                double barSpanU = Math.Max(0.0, c.MaxUMm - c.MinUMm);
                SlabSectionRebarRole role;
                if (isTop)
                {
                    if (c.IsLongitudinalInView)
                        role = (c.IsHatOrTopExtra || barSpanU < slabSpan * 0.65)
                            ? SlabSectionRebarRole.TopExtraSupport
                            : SlabSectionRebarRole.TopMainLongitudinal;
                    else
                        role = SlabSectionRebarRole.TopTransverseDistribution;
                }
                else
                {
                    role = c.IsLongitudinalInView
                        ? SlabSectionRebarRole.BottomMainLongitudinal
                        : SlabSectionRebarRole.BottomTransverseDistribution;
                }

                double dRound = Math.Round(c.DiameterMm, 1);
                double spRound = c.SpacingMm.HasValue ? Math.Round(c.SpacingMm.Value, 0) : 0.0;
                string zoneFloorKey = hostSeg != null ? hostSeg.FloorId : (c.HostFloorId ?? "");

                // Check for existing group with same role, diameter, spacing, floor, and overlapping U-range
                int matchIdx = -1;
                for (int i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    var gb = groupBounds[i];
                    string expectedPrefix = zoneFloorKey + "|" + role + "|" + dRound.ToString(CultureInfo.InvariantCulture) + "|" + spRound.ToString(CultureInfo.InvariantCulture);
                    if (g.GroupKey.StartsWith(expectedPrefix, StringComparison.Ordinal) &&
                        c.MinUMm <= gb.Item2 + 300.0 && gb.Item1 <= c.MaxUMm + 300.0)
                    {
                        matchIdx = i;
                        break;
                    }
                }

                if (matchIdx >= 0)
                {
                    groups[matchIdx].CoveredRebarIds.Add(c.RebarId);
                    groupBounds[matchIdx] = Tuple.Create(
                        Math.Min(groupBounds[matchIdx].Item1, c.MinUMm),
                        Math.Max(groupBounds[matchIdx].Item2, c.MaxUMm));
                    continue;
                }

                string label = FormatSlabRebarLabel(c.DiameterMm, c.SpacingMm, c.Quantity, c.RebarNumber);
                string key = zoneFloorKey + "|" + role + "|" + dRound.ToString(CultureInfo.InvariantCulture) + "|" +
                             spRound.ToString(CultureInfo.InvariantCulture) + "|" + groups.Count;

                groups.Add(new SlabSectionRebarTagPlan
                {
                    GroupKey = key,
                    TargetRebarId = c.RebarId,
                    CoveredRebarIds = new List<string> { c.RebarId },
                    Role = role,
                    PlaceAbove = isTop,
                    SectionMinUMm = hostSeg != null ? hostSeg.MinUMm : viewMinU,
                    SectionMaxUMm = hostSeg != null ? hostSeg.MaxUMm : viewMaxU,
                    AnchorVMm = barMidV,
                    PreviewLabel = label
                });
                groupBounds.Add(Tuple.Create(c.MinUMm, c.MaxUMm));
            }

            // Build no-go U intervals (grids, columns/beams, step vertical dims, spot elevations)
            var baseBlocked = new List<Tuple<double, double>>();
            if (grids != null)
            {
                foreach (var g in grids)
                    baseBlocked.Add(Tuple.Create(g.CoordUMm - gridPadMm, g.CoordUMm + gridPadMm));
            }
            if (supports != null)
            {
                foreach (var sup in supports)
                    baseBlocked.Add(Tuple.Create(sup.MinUMm - supPadMm, sup.MaxUMm + supPadMm));
            }
            if (stepDims != null)
            {
                foreach (var sd in stepDims)
                    baseBlocked.Add(Tuple.Create(sd.DimLineUMm - gridPadMm, sd.DimLineUMm + gridPadMm));
            }

            var topBlocked = new List<Tuple<double, double>>(baseBlocked);
            if (spots != null)
            {
                foreach (var sp in spots)
                {
                    double lo = Math.Min(sp.AtUMm, sp.EndUMm) - 6.0 * safeScale;
                    double hi = Math.Max(sp.AtUMm, sp.EndUMm) + 6.0 * safeScale;
                    topBlocked.Add(Tuple.Create(lo, hi));
                }
            }
            var botBlocked = new List<Tuple<double, double>>(baseBlocked);

            var occupiedHeads = new List<BoundingBox2D>();

            for (int i = 0; i < groups.Count; i++)
            {
                var tag = groups[i];
                double zMinU = groupBounds[i].Item1;
                double zMaxU = groupBounds[i].Item2;
                double span = Math.Max(0.0, zMaxU - zMinU);
                double inset = Math.Min(endInsetMm, span * 0.25);

                // Stagger desired U fraction by role so leaders never stack vertically on the same X
                double frac;
                int baseRail;
                switch (tag.Role)
                {
                    case SlabSectionRebarRole.TopExtraSupport:
                        frac = 0.22;
                        baseRail = 0;
                        break;
                    case SlabSectionRebarRole.TopMainLongitudinal:
                        frac = 0.5;
                        baseRail = 0;
                        break;
                    case SlabSectionRebarRole.TopTransverseDistribution:
                        frac = 0.70;
                        baseRail = 1;
                        break;
                    case SlabSectionRebarRole.BottomMainLongitudinal:
                        frac = 1.0 / 3.0;
                        baseRail = 0;
                        break;
                    default:
                        frac = 0.65;
                        baseRail = 1;
                        break;
                }

                double sectionSpan = Math.Max(0.0, tag.SectionMaxUMm - tag.SectionMinUMm);
                double desiredU = tag.Role == SlabSectionRebarRole.TopMainLongitudinal ||
                    tag.Role == SlabSectionRebarRole.BottomMainLongitudinal
                    ? tag.SectionMinUMm + sectionSpan * frac
                    : zMinU + span * frac;
                var activeBlocked = tag.PlaceAbove ? topBlocked : botBlocked;
                double anchorU = PickSafeU(desiredU, zMinU + inset, zMaxU - inset, activeBlocked);

                // Side selection: prefer Right (+1 / _P_), flip to Left (-1 / _T_) near right end of view/zone
                int side = (viewMaxU - anchorU) < hLegMm * 1.35 ? -1 : 1;
                double headU = anchorU + side * hLegMm;

                int railIdx = baseRail;
                double baseRayV = tag.PlaceAbove
                    ? globalTopV + (tag.Role == SlabSectionRebarRole.TopMainLongitudinal ? 16.0 : 10.0) * safeScale
                    : globalBotV - 10.0 * safeScale;
                double railDirection = tag.PlaceAbove ? 1.0 : -1.0;
                double headV = baseRayV + railDirection * railIdx * railStepMm;

                // Head-only collision avoidance (up to 2 secondary rail shifts so tags never overlap)
                var headBox = MakeHeadBox(headU, headV, headHalfWMm, headHalfHMm);
                int shifts = 0;
                while (shifts < 2 && occupiedHeads.Any(o => o.Intersects(headBox, 1.5 * safeScale)))
                {
                    shifts++;
                    railIdx++;
                    headV = baseRayV + railDirection * railIdx * railStepMm;
                    headBox = MakeHeadBox(headU, headV, headHalfWMm, headHalfHMm);
                }
                occupiedHeads.Add(headBox);

                // Reserve leader U so subsequent tags in the same band keep clear horizontal spacing
                activeBlocked.Add(Tuple.Create(anchorU - 4.0 * safeScale, anchorU + 4.0 * safeScale));

                tag.Side = side;
                tag.RailIndex = railIdx;
                tag.AnchorUMm = anchorU;
                tag.ElbowUMm = anchorU;
                tag.ElbowVMm = headV;
                tag.HeadUMm = headU;
                tag.HeadVMm = headV;
                result.Add(tag);
            }

            return result;
        }

        public static string FormatSlabRebarLabel(double diameterMm, double? spacingMm, int quantity, string rebarNumber = null)
        {
            string d = diameterMm > 0
                ? Math.Round(diameterMm, 0).ToString("0", CultureInfo.InvariantCulture)
                : "10";
            string prefix = !string.IsNullOrWhiteSpace(rebarNumber) ? ("(" + rebarNumber.Trim() + ") ") : "";
            if (spacingMm.HasValue && spacingMm.Value > 1.0)
            {
                string s = Math.Round(spacingMm.Value, 0).ToString("0", CultureInfo.InvariantCulture);
                return prefix + "\u00D8" + d + "a" + s;
            }
            if (quantity > 1)
                return prefix + quantity.ToString(CultureInfo.InvariantCulture) + "\u00D8" + d;
            return prefix + "\u00D8" + d;
        }

        private static bool ClassifyIsTop(SlabSectionRebarCandidate c, double barMidV, double slabMidV)
        {
            if (c.IsHatOrTopExtra) return true;
            if (!string.IsNullOrWhiteSpace(c.ExplicitLayerText))
            {
                string t = c.ExplicitLayerText.ToUpperInvariant();
                if (t.Contains("TOP") || t.Contains("HAT") || t.Contains("TRÊN") || t.Contains("TREN"))
                    return true;
                if (t.Contains("BOT") || t.Contains("DƯỚI") || t.Contains("DUOI"))
                    return false;
            }
            return barMidV >= slabMidV;
        }

        private static BoundingBox2D MakeHeadBox(double cx, double cy, double hw, double hh)
        {
            return new BoundingBox2D(cx - hw, cy - hh, cx + hw, cy + hh);
        }

        private static Vector2D CanonicalizeReadingDir(Vector2D dir)
        {
            var n = dir.Normalize();
            if (n.X < -1e-4 || (Math.Abs(n.X) <= 1e-4 && n.Y < 0))
                return n.Negate();
            return n;
        }

        private static List<double> DeduplicateElevations(IEnumerable<double> values, double tolMm = 2.0)
        {
            var sorted = values.OrderBy(v => v).ToList();
            var unique = new List<double>();
            foreach (double v in sorted)
            {
                if (unique.Count == 0 || Math.Abs(v - unique[unique.Count - 1]) > tolMm)
                    unique.Add(v);
            }
            return unique;
        }

        private static double PickSafeU(double desiredU, double minU, double maxU, IReadOnlyList<Tuple<double, double>> blocked)
        {
            if (maxU <= minU) return (minU + maxU) * 0.5;
            double clamped = Math.Max(minU, Math.Min(maxU, desiredU));
            if (blocked == null || blocked.Count == 0) return clamped;

            var relevant = blocked
                .Where(b => b != null && b.Item2 > minU && b.Item1 < maxU)
                .OrderBy(b => b.Item1)
                .ThenBy(b => b.Item2)
                .ToList();
            if (relevant.Count == 0 || !relevant.Any(b => clamped >= b.Item1 && clamped <= b.Item2))
                return clamped;

            var gaps = new List<Tuple<double, double>>();
            double cur = minU;
            foreach (var b in relevant)
            {
                if (b.Item1 > cur + 1.0)
                    gaps.Add(Tuple.Create(cur, Math.Min(b.Item1, maxU)));
                if (b.Item2 > cur)
                    cur = b.Item2;
            }
            if (maxU > cur + 1.0)
                gaps.Add(Tuple.Create(cur, maxU));

            if (gaps.Count == 0) return clamped;

            var best = gaps
                .OrderByDescending(g => g.Item2 - g.Item1)
                .ThenBy(g => Math.Abs((g.Item1 + g.Item2) * 0.5 - clamped))
                .First();
            return (best.Item1 + best.Item2) * 0.5;
        }

        private static bool TryClipPolygonWithCutLine(IReadOnlyList<Point2D> poly, SlabLongSectionAxis axis, out double minU, out double maxU)
        {
            minU = double.MaxValue;
            maxU = double.MinValue;
            int hits = 0;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % n];
                double da = axis.ProjectDepth(a);
                double db = axis.ProjectDepth(b);
                if ((da <= 0.0 && db >= 0.0) || (da >= 0.0 && db <= 0.0))
                {
                    double denom = db - da;
                    double t = Math.Abs(denom) < 1e-9 ? 0.5 : (-da / denom);
                    t = Math.Max(0.0, Math.Min(1.0, t));
                    var pt = new Point2D(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
                    double u = axis.ProjectU(pt);
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    hits++;
                }
            }
            return hits >= 2 && maxU > minU;
        }
    }
}

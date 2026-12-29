using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Distribution;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Ownership;
using KL.SlabRebar.Core.Shapes;
using KL.SlabRebar.Core.Validation;

namespace KL.SlabRebar.Application.UseCases
{
    public sealed class DrawSlabRebarUseCase
    {
        private readonly BoundaryProcessor _boundaryProcessor = new BoundaryProcessor();
        private readonly CurveClipper _curveClipper = new CurveClipper();
        private readonly DistributionEngine _distributionEngine = new DistributionEngine();
        private readonly ShapeFactory _shapeFactory = new ShapeFactory();
        private readonly PlanValidator _planValidator = new PlanValidator();
        private readonly IRebarFactory _rebarFactory;
        private readonly IPreviewService _previewService;
        private readonly IPluginLogger _logger;

        public DrawSlabRebarUseCase(
            IRebarFactory rebarFactory = null,
            IPreviewService previewService = null,
            IPluginLogger logger = null)
        {
            _rebarFactory = rebarFactory;
            _previewService = previewService;
            _logger = logger;
        }

        public RebarPlan BuildPlan(SlabGeometryDto slab, PickContext pick, BarSpec spec)
        {
            if (slab == null) throw new ArgumentNullException(nameof(slab));
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            var (el1, el2) = ExtensionCalculator.Compute(spec);
            var plan = new RebarPlan
            {
                HostUniqueId = slab.HostUniqueId,
                PanelId = pick?.PanelId ?? "DEFAULT",
                Spec = spec,
                ComputedEL1Mm = el1,
                ComputedEL2Mm = el2,
                ConfigHash = OwnershipHasher.ComputeConfigHash(spec),
                GeometryHash = string.IsNullOrEmpty(slab.GeometryHash) ? OwnershipHasher.ComputeGeometryHash(slab) : slab.GeometryHash
            };

            double sideInset = CoverCalculator.ComputeSideInsetMm(spec);
            var validRegion = _boundaryProcessor.BuildValidCenterRegion(slab, sideInset);
            plan.Diagnostics.AddRange(validRegion.Diagnostics);
            if (!validRegion.IsValid) return plan;

            double zCenter = CoverCalculator.ComputeCenterElevationFromBottomMm(slab, spec);
            var outerPts = validRegion.OuterRegionsCcw.SelectMany(p => p).ToList();
            var bounds = Polygon2DMath.GetBounds(outerPts);

            bool alongX = spec.DirectionMode == DirectionMode.X || spec.DirectionMode == DirectionMode.Edge || spec.DirectionMode == DirectionMode.Grid;
            double spreadWidth = pick != null && pick.DistributionWidthMm > 0
                ? pick.DistributionWidthMm
                : (alongX ? bounds.Height : bounds.Width);

            var dist = _distributionEngine.Compute(
                spreadWidth,
                spec.SpacingRule,
                spec.SpacingMm,
                spec.NumberOfPositions,
                spec.IncludeFirst,
                spec.IncludeLast,
                spec.Alignment,
                slab.Tolerance);

            plan.Diagnostics.AddRange(dist.Diagnostics);
            plan.PlannedDistributionWidthMm = spreadWidth;
            plan.PlannedSpacingMm = dist.ActualSpacingMm;
            plan.PlannedCount = dist.Count;
            plan.RemainderMm = dist.RemainderMm;

            if (!dist.IsValid) return plan;

            string logicalGroupId = OwnershipHasher.BuildLogicalGroupId(plan.HostUniqueId, plan.PanelId, spec.Role, spec.ShapeKey);
            foreach (double station in dist.StationsMm)
            {
                var line2d = alongX
                    ? new Segment2D(new Point2D(bounds.MinX, bounds.MinY + station), new Point2D(bounds.MaxX, bounds.MinY + station))
                    : new Segment2D(new Point2D(bounds.MinX + station, bounds.MinY), new Point2D(bounds.MinX + station, bounds.MaxY));

                var clipped = _curveClipper.ClipSegment(line2d, validRegion, slab.Tolerance);
                plan.Diagnostics.AddRange(clipped.Diagnostics);

                foreach (var seg2d in clipped.Segments)
                {
                    if (spec.MinBarLengthMm > 0 && seg2d.Length < spec.MinBarLengthMm)
                    {
                        plan.Diagnostics.Add(new ReviewResult
                        {
                            Severity = ReviewSeverity.Warning,
                            Code = "CLIP_SHORT_BAR_SKIPPED",
                            Message = $"Bỏ qua đoạn thép vụn {seg2d.Length:F0} mm (< {spec.MinBarLengthMm:F0} mm).",
                            ActualValue = seg2d.Length,
                            ExpectedValue = spec.MinBarLengthMm,
                            Unit = "mm"
                        });
                        continue;
                    }

                    var p0 = slab.LocalFrame.ToWorld(seg2d.Start, zCenter);
                    var p1 = slab.LocalFrame.ToWorld(seg2d.End, zCenter);
                    var shape = _shapeFactory.BuildCurves(new Segment3D(p0, p1), slab.LocalFrame.Normal, spec, slab.ThicknessMm);
                    plan.Diagnostics.AddRange(shape.Diagnostics);

                    if (!shape.IsValid)
                    {
                        plan.Candidates.Add(new BarCandidate
                        {
                            HostUniqueId = slab.HostUniqueId,
                            PanelId = plan.PanelId,
                            Role = spec.Role,
                            ShapeKey = spec.ShapeKey,
                            BarTypeRef = spec.BarTypeRef,
                            DiameterMm = spec.EffectiveDiameterMm,
                            StationMm = station,
                            Status = BarCandidateStatus.InvalidShape,
                            DiagnosticMessage = shape.Diagnostics.FirstOrDefault()?.Message ?? "Invalid shape",
                            LogicalGroupId = logicalGroupId
                        });
                        continue;
                    }

                    plan.Candidates.Add(new BarCandidate
                    {
                        HostUniqueId = slab.HostUniqueId,
                        PanelId = plan.PanelId,
                        Role = spec.Role,
                        ShapeKey = spec.ShapeKey,
                        BarTypeRef = spec.BarTypeRef,
                        CenterlineCurves = shape.Curves,
                        ExpectedLengthMm = shape.TotalLengthMm,
                        DiameterMm = spec.EffectiveDiameterMm,
                        ExpectedCoverBottomMm = spec.CoverBottomMm,
                        ExpectedCoverTopMm = spec.CoverTopMm,
                        ExpectedCoverSideMm = spec.CoverSideMm,
                        StationMm = station,
                        GroupingKey = $"{spec.ShapeKey}|{Math.Round(shape.TotalLengthMm, 0)}",
                        PlannedSpacingMm = dist.ActualSpacingMm,
                        BarCountInSet = 1,
                        Status = BarCandidateStatus.Valid,
                        LogicalGroupId = logicalGroupId
                    });
                }
            }

            plan.Diagnostics.AddRange(_planValidator.ValidatePlan(slab, plan));
            _previewService?.ShowPreview(plan);
            _logger?.Info($"Planned {plan.Candidates.Count(c => c.Status == BarCandidateStatus.Valid)} valid bars for host {slab.HostUniqueId}.");
            return plan;
        }

        public CreateRebarResult CommitPlan(RebarPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (plan.HasErrors)
            {
                return new CreateRebarResult
                {
                    Success = false,
                    Diagnostics = plan.Diagnostics.Where(d => d.Severity == ReviewSeverity.Error).ToList()
                };
            }
            if (_rebarFactory == null)
            {
                return new CreateRebarResult
                {
                    Success = false,
                    Diagnostics = new List<ReviewResult>
                    {
                        new ReviewResult { Severity = ReviewSeverity.Error, Code = "NO_REBAR_FACTORY", Message = "Chưa gắn adapter tạo native Rebar (chỉ hỗ trợ preview)." }
                    }
                };
            }

            var meta = new OwnershipMetadata
            {
                PluginManaged = true,
                HostUniqueId = plan.HostUniqueId,
                PanelId = plan.PanelId,
                Role = plan.Spec.Role,
                LogicalGroupId = OwnershipHasher.BuildLogicalGroupId(plan.HostUniqueId, plan.PanelId, plan.Spec.Role, plan.Spec.ShapeKey),
                ConfigHash = plan.ConfigHash,
                GeometryHash = plan.GeometryHash,
                GenerationRunId = Guid.NewGuid().ToString("N")
            };
            return _rebarFactory.CreateNativeRebar(plan, meta);
        }
    }
}

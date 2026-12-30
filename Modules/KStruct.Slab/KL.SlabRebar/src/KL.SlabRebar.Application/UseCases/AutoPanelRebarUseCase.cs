using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Ownership;

namespace KL.SlabRebar.Application.UseCases
{
    public sealed class AutoPanelRunSummary
    {
        public int PanelCount { get; set; }
        public int CreatedGroups { get; set; }
        public int UpdatedGroups { get; set; }
        public int UnchangedGroups { get; set; }
        public int ProtectedManualCount { get; set; }
        public int DeleteReviewCount { get; set; }
        public List<RebarPlan> Plans { get; set; } = new List<RebarPlan>();
        public OwnershipDiffPlan DiffPlan { get; set; }
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public sealed class AutoPanelRebarUseCase
    {
        private readonly DrawSlabRebarUseCase _drawUseCase;
        private readonly IRebarRepository _repository;
        private readonly OwnershipDiffEngine _diffEngine = new OwnershipDiffEngine();

        public AutoPanelRebarUseCase(DrawSlabRebarUseCase drawUseCase, IRebarRepository repository = null)
        {
            _drawUseCase = drawUseCase ?? throw new ArgumentNullException(nameof(drawUseCase));
            _repository = repository;
        }

        public AutoPanelRunSummary Execute(
            SlabGeometryDto slab,
            IReadOnlyList<PanelDto> panels,
            IReadOnlyList<BarSpec> roleSpecs,
            bool applyChanges = false)
        {
            var summary = new AutoPanelRunSummary { PanelCount = panels?.Count ?? 0 };
            var desiredMeta = new List<OwnershipMetadata>();

            foreach (var panel in (panels ?? new List<PanelDto>()).Where(p => !p.IsSkipped))
            {
                var pBounds = Polygon2DMath.GetBounds(panel.Boundary);
                // Only pass holes that lie inside this panel; otherwise BoundaryProcessor.ClassifyLoops
                // would misclassify an outside hole from another panel as a second outer region!
                var panelHoles = (slab.InnerLoops ?? new List<PolygonLoop>())
                    .Where(h => h.Vertices != null && h.Vertices.Count >= 3 &&
                                Polygon2DMath.ContainsPoint(panel.Boundary, Polygon2DMath.Centroid(h.Vertices), slab.Tolerance?.PointMergeMm ?? 1.0))
                    .ToList();

                var subSlab = new SlabGeometryDto
                {
                    HostUniqueId = slab.HostUniqueId,
                    LevelUniqueId = slab.LevelUniqueId,
                    DocumentIdentity = slab.DocumentIdentity,
                    LocalFrame = slab.LocalFrame,
                    ThicknessMm = slab.ThicknessMm,
                    OuterLoops = new List<PolygonLoop> { new PolygonLoop { Id = panel.PanelId, Vertices = panel.Boundary } },
                    InnerLoops = panelHoles,
                    Tolerance = slab.Tolerance,
                    SupportStatus = slab.SupportStatus
                };

                foreach (var baseSpec in roleSpecs ?? new List<BarSpec>())
                {
                    var spec = panel.RoleOverrides.TryGetValue(baseSpec.Role, out var ov) ? ov : baseSpec;
                    var pick = new PickContext
                    {
                        HostUniqueId = slab.HostUniqueId,
                        PanelId = panel.PanelId,
                        DistributionWidthMm = (spec.DirectionMode == DirectionMode.X) ? pBounds.Height : pBounds.Width
                    };

                    var plan = _drawUseCase.BuildPlan(subSlab, pick, spec);
                    summary.Plans.Add(plan);
                    summary.Diagnostics.AddRange(plan.Diagnostics);

                    desiredMeta.Add(new OwnershipMetadata
                    {
                        PluginManaged = true,
                        HostUniqueId = slab.HostUniqueId,
                        PanelId = panel.PanelId,
                        Role = spec.Role,
                        LogicalGroupId = OwnershipHasher.BuildLogicalGroupId(slab.HostUniqueId, panel.PanelId, spec.Role, spec.ShapeKey),
                        ConfigHash = plan.ConfigHash,
                        GeometryHash = plan.GeometryHash
                    });
                }
            }

            var existing = _repository?.ReadByHost(slab.HostUniqueId) ?? new List<OwnershipMetadata>();
            var diff = _diffEngine.Diff(existing, desiredMeta);
            summary.DiffPlan = diff;
            summary.CreatedGroups = diff.ToCreate.Count;
            summary.UpdatedGroups = diff.ToUpdate.Count;
            summary.UnchangedGroups = diff.Unchanged.Count;
            summary.ProtectedManualCount = diff.ProtectedManual.Count;
            summary.DeleteReviewCount = diff.ToDeleteForReview.Count;

            if (applyChanges && _repository != null)
            {
                foreach (var plan in summary.Plans)
                {
                    var gid = OwnershipHasher.BuildLogicalGroupId(plan.HostUniqueId, plan.PanelId, plan.Spec.Role, plan.Spec.ShapeKey);
                    if (diff.ToCreate.Any(x => x.LogicalGroupId == gid) || diff.ToUpdate.Any(x => x.LogicalGroupId == gid))
                    {
                        _drawUseCase.CommitPlan(plan);
                    }
                }
            }

            return summary;
        }
    }
}

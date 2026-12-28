using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    /// <summary>
    /// Classifies existing slab rebar into Bottom / Top / Hat / Opening / Unclassified
    /// without altering any rebar geometry.
    /// </summary>
    public sealed class SlabRebarClassifier
    {
        public SlabPlanLayer Classify(ExistingSlabRebarItem item)
        {
            if (item == null) return SlabPlanLayer.Unclassified;

            // 1. Trust plugin ownership role when available.
            if (item.ManagedRole.HasValue)
            {
                switch (item.ManagedRole.Value)
                {
                    case LayerRole.BottomX:
                    case LayerRole.BottomY:
                        return SlabPlanLayer.Bottom;
                    case LayerRole.TopX:
                    case LayerRole.TopY:
                        return SlabPlanLayer.Top;
                    case LayerRole.Hat:
                    case LayerRole.Cantilever:
                        return SlabPlanLayer.Hat;
                    case LayerRole.Opening:
                        return SlabPlanLayer.Opening;
                }
            }

            // 2. Otherwise classify by geometry relative to slab mid-plane.
            if (item.NearOpening)
                return SlabPlanLayer.Opening;

            if (item.HasVerticalLegDown && item.SlabThicknessMm > 0)
            {
                double midZ = item.SlabBottomZMm + item.SlabThicknessMm * 0.5;
                if (item.BarCenterZMm >= midZ)
                    return SlabPlanLayer.Hat;
            }

            if (item.SlabThicknessMm > 0)
            {
                double midZ = item.SlabBottomZMm + item.SlabThicknessMm * 0.5;
                return item.BarCenterZMm >= midZ ? SlabPlanLayer.Top : SlabPlanLayer.Bottom;
            }

            return SlabPlanLayer.Unclassified;
        }

        public List<ClassifiedRebarGroup> GroupByLevelAndLayer(IReadOnlyList<ExistingSlabRebarItem> items)
        {
            var groups = new List<ClassifiedRebarGroup>();
            if (items == null || items.Count == 0) return groups;

            var buckets = items.GroupBy(i => new { i.LevelUniqueId, i.LevelName, Layer = Classify(i) })
                .OrderBy(g => g.Key.LevelName)
                .ThenBy(g => g.Key.Layer);

            foreach (var b in buckets)
            {
                groups.Add(new ClassifiedRebarGroup
                {
                    LevelUniqueId = b.Key.LevelUniqueId,
                    LevelName = b.Key.LevelName,
                    Layer = b.Key.Layer,
                    Items = b.ToList()
                });
            }

            return groups;
        }
    }
}

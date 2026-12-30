using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    /// <summary>
    /// Classifies existing slab rebar into Bottom / Top / Hat / Opening / Unclassified
    /// without altering any rebar geometry. Supports optional merging of Hat into Top plan.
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

            // 2. Check legacy parameter text (e.g. KStruct_Layer = SLAB_BOT / SLAB_TOP / SLAB_HAT).
            if (!string.IsNullOrWhiteSpace(item.LayerParamText))
            {
                string upper = item.LayerParamText.ToUpperInvariant();
                if (upper.Contains("HAT") || upper.Contains("MU"))
                    return SlabPlanLayer.Hat;
                if (upper.Contains("OPEN"))
                    return SlabPlanLayer.Opening;
                if (upper.Contains("TOP") || upper.Contains("TREN"))
                    return SlabPlanLayer.Top;
                if (upper.Contains("BOT") || upper.Contains("DUOI"))
                    return SlabPlanLayer.Bottom;
            }

            // 3. Otherwise classify by geometry + detected shape (M_17 / M_17A) relative to slab mid-plane.
            if (item.NearOpening)
                return SlabPlanLayer.Opening;

            if (item.SlabThicknessMm > 0)
            {
                double midZ = item.SlabBottomZMm + item.SlabThicknessMm * 0.5;
                bool inUpperHalf = item.BarCenterZMm >= midZ;

                if (inUpperHalf)
                {
                    bool isShortSupportBar = item.SlabMaxSpanMm > 0 && item.BarLengthMm > 0 &&
                                             item.BarLengthMm < item.SlabMaxSpanMm * 0.55;
                    if (item.HasVerticalLegDown || item.IsHatShape || isShortSupportBar)
                        return SlabPlanLayer.Hat;

                    return SlabPlanLayer.Top;
                }

                return SlabPlanLayer.Bottom;
            }

            return SlabPlanLayer.Unclassified;
        }

        public List<ClassifiedRebarGroup> GroupByLevelAndLayer(
            IReadOnlyList<ExistingSlabRebarItem> items,
            bool mergeHatIntoTop = false)
        {
            var groups = new List<ClassifiedRebarGroup>();
            if (items == null || items.Count == 0) return groups;

            var buckets = items.GroupBy(i =>
                {
                    var rawLayer = Classify(i);
                    var effectiveLayer = (mergeHatIntoTop && rawLayer == SlabPlanLayer.Hat)
                        ? SlabPlanLayer.Top
                        : rawLayer;
                    return new { i.LevelUniqueId, i.LevelName, Layer = effectiveLayer };
                })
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

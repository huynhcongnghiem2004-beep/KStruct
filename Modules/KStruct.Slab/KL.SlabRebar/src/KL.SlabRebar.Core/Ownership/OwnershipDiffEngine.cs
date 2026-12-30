using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Ownership
{
    public sealed class OwnershipDiffPlan
    {
        public List<OwnershipMetadata> Unchanged { get; set; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> ToUpdate { get; set; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> ToCreate { get; set; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> ToDeleteForReview { get; set; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> ProtectedManual { get; set; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> UserModifiedForReview { get; set; } = new List<OwnershipMetadata>();
    }

    public sealed class OwnershipDiffEngine
    {
        public OwnershipDiffPlan Diff(
            IReadOnlyList<OwnershipMetadata> existing,
            IReadOnlyList<OwnershipMetadata> desired)
        {
            var plan = new OwnershipDiffPlan();
            var existingManaged = new Dictionary<string, OwnershipMetadata>();

            foreach (var item in existing ?? new List<OwnershipMetadata>())
            {
                if (!item.PluginManaged)
                {
                    // Manual bars are strictly protected and never modified or deleted.
                    plan.ProtectedManual.Add(item);
                    continue;
                }
                if (!string.IsNullOrEmpty(item.LogicalGroupId))
                    existingManaged[item.LogicalGroupId] = item;
            }

            var seen = new HashSet<string>();
            foreach (var target in desired ?? new List<OwnershipMetadata>())
            {
                seen.Add(target.LogicalGroupId);
                if (!existingManaged.TryGetValue(target.LogicalGroupId, out var current))
                {
                    plan.ToCreate.Add(target);
                    continue;
                }

                bool same = current.ConfigHash == target.ConfigHash &&
                            current.GeometryHash == target.GeometryHash;
                if (same)
                {
                    plan.Unchanged.Add(current);
                }
                else if (current.ModifiedByUser)
                {
                    plan.UserModifiedForReview.Add(current);
                }
                else
                {
                    plan.ToUpdate.Add(target);
                }
            }

            foreach (var kv in existingManaged)
            {
                if (!seen.Contains(kv.Key))
                    plan.ToDeleteForReview.Add(kv.Value);
            }

            return plan;
        }
    }
}

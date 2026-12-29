using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Documentation
{
    public sealed class BbsCalculator
    {
        /// <summary>
        /// Groups bar candidates into Bar Bending Schedule rows without double-counting sets.
        /// Mass uses configurable steel density (default 7850 kg/m3) and is explicitly marked as estimated.
        /// </summary>
        public List<BbsRow> Build(
            IReadOnlyList<BarCandidate> candidates,
            double steelDensityKgPerM3 = 7850.0,
            string partition = "SLAB")
        {
            var rows = new List<BbsRow>();
            if (candidates == null || candidates.Count == 0) return rows;

            var valid = candidates.Where(c => c.Status == BarCandidateStatus.Valid).ToList();
            var groups = valid.GroupBy(c => new
            {
                c.BarTypeRef,
                c.ShapeKey,
                Dia = Math.Round(c.DiameterMm, 2),
                Len = Math.Round(c.ExpectedLengthMm, 0)
            }).OrderBy(g => g.Key.Dia).ThenBy(g => g.Key.ShapeKey).ThenBy(g => g.Key.Len);

            int mark = 1;
            foreach (var g in groups)
            {
                int qty = g.Sum(c => Math.Max(1, c.BarCountInSet));
                double unitLenMm = g.Key.Len;
                double totalLenM = (unitLenMm * qty) / 1000.0;
                double dMeters = g.Key.Dia / 1000.0;
                double areaM2 = Math.PI * dMeters * dMeters * 0.25;
                double massKg = steelDensityKgPerM3 * areaM2 * totalLenM;

                rows.Add(new BbsRow
                {
                    BarMark = $"S{mark:00}",
                    Partition = partition,
                    BarType = g.Key.BarTypeRef,
                    ShapeKey = g.Key.ShapeKey,
                    DiameterMm = g.Key.Dia,
                    UnitLengthMm = unitLenMm,
                    Quantity = qty,
                    TotalLengthM = Math.Round(totalLenM, 3),
                    EstimatedMassKg = Math.Round(massKg, 2),
                    IsVaryingLength = g.Select(x => Math.Round(x.ExpectedLengthMm, 0)).Distinct().Count() > 1,
                    SourceGroupId = g.First().LogicalGroupId,
                    Notes = $"Khối lượng ước tính với rho={steelDensityKgPerM3:0} kg/m3."
                });
                mark++;
            }

            return rows;
        }

        /// <summary>
        /// Builds Bar Bending Schedule rows from scanned existing Revit slab Rebar sets
        /// without double-counting sets.
        /// </summary>
        public List<BbsRow> BuildFromExisting(
            IReadOnlyList<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem> items,
            double steelDensityKgPerM3 = 7850.0,
            string defaultPartition = "SLAB")
        {
            var rows = new List<BbsRow>();
            if (items == null || items.Count == 0) return rows;

            var groups = items
                .Where(i => i != null && i.DiameterMm > 0 && i.BarLengthMm > 0)
                .GroupBy(i => new
                {
                    Partition = string.IsNullOrWhiteSpace(i.LevelName) ? defaultPartition : i.LevelName.Trim(),
                    Shape = MapShapeKey(i),
                    ShapeName = string.IsNullOrWhiteSpace(i.RebarShapeName) ? "-" : i.RebarShapeName.Trim(),
                    Dia = Math.Round(i.DiameterMm, 2),
                    Len = Math.Round(i.BarLengthMm, 0)
                })
                .OrderBy(g => g.Key.Partition)
                .ThenBy(g => g.Key.Dia)
                .ThenBy(g => g.Key.ShapeName)
                .ThenBy(g => g.Key.Len);

            int mark = 1;
            foreach (var g in groups)
            {
                int qty = g.Sum(x => Math.Max(1, x.Quantity));
                double unitLenMm = g.Key.Len;
                double totalLenM = (unitLenMm * qty) / 1000.0;
                double dMeters = g.Key.Dia / 1000.0;
                double areaM2 = Math.PI * dMeters * dMeters * 0.25;
                double massKg = steelDensityKgPerM3 * areaM2 * totalLenM;

                var numbers = g.Select(x => (x.RebarNumber ?? string.Empty).Trim())
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                string barMark = numbers.Count == 1 ? numbers[0] : $"S{mark:00}";

                rows.Add(new BbsRow
                {
                    BarMark = barMark,
                    Partition = g.Key.Partition,
                    BarType = $"Ø{g.Key.Dia:0.#}",
                    ShapeKey = g.Key.Shape,
                    DiameterMm = g.Key.Dia,
                    UnitLengthMm = unitLenMm,
                    Quantity = qty,
                    TotalLengthM = Math.Round(totalLenM, 3),
                    EstimatedMassKg = Math.Round(massKg, 2),
                    IsVaryingLength = g.Select(x => Math.Round(x.BarLengthMm, 0)).Distinct().Count() > 1,
                    SourceGroupId = g.Key.ShapeName,
                    Notes = $"Shape={g.Key.ShapeName}; khối lượng ước tính với rho={steelDensityKgPerM3:0} kg/m3."
                });
                mark++;
            }

            return rows;
        }

        private static ShapeKey MapShapeKey(KL.SlabRebar.Core.Plans.ExistingSlabRebarItem item)
        {
            if (item.IsHatShape ||
                (!string.IsNullOrEmpty(item.RebarShapeName) &&
                 item.RebarShapeName.IndexOf("17", StringComparison.OrdinalIgnoreCase) >= 0))
                return ShapeKey.TopHat01;

            if (item.HasEndHook180 ||
                (!string.IsNullOrEmpty(item.RebarShapeName) &&
                 item.RebarShapeName.IndexOf("01", StringComparison.OrdinalIgnoreCase) >= 0))
                return ShapeKey.BottomHook;

            return ShapeKey.BottomStraight01;
        }
    }
}

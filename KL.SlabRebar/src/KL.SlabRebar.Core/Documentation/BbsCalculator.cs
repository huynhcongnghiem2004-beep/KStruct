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
    }
}

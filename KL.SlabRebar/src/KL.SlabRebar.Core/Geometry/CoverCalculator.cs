using System;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Geometry
{
    /// <summary>
    /// Computes clear-cover-aware bar center elevation and side inset in slab local normal coordinates.
    /// Z=0 corresponds to the slab bottom face.
    /// </summary>
    public static class CoverCalculator
    {
        public static double ComputeSideInsetMm(BarSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            return spec.CoverSideMm + spec.EffectiveDiameterMm * 0.5;
        }

        public static double ComputeCenterElevationFromBottomMm(SlabGeometryDto slab, BarSpec spec)
        {
            if (slab == null) throw new ArgumentNullException(nameof(slab));
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            double d = spec.EffectiveDiameterMm;
            double perpD = spec.PerpendicularBarDiameterMm > 0 ? spec.PerpendicularBarDiameterMm : 0;
            double layerOffset = 0;

            if (spec.LayerOrder >= 2)
            {
                // Layer 2+ shifts inward by perpendicular bar diameter (or own diameter) + required clear gap.
                double spacerBar = perpD > 0 ? perpD : d;
                layerOffset = (spec.LayerOrder - 1) * (spacerBar + spec.RequiredClearGapMm);
            }

            if (spec.Position == BarPosition.Bottom)
                return spec.CoverBottomMm + d * 0.5 + layerOffset;

            return slab.ThicknessMm - spec.CoverTopMm - d * 0.5 - layerOffset;
        }
    }
}

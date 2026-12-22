using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar
{
    /// <summary>
    /// Pure geometry, TCVN anchorage, stirrup station, and parsing helpers shared across
    /// straight-beam, curved-beam, and splice-preview commands (unit-testable without Revit).
    /// </summary>
    internal static class BeamRebarMath
    {
        // Revit internal feet. Allow roundoff, not a physical cover reduction.
        internal static bool FitsLayer(double position, double center, double diameter, double innerHalfHeight) =>
            Math.Abs(position - center) + diameter / 2.0 <= innerHalfHeight + 1e-9;

        // Signed distance beyond the beam end, in internal feet. Do not bridge a void.
        internal static double JointReach(double min, double max, double halfLength, int sign,
            double clearance, double inset)
        {
            double near = (sign < 0 ? -max : min) - halfLength;
            double far = (sign < 0 ? -min : max) - halfLength;
            return near <= 1e-6 && far > clearance ? far - clearance : -inset;
        }

        // TCVN 5574:2018, 10.3.7. Use the ribbed-bar limit conservatively.
        internal static double MinimumHookBendMm(double diameterMm)
        {
            if (!(diameterMm > 0) || double.IsInfinity(diameterMm))
                throw new ArgumentOutOfRangeException(nameof(diameterMm));
            return diameterMm * (diameterMm < 20 - 1e-8 ? 5 : 8);
        }

        internal static bool IsRightAngle(double angle) => Math.Abs(angle - Math.PI / 2) < 1e-6;

        // Keep opposing vertical legs apart (TCVN 5574:2018, 10.3.2).
        internal static double HookStaggerMm(double projection, double diameter, double centers)
        {
            double pitch = diameter + Math.Max(50, diameter);
            return centers - 2 * projection < pitch - 1e-6 ? pitch : 0;
        }

        // Parallel leg segments in the same local frame, dimensions in feet.
        internal static bool HookLegsClear(double lateral, double start, double end,
            double otherStart, double otherEnd, double pitch)
        {
            double gap = Math.Max(0, Math.Max(Math.Min(otherStart, otherEnd) - end,
                start - Math.Max(otherStart, otherEnd)));
            return lateral * lateral + gap * gap >= pitch * pitch - 1e-9;
        }

        internal static bool TryParseMm(string text, out double value)
        {
            string normalized = (text ?? string.Empty).Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return false;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static double CalculateTcvnRequiredAnchorageMm(double diameterMm, double concreteRbtMpa,
            double steelRsMpa, double bondEta1, double areaRatio, double alpha)
        {
            if (diameterMm <= 0 || concreteRbtMpa <= 0 || steelRsMpa <= 0 || bondEta1 <= 0 || areaRatio <= 0 || alpha <= 0 ||
                double.IsNaN(diameterMm) || double.IsInfinity(diameterMm) ||
                double.IsNaN(concreteRbtMpa) || double.IsInfinity(concreteRbtMpa) ||
                double.IsNaN(steelRsMpa) || double.IsInfinity(steelRsMpa) ||
                double.IsNaN(bondEta1) || double.IsInfinity(bondEta1) ||
                double.IsNaN(areaRatio) || double.IsInfinity(areaRatio) ||
                double.IsNaN(alpha) || double.IsInfinity(alpha))
            {
                throw new InvalidOperationException("Nhập Rbt, Rs, η1, As,cal/As,ef và α dương để tính neo TCVN 5574:2018.");
            }
            double eta2 = diameterMm >= 36.0 ? 0.9 : 1.0;
            // TCVN 5574:2018, 10.3.5.4–10.3.5.5.
            double baseLength = steelRsMpa * diameterMm / (4.0 * bondEta1 * eta2 * concreteRbtMpa);
            double calculated = alpha * baseLength * areaRatio;
            return Math.Max(calculated, Math.Max(Math.Max(15.0 * diameterMm, 200.0), 0.3 * baseLength));
        }

        internal static List<double> DeduplicateStations(IEnumerable<double> stations, double minTolerance)
        {
            if (stations == null) return new List<double>();
            double tol = Math.Max(1e-9, minTolerance);
            var sorted = stations.Where(s => !double.IsNaN(s) && !double.IsInfinity(s)).OrderBy(s => s).ToList();
            var merged = new List<double>(sorted.Count);
            foreach (double station in sorted)
            {
                if (merged.Count == 0 || station - merged[merged.Count - 1] > tol)
                    merged.Add(station);
            }
            return merged;
        }

        internal static List<double> CalculateSideBarElevations(double bottom, double top, double sideDia,
            double spacingMm, int requestedCount, double internalToMmFactor = 304.8)
        {
            double low = bottom + sideDia;
            double high = top - sideDia;
            int count = requestedCount;
            if (spacingMm > 0 && high > low)
            {
                double spanMm = (high - low) * internalToMmFactor;
                int spacingRows = Math.Max(1, (int)Math.Ceiling(spanMm / spacingMm) - 1);
                count = Math.Max(count, Math.Min(12, spacingRows));
            }
            if (high <= low || count < 1 || count > 12)
                return new List<double>();
            var heights = new List<double>(count);
            for (int i = 0; i < count; i++)
                heights.Add(low + (high - low) * (i + 1.0) / (count + 1.0));
            return heights;
        }

        internal static double CalculateCurvedHookMaxVerticalLeg(bool isTop, double elevationOffset,
            double centerOffsetZ, double beamHeight, double inset)
        {
            double bottomCore = centerOffsetZ - beamHeight / 2.0 + inset;
            double topCore = centerOffsetZ + beamHeight / 2.0 - inset;
            return isTop
                ? Math.Max(0, elevationOffset - bottomCore)
                : Math.Max(0, topCore - elevationOffset);
        }

        internal static List<double> CalculateSpliceJointStations(double length, double stock, double lap, bool stagger)
        {
            var joints = new List<double>();
            if (length <= stock) return joints;
            double advance = stock - lap;
            if (advance <= 0)
                throw new InvalidOperationException("Chiều dài nối phải nhỏ hơn chiều dài cây thép.");
            double station = stagger ? advance / 2.0 : advance;
            while (station + lap < length)
            {
                joints.Add(station);
                if (length - station <= stock) break;
                station += advance;
                if (joints.Count > 200)
                    throw new InvalidOperationException("Một thanh cần số mối nối vượt giới hạn preview.");
            }
            if (joints.Count == 0)
                joints.Add(stagger ? Math.Min(advance / 2.0, length - lap - 1e-6) : advance);
            return joints;
        }

        /// <summary>
        /// Classifies an intersecting beam relative to the host beam being reinforced:
        /// returns "Dầm chính gối" (supporting main girder) or "Dầm phụ giao" (secondary beam).
        /// </summary>
        internal static string ClassifyCrossingBeam(
            bool explicitSecondary,
            double hostWidthMm, double hostHeightMm, double hostBottomMm,
            double crossingWidthMm, double crossingHeightMm, double crossingBottomMm,
            string hostName = null, string crossingName = null)
        {
            const string mainKind = "Dầm chính gối";
            const string secondaryKind = "Dầm phụ giao";
            const double tolMm = 20.0;

            // Priority 1: Explicit manual pick via "Chọn dầm phụ giao..."
            if (explicitSecondary) return secondaryKind;

            // Priority 2: Physical geometry comparison (depth, bottom elevation, width)
            if (crossingHeightMm > hostHeightMm + tolMm) return mainKind;
            if (crossingBottomMm < hostBottomMm - tolMm) return mainKind;
            if (Math.Abs(crossingHeightMm - hostHeightMm) <= tolMm && crossingWidthMm > hostWidthMm + tolMm)
                return mainKind;

            if (crossingHeightMm < hostHeightMm - tolMm) return secondaryKind;
            if (crossingBottomMm > hostBottomMm + tolMm) return secondaryKind;
            if (Math.Abs(crossingHeightMm - hostHeightMm) <= tolMm && crossingWidthMm < hostWidthMm - tolMm)
                return secondaryKind;

            // Priority 3: Equal section tie-breaker by common Vietnamese/English naming hints
            bool crossingLooksMain = LooksLikeMainBeamName(crossingName);
            bool crossingLooksSecondary = LooksLikeSecondaryBeamName(crossingName);
            bool hostLooksMain = LooksLikeMainBeamName(hostName);
            bool hostLooksSecondary = LooksLikeSecondaryBeamName(hostName);
            if (crossingLooksMain && !crossingLooksSecondary && !hostLooksMain) return mainKind;
            if (hostLooksSecondary && !hostLooksMain && !crossingLooksSecondary) return mainKind;
            return secondaryKind;
        }

        private static bool LooksLikeMainBeamName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string upper = name.ToUpperInvariant();
            return upper.Contains("DẦM CHÍNH") || upper.Contains("DAM CHINH") ||
                   upper.Contains("MAIN BEAM") || upper.Contains("GIRDER") ||
                   System.Text.RegularExpressions.Regex.IsMatch(upper, @"(^|[^A-Z])DC([0-9_\-\s]|$)");
        }

        private static bool LooksLikeSecondaryBeamName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string upper = name.ToUpperInvariant();
            return upper.Contains("DẦM PHỤ") || upper.Contains("DAM PHU") ||
                   upper.Contains("SECONDARY") ||
                   System.Text.RegularExpressions.Regex.IsMatch(upper, @"(^|[^A-Z])DP([0-9_\-\s]|$)");
        }
    }
}

using System;

namespace KL.SlabRebar.Core.Units
{
    /// <summary>
    /// Exact unit conversions between engineering units (mm, m, mm2) and Revit internal feet.
    /// </summary>
    public static class UnitConverter
    {
        public const double MmPerFoot = 304.8;
        public const double FeetPerMm = 1.0 / 304.8;
        public const double MmPerMeter = 1000.0;

        public static double MmToFeet(double mm) => mm * FeetPerMm;
        public static double FeetToMm(double feet) => feet * MmPerFoot;
        public static double MmToMeters(double mm) => mm / MmPerMeter;
        public static double MetersToMm(double meters) => meters * MmPerMeter;
        public static double RoundMm(double mm, int decimals = 3) => Math.Round(mm, decimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Named geometry tolerances in millimeters. Never use unnamed magic numbers.
    /// </summary>
    public sealed class ToleranceConfig
    {
        public double PointMergeMm { get; set; } = 1.0;
        public double ShortCurveMm { get; set; } = 2.0; // Conservative vs Revit ShortCurveTolerance (~0.8 mm)
        public double AngleCosTolerance { get; set; } = 1e-6;
        public double FloatingBoundaryRatio { get; set; } = 1e-6;
        public double AreaEpsilonMm2 { get; set; } = 1.0;
        public double ArcTessellationSagittaMm { get; set; } = 2.0;
        public double PanelSnapMm { get; set; } = 15.0;
        public double CoverCheckToleranceMm { get; set; } = 0.5;
        public double UnitRoundTripMm { get; set; } = 1e-6;

        public static ToleranceConfig Default => new ToleranceConfig();
    }
}

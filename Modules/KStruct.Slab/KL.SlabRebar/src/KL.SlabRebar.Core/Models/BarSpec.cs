using System;
using System.Collections.Generic;

namespace KL.SlabRebar.Core.Models
{
    public enum LayerRole
    {
        BottomX,
        BottomY,
        TopX,
        TopY,
        Hat,
        Opening,
        Cantilever,
        Spacer,
        Custom
    }

    public enum BarPosition
    {
        Bottom,
        Top
    }

    public enum DirectionMode
    {
        X,
        Y,
        Other,
        Edge,
        Grid,
        Beam
    }

    public enum SpacingRuleType
    {
        MaxSpacing,
        NumberWithSpacing
    }

    public enum LayoutAlignment
    {
        Start,
        Center,
        End
    }

    public enum ExtensionMode
    {
        Explicit,
        SpanFraction
    }

    public enum RoundingPolicy
    {
        Nearest,
        Ceil,
        Floor
    }

    public enum ShapeKey
    {
        BottomHook,
        BottomStraight01,
        BottomStraight02,
        BottomStraight03,
        BottomStraight04,
        BottomHat,
        TopHat01,
        TopHat02,
        TopHat03,
        TopStraight,
        TwoLayers
    }

    public sealed class BarSpec
    {
        public int SerializationVersion { get; set; } = 1;
        public string BarTypeRef { get; set; } = string.Empty;
        public double NominalDiameterMm { get; set; } = 10.0;
        public double ModelDiameterMm { get; set; } = 10.0;
        public ShapeKey ShapeKey { get; set; } = ShapeKey.BottomStraight01;
        public double L1Mm { get; set; }
        public double L2Mm { get; set; }
        public double EL1Mm { get; set; }
        public double EL2Mm { get; set; }
        public double HookLengthMm { get; set; }
        public double BendRadiusMm { get; set; }
        public LayerRole Role { get; set; } = LayerRole.BottomX;
        public BarPosition Position { get; set; } = BarPosition.Bottom;
        public DirectionMode DirectionMode { get; set; } = DirectionMode.X;
        public double CoverTopMm { get; set; } = 25.0;
        public double CoverBottomMm { get; set; } = 25.0;
        public double CoverSideMm { get; set; } = 25.0;
        public double MinBarLengthMm { get; set; } = 0.0;
        public SpacingRuleType SpacingRule { get; set; } = SpacingRuleType.MaxSpacing;
        public double SpacingMm { get; set; } = 200.0;
        public int NumberOfPositions { get; set; }
        public bool IncludeFirst { get; set; } = true;
        public bool IncludeLast { get; set; } = true;
        public LayoutAlignment Alignment { get; set; } = LayoutAlignment.Start;
        public int LayerOrder { get; set; } = 1;
        public double RequiredClearGapMm { get; set; } = 0.0;
        public double PerpendicularBarDiameterMm { get; set; } = 0.0;
        public ExtensionMode ExtensionMode { get; set; } = ExtensionMode.Explicit;
        public double SpanLeftMm { get; set; }
        public double SpanRightMm { get; set; }
        public int SpanDivisorLeft { get; set; } = 4;
        public int SpanDivisorRight { get; set; } = 4;
        public double RoundingStepMm { get; set; } = 50.0;
        public RoundingPolicy RoundingPolicy { get; set; } = RoundingPolicy.Nearest;
        public bool ClipToSlab { get; set; } = true;
        public string HookStartRef { get; set; } = string.Empty;
        public string HookEndRef { get; set; } = string.Empty;
        public string ProjectRebarShapeName { get; set; } = string.Empty;
        public string PresetId { get; set; } = string.Empty;
        public bool IsEngineerApproved { get; set; } = false;

        /// <summary>
        /// Effective diameter for geometric cover positioning (model diameter preferred).
        /// </summary>
        public double EffectiveDiameterMm => ModelDiameterMm > 0 ? ModelDiameterMm : NominalDiameterMm;
    }

    public sealed class PickContext
    {
        public string HostUniqueId { get; set; } = string.Empty;
        public LocalFrame Frame { get; set; } = LocalFrame.WorldXY();
        public Point3D P1 { get; set; }
        public Point3D P2 { get; set; }
        public Point3D P3 { get; set; }
        public Point3D P4 { get; set; }
        public Point3D? P5 { get; set; }
        public Point3D? P6 { get; set; }
        public string PanelId { get; set; } = string.Empty;
        public Vector3D BarDirectionU { get; set; }
        public Vector3D DistributionDirectionV { get; set; }
        public double DistributionWidthMm { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
    }
}

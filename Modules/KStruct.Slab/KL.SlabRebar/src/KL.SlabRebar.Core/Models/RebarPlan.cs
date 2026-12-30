using System;
using System.Collections.Generic;

namespace KL.SlabRebar.Core.Models
{
    public enum ReviewSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class ReviewResult
    {
        public ReviewSeverity Severity { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public List<string> AffectedIds { get; set; } = new List<string>();
        public double? ExpectedValue { get; set; }
        public double? ActualValue { get; set; }
        public string Unit { get; set; } = string.Empty;
    }

    public enum BarCandidateStatus
    {
        Valid,
        SkippedShort,
        InvalidCover,
        InvalidShape,
        InvalidGeometry
    }

    public sealed class BarCandidate
    {
        public string CandidateId { get; set; } = Guid.NewGuid().ToString("N");
        public string HostUniqueId { get; set; } = string.Empty;
        public string PanelId { get; set; } = string.Empty;
        public LayerRole Role { get; set; }
        public ShapeKey ShapeKey { get; set; }
        public string BarTypeRef { get; set; } = string.Empty;
        public List<Segment3D> CenterlineCurves { get; set; } = new List<Segment3D>();
        public double ExpectedLengthMm { get; set; }
        public double DiameterMm { get; set; }
        public double ExpectedCoverBottomMm { get; set; }
        public double ExpectedCoverTopMm { get; set; }
        public double ExpectedCoverSideMm { get; set; }
        public double StationMm { get; set; }
        public string GroupingKey { get; set; } = string.Empty;
        public double PlannedSpacingMm { get; set; }
        public int BarCountInSet { get; set; } = 1;
        public BarCandidateStatus Status { get; set; } = BarCandidateStatus.Valid;
        public string DiagnosticMessage { get; set; } = string.Empty;
        public string LogicalGroupId { get; set; } = string.Empty;
    }

    public sealed class RebarPlan
    {
        public string PlanId { get; set; } = Guid.NewGuid().ToString("N");
        public string HostUniqueId { get; set; } = string.Empty;
        public string PanelId { get; set; } = string.Empty;
        public BarSpec Spec { get; set; }
        public List<BarCandidate> Candidates { get; set; } = new List<BarCandidate>();
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
        public double PlannedDistributionWidthMm { get; set; }
        public double PlannedSpacingMm { get; set; }
        public int PlannedCount { get; set; }
        public double RemainderMm { get; set; }
        public double ComputedEL1Mm { get; set; }
        public double ComputedEL2Mm { get; set; }
        public string ConfigHash { get; set; } = string.Empty;
        public string GeometryHash { get; set; } = string.Empty;

        public bool HasErrors => Diagnostics.Exists(d => d.Severity == ReviewSeverity.Error);
    }

    public sealed class OwnershipMetadata
    {
        public const string SchemaGuid = "8F2D6B4A-1C3E-4A9B-9E71-3F5D2A8C6001";
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public bool PluginManaged { get; set; }
        public string PluginVersion { get; set; } = "3.0.0-preview.1";
        public string DocumentIdentity { get; set; } = string.Empty;
        public string HostUniqueId { get; set; } = string.Empty;
        public string PanelId { get; set; } = string.Empty;
        public LayerRole Role { get; set; }
        public string LogicalGroupId { get; set; } = string.Empty;
        public string ConfigHash { get; set; } = string.Empty;
        public string GeometryHash { get; set; } = string.Empty;
        public string GenerationRunId { get; set; } = string.Empty;
        public string ElementUniqueId { get; set; } = string.Empty;
        public string ManagedDrawingId { get; set; } = string.Empty;
        public bool ModifiedByUser { get; set; }
    }

    public sealed class DistributionResult
    {
        public List<double> StationsMm { get; set; } = new List<double>();
        public int Count => StationsMm.Count;
        public double ActualSpacingMm { get; set; }
        public double EffectiveWidthMm { get; set; }
        public double RemainderMm { get; set; }
        public bool IsValid { get; set; }
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public sealed class PanelDto
    {
        public string PanelId { get; set; } = string.Empty;
        public string HostUniqueId { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public List<Point2D> Boundary { get; set; } = new List<Point2D>();
        public double AreaMm2 { get; set; }
        public double SpanXMm { get; set; }
        public double SpanYMm { get; set; }
        public bool IsSkipped { get; set; }
        public bool ReviewRequired { get; set; }
        public string ReviewReason { get; set; } = string.Empty;
        public Dictionary<LayerRole, BarSpec> RoleOverrides { get; set; } = new Dictionary<LayerRole, BarSpec>();
    }

    public sealed class BbsRow
    {
        public string BarMark { get; set; } = string.Empty;
        public string Partition { get; set; } = string.Empty;
        public string BarType { get; set; } = string.Empty;
        public ShapeKey ShapeKey { get; set; }
        public double DiameterMm { get; set; }
        public double UnitLengthMm { get; set; }
        public int Quantity { get; set; }
        public double TotalLengthM { get; set; }
        public double EstimatedMassKg { get; set; }
        public bool IsVaryingLength { get; set; }
        public string SourceGroupId { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
    }

    public sealed class TagPlacement
    {
        public string TargetElementId { get; set; } = string.Empty;
        public string LabelText { get; set; } = string.Empty;
        public Point2D AnchorViewMm { get; set; }
        public Point2D PlacedViewMm { get; set; }
        public double WidthViewMm { get; set; }
        public double HeightViewMm { get; set; }
        public bool IsVertical { get; set; }
        public bool ReviewRequired { get; set; }
        public string Diagnostic { get; set; } = string.Empty;
    }

    public sealed class ViewportItem
    {
        public string ViewId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
    }

    public sealed class PlacedViewport
    {
        public string ViewId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public double X { get; set; }
        public double Y { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public bool OutOfBounds { get; set; }
    }

    public sealed class SheetLayoutResult
    {
        public string SheetNumber { get; set; } = string.Empty;
        public string SheetName { get; set; } = string.Empty;
        public double SheetWidthMm { get; set; }
        public double SheetHeightMm { get; set; }
        public List<PlacedViewport> PlacedViewports { get; set; } = new List<PlacedViewport>();
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }
}

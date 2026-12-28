using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    public enum SlabPlanLayer
    {
        Bottom,
        Top,
        Hat,
        Opening,
        Unclassified
    }

    public enum RebarDisplayMode
    {
        All,
        FirstAndLast,
        Middle
    }

    public sealed class ExistingSlabRebarItem
    {
        public string ElementUniqueId { get; set; } = string.Empty;
        public string HostUniqueId { get; set; } = string.Empty;
        public string LevelUniqueId { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public double SlabBottomZMm { get; set; }
        public double SlabThicknessMm { get; set; }
        public double BarCenterZMm { get; set; }
        public double BarLengthMm { get; set; }
        public double SlabMaxSpanMm { get; set; }
        public double DiameterMm { get; set; }
        public double SpacingMm { get; set; }
        public int Quantity { get; set; }
        public bool HasVerticalLegDown { get; set; }
        public bool NearOpening { get; set; }
        public LayerRole? ManagedRole { get; set; }
        public Point2D MidPointXYMm { get; set; }
        public string LabelText { get; set; } = string.Empty;
    }

    public sealed class ClassifiedRebarGroup
    {
        public string LevelUniqueId { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public SlabPlanLayer Layer { get; set; }
        public List<ExistingSlabRebarItem> Items { get; set; } = new List<ExistingSlabRebarItem>();
    }

    public sealed class SlabRebarPlansOptions
    {
        public bool IncludeBottom { get; set; } = true;
        public bool IncludeTop { get; set; } = true;
        public bool IncludeHat { get; set; } = true;
        public bool IncludeOpening { get; set; } = false;
        public string ViewTemplateName { get; set; } = string.Empty;
        public int ViewScale { get; set; } = 50;
        public double CropMarginMm { get; set; } = 300.0;
        public RebarDisplayMode DisplayMode { get; set; } = RebarDisplayMode.Middle;
        public bool CreateTags { get; set; } = true;
        public bool UseMultiReferenceAnnotation { get; set; } = false;
        public string TagTypeName { get; set; } = string.Empty;
        public string MraTypeName { get; set; } = string.Empty;
        public bool CreateDimensions { get; set; } = true;
        public string DimensionTypeName { get; set; } = string.Empty;
        public bool CreateSheets { get; set; } = true;
        public string TitleBlockName { get; set; } = string.Empty;
        public string SheetPrefix { get; set; } = "KC";
        public double SheetWidthMm { get; set; } = 841.0;
        public double SheetHeightMm { get; set; } = 594.0;
        public bool PreserveManualAnnotations { get; set; } = true;
        public bool RebuildManagedTags { get; set; } = false;
    }

    public sealed class PlannedPlanView
    {
        public string OwnershipKey { get; set; } = string.Empty;
        public string LevelUniqueId { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public SlabPlanLayer Layer { get; set; }
        public string ViewName { get; set; } = string.Empty;
        public string ProposedSheetNumber { get; set; } = string.Empty;
        public string ProposedSheetName { get; set; } = string.Empty;
        public List<ExistingSlabRebarItem> RebarItems { get; set; } = new List<ExistingSlabRebarItem>();
        public List<TagPlacement> TagPlacements { get; set; } = new List<TagPlacement>();
        public bool WillUpdateExisting { get; set; }
    }

    public sealed class SlabRebarPlansPreview
    {
        public List<PlannedPlanView> Views { get; set; } = new List<PlannedPlanView>();
        public List<SheetLayoutResult> Sheets { get; set; } = new List<SheetLayoutResult>();
        public int TotalRebarSets { get; set; }
        public int TotalPlannedTags { get; set; }
        public int ReviewRequiredTags { get; set; }
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public sealed class SlabRebarPlansExecutionReport
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public int CreatedViews { get; set; }
        public int UpdatedViews { get; set; }
        public int CreatedSheets { get; set; }
        public int CreatedTags { get; set; }
        public int PreservedManualTags { get; set; }
        public int CreatedDimensions { get; set; }
        public int ReviewRequiredTags { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
    }
}

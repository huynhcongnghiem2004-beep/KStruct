using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Application.Ports
{
    public interface IPluginLogger
    {
        void Info(string message);
        void Warn(string message);
        void Error(string message, Exception ex = null);
    }

    public interface ISlabGeometryReader
    {
        SlabGeometryDto ReadSlab(string hostUniqueId);
    }

    public interface IBoundaryProcessor
    {
        ValidRegionResult BuildValidRegion(SlabGeometryDto slab, double sideInsetMm);
    }

    public interface ICurveClipper
    {
        ClipResult Clip(Segment2D line, ValidRegionResult region);
    }

    public interface IShapeFactory
    {
        KL.SlabRebar.Core.Shapes.ShapeBuildResult BuildCurves(Segment3D mainSpan, Vector3D normal, BarSpec spec, double slabThicknessMm);
    }

    public interface IDistributionEngine
    {
        DistributionResult Compute(double widthMm, BarSpec spec);
    }

    public interface ICoverValidator
    {
        List<ReviewResult> Validate(SlabGeometryDto slab, BarSpec spec, IReadOnlyList<BarCandidate> candidates);
    }

    public sealed class CreateRebarResult
    {
        public bool Success { get; set; }
        public List<string> CreatedElementIds { get; set; } = new List<string>();
        public List<string> MatchedShapeNames { get; set; } = new List<string>();
        public int ActualBarCount { get; set; }
        public double ActualSpacingMm { get; set; }
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public interface IRebarFactory
    {
        CreateRebarResult CreateNativeRebar(RebarPlan plan, OwnershipMetadata metadata);
    }

    public interface IRebarRepository
    {
        List<OwnershipMetadata> ReadByHost(string hostUniqueId);
        void SaveOwnership(string elementUniqueId, OwnershipMetadata metadata);
        void DeleteManagedElements(IReadOnlyList<string> elementUniqueIds);
    }

    public interface IPanelDetector
    {
        List<PanelDto> DetectPanels(SlabGeometryDto slab);
    }

    public interface IPreviewService
    {
        void ShowPreview(RebarPlan plan);
        void ClearPreview();
    }

    public sealed class DrawingGenerationRequest
    {
        public string ScopeHostUniqueId { get; set; } = string.Empty;
        public string TitleBlockName { get; set; } = string.Empty;
        public string SheetPrefix { get; set; } = "KC";
        public double SheetWidthMm { get; set; } = 841; // A1
        public double SheetHeightMm { get; set; } = 594;
        public double ViewScale { get; set; } = 50;
        public double SteelDensityKgPerM3 { get; set; } = 7850;
        public string OutputDirectory { get; set; } = string.Empty;
        public bool ExportPdf { get; set; } = true;
        public bool ExportDwg { get; set; } = false;
        public bool ExportExcel { get; set; } = true;
        public bool PreserveManualAnnotations { get; set; } = true;
        public bool RebuildManagedTags { get; set; } = false;
    }

    public sealed class DrawingGenerationResult
    {
        public bool Success { get; set; }
        public int CreatedViews { get; set; }
        public int CreatedSheets { get; set; }
        public int PlacedTags { get; set; }
        public int ReviewRequiredTags { get; set; }
        public List<BbsRow> BbsRows { get; set; } = new List<BbsRow>();
        public List<SheetLayoutResult> Sheets { get; set; } = new List<SheetLayoutResult>();
        public List<string> ExportedFiles { get; set; } = new List<string>();
        public List<ReviewResult> Diagnostics { get; set; } = new List<ReviewResult>();
    }

    public interface IDrawingService
    {
        DrawingGenerationResult Generate(DrawingGenerationRequest request, IReadOnlyList<BarCandidate> candidates);
    }

    public interface IExportService
    {
        string ExportBbsExcel(IReadOnlyList<BbsRow> rows, string outputPath);
        List<string> ExportSheetsPdf(IReadOnlyList<string> sheetNumbers, string outputDirectory);
        List<string> ExportSheetsDwg(IReadOnlyList<string> sheetNumbers, string outputDirectory);
    }

    public interface IPresetStore
    {
        void Save(string presetId, BarSpec spec);
        BarSpec Load(string presetId);
        List<string> ListIds();
    }
}

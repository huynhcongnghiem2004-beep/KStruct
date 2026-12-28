using System.Collections.Generic;
using System.IO;
using System.Linq;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Application.Services;
using KL.SlabRebar.Core.Documentation;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Application.UseCases
{
    public sealed class GenerateShopDrawingUseCase
    {
        private readonly BbsCalculator _bbsCalculator = new BbsCalculator();
        private readonly TagLayoutEngine _tagLayout = new TagLayoutEngine();
        private readonly SheetPacker _sheetPacker = new SheetPacker();
        private readonly IDrawingService _drawingService;
        private readonly IExportService _exportService;

        public GenerateShopDrawingUseCase(IDrawingService drawingService = null, IExportService exportService = null)
        {
            _drawingService = drawingService;
            _exportService = exportService;
        }

        public DrawingGenerationResult Execute(DrawingGenerationRequest request, IReadOnlyList<BarCandidate> candidates)
        {
            var valid = (candidates ?? new List<BarCandidate>()).Where(c => c.Status == BarCandidateStatus.Valid).ToList();
            var bbs = _bbsCalculator.Build(valid, request.SteelDensityKgPerM3, request.SheetPrefix);

            // Group sheets by role that actually has data (spec section 7.4).
            var sheetItems = new List<ViewportItem>();
            var roles = valid.Select(c => c.Role).Distinct().OrderBy(r => r).ToList();
            foreach (var role in roles)
            {
                sheetItems.Add(new ViewportItem
                {
                    ViewId = $"VIEW-{role}",
                    Title = $"Mặt bằng thép {role}",
                    WidthMm = 360,
                    HeightMm = 240
                });
            }

            var sheetLayout = _sheetPacker.Pack(
                $"{request.SheetPrefix}-01",
                "Bộ bản vẽ thép sàn",
                request.SheetWidthMm,
                request.SheetHeightMm,
                marginMm: 20,
                gapMm: 15,
                sheetItems);

            var tagRequests = valid.Take(20).Select((c, i) => new TagPlacement
            {
                TargetElementId = c.CandidateId,
                LabelText = $"Ø{c.DiameterMm:0}a{c.PlannedSpacingMm:0}",
                AnchorViewMm = new Point2D(0, i * 120),
                WidthViewMm = 800,
                HeightViewMm = 250
            }).ToList();
            var placedTags = _tagLayout.Layout(tagRequests, request.ViewScale);

            var result = _drawingService != null
                ? _drawingService.Generate(request, valid)
                : new DrawingGenerationResult
                {
                    Success = true,
                    CreatedViews = sheetItems.Count,
                    CreatedSheets = sheetItems.Count > 0 ? 1 : 0,
                    PlacedTags = placedTags.Count,
                    ReviewRequiredTags = placedTags.Count(t => t.ReviewRequired),
                    BbsRows = bbs,
                    Sheets = new List<SheetLayoutResult> { sheetLayout }
                };

            if (result.BbsRows.Count == 0) result.BbsRows = bbs;
            if (result.Sheets.Count == 0) result.Sheets.Add(sheetLayout);

            if (request.ExportExcel && !string.IsNullOrWhiteSpace(request.OutputDirectory))
            {
                string xlsxPath = Path.Combine(request.OutputDirectory, $"{request.SheetPrefix}_BBS.xlsx");
                string written = _exportService != null
                    ? _exportService.ExportBbsExcel(result.BbsRows, xlsxPath)
                    : SimpleXlsxWriter.WriteBbsWorkbook(result.BbsRows, xlsxPath);
                if (!string.IsNullOrEmpty(written)) result.ExportedFiles.Add(written);
            }

            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using KL.SlabRebar.Application.Services;
using KL.SlabRebar.Application.UseCases;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Revit2024.Geometry;
using KL.SlabRebar.Revit2024.Ownership;
using KL.SlabRebar.Revit2024.Panels;
using KL.SlabRebar.Revit2024.Preview;
using KL.SlabRebar.Revit2024.Rebar;
using KL.SlabRebar.UI.ViewModels;
using KL.SlabRebar.UI.Views;

namespace KL.SlabRebar.Revit2024.Commands
{
    [Transaction(TransactionMode.Manual)]
    public sealed class SlabRebarCommand : IExternalCommand
    {
        private static double ReadFloorCoverMm(Document doc, Floor floor, BuiltInParameter coverParam)
        {
            var p = floor.get_Parameter(coverParam);
            if (p == null) return 0;
            var coverType = doc.GetElement(p.AsElementId()) as RebarCoverType;
            return coverType != null ? KL.SlabRebar.Core.Units.UnitConverter.FeetToMm(coverType.CoverDistance) : 0;
        }

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiDoc = commandData.Application.ActiveUIDocument;
                var doc = uiDoc.Document;
                var logger = new FilePluginLogger();

                var barTypes = new FilteredElementCollector(doc)
                    .OfClass(typeof(RebarBarType))
                    .Cast<RebarBarType>()
                    .Select(t => t.Name)
                    .OrderBy(n => n)
                    .ToList();

                var projectShapes = new FilteredElementCollector(doc)
                    .OfClass(typeof(RebarShape))
                    .Cast<RebarShape>()
                    .Where(s => s.RebarStyle == RebarStyle.Standard)
                    .Select(s => s.Name)
                    .OrderBy(n => n)
                    .ToList();

                var projectHooks = new FilteredElementCollector(doc)
                    .OfClass(typeof(RebarHookType))
                    .Cast<RebarHookType>()
                    .Select(h => h.Name)
                    .OrderBy(n => n)
                    .ToList();

                var detectedShapes = ProjectRebarShapeScanner.Scan(doc);

                var vm = new SlabRebarViewModel();
                vm.LoadProjectBarTypes(barTypes);
                vm.LoadProjectRebarShapes(projectShapes);
                vm.LoadProjectHookTypes(projectHooks);
                vm.SetDetectedProjectShapes(
                    detectedShapes.StraightNoHook,
                    detectedShapes.StraightHook180Both,
                    detectedShapes.HatTwoLegs90,
                    detectedShapes.HatOneLeg90);
                KL.SlabRebar.UI.Services.UiSettingsStore.LoadSlabRebarSettings(vm);
                var window = new SlabRebarWindow(vm);
                window.PreviewRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabRebarSettings(vm);
                window.CreateRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabRebarSettings(vm);
                window.Closed += (_, __) => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabRebarSettings(vm);
                var runner = new ExternalEventRunner();
                List<RebarPlan> lastPlans = new List<RebarPlan>();
                RevitPreviewService previewService = null;

                window.Closed += (_, __) => runner.Run(_ =>
                {
                    previewService?.Dispose();
                    previewService = null;
                });

                window.PreviewRequested += () => runner.Run(app =>
                {
                    try
                    {
                        var activeUiDoc = app.ActiveUIDocument;
                        var floorRef = activeUiDoc.Selection.PickObject(ObjectType.Element, "Chọn sàn kết cấu (Floor)");
                        var floor = activeUiDoc.Document.GetElement(floorRef) as Floor;
                        if (floor == null)
                        {
                            vm.StatusMessage = "Đối tượng được chọn không phải Floor.";
                            return;
                        }

                        previewService?.Dispose();
                        previewService = new RevitPreviewService(activeUiDoc);

                        var reader = new RevitSlabGeometryReader(activeUiDoc.Document);
                        var slab = reader.ReadSlab(floor.UniqueId);
                        vm.PreviewSlabThicknessMm = slab.ThicknessMm;

                        string clampNote = string.Empty;
                        if (vm.UsesL1L2 && slab.ThicknessMm > 0)
                        {
                            double maxLeg = Math.Floor(Math.Max(0, slab.ThicknessMm - vm.CoverTopMm - vm.CoverBottomMm - vm.DiameterMm));
                            if (maxLeg >= 20)
                            {
                                bool clamped = false;
                                if (vm.L1Mm > maxLeg) { vm.L1Mm = maxLeg; clamped = true; }
                                if (vm.L2Mm > maxLeg) { vm.L2Mm = maxLeg; clamped = true; }
                                if (clamped) clampNote = $" (đã tự co chân mũ L1/L2 ≤ {maxLeg:0} mm theo chiều dày sàn {slab.ThicknessMm:0} mm)";
                            }
                        }

                        var specs = vm.ToBarSpecs();
                        // Sync minimum cover with the host Floor's Revit Rebar Cover so Revit's
                        // Rebar Constraint Manager cannot push Layer 1 up into Layer 2.
                        double hostCoverTopMm = ReadFloorCoverMm(activeUiDoc.Document, floor, BuiltInParameter.CLEAR_COVER_TOP);
                        double hostCoverBotMm = ReadFloorCoverMm(activeUiDoc.Document, floor, BuiltInParameter.CLEAR_COVER_BOTTOM);
                        double hostCoverSideMm = ReadFloorCoverMm(activeUiDoc.Document, floor, BuiltInParameter.CLEAR_COVER_OTHER);
                        bool coverSynced = false;
                        foreach (var sp in specs)
                        {
                            if (hostCoverTopMm > sp.CoverTopMm) { sp.CoverTopMm = hostCoverTopMm; coverSynced = true; }
                            if (hostCoverBotMm > sp.CoverBottomMm) { sp.CoverBottomMm = hostCoverBotMm; coverSynced = true; }
                            if (hostCoverSideMm > sp.CoverSideMm) { sp.CoverSideMm = hostCoverSideMm; coverSynced = true; }
                        }
                        if (coverSynced)
                            clampNote += $" (đã đồng bộ cover theo Floor: trên {hostCoverTopMm:0}/dưới {hostCoverBotMm:0}/cạnh {hostCoverSideMm:0} mm)";

                        lastPlans.Clear();
                        var combinedPreview = new RebarPlan
                        {
                            HostUniqueId = slab.HostUniqueId,
                            Spec = specs[0]
                        };

                        var useCase = new DrawSlabRebarUseCase(
                            new RevitRebarFactory(activeUiDoc.Document, new RevitRebarRepository(activeUiDoc.Document)),
                            null,
                            logger);

                        int totalValid = 0;
                        int totalDiags = 0;
                        foreach (var sp in specs)
                        {
                            var p = useCase.BuildPlan(slab, null, sp);
                            lastPlans.Add(p);
                            combinedPreview.Candidates.AddRange(p.Candidates);
                            totalValid += p.Candidates.Count(c => c.Status == BarCandidateStatus.Valid);
                            totalDiags += p.Diagnostics.Count;
                        }

                        previewService.ShowPreview(combinedPreview);
                        vm.StatusMessage = $"Preview ({specs.Count} lớp, Shape: {vm.SelectedProjectRebarShape}): {totalValid} thanh hợp lệ, {totalDiags} chẩn đoán.{clampNote}";
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        vm.StatusMessage = "Đã hủy chọn sàn.";
                    }
                    catch (Exception ex)
                    {
                        logger.Error("Preview failed", ex);
                        vm.StatusMessage = $"Lỗi preview: {ex.Message}";
                    }
                });

                window.CreateRequested += () => runner.Run(app =>
                {
                    if (lastPlans.Count == 0)
                    {
                        vm.StatusMessage = "Hãy bấm 'Xem trước' trước khi tạo Rebar.";
                        return;
                    }

                    // Guard against stale preview if user modified UI parameters after Preview.
                    var currentSpecs = vm.ToBarSpecs();
                    if (currentSpecs.Count != lastPlans.Count)
                    {
                        vm.StatusMessage = "Số lớp (X/Y) đã thay đổi sau lần xem trước. Hãy bấm 'Xem trước' lại.";
                        return;
                    }
                    for (int i = 0; i < currentSpecs.Count; i++)
                    {
                        string currentHash = KL.SlabRebar.Core.Ownership.OwnershipHasher.ComputeConfigHash(currentSpecs[i]);
                        if (lastPlans[i].ConfigHash != currentHash)
                        {
                            vm.StatusMessage = "Thông số đã thay đổi sau lần xem trước. Hãy bấm 'Xem trước' lại trước khi tạo Rebar.";
                            return;
                        }
                    }

                    var activeDoc = app.ActiveUIDocument.Document;
                    var repo = new RevitRebarRepository(activeDoc);
                    var useCase = new DrawSlabRebarUseCase(new RevitRebarFactory(activeDoc, repo), null, logger);
                    int totalSets = 0;
                    int totalBars = 0;
                    var matchedShapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var errors = new List<string>();
                    foreach (var p in lastPlans)
                    {
                        var result = useCase.CommitPlan(p);
                        if (result.Success)
                        {
                            totalSets += result.CreatedElementIds.Count;
                            totalBars += result.ActualBarCount;
                            foreach (var sn in result.MatchedShapeNames) matchedShapes.Add(sn);
                        }
                        else
                        {
                            errors.AddRange(result.Diagnostics.Select(d => d.Message));
                        }
                    }

                    if (totalSets > 0)
                        previewService?.ClearPreview();
                    string shapesLabel = matchedShapes.Count > 0 ? string.Join(", ", matchedShapes.OrderBy(n => n)) : "Không rõ";
                    vm.StatusMessage = errors.Count == 0
                        ? $"Đã tạo {totalSets} bộ Rebar ({totalBars} thanh) — RebarShape Revit: {shapesLabel}."
                        : $"Tạo {totalSets} bộ ({totalBars} thanh, Shape: {shapesLabel}); lỗi: {string.Join("; ", errors)}";
                });

                window.DetectPanelsRequested += () => runner.Run(app =>
                {
                    try
                    {
                        var activeUiDoc = app.ActiveUIDocument;
                        var floorRef = activeUiDoc.Selection.PickObject(ObjectType.Element, "Chọn sàn để nhận diện ô sàn (Panel)");
                        var floor = activeUiDoc.Document.GetElement(floorRef) as Floor;
                        if (floor == null)
                        {
                            vm.PanelSummaryText = "Đối tượng được chọn không phải Floor.";
                            return;
                        }

                        var reader = new RevitSlabGeometryReader(activeUiDoc.Document);
                        var slab = reader.ReadSlab(floor.UniqueId);
                        var detector = new RevitPanelDetector(activeUiDoc.Document);
                        var panels = detector.DetectPanels(slab);

                        vm.DetectedPanelLines.Clear();
                        foreach (var p in panels)
                            vm.DetectedPanelLines.Add($"{p.Label}: {p.SpanXMm:0}×{p.SpanYMm:0} mm ({p.AreaMm2 / 1e6:F2} m²) {(p.ReviewRequired ? "[REVIEW]" : "")}");

                        vm.PanelSummaryText = $"Host '{floor.Name}': nhận diện {panels.Count} ô sàn (đã lọc dầm theo cao độ Z).";
                        vm.StatusMessage = vm.PanelSummaryText;
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        vm.StatusMessage = "Đã hủy chọn sàn.";
                    }
                    catch (Exception ex)
                    {
                        vm.PanelSummaryText = $"Lỗi quét ô sàn: {ex.Message}";
                    }
                });

                window.ReviewRequested += () => runner.Run(app =>
                {
                    vm.ReviewLines.Clear();
                    var floors = new FilteredElementCollector(app.ActiveUIDocument.Document).OfClass(typeof(Floor)).Cast<Floor>().ToList();
                    int hostCount = floors.Count(f => RebarHostData.IsValidHost(f));
                    vm.ReviewLines.Add($"Mô hình: {floors.Count} Floor ({hostCount} sàn kết cấu hợp lệ, {floors.Count - hostCount} sàn hoàn thiện/khác).");

                    int warnCount = 0;
                    int errCount = 0;
                    foreach (var p in lastPlans)
                    {
                        foreach (var d in p.Diagnostics)
                        {
                            if (d.Severity == ReviewSeverity.Error) errCount++;
                            else if (d.Severity == ReviewSeverity.Warning) warnCount++;
                            vm.ReviewLines.Add($"[{d.Severity}] {d.Code}: {d.Message}");
                        }
                    }

                    vm.ReviewSummaryText = lastPlans.Count == 0
                        ? $"Đã quét {hostCount} sàn kết cấu. Hãy bấm 'Xem trước' để kiểm tra chi tiết thép."
                        : $"Kiểm tra {lastPlans.Count} lớp preview: {errCount} lỗi, {warnCount} cảnh báo.";
                    vm.StatusMessage = vm.ReviewSummaryText;
                });

                window.Show();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class PanelManagerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiDoc = commandData.Application.ActiveUIDocument;
            var doc = uiDoc.Document;
            try
            {
                var floorRef = uiDoc.Selection.PickObject(ObjectType.Element, "Chọn sàn để nhận diện ô sàn (Panel)");
                var floor = doc.GetElement(floorRef) as Floor;
                if (floor == null)
                {
                    TaskDialog.Show("KL Panel Manager", "Đối tượng được chọn không phải Floor.");
                    return Result.Cancelled;
                }

                var reader = new RevitSlabGeometryReader(doc);
                var slab = reader.ReadSlab(floor.UniqueId);
                var detector = new RevitPanelDetector(doc);
                var panels = detector.DetectPanels(slab);
                TaskDialog.Show("KL Panel Manager",
                    $"Nhận diện được {panels.Count} ô sàn trên host {floor.Name}.\n" +
                    string.Join("\n", panels.Select(p => $"- {p.Label}: {p.SpanXMm:0}×{p.SpanYMm:0} mm {(p.ReviewRequired ? "[REVIEW]" : "")}")));
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ReviewCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var doc = commandData.Application.ActiveUIDocument.Document;
            var floors = new FilteredElementCollector(doc).OfClass(typeof(Floor)).Cast<Floor>().ToList();
            TaskDialog.Show("KL Review", $"Mô hình hiện có {floors.Count} sàn (Floor). Chọn sàn qua Slab Rebar để chạy kiểm tra cover & va chạm chi tiết.");
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ShopDrawingCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var doc = commandData.Application.ActiveUIDocument.Document;
                var service = new KL.SlabRebar.Revit2024.Plans.RevitSlabRebarPlansService(doc);
                var vm = new SlabRebarPlansViewModel();
                vm.LoadLevels(service.GetLevelsWithSlabRebar());
                vm.LoadProjectOptions(
                    service.GetPlanViewTypeNames(),
                    service.GetViewTemplateNames(),
                    service.GetRebarTagTypeNames(),
                    service.GetMraTypeNames(),
                    service.GetDimensionTypeNames(),
                    service.GetTitleBlockNames());
                KL.SlabRebar.UI.Services.UiSettingsStore.LoadSlabPlansSettings(vm);

                var window = new SlabRebarPlansWindow(vm);
                window.PreviewRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.UpdateRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.GenerateRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.ExportBbsRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.ExportPdfRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.ExportDwgRequested += () => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                window.Closed += (_, __) => KL.SlabRebar.UI.Services.UiSettingsStore.SaveSlabPlansSettings(vm);
                var runner = new ExternalEventRunner();
                var builder = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder();
                KL.SlabRebar.Core.Plans.SlabRebarPlansPreview lastPreview = null;
                List<string> lastGeneratedSheetNumbers = new List<string>();
                System.Threading.CancellationTokenSource cts = null;

                window.PreviewRequested += () => runner.Run(app =>
                {
                    try
                    {
                        var activeDoc = app.ActiveUIDocument.Document;
                        var svc = new KL.SlabRebar.Revit2024.Plans.RevitSlabRebarPlansService(activeDoc);
                        var items = svc.ScanExistingSlabRebar();
                        var (openings, spots) = svc.ScanOpeningsAndSpots();
                        var existingKeys = svc.GetExistingManagedViewKeys();
                        lastPreview = builder.BuildPreview(items, vm.ToOptions(), existingKeys, openings, spots);
                        vm.ApplyPreview(lastPreview);
                        vm.StatusMessage = $"Đã quét {items.Count} bộ thép sàn, {openings.Count} lỗ mở trên {vm.Levels.Count} tầng.";
                    }
                    catch (Exception ex)
                    {
                        vm.StatusMessage = $"Lỗi xem trước: {ex.Message}";
                    }
                });

                void ExecutePlans(bool updateExistingOnly)
                {
                    runner.Run(app =>
                    {
                        try
                        {
                            cts?.Cancel();
                            cts = new System.Threading.CancellationTokenSource();
                            var activeDoc = app.ActiveUIDocument.Document;
                            var svc = new KL.SlabRebar.Revit2024.Plans.RevitSlabRebarPlansService(activeDoc);
                            var opts = vm.ToOptions();
                            if (updateExistingOnly)
                            {
                                opts.UpdateExistingOnly = true;
                                opts.RebuildManagedTags = true;
                            }

                            var existingKeys = svc.GetExistingManagedViewKeys();
                            var items = svc.ScanExistingSlabRebar();
                            var (openings, spots) = svc.ScanOpeningsAndSpots();
                            var preview = builder.BuildPreview(items, opts, existingKeys, openings, spots);
                            lastPreview = preview;
                            vm.ApplyPreview(preview);

                            if (updateExistingOnly && preview.Views.Count == 0)
                            {
                                vm.StatusMessage = "Chưa có bản vẽ thép sàn nào đã tạo trên tầng/lớp đang chọn để cập nhật. Hãy bấm 'Tạo / Cập nhật' cho lần đầu.";
                                return;
                            }

                            var report = svc.Execute(preview, opts, (pct, msg) =>
                            {
                                vm.ProgressPercent = pct;
                                vm.StatusMessage = msg;
                            }, cts.Token);

                            if (report.Success)
                                lastGeneratedSheetNumbers = report.GeneratedSheetNumbers.ToList();

                            vm.StatusMessage = report.Cancelled
                                ? "Đã hủy thao tác (rollback an toàn)."
                                : report.Success
                                    ? (updateExistingOnly
                                        ? $"Đã cập nhật {report.UpdatedViews} mặt bằng hiện có: làm mới +{report.CreatedDistributionSymbols} đường rải <---•--->, +{report.CreatedTags} tag (giữ {report.PreservedManualTags} tag tay), +{report.CreatedDimensions} dim lưới, +{report.CreatedOpeningCrosses} lỗ mở X, +{report.CreatedSpotElevations} cao độ sàn."
                                        : $"Hoàn tất: +{report.CreatedViews} view mới ({report.UpdatedViews} cập nhật), +{report.CreatedSheets} sheet, +{report.CreatedDistributionSymbols} đường rải <---•--->, +{report.CreatedTags} tag (giữ {report.PreservedManualTags} tag tay), +{report.CreatedDimensions} dim lưới, +{report.CreatedOpeningCrosses} lỗ mở X, +{report.CreatedSpotElevations} cao độ sàn.")
                                    : $"Lỗi: {string.Join("; ", report.Errors)}";
                            if (report.Warnings.Count > 0)
                                vm.StatusMessage += " " + string.Join("; ", report.Warnings);
                        }
                        catch (Exception ex)
                        {
                            vm.StatusMessage = updateExistingOnly
                                ? $"Lỗi cập nhật bản vẽ: {ex.Message}"
                                : $"Lỗi tạo bản vẽ: {ex.Message}";
                        }
                    });
                }

                window.UpdateRequested += () => ExecutePlans(updateExistingOnly: true);
                window.GenerateRequested += () => ExecutePlans(updateExistingOnly: false);

                window.ExportBbsRequested += () => runner.Run(app =>
                {
                    try
                    {
                        var activeDoc = app.ActiveUIDocument.Document;
                        var svc = new KL.SlabRebar.Revit2024.Plans.RevitSlabRebarPlansService(activeDoc);
                        if (lastPreview == null || lastPreview.BbsRows.Count == 0)
                        {
                            var items = svc.ScanExistingSlabRebar();
                            var (openings, spots) = svc.ScanOpeningsAndSpots();
                            lastPreview = builder.BuildPreview(items, vm.ToOptions(), svc.GetExistingManagedViewKeys(), openings, spots);
                            vm.ApplyPreview(lastPreview);
                        }
                        if (lastPreview.BbsRows.Count == 0)
                        {
                            vm.StatusMessage = "Không có dữ liệu thép sàn để xuất BBS.";
                            return;
                        }

                        var dlg = new Microsoft.Win32.SaveFileDialog
                        {
                            Title = "Xuất Bảng Thống Kê Thép Sàn (BBS)",
                            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                            FileName = $"{(string.IsNullOrWhiteSpace(vm.SheetPrefix) ? "KC" : vm.SheetPrefix.Trim())}_BBS_SlabRebar.xlsx"
                        };
                        if (dlg.ShowDialog() != true) return;

                        var exporter = new KL.SlabRebar.Revit2024.Documentation.RevitExportService(activeDoc);
                        string written = exporter.ExportBbsExcel(lastPreview.BbsRows, dlg.FileName);
                        vm.StatusMessage = $"Đã xuất BBS ({lastPreview.BbsRows.Count} dòng, ~{lastPreview.TotalEstimatedMassKg:0.0} kg): {written}";
                    }
                    catch (Exception ex)
                    {
                        vm.StatusMessage = $"Lỗi xuất BBS: {ex.Message}";
                    }
                });

                void ExportSheets(bool isPdf)
                {
                    runner.Run(app =>
                    {
                        try
                        {
                            var activeDoc = app.ActiveUIDocument.Document;
                            var sheetNumbers = lastGeneratedSheetNumbers.Count > 0
                                ? lastGeneratedSheetNumbers
                                : (lastPreview?.Sheets.Select(s => s.SheetNumber).Where(n => !string.IsNullOrEmpty(n)).ToList() ?? new List<string>());
                            if (sheetNumbers.Count == 0)
                            {
                                vm.StatusMessage = "Chưa có Sheet nào được tạo. Hãy nhấn 'Tạo / Cập nhật' trước khi xuất.";
                                return;
                            }

                            string ext = isPdf ? "pdf" : "dwg";
                            var dlg = new Microsoft.Win32.SaveFileDialog
                            {
                                Title = isPdf ? "Chọn thư mục lưu file PDF" : "Chọn thư mục lưu file DWG",
                                Filter = isPdf ? "PDF Files (*.pdf)|*.pdf" : "DWG Files (*.dwg)|*.dwg",
                                FileName = $"{(string.IsNullOrWhiteSpace(vm.SheetPrefix) ? "KC" : vm.SheetPrefix.Trim())}_SlabRebar.{ext}"
                            };
                            if (dlg.ShowDialog() != true) return;

                            string outDir = System.IO.Path.GetDirectoryName(dlg.FileName);
                            var exporter = new KL.SlabRebar.Revit2024.Documentation.RevitExportService(activeDoc);
                            var files = isPdf
                                ? exporter.ExportSheetsPdf(sheetNumbers, outDir)
                                : exporter.ExportSheetsDwg(sheetNumbers, outDir);
                            vm.StatusMessage = files.Count > 0
                                ? $"Đã xuất {files.Count} file {ext.ToUpperInvariant()} vào {outDir}"
                                : $"Không tìm thấy Sheet khớp ({string.Join(", ", sheetNumbers)}) trong mô hình để xuất {ext.ToUpperInvariant()}.";
                        }
                        catch (Exception ex)
                        {
                            vm.StatusMessage = $"Lỗi xuất { (isPdf ? "PDF" : "DWG") }: {ex.Message}";
                        }
                    });
                }

                window.ExportPdfRequested += () => ExportSheets(isPdf: true);
                window.ExportDwgRequested += () => ExportSheets(isPdf: false);

                window.CancelRequested += () => cts?.Cancel();
                window.Show();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class UpdateShopDrawingCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc == null || uiDoc.Document == null || uiDoc.Document.IsFamilyDocument)
                    return Result.Cancelled;

                var doc = uiDoc.Document;
                var service = new KL.SlabRebar.Revit2024.Plans.RevitSlabRebarPlansService(doc);
                var targetKeys = service.ResolveTargetManagedViewKeysForUpdate(doc.ActiveView, out string scopeDesc);
                if (targetKeys.Count == 0)
                {
                    TaskDialog.Show("Cập nhật bản vẽ thép sàn",
                        "Chưa tìm thấy bản vẽ thép sàn nào đã tạo để cập nhật.\n" +
                        "Hãy mở lệnh 'Bản vẽ thép sàn' để tạo bản vẽ lần đầu.");
                    return Result.Cancelled;
                }

                var vm = new SlabRebarPlansViewModel();
                vm.LoadLevels(service.GetLevelsWithSlabRebar());
                vm.LoadProjectOptions(
                    service.GetPlanViewTypeNames(),
                    service.GetViewTemplateNames(),
                    service.GetRebarTagTypeNames(),
                    service.GetMraTypeNames(),
                    service.GetDimensionTypeNames(),
                    service.GetTitleBlockNames());
                KL.SlabRebar.UI.Services.UiSettingsStore.LoadSlabPlansSettings(vm);

                var opts = vm.ToOptions();
                opts.SelectedLevelUniqueIds.Clear(); // Scope strictly by targetKeys (active view / active sheet / all existing)
                opts.IncludeBottom = true;
                opts.IncludeTop = true;
                opts.IncludeHat = true;
                opts.UpdateExistingOnly = true;
                opts.RebuildManagedTags = true;
                opts.CreateSheets = false;

                var builder = new KL.SlabRebar.Core.Plans.SlabRebarPlanBuilder();
                var items = service.ScanExistingSlabRebar();
                var (openings, spots) = service.ScanOpeningsAndSpots();
                var preview = builder.BuildPreview(items, opts, targetKeys, openings, spots);
                if (preview.Views.Count == 0)
                {
                    TaskDialog.Show("Cập nhật bản vẽ thép sàn",
                        $"Không còn cốt thép sàn hợp lệ trong phạm vi {scopeDesc} để cập nhật.");
                    return Result.Cancelled;
                }

                var report = service.Execute(preview, opts);
                if (!report.Success)
                {
                    message = string.Join("; ", report.Errors);
                    TaskDialog.Show("Cập nhật bản vẽ thép sàn", "Lỗi cập nhật:\n" + message);
                    return Result.Failed;
                }

                string summary =
                    $"Phạm vi: {scopeDesc}\n" +
                    $"Đã cập nhật tại chỗ: {report.UpdatedViews} mặt bằng (không xóa view / giữ nguyên bố cục Sheet)\n" +
                    $"• Làm mới đường phân bố <---•--->: {report.CreatedDistributionSymbols}\n" +
                    $"• Dựng lại Rebar Tag: {report.CreatedTags} (giữ {report.PreservedManualTags} tag thủ công)\n" +
                    $"• Dim lưới / Lỗ mở X / Cao độ: +{report.CreatedDimensions} / +{report.CreatedOpeningCrosses} / +{report.CreatedSpotElevations}";
                if (report.Warnings.Count > 0)
                    summary += "\n\nLưu ý:\n" + string.Join("\n", report.Warnings.Take(8));

                TaskDialog.Show("Cập nhật bản vẽ thép sàn", summary);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var cfg = new PluginConfig();
            TaskDialog.Show("KL Slab Rebar — Settings",
                $"Ngôn ngữ: {cfg.Language}\n" +
                $"Cover mặc định (trên/dưới/cạnh): {cfg.DefaultCoverTopMm}/{cfg.DefaultCoverBottomMm}/{cfg.DefaultCoverSideMm} mm\n" +
                $"Bước làm tròn EL: {cfg.DefaultRoundingStepMm} mm\n" +
                $"Mật độ thép ước tính: {cfg.SteelDensityKgPerM3} kg/m³\n" +
                $"Log: {cfg.LogDirectory}");
            return Result.Succeeded;
        }
    }
}

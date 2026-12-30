using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KL.SlabRebar.Core.Plans;

namespace KL.SlabRebar.UI.ViewModels
{
    public sealed class LevelScopeItem : ViewModelBase
    {
        private bool _isSelected = true;
        public string LevelUniqueId { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public int RebarSetCount { get; set; }
        public string DisplayLabel => $"{LevelName} ({RebarSetCount} bộ thép)";

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }

    public sealed class SlabRebarPlansViewModel : ViewModelBase
    {
        private bool _includeBottom = true;
        private bool _includeTop = true;
        private bool _includeHat = true;
        private bool _includeOpening;
        private bool _mergeHatIntoTopPlan = true;
        private string _selectedPlanViewType = string.Empty;
        private string _selectedViewTemplate = string.Empty;
        private int _selectedScale = 50;
        private double _cropMarginMm = 300;
        private RebarDisplayMode _displayMode = RebarDisplayMode.Middle;
        private bool _topLayerDashedMagenta = true;

        private bool _createTags = true;
        private bool _drawDistributionArrowsAndDot = true;
        private bool _draw2DEndFolds;
        private bool _useMra;
        private string _selectedTagType = string.Empty;
        private string _selectedMraType = string.Empty;

        private bool _createDimensions = true;
        private bool _dimensionAllFourSides = true;
        private string _selectedDimType = string.Empty;
        private bool _drawOpeningCrossLines = true;
        private bool _placeSlabSpotElevations = true;

        private bool _createSheets = true;
        private bool _packViewsByLevelOnSheet = true;
        private string _selectedTitleBlock = string.Empty;
        private string _sheetPrefix = "KC";
        private bool _preserveManual = true;
        private bool _rebuildManagedTags;
        private double _progressPercent;
        private string _statusMessage = "Sẵn sàng. Chọn tầng rồi nhấn 'Xem trước' để kiểm tra danh sách bản vẽ.";
        private string _summaryText = "Chưa quét dữ liệu.";
        private bool _isBusy;

        public ObservableCollection<LevelScopeItem> Levels { get; } = new ObservableCollection<LevelScopeItem>();
        public ObservableCollection<string> PlanViewTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> ViewTemplates { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> TagTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> MraTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> DimTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> TitleBlocks { get; } = new ObservableCollection<string>();
        public ObservableCollection<int> Scales { get; } = new ObservableCollection<int> { 20, 25, 50, 60, 75, 100, 150, 200 };
        public ObservableCollection<RebarDisplayMode> DisplayModes { get; } = new ObservableCollection<RebarDisplayMode>
        {
            RebarDisplayMode.Middle,
            RebarDisplayMode.FirstAndLast,
            RebarDisplayMode.All
        };
        public ObservableCollection<string> PreviewLines { get; } = new ObservableCollection<string>();

        public bool IncludeBottom { get => _includeBottom; set => SetProperty(ref _includeBottom, value); }
        public bool IncludeTop { get => _includeTop; set => SetProperty(ref _includeTop, value); }
        public bool IncludeHat { get => _includeHat; set => SetProperty(ref _includeHat, value); }
        public bool IncludeOpening { get => _includeOpening; set => SetProperty(ref _includeOpening, value); }
        public bool MergeHatIntoTopPlan { get => _mergeHatIntoTopPlan; set => SetProperty(ref _mergeHatIntoTopPlan, value); }
        public string SelectedPlanViewType { get => _selectedPlanViewType; set => SetProperty(ref _selectedPlanViewType, value); }
        public string SelectedViewTemplate { get => _selectedViewTemplate; set => SetProperty(ref _selectedViewTemplate, value); }
        public int SelectedScale { get => _selectedScale; set => SetProperty(ref _selectedScale, value); }
        public double CropMarginMm { get => _cropMarginMm; set => SetProperty(ref _cropMarginMm, value); }
        public RebarDisplayMode DisplayMode { get => _displayMode; set => SetProperty(ref _displayMode, value); }
        public bool TopLayerDashedMagenta { get => _topLayerDashedMagenta; set => SetProperty(ref _topLayerDashedMagenta, value); }

        public bool CreateTags { get => _createTags; set => SetProperty(ref _createTags, value); }
        public bool DrawDistributionArrowsAndDot { get => _drawDistributionArrowsAndDot; set => SetProperty(ref _drawDistributionArrowsAndDot, value); }
        public bool Draw2DEndFolds { get => _draw2DEndFolds; set => SetProperty(ref _draw2DEndFolds, value); }
        public bool UseMultiReferenceAnnotation { get => _useMra; set => SetProperty(ref _useMra, value); }
        public string SelectedTagType { get => _selectedTagType; set => SetProperty(ref _selectedTagType, value); }
        public string SelectedMraType { get => _selectedMraType; set => SetProperty(ref _selectedMraType, value); }

        public bool CreateDimensions { get => _createDimensions; set => SetProperty(ref _createDimensions, value); }
        public bool DimensionAllFourSides { get => _dimensionAllFourSides; set => SetProperty(ref _dimensionAllFourSides, value); }
        public string SelectedDimType { get => _selectedDimType; set => SetProperty(ref _selectedDimType, value); }
        public bool DrawOpeningCrossLines { get => _drawOpeningCrossLines; set => SetProperty(ref _drawOpeningCrossLines, value); }
        public bool PlaceSlabSpotElevations { get => _placeSlabSpotElevations; set => SetProperty(ref _placeSlabSpotElevations, value); }

        public bool CreateSheets { get => _createSheets; set => SetProperty(ref _createSheets, value); }
        public bool PackViewsByLevelOnSheet { get => _packViewsByLevelOnSheet; set => SetProperty(ref _packViewsByLevelOnSheet, value); }
        public string SelectedTitleBlock { get => _selectedTitleBlock; set => SetProperty(ref _selectedTitleBlock, value); }
        public string SheetPrefix { get => _sheetPrefix; set => SetProperty(ref _sheetPrefix, value); }
        public bool PreserveManualAnnotations { get => _preserveManual; set => SetProperty(ref _preserveManual, value); }
        public bool RebuildManagedTags { get => _rebuildManagedTags; set => SetProperty(ref _rebuildManagedTags, value); }
        public double ProgressPercent { get => _progressPercent; set => SetProperty(ref _progressPercent, value); }
        public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
        public string SummaryText { get => _summaryText; set => SetProperty(ref _summaryText, value); }
        public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

        public void LoadLevels(IEnumerable<(string LevelUniqueId, string LevelName, int RebarSetCount)> levels)
        {
            Levels.Clear();
            foreach (var lv in levels ?? Enumerable.Empty<(string, string, int)>())
            {
                Levels.Add(new LevelScopeItem
                {
                    LevelUniqueId = lv.LevelUniqueId,
                    LevelName = lv.LevelName,
                    RebarSetCount = lv.RebarSetCount,
                    IsSelected = true
                });
            }
        }

        public void LoadProjectOptions(
            IEnumerable<string> planViewTypes,
            IEnumerable<string> viewTemplates,
            IEnumerable<string> tagTypes,
            IEnumerable<string> mraTypes,
            IEnumerable<string> dimTypes,
            IEnumerable<string> titleBlocks)
        {
            Replace(PlanViewTypes, planViewTypes);
            SelectedPlanViewType = PlanViewTypes.FirstOrDefault() ?? string.Empty;

            Replace(ViewTemplates, new[] { "(Không dùng template)" }.Concat(viewTemplates ?? Enumerable.Empty<string>()));
            SelectedViewTemplate = ViewTemplates.FirstOrDefault() ?? string.Empty;

            Replace(TagTypes, tagTypes);
            SelectedTagType = PickPreferredDefaultTagType(TagTypes);

            Replace(MraTypes, mraTypes);
            SelectedMraType = MraTypes.FirstOrDefault() ?? string.Empty;

            Replace(DimTypes, dimTypes);
            SelectedDimType = DimTypes.FirstOrDefault() ?? string.Empty;

            Replace(TitleBlocks, titleBlocks);
            SelectedTitleBlock = TitleBlocks.FirstOrDefault() ?? string.Empty;
        }

        public SlabRebarPlansOptions ToOptions()
        {
            var selectedLevels = new HashSet<string>(
                Levels.Where(l => l.IsSelected).Select(l => l.LevelUniqueId),
                StringComparer.Ordinal);

            return new SlabRebarPlansOptions
            {
                SelectedLevelUniqueIds = selectedLevels,
                IncludeBottom = IncludeBottom,
                IncludeTop = IncludeTop,
                IncludeHat = IncludeHat,
                IncludeOpening = IncludeOpening,
                MergeHatIntoTopPlan = MergeHatIntoTopPlan,
                PlanViewTypeName = SelectedPlanViewType,
                ViewTemplateName = SelectedViewTemplate == "(Không dùng template)" ? string.Empty : SelectedViewTemplate,
                ViewScale = SelectedScale > 0 ? SelectedScale : 50,
                CropMarginMm = CropMarginMm >= 0 ? CropMarginMm : 300,
                DisplayMode = DisplayMode,
                TopLayerDashedMagenta = TopLayerDashedMagenta,
                CreateTags = CreateTags,
                DrawDistributionArrowsAndDot = DrawDistributionArrowsAndDot,
                Draw2DEndFolds = Draw2DEndFolds,
                UseMultiReferenceAnnotation = UseMultiReferenceAnnotation,
                TagTypeName = SelectedTagType,
                MraTypeName = SelectedMraType,
                CreateDimensions = CreateDimensions,
                DimensionAllFourSides = DimensionAllFourSides,
                DimensionTypeName = SelectedDimType,
                DrawOpeningCrossLines = DrawOpeningCrossLines,
                PlaceSlabSpotElevations = PlaceSlabSpotElevations,
                CreateSheets = CreateSheets,
                PackViewsByLevelOnSheet = PackViewsByLevelOnSheet,
                TitleBlockName = SelectedTitleBlock,
                SheetPrefix = string.IsNullOrWhiteSpace(SheetPrefix) ? "KC" : SheetPrefix.Trim(),
                PreserveManualAnnotations = PreserveManualAnnotations,
                RebuildManagedTags = RebuildManagedTags
            };
        }

        public void ApplyPreview(SlabRebarPlansPreview preview)
        {
            PreviewLines.Clear();
            if (preview == null) return;

            foreach (var v in preview.Views)
            {
                string mode = v.WillUpdateExisting ? "[CẬP NHẬT]" : "[TẠO MỚI]";
                PreviewLines.Add($"{mode} {v.ViewName} — {v.RebarItems.Count} bộ thép, {v.TagPlacements.Count} tag, {v.OpeningRects.Count} lỗ mở → {v.ProposedSheetNumber}");
            }
            foreach (var d in preview.Diagnostics)
                PreviewLines.Add($"[{d.Severity}] {d.Message}");

            SummaryText = preview.BbsRows.Count > 0
                ? $"Dự kiến: {preview.Views.Count} mặt bằng | {preview.Sheets.Count} sheet | {preview.TotalRebarSets} bộ thép | {preview.TotalPlannedTags} tag | BBS: {preview.BbsRows.Count} dòng (~{preview.TotalEstimatedMassKg:0.0} kg)"
                : $"Dự kiến: {preview.Views.Count} mặt bằng | {preview.Sheets.Count} sheet | {preview.TotalRebarSets} bộ thép | {preview.TotalPlannedTags} tag";
        }

        private static string PickPreferredDefaultTagType(IReadOnlyList<string> tagTypes)
        {
            if (tagTypes == null || tagTypes.Count == 0) return string.Empty;

            // Match Vietnamese slab rebar drawing convention: (RebarNumber) Ø10a150 — Number + Diameter + Spacing (KC / GhiKhoangCach) without total count (SL).
            var kcTag = tagTypes.FirstOrDefault(t =>
                t.IndexOf("(KC)", StringComparison.OrdinalIgnoreCase) >= 0 &&
                t.IndexOf("SL-KC", StringComparison.OrdinalIgnoreCase) < 0);
            if (!string.IsNullOrEmpty(kcTag)) return kcTag;

            var ghiKc = tagTypes.FirstOrDefault(t =>
                t.IndexOf("GhiKhoangCach", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!string.IsNullOrEmpty(ghiKc)) return ghiKc;

            var dkKc = tagTypes.FirstOrDefault(t =>
                t.IndexOf("DK&KC", StringComparison.OrdinalIgnoreCase) >= 0 &&
                t.IndexOf("_MID", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!string.IsNullOrEmpty(dkKc)) return dkKc;

            return tagTypes[0];
        }

        private static void Replace(ObservableCollection<string> target, IEnumerable<string> values)
        {
            target.Clear();
            if (values == null) return;
            foreach (var v in values) target.Add(v);
        }
    }
}

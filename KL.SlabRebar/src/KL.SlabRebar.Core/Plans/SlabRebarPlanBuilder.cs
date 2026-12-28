using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Documentation;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    /// <summary>
    /// Builds deterministic, idempotent drawing plans (Views, Sheets, Tag layouts)
    /// from classified slab rebar without touching model geometry.
    /// </summary>
    public sealed class SlabRebarPlanBuilder
    {
        private readonly SlabRebarClassifier _classifier = new SlabRebarClassifier();
        private readonly TagLayoutEngine _tagLayout = new TagLayoutEngine();
        private readonly SheetPacker _sheetPacker = new SheetPacker();

        public SlabRebarPlansPreview BuildPreview(
            IReadOnlyList<ExistingSlabRebarItem> items,
            SlabRebarPlansOptions options,
            HashSet<string> existingManagedViewKeys = null)
        {
            options = options ?? new SlabRebarPlansOptions();
            var preview = new SlabRebarPlansPreview();
            var groups = _classifier.GroupByLevelAndLayer(items);

            int sheetSeq = 1;
            var viewportQueue = new List<ViewportItem>();

            foreach (var g in groups)
            {
                if (!IsLayerEnabled(g.Layer, options)) continue;

                string layerVi = GetLayerDisplayVi(g.Layer);
                string key = $"{g.LevelUniqueId}|{g.Layer}";
                string viewName = $"MB Thép {layerVi} - {g.LevelName}";
                string sheetNum = $"{options.SheetPrefix}-S{sheetSeq:00}";
                string sheetName = $"Mặt bằng thép {layerVi} {g.LevelName}";
                bool willUpdate = existingManagedViewKeys != null && existingManagedViewKeys.Contains(key);

                var tagReqs = new List<TagPlacement>();
                if (options.CreateTags)
                {
                    foreach (var rb in g.Items)
                    {
                        string text = !string.IsNullOrEmpty(rb.LabelText)
                            ? rb.LabelText
                            : $"Ø{rb.DiameterMm:0}a{rb.SpacingMm:0}";
                        tagReqs.Add(new TagPlacement
                        {
                            TargetElementId = rb.ElementUniqueId,
                            LabelText = text,
                            AnchorViewMm = rb.MidPointXYMm,
                            WidthViewMm = 14.0 * options.ViewScale,
                            HeightViewMm = 5.0 * options.ViewScale
                        });
                    }
                }

                var placedTags = options.CreateTags
                    ? _tagLayout.Layout(tagReqs, options.ViewScale, paperStepMm: 6.0)
                    : new List<TagPlacement>();

                var pv = new PlannedPlanView
                {
                    OwnershipKey = key,
                    LevelUniqueId = g.LevelUniqueId,
                    LevelName = g.LevelName,
                    Layer = g.Layer,
                    ViewName = viewName,
                    ProposedSheetNumber = sheetNum,
                    ProposedSheetName = sheetName,
                    RebarItems = g.Items,
                    TagPlacements = placedTags,
                    WillUpdateExisting = willUpdate
                };

                preview.Views.Add(pv);
                preview.TotalRebarSets += g.Items.Count;
                preview.TotalPlannedTags += placedTags.Count;
                preview.ReviewRequiredTags += placedTags.Count(t => t.ReviewRequired);

                viewportQueue.Add(new ViewportItem
                {
                    ViewId = key,
                    Title = viewName,
                    WidthMm = 360,
                    HeightMm = 240
                });

                if (options.CreateSheets)
                {
                    var sheetLayout = _sheetPacker.Pack(
                        sheetNum,
                        sheetName,
                        options.SheetWidthMm,
                        options.SheetHeightMm,
                        marginMm: 20,
                        gapMm: 15,
                        new List<ViewportItem> { viewportQueue[viewportQueue.Count - 1] });
                    preview.Sheets.Add(sheetLayout);
                    sheetSeq++;
                }
            }

            if (preview.Views.Count == 0)
            {
                preview.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "PLANS_NO_REBAR",
                    Message = "Không tìm thấy cốt thép sàn nào khớp lớp đã chọn."
                });
            }

            if (preview.ReviewRequiredTags > 0)
            {
                preview.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "PLANS_TAG_OVERLAP",
                    Message = $"Có {preview.ReviewRequiredTags} vị trí tag cần rà soát thủ công do nguy cơ chồng lấn."
                });
            }

            return preview;
        }

        private static bool IsLayerEnabled(SlabPlanLayer layer, SlabRebarPlansOptions opt)
        {
            switch (layer)
            {
                case SlabPlanLayer.Bottom: return opt.IncludeBottom;
                case SlabPlanLayer.Top: return opt.IncludeTop;
                case SlabPlanLayer.Hat: return opt.IncludeHat;
                case SlabPlanLayer.Opening: return opt.IncludeOpening;
                default: return false;
            }
        }

        public static string GetLayerDisplayVi(SlabPlanLayer layer)
        {
            switch (layer)
            {
                case SlabPlanLayer.Bottom: return "Dưới";
                case SlabPlanLayer.Top: return "Trên";
                case SlabPlanLayer.Hat: return "Mũ";
                case SlabPlanLayer.Opening: return "Lỗ mở";
                default: return "Khác";
            }
        }
    }
}

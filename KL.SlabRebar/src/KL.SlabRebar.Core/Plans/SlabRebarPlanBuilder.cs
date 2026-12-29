using System;
using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Documentation;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Plans
{
    /// <summary>
    /// Builds deterministic, idempotent drawing plans (Views, Sheets, Tag layouts, Openings, Elevations)
    /// matching Vietnamese structural slab drawing conventions (e.g. MẶT BẰNG BỐ TRÍ THÉP SÀN <LEVEL>-TOP / -BOT).
    /// </summary>
    public sealed class SlabRebarPlanBuilder
    {
        private readonly SlabRebarClassifier _classifier = new SlabRebarClassifier();
        private readonly TagLayoutEngine _tagLayout = new TagLayoutEngine();
        private readonly SheetPacker _sheetPacker = new SheetPacker();

        public SlabRebarPlansPreview BuildPreview(
            IReadOnlyList<ExistingSlabRebarItem> items,
            SlabRebarPlansOptions options,
            HashSet<string> existingManagedViewKeys = null,
            IReadOnlyList<SlabOpeningRectDto> openings = null,
            IReadOnlyList<SlabElevationSpotDto> elevationSpots = null)
        {
            options = options ?? new SlabRebarPlansOptions();
            var preview = new SlabRebarPlansPreview();

            var filteredItems = (items ?? new List<ExistingSlabRebarItem>())
                .Where(i => options.SelectedLevelUniqueIds == null ||
                            options.SelectedLevelUniqueIds.Count == 0 ||
                            options.SelectedLevelUniqueIds.Contains(i.LevelUniqueId))
                .ToList();

            var groups = _classifier.GroupByLevelAndLayer(filteredItems, options.MergeHatIntoTopPlan);
            var viewsByLevel = new Dictionary<string, List<PlannedPlanView>>(StringComparer.Ordinal);

            foreach (var g in groups)
            {
                if (!IsLayerEnabled(g.Layer, options)) continue;

                string suffix = GetPlanSuffix(g.Layer);
                string key = $"{g.LevelUniqueId}|{g.Layer}";
                string levelUpper = (g.LevelName ?? "TẦNG").ToUpperInvariant();
                string viewName = $"MẶT BẰNG BỐ TRÍ THÉP SÀN {levelUpper}-{suffix}";
                bool willUpdate = existingManagedViewKeys != null && existingManagedViewKeys.Contains(key);

                var tagReqs = new List<TagPlacement>();
                if (options.CreateTags)
                {
                    foreach (var rb in g.Items)
                    {
                        string text = !string.IsNullOrEmpty(rb.LabelText)
                            ? rb.LabelText
                            : (rb.SpacingMm > 0 ? $"Ø{rb.DiameterMm:0}a{rb.SpacingMm:0}" : $"Ø{rb.DiameterMm:0}");

                        var (anchorMm, isVertical) = ComputeTagAnchorAlongDistribution(rb, options.ViewScale, options.TagPaperOffsetMm);
                        double wMm = isVertical ? 5.0 * options.ViewScale : 16.0 * options.ViewScale;
                        double hMm = isVertical ? 16.0 * options.ViewScale : 5.0 * options.ViewScale;

                        tagReqs.Add(new TagPlacement
                        {
                            TargetElementId = rb.ElementUniqueId,
                            LabelText = text,
                            AnchorViewMm = anchorMm,
                            WidthViewMm = wMm,
                            HeightViewMm = hMm,
                            IsVertical = isVertical
                        });
                    }
                }

                var placedTags = options.CreateTags
                    ? _tagLayout.Layout(tagReqs, options.ViewScale, paperStepMm: 5.5)
                    : new List<TagPlacement>();

                // Preserve IsVertical flag on placed tags (TagLayoutEngine copies core properties).
                for (int i = 0; i < placedTags.Count && i < tagReqs.Count; i++)
                    placedTags[i].IsVertical = tagReqs[i].IsVertical;

                var levelOpenings = (openings ?? new List<SlabOpeningRectDto>())
                    .Where(o => o.LevelUniqueId == g.LevelUniqueId)
                    .ToList();
                var levelSpots = (elevationSpots ?? new List<SlabElevationSpotDto>())
                    .Where(s => s.LevelUniqueId == g.LevelUniqueId)
                    .ToList();

                var pv = new PlannedPlanView
                {
                    OwnershipKey = key,
                    LevelUniqueId = g.LevelUniqueId,
                    LevelName = g.LevelName,
                    Layer = g.Layer,
                    ViewName = viewName,
                    RebarItems = g.Items,
                    TagPlacements = placedTags,
                    OpeningRects = levelOpenings,
                    ElevationSpots = levelSpots,
                    WillUpdateExisting = willUpdate
                };

                preview.Views.Add(pv);
                preview.TotalRebarSets += g.Items.Count;
                preview.TotalPlannedTags += placedTags.Count;
                preview.ReviewRequiredTags += placedTags.Count(t => t.ReviewRequired);

                if (!viewsByLevel.TryGetValue(g.LevelUniqueId, out var list))
                {
                    list = new List<PlannedPlanView>();
                    viewsByLevel[g.LevelUniqueId] = list;
                }
                list.Add(pv);
            }

            // Build sheet assignments (either packed by Level or 1 View per Sheet).
            if (options.CreateSheets && preview.Views.Count > 0)
            {
                int sheetSeq = 1;
                if (options.PackViewsByLevelOnSheet)
                {
                    foreach (var kv in viewsByLevel)
                    {
                        var lvlViews = kv.Value;
                        string lvlName = lvlViews[0].LevelName;
                        string sheetNum = $"{options.SheetPrefix}-S{sheetSeq:00}";
                        string sheetName = $"BỐ TRÍ THÉP SÀN {(lvlName ?? string.Empty).ToUpperInvariant()}";

                        var vpItems = lvlViews.Select(v =>
                        {
                            v.ProposedSheetNumber = sheetNum;
                            v.ProposedSheetName = sheetName;
                            return new ViewportItem
                            {
                                ViewId = v.OwnershipKey,
                                Title = v.ViewName,
                                WidthMm = 360,
                                HeightMm = 250
                            };
                        }).ToList();

                        preview.Sheets.Add(_sheetPacker.Pack(
                            sheetNum, sheetName, options.SheetWidthMm, options.SheetHeightMm,
                            marginMm: 15, gapMm: 12, items: vpItems));
                        sheetSeq++;
                    }
                }
                else
                {
                    foreach (var pv in preview.Views)
                    {
                        string sheetNum = $"{options.SheetPrefix}-S{sheetSeq:00}";
                        string sheetName = pv.ViewName;
                        pv.ProposedSheetNumber = sheetNum;
                        pv.ProposedSheetName = sheetName;

                        preview.Sheets.Add(_sheetPacker.Pack(
                            sheetNum, sheetName, options.SheetWidthMm, options.SheetHeightMm,
                            marginMm: 15, gapMm: 12,
                            items: new List<ViewportItem>
                            {
                                new ViewportItem { ViewId = pv.OwnershipKey, Title = pv.ViewName, WidthMm = 360, HeightMm = 250 }
                            }));
                        sheetSeq++;
                    }
                }
            }
            else
            {
                int sheetSeq = 1;
                foreach (var pv in preview.Views)
                {
                    pv.ProposedSheetNumber = $"{options.SheetPrefix}-S{sheetSeq:00}";
                    pv.ProposedSheetName = pv.ViewName;
                    sheetSeq++;
                }
            }

            if (preview.Views.Count == 0)
            {
                preview.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "PLANS_NO_REBAR",
                    Message = "Không tìm thấy cốt thép sàn nào khớp tầng và lớp đã chọn."
                });
            }

            if (preview.ReviewRequiredTags > 0)
            {
                preview.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Warning,
                    Code = "PLANS_TAG_OVERLAP",
                    Message = $"Có {preview.ReviewRequiredTags} vị trí tag cần rà soát thủ công do mật độ dày."
                });
            }

            var includedItems = preview.Views
                .SelectMany(v => v.RebarItems)
                .GroupBy(i => string.IsNullOrEmpty(i.ElementUniqueId) ? Guid.NewGuid().ToString("N") : i.ElementUniqueId)
                .Select(g => g.First())
                .ToList();
            preview.BbsRows = new BbsCalculator().BuildFromExisting(includedItems);
            preview.TotalEstimatedMassKg = Math.Round(preview.BbsRows.Sum(r => r.EstimatedMassKg), 2);

            return preview;
        }

        public static (Point2D AnchorMm, bool IsVertical) ComputeTagAnchorAlongDistribution(
            ExistingSlabRebarItem rb,
            int viewScale,
            double paperOffsetMm)
        {
            double scale = Math.Max(1, viewScale);
            var distVec = rb.DistributionEndXYMm - rb.DistributionStartXYMm;
            double distLen = distVec.Length;

            Point2D basePt = (rb.RepresentativeMidXYMm.X != 0 || rb.RepresentativeMidXYMm.Y != 0)
                ? rb.RepresentativeMidXYMm
                : rb.MidPointXYMm;

            if (distLen > 1e-3)
            {
                var distDir = distVec.Normalize();
                bool isVertical = Math.Abs(distDir.Y) > Math.Abs(distDir.X);
                // Shift along distribution line slightly away from intersection dot (•) and offset perpendicular by paperOffsetMm
                var perp = new Vector2D(-distDir.Y, distDir.X);
                double alongShift = Math.Min(distLen * 0.18, 8.0 * scale);
                double perpShift = Math.Max(1.5, paperOffsetMm) * scale;
                var anchor = basePt + distDir * alongShift + perp * perpShift;
                return (anchor, isVertical);
            }

            // Single bar fallback: orient along bar direction
            var barDir = rb.BarDirectionXY.Length > 1e-6 ? rb.BarDirectionXY.Normalize() : new Vector2D(1, 0);
            bool vertFallback = Math.Abs(barDir.Y) > Math.Abs(barDir.X);
            var barPerp = new Vector2D(-barDir.Y, barDir.X);
            return (basePt + barPerp * (Math.Max(1.5, paperOffsetMm) * scale), vertFallback);
        }

        private static bool IsLayerEnabled(SlabPlanLayer layer, SlabRebarPlansOptions opt)
        {
            switch (layer)
            {
                case SlabPlanLayer.Bottom: return opt.IncludeBottom;
                case SlabPlanLayer.Top: return opt.IncludeTop;
                case SlabPlanLayer.Hat: return opt.IncludeHat && !opt.MergeHatIntoTopPlan;
                case SlabPlanLayer.Opening: return opt.IncludeOpening;
                default: return false;
            }
        }

        public static string GetPlanSuffix(SlabPlanLayer layer)
        {
            switch (layer)
            {
                case SlabPlanLayer.Bottom: return "BOT";
                case SlabPlanLayer.Top: return "TOP";
                case SlabPlanLayer.Hat: return "MŨ GỐI";
                case SlabPlanLayer.Opening: return "LỖ MỞ";
                default: return "KHÁC";
            }
        }

        public static string GetLayerDisplayVi(SlabPlanLayer layer)
        {
            switch (layer)
            {
                case SlabPlanLayer.Bottom: return "Dưới (BOT)";
                case SlabPlanLayer.Top: return "Trên + Mũ (TOP)";
                case SlabPlanLayer.Hat: return "Mũ gối";
                case SlabPlanLayer.Opening: return "Lỗ mở";
                default: return "Khác";
            }
        }
    }
}

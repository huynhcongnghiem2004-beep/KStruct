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
                if (options.UpdateExistingOnly && !willUpdate)
                    continue;

                var placedTags = new List<TagPlacement>();
                if (options.CreateTags)
                {
                    var levelOpeningsForTags = (openings ?? new List<SlabOpeningRectDto>())
                        .Where(o => o.LevelUniqueId == g.LevelUniqueId)
                        .ToList();
                    placedTags = BuildSmartBarTagsForView(g.Items, levelOpeningsForTags, options.ViewScale, options.TagPaperOffsetMm);
                }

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
                preview.Diagnostics.Add(options.UpdateExistingOnly
                    ? new ReviewResult
                    {
                        Severity = ReviewSeverity.Warning,
                        Code = "PLANS_NO_EXISTING_VIEWS",
                        Message = "Chưa có bản vẽ thép sàn nào đã tạo trong phạm vi đã chọn để cập nhật."
                    }
                    : new ReviewResult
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

        /// <summary>
        /// Builds obstacles (representative bars + distribution arrows) for a plan view so tags never cross bars or arrows.
        /// </summary>
        public static List<BoundingBox2D> BuildBarAndArrowObstaclesMm(IReadOnlyList<ExistingSlabRebarItem> items, int viewScale)
        {
            var obstacles = new List<BoundingBox2D>();
            if (items == null) return obstacles;
            double scale = Math.Max(1, viewScale);
            double halfThick = 0.45 * scale;
            bool hasDistributedSets = items.Any(x => x.Quantity > 1);

            foreach (var rb in items)
            {
                if (hasDistributedSets && rb.Quantity == 1 && rb.SpacingMm <= 0)
                    continue;

                if ((rb.RepresentativeEndXYMm - rb.RepresentativeStartXYMm).Length > 1.0)
                {
                    obstacles.Add(SegmentBox(rb.RepresentativeStartXYMm, rb.RepresentativeEndXYMm, halfThick));
                }

                if (rb.Quantity > 1 && (rb.DistributionEndXYMm - rb.DistributionStartXYMm).Length > 1.0)
                {
                    obstacles.Add(SegmentBox(rb.DistributionStartXYMm, rb.DistributionEndXYMm, halfThick));
                }
            }
            return obstacles;
        }

        private static BoundingBox2D SegmentBox(Point2D a, Point2D b, double pad)
        {
            return new BoundingBox2D(
                Math.Min(a.X, b.X) - pad,
                Math.Min(a.Y, b.Y) - pad,
                Math.Max(a.X, b.X) + pad,
                Math.Max(a.Y, b.Y) + pad);
        }

        public static List<TagPlacement> BuildSmartBarTagsForView(
            IReadOnlyList<ExistingSlabRebarItem> items,
            IReadOnlyList<SlabOpeningRectDto> openings,
            int viewScale,
            double paperOffsetMm)
        {
            var result = new List<TagPlacement>();
            if (items == null || items.Count == 0) return result;

            int scale = Math.Max(1, viewScale);
            bool hasDistributedSets = items.Any(x => x.Quantity > 1);
            var barAndArrowObstacles = BuildBarAndArrowObstaclesMm(items, scale);
            var openingBoxes = (openings ?? new List<SlabOpeningRectDto>())
                .Where(o => (o.MaxXYMm.X - o.MinXYMm.X) > 150 && (o.MaxXYMm.Y - o.MinXYMm.Y) > 150)
                .Select(o => new BoundingBox2D(o.MinXYMm.X + 0.5 * scale, o.MinXYMm.Y + 0.5 * scale, o.MaxXYMm.X - 0.5 * scale, o.MaxXYMm.Y - 0.5 * scale))
                .ToList();
            var placedBoxes = new List<BoundingBox2D>();

            foreach (var rb in items)
            {
                // When distributed sets exist in the view, skip isolated 1-bar boundary slivers (no <---•---> arrow).
                if (hasDistributedSets && rb.Quantity == 1 && rb.SpacingMm <= 0)
                    continue;

                string text = !string.IsNullOrEmpty(rb.LabelText)
                    ? rb.LabelText
                    : (rb.SpacingMm > 0 ? $"Ø{rb.DiameterMm:0}a{rb.SpacingMm:0}" : $"Ø{rb.DiameterMm:0}");

                bool isVert = IsBarVertical(rb);
                double wMm = isVert ? 3.5 * scale : 13.5 * scale;
                double hMm = isVert ? 13.5 * scale : 3.5 * scale;

                var bestBox = SelectBestTagBoxMm(
                    rb, isVert, wMm, hMm, scale, paperOffsetMm,
                    barAndArrowObstacles, openingBoxes, placedBoxes, out bool collided);
                placedBoxes.Add(bestBox);

                var center = new Point2D((bestBox.MinX + bestBox.MaxX) * 0.5, (bestBox.MinY + bestBox.MaxY) * 0.5);
                result.Add(new TagPlacement
                {
                    TargetElementId = rb.ElementUniqueId,
                    LabelText = text,
                    AnchorViewMm = center,
                    PlacedViewMm = center,
                    WidthViewMm = wMm,
                    HeightViewMm = hMm,
                    IsVertical = isVert,
                    ReviewRequired = collided,
                    Diagnostic = collided ? "Không tìm được vị trí tag không chồng lấn; cần rà soát thủ công." : string.Empty
                });
            }

            return result;
        }

        public static bool IsBarVertical(ExistingSlabRebarItem rb)
        {
            var repVec = rb.RepresentativeEndXYMm - rb.RepresentativeStartXYMm;
            if (repVec.Length > 1.0)
                return Math.Abs(repVec.Y) > Math.Abs(repVec.X);
            if (rb.BarDirectionXY.Length > 1e-6)
                return Math.Abs(rb.BarDirectionXY.Y) > Math.Abs(rb.BarDirectionXY.X);
            var distVec = rb.DistributionEndXYMm - rb.DistributionStartXYMm;
            if (distVec.Length > 1.0)
                return Math.Abs(distVec.X) > Math.Abs(distVec.Y); // Bar is perpendicular to distribution
            return false;
        }

        /// <summary>
        /// Places a tag bounding box of exact dimensions (boxWMm x boxHMm) parallel to the representative bar,
        /// tucked cleanly into one of the 4 quadrants around the (Representative Bar x Distribution Line) intersection dot (•):
        /// - Horizontal bar: prefers Below-Right, Below-Left, Above-Right, Above-Left
        /// - Vertical bar: prefers Left-Above, Left-Below, Right-Above, Right-Below
        /// Avoids crossing other bars, distribution arrows, slab openings, and already-placed tags.
        /// </summary>
        public static BoundingBox2D SelectBestTagBoxMm(
            ExistingSlabRebarItem rb,
            bool isVertical,
            double boxWMm,
            double boxHMm,
            int viewScale,
            double paperOffsetMm,
            IReadOnlyList<BoundingBox2D> barAndArrowObstacles,
            IReadOnlyList<SlabOpeningRectDto> openings,
            IReadOnlyList<BoundingBox2D> placedTagBoxes,
            out bool hasHardCollision)
        {
            double scale = Math.Max(1, viewScale);
            var openingBoxes = (openings ?? new List<SlabOpeningRectDto>())
                .Where(o => (o.MaxXYMm.X - o.MinXYMm.X) > 150 && (o.MaxXYMm.Y - o.MinXYMm.Y) > 150)
                .Select(o => new BoundingBox2D(o.MinXYMm.X + 0.5 * scale, o.MinXYMm.Y + 0.5 * scale, o.MaxXYMm.X - 0.5 * scale, o.MaxXYMm.Y - 0.5 * scale))
                .ToList();
            return SelectBestTagBoxMm(rb, isVertical, boxWMm, boxHMm, viewScale, paperOffsetMm, barAndArrowObstacles, openingBoxes, placedTagBoxes, out hasHardCollision);
        }

        public static BoundingBox2D SelectBestTagBoxMm(
            ExistingSlabRebarItem rb,
            bool isVertical,
            double boxWMm,
            double boxHMm,
            int viewScale,
            double paperOffsetMm,
            IReadOnlyList<BoundingBox2D> barAndArrowObstacles,
            IReadOnlyList<BoundingBox2D> openingBoxes,
            IReadOnlyList<BoundingBox2D> placedTagBoxes,
            out bool hasHardCollision)
        {
            double scale = Math.Max(1, viewScale);
            double w = Math.Max(2.0 * scale, boxWMm);
            double h = Math.Max(2.0 * scale, boxHMm);

            // Tight perpendicular gap hugging the bar (~0.9mm paper), clear gap from distribution arrow & dot (~1.6mm paper).
            double barGap = Math.Max(0.8, Math.Min(1.2, paperOffsetMm * 0.4)) * scale;
            double distGap = Math.Max(1.6, Math.Min(2.4, paperOffsetMm * 0.7)) * scale;

            Point2D dot = (rb.RepresentativeMidXYMm.X != 0 || rb.RepresentativeMidXYMm.Y != 0)
                ? rb.RepresentativeMidXYMm
                : ((rb.RepresentativeEndXYMm - rb.RepresentativeStartXYMm).Length > 1.0
                    ? new Point2D((rb.RepresentativeStartXYMm.X + rb.RepresentativeEndXYMm.X) * 0.5,
                                  (rb.RepresentativeStartXYMm.Y + rb.RepresentativeEndXYMm.Y) * 0.5)
                    : rb.MidPointXYMm);

            bool hasRealBarSpan = (rb.RepresentativeEndXYMm - rb.RepresentativeStartXYMm).Length > 1.0;
            double halfFallbackSpan = Math.Max(rb.BarLengthMm > 1.0 ? rb.BarLengthMm * 0.5 : 2500.0, Math.Max(w, h) * 1.5);
            double barMinX = hasRealBarSpan ? Math.Min(rb.RepresentativeStartXYMm.X, rb.RepresentativeEndXYMm.X) : dot.X - halfFallbackSpan;
            double barMaxX = hasRealBarSpan ? Math.Max(rb.RepresentativeStartXYMm.X, rb.RepresentativeEndXYMm.X) : dot.X + halfFallbackSpan;
            double barMinY = hasRealBarSpan ? Math.Min(rb.RepresentativeStartXYMm.Y, rb.RepresentativeEndXYMm.Y) : dot.Y - halfFallbackSpan;
            double barMaxY = hasRealBarSpan ? Math.Max(rb.RepresentativeStartXYMm.Y, rb.RepresentativeEndXYMm.Y) : dot.Y + halfFallbackSpan;

            var candidates = new List<BoundingBox2D>();
            if (!isVertical)
            {
                // Horizontal bar: orient tag horizontally, hugging below or above bar, clear of vertical distribution line at dot.X.
                double belowMaxY = dot.Y - barGap;
                double belowMinY = belowMaxY - h;
                double aboveMinY = dot.Y + barGap;
                double aboveMaxY = aboveMinY + h;

                double rightMinX = dot.X + distGap;
                double leftMaxX = dot.X - distGap;

                // 4 primary cross quadrants: Below-Right, Below-Left, Above-Right, Above-Left
                candidates.Add(new BoundingBox2D(rightMinX, belowMinY, rightMinX + w, belowMaxY));
                candidates.Add(new BoundingBox2D(leftMaxX - w, belowMinY, leftMaxX, belowMaxY));
                candidates.Add(new BoundingBox2D(rightMinX, aboveMinY, rightMinX + w, aboveMaxY));
                candidates.Add(new BoundingBox2D(leftMaxX - w, aboveMinY, leftMaxX, aboveMaxY));

                // Sliding slots further along the bar & stacked perpendicular tier if crowded
                double slide = w * 0.7 + 2.0 * scale;
                for (int k = 1; k <= 2; k++)
                {
                    double dx = slide * k;
                    candidates.Add(new BoundingBox2D(rightMinX + dx, belowMinY, rightMinX + dx + w, belowMaxY));
                    candidates.Add(new BoundingBox2D(leftMaxX - dx - w, belowMinY, leftMaxX - dx, belowMaxY));
                    candidates.Add(new BoundingBox2D(rightMinX + dx, aboveMinY, rightMinX + dx + w, aboveMaxY));
                    candidates.Add(new BoundingBox2D(leftMaxX - dx - w, aboveMinY, leftMaxX - dx, aboveMaxY));
                }

                // Short narrow-bay bar fallback: centered on bar span below/above
                double midX = (barMinX + barMaxX) * 0.5;
                candidates.Add(new BoundingBox2D(midX - w * 0.5, belowMinY, midX + w * 0.5, belowMaxY));
                candidates.Add(new BoundingBox2D(midX - w * 0.5, aboveMinY, midX + w * 0.5, aboveMaxY));
            }
            else
            {
                // Vertical bar: orient tag vertically, hugging left (preferred) or right of bar, clear of horizontal distribution line at dot.Y.
                double leftMaxX = dot.X - barGap;
                double leftMinX = leftMaxX - w;
                double rightMinX = dot.X + barGap;
                double rightMaxX = rightMinX + w;

                double aboveMinY = dot.Y + distGap;
                double belowMaxY = dot.Y - distGap;

                // 4 primary cross quadrants: Left-Above, Left-Below, Right-Above, Right-Below
                candidates.Add(new BoundingBox2D(leftMinX, aboveMinY, leftMaxX, aboveMinY + h));
                candidates.Add(new BoundingBox2D(leftMinX, belowMaxY - h, leftMaxX, belowMaxY));
                candidates.Add(new BoundingBox2D(rightMinX, aboveMinY, rightMaxX, aboveMinY + h));
                candidates.Add(new BoundingBox2D(rightMinX, belowMaxY - h, rightMaxX, belowMaxY));

                double slide = h * 0.7 + 2.0 * scale;
                for (int k = 1; k <= 2; k++)
                {
                    double dy = slide * k;
                    candidates.Add(new BoundingBox2D(leftMinX, aboveMinY + dy, leftMaxX, aboveMinY + dy + h));
                    candidates.Add(new BoundingBox2D(leftMinX, belowMaxY - dy - h, leftMaxX, belowMaxY - dy));
                    candidates.Add(new BoundingBox2D(rightMinX, aboveMinY + dy, rightMaxX, aboveMinY + dy + h));
                    candidates.Add(new BoundingBox2D(rightMinX, belowMaxY - dy - h, rightMaxX, belowMaxY - dy));
                }

                double midY = (barMinY + barMaxY) * 0.5;
                candidates.Add(new BoundingBox2D(leftMinX, midY - h * 0.5, leftMaxX, midY + h * 0.5));
                candidates.Add(new BoundingBox2D(rightMinX, midY - h * 0.5, rightMaxX, midY + h * 0.5));
            }

            BoundingBox2D best = candidates[0];
            double bestScore = double.MaxValue;
            bool bestTagCollision = false;

            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                double score = i * 1.0; // deterministic priority tie-breaker
                bool tagCollides = false;

                if (placedTagBoxes != null)
                {
                    foreach (var occ in placedTagBoxes)
                    {
                        if (c.Intersects(occ, padding: 0.6 * scale))
                        {
                            score += 10000.0;
                            tagCollides = true;
                        }
                    }
                }

                if (barAndArrowObstacles != null)
                {
                    foreach (var obs in barAndArrowObstacles)
                    {
                        if (c.Intersects(obs, padding: 0.1 * scale))
                            score += 2500.0;
                    }
                }

                double overhang = !isVertical
                    ? Math.Max(0, barMinX - c.MinX) + Math.Max(0, c.MaxX - barMaxX)
                    : Math.Max(0, barMinY - c.MinY) + Math.Max(0, c.MaxY - barMaxY);
                if (overhang > 1.0 * scale)
                    score += 900.0 + overhang * 0.5;

                if (openingBoxes != null)
                {
                    foreach (var op in openingBoxes)
                    {
                        if (c.Intersects(op))
                            score += 650.0;
                    }
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestTagCollision = tagCollides;
                }
            }

            hasHardCollision = bestTagCollision;
            return best;
        }

        public static (Point2D AnchorMm, bool IsVertical) ComputeTagAnchorAlongDistribution(
            ExistingSlabRebarItem rb,
            int viewScale,
            double paperOffsetMm)
        {
            int scale = Math.Max(1, viewScale);
            bool isVert = IsBarVertical(rb);
            double wMm = isVert ? 3.5 * scale : 13.5 * scale;
            double hMm = isVert ? 13.5 * scale : 3.5 * scale;
            var box = SelectBestTagBoxMm(
                rb, isVert, wMm, hMm, scale, paperOffsetMm,
                barAndArrowObstacles: null, openingBoxes: null, placedTagBoxes: null, out _);
            return (new Point2D((box.MinX + box.MaxX) * 0.5, (box.MinY + box.MaxY) * 0.5), isVert);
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

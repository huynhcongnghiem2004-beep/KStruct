using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingBuilder
    {
        private sealed class ViewOutput
        {
            internal View View;
            internal string Role;
        }

        internal static bool IsPlanRole(string role) => role == "Plan-Top" || role == "Plan-Bot" || role == "Plan-Ring";

        internal static ViewSheet CreateForFooting(Document doc, ViewPlan parent, FamilyInstance footing,
            FootingDrawingConfiguration config, HashSet<string> names, HashSet<string> sheetNumbers,
            int batchIndex, IList<string> warnings)
        {
            BoundingBoxXYZ hostBox = footing.get_BoundingBox(null);
            LocationPoint location = footing.Location as LocationPoint;
            if (hostBox == null || location == null) throw new InvalidOperationException("Móng cần có LocationPoint và bounding box.");
            FootingDrawingProfile p = config.Profile;
            var outputs = new List<ViewOutput>();
            bool pileCap = FootingDrawingLayerPolicy.IsPileCap(p.FootingKindMode, IsPileCap(footing));
            // Isolated footing: BOT only. Pile cap: two physically separate plan views.
            bool top = FootingDrawingLayerPolicy.CreatePlan(pileCap, true);
            bool bot = FootingDrawingLayerPolicy.CreatePlan(pileCap, false);
            if (top || bot)
            {
                if (p.CreateCallouts)
                {
                    if (config.PlanType == null || config.PlanType.ViewFamily != ViewFamily.Detail)
                        throw new InvalidOperationException("Callout mặt bằng phải dùng View Family Type thuộc Detail.");
                }
                else if (config.PlanType == null || (config.PlanType.ViewFamily != ViewFamily.StructuralPlan && config.PlanType.ViewFamily != ViewFamily.FloorPlan))
                {
                    throw new InvalidOperationException("View Type mặt bằng không hợp lệ.");
                }
            }
            if (p.CreateCallouts && parent == null) throw new InvalidOperationException("Callout cần chạy từ mặt bằng Revit.");
            if (!top && !bot && !p.HasDetails) throw new InvalidOperationException("Cần bật callout hoặc mặt cắt.");

            if (bot) outputs.Add(new ViewOutput { View = CreatePlanOutput(doc, parent, footing, hostBox, config, names, false, warnings), Role = "Plan-Bot" });
            if (top) outputs.Add(new ViewOutput { View = CreatePlanOutput(doc, parent, footing, hostBox, config, names, true, warnings), Role = "Plan-Top" });
            if ((bot || top) && p.CreatePlanRing && FootingDrawingVisibility.HasRingBars(doc, footing, hostBox))
                outputs.Add(new ViewOutput { View = CreatePlanRingOutput(doc, parent, footing, hostBox, config, names, warnings), Role = "Plan-Ring" });
            if (p.HasDetails && (config.DetailType == null || config.DetailType.ViewFamily != ViewFamily.Detail))
                throw new InvalidOperationException("Hãy chọn View Family Type thuộc Detail. Lệnh không tạo Section View thay thế.");
            var linkedDetails = new List<ViewSection>();
            if (p.HasDetails)
            {
                if (!p.CreateCallouts || !outputs.Any(o => IsPlanRole(o.Role) && o.View != null && o.View.IsCallout))
                    throw new InvalidOperationException("Mặt cắt cần callout móng để hiển thị ký hiệu gốc.");
                List<ViewSection> details = CreateDetails(doc, footing, config, names, warnings);
                linkedDetails.AddRange(details);
                int detailIndex = 0;
                if (p.WantsDetailA) outputs.Add(new ViewOutput { View = details[detailIndex++], Role = "Detail-X" });
                if (p.WantsDetailB) outputs.Add(new ViewOutput { View = details[detailIndex], Role = "Detail-Y" });
            }

            ViewSheet sheet = config.ExistingSheet;
            bool newSheet = p.PlaceOnNewSheet;
            if (newSheet)
            {
                if (config.TitleBlock == null) throw new InvalidOperationException("Chưa chọn Title Block cho sheet mới.");
                sheet = ViewSheet.Create(doc, config.TitleBlock.Id);
                bool isPile = pileCap;
                string defaultPrefix = isPile ? "KSMC-" : "KSMD-";
                string prefix = FootingDrawingViewNameFormatter.SanitizeRevitName(
                    string.IsNullOrWhiteSpace(p.SheetPrefix) ? defaultPrefix : p.SheetPrefix.Trim(), defaultPrefix);
                sheet.SheetNumber = UniqueNumber(prefix, footing.Id.Value.ToString(), sheetNumbers);
                sheet.Name = FootingDrawingViewNameFormatter.SanitizeRevitName(
                    FormatName(p.SheetNamePattern, footing, p), "Móng - " + footing.Id.Value);
                FootingDrawingStorage.Mark(sheet, footing.UniqueId, "Sheet", p.CropMarginMm, 3);
                sheetNumbers.Add(sheet.SheetNumber);
            }
            if (sheet == null) throw new InvalidOperationException("Không tìm được sheet đích.");

            int index = 0;
            foreach (ViewOutput output in outputs)
            {
                View view = output.View;
                TrySetTitleOnSheet(view, footing, output.Role);
                if (view is ViewSection pileSection && (output.Role == "Detail-X" || output.Role == "Detail-Y"))
                {
                    FootingPileSectionDetailBuilder.Refresh(doc, pileSection, footing, p, warnings);
                    FootingDrawingVisibility.ClearColumnBarsUnobscuredInSection(pileSection, footing, warnings);
                }
                ApplyAnnotations(doc, footing, view, output.Role, config, hostBox, warnings);
                FootingDrawingBeamBreaks.Refresh(doc, footing, view, p, warnings);
                FootingDrawingDetailState.Save(view, footing, p, IsPlanRole(output.Role) ? linkedDetails : null);
                FootingDrawingStorage.Mark(view, footing.UniqueId, output.Role, p.CropMarginMm, 3);
                if (!names.Contains(view.Name)) names.Add(view.Name);
                index++;
            }
            ViewSchedule rebarSchedule = FootingRebarScheduleBuilder.CreateForFooting(doc, footing, p, names, warnings);
            if (p.UseDetailedLayout) FootingDrawingSheetLayout.Place(doc, sheet, outputs.Select(x => x.View).ToList(), p, warnings, rebarSchedule);
            else
            {
                PlaceViewports(doc, sheet, outputs.Select(x => x.View).ToList(), batchIndex, warnings, rebarSchedule != null);
                if (rebarSchedule != null)
                    FootingDrawingSheetLayout.PlaceScheduleFallback(doc, sheet, rebarSchedule, p, warnings);
                FootingDrawingSheetLayout.ValidateNoOverlap(doc, sheet, outputs.Select(x => x.View).ToList(), warnings, rebarSchedule);
            }
            // Use the final viewport scales when checking marker visibility.
            if (linkedDetails.Count > 0)
            {
                List<View> callouts = outputs.Where(output => IsPlanRole(output.Role) && output.View != null && output.View.IsCallout)
                    .Select(output => output.View).ToList();
                FootingDrawingDetailLinks.Refresh(doc, footing, callouts, linkedDetails, warnings);
            }
            return sheet;
        }

        private static View CreatePlanOutput(Document doc, ViewPlan parent, FamilyInstance footing, BoundingBoxXYZ box,
            FootingDrawingConfiguration config, HashSet<string> names, bool topLayer, IList<string> warnings)
        {
            FootingDrawingProfile p = config.Profile;
            View view;
            if (p.CreateCallouts)
            {
                List<XYZ> corners = WorldCorners(box);
                XYZ right = parent.RightDirection.Normalize(), up = parent.UpDirection.Normalize();
                XYZ origin = parent.Origin;
                double margin = UnitUtils.ConvertToInternalUnits(p.CropMarginMm, UnitTypeId.Millimeters);
                double minX = corners.Min(x => (x - origin).DotProduct(right)) - margin;
                double maxX = corners.Max(x => (x - origin).DotProduct(right)) + margin;
                double minY = corners.Min(x => (x - origin).DotProduct(up)) - margin;
                double maxY = corners.Max(x => (x - origin).DotProduct(up)) + margin;
                double z = parent.GenLevel == null ? locationZ(footing) : parent.GenLevel.Elevation;
                XYZ a = origin + right * minX + up * minY;
                XYZ b = origin + right * maxX + up * maxY;
                a = new XYZ(a.X, a.Y, z); b = new XYZ(b.X, b.Y, z);
                View created = ViewSection.CreateCallout(doc, parent.Id, config.PlanType.Id, a, b);
                if (created == null || !created.IsCallout || created.ViewType != ViewType.Detail)
                    throw new InvalidOperationException("Revit không tạo được callout mặt bằng dạng Detail.");
                view = created;
            }
            else
            {
                Level level = doc.GetElement(footing.LevelId) as Level ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(x => Math.Abs(x.Elevation - locationZ(footing))).FirstOrDefault();
                if (level == null) throw new InvalidOperationException("Không tìm được Level để tạo mặt bằng.");
                ViewPlan createdPlan = ViewPlan.Create(doc, config.PlanType.Id, level.Id);
                SetPlanCrop(createdPlan, box, p.CropMarginMm);
                view = createdPlan;
            }
            string layer = topLayer ? "Top" : "Bot";
            view.Name = UniqueName(FormatViewName(p.ViewNamePattern, footing, "Plan-" + layer), names);
            names.Add(view.Name);
            View planTemplate = ResolveLayerPlanTemplate(doc, view, config.PlanTemplate, topLayer);
            FootingDrawingVisibility.ApplyTemplate(view, planTemplate, p.ApplyViewTemplatesOnce);
            SetViewScale(view, p.PlanScale, warnings);
            if (p.UseDetailedLayout) FootingDrawingGeometry.SetPlanCrop(view, footing, p.CropMarginMm, warnings);
            if (p.UseDetailedLayout) ConfigureAnnotationCrop(view, p, warnings);
            if (p.UsePlanBendingDetails)
            {
                FootingDrawingVisibility.ConfigurePlanRangeAndDisplay(view, footing, null, warnings);
                FootingPlanBendingDetailBuilder.Refresh(doc, view, footing, p, topLayer, warnings,
                    config.PlanBendingDetailType, config.RebarTagType);
            }
            else if (p.UsePlanDetailComponents)
            {
                FootingDrawingVisibility.ConfigurePlanRangeAndDisplay(view, footing, null, warnings);
                FootingPlanDetailComponentBuilder.Refresh(doc, view, footing, p, topLayer, warnings);
            }
            else FootingDrawingVisibility.Configure(view, footing, topLayer, warnings);
            return view;
        }

        private static View CreatePlanRingOutput(Document doc, ViewPlan parent, FamilyInstance footing, BoundingBoxXYZ box,
            FootingDrawingConfiguration config, HashSet<string> names, IList<string> warnings)
        {
            FootingDrawingProfile p = config.Profile;
            View view;
            if (p.CreateCallouts)
            {
                List<XYZ> corners = WorldCorners(box);
                XYZ right = parent.RightDirection.Normalize(), up = parent.UpDirection.Normalize();
                XYZ origin = parent.Origin;
                double margin = UnitUtils.ConvertToInternalUnits(p.CropMarginMm, UnitTypeId.Millimeters);
                double minX = corners.Min(x => (x - origin).DotProduct(right)) - margin;
                double maxX = corners.Max(x => (x - origin).DotProduct(right)) + margin;
                double minY = corners.Min(x => (x - origin).DotProduct(up)) - margin;
                double maxY = corners.Max(x => (x - origin).DotProduct(up)) + margin;
                double z = parent.GenLevel == null ? locationZ(footing) : parent.GenLevel.Elevation;
                XYZ a = origin + right * minX + up * minY;
                XYZ b = origin + right * maxX + up * maxY;
                a = new XYZ(a.X, a.Y, z); b = new XYZ(b.X, b.Y, z);
                View created = ViewSection.CreateCallout(doc, parent.Id, config.PlanType.Id, a, b);
                if (created == null || !created.IsCallout || created.ViewType != ViewType.Detail)
                    throw new InvalidOperationException("Revit không tạo được callout mặt bằng thép vòng dạng Detail.");
                view = created;
            }
            else
            {
                Level level = doc.GetElement(footing.LevelId) as Level ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(x => Math.Abs(x.Elevation - locationZ(footing))).FirstOrDefault();
                if (level == null) throw new InvalidOperationException("Không tìm được Level để tạo mặt bằng thép vòng.");
                ViewPlan createdPlan = ViewPlan.Create(doc, config.PlanType.Id, level.Id);
                SetPlanCrop(createdPlan, box, p.CropMarginMm);
                view = createdPlan;
            }
            view.Name = UniqueName(FormatViewName(p.ViewNamePattern, footing, "Plan-Ring"), names);
            names.Add(view.Name);
            View planTemplate = ResolveLayerPlanTemplate(doc, view, config.PlanTemplate, false);
            FootingDrawingVisibility.ApplyTemplate(view, planTemplate, p.ApplyViewTemplatesOnce);
            SetViewScale(view, p.PlanScale, warnings);
            if (p.UseDetailedLayout) FootingDrawingGeometry.SetPlanCrop(view, footing, p.CropMarginMm, warnings);
            if (p.UseDetailedLayout) ConfigureAnnotationCrop(view, p, warnings);
            FootingDrawingVisibility.ConfigurePlanRangeAndDisplay(view, footing, null, warnings);
            FootingDrawingVisibility.ApplyPlanRingUnobscured(view, footing, warnings, null, box);
            return view;
        }

        private static List<ViewSection> CreateDetails(Document doc, FamilyInstance footing,
            FootingDrawingConfiguration config, HashSet<string> names, IList<string> warnings)
        {
            if (config.Profile.UseDetailedLayout)
                return CreateDetailedViews(doc, footing, config, names, warnings);
            FootingDrawingProfile p = config.Profile;
            BoundingBoxXYZ local = FootingDrawingGeometry.LocalBounds(footing);
            Transform axes = local.Transform;
            XYZ center = axes.OfPoint((local.Min + local.Max) * 0.5);
            List<XYZ> corners = WorldCorners(footing.get_BoundingBox(null));
            double margin = UnitUtils.ConvertToInternalUnits(p.CropMarginMm, UnitTypeId.Millimeters);
            var result = new List<ViewSection>();
            bool enablePile2D = p.CreatePileSectionSymbols || HasStandardPile2DSymbol(doc);
            IList<FamilyInstance> piles = enablePile2D &&
                FootingDrawingLayerPolicy.IsPileCap(p.FootingKindMode, IsPileCap(footing))
                ? FootingPileResolver.Resolve(doc, footing, p.PileFamilyFilter, warnings)
                : new List<FamilyInstance>();
            for (int i = 0; i < 2; i++)
            {
                if (i == 0 ? !p.WantsDetailA : !p.WantsDetailB) continue;
                // BasisX is the HORIZONTAL direction in the rendered section.
                // Previous code used Z cross direction, swapping Detail-X/Detail-Y.
                XYZ right = (i == 0 ? axes.BasisX : axes.BasisY).Normalize();
                bool reverse = i == 0 ? p.ReverseSectionX : p.ReverseSectionY;
                if (reverse) right = -right;
                XYZ across = (i == 0 ? axes.BasisY : axes.BasisX).Normalize();
                double manualOffsetMm = i == 0 ? p.SectionXOffsetMm : p.SectionYOffsetMm;
                bool autoAlign = (i == 0 ? p.AutoAlignSectionXToPiles : p.AutoAlignSectionYToPiles)
                    || (enablePile2D && Math.Abs(manualOffsetMm) < 1e-6);
                double requestedMm = autoAlign ? 0 : manualOffsetMm;
                double half = i == 0 ? (local.Max.Y - local.Min.Y) / 2 :
                    (local.Max.X - local.Min.X) / 2;
                double offset = UnitUtils.ConvertToInternalUnits(requestedMm, UnitTypeId.Millimeters);
                if (autoAlign && piles.Count > 0)
                {
                    double[] rows = piles.Select(pile => (pile.Location as LocationPoint)?.Point)
                        .Where(point => point != null)
                        .Select(point => UnitUtils.ConvertFromInternalUnits(
                            (point - center).DotProduct(across), UnitTypeId.Millimeters)).ToArray();
                    bool snapped;
                    double selected = FootingPileSectionAlignment.ChooseOffsetMm(requestedMm,
                        !autoAlign, rows,
                        UnitUtils.ConvertFromInternalUnits(half, UnitTypeId.Millimeters), out snapped);
                    if (snapped)
                    {
                        warnings.Add((i == 0 ? "Detail-X" : "Detail-Y") +
                            ": tự căn tuyến cắt qua hàng tim cọc tại offset " +
                            selected.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm.");
                        offset = UnitUtils.ConvertToInternalUnits(selected, UnitTypeId.Millimeters);
                    }
                }
                if (Math.Abs(offset) >= half)
                    throw new InvalidOperationException("Offset tuyến cắt nằm ngoài móng.");
                XYZ origin = center + across * offset;
                Transform transform = Transform.Identity;
                transform.Origin = origin;
                transform.BasisX = right;
                transform.BasisY = XYZ.BasisZ;
                transform.BasisZ = right.CrossProduct(XYZ.BasisZ).Normalize();
                XYZ depth = transform.BasisZ;
                double sectionSideMargin = SectionMarkerSideMarginFeet(p, margin);
                double minR = corners.Min(point => (point - origin).DotProduct(right));
                double maxR = corners.Max(point => (point - origin).DotProduct(right));
                var crop = new BoundingBoxXYZ
                {
                    Transform = transform,
                    Min = new XYZ(minR - sectionSideMargin,
                        corners.Min(point => point.Z - origin.Z) - margin,
                        corners.Min(point => (point - origin).DotProduct(depth)) - margin),
                    Max = new XYZ(maxR + sectionSideMargin,
                        corners.Max(point => point.Z - origin.Z) + margin,
                        corners.Max(point => (point - origin).DotProduct(depth)) + margin)
                };
                ViewSection view = ViewSection.CreateDetail(doc, config.DetailType.Id, crop);
                view.Name = UniqueName(FormatViewName(p.ViewNamePattern, footing,
                    i == 0 ? "Detail-X" : "Detail-Y"), names);
                names.Add(view.Name);
                View sectionTemplate = ResolveSectionTemplate(doc, view, config.SectionTemplate);
                FootingDrawingVisibility.ApplyTemplate(view, sectionTemplate, p.ApplyViewTemplatesOnce);
                SetViewScale(view, p.SectionScale, warnings);
                SetDetailFarClip(view, p.SectionDepthMm, warnings);
                TrySetCropBoxFlags(view, warnings);
                result.Add(view);
            }
            return result;
        }

        private static List<ViewSection> CreateDetailedViews(Document doc, FamilyInstance host,
            FootingDrawingConfiguration config, HashSet<string> names, IList<string> warnings)
        {
            FootingDrawingProfile p = config.Profile;
            BoundingBoxXYZ bounds = FootingDrawingGeometry.LocalBounds(host);
            Transform axes = bounds.Transform;
            XYZ center = axes.OfPoint((bounds.Min + bounds.Max) * 0.5);
            List<XYZ> vertices = FootingDrawingGeometry.WorldVertices(host);
            double margin = UnitUtils.ConvertToInternalUnits(p.CropMarginMm, UnitTypeId.Millimeters);
            double bottomMargin = UnitUtils.ConvertToInternalUnits(p.CropBottomMarginMm > 0 ? p.CropBottomMarginMm : p.CropMarginMm, UnitTypeId.Millimeters);
            var result = new List<ViewSection>();
            // Take the real pile centers once, so the detail cut can follow a physical row
            // when the default centerline falls between symmetric piles or eccentric caps.
            bool enableDetailPile2D = p.CreatePileSectionSymbols || HasStandardPile2DSymbol(doc);
            IList<FamilyInstance> detailPiles = enableDetailPile2D &&
                FootingDrawingLayerPolicy.IsPileCap(p.FootingKindMode, IsPileCap(host))
                ? FootingPileResolver.Resolve(doc, host, p.PileFamilyFilter, warnings)
                : new List<FamilyInstance>();
            for (int i = 0; i < 2; i++)
            {
                if (i == 0 ? !p.WantsDetailA : !p.WantsDetailB) continue;
                XYZ right = (i == 0 ? axes.BasisX : axes.BasisY).Normalize();
                bool reverse = i == 0 ? p.ReverseSectionX : p.ReverseSectionY;
                if (reverse) right = -right;
                XYZ across = (i == 0 ? axes.BasisY : axes.BasisX).Normalize();
                double manualOffsetMm = i == 0 ? p.SectionXOffsetMm : p.SectionYOffsetMm;
                bool autoAlign = (i == 0 ? p.AutoAlignSectionXToPiles : p.AutoAlignSectionYToPiles)
                    || (enableDetailPile2D && Math.Abs(manualOffsetMm) < 1e-6);
                double requestedMm = autoAlign ? 0 : manualOffsetMm;
                double half = i == 0 ? (bounds.Max.Y - bounds.Min.Y) / 2 : (bounds.Max.X - bounds.Min.X) / 2;
                double offset = UnitUtils.ConvertToInternalUnits(requestedMm, UnitTypeId.Millimeters);
                if (autoAlign && detailPiles.Count > 0)
                {
                    XYZ cutOrigin = center;
                    double[] rows = detailPiles.Select(pile => (pile.Location as LocationPoint)?.Point)
                        .Where(point => point != null)
                        .Select(point => UnitUtils.ConvertFromInternalUnits(
                            (point - cutOrigin).DotProduct(across), UnitTypeId.Millimeters)).ToArray();
                    bool snapped;
                    double selectedMm = FootingPileSectionAlignment.ChooseOffsetMm(requestedMm,
                        !autoAlign, rows,
                        UnitUtils.ConvertFromInternalUnits(half, UnitTypeId.Millimeters), out snapped);
                    if (snapped)
                    {
                        warnings.Add((i == 0 ? "Detail-X" : "Detail-Y") +
                            ": tuyến cắt giữa đài không qua tim cọc; đã dịch tuyến cắt đến hàng cọc thực " +
                            selectedMm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm.");
                        offset = UnitUtils.ConvertToInternalUnits(selectedMm, UnitTypeId.Millimeters);
                    }
                }
                if (Math.Abs(offset) >= half) throw new InvalidOperationException("Tuyến cắt nằm ngoài móng; hãy chỉnh offset.");
                XYZ origin = center + across * offset;
                Transform t = Transform.Identity;
                t.Origin = origin; t.BasisX = right; t.BasisY = XYZ.BasisZ; t.BasisZ = right.CrossProduct(XYZ.BasisZ).Normalize();
                // Section starts at the chosen cut plane with fixed 100 mm Far Clip Offset.
                // Extend horizontal crop symmetrically past the outer plan dimension lines so section markers sit evenly outside dims.
                double depth = UnitUtils.ConvertToInternalUnits(SectionFarClipMm, UnitTypeId.Millimeters);
                if (depth <= doc.Application.ShortCurveTolerance) throw new InvalidOperationException("Chiều sâu mặt cắt không hợp lệ.");
                double sectionSideMargin = SectionMarkerSideMarginFeet(p, margin);
                double minR = vertices.Min(v => (v - origin).DotProduct(right));
                double maxR = vertices.Max(v => (v - origin).DotProduct(right));
                var crop = new BoundingBoxXYZ { Transform = t,
                    Min = new XYZ(minR - sectionSideMargin, vertices.Min(v => v.Z-origin.Z)-bottomMargin, 0),
                    Max = new XYZ(maxR + sectionSideMargin, vertices.Max(v => v.Z-origin.Z)+margin, depth) };
                ViewSection view = ViewSection.CreateDetail(doc, config.DetailType.Id, crop);
                view.Name = UniqueName(FormatViewName(p.ViewNamePattern, host, i == 0 ? "Detail-X" : "Detail-Y"), names);
                names.Add(view.Name);
                View sectionTemplate = ResolveSectionTemplate(doc, view, config.SectionTemplate);
                FootingDrawingVisibility.ApplyTemplate(view, sectionTemplate, p.ApplyViewTemplatesOnce);
                SetViewScale(view, p.SectionScale, warnings);
                SetDetailFarClip(view, SectionFarClipMm, warnings);
                TrySetCropBoxFlags(view, warnings);
                TrySetSectionDisplay(view, warnings);
                if (view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_Rebar)))
                    throw new InvalidOperationException("View/template mặt cắt đang ẩn cốt thép; hãy chọn template khác.");
                ConfigureAnnotationCrop(view, p, warnings);
                result.Add(view);
            }
            return result;
        }

        private static double SectionMarkerSideMarginFeet(FootingDrawingProfile p, double fallbackMarginFeet)
        {
            if (p == null) return fallbackMarginFeet;
            double dimOff = Math.Max(1.0, p.DimensionOffsetPaperMm);
            double dimGap = Math.Max(1.0, p.DimensionGapPaperMm);
            double planScale = Math.Max(1, p.PlanScale);
            // Symmetric extension: beyond outer plan dimension line (offset + gap) plus 4.0 mm paper clearance.
            double desiredFeet = UnitUtils.ConvertToInternalUnits((dimOff + dimGap + 4.0) * planScale, UnitTypeId.Millimeters);
            return Math.Max(fallbackMarginFeet, desiredFeet);
        }

        private static bool HasStandardPile2DSymbol(Document doc)
        {
            if (doc == null) return false;
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Any(s => s.Family != null && s.Family.FamilyPlacementType == FamilyPlacementType.ViewBased &&
                    string.Equals(s.FamilyName, "BS_FM_Detail Cọc 2D", StringComparison.OrdinalIgnoreCase));
        }

        private static View ResolveLayerPlanTemplate(Document doc, View view, View configured, bool topLayer)
        {
            if (doc == null || view == null) return configured;
            string preferred = topLayer ? "BS-12-CT-MB-Móng Đài Cọc-Top" : "BS-13-CT-MB-Móng Đài Cọc-Bot";
            var templates = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(t => t.IsTemplate && view.IsValidViewTemplate(t.Id)).ToList();

            if (configured != null)
            {
                string name = configured.Name ?? string.Empty;
                // If user selected one layer's paired template (-Top / -Bot), swap to the matching sibling for the opposite layer.
                if (topLayer && name.EndsWith("-Bot", StringComparison.OrdinalIgnoreCase))
                {
                    string siblingName = name.Substring(0, name.Length - 4) + "-Top";
                    View sibling = templates.FirstOrDefault(t => string.Equals(t.Name, siblingName, StringComparison.OrdinalIgnoreCase))
                        ?? templates.FirstOrDefault(t => string.Equals(t.Name, preferred, StringComparison.OrdinalIgnoreCase));
                    if (sibling != null) return sibling;
                }
                else if (!topLayer && name.EndsWith("-Top", StringComparison.OrdinalIgnoreCase))
                {
                    string siblingName = name.Substring(0, name.Length - 4) + "-Bot";
                    View sibling = templates.FirstOrDefault(t => string.Equals(t.Name, siblingName, StringComparison.OrdinalIgnoreCase))
                        ?? templates.FirstOrDefault(t => string.Equals(t.Name, preferred, StringComparison.OrdinalIgnoreCase));
                    if (sibling != null) return sibling;
                }
                return configured;
            }

            return templates.FirstOrDefault(t => string.Equals(t.Name, preferred, StringComparison.OrdinalIgnoreCase));
        }

        private static View ResolveSectionTemplate(Document doc, View view, View configured)
        {
            if (configured != null || doc == null || view == null) return configured;
            return new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .FirstOrDefault(t => t.IsTemplate && view.IsValidViewTemplate(t.Id) &&
                    string.Equals(t.Name, "BS-14-MC-CT-Móng Đài Cọc", StringComparison.OrdinalIgnoreCase));
        }

        internal static void TrySetTitleOnSheet(View view, FamilyInstance footing, string role)
        {
            if (view == null || footing == null) return;
            Parameter titleParam = view.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION);
            if (titleParam == null || titleParam.IsReadOnly) return;
            string mark = footing.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string title = FootingDrawingViewNameFormatter.TitleOnSheet(role, mark, footing.Id.Value.ToString());
            try { titleParam.Set(title); } catch { }
        }

        private static void TrySetCropBoxFlags(View view, IList<string> warnings)
        {
            try
            {
                if (!view.CropBoxActive) view.CropBoxActive = true;
                if (view.CropBoxVisible) view.CropBoxVisible = false;
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                warnings?.Add(view.Name + ": View Template đang khóa thiết lập Crop Region; giữ theo template.");
            }
        }

        private static void ConfigureAnnotationCrop(View view, FootingDrawingProfile profile, IList<string> warnings = null)
        {
            var manager = view.GetCropRegionShapeManager();
            if (manager == null || !manager.CanHaveAnnotationCrop) return;
            try
            {
                Parameter active = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                bool isSection = view is ViewSection && !view.IsCallout;
                if (isSection)
                {
                    // Match Mr Khoa reference sections: keep Annotation Crop off so section tags/dims
                    // are never clipped and viewport boxes stay compact on A3 sheets.
                    if (active != null && !active.IsReadOnly && active.AsInteger() != 0) active.Set(0);
                    return;
                }
                if (active != null && !active.IsReadOnly) active.Set(1);
                double paper = UnitUtils.ConvertToInternalUnits(
                    Math.Max(25.4, profile.DimensionOffsetPaperMm + profile.DimensionGapPaperMm + 10), UnitTypeId.Millimeters);
                manager.LeftAnnotationCropOffset = paper; manager.RightAnnotationCropOffset = paper;
                manager.TopAnnotationCropOffset = paper; manager.BottomAnnotationCropOffset = paper;
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                warnings?.Add(view.Name + ": View Template đang khóa Annotation Crop; giữ theo template.");
            }
        }

        private static void ApplyAnnotations(Document doc, FamilyInstance footing, View view, string role,
            FootingDrawingConfiguration config, BoundingBoxXYZ hostBox, IList<string> warnings)
        {
            if (IsPlanRole(role))
            {
                if (config.Profile.CreateDimensions || config.DimensionType != null)
                    FootingDrawingDimensions.RefreshPlan(doc, footing, view, config.DimensionType, config.Profile, warnings);
                FootingDrawingGrids.AdjustInView(doc, footing, view, config.Profile, warnings);
            }
            else if (role == "Detail-X" || role == "Detail-Y")
            {
                if (config.Profile.CreateDimensions || config.DimensionType != null)
                    FootingDrawingDimensions.RefreshSection(doc, footing, view, config.DimensionType, config.Profile, warnings);
                FootingSectionOrthoAnnotations.RefreshSectionElevations(doc, footing, view, warnings, config.Profile);
                FootingDrawingGrids.AdjustInView(doc, footing, view, config.Profile, warnings);
            }
            else if (config.Profile.CreateDimensions && config.DimensionType != null)
            {
                CreateHostDimensions(doc, footing, view, config.DimensionType, hostBox, warnings);
            }
            if (!config.Profile.CreateTags)
            {
                FootingDrawingDetailState.Clear(view, footing, "FoundationTag");
                return;
            }
            if (config.FoundationTagType != null)
            {
                FootingDrawingDetailState.Clear(view, footing, "FoundationTag");
                TryTag(doc, config.FoundationTagType, view, footing, footing, SafeCenter(hostBox), warnings);
                if (FootingDrawingLayerPolicy.IsPileCap(config.Profile.FootingKindMode, IsPileCap(footing)) && IsPlanRole(role))
                {
                    IList<FamilyInstance> piles = FootingPileResolver.Resolve(doc, footing, config.Profile.PileFamilyFilter, warnings);
                    foreach (var pile in piles)
                    {
                        BoundingBoxXYZ pbox = pile.get_BoundingBox(view) ?? pile.get_BoundingBox(null);
                        if (pbox != null)
                        {
                            TryTag(doc, config.FoundationTagType, view, footing, pile, SafeCenter(pbox), warnings);
                        }
                    }
                }
            }
            if (role == "Plan-Ring")
            {
                FootingDrawingVisibility.ApplyPlanRingUnobscured(view, footing, warnings, null, hostBox);
                FootingPlanRebarAnnotationBuilder.RefreshRing(doc, view, footing, config.Profile, warnings);
            }
            else if (config.Profile.UsePlanBendingDetails && IsPlanRole(role))
            {
                // Native Bending Details and their adjacent Structural Rebar Tags are placed in CreatePlanOutput.
            }
            else if (config.Profile.UsePlanDetailComponents && IsPlanRole(role))
                FootingPlanRebarAnnotationBuilder.Refresh(doc, view, footing, role == "Plan-Top", config.Profile, warnings);
            else if ((role == "Detail-X" || role == "Detail-Y") &&
                     FootingSectionOrthoAnnotations.TryRefreshSectionTags(doc, footing, view, config.Profile, config.RebarTagType, warnings))
            {
                // Section rebar tags placed with 90-degree orthogonal leaders onto real rebar centerlines.
            }
            else
                FootingDrawingRebarMultiTags.Refresh(doc, footing, view, role, config.Profile, warnings, config.RebarMultiTagType, config.RebarTagType);
        }

        private sealed class HostPlanarFace
        {
            internal Reference Reference;
            internal XYZ Normal;
            internal XYZ Origin;
        }

        private static void CreateHostDimensions(Document doc, FamilyInstance footing, View view, DimensionType type, BoundingBoxXYZ box, IList<string> warnings)
        {
            try
            {
                XYZ x = view.RightDirection.Normalize(), y = view.UpDirection.Normalize();
                List<HostPlanarFace> faces = GetPlanarFaces(footing);
                TryDimensionAxis(doc, view, type, box, faces, x, y, warnings, "X");
                if (view.ViewType == ViewType.FloorPlan || view.ViewType == ViewType.EngineeringPlan || view.ViewType == ViewType.CeilingPlan ||
                    Math.Abs(view.ViewDirection.Normalize().DotProduct(XYZ.BasisZ)) > 0.99)
                    TryDimensionAxis(doc, view, type, box, faces, y, x, warnings, "Y");
                else
                {
                    XYZ vertical = XYZ.BasisZ;
                    TryDimensionAxis(doc, view, type, box, faces, vertical, x, warnings, "Z");
                }
            }
            catch (Exception ex) { warnings.Add("Không tạo được kích thước móng " + footing.Id.Value + ": " + ex.Message); }
        }

        private static void TryDimensionAxis(Document doc, View view, DimensionType type, BoundingBoxXYZ box,
            List<HostPlanarFace> faces, XYZ axis, XYZ offsetAxis, IList<string> warnings, string label)
        {
            var candidates = faces.Where(f => Math.Abs(Math.Abs(f.Normal.DotProduct(axis)) - 1.0) < 0.02 && f.Reference != null)
                .Select(f => new { Face = f, Value = f.Origin.DotProduct(axis) }).OrderBy(x => x.Value).ToList();
            if (candidates.Count < 2) return;
            if (candidates.Last().Value - candidates.First().Value <= doc.Application.ShortCurveTolerance) return;
            HostPlanarFace a = candidates.First().Face, b = candidates.Last().Face;
            if (a.Reference == null || b.Reference == null || a.Reference == b.Reference) return;
            List<XYZ> corners = WorldCorners(box);
            XYZ center = SafeCenter(box);
            double halfAlong = (corners.Max(c => c.DotProduct(axis)) - corners.Min(c => c.DotProduct(axis))) * 0.5;
            double halfPerp = (corners.Max(c => c.DotProduct(offsetAxis)) - corners.Min(c => c.DotProduct(offsetAxis))) * 0.5;
            double offset = UnitUtils.ConvertToInternalUnits(8.0 * Math.Max(1, view.Scale), UnitTypeId.Millimeters);
            XYZ start = center - axis * halfAlong + offsetAxis * (halfPerp + offset);
            XYZ end = center + axis * halfAlong + offsetAxis * (halfPerp + offset);
            XYZ normal = view.ViewDirection.Normalize();
            start -= normal * (start - view.Origin).DotProduct(normal);
            end -= normal * (end - view.Origin).DotProduct(normal);
            var refs = new ReferenceArray(); refs.Append(a.Reference); refs.Append(b.Reference);
            try { doc.Create.NewDimension(view, Line.CreateBound(start, end), refs, type); }
            catch (Exception ex) { warnings.Add("Bỏ qua dim " + label + " của " + view.Name + ": " + ex.Message); }
        }

        private static List<HostPlanarFace> GetPlanarFaces(FamilyInstance instance)
        {
            var result = new List<HostPlanarFace>();
            var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = true, DetailLevel = ViewDetailLevel.Fine };
            GeometryElement geometry = instance.get_Geometry(options);
            if (geometry == null) return result;
            CollectPlanarFaces(geometry, Transform.Identity, result);
            return result;
        }
        private static void CollectPlanarFaces(GeometryElement geometry, Transform transform, List<HostPlanarFace> result)
        {
            if (geometry == null) return;
            foreach (GeometryObject obj in geometry)
            {
                if (obj is Solid solid && solid.Volume > 1e-9)
                {
                    foreach (Face face in solid.Faces)
                        if (face is PlanarFace planar && planar.Reference != null)
                            result.Add(new HostPlanarFace
                            {
                                Reference = planar.Reference,
                                Normal = transform.OfVector(planar.FaceNormal).Normalize(),
                                Origin = transform.OfPoint(planar.Origin)
                            });
                }
                else if (obj is GeometryInstance gi)
                    CollectPlanarFaces(gi.GetSymbolGeometry(), transform.Multiply(gi.Transform), result);
            }
        }
        private static void TryTag(Document doc, ElementType tagType, View view, FamilyInstance host, Element target, XYZ head, IList<string> warnings)
        {
            try
            {
                var tag = IndependentTag.Create(doc, tagType.Id, view.Id, new Reference(target), false, TagOrientation.Horizontal, head);
                if (tag == null) warnings.Add("Không tạo được tag cho " + target.Id.Value + " trong " + view.Name);
                else FootingDrawingDetailState.Mark(tag, host, view, "FoundationTag", target.UniqueId);
            }
            catch (Exception ex) { warnings.Add("Bỏ qua tag cho " + target.Id.Value + " trong " + view.Name + ": " + ex.Message); }
        }

        private static void SetViewScale(View view, int targetScale, IList<string> warnings)
        {
            if (view.Scale == targetScale) return;
            View template = view.Document.GetElement(view.ViewTemplateId) as View;
            if (template != null)
            {
                var controlled = template.GetTemplateParameterIds()
                    .Except(template.GetNonControlledTemplateParameterIds());
                var scaleParameters = new[] { BuiltInParameter.VIEW_SCALE, BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC,
                    BuiltInParameter.VIEW_SCALE_PULLDOWN_IMPERIAL };
                if (scaleParameters.Select(id => new ElementId(id)).Intersect(controlled).Any())
                {
                    warnings.Add(view.Name + ": giữ tỷ lệ 1:" + view.Scale +
                        " theo View Template thay cho 1:" + targetScale + " đã chọn.");
                    return;
                }
            }
            view.Scale = targetScale;
        }

        private static void TrySetSectionDisplay(ViewSection view, IList<string> warnings)
        {
            if (view.DetailLevel != ViewDetailLevel.Fine)
            {
                try { view.DetailLevel = ViewDetailLevel.Fine; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": Template mặt cắt đang khóa Detail Level; giữ theo template."); }
            }
            if (view.Discipline != ViewDiscipline.Structural)
            {
                try { view.Discipline = ViewDiscipline.Structural; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": Template mặt cắt đang khóa Discipline; giữ theo template."); }
            }
        }
        private static void SetPlanCrop(ViewPlan view, BoundingBoxXYZ source, double marginMm)
        {
            List<XYZ> corners = WorldCorners(source);
            double m = UnitUtils.ConvertToInternalUnits(marginMm, UnitTypeId.Millimeters);
            view.CropBox = new BoundingBoxXYZ { Transform = Transform.Identity,
                Min = new XYZ(corners.Min(x => x.X) - m, corners.Min(x => x.Y) - m, corners.Min(x => x.Z) - m),
                Max = new XYZ(corners.Max(x => x.X) + m, corners.Max(x => x.Y) + m, corners.Max(x => x.Z) + m) };
            view.CropBoxActive = true; view.CropBoxVisible = false;
        }
        private static ElementId ResolveViewerId(ViewSection view)
        {
            IList<ElementId> dependent = view.GetDependentElements(new ElementCategoryFilter(BuiltInCategory.OST_Viewers));
            if (dependent != null && dependent.Count > 0) return dependent[0];
            Element viewer = new FilteredElementCollector(view.Document)
                .OfCategory(BuiltInCategory.OST_Viewers)
                .WhereElementIsNotElementType()
                .FirstOrDefault(e => string.Equals(e.Name, view.Name, StringComparison.Ordinal));
            return viewer != null ? viewer.Id : view.Id;
        }

        internal static void FollowHostPose(View view,FamilyInstance host,FootingDrawingProfile saved)
        {
            if(!(view is ViewSection detail) || detail.ViewType!=ViewType.Detail || detail.IsCallout)return;
            if(!saved.HostPoseRecorded)
                throw new InvalidOperationException("Detail cũ chưa lưu vị trí móng; hãy tạo lại hồ sơ để cập nhật tuyến cắt an toàn.");
            var location=host.Location as LocationPoint;
            if(location==null)throw new InvalidOperationException("Không đọc được vị trí móng.");
            XYZ oldPoint=new XYZ(saved.HostPoseX,saved.HostPoseY,saved.HostPoseZ),newPoint=location.Point;
            double angle=location.Rotation-saved.HostPoseAngle;
            XYZ shift=newPoint-oldPoint;
            Transform rotation=Transform.CreateRotationAtPoint(XYZ.BasisZ,angle,newPoint);
            XYZ expectedOrigin=rotation.OfPoint(view.Origin+shift);
            XYZ expectedDirection=rotation.OfVector(view.ViewDirection).Normalize();
            ElementId transformTarget = ResolveViewerId(detail);
            if(shift.GetLength()>1e-8)ElementTransformUtils.MoveElement(view.Document,transformTarget,shift);
            if(Math.Abs(angle)>1e-8)ElementTransformUtils.RotateElement(view.Document,transformTarget,Line.CreateBound(newPoint,newPoint+XYZ.BasisZ),angle);
            view.Document.Regenerate();
            if(view.ViewDirection.Normalize().DotProduct(expectedDirection)<1-1e-8 ||
                Math.Abs((view.Origin-expectedOrigin).DotProduct(expectedDirection))>1e-6)
                throw new InvalidOperationException("Revit không dịch/xoay đúng tuyến Detail theo móng; đã hủy cập nhật để giữ hồ sơ.");
        }
        // Auto-row sections must follow the physical pile layout on Update as well as creation.
        // Explicit offsets, including an explicit zero, are never overridden.
        internal static void AlignDetailRowOnUpdate(ViewSection view, FamilyInstance footing,
            FootingDrawingProfile profile, string role, IList<string> warnings)
        {
            bool x = role == "Detail-X", y = role == "Detail-Y";
            if ((!x && !y) || !profile.CreatePileSectionSymbols ||
                !FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode, IsPileCap(footing)))
                return;
            bool automatic = x ? profile.AutoAlignSectionXToPiles : profile.AutoAlignSectionYToPiles;
            if (!automatic) return;
            BoundingBoxXYZ bounds = FootingDrawingGeometry.LocalBounds(footing);
            Transform axes = bounds.Transform;
            XYZ center = axes.OfPoint((bounds.Min + bounds.Max) * 0.5);
            XYZ across = (x ? axes.BasisY : axes.BasisX).Normalize();
            double half = x ? (bounds.Max.Y-bounds.Min.Y)/2 : (bounds.Max.X-bounds.Min.X)/2;
            var piles = FootingPileResolver.Resolve(view.Document, footing, profile.PileFamilyFilter, warnings);
            if (piles.Count == 0)
            {
                warnings.Add(view.Name + ": không tìm thấy cọc để căn lại tuyến cắt tự động.");
                return;
            }
            var rows = piles.Select(pile => (pile.Location as LocationPoint)?.Point)
                .Where(point => point != null).Select(point =>
                    UnitUtils.ConvertFromInternalUnits((point-center).DotProduct(across),
                        UnitTypeId.Millimeters)).ToArray();
            bool snapped;
            double targetMm = FootingPileSectionAlignment.ChooseOffsetMm(0, false, rows,
                UnitUtils.ConvertFromInternalUnits(half, UnitTypeId.Millimeters), out snapped);
            double currentFt = (view.Origin-center).DotProduct(across);
            double wantedFt = UnitUtils.ConvertToInternalUnits(targetMm, UnitTypeId.Millimeters);
            double shiftFt = wantedFt-currentFt;
            double toleranceFt = UnitUtils.ConvertToInternalUnits(0.5, UnitTypeId.Millimeters);
            if (Math.Abs(shiftFt) <= toleranceFt) return;
            ElementId transformTarget = ResolveViewerId(view);
            ElementTransformUtils.MoveElement(view.Document, transformTarget, across*shiftFt);
            view.Document.Regenerate();
            double actualFt = (view.Origin-center).DotProduct(across);
            if (Math.Abs(actualFt-wantedFt) > toleranceFt)
                throw new InvalidOperationException("Không thể đưa tuyến " + role +
                    " qua hàng tim cọc sau Update; đã hủy cập nhật để bảo vệ hồ sơ.");
            warnings.Add(view.Name + ": đã căn lại mặt cắt theo hàng cọc thực tại " +
                targetMm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm.");
        }

        internal const double SectionFarClipMm = 100.0;

        internal static void SetDetailFarClip(ViewSection view, double depthMm, IList<string> warnings)
        {
            double targetMm = SectionFarClipMm;
            double target = UnitUtils.ConvertToInternalUnits(targetMm, UnitTypeId.Millimeters);
            Parameter mode = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_FAR_CLIPPING);
            Parameter offset = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR);
            try
            {
                if (mode != null && mode.AsInteger() != 2)
                {
                    if (mode.IsReadOnly)
                    {
                        if (mode.AsInteger() == 0)
                        {
                            warnings?.Add(view.Name + ": View Template khóa Far Clipping ở trạng thái không cắt.");
                            return;
                        }
                    }
                    else
                    {
                        // Mode 2 = Clip without line (matches Mr Khoa reference sections).
                        mode.Set(2);
                        view.Document.Regenerate();
                        offset = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR);
                    }
                }
                if (offset == null || offset.IsReadOnly)
                {
                    if (offset == null || Math.Abs(offset.AsDouble() - target) > 1e-7)
                        warnings?.Add(view.Name + ": View Template khóa Far Clip Offset; không thể đặt " + targetMm + " mm.");
                    return;
                }
                offset.Set(target);
                view.Document.Regenerate();
                if (Math.Abs(offset.AsDouble() - target) > 1e-7)
                    warnings?.Add(view.Name + ": Revit chưa áp dụng Far Clip Offset " + targetMm + " mm.");
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            { warnings?.Add(view.Name + ": không đặt được Far Clip Offset: " + ex.Message); }
        }

        internal static void UpdateCrop(View view, FamilyInstance footing, double marginMm, string role, IList<string> warnings = null)
        {
            BoundingBoxXYZ source = footing.get_BoundingBox(null), prior = view.CropBox;
            if (source == null || prior == null) throw new InvalidOperationException("Không đọc được móng hoặc vùng crop.");
            Transform transform = prior.Transform ?? Transform.Identity;
            bool detailed = FootingDrawingStorage.Version(view) >= 2;
            if (!detailed && role != null && role.StartsWith("Section-", StringComparison.OrdinalIgnoreCase))
            {
                LocationPoint location = footing.Location as LocationPoint;
                if (location != null)
                {
                    double angle = location.Rotation;
                    XYZ direction = role.EndsWith("X", StringComparison.OrdinalIgnoreCase)
                        ? new XYZ(Math.Cos(angle), Math.Sin(angle), 0).Normalize()
                        : new XYZ(-Math.Sin(angle), Math.Cos(angle), 0).Normalize();
                    XYZ right = XYZ.BasisZ.CrossProduct(direction).Normalize();
                    transform = Transform.Identity; transform.Origin = location.Point;
                    transform.BasisX = right; transform.BasisY = XYZ.BasisZ;
                    transform.BasisZ = right.CrossProduct(XYZ.BasisZ).Normalize();
                }
            }
            List<XYZ> corners = FootingDrawingStorage.Version(view) >= 2 ? FootingDrawingGeometry.WorldVertices(footing) : WorldCorners(source);
            XYZ x = transform.BasisX.Normalize(), y = transform.BasisY.Normalize(), z = transform.BasisZ.Normalize(), origin = transform.Origin;
            FootingDrawingProfile saved = FootingDrawingDetailState.Read(view, footing, out IList<string> ignoredSections);
            if ((view is ViewPlan || (IsPlanRole(role) && view.IsCallout)) && FootingDrawingStorage.Version(view) >= 2)
            {
                // Non-rectangular/rotated plan callouts use SetCropShape directly; assigning view.CropBox first throws in Revit.
                FootingDrawingGeometry.SetPlanCrop(view, footing, marginMm, warnings);
            }
            else
            {
                double margin = UnitUtils.ConvertToInternalUnits(marginMm, UnitTypeId.Millimeters);
                double sideMargin = view is ViewSection && (role == "Detail-X" || role == "Detail-Y")
                    ? SectionMarkerSideMarginFeet(saved, margin)
                    : margin;
                double bottomMargin = detailed && view is ViewSection && saved != null && saved.CropBottomMarginMm > 0
                    ? UnitUtils.ConvertToInternalUnits(saved.CropBottomMarginMm, UnitTypeId.Millimeters)
                    : margin;
                view.CropBox = new BoundingBoxXYZ
                {
                    Transform = transform,
                    Min = new XYZ(corners.Min(p => (p-origin).DotProduct(x))-sideMargin,
                        corners.Min(p => (p-origin).DotProduct(y))-bottomMargin,
                        detailed && view is ViewSection ? prior.Min.Z : corners.Min(p => (p-origin).DotProduct(z))-margin),
                    Max = new XYZ(corners.Max(p => (p-origin).DotProduct(x))+sideMargin,
                        corners.Max(p => (p-origin).DotProduct(y))+margin,
                        detailed && view is ViewSection ? prior.Max.Z : corners.Max(p => (p-origin).DotProduct(z))+margin)
                };
                view.CropBoxActive = true;
            }
            if (view is ViewSection section && (role == "Detail-X" || role == "Detail-Y"))
                SetDetailFarClip(section, saved?.SectionDepthMm ?? 100, warnings);
            if ((view is ViewPlan || view.IsCallout) && role != null &&
                (role.EndsWith("Top", StringComparison.OrdinalIgnoreCase) || role.EndsWith("Bot", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(role, "Plan-Ring", StringComparison.OrdinalIgnoreCase)))
            {
                if (string.Equals(role, "Plan-Ring", StringComparison.OrdinalIgnoreCase))
                {
                    FootingDrawingVisibility.ConfigurePlanRangeAndDisplay(view, footing, null, warnings);
                    FootingDrawingVisibility.ApplyPlanRingUnobscured(view, footing, warnings);
                }
                else
                {
                    bool topLayer = role.EndsWith("Top", StringComparison.OrdinalIgnoreCase);
                    if (saved == null || (!saved.UsePlanBendingDetails && !saved.UsePlanDetailComponents))
                        FootingDrawingVisibility.Configure(view, footing, topLayer, warnings ?? new List<string>());
                    else
                    {
                        FootingDrawingVisibility.ConfigurePlanRangeAndDisplay(view, footing, null, warnings);
                        FootingDrawingVisibility.ClearPlanRebarUnobscured(view, footing, warnings);
                    }
                }
            }
        }
        private static void PlaceViewports(Document doc, ViewSheet sheet, IList<View> views, int batchIndex,
            IList<string> warnings, bool reserveRightForSchedule = false)
        {
            BoundingBoxUV outline = sheet.Outline;
            double minX = outline.Min.U, maxX = outline.Max.U, minY = outline.Min.V, maxY = outline.Max.V;
            double width = maxX - minX, height = maxY - minY;
            if (width <= 0 || height <= 0) throw new InvalidOperationException("Khổ sheet không hợp lệ.");

            double usableRight = reserveRightForSchedule ? maxX - width * 0.28 : maxX;
            double usableWidth = Math.Max(width * 0.45, usableRight - minX);
            int columns = 2, rows = (views.Count + columns - 1) / columns;
            double cellWidth = usableWidth * 0.42;
            double usableTop = maxY - height * 0.10, usableBottom = minY + height * 0.10;
            double cellHeight = (usableTop - usableBottom) / Math.Max(1, rows);
            double targetWidth = cellWidth * 0.92;
            double targetHeight = cellHeight * 0.76;
            double leftCenter = minX + usableWidth * 0.28;
            double rightCenter = minX + usableWidth * 0.72;

            var created = new List<Viewport>();
            XYZ tempCenter = new XYZ((minX + usableRight) * 0.5, (minY + maxY) * 0.5, 0);
            for (int i = 0; i < views.Count; i++)
            {
                Viewport viewport = Viewport.Create(doc, sheet.Id, views[i].Id, tempCenter);
                FootingDrawingSheetLayout.ApplyPreferredViewportType(doc, viewport, views[i]);
                doc.Regenerate();
                FootingDrawingViewportTitles.Center(viewport, warnings);
                created.Add(viewport);
            }
            double rightReserveMm = reserveRightForSchedule ? 140.0 : 70.0;
            SDK_HD.KStruct.Core.Layout.TightSheetPacker.PackViewports(doc, sheet, created, 10.0, rightReserveMm, 35.0, 5.0);
            foreach (Viewport vp in created)
                FootingDrawingViewportTitles.Center(vp, warnings);
            doc.Regenerate();
        }

        private static void FitViewportToCell(Document doc, View view, Viewport viewport,
            double targetWidth, double targetHeight, IList<string> warnings)
        {
            try
            {
                Outline bounds = viewport.GetBoxOutline();
                double viewWidth = bounds.MaximumPoint.X - bounds.MinimumPoint.X;
                double viewHeight = bounds.MaximumPoint.Y - bounds.MinimumPoint.Y;
                if (viewWidth <= 0 || viewHeight <= 0) return;

                double factor = Math.Max(viewWidth / targetWidth, viewHeight / targetHeight);
                int currentScale = view.Scale;
                int fittedScale = Math.Max(1, Math.Min(200, (int)Math.Ceiling(currentScale * factor)));
                if (fittedScale != currentScale && (factor > 1.03 || factor < 0.97))
                {
                    view.Scale = fittedScale;
                    doc.Regenerate();
                    bounds = viewport.GetBoxOutline();
                    viewWidth = bounds.MaximumPoint.X - bounds.MinimumPoint.X;
                    viewHeight = bounds.MaximumPoint.Y - bounds.MinimumPoint.Y;
                }

                if (viewWidth > targetWidth * 1.02 || viewHeight > targetHeight * 1.02)
                    warnings.Add("View " + view.Name + " vượt vùng fit sheet ở tỷ lệ 1:" + view.Scale + ".");
            }
            catch (Exception ex)
            {
                warnings.Add("Không thể fit crop view " + view.Name + ": " + ex.Message);
            }
        }

        private static double locationZ(FamilyInstance fi) => (fi.Location as LocationPoint)?.Point.Z ?? 0;
        private static XYZ SafeCenter(BoundingBoxXYZ box)
        {
            XYZ local = new XYZ((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, (box.Min.Z + box.Max.Z) / 2);
            return box.Transform != null ? box.Transform.OfPoint(local) : local;
        }
        private static List<XYZ> WorldCorners(BoundingBoxXYZ box)
        {
            Transform t = box.Transform ?? Transform.Identity; var result = new List<XYZ>();
            for (int x=0;x<2;x++) for(int y=0;y<2;y++) for(int z=0;z<2;z++) result.Add(t.OfPoint(new XYZ(x==0?box.Min.X:box.Max.X,y==0?box.Min.Y:box.Max.Y,z==0?box.Min.Z:box.Max.Z)));
            return result;
        }
        internal static bool IsPileCapForPolicy(FamilyInstance footing) => IsPileCap(footing);
        private static bool IsPileCap(FamilyInstance footing) =>
            footing != null && FootingDrawingLayerPolicy.DetectPileCap(footing.Symbol?.FamilyName, footing.Name);

        private static string FormatName(string pattern, FamilyInstance footing, FootingDrawingProfile profile)
        {
            string mark = footing.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string type = footing.Symbol == null ? "Móng" : footing.Symbol.Name;
            string level = footing.LevelId == ElementId.InvalidElementId ? "" : footing.Document.GetElement(footing.LevelId)?.Name ?? "";
            bool isPile = FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode, IsPileCap(footing));
            string defaultPattern = isPile ? "Đài cọc - {Mark}" : "Móng đơn - {Mark}";
            string actualPattern = string.IsNullOrWhiteSpace(pattern) ? defaultPattern : pattern;
            return actualPattern.Replace("{Mark}", string.IsNullOrWhiteSpace(mark) ? footing.Id.Value.ToString() : mark.Trim())
                .Replace("{Id}", footing.Id.Value.ToString()).Replace("{Type}", type).Replace("{Level}", level);
        }
        private static string FormatViewName(string pattern, FamilyInstance footing, string role)
        {
            return FootingDrawingViewNameFormatter.Format(
                pattern,
                role,
                footing.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
                footing.Id.Value.ToString());
        }
        private static string UniqueName(string value, HashSet<string> names)
        {
            if (!names.Contains(value)) return value;
            for (int i=2;;i++) { string test=value+" ("+i+")"; if (!names.Contains(test)) return test; }
        }
        private static string UniqueNumber(string prefix, string id, HashSet<string> numbers)
        {
            string value=prefix+id; for(int i=2;numbers.Contains(value);i++) value=prefix+id+"-"+i; return value;
        }
    }
}












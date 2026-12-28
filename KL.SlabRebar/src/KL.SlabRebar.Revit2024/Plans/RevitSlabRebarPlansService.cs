using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.Structure;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Plans;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Plans
{
    public sealed class RevitSlabRebarPlansService
    {
        private readonly Document _doc;
        private static readonly Guid RebarOwnershipGuid = new Guid(OwnershipMetadata.SchemaGuid);
        private static readonly Guid DrawingOwnershipGuid = new Guid("9A3C7E21-5B4D-4F18-8E92-1C6A4D7F5002");

        public RevitSlabRebarPlansService(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        }

        public List<string> GetViewTemplateNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => v.IsTemplate)
                .Select(v => v.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetRebarTagTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Select(s => s.FamilyName + " : " + s.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetMraTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(MultiReferenceAnnotationType))
                .Cast<MultiReferenceAnnotationType>()
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetDimensionTypeNames()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(DimensionType))
                .Cast<DimensionType>()
                .Where(t => t.StyleType == DimensionStyleType.Linear)
                .Select(t => t.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<string> GetTitleBlockNames()
        {
            return new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Select(s => s.FamilyName + " : " + s.Name)
                .OrderBy(n => n)
                .ToList();
        }

        public List<ExistingSlabRebarItem> ScanExistingSlabRebar()
        {
            var items = new List<ExistingSlabRebarItem>();
            var rebarSchema = Schema.Lookup(RebarOwnershipGuid);

            var rebars = new FilteredElementCollector(_doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>()
                .ToList();

            foreach (var rb in rebars)
            {
                var host = _doc.GetElement(rb.GetHostId()) as Floor;
                if (host == null) continue;

                var level = _doc.GetElement(host.LevelId) as Level;
                var thickParam = host.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM);
                double thickMm = thickParam != null ? UnitConverter.FeetToMm(thickParam.AsDouble()) : 0;

                double slabBottomZMm = level != null ? UnitConverter.FeetToMm(level.Elevation) - thickMm : 0;
                var hostBb = host.get_BoundingBox(null);
                if (hostBb != null) slabBottomZMm = UnitConverter.FeetToMm(hostBb.Min.Z);

                var rbBb = rb.get_BoundingBox(null);
                double centerZMm = rbBb != null ? UnitConverter.FeetToMm((rbBb.Min.Z + rbBb.Max.Z) * 0.5) : slabBottomZMm + thickMm * 0.5;
                var midPt = rbBb != null
                    ? new Point2D(UnitConverter.FeetToMm((rbBb.Min.X + rbBb.Max.X) * 0.5), UnitConverter.FeetToMm((rbBb.Min.Y + rbBb.Max.Y) * 0.5))
                    : new Point2D(0, 0);

                var barType = _doc.GetElement(rb.GetTypeId()) as RebarBarType;
                double diaMm = barType != null ? UnitConverter.FeetToMm(barType.BarNominalDiameter) : 10.0;
                double spacingMm = rb.Quantity > 1 && rb.MaxSpacing > 0 ? UnitConverter.FeetToMm(rb.MaxSpacing) : 0;

                LayerRole? managedRole = null;
                if (rebarSchema != null)
                {
                    var entity = rb.GetEntity(rebarSchema);
                    if (entity != null && entity.IsValid() && entity.Get<bool>("PluginManaged"))
                    {
                        if (Enum.TryParse(entity.Get<string>("Role"), out LayerRole parsed))
                            managedRole = parsed;
                    }
                }

                items.Add(new ExistingSlabRebarItem
                {
                    ElementUniqueId = rb.UniqueId,
                    HostUniqueId = host.UniqueId,
                    LevelUniqueId = level != null ? level.UniqueId : string.Empty,
                    LevelName = level != null ? level.Name : "Unknown",
                    SlabBottomZMm = slabBottomZMm,
                    SlabThicknessMm = thickMm,
                    BarCenterZMm = centerZMm,
                    DiameterMm = diaMm,
                    SpacingMm = spacingMm,
                    Quantity = rb.Quantity,
                    ManagedRole = managedRole,
                    MidPointXYMm = midPt,
                    LabelText = spacingMm > 0 ? $"Ø{diaMm:0}a{spacingMm:0}" : $"Ø{diaMm:0} ({rb.Quantity})"
                });
            }

            return items;
        }

        public HashSet<string> GetExistingManagedViewKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return keys;

            var views = new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => !v.IsTemplate);
            foreach (var v in views)
            {
                var entity = v.GetEntity(schema);
                if (entity != null && entity.IsValid() && entity.Get<bool>("PluginManaged"))
                {
                    string key = entity.Get<string>("OwnershipKey");
                    if (!string.IsNullOrEmpty(key)) keys.Add(key);
                }
            }
            return keys;
        }

        public SlabRebarPlansExecutionReport Execute(
            SlabRebarPlansPreview preview,
            SlabRebarPlansOptions options,
            Action<double, string> onProgress = null,
            CancellationToken cancelToken = default)
        {
            var report = new SlabRebarPlansExecutionReport();
            if (preview == null || preview.Views.Count == 0)
            {
                report.Warnings.Add("Không có mặt bằng nào để tạo.");
                report.Success = true;
                return report;
            }

            var structuralPlanType = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(t => t.ViewFamily == ViewFamily.StructuralPlan);

            if (structuralPlanType == null)
            {
                report.Errors.Add("Dự án chưa có ViewFamilyType Structural Plan.");
                return report;
            }

            var viewTemplate = string.IsNullOrWhiteSpace(options.ViewTemplateName)
                ? null
                : new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .FirstOrDefault(v => v.IsTemplate && v.Name == options.ViewTemplateName);

            var tagSymbol = string.IsNullOrWhiteSpace(options.TagTypeName)
                ? null
                : new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_RebarTags).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                    .FirstOrDefault(s => (s.FamilyName + " : " + s.Name) == options.TagTypeName);

            var mraType = string.IsNullOrWhiteSpace(options.MraTypeName)
                ? null
                : new FilteredElementCollector(_doc).OfClass(typeof(MultiReferenceAnnotationType)).Cast<MultiReferenceAnnotationType>()
                    .FirstOrDefault(t => t.Name == options.MraTypeName);

            var titleBlock = string.IsNullOrWhiteSpace(options.TitleBlockName)
                ? null
                : new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                    .FirstOrDefault(s => (s.FamilyName + " : " + s.Name) == options.TitleBlockName);

            using (var tg = new TransactionGroup(_doc, "KL Slab Rebar Plans"))
            {
                tg.Start();
                try
                {
                    int total = preview.Views.Count;
                    int idx = 0;

                    using (var tx = new Transaction(_doc, "Create/Update Slab Rebar Plans"))
                    {
                        tx.Start();
                        if (tagSymbol != null && !tagSymbol.IsActive) tagSymbol.Activate();
                        if (titleBlock != null && !titleBlock.IsActive) titleBlock.Activate();

                        foreach (var pv in preview.Views)
                        {
                            if (cancelToken.IsCancellationRequested)
                            {
                                tx.RollBack();
                                tg.RollBack();
                                report.Cancelled = true;
                                return report;
                            }

                            idx++;
                            onProgress?.Invoke(idx * 100.0 / total, $"Đang xử lý: {pv.ViewName}");

                            var level = _doc.GetElement(pv.LevelUniqueId) as Level;
                            if (level == null)
                            {
                                report.Warnings.Add($"Không tìm thấy tầng cho '{pv.ViewName}'.");
                                continue;
                            }

                            // 1. Find existing managed view or create new Structural Plan (idempotent).
                            ViewPlan planView = FindManagedViewByKey(pv.OwnershipKey);
                            bool isNew = planView == null;
                            if (isNew)
                            {
                                planView = ViewPlan.Create(_doc, structuralPlanType.Id, level.Id);
                                planView.Name = EnsureUniqueViewName(pv.ViewName);
                                TagManagedElement(planView, pv.OwnershipKey);
                                report.CreatedViews++;
                            }
                            else
                            {
                                report.UpdatedViews++;
                            }

                            // 2. Apply View Template, Scale, Crop Region, View Range.
                            if (viewTemplate != null)
                            {
                                try { planView.ViewTemplateId = viewTemplate.Id; } catch { /* template may lock incompatible props */ }
                            }
                            try { planView.Scale = options.ViewScale; } catch { /* locked by template */ }

                            ApplyCropAndViewRange(planView, pv, options.CropMarginMm);

                            // 3. Control Rebar Set display mode ONLY (never alter geometry or quantity!).
                            ApplyRebarPresentationMode(planView, pv.RebarItems, options.DisplayMode);

                            // 4. Tags (preserve manual annotations on update unless RebuildManagedTags is requested).
                            if (options.CreateTags)
                            {
                                int existingManualTags = CountExistingTagsInView(planView);
                                if (!isNew && options.PreserveManualAnnotations && !options.RebuildManagedTags && existingManualTags > 0)
                                {
                                    report.PreservedManualTags += existingManualTags;
                                }
                                else
                                {
                                    foreach (var tp in pv.TagPlacements)
                                    {
                                        if (tp.ReviewRequired) report.ReviewRequiredTags++;
                                        var rb = _doc.GetElement(tp.TargetElementId) as Autodesk.Revit.DB.Structure.Rebar;
                                        if (rb == null) continue;

                                        if (options.UseMultiReferenceAnnotation && mraType != null && rb.Quantity > 1)
                                        {
                                            try
                                            {
                                                var mraOpts = new MultiReferenceAnnotationOptions(mraType)
                                                {
                                                    DimensionLineOrigin = new XYZ(UnitConverter.MmToFeet(tp.PlacedViewMm.X), UnitConverter.MmToFeet(tp.PlacedViewMm.Y), level.Elevation),
                                                    DimensionLineDirection = XYZ.BasisX,
                                                    DimensionPlaneNormal = XYZ.BasisZ,
                                                    TagHeadPosition = new XYZ(UnitConverter.MmToFeet(tp.PlacedViewMm.X), UnitConverter.MmToFeet(tp.PlacedViewMm.Y), level.Elevation)
                                                };
                                                mraOpts.SetElementsToDimension(new List<ElementId> { rb.Id });
                                                MultiReferenceAnnotation.Create(_doc, planView.Id, mraOpts);
                                                report.CreatedTags++;
                                                continue;
                                            }
                                            catch (Exception ex)
                                            {
                                                report.Warnings.Add($"MRA fallback về IndependentTag cho {rb.Id.Value}: {ex.Message}");
                                            }
                                        }

                                        try
                                        {
                                            var tagPt = new XYZ(UnitConverter.MmToFeet(tp.PlacedViewMm.X), UnitConverter.MmToFeet(tp.PlacedViewMm.Y), level.Elevation);
                                            var tag = IndependentTag.Create(
                                                _doc,
                                                planView.Id,
                                                new Reference(rb),
                                                addLeader: true,
                                                TagMode.TM_ADDBY_CATEGORY,
                                                TagOrientation.Horizontal,
                                                tagPt);
                                            if (tag != null)
                                            {
                                                if (tagSymbol != null) tag.ChangeTypeId(tagSymbol.Id);
                                                TagManagedElement(tag, pv.OwnershipKey + "|TAG|" + rb.UniqueId);
                                                report.CreatedTags++;
                                            }
                                        }
                                        catch (Exception ex)
                                        {
                                            report.Warnings.Add($"Không tạo được tag cho Rebar {rb.Id.Value}: {ex.Message}");
                                        }
                                    }
                                }
                            }

                            // 5. Create Sheet & place Viewport (idempotent).
                            if (options.CreateSheets && titleBlock != null)
                            {
                                var sheet = FindManagedSheetByKey(pv.OwnershipKey);
                                if (sheet == null)
                                {
                                    sheet = ViewSheet.Create(_doc, titleBlock.Id);
                                    sheet.SheetNumber = EnsureUniqueSheetNumber(pv.ProposedSheetNumber);
                                    sheet.Name = pv.ProposedSheetName;
                                    TagManagedElement(sheet, pv.OwnershipKey);
                                    report.CreatedSheets++;
                                }

                                if (Viewport.CanAddViewToSheet(_doc, sheet.Id, planView.Id))
                                {
                                    var center = new XYZ(UnitConverter.MmToFeet(options.SheetWidthMm * 0.5), UnitConverter.MmToFeet(options.SheetHeightMm * 0.5), 0);
                                    Viewport.Create(_doc, sheet.Id, planView.Id, center);
                                }
                            }
                        }

                        _doc.Regenerate();
                        tx.Commit();
                    }

                    tg.Assimilate();
                    report.Success = report.Errors.Count == 0;
                    onProgress?.Invoke(100, "Hoàn tất.");
                }
                catch (Exception ex)
                {
                    tg.RollBack();
                    report.Success = false;
                    report.Errors.Add($"Đã rollback do lỗi: {ex.Message}");
                }
            }

            return report;
        }

        private void ApplyCropAndViewRange(ViewPlan view, PlannedPlanView pv, double marginMm)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            double maxThicknessMm = 150.0;

            foreach (var hostUid in pv.RebarItems.Select(i => i.HostUniqueId).Distinct())
            {
                var elem = _doc.GetElement(hostUid);
                var bb = elem?.get_BoundingBox(null);
                if (bb == null) continue;
                minX = Math.Min(minX, bb.Min.X);
                minY = Math.Min(minY, bb.Min.Y);
                maxX = Math.Max(maxX, bb.Max.X);
                maxY = Math.Max(maxY, bb.Max.Y);
                maxThicknessMm = Math.Max(maxThicknessMm, UnitConverter.FeetToMm(bb.Max.Z - bb.Min.Z));
            }

            if (minX < maxX && minY < maxY)
            {
                double m = UnitConverter.MmToFeet(Math.Max(0, marginMm));
                view.CropBoxActive = true;
                view.CropBoxVisible = false;
                var crop = view.CropBox;
                crop.Min = new XYZ(minX - m, minY - m, crop.Min.Z);
                crop.Max = new XYZ(maxX + m, maxY + m, crop.Max.Z);
                view.CropBox = crop;
            }

            try
            {
                var vr = view.GetViewRange();
                vr.SetOffset(PlanViewPlane.TopClipPlane, UnitConverter.MmToFeet(300));
                vr.SetOffset(PlanViewPlane.CutPlane, UnitConverter.MmToFeet(50));
                vr.SetOffset(PlanViewPlane.BottomClipPlane, UnitConverter.MmToFeet(-(maxThicknessMm + 200)));
                vr.SetOffset(PlanViewPlane.ViewDepthPlane, UnitConverter.MmToFeet(-(maxThicknessMm + 400)));
                view.SetViewRange(vr);
            }
            catch
            {
                // View Range may be locked by the chosen View Template.
            }
        }

        private void ApplyRebarPresentationMode(ViewPlan view, IReadOnlyList<ExistingSlabRebarItem> items, RebarDisplayMode mode)
        {
            var revitMode = mode == RebarDisplayMode.Middle
                ? RebarPresentationMode.Middle
                : mode == RebarDisplayMode.FirstAndLast
                    ? RebarPresentationMode.FirstLast
                    : RebarPresentationMode.All;

            foreach (var item in items)
            {
                var rb = _doc.GetElement(item.ElementUniqueId) as Autodesk.Revit.DB.Structure.Rebar;
                if (rb == null || rb.Quantity <= 1) continue;
                try { rb.SetPresentationMode(view, revitMode); } catch { /* ignore unsupported shape */ }
            }
        }

        private int CountExistingTagsInView(View view)
        {
            return new FilteredElementCollector(_doc, view.Id)
                .OfClass(typeof(IndependentTag))
                .GetElementCount();
        }

        private ViewPlan FindManagedViewByKey(string key)
        {
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return null;
            return new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .FirstOrDefault(v =>
                {
                    if (v.IsTemplate) return false;
                    var e = v.GetEntity(schema);
                    return e != null && e.IsValid() && e.Get<bool>("PluginManaged") && e.Get<string>("OwnershipKey") == key;
                });
        }

        private ViewSheet FindManagedSheetByKey(string key)
        {
            var schema = Schema.Lookup(DrawingOwnershipGuid);
            if (schema == null) return null;
            return new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .FirstOrDefault(s =>
                {
                    var e = s.GetEntity(schema);
                    return e != null && e.IsValid() && e.Get<bool>("PluginManaged") && e.Get<string>("OwnershipKey") == key;
                });
        }

        private void TagManagedElement(Element elem, string key)
        {
            var schema = GetOrCreateDrawingSchema();
            var entity = new Entity(schema);
            entity.Set("PluginManaged", true);
            entity.Set("OwnershipKey", key ?? string.Empty);
            elem.SetEntity(entity);
        }

        private static Schema GetOrCreateDrawingSchema()
        {
            var existing = Schema.Lookup(DrawingOwnershipGuid);
            if (existing != null) return existing;

            var builder = new SchemaBuilder(DrawingOwnershipGuid);
            builder.SetSchemaName("KLSlabRebarPlansOwnership");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("PluginManaged", typeof(bool));
            builder.AddSimpleField("OwnershipKey", typeof(string));
            return builder.Finish();
        }

        private string EnsureUniqueViewName(string baseName)
        {
            var existing = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(baseName)) return baseName;
            int i = 2;
            while (existing.Contains($"{baseName} ({i})")) i++;
            return $"{baseName} ({i})";
        }

        private string EnsureUniqueSheetNumber(string baseNumber)
        {
            var existing = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(baseNumber)) return baseNumber;
            int i = 2;
            while (existing.Contains($"{baseNumber}-{i}")) i++;
            return $"{baseNumber}-{i}";
        }
    }
}

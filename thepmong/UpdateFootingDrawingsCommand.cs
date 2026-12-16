using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class UpdateFootingDrawingsCommand : IExternalCommand
    {
        private sealed class FoundationFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) => element is FamilyInstance fi && fi.Category != null &&
                fi.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation && fi.Location is LocationPoint;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;
            try
            {
                List<FamilyInstance> footings = ui.Selection.GetElementIds().Select(doc.GetElement).OfType<FamilyInstance>()
                    .Where(IsFoundation).Distinct().ToList();
                var hostIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // Explicit selection always takes precedence. Never also update a different
                // footing merely because its drawing happens to be the active view.
                if (footings.Count == 0 && ui.Selection.GetElementIds().Count == 0)
                {
                    if (FootingDrawingStorage.TryRead(ui.ActiveView, out string activeHost,
                        out string activeRole, out double activeMargin))
                        hostIds.Add(activeHost);
                    else if (ui.ActiveView is ViewSheet activeSheet)
                    {
                        foreach (ElementId vpId in activeSheet.GetAllViewports())
                        {
                            Viewport vp = doc.GetElement(vpId) as Viewport;
                            View vpView = vp == null ? null : doc.GetElement(vp.ViewId) as View;
                            if (FootingDrawingStorage.TryRead(vpView, out string vpHost, out string vpRole, out double vpMargin))
                                hostIds.Add(vpHost);
                        }
                        foreach (ScheduleSheetInstance ssi in new FilteredElementCollector(doc, activeSheet.Id)
                            .OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>()
                            .Where(s => !s.IsTitleblockRevisionSchedule))
                        {
                            View schedView = doc.GetElement(ssi.ScheduleId) as View;
                            if (FootingDrawingStorage.TryRead(schedView, out string sHost, out string sRole, out double sMargin))
                                hostIds.Add(sHost);
                        }
                    }
                }
                foreach (ElementId selectedId in ui.Selection.GetElementIds())
                {
                    Element selected = doc.GetElement(selectedId);
                    View view = selected as View;
                    if (selected is Viewport viewport) view = doc.GetElement(viewport.ViewId) as View;
                    else if (selected is ScheduleSheetInstance ssi) view = doc.GetElement(ssi.ScheduleId) as View;
                    if (FootingDrawingStorage.TryRead(view, out string viewHost, out string viewRole, out double viewMargin)) hostIds.Add(viewHost);
                }
                foreach (string uniqueId in hostIds)
                    if (doc.GetElement(uniqueId) is FamilyInstance markedFooting && IsFoundation(markedFooting)) footings.Add(markedFooting);
                if (footings.Count == 0)
                {
                    IList<Reference> picked = ui.Selection.PickObjects(ObjectType.Element, new FoundationFilter(), "Chọn móng có hồ sơ KStruct cần cập nhật");
                    footings = picked.Select(x => doc.GetElement(x)).OfType<FamilyInstance>().Where(IsFoundation).Distinct().ToList();
                }
                if (footings.Count == 0) return Result.Cancelled;

                footings = footings.GroupBy(f => f.Id).Select(group => group.First()).ToList();
                int updated = 0;
                var skipped = new List<string>();
                var warnings = new List<string>();
                using (var tx = new Transaction(doc, "KStruct - Cập nhật hồ sơ móng"))
                {
                    tx.Start();
                    foreach (FamilyInstance footing in footings)
                    {
                        List<View> views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                            .Where(v => !v.IsTemplate && FootingDrawingStorage.TryRead(v, out string host, out string role, out double margin) &&
                                host == footing.UniqueId && role != "Sheet" &&
                                (FootingDrawingStorage.Version(v) < 3 || FootingDrawingDetailState.OwnsView(v, footing))).ToList();
                        if (views.Count == 0)
                        {
                            // Legacy sections created before view metadata used the numeric ElementId in their names.
                            string legacy = "KStruct - MĐ " + footing.Id.Value + " - MC";
                            views = new FilteredElementCollector(doc).OfClass(typeof(ViewSection)).Cast<ViewSection>()
                                .Where(v => !v.IsTemplate && v.Name.StartsWith(legacy, StringComparison.OrdinalIgnoreCase)).Cast<View>().ToList();
                        }
                        if (views.Count == 0) { skipped.Add("Móng " + footing.Id.Value + ": không tìm thấy view đã tạo."); continue; }
                        int priorWarningCount = warnings.Count;
                        using (var sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                foreach (View view in views)
                                {
                                    double margin = 300;
                                    FootingDrawingStorage.TryRead(view, out string ignoredHost, out string role, out margin);
                                    if (view is ViewSchedule schedule && role == FootingRebarSchedulePolicy.ScheduleRole)
                                    {
                                        FootingRebarScheduleBuilder.RefreshFilter(doc, schedule, footing, warnings);
                                        continue;
                                    }
                                    FootingDrawingProfile pose=FootingDrawingDetailState.Read(view,footing,out IList<string> linked);
                                    if(pose!=null && !view.IsCallout)FootingDrawingBuilder.FollowHostPose(view,footing,pose);
                                    if (view is ViewSection detailAxis && detailAxis.ViewType == ViewType.Detail &&
                                        (role == "Detail-X" || role == "Detail-Y"))
                                    {
                                        Transform axes = FootingDrawingGeometry.Axes(footing);
                                        XYZ expectedRight = (role == "Detail-X" ? axes.BasisX : axes.BasisY).Normalize();
                                        double alignment = Math.Abs(detailAxis.RightDirection.Normalize().DotProduct(expectedRight));
                                        if (alignment < 0.999)
                                            throw new InvalidOperationException("View " + detailAxis.Name +
                                                " dùng trục mặt cắt cũ không khớp " + role +
                                                ". Hãy tạo lại hồ sơ móng để hiệu chỉnh trục X/Y an toàn; không tự xoay View cũ có annotation.");
                                        if (pose != null)
                                            FootingDrawingBuilder.AlignDetailRowOnUpdate(
                                                detailAxis, footing, pose, role, warnings);
                                    }
                                    FootingDrawingBuilder.UpdateCrop(view, footing, margin, role, warnings);
                                }
                                doc.Regenerate();
                                foreach (View view in views)
                                {
                                    FootingDrawingProfile options = FootingDrawingDetailState.Read(view, footing, out IList<string> targetIds);
                                    if (options == null) continue;
                                    FootingDrawingStorage.TryRead(view, out string tagHost, out string tagRole, out double tagMargin);
                                    if (view is ViewSchedule && tagRole == FootingRebarSchedulePolicy.ScheduleRole)
                                    {
                                        FootingDrawingDetailState.Save(view, footing, options, null);
                                        continue;
                                    }
                                    FootingDrawingBuilder.TrySetTitleOnSheet(view, footing, tagRole);
                                    bool isPlanView = view is ViewPlan || (view.IsCallout && FootingDrawingBuilder.IsPlanRole(tagRole));
                                    if (isPlanView && view.IsCallout && options.HasDetails)
                                    {
                                        var targets = targetIds.Select(id => doc.GetElement(id)).OfType<ViewSection>()
                                            .Where(section => FootingDrawingStorage.TryRead(section, out string targetHost, out string targetRole, out double targetMargin) &&
                                                targetHost == footing.UniqueId && section.ViewType == ViewType.Detail &&
                                                (targetRole.StartsWith("Detail-", StringComparison.Ordinal) || targetRole.StartsWith("Section-", StringComparison.Ordinal))).ToList();
                                        if (targets.Count == 0) throw new InvalidOperationException("Thiếu Detail View liên kết hoặc bộ cũ dùng Section View; hãy tạo lại hồ sơ bằng Detail.");
                                        if (targets.Count < targetIds.Count)
                                            warnings.Add(view.Name + ": một số Detail View liên kết đã bị xóa thủ công; tiếp tục cập nhật " + targets.Count + " Detail View còn lại.");
                                        FootingDrawingDetailLinks.Refresh(doc, footing, view, targets, warnings);
                                    }
                                    if (view is ViewSection pileSection &&
                                        (tagRole == "Detail-X" || tagRole == "Detail-Y"))
                                    {
                                        FootingPileSectionDetailBuilder.Refresh(doc, pileSection, footing, options, warnings);
                                        FootingDrawingVisibility.ClearColumnBarsUnobscuredInSection(pileSection, footing, warnings);
                                    }
                                    if (tagRole == "Detail-X" || tagRole == "Detail-Y")
                                    {
                                        DimensionType dimensionType = FootingDrawingDimensions.ResolveDimensionType(doc, options, warnings, view.Name);
                                        FootingDrawingDimensions.RefreshSection(doc, footing, view, dimensionType, options, warnings);
                                        FootingSectionOrthoAnnotations.RefreshSectionElevations(doc, footing, view, warnings, options);
                                        FootingDrawingGrids.AdjustInView(doc, footing, view, options, warnings);
                                    }
                                    else if (isPlanView && FootingDrawingBuilder.IsPlanRole(tagRole))
                                    {
                                        DimensionType dimensionType = FootingDrawingDimensions.ResolveDimensionType(doc, options, warnings, view.Name);
                                        FootingDrawingDimensions.RefreshPlan(doc, footing, view, dimensionType, options, warnings);
                                        FootingDrawingGrids.AdjustInView(doc, footing, view, options, warnings);
                                    }
                                    if (tagRole == "Plan-Ring" && isPlanView)
                                    {
                                        FootingDrawingVisibility.ApplyPlanRingUnobscured(view, footing, warnings);
                                        FootingPlanRebarAnnotationBuilder.RefreshRing(doc, view, footing, options, warnings);
                                    }
                                    else if (options.UsePlanBendingDetails && isPlanView && FootingDrawingBuilder.IsPlanRole(tagRole))
                                    {
                                        FootingPlanBendingDetailBuilder.Refresh(doc, view, footing, options, tagRole == "Plan-Top", warnings);
                                    }
                                    else if (options.UsePlanDetailComponents && isPlanView && FootingDrawingBuilder.IsPlanRole(tagRole))
                                    {
                                        FootingPlanBendingDetailBuilder.ClearAll(view, footing);
                                        FootingPlanDetailComponentBuilder.Refresh(doc, view, footing, options, tagRole == "Plan-Top", warnings);
                                        FootingPlanRebarAnnotationBuilder.Refresh(doc, view, footing, tagRole == "Plan-Top", options, warnings);
                                    }
                                    else if ((tagRole == "Detail-X" || tagRole == "Detail-Y") &&
                                             FootingSectionOrthoAnnotations.TryRefreshSectionTags(doc, footing, view, options, null, warnings))
                                    {
                                        // Section rebar tags refreshed with 90-degree orthogonal leaders.
                                    }
                                    else
                                    {
                                        if (isPlanView) FootingPlanBendingDetailBuilder.ClearAll(view, footing);
                                        FootingDrawingRebarMultiTags.Refresh(doc, footing, view, tagRole, options, warnings);
                                    }
                                    FootingDrawingBeamBreaks.Refresh(doc, footing, view, options, warnings);
                                    FootingDrawingDetailState.Save(view,footing,options,targetIds.Select(id=>doc.GetElement(id)).OfType<ViewSection>());
                                }
                                doc.Regenerate();
                                var viewIds=new HashSet<ElementId>(views.Select(view=>view.Id));
                                foreach(Viewport viewport in new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>()
                                    .Where(viewport=>viewIds.Contains(viewport.ViewId)))
                                    FootingDrawingViewportTitles.Center(viewport,warnings);
                                if (sub.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Revit không chấp nhận crop mới.");
                                updated += views.Count;
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                while (warnings.Count > priorWarningCount) warnings.RemoveAt(warnings.Count - 1);
                                skipped.Add("Móng " + footing.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (updated == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Cập nhật hồ sơ móng", "Không có view nào được cập nhật.\n" + string.Join("\n", skipped.Take(10)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Revit không commit được cập nhật.");
                }
                string report = "Đã cập nhật crop/view range của " + updated + " view; khôi phục ký hiệu Detail gốc, gỡ reference phụ của KStruct và làm mới Breakline có mã sở hữu. Làm mới MultiTag của lệnh và căn giữa title viewport; tag/dimension thủ công được giữ nguyên.";
                if (warnings.Count > 0 || skipped.Count > 0)
                    report += "\nHồ sơ còn mục cần kiểm tra; chưa xác nhận đủ để phát hành.";
                if (warnings.Count > 0) report += "\nCảnh báo: " + warnings.Count + ". Xem toàn bộ chi tiết bên dưới.";
                if (skipped.Count > 0) report += "\nBỏ qua:\n" + string.Join("\n", skipped.Take(10));
                FootingDrawingReport.Show("KStruct - Cập nhật hồ sơ móng", report, warnings, skipped);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message = ex.ToString(); TaskDialog.Show("KStruct - Cập nhật hồ sơ móng", ex.Message); return Result.Failed; }
        }
        private static bool IsFoundation(FamilyInstance fi) => fi != null && fi.Category != null &&
            fi.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation && fi.Location is LocationPoint;
    }
}



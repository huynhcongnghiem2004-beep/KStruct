using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingDetailLinks
    {
        private const string ReferenceKind = "DetailReference";

        internal static void Refresh(Document doc,FamilyInstance host,View callout,IList<ViewSection> details,IList<string> warnings)
        {
            Refresh(doc,host,new[]{callout},details,warnings);
        }

        internal static void Refresh(Document doc,FamilyInstance host,IList<View> callouts,IList<ViewSection> details,IList<string> warnings)
        {
            if(callouts==null||callouts.Count==0||callouts.Any(callout=>callout==null||!callout.IsCallout))
                throw new InvalidOperationException("Ký hiệu Detail gốc cần hiển thị trên callout móng.");
            if(details.Count==0 || details.Any(detail=>detail.ViewType!=ViewType.Detail || !FootingDrawingDetailState.OwnsView(detail,host)))
                throw new InvalidOperationException("Cần Detail View do KStruct tạo cho đúng móng.");

            var categories = new[] { new ElementId(BuiltInCategory.OST_Sections),
                new ElementId(BuiltInCategory.OST_Viewers) };
            foreach(View callout in callouts)
            {
                if(callout.AreAnnotationCategoriesHidden)
                {
                    try { callout.AreAnnotationCategoriesHidden=false; }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings?.Add(callout.Name+": View Template đang khóa ẩn Annotation Categories."); }
                }
                foreach (ElementId category in categories.Where(callout.CanCategoryBeHidden))
                {
                    if (!callout.GetCategoryHidden(category)) continue;
                    try { callout.SetCategoryHidden(category, false); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings?.Add(callout.Name+": View Template đang khóa ẩn ký hiệu mặt cắt."); }
                }
            }

            var plans=new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v=>!v.IsTemplate && (v is ViewPlan || (v is ViewSection && v.ViewType==ViewType.Detail && v.IsCallout)))
                .ToList();
            var savedLinks=new Dictionary<long,HashSet<string>>();
            foreach(View plan in plans.Where(plan=>plan.IsCallout))
            {
                FootingDrawingProfile options=FootingDrawingDetailState.Read(plan,host,out IList<string> targets);
                if(options!=null && targets.Count>0)
                    savedLinks[plan.Id.Value]=new HashSet<string>(targets,StringComparer.Ordinal);
            }

            var allowedByDetail=new Dictionary<long,HashSet<long>>();
            foreach(ViewSection detail in details)
            {
                // Both plan callouts (Top/Bot) may share the same native Detail marker.
                // Read exact saved links rather than inferring ownership from names or host alone.
                var allowed=new HashSet<long>(callouts.Select(c=>c.Id.Value));
                foreach(var entry in savedLinks)
                    if(entry.Value.Contains(detail.UniqueId))allowed.Add(entry.Key);
                allowedByDetail[detail.Id.Value]=allowed;
            }

            var ownedCalloutIds = new HashSet<long>(callouts.Select(c => c.Id.Value));
            foreach(View plan in plans)
            {
                var toUnhide=new List<ElementId>();
                var toHide=new List<ElementId>();
                foreach(ViewSection detail in details)
                {
                    if(plan.Id==detail.Id)continue;
                    bool hidden=detail.IsHidden(plan);
                    if(allowedByDetail[detail.Id.Value].Contains(plan.Id.Value))
                    {
                        if(hidden)toUnhide.Add(detail.Id);
                    }
                    else if(!hidden && detail.CanBeHidden(plan))
                        toHide.Add(detail.Id);
                }
                if(toUnhide.Count==0 && toHide.Count==0) continue;
                bool isOwnedCallout = ownedCalloutIds.Contains(plan.Id.Value);
                if(!isOwnedCallout && doc.IsWorkshared &&
                    WorksharingUtils.GetCheckoutStatus(doc, plan.Id) == CheckoutStatus.OwnedByOtherUser)
                {
                    warnings?.Add(plan.Name + ": đang được người dùng khác giữ quyền (Worksharing); bỏ qua ẩn ký hiệu Detail trên view này.");
                    continue;
                }
                try
                {
                    if(toUnhide.Count>0)plan.UnhideElements(toUnhide);
                    if(toHide.Count>0)plan.HideElements(toHide);
                }
                catch (Exception ex) when (!isOwnedCallout)
                {
                    warnings?.Add(plan.Name + ": không cập nhật được ẩn/hiện ký hiệu Detail (" + ex.Message + ").");
                }
            }

            foreach(ViewSection detail in details)
            {
                var allowed=allowedByDetail[detail.Id.Value];
                int required=plans.Where(plan=>allowed.Contains(plan.Id.Value)).Select(plan=>plan.Scale)
                    .DefaultIfEmpty(callouts.Max(c=>c.Scale)).Max();
                // A template/type can hide the native marker at coarser scales. Adjust only this owned Detail.
                foreach(BuiltInParameter parameter in new[]{BuiltInParameter.SECTION_COARSER_SCALE_PULLDOWN_METRIC,
                    BuiltInParameter.SECTION_COARSER_SCALE_PULLDOWN_IMPERIAL})
                {
                    Parameter scale=detail.get_Parameter(parameter);
                    if(scale!=null && scale.StorageType==StorageType.Integer && scale.AsInteger()>0 && scale.AsInteger()<required)
                    {
                        if(scale.IsReadOnly)warnings.Add(detail.Name+": thuộc tính ẩn ký hiệu theo tỷ lệ đang khóa; kiểm tra Detail Type/template.");
                        else if(!scale.Set(required))warnings.Add(detail.Name+": Revit chưa nhận ngưỡng hiển thị ký hiệu theo tỷ lệ.");
                    }
                }
            }
            doc.Regenerate();
            foreach(View callout in callouts)
            {
                var visible=new HashSet<ElementId>(new FilteredElementCollector(doc,callout.Id).ToElementIds());
                var references = callout.GetReferenceSections();
                var visibleViewerNames = new HashSet<string>(
                    new FilteredElementCollector(doc, callout.Id).OfCategory(BuiltInCategory.OST_Viewers)
                        .WhereElementIsNotElementType().Where(element => !references.Contains(element.Id))
                        .Select(element => element.Name), StringComparer.OrdinalIgnoreCase);
                foreach (ViewSection detail in details)
                {
                    bool nativeVisible = visible.Contains(detail.Id) || visibleViewerNames.Contains(detail.Name);
                    if (nativeVisible)
                    {
                        FootingDrawingDetailState.Clear(callout, host, ReferenceKind, detail.UniqueId);
                        continue;
                    }

                    var existing = references.Where(id =>
                        ReferenceableViewUtils.GetReferencedViewId(doc, id) == detail.Id).ToList();
                    if (existing.Any(visible.Contains)) continue;
                    if (existing.Count > 0)
                    {
                        warnings?.Add(callout.Name + ": ký hiệu tham chiếu tới " + detail.Name +
                            " đã có nhưng chưa hiển thị; kiểm tra crop và View Template.");
                        continue;
                    }

                    TryCreateReference(doc, callout, host, detail, warnings);
                }
            }
        }

        private static void TryCreateReference(Document doc, View callout, FamilyInstance host,
            ViewSection detail, IList<string> warnings)
        {
            using (var attempt = new SubTransaction(doc))
            {
                attempt.Start();
                try
                {
                    // Use the actual cut orientation/location, including any automatic pile-row offset.
                    XYZ axis = detail.RightDirection.Normalize();
                    XYZ origin = detail.Origin;
                    var span = FootingDrawingGeometry.WorldVertices(host)
                        .Select(point => (point - origin).DotProduct(axis)).ToList();
                    XYZ head = global::KStruct.Core.RebarTagPlacement.ProjectToView(callout, origin + axis * span.Min());
                    XYZ tail = global::KStruct.Core.RebarTagPlacement.ProjectToView(callout, origin + axis * span.Max());
                    var before = new HashSet<ElementId>(callout.GetReferenceSections());
                    ViewSection.CreateReferenceSection(doc, callout.Id, detail.Id, head, tail);
                    doc.Regenerate();
                    ElementId markerId = callout.GetReferenceSections().Single(id => !before.Contains(id) &&
                        ReferenceableViewUtils.GetReferencedViewId(doc, id) == detail.Id);
                    FootingDrawingDetailState.Mark(doc.GetElement(markerId), host, callout, ReferenceKind, detail.UniqueId);
                    if (attempt.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không lưu ký hiệu tham chiếu.");
                    if (!new FilteredElementCollector(doc, callout.Id).ToElementIds().Contains(markerId))
                        warnings?.Add(callout.Name + ": ký hiệu của " + detail.Name +
                            " đã tạo nhưng chưa xác minh hiển thị; kiểm tra crop và View Template.");
                }
                catch (Exception ex)
                {
                    if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                    warnings?.Add(callout.Name + ": không tạo được ký hiệu của " + detail.Name + ": " + ex.Message);
                }
            }
        }
    }
}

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
            // Native Detail markers are the authoritative marker. A failed visibility
            // probe must not add a reference marker: it may become visible later and
            // overlap the native marker. Remove only reference markers owned by KStruct.
            foreach (View callout in callouts)
            {
                foreach (ViewSection detail in details)
                    FootingDrawingDetailState.Clear(callout, host, ReferenceKind, detail.UniqueId);
            }
            doc.Regenerate();
            foreach (View callout in callouts)
            {
                var visible = new HashSet<ElementId>(new FilteredElementCollector(doc, callout.Id).ToElementIds());
                var names = new HashSet<string>(new FilteredElementCollector(doc, callout.Id)
                    .OfCategory(BuiltInCategory.OST_Viewers).WhereElementIsNotElementType()
                    .Select(element => element.Name), StringComparer.OrdinalIgnoreCase);
                foreach (ViewSection detail in details)
                {
                    var viewerIds = detail.GetDependentElements(new ElementCategoryFilter(BuiltInCategory.OST_Viewers));
                    bool viewerVisible = viewerIds != null && viewerIds.Any(visible.Contains);
                    if (!visible.Contains(detail.Id) && !viewerVisible && !names.Contains(detail.Name))
                        warnings?.Add(callout.Name + ": chưa xác minh hiển thị ký hiệu gốc của " + detail.Name +
                            "; kiểm tra crop và View Template. Không tạo ký hiệu phụ để tránh trùng.");
                }
            }
        }

    }
}

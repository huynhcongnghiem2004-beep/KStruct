using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    // One view-specific Detail Item for each footing plan. Never edits shared FamilySymbol type parameters.
    internal static class FootingPlanDetailComponentBuilder
    {
        internal const string Kind = "FootingPlanDetail2D";

        internal static FamilySymbol Resolve(Document doc, FootingDrawingProfile profile, bool top)
        {
            if (!profile.UsePlanDetailComponents) return null;
            string uid = top ? profile.PlanTopDetailTypeUniqueId : profile.PlanBotDetailTypeUniqueId;
            if (string.IsNullOrWhiteSpace(uid))
                throw new InvalidOperationException("Chưa chọn Detail Item Type cho mặt bằng " + (top ? "TOP" : "BOT") + ".");
            var symbol = doc.GetElement(uid) as FamilySymbol;
            if (symbol == null || symbol.Category == null ||
                symbol.Category.Id.Value != (long)BuiltInCategory.OST_DetailComponents)
                throw new InvalidOperationException("Detail Item đã chọn không còn trong project: " + uid);
            return symbol;
        }

        private static void SetLayerSwitch(FamilyInstance placed, string name, bool enabled)
        {
            var parameters = placed.GetParameters(name);
            if (parameters.Count == 0) return; // Other Detail Item families may have different controls.
            if (parameters.Count != 1 || parameters[0].StorageType != StorageType.Integer)
                throw new InvalidOperationException("Tham số hiển thị '" + name + "' không hợp lệ.");
            Parameter parameter = parameters[0];
            int expected = enabled ? 1 : 0;
            if (!parameter.IsReadOnly && parameter.AsInteger() != expected)
                parameter.Set(expected);
            if (parameter.AsInteger() != expected)
                throw new InvalidOperationException("Family khóa sai trạng thái '" + name +
                    "'; hãy kiểm tra Type và công thức Family Editor.");
        }

        internal static void Refresh(Document doc, View view, FamilyInstance footing, FootingDrawingProfile profile,
            bool top, IList<string> warnings)
        {
            if (!profile.UsePlanDetailComponents)
            {
                FootingDrawingDetailState.Clear(view, footing, Kind);
                return;
            }
            FamilySymbol symbol = Resolve(doc, profile, top);
            if (!symbol.IsActive) symbol.Activate();
            doc.Regenerate();
            if (view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_DetailComponents)))
                throw new InvalidOperationException("View Template đang ẩn Detail Items; hãy bật category trong template.");
            // Hide only in this generated plan. Do not modify the model or section views.
            var bars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(r => r.GetHostId() == footing.Id && r.CanBeHidden(view))
                .Select(r => r.Id).ToList();
            var newlyHidden = bars.Where(id => !doc.GetElement(id).IsHidden(view)).ToList();
            if (newlyHidden.Count > 0) view.HideElements(newlyHidden);

            BoundingBoxXYZ local = FootingDrawingGeometry.LocalBounds(footing);
            Transform frame = local.Transform;
            XYZ center = frame.OfPoint((local.Min + local.Max) * 0.5);
            // Project to the view plane so placement does not depend on footing elevation.
            XYZ point = center - view.ViewDirection * (center - view.Origin).DotProduct(view.ViewDirection);
            XYZ axis = frame.BasisX - view.ViewDirection * frame.BasisX.DotProduct(view.ViewDirection);
            if (axis.GetLength() < 1e-8) throw new InvalidOperationException("Không xác định được hướng móng trên mặt bằng.");
            axis = axis.Normalize();
            var owned = FootingDrawingDetailState.Annotations(view, footing, Kind).OfType<FamilyInstance>().ToList();
            FamilyInstance placed = owned.FirstOrDefault(x => x.Symbol.Id.Value == symbol.Id.Value);
            if (placed == null)
            {
                if (owned.Count > 0) FootingDrawingDetailState.Clear(view, footing, Kind);
                placed = doc.Create.NewFamilyInstance(point, symbol, view);
                if (placed == null) throw new InvalidOperationException("Revit không thể đặt Detail Item vào View.");
                FootingDrawingDetailState.Mark(placed, footing, view, Kind, top ? "TOP" : "BOT");
            }
            else
            {
                // Never delete and recreate a matching type: preserve its ElementId and references.
                XYZ oldPoint = (placed.Location as LocationPoint)?.Point ??
                    throw new InvalidOperationException("Detail Component không có LocationPoint.");
                if ((point - oldPoint).GetLength() > 1e-8)
                    ElementTransformUtils.MoveElement(doc, placed.Id, point - oldPoint);
            }
            // Compute the current direction from the placed instance. A generic Family parameter
            // named KStruct_PlanAngle is not required and rotation does not accumulate on Update.
            doc.Regenerate();
            XYZ current = placed.GetTransform().BasisX;
            current = current - view.ViewDirection * current.DotProduct(view.ViewDirection);
            if (current.GetLength() < 1e-8) throw new InvalidOperationException("Detail Item không có trục X hợp lệ.");
            current = current.Normalize();
            double deltaAngle = Math.Atan2(view.ViewDirection.DotProduct(current.CrossProduct(axis)),
                Math.Max(-1.0, Math.Min(1.0, current.DotProduct(axis))));
            if (Math.Abs(deltaAngle) > 1e-9)
                ElementTransformUtils.RotateElement(doc, placed.Id, Line.CreateUnbound(point, view.ViewDirection), deltaAngle);
            // An older build may have written duplicates. Keep one owned instance per plan.
            if (owned.Count > 1)
            {
                foreach (FamilyInstance extra in owned.Where(x => x.Id.Value != placed.Id.Value))
                {
                    var removed = doc.Delete(extra.Id);
                    if (removed.Any(id => id.Value != extra.Id.Value))
                        throw new InvalidOperationException("Xóa Detail Item trùng làm ảnh hưởng đối tượng khác; đã hủy.");
                }
            }
            // The supplied 2D Top/Bot family exposes instance Yes/No visibility switches.
            // Never modify the shared symbol/type. Fail if a formula forces the wrong layer.
            SetLayerSwitch(placed, "2D-Top", top);
            SetLayerSwitch(placed, "2D-Bot", !top);
            // Re-apply the user's confirmed mapping at creation AND on every update.
            // A failed readback throws and the owning footing SubTransaction rolls back.
            FootingPlanDetailComponentSizing.Apply(doc, placed, footing, local, profile, top, warnings);
            EnsureVisible(doc, view, placed, warnings);
        }

        // Placing an item is not proof that the view draws it: templates, filters, hidden
        // subcategories or the crop can still suppress it. Fix what can be fixed locally and
        // report anything that still prevents the item from being returned by the view.
        private static void EnsureVisible(Document doc, View view, FamilyInstance placed, IList<string> warnings)
        {
            string label = view.Name + ": Detail Item 2D (" + placed.Id.Value + ")";
            try
            {
                if (view.AreAnnotationCategoriesHidden)
                {
                    try { view.AreAnnotationCategoriesHidden = false; }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings.Add(label + ": View Template đang khóa ẩn Annotation Categories nên Detail Item không hiện."); }
                }
                if (placed.IsHidden(view) && placed.CanBeHidden(view)) view.UnhideElements(new List<ElementId> { placed.Id });
                Category category = placed.Category;
                var categories = new List<Category>();
                if (category != null)
                {
                    categories.Add(category);
                    foreach (Category sub in category.SubCategories) categories.Add(sub);
                }
                foreach (Category c in categories)
                {
                    if (!view.CanCategoryBeHidden(c.Id) || !view.GetCategoryHidden(c.Id)) continue;
                    try { view.SetCategoryHidden(c.Id, false); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings.Add(label + ": category '" + c.Name + "' đang bị ẩn và bị View Template khóa."); }
                }
                foreach (ElementId filterId in view.GetFilters())
                {
                    if (view.GetFilterVisibility(filterId)) continue;
                    Element filter = doc.GetElement(filterId);
                    ElementFilter elementFilter = filter is ParameterFilterElement pf ? pf.GetElementFilter() : null;
                    if (elementFilter == null || !elementFilter.PassesFilter(doc, placed.Id)) continue;
                    try { view.SetFilterVisibility(filterId, true); warnings.Add(label + ": đã bật filter '" + filter.Name + "' đang ẩn Detail Item."); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings.Add(label + ": filter '" + filter.Name + "' đang ẩn Detail Item và bị View Template khóa."); }
                }
                doc.Regenerate();
                var visible = new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DetailComponents)
                    .WhereElementIsNotElementType().ToElementIds();
                if (!visible.Contains(placed.Id))
                    warnings.Add(label + ": đã đặt nhưng view không trả về đối tượng; kiểm tra crop, View Template, Detail Level và filter.");
            }
            catch (Exception ex)
            {
                warnings.Add(label + ": không kiểm tra được hiển thị (" + ex.Message + ").");
            }
        }
    }

}

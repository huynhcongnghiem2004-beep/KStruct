using System;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ColumnRebarPro.V3;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class BeamDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Dầm", e =>
                PlanDimTag.InCategory(e, BuiltInCategory.OST_StructuralFraming) && e is FamilyInstance beam &&
                beam.StructuralType == Autodesk.Revit.DB.Structure.StructuralType.Beam);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ColumnDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Cột", PlanDimTag.IsColumn);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class FootingDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Móng", e =>
                PlanDimTag.InCategory(e, BuiltInCategory.OST_StructuralFoundation) && !PlanDimTag.IsPile(e));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class PileDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Cọc", PlanDimTag.IsPile);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class AutoColumnDimensionCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Tự Động Dim Cột", PlanDimTag.IsColumn, dimensionsOnly: true);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ColumnSpotCoordinateCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            const string title = "Tag Tọa Độ Cột";
            UIDocument ui = PlanDimTag.GetPlan(data, title);
            if (ui == null) return Result.Cancelled;
            try
            {
                Reference face = ui.Selection.PickObject(ObjectType.Face,
                    new PlanDimTag.SelectionFilter(PlanDimTag.IsColumn, allowReferences: true),
                    "Chọn điểm trên mặt cột cần ghi tọa độ");
                XYZ point = face.GlobalPoint;
                XYZ end = ui.Selection.PickPoint("Chọn vị trí đặt nhãn tọa độ");
                var view = ui.ActiveView;
                end += view.ViewDirection * (point - end).DotProduct(view.ViewDirection);
                XYZ bend = end - view.RightDirection * (end - point).DotProduct(view.RightDirection) * 0.25;
                using (var tx = new Transaction(ui.Document, "KStruct - " + title))
                {
                    tx.Start();
                    SpotDimension spot = ui.Document.Create.NewSpotCoordinate(view, face, point, bend, end, point, true);
                    if (spot == null || tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không tạo được Spot Coordinate cho mặt cột đã chọn.");
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }

    internal static class PlanDimTag
    {
        internal static bool InCategory(Element element, BuiltInCategory category)
            => element?.Category?.Id.Value == (long)category;

        internal static bool IsColumn(Element element) => InCategory(element, BuiltInCategory.OST_StructuralColumns);

        internal static bool IsPile(Element element)
            => InCategory(element, BuiltInCategory.OST_StructuralFoundation) &&
                element is FamilyInstance pile && FootingPileResolver.MatchesPileFamily(pile, null);

        internal static UIDocument GetPlan(ExternalCommandData data, string title)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui != null && !ui.Document.IsFamilyDocument && ui.ActiveView is ViewPlan && !ui.ActiveView.IsTemplate)
                return ui;
            TaskDialog.Show("KStruct - " + title, "Hãy mở mặt bằng của dự án trước khi chạy lệnh.");
            return null;
        }

        internal static Result Run(ExternalCommandData data, ref string message, string title,
            Func<Element, bool> matches, bool dimensionsOnly = false)
        {
            UIDocument ui = GetPlan(data, title);
            if (ui == null) return Result.Cancelled;
            var doc = ui.Document;
            var view = ui.ActiveView;
            try
            {
                var targets = ui.Selection.GetElementIds().Select(doc.GetElement).Where(matches).ToList();
                if (targets.Count == 0)
                {
                    targets = dimensionsOnly
                        ? new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_StructuralColumns)
                            .WhereElementIsNotElementType().ToList()
                        : ui.Selection.PickObjects(ObjectType.Element, new SelectionFilter(matches),
                            "Chọn cấu kiện, sau đó bấm Finish").Select(r => doc.GetElement(r.ElementId)).Distinct().ToList();
                }
                if (targets.Count == 0)
                {
                    TaskDialog.Show("KStruct - " + title, "Không có cấu kiện phù hợp trong mặt bằng.");
                    return Result.Cancelled;
                }

                int dimensions, skippedFaces, tags = 0, skippedTags = 0;
                using (var tx = new Transaction(doc, "KStruct - " + title))
                {
                    tx.Start();
                    dimensions = V3StructuralPlanDimensionCommand.CreateDimensions(doc, view, targets, out skippedFaces);
                    if (!dimensionsOnly)
                    {
                        var taggedIds = new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag))
                            .Cast<IndependentTag>().Where(tag => tag.OwnerViewId == view.Id && !tag.IsOrphaned)
                            .SelectMany(tag => tag.GetTaggedLocalElementIds()).ToHashSet();
                        double offset = UnitUtils.ConvertToInternalUnits(4 * view.Scale, UnitTypeId.Millimeters);
                        foreach (Element target in targets.Where(e => !taggedIds.Contains(e.Id)))
                        {
                            BoundingBoxXYZ box = target.get_BoundingBox(view);
                            if (box == null) { skippedTags++; continue; }
                            XYZ center = box.Transform.OfPoint((box.Min + box.Max) * 0.5);
                            XYZ head = center + offset * (view.UpDirection + view.RightDirection);
                            try
                            {
                                if (IndependentTag.Create(doc, view.Id, new Reference(target), false,
                                    TagMode.TM_ADDBY_CATEGORY, TagOrientation.Horizontal, head) != null)
                                    tags++;
                                else
                                    skippedTags++;
                            }
                            catch (Autodesk.Revit.Exceptions.ArgumentException) { skippedTags++; }
                            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { skippedTags++; }
                        }
                    }
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận giao dịch Dim & Tag.");
                }

                string summary = $"Đã tạo {dimensions} kích thước theo lưới.";
                if (skippedFaces > 0) summary += $"\nKhông dim được {skippedFaces} tham chiếu.";
                if (!dimensionsOnly) summary += $"\nĐã tạo {tags} tag mới; bỏ qua cấu kiện đã có tag.";
                if (skippedTags > 0)
                    summary += $"\nKhông gắn được {skippedTags} tag. Kiểm tra family tag của cấu kiện trong dự án.";
                TaskDialog.Show("KStruct - " + title, summary);
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }

        internal sealed class SelectionFilter : ISelectionFilter
        {
            private readonly Func<Element, bool> matches;
            private readonly bool allowReferences;

            internal SelectionFilter(Func<Element, bool> matches, bool allowReferences = false)
            {
                this.matches = matches;
                this.allowReferences = allowReferences;
            }

            public bool AllowElement(Element element) => matches(element);
            public bool AllowReference(Reference reference, XYZ position) => allowReferences;
        }
    }
}

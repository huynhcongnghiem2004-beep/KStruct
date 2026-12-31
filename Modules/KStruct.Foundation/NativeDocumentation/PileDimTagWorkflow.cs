extern alias ColumnModule;

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.UI;
using PlanDimTag = ColumnModule::SDK_HD.KStruct.NativeDocumentation.PlanDimTag;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class PileDimTagWorkflow
    {
        private const string Title = "Dim Tag Cọc";
        private static readonly Guid SchemaId = new Guid("a80469e3-2385-4732-b03f-36620d84c78a");

        internal static Result Run(ExternalCommandData data, ref string message)
        {
            UIDocument ui = PlanDimTag.GetPlan(data, Title);
            if (ui == null) return Result.Cancelled;
            try
            {
                var doc = ui.Document;
                var view = (ViewPlan)ui.ActiveView;
                var selected = ui.Selection.GetElementIds();
                var candidates = new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_StructuralFoundation)
                    .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(PlanDimTag.IsPile).ToList();
                var targets = candidates.Where(p => selected.Contains(p.Id)).ToList();
                var layout = new PileDimTagLayout(doc, view, targets.Count == 0 ? candidates : targets);
                if (layout.Piles.Count == 0)
                {
                    TaskDialog.Show(Title, "Không tìm thấy cọc phù hợp trong mặt bằng hiện tại.");
                    return Result.Cancelled;
                }

                var dimTypes = new FilteredElementCollector(doc).OfClass(typeof(DimensionType)).Cast<DimensionType>()
                    .Where(t => t.StyleType == DimensionStyleType.Linear).OrderBy(t => t.Name).ToList();
                var tagTypes = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol))
                    .OfCategory(BuiltInCategory.OST_StructuralFoundationTags).Cast<FamilySymbol>()
                    .OrderBy(t => t.FamilyName).ThenBy(t => t.Name).ToList();
                var annotations = new FilteredElementCollector(doc, view.Id)
                    .WherePasses(new LogicalOrFilter(new ElementClassFilter(typeof(Dimension)),
                        new ElementClassFilter(typeof(IndependentTag))))
                    .Where(e => e.OwnerViewId == view.Id).ToList();

                Schema schema = Schema.Lookup(SchemaId);
                var ids = layout.Piles.Select(p => p.Element.Id).ToHashSet();
                var prior = schema == null ? new List<Element>() : annotations.Where(e =>
                {
                    Entity entity = e.GetEntity(schema);
                    if (!entity.IsValid()) return false;
                    return layout.Piles.Count == candidates.Count ||
                        entity.Get<IList<ElementId>>("Sources").All(ids.Contains);
                }).ToList();
                var window = new PileDimTagWindow(layout, view.Name, view.Scale, dimTypes, tagTypes,
                    prior.Count, layout.Piles.Count == candidates.Count);
                new System.Windows.Interop.WindowInteropHelper(window).Owner = data.Application.MainWindowHandle;
                if (window.ShowDialog() != true) return Result.Cancelled;
                Apply(doc, view, layout, window, annotations, prior);
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }

        private static Schema GetSchema()
        {
            Schema schema = Schema.Lookup(SchemaId);
            if (schema != null) return schema;
            var builder = new SchemaBuilder(SchemaId);
            builder.SetSchemaName("KStruct_PileDimTagLayout");
            builder.AddArrayField("Sources", typeof(ElementId));
            builder.AddSimpleField("GridSide", typeof(int));
            return builder.Finish();
        }

        private static void Apply(Document doc, ViewPlan view, PileDimTagLayout layout, PileDimTagWindow window,
            List<Element> annotations, List<Element> prior)
        {
            Schema schema = GetSchema();
            var deletion = window.ReplacePrevious ? prior.Select(e => e.Id).ToHashSet() : new HashSet<ElementId>();
            var retained = annotations.Where(e => !deletion.Contains(e.Id)).ToList();
            var tagged = retained.OfType<IndependentTag>().Where(tag => !tag.IsOrphaned &&
                tag.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralFoundationTags)
                .SelectMany(tag => tag.GetTaggedLocalElementIds()).ToHashSet();
            var dimensionKeys = new HashSet<string>();
            foreach (Dimension dim in retained.OfType<Dimension>().Where(d => d.AreReferencesAvailable))
            {
                ReferenceArray references = dim.References;
                if (references == null || references.Size < 2) continue;
                Entity ownership = dim.GetEntity(schema);
                int side = ownership.IsValid() ? ownership.Get<int>("GridSide") : 0;
                dimensionKeys.Add(ReferenceKey(doc, references.Cast<Reference>(), side));
            }

            int dimCount = 0, tagCount = 0, markCount = 0, preserved = 0;
            using (var transaction = new Transaction(doc, "KStruct - " + Title))
            {
                transaction.Start();
                if (window.WriteMarks)
                {
                    foreach (var pile in layout.Piles)
                    {
                        var mark = pile.Element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                        string value = layout.Marks[pile.Element.Id];
                        if (mark?.AsString() == value) continue;
                        if (mark == null || mark.IsReadOnly || !mark.Set(value))
                            throw new InvalidOperationException($"Không ghi được Mark cho cọc {pile.Element.Id.Value}. Tắt ghi Mark để chỉ tạo Dim/Tag.");
                        markCount++;
                    }
                }
                foreach (var item in layout.Items)
                {
                    Element annotation;
                    if (item.IsTag)
                    {
                        if (!tagged.Add(item.TagTarget.Element.Id)) { preserved++; continue; }
                        annotation = IndependentTag.Create(doc, window.TagType.Id, view.Id, new Reference(item.TagTarget.Element),
                            false, TagOrientation.Horizontal, layout.World(item.Anchor + item.Offset));
                        tagCount++;
                    }
                    else
                    {
                        string key = ReferenceKey(doc, item.References, item.GridSide);
                        if (!dimensionKeys.Add(key)) { preserved++; continue; }
                        var refs = new ReferenceArray();
                        foreach (Reference reference in item.References) refs.Append(reference);
                        var type = item.GridSide == 0 ? window.PileDimensionType : window.GridDimensionType;
                        var start = layout.World(item.Witnesses.First() + item.Offset);
                        var end = layout.World(item.Witnesses.Last() + item.Offset);
                        annotation = doc.Create.NewDimension(view, Line.CreateBound(start, end), refs, type);
                        dimCount++;
                    }
                    if (annotation == null)
                        throw new InvalidOperationException("Revit không tạo được một Dim/Tag. Chưa có thay đổi nào được lưu.");
                    var ownership = new Entity(schema);
                    ownership.Set<IList<ElementId>>("Sources", item.Piles.Select(p => p.Element.Id).ToList());
                    ownership.Set("GridSide", item.GridSide);
                    annotation.SetEntity(ownership);
                }

                if (deletion.Count > 0 && doc.Delete(deletion).Any(id => !deletion.Contains(id)))
                    throw new InvalidOperationException("Dim/Tag cũ có phần tử phụ thuộc ngoài phạm vi; đã hủy cập nhật.");
                if (transaction.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit không chấp nhận giao dịch Dim Tag Cọc.");
            }
            TaskDialog.Show(Title, $"Đã tạo {dimCount} Dim, {tagCount} Tag; cập nhật {markCount} Mark." +
                $"\nGiữ nguyên {preserved} chú thích đã có; thay thế {deletion.Count} chú thích KStruct cũ.");
        }

        private static string ReferenceKey(Document doc, IEnumerable<Reference> refs, int side)
            => side + ":" + string.Join("|", refs.Select(r => r.ConvertToStableRepresentation(doc)).OrderBy(s => s, StringComparer.Ordinal));
    }
}
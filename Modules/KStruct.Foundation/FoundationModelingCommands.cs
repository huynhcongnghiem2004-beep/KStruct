using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct
{
    [Transaction(TransactionMode.Manual)]
    public class DrawFootingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document;
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralFoundation);
                if (symbol == null) { TaskDialog.Show("KStruct", "Cần Load Family móng đơn (Structural Foundations)."); return Result.Cancelled; }
                var reference = ui.Selection.PickObject(ObjectType.Element, "Chọn cột kết cấu để đặt móng");
                var column = doc.GetElement(reference);
                if (column.Category == null || column.Category.Id.Value != (long)BuiltInCategory.OST_StructuralColumns)
                { TaskDialog.Show("KStruct", "Phần tử được chọn không phải Structural Column."); return Result.Cancelled; }
                var location = column.Location as LocationPoint;
                if (location == null) { TaskDialog.Show("KStruct", "Chỉ hỗ trợ cột dạng điểm."); return Result.Cancelled; }
                var level = Helpers.Level(doc, doc.ActiveView);
                if (level == null) return Result.Cancelled;
                using (var tx = new Transaction(doc, "KStruct - Đặt móng"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Helpers.AtLevel(location.Point, level), symbol, level, StructuralType.Footing);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }
}

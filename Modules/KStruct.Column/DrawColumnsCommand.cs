using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct
{
    [Transaction(TransactionMode.Manual)]
    public class DrawColumnsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) { TaskDialog.Show("KStruct", "Hãy mở một project trước."); return Result.Cancelled; }
                var doc = ui.Document;
                var level = Helpers.Level(doc, doc.ActiveView);
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralColumns);
                if (level == null || symbol == null) { TaskDialog.Show("KStruct", "Cần có Level và Family Structural Column đã Load."); return Result.Cancelled; }
                XYZ point = ui.Selection.PickPoint("Chọn vị trí đặt cột");
                using (var tx = new Transaction(doc, "KStruct - Vẽ cột"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Helpers.AtLevel(point, level), symbol, level, StructuralType.Column);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }
}

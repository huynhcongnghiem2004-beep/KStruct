using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct
{
    [Transaction(TransactionMode.Manual)]
    public class DrawBeamsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document; var level = Helpers.Level(doc, doc.ActiveView);
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralFraming);
                if (level == null || symbol == null) { TaskDialog.Show("KStruct", "Cần có Level và Family Structural Framing đã Load."); return Result.Cancelled; }
                var a = ui.Selection.PickPoint("Chọn điểm đầu dầm");
                var b = ui.Selection.PickPoint("Chọn điểm cuối dầm");
                if (a.DistanceTo(b) < 0.001) { TaskDialog.Show("KStruct", "Hai điểm không được trùng nhau."); return Result.Cancelled; }
                using (var tx = new Transaction(doc, "KStruct - Vẽ dầm"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Line.CreateBound(Helpers.AtLevel(a, level), Helpers.AtLevel(b, level)), symbol, level, StructuralType.Beam);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }
}

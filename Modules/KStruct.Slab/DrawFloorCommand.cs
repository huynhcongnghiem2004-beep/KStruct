using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct
{
    [Transaction(TransactionMode.Manual)]
    public class DrawFloorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document; var level = Helpers.Level(doc, doc.ActiveView);
                var floorType = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault();
                if (level == null || floorType == null) { TaskDialog.Show("KStruct", "Cần có Level và Floor Type."); return Result.Cancelled; }
                var a = ui.Selection.PickPoint("Chọn góc thứ nhất của sàn");
                var b = ui.Selection.PickPoint("Chọn góc đối diện của sàn");
                if (Math.Abs(a.X - b.X) < 0.001 || Math.Abs(a.Y - b.Y) < 0.001)
                { TaskDialog.Show("KStruct", "Hình chữ nhật phải có chiều dài và chiều rộng khác 0."); return Result.Cancelled; }
                double z = level.Elevation;
                var p = new[] { new XYZ(a.X, a.Y, z), new XYZ(b.X, a.Y, z), new XYZ(b.X, b.Y, z), new XYZ(a.X, b.Y, z) };
                var loop = new CurveLoop();
                for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(p[i], p[(i + 1) % 4]));
                using (var tx = new Transaction(doc, "KStruct - Vẽ sàn"))
                {
                    tx.Start();
                    Floor.Create(doc, new List<CurveLoop> { loop }, floorType.Id, level.Id);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }
}

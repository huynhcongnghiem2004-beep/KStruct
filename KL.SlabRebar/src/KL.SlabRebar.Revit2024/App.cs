using System;
using System.Reflection;
using Autodesk.Revit.UI;

namespace KL.SlabRebar.Revit2024
{
    public sealed class App : IExternalApplication
    {
        public const string TabName = "KL STRUCTURE";

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                try { application.CreateRibbonTab(TabName); }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* Tab already exists */ }

                var panel = application.CreateRibbonPanel(TabName, "Slab Rebar 3.0");
                var assemblyPath = Assembly.GetExecutingAssembly().Location;

                AddButton(panel, "KL_SlabRebar_Classic", "Slab Rebar", assemblyPath,
                    "KL.SlabRebar.Revit2024.Commands.SlabRebarCommand",
                    "Bố trí cốt thép sàn theo điểm (Classic 1.0, Preview).");
                AddButton(panel, "KL_SlabRebar_PanelManager", "Panel Manager", assemblyPath,
                    "KL.SlabRebar.Revit2024.Commands.PanelManagerCommand",
                    "Nhận diện ô sàn & bố trí nhiều lớp (Auto Panel 2.0).");
                AddButton(panel, "KL_SlabRebar_Review", "Review", assemblyPath,
                    "KL.SlabRebar.Revit2024.Commands.ReviewCommand",
                    "Kiểm tra cover, va chạm và chất lượng mô hình thép.");
                AddButton(panel, "KL_SlabRebar_ShopDrawing", "Shop Drawing", assemblyPath,
                    "KL.SlabRebar.Revit2024.Commands.ShopDrawingCommand",
                    "Tạo view, tag, dim, BBS, sheet và xuất PDF/DWG/XLSX (3.0 RC).");
                AddButton(panel, "KL_SlabRebar_Settings", "Settings", assemblyPath,
                    "KL.SlabRebar.Revit2024.Commands.SettingsCommand",
                    "Cấu hình mặc định, cover, mật độ thép và ngôn ngữ.");

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("KL Slab Rebar 3.0", $"Lỗi khởi tạo ribbon: {ex.Message}");
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

        private static void AddButton(RibbonPanel panel, string id, string text, string dll, string className, string tooltip)
        {
            var data = new PushButtonData(id, text, dll, className) { ToolTip = tooltip };
            panel.AddItem(data);
        }
    }
}

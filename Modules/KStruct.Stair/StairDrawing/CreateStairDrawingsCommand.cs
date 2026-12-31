using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Lệnh tạo bản vẽ cầu thang BTCT (KL Stair Detailer) nằm trong module KStruct.Stair:
    /// Nhận diện vế thang -> Mở giao diện WPF duyệt cấu hình &amp; xem trước dàn trang -> Tạo mặt cắt, Dim, Spot, Tag, Bảng thép &amp; Sheet.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CreateStairDrawingsCommand : IExternalCommand
    {
        private sealed class StairDrawingElementFilter : ISelectionFilter
        {
            public bool AllowElement(Element element)
            {
                if (element == null || element.Category == null) return false;
                if (element is Stairs || element is StairsRun || element is StairsLanding) return true;
                long catId = element.Category.Id.Value;
                return catId == (long)BuiltInCategory.OST_Floors
                    || catId == (long)BuiltInCategory.OST_GenericModel;
            }

            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uiDoc = data.Application.ActiveUIDocument;
            if (uiDoc == null) return Result.Failed;
            Document doc = uiDoc.Document;

            Element selected = ResolveInitialSelection(uiDoc);
            if (selected == null)
            {
                try
                {
                    Reference picked = uiDoc.Selection.PickObject(
                        ObjectType.Element,
                        new StairDrawingElementFilter(),
                        "Chọn cầu thang cần triển khai bản vẽ (Stairs, Model In-Place Floors hoặc GenericModel)");
                    selected = doc.GetElement(picked);
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }

            if (selected == null) return Result.Cancelled;

            StairDrawingAnalysis analysis = StairDrawingService.Analyze(doc, selected);
            if (analysis.HostElement == null || analysis.Runs.Count == 0)
            {
                TaskDialog.Show("KStruct - Tạo bản vẽ cầu thang",
                    analysis.Warnings.FirstOrDefault() ?? "Không nhận diện được vế thang BTCT hợp lệ từ đối tượng đã chọn.");
                return Result.Cancelled;
            }

            var templates = StairDrawingService.GetAvailableSectionTemplates(doc);
            var titleBlocks = StairDrawingService.GetAvailableTitleBlocks(doc);

            var dialog = new StairDrawingWindow(
                data.Application.MainWindowHandle,
                analysis,
                templates,
                titleBlocks);

            if (dialog.ShowDialog() != true || dialog.DialogOutput == null)
                return Result.Cancelled;

            StairDrawingDialogResult output = dialog.DialogOutput;
            StairDrawingExecutionResult res = StairDrawingService.Execute(
                doc,
                analysis,
                output.SelectedRuns,
                output.Options,
                output.SelectedViewTemplate,
                output.SelectedTitleBlock,
                uiDoc.ActiveView);

            var lines = new List<string>
            {
                $"Cụm {output.Options.ClusterCode} — '{analysis.HostElement.Name}':",
                $"- Bản vẽ 2D chuẩn PDF: {res.DraftingViews.Count} view ({string.Join(", ", res.DraftingViews.Select(v => v.Name))})"
            };
            if (res.SectionViews.Count > 0)
                lines.Add($"- Mặt cắt 3D: {res.SectionViews.Count} view ({string.Join(", ", res.SectionViews.Select(v => v.Name))}) | {res.DimensionsCreated} Dim, {res.SpotElevationsCreated} Spot, {res.TagsCreated} Tag");
            if (res.CreatedRebarSets > 0)
                lines.Add($"- Cốt thép 3D: đã tạo {res.CreatedRebarSets} Rebar Set");
            if (res.RebarSchedule != null)
                lines.Add($"- Bảng thống kê thép: {res.RebarSchedule.Name}");
            if (res.Sheets.Count > 0)
                lines.Add($"- Tờ bản vẽ: {string.Join(", ", res.Sheets.Select(s => $"{s.SheetNumber} ({s.Name})"))}");
            if (res.Warnings.Count > 0)
                lines.Add("\nLưu ý QC:\n- " + string.Join("\n- ", res.Warnings.Distinct().Take(8)));

            // Tự động mở tờ đầu tiên (KC-01) hoặc view đầu tiên để người dùng thấy kết quả ngay
            try
            {
                if (res.Sheets.Count > 0)
                    uiDoc.ActiveView = res.Sheets[0];
                else if (res.DraftingViews.Count > 0)
                    uiDoc.ActiveView = res.DraftingViews[0];
            }
            catch { }

            TaskDialog.Show("KStruct - Tạo bản vẽ cầu thang", string.Join("\n", lines));
            return Result.Succeeded;
        }

        private static Element ResolveInitialSelection(UIDocument uiDoc)
        {
            var filter = new StairDrawingElementFilter();
            foreach (ElementId id in uiDoc.Selection.GetElementIds())
            {
                Element el = uiDoc.Document.GetElement(id);
                if (filter.AllowElement(el))
                    return el;
            }
            return null;
        }
    }
}

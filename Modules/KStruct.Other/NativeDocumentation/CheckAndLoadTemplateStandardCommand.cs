using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using WinForms = System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using SDK_HD.KStruct.TemplateStandards;

namespace SDK_HD.KStruct.NativeDocumentation
{
    /// <summary>
    /// Kiểm tra mức độ đạt chuẩn bộ Family &amp; Template nội bộ của dự án Revit 2024
    /// và hỗ trợ nạp tự động các Family .rfa còn thiếu từ thư mục Templates\Families.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CheckAndLoadTemplateStandardCommand : IExternalCommand
    {
        private const double FtToMm = 304.8;

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uiDoc = data.Application.ActiveUIDocument;
            if (uiDoc == null) return Result.Failed;
            Document doc = uiDoc.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("KStruct - Chuẩn hóa Family & Template",
                    "Lệnh dành cho file dự án (.rvt) hoặc template (.rte), không áp dụng cho Family (.rfa).");
                return Result.Cancelled;
            }

            TemplateProjectSnapshot snapshot = CollectSnapshot(doc);
            TemplateAuditReport report = KStructTemplateStandardEvaluator.Evaluate(snapshot);

            var dialog = new TaskDialog("KStruct - Chuẩn hóa Family & Template")
            {
                MainInstruction = report.IsReadyForProduction
                    ? $"Dự án đạt chuẩn {report.ReadinessPercent}% — Sẵn sàng chạy 5 phân hệ KStruct"
                    : $"Dự án đạt {report.ReadinessPercent}% — Còn {report.MissingCount} mục thiếu, {report.WarningCount} cảnh báo",
                MainContent = report.FormatSummaryText(),
                CommonButtons = TaskDialogCommonButtons.Close
            };

            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,
                "Nạp tự động Family (.rfa) còn thiếu từ thư mục thư viện",
                "Chỉ nạp các file .rfa chưa tồn tại trong dự án (không ghi đè family đang dùng).");
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2,
                "Xuất bộ Family chuẩn (.rfa) từ dự án đang mở ra thư mục thư viện",
                "Trích xuất toàn bộ Tag, Detail Item và Khung tên chuẩn (ví dụ từ House_MrsHuyen) ra Tags/, DetailItems/, TitleBlocks/.");
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink3,
                "Chỉ đóng báo cáo (không sửa mô hình)");

            TaskDialogResult choice = dialog.Show();
            if (choice == TaskDialogResult.CommandLink2)
                return ExportStandardFamiliesFromProject(doc);
            if (choice != TaskDialogResult.CommandLink1)
                return Result.Succeeded;

            string familyDir = ResolveFamilyLibraryDirectory();
            if (string.IsNullOrEmpty(familyDir) || !Directory.Exists(familyDir))
            {
                using (var fbd = new WinForms.FolderBrowserDialog())
                {
                    fbd.Description = "Chọn thư mục chứa bộ Family chuẩn (.rfa) của văn phòng (ví dụ Templates\\Families)";
                    if (fbd.ShowDialog() != WinForms.DialogResult.OK || !Directory.Exists(fbd.SelectedPath))
                        return Result.Cancelled;
                    familyDir = fbd.SelectedPath;
                }
            }

            var rfaFiles = Directory.GetFiles(familyDir, "*.rfa", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (rfaFiles.Count == 0)
            {
                TaskDialog.Show("KStruct - Chuẩn hóa Family & Template",
                    $"Không tìm thấy file .rfa nào trong thư mục:\n{familyDir}");
                return Result.Succeeded;
            }

            var existingFamilyNames = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            int loaded = 0;
            int skipped = 0;
            var errors = new List<string>();

            using (var tx = new Transaction(doc, "KStruct - Nạp bộ Family chuẩn còn thiếu"))
            {
                tx.Start();
                foreach (string rfa in rfaFiles)
                {
                    string famName = Path.GetFileNameWithoutExtension(rfa);
                    if (existingFamilyNames.Contains(famName))
                    {
                        skipped++;
                        continue;
                    }

                    try
                    {
                        if (doc.LoadFamily(rfa, out Family fam) && fam != null)
                        {
                            loaded++;
                            existingFamilyNames.Add(fam.Name);
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{famName}.rfa: {ex.Message}");
                    }
                }
                tx.Commit();
            }

            TemplateAuditReport afterReport = KStructTemplateStandardEvaluator.Evaluate(CollectSnapshot(doc));
            string summary =
                $"Thư mục thư viện: {familyDir}\n" +
                $"- Đã nạp mới: {loaded} family\n" +
                $"- Bỏ qua (đã có sẵn): {skipped} family\n" +
                $"- Mức độ sẵn sàng sau khi nạp: {afterReport.ReadinessPercent}% (Đạt: {afterReport.OkCount}, Cảnh báo: {afterReport.WarningCount}, Thiếu: {afterReport.MissingCount})";
            if (errors.Count > 0)
                summary += "\n\nLỗi nạp:\n- " + string.Join("\n- ", errors.Take(6));

            TaskDialog.Show("KStruct - Kết quả nạp Family chuẩn", summary);
            return Result.Succeeded;
        }

        private static Result ExportStandardFamiliesFromProject(Document doc)
        {
            string targetDir;
            using (var fbd = new WinForms.FolderBrowserDialog())
            {
                fbd.Description = "Chọn thư mục đích để xuất bộ Family chuẩn (ví dụ Templates\\Families)";
                if (fbd.ShowDialog() != WinForms.DialogResult.OK || string.IsNullOrWhiteSpace(fbd.SelectedPath))
                    return Result.Cancelled;
                targetDir = fbd.SelectedPath;
            }

            var folderByCategory = new Dictionary<long, string>
            {
                [(long)BuiltInCategory.OST_RebarTags] = "Tags",
                [(long)BuiltInCategory.OST_MultiReferenceAnnotations] = "Tags",
                [(long)BuiltInCategory.OST_StructuralColumnTags] = "Tags",
                [(long)BuiltInCategory.OST_StructuralFramingTags] = "Tags",
                [(long)BuiltInCategory.OST_StructuralFoundationTags] = "Tags",
                [(long)BuiltInCategory.OST_DetailComponents] = "DetailItems",
                [(long)BuiltInCategory.OST_TitleBlocks] = "TitleBlocks"
            };

            var families = new FilteredElementCollector(doc)
                .OfClass(typeof(Family))
                .Cast<Family>()
                .Where(f => f != null && f.IsEditable && !f.IsInPlace && f.FamilyCategory != null && folderByCategory.ContainsKey(f.FamilyCategory.Id.Value))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int exported = 0;
            var errors = new List<string>();
            var saveOpt = new SaveAsOptions { OverwriteExistingFile = true };

            foreach (Family fam in families)
            {
                string subFolder = folderByCategory[fam.FamilyCategory.Id.Value];
                string outDir = Path.Combine(targetDir, subFolder);
                Directory.CreateDirectory(outDir);
                string safeName = SanitizeFileName(fam.Name);
                string outPath = Path.Combine(outDir, safeName + ".rfa");
                Document famDoc = null;
                try
                {
                    famDoc = doc.EditFamily(fam);
                    famDoc.SaveAs(outPath, saveOpt);
                    exported++;
                }
                catch (Exception ex)
                {
                    errors.Add($"{fam.Name}: {ex.Message}");
                }
                finally
                {
                    if (famDoc != null)
                    {
                        try { famDoc.Close(false); } catch { }
                    }
                }
            }

            string msg = $"Đã xuất {exported}/{families.Count} Family chuẩn từ '{doc.Title}' vào:\n{targetDir}";
            if (errors.Count > 0)
                msg += "\n\nKhông xuất được:\n- " + string.Join("\n- ", errors.Take(8));
            TaskDialog.Show("KStruct - Xuất bộ Family chuẩn", msg);
            return Result.Succeeded;
        }

        private static string SanitizeFileName(string name)
        {
            string clean = name ?? "Family";
            foreach (char c in Path.GetInvalidFileNameChars())
                clean = clean.Replace(c, '_');
            return clean.Trim();
        }

        private static TemplateProjectSnapshot CollectSnapshot(Document doc)
        {
            var snap = new TemplateProjectSnapshot { DocumentTitle = doc.Title };

            snap.RebarDiametersMm = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .Select(t =>
                {
                    Parameter p = t.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                    return p != null && p.HasValue ? Math.Round(p.AsDouble() * FtToMm, 1) : 0.0;
                })
                .Where(d => d > 0)
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            snap.RebarShapeCount = new FilteredElementCollector(doc).OfClass(typeof(RebarShape)).GetElementCount();

            var hooks = new FilteredElementCollector(doc).OfClass(typeof(RebarHookType)).Cast<RebarHookType>().ToList();
            foreach (var h in hooks)
            {
                if (h.Style != RebarStyle.StirrupTie) continue;
                double deg = Math.Round(h.HookAngle * 180.0 / Math.PI, 1);
                if (Math.Abs(deg - 90.0) <= 2.0) snap.Hook90StirrupCount++;
                else if (Math.Abs(deg - 135.0) <= 2.0) snap.Hook135StirrupCount++;
            }

            snap.RebarTagCount = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags).WhereElementIsElementType().GetElementCount();
            snap.ColumnTagCount = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralColumnTags).WhereElementIsElementType().GetElementCount();
            snap.BeamTagCount = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralFramingTags).WhereElementIsElementType().GetElementCount();
            snap.FoundationTagCount = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralFoundationTags).WhereElementIsElementType().GetElementCount();

            var detailTypes = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_DetailComponents)
                .WhereElementIsElementType()
                .Cast<FamilySymbol>()
                .ToList();
            snap.DetailItemCount = detailTypes.Count;
            snap.HasBreakLineFamily = detailTypes.Any(d =>
                (d.FamilyName ?? string.Empty).IndexOf("Break", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (d.Name ?? string.Empty).IndexOf("Break", StringComparison.OrdinalIgnoreCase) >= 0);
            snap.HasRebarDetail2DFamily = detailTypes.Any(d =>
                (d.FamilyName ?? string.Empty).IndexOf("BS_Rebar_Detail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (d.FamilyName ?? string.Empty).IndexOf("Rebar_Detail", StringComparison.OrdinalIgnoreCase) >= 0);

            snap.TitleBlockCount = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType().GetElementCount();

            var templates = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate).ToList();
            snap.SectionViewTemplateCount = templates.Count(v => v.ViewType == ViewType.Section || v.ViewType == ViewType.Detail);
            snap.PlanViewTemplateCount = templates.Count(v => v.ViewType == ViewType.EngineeringPlan || v.ViewType == ViewType.FloorPlan);

            return snap;
        }

        private static string ResolveFamilyLibraryDirectory()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
            var candidates = new[]
            {
                Path.Combine(asmDir, "Templates", "Families"),
                Path.Combine(asmDir, "..", "Templates", "Families"),
                Path.Combine(asmDir, "..", "..", "Templates", "Families"),
                Path.Combine(asmDir, "..", "..", "..", "Templates", "Families")
            };

            foreach (string c in candidates)
            {
                try
                {
                    string full = Path.GetFullPath(c);
                    if (Directory.Exists(full) && Directory.GetFiles(full, "*.rfa", SearchOption.AllDirectories).Length > 0)
                        return full;
                }
                catch { }
            }
            return null;
        }
    }
}

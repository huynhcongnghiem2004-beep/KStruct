using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace ColumnRebarPro.V3
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ColumnRebarV3Command : IExternalCommand
    {
        private sealed class StackJob
        {
            public List<ColumnSegment> Stack;
            public List<V3SegmentWork> Works;
            public DeploymentSettingsFile DeploymentSettings;
            public V3DrawingBuilder Drawings;
            public bool ReplaceOld;
            public bool OpenAnchorModel;
            public string Label;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null) return Result.Cancelled;

            Document doc = ui.Document;
            try
            {
                List<List<ColumnSegment>> stacks = PickStacks(ui, doc, data.Application.MainWindowHandle);
                if (stacks == null)
                    return Result.Cancelled;
                if (stacks.Count == 0)
                    throw new InvalidOperationException("Không có tuyến cột nào được chọn.");

                var loadedDiameters = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType))
                    .Cast<RebarBarType>()
                    .Select(x => x.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER))
                    .Where(x => x != null && x.HasValue)
                    .Select(x => V3Units.Mm(x.AsDouble()))
                    .Select(x => Math.Round(x, 2))
                    .Distinct()
                    .OrderBy(x => x)
                    .ToList();

                var jobs = new List<StackJob>();
                var failures = new List<string>();

                var firstWorks = MakeWorks(doc, stacks[0]);
                var firstWindow = ShowWindow(data, stacks[0], loadedDiameters, doc);
                if (firstWindow == null) return Result.Cancelled;
                V3DeploymentControl.PersistSettings(doc, firstWindow.DeploymentSettings);

                var firstConfigMap = firstWindow.Configurations;
                var firstConfigs = stacks[0]
                    .Select(s => firstConfigMap[s.Id.Value])
                    .ToList();

                for (int i = 0; i < firstWorks.Count; i++)
                    firstWorks[i].Config = firstConfigs[i].Copy();

                V3FoundationAnchor.Attach(doc, firstWorks.FirstOrDefault(), firstWindow.FoundationAnchorSettings);
                jobs.Add(NewJob(stacks[0], firstWorks, firstWindow));

                // Read each selected stack once; batch selection applies only to genuinely
                // equivalent geometry. Non-matching stacks still get their own editor.
                var prepared = new Dictionary<int, List<V3SegmentWork>>();
                var candidates = new List<V4BatchReuseCandidate>();
                for (int k = 1; k < stacks.Count; k++)
                {
                    try
                    {
                        var works = MakeWorks(doc, stacks[k]);
                        prepared[k] = works;
                        if (SameShape(works, firstWorks))
                            candidates.Add(new V4BatchReuseCandidate
                            {
                                Index = k,
                                Label = StackLabel(stacks[k]) + " · " + works.Count +
                                    " tầng · " + Math.Round(V3Units.Mm(works[0].Geometry.Width)) + " × " +
                                    Math.Round(V3Units.Mm(works[0].Geometry.Depth)) + " mm"
                            });
                    }
                    catch (Exception ex)
                    {
                        failures.Add(StackLabel(stacks[k]) + ": " + ex.Message);
                    }
                }
                HashSet<int> reuseIndices = V4BatchReuseDialog.Choose(
                    data.Application.MainWindowHandle, candidates);
                if (reuseIndices == null) return Result.Cancelled;

                for (int k = 1; k < stacks.Count; k++)
                {
                    List<V3SegmentWork> works;
                    if (!prepared.TryGetValue(k, out works)) continue;
                    var stack = stacks[k];
                    if (reuseIndices.Contains(k))
                    {
                        for (int i = 0; i < works.Count; i++)
                            works[i].Config = firstConfigs[i].Copy();
                        V3FoundationAnchor.Attach(doc, works.FirstOrDefault(), firstWindow.FoundationAnchorSettings);
                        jobs.Add(NewJob(stack, works, firstWindow));
                        continue;
                    }

                    var window = ShowWindow(data, stack, loadedDiameters, doc);
                    if (window == null)
                    {
                        failures.Add(StackLabel(stack) + ": bỏ qua (không xác nhận cấu hình).");
                        continue;
                    }
                    V3DeploymentControl.PersistSettings(doc, window.DeploymentSettings);
                    var configMap = window.Configurations;
                    for (int i = 0; i < works.Count; i++)
                        works[i].Config = configMap[stack[i].Id.Value];
                    V3FoundationAnchor.Attach(doc, works.FirstOrDefault(), window.FoundationAnchorSettings);
                    jobs.Add(NewJob(stack, works, window));
                }

                var valid = new List<StackJob>();
                foreach (var job in jobs)
                {
                    try
                    {
                        // The editor verifies beam joints only for its preview. Batch jobs
                        // rebuild V3SegmentWork instances, so verification must be repeated
                        // on the exact works passed to the rebar builder.
                        VerifyBeamJointsForBuild(doc, job.Works);
                        V3StarterConnection.Resolve(job.Works);
                        V3RebarValidator.Preflight(job.Works);
                        V3RebarBuilder.ValidateProjectTypes(doc,job.Works);
                        valid.Add(job);
                    }
                    catch (Exception ex) { failures.Add(job.Label + ": " + ex.Message); }
                }

                jobs = valid;

                var blockedWithoutOverwrite = jobs
                    .Where(job => !job.ReplaceOld &&
                        V3RebarBuilder.CountExistingRebar(doc, job.Works.Select(w => w.Column.Id)) > 0)
                    .ToList();
                if (blockedWithoutOverwrite.Count > 0)
                {
                    string existingLabels = string.Join(", ", blockedWithoutOverwrite.Select(j => j.Label));
                    var overwriteChoice = TaskDialog.Show("KStruct V4 - Phát hiện thép cột cũ",
                        "Các tuyến sau đã có thép KStruct cũ nhưng đang tắt ghi đè:\n" + existingLabels +
                        "\n\nBấm Yes để bật ghi đè thay thế thép cũ cho các tuyến này, hoặc No để bỏ qua chúng.",
                        TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No | TaskDialogCommonButtons.Cancel);
                    if (overwriteChoice == TaskDialogResult.Cancel) return Result.Cancelled;
                    if (overwriteChoice == TaskDialogResult.Yes)
                    {
                        foreach (var job in blockedWithoutOverwrite)
                        {
                            job.ReplaceOld = true;
                            job.Drawings = new V3DrawingBuilder(job.DeploymentSettings, replaceSheet: true);
                        }
                    }
                    else
                    {
                        foreach (var job in blockedWithoutOverwrite)
                        {
                            failures.Add(job.Label + ": bỏ qua vì cột đã có thép KStruct cũ và đang tắt ghi đè.");
                            jobs.Remove(job);
                        }
                    }
                }

                for (int j = 0; j < jobs.Count; j++)
                {
                    try
                    {
                        jobs[j].Drawings.UseSheetIdentity(jobs[j].Works, j, jobs.Count);
                        jobs[j].Drawings.Validate(doc, jobs[j].Works);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(jobs[j].Label + ": " + ex.Message);
                        jobs[j] = null;
                    }
                }

                jobs = jobs.Where(x => x != null).ToList();
                if (jobs.Count == 0)
                    throw new InvalidOperationException("Không còn tuyến cột hợp lệ để tạo thép.\n" + string.Join("\n", failures));

                // V4 preflight summary: no document modification has happened yet.
                var allWorks = jobs.SelectMany(x => x.Works).ToList();
                int drawingsRequested = jobs.Count(job => job.Drawings.Enabled);
                int replacementJobs = jobs.Count(job => job.ReplaceOld);
                string previewSummary =
                    "Tuyến cột hợp lệ: " + jobs.Count + "\n" +
                    "Tổng số đoạn cột: " + allWorks.Count + "\n" +
                    "Tuyến có triển khai bản vẽ: " + drawingsRequested + "\n" +
                    "Tuyến bật thay thép V3 cũ: " + replacementJobs + "\n" +
                    "Tuyến bị bỏ qua trong kiểm tra: " + failures.Count + "\n\n" +
                    "KStruct V4 sẽ rollback tuyến nếu Revit xóa kèm phần tử ngoài bộ thép cũ.\n" +
                    "Thao tác tạo bản vẽ sử dụng cấu hình hồ sơ của project.";
                var starterAdjustments = allWorks
                    .Where(w => !string.IsNullOrWhiteSpace(w.StarterWarning))
                    .Select(w => w.Segment.LevelName + ": " + w.StarterWarning)
                    .ToList();
                if (starterAdjustments.Count > 0)
                    previewSummary += "\n\nĐIỀU CHỈNH THÉP CHỜ:\n" +
                        string.Join("\n", starterAdjustments);
                if (allWorks.Any(w => w.Config.StarterBars))
                    previewSummary += "\n\nThép chờ giữ chiều dài đã nhập, ngoại trừ điều chỉnh được liệt kê ở trên; " +
                        "chưa tự tính nối chồng hoặc chuyển tiếp tiết diện.";
                var confirmation = TaskDialog.Show("KStruct V4 - Kiểm tra trước khi tạo",
                    previewSummary + "\n\nTiếp tục tạo Rebar 3D" +
                    (drawingsRequested > 0 ? " và hồ sơ bản vẽ" : "") + "?",
                    TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);
                if (confirmation != TaskDialogResult.Yes) return Result.Cancelled;

                var reports = new List<V3BuildReport>();
                int sheetCount = 0;
                ElementId modelPreviewId = ElementId.InvalidElementId;

                using (var group = new TransactionGroup(doc, "KStruct V3 - Cốt thép nhiều tuyến cột"))
                {
                    group.Start();

                    for (int j = 0; j < jobs.Count; j++)
                    {
                        var job = jobs[j];
                        using (var transaction = new Transaction(doc, "KStruct V3 - " + job.Label))
                        {
                            transaction.Start();
                            try
                            {
                                ApplyColumnMark(job.Works);
                                foreach (V3SegmentWork work in job.Works)
                                    V3RebarConfigStorage.Store(work.Column, work.Config);
                                var report = V3RebarBuilder.Build(doc, job.Works, job.ReplaceOld);
                                if (report.ColumnCount == 0)
                                    throw new InvalidOperationException("Không tạo được cốt thép: kiểm tra loại thép đúng đường kính và cấu hình thiết kế.");
                                doc.Regenerate();

                                job.Drawings.UseSheetIdentity(job.Works, j, jobs.Count);
                                var sheets = job.Drawings.Build(doc, job.Works);
                                ElementId preview = ElementId.InvalidElementId;
                                if (job.OpenAnchorModel && job.Works[0].FoundationHost != null)
                                {
                                    using (var sub = new SubTransaction(doc))
                                    {
                                        sub.Start();
                                        try
                                        {
                                            preview = V3AnchorModelView.Create(doc, job.Works[0]);
                                            if (sub.Commit() != TransactionStatus.Committed)
                                                throw new InvalidOperationException("Không lưu được view kiểm tra neo.");
                                        }
                                        catch (Exception ex)
                                        {
                                            if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                            preview = ElementId.InvalidElementId;
                                            report.Warnings.Add("Không tạo được view 3D kiểm tra: " + ex.Message);
                                        }
                                    }
                                }

                                if (transaction.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận thay đổi.");
                                sheetCount += sheets.Count;
                                if (modelPreviewId == ElementId.InvalidElementId && preview != ElementId.InvalidElementId)
                                    modelPreviewId = preview;
                                reports.Add(report);
                            }
                            catch (Exception ex)
                            {
                                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                                failures.Add(job.Label + ": " + ex.Message);
                            }
                        }
                    }

                    if (reports.Count > 0) group.Assimilate();
                    else group.RollBack();
                }

                string summary;
                if (reports.Count == 0)
                {
                    summary = "Không tạo được tuyến nào.\n\n" + string.Join("\n", failures);
                    TaskDialog.Show("KStruct V3 - Lỗi", summary);
                    return Result.Failed;
                }

                if (modelPreviewId != ElementId.InvalidElementId)
                {
                    try
                    {
                        ui.ActiveView = (View3D)doc.GetElement(modelPreviewId);
                        ui.GetOpenUIViews().FirstOrDefault(v => v.ViewId == modelPreviewId)?.ZoomToFit();
                    }
                    catch (Exception ex) { reports[0].Warnings.Add("Thép đã tạo; mở view KSTR_V3_NEO_L thủ công: " + ex.Message); }
                }

                var stackNames = jobs.Select(j => j.Label).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                summary =
                    "Đã tạo " + reports.Count + "/" + stacks.Count + " nhóm cột (" + reports.Sum(r => r.ColumnCount) + " cột).\n" +
                    "Mark/nhóm: " + string.Join(", ", stackNames) + "\n" +
                    "Thép dọc: " + reports.Sum(r => r.MainBars) + " thanh (" + reports.Sum(r => r.MainSets) + " nhóm)\n" +
                    "Đai bao: " + reports.Sum(r => r.Ties) + " thanh (" + reports.Sum(r => r.TieSets) + " nhóm)\n" +
                    "Đai phụ: " + reports.Sum(r => r.CrossTies) + " thanh (" + reports.Sum(r => r.CrossTieSets) + " nhóm)\n" +
                    (sheetCount > 0 ? "Sheet đã tạo: " + sheetCount + "\n" : "") +
                    "\n" + V3RebarValidator.Notice;

                var warnings = reports.SelectMany(r => r.Warnings).Distinct().ToList();
                if (warnings.Count > 0) summary += "\n\n" + string.Join("\n", warnings);
                if (failures.Count > 0) summary += "\n\nTUYẾN KHÔNG TẠO ĐƯỢC:\n" + string.Join("\n", failures);

                TaskDialog.Show("KStruct - Đã dựng thép 3D", summary);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                if (!V3AnchorDiagnostic.Show(null, ex)) TaskDialog.Show("KStruct V3 - Lỗi", ex.Message);
                return Result.Failed;
            }
        }

        private static string GetColumnMark(FamilyInstance column)
        {
            if (column == null) return "UNKNOWN";

            var p = column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (p != null)
            {
                var value = p.AsString();
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }

            return "C" + column.Id.Value;
        }

        private static string GetStackMarkLabel(List<V3SegmentWork> works)
        {
            if (works == null || works.Count == 0)
                return "Tuyến cột";

            var marks = works
                .Select(w => GetColumnMark(w.Column))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (marks.Count == 1)
                return marks[0];

            return string.Join(" / ", marks.Take(3));
        }

        // Phải gọi trong Transaction. Chỉ điền Mark còn trống bằng Mark người dùng đã đặt cho tuyến;
        // không ghi đè Mark có sẵn của các tầng khác.
        private static void ApplyColumnMark(IList<V3SegmentWork> works)
        {
            if (works == null || works.Count == 0) return;

            string common = null;
            foreach (var item in works)
            {
                var p = item.Column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                string value = p == null ? null : p.AsString();
                if (!string.IsNullOrWhiteSpace(value)) { common = value.Trim(); break; }
            }
            if (common == null) return;

            foreach (var item in works)
            {
                var param = item.Column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                if (param == null || param.IsReadOnly) continue;
                if (string.IsNullOrWhiteSpace(param.AsString())) param.Set(common);
            }
        }

        private static List<List<ColumnSegment>> PickStacks(UIDocument ui, Document doc, IntPtr ownerHandle)
        {
            var filter = new StructuralColumnFilter();

            var picked = ui.Selection.GetElementIds()
                .Select(id => doc.GetElement(id))
                .Where(e => e != null && filter.AllowElement(e))
                .Cast<FamilyInstance>()
                .ToList();

            if (picked.Count == 0)
            {
                picked = ui.Selection.PickObjects(ObjectType.Element, filter,
                        "Chọn các cột (mỗi tuyến chọn 1 cột bất kỳ), nhấn Finish khi xong")
                    .Select(r => (FamilyInstance)doc.GetElement(r))
                    .ToList();
            }

            if (picked.Count == 0)
                throw new InvalidOperationException("Không phát hiện cột phù hợp.");

            // Check both picked columns and any vertically aligned stack members for multi-story spans.
            var initialStackColumns = new List<FamilyInstance>();
            var initialSeen = new HashSet<ElementId>();
            foreach (FamilyInstance col in picked)
            {
                if (initialSeen.Add(col.Id))
                    initialStackColumns.Add(col);
                foreach (ColumnSegment seg in ColumnStackFinder.Find(doc, col))
                {
                    if (!initialSeen.Add(seg.Id)) continue;
                    var member = doc.GetElement(seg.Id) as FamilyInstance;
                    if (member != null) initialStackColumns.Add(member);
                }
            }

            List<FamilyInstance> multiStory = global::SDK_HD.KStruct.NativeDocumentation
                .SplitStructuralColumnAtLevelCommand.FindMultiStoryColumns(doc, initialStackColumns);
            if (multiStory.Count > 0)
            {
                var dlg = new TaskDialog("KStruct V4 - Phát hiện cột xuyên tầng")
                {
                    MainInstruction = "Phát hiện " + multiStory.Count + " cột chạy xuyên qua nhiều tầng.",
                    MainContent = "Cột đang là 1 đối tượng liên tục đi qua nhiều Level. " +
                                  "Để Tạo thép cột V4 nhận diện từng tầng, nối thép so le và bố trí đai dày đúng vùng nút dầm, " +
                                  "nên tách cột theo các Level trước khi tiếp tục.",
                    CommonButtons = TaskDialogCommonButtons.Cancel
                };
                dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,
                    "Tách cột theo các tầng rồi tiếp tục Tạo thép cột V4 (Khuyên dùng)");
                dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink2,
                    "Giữ nguyên cột xuyên suốt (chạy như 1 đoạn liên tục)");
                TaskDialogResult choice = dlg.Show();
                if (choice == TaskDialogResult.Cancel)
                    return null;
                if (choice == TaskDialogResult.CommandLink1)
                {
                    int splitCount, createdCount;
                    List<string> skipped;
                    bool splitOk = global::SDK_HD.KStruct.NativeDocumentation
                        .SplitStructuralColumnAtLevelCommand.PromptAndSplitColumns(
                            doc, ownerHandle, multiStory, showSummaryDialog: false,
                            out splitCount, out createdCount, out skipped);
                    if (!splitOk)
                        return null;
                }
            }

            var result = new List<List<ColumnSegment>>();
            var seen = new HashSet<ElementId>();

            var groupedByMark = picked
                .GroupBy(c => GetColumnMark(c), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var markGroup in groupedByMark)
            {
                foreach (var column in markGroup)
                {
                    if (seen.Contains(column.Id))
                        continue;

                    List<ColumnSegment> stack = ColumnStackFinder.Find(doc, column);
                    if (stack.Count == 0)
                        continue;

                    var ordered = stack
                        .OrderBy(s => s.BottomMm)
                        .ThenBy(s => s.Id.Value)
                        .ToList();

                    foreach (var seg in ordered)
                        seen.Add(seg.Id);

                    result.Add(ordered);
                }
            }

            if (result.Count == 0)
                throw new InvalidOperationException("Không phát hiện cột phù hợp.");

            return result;
        }

        private static void VerifyBeamJointsForBuild(Document doc, IList<V3SegmentWork> works)
        {
            // Same verification rules as the read-only path snapshot.
            V3VerifiedPathSnapshot.VerifyBeamJoints(doc, works);
        }

        private static List<V3SegmentWork> MakeWorks(Document doc, List<ColumnSegment> stack)
        {
            var works = new List<V3SegmentWork>();
            foreach (var segment in stack)
            {
                var column = doc.GetElement(segment.Id) as FamilyInstance;
                if (column == null) throw new InvalidOperationException("Cột đã bị xóa trong Project.");
                works.Add(new V3SegmentWork
                {
                    Column = column,
                    Segment = segment,
                    Geometry = V3GeometryReader.Read(column)
                });
            }
            return works;
        }

        private static bool SameShape(List<V3SegmentWork> a, List<V3SegmentWork> b)
        {
            if (a.Count != b.Count) return false;

            const double tol = 0.003;
            for (int i = 0; i < a.Count; i++)
            {
                var x = a[i].Geometry;
                var y = b[i].Geometry;

                if (Math.Abs(x.Width - y.Width) > tol ||
                    Math.Abs(x.Depth - y.Depth) > tol ||
                    Math.Abs(x.Height - y.Height) > tol)
                    return false;
            }

            return true;
        }

        private static ColumnRebarV3Window ShowWindow(ExternalCommandData data, List<ColumnSegment> stack,
            List<double> loadedDiameters, Document doc)
        {
            var window = new ColumnRebarV3Window(stack, loadedDiameters, doc);
            new System.Windows.Interop.WindowInteropHelper(window).Owner = data.Application.MainWindowHandle;

            if (window.ShowDialog() != true || !window.Accepted) return null;
            return window;
        }

        private static StackJob NewJob(List<ColumnSegment> stack, List<V3SegmentWork> works, ColumnRebarV3Window window)
        {
            var mark = GetStackMarkLabel(works);

            return new StackJob
            {
                Stack = stack,
                Works = works,
                ReplaceOld = window.ReplaceOld,
                OpenAnchorModel = window.OpenAnchorModel,
                DeploymentSettings = window.DeploymentSettings,
                Drawings = new V3DrawingBuilder(window.DeploymentSettings, replaceSheet: window.ReplaceOld),
                Label = mark
            };
        }

        private static string StackLabel(List<ColumnSegment> stack)
        {
            if (stack == null || stack.Count == 0) return "Tuyến cột";
            return "Tuyến cột #" + stack[0].Id.Value;
        }

        private static string StackLabel(List<V3SegmentWork> works)
        {
            if (works == null || works.Count == 0)
                return "Tuyến cột";

            var marks = works
                .Select(w => GetColumnMark(w.Column))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (marks.Count == 1)
                return marks[0];

            return string.Join(" / ", marks.Take(3));
        }

        private sealed class StructuralColumnFilter : ISelectionFilter
        {
            public bool AllowElement(Element e)
            {
                return e is FamilyInstance && e.Category != null &&
                       e.Category.Id.Value == (long)BuiltInCategory.OST_StructuralColumns;
            }

            public bool AllowReference(Reference r, XYZ p) { return false; }
        }
    }
}

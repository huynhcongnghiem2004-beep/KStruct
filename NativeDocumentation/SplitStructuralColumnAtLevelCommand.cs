using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class SplitStructuralColumnAtLevelCommand : IExternalCommand
    {
        private enum MarkMode
        {
            KeepOriginal = 0,
            AppendLevelName = 1,
            ClearNewSegments = 2
        }

        private sealed class ColumnFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) =>
                element?.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        private sealed class ColumnCandidate
        {
            public FamilyInstance Column;
            public Level BaseLevel;
            public Level TopLevel;
            public double BaseOffset;
            public double TopOffset;
            public double ActualBase;
            public double ActualTop;
            public string OriginalMark;
        }

        private sealed class LevelChoice
        {
            public Level Level { get; }
            public bool IsBuildingStory { get; }
            public CheckBox CheckBox { get; set; }
            public string Label { get; }

            public LevelChoice(Level level)
            {
                Level = level;
                Parameter storyParam = level.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY);
                IsBuildingStory = storyParam != null && storyParam.StorageType == StorageType.Integer && storyParam.AsInteger() == 1;
                string elev = UnitUtils.ConvertFromInternalUnits(level.Elevation, UnitTypeId.Meters).ToString("0.###", CultureInfo.InvariantCulture);
                Label = level.Name + "  |  " + elev + " m" + (IsBuildingStory ? "  [Tầng]" : "");
            }
        }

        private sealed class SplitOptions
        {
            public List<Level> SelectedLevels;
            public MarkMode MarkMode;
            public double CutTopOffsetMm;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;

            try
            {
                List<FamilyInstance> picked = ui.Selection.GetElementIds()
                    .Select(doc.GetElement).OfType<FamilyInstance>()
                    .Where(IsColumn).Distinct().ToList();

                if (picked.Count == 0)
                {
                    IList<Reference> refs = ui.Selection.PickObjects(ObjectType.Element, new ColumnFilter(),
                        "Chọn một hoặc nhiều cột đứng cần tách theo tầng, nhấn Finish khi xong");
                    picked = refs.Select(r => doc.GetElement(r)).OfType<FamilyInstance>()
                        .Where(IsColumn).Distinct().ToList();
                }
                if (picked.Count == 0) return Result.Cancelled;

                int splitColumnCount, createdSegments;
                List<string> skipped;
                bool ok = PromptAndSplitColumns(doc, data.Application.MainWindowHandle, picked,
                    showSummaryDialog: true, out splitColumnCount, out createdSegments, out skipped);
                return ok ? Result.Succeeded : Result.Cancelled;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Tách cột theo tầng", ex.Message);
                return Result.Failed;
            }
        }

        internal static List<FamilyInstance> FindMultiStoryColumns(Document doc, IEnumerable<FamilyInstance> columns)
        {
            var result = new List<FamilyInstance>();
            if (doc == null || columns == null) return result;

            var rebarHostIds = new HashSet<ElementId>(
                new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Select(r => r.GetHostId()));
            List<Level> allLevels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.Elevation).ToList();

            foreach (FamilyInstance column in columns.Where(IsColumn).Distinct())
            {
                if (!(column.Location is LocationPoint)) continue;
                if (rebarHostIds.Contains(column.Id)) continue;
                Parameter baseLevelParam = column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM);
                Parameter topLevelParam = column.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                if (baseLevelParam == null || topLevelParam == null ||
                    baseLevelParam.StorageType != StorageType.ElementId ||
                    topLevelParam.StorageType != StorageType.ElementId)
                    continue;
                Level baseLevel = doc.GetElement(baseLevelParam.AsElementId()) as Level;
                Level topLevel = doc.GetElement(topLevelParam.AsElementId()) as Level;
                if (baseLevel == null || topLevel == null) continue;

                double actualBase = baseLevel.Elevation + ReadDouble(column, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM);
                double actualTop = topLevel.Elevation + ReadDouble(column, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                if (actualTop <= actualBase + 1e-4) continue;

                if (allLevels.Any(l => l.Elevation > actualBase + 1e-4 && l.Elevation < actualTop - 1e-4))
                    result.Add(column);
            }
            return result;
        }

        internal static bool PromptAndSplitColumns(
            Document doc,
            IntPtr ownerHandle,
            IList<FamilyInstance> picked,
            bool showSummaryDialog,
            out int splitColumnCount,
            out int createdSegments,
            out List<string> skipped)
        {
            splitColumnCount = 0;
            createdSegments = 0;
            skipped = new List<string>();

            var rebarHostIds = new HashSet<ElementId>(
                new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Select(r => r.GetHostId()));

            List<Level> allLevels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.Elevation).ToList();

            var eligible = new List<ColumnCandidate>();
            var unionLevels = new Dictionary<ElementId, Level>();

            foreach (FamilyInstance column in picked)
            {
                if (!(column.Location is LocationPoint))
                {
                    skipped.Add("Cột " + column.Id.Value + ": chỉ hỗ trợ cột đứng dạng điểm.");
                    continue;
                }
                if (rebarHostIds.Contains(column.Id))
                {
                    skipped.Add("Cột " + column.Id.Value + ": đang host Rebar (cần xử lý cốt thép trước).");
                    continue;
                }

                Parameter baseLevelParam = column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM);
                Parameter topLevelParam = column.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                if (baseLevelParam == null || topLevelParam == null ||
                    baseLevelParam.StorageType != StorageType.ElementId ||
                    topLevelParam.StorageType != StorageType.ElementId)
                {
                    skipped.Add("Cột " + column.Id.Value + ": thiếu ràng buộc Base/Top Level.");
                    continue;
                }

                Level baseLevel = doc.GetElement(baseLevelParam.AsElementId()) as Level;
                Level topLevel = doc.GetElement(topLevelParam.AsElementId()) as Level;
                if (baseLevel == null || topLevel == null)
                {
                    skipped.Add("Cột " + column.Id.Value + ": không đọc được Base/Top Level.");
                    continue;
                }

                double baseOffset = ReadDouble(column, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM);
                double topOffset = ReadDouble(column, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                double actualBase = baseLevel.Elevation + baseOffset;
                double actualTop = topLevel.Elevation + topOffset;
                if (actualTop <= actualBase + 1e-4)
                {
                    skipped.Add("Cột " + column.Id.Value + ": cao độ đỉnh không lớn hơn chân cột.");
                    continue;
                }

                List<Level> intermediate = allLevels
                    .Where(l => l.Elevation > actualBase + 1e-4 && l.Elevation < actualTop - 1e-4)
                    .ToList();
                if (intermediate.Count == 0)
                {
                    skipped.Add("Cột " + column.Id.Value + ": không có Level trung gian để tách.");
                    continue;
                }

                foreach (Level l in intermediate)
                    unionLevels[l.Id] = l;

                eligible.Add(new ColumnCandidate
                {
                    Column = column,
                    BaseLevel = baseLevel,
                    TopLevel = topLevel,
                    BaseOffset = baseOffset,
                    TopOffset = topOffset,
                    ActualBase = actualBase,
                    ActualTop = actualTop,
                    OriginalMark = ReadString(column, BuiltInParameter.ALL_MODEL_MARK)
                });
            }

            if (eligible.Count == 0)
            {
                if (showSummaryDialog)
                    TaskDialog.Show("KStruct - Tách cột theo tầng",
                        "Không có cột hợp lệ nào để tách.\n" + string.Join("\n", skipped.Take(10)));
                return false;
            }

            List<Level> orderedUnionLevels = unionLevels.Values.OrderBy(l => l.Elevation).ToList();
            SplitOptions options = ShowOptionsDialog(
                ownerHandle,
                orderedUnionLevels,
                eligible.Count,
                skipped.Count);
            if (options == null || options.SelectedLevels.Count == 0)
                return false;

            double cutTopOffsetFt = UnitUtils.ConvertToInternalUnits(options.CutTopOffsetMm, UnitTypeId.Millimeters);

            using (var tx = new Transaction(doc, "KStruct - Tách cột theo tầng"))
            {
                tx.Start();
                foreach (ColumnCandidate item in eligible)
                {
                    List<Level> cuts = options.SelectedLevels
                        .Where(l => l.Elevation > item.ActualBase + 1e-4 && l.Elevation < item.ActualTop - 1e-4)
                        .OrderBy(l => l.Elevation)
                        .ToList();
                    if (cuts.Count == 0)
                    {
                        skipped.Add("Cột " + item.Column.Id.Value + ": không đi qua Level nào được chọn.");
                        continue;
                    }

                    // Validate positive height for every resulting segment before mutating.
                    bool validHeights = true;
                    double prevZ = item.ActualBase;
                    for (int i = 0; i < cuts.Count; i++)
                    {
                        double segTop = cuts[i].Elevation + cutTopOffsetFt;
                        if (segTop <= prevZ + 1e-4)
                        {
                            validHeights = false;
                            break;
                        }
                        prevZ = cuts[i].Elevation;
                    }
                    if (item.ActualTop <= prevZ + 1e-4)
                        validHeights = false;

                    if (!validHeights)
                    {
                        skipped.Add("Cột " + item.Column.Id.Value + ": Top Offset (" +
                            options.CutTopOffsetMm.ToString("0.#", CultureInfo.InvariantCulture) +
                            " mm) làm một đoạn cột có chiều cao ≤ 0.");
                        continue;
                    }

                    FamilyInstance orig = item.Column;
                    bool wasPinned = orig.Pinned;
                    if (wasPinned) orig.Pinned = false;

                    // Duplicate N times while original still carries its full original parameters.
                    var upperSegments = new List<FamilyInstance>(cuts.Count);
                    for (int i = 0; i < cuts.Count; i++)
                    {
                        ICollection<ElementId> copies = ElementTransformUtils.CopyElement(doc, orig.Id, XYZ.Zero);
                        FamilyInstance copy = copies.Select(doc.GetElement).OfType<FamilyInstance>()
                            .FirstOrDefault(c => c.Id != orig.Id && IsColumn(c));
                        if (copy == null)
                            throw new InvalidOperationException("Không tạo được đoạn cột tầng trên cho cột " + orig.Id.Value + ".");
                        if (copy.Pinned) copy.Pinned = false;
                        upperSegments.Add(copy);
                    }

                    // Segment 0 (lowest): original column keeps its Base Level/Offset, top cut at cuts[0].
                    SetElementId(orig, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, cuts[0].Id);
                    SetDouble(orig, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, cutTopOffsetFt);
                    ApplyMark(orig, item.OriginalMark, item.BaseLevel.Name, options.MarkMode, isOriginal: true);
                    if (wasPinned) orig.Pinned = true;

                    // Segments 1..cuts.Count: upper copies.
                    for (int i = 0; i < cuts.Count; i++)
                    {
                        FamilyInstance seg = upperSegments[i];
                        Level segBase = cuts[i];
                        bool isTop = (i == cuts.Count - 1);
                        Level segTopLevel = isTop ? item.TopLevel : cuts[i + 1];
                        double segTopOffset = isTop ? item.TopOffset : cutTopOffsetFt;

                        SetElementId(seg, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, segBase.Id);
                        SetDouble(seg, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, 0);
                        SetElementId(seg, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, segTopLevel.Id);
                        SetDouble(seg, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, segTopOffset);
                        ApplyMark(seg, item.OriginalMark, segBase.Name, options.MarkMode, isOriginal: false);
                        if (wasPinned) seg.Pinned = true;
                    }

                    splitColumnCount++;
                    createdSegments += upperSegments.Count;
                }

                if (splitColumnCount == 0)
                {
                    tx.RollBack();
                    if (showSummaryDialog)
                        TaskDialog.Show("KStruct - Tách cột theo tầng",
                            "Không tách được cột nào theo các Level đã chọn.\n" + string.Join("\n", skipped.Take(10)));
                    return false;
                }

                if (tx.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit không chấp nhận giao dịch tách cột.");
            }

            if (showSummaryDialog)
            {
                string report = "Đã tách " + splitColumnCount + " cột xuyên tầng thành " +
                    (splitColumnCount + createdSegments) + " đoạn cột theo " +
                    options.SelectedLevels.Count + " Level đã chọn (tạo mới " + createdSegments + " đoạn).";
                if (skipped.Count > 0)
                    report += "\n\nBỏ qua (" + skipped.Count + "):\n" + string.Join("\n", skipped.Take(10));
                TaskDialog.Show("KStruct - Tách cột theo tầng", report);
            }

            return true;
        }

        private static bool IsColumn(FamilyInstance instance) =>
            instance?.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns;

        private static void ApplyMark(Element element, string originalMark, string levelName, MarkMode mode, bool isOriginal)
        {
            if (mode == MarkMode.KeepOriginal) return;
            Parameter p = element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (p == null || p.IsReadOnly || p.StorageType != StorageType.String) return;

            if (mode == MarkMode.ClearNewSegments)
            {
                if (!isOriginal && !string.IsNullOrWhiteSpace(originalMark))
                    p.Set("");
                return;
            }

            if (mode == MarkMode.AppendLevelName && !string.IsNullOrWhiteSpace(originalMark))
            {
                p.Set(originalMark.Trim() + "-" + levelName.Trim());
            }
        }

        private static void SetElementId(Element element, BuiltInParameter id, ElementId value)
        {
            Parameter parameter = element.get_Parameter(id);
            if (parameter == null || parameter.IsReadOnly || parameter.StorageType != StorageType.ElementId)
                throw new InvalidOperationException("Không thể sửa tham số " + id + ".");
            parameter.Set(value);
        }

        private static void SetDouble(Element element, BuiltInParameter id, double value)
        {
            Parameter parameter = element.get_Parameter(id);
            if (parameter == null || parameter.IsReadOnly || parameter.StorageType != StorageType.Double)
                throw new InvalidOperationException("Không thể sửa tham số " + id + ".");
            parameter.Set(value);
        }

        private static double ReadDouble(Element element, BuiltInParameter id)
        {
            Parameter parameter = element.get_Parameter(id);
            return parameter != null && parameter.HasValue && parameter.StorageType == StorageType.Double
                ? parameter.AsDouble() : 0;
        }

        private static string ReadString(Element element, BuiltInParameter id)
        {
            Parameter parameter = element.get_Parameter(id);
            return parameter != null && parameter.StorageType == StorageType.String
                ? (parameter.AsString() ?? "") : "";
        }

        private static SplitOptions ShowOptionsDialog(IntPtr owner, IList<Level> levels, int eligibleCount, int skippedCount)
        {
            var choices = levels.Select(l => new LevelChoice(l)).ToList();
            bool hasBuildingStory = choices.Any(c => c.IsBuildingStory);

            var window = new Window
            {
                Title = "KStruct - Tách cột theo tầng",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.ToolWindow,
                ShowInTaskbar = false,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 244, 250)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12
            };

            var outer = new DockPanel();

            var header = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 95)),
                Padding = new Thickness(14, 10, 14, 10)
            };
            var headerStack = new StackPanel();
            headerStack.Children.Add(new TextBlock
            {
                Text = "Tách cột chạy dọc qua nhiều tầng",
                Foreground = Brushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            });
            headerStack.Children.Add(new TextBlock
            {
                Text = "Hợp lệ: " + eligibleCount + " cột" + (skippedCount > 0 ? "  ·  Bỏ qua: " + skippedCount + " cột" : ""),
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225)),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            });
            header.Child = headerStack;
            DockPanel.SetDock(header, Dock.Top);
            outer.Children.Add(header);

            var root = new StackPanel { Margin = new Thickness(14) };

            root.Children.Add(new TextBlock
            {
                Text = "Chọn các Level cần cắt cột:",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(23, 47, 76)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            var levelPanel = new StackPanel();
            foreach (LevelChoice choice in choices)
            {
                var cb = new CheckBox
                {
                    Content = choice.Label,
                    IsChecked = hasBuildingStory ? choice.IsBuildingStory : true,
                    Margin = new Thickness(4, 3, 4, 3),
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(23, 47, 76))
                };
                choice.CheckBox = cb;
                levelPanel.Children.Add(cb);
            }

            var scroll = new ScrollViewer
            {
                Content = levelPanel,
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brushes.White,
                Padding = new Thickness(6)
            };
            var levelBorder = new Border
            {
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = scroll
            };
            root.Children.Add(levelBorder);

            var quickSelect = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 10) };
            var selectAllBtn = new Button { Content = "Chọn tất cả", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
            selectAllBtn.Click += (s, e) => { foreach (var c in choices) c.CheckBox.IsChecked = true; };
            var selectStoryBtn = new Button { Content = "Chỉ tầng (Building Story)", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0), IsEnabled = hasBuildingStory };
            selectStoryBtn.Click += (s, e) => { foreach (var c in choices) c.CheckBox.IsChecked = c.IsBuildingStory; };
            var clearAllBtn = new Button { Content = "Bỏ chọn", Padding = new Thickness(8, 3, 8, 3) };
            clearAllBtn.Click += (s, e) => { foreach (var c in choices) c.CheckBox.IsChecked = false; };
            quickSelect.Children.Add(selectAllBtn);
            quickSelect.Children.Add(selectStoryBtn);
            quickSelect.Children.Add(clearAllBtn);
            root.Children.Add(quickSelect);

            var optionsGrid = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 10) };
            optionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
            optionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            optionsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            optionsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var markLabel = new TextBlock
            {
                Text = "Xử lý Mark sau khi tách:",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 6)
            };
            System.Windows.Controls.Grid.SetRow(markLabel, 0);
            System.Windows.Controls.Grid.SetColumn(markLabel, 0);
            optionsGrid.Children.Add(markLabel);

            var markCombo = new System.Windows.Controls.ComboBox { Height = 26, Margin = new Thickness(0, 0, 0, 6) };
            markCombo.Items.Add("Giữ nguyên Mark gốc (khuyên dùng cho V4)");
            markCombo.Items.Add("Gắn thêm tên tầng (Mark-Level)");
            markCombo.Items.Add("Xóa trống Mark các đoạn mới");
            markCombo.SelectedIndex = 0;
            System.Windows.Controls.Grid.SetRow(markCombo, 0);
            System.Windows.Controls.Grid.SetColumn(markCombo, 1);
            optionsGrid.Children.Add(markCombo);

            var offsetLabel = new TextBlock
            {
                Text = "Top Offset tại vị trí cắt (mm):",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            System.Windows.Controls.Grid.SetRow(offsetLabel, 1);
            System.Windows.Controls.Grid.SetColumn(offsetLabel, 0);
            optionsGrid.Children.Add(offsetLabel);

            var offsetBox = new System.Windows.Controls.TextBox
            {
                Text = "0",
                Height = 26,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 0, 6, 0),
                ToolTip = "0 = cắt sát cao độ Level; nhập số âm (vd -120) nếu muốn đỉnh cột dừng dưới đáy sàn/dầm."
            };
            System.Windows.Controls.Grid.SetRow(offsetBox, 1);
            System.Windows.Controls.Grid.SetColumn(offsetBox, 1);
            optionsGrid.Children.Add(offsetBox);

            root.Children.Add(optionsGrid);

            SplitOptions result = null;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
            var ok = new Button
            {
                Content = "Tách cột",
                Width = 96,
                Height = 30,
                IsDefault = true,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(229, 138, 33)),
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0)
            };
            var cancel = new Button { Content = "Hủy", Width = 76, Height = 30, IsCancel = true };

            ok.Click += (s, e) =>
            {
                List<Level> selected = choices.Where(c => c.CheckBox.IsChecked == true).Select(c => c.Level).ToList();
                if (selected.Count == 0)
                {
                    MessageBox.Show(window, "Hãy chọn ít nhất một Level để tách cột.", "KStruct", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!double.TryParse((offsetBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double offsetMm) ||
                    double.IsNaN(offsetMm) || double.IsInfinity(offsetMm))
                {
                    MessageBox.Show(window, "Top Offset phải là số (mm), ví dụ 0 hoặc -120.", "KStruct", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                result = new SplitOptions
                {
                    SelectedLevels = selected,
                    MarkMode = (MarkMode)Math.Max(0, markCombo.SelectedIndex),
                    CutTopOffsetMm = offsetMm
                };
                window.DialogResult = true;
            };

            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);

            outer.Children.Add(root);
            window.Content = outer;
            new WindowInteropHelper(window).Owner = owner;

            return window.ShowDialog() == true ? result : null;
        }
    }
}

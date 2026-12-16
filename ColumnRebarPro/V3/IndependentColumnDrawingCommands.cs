using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace ColumnRebarPro.V3
{
    [Transaction(TransactionMode.Manual)]
    public sealed class CreateColumnDrawingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) =>
            IndependentColumnDrawingService.ExecuteV3(data, ref message, false);
    }

    internal sealed class ColumnDrawingSettingsWindow : Window
    {
        private readonly Document _document;
        private readonly V3DeploymentControl _settingsControl;
        private readonly TextBlock _reviewStatus;

        internal DeploymentSettingsFile Settings { get; private set; }

        internal ColumnDrawingSettingsWindow(Document document, IList<V3SegmentWork> previewWorks)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            Title = "KStruct - Thông số triển khai hồ sơ cột";
            Width = Math.Min(1400, SystemParameters.WorkArea.Width);
            Height = Math.Min(820, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(1040, Width);
            MinHeight = Math.Min(620, Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var layout = new System.Windows.Controls.Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _settingsControl = new V3DeploymentControl();
            _settingsControl.Initialize(document);
            _settingsControl.PrepareForExistingRebar();

            var content = new System.Windows.Controls.Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28, GridUnitType.Star) });
            content.Children.Add(_settingsControl);

            var review = new Border
            {
                Background = System.Windows.Media.Brushes.WhiteSmoke,
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 221, 233)),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12)
            };
            var reviewLayout = new DockPanel();
            var reviewHeader = new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 44, 70)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(11),
                Margin = new Thickness(0, 0, 0, 9),
                Child = new TextBlock
                {
                    Text = "REVIEW · TAG & DIM",
                    Foreground = System.Windows.Media.Brushes.White,
                    FontWeight = FontWeights.Bold
                }
            };
            DockPanel.SetDock(reviewHeader, Dock.Top);
            reviewLayout.Children.Add(reviewHeader);

            var gapEditor = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            gapEditor.Children.Add(new TextBlock
            {
                Text = "Hở leader thép chủ đến mép cột (mm trên giấy)",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var gapInput = new System.Windows.Controls.TextBox { MinHeight = 28, ToolTip = "Khoảng cách từ mép bê tông đến hàng leader gần nhất, áp dụng phía trên và dưới." };
            gapInput.SetBinding(System.Windows.Controls.TextBox.TextProperty, new System.Windows.Data.Binding("Text")
            {
                Source = _settingsControl.CrossLeaderEdgeGapEditor,
                Mode = System.Windows.Data.BindingMode.TwoWay,
                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
            });
            gapEditor.Children.Add(gapInput);
            DockPanel.SetDock(gapEditor, Dock.Top);
            reviewLayout.Children.Add(gapEditor);

            var previewButton = new Button { Content = "Xem mặt cắt Revit", Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(previewButton, Dock.Top);
            reviewLayout.Children.Add(previewButton);

            var reviewFooter = new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(234, 243, 251)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(184, 209, 235)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 9, 0, 0)
            };
            _reviewStatus = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(41, 69, 101))
            };
            reviewFooter.Child = _reviewStatus;
            DockPanel.SetDock(reviewFooter, Dock.Bottom);
            reviewLayout.Children.Add(reviewFooter);

            _reviewStatus.Text = "Bấm Xem mặt cắt Revit để kiểm tra ký hiệu và vị trí cắt của tuyến cột đầu tiên.";
            var previewScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            reviewLayout.Children.Add(previewScroll);
            previewButton.Click += (sender, args) =>
            {
                try
                {
                    var previews = V3SectionReview.Render(document, previewWorks, _settingsControl.CaptureValidated());
                    var images = new StackPanel();
                    foreach (var preview in previews)
                    {
                        images.Children.Add(new TextBlock { Text = preview.Item1, TextWrapping = TextWrapping.Wrap });
                        images.Children.Add(new Image { Source = preview.Item2, Margin = new Thickness(0, 4, 0, 12) });
                    }
                    previewScroll.Content = images;
                    _reviewStatus.Text = "Ảnh từ Revit · Bấm Xem mặt cắt Revit sau khi đổi thiết lập.";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "KStruct - Xem mặt cắt", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            review.Child = reviewLayout;
            System.Windows.Controls.Grid.SetColumn(review, 1);
            content.Children.Add(review);
            layout.Children.Add(content);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12)
            };
            var cancel = new Button
            {
                Content = "Hủy",
                MinWidth = 90,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 0),
                IsCancel = true
            };
            var accept = new Button
            {
                Content = "Tiếp tục tạo bản vẽ",
                MinWidth = 170,
                Padding = new Thickness(14, 7, 14, 7),
                IsDefault = true
            };
            accept.Click += Accept_Click;
            actions.Children.Add(cancel);
            actions.Children.Add(accept);
            System.Windows.Controls.Grid.SetRow(actions, 1);
            layout.Children.Add(actions);
            Content = layout;
        }


        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Settings = _settingsControl.CaptureValidated();
                V3DeploymentControl.PersistSettings(_document, Settings);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "KStruct - Thông số triển khai",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    internal static class IndependentColumnDrawingService
    {
        private static readonly Guid SchemaId = new Guid("B411042C-5B2A-4C1B-AF4C-762628B7CC1E");
        private sealed class ColumnFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) => element is FamilyInstance instance &&
                instance.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        // Use the same full KStruct V3 documentation pipeline as "Thép cột". This keeps the
        // ribbon's standalone create/update drawing buttons from falling back to the old
        // two-view placeholder implementation below.
        internal static Result ExecuteV3(ExternalCommandData data, ref string message, bool update)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;
            try
            {
                List<FamilyInstance> picked = ui.Selection.GetElementIds().Select(doc.GetElement)
                    .OfType<FamilyInstance>().Where(c => new ColumnFilter().AllowElement(c)).Distinct().ToList();
                if (picked.Count == 0)
                    picked = ui.Selection.PickObjects(ObjectType.Element, new ColumnFilter(),
                            "Chọn cột KStruct cần " + (update ? "cập nhật" : "triển khai") + " bản vẽ")
                        .Select(r => doc.GetElement(r)).OfType<FamilyInstance>().Distinct().ToList();
                if (picked.Count == 0) return Result.Cancelled;

                var seen = new HashSet<ElementId>();
                var jobs = new List<List<V3SegmentWork>>();
                foreach (FamilyInstance selected in picked)
                {
                    if (seen.Contains(selected.Id)) continue;
                    var segments = ColumnStackFinder.Find(doc, selected);
                    var works = new List<V3SegmentWork>();
                    foreach (ColumnSegment segment in segments)
                    {
                        var column = doc.GetElement(segment.Id) as FamilyInstance;
                        if (column == null) continue;
                        seen.Add(column.Id);
                        V3RebarConfig config = V3RebarConfigStorage.Read(column);
                        if (config == null)
                            throw new InvalidOperationException("Cột " + column.Id.Value + " chưa có cấu hình KStruct V3 đã lưu. Hãy tạo thép bằng KStruct trước.");
                        bool hasKStructBars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                            .Any(r => string.Equals(r.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM)?.AsString(),
                                    V3RebarBuilder.Partition(column.Id), StringComparison.Ordinal));
                        if (!hasKStructBars)
                            throw new InvalidOperationException("Cột " + column.Id.Value + " chưa có thép KStruct V3 để triển khai.");
                        works.Add(new V3SegmentWork { Column = column, Segment = segment,
                            Geometry = V3GeometryReader.Read(column), Config = config });
                    }
                    if (works.Count > 0) jobs.Add(works.OrderBy(w => w.Geometry.Bottom).ToList());
                }

                if (jobs.Count == 0) return Result.Cancelled;
                var settingsWindow = new ColumnDrawingSettingsWindow(doc, jobs[0]);
                new WindowInteropHelper(settingsWindow).Owner = data.Application.MainWindowHandle;
                if (settingsWindow.ShowDialog() != true) return Result.Cancelled;
                DeploymentSettingsFile settings = settingsWindow.Settings;
                var builders = jobs.Select(_ => new V3DrawingBuilder(settings, update, true)).ToList();
                for (int i = 0; i < jobs.Count; i++)
                {
                    // Document existing bars, including foundation-hosted bars identified
                    // by partition. Do not run the creation/anchorage preflight again.
                    builders[i].UseSheetIdentity(jobs[i], i, jobs.Count);
                    builders[i].Validate(doc, jobs[i]);
                }

                int completed = 0;
                var failures = new List<string>();
                var tagWarnings = new List<string>();
                using (var group = new TransactionGroup(doc, update ? "KStruct - Cập nhật triển khai cột" : "KStruct - Triển khai bản vẽ cột"))
                {
                    group.Start();
                    for (int i = 0; i < jobs.Count; i++)
                    {
                        using (var tx = new Transaction(doc, "KStruct - Bản vẽ tuyến cột " + (i + 1)))
                        {
                            tx.Start();
                            try
                            {
                                builders[i].Build(doc, jobs[i]);
                                if (tx.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận bản vẽ.");
                                completed++;
                                tagWarnings.AddRange(builders[i].MainTagWarnings);
                            }
                            catch (Exception ex)
                            {
                                if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                                failures.Add("Tuyến " + (i + 1) + ": " + ex.Message);
                            }
                        }
                    }
                    if (completed > 0) group.Assimilate(); else group.RollBack();
                }

                if (completed == 0)
                    throw new InvalidOperationException("Không triển khai được tuyến cột nào.\n" + string.Join("\n", failures.Take(8)));
                string report = (update ? "Đã cập nhật " : "Đã tạo ") + completed + "/" + jobs.Count +
                    " bộ bản vẽ V3 dạng DRAFT (mặt cắt dọc, mặt cắt ngang, kích thước, tag và bảng thép theo thiết lập). " +
                    "DRAFT không thay thế phê duyệt thiết kế hoặc kiểm tra phát hành.";
                if (failures.Count > 0) report += "\nBỏ qua:\n" + string.Join("\n", failures.Take(8));
                if (tagWarnings.Count > 0) report += "\nDRAFT - THIẾU TAG THÉP CHỦ (" + tagWarnings.Count + "):\n" + string.Join("\n", tagWarnings.Take(10)) + "\nKiểm tra và bổ sung trước khi phát hành.";
                TaskDialog.Show("KStruct - Triển khai cột", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Triển khai cột", ex.Message);
                return Result.Failed;
            }
        }

        private sealed class DrawingTypes { public FamilySymbol TitleBlock; public ViewFamilyType SectionType; }
        private sealed class Bounds
        {
            public double MinX = double.MaxValue, MinY = double.MaxValue, MinZ = double.MaxValue;
            public double MaxX = double.MinValue, MaxY = double.MinValue, MaxZ = double.MinValue;
        }

        internal static Result Execute(ExternalCommandData data, ref string message, bool update)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;
            try
            {
                List<FamilyInstance> columns = ui.Selection.GetElementIds().Select(doc.GetElement)
                    .OfType<FamilyInstance>().Where(c => new ColumnFilter().AllowElement(c)).Distinct().ToList();
                if (columns.Count == 0)
                    columns = ui.Selection.PickObjects(ObjectType.Element, new ColumnFilter(),
                            "Chọn cột cần " + (update ? "cập nhật" : "tạo") + " bản vẽ")
                        .Select(r => doc.GetElement(r)).OfType<FamilyInstance>().Distinct().ToList();
                if (columns.Count == 0) return Result.Cancelled;
                DrawingTypes types = ChooseTypes(data.Application.MainWindowHandle, doc);
                if (types == null) return Result.Cancelled;
                int completed = 0;
                var errors = new List<string>();
                using (Transaction tx = new Transaction(doc, update ? "KStruct - Cập nhật bản vẽ cột" : "KStruct - Tạo bản vẽ cột"))
                {
                    tx.Start();
                    foreach (FamilyInstance column in columns)
                    {
                        using (SubTransaction sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                List<ViewSheet> old = FindSheets(doc, column.UniqueId);
                                if (update && old.Count == 0) throw new InvalidOperationException("Chưa có bản vẽ KStruct để cập nhật.");
                                if (!update && old.Count > 0) throw new InvalidOperationException("Đã có bản vẽ KStruct; dùng lệnh Cập nhật.");
                                List<Rebar> bars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                                    .Where(r => r.GetHostId() == column.Id).ToList();
                                if (bars.Count == 0) throw new InvalidOperationException("Cột chưa có Rebar host.");
                                DeleteOld(doc, old);
                                Build(doc, column, bars, types);
                                if (sub.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Revit không chấp nhận bản vẽ.");
                                completed++;
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                errors.Add("Cột " + column.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (completed == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Bản vẽ cột", "Không tạo/cập nhật được bản vẽ nào.\n" + string.Join("\n", errors.Take(8)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Revit không chấp nhận bản vẽ cột.");
                }
                string report = (update ? "Đã cập nhật " : "Đã tạo ") + completed + "/" + columns.Count + " bản vẽ cột.";
                if (errors.Count > 0) report += "\nBỏ qua:\n" + string.Join("\n", errors.Take(8));
                TaskDialog.Show("KStruct - Bản vẽ cột", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message = ex.ToString(); TaskDialog.Show("KStruct - Bản vẽ cột", ex.Message); return Result.Failed; }
        }

        private static void Build(Document doc, FamilyInstance column, IList<Rebar> bars, DrawingTypes types)
        {
            LocationPoint loc = column.Location as LocationPoint;
            if (loc == null) throw new InvalidOperationException("Chỉ hỗ trợ cột đứng dạng điểm.");
            Transform basis = column.GetTransform();
            if (Math.Abs(basis.BasisZ.Z) < .999) throw new InvalidOperationException("Cột nghiêng chưa được hỗ trợ.");
            XYZ x = new XYZ(basis.BasisX.X, basis.BasisX.Y, 0).Normalize();
            XYZ y = XYZ.BasisZ.CrossProduct(x).Normalize();
            Bounds b = ReadBounds(column, bars, loc.Point, x, y);
            double margin = UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters);
            double depth = UnitUtils.ConvertToInternalUnits(40, UnitTypeId.Millimeters);
            Transform crossT = Transform.Identity;
            crossT.Origin = new XYZ(loc.Point.X, loc.Point.Y, (b.MinZ + b.MaxZ) / 2);
            crossT.BasisX = x; crossT.BasisY = y; crossT.BasisZ = XYZ.BasisZ;
            var crossBox = new BoundingBoxXYZ { Transform = crossT,
                Min = new XYZ(b.MinX - margin, b.MinY - margin, -depth / 2),
                Max = new XYZ(b.MaxX + margin, b.MaxY + margin, depth / 2) };
            ViewSection cross = ViewSection.CreateSection(doc, types.SectionType.Id, crossBox);
            XYZ normal = x.CrossProduct(XYZ.BasisZ).Normalize();
            Transform longT = Transform.Identity;
            longT.Origin = new XYZ(loc.Point.X, loc.Point.Y, b.MinZ);
            longT.BasisX = x; longT.BasisY = XYZ.BasisZ; longT.BasisZ = normal;
            var longBox = new BoundingBoxXYZ { Transform = longT,
                Min = new XYZ(b.MinX - margin, -margin, -b.MaxY - margin),
                Max = new XYZ(b.MaxX + margin, b.MaxZ - b.MinZ + margin, -b.MinY + margin) };
            ViewSection longitudinal = ViewSection.CreateSection(doc, types.SectionType.Id, longBox);
            string mark = column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string label = string.IsNullOrWhiteSpace(mark) ? "C" + column.Id.Value : mark.Trim();
            cross.Name = UniqueViewName(doc, "KSTR COL MCN " + label);
            longitudinal.Name = UniqueViewName(doc, "KSTR COL MCD " + label);
            foreach (ViewSection view in new[] { cross, longitudinal })
            {
                view.DetailLevel = ViewDetailLevel.Fine; view.Scale = 20;
                view.CropBoxActive = true; view.CropBoxVisible = false;
            }
            doc.Regenerate();
            ViewSheet sheet = ViewSheet.Create(doc, types.TitleBlock.Id);
            sheet.SheetNumber = UniqueSheetNumber(doc, "KC-" + Sanitize(mark, column.Id.Value.ToString(CultureInfo.InvariantCulture)));
            sheet.Name = "Bản vẽ cột " + label;
            doc.Regenerate();
            BoundingBoxUV outline = sheet.Outline;
            double width = outline.Max.U - outline.Min.U, yCenter = (outline.Max.V + outline.Min.V) / 2;
            var vps = new List<Viewport>
            {
                Viewport.Create(doc, sheet.Id, cross.Id, new XYZ(outline.Min.U + width * .28, yCenter, 0)),
                Viewport.Create(doc, sheet.Id, longitudinal.Id, new XYZ(outline.Min.U + width * .72, yCenter, 0))
            };
            SDK_HD.KStruct.Core.Layout.TightSheetPacker.PackViewports(doc, sheet, vps);
            Entity entity = new Entity(GetSchema());
            entity.Set(GetSchema().GetField("ColumnUniqueId"), column.UniqueId);
            sheet.SetEntity(entity);
        }

        private static Bounds ReadBounds(FamilyInstance column, IList<Rebar> bars, XYZ origin, XYZ x, XYZ y)
        {
            var result = new Bounds();
            foreach (Element element in new[] { (Element)column }.Concat(bars))
            {
                BoundingBoxXYZ box = element.get_BoundingBox(null);
                if (box == null) continue;
                for (int a = 0; a < 2; a++) for (int c = 0; c < 2; c++) for (int d = 0; d < 2; d++)
                {
                    XYZ p = box.Transform.OfPoint(new XYZ(a == 0 ? box.Min.X : box.Max.X,
                        c == 0 ? box.Min.Y : box.Max.Y, d == 0 ? box.Min.Z : box.Max.Z));
                    XYZ rel = p - origin;
                    double px = rel.DotProduct(x), py = rel.DotProduct(y);
                    result.MinX = Math.Min(result.MinX, px); result.MaxX = Math.Max(result.MaxX, px);
                    result.MinY = Math.Min(result.MinY, py); result.MaxY = Math.Max(result.MaxY, py);
                    result.MinZ = Math.Min(result.MinZ, p.Z); result.MaxZ = Math.Max(result.MaxZ, p.Z);
                }
            }
            if (result.MinX == double.MaxValue || result.MaxZ - result.MinZ <= 1e-6)
                throw new InvalidOperationException("Không đọc được phạm vi cột và Rebar.");
            return result;
        }

        private static List<ViewSheet> FindSheets(Document doc, string uniqueId) =>
            new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(sheet =>
            {
                try
                {
                    Entity e = sheet.GetEntity(GetSchema());
                    return e.IsValid() && e.Get<string>(GetSchema().GetField("ColumnUniqueId")) == uniqueId;
                }
                catch { return false; }
            }).ToList();

        private static void DeleteOld(Document doc, IList<ViewSheet> sheets)
        {
            foreach (ViewSheet sheet in sheets)
            {
                List<ElementId> views = sheet.GetAllPlacedViews().ToList();
                doc.Delete(sheet.Id);
                foreach (ElementId id in views) if (doc.GetElement(id) != null) doc.Delete(id);
            }
        }

        private static Schema GetSchema()
        {
            Schema schema = Schema.Lookup(SchemaId);
            if (schema != null) return schema;
            var builder = new SchemaBuilder(SchemaId);
            builder.SetSchemaName("KStructIndependentColumnDrawing");
            builder.SetReadAccessLevel(AccessLevel.Public); builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("ColumnUniqueId", typeof(string));
            return builder.Finish();
        }

        private static DrawingTypes ChooseTypes(IntPtr owner, Document doc)
        {
            List<FamilySymbol> titleBlocks = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>().OrderBy(t => t.FamilyName + " : " + t.Name).ToList();
            List<ViewFamilyType> sections = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>().Where(t => t.ViewFamily == ViewFamily.Section).OrderBy(t => t.Name).ToList();
            if (titleBlocks.Count == 0) throw new InvalidOperationException("Project chưa nạp Title Block.");
            if (sections.Count == 0) throw new InvalidOperationException("Project chưa có Section View Family Type.");
            var window = new Window { Title = "Thiết lập bản vẽ cột", Width = 440, Height = 190,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.ToolWindow, ShowInTaskbar = false };
            var root = new StackPanel { Margin = new Thickness(12) };
            root.Children.Add(new TextBlock { Text = "Khung tên:" });
            var title = new System.Windows.Controls.ComboBox { ItemsSource = titleBlocks, DisplayMemberPath = "Name", SelectedIndex = 0, Margin = new Thickness(0, 3, 0, 7) };
            root.Children.Add(title); root.Children.Add(new TextBlock { Text = "Loại mặt cắt:" });
            var section = new System.Windows.Controls.ComboBox { ItemsSource = sections, DisplayMemberPath = "Name", SelectedIndex = 0, Margin = new Thickness(0, 3, 0, 9) };
            root.Children.Add(section);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = new Button { Content = "Tiếp tục", Width = 82, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Hủy", Width = 72, IsCancel = true };
            ok.Click += (s, e) => window.DialogResult = true;
            buttons.Children.Add(ok); buttons.Children.Add(cancel); root.Children.Add(buttons);
            window.Content = root; new WindowInteropHelper(window).Owner = owner;
            if (window.ShowDialog() != true) return null;
            return new DrawingTypes { TitleBlock = title.SelectedItem as FamilySymbol, SectionType = section.SelectedItem as ViewFamilyType };
        }

        private static string UniqueViewName(Document doc, string baseName)
        {
            var names = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(baseName)) return baseName;
            for (int i = 2; ; i++) if (!names.Contains(baseName + " (" + i + ")")) return baseName + " (" + i + ")";
        }
        private static string UniqueSheetNumber(Document doc, string baseNumber)
        {
            var numbers = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);
            if (!numbers.Contains(baseNumber)) return baseNumber;
            for (int i = 2; ; i++) if (!numbers.Contains(baseNumber + "-" + i)) return baseNumber + "-" + i;
        }
        private static string Sanitize(string value, string fallback)
        {
            string source = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
            string clean = new string(source.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '-').ToArray()).Trim('-');
            return string.IsNullOrWhiteSpace(clean) ? fallback : clean;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Annotation = SDK_HD.KStruct.NativeDocumentation.PileDimTagLayout.Annotation;
using Pile = SDK_HD.KStruct.NativeDocumentation.PileDimTagLayout.Pile;
using Line = System.Windows.Shapes.Line;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace SDK_HD.KStruct.NativeDocumentation
{
    public partial class PileDimTagWindow : Window
    {
        private sealed class Snapshot
        {
            internal List<Annotation> Items;
            internal Pile[][] Groups;
            internal KeyValuePair<ElementId, string>[] Marks;
        }

        private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(226, 232, 240));
        private static readonly Brush Teal = new SolidColorBrush(Color.FromRgb(56, 189, 248));
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        private readonly Stack<Snapshot> history = new Stack<Snapshot>();
        private readonly PileDimTagLayout layout;
        private Annotation selection;
        private Point dragOrigin;
        private Vector originalOffset;
        private bool dragging;
        private bool dragRecorded;
        private bool settingsChanged;
        private double? horizontalGuide;
        private double? verticalGuide;
        private double scale = 1;
        private double fitScale = 1;
        private Point center;

        internal PileDimTagWindow(PileDimTagLayout layout, string viewName, int viewScale,
            IList<DimensionType> dimensions, IList<FamilySymbol> tags, int previousCount, bool allPiles)
        {
            InitializeComponent();
            this.layout = layout;
            ViewInfo.Text = $"{viewName}  ·  1:{viewScale}  ·  {(allPiles ? "Cọc trong mặt bằng" : "Cọc được chọn")}";
            PileDimTypes.ItemsSource = GridDimTypes.ItemsSource = dimensions;
            PileDimTypes.SelectedIndex = GridDimTypes.SelectedIndex = 0;
            TagTypesBox.ItemsSource = tags;
            TagTypesBox.SelectedIndex = 0;
            Replace.IsEnabled = previousCount > 0;
            ReplaceLabel.Text = $"Thay {previousCount} Dim/Tag do KStruct tạo trong phạm vi này";
            PreviewKeyDown += HandleShortcuts;
            Arrange();
            foreach (var field in new[] { ClusterFactor, Gap, Step, Prefix, StartNumber })
                field.TextChanged += (sender, args) => RequireArrange();
            foreach (var check in new[] { Avoid, GridDims })
            {
                check.Checked += (sender, args) => RequireArrange();
                check.Unchecked += (sender, args) => RequireArrange();
            }
            NumberOrder.SelectionChanged += (sender, args) => RequireArrange();
        }

        internal DimensionType PileDimensionType => PileDimTypes.SelectedItem as DimensionType;
        internal DimensionType GridDimensionType => GridDimTypes.SelectedItem as DimensionType;
        internal FamilySymbol TagType => TagTypesBox.SelectedItem as FamilySymbol;
        internal bool WriteMarks => WriteMark.IsChecked == true;
        internal bool ReplacePrevious => Replace.IsEnabled && Replace.IsChecked == true;

        private void ArrangeClick(object sender, RoutedEventArgs e) => Arrange();

        private void Arrange()
        {
            if (!Positive(ClusterFactor.Text, out double multiplier) || !Positive(Gap.Text, out double gap) ||
                !Positive(Step.Text, out double step) || !int.TryParse(StartNumber.Text, out int start) || start < 0 ||
                start > int.MaxValue - layout.Piles.Count)
            {
                Status.Text = "Nhập ngưỡng, khoảng cách và bước dời lớn hơn 0; số bắt đầu phải là số nguyên không âm.";
                return;
            }
            if (layout.Items.Count > 0) Remember();
            layout.Arrange(multiplier, PileDimTagLayout.Millimetres(gap), PileDimTagLayout.Millimetres(step),
                NumberOrder.SelectedIndex == 1, Avoid.IsChecked == true, GridDims.IsChecked == true, Prefix.Text.Trim(), start);
            ClusterHint.Text = $"Kích thước điển hình ≈ {PileDimTagLayout.InMillimetres(layout.TypicalSize)} mm; xếp lại để cập nhật.";
            selection = null;
            settingsChanged = false;
            Fit();
        }

        private void RequireArrange()
        {
            settingsChanged = true;
            Status.Text = "Thiết lập đã thay đổi. Bấm Xếp lại để cập nhật bản xem trước.";
        }

        private static bool Positive(string value, out double number)
            => (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out number) ||
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) &&
                number > 0 && number <= 1000000;

        private void ApplyClick(object sender, RoutedEventArgs e)
        {
            if (settingsChanged)
            {
                RequireArrange();
                return;
            }
            if ((!WriteMarks && layout.Items.Count == 0) ||
                (layout.Items.Any(i => i.IsTag) && TagType == null) ||
                (layout.Items.Any(i => !i.IsTag && i.GridSide == 0) && PileDimensionType == null) ||
                (layout.Items.Any(i => i.GridSide != 0) && GridDimensionType == null))
            {
                Status.Text = "Cần ít nhất một mục để áp dụng và các kiểu Dim/Tag tương ứng đã nạp trong dự án.";
                return;
            }
            DialogResult = true;
        }

        private void DisplayChanged(object sender, RoutedEventArgs e) => Draw();
        private void WriteMarkChanged(object sender, RoutedEventArgs e) => Draw();
        private void SceneResized(object sender, SizeChangedEventArgs e) => Fit();
        private void FitClick(object sender, RoutedEventArgs e) => Fit();
        private void FlipClick(object sender, RoutedEventArgs e) => Flip();
        private void DeleteClick(object sender, RoutedEventArgs e) => Delete();
        private void UndoClick(object sender, RoutedEventArgs e) => Undo();

        private void Fit()
        {
            if (layout == null || Scene.ActualWidth < 80 || Scene.ActualHeight < 80) return;
            var bounds = Rect.Empty;
            foreach (var pile in layout.Piles) bounds.Union(pile.Bounds);
            foreach (var axis in layout.Axes) { bounds.Union(axis.Start); bounds.Union(axis.End); }
            foreach (var item in layout.Items)
            {
                if (item.IsTag) bounds.Union(item.Anchor + item.Offset);
                else foreach (Point point in item.Witnesses) bounds.Union(point + item.Offset);
            }
            center = new Point(bounds.X + bounds.Width * 0.5, bounds.Y + bounds.Height * 0.5);
            fitScale = scale = Math.Min((Scene.ActualWidth - 72) / Math.Max(bounds.Width, 0.01),
                (Scene.ActualHeight - 72) / Math.Max(bounds.Height, 0.01));
            Draw();
        }

        private void ZoomScene(object sender, MouseWheelEventArgs e)
        {
            if (dragging || scale <= 0) return;
            Point pointer = e.GetPosition(Scene);
            var delta = new Vector(pointer.X - Scene.ActualWidth / 2, Scene.ActualHeight / 2 - pointer.Y);
            double next = Math.Max(fitScale * 0.5, Math.Min(fitScale * 10, scale * Math.Pow(1.2, e.Delta / 120.0)));
            center += delta * (1 / scale - 1 / next);
            scale = next;
            Draw();
            e.Handled = true;
        }

        private Point Screen(Point p) => new Point(Scene.ActualWidth / 2 + (p.X - center.X) * scale,
            Scene.ActualHeight / 2 - (p.Y - center.Y) * scale);

        private void Draw()
        {
            if (layout == null || Scene.ActualWidth < 80 || Scene.ActualHeight < 80) return;
            Scene.Children.Clear();
            foreach (var axis in layout.Axes)
            {
                var start = Screen(axis.Start);
                var end = Screen(axis.End);
                Stroke(start, end, Brushes.SlateGray, null, dashed: true);
                Label(start, axis.Element.Name, Ink, null);
                Label(end, axis.Element.Name, Ink, null);
            }
            if (ShowGroups.IsChecked == true)
            {
                foreach (var group in layout.Groups)
                {
                    var bounds = Rect.Empty;
                    foreach (var pile in group) bounds.Union(pile.Bounds);
                    Outline(bounds, Accent, 5, dashed: true);
                }
            }
            foreach (var pile in layout.Piles) Outline(pile.Bounds, Ink, 0, dashed: false);

            foreach (var item in layout.Items)
            {
                Brush color = item == selection ? Accent : Teal;
                if (item.IsTag)
                {
                    string text = WriteMarks ? layout.Marks[item.TagTarget.Element.Id] : item.TagTarget.Mark;
                    Label(Screen(item.Anchor + item.Offset), string.IsNullOrWhiteSpace(text) ? "Tag" : text, color, item);
                    continue;
                }
                Point[] points = item.Witnesses.Select(p => Screen(p + item.Offset)).ToArray();
                Stroke(points.First(), points.Last(), color, item);
                for (int i = 0; i < points.Length; i++)
                {
                    Vector tick = new Vector(-item.Normal.X, item.Normal.Y) * 5;
                    Stroke(Screen(item.ReferencePoints[i]), points[i], Brushes.LightSlateGray, null, dashed: true);
                    Stroke(points[i] - tick, points[i] + tick, color, item);
                    if (i == 0) continue;
                    string length = PileDimTagLayout.InMillimetres((item.Witnesses[i] - item.Witnesses[i - 1]).Length);
                    Point midpoint = points[i - 1] + (points[i] - points[i - 1]) * 0.5;
                    Label(midpoint + tick * 2, length, color, item);
                }
            }
            if (horizontalGuide.HasValue)
            {
                double y = Screen(new Point(0, horizontalGuide.Value)).Y;
                Stroke(new Point(0, y), new Point(Scene.ActualWidth, y), Teal, null, dashed: true);
            }
            if (verticalGuide.HasValue)
            {
                double x = Screen(new Point(verticalGuide.Value, 0)).X;
                Stroke(new Point(x, 0), new Point(x, Scene.ActualHeight), Teal, null, dashed: true);
            }
            int tags = layout.Items.Count(i => i.IsTag);
            Status.Text = $"{layout.Piles.Count} cọc · {layout.Groups.Count} cụm · {layout.Items.Count - tags} Dim · {tags} Tag";
            Status.Text += selection == null ? "   |   Kéo Dim/Tag; giữ Alt để bỏ căn hàng."
                : selection.IsTag ? $"   |   Tag cọc {selection.TagTarget.Element.Id.Value}" : "   |   Đang chọn Dim";
            if (settingsChanged) RequireArrange();
        }

        private void Stroke(Point a, Point b, Brush color, Annotation item, bool dashed = false)
        {
            if (item != null)
                Scene.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = Brushes.Transparent,
                    StrokeThickness = 10, Tag = item });
            var line = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = color,
                StrokeThickness = 1, IsHitTestVisible = false };
            if (dashed) line.StrokeDashArray = new DoubleCollection { 4, 3 };
            Scene.Children.Add(line);
        }

        private void Outline(Rect world, Brush color, double padding, bool dashed)
        {
            Point topLeft = Screen(new Point(world.Left, world.Bottom));
            var rect = new Rectangle { Width = world.Width * scale + 2 * padding, Height = world.Height * scale + 2 * padding,
                Stroke = color, StrokeThickness = 1, IsHitTestVisible = false };
            if (dashed) rect.StrokeDashArray = new DoubleCollection { 3, 3 };
            else rect.Fill = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            Canvas.SetLeft(rect, topLeft.X - padding);
            Canvas.SetTop(rect, topLeft.Y - padding);
            Scene.Children.Add(rect);
        }

        private void Label(Point point, string caption, Brush color, Annotation item)
        {
            var text = new TextBlock { Text = caption, Foreground = color, Background = new SolidColorBrush(Color.FromRgb(19, 28, 46)), FontSize = 11,
                Padding = new Thickness(3, 1, 3, 1), Tag = item, IsHitTestVisible = item != null };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(text, point.X - text.DesiredSize.Width / 2);
            Canvas.SetTop(text, point.Y - text.DesiredSize.Height / 2);
            Scene.Children.Add(text);
        }

        private void BeginDrag(object sender, MouseButtonEventArgs e)
        {
            Keyboard.ClearFocus();
            selection = (e.OriginalSource as FrameworkElement)?.Tag as Annotation;
            if (selection != null)
            {
                dragOrigin = e.GetPosition(Scene);
                originalOffset = selection.Offset;
                dragRecorded = false;
                dragging = Scene.CaptureMouse();
            }
            Draw();
        }

        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (!dragging || selection == null || e.LeftButton != MouseButtonState.Pressed) return;
            Vector pixels = e.GetPosition(Scene) - dragOrigin;
            if (!dragRecorded)
            {
                if (pixels.Length < 3) return;
                Remember();
                dragRecorded = true;
            }

            Vector shift = new Vector(pixels.X / scale, -pixels.Y / scale);
            horizontalGuide = verticalGuide = null;
            bool snap = Snap.IsChecked == true && (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
            if (selection.IsTag)
            {
                var desired = selection.Anchor + originalOffset + shift;
                var others = layout.Items.Where(i => i.IsTag && i != selection).Select(i => i.Anchor + i.Offset).ToArray();
                horizontalGuide = snap ? Nearest(desired.Y, others.Select(p => p.Y)) : null;
                verticalGuide = snap ? Nearest(desired.X, others.Select(p => p.X)) : null;
                selection.Offset = new Point(verticalGuide ?? desired.X, horizontalGuide ?? desired.Y) - selection.Anchor;
            }
            else
            {
                Vector normal = selection.Normal;
                double desired = (originalOffset + shift) * normal;
                double origin = (selection.Anchor - new Point()) * normal;
                var others = layout.Items.Where(i => !i.IsTag && i != selection &&
                    Math.Abs(Vector.CrossProduct(i.Direction, selection.Direction)) < 0.001)
                    .Select(i => (i.Anchor + i.Offset - new Point()) * normal);
                double? aligned = snap ? Nearest(origin + desired, others) : null;
                if (aligned.HasValue && Math.Abs(normal.X) > 0.999) verticalGuide = aligned.Value / normal.X;
                if (aligned.HasValue && Math.Abs(normal.Y) > 0.999) horizontalGuide = aligned.Value / normal.Y;
                selection.Offset = normal * (aligned.HasValue ? aligned.Value - origin : desired);
            }
            Draw();
        }

        private double? Nearest(double value, IEnumerable<double> candidates) => candidates
            .Where(x => Math.Abs(x - value) * scale <= 8).OrderBy(x => Math.Abs(x - value)).Cast<double?>().FirstOrDefault();

        private void EndDrag(object sender, MouseButtonEventArgs e) => Scene.ReleaseMouseCapture();

        private void SceneLostMouseCapture(object sender, MouseEventArgs e)
        {
            dragging = false;
            horizontalGuide = verticalGuide = null;
            Draw();
        }

        private void HandleShortcuts(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBoxItem || Keyboard.FocusedElement is ComboBox) return;
            if (e.Key == Key.Space && selection != null) Flip();
            else if (e.Key == Key.Delete && selection != null) Delete();
            else if (e.Key == Key.F) Fit();
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Undo();
            else return;
            e.Handled = true;
        }

        private void Remember() => history.Push(new Snapshot
        {
            Items = layout.Items.Select(i => i.Copy()).ToList(), Groups = layout.Groups.ToArray(), Marks = layout.Marks.ToArray()
        });

        private void Flip()
        {
            if (selection == null) return;
            Remember();
            selection.Offset = -selection.Offset;
            if (selection.GridSide != 0)
            {
                var flipped = layout.Items.FirstOrDefault(i => i != selection && i.GridSide == -selection.GridSide &&
                    i.References.SequenceEqual(selection.References));
                if (flipped != null)
                {
                    flipped.Offset = -flipped.Offset;
                    flipped.GridSide = -flipped.GridSide;
                }
                selection.GridSide = -selection.GridSide;
            }
            Draw();
        }

        private void Delete()
        {
            if (selection == null) return;
            Remember();
            layout.Items.Remove(selection);
            selection = null;
            Draw();
        }

        private void Undo()
        {
            if (history.Count == 0) return;
            var previous = history.Pop();
            layout.Items = previous.Items;
            layout.Groups.Clear();
            layout.Groups.AddRange(previous.Groups);
            layout.Marks.Clear();
            foreach (var mark in previous.Marks) layout.Marks.Add(mark.Key, mark.Value);
            selection = null;
            Draw();
        }
    }
}

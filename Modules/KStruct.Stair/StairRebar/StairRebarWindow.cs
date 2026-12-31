using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairBarTypeChoice
    {
        public RebarBarType Type { get; }
        public double DiameterMm { get; }
        public string Label { get; }

        public StairBarTypeChoice(RebarBarType type, double diameterMm)
        {
            Type = type;
            DiameterMm = diameterMm;
            Label = $"{type.Name} (Ø{diameterMm:0.##})";
        }

        public override string ToString() => Label;
    }

    public sealed class StairDialogResult
    {
        public bool ApplyAllFlights { get; set; }
        public int SelectedFlightIndex { get; set; }
        public StairRebarOptions Options { get; set; }
        public RebarBarType MainBarType { get; set; }
        public RebarBarType TopHatBarType { get; set; }
        public RebarBarType DistBarType { get; set; }
        public RebarBarType StepBarType { get; set; }
        public bool CreateDetailSections { get; set; }
    }

    /// <summary>
    /// Giao diện Âm bản hiện đại (#0B1120) có khung Review mô phỏng mặt cắt dọc cầu thang & nút cổ thang chữ X.
    /// </summary>
    public sealed class StairRebarWindow : Window
    {
        private readonly IReadOnlyList<StairFlightGeometry> _flights;
        private readonly IReadOnlyList<StairBarTypeChoice> _barTypes;
        private readonly string _hostName;
        private readonly string _extractionNote;

        private bool _isDarkMode = true;

        private ComboBox _cbShapePreset;
        private ComboBox _cbFlight;
        private CheckBox _chkAllFlights;
        private ComboBox _cbMainType;
        private TextBox _txtMainSpacing;
        private ComboBox _cbTopMode;
        private ComboBox _cbTopType;
        private TextBox _txtTopSpacing;
        private ComboBox _cbDistType;
        private TextBox _txtDistSpacing;
        private TextBox _txtCoverBot;
        private TextBox _txtCoverTop;
        private TextBox _txtCoverSide;
        private TextBox _txtAnchorMult;
        private CheckBox _chkStepBars;
        private CheckBox _chkCreateDetailSection;
        private TextBlock _lblFlightInfo;
        private Canvas _previewCanvas;
        private TextBlock _lblPreviewLegend;
        private Button _btnThemeToggle;

        private Grid _rootGrid;
        private Border _leftCard;
        private Border _rightCard;

        private double _yawDeg = -38.0;
        private double _pitchDeg = 24.0;
        private double _zoomFactor = 1.0;
        private bool _isDragging;
        private Point _lastDragPos;

        public StairDialogResult DialogOutput { get; private set; }

        public StairRebarWindow(
            IntPtr ownerHwnd,
            string hostName,
            string extractionNote,
            IReadOnlyList<StairFlightGeometry> flights,
            IReadOnlyList<StairBarTypeChoice> barTypes)
        {
            _hostName = hostName;
            _extractionNote = extractionNote;
            _flights = flights;
            _barTypes = barTypes;

            Title = "KStruct - Cốt thép Cầu thang 3D (TCVN)";
            Width = 1040;
            Height = 680;
            MinWidth = 920;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            new WindowInteropHelper(this).Owner = ownerHwnd;

            BuildUi();
            ApplyTheme();
            RefreshPreview();
        }

        private void BuildUi()
        {
            _rootGrid = new Grid { Margin = new Thickness(14) };
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            var headerPanel = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = $"BỐ TRÍ CỐT THÉP CẦU THANG — {_hostName}",
                FontSize = 15,
                FontWeight = FontWeights.Bold
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(_extractionNote)
                    ? $"Nhận diện {_flights.Count} vế thang từ Solid 3D. Tự động tách thanh neo chéo chữ X tại góc lõm cổ thang."
                    : _extractionNote,
                FontSize = 11.5,
                Opacity = 0.8,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            DockPanel.SetDock(titleStack, Dock.Left);
            headerPanel.Children.Add(titleStack);

            _btnThemeToggle = new Button
            {
                Content = "☀ Sáng / Âm bản",
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            _btnThemeToggle.Click += (s, e) => { _isDarkMode = !_isDarkMode; ApplyTheme(); RefreshPreview(); };
            DockPanel.SetDock(_btnThemeToggle, Dock.Right);
            headerPanel.Children.Add(_btnThemeToggle);

            Grid.SetRow(headerPanel, 0);
            _rootGrid.Children.Add(headerPanel);

            // Body 2 columns
            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(370) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Card: Inputs
            _leftCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var form = new StackPanel();

            _cbShapePreset = new ComboBox { Margin = new Thickness(0, 3, 0, 6), Height = 26 };
            _cbShapePreset.Items.Add("Tự động nhận diện từ Solid 3D");
            _cbShapePreset.Items.Add("1 vế thẳng (có chiếu tới & chiếu nghỉ)");
            _cbShapePreset.Items.Add("2 vế chữ U (chiếu nghỉ chung)");
            _cbShapePreset.Items.Add("2 vế chữ L (quay góc 90°)");
            _cbShapePreset.Items.Add("3 vế chữ U (có bản đứng chuyển tiếp)");
            _cbShapePreset.Items.Add("1 vế không chiếu nghỉ (tựa dầm 2 đầu)");
            _cbShapePreset.SelectedIndex = (int)SuggestShapePreset(_flights);
            _cbShapePreset.SelectionChanged += (s, e) => RefreshPreview();
            AddLabeled(form, "Loại hình dạng cầu thang:", _cbShapePreset);

            _cbFlight = new ComboBox { Margin = new Thickness(0, 3, 0, 6), Height = 26 };
            foreach (var f in _flights)
                _cbFlight.Items.Add($"Vế {f.FlightIndex} — L={f.HorizontalRunLengthMm:0}mm, H={f.RiseHeightMm:0}mm, hb={f.WaistThicknessMm:0}mm");
            if (_flights.Count > 0)
            {
                _cbFlight.SelectedIndex = 0;
            }
            else
            {
                _cbFlight.Items.Add("Chưa chọn cầu thang (sẽ chọn trên mô hình sau)");
                _cbFlight.SelectedIndex = 0;
                _cbFlight.IsEnabled = false;
            }
            _cbFlight.SelectionChanged += (s, e) => RefreshPreview();
            AddLabeled(form, "Chọn vế thang xem & cấu hình:", _cbFlight);

            _chkAllFlights = new CheckBox
            {
                Content = _flights.Count > 0
                    ? $"Áp dụng đồng bộ cho cả {_flights.Count} vế thang"
                    : "Áp dụng đồng bộ cho tất cả vế thang",
                IsChecked = true,
                Margin = new Thickness(0, 2, 0, 8)
            };
            form.Children.Add(_chkAllFlights);

            _lblFlightInfo = new TextBlock { FontSize = 11, Opacity = 0.85, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            form.Children.Add(_lblFlightInfo);

            // Thép dọc đáy
            _cbMainType = CreateBarCombo(12.0);
            _txtMainSpacing = CreateNumericBox("150");
            AddTwoCol(form, "Thép dọc đáy (chủ lực):", _cbMainType, "a (mm):", _txtMainSpacing);

            // Thép lớp trên
            _cbTopMode = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6) };
            _cbTopMode.Items.Add("Thép mũ gối L/4 (chuẩn nhà phố)");
            _cbTopMode.Items.Add("Lưới 2 lớp chạy suốt vế");
            _cbTopMode.SelectedIndex = 0;
            _cbTopMode.SelectionChanged += (s, e) => RefreshPreview();
            AddLabeled(form, "Chế độ thép lớp trên:", _cbTopMode);

            _cbTopType = CreateBarCombo(10.0);
            _txtTopSpacing = CreateNumericBox("150");
            AddTwoCol(form, "Đường kính thép trên/mũ:", _cbTopType, "a (mm):", _txtTopSpacing);

            // Thép phân bố
            _cbDistType = CreateBarCombo(8.0);
            _txtDistSpacing = CreateNumericBox("200");
            AddTwoCol(form, "Thép phân bố ngang:", _cbDistType, "a (mm):", _txtDistSpacing);

            // Cover & Neo
            var covGrid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            for (int i = 0; i < 4; i++) covGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _txtCoverBot = CreateNumericBox("20");
            _txtCoverTop = CreateNumericBox("20");
            _txtCoverSide = CreateNumericBox("25");
            _txtAnchorMult = CreateNumericBox("40");
            AddMiniCol(covGrid, 0, "C.đáy", _txtCoverBot);
            AddMiniCol(covGrid, 1, "C.trên", _txtCoverTop);
            AddMiniCol(covGrid, 2, "C.biên", _txtCoverSide);
            AddMiniCol(covGrid, 3, "Neo (×d)", _txtAnchorMult);
            form.Children.Add(covGrid);

            _chkStepBars = new CheckBox
            {
                Content = "Thêm thép cấu tạo mũi bậc (khi đổ bậc BTCT)",
                IsChecked = false,
                Margin = new Thickness(0, 2, 0, 4)
            };
            _chkStepBars.Checked += (s, e) => RefreshPreview();
            _chkStepBars.Unchecked += (s, e) => RefreshPreview();
            form.Children.Add(_chkStepBars);

            _chkCreateDetailSection = new CheckBox
            {
                Content = "Tự động tạo Mặt cắt Chi tiết (BS-17-MC-Thang Bộ + Dim/Tag)",
                IsChecked = true,
                Margin = new Thickness(0, 4, 0, 4)
            };
            form.Children.Add(_chkCreateDetailSection);

            scroll.Content = form;
            _leftCard.Child = scroll;
            Grid.SetColumn(_leftCard, 0);
            bodyGrid.Children.Add(_leftCard);

            // Right Card: 3D Preview Simulation
            _rightCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var rightDock = new DockPanel();
            var previewHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var previewHeader = new TextBlock
            {
                Text = "REVIEW MÔ PHỎNG REVIT 3D — KÉO CHUỘT ĐỂ XOAY • CUỘN ĐỂ ZOOM",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(previewHeader, Dock.Left);
            previewHeaderDock.Children.Add(previewHeader);

            var viewBtnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Action<string, double, double> addViewBtn = (caption, yaw, pitch) =>
            {
                var b = new Button
                {
                    Content = caption,
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(4, 0, 0, 0),
                    FontSize = 11,
                    Cursor = Cursors.Hand
                };
                b.Click += (s, e) => { _yawDeg = yaw; _pitchDeg = pitch; _zoomFactor = 1.0; RefreshPreview(); };
                viewBtnPanel.Children.Add(b);
            };
            addViewBtn("3D", -38.0, 24.0);
            addViewBtn("Mặt cắt", 0.0, 0.0);
            addViewBtn("Mặt bằng", 0.0, 89.0);
            DockPanel.SetDock(viewBtnPanel, Dock.Right);
            previewHeaderDock.Children.Add(viewBtnPanel);

            DockPanel.SetDock(previewHeaderDock, Dock.Top);
            rightDock.Children.Add(previewHeaderDock);

            _lblPreviewLegend = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            DockPanel.SetDock(_lblPreviewLegend, Dock.Bottom);
            rightDock.Children.Add(_lblPreviewLegend);

            _previewCanvas = new Canvas { ClipToBounds = true, Cursor = Cursors.SizeAll };
            _previewCanvas.SizeChanged += (s, e) => RefreshPreview();
            _previewCanvas.MouseLeftButtonDown += (s, e) =>
            {
                _isDragging = true;
                _lastDragPos = e.GetPosition(_previewCanvas);
                _previewCanvas.CaptureMouse();
            };
            _previewCanvas.MouseLeftButtonUp += (s, e) =>
            {
                _isDragging = false;
                _previewCanvas.ReleaseMouseCapture();
            };
            _previewCanvas.MouseMove += (s, e) =>
            {
                if (!_isDragging) return;
                Point pos = e.GetPosition(_previewCanvas);
                _yawDeg += (pos.X - _lastDragPos.X) * 0.45;
                _pitchDeg = Math.Max(-89.0, Math.Min(89.0, _pitchDeg + (pos.Y - _lastDragPos.Y) * 0.45));
                _lastDragPos = pos;
                RefreshPreview();
            };
            _previewCanvas.MouseWheel += (s, e) =>
            {
                _zoomFactor = Math.Max(0.4, Math.Min(3.5, _zoomFactor * (e.Delta > 0 ? 1.12 : 0.89)));
                RefreshPreview();
            };
            rightDock.Children.Add(_previewCanvas);

            _rightCard.Child = rightDock;
            Grid.SetColumn(_rightCard, 2);
            bodyGrid.Children.Add(_rightCard);

            Grid.SetRow(bodyGrid, 1);
            _rootGrid.Children.Add(bodyGrid);

            // Footer buttons
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var btnCancel = new Button { Content = "Hủy", Width = 90, Height = 32, IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
            var btnOk = new Button
            {
                Content = _flights.Count > 0 ? "Tạo Cốt thép 3D" : "Chọn cầu thang & Tạo thép",
                Width = _flights.Count > 0 ? 140 : 185,
                Height = 32,
                IsDefault = true,
                FontWeight = FontWeights.Bold
            };
            btnOk.Click += OnSubmit;
            footer.Children.Add(btnCancel);
            footer.Children.Add(btnOk);

            Grid.SetRow(footer, 2);
            _rootGrid.Children.Add(footer);

            Content = _rootGrid;
        }

        private ComboBox CreateBarCombo(double preferMm)
        {
            var cb = new ComboBox { Height = 26, Margin = new Thickness(0, 2, 0, 6), ItemsSource = _barTypes };
            int idx = 0;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < _barTypes.Count; i++)
            {
                double diff = Math.Abs(_barTypes[i].DiameterMm - preferMm);
                if (diff < bestDiff) { bestDiff = diff; idx = i; }
            }
            if (_barTypes.Count > 0) cb.SelectedIndex = idx;
            cb.SelectionChanged += (s, e) => RefreshPreview();
            return cb;
        }

        private TextBox CreateNumericBox(string def)
        {
            var tb = new TextBox { Height = 26, Text = def, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(5, 0, 5, 0) };
            tb.TextChanged += (s, e) => RefreshPreview();
            return tb;
        }

        private static void AddLabeled(StackPanel parent, string label, UIElement ctrl)
        {
            parent.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 2) });
            parent.Children.Add(ctrl);
        }

        private static void AddTwoCol(StackPanel parent, string labelLeft, UIElement left, string labelRight, UIElement right)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

            var s1 = new StackPanel();
            s1.Children.Add(new TextBlock { Text = labelLeft, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 2) });
            s1.Children.Add(left);
            Grid.SetColumn(s1, 0);

            var s2 = new StackPanel();
            s2.Children.Add(new TextBlock { Text = labelRight, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 2) });
            s2.Children.Add(right);
            Grid.SetColumn(s2, 2);

            g.Children.Add(s1);
            g.Children.Add(s2);
            parent.Children.Add(g);
        }

        private static void AddMiniCol(Grid g, int col, string label, TextBox box)
        {
            var sp = new StackPanel { Margin = new Thickness(col > 0 ? 4 : 0, 0, 0, 0) };
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Margin = new Thickness(0, 0, 0, 2) });
            sp.Children.Add(box);
            Grid.SetColumn(sp, col);
            g.Children.Add(sp);
        }

        private void ApplyTheme()
        {
            var bg = BrushFrom(_isDarkMode ? "#0B1120" : "#F8FAFC");
            var card = BrushFrom(_isDarkMode ? "#131C2E" : "#FFFFFF");
            var border = BrushFrom(_isDarkMode ? "#24324D" : "#CBD5E1");
            var fg = BrushFrom(_isDarkMode ? "#F1F5F9" : "#0F172A");
            var canvasBg = BrushFrom(_isDarkMode ? "#090E1A" : "#F1F5F9");

            Background = bg;
            Foreground = fg;
            _leftCard.Background = card;
            _leftCard.BorderBrush = border;
            _rightCard.Background = card;
            _rightCard.BorderBrush = border;
            _previewCanvas.Background = canvasBg;
        }

        private static SolidColorBrush BrushFrom(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }

        private StairRebarOptions TryBuildOptions()
        {
            var mainChoice = _cbMainType?.SelectedItem as StairBarTypeChoice;
            var topChoice = _cbTopType?.SelectedItem as StairBarTypeChoice;
            var distChoice = _cbDistType?.SelectedItem as StairBarTypeChoice;

            return new StairRebarOptions
            {
                ShapePreset = GetSelectedShapePreset(),
                MainBarDiameterMm = mainChoice?.DiameterMm ?? 12.0,
                MainSpacingMm = ParsePos(_txtMainSpacing?.Text, 150.0),
                TopBarMode = _cbTopMode?.SelectedIndex == 1 ? StairTopBarMode.FullTopMesh : StairTopBarMode.TopHatLOver4,
                TopHatDiameterMm = topChoice?.DiameterMm ?? 10.0,
                TopHatSpacingMm = ParsePos(_txtTopSpacing?.Text, 150.0),
                DistBarDiameterMm = distChoice?.DiameterMm ?? 8.0,
                DistSpacingMm = ParsePos(_txtDistSpacing?.Text, 200.0),
                CoverBottomMm = ParsePos(_txtCoverBot?.Text, 20.0),
                CoverTopMm = ParsePos(_txtCoverTop?.Text, 20.0),
                CoverSideMm = ParsePos(_txtCoverSide?.Text, 25.0),
                AnchorageMultiplier = ParsePos(_txtAnchorMult?.Text, 40.0),
                IncludeStepBars = _chkStepBars?.IsChecked == true
            };
        }

        private static double ParsePos(string text, double fallback)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : fallback;
        }

        private StairShapePreset GetSelectedShapePreset()
        {
            int idx = _cbShapePreset?.SelectedIndex ?? 0;
            if (idx < 0 || idx > 5) return StairShapePreset.AutoDetect;
            return (StairShapePreset)idx;
        }

        private static StairShapePreset SuggestShapePreset(IReadOnlyList<StairFlightGeometry> flights)
        {
            if (flights == null || flights.Count == 0) return StairShapePreset.TwoFlightUStair;
            if (flights.Count >= 3) return StairShapePreset.ThreeFlightUStair;
            if (flights.Count == 2)
            {
                return flights[1].HasSharedStartLandingWithPrev
                    ? StairShapePreset.TwoFlightUStair
                    : StairShapePreset.TwoFlightLStair;
            }
            var f = flights[0];
            if (f.StartLandingLengthMm <= 0 && f.EndLandingLengthMm <= 0)
                return StairShapePreset.SingleFlightBeamSupported;
            return StairShapePreset.SingleFlightWithLandings;
        }

        private static List<StairFlightGeometry> BuildSampleFlightsForPreset(StairShapePreset preset)
        {
            var list = new List<StairFlightGeometry>();
            if (preset == StairShapePreset.TwoFlightUStair)
            {
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 1,
                    SoffitStartCenterMm = new Point3Mm(0, 500, 0),
                    SoffitEndCenterMm = new Point3Mm(2700, 500, 1800),
                    RunDir = new Vector3Mm(1, 0, 0),
                    WidthDir = new Vector3Mm(0, 1, 0),
                    SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                    SlopeAngleRad = Math.Atan2(1800, 2700),
                    WidthMm = 1000,
                    HorizontalRunLengthMm = 2700,
                    RiseHeightMm = 1800,
                    WaistThicknessMm = 120,
                    StartTopZMm = 140,
                    EndTopZMm = 1940,
                    EndLandingLengthMm = 1200,
                    EndLandingThicknessMm = 120,
                    EndLandingOffsetMinVMm = -500,
                    EndLandingOffsetMaxVMm = 1700,
                    HasEndBeam = true,
                    HasEndOuterBeam = true,
                    EndBeamWidthMm = 200,
                    EndBeamDepthMm = 350
                });
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 2,
                    SoffitStartCenterMm = new Point3Mm(2700, 1700, 1800),
                    SoffitEndCenterMm = new Point3Mm(0, 1700, 3600),
                    RunDir = new Vector3Mm(-1, 0, 0),
                    WidthDir = new Vector3Mm(0, -1, 0),
                    SlabUpNormal = new Vector3Mm(0.5547, 0, 0.8320),
                    SlopeAngleRad = Math.Atan2(1800, 2700),
                    WidthMm = 1000,
                    HorizontalRunLengthMm = 2700,
                    RiseHeightMm = 1800,
                    WaistThicknessMm = 120,
                    StartTopZMm = 1940,
                    EndTopZMm = 3740,
                    StartLandingLengthMm = 1200,
                    StartLandingThicknessMm = 120,
                    HasSharedStartLandingWithPrev = true,
                    EndLandingLengthMm = 1000,
                    EndLandingThicknessMm = 120,
                    HasStartBeam = true,
                    HasStartOuterBeam = true,
                    StartBeamWidthMm = 200,
                    StartBeamDepthMm = 350,
                    HasEndBeam = true,
                    EndBeamWidthMm = 200,
                    EndBeamDepthMm = 350
                });
                return list;
            }

            if (preset == StairShapePreset.TwoFlightLStair)
            {
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 1,
                    SoffitStartCenterMm = new Point3Mm(0, 500, 0),
                    SoffitEndCenterMm = new Point3Mm(2400, 500, 1600),
                    RunDir = new Vector3Mm(1, 0, 0),
                    WidthDir = new Vector3Mm(0, 1, 0),
                    SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                    SlopeAngleRad = Math.Atan2(1600, 2400),
                    WidthMm = 1000,
                    HorizontalRunLengthMm = 2400,
                    RiseHeightMm = 1600,
                    WaistThicknessMm = 120,
                    StartTopZMm = 140,
                    EndTopZMm = 1740,
                    EndLandingLengthMm = 1200,
                    EndLandingThicknessMm = 120,
                    HasEndBeam = true,
                    HasEndOuterBeam = true,
                    EndBeamWidthMm = 200,
                    EndBeamDepthMm = 350
                });
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 2,
                    SoffitStartCenterMm = new Point3Mm(3100, 1200, 1600),
                    SoffitEndCenterMm = new Point3Mm(3100, 3600, 3200),
                    RunDir = new Vector3Mm(0, 1, 0),
                    WidthDir = new Vector3Mm(-1, 0, 0),
                    SlabUpNormal = new Vector3Mm(0, -0.5547, 0.8320),
                    SlopeAngleRad = Math.Atan2(1600, 2400),
                    WidthMm = 1000,
                    HorizontalRunLengthMm = 2400,
                    RiseHeightMm = 1600,
                    WaistThicknessMm = 120,
                    StartTopZMm = 1740,
                    EndTopZMm = 3340,
                    StartLandingLengthMm = 1200,
                    StartLandingThicknessMm = 120,
                    EndLandingLengthMm = 1000,
                    EndLandingThicknessMm = 120
                });
                return list;
            }

            if (preset == StairShapePreset.ThreeFlightUStair)
            {
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 1,
                    SoffitStartCenterMm = new Point3Mm(475, 0, 0),
                    SoffitEndCenterMm = new Point3Mm(475, 1800, 1200),
                    RunDir = new Vector3Mm(0, 1, 0),
                    WidthDir = new Vector3Mm(-1, 0, 0),
                    SlabUpNormal = new Vector3Mm(0, -0.5547, 0.8320),
                    SlopeAngleRad = Math.Atan2(1200, 1800),
                    WidthMm = 950,
                    HorizontalRunLengthMm = 1800,
                    RiseHeightMm = 1200,
                    WaistThicknessMm = 120,
                    StartTopZMm = 140,
                    EndTopZMm = 1340,
                    EndLandingLengthMm = 1100,
                    EndLandingThicknessMm = 120
                });
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 2,
                    SoffitStartCenterMm = new Point3Mm(1070, 2425, 1490),
                    SoffitEndCenterMm = new Point3Mm(3130, 2425, 2890),
                    RunDir = new Vector3Mm(1, 0, 0),
                    WidthDir = new Vector3Mm(0, 1, 0),
                    SlabUpNormal = new Vector3Mm(-0.561, 0, 0.827),
                    SlopeAngleRad = Math.Atan2(1400, 2060),
                    WidthMm = 950,
                    HorizontalRunLengthMm = 2060,
                    RiseHeightMm = 1400,
                    WaistThicknessMm = 120,
                    StartTopZMm = 1340,
                    EndTopZMm = 3030,
                    StartLandingLengthMm = 1070,
                    StartLandingThicknessMm = 120,
                    EndLandingLengthMm = 1100,
                    EndLandingThicknessMm = 120
                });
                list.Add(new StairFlightGeometry
                {
                    FlightIndex = 3,
                    SoffitStartCenterMm = new Point3Mm(3775, 1800, 2910),
                    SoffitEndCenterMm = new Point3Mm(3775, 0, 4110),
                    RunDir = new Vector3Mm(0, -1, 0),
                    WidthDir = new Vector3Mm(1, 0, 0),
                    SlabUpNormal = new Vector3Mm(0, 0.5547, 0.8320),
                    SlopeAngleRad = Math.Atan2(1200, 1800),
                    WidthMm = 950,
                    HorizontalRunLengthMm = 1800,
                    RiseHeightMm = 1200,
                    WaistThicknessMm = 120,
                    StartTopZMm = 3030,
                    EndTopZMm = 4250,
                    StartLandingLengthMm = 1100,
                    StartLandingThicknessMm = 120
                });
                return list;
            }

            bool noLandings = preset == StairShapePreset.SingleFlightBeamSupported;
            bool hasStartLand = !noLandings && preset == StairShapePreset.SingleFlightWithLandings;
            bool hasEndLand = !noLandings;
            list.Add(new StairFlightGeometry
            {
                FlightIndex = 1,
                SoffitStartCenterMm = new Point3Mm(0, 500, 0),
                SoffitEndCenterMm = new Point3Mm(2700, 500, 1800),
                RunDir = new Vector3Mm(1, 0, 0),
                WidthDir = new Vector3Mm(0, 1, 0),
                SlabUpNormal = new Vector3Mm(-0.5547, 0, 0.8320),
                SlopeAngleRad = Math.Atan2(1800, 2700),
                WidthMm = 1000,
                HorizontalRunLengthMm = 2700,
                RiseHeightMm = 1800,
                WaistThicknessMm = 120,
                StartTopZMm = 140,
                EndTopZMm = 1940,
                StartLandingLengthMm = hasStartLand ? 1000 : 0,
                StartLandingThicknessMm = 120,
                HasStartBeam = true,
                HasStartOuterBeam = true,
                StartBeamWidthMm = 200,
                StartBeamDepthMm = 350,
                EndLandingLengthMm = hasEndLand ? 1200 : 0,
                EndLandingThicknessMm = 120,
                HasEndBeam = true,
                HasEndOuterBeam = true,
                EndBeamWidthMm = 200,
                EndBeamDepthMm = 350
            });
            return list;
        }

        private void RefreshPreview()
        {
            if (_previewCanvas == null) return;
            _previewCanvas.Children.Clear();

            var preset = GetSelectedShapePreset();
            var flights = _flights.Count > 0 ? _flights.ToList() : BuildSampleFlightsForPreset(preset);
            int selIdx = _flights.Count > 0 ? Math.Max(0, _cbFlight?.SelectedIndex ?? 0) : 0;
            var activeFlight = flights[selIdx];

            var opt = TryBuildOptions();
            var planner = new StairRebarPlanner();
            var plans = new List<StairFlightRebarPlan>();
            foreach (var f in flights)
                plans.Add(planner.BuildPlan(f, opt));
            for (int i = 0; i < flights.Count - 1; i++)
            {
                var tp = planner.BuildTransitionPlan(flights[i], flights[i + 1], opt);
                if (tp != null) plans.Add(tp);
            }

            _lblFlightInfo.Text = _flights.Count > 0
                ? $"Vế {activeFlight.FlightIndex}/{flights.Count}: L={activeFlight.HorizontalRunLengthMm:0}mm | H={activeFlight.RiseHeightMm:0}mm | hb={activeFlight.WaistThicknessMm:0}mm | B={activeFlight.WidthMm:0}mm | Chiếu nghỉ: {(activeFlight.EndLandingLengthMm > 0 ? activeFlight.EndLandingLengthMm.ToString("0") + "mm" : "Không")}"
                : $"Xem trước 3D mẫu ({_cbShapePreset?.SelectedItem}) — {flights.Count} vế. Bấm nút bên dưới để chọn cầu thang trong Revit.";

            double cw = _previewCanvas.ActualWidth;
            double ch = _previewCanvas.ActualHeight;
            if (cw < 100 || ch < 100) return;

            // Tính tâm 3D & phạm vi mô hình để căn giữa khung hình
            var concreteBoxes = new List<Point3Mm[]>();
            var allPointsForBounds = new List<Point3Mm>();
            foreach (var f in flights)
            {
                double dz = f.WaistThicknessMm / Math.Max(0.25, f.SlopeCos);
                double hw = 0.5 * f.WidthMm;
                var flightBox = new[]
                {
                    f.SoffitStartCenterMm - f.WidthDir * hw,
                    f.SoffitEndCenterMm - f.WidthDir * hw,
                    f.SoffitEndCenterMm + f.WidthDir * hw,
                    f.SoffitStartCenterMm + f.WidthDir * hw,
                    f.SoffitStartCenterMm - f.WidthDir * hw + new Vector3Mm(0, 0, dz),
                    f.SoffitEndCenterMm - f.WidthDir * hw + new Vector3Mm(0, 0, dz),
                    f.SoffitEndCenterMm + f.WidthDir * hw + new Vector3Mm(0, 0, dz),
                    f.SoffitStartCenterMm + f.WidthDir * hw + new Vector3Mm(0, 0, dz)
                };
                concreteBoxes.Add(flightBox);
                allPointsForBounds.AddRange(flightBox);

                if (f.StartLandingLengthMm > 50 && !f.HasSharedStartLandingWithPrev)
                {
                    double zTop = f.StartTopZMm;
                    double zBot = zTop - (f.StartLandingThicknessMm > 0 ? f.StartLandingThicknessMm : f.WaistThicknessMm);
                    var s0 = new Point3Mm(f.SoffitStartCenterMm.X, f.SoffitStartCenterMm.Y, zBot);
                    var s1 = s0 - f.RunDir * f.StartLandingLengthMm;
                    double vMin = f.StartLandingOffsetMaxVMm > f.StartLandingOffsetMinVMm ? f.StartLandingOffsetMinVMm : -hw;
                    double vMax = f.StartLandingOffsetMaxVMm > f.StartLandingOffsetMinVMm ? f.StartLandingOffsetMaxVMm : hw;
                    var landBox = MakeBoxCorners(s0, s1, f.WidthDir, vMin, vMax, zTop - zBot);
                    concreteBoxes.Add(landBox);
                    allPointsForBounds.AddRange(landBox);
                }

                if (f.EndLandingLengthMm > 50)
                {
                    double zTop = f.EndTopZMm;
                    double zBot = zTop - (f.EndLandingThicknessMm > 0 ? f.EndLandingThicknessMm : f.WaistThicknessMm);
                    var e0 = new Point3Mm(f.SoffitEndCenterMm.X, f.SoffitEndCenterMm.Y, zBot);
                    var e1 = e0 + f.RunDir * f.EndLandingLengthMm;
                    double vMin = f.EndLandingOffsetMaxVMm > f.EndLandingOffsetMinVMm ? f.EndLandingOffsetMinVMm : -hw;
                    double vMax = f.EndLandingOffsetMaxVMm > f.EndLandingOffsetMinVMm ? f.EndLandingOffsetMaxVMm : hw;
                    var landBox = MakeBoxCorners(e0, e1, f.WidthDir, vMin, vMax, zTop - zBot);
                    concreteBoxes.Add(landBox);
                    allPointsForBounds.AddRange(landBox);
                }
            }

            double minX = allPointsForBounds.Min(p => p.X), maxX = allPointsForBounds.Max(p => p.X);
            double minY = allPointsForBounds.Min(p => p.Y), maxY = allPointsForBounds.Max(p => p.Y);
            double minZ = allPointsForBounds.Min(p => p.Z), maxZ = allPointsForBounds.Max(p => p.Z);
            var center = new Point3Mm(0.5 * (minX + maxX), 0.5 * (minY + maxY), 0.5 * (minZ + maxZ));

            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;
            double cosY = Math.Cos(yaw), sinY = Math.Sin(yaw);
            double cosP = Math.Cos(pitch), sinP = Math.Sin(pitch);

            Func<Point3Mm, Point> proj = p =>
            {
                double dx = p.X - center.X;
                double dy = p.Y - center.Y;
                double dz = p.Z - center.Z;
                double rx = dx * cosY - dy * sinY;
                double ry = dx * sinY + dy * cosY;
                double sy = dz * cosP - ry * sinP;
                return new Point(rx, sy);
            };

            double span = Math.Max(1.0, Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY) + (maxZ - minZ) * (maxZ - minZ)));
            double scale = Math.Min(cw, ch) * 0.72 / span * _zoomFactor;
            Func<Point3Mm, Point> map = p =>
            {
                Point q = proj(p);
                return new Point(0.5 * cw + q.X * scale, 0.5 * ch - q.Y * scale);
            };

            // 1. Vẽ khối bê tông 3D (khung dây + mặt mờ)
            var concreteStroke = BrushFrom(_isDarkMode ? "#475569" : "#64748B");
            var concreteFill = new SolidColorBrush(Color.FromArgb((byte)(_isDarkMode ? 48 : 70), 100, 116, 139));
            int[,] edgePairs =
            {
                {0,1},{1,2},{2,3},{3,0},
                {4,5},{5,6},{6,7},{7,4},
                {0,4},{1,5},{2,6},{3,7}
            };
            foreach (var box in concreteBoxes)
            {
                var topFace = new Polygon { Fill = concreteFill, StrokeThickness = 0 };
                for (int k = 4; k < 8; k++) topFace.Points.Add(map(box[k]));
                _previewCanvas.Children.Add(topFace);

                for (int e = 0; e < 12; e++)
                {
                    Point a = map(box[edgePairs[e, 0]]);
                    Point b = map(box[edgePairs[e, 1]]);
                    _previewCanvas.Children.Add(new Line
                    {
                        X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y,
                        Stroke = concreteStroke, StrokeThickness = 1.0, Opacity = 0.75
                    });
                }
            }

            // 2. Vẽ toàn bộ các thanh thép 3D (rải theo DistributionNormal để thấy đủ lưới thép 3D)
            foreach (var p in plans)
            {
                foreach (var grp in p.Groups)
                {
                    if (grp.PointsMm == null || grp.PointsMm.Count < 2) continue;

                    Brush stroke = GetRebarStrokeBrush(grp.Role, out double thick);
                    int barCount = 1;
                    double step = 0;
                    if (grp.IsRebarSet && grp.DistributionLengthMm > 10.0 && grp.SpacingMm > 10.0 && grp.DistributionNormal.Length > 1e-6)
                    {
                        int actualCount = Math.Max(1, (int)Math.Floor(grp.DistributionLengthMm / grp.SpacingMm) + 1);
                        barCount = Math.Min(16, actualCount);
                        step = barCount > 1 ? grp.DistributionLengthMm / (barCount - 1) : 0;
                    }

                    var distDir = grp.DistributionNormal.Normalize();
                    for (int i = 0; i < barCount; i++)
                    {
                        var offset = distDir * (i * step);
                        var poly = new Polyline { Stroke = stroke, StrokeThickness = thick, Opacity = 0.92 };
                        foreach (var pt3 in grp.PointsMm)
                            poly.Points.Add(map(pt3 + offset));
                        _previewCanvas.Children.Add(poly);
                    }
                }
            }

            _lblPreviewLegend.Text =
                $"■ Xanh dương: Thép dọc đáy Ø{opt.MainBarDiameterMm:0}a{opt.MainSpacingMm:0}   " +
                $"■ Xanh ngọc: Đáy chiếu nghỉ   " +
                $"■ Vàng: {(opt.TopBarMode == StairTopBarMode.TopHatLOver4 ? "Mũ gối L/4" : "Lưới trên")} Ø{opt.TopHatDiameterMm:0}a{opt.TopHatSpacingMm:0}   " +
                $"■ Hồng: Phân bố ngang Ø{opt.DistBarDiameterMm:0}a{opt.DistSpacingMm:0}   " +
                $"■ Cam: Bản đứng chuyển tiếp";
        }

        private static Point3Mm[] MakeBoxCorners(Point3Mm p0, Point3Mm p1, Vector3Mm widthDir, double vMin, double vMax, double heightZ)
        {
            return new[]
            {
                p0 + widthDir * vMin,
                p1 + widthDir * vMin,
                p1 + widthDir * vMax,
                p0 + widthDir * vMax,
                p0 + widthDir * vMin + new Vector3Mm(0, 0, heightZ),
                p1 + widthDir * vMin + new Vector3Mm(0, 0, heightZ),
                p1 + widthDir * vMax + new Vector3Mm(0, 0, heightZ),
                p0 + widthDir * vMax + new Vector3Mm(0, 0, heightZ)
            };
        }

        private static Brush GetRebarStrokeBrush(StairBarRole role, out double thick)
        {
            thick = 1.6;
            switch (role)
            {
                case StairBarRole.BottomMainFlight:
                case StairBarRole.BottomMainStartLanding:
                    thick = 1.9;
                    return BrushFrom("#38BDF8");
                case StairBarRole.BottomMainEndLanding:
                    thick = 1.8;
                    return BrushFrom("#34D399");
                case StairBarRole.TopHatStart:
                case StairBarRole.TopHatEnd:
                case StairBarRole.TopFullFlight:
                    thick = 1.7;
                    return BrushFrom("#FBBF24");
                case StairBarRole.DistBottomFlight:
                case StairBarRole.DistTopFlight:
                case StairBarRole.DistLandingStart:
                case StairBarRole.DistLandingEnd:
                case StairBarRole.DistVerticalRiser:
                    thick = 1.1;
                    return BrushFrom("#F472B6");
                case StairBarRole.VerticalRiserOuter:
                case StairBarRole.VerticalRiserInner:
                    thick = 1.8;
                    return BrushFrom("#FB923C");
                default:
                    thick = 1.2;
                    return BrushFrom("#A78BFA");
            }
        }

        private void OnSubmit(object sender, RoutedEventArgs e)
        {
            var mainChoice = _cbMainType.SelectedItem as StairBarTypeChoice;
            if (mainChoice == null)
            {
                MessageBox.Show("Không tìm thấy RebarBarType trong mô hình Revit.", "KStruct", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var topChoice = _cbTopType.SelectedItem as StairBarTypeChoice ?? mainChoice;
            var distChoice = _cbDistType.SelectedItem as StairBarTypeChoice ?? mainChoice;

            int selectedIdx = _cbFlight?.SelectedIndex ?? 0;
            int selectedFlightIdx = (_flights.Count > 0 && selectedIdx >= 0 && selectedIdx < _flights.Count)
                ? _flights[selectedIdx].FlightIndex
                : 1;

            DialogOutput = new StairDialogResult
            {
                ApplyAllFlights = _chkAllFlights.IsChecked == true,
                SelectedFlightIndex = selectedFlightIdx,
                Options = TryBuildOptions(),
                MainBarType = mainChoice.Type,
                TopHatBarType = topChoice.Type,
                DistBarType = distChoice.Type,
                StepBarType = distChoice.Type,
                CreateDetailSections = _chkCreateDetailSection?.IsChecked == true
            };

            DialogResult = true;
        }
    }
}

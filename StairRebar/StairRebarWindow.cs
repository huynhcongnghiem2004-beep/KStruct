using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
        public RebarBarType StringerMainBarType { get; set; }
        public bool CreateDetailSections { get; set; }
    }

    /// <summary>
    /// Giao diện Âm bản hiện đại (#0B1120) có khung Review mô phỏng mặt cắt Solid thực tế &amp; nút cổ thang chữ X TCVN.
    /// </summary>
    public sealed class StairRebarWindow : Window
    {
        private readonly StairSystemModel _system;
        private readonly IReadOnlyList<StairFlightGeometry> _flights;
        private readonly IReadOnlyList<StairBarTypeChoice> _barTypes;
        private readonly string _hostName;
        private readonly string _extractionNote;

        private bool _isDarkMode = true;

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
        private CheckBox _chkStarterDowels;
        private CheckBox _chkTwoWayLanding;
        private CheckBox _chkStringerBeams;
        private ComboBox _cbStringerMainType;
        private CheckBox _chkStepBars;
        private CheckBox _chkCreateDetailSection;
        private TextBlock _lblFlightInfo;
        private Canvas _previewCanvas;
        private TextBlock _lblPreviewLegend;
        private Button _btnThemeToggle;

        private Grid _rootGrid;
        private Border _leftCard;
        private Border _rightCard;

        public StairDialogResult DialogOutput { get; private set; }

        public StairRebarWindow(
            IntPtr ownerHwnd,
            string hostName,
            string extractionNote,
            IReadOnlyList<StairFlightGeometry> flights,
            IReadOnlyList<StairBarTypeChoice> barTypes)
            : this(ownerHwnd, hostName, extractionNote, BuildWrapperSystem(flights), barTypes)
        {
        }

        public StairRebarWindow(
            IntPtr ownerHwnd,
            string hostName,
            string extractionNote,
            StairSystemModel system,
            IReadOnlyList<StairBarTypeChoice> barTypes)
        {
            _hostName = hostName;
            _extractionNote = extractionNote;
            _system = system ?? new StairSystemModel();
            _flights = _system.Flights;
            _barTypes = barTypes;

            Title = "KStruct - Cốt thép Cầu thang 3D (TCVN 5574:2018)";
            Width = 1080;
            Height = 720;
            MinWidth = 940;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            new WindowInteropHelper(this).Owner = ownerHwnd;

            BuildUi();
            ApplyTheme();
            RefreshPreview();
        }

        private static StairSystemModel BuildWrapperSystem(IReadOnlyList<StairFlightGeometry> flights)
        {
            var m = new StairSystemModel();
            if (flights != null) m.Flights.AddRange(flights);
            return m;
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

            string topologySummary =
                $"Nhận diện: {_flights.Count} vế nghiêng" +
                (_system.Landings.Count > 0 ? $" • {_system.Landings.Count} chiếu nghỉ 2P" : "") +
                (_system.StringerBeams.Count > 0 ? $" • {_system.StringerBeams.Count} dầm limon" : "") +
                (_system.ZigZagFlights.Count > 0 ? $" • {_system.ZigZagFlights.Count} vế Zig-Zag" : "") +
                (_system.CurvedFlights.Count > 0 ? $" • {_system.CurvedFlights.Count} thang cong/xoắn" : "") +
                ". Bám sát Solid & kẹp biên bê tông TCVN.";

            titleStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(_extractionNote) ? topologySummary : _extractionNote,
                FontSize = 11.5,
                Opacity = 0.85,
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
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Card: Inputs
            _leftCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var form = new StackPanel();

            _cbFlight = new ComboBox { Margin = new Thickness(0, 3, 0, 6), Height = 26 };
            foreach (var f in _flights)
            {
                string tag = f.IsVaryingWidthOrSkewed ? " [Vát xéo]" : (f.EndVerticalStepMm > 80 ? " [Chữ Z]" : "");
                _cbFlight.Items.Add($"Vế {f.FlightIndex}{tag} — L={f.HorizontalRunLengthMm:0}mm, H={f.RiseHeightMm:0}mm, hb={f.WaistThicknessMm:0}mm");
            }
            if (_cbFlight.Items.Count == 0)
                _cbFlight.Items.Add("Hệ thang đặc biệt (Zig-Zag / Xoắn / Chiếu nghỉ)");
            _cbFlight.SelectedIndex = 0;
            _cbFlight.SelectionChanged += (s, e) => RefreshPreview();
            AddLabeled(form, "Chọn vế thang xem & cấu hình:", _cbFlight);

            _chkAllFlights = new CheckBox
            {
                Content = $"Áp dụng đồng bộ cho toàn hệ thang ({_system.TotalComponentCount} cấu kiện)",
                IsChecked = true,
                Margin = new Thickness(0, 2, 0, 6)
            };
            form.Children.Add(_chkAllFlights);

            _lblFlightInfo = new TextBlock { FontSize = 11, Opacity = 0.85, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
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

            _chkStarterDowels = new CheckBox
            {
                Content = "Tách thép chờ chân thang (thi công 2 đợt, nối chồng 40d)",
                IsChecked = false,
                Margin = new Thickness(0, 2, 0, 4)
            };
            _chkStarterDowels.Checked += (s, e) => RefreshPreview();
            _chkStarterDowels.Unchecked += (s, e) => RefreshPreview();
            form.Children.Add(_chkStarterDowels);

            _chkTwoWayLanding = new CheckBox
            {
                Content = "Bố trí lưới thép chiếu nghỉ 2 phương",
                IsChecked = true,
                Margin = new Thickness(0, 2, 0, 4)
            };
            form.Children.Add(_chkTwoWayLanding);

            _chkStringerBeams = new CheckBox
            {
                Content = $"Bố trí thép Dầm limon đúc liền ({_system.StringerBeams.Count} dầm)",
                IsChecked = _system.StringerBeams.Count > 0,
                IsEnabled = _system.StringerBeams.Count > 0,
                Margin = new Thickness(0, 2, 0, 4)
            };
            form.Children.Add(_chkStringerBeams);

            if (_system.StringerBeams.Count > 0)
            {
                _cbStringerMainType = CreateBarCombo(16.0);
                AddLabeled(form, "Thép dọc dầm limon:", _cbStringerMainType);
            }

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

            // Right Card: Preview Simulation
            _rightCard = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), BorderThickness = new Thickness(1) };
            var rightDock = new DockPanel();
            var previewHeader = new TextBlock
            {
                Text = "REVIEW MÔ PHỎNG SOLID THẬT — MẶT CẮT DỌC & NÚT CỔ THANG CHỮ X (TCVN)",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            DockPanel.SetDock(previewHeader, Dock.Top);
            rightDock.Children.Add(previewHeader);

            _lblPreviewLegend = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            DockPanel.SetDock(_lblPreviewLegend, Dock.Bottom);
            rightDock.Children.Add(_lblPreviewLegend);

            _previewCanvas = new Canvas { ClipToBounds = true };
            _previewCanvas.SizeChanged += (s, e) => RefreshPreview();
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
            var btnOk = new Button { Content = "Tạo Cốt thép 3D", Width = 140, Height = 32, IsDefault = true, FontWeight = FontWeights.Bold };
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
            var strChoice = _cbStringerMainType?.SelectedItem as StairBarTypeChoice;

            return new StairRebarOptions
            {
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
                UseStarterDowelsAtBase = _chkStarterDowels?.IsChecked == true,
                IncludeTwoWayLandingMesh = _chkTwoWayLanding?.IsChecked == true,
                IncludeStringerBeams = _chkStringerBeams?.IsChecked == true,
                StringerMainDiameterMm = strChoice?.DiameterMm ?? 16.0,
                IncludeStepBars = _chkStepBars?.IsChecked == true
            };
        }

        private static double ParsePos(string text, double fallback)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : fallback;
        }

        private void RefreshPreview()
        {
            if (_previewCanvas == null || _flights.Count == 0) return;
            _previewCanvas.Children.Clear();

            int idx = Math.Max(0, Math.Min(_flights.Count - 1, _cbFlight?.SelectedIndex ?? 0));
            var g = _flights[idx];
            var opt = TryBuildOptions();
            var plan = new StairRebarPlanner().BuildPlan(g, opt);

            _lblFlightInfo.Text =
                $"Vế {g.FlightIndex}: L={g.HorizontalRunLengthMm:0}mm | H={g.RiseHeightMm:0}mm | Dốc {g.SlopeAngleRad * 180 / Math.PI:0.0}° | Rộng B={g.WidthMm:0}mm" +
                $" | Chiếu nghỉ: {(g.EndLandingLengthMm > 0 ? g.EndLandingLengthMm.ToString("0") + "mm" : "Không")}" +
                $" | Gối đầu/cuối: {(g.HasStartBeam ? g.StartSupportKind.ToString() : "Không")} / {(g.HasEndBeam ? g.EndSupportKind.ToString() : "Không")}" +
                (g.EndVerticalStepMm > 80 ? $" | Cổ đứng chữ Z: {g.EndVerticalStepMm:0}mm" : "");

            double cw = _previewCanvas.ActualWidth;
            double ch = _previewCanvas.ActualHeight;
            if (cw < 100 || ch < 100) return;

            double pad = 42.0;
            double uMin = -Math.Max(300.0, g.StartLandingLengthMm > 0 ? g.StartLandingLengthMm : g.StartBeamWidthMm);
            double uMax = g.HorizontalRunLengthMm + Math.Max(350.0, g.EndLandingLengthMm > 0 ? g.EndLandingLengthMm : g.EndBeamWidthMm);
            double zMin = g.SoffitStartCenterMm.Z - 350.0;
            double zMax = g.EndTopZMm + 250.0;

            double scale = Math.Min((cw - 2 * pad) / Math.Max(1.0, uMax - uMin), (ch - 2 * pad) / Math.Max(1.0, zMax - zMin));
            double offX = 0.5 * (cw - (uMax - uMin) * scale);
            double offY = 0.5 * (ch - (zMax - zMin) * scale);

            Func<double, double, Point> map = (u, z) => new Point(offX + (u - uMin) * scale, ch - (offY + (z - zMin) * scale));

            // 1. Vẽ khối bê tông: ưu tiên đa giác cắt lát thật từ Solid!
            var concreteStroke = BrushFrom(_isDarkMode ? "#475569" : "#64748B");
            var concreteFill = BrushFrom(_isDarkMode ? "#1E293B" : "#E2E8F0");
            double zBotS = g.SoffitStartCenterMm.Z;
            double zBotE = g.SoffitEndCenterMm.Z;
            double dz = g.WaistThicknessMm / Math.Max(0.25, g.SlopeCos);

            var slabPoly = new Polygon { Stroke = concreteStroke, StrokeThickness = 1.5, Fill = concreteFill };
            if (g.LongitudinalConcreteLoop2D != null && g.LongitudinalConcreteLoop2D.Count >= 3)
            {
                foreach (var pt in g.LongitudinalConcreteLoop2D)
                    slabPoly.Points.Add(map(pt.X, pt.Y + zBotS));
            }
            else
            {
                slabPoly.Points.Add(map(-Math.Max(150, g.StartLandingLengthMm), zBotS));
                slabPoly.Points.Add(map(0, zBotS));
                slabPoly.Points.Add(map(g.HorizontalRunLengthMm, zBotE));
                if (g.EndLandingLengthMm > 50)
                {
                    slabPoly.Points.Add(map(g.HorizontalRunLengthMm + g.EndLandingLengthMm, g.EndTopZMm - g.EndLandingThicknessMm));
                    slabPoly.Points.Add(map(g.HorizontalRunLengthMm + g.EndLandingLengthMm, g.EndTopZMm));
                }
                slabPoly.Points.Add(map(g.HorizontalRunLengthMm, g.EndTopZMm));
                slabPoly.Points.Add(map(0, zBotS + dz));
                slabPoly.Points.Add(map(-Math.Max(150, g.StartLandingLengthMm), g.StartTopZMm));
            }
            _previewCanvas.Children.Add(slabPoly);

            // Vẽ hộp dầm đỡ đầu dưới / đầu trên nếu có
            var beamStroke = BrushFrom(_isDarkMode ? "#64748B" : "#475569");
            if (g.HasEndBeam && g.EndBeamWidthMm > 50 && g.EndBeamDepthMm > 100)
            {
                double bU1 = g.HorizontalRunLengthMm + Math.Max(0, g.EndLandingLengthMm - g.EndBeamWidthMm);
                double bU2 = bU1 + g.EndBeamWidthMm;
                var beamPoly = new Polygon { Stroke = beamStroke, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 2 } };
                beamPoly.Points.Add(map(bU1, g.EndTopZMm));
                beamPoly.Points.Add(map(bU2, g.EndTopZMm));
                beamPoly.Points.Add(map(bU2, g.EndTopZMm - g.EndBeamDepthMm));
                beamPoly.Points.Add(map(bU1, g.EndTopZMm - g.EndBeamDepthMm));
                _previewCanvas.Children.Add(beamPoly);
            }

            // 2. Vẽ các nhóm thép từ Plan
            double baseU = g.RunDir.Dot(g.SoffitStartCenterMm);
            foreach (var grp in plan.Groups)
            {
                if (grp.PointsMm.Count < 2) continue;

                if (grp.Role == StairBarRole.DistBottomFlight || grp.Role == StairBarRole.DistTopFlight)
                {
                    int nDots = Math.Max(3, (int)Math.Floor(grp.DistributionLengthMm / Math.Max(50.0, grp.SpacingMm)));
                    double zDotStart = grp.PointsMm[0].Z;
                    var dotBrush = BrushFrom("#F472B6");
                    for (int i = 0; i <= nDots; i++)
                    {
                        double t = (double)i / nDots;
                        double u = t * g.HorizontalRunLengthMm;
                        double z = zDotStart + t * (zBotE - zBotS);
                        var pt = map(u, z);
                        var dot = new Ellipse { Width = 5, Height = 5, Fill = dotBrush };
                        Canvas.SetLeft(dot, pt.X - 2.5);
                        Canvas.SetTop(dot, pt.Y - 2.5);
                        _previewCanvas.Children.Add(dot);
                    }
                    continue;
                }

                Brush stroke = BrushFrom("#38BDF8");
                double thick = 2.4;
                if (grp.Role == StairBarRole.BottomMainEndLanding || grp.Role == StairBarRole.StarterDowelStart)
                    stroke = BrushFrom("#34D399");
                else if (grp.Role == StairBarRole.TopHatStart || grp.Role == StairBarRole.TopHatEnd || grp.Role == StairBarRole.TopFullFlight || grp.Role == StairBarRole.SteppedStemVerticalU)
                {
                    stroke = BrushFrom("#FBBF24");
                    thick = 2.1;
                }
                else if (grp.Role == StairBarRole.StepNosing)
                {
                    stroke = BrushFrom("#A78BFA");
                    thick = 1.4;
                }

                var poly = new Polyline { Stroke = stroke, StrokeThickness = thick };
                foreach (var p3 in grp.PointsMm)
                {
                    double u = g.RunDir.Dot(p3) - baseU;
                    poly.Points.Add(map(u, p3.Z));
                }
                _previewCanvas.Children.Add(poly);
            }

            _lblPreviewLegend.Text =
                $"■ Xanh dương: Thép dọc đáy vế Ø{opt.MainBarDiameterMm:0}a{opt.MainSpacingMm:0} (neo TCVN {opt.GetAnchorageLengthMm(opt.MainBarDiameterMm):0}mm)   " +
                $"■ Xanh ngọc: Thép đáy chiếu nghỉ / Thép chờ   " +
                $"■ Vàng: {(opt.TopBarMode == StairTopBarMode.TopHatLOver4 ? "Thép mũ gối L/4 & Cổ Z" : "Lưới trên suốt vế")} Ø{opt.TopHatDiameterMm:0}a{opt.TopHatSpacingMm:0}   " +
                $"● Hồng: Thép phân bố Ø{opt.DistBarDiameterMm:0}a{opt.DistSpacingMm:0}";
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
            var strChoice = _cbStringerMainType?.SelectedItem as StairBarTypeChoice ?? mainChoice;

            DialogOutput = new StairDialogResult
            {
                ApplyAllFlights = _chkAllFlights.IsChecked == true,
                SelectedFlightIndex = _flights.Count > 0 ? _flights[Math.Max(0, _cbFlight.SelectedIndex)].FlightIndex : 1,
                Options = TryBuildOptions(),
                MainBarType = mainChoice.Type,
                TopHatBarType = topChoice.Type,
                DistBarType = distChoice.Type,
                StepBarType = distChoice.Type,
                StringerMainBarType = strChoice.Type,
                CreateDetailSections = _chkCreateDetailSection?.IsChecked == true
            };

            DialogResult = true;
        }
    }
}

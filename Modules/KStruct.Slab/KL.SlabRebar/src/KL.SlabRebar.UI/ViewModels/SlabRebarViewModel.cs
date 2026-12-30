using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Shapes;

namespace KL.SlabRebar.UI.ViewModels
{
    public enum SlabDirectionOption
    {
        X,
        Y,
        BothXY
    }

    public sealed class DirectionOptionItem
    {
        public SlabDirectionOption Value { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    public sealed class SpacingRuleOptionItem
    {
        public SpacingRuleType Value { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    public sealed class SlabRebarViewModel : ViewModelBase
    {
        private ShapeKey _selectedShape = ShapeKey.BottomStraight01;
        private LayerRole _selectedRole = LayerRole.BottomX;
        private BarPosition _selectedPosition = BarPosition.Bottom;
        private SlabDirectionOption _directionOption = SlabDirectionOption.BothXY;
        private SpacingRuleType _spacingRule = SpacingRuleType.MaxSpacing;
        private ExtensionMode _extensionMode = ExtensionMode.Explicit;
        private RoundingPolicy _roundingPolicy = RoundingPolicy.Nearest;
        private string _selectedBarType = string.Empty;
        private string _selectedProjectRebarShape = string.Empty;
        private string _selectedHookType = string.Empty;
        private double _diameterMm = 10;
        private double _spacingMm = 200;
        private double _coverTopMm = 25;
        private double _coverBottomMm = 25;
        private double _coverSideMm = 25;
        private double _minBarLengthMm = 350;
        private double _l1Mm = 50;
        private double _l2Mm = 50;
        private double _el1Mm = 0;
        private double _el2Mm = 0;
        private string _autoStraightShape = "M_00";
        private string _autoHook180Shape = "M_01";
        private string _autoHatTwoLegsShape = "M_17";
        private string _autoHatOneLegShape = "M_17A";
        private double _spanLeftMm = 4000;
        private double _spanRightMm = 4000;
        private int _spanDivisorLeft = 4;
        private int _spanDivisorRight = 4;
        private string _statusMessage = "Sẵn sàng.";
        private double _previewSlabThicknessMm = 120;
        private string _panelSummaryText = "Chưa quét ô sàn. Nhấn 'Quét ô sàn' để nhận diện tự động theo cao độ sàn.";
        private string _reviewSummaryText = "Chưa kiểm tra. Nhấn 'Xem trước' hoặc 'Kiểm tra' để rà soát cover & va chạm.";

        public ObservableCollection<string> DetectedPanelLines { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> ReviewLines { get; } = new ObservableCollection<string>();

        public string PanelSummaryText { get => _panelSummaryText; set => SetProperty(ref _panelSummaryText, value); }
        public string ReviewSummaryText { get => _reviewSummaryText; set => SetProperty(ref _reviewSummaryText, value); }

        public ObservableCollection<string> BarTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> ProjectRebarShapes { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> ProjectHookTypes { get; } = new ObservableCollection<string>();
        public ObservableCollection<ShapeDefinition> Shapes { get; } = new ObservableCollection<ShapeDefinition>(ShapeCatalog.All);

        public IReadOnlyList<DirectionOptionItem> DirectionOptions { get; } = new List<DirectionOptionItem>
        {
            new DirectionOptionItem { Value = SlabDirectionOption.X, DisplayName = "Phương X" },
            new DirectionOptionItem { Value = SlabDirectionOption.Y, DisplayName = "Phương Y" },
            new DirectionOptionItem { Value = SlabDirectionOption.BothXY, DisplayName = "Cả 2 phương (X + Y)" }
        };

        public IReadOnlyList<SpacingRuleOptionItem> SpacingRuleOptions { get; } = new List<SpacingRuleOptionItem>
        {
            new SpacingRuleOptionItem { Value = SpacingRuleType.MaxSpacing, DisplayName = "Maximum Spacing (a ≤ a_max)" },
            new SpacingRuleOptionItem { Value = SpacingRuleType.NumberWithSpacing, DisplayName = "Number With Spacing (N × a)" }
        };

        public ShapeKey SelectedShape
        {
            get => _selectedShape;
            set
            {
                if (SetProperty(ref _selectedShape, value))
                {
                    var def = ShapeCatalog.Get(value);
                    SelectedPosition = def.DefaultPosition;
                    OnPropertyChanged(nameof(UsesL1L2));
                    OnPropertyChanged(nameof(UsesEL1));
                    OnPropertyChanged(nameof(UsesEL2));
                    OnPropertyChanged(nameof(IsShapeApproved));
                    OnPropertyChanged(nameof(ShapeWarning));
                    OnPropertyChanged(nameof(ShapeTitle));
                    AutoSelectMatchingProjectShape(value);
                }
            }
        }

        public void SetDetectedProjectShapes(string straight, string hook180, string hatTwoLegs, string hatOneLeg)
        {
            if (!string.IsNullOrWhiteSpace(straight)) _autoStraightShape = straight;
            if (!string.IsNullOrWhiteSpace(hook180)) _autoHook180Shape = hook180;
            if (!string.IsNullOrWhiteSpace(hatTwoLegs)) _autoHatTwoLegsShape = hatTwoLegs;
            if (!string.IsNullOrWhiteSpace(hatOneLeg)) _autoHatOneLegShape = hatOneLeg;
            AutoSelectMatchingProjectShape(SelectedShape);
        }

        private void AutoSelectMatchingProjectShape(ShapeKey key)
        {
            string noHookOption = ProjectHookTypes.FirstOrDefault() ?? string.Empty;
            string autoShapeOption = ProjectRebarShapes.FirstOrDefault() ?? string.Empty;

            if (key == ShapeKey.BottomHook)
            {
                var m01 = ProjectRebarShapes.FirstOrDefault(s => string.Equals(s, _autoHook180Shape, System.StringComparison.OrdinalIgnoreCase));
                SelectedProjectRebarShape = m01 ?? autoShapeOption;
                var h180 = ProjectHookTypes.FirstOrDefault(h => h.IndexOf("Standard", System.StringComparison.OrdinalIgnoreCase) >= 0 && h.IndexOf("180", System.StringComparison.OrdinalIgnoreCase) >= 0)
                           ?? ProjectHookTypes.FirstOrDefault(h => h.IndexOf("180", System.StringComparison.OrdinalIgnoreCase) >= 0);
                SelectedHookType = h180 ?? noHookOption;
            }
            else if (ShapeCatalog.Get(key).UsesL1L2)
            {
                bool twoLegs = _l1Mm > 0 && _l2Mm > 0;
                string targetHat = twoLegs ? _autoHatTwoLegsShape : _autoHatOneLegShape;
                var matchedHat = ProjectRebarShapes.FirstOrDefault(s => string.Equals(s, targetHat, System.StringComparison.OrdinalIgnoreCase));
                SelectedProjectRebarShape = matchedHat ?? autoShapeOption;
                SelectedHookType = noHookOption;
            }
            else
            {
                var m00 = ProjectRebarShapes.FirstOrDefault(s => string.Equals(s, _autoStraightShape, System.StringComparison.OrdinalIgnoreCase));
                SelectedProjectRebarShape = m00 ?? autoShapeOption;
                SelectedHookType = noHookOption;
            }
        }

        public string ShapeTitle => ShapeCatalog.Get(SelectedShape).DisplayNameVi;
        public bool UsesL1L2 => ShapeCatalog.Get(SelectedShape).UsesL1L2;
        public bool UsesEL1 => ShapeCatalog.Get(SelectedShape).UsesEL1;
        public bool UsesEL2 => ShapeCatalog.Get(SelectedShape).UsesEL2;
        public bool IsShapeApproved => ShapeCatalog.Get(SelectedShape).ApprovalStatus == ShapeApprovalStatus.ApprovedForPreview;
        public string ShapeWarning => IsShapeApproved ? string.Empty : ShapeCatalog.Get(SelectedShape).Notes;

        public LayerRole SelectedRole { get => _selectedRole; set => SetProperty(ref _selectedRole, value); }
        public BarPosition SelectedPosition { get => _selectedPosition; set => SetProperty(ref _selectedPosition, value); }

        public SlabDirectionOption DirectionOption
        {
            get => _directionOption;
            set
            {
                if (SetProperty(ref _directionOption, value))
                    OnPropertyChanged(nameof(DirectionMode));
            }
        }

        public DirectionMode DirectionMode
        {
            get => _directionOption == SlabDirectionOption.Y ? DirectionMode.Y : DirectionMode.X;
            set => DirectionOption = value == DirectionMode.Y ? SlabDirectionOption.Y : SlabDirectionOption.X;
        }

        public SpacingRuleType SpacingRule { get => _spacingRule; set => SetProperty(ref _spacingRule, value); }
        public ExtensionMode ExtensionMode { get => _extensionMode; set => SetProperty(ref _extensionMode, value); }
        public RoundingPolicy RoundingPolicy { get => _roundingPolicy; set => SetProperty(ref _roundingPolicy, value); }
        public string SelectedBarType { get => _selectedBarType; set => SetProperty(ref _selectedBarType, value); }
        public string SelectedProjectRebarShape { get => _selectedProjectRebarShape; set => SetProperty(ref _selectedProjectRebarShape, value); }
        public string SelectedHookType { get => _selectedHookType; set => SetProperty(ref _selectedHookType, value); }
        public double DiameterMm { get => _diameterMm; set => SetProperty(ref _diameterMm, value); }
        public double SpacingMm { get => _spacingMm; set => SetProperty(ref _spacingMm, value); }
        public double CoverTopMm { get => _coverTopMm; set => SetProperty(ref _coverTopMm, value); }
        public double CoverBottomMm { get => _coverBottomMm; set => SetProperty(ref _coverBottomMm, value); }
        public double CoverSideMm { get => _coverSideMm; set => SetProperty(ref _coverSideMm, value); }
        public double MinBarLengthMm { get => _minBarLengthMm; set => SetProperty(ref _minBarLengthMm, value); }
        public double L1Mm
        {
            get => _l1Mm;
            set
            {
                if (SetProperty(ref _l1Mm, value) && UsesL1L2)
                    AutoSelectMatchingProjectShape(SelectedShape);
            }
        }

        public double L2Mm
        {
            get => _l2Mm;
            set
            {
                if (SetProperty(ref _l2Mm, value) && UsesL1L2)
                    AutoSelectMatchingProjectShape(SelectedShape);
            }
        }
        public double EL1Mm { get => _el1Mm; set => SetProperty(ref _el1Mm, value); }
        public double EL2Mm { get => _el2Mm; set => SetProperty(ref _el2Mm, value); }
        public double SpanLeftMm { get => _spanLeftMm; set => SetProperty(ref _spanLeftMm, value); }
        public double SpanRightMm { get => _spanRightMm; set => SetProperty(ref _spanRightMm, value); }
        public int SpanDivisorLeft { get => _spanDivisorLeft; set => SetProperty(ref _spanDivisorLeft, value); }
        public int SpanDivisorRight { get => _spanDivisorRight; set => SetProperty(ref _spanDivisorRight, value); }
        public double PreviewSlabThicknessMm { get => _previewSlabThicknessMm; set => SetProperty(ref _previewSlabThicknessMm, value); }
        public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

        public void LoadProjectBarTypes(IEnumerable<string> types)
        {
            BarTypes.Clear();
            foreach (var t in types ?? Enumerable.Empty<string>()) BarTypes.Add(t);
            if (BarTypes.Count > 0 && string.IsNullOrEmpty(SelectedBarType))
                SelectedBarType = BarTypes[0];
        }

        public void LoadProjectRebarShapes(IEnumerable<string> shapes)
        {
            ProjectRebarShapes.Clear();
            ProjectRebarShapes.Add("(Tự động theo Shape)");
            foreach (var s in shapes ?? Enumerable.Empty<string>()) ProjectRebarShapes.Add(s);
            SelectedProjectRebarShape = ProjectRebarShapes[0];
            AutoSelectMatchingProjectShape(SelectedShape);
        }

        public void LoadProjectHookTypes(IEnumerable<string> hooks)
        {
            ProjectHookTypes.Clear();
            ProjectHookTypes.Add("(Không móc / Tự động)");
            foreach (var h in hooks ?? Enumerable.Empty<string>()) ProjectHookTypes.Add(h);
            SelectedHookType = ProjectHookTypes[0];
            AutoSelectMatchingProjectShape(SelectedShape);
        }

        public BarSpec ToBarSpec()
        {
            return ToBarSpecs()[0];
        }

        /// <summary>
        /// Returns 1 BarSpec for X or Y, or 2 stacked BarSpecs (LayerOrder 1 and 2)
        /// when BothXY is selected so perpendicular bars never collide in Z.
        /// </summary>
        public List<BarSpec> ToBarSpecs()
        {
            var list = new List<BarSpec>();
            if (DirectionOption == SlabDirectionOption.X || DirectionOption == SlabDirectionOption.BothXY)
            {
                list.Add(BuildSingleSpec(
                    DirectionMode.X,
                    SelectedPosition == BarPosition.Top ? LayerRole.TopX : LayerRole.BottomX,
                    layerOrder: 1,
                    perpDiaMm: 0));
            }

            if (DirectionOption == SlabDirectionOption.Y || DirectionOption == SlabDirectionOption.BothXY)
            {
                bool stacked = DirectionOption == SlabDirectionOption.BothXY;
                list.Add(BuildSingleSpec(
                    DirectionMode.Y,
                    SelectedPosition == BarPosition.Top ? LayerRole.TopY : LayerRole.BottomY,
                    layerOrder: stacked ? 2 : 1,
                    perpDiaMm: stacked ? DiameterMm : 0));
            }

            return list;
        }

        private BarSpec BuildSingleSpec(DirectionMode dir, LayerRole role, int layerOrder, double perpDiaMm)
        {
            return new BarSpec
            {
                BarTypeRef = SelectedBarType,
                NominalDiameterMm = DiameterMm,
                ModelDiameterMm = DiameterMm,
                ShapeKey = SelectedShape,
                Role = role,
                Position = SelectedPosition,
                DirectionMode = dir,
                SpacingRule = SpacingRule,
                SpacingMm = SpacingMm,
                CoverTopMm = CoverTopMm,
                CoverBottomMm = CoverBottomMm,
                CoverSideMm = CoverSideMm,
                MinBarLengthMm = MinBarLengthMm,
                L1Mm = L1Mm,
                L2Mm = L2Mm,
                EL1Mm = EL1Mm,
                EL2Mm = EL2Mm,
                ProjectRebarShapeName = SelectedProjectRebarShape == "(Tự động theo Shape)" ? string.Empty : (SelectedProjectRebarShape ?? string.Empty),
                HookStartRef = SelectedHookType == "(Không móc / Tự động)" ? string.Empty : (SelectedHookType ?? string.Empty),
                HookEndRef = SelectedHookType == "(Không móc / Tự động)" ? string.Empty : (SelectedHookType ?? string.Empty),
                HookLengthMm = 0.0,
                LayerOrder = layerOrder,
                PerpendicularBarDiameterMm = perpDiaMm,
                ExtensionMode = ExtensionMode,
                SpanLeftMm = SpanLeftMm,
                SpanRightMm = SpanRightMm,
                SpanDivisorLeft = SpanDivisorLeft,
                SpanDivisorRight = SpanDivisorRight,
                RoundingPolicy = RoundingPolicy
            };
        }
    }
}

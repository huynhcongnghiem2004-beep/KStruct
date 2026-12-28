using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Shapes
{
    public enum ShapeApprovalStatus
    {
        ApprovedForPreview,
        NeedsSpec
    }

    public sealed class ShapeDefinition
    {
        public ShapeKey Key { get; set; }
        public string DisplayNameVi { get; set; } = string.Empty;
        public string DisplayNameEn { get; set; } = string.Empty;
        public bool UsesL1L2 { get; set; }
        public bool UsesEL1 { get; set; }
        public bool UsesEL2 { get; set; }
        public bool UsesHook { get; set; }
        public BarPosition DefaultPosition { get; set; }
        public ShapeApprovalStatus ApprovalStatus { get; set; }
        public string Notes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Original parametric catalog for the 11 functional slab bar shape groups.
    /// No proprietary BIMSpeed diagrams or binaries are used.
    /// </summary>
    public static class ShapeCatalog
    {
        private static readonly IReadOnlyDictionary<ShapeKey, ShapeDefinition> Definitions =
            new Dictionary<ShapeKey, ShapeDefinition>
            {
                [ShapeKey.BottomHook] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomHook,
                    DisplayNameVi = "Thép dưới móc hai đầu (M_01)",
                    DisplayNameEn = "Bottom Hook (M_01)",
                    UsesHook = true,
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Nhận diện Revit RebarShape M_01 (chân bẻ/móc 2 đầu)."
                },
                [ShapeKey.BottomStraight01] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomStraight01,
                    DisplayNameVi = "Thép dưới thẳng 01",
                    DisplayNameEn = "Bottom Straight 01",
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thanh thẳng cắt theo biên hợp lệ và cover."
                },
                [ShapeKey.BottomStraight02] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomStraight02,
                    DisplayNameVi = "Thép dưới thẳng 02 (1 đầu EL2)",
                    DisplayNameEn = "Bottom Straight 02",
                    UsesEL2 = true,
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thanh thẳng có đoạn kéo dài EL2."
                },
                [ShapeKey.BottomStraight03] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomStraight03,
                    DisplayNameVi = "Thép dưới thẳng 03 (EL1 & EL2)",
                    DisplayNameEn = "Bottom Straight 03",
                    UsesEL1 = true,
                    UsesEL2 = true,
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thanh thẳng kéo dài hai đầu EL1, EL2."
                },
                [ShapeKey.BottomStraight04] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomStraight04,
                    DisplayNameVi = "Thép dưới thẳng 04",
                    DisplayNameEn = "Bottom Straight 04",
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.NeedsSpec,
                    Notes = "NEEDS_SPEC: cần kỹ sư xác nhận biến thể hình học và neo."
                },
                [ShapeKey.BottomHat] = new ShapeDefinition
                {
                    Key = ShapeKey.BottomHat,
                    DisplayNameVi = "Thép mũ dưới (L1/L2)",
                    DisplayNameEn = "Bottom Hat",
                    UsesL1L2 = true,
                    DefaultPosition = BarPosition.Bottom,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Hình mũ lớp dưới với hai nhánh L1/L2."
                },
                [ShapeKey.TopHat01] = new ShapeDefinition
                {
                    Key = ShapeKey.TopHat01,
                    DisplayNameVi = "Thép mũ trên 01 (L1/L2)",
                    DisplayNameEn = "Top Hat 01",
                    UsesL1L2 = true,
                    DefaultPosition = BarPosition.Top,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thép mũ gối lớp trên với chân bẻ L1/L2."
                },
                [ShapeKey.TopHat02] = new ShapeDefinition
                {
                    Key = ShapeKey.TopHat02,
                    DisplayNameVi = "Thép mũ trên 02 (L1/L2 + EL2)",
                    DisplayNameEn = "Top Hat 02",
                    UsesL1L2 = true,
                    UsesEL2 = true,
                    DefaultPosition = BarPosition.Top,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thép mũ gối lớp trên có kéo dài 1 phía EL2."
                },
                [ShapeKey.TopHat03] = new ShapeDefinition
                {
                    Key = ShapeKey.TopHat03,
                    DisplayNameVi = "Thép mũ trên 03 (L1/L2 + EL1/EL2)",
                    DisplayNameEn = "Top Hat 03",
                    UsesL1L2 = true,
                    UsesEL1 = true,
                    UsesEL2 = true,
                    DefaultPosition = BarPosition.Top,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thép mũ gối lớp trên có kéo dài 2 phía EL1, EL2."
                },
                [ShapeKey.TopStraight] = new ShapeDefinition
                {
                    Key = ShapeKey.TopStraight,
                    DisplayNameVi = "Thép trên thẳng",
                    DisplayNameEn = "Top Straight",
                    DefaultPosition = BarPosition.Top,
                    ApprovalStatus = ShapeApprovalStatus.ApprovedForPreview,
                    Notes = "Thanh thẳng lớp trên."
                },
                [ShapeKey.TwoLayers] = new ShapeDefinition
                {
                    Key = ShapeKey.TwoLayers,
                    DisplayNameVi = "Hai lớp (cần xác nhận cấu tạo)",
                    DisplayNameEn = "Two Layers",
                    UsesL1L2 = true,
                    DefaultPosition = BarPosition.Top,
                    ApprovalStatus = ShapeApprovalStatus.NeedsSpec,
                    Notes = "NEEDS_SPEC: cần xác nhận sinh hai thanh độc lập hay cấu hình khác."
                }
            };

        public static IReadOnlyCollection<ShapeDefinition> All => new List<ShapeDefinition>(Definitions.Values).AsReadOnly();
        public static ShapeDefinition Get(ShapeKey key) => Definitions[key];
    }
}

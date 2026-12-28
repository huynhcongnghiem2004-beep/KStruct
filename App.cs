using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System.Collections.Generic;

namespace SDK_HD.KStruct
{
    public class App : IExternalApplication
    {
        private static string _hotReloadProxyDll;
        private static Func<string, string> _hotReloadClassMapper;

        internal static void ConfigureHotReload(string proxyDllPath, Func<string, string> classNameMapper)
        {
            _hotReloadProxyDll = proxyDllPath;
            _hotReloadClassMapper = classNameMapper;
        }

        public Result OnStartup(UIControlledApplication app)
        {
            try
            {
                const string tab = "KStruct";
                if (!app.GetRibbonPanels().Any(p => p.Name == tab))
                {
                    try { app.CreateRibbonTab(tab); } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                }
                string dll = Assembly.GetExecutingAssembly().Location;

                var modelingPanel = Panel(app, tab, "Dựng hình");
                var frameModelMenu = Pulldown(modelingPanel, "KStruct_ModelFrameMenu", "Cột/Dầm\n& Sàn", "KStruct_Column", "Column", "KStruct - Dựng nhanh cột, dầm, sàn");
                Add(frameModelMenu, dll, "KStruct_Column", "Vẽ cột", typeof(DrawColumnsCommand), "Column");
                Add(frameModelMenu, dll, "KStruct_SplitColumnsByLevel", "Tách cột theo tầng", typeof(global::SDK_HD.KStruct.NativeDocumentation.SplitStructuralColumnAtLevelCommand), "Column");
                Add(frameModelMenu, dll, "KStruct_Beam", "Vẽ dầm", typeof(DrawBeamsCommand), "Beam");
                Add(frameModelMenu, dll, "KStruct_Floor", "Vẽ sàn", typeof(DrawFloorCommand), "Floor");
                var footingModelMenu = Pulldown(modelingPanel, "KStruct_ModelFootingMenu", "Đặt\nmóng", "KStruct_Footing", "Footing", "KStruct - Đặt móng dưới cột, rải móng đơn & móng băng");
                Add(footingModelMenu, dll, "KStruct_Footing", "Móng dưới cột", typeof(DrawFootingsCommand), "Footing");
                Add(footingModelMenu, dll, "KStruct_PlaceSpreadFootings", "Rải móng đơn hàng loạt", typeof(global::SDK_HD.KStruct.NativeDocumentation.PlaceSpreadFootingsCommand), "Footing");
                Add(footingModelMenu, dll, "KStruct_CreateStripFootings", "Tạo móng băng theo tường", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateStripFootingsCommand), "Footing");

                var columnPanel = Panel(app, tab, "Cột");
                var columnRebarSplit = Split(columnPanel, "KStruct_ColumnRebarSplit", "Thép\ncột", "KStruct_ColumnRebarV3", "RebarColumnV3", "KStruct - Tạo cốt thép cột");
                Add(columnRebarSplit, dll, "KStruct_ColumnRebarV3", "Tạo thép cột V4", typeof(global::ColumnRebarPro.V3.ColumnRebarV3Command), "RebarColumnV3");
                Add(columnRebarSplit, dll, "KStruct_RoundColumnRebar", "Thép cột tròn", typeof(global::SDK_HD.KStruct.NativeRebar.RoundColumnRebarCommand), "RebarColumnV3");
                var columnDrawingMenu = Pulldown(columnPanel, "KStruct_ColumnDrawingMenu", "Hồ sơ\ncột", "KStruct_CreateColumnDrawingsNative", "RebarColumnV3", "KStruct - Triển khai bản vẽ & thống kê cột");
                Add(columnDrawingMenu, dll, "KStruct_CreateColumnDrawingsNative", "Tạo bộ bản vẽ thép cột", typeof(global::ColumnRebarPro.V3.CreateColumnDrawingsCommand), "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_UpdateColumnDrawings", "Cập nhật bản vẽ cột", typeof(global::ColumnRebarPro.V3.UpdateColumnDrawingsCommand), "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_StructuralPlanDimensionNative", "Dim cột/dầm/móng theo lưới", typeof(global::ColumnRebarPro.V3.V3StructuralPlanDimensionCommand), "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_ColumnRebarSchedule", "Thống kê cốt thép cột", typeof(global::SDK_HD.KStruct.NativeRebar.RebarScheduleCommand), "RebarColumnV3");

                var footingRebarPanel = Panel(app, tab, "Móng");
                var footingRebarSplit = Split(footingRebarPanel, "KStruct_FootingRebarSplit", "Thép\nmóng", "KStruct_FootingRebar", "Footing", "KStruct - Bố trí và cập nhật cốt thép móng");
                Add(footingRebarSplit, dll, "KStruct_FootingRebar", "Thép móng cọc, đơn", typeof(global::SDK_HD.KStruct.FootingRebar.FootingRebarCommand), "Footing");
                Add(footingRebarSplit, dll, "KStruct_UpdateFootingRebar", "Cập nhật thép móng", typeof(global::SDK_HD.KStruct.FootingRebar.UpdateFootingRebarCommand), "Footing");
                Add(footingRebarSplit, dll, "KStruct_ReinforceIsolatedFootings", "Thép móng / đài cọc (nhanh)", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceIsolatedFootingsCommand), "RebarColumnV3");
                Add(footingRebarSplit, dll, "KStruct_ReinforceStripFootings", "Cốt thép móng băng", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceStripFootingsCommand), "RebarColumnV3");
                var footingDrawingSplit = Split(footingRebarPanel, "KStruct_FootingDrawingSplit", "Hồ sơ\nmóng", "KStruct_CreateIsolatedFootingSheets", "Footing", "KStruct - Triển khai, cập nhật & xóa hồ sơ móng cọc, đơn");
                Add(footingDrawingSplit, dll, "KStruct_CreateIsolatedFootingSheets", "Tạo hồ sơ Móng", typeof(global::SDK_HD.KStruct.NativeDocumentation.FootingDrawingCommand), "Footing");
                Add(footingDrawingSplit, dll, "KStruct_UpdateIsolatedFootingSheets", "Cập nhật hồ sơ móng", typeof(global::SDK_HD.KStruct.NativeDocumentation.UpdateFootingDrawingsCommand), "Settings");
                Add(footingDrawingSplit, dll, "KStruct_DeleteFoundationDrawingViews", "Xóa hồ sơ móng", typeof(global::SDK_HD.KStruct.NativeDocumentation.DeleteFootingDrawingsCommand), "Settings");
                footingRebarPanel.AddSeparator();
                footingRebarPanel.AddStackedItems(
                    Button(dll, "KStruct_CreateStripFootingDrawings", "Vẽ móng băng", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateStripFootingDrawingsCommand), "Settings"),
                    Button(dll, "KStruct_UpdateStripFootingDrawings", "Cập nhật móng băng", typeof(global::SDK_HD.KStruct.NativeDocumentation.UpdateStripFootingDrawingsCommand), "Settings"));
                FootingRibbonText.EnableOnIdle(app);

                var beamPanel = Panel(app, tab, "Dầm");
                var beamSplit = Split(beamPanel, "KStruct_BeamRebarSplit", "Thép\ndầm", "KStruct_BeamRebar", "Beam", "KStruct - Tạo cốt thép dầm & lanh tô");
                Add(beamSplit, dll, "KStruct_BeamRebar", "Thép dầm", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceStraightBeamsCommand), "Beam");
                Add(beamSplit, dll, "KStruct_CurvedBeamRebar", "Thép dầm cong", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceHorizontalCurvedBeamsCommand), "Beam");
                Add(beamSplit, dll, "KStruct_LintelRebar", "Thép lanh tô", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceLintelsCommand), "Beam");
                Add(beamSplit, dll, "KStruct_BeamRebarSetting", "Cài đặt vẽ thép dầm", typeof(global::SDK_HD.KStruct.NativeRebar.BeamRebarSettingsCommand), "Settings");
                var beamDrawingMenu = Pulldown(beamPanel, "KStruct_BeamDrawingMenu", "Hồ sơ\ndầm", "KStruct_BeamDrawing", "Beam", "KStruct - Triển khai bản vẽ, dim & kiểm tra dầm");
                Add(beamDrawingMenu, dll, "KStruct_BeamDrawing", "Tạo bản vẽ dầm", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateBeamDetailSheetsCommand), "Beam");
                Add(beamDrawingMenu, dll, "KStruct_BeamCreateSectionsViews", "Tạo mặt cắt dầm", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateBeamSectionsCommand), "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamSectionDimension", "Dim mặt cắt dầm", typeof(global::SDK_HD.KStruct.NativeDocumentation.DimensionBeamSectionCommand), "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamDetailDimension", "Dim chi tiết dầm", typeof(global::SDK_HD.KStruct.NativeDocumentation.DimensionBeamDetailCommand), "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamPlanDimension", "Dim mặt bằng dầm", typeof(global::ColumnRebarPro.V3.V3StructuralPlanDimensionCommand), "Beam");
                Add(beamDrawingMenu, dll, "KStruct_PreviewBeamRebarSplices", "Preview nối thép dầm", typeof(global::SDK_HD.KStruct.NativeRebar.PreviewBeamRebarSplicesCommand), "RebarColumnV3");
                Add(beamDrawingMenu, dll, "KStruct_CheckCurvedBeamRebar", "Kiểm tra thép dầm cong", typeof(global::SDK_HD.KStruct.NativeRebar.CheckCurvedBeamRebarCommand), "RebarColumnV3");

                var slabWallPanel = Panel(app, tab, "Sàn & Tường");
                var slabMenu = Pulldown(slabWallPanel, "KStruct_SlabRebarMenu", "Thép\nsàn", "KStruct_ReinforceRectangularSlab", "Floor", "KStruct - Bố trí cốt thép sàn, lỗ mở, Bubble & U-Boot");
                Add(slabMenu, dll, "KStruct_ReinforceRectangularSlab", "Cốt thép sàn 2 phương", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceRectangularSlabCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceSlabRegion", "Thép sàn theo vùng", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceSlabRegionCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceFloorOpening", "Gia cường lỗ mở sàn", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceFloorOpeningCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_PlaceSlabChairBars", "Thép chân chó sàn", typeof(global::SDK_HD.KStruct.NativeRebar.PlaceSlabChairBarsCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_MarkSlabRebarAdditional", "Đánh dấu thép tăng cường", typeof(global::SDK_HD.KStruct.NativeRebar.MarkSlabRebarAdditionalCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceMushroomDropPanels", "Thép drop panel Mushroom", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceMushroomDropPanelsCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceBubbleSlabs", "Thép sàn Bubble", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceBubbleSlabsCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceUBootSlabs", "Thép sàn U-Boot", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceUBootSlabsCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_LoadUBootSlabFamilies", "Nạp family U-Boot KStruct", typeof(global::SDK_HD.KStruct.NativeRebar.LoadUBootSlabFamiliesCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_PlaceSlabModules", "Bố trí module sàn", typeof(global::SDK_HD.KStruct.NativeRebar.PlaceSlabModulesCommand), "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_DeleteManagedSlabModules", "Xóa module sàn KStruct đã tạo", typeof(global::SDK_HD.KStruct.NativeRebar.DeleteManagedSlabModulesCommand), "Settings");
                Add(slabMenu, dll, "KStruct_CreateSlabRebarDocs", "Xuất hồ sơ thép sàn", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateSlabRebarDocsCommand), "Floor");
                slabMenu.AddSeparator();
                Add(slabMenu, dll, "KStruct_KLSlabRebarClassic", "KL Slab Rebar 3.0 (Classic)", typeof(global::SDK_HD.KStruct.NativeRebar.KLSlabRebarClassicWrapperCommand), "Floor");
                Add(slabMenu, dll, "KStruct_KLSlabRebarPanelManager", "KL Panel Manager (Auto Panel)", typeof(global::SDK_HD.KStruct.NativeRebar.KLSlabRebarPanelManagerWrapperCommand), "Floor");
                Add(slabMenu, dll, "KStruct_KLSlabRebarReview", "KL Review (Kiểm tra thép sàn)", typeof(global::SDK_HD.KStruct.NativeRebar.KLSlabRebarReviewWrapperCommand), "Settings");
                Add(slabMenu, dll, "KStruct_KLSlabRebarShopDrawing", "KL Shop Drawing 3.0 (BBS/Sheet)", typeof(global::SDK_HD.KStruct.NativeRebar.KLSlabRebarShopDrawingWrapperCommand), "Floor");
                Add(slabMenu, dll, "KStruct_KLSlabRebarSettings", "KL Slab Rebar Settings", typeof(global::SDK_HD.KStruct.NativeRebar.KLSlabRebarSettingsWrapperCommand), "Settings");

                var wallStairMenu = Pulldown(slabWallPanel, "KStruct_WallStairRebarMenu", "Tường &\nThang", "KStruct_ReinforceStraightWall", "RebarColumnV3", "KStruct - Cốt thép tường, bổ trụ, tường chắn & cầu thang");
                Add(wallStairMenu, dll, "KStruct_ReinforceStraightWall", "Cốt thép tường thẳng", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceStraightWallCommand), "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceWallPilasters", "Thép bổ trụ tường", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceWallPilastersCommand), "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceRetainingWall", "Cốt thép tường chắn", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceRetainingWallCommand), "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceStraightStair", "Cốt thép cầu thang (vế & chiếu nghỉ)", typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceStraightStairCommand), "RebarColumnV3");

                var rebarStatsPanel = Panel(app, tab, "Rebar & Thống kê");
                var rebarEditMenu = Pulldown(rebarStatsPanel, "KStruct_RebarEditMenu", "Sửa\nRebar", "KStruct_SplitStraightRebar", "RebarColumnV3", "KStruct - Chỉnh sửa hình học, móc & thuộc tính Rebar");
                Add(rebarEditMenu, dll, "KStruct_SplitStraightRebar", "Chia thanh thẳng", typeof(global::SDK_HD.KStruct.NativeRebar.SplitStraightRebarCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ExtendStraightRebar", "Kéo dài thanh thẳng", typeof(global::SDK_HD.KStruct.NativeRebar.ExtendStraightRebarCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_BendStraightRebar", "Bẻ Rebar theo đoạn thẳng", typeof(global::SDK_HD.KStruct.NativeRebar.BendStraightRebarCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ExplodeRebarSet", "Tách Rebar set", typeof(global::SDK_HD.KStruct.NativeRebar.ExplodeRebarSetCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_SetRebarHook", "Đổi móc thép", typeof(global::SDK_HD.KStruct.NativeRebar.SetRebarHookCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ChangeRebarType", "Đổi loại thép", typeof(global::SDK_HD.KStruct.NativeRebar.ChangeRebarTypeCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_EditRebarParameters", "Sửa tham số Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.EditRebarParametersCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_EditRebarSetInclusion", "Loại trừ/khôi phục vị trí Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.EditRebarSetInclusionCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_CopySelectedRebar", "Sao chép thép", typeof(global::SDK_HD.KStruct.NativeRebar.CopySelectedRebarCommand), "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_DeleteSelectedRebar", "Xóa thép đã chọn", typeof(global::SDK_HD.KStruct.NativeRebar.DeleteSelectedRebarCommand), "RebarColumnV3");

                var rebarSelectMenu = Pulldown(rebarStatsPanel, "KStruct_RebarSelectViewMenu", "Chọn &\nHiển thị", "KStruct_FilterRebar", "RebarColumnV3", "KStruct - Chọn, lọc, tô màu & quản lý hiển thị Rebar");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByMark", "Chọn thép theo mã", typeof(global::SDK_HD.KStruct.NativeRebar.SelectRebarByMarkCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByNumber", "Chọn thép theo Rebar Number", typeof(global::SDK_HD.KStruct.NativeRebar.SelectRebarByNumberCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByDiameter", "Chọn thép cùng đường kính", typeof(global::SDK_HD.KStruct.NativeRebar.SelectRebarByDiameterCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectSlabRebarByLocation", "Chọn thép sàn theo vị trí", typeof(global::SDK_HD.KStruct.NativeRebar.SelectSlabRebarByLocationCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_FilterRebar", "Lọc / cô lập Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.FilterRebarCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_HideRebarByHost", "Ẩn Rebar theo host", typeof(global::SDK_HD.KStruct.NativeRebar.HideRebarByHostCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ToggleRebarVisibility", "Đổi hiển thị thép", typeof(global::SDK_HD.KStruct.NativeRebar.ToggleRebarVisibilityCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ColorSelectedRebar", "Tô màu Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.ColorSelectedRebarCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_MatchRebarProperties", "Khớp thuộc tính Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.MatchRebarPropertiesCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_GroupSelectedRebar", "Nhóm Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.GroupSelectedRebarCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ShowRebarGroupName", "Xem tên nhóm thép", typeof(global::SDK_HD.KStruct.NativeRebar.ShowRebarGroupNameCommand), "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_AssignRebarPartition", "Gán Partition", typeof(global::SDK_HD.KStruct.NativeRebar.AssignRebarPartitionCommand), "RebarColumnV3");

                var rebar2DTagMenu = Pulldown(rebarStatsPanel, "KStruct_Rebar2DTagMenu", "Hình 2D &\nTag thép", "KStruct_DrawRebarShape2D", "RebarColumnV3", "KStruct - Tag thép, hình thép 2D & đo chiều dài");
                Add(rebar2DTagMenu, dll, "KStruct_TagSelectedRebar", "Gắn tag cốt thép", typeof(global::SDK_HD.KStruct.NativeRebar.TagSelectedRebarCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_DistributedRebarTag", "Dàn đều tag thép", typeof(global::SDK_HD.KStruct.NativeRebar.DistributedRebarTagCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_TagSlabRebarSets", "Tag bộ thép sàn", typeof(global::SDK_HD.KStruct.NativeRebar.TagSlabRebarSetsCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_PlaceRebarEndSymbol", "Ký hiệu đầu thép", typeof(global::SDK_HD.KStruct.NativeRebar.PlaceRebarEndSymbolCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_DrawRebarShape2D", "Vẽ hình thép 2D", typeof(global::SDK_HD.KStruct.NativeRebar.DrawRebarShape2DCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShape2DSettings", "Cài đặt hình thép 2D", typeof(global::SDK_HD.KStruct.NativeRebar.RebarShape2DSettingsCommand), "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarDiameterSettings", "Cấu hình đường kính / uốn thép", typeof(global::SDK_HD.KStruct.NativeRebar.RebarDiameterSettingsCommand), "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShapeCatalog", "Thư viện hình thép", typeof(global::SDK_HD.KStruct.NativeRebar.RebarShapeCatalogCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShapeImageManager", "Quản lý ảnh hình thép", typeof(global::SDK_HD.KStruct.NativeRebar.RebarShapeImageManagerCommand), "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarSegmentLength", "Đo chiều dài từng đoạn", typeof(global::SDK_HD.KStruct.NativeRebar.RebarSegmentLengthCommand), "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_ShowRebarRoundedLength", "Xem chiều dài thép đã làm tròn", typeof(global::SDK_HD.KStruct.NativeRebar.ShowRebarRoundedLengthCommand), "RebarColumnV3");

                rebarStatsPanel.AddSeparator();
                var scheduleSplit = Split(rebarStatsPanel, "KStruct_RebarScheduleSplit", "Thống kê\nthép", "KStruct_RebarSchedule", "RebarColumnV3", "KStruct - Tạo bảng thống kê cốt thép, xuất CSV & tối ưu cắt");
                Add(scheduleSplit, dll, "KStruct_RebarSchedule", "Thống kê cốt thép", typeof(global::SDK_HD.KStruct.NativeRebar.RebarScheduleCommand), "RebarColumnV3");
                Add(scheduleSplit, dll, "KStruct_CountRebar", "Thống kê Rebar", typeof(global::SDK_HD.KStruct.NativeRebar.CountRebarCommand), "RebarColumnV3");
                Add(scheduleSplit, dll, "KStruct_ExportRebarCutList", "Xuất phiếu cắt thép CSV", typeof(global::SDK_HD.KStruct.NativeRebar.ExportRebarCutListCommand), "Settings");
                Add(scheduleSplit, dll, "KStruct_OptimizeRebarCutting", "Tối ưu cắt thép cây", typeof(global::SDK_HD.KStruct.NativeRebar.OptimizeRebarCuttingCommand), "Settings");
                rebarStatsPanel.AddStackedItems(
                    Button(dll, "KStruct_AssignRebarMark", "Gán mã thống kê", typeof(global::SDK_HD.KStruct.NativeRebar.AssignRebarMarkCommand), "RebarColumnV3"),
                    Button(dll, "KStruct_ManageRebarNumbers", "Quản lý mã thép", typeof(global::SDK_HD.KStruct.NativeRebar.ManageRebarNumbersCommand), "RebarColumnV3"),
                    Button(dll, "KStruct_CountHostMembersOnRebar", "Ghi số cấu kiện", typeof(global::SDK_HD.KStruct.NativeRebar.CountHostMembersOnRebarCommand), "RebarColumnV3"));

                var docsDimSettingsPanel = Panel(app, tab, "Hồ sơ, Dim & Thiết lập");
                docsDimSettingsPanel.AddStackedItems(
                    Button(dll, "KStruct_BeamDimTag", "Dim Tag Dầm", typeof(global::SDK_HD.KStruct.NativeDocumentation.BeamDimTagCommand), "Beam"),
                    Button(dll, "KStruct_ColumnDimTag", "Dim Tag Cột", typeof(global::SDK_HD.KStruct.NativeDocumentation.ColumnDimTagCommand), "Column"),
                    Button(dll, "KStruct_AutoColumnDimension", "Tự Động Dim Cột", typeof(global::SDK_HD.KStruct.NativeDocumentation.AutoColumnDimensionCommand), "Column"));
                docsDimSettingsPanel.AddStackedItems(
                    Button(dll, "KStruct_FootingDimTag", "Dim Tag Móng", typeof(global::SDK_HD.KStruct.NativeDocumentation.FootingDimTagCommand), "Footing"),
                    Button(dll, "KStruct_PileDimTag", "Dim Tag Cọc", typeof(global::SDK_HD.KStruct.NativeDocumentation.PileDimTagCommand), "Footing"),
                    Button(dll, "KStruct_ColumnSpotCoordinate", "Tag Tọa Độ Cột", typeof(global::SDK_HD.KStruct.NativeDocumentation.ColumnSpotCoordinateCommand), "Column"));
                docsDimSettingsPanel.AddSeparator();
                var docsAuditMenu = Pulldown(docsDimSettingsPanel, "KStruct_DocsAuditMenu", "Hồ sơ &\nAudit", "KStruct_AuditModel", "Settings", "KStruct - Đánh mã, gắn tag cấu kiện & kiểm tra mô hình");
                Add(docsAuditMenu, dll, "KStruct_NumberSelectedElements", "Đánh mã cấu kiện", typeof(global::SDK_HD.KStruct.NativeDocumentation.NumberSelectedElementsCommand), "Settings");
                Add(docsAuditMenu, dll, "KStruct_TagElementAtPickedPoint", "Gắn tag cấu kiện", typeof(global::SDK_HD.KStruct.NativeDocumentation.TagElementAtPickedPointCommand), "Settings");
                Add(docsAuditMenu, dll, "KStruct_AuditModel", "Kiểm tra mô hình", typeof(global::SDK_HD.KStruct.NativeDocumentation.AuditModelCommand), "Settings");
                Add(docsAuditMenu, dll, "KStruct_AuditModelV2", "Audit V2 Rebar & Geometry", typeof(global::SDK_HD.KStruct.NativeDocumentation.AuditModelV2Command), "Settings");
                Add(docsAuditMenu, dll, "KStruct_ExportSheetSampleJson", "Xuất mẫu Sheet JSON", typeof(global::SDK_HD.KStruct.NativeDocumentation.ExportSheetSampleJsonCommand), "Settings");
                Add(docsDimSettingsPanel, dll, "KStruct_ClaudeMcp", "Claude\nMCP", typeof(global::SDK_HD.KStruct.Mcp.ClaudeMcpCommand), "Settings");
                var settingsMenu = Pulldown(docsDimSettingsPanel, "KStruct_SettingsMenu", "Thiết\nlập", "KStruct_RibbonPanelManager", "Settings", "KStruct - Quản lý panel, Shared Parameter, MCP & thông tin");
                Add(settingsMenu, dll, "KStruct_RibbonPanelManager", "Quản lý panel", typeof(global::SDK_HD.KStruct.NativeDocumentation.RibbonPanelManagerCommand), "Settings");
                Add(settingsMenu, dll, "KStruct_CreateSharedParameter", "Tạo Shared Parameter", typeof(global::SDK_HD.KStruct.NativeDocumentation.CreateSharedParameterCommand), "Settings");
                Add(settingsMenu, dll, "KStruct_McpServer", "Kết nối MCP", typeof(global::SDK_HD.KStruct.Mcp.McpServerCommand), "Settings");
                Add(settingsMenu, dll, "KStruct_Settings", "Thông tin KStruct", typeof(SettingsCommand), "Settings");
                try { global::SDK_HD.KStruct.Mcp.RevitMcpBridge.Instance.InitializeAndStart(); } catch { }
                return Result.Succeeded;
            }
            catch (Exception ex) { TaskDialog.Show("KStruct - Startup", ex.ToString()); return Result.Failed; }
        }
        public Result OnShutdown(UIControlledApplication app)
        {
            try { global::SDK_HD.KStruct.Mcp.RevitMcpBridge.Instance.Shutdown(); } catch { }
            return Result.Succeeded;
        }
        private static RibbonPanel Panel(UIControlledApplication app, string tab, string name)
            => app.GetRibbonPanels(tab).FirstOrDefault(p => p.Name == name) ?? app.CreateRibbonPanel(tab, name);

        private static SplitButton Split(RibbonPanel panel, string id, string title, string iconCommandId, string fallbackFamily, string tooltip)
        {
            var data = new SplitButtonData(id, title)
            {
                ToolTip = tooltip,
                Image = FlatRibbonIcons.Create(iconCommandId, fallbackFamily, 16),
                LargeImage = FlatRibbonIcons.Create(iconCommandId, fallbackFamily, 32)
            };
            return panel.AddItem(data) as SplitButton;
        }

        private static PulldownButton Pulldown(RibbonPanel panel, string id, string title, string iconCommandId, string fallbackFamily, string tooltip)
        {
            var data = new PulldownButtonData(id, title)
            {
                ToolTip = tooltip,
                Image = FlatRibbonIcons.Create(iconCommandId, fallbackFamily, 16),
                LargeImage = FlatRibbonIcons.Create(iconCommandId, fallbackFamily, 32)
            };
            return panel.AddItem(data) as PulldownButton;
        }
        private static PushButtonData Button(string dll, string id, string title, Type type, string icon)
        {
            string targetDll = !string.IsNullOrWhiteSpace(_hotReloadProxyDll) ? _hotReloadProxyDll : dll;
            string targetClass = _hotReloadClassMapper != null ? _hotReloadClassMapper(type.FullName) : type.FullName;
            var data = new PushButtonData(id, title, targetDll, targetClass);
            data.ToolTip = "KStruct - " + title.Replace('\n', ' ');
            data.Image = FlatRibbonIcons.Create(id, icon, 16);
            data.LargeImage = FlatRibbonIcons.Create(id, icon, 32);
            return data;
        }

        private static void Add(RibbonPanel panel, string dll, string id, string title, Type type, string icon)
            => panel.AddItem(Button(dll, id, title, type, icon));

        private static void Add(SplitButton split, string dll, string id, string title, Type type, string icon)
        {
            if (split == null) throw new InvalidOperationException("Không tạo được nút nhóm thép dầm KStruct.");
            split.AddPushButton(Button(dll, id, title, type, icon));
        }

        private static void Add(PulldownButton dropdown, string dll, string id, string title, Type type, string icon)
        {
            if (dropdown == null) throw new InvalidOperationException("Không tạo được nhóm nút xổ xuống KStruct.");
            dropdown.AddPushButton(Button(dll, id, title, type, icon));
        }

    }

    internal static class Helpers
    {
        internal static Level Level(Document doc, View view) =>
            (view.GenLevel != null ? view.GenLevel : new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(x => x.Elevation).FirstOrDefault());
        internal static FamilySymbol Symbol(Document doc, BuiltInCategory category) =>
            new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(category).Cast<FamilySymbol>().FirstOrDefault();
        internal static Result Error(Exception ex, ref string message)
        {
            if (ex is Autodesk.Revit.Exceptions.OperationCanceledException) return Result.Cancelled;
            message = ex.ToString(); TaskDialog.Show("KStruct - Error", ex.Message); return Result.Failed;
        }
        internal static XYZ AtLevel(XYZ p, Level l) => new XYZ(p.X, p.Y, l.Elevation);
    }

    [Transaction(TransactionMode.Manual)]
    public class DrawColumnsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) { TaskDialog.Show("KStruct", "Hãy mở một project trước."); return Result.Cancelled; }
                var doc = ui.Document;
                var level = Helpers.Level(doc, doc.ActiveView);
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralColumns);
                if (level == null || symbol == null) { TaskDialog.Show("KStruct", "Cần có Level và Family Structural Column đã Load."); return Result.Cancelled; }
                XYZ point = ui.Selection.PickPoint("Chọn vị trí đặt cột");
                using (var tx = new Transaction(doc, "KStruct - Vẽ cột"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Helpers.AtLevel(point, level), symbol, level, StructuralType.Column);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class DrawBeamsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document; var level = Helpers.Level(doc, doc.ActiveView);
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralFraming);
                if (level == null || symbol == null) { TaskDialog.Show("KStruct", "Cần có Level và Family Structural Framing đã Load."); return Result.Cancelled; }
                var a = ui.Selection.PickPoint("Chọn điểm đầu dầm");
                var b = ui.Selection.PickPoint("Chọn điểm cuối dầm");
                if (a.DistanceTo(b) < 0.001) { TaskDialog.Show("KStruct", "Hai điểm không được trùng nhau."); return Result.Cancelled; }
                using (var tx = new Transaction(doc, "KStruct - Vẽ dầm"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Line.CreateBound(Helpers.AtLevel(a, level), Helpers.AtLevel(b, level)), symbol, level, StructuralType.Beam);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class DrawFloorCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document; var level = Helpers.Level(doc, doc.ActiveView);
                var floorType = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault();
                if (level == null || floorType == null) { TaskDialog.Show("KStruct", "Cần có Level và Floor Type."); return Result.Cancelled; }
                var a = ui.Selection.PickPoint("Chọn góc thứ nhất của sàn");
                var b = ui.Selection.PickPoint("Chọn góc đối diện của sàn");
                if (Math.Abs(a.X - b.X) < 0.001 || Math.Abs(a.Y - b.Y) < 0.001)
                { TaskDialog.Show("KStruct", "Hình chữ nhật phải có chiều dài và chiều rộng khác 0."); return Result.Cancelled; }
                double z = level.Elevation;
                var p = new[] { new XYZ(a.X, a.Y, z), new XYZ(b.X, a.Y, z), new XYZ(b.X, b.Y, z), new XYZ(a.X, b.Y, z) };
                var loop = new CurveLoop();
                for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(p[i], p[(i + 1) % 4]));
                using (var tx = new Transaction(doc, "KStruct - Vẽ sàn"))
                {
                    tx.Start();
                    Floor.Create(doc, new List<CurveLoop> { loop }, floorType.Id, level.Id);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class DrawFootingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                var ui = data.Application.ActiveUIDocument;
                if (ui == null) return Result.Cancelled;
                var doc = ui.Document;
                var symbol = Helpers.Symbol(doc, BuiltInCategory.OST_StructuralFoundation);
                if (symbol == null) { TaskDialog.Show("KStruct", "Cần Load Family móng đơn (Structural Foundations)."); return Result.Cancelled; }
                var reference = ui.Selection.PickObject(ObjectType.Element, "Chọn cột kết cấu để đặt móng");
                var column = doc.GetElement(reference);
                if (column.Category == null || column.Category.Id.Value != (long)BuiltInCategory.OST_StructuralColumns)
                { TaskDialog.Show("KStruct", "Phần tử được chọn không phải Structural Column."); return Result.Cancelled; }
                var location = column.Location as LocationPoint;
                if (location == null) { TaskDialog.Show("KStruct", "Chỉ hỗ trợ cột dạng điểm."); return Result.Cancelled; }
                var level = Helpers.Level(doc, doc.ActiveView);
                if (level == null) return Result.Cancelled;
                using (var tx = new Transaction(doc, "KStruct - Đặt móng"))
                {
                    tx.Start(); if (!symbol.IsActive) symbol.Activate();
                    doc.Create.NewFamilyInstance(Helpers.AtLevel(location.Point, level), symbol, level, StructuralType.Footing);
                    tx.Commit();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { return Helpers.Error(ex, ref message); }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            TaskDialog.Show("KStruct", "Bản kiểm tra hoạt động Revit 2024.\nCác lệnh hiện chọn Family Type đầu tiên có sẵn trong project.\nGiao diện WPF chọn Type/Level/Offset sẽ được phát triển riêng.");
            return Result.Succeeded;
        }
    }
}







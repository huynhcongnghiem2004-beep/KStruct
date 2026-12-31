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
                KStructModernTheme.RegisterModuleWindows();
                const string tab = "KStruct";
                if (!app.GetRibbonPanels().Any(p => p.Name == tab))
                {
                    try { app.CreateRibbonTab(tab); } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                }
                string dll = Assembly.GetExecutingAssembly().Location;
                KStructModuleRegistry.Register("slab", "KStruct.Slab");
                KStructModuleRegistry.Register("foundation", "KStruct.Foundation");
                KStructModuleRegistry.Register("column", "KStruct.Column");
                KStructModuleRegistry.Register("beam", "KStruct.Beam");
                KStructModuleRegistry.Register("stair", "KStruct.Stair");
                KStructModuleRegistry.Register("other", "KStruct.Other");

                var modelingPanel = Panel(app, tab, "Dựng hình");
                var frameModelMenu = Pulldown(modelingPanel, "KStruct_ModelFrameMenu", "Cột/Dầm\n& Sàn", "KStruct_Column", "Column", "KStruct - Dựng nhanh cột, dầm, sàn");
                Add(frameModelMenu, dll, "KStruct_Column", "Vẽ cột", "SDK_HD.KStruct.DrawColumnsCommand", "Column");
                Add(frameModelMenu, dll, "KStruct_SplitColumnsByLevel", "Tách cột theo tầng", "SDK_HD.KStruct.NativeDocumentation.SplitStructuralColumnAtLevelCommand", "Column");
                Add(frameModelMenu, dll, "KStruct_Beam", "Vẽ dầm", "SDK_HD.KStruct.DrawBeamsCommand", "Beam");
                Add(frameModelMenu, dll, "KStruct_Floor", "Vẽ sàn", "SDK_HD.KStruct.DrawFloorCommand", "Floor");
                var footingModelMenu = Pulldown(modelingPanel, "KStruct_ModelFootingMenu", "Đặt\nmóng", "KStruct_Footing", "Footing", "KStruct - Đặt móng dưới cột, rải móng đơn & móng băng");
                AddModule(footingModelMenu, "foundation", "KStruct_Footing", "Móng dưới cột", "SDK_HD.KStruct.DrawFootingsCommand", "Footing");
                AddModule(footingModelMenu, "foundation", "KStruct_PlaceSpreadFootings", "Rải móng đơn hàng loạt", "SDK_HD.KStruct.NativeDocumentation.PlaceSpreadFootingsCommand", "Footing");
                AddModule(footingModelMenu, "foundation", "KStruct_CreateStripFootings", "Tạo móng băng theo tường", "SDK_HD.KStruct.NativeDocumentation.CreateStripFootingsCommand", "Footing");

                var columnPanel = Panel(app, tab, "Cột");
                var columnRebarSplit = Split(columnPanel, "KStruct_ColumnRebarSplit", "Thép\ncột", "KStruct_ColumnRebarV3", "RebarColumnV3", "KStruct - Tạo cốt thép cột");
                Add(columnRebarSplit, dll, "KStruct_ColumnRebarV3", "Tạo thép cột V4", "ColumnRebarPro.V3.ColumnRebarV3Command", "RebarColumnV3");
                Add(columnRebarSplit, dll, "KStruct_RoundColumnRebar", "Thép cột tròn", "SDK_HD.KStruct.NativeRebar.RoundColumnRebarCommand", "RebarColumnV3");
                var columnDrawingMenu = Pulldown(columnPanel, "KStruct_ColumnDrawingMenu", "Hồ sơ\ncột", "KStruct_CreateColumnDrawingsNative", "RebarColumnV3", "KStruct - Triển khai bản vẽ & thống kê cột");
                Add(columnDrawingMenu, dll, "KStruct_CreateColumnDrawingsNative", "Tạo bộ bản vẽ thép cột", "ColumnRebarPro.V3.CreateColumnDrawingsCommand", "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_UpdateColumnDrawings", "Cập nhật bản vẽ cột", "ColumnRebarPro.V3.UpdateColumnDrawingsCommand", "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_StructuralPlanDimensionNative", "Dim cột/dầm/móng theo lưới", "ColumnRebarPro.V3.V3StructuralPlanDimensionCommand", "RebarColumnV3");
                Add(columnDrawingMenu, dll, "KStruct_ColumnRebarSchedule", "Thống kê cốt thép cột", "SDK_HD.KStruct.NativeRebar.RebarScheduleCommand", "RebarColumnV3");

                var footingRebarPanel = Panel(app, tab, "Móng");
                var footingRebarSplit = Split(footingRebarPanel, "KStruct_FootingRebarSplit", "Thép\nmóng", "KStruct_FootingRebar", "Footing", "KStruct - Bố trí và cập nhật cốt thép móng");
                AddModule(footingRebarSplit, "foundation", "KStruct_FootingRebar", "Thép móng cọc, đơn", "SDK_HD.KStruct.FootingRebar.FootingRebarCommand", "Footing");
                AddModule(footingRebarSplit, "foundation", "KStruct_UpdateFootingRebar", "Cập nhật thép móng", "SDK_HD.KStruct.FootingRebar.UpdateFootingRebarCommand", "Footing");
                AddModule(footingRebarSplit, "foundation", "KStruct_ReinforceIsolatedFootings", "Thép móng / đài cọc (nhanh)", "SDK_HD.KStruct.NativeRebar.ReinforceIsolatedFootingsCommand", "RebarColumnV3");
                AddModule(footingRebarSplit, "foundation", "KStruct_ReinforceStripFootings", "Cốt thép móng băng", "SDK_HD.KStruct.NativeRebar.ReinforceStripFootingsCommand", "RebarColumnV3");
                var footingDrawingSplit = Split(footingRebarPanel, "KStruct_FootingDrawingSplit", "Hồ sơ\nmóng", "KStruct_CreateIsolatedFootingSheets", "Footing", "KStruct - Triển khai, cập nhật & xóa hồ sơ móng cọc, đơn");
                AddModule(footingDrawingSplit, "foundation", "KStruct_CreateIsolatedFootingSheets", "Tạo hồ sơ Móng", "SDK_HD.KStruct.NativeDocumentation.FootingDrawingCommand", "Footing");
                AddModule(footingDrawingSplit, "foundation", "KStruct_UpdateIsolatedFootingSheets", "Cập nhật hồ sơ móng", "SDK_HD.KStruct.NativeDocumentation.UpdateFootingDrawingsCommand", "Settings");
                AddModule(footingDrawingSplit, "foundation", "KStruct_DeleteFoundationDrawingViews", "Xóa hồ sơ móng", "SDK_HD.KStruct.NativeDocumentation.DeleteFootingDrawingsCommand", "Settings");
                footingRebarPanel.AddSeparator();
                footingRebarPanel.AddStackedItems(
                    ModuleButton("foundation", "KStruct_CreateStripFootingDrawings", "Vẽ móng băng", "SDK_HD.KStruct.NativeDocumentation.CreateStripFootingDrawingsCommand", "Settings"),
                    ModuleButton("foundation", "KStruct_UpdateStripFootingDrawings", "Cập nhật móng băng", "SDK_HD.KStruct.NativeDocumentation.UpdateStripFootingDrawingsCommand", "Settings"));
                FootingRibbonText.EnableOnIdle(app);

                var beamPanel = Panel(app, tab, "Dầm");
                var beamSplit = Split(beamPanel, "KStruct_BeamRebarSplit", "Thép\ndầm", "KStruct_BeamRebar", "Beam", "KStruct - Tạo cốt thép dầm & lanh tô");
                Add(beamSplit, dll, "KStruct_BeamRebar", "Thép dầm", "SDK_HD.KStruct.NativeRebar.ReinforceStraightBeamsCommand", "Beam");
                Add(beamSplit, dll, "KStruct_CurvedBeamRebar", "Thép dầm cong", "SDK_HD.KStruct.NativeRebar.ReinforceHorizontalCurvedBeamsCommand", "Beam");
                Add(beamSplit, dll, "KStruct_LintelRebar", "Thép lanh tô", "SDK_HD.KStruct.NativeRebar.ReinforceLintelsCommand", "Beam");
                Add(beamSplit, dll, "KStruct_BeamRebarSetting", "Cài đặt vẽ thép dầm", "SDK_HD.KStruct.NativeRebar.BeamRebarSettingsCommand", "Settings");
                var beamDrawingMenu = Pulldown(beamPanel, "KStruct_BeamDrawingMenu", "Hồ sơ\ndầm", "KStruct_BeamDrawing", "Beam", "KStruct - Triển khai bản vẽ, dim & kiểm tra dầm");
                Add(beamDrawingMenu, dll, "KStruct_BeamDrawing", "Tạo bản vẽ dầm", "SDK_HD.KStruct.NativeDocumentation.CreateBeamDetailSheetsCommand", "Beam");
                Add(beamDrawingMenu, dll, "KStruct_BeamCreateSectionsViews", "Tạo mặt cắt dầm", "SDK_HD.KStruct.NativeDocumentation.CreateBeamSectionsCommand", "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamSectionDimension", "Dim mặt cắt dầm", "SDK_HD.KStruct.NativeDocumentation.DimensionBeamSectionCommand", "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamDetailDimension", "Dim chi tiết dầm", "SDK_HD.KStruct.NativeDocumentation.DimensionBeamDetailCommand", "Settings");
                Add(beamDrawingMenu, dll, "KStruct_BeamPlanDimension", "Dim mặt bằng dầm", "ColumnRebarPro.V3.V3StructuralPlanDimensionCommand", "Beam");
                Add(beamDrawingMenu, dll, "KStruct_PreviewBeamRebarSplices", "Preview nối thép dầm", "SDK_HD.KStruct.NativeRebar.PreviewBeamRebarSplicesCommand", "RebarColumnV3");
                Add(beamDrawingMenu, dll, "KStruct_CheckCurvedBeamRebar", "Kiểm tra thép dầm cong", "SDK_HD.KStruct.NativeRebar.CheckCurvedBeamRebarCommand", "RebarColumnV3");

                var slabWallPanel = Panel(app, tab, "Sàn & Tường");
                var slabMenu = Pulldown(slabWallPanel, "KStruct_SlabRebarMenu", "Thép\nsàn", "KStruct_KLSlabRebarClassic", "Floor", "KStruct - Tạo thép sàn 3.0, Bản vẽ thép sàn, Mặt cắt sàn & Sàn đặc biệt");
                AddModule(slabMenu, "slab", "KStruct_KLSlabRebarClassic", "Tạo thép sàn 3.0", "KL.SlabRebar.Revit2024.Commands.SlabRebarCommand", "Floor");
                AddModule(slabMenu, "slab", "KStruct_KLSlabRebarShopDrawing", "Bản vẽ thép sàn", "KL.SlabRebar.Revit2024.Commands.ShopDrawingCommand", "Floor");
                Add(slabMenu, dll, "KStruct_SlabLongSection", "Mặt cắt sàn theo cạnh dài", "SDK_HD.KStruct.NativeDocumentation.CreateSlabLongSectionCommand", "Floor");
                AddModule(slabMenu, "slab", "KStruct_UpdateKLSlabRebarShopDrawing", "Cập nhật bản vẽ thép sàn", "KL.SlabRebar.Revit2024.Commands.UpdateShopDrawingCommand", "Floor");
                slabMenu.AddSeparator();
                Add(slabMenu, dll, "KStruct_ReinforceFloorOpening", "Gia cường lỗ mở sàn", "SDK_HD.KStruct.NativeRebar.ReinforceFloorOpeningCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_PlaceSlabChairBars", "Thép chân chó sàn", "SDK_HD.KStruct.NativeRebar.PlaceSlabChairBarsCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_MarkSlabRebarAdditional", "Đánh dấu thép tăng cường", "SDK_HD.KStruct.NativeRebar.MarkSlabRebarAdditionalCommand", "RebarColumnV3");
                slabMenu.AddSeparator();
                Add(slabMenu, dll, "KStruct_ReinforceMushroomDropPanels", "Thép drop panel Mushroom", "SDK_HD.KStruct.NativeRebar.ReinforceMushroomDropPanelsCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceBubbleSlabs", "Thép sàn Bubble", "SDK_HD.KStruct.NativeRebar.ReinforceBubbleSlabsCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_ReinforceUBootSlabs", "Thép sàn U-Boot", "SDK_HD.KStruct.NativeRebar.ReinforceUBootSlabsCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_LoadUBootSlabFamilies", "Nạp family U-Boot KStruct", "SDK_HD.KStruct.NativeRebar.LoadUBootSlabFamiliesCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_PlaceSlabModules", "Bố trí module sàn", "SDK_HD.KStruct.NativeRebar.PlaceSlabModulesCommand", "RebarColumnV3");
                Add(slabMenu, dll, "KStruct_DeleteManagedSlabModules", "Xóa module sàn KStruct đã tạo", "SDK_HD.KStruct.NativeRebar.DeleteManagedSlabModulesCommand", "Settings");

                var wallStairMenu = Pulldown(slabWallPanel, "KStruct_WallStairRebarMenu", "Tường &\nThang", "KStruct_ReinforceStraightWall", "RebarColumnV3", "KStruct - Cốt thép tường, bổ trụ, tường chắn & cầu thang");
                Add(wallStairMenu, dll, "KStruct_ReinforceStraightWall", "Cốt thép tường thẳng", "SDK_HD.KStruct.NativeRebar.ReinforceStraightWallCommand", "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceWallPilasters", "Thép bổ trụ tường", "SDK_HD.KStruct.NativeRebar.ReinforceWallPilastersCommand", "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceRetainingWall", "Cốt thép tường chắn", "SDK_HD.KStruct.NativeRebar.ReinforceRetainingWallCommand", "RebarColumnV3");
                Add(wallStairMenu, dll, "KStruct_ReinforceStraightStair", "Cốt thép cầu thang (vế & chiếu nghỉ)", "SDK_HD.KStruct.NativeRebar.StairRebar.StairRebarEntryCommand", "RebarColumnV3");
                AddModule(wallStairMenu, "stair", "KStruct_CreateStairDrawings", "Tạo bản vẽ cầu thang", "SDK_HD.KStruct.NativeRebar.StairRebar.CreateStairDrawingsCommand", "RebarColumnV3");

                var rebarStatsPanel = Panel(app, tab, "Rebar & Thống kê");
                var rebarEditMenu = Pulldown(rebarStatsPanel, "KStruct_RebarEditMenu", "Sửa\nRebar", "KStruct_SplitStraightRebar", "RebarColumnV3", "KStruct - Chỉnh sửa hình học, móc & thuộc tính Rebar");
                Add(rebarEditMenu, dll, "KStruct_SplitStraightRebar", "Chia thanh thẳng", "SDK_HD.KStruct.NativeRebar.SplitStraightRebarCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ExtendStraightRebar", "Kéo dài thanh thẳng", "SDK_HD.KStruct.NativeRebar.ExtendStraightRebarCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_BendStraightRebar", "Bẻ Rebar theo đoạn thẳng", "SDK_HD.KStruct.NativeRebar.BendStraightRebarCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ExplodeRebarSet", "Tách Rebar set", "SDK_HD.KStruct.NativeRebar.ExplodeRebarSetCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_SetRebarHook", "Đổi móc thép", "SDK_HD.KStruct.NativeRebar.SetRebarHookCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_ChangeRebarType", "Đổi loại thép", "SDK_HD.KStruct.NativeRebar.ChangeRebarTypeCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_EditRebarParameters", "Sửa tham số Rebar", "SDK_HD.KStruct.NativeRebar.EditRebarParametersCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_EditRebarSetInclusion", "Loại trừ/khôi phục vị trí Rebar", "SDK_HD.KStruct.NativeRebar.EditRebarSetInclusionCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_CopySelectedRebar", "Sao chép thép", "SDK_HD.KStruct.NativeRebar.CopySelectedRebarCommand", "RebarColumnV3");
                Add(rebarEditMenu, dll, "KStruct_DeleteSelectedRebar", "Xóa thép đã chọn", "SDK_HD.KStruct.NativeRebar.DeleteSelectedRebarCommand", "RebarColumnV3");

                var rebarSelectMenu = Pulldown(rebarStatsPanel, "KStruct_RebarSelectViewMenu", "Chọn &\nHiển thị", "KStruct_FilterRebar", "RebarColumnV3", "KStruct - Chọn, lọc, tô màu & quản lý hiển thị Rebar");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByMark", "Chọn thép theo mã", "SDK_HD.KStruct.NativeRebar.SelectRebarByMarkCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByNumber", "Chọn thép theo Rebar Number", "SDK_HD.KStruct.NativeRebar.SelectRebarByNumberCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectRebarByDiameter", "Chọn thép cùng đường kính", "SDK_HD.KStruct.NativeRebar.SelectRebarByDiameterCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_SelectSlabRebarByLocation", "Chọn thép sàn theo vị trí", "SDK_HD.KStruct.NativeRebar.SelectSlabRebarByLocationCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_FilterRebar", "Lọc / cô lập Rebar", "SDK_HD.KStruct.NativeRebar.FilterRebarCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_HideRebarByHost", "Ẩn Rebar theo host", "SDK_HD.KStruct.NativeRebar.HideRebarByHostCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ToggleRebarVisibility", "Đổi hiển thị thép", "SDK_HD.KStruct.NativeRebar.ToggleRebarVisibilityCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ColorSelectedRebar", "Tô màu Rebar", "SDK_HD.KStruct.NativeRebar.ColorSelectedRebarCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_MatchRebarProperties", "Khớp thuộc tính Rebar", "SDK_HD.KStruct.NativeRebar.MatchRebarPropertiesCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_GroupSelectedRebar", "Nhóm Rebar", "SDK_HD.KStruct.NativeRebar.GroupSelectedRebarCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_ShowRebarGroupName", "Xem tên nhóm thép", "SDK_HD.KStruct.NativeRebar.ShowRebarGroupNameCommand", "RebarColumnV3");
                Add(rebarSelectMenu, dll, "KStruct_AssignRebarPartition", "Gán Partition", "SDK_HD.KStruct.NativeRebar.AssignRebarPartitionCommand", "RebarColumnV3");

                var rebar2DTagMenu = Pulldown(rebarStatsPanel, "KStruct_Rebar2DTagMenu", "Hình 2D &\nTag thép", "KStruct_DrawRebarShape2D", "RebarColumnV3", "KStruct - Tag thép, hình thép 2D & đo chiều dài");
                Add(rebar2DTagMenu, dll, "KStruct_TagSelectedRebar", "Gắn tag cốt thép", "SDK_HD.KStruct.NativeRebar.TagSelectedRebarCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_DistributedRebarTag", "Dàn đều tag thép", "SDK_HD.KStruct.NativeRebar.DistributedRebarTagCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_TagSlabRebarSets", "Tag bộ thép sàn", "SDK_HD.KStruct.NativeRebar.TagSlabRebarSetsCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_PlaceRebarEndSymbol", "Ký hiệu đầu thép", "SDK_HD.KStruct.NativeRebar.PlaceRebarEndSymbolCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_DrawRebarShape2D", "Vẽ hình thép 2D", "SDK_HD.KStruct.NativeRebar.DrawRebarShape2DCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShape2DSettings", "Cài đặt hình thép 2D", "SDK_HD.KStruct.NativeRebar.RebarShape2DSettingsCommand", "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarDiameterSettings", "Cấu hình đường kính / uốn thép", "SDK_HD.KStruct.NativeRebar.RebarDiameterSettingsCommand", "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShapeCatalog", "Thư viện hình thép", "SDK_HD.KStruct.NativeRebar.RebarShapeCatalogCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_RebarShapeImageManager", "Quản lý ảnh hình thép", "SDK_HD.KStruct.NativeRebar.RebarShapeImageManagerCommand", "Settings");
                Add(rebar2DTagMenu, dll, "KStruct_RebarSegmentLength", "Đo chiều dài từng đoạn", "SDK_HD.KStruct.NativeRebar.RebarSegmentLengthCommand", "RebarColumnV3");
                Add(rebar2DTagMenu, dll, "KStruct_ShowRebarRoundedLength", "Xem chiều dài thép đã làm tròn", "SDK_HD.KStruct.NativeRebar.ShowRebarRoundedLengthCommand", "RebarColumnV3");

                rebarStatsPanel.AddSeparator();
                var scheduleSplit = Split(rebarStatsPanel, "KStruct_RebarScheduleSplit", "Thống kê\nthép", "KStruct_RebarSchedule", "RebarColumnV3", "KStruct - Tạo bảng thống kê cốt thép, xuất CSV & tối ưu cắt");
                Add(scheduleSplit, dll, "KStruct_RebarSchedule", "Thống kê cốt thép", "SDK_HD.KStruct.NativeRebar.RebarScheduleCommand", "RebarColumnV3");
                Add(scheduleSplit, dll, "KStruct_CountRebar", "Thống kê Rebar", "SDK_HD.KStruct.NativeRebar.CountRebarCommand", "RebarColumnV3");
                Add(scheduleSplit, dll, "KStruct_ExportRebarCutList", "Xuất phiếu cắt thép CSV", "SDK_HD.KStruct.NativeRebar.ExportRebarCutListCommand", "Settings");
                Add(scheduleSplit, dll, "KStruct_OptimizeRebarCutting", "Tối ưu cắt thép cây", "SDK_HD.KStruct.NativeRebar.OptimizeRebarCuttingCommand", "Settings");
                rebarStatsPanel.AddStackedItems(
                    Button(dll, "KStruct_AssignRebarMark", "Gán mã thống kê", "SDK_HD.KStruct.NativeRebar.AssignRebarMarkCommand", "RebarColumnV3"),
                    Button(dll, "KStruct_ManageRebarNumbers", "Quản lý mã thép", "SDK_HD.KStruct.NativeRebar.ManageRebarNumbersCommand", "RebarColumnV3"),
                    Button(dll, "KStruct_CountHostMembersOnRebar", "Ghi số cấu kiện", "SDK_HD.KStruct.NativeRebar.CountHostMembersOnRebarCommand", "RebarColumnV3"));

                var docsDimSettingsPanel = Panel(app, tab, "Hồ sơ, Dim & Thiết lập");
                docsDimSettingsPanel.AddStackedItems(
                    Button(dll, "KStruct_BeamDimTag", "Dim Tag Dầm", "SDK_HD.KStruct.NativeDocumentation.BeamDimTagCommand", "Beam"),
                    Button(dll, "KStruct_ColumnDimTag", "Dim Tag Cột", "SDK_HD.KStruct.NativeDocumentation.ColumnDimTagCommand", "Column"),
                    Button(dll, "KStruct_AutoColumnDimension", "Tự Động Dim Cột", "SDK_HD.KStruct.NativeDocumentation.AutoColumnDimensionCommand", "Column"));
                docsDimSettingsPanel.AddStackedItems(
                    ModuleButton("foundation", "KStruct_FootingDimTag", "Dim Tag Móng", "SDK_HD.KStruct.NativeDocumentation.FootingDimTagCommand", "Footing"),
                    ModuleButton("foundation", "KStruct_PileDimTag", "Dim Tag Cọc", "SDK_HD.KStruct.NativeDocumentation.PileDimTagCommand", "Footing"),
                    Button(dll, "KStruct_ColumnSpotCoordinate", "Tag Tọa Độ Cột", "SDK_HD.KStruct.NativeDocumentation.ColumnSpotCoordinateCommand", "Column"));
                docsDimSettingsPanel.AddSeparator();
                var docsAuditMenu = Pulldown(docsDimSettingsPanel, "KStruct_DocsAuditMenu", "Hồ sơ &\nAudit", "KStruct_AuditModel", "Settings", "KStruct - Đánh mã, gắn tag cấu kiện & kiểm tra mô hình");
                Add(docsAuditMenu, dll, "KStruct_NumberSelectedElements", "Đánh mã cấu kiện", "SDK_HD.KStruct.NativeDocumentation.NumberSelectedElementsCommand", "Settings");
                Add(docsAuditMenu, dll, "KStruct_TagElementAtPickedPoint", "Gắn tag cấu kiện", "SDK_HD.KStruct.NativeDocumentation.TagElementAtPickedPointCommand", "Settings");
                Add(docsAuditMenu, dll, "KStruct_AuditModel", "Kiểm tra mô hình", "SDK_HD.KStruct.NativeDocumentation.AuditModelCommand", "Settings");
                Add(docsAuditMenu, dll, "KStruct_AuditModelV2", "Audit V2 Rebar & Geometry", "SDK_HD.KStruct.NativeDocumentation.AuditModelV2Command", "Settings");
                Add(docsAuditMenu, dll, "KStruct_ExportSheetSampleJson", "Xuất mẫu Sheet JSON", "SDK_HD.KStruct.NativeDocumentation.ExportSheetSampleJsonCommand", "Settings");
                Add(docsDimSettingsPanel, dll, "KStruct_ClaudeMcp", "Claude\nMCP", "SDK_HD.KStruct.Mcp.ClaudeMcpCommand", "Settings");
                var settingsMenu = Pulldown(docsDimSettingsPanel, "KStruct_SettingsMenu", "Thiết\nlập", "KStruct_RibbonPanelManager", "Settings", "KStruct - Quản lý panel, Shared Parameter, MCP & thông tin");
                Add(settingsMenu, dll, "KStruct_RibbonPanelManager", "Quản lý panel", "SDK_HD.KStruct.NativeDocumentation.RibbonPanelManagerCommand", "Settings");
                Add(settingsMenu, dll, "KStruct_CreateSharedParameter", "Tạo Shared Parameter", "SDK_HD.KStruct.NativeDocumentation.CreateSharedParameterCommand", "Settings");
                Add(settingsMenu, dll, "KStruct_TemplateStandard", "Chuẩn hóa Family & Template", "SDK_HD.KStruct.NativeDocumentation.CheckAndLoadTemplateStandardCommand", "Settings");
                Add(settingsMenu, dll, "KStruct_McpServer", "Kết nối MCP", "SDK_HD.KStruct.Mcp.McpServerCommand", "Settings");
                Add(settingsMenu, dll, "KStruct_Settings", "Thông tin KStruct", "SDK_HD.KStruct.SettingsCommand", "Settings");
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
            if (_hotReloadProxyDll != null &&
                type.Assembly != Assembly.GetExecutingAssembly() &&
                string.Equals(targetClass, type.FullName, StringComparison.Ordinal))
                throw new InvalidOperationException("Hot-Reload did not register module command '" + type.FullName + "'.");
            var data = new PushButtonData(id, title, targetDll, targetClass);
            data.ToolTip = "KStruct - " + title.Replace('\n', ' ');
            data.Image = FlatRibbonIcons.Create(id, icon, 16);
            data.LargeImage = FlatRibbonIcons.Create(id, icon, 32);
            return data;
        }

        private static PushButtonData Button(string dll, string id, string title, string commandTypeName, string icon)
        {
            Type commandType = KStructModuleRegistry.ResolveCommandType(commandTypeName);
            string moduleDll = KStructModuleRegistry.ResolveAssemblyPath(commandType);
            return Button(moduleDll, id, title, commandType, icon);
        }

        private static void Add(RibbonPanel panel, string dll, string id, string title, Type type, string icon)
            => panel.AddItem(Button(dll, id, title, type, icon));

        private static void Add(RibbonPanel panel, string dll, string id, string title, string commandTypeName, string icon)
            => panel.AddItem(Button(dll, id, title, commandTypeName, icon));

        private static void Add(SplitButton split, string dll, string id, string title, Type type, string icon)
        {
            if (split == null) throw new InvalidOperationException("Không tạo được nút nhóm thép dầm KStruct.");
            split.AddPushButton(Button(dll, id, title, type, icon));
        }

        private static void Add(SplitButton split, string dll, string id, string title, string commandTypeName, string icon)
        {
            if (split == null) throw new InvalidOperationException("Không tạo được nhóm nút nhóm KStruct.");
            split.AddPushButton(Button(dll, id, title, commandTypeName, icon));
        }

        private static void Add(PulldownButton dropdown, string dll, string id, string title, Type type, string icon)
        {
            if (dropdown == null) throw new InvalidOperationException("Không tạo được nhóm nút xổ xuống KStruct.");
            dropdown.AddPushButton(Button(dll, id, title, type, icon));
        }

        private static void Add(PulldownButton dropdown, string dll, string id, string title, string commandTypeName, string icon)
        {
            if (dropdown == null) throw new InvalidOperationException("Không tạo được nhóm nút xổ xuống KStruct.");
            dropdown.AddPushButton(Button(dll, id, title, commandTypeName, icon));
        }

        private static void AddModule(PulldownButton dropdown, string moduleId, string id, string title, Type type, string icon)
        {
            if (dropdown == null) throw new InvalidOperationException("Không tạo được nhóm nút xổ xuống KStruct.");
            string moduleDll = KStructModuleRegistry.ResolveAssemblyPath(moduleId, type);
            dropdown.AddPushButton(Button(moduleDll, id, title, type, icon));
        }

        private static void AddModule(RibbonPanel panel, string moduleId, string id, string title, string commandTypeName, string icon)
        {
            if (panel == null) throw new InvalidOperationException("Không tạo được panel KStruct.");
            panel.AddItem(ModuleButton(moduleId, id, title, commandTypeName, icon));
        }

        private static void AddModule(SplitButton split, string moduleId, string id, string title, string commandTypeName, string icon)
        {
            if (split == null) throw new InvalidOperationException("Không tạo được nhóm nút nhóm KStruct.");
            split.AddPushButton(ModuleButton(moduleId, id, title, commandTypeName, icon));
        }

        private static void AddModule(PulldownButton dropdown, string moduleId, string id, string title, string commandTypeName, string icon)
        {
            if (dropdown == null) throw new InvalidOperationException("Không tạo được nhóm nút xổ xuống KStruct.");
            dropdown.AddPushButton(ModuleButton(moduleId, id, title, commandTypeName, icon));
        }

        private static PushButtonData ModuleButton(string moduleId, string id, string title, string commandTypeName, string icon)
        {
            Type commandType = KStructModuleRegistry.ResolveCommandType(moduleId, commandTypeName);
            string moduleDll = KStructModuleRegistry.ResolveAssemblyPath(moduleId, commandType);
            return Button(moduleDll, id, title, commandType, icon);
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

}







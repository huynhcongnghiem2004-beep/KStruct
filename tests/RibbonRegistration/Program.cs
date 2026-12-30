using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class Program
{
    private static void Main()
    {
        DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && (!File.Exists(Path.Combine(directory.FullName, "App.cs")) ||
            !File.Exists(Path.Combine(directory.FullName, "KStruct.csproj"))))
            directory = directory.Parent;
        if (directory == null) throw new InvalidOperationException("Cannot locate the KStruct repository root.");

        string source = File.ReadAllText(Path.Combine(directory.FullName, "App.cs"));
        var buttons = Regex.Matches(source, @"\b(?:Add\(\s*\w+\s*,\s*dll|Button\(\s*dll)\s*,\s*""(?<id>KStruct_[^""]+)""")
            .Cast<Match>().Select(match => match.Groups["id"].Value).ToList();
        var panels = Regex.Matches(source, @"Panel\(app,\s*tab,\s*""(?<panel>[^""]+)""\)")
            .Cast<Match>().Select(match => match.Groups["panel"].Value).ToList();

        Require(buttons.Count == 106, "Expected exactly 106 registered KStruct commands; found " + buttons.Count);
        Require(buttons.Contains("KStruct_SlabLongSection"), "Missing slab long section command");
        Require(buttons.Contains("KStruct_UpdateKLSlabRebarShopDrawing"), "Missing update slab rebar shop drawing command");
        Require(buttons.Contains("KStruct_McpServer"), "Missing Revit MCP server command");
        Require(buttons.Contains("KStruct_SplitColumnsByLevel"), "Missing split columns by level command");
        Require(!buttons.Contains("KStruct_ColumnDrawingStudio"), "Removed Column Drawing Studio command must not be registered");
        Require(!buttons.Contains("KStruct_BeamRebarModern"),
            "The duplicate straight-beam ribbon button must not be registered.");
        Require(Regex.IsMatch(source,
            @"Add\(beamSplit,\s*dll,\s*""KStruct_BeamRebar"",\s*""[^""]+"",\s*typeof\(global::SDK_HD\.KStruct\.NativeRebar\.ReinforceStraightBeamsCommand\)"),
            "The straight-beam menu item must call ReinforceStraightBeamsCommand.");
        Require(buttons.Distinct(StringComparer.Ordinal).Count() == buttons.Count, "Duplicate Ribbon command IDs");
        Require(panels.Count == 7, "Expected exactly 7 registered panels; found " + panels.Count);
        Require(panels.Distinct(StringComparer.Ordinal).Count() == panels.Count, "Duplicate Ribbon panels");

        string[] expectedPanels =
        {
            "Dựng hình", "Cột", "Móng", "Dầm", "Sàn & Tường",
            "Rebar & Thống kê", "Hồ sơ, Dim & Thiết lập"
        };
        Require(panels.SequenceEqual(expectedPanels), "Ribbon panels must follow the compact 7-panel workflow order: " + string.Join(", ", panels));
        var dimTagColumns = Regex.Matches(source, @"docsDimSettingsPanel\.AddStackedItems\((?<items>[^;]+)\);");
        string[][] expectedDimTagColumns =
        {
            new[] { "KStruct_BeamDimTag", "KStruct_ColumnDimTag", "KStruct_AutoColumnDimension" },
            new[] { "KStruct_FootingDimTag", "KStruct_PileDimTag", "KStruct_ColumnSpotCoordinate" }
        };
        Require(dimTagColumns.Count == expectedDimTagColumns.Length, "Dim & Tag must have two stacks");
        for (int column = 0; column < dimTagColumns.Count; column++)
        {
            var ids = Regex.Matches(dimTagColumns[column].Groups["items"].Value,
                @"Button\(dll,\s*""(?<id>KStruct_[^""]+)""")
                .Cast<Match>().Select(match => match.Groups["id"].Value);
            Require(ids.SequenceEqual(expectedDimTagColumns[column]), "Dim & Tag stack order changed");
        }

        string[] expectedFootingIds = {
            "KStruct_FootingRebar", "KStruct_UpdateFootingRebar",
            "KStruct_CreateStripFootingDrawings", "KStruct_UpdateStripFootingDrawings",
            "KStruct_CreateIsolatedFootingSheets", "KStruct_UpdateIsolatedFootingSheets",
            "KStruct_DeleteFoundationDrawingViews"
        };
        foreach (string id in expectedFootingIds)
            Require(buttons.Contains(id), "Missing footing command: " + id);
        Require(source.Contains("Split(footingRebarPanel, \"KStruct_FootingRebarSplit\"") &&
                source.Contains("Split(footingRebarPanel, \"KStruct_FootingDrawingSplit\"") &&
                Regex.Matches(source, @"footingRebarPanel\.AddStackedItems\(").Count == 1 &&
                !source.Contains("new PulldownButtonData(\"KStruct_FootingDropdown\""),
            "Footing panel must expose large SplitButtons for rebar & drawings plus compact strip-footing stack");
        foreach (int size in new[] { 16, 32 })
        {
            var hashes = expectedFootingIds.Select(id => Convert.ToBase64String(
                System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(directory.FullName,
                    "Resources", "Ribbon", id + "_" + size + ".png")))));
            Require(hashes.Distinct().Count() == expectedFootingIds.Length, "Footing icons must be distinct at " + size + "px");
        }

        var removedPanels = new[]
        {
            "KStruct Khối lượng", "KStruct Mô hình", "KStruct Quản lý cấu kiện",
            "KStruct Tải trọng", "KStruct Phân tích"
        };
        foreach (string removed in removedPanels)
            Require(!panels.Contains(removed), "A removed panel was reintroduced: " + removed);

        string[] removedButtons =
        {
            "KStruct_CreateRetainingWallSheets", "KStruct_BeamRebarAxis", "KStruct_CutBeamRebar"
        };
        foreach (string removed in removedButtons)
            Require(!buttons.Contains(removed), "A removed command was reintroduced: " + removed);

        Require(buttons.Contains("KStruct_NumberSelectedElements"), "Missing element numbering command");
        Require(buttons.Contains("KStruct_TagElementAtPickedPoint"), "Missing element tagging command");
        Require(buttons.Contains("KStruct_AuditModel"), "Missing model audit command");
        Require(buttons.Contains("KStruct_AuditModelV2"), "Missing audit V2 command");
        Require(!buttons.Contains("KStruct_V5Workspace"), "Removed V5 workspace must not be registered");
        var rebarPulldowns = Regex.Matches(source, @"Pulldown\(rebarStatsPanel,\s*""(?<id>KStruct_[^""]+)""")
            .Cast<Match>().Select(match => match.Groups["id"].Value).ToArray();
        Require(rebarPulldowns.SequenceEqual(new[] { "KStruct_RebarEditMenu", "KStruct_RebarSelectViewMenu", "KStruct_Rebar2DTagMenu" }),
            "Rebar & Thống kê must group rebar utilities into three pulldown menus instead of sprawling large buttons");
        Require(source.Contains("Split(rebarStatsPanel, \"KStruct_RebarScheduleSplit\""),
            "Rebar & Thống kê must expose a prominent SplitButton for rebar schedules");
        Require(buttons.Contains("KStruct_ExportSheetSampleJson"), "Missing export sheet sample JSON command");

        // Every Ribbon path must load its lightweight embedded PNG, generated in the shared palette.
        string iconRenderer = File.ReadAllText(Path.Combine(directory.FullName, "Core", "FlatRibbonIcons.cs"));
        string iconGenerator = File.ReadAllText(Path.Combine(directory.FullName, "Resources", "Generate-KStructIcons.ps1"));
        string project = File.ReadAllText(Path.Combine(directory.FullName, "KStruct.csproj"));
        Require(iconRenderer.Contains("BitmapImage") && iconRenderer.Contains("GetManifestResourceNames"),
            "Ribbon icons must load embedded PNG resources");
        Require(iconGenerator.Contains("FromArgb(23, 48, 71)") &&
                iconGenerator.Contains("FromArgb(176, 111, 76)") &&
                iconGenerator.Contains("FromArgb(248, 244, 235)"), "Navy/Earth/ivory PNG palette is missing");
        Require(project.Contains(@"Resources\Ribbon\*.png"), "Per-command Ribbon PNG resources must be embedded");
        string ribbonDirectory = Path.Combine(directory.FullName, "Resources", "Ribbon");
        string[] iconIds = buttons.Concat(new[] { "KStruct_FootingDropdown" }).Distinct(StringComparer.Ordinal).ToArray();
        foreach (string id in iconIds)
            foreach (int size in new[] { 16, 32 })
                Require(File.Exists(Path.Combine(ribbonDirectory, id + "_" + size + ".png")),
                    "Missing " + size + "px Ribbon PNG for " + id);
        Require(Directory.GetFiles(ribbonDirectory, "*.png").Length == iconIds.Length * 2,
            "Each KStruct Ribbon command and the footing dropdown must have exactly two PNG sizes");
        Require(source.Split(new[] { "data.Image = FlatRibbonIcons.Create(id, icon, 16);" }, StringSplitOptions.None).Length == 2,
                "The shared button factory must set 16px flat icons");
        Require(source.Split(new[] { "data.LargeImage = FlatRibbonIcons.Create(id, icon, 32);" }, StringSplitOptions.None).Length == 2,
                "The shared button factory must set 32px flat icons");
        Require(!source.Contains("data.Image = Icon(") &&
                !source.Contains("data.LargeImage = Icon("),
                "Old Ribbon PNG icon pipeline must be fully replaced");
        Require(source.Contains("typeof(global::ColumnRebarPro.V3.ColumnRebarV3Command)") &&
            source.Contains("typeof(global::SDK_HD.KStruct.NativeRebar.ReinforceStraightBeamsCommand)") &&
            source.Contains("typeof(global::SDK_HD.KStruct.FootingRebar.FootingRebarCommand)"),
            "Unified release must retain V4 column, beam and footing engines");
        Console.WriteLine($"PASS: All {buttons.Count} commands use embedded Navy/Earth PNG icons at both sizes.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}

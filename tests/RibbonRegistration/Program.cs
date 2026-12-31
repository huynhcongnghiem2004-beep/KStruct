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
        var buttons = Regex.Matches(source,
            @"\b(?:Add\(\s*\w+\s*,\s*dll|AddModule\(\s*\w+\s*,\s*""[^""]+""|Button\(\s*dll|ModuleButton\(\s*""[^""]+"")\s*,\s*""(?<id>KStruct_[^""]+)""")
            .Cast<Match>().Select(match => match.Groups["id"].Value).ToList();
        var panels = Regex.Matches(source, @"Panel\(app,\s*tab,\s*""(?<panel>[^""]+)""\)")
            .Cast<Match>().Select(match => match.Groups["panel"].Value).ToList();

        Require(buttons.Count == 108, "Expected exactly 108 registered KStruct commands; found " + buttons.Count);
        Require(buttons.Contains("KStruct_SlabLongSection"), "Missing slab long section command");
        Require(buttons.Contains("KStruct_UpdateKLSlabRebarShopDrawing"), "Missing update slab rebar shop drawing command");
        Require(Regex.IsMatch(source,
            @"AddModule\(slabMenu,\s*""slab"",\s*""KStruct_KLSlabRebarClassic"".*""KL\.SlabRebar\.Revit2024\.Commands\.SlabRebarCommand"""),
            "The KL Slab rebar command must route to the Slab module.");
        Require(Regex.IsMatch(source,
            @"AddModule\(slabMenu,\s*""slab"",\s*""KStruct_KLSlabRebarShopDrawing"".*""KL\.SlabRebar\.Revit2024\.Commands\.ShopDrawingCommand"""),
            "The KL Slab shop drawing command must route to the Slab module.");
        Require(Regex.IsMatch(source,
            @"AddModule\(slabMenu,\s*""slab"",\s*""KStruct_UpdateKLSlabRebarShopDrawing"".*""KL\.SlabRebar\.Revit2024\.Commands\.UpdateShopDrawingCommand"""),
            "The KL Slab update command must route to the Slab module.");
        string[] foundationIds =
        {
            "KStruct_Footing", "KStruct_PlaceSpreadFootings", "KStruct_CreateStripFootings",
            "KStruct_FootingRebar", "KStruct_UpdateFootingRebar", "KStruct_ReinforceIsolatedFootings",
            "KStruct_ReinforceStripFootings", "KStruct_CreateIsolatedFootingSheets",
            "KStruct_UpdateIsolatedFootingSheets", "KStruct_DeleteFoundationDrawingViews",
            "KStruct_CreateStripFootingDrawings", "KStruct_UpdateStripFootingDrawings",
            "KStruct_FootingDimTag", "KStruct_PileDimTag"
        };
        foreach (string id in foundationIds)
            Require(buttons.Contains(id), "Missing Foundation module command: " + id);
        Require(source.Contains("KStructModuleRegistry.Register(\"foundation\", \"KStruct.Foundation\")"),
            "Foundation module must be registered by its loaded assembly.");
        foreach (string module in new[] { "Column", "Beam", "Slab", "Stair", "Other" })
            Require(source.Contains("KStructModuleRegistry.Register(\"" + module.ToLowerInvariant() +
                    "\", \"KStruct." + module + "\")"),
                module + " module must be registered by its loaded assembly.");
        string hostProject = File.ReadAllText(Path.Combine(directory.FullName, "KStruct.csproj"));
        string moduleRegistry = File.ReadAllText(Path.Combine(directory.FullName, "KStructModuleRegistry.cs"));
        string foundationProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Foundation", "KStruct.Foundation.csproj"));
        string columnProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Column", "KStruct.Column.csproj"));
        string beamProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Beam", "KStruct.Beam.csproj"));
        string slabProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Slab", "KStruct.Slab.csproj"));
        string stairProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Stair", "KStruct.Stair.csproj"));
        string otherProject = File.ReadAllText(Path.Combine(directory.FullName, "Modules", "KStruct.Other", "KStruct.Other.csproj"));
        string loader = File.ReadAllText(Path.Combine(directory.FullName, "Loader", "HotReloadLoader.cs"));
        string foundationModulePath = Path.Combine(directory.FullName, "Modules", "KStruct.Foundation", "thepmong");
        foreach (string helper in new[] { "FootingDrawingStorage.cs", "FootingDrawingTheme.cs", "FootingPileIdentityPolicy.cs" })
            Require(File.Exists(Path.Combine(foundationModulePath, helper)) &&
                    !File.Exists(Path.Combine(directory.FullName, "thepmong", helper)),
                helper + " must be owned by the Foundation module.");
        Require(beamProject.Contains(@"..\KStruct.Foundation\KStruct.Foundation.csproj") &&
                otherProject.Contains(@"..\KStruct.Foundation\KStruct.Foundation.csproj") &&
                columnProject.Contains(@"..\KStruct.Foundation\thepmong\FootingPileIdentityPolicy.cs") &&
                foundationProject.Contains("<Aliases>ColumnModule</Aliases>") &&
                !columnProject.Contains(@"..\KStruct.Foundation\KStruct.Foundation.csproj"),
            "Shared Foundation helpers must be referenced without creating a Column/Foundation project cycle.");
        Require(hostProject.Contains(@"<Compile Remove=""thepmong\**\*.cs"" />") &&
                foundationProject.Contains("<AssemblyName>KStruct.Foundation</AssemblyName>") &&
                foundationProject.Contains(@"\Modules\"),
            "Foundation sources must build only in the Foundation module under Modules.");
        Require(columnProject.Contains("<AssemblyName>KStruct.Column</AssemblyName>") &&
                beamProject.Contains("<AssemblyName>KStruct.Beam</AssemblyName>") &&
                slabProject.Contains("<AssemblyName>KStruct.Slab</AssemblyName>") &&
                stairProject.Contains("<AssemblyName>KStruct.Stair</AssemblyName>") &&
                otherProject.Contains("<AssemblyName>KStruct.Other</AssemblyName>"),
            "Each command group must build its own named module assembly.");
        Require(hostProject.Contains(@"<Compile Remove=""Modules\KStruct.Column\**\*.cs"" />") &&
                hostProject.Contains(@"<Compile Remove=""Modules\KStruct.Beam\**\*.cs"" />") &&
                hostProject.Contains(@"<Compile Remove=""Modules\KStruct.Stair\**\*.cs"" />") &&
                hostProject.Contains(@"<Compile Remove=""NativeRebar\**\*.cs"" />") &&
                !hostProject.Contains("KStruct.Slab.csproj"),
            "Command implementations must compile outside the host without host-to-module references.");
        Require(Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Column", "ColumnRebarPro")) &&
                Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Column", "ColumnTransition")) &&
                Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Beam", "NativeRebar")) &&
                Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Slab", "KL.SlabRebar", "src")) &&
                Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Foundation", "thepmong")) &&
                Directory.Exists(Path.Combine(directory.FullName, "Modules", "KStruct.Stair", "StairRebar")),
            "Implementation source must live under its owning module.");
        Require(loader.Contains("Path.Combine(sourceDir, \"Modules\")") &&
                loader.Contains("Path.Combine(_currentVersionDir, \"Modules\", requested + \".dll\")"),
            "Loader must discover and resolve module DLLs from the Modules directory.");
        Require(moduleRegistry.Contains("!candidate.IsDynamic") &&
                moduleRegistry.IndexOf("!candidate.IsDynamic", StringComparison.Ordinal) <
                moduleRegistry.IndexOf("candidate.Location", StringComparison.Ordinal),
            "The module registry must skip dynamic assemblies before accessing Assembly.Location.");
        Require(loader.Contains("LegacyStairAssemblyName") &&
                loader.Contains("KStruct.StairRebar.dll"),
            "Loader must ignore the stale pre-module Stair DLL to avoid duplicate Stair command types.");
        Require(buttons.Contains("KStruct_McpServer"), "Missing Revit MCP server command");
        Require(buttons.Contains("KStruct_TemplateStandard"), "Missing Template & Family standard command");
        Require(File.Exists(Path.Combine(directory.FullName, "Templates", "kstruct-template-manifest.json")),
            "Missing Templates/kstruct-template-manifest.json");
        Require(buttons.Contains("KStruct_SplitColumnsByLevel"), "Missing split columns by level command");
        Require(Regex.IsMatch(source,
            @"KStruct_ReinforceStraightStair""[^;]*""SDK_HD\.KStruct\.NativeRebar\.StairRebar\.StairRebarEntryCommand"""),
            "The Stair Ribbon command must call the implementation included in KStruct.Stair.");
        Require(Regex.IsMatch(source,
            @"AddModule\(wallStairMenu,\s*""stair"",\s*""KStruct_CreateStairDrawings"".*""SDK_HD\.KStruct\.NativeRebar\.StairRebar\.CreateStairDrawingsCommand"""),
            "The Stair drawing command must route to the Stair module.");
        Require(!buttons.Contains("KStruct_ColumnDrawingStudio"), "Removed Column Drawing Studio command must not be registered");
        Require(!buttons.Contains("KStruct_BeamRebarModern"),
            "The duplicate straight-beam ribbon button must not be registered.");
        Require(Regex.IsMatch(source,
            @"Add\(beamSplit,\s*dll,\s*""KStruct_BeamRebar"",\s*""[^""]+"",\s*""SDK_HD\.KStruct\.NativeRebar\.ReinforceStraightBeamsCommand"""),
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
                @"(?:Button\(dll,\s*|ModuleButton\(""foundation"",\s*)""(?<id>KStruct_[^""]+)""")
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
        Require(source.Contains("\"ColumnRebarPro.V3.ColumnRebarV3Command\"") &&
            source.Contains("\"SDK_HD.KStruct.NativeRebar.ReinforceStraightBeamsCommand\"") &&
            source.Contains("\"SDK_HD.KStruct.FootingRebar.FootingRebarCommand\""),
            "Unified release must retain V4 column, beam and Foundation module engines");
        Console.WriteLine($"PASS: All {buttons.Count} commands use embedded Navy/Earth PNG icons at both sizes.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}

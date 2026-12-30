using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Plans;
using KL.SlabRebar.UI.ViewModels;

namespace KL.SlabRebar.UI.Services
{
    /// <summary>
    /// Dependency-free persistence for the last-used settings of SlabRebarWindow
    /// and SlabRebarPlansWindow under %LocalAppData%\KL.SlabRebar\presets\.
    /// </summary>
    public static class UiSettingsStore
    {
        private static readonly string DefaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KL.SlabRebar",
            "presets");

        private static string SlabRebarPath => Path.Combine(DefaultDir, "last-slab-rebar.settings");
        private static string SlabPlansPath => Path.Combine(DefaultDir, "last-slab-plans.settings");

        public static void SaveSlabRebarSettings(SlabRebarViewModel vm)
        {
            if (vm == null) return;
            try
            {
                var lines = new[]
                {
                    $"SelectedBarType={vm.SelectedBarType}",
                    $"SelectedShape={vm.SelectedShape}",
                    $"SelectedProjectRebarShape={vm.SelectedProjectRebarShape}",
                    $"SelectedHookType={vm.SelectedHookType}",
                    $"DirectionOption={vm.DirectionOption}",
                    $"SpacingRule={vm.SpacingRule}",
                    $"DiameterMm={vm.DiameterMm.ToString(CultureInfo.InvariantCulture)}",
                    $"SpacingMm={vm.SpacingMm.ToString(CultureInfo.InvariantCulture)}",
                    $"CoverTopMm={vm.CoverTopMm.ToString(CultureInfo.InvariantCulture)}",
                    $"CoverBottomMm={vm.CoverBottomMm.ToString(CultureInfo.InvariantCulture)}",
                    $"CoverSideMm={vm.CoverSideMm.ToString(CultureInfo.InvariantCulture)}",
                    $"MinBarLengthMm={vm.MinBarLengthMm.ToString(CultureInfo.InvariantCulture)}",
                    $"L1Mm={vm.L1Mm.ToString(CultureInfo.InvariantCulture)}",
                    $"L2Mm={vm.L2Mm.ToString(CultureInfo.InvariantCulture)}",
                    $"EL1Mm={vm.EL1Mm.ToString(CultureInfo.InvariantCulture)}",
                    $"EL2Mm={vm.EL2Mm.ToString(CultureInfo.InvariantCulture)}",
                    $"ExtensionMode={vm.ExtensionMode}",
                    $"SpanLeftMm={vm.SpanLeftMm.ToString(CultureInfo.InvariantCulture)}",
                    $"SpanRightMm={vm.SpanRightMm.ToString(CultureInfo.InvariantCulture)}",
                    $"SpanDivisorLeft={vm.SpanDivisorLeft}",
                    $"SpanDivisorRight={vm.SpanDivisorRight}",
                    $"RoundingPolicy={vm.RoundingPolicy}"
                };
                WriteSafe(SlabRebarPath, lines);
            }
            catch { }
        }

        public static void LoadSlabRebarSettings(SlabRebarViewModel vm)
        {
            if (vm == null) return;
            var map = ReadSafe(SlabRebarPath);
            if (map.Count == 0) return;

            if (TryGetEnum(map, "SelectedShape", out ShapeKey shape)) vm.SelectedShape = shape;
            if (TryGetEnum(map, "DirectionOption", out SlabDirectionOption dir)) vm.DirectionOption = dir;
            if (TryGetEnum(map, "SpacingRule", out SpacingRuleType rule)) vm.SpacingRule = rule;
            if (TryGetEnum(map, "ExtensionMode", out ExtensionMode extMode)) vm.ExtensionMode = extMode;
            if (TryGetEnum(map, "RoundingPolicy", out RoundingPolicy round)) vm.RoundingPolicy = round;

            if (TryGetDouble(map, "DiameterMm", out double dia) && dia > 0) vm.DiameterMm = dia;
            if (TryGetDouble(map, "SpacingMm", out double sp) && sp > 0) vm.SpacingMm = sp;
            if (TryGetDouble(map, "CoverTopMm", out double ct) && ct >= 0) vm.CoverTopMm = ct;
            if (TryGetDouble(map, "CoverBottomMm", out double cb) && cb >= 0) vm.CoverBottomMm = cb;
            if (TryGetDouble(map, "CoverSideMm", out double cs) && cs >= 0) vm.CoverSideMm = cs;
            if (TryGetDouble(map, "MinBarLengthMm", out double minLen) && minLen >= 0) vm.MinBarLengthMm = minLen;
            if (TryGetDouble(map, "L1Mm", out double l1) && l1 >= 0) vm.L1Mm = l1;
            if (TryGetDouble(map, "L2Mm", out double l2) && l2 >= 0) vm.L2Mm = l2;
            if (TryGetDouble(map, "EL1Mm", out double el1) && el1 >= 0) vm.EL1Mm = el1;
            if (TryGetDouble(map, "EL2Mm", out double el2) && el2 >= 0) vm.EL2Mm = el2;
            if (TryGetDouble(map, "SpanLeftMm", out double sl) && sl > 0) vm.SpanLeftMm = sl;
            if (TryGetDouble(map, "SpanRightMm", out double sr) && sr > 0) vm.SpanRightMm = sr;
            if (TryGetInt(map, "SpanDivisorLeft", out int dl) && dl > 0) vm.SpanDivisorLeft = dl;
            if (TryGetInt(map, "SpanDivisorRight", out int dr) && dr > 0) vm.SpanDivisorRight = dr;

            // Restore project dropdown selections AFTER SelectedShape/L1/L2 so auto-select doesn't overwrite them.
            if (map.TryGetValue("SelectedBarType", out string bt) && vm.BarTypes.Contains(bt))
                vm.SelectedBarType = bt;
            if (map.TryGetValue("SelectedProjectRebarShape", out string ps) && vm.ProjectRebarShapes.Contains(ps))
                vm.SelectedProjectRebarShape = ps;
            if (map.TryGetValue("SelectedHookType", out string ht) && vm.ProjectHookTypes.Contains(ht))
                vm.SelectedHookType = ht;
        }

        public static void SaveSlabPlansSettings(SlabRebarPlansViewModel vm)
        {
            if (vm == null) return;
            try
            {
                var lines = new[]
                {
                    $"IncludeBottom={vm.IncludeBottom}",
                    $"IncludeTop={vm.IncludeTop}",
                    $"IncludeHat={vm.IncludeHat}",
                    $"IncludeOpening={vm.IncludeOpening}",
                    $"MergeHatIntoTopPlan={vm.MergeHatIntoTopPlan}",
                    $"SelectedPlanViewType={vm.SelectedPlanViewType}",
                    $"SelectedViewTemplate={vm.SelectedViewTemplate}",
                    $"SelectedScale={vm.SelectedScale}",
                    $"CropMarginMm={vm.CropMarginMm.ToString(CultureInfo.InvariantCulture)}",
                    $"DisplayMode={vm.DisplayMode}",
                    $"TopLayerDashedMagenta={vm.TopLayerDashedMagenta}",
                    $"CreateTags={vm.CreateTags}",
                    $"DrawDistributionArrowsAndDot={vm.DrawDistributionArrowsAndDot}",
                    $"Draw2DEndFolds={vm.Draw2DEndFolds}",
                    $"UseMultiReferenceAnnotation={vm.UseMultiReferenceAnnotation}",
                    $"SelectedTagType={vm.SelectedTagType}",
                    $"SelectedMraType={vm.SelectedMraType}",
                    $"CreateDimensions={vm.CreateDimensions}",
                    $"DimensionAllFourSides={vm.DimensionAllFourSides}",
                    $"SelectedDimType={vm.SelectedDimType}",
                    $"DrawOpeningCrossLines={vm.DrawOpeningCrossLines}",
                    $"PlaceSlabSpotElevations={vm.PlaceSlabSpotElevations}",
                    $"CreateSheets={vm.CreateSheets}",
                    $"PackViewsByLevelOnSheet={vm.PackViewsByLevelOnSheet}",
                    $"SelectedTitleBlock={vm.SelectedTitleBlock}",
                    $"SheetPrefix={vm.SheetPrefix}",
                    $"PreserveManualAnnotations={vm.PreserveManualAnnotations}",
                    $"RebuildManagedTags={vm.RebuildManagedTags}"
                };
                WriteSafe(SlabPlansPath, lines);
            }
            catch { }
        }

        public static void LoadSlabPlansSettings(SlabRebarPlansViewModel vm)
        {
            if (vm == null) return;
            var map = ReadSafe(SlabPlansPath);
            if (map.Count == 0) return;

            if (TryGetBool(map, "IncludeBottom", out bool ib)) vm.IncludeBottom = ib;
            if (TryGetBool(map, "IncludeTop", out bool it)) vm.IncludeTop = it;
            if (TryGetBool(map, "IncludeHat", out bool ih)) vm.IncludeHat = ih;
            if (TryGetBool(map, "IncludeOpening", out bool io)) vm.IncludeOpening = io;
            if (TryGetBool(map, "MergeHatIntoTopPlan", out bool mh)) vm.MergeHatIntoTopPlan = mh;
            if (TryGetInt(map, "SelectedScale", out int sc) && vm.Scales.Contains(sc)) vm.SelectedScale = sc;
            if (TryGetDouble(map, "CropMarginMm", out double cm) && cm >= 0) vm.CropMarginMm = cm;
            if (TryGetEnum(map, "DisplayMode", out RebarDisplayMode dm)) vm.DisplayMode = dm;
            if (TryGetBool(map, "TopLayerDashedMagenta", out bool tm)) vm.TopLayerDashedMagenta = tm;

            if (TryGetBool(map, "CreateTags", out bool ct)) vm.CreateTags = ct;
            if (TryGetBool(map, "DrawDistributionArrowsAndDot", out bool dd)) vm.DrawDistributionArrowsAndDot = dd;
            if (TryGetBool(map, "Draw2DEndFolds", out bool df)) vm.Draw2DEndFolds = df;
            if (TryGetBool(map, "UseMultiReferenceAnnotation", out bool mra)) vm.UseMultiReferenceAnnotation = mra;

            if (TryGetBool(map, "CreateDimensions", out bool cd)) vm.CreateDimensions = cd;
            if (TryGetBool(map, "DimensionAllFourSides", out bool d4)) vm.DimensionAllFourSides = d4;
            if (TryGetBool(map, "DrawOpeningCrossLines", out bool doc)) vm.DrawOpeningCrossLines = doc;
            if (TryGetBool(map, "PlaceSlabSpotElevations", out bool se)) vm.PlaceSlabSpotElevations = se;

            if (TryGetBool(map, "CreateSheets", out bool cs)) vm.CreateSheets = cs;
            if (TryGetBool(map, "PackViewsByLevelOnSheet", out bool pv)) vm.PackViewsByLevelOnSheet = pv;
            if (map.TryGetValue("SheetPrefix", out string sp) && !string.IsNullOrWhiteSpace(sp)) vm.SheetPrefix = sp;
            if (TryGetBool(map, "PreserveManualAnnotations", out bool pm)) vm.PreserveManualAnnotations = pm;
            if (TryGetBool(map, "RebuildManagedTags", out bool rm)) vm.RebuildManagedTags = rm;

            if (map.TryGetValue("SelectedPlanViewType", out string pvt) && vm.PlanViewTypes.Contains(pvt))
                vm.SelectedPlanViewType = pvt;
            if (map.TryGetValue("SelectedViewTemplate", out string vt) && vm.ViewTemplates.Contains(vt))
                vm.SelectedViewTemplate = vt;
            if (map.TryGetValue("SelectedTagType", out string tt) && vm.TagTypes.Contains(tt))
                vm.SelectedTagType = tt;
            if (map.TryGetValue("SelectedMraType", out string mt) && vm.MraTypes.Contains(mt))
                vm.SelectedMraType = mt;
            if (map.TryGetValue("SelectedDimType", out string dt) && vm.DimTypes.Contains(dt))
                vm.SelectedDimType = dt;
            if (map.TryGetValue("SelectedTitleBlock", out string tb) && vm.TitleBlocks.Contains(tb))
                vm.SelectedTitleBlock = tb;
        }

        private static void WriteSafe(string path, string[] lines)
        {
            Directory.CreateDirectory(DefaultDir);
            File.WriteAllLines(path, lines);
        }

        private static Dictionary<string, string> ReadSafe(string path)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return map;
                foreach (var line in File.ReadAllLines(path))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
                }
            }
            catch { }
            return map;
        }

        private static bool TryGetBool(Dictionary<string, string> map, string key, out bool value)
        {
            value = false;
            return map.TryGetValue(key, out string raw) && bool.TryParse(raw, out value);
        }

        private static bool TryGetInt(Dictionary<string, string> map, string key, out int value)
        {
            value = 0;
            return map.TryGetValue(key, out string raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryGetDouble(Dictionary<string, string> map, string key, out double value)
        {
            value = 0;
            return map.TryGetValue(key, out string raw) && double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryGetEnum<T>(Dictionary<string, string> map, string key, out T value) where T : struct
        {
            value = default(T);
            return map.TryGetValue(key, out string raw) && Enum.TryParse(raw, ignoreCase: true, out value);
        }
    }
}

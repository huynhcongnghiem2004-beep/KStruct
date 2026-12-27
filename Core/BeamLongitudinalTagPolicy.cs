using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KStruct.Core
{
    public enum BeamRebarRole
    {
        Unknown = 0,
        Stirrup = 1,
        TopMain = 2,
        BottomMain = 3,
        TopExtraSupport = 4,
        BottomExtraMidSpan = 5,
        StructuralSkin = 6
    }

    public sealed class BeamTagRect2D
    {
        public double MinU { get; set; }
        public double MaxU { get; set; }
        public double MinV { get; set; }
        public double MaxV { get; set; }
        public string Kind { get; set; }

        public bool Overlaps(BeamTagRect2D other, double padding = 0.0)
        {
            if (other == null) return false;
            return MaxU + padding > other.MinU &&
                   other.MaxU + padding > MinU &&
                   MaxV + padding > other.MinV &&
                   other.MaxV + padding > MinV;
        }
    }

    public sealed class BeamRebarCandidate2D
    {
        public long RebarId { get; set; }
        public BeamRebarRole ExplicitRole { get; set; }
        public bool IsStirrupShape { get; set; }
        public double DiameterMm { get; set; }
        public double? SpacingMm { get; set; }
        public int Quantity { get; set; }
        public double MinU { get; set; }
        public double MaxU { get; set; }
        public double MinV { get; set; }
        public double MaxV { get; set; }
        public double AnchorU { get; set; }
        public double AnchorV { get; set; }
        /// <summary>-1 for Left Free End, +1 for Right Free End, 0 when not specified.</summary>
        public int FreeEndSide { get; set; }
        public double FreeEndU { get; set; }
        public string FreeEndReason { get; set; }
        public string Mark { get; set; }
        public string Comments { get; set; }
    }

    public sealed class BeamLongitudinalTagTarget
    {
        public string GroupKey { get; set; }
        public long RebarId { get; set; }
        public List<long> CoveredRebarIds { get; set; } = new List<long>();
        public BeamRebarRole Role { get; set; }
        public double DiameterMm { get; set; }
        public double? SpacingMm { get; set; }
        public int Quantity { get; set; }
        public string Label { get; set; }
        public double ZoneMinU { get; set; }
        public double ZoneMaxU { get; set; }
        public double AnchorU { get; set; }
        public double AnchorV { get; set; }
        public double HeadU { get; set; }
        public double HeadV { get; set; }
        public int Tier { get; set; }
        public int Row { get; set; }
        public bool PlaceAbove { get; set; }
        public bool NeedsLeader { get; set; } = true;
        /// <summary>-1 Left Free End, +1 Right Free End, 0 non-free-end.</summary>
        public int FreeEndSide { get; set; }
        public string FreeEndReason { get; set; }
        public BeamTagRect2D EstimatedBox { get; set; }
    }

    public sealed class BeamLongitudinalTagOptions
    {
        public double BeamMinU { get; set; }
        public double BeamMaxU { get; set; }
        public double BeamMinV { get; set; }
        public double BeamMaxV { get; set; }
        public double AboveOffset { get; set; }
        public double BelowOffset { get; set; }
        public double BottomDimensionClearance { get; set; }
        public double TopDimensionClearance { get; set; }
        public double RowGap { get; set; }
        public double TagWidth { get; set; }
        public double TagHeight { get; set; }
        public double HorizontalGap { get; set; }
        public double FreeEndOutset { get; set; }
        public double StirrupZoneGapTolerance { get; set; }
        public IList<BeamTagRect2D> Obstacles { get; set; } = new List<BeamTagRect2D>();
    }

    public sealed class BeamLongitudinalTagPlan
    {
        public List<BeamLongitudinalTagTarget> Targets { get; set; } = new List<BeamLongitudinalTagTarget>();
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public sealed class BeamLongitudinalTagAudit
    {
        public int ExpectedGroupCount { get; set; }
        public int PlacedTagCount { get; set; }
        public List<string> MissingGroups { get; set; } = new List<string>();
        public List<string> DuplicateWarnings { get; set; } = new List<string>();
        public List<string> OverlapWarnings { get; set; } = new List<string>();
        public List<string> ParameterWarnings { get; set; } = new List<string>();

        public bool IsClean =>
            MissingGroups.Count == 0 &&
            DuplicateWarnings.Count == 0 &&
            OverlapWarnings.Count == 0 &&
            ParameterWarnings.Count == 0;
    }

    /// <summary>
    /// Pure view-space classification, zone-preserving grouping, layout, and audit policy
    /// for longitudinal beam reinforcement tags. All coordinates use a single consistent unit.
    /// </summary>
    public static class BeamLongitudinalTagPolicy
    {
        public static BeamRebarRole Classify(
            BeamRebarCandidate2D candidate,
            double beamMinU,
            double beamMaxU,
            double beamMinV,
            double beamMaxV)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            if (candidate.ExplicitRole != BeamRebarRole.Unknown)
                return candidate.ExplicitRole;
            if (candidate.IsStirrupShape)
                return BeamRebarRole.Stirrup;

            double beamLen = beamMaxU - beamMinU;
            double beamH = beamMaxV - beamMinV;
            if (beamLen <= 1e-9 || beamH <= 1e-9)
                return BeamRebarRole.Unknown;

            double barCenterV = (candidate.MinV + candidate.MaxV) * 0.5;
            double relV = (barCenterV - beamMinV) / beamH;
            double barLen = Math.Max(0.0, candidate.MaxU - candidate.MinU);
            double coverage = barLen / beamLen;

            // Middle band -> constructive / skin bars (thép cấu tạo / thép giá)
            if (relV >= 0.25 && relV <= 0.75)
                return BeamRebarRole.StructuralSkin;

            // Upper band -> top main (full-length) vs top extra at supports
            if (relV > 0.75)
                return coverage >= 0.80 ? BeamRebarRole.TopMain : BeamRebarRole.TopExtraSupport;

            // Lower band -> bottom main (full-length) vs bottom extra at mid-span
            return coverage >= 0.80 ? BeamRebarRole.BottomMain : BeamRebarRole.BottomExtraMidSpan;
        }

        public static string FormatLabel(BeamRebarRole role, double diameterMm, double? spacingMm, int quantity)
        {
            string d = diameterMm > 0
                ? Math.Round(diameterMm, 0).ToString("0", CultureInfo.InvariantCulture)
                : "?";
            if (role == BeamRebarRole.Stirrup)
            {
                string s = spacingMm.HasValue && spacingMm.Value > 0
                    ? Math.Round(spacingMm.Value, 0).ToString("0", CultureInfo.InvariantCulture)
                    : "?";
                return "\u00D8" + d + "a" + s;
            }
            string q = quantity > 0 ? quantity.ToString(CultureInfo.InvariantCulture) : "?";
            return q + "\u00D8" + d;
        }

        public static BeamLongitudinalTagPlan PlanLayout(
            IEnumerable<BeamRebarCandidate2D> candidates,
            BeamLongitudinalTagOptions options)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (options == null) throw new ArgumentNullException(nameof(options));

            var plan = new BeamLongitudinalTagPlan();
            var list = candidates.Where(c => c != null).ToList();
            if (list.Count == 0) return plan;

            var stirrups = new List<BeamRebarCandidate2D>();
            var longitudinal = new List<Tuple<BeamRebarCandidate2D, BeamRebarRole>>();

            foreach (var c in list)
            {
                BeamRebarRole role = Classify(c, options.BeamMinU, options.BeamMaxU, options.BeamMinV, options.BeamMaxV);
                if (role == BeamRebarRole.Unknown)
                {
                    plan.Errors.Add("Rebar " + c.RebarId + ": không xác định được nhóm thép để gắn Tag.");
                    continue;
                }
                if (c.DiameterMm <= 0)
                {
                    plan.Warnings.Add("Rebar " + c.RebarId + ": thiếu thông số đường kính từ mô hình Revit.");
                }
                if (role == BeamRebarRole.Stirrup)
                {
                    if (!c.SpacingMm.HasValue || c.SpacingMm.Value <= 0)
                        plan.Warnings.Add("Rebar " + c.RebarId + ": thiếu khoảng cách đai (a) từ mô hình Revit.");
                    stirrups.Add(c);
                }
                else
                {
                    if (c.Quantity <= 0)
                        plan.Warnings.Add("Rebar " + c.RebarId + ": thiếu số lượng thanh từ mô hình Revit.");
                    longitudinal.Add(Tuple.Create(c, role));
                }
            }

            // 1. Build distinct stirrup zones: NEVER merge different diameter/spacing or non-adjacent zones!
            var stirrupTargets = BuildStirrupZones(stirrups, options.StirrupZoneGapTolerance);

            // 2. Build longitudinal targets: preserve role, diameter, and quantity separation.
            var longTargets = BuildLongitudinalGroups(longitudinal, options);

            // Split into visual bands:
            // - Top longitudinal (TopMain + TopExtraSupport): above beam top, row 0
            // - Stirrups: above beam top, aligned horizontal row above top longitudinal tags
            // - Bottom longitudinal (BottomMain + BottomExtraMidSpan): below beam bottom & dim band
            // - StructuralSkin: below bottom longitudinal band (or separate row above/below avoiding beam web)
            var topLong = longTargets
                .Where(t => t.Role == BeamRebarRole.TopMain || t.Role == BeamRebarRole.TopExtraSupport)
                .OrderBy(t => t.AnchorU)
                .ToList();
            var botLong = longTargets
                .Where(t => t.Role == BeamRebarRole.BottomMain || t.Role == BeamRebarRole.BottomExtraMidSpan)
                .OrderBy(t => t.AnchorU)
                .ToList();
            var skinBars = longTargets
                .Where(t => t.Role == BeamRebarRole.StructuralSkin)
                .OrderBy(t => t.AnchorU)
                .ToList();

            var placedBoxes = new List<BeamTagRect2D>();
            if (options.Obstacles != null)
                placedBoxes.AddRange(options.Obstacles.Where(o => o != null));

            double beamOutlinePad = Math.Max(options.TagHeight * 0.1, options.RowGap * 0.1);
            var beamObstacle = new BeamTagRect2D
            {
                MinU = options.BeamMinU,
                MaxU = options.BeamMaxU,
                MinV = options.BeamMinV - beamOutlinePad,
                MaxV = options.BeamMaxV + beamOutlinePad,
                Kind = "BeamOutline"
            };
            placedBoxes.Add(beamObstacle);

            // ZONE B: Top longitudinal bars close to the top face with short leaders.
            double topBaseV = options.BeamMaxV + Math.Max(options.AboveOffset, options.TopDimensionClearance);
            int topMaxRow = PlaceBand(topLong, true, topBaseV, 0, options, placedBoxes, needsLeader: true, keepSingleRow: false);

            // ZONE A: Stirrup zone tags on a single unified horizontal baseline ABOVE ZONE B, WITHOUT long leaders.
            double stirrupBaseV = topLong.Count > 0
                ? topBaseV + (topMaxRow + 1) * options.RowGap
                : topBaseV;
            PlaceBand(stirrupTargets, true, stirrupBaseV, 1, options, placedBoxes, needsLeader: false, keepSingleRow: true);

            // ZONE C: Bottom longitudinal bars close below the beam, avoiding actual dimension boxes (ZONE D).
            double bottomBaseV = options.BeamMinV - Math.Max(options.BelowOffset, options.BottomDimensionClearance);
            int botMaxRow = PlaceBand(botLong, false, bottomBaseV, 2, options, placedBoxes, needsLeader: true, keepSingleRow: false);

            // Structural skin bars on their own row below bottom longitudinal bars so beam web stays clear.
            double skinBaseV = botLong.Count > 0
                ? bottomBaseV - (botMaxRow + 1) * options.RowGap
                : bottomBaseV;
            PlaceBand(skinBars, false, skinBaseV, 3, options, placedBoxes, needsLeader: true, keepSingleRow: false);

            plan.Targets.AddRange(stirrupTargets);
            plan.Targets.AddRange(topLong);
            plan.Targets.AddRange(botLong);
            plan.Targets.AddRange(skinBars);
            return plan;
        }

        private static List<BeamLongitudinalTagTarget> BuildStirrupZones(
            List<BeamRebarCandidate2D> stirrups,
            double mergeOverlapTol)
        {
            var zones = new List<BeamLongitudinalTagTarget>();
            double tol = Math.Max(0.0, mergeOverlapTol);

            // Sort strictly left-to-right by zone start so alternating zones (e.g. a100, a200, a100) stay separate.
            var ordered = stirrups
                .OrderBy(s => s.MinU)
                .ThenBy(s => s.MaxU)
                .ThenBy(s => s.RebarId)
                .ToList();

            foreach (var s in ordered)
            {
                double dKey = Math.Round(s.DiameterMm, 1);
                double spKey = s.SpacingMm.HasValue ? Math.Round(s.SpacingMm.Value, 1) : -1.0;

                // Only deduplicate if the previous zone is the EXACT SAME diameter & spacing AND physically overlaps/matches.
                var match = zones.FirstOrDefault(z =>
                    Math.Abs(Math.Round(z.DiameterMm, 1) - dKey) < 0.1 &&
                    Math.Abs((z.SpacingMm.HasValue ? Math.Round(z.SpacingMm.Value, 1) : -1.0) - spKey) < 0.1 &&
                    s.MinU <= z.ZoneMaxU + tol &&
                    z.ZoneMinU <= s.MaxU + tol &&
                    !HasDifferentStirrupBetween(ordered, z.ZoneMinU, z.ZoneMaxU, s.MinU, s.MaxU, dKey, spKey));

                if (match != null)
                {
                    match.CoveredRebarIds.Add(s.RebarId);
                    match.ZoneMinU = Math.Min(match.ZoneMinU, s.MinU);
                    match.ZoneMaxU = Math.Max(match.ZoneMaxU, s.MaxU);
                    match.AnchorU = (match.ZoneMinU + match.ZoneMaxU) * 0.5;
                    match.AnchorV = Math.Max(match.AnchorV, s.MaxV);
                    match.Quantity += Math.Max(0, s.Quantity);
                }
                else
                {
                    double centerU = (s.MinU + s.MaxU) * 0.5;
                    string label = FormatLabel(BeamRebarRole.Stirrup, s.DiameterMm, s.SpacingMm, s.Quantity);
                    string key = "Stirrup|" + dKey.ToString(CultureInfo.InvariantCulture) + "|" +
                                 spKey.ToString(CultureInfo.InvariantCulture) + "|" + zones.Count;
                    zones.Add(new BeamLongitudinalTagTarget
                    {
                        GroupKey = key,
                        RebarId = s.RebarId,
                        CoveredRebarIds = new List<long> { s.RebarId },
                        Role = BeamRebarRole.Stirrup,
                        DiameterMm = s.DiameterMm,
                        SpacingMm = s.SpacingMm,
                        Quantity = s.Quantity,
                        Label = label,
                        ZoneMinU = s.MinU,
                        ZoneMaxU = s.MaxU,
                        AnchorU = centerU,
                        AnchorV = s.MaxV
                    });
                }
            }

            // Ensure HeadU defaults to zone center.
            foreach (var z in zones)
                z.HeadU = z.AnchorU;

            return zones;
        }

        private static bool HasDifferentStirrupBetween(
            List<BeamRebarCandidate2D> all,
            double zMinU,
            double zMaxU,
            double sMinU,
            double sMaxU,
            double dKey,
            double spKey)
        {
            double lo = Math.Min(zMaxU, sMaxU);
            double hi = Math.Max(zMinU, sMinU);
            if (hi <= lo) return false;
            return all.Any(other =>
            {
                double od = Math.Round(other.DiameterMm, 1);
                double osp = other.SpacingMm.HasValue ? Math.Round(other.SpacingMm.Value, 1) : -1.0;
                bool differentSpec = Math.Abs(od - dKey) >= 0.1 || Math.Abs(osp - spKey) >= 0.1;
                if (!differentSpec) return false;
                double mid = (other.MinU + other.MaxU) * 0.5;
                return mid > lo && mid < hi;
            });
        }

        private static List<BeamLongitudinalTagTarget> BuildLongitudinalGroups(
            List<Tuple<BeamRebarCandidate2D, BeamRebarRole>> longitudinal,
            BeamLongitudinalTagOptions options)
        {
            var targets = new List<BeamLongitudinalTagTarget>();
            double tolU = Math.Max(options.RowGap * 0.5, 1e-6);
            double tolV = Math.Max(options.TagHeight * 0.5, 1e-6);

            foreach (var item in longitudinal.OrderBy(x => x.Item2).ThenBy(x => x.Item1.MinU).ThenBy(x => x.Item1.RebarId))
            {
                var c = item.Item1;
                var role = item.Item2;
                double dKey = Math.Round(c.DiameterMm, 1);

                // Deduplicate only identical role + diameter + quantity overlapping in both U and V.
                var existing = targets.FirstOrDefault(t =>
                    t.Role == role &&
                    Math.Abs(Math.Round(t.DiameterMm, 1) - dKey) < 0.1 &&
                    t.Quantity == c.Quantity &&
                    Math.Abs(t.AnchorV - c.AnchorV) <= tolV &&
                    Math.Abs(t.ZoneMinU - c.MinU) <= tolU &&
                    Math.Abs(t.ZoneMaxU - c.MaxU) <= tolU);

                if (existing != null)
                {
                    existing.CoveredRebarIds.Add(c.RebarId);
                    continue;
                }

                string label = FormatLabel(role, c.DiameterMm, null, c.Quantity);
                string key = role + "|" + dKey.ToString(CultureInfo.InvariantCulture) + "|" +
                             c.Quantity.ToString(CultureInfo.InvariantCulture) + "|" + targets.Count;
                double beamSpan = options.BeamMaxU - options.BeamMinU;
                double anchorU;
                int effectiveFreeEndSide = c.FreeEndSide;
                if (role == BeamRebarRole.TopMain && beamSpan > 1e-9)
                {
                    // Rule 4: Tag top main longitudinal rebar at mid-span of the beam.
                    anchorU = Clamp(options.BeamMinU + beamSpan * 0.5, c.MinU, c.MaxU);
                    effectiveFreeEndSide = 0;
                }
                else if (role == BeamRebarRole.BottomMain && beamSpan > 1e-9)
                {
                    // Rule 5: Tag bottom main longitudinal rebar at 1/3 of the beam span.
                    anchorU = Clamp(options.BeamMinU + beamSpan / 3.0, c.MinU, c.MaxU);
                    effectiveFreeEndSide = 0;
                }
                else
                {
                    anchorU = c.FreeEndSide != 0 ? c.FreeEndU : Clamp(c.AnchorU, c.MinU, c.MaxU);
                }
                double headU = effectiveFreeEndSide < 0
                    ? anchorU - Math.Max(0.0, options.FreeEndOutset)
                    : (effectiveFreeEndSide > 0 ? anchorU + Math.Max(0.0, options.FreeEndOutset) : anchorU);
                targets.Add(new BeamLongitudinalTagTarget
                {
                    GroupKey = key,
                    RebarId = c.RebarId,
                    CoveredRebarIds = new List<long> { c.RebarId },
                    Role = role,
                    DiameterMm = c.DiameterMm,
                    SpacingMm = null,
                    Quantity = c.Quantity,
                    Label = label,
                    ZoneMinU = c.MinU,
                    ZoneMaxU = c.MaxU,
                    AnchorU = anchorU,
                    AnchorV = c.AnchorV,
                    HeadU = headU,
                    FreeEndSide = effectiveFreeEndSide,
                    FreeEndReason = c.FreeEndReason
                });
            }

            return targets;
        }

        private static int PlaceBand(
            List<BeamLongitudinalTagTarget> targets,
            bool placeAbove,
            double baseV,
            int tier,
            BeamLongitudinalTagOptions options,
            List<BeamTagRect2D> placedBoxes,
            bool needsLeader = true,
            bool keepSingleRow = false)
        {
            if (targets.Count == 0) return 0;

            double halfW = Math.Max(1e-6, options.TagWidth * 0.5);
            double halfH = Math.Max(1e-6, options.TagHeight * 0.5);
            double pad = Math.Max(0.0, options.HorizontalGap * 0.5);
            double sign = placeAbove ? 1.0 : -1.0;
            int maxRowUsed = 0;

            var ordered = targets.OrderBy(t => t.AnchorU).ThenBy(t => t.RebarId).ToList();

            // When keepSingleRow is true (ZONE A: Stirrup Tags), keep all tags on one shared horizontal baseline.
            // If two adjacent zone tags collide horizontally, nudge them apart along U while preserving left-to-right order.
            if (keepSingleRow)
            {
                double minCenterStep = options.TagWidth + options.HorizontalGap;
                double[] headUs = ordered.Select(t => t.AnchorU).ToArray();
                for (int i = 1; i < headUs.Length; i++)
                {
                    if (headUs[i] - headUs[i - 1] < minCenterStep)
                        headUs[i] = headUs[i - 1] + minCenterStep;
                }
                // Check if the whole single row overlaps an obstacle; if so, lift the ENTIRE row together so it stays aligned.
                int sharedRow = 0;
                while (sharedRow < 16)
                {
                    double candidateV = baseV + sign * sharedRow * options.RowGap;
                    bool anyOverlap = false;
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var testBox = new BeamTagRect2D
                        {
                            MinU = headUs[i] - halfW,
                            MaxU = headUs[i] + halfW,
                            MinV = candidateV - halfH,
                            MaxV = candidateV + halfH,
                            Kind = "Tag:" + ordered[i].GroupKey
                        };
                        if (placedBoxes.Any(existing => existing.Overlaps(testBox, pad)))
                        {
                            anyOverlap = true;
                            break;
                        }
                    }
                    if (!anyOverlap) break;
                    sharedRow++;
                }

                double finalV = baseV + sign * sharedRow * options.RowGap;
                for (int i = 0; i < ordered.Count; i++)
                {
                    var target = ordered[i];
                    target.Tier = tier;
                    target.PlaceAbove = placeAbove;
                    target.NeedsLeader = needsLeader;
                    target.HeadU = headUs[i];
                    target.HeadV = finalV;
                    target.Row = sharedRow;
                    target.EstimatedBox = new BeamTagRect2D
                    {
                        MinU = target.HeadU - halfW,
                        MaxU = target.HeadU + halfW,
                        MinV = finalV - halfH,
                        MaxV = finalV + halfH,
                        Kind = "Tag:" + target.GroupKey
                    };
                    placedBoxes.Add(target.EstimatedBox);
                }
                return sharedRow;
            }

            foreach (var target in ordered)
            {
                target.Tier = tier;
                target.PlaceAbove = placeAbove;
                target.NeedsLeader = needsLeader;
                // Preserve Free End horizontal side strictly: NEVER reset HeadU to AnchorU when FreeEndSide != 0.
                if (target.FreeEndSide == 0)
                    target.HeadU = target.AnchorU;

                int row = 0;
                BeamTagRect2D box = null;
                while (row < 32)
                {
                    double candidateV = baseV + sign * row * options.RowGap;
                    box = new BeamTagRect2D
                    {
                        MinU = target.HeadU - halfW,
                        MaxU = target.HeadU + halfW,
                        MinV = candidateV - halfH,
                        MaxV = candidateV + halfH,
                        Kind = "Tag:" + target.GroupKey
                    };
                    bool collides = placedBoxes.Any(existing => existing.Overlaps(box, pad));
                    if (!collides)
                    {
                        target.HeadV = candidateV;
                        target.Row = row;
                        break;
                    }
                    row++;
                }

                if (box != null && target.Row == 0 && row >= 32)
                {
                    double fallbackV = baseV + sign * 32 * options.RowGap;
                    target.HeadV = fallbackV;
                    target.Row = 32;
                    box.MinV = fallbackV - halfH;
                    box.MaxV = fallbackV + halfH;
                }

                if (target.Row > maxRowUsed) maxRowUsed = target.Row;
                target.EstimatedBox = box;
                placedBoxes.Add(box);
            }

            return maxRowUsed;
        }

        public static BeamLongitudinalTagAudit Validate(
            BeamLongitudinalTagPlan plan,
            IEnumerable<string> successfullyPlacedGroupKeys,
            double overlapPadding = 0.0)
        {
            var audit = new BeamLongitudinalTagAudit();
            if (plan == null) return audit;

            var placedSet = new HashSet<string>(successfullyPlacedGroupKeys ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            audit.ExpectedGroupCount = plan.Targets.Count;
            audit.PlacedTagCount = placedSet.Count;

            audit.ParameterWarnings.AddRange(plan.Errors);
            audit.ParameterWarnings.AddRange(plan.Warnings);

            // 1. Missing groups
            foreach (var t in plan.Targets)
            {
                if (!placedSet.Contains(t.GroupKey))
                    audit.MissingGroups.Add(t.Label + " (Rebar " + t.RebarId + ", " + t.Role + ")");
            }

            // 2. Duplicate stirrup zone or group keys
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in plan.Targets)
            {
                if (!seenKeys.Add(t.GroupKey))
                    audit.DuplicateWarnings.Add("Trùng nhóm Tag: " + t.GroupKey);
            }

            // 3. Overlapping placed tag boxes
            var placedTargets = plan.Targets.Where(t => placedSet.Contains(t.GroupKey) && t.EstimatedBox != null).ToList();
            for (int i = 0; i < placedTargets.Count; i++)
            {
                for (int j = i + 1; j < placedTargets.Count; j++)
                {
                    if (placedTargets[i].EstimatedBox.Overlaps(placedTargets[j].EstimatedBox, overlapPadding))
                    {
                        audit.OverlapWarnings.Add(
                            "Chồng lấn Tag: " + placedTargets[i].Label + " (#" + placedTargets[i].RebarId + ") & " +
                            placedTargets[j].Label + " (#" + placedTargets[j].RebarId + ")");
                    }
                }
            }

            return audit;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (max < min) return value;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        /// <summary>
        /// Standard horizontal paper offset (in ViewScale multiples) for L-shaped rebar tag leaders.
        /// Default 10 * ViewScale avoids T-shaped crossing on @BSA3-RT_BOT families.
        /// </summary>
        public const double StandardLeaderHorizontalPaperMm = 10.0;

        /// <summary>
        /// Standard paper-space vertical ray offsets (in mm on paper) relative to beam top/bottom edges.
        /// </summary>
        public static double StandardTagRayV(
            BeamRebarRole role,
            double refTopV,
            double refBotV,
            double onePaperMmUnit,
            bool stirrupAbove = true)
        {
            switch (role)
            {
                case BeamRebarRole.TopExtraSupport:
                    return refTopV + 10.0 * onePaperMmUnit;
                case BeamRebarRole.TopMain:
                    return refTopV + 16.0 * onePaperMmUnit;
                case BeamRebarRole.BottomExtraMidSpan:
                    return refBotV - 10.0 * onePaperMmUnit;
                case BeamRebarRole.BottomMain:
                    return refBotV - 16.0 * onePaperMmUnit;
                case BeamRebarRole.Stirrup:
                    return stirrupAbove
                        ? refTopV + 22.0 * onePaperMmUnit
                        : refBotV - 22.0 * onePaperMmUnit;
                default:
                    return refBotV - 16.0 * onePaperMmUnit;
            }
        }

        /// <summary>
        /// Computes TagHead.U from LeaderEnd.U for an exact 90-degree L-leader:
        /// right (side >= 0) adds dxOffset; left (side < 0) subtracts dxOffset.
        /// </summary>
        public static double StandardLeaderHeadU(double leaderEndU, int side, double onePaperMmUnit,
            double paperFactor = StandardLeaderHorizontalPaperMm)
        {
            double dx = Math.Max(0.0, paperFactor) * onePaperMmUnit;
            return side < 0 ? leaderEndU - dx : leaderEndU + dx;
        }

        /// <summary>
        /// Locks LeaderEnd.U strictly inside [barMinU + endInset, barMaxU - endInset].
        /// When the bar is shorter than 2 * endInset, returns the bar midpoint.
        /// </summary>
        public static double ClampAnchorToBar(double anchorU, double barMinU, double barMaxU, double endInset)
        {
            double lo = barMinU + Math.Max(0.0, endInset);
            double hi = barMaxU - Math.Max(0.0, endInset);
            if (hi < lo)
                return (barMinU + barMaxU) * 0.5;
            return Clamp(anchorU, lo, hi);
        }

        /// <summary>
        /// Chooses which side of an interior column support to place a TopExtraSupport tag:
        /// -1 (LEFT) if the left extension beyond the column is strictly longer,
        /// +1 (RIGHT) otherwise (including ties).
        /// </summary>
        public static int ChooseInteriorSupportSide(double barMinU, double barMaxU, double colMinU, double colMaxU)
        {
            double leftExt = Math.Max(0.0, colMinU - barMinU);
            double rightExt = Math.Max(0.0, barMaxU - colMaxU);
            return leftExt > rightExt + 1e-6 ? -1 : 1;
        }

        /// <summary>
        /// Ensures an anchor U lies inside [minValidU, maxValidU] and outside all [MinU, MaxU] no-go intervals.
        /// If desiredU falls inside a no-go interval, picks the center of the widest valid free gap
        /// (breaking ties by proximity to desiredU).
        /// </summary>
        public static double ResolveSafeAnchorU(
            double desiredU,
            double minValidU,
            double maxValidU,
            IEnumerable<BeamTagRect2D> noGoIntervals)
        {
            if (maxValidU <= minValidU + 1e-9)
                return (minValidU + maxValidU) * 0.5;

            double clamped = Clamp(desiredU, minValidU, maxValidU);
            var blocked = (noGoIntervals ?? Enumerable.Empty<BeamTagRect2D>())
                .Where(r => r != null && r.MaxU > minValidU && r.MinU < maxValidU)
                .OrderBy(r => r.MinU)
                .ThenBy(r => r.MaxU)
                .ToList();

            if (blocked.Count == 0)
                return clamped;

            bool isBlocked = blocked.Any(r => clamped >= r.MinU && clamped <= r.MaxU);
            if (!isBlocked)
                return clamped;

            var gaps = new List<Tuple<double, double>>();
            double cur = minValidU;
            foreach (var b in blocked)
            {
                if (b.MinU > cur + 1e-6)
                    gaps.Add(Tuple.Create(cur, Math.Min(b.MinU, maxValidU)));
                if (b.MaxU > cur)
                    cur = b.MaxU;
            }
            if (maxValidU > cur + 1e-6)
                gaps.Add(Tuple.Create(cur, maxValidU));

            if (gaps.Count == 0)
                return clamped;

            var best = gaps
                .OrderByDescending(g => g.Item2 - g.Item1)
                .ThenBy(g => Math.Abs((g.Item1 + g.Item2) * 0.5 - clamped))
                .First();
            return (best.Item1 + best.Item2) * 0.5;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Application.Services
{
    /// <summary>
    /// Simple dependency-free key=value preset store (deterministic and human-readable).
    /// </summary>
    public sealed class FilePresetStore : IPresetStore
    {
        private readonly string _dir;

        public FilePresetStore(string directory)
        {
            _dir = directory;
            Directory.CreateDirectory(_dir);
        }

        public void Save(string presetId, BarSpec spec)
        {
            if (string.IsNullOrWhiteSpace(presetId)) throw new ArgumentException("PresetId is required.");
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            var safe = Sanitize(presetId);
            var lines = new[]
            {
                $"BarTypeRef={spec.BarTypeRef}",
                $"NominalDiameterMm={spec.NominalDiameterMm.ToString(CultureInfo.InvariantCulture)}",
                $"ModelDiameterMm={spec.ModelDiameterMm.ToString(CultureInfo.InvariantCulture)}",
                $"ShapeKey={spec.ShapeKey}",
                $"Role={spec.Role}",
                $"Position={spec.Position}",
                $"CoverTopMm={spec.CoverTopMm.ToString(CultureInfo.InvariantCulture)}",
                $"CoverBottomMm={spec.CoverBottomMm.ToString(CultureInfo.InvariantCulture)}",
                $"CoverSideMm={spec.CoverSideMm.ToString(CultureInfo.InvariantCulture)}",
                $"SpacingRule={spec.SpacingRule}",
                $"SpacingMm={spec.SpacingMm.ToString(CultureInfo.InvariantCulture)}",
                $"L1Mm={spec.L1Mm.ToString(CultureInfo.InvariantCulture)}",
                $"L2Mm={spec.L2Mm.ToString(CultureInfo.InvariantCulture)}",
                $"EL1Mm={spec.EL1Mm.ToString(CultureInfo.InvariantCulture)}",
                $"EL2Mm={spec.EL2Mm.ToString(CultureInfo.InvariantCulture)}",
                $"LayerOrder={spec.LayerOrder}"
            };
            File.WriteAllLines(Path.Combine(_dir, safe + ".preset"), lines);
        }

        public BarSpec Load(string presetId)
        {
            var path = Path.Combine(_dir, Sanitize(presetId) + ".preset");
            if (!File.Exists(path)) return null;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(path))
            {
                int idx = line.IndexOf('=');
                if (idx <= 0) continue;
                map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
            }

            var spec = new BarSpec { PresetId = presetId };
            if (map.TryGetValue("BarTypeRef", out var bt)) spec.BarTypeRef = bt;
            if (map.TryGetValue("NominalDiameterMm", out var nd) && double.TryParse(nd, NumberStyles.Any, CultureInfo.InvariantCulture, out var ndv)) spec.NominalDiameterMm = ndv;
            if (map.TryGetValue("ModelDiameterMm", out var md) && double.TryParse(md, NumberStyles.Any, CultureInfo.InvariantCulture, out var mdv)) spec.ModelDiameterMm = mdv;
            if (map.TryGetValue("ShapeKey", out var sk) && Enum.TryParse(sk, out ShapeKey skv)) spec.ShapeKey = skv;
            if (map.TryGetValue("Role", out var rl) && Enum.TryParse(rl, out LayerRole rlv)) spec.Role = rlv;
            if (map.TryGetValue("Position", out var ps) && Enum.TryParse(ps, out BarPosition psv)) spec.Position = psv;
            if (map.TryGetValue("CoverTopMm", out var ct) && double.TryParse(ct, NumberStyles.Any, CultureInfo.InvariantCulture, out var ctv)) spec.CoverTopMm = ctv;
            if (map.TryGetValue("CoverBottomMm", out var cb) && double.TryParse(cb, NumberStyles.Any, CultureInfo.InvariantCulture, out var cbv)) spec.CoverBottomMm = cbv;
            if (map.TryGetValue("CoverSideMm", out var cs) && double.TryParse(cs, NumberStyles.Any, CultureInfo.InvariantCulture, out var csv)) spec.CoverSideMm = csv;
            if (map.TryGetValue("SpacingRule", out var sr) && Enum.TryParse(sr, out SpacingRuleType srv)) spec.SpacingRule = srv;
            if (map.TryGetValue("SpacingMm", out var sp) && double.TryParse(sp, NumberStyles.Any, CultureInfo.InvariantCulture, out var spv)) spec.SpacingMm = spv;
            if (map.TryGetValue("L1Mm", out var l1) && double.TryParse(l1, NumberStyles.Any, CultureInfo.InvariantCulture, out var l1v)) spec.L1Mm = l1v;
            if (map.TryGetValue("L2Mm", out var l2) && double.TryParse(l2, NumberStyles.Any, CultureInfo.InvariantCulture, out var l2v)) spec.L2Mm = l2v;
            if (map.TryGetValue("EL1Mm", out var el1) && double.TryParse(el1, NumberStyles.Any, CultureInfo.InvariantCulture, out var el1v)) spec.EL1Mm = el1v;
            if (map.TryGetValue("EL2Mm", out var el2) && double.TryParse(el2, NumberStyles.Any, CultureInfo.InvariantCulture, out var el2v)) spec.EL2Mm = el2v;
            if (map.TryGetValue("LayerOrder", out var lo) && int.TryParse(lo, out var lov)) spec.LayerOrder = lov;
            return spec;
        }

        public List<string> ListIds()
        {
            if (!Directory.Exists(_dir)) return new List<string>();
            return Directory.GetFiles(_dir, "*.preset")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string Sanitize(string id)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) id = id.Replace(c, '_');
            return id;
        }
    }
}

using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Ownership
{
    public static class OwnershipHasher
    {
        public static string ComputeConfigHash(BarSpec spec)
        {
            if (spec == null) return string.Empty;
            var payload = string.Join("|", new[]
            {
                spec.BarTypeRef ?? string.Empty,
                spec.ShapeKey.ToString(),
                spec.Role.ToString(),
                spec.Position.ToString(),
                spec.NominalDiameterMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.ModelDiameterMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.CoverTopMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.CoverBottomMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.CoverSideMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.SpacingRule.ToString(),
                spec.SpacingMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.NumberOfPositions.ToString(CultureInfo.InvariantCulture),
                spec.LayerOrder.ToString(CultureInfo.InvariantCulture),
                spec.ExtensionMode.ToString(),
                spec.L1Mm.ToString("F3", CultureInfo.InvariantCulture),
                spec.L2Mm.ToString("F3", CultureInfo.InvariantCulture),
                spec.EL1Mm.ToString("F3", CultureInfo.InvariantCulture),
                spec.EL2Mm.ToString("F3", CultureInfo.InvariantCulture),
                spec.SpanLeftMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.SpanRightMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.SpanDivisorLeft.ToString(CultureInfo.InvariantCulture),
                spec.SpanDivisorRight.ToString(CultureInfo.InvariantCulture),
                spec.RoundingStepMm.ToString("F3", CultureInfo.InvariantCulture),
                spec.RoundingPolicy.ToString()
            });
            return Sha256Hex(payload);
        }

        public static string ComputeGeometryHash(SlabGeometryDto slab)
        {
            if (slab == null) return string.Empty;
            var sb = new StringBuilder();
            sb.Append(slab.HostUniqueId).Append('|');
            sb.Append(slab.ThicknessMm.ToString("F3", CultureInfo.InvariantCulture)).Append('|');
            foreach (var loop in slab.OuterLoops ?? Enumerable.Empty<PolygonLoop>())
            {
                sb.Append("O:");
                foreach (var p in loop.Vertices)
                    sb.Append(p.X.ToString("F2", CultureInfo.InvariantCulture)).Append(',').Append(p.Y.ToString("F2", CultureInfo.InvariantCulture)).Append(';');
            }
            foreach (var loop in slab.InnerLoops ?? Enumerable.Empty<PolygonLoop>())
            {
                sb.Append("H:");
                foreach (var p in loop.Vertices)
                    sb.Append(p.X.ToString("F2", CultureInfo.InvariantCulture)).Append(',').Append(p.Y.ToString("F2", CultureInfo.InvariantCulture)).Append(';');
            }
            return Sha256Hex(sb.ToString());
        }

        public static string BuildLogicalGroupId(string hostUid, string panelId, LayerRole role, ShapeKey shape)
        {
            return $"{hostUid}|{panelId}|{role}|{shape}";
        }

        private static string Sha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString().Substring(0, 16);
            }
        }
    }
}

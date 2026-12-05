using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeDocumentation
{
    // Rules for generated plan views and per-layer reinforcement notes.
    // IsPileCap is resolved from the host in Auto mode, or explicitly overridden by the user.
    internal static class FootingDrawingLayerPolicy
    {
        private static readonly string[] PileCapPhrases =
        {
            "pile cap", "pilecap", "pile_cap", "pile-cap",
            "đài cọc", "dai coc", "daicoc", "dai_coc", "dai-coc",
            "móng cọc", "mong coc", "mongcoc", "mong_coc", "mong-coc",
            "đế cọc", "de coc"
        };

        private static readonly HashSet<string> PileCapTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cọc", "coc", "pile", "piles", "đài", "pilecap", "daicoc", "mongcoc"
        };

        internal static bool DetectPileCap(string familyName, string typeName)
        {
            string combined = ((familyName ?? "") + " " + (typeName ?? "")).Trim();
            if (combined.Length == 0) return false;
            if (PileCapPhrases.Any(phrase => combined.IndexOf(phrase, StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            foreach (string token in Tokenize(combined))
                if (PileCapTokens.Contains(token)) return true;
            return false;
        }

        private static IEnumerable<string> Tokenize(string text)
        {
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool isWord = i < text.Length && char.IsLetterOrDigit(text[i]);
                if (isWord && start < 0) start = i;
                else if (!isWord && start >= 0)
                {
                    yield return text.Substring(start, i - start);
                    start = -1;
                }
            }
        }

        internal static bool IsPileCap(string mode, bool detected)
        {
            if (string.Equals(mode, "PileCap", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(mode, "Isolated", StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(mode) && !string.Equals(mode, "Auto", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Loại móng không hợp lệ: " + mode);
            return detected;
        }

        internal static bool CreatePlan(bool pileCap, bool top) => !top || pileCap;

        internal static bool CreateNote(bool masterEnabled, bool topEnabled, bool botEnabled, bool top, bool pileCap)
        {
            return masterEnabled && CreatePlan(pileCap, top) && (top ? topEnabled : botEnabled);
        }
    }
}

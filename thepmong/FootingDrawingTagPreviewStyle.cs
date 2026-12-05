using System;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal enum FoundationTagPreviewShape
    {
        None,
        Box,
        Circle,
        Leader,
        Plain
    }

    internal enum RebarMultiTagPreviewKind
    {
        None,
        Standard,
        Count,
        Bubble,
        Underline
    }

    // Read-only classifier for existing Tag Families already loaded in the Revit project.
    // Never creates, loads, or modifies any family or type.
    internal static class FootingDrawingTagPreviewStyle
    {
        internal static FoundationTagPreviewShape DetectFoundationTag(string familyName, string typeName)
        {
            string combined = ((familyName ?? "") + " " + (typeName ?? "")).Trim();
            if (combined.Length == 0) return FoundationTagPreviewShape.None;
            if (ContainsAny(combined, "circle", "tròn", "tron", "bubble", "oval", "round"))
                return FoundationTagPreviewShape.Circle;
            if (ContainsAny(combined, "leader", "underline", "gạch chân", "gach chan", "mũi tên", "mui ten", "arrow"))
                return FoundationTagPreviewShape.Leader;
            if (ContainsAny(combined, "plain", "no box", "nobox", "không khung", "khong khung", "text only"))
                return FoundationTagPreviewShape.Plain;
            return FoundationTagPreviewShape.Box;
        }

        internal static RebarMultiTagPreviewKind DetectRebarMultiTag(string mraTypeName, string childTagFamilyName, string childTagTypeName)
        {
            string combined = ((mraTypeName ?? "") + " " + (childTagFamilyName ?? "") + " " + (childTagTypeName ?? "")).Trim();
            if (combined.Length == 0) return RebarMultiTagPreviewKind.None;
            if (ContainsAny(combined, "bubble", "mark", "số hiệu", "so hieu", "circle", "tròn"))
                return RebarMultiTagPreviewKind.Bubble;
            if (ContainsAny(combined, "underline", "leader", "gạch chân", "mũi tên"))
                return RebarMultiTagPreviewKind.Underline;
            if (ContainsAny(combined, "count", "qty", "số lượng", "so luong", "n-ø", "nø", "sl"))
                return RebarMultiTagPreviewKind.Count;
            return RebarMultiTagPreviewKind.Standard;
        }

        internal static string DescribeFoundationShape(FoundationTagPreviewShape shape)
        {
            switch (shape)
            {
                case FoundationTagPreviewShape.Circle: return "Vòng tròn";
                case FoundationTagPreviewShape.Leader: return "Mũi tên + gạch chân";
                case FoundationTagPreviewShape.Plain: return "Chữ trơn";
                case FoundationTagPreviewShape.Box: return "Khung chữ nhật";
                default: return "Chưa chọn";
            }
        }

        internal static string DescribeRebarKind(RebarMultiTagPreviewKind kind)
        {
            switch (kind)
            {
                case RebarMultiTagPreviewKind.Bubble: return "Số hiệu + nØ-a";
                case RebarMultiTagPreviewKind.Underline: return "Leader gạch chân";
                case RebarMultiTagPreviewKind.Count: return "nØ-a";
                case RebarMultiTagPreviewKind.Standard: return "Ø-a";
                default: return "Chưa chọn";
            }
        }

        private static bool ContainsAny(string text, params string[] needles)
        {
            foreach (string needle in needles)
                if (text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}

using System;

namespace SDK_HD.KStruct.RevitPreview
{
    public enum ElementTagPreviewShape
    {
        None,
        Box,
        Circle,
        Leader,
        Plain
    }

    public enum RebarTagPreviewKind
    {
        None,
        Standard,
        Count,
        Bubble,
        Underline
    }

    // Pure, read-only classifier for existing Tag Families already loaded in a Revit project.
    // Shared across Footing, Column, and Beam Revit simulation previews.
    // Never creates, loads, or modifies any Revit family or type.
    public static class RevitTagStyleDetector
    {
        public static ElementTagPreviewShape DetectElementTag(string familyName, string typeName)
        {
            string combined = ((familyName ?? "") + " " + (typeName ?? "")).Trim();
            if (combined.Length == 0) return ElementTagPreviewShape.None;
            if (ContainsAny(combined, "circle", "tròn", "tron", "bubble", "oval", "round"))
                return ElementTagPreviewShape.Circle;
            if (ContainsAny(combined, "leader", "underline", "gạch chân", "gach chan", "mũi tên", "mui ten", "arrow"))
                return ElementTagPreviewShape.Leader;
            if (ContainsAny(combined, "plain", "no box", "nobox", "không khung", "khong khung", "text only"))
                return ElementTagPreviewShape.Plain;
            return ElementTagPreviewShape.Box;
        }

        public static RebarTagPreviewKind DetectRebarTag(string tagOrMraName, string childTagFamilyName = null, string childTagTypeName = null)
        {
            string combined = ((tagOrMraName ?? "") + " " + (childTagFamilyName ?? "") + " " + (childTagTypeName ?? "")).Trim();
            if (combined.Length == 0) return RebarTagPreviewKind.None;
            if (ContainsAny(combined, "bubble", "mark", "số hiệu", "so hieu", "circle", "tròn", "nhomthep"))
                return RebarTagPreviewKind.Bubble;
            if (ContainsAny(combined, "underline", "leader", "gạch chân", "mũi tên"))
                return RebarTagPreviewKind.Underline;
            if (ContainsAny(combined, "count", "qty", "số lượng", "so luong", "n-ø", "nø", "sl", "dk&kc"))
                return RebarTagPreviewKind.Count;
            return RebarTagPreviewKind.Standard;
        }

        public static string DescribeElementShape(ElementTagPreviewShape shape)
        {
            switch (shape)
            {
                case ElementTagPreviewShape.Circle: return "Vòng tròn";
                case ElementTagPreviewShape.Leader: return "Mũi tên + gạch chân";
                case ElementTagPreviewShape.Plain: return "Chữ trơn";
                case ElementTagPreviewShape.Box: return "Khung chữ nhật";
                default: return "Chưa chọn";
            }
        }

        public static string DescribeRebarKind(RebarTagPreviewKind kind)
        {
            switch (kind)
            {
                case RebarTagPreviewKind.Bubble: return "Số hiệu + nØ-a";
                case RebarTagPreviewKind.Underline: return "Leader gạch chân";
                case RebarTagPreviewKind.Count: return "nØ-a / ĐK&KC";
                case RebarTagPreviewKind.Standard: return "Ø-a";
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

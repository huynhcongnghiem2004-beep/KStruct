using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SDK_HD.KStruct.TemplateStandards
{
    public enum TemplateAssetStatus
    {
        Ok = 0,
        Warning = 1,
        Missing = 2
    }

    public sealed class TemplateProjectSnapshot
    {
        public string DocumentTitle { get; set; } = string.Empty;
        public List<double> RebarDiametersMm { get; set; } = new List<double>();
        public int RebarShapeCount { get; set; }
        public int Hook90StirrupCount { get; set; }
        public int Hook135StirrupCount { get; set; }
        public int RebarTagCount { get; set; }
        public int ColumnTagCount { get; set; }
        public int BeamTagCount { get; set; }
        public int FoundationTagCount { get; set; }
        public int DetailItemCount { get; set; }
        public bool HasBreakLineFamily { get; set; }
        public bool HasRebarDetail2DFamily { get; set; }
        public int TitleBlockCount { get; set; }
        public int SectionViewTemplateCount { get; set; }
        public int PlanViewTemplateCount { get; set; }
    }

    public sealed class TemplateCheckItem
    {
        public string GroupId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public TemplateAssetStatus Status { get; set; }
        public string Detail { get; set; } = string.Empty;
        public string AffectedModules { get; set; } = string.Empty;
    }

    public sealed class TemplateAuditReport
    {
        public string DocumentTitle { get; set; } = string.Empty;
        public List<TemplateCheckItem> Items { get; } = new List<TemplateCheckItem>();
        public int MissingCount => Items.Count(i => i.Status == TemplateAssetStatus.Missing);
        public int WarningCount => Items.Count(i => i.Status == TemplateAssetStatus.Warning);
        public int OkCount => Items.Count(i => i.Status == TemplateAssetStatus.Ok);
        public bool IsReadyForProduction => MissingCount == 0;

        public int ReadinessPercent
        {
            get
            {
                if (Items.Count == 0) return 100;
                double score = Items.Sum(i => i.Status == TemplateAssetStatus.Ok ? 1.0 : (i.Status == TemplateAssetStatus.Warning ? 0.5 : 0.0));
                return (int)Math.Round(100.0 * score / Items.Count);
            }
        }

        public string FormatSummaryText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Dự án: {(string.IsNullOrWhiteSpace(DocumentTitle) ? "(Chưa lưu)" : DocumentTitle)}");
            sb.AppendLine($"Mức độ sẵn sàng Template/Family: {ReadinessPercent}% (Đạt: {OkCount}, Cảnh báo: {WarningCount}, Thiếu: {MissingCount})");
            sb.AppendLine();
            foreach (var item in Items)
            {
                string tag = item.Status == TemplateAssetStatus.Ok ? "[ĐẠT]"
                    : (item.Status == TemplateAssetStatus.Warning ? "[CẢNH BÁO]" : "[THIẾU]");
                sb.AppendLine($"{tag} {item.Title}: {item.Detail} ({item.AffectedModules})");
            }
            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// Đánh giá mức độ đạt chuẩn bộ Family &amp; Template nội bộ của dự án Revit đối với 5 phân hệ KStruct.
    /// </summary>
    public static class KStructTemplateStandardEvaluator
    {
        public static readonly double[] RequiredTcvnDiametersMm = { 6, 8, 10, 12, 14, 16, 18, 20, 22, 25 };

        public static TemplateAuditReport Evaluate(TemplateProjectSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var report = new TemplateAuditReport { DocumentTitle = snapshot.DocumentTitle ?? string.Empty };

            // 1. RebarBarType TCVN
            var missingDiams = RequiredTcvnDiametersMm
                .Where(req => !snapshot.RebarDiametersMm.Any(d => Math.Abs(d - req) <= 0.35))
                .ToList();
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "rebar-bar-types",
                Title = "RebarBarType chuẩn TCVN (Ø6..Ø25)",
                Status = missingDiams.Count == 0
                    ? TemplateAssetStatus.Ok
                    : (snapshot.RebarDiametersMm.Count > 0 ? TemplateAssetStatus.Warning : TemplateAssetStatus.Missing),
                Detail = missingDiams.Count == 0
                    ? $"Đủ {RequiredTcvnDiametersMm.Length} đường kính chuẩn."
                    : $"Thiếu đường kính: {string.Join(", ", missingDiams.Select(d => "Ø" + d.ToString("0")))}.",
                AffectedModules = "Móng, Cột, Dầm, Sàn, Cầu thang"
            });

            // 2. Rebar Shape & Hook Type (Cột / Dầm)
            bool hasShapes = snapshot.RebarShapeCount > 0;
            bool hasHooks = snapshot.Hook90StirrupCount > 0 && snapshot.Hook135StirrupCount > 0;
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "rebar-shapes-hooks",
                Title = "Rebar Shape & Hook Type (90°/135°)",
                Status = hasShapes && hasHooks
                    ? TemplateAssetStatus.Ok
                    : (hasShapes ? TemplateAssetStatus.Warning : TemplateAssetStatus.Missing),
                Detail = $"Shape: {snapshot.RebarShapeCount}, Hook 90° đai: {snapshot.Hook90StirrupCount}, Hook 135° đai: {snapshot.Hook135StirrupCount}.",
                AffectedModules = "Cột, Dầm"
            });

            // 3. Rebar Tag
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "rebar-tags",
                Title = "Family Rebar Tag (nhãn cốt thép)",
                Status = snapshot.RebarTagCount > 0 ? TemplateAssetStatus.Ok : TemplateAssetStatus.Missing,
                Detail = snapshot.RebarTagCount > 0
                    ? $"Đã nạp {snapshot.RebarTagCount} loại Rebar Tag."
                    : "Chưa có Family Rebar Tag (OST_RebarTags).",
                AffectedModules = "Móng, Cột, Dầm, Sàn, Cầu thang"
            });

            // 4. Structural Member Tags
            var missingMemberTags = new List<string>();
            if (snapshot.ColumnTagCount == 0) missingMemberTags.Add("Tag Cột");
            if (snapshot.BeamTagCount == 0) missingMemberTags.Add("Tag Dầm");
            if (snapshot.FoundationTagCount == 0) missingMemberTags.Add("Tag Móng");
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "structural-member-tags",
                Title = "Family Tag Cấu kiện (Cột/Dầm/Móng)",
                Status = missingMemberTags.Count == 0
                    ? TemplateAssetStatus.Ok
                    : (missingMemberTags.Count < 3 ? TemplateAssetStatus.Warning : TemplateAssetStatus.Missing),
                Detail = missingMemberTags.Count == 0
                    ? $"Đủ Tag Cột ({snapshot.ColumnTagCount}), Dầm ({snapshot.BeamTagCount}), Móng ({snapshot.FoundationTagCount})."
                    : "Thiếu: " + string.Join(", ", missingMemberTags) + ".",
                AffectedModules = "Móng, Cột, Dầm"
            });

            // 5. Detail Items (Break Line & BS_Rebar_Detail 2D)
            var missingDetails = new List<string>();
            if (!snapshot.HasBreakLineFamily) missingDetails.Add("Break Line");
            if (!snapshot.HasRebarDetail2DFamily) missingDetails.Add("BS_Rebar_Detail 2D");
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "detail-items",
                Title = "Detail Item (Break Line, bảng thép 2D)",
                Status = missingDetails.Count == 0
                    ? TemplateAssetStatus.Ok
                    : (snapshot.DetailItemCount > 0 ? TemplateAssetStatus.Warning : TemplateAssetStatus.Missing),
                Detail = missingDetails.Count == 0
                    ? $"Đủ Break Line và BS_Rebar_Detail 2D (tổng {snapshot.DetailItemCount} Detail Item)."
                    : $"Chưa thấy: {string.Join(", ", missingDetails)} (hiện có {snapshot.DetailItemCount} Detail Item).",
                AffectedModules = "Cột, Móng, Dầm"
            });

            // 6. Title Blocks
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "title-blocks",
                Title = "Khung tên bản vẽ (Title Block)",
                Status = snapshot.TitleBlockCount > 0 ? TemplateAssetStatus.Ok : TemplateAssetStatus.Missing,
                Detail = snapshot.TitleBlockCount > 0
                    ? $"Đã nạp {snapshot.TitleBlockCount} loại khung tên."
                    : "Chưa có khung tên (OST_TitleBlocks).",
                AffectedModules = "Móng, Cột, Dầm, Sàn, Cầu thang"
            });

            // 7. View Templates
            report.Items.Add(new TemplateCheckItem
            {
                GroupId = "view-templates",
                Title = "View Template mặt bằng & mặt cắt",
                Status = snapshot.SectionViewTemplateCount > 0 && snapshot.PlanViewTemplateCount > 0
                    ? TemplateAssetStatus.Ok
                    : TemplateAssetStatus.Warning,
                Detail = $"Mặt bằng: {snapshot.PlanViewTemplateCount}, Mặt cắt/Detail: {snapshot.SectionViewTemplateCount}.",
                AffectedModules = "Móng, Cột, Dầm, Sàn, Cầu thang"
            });

            return report;
        }
    }
}

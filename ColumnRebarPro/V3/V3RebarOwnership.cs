using System;
using System.Globalization;

namespace ColumnRebarPro.V3
{
    internal static class V3RebarOwnership
    {
        // Chứa ký tự 'C' để tự khớp bộ lọc bảng thống kê thép cột chuẩn Mr. Khoa (Partition Contains 'C'),
        // đồng thời vẫn nhận diện Partition cũ 'KSTR_V3_<id>' khi đọc/cập nhật mô hình đã tạo trước đó.
        internal static string Partition(long columnId) => "KSTR_V3_C_" + columnId.ToString(CultureInfo.InvariantCulture);
        internal static string LegacyPartition(long columnId) => "KSTR_V3_" + columnId.ToString(CultureInfo.InvariantCulture);
        internal static bool Matches(long columnId, string partition) =>
            string.Equals(Partition(columnId), partition, StringComparison.Ordinal) ||
            string.Equals(LegacyPartition(columnId), partition, StringComparison.Ordinal);
    }
}

# Chuẩn hóa bộ Family & Template nội bộ cho KStruct (Revit 2024)

Tài liệu này hướng dẫn văn phòng thiết kế chuẩn hóa 1 file `.rte` gốc và bộ Family `.rfa` đi kèm để toàn bộ 5 phân hệ (**Móng, Cột, Dầm, Sàn, Cầu thang**) của KStruct chạy ổn định trên mọi dự án mới.

## 1. Danh mục tài sản bắt buộc (đối chiếu `Templates/kstruct-template-manifest.json`)

| Nhóm | Tài sản cần có | Phân hệ sử dụng |
|:--|:--|:--|
| Thép thanh | `RebarBarType` đường kính `Ø6, Ø8, Ø10, Ø12, Ø14, Ø16, Ø18, Ø20, Ø22, Ø25` | Móng, Cột, Dầm, Sàn, Cầu thang |
| Shape & Hook | `RebarShape` chuẩn + `RebarHookType` 90° và 135° (`StirrupTie`) | Cột, Dầm |
| Tag cốt thép | `OST_RebarTags` (thép chủ, thép đai, thép sàn, thép thang) | Tất cả 5 phân hệ |
| Tag cấu kiện | Tag Cột, Tag Dầm, Tag Móng, `Spot Elevation` | Móng, Cột, Dầm, Cầu thang |
| Detail Item | Break Line (`OST_DetailComponents`), `BS_Rebar_Detail 2D` | Cột, Móng, Dầm |
| Khung tên | `OST_TitleBlocks` khổ A1 ngang và A3 ngang | Tất cả 5 phân hệ |
| View & Template | `ViewFamilyType` Section/Detail + View Template (`MC COT`, `MC DAM`, `MC MONG`, `MC THANG`) | Tất cả 5 phân hệ |

## 2. Quy trình trích xuất & dọn sạch Template gốc từ `2026.12.11-House_MrsHuyen-Trien_Khai-ketcau.rvt`

1. Mở bản sao của `2026.12.11-House_MrsHuyen-Trien_Khai-ketcau.rvt` bằng **Revit 2024**.
2. Chạy **KStruct → Hồ sơ, Dim & Thiết lập → Thiết lập → Chuẩn hóa Family & Template** → chọn **Xuất bộ Family chuẩn (.rfa) từ dự án đang mở** để tự động xuất toàn bộ Tag, Detail Item và Title Block chuẩn ra thư mục `Templates/Families/` (`Tags/`, `DetailItems/`, `TitleBlocks/`).
3. Xóa toàn bộ đối tượng mô hình dự án cũ (cột, dầm, sàn, tường, móng, thép, grid/level thừa), chỉ giữ 2–3 Level mẫu chuẩn.
4. Xóa các Sheet/View riêng của dự án cũ, **giữ nguyên** toàn bộ `View Template`, `Title Block`, `Dimension Type`, `TextNoteType`, `RebarBarType` (`6-A-I..25-A-II/III`), `RebarShape`, `RebarHookType`, `Rebar Tag` và `Detail Item`.
5. Chạy **Manage → Purge Unused** (chỉ purge các phần tử thừa, giữ lại các Family Tag, Detail Item và Title Block cần dùng).
6. Chạy lại lệnh **Chuẩn hóa Family & Template** để xác nhận tất cả hạng mục đạt `100%`.
7. Lưu thành `KStruct_Office_Standard_2024.rte` (File → Save As → Template) và chia sẻ qua thư mục dùng chung của văn phòng.

## 3. Tự động nạp Family còn thiếu vào dự án cũ

1. Đặt các file `.rfa` chuẩn của văn phòng vào `Templates/Families/` (`Tags/`, `DetailItems/`, `TitleBlocks/`, `Structural/`).
2. Mở dự án `.rvt` cần kiểm tra và chạy lệnh **Chuẩn hóa Family & Template**.
3. Xem báo cáo các nhóm đang thiếu; nếu cần, chọn **Nạp Family còn thiếu (.rfa)** để KStruct tự nạp các file `.rfa` chưa tồn tại trong dự án (không ghi đè family đang sử dụng).

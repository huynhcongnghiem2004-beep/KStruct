# Hướng dẫn sử dụng — KL Slab Rebar 3.0 (PREVIEW)

## Cài đặt (Revit 2024, Windows x64)

1. Đóng toàn bộ tiến trình Autodesk Revit 2024.
2. Chạy build:
   ```powershell
   powershell -ExecutionPolicy RemoteSigned -File build/Build.ps1 -Configuration Release -RevitInstallDir "C:\Program Files\Autodesk\Revit 2024"
   ```
3. Cài add-in cho user hiện tại:
   ```powershell
   powershell -ExecutionPolicy RemoteSigned -File build/Install.ps1 -RevitVersion 2024
   ```
4. Mở Revit 2024 → xác nhận tab ribbon **KL STRUCTURE** gồm: `Slab Rebar`, `Panel Manager`, `Review`, `Shop Drawing`, `Settings`.

## Quy trình Classic (1.0)

1. Mở mặt bằng kết cấu (Structural Plan).
2. Nhấn **Slab Rebar**, chọn `RebarBarType` thực tế, kiểu shape, lớp (`BottomX/Y`, `TopX/Y`, ...), đường kính, bước rải, cover và extension.
3. Chọn sàn (`Floor` kết cấu phẳng) và pick điểm `P1–P4` (thêm `P5–P6` khi cần nhịp).
4. Xem preview, kiểm tra cảnh báo và số thanh dự kiến → nhấn **Create** (hoặc **Cancel**).
5. Kết quả thực được kiểm tra lại sau khi tạo (host, count, cover, spacing).

## Quy trình Auto Panel (2.0)

1. Nhấn **Panel Manager** để quét sàn, dầm, cột, tường chịu lực.
2. Rà soát các ô sàn (panel), gộp/tách/bỏ qua hoặc override hướng & nhịp nếu cần.
3. Gán preset theo từng lớp (`BottomX`, `BottomY`, `TopX`, `TopY`, `Hat`, `Opening`).
4. Chạy preview hàng loạt → Apply. Thép do người dùng đặt tay sẽ **không** bị xóa hoặc ghi đè.

## Quy trình Shop Drawing (3.0)

1. Nhấn **Shop Drawing**, chọn phạm vi, title block, khổ giấy, tỷ lệ và thư mục xuất.
2. Plugin tạo/cập nhật mặt bằng theo lớp, mặt cắt, tag/dim tham chiếu Rebar thật, bảng thống kê BBS và sheet.
3. Kiểm tra danh sách cảnh báo (tag chồng lấn, thiếu family, thiếu template) trước khi phát hành.
4. File PDF/DWG (qua Revit API) và Excel `.xlsx` (OOXML) được xuất ra thư mục đã chọn.

## Giới hạn hiện tại

- Chỉ hỗ trợ sàn phẳng có chiều dày đều. Sàn biến thiên, shape-edited, bubble/U-boot/dự ứng lực sẽ bị chặn và báo rõ.
- Các shape ở trạng thái `NEEDS_SPEC` cần kỹ sư xác nhận bản vẽ hình học trước khi bật cho sản xuất.
- Kết quả khối lượng BBS là ước tính dựa trên `DensityKgPerM3` cấu hình (mặc định `7850 kg/m³`).

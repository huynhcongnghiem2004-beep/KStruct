# KStruct

Add-in C# cho Revit 2024, .NET Framework 4.8, WPF, x64. Mã nguồn gồm các lệnh mô hình, cốt thép và hồ sơ bản vẽ kết cấu.

## Quy trình phát triển

1. Người dùng mô tả tính năng hoặc lỗi cần xử lý.
2. Codex đọc mã nguồn, đề xuất phương án và thực hiện thay đổi trên nhánh riêng.
3. Mở pull request để GitHub Actions chạy các kiểm tra đã cấu hình.
4. Trong phiên làm việc, Codex kiểm tra kết quả cho đúng commit, đọc log và sửa lỗi nếu cần.
5. Báo cáo thay đổi, kết quả kiểm tra và hạn chế; người dùng quyết định merge.

## GitHub Actions

Workflow `Repository checks` chạy khi push, mở/cập nhật pull request hoặc chạy thủ công. Workflow chỉ kiểm tra các tệp nền và lỗi khoảng trắng trong thay đổi. Đây chưa phải build/test ứng dụng.

Workflow `Revit 2024 build and preferences` chạy trên Windows, kiểm tra lưu lựa chọn/preset cũ và build solution với compile references Revit 2024 được cố định phiên bản/checksum. Artifact gồm `KStruct.dll`, sáu module trong `Modules\` và log build; workflow không chạy Revit hoặc tự cài DLL.

`KStruct.addin` vẫn nạp Loader làm entry point duy nhất. Loader nạp `KStruct.dll` (host) và các module trong `Modules\`. Ribbon tra command type trong module registry; host không tham chiếu compile-time ngược tới module. Các implementation được chuyển nguyên trạng, ngoại trừ service boundary của MCP để Column module cung cấp hành động Rebar cho host. Loader bỏ qua DLL Stair cũ còn sót ở thư mục build root để tránh nạp trùng command type.

### Kiến trúc module đích

```text
KStruct.addin
  -> KStruct.Loader.dll
     -> KStruct.dll (host)
        -> Modules\KStruct.Foundation.dll
        -> Modules\KStruct.Column.dll
        -> Modules\KStruct.Beam.dll
        -> Modules\KStruct.Slab.dll
        -> Modules\KStruct.Stair.dll
        -> Modules\KStruct.Other.dll
```

Column, Beam, Slab, Stair, Other và Foundation hiện build thành các DLL riêng trong `Modules\`. Stair assembly được phát hành với identity `KStruct.Stair` và bao gồm Stair Rebar cùng lệnh cầu thang native. Build/test tự động không thay thế smoke test trong Revit; smoke test Revit vẫn cần thực hiện trên bản sao model trước khi phát hành.

Source implementation được gom theo module tại `Modules\KStruct.Column`, `KStruct.Beam`, `KStruct.Slab`, `KStruct.Stair`, `KStruct.Foundation` và `KStruct.Other`; riêng bộ KL Slab giữ project/test độc lập bên trong thư mục Slab. Foundation sở hữu các helper dùng chung về metadata hồ sơ móng, theme bản vẽ và nhận diện cọc; các module phụ thuộc được khai báo rõ trong project.

Tạo gói Revit 2024 đã build/test và lưu theo phiên bản, không ghi đè gói cũ:

```powershell
.\Build-Release.ps1 -Version 2026.01.01.1
```

Script yêu cầu worktree sạch để manifest trỏ đúng commit. Sau khi kiểm tra gói, có thể thêm `-Activate` để đổi `bin\Loader\kstruct-target.txt` sang `KStruct.dll` trong gói versioned. Revit phải đóng; script sao lưu target cũ vào thư mục `rollback` và kiểm tra SHA-256 trước khi kích hoạt. Gói nằm trong `%LOCALAPPDATA%\KStruct\Revit2024\versions`. Build và checksum không thay thế smoke test thực tế trong Revit.

Kiểm tra độc lập: `dotnet run --project tests/FootingPreferences/FootingPreferences.csproj --configuration Release` và `dotnet run --project tests/BeamRebarLogic/BeamRebarLogic.csproj --configuration Release`.

Giao diện hồ sơ móng, chức năng nhớ lựa chọn và checklist kiểm tra Revit: [hướng dẫn](docs/FOUNDATION_DIALOG_IMPLEMENTATION.md). Build thành công chưa xác nhận hình học/đồ họa trong Revit; thử trên bản sao mô hình trước khi phát hành.

Nhớ thông số lệnh thép móng và nhận diện lần tạo trước: [hướng dẫn](docs/FOOTING_REBAR_MEMORY.md).

Phân vùng đai, nhóm thép, ghi đè và hồ sơ cột V3: [hướng dẫn và checklist Revit](DRAWING_V3.md).

Neo chân L Fixed Number, hướng chân neo và view 3D kiểm tra: [hướng dẫn](docs/COLUMN_L_ANCHOR.md).

Callout, view range cốt thép và Breakline dầm: [hướng dẫn](docs/FOUNDATION_CALLOUTS_VISIBILITY_BREAKLINES.md).

Thép chờ qua khoảng hở dầm/sàn và nhấn cổ chai: [hướng dẫn](docs/COLUMN_BOTTLENECK.md).

## Codex kiểm tra lại

GitHub Actions tự chạy theo sự kiện đã cấu hình. Workflow này không tự gọi Codex và không cần API key. Codex đọc kết quả và xử lý lỗi trong phiên làm việc được người dùng giao; chưa có dịch vụ Codex chạy nền sau khi phiên kết thúc.

Cột/dầm chỉ dùng Rebar Shape và Hook có sẵn: [quy tắc và kiểm tra](docs/EXISTING_PROJECT_REBAR.md).

## Gỡ extension chẩn đoán cũ

KStruct DevTools không còn được phân phối trong add-in. Đóng Revit, sao lưu và di chuyển riêng thư mục `%APPDATA%/pyRevit/Extensions/KStructDev.extension` ra ngoài mọi thư mục extension của pyRevit (kiểm tra cả custom extension directories), rồi mở lại Revit. Không gỡ pyRevit hoặc các extension khác. Triển khai DLL mới riêng và kiểm tra trên bản sao mô hình.
## Dim & Tag

Trên tab **KStruct**, panel **Dim & Tag** có sáu nút trực tiếp trên ribbon. Mở mặt bằng dự án trước khi chạy:

- **Dim Tag Dầm / Cột / Móng**: chọn sẵn hoặc chọn các cấu kiện đúng loại. Lệnh tạo dim đến lưới thẳng phù hợp và gắn tag theo category đã nạp trong dự án.
- **Dim Tag Cọc**: chọn trước cọc hoặc để trống để lấy cọc trong mặt bằng. Cửa sổ xem trước cho phép chỉnh ngưỡng gom cụm, thứ tự đánh số, loại Dim/Tag và tùy chọn dim lưới; bấm **Xếp lại** sau khi sửa thiết lập. Kéo Dim/Tag để dời, giữ Alt để bỏ căn hàng, Space để lật, Delete để bỏ và Ctrl+Z để hoàn tác. Bản xem trước dùng hình bao của cọc và nhãn Mark minh họa; ký hiệu thực tế theo family đã chọn. **Áp dụng vào Revit** mới ghi thay đổi; ghi Mark là tùy chọn. Chế độ thay thế chỉ xóa Dim/Tag do cửa sổ này tạo trong phạm vi áp dụng.
- **Tự Động Dim Cột**: dim các cột chọn sẵn; nếu không chọn cột thì xử lý cột trong mặt bằng hiện tại. Không gắn tag.
- **Tag Tọa Độ Cột**: chọn điểm trên mặt cột rồi chọn vị trí đặt Spot Coordinate.

Kiểm tra khai báo ribbon: `dotnet run --project tests/RibbonRegistration/RibbonRegistration.csproj -c Release`. Build add-in: `dotnet build KStruct.csproj -c Release` với Revit 2024 đã cài. Các bước thử trong Revit nằm trong [ma trận nghiệm thu](docs/REVIT2024_RUNTIME_ACCEPTANCE.md).

## Revit MCP Server

KStruct tích hợp sẵn cầu nối MCP (`Mcp/RevitMcpBridge.cs`) lắng nghe tại `127.0.0.1:9878` thông qua `ExternalEvent` (tự động khởi chạy cùng Revit 2024, bật/tắt tại **Tab KStruct > Hồ sơ, Dim & Thiết lập > Thiết lập > Kết nối MCP**) và proxy Node.js STDIO (`Mcp/revit-mcp-server.js`) không phụ thuộc gói npm ngoài.

- Cài đặt proxy và đăng ký server `revit` cho Antigravity (`~/.gemini/config/mcp_config.json`): `powershell -ExecutionPolicy Bypass -File Mcp/Install-RevitMcp.ps1`
- Kiểm tra độc lập giao thức JSON, TCP và Node.js STDIO proxy: `dotnet run --project tests/McpProtocol/McpProtocol.csproj --configuration Release`

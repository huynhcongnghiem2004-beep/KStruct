# KL Slab Rebar 3.0 (PREVIEW)

Bộ module triển khai cốt thép sàn BIM, Auto Panel và Shop Drawing cho **Autodesk Revit 2024** (.NET Framework 4.8, C#, WPF, MVVM, Windows x64). Runtime được nạp cùng `KStruct.Slab.dll` qua KStruct Loader; không cài như một add-in độc lập.

> Lưu ý kỹ thuật: Đây là công cụ mô hình hóa và xuất hồ sơ. Mọi đường kính, bước thép, chiều dài neo và cấu tạo chịu lực phải do kỹ sư kết cấu cung cấp và phê duyệt trước khi thi công.

## Cấu trúc solution

- `src/KL.SlabRebar.Core` (`netstandard2.0`): Pure math, frame, polygon clipping, cover, distribution, 11 shape specs, ownership hashing/diff, BBS, tag layout, sheet packing. Không phụ thuộc Autodesk.
- `src/KL.SlabRebar.Application` (`netstandard2.0`): Ports/interfaces, DTO orchestration, use cases (`DrawSlabRebarUseCase`, `AutoPanelRebarUseCase`, `ReviewRebarUseCase`, `GenerateShopDrawingUseCase`), preset store, logger, config.
- `src/KL.SlabRebar.UI` (`net48`, WPF/MVVM): Giao diện VI/EN cho `Slab Rebar`, `Panel Manager`, `Review`, `Shop Drawing`, `Settings` và thư viện hình vector nguyên bản.
- `src/KL.SlabRebar.Revit2024` (`net48`, x64): Revit integration project dùng cho phát triển/kiểm thử; runtime production được host bởi `KStruct.Slab.dll`.
- `tests/KL.SlabRebar.Core.Tests` (`net9.0`): Unit tests tự động không cần Revit (`G01`–`G12`, `E01`–`E03`, `S01`–`S02`, `U01`, `O01`, `P01`, BBS, tag layout, sheet packer).
- `tests/KL.SlabRebar.Application.Tests` (`net9.0`): Tests các use case với adapter in-memory.
- `tests/KL.SlabRebar.Revit2024.Integration`: Ma trận kiểm thử tích hợp `I01`–`I18` chạy trên Revit 2024 thực tế.
- `build/`: các script build/package preview cũ; `Uninstall.ps1` chỉ dùng để gỡ bản standalone cũ nếu còn cài.

## Lệnh build & test

```powershell
# Chạy unit test & application test (không cần Revit)
dotnet run --project tests/KL.SlabRebar.Core.Tests/KL.SlabRebar.Core.Tests.csproj -c Release
dotnet run --project tests/KL.SlabRebar.Application.Tests/KL.SlabRebar.Application.Tests.csproj -c Release

# Chạy tại repository root; build KStruct Host và các module (cần Revit 2024)
dotnet build KStruct.sln -c Release

# Chỉ gỡ bản standalone cũ nếu trước đây đã cài
powershell -ExecutionPolicy RemoteSigned -File build/Uninstall.ps1 -RevitVersion 2024

# Đóng gói preview standalone cũ (không dùng để triển khai KStruct)
powershell -ExecutionPolicy RemoteSigned -File build/Package.ps1 -Configuration Release
```

Không chạy installer standalone cho KL Slab. Chỉ KStruct Loader được đăng ký với Revit; xem hướng dẫn release ở README tại repository root.

## Trạng thái phát hành

Phiên bản hiện tại: **3.0.0-preview.1**. Chưa phát hành Production vì các kiểm thử tích hợp `I01`–`I18` trong Revit 2024 thực tế và phê duyệt bản vẽ mẫu từ kỹ sư kết cấu chưa được thực hiện.

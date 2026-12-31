# Thư viện Family chuẩn đi kèm KStruct (`Templates/Families`)

Đặt các file Family `.rfa` chuẩn của văn phòng vào đúng thư mục con dưới đây để lệnh **KStruct → Thiết lập → Chuẩn hóa Family & Template** có thể tự động kiểm tra và nạp các family còn thiếu vào dự án Revit 2024:

```text
Templates/Families/
├── Tags/           # Rebar Tag, Multi-Rebar Tag, Column/Beam/Foundation/Pile Tag
├── DetailItems/    # Break Line, BS_Rebar_Detail 2D, ký hiệu đầu thép
├── TitleBlocks/    # Khung tên A1, A3 chuẩn văn phòng
└── Structural/     # Family kết cấu bổ sung (cọc, đài, U-Boot...)
```

## Quy tắc
- Chỉ lưu file `.rfa` đã nâng cấp và kiểm tra sạch trên **Revit 2024**.
- Không ghi đè family đã tồn tại trong dự án nếu tên trùng (lệnh nạp tự động chỉ nạp family chưa có trong project).
- Không tự thêm `RebarShape` hay `RebarHookType` ngoài ý muốn — tuân thủ [EXISTING_PROJECT_REBAR.md](../../docs/EXISTING_PROJECT_REBAR.md).

# Auto Rebar Tag Free End

KStruct tạo Rebar Tag theo hệ tọa độ của View, không dùng trục X/Y toàn cục để chọn trái/phải.

## Thao tác trực tiếp trong Revit 2024

### 1. Tạo Tag thép Free End

1. Mở mặt cắt hoặc mặt đứng triển khai cốt thép.
2. Vào **Annotate → Tag by Category** hoặc gõ phím tắt **TG**.
3. Trên Options Bar, bật **Leader**.
4. Chọn hướng **Horizontal**.
5. Chọn **Free End** thay cho **Attached End**.
6. Chọn thanh thép cần Tag, sau đó đặt Tag ra bên ngoài cấu kiện.

Tùy chọn Free End chỉ xuất hiện khi Family Tag đang dùng cho phép kiểu leader này.

### 2. Chuyển Tag có sẵn sang Free End

1. Nhấn `Esc` để kết thúc lệnh hiện tại.
2. Chọn **Tag thép**, không chọn thanh thép.
3. Mở Options Bar hoặc tab **Modify | Structural Rebar Tags**.
4. Bật **Leader** nếu chưa bật.
5. Chuyển **Attached End** thành **Free End**.

### 3. Điều chỉnh đường dẫn

```text
   Thanh thép
       │
       │
       A─────────────B────────── C  4Ø20
```

| Điểm | Thành phần | Chức năng | Revit API 2024 |
|---|---|---|---|
| A | Leader End | Điểm đầu tự do, kéo đến vị trí cần chú thích trên thanh thép | `SetLeaderEnd()` |
| B | Leader Elbow | Điểm gấp khúc của đường dẫn | `SetLeaderElbow()` |
| C | Tag Head | Vị trí nội dung Tag | `TagHeadPosition` |

Để bố trí Tag sang trái hoặc phải:

- Với **thép chủ**, đặt A tại thanh thép, đặt B thẳng đứng phía trên hoặc dưới A, rồi đặt C ngang hàng với B. Hai đoạn `A → B` và `B → C` vuông góc chính xác 90°.
- Với **thép đai**, đặt A trên đoạn đai và đặt C cùng cao độ để leader chạy ngang; không cần elbow khi không có dịch chuyển đứng.

```text
Thép chủ:                 Thép đai:

             B──────C                  A────────C
             │
             │
             A
```

```text
        ┌───────────┐
        │ │       │ │
        │ A─────────B────────── 4Ø20
        │ │       │ │
        │ │       │ │
        │ A─────────B────────── Ø8a100
        │ │       │ │
        │ │       │ │
        │ A─────────B────────── Ø8a150
        │ │       │ │
        └───────────┘
```

## Quy tắc đã tích hợp

- Tag thép chủ, Tag thép đai ở mặt cắt ngang và Tag hình khai triển mặt cắt dọc dùng Leader `Free`.
- Khoảng cách từ Tag đến cấu kiện là kích thước trên giấy: mặc định 15 mm, quy đổi theo tỷ lệ View.
- Khoảng cách đứng tối thiểu giữa các đầu Tag cùng cột căn là 5 mm trên giấy.
- Tag đai giữ Leader ngang khi không va chạm. Tag thép chủ có đoạn đầu thẳng đứng và đoạn cuối nằm ngang, tạo góc 90° tại elbow.
- Token `P`/`T` trong Type hoặc Family tiếp tục chọn bên phải/trái; token trong Type ưu tiên hơn Family để tương thích cấu hình cũ.
- Lõi bố trí hỗ trợ `Left`, `Right`, `BothSides` và `Auto`. `BothSides` chọn bên theo vị trí neo và cân bằng các neo trên tim; `Auto` ưu tiên biên gần nhất rồi cân bằng trường hợp bằng nhau.

## Giới hạn kiểm chứng

Build và kiểm thử chính sách bố trí không thay thế kiểm thử trong Revit. Cần kiểm tra Family Tag thực tế có hỗ trợ `LeaderEndCondition.Free`, Reference của từng Rebar Set, kích thước chữ thật sau regenerate, cột xoay và các View có hướng nhìn khác trục toàn cục. Nếu Family không hỗ trợ Free End, lệnh dừng và rollback thay vì tạo Tag sai dạng.

## Xử lý lỗi trong Revit

- **Family không hỗ trợ Free End:** đổi sang Rebar Tag Family có leader tương thích. KStruct dừng lần tạo Tag đó và rollback thay vì để lại Tag sai dạng.
- **Reference của Rebar Set bị từ chối:** KStruct thử reference của set trước, sau đó thử reference thanh con trong một `SubTransaction` riêng.
- **Tag thuộc View khác hoặc không còn hợp lệ:** KStruct từ chối chỉnh leader để tránh gọi API trên Tag không đúng ngữ cảnh.
- **Tag bị chồng:** KStruct dịch đầu Tag theo phương đứng của View với khoảng cách tối thiểu trên giấy và tạo elbow để giữ đoạn cuối nằm ngang.
- **Family bật “Rotate with component”:** Revit có thể bỏ qua `TagOrientation.Horizontal`; cần sửa thiết lập Family nếu nội dung Tag vẫn xoay.

Khi báo lỗi, ghi lại tên Family/Type, loại View, tỷ lệ View, Rebar Id và toàn bộ thông báo KStruct. Các dữ liệu này giúp phân biệt lỗi Family, reference hay hình học bố trí.

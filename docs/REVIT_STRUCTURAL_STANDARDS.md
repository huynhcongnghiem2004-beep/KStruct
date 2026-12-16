# Bộ Tiêu Chuẩn Hồ Sơ Kết Cấu — File Mẫu `Mr.Khoa - pa2.rvt`

Trích xuất trực tiếp từ dự án mẫu **Autodesk Revit 2024** (`Mr.Khoa - pa2.rvt`):
- **Khung tên (Title Block):** `KHUNG TEN-COS-A3-TRAI : Khung tên COS A3` (420 × 297 mm, khổ A3)
- **Viewport Types chuẩn:**
  - Mặt bằng / Mặt đứng / Mặt cắt dọc: `BS - Tên view MB, MĐ` (một số mặt bằng tổng thể dùng `Title Ref`)
  - Mặt cắt ngang / Chi tiết cắt: `BS - Tên view MC`
- **Tổng số bản vẽ Kết cấu (`STR.*`):** 43 bản vẽ (`STR.01.01` → `STR.06.02`)
- **Tổng số cấu kiện:** 40 Móng/Cọc · 35 Cột · 75 Dầm · 41 Sàn · 528 bộ Rebar (0 Path/Area Reinforcement)

---

## 1. MÓNG & CỌC (Foundations & Piles)

### Cấu kiện mô hình
- **Đài móng:** `BS_FM_Đài Móng - 2 cọc : WxLxF_700x1600x700mm.` (×10), `BS_FM_Đài Móng - 2 cọc LT : 700X1600X700` (×2), `BS_FM_Đài Móng - 1 cọc LT : 700X700X500` (×2)
- **Cọc:** `BS_FM_Pile-Cọc Tròn : 300mm Diameter` (×24), `600mm Diameter` (×2)
- **Thép chủ/đai móng:** `D14 : Shape M_02`, `D12 : Shape M_02`, `D6 : Shape M_T2` (Partition: `M1`, `M2`, …)

### Danh sách Sheet
- `STR.01.01` — MẶT BẰNG ĐỊNH VỊ CỌC (2 VPs)
- `STR.01.02` — CHI TIẾT CỌC (1 VP)
- `STR.02.01` — MẶT BẰNG MÓNG - GIẰNG MÓNG (1 VP)
- `STR.02.02` — CHI TIẾT MÓNG M1, M2 (6 VPs)
- `STR.02.03` — CHI TIẾT MÓNG M2A, MHR (6 VPs)
- `STR.02.04` — THỐNG KÊ THÉP MÓNG (1 Schedule)

### Quy cách bản vẽ Móng
| Loại View | ViewType & Scale | View Template | Viewport Type | Dimension | Tag / Annotation | Detail Items / Cao độ |
|---|---|---|---|---|---|---|
| **MB Móng - Giằng móng** | `EngineeringPlan` 1:60 (Coarse) | `BS-2-MBKC-Móng` | `Title Ref` | `IR_ 2.0`, `@BS-Dim A3` | Foundation: `@BS-Foundation Tag A3-A4 : Mark` (Leader=True, Free)<br>Giằng móng: `@BS-SF Tag_A3-A4 : Mark A3-A4` (Leader=True) | Spot Elevation: `BS-2-Cao độ mặt đứng` |
| **Chi tiết MB Móng TOP / BOT** | `Detail` Callout 1:25 (Coarse) | TOP: `BS-12-CT-MB-Móng Đài Cọc-Top`<br>BOT: `BS-13-CT-MB-Móng Đài Cọc-Bot`<br>*(lọc lớp bằng filter `@BS_Rebar.Móng-Top` / `Bot`, không ẩn `OST_Rebar`)* | `BS - Tên view MB, MĐ` | `IR_ 2.0` — 4 phía:<br>• Lớp trong: **8.0 mm** giấy (lót 100, cọc/trục)<br>• Lớp ngoài: **14.5 mm** giấy (tổng đài, gap **6.5 mm**) | Rebar Tag: `@BSA3-RT_MID : A3_P_RT_DK&KC_MID`<br>• **`Leader = False`**, `Attached`<br>• `Horizontal` / `Vertical` đặt trong lòng đài | • `BS_FM_Detail Rebar 2D Top & Bot : 2D-Top` (`X1=X2=Y1=Y2=200`, `2D-Top/2D-Bot`, `Bot_Hook 90=Yes`)<br>• Breakline: `_Break Line : 1-20` / `_Break Line_MultiScale : 1-20` / `BS_BreakLine : 1-25` |
| **Mặt cắt Móng (`M1_MC01`)** | `Detail` 1:25 (Medium), FarClip 110–250 mm | `BS-14-MC-CT-Móng Đài Cọc` | `BS - Tên view MC` | `IR_ 2.0`:<br>• Đứng bên trái: **9.7 mm** (lót + đài) & **16.2 mm** (tổng)<br>• Ngang bên dưới: chi tiết + tổng (gap 6.0–6.5 mm) | Rebar Tag: `@BSA3-RT_MID : A3_P_RT_DK&KC_MID`<br>• `Leader = True`, gấp khúc 90° (`dU=0`)<br>• Cột đầu tag thẳng bên phải cách mép đài **14.5 mm giấy** | • Spot Elevation: **`Floor Plan`** (đỉnh & đáy đài)<br>• `BS_FM_Detail Cọc 2D`<br>• `@BS-Break Line _Nhieu ty le : 1-25` / `BS_BreakLine : 1-25` |

---

## 2. CỘT (Structural Columns)

### Cấu kiện mô hình
- **Cột:** `CotChuNhat : 200x300` (×25), `CotChuNhat : 200X200` (×10)
- **Thép cột:** 86 bộ Rebar (thép dọc `D16/D18 : Shape M_00 / M_17 / M_17A`, đai `D8 : Shape M_T1`, Partition chứa `C`)

### Danh sách Sheet
- `STR.03.01` — MẶT BẰNG ĐỊNH VỊ CỘT TRỆT - LẦU 1 (1 VP)
- `STR.03.02` — MẶT BẰNG ĐỊNH VỊ CỘT LẦU 1 - MÁI (1 VP)
- `STR.03.03` — BỐ TRÍ THÉP CỘT (8 VPs: `C1`, `C2`, `BT1`)
- `STR.03.04` — BỐ TRÍ THÉP CỘT (9 VPs)
- `STR.03.05` — THỐNG KÊ THÉP CỘT (2 Schedules)

### Quy cách bản vẽ Cột
| Loại View | ViewType & Scale | View Template | Viewport Type | Dimension | Tag / Annotation | Detail Items |
|---|---|---|---|---|---|---|
| **MB Định vị Cột** | `EngineeringPlan` 1:60 (Coarse) | `BS-4-MBKC-Cột Vách` (hoặc None) | `BS - Tên view MB, MĐ` | `@BS-Dim A3` | Column Tag: `@BS-SC Tag : A3-A4 Mark w Type Name` (`Leader=True, Free, Horizontal`) | — |
| **Mặt cắt dọc Cột (`C1_MCD1`)** | `Section` 1:50 (Medium) | `BS-19-MCD-CT-Cột` | `BS - Tên view MB, MĐ` | `@BS-Dim A3` | • Thép chủ: `@BSA3-MRA_SL&DK_BOT1 : A3_P_MRA_Group&DK_BOT 2` hoặc `@BSA3-RT_BOT : A3_T_RT_SL&DK_BOT`<br>• Thép đai: `@BSA3-RT_MID : A3_P_RT_DK&KC_MID` / `A3_T_RT_DK&KC_MID`<br>• Tất cả: **`Leader = False`**, `Attached`, **`Orient = Vertical`** | `@BS-Break Line _Nhieu ty le : 1-50` |
| **Mặt cắt ngang Cột (`C1_MCN1`)** | `Detail` 1:25 (Medium) | `BS-20-MCN-CT-Cột` | `BS - Tên view MC` | `@BS-Dim A3` (2 dim: B × H) | Không dùng Rebar Tag rời trên MCN | `BS_Rebar_Detail 2D : BS_Rebar_Detail 2D` |

---

## 3. DẦM (Structural Framing: Giằng móng, Đà kiềng, Dầm Lầu, Dầm Mái)

### Cấu kiện mô hình
- **Dầm:** `M_Concrete-Rectangular Beam` — `200X300` (×29), `200X400` (×14), `200x500` (×11), `GT 100x200` (×8), `200X200` (×6), `50x100` (×6)
- **Thép dầm:** 388 bộ Rebar (nhiều nhất dự án; thép chủ `D16/D18/D20`, đai `D8 : Shape M_T1`; Partition chứa `GM`, `DK`, `DL`, `DM`)

### Danh sách Sheet
- **Dầm móng & Đà kiềng:** `STR.02.05` → `STR.02.11` (7 sheets chi tiết), `STR.02.13`, `STR.02.13.1`, `STR.02.14` (Thống kê)
- **Dầm Lầu 1:** `STR.04.01` (MB Dầm sàn), `STR.04.04` → `STR.04.10` (7 sheets chi tiết), `STR.04.11`, `STR.04.12` (Thống kê)
- **Dầm Mái:** `STR.05.01` (MB Dầm sàn), `STR.05.03` → `STR.05.05` (3 sheets chi tiết), `STR.05.06` (Thống kê)

### Quy cách bản vẽ Dầm
| Loại View | ViewType & Scale | View Template | Viewport Type | Dimension | Tag / MRA | Detail Items / Cao độ |
|---|---|---|---|---|---|---|
| **MB Dầm Sàn** | `EngineeringPlan` 1:60 (Coarse) | `BS-5-MBKC-Dầm Sàn` | `Title Ref` | `IR_ 2.0`, `@BS-Dim A3` | Framing Tag: `@BS-SF Tag_A3-A4 : Mark A3-A4` (`Leader=True, Horizontal`) | Spot Elevation: `Floor Plan` |
| **Mặt cắt dọc Dầm (`CHI TIẾT DẦM DLX-1`)** | `Section` 1:25 (Medium) | PX: `BS-23-MCD-CT-Dầm PX` (`BS-15` cho Dầm móng)<br>PY: `BS-25-MCD-CT-Dầm PY` (`BS-16`) | `BS - Tên view MB, MĐ` | `@BS-Dim A3` hoặc `IR_ 2.0` | • Thép đai: `@BSA3-RT_MID : A3_T_RT_DK&KC_MID` (`Leader=False, Horizontal`)<br>• Thép dọc (trên/dưới/tăng cường): `@BSA3-RT_BOT : A3_T_RT_SL&DK_BOT` & `A3_P_RT_SL&DK_BOT` (`Leader=True, Attached, Horizontal`) | • `BS_BreakLine : 1-25`<br>• `BS_DAUTHEP : BS_DAUTHEP` (ký hiệu đầu cắt thép tăng cường)<br>• Spot Elevation: `BS-2-Cao độ mặt đứng` |
| **Mặt cắt ngang Dầm (`DLX-1`, `GMX-1-1`)** | `Detail` 1:25 (Medium) | PX: `BS-24-MCN-CT-Dầm PX` (`BS-17`)<br>PY: `BS-26-MCN-CT-Dầm PY` (`BS-18`) | `BS - Tên view MC` | • Dim tiết diện: `@BS-Dim A3` / `IR_ 2.0`<br>• Dim thép MCN (từ MRA): `BS - Dim thép MCN Cột, Vách, Dầm` | • **Multi-Rebar Annotation (MRA):** `BS-A3_SL & DK (MCN)-P` / `-T` (hoặc `BS-A1_...`) gắn tag `@BSA3-MRA_SL&DK_BOT1 : A3_P_MRA_SL&DK_BOT 2` (`Leader=True, Horizontal`)<br>• Thép đai: `@BSA3-RT_BOT : A3_P_RT_DK&KC_BOT` / `A3_T_RT_DK&KC_BOT` (`Leader=True, Horizontal`) | • `BS_BreakLine : 1-25`<br>• Spot Elevation: `BS-2-Cao độ mặt đứng` |

---

## 4. SÀN (Floors & Slab Reinforcement)

### Cấu kiện mô hình
- **Sàn kết cấu:** `Floor : IR_BTCT 100` (×11) *(các loại sàn còn lại là hoàn thiện gạch/granite/cỏ)*
- **Thép sàn:** 44 bộ Rebar (`D10 : Shape M_01`, `D8 : Shape M_01`, …) — **dùng trực tiếp Rebar Set**, không dùng Path/Area Reinforcement.

### Danh sách Sheet
- `STR.02.12` — BỐ TRÍ THÉP SÀN TRỆT (2 VPs: MB + MC)
- `STR.02.15` — THỐNG KÊ THÉP SÀN TRỆT
- `STR.04.02` — BỐ TRÍ THÉP SÀN LẦU - LỚP TRÊN (1 VP)
- `STR.04.03` — BỐ TRÍ THÉP SÀN LẦU - LỚP DƯỚI (1 VP)
- `STR.05.02` — BỐ TRÍ THÉP SÀN MÁI (1 VP)

### Quy cách bản vẽ Sàn
| Loại View | ViewType & Scale | View Template | Viewport Type | Dimension | Tag / Annotation | Detail Items / Cao độ |
|---|---|---|---|---|---|---|
| **MB Thép Sàn BOT (Lớp dưới)** | `EngineeringPlan` 1:60 (Coarse) | `BS-6-MBKC-Thép Sàn` (hoặc `BS-6-Bot-PX`, `BS-7-Bot-PY`) | `BS - Tên view MB, MĐ` / `Title Ref` | `IR_ 2.0` hoặc `@BS-Dim A3` | • Rebar Tag: `@BSA3-RT_MID : A3_T_RT_DK&KC_MID` hoặc `A3_P_RT_DK&KC_MID` (**`Leader = False`**, `Attached`, `Horizontal` & `Vertical`)<br>• Floor Tag: `@BS-Floor Tag` (`Leader=True, Free`) | • **`BS_TSLD-Nét Liền`** (ký hiệu rải thép lớp dưới nét liền)<br>• Spot Elevation: `BS-2-Cao độ mặt đứng` |
| **MB Thép Sàn TOP (Lớp trên / Thép mũ)** | `EngineeringPlan` 1:60 (Coarse) | `BS-8-MBKC-Thép Sàn-Top-PX` (hoặc `BS-8-Top-PY`) | `BS - Tên view MB, MĐ` | `IR_ 2.0` | Rebar Tag: `@BSA3-RT_MID : A3_P_RT_DK&KC_MID` (**`Leader = False`**, `Attached`, `Horizontal` & `Vertical`) | • **`BS_Symbol Thép Mũ Nét Đứt`** (ký hiệu thép mũ nét đứt)<br>• Spot Elevation: `BS-2-Cao độ mặt đứng` |
| **Mặt cắt Thép Sàn** | `Detail` 1:50 (Medium) | `BS-27-MC-Thép Sàn` | `BS - Tên view MC` | `IR_ 2.0`, `@BS-Dim A3` | — | Spot Elevation: `BS-2-Cao độ mặt đứng` |

---

## 5. BẢNG THỐNG KÊ THÉP DÙNG CHUNG (Móng / Cột / Dầm / Sàn)

Tất cả các sheet thống kê (`STR.02.04`, `STR.02.13`, `STR.02.14`, `STR.03.05`, `STR.04.11`, `STR.04.12`, `STR.05.06`) dùng **cùng 1 cấu trúc 12 cột** và phân tách theo **`Partition`**:

- **12 cột chuẩn:** `BS_QUANTITY`, `Rebar Number`, `Image`, `Bar Diameter`, `SoLuongDoanNoi`, `ChieuDaiDoanNoi`, `Quantity`, `TongChieuDaiTrong1Thanh`, `TongChieuDai`, `Ø≤10`, `Ø tu 10 den 18`, `Ø lon hon 18`
- **Quy ước lọc `Partition`:**
  - Móng: `Partition BeginsWith 'M'`
  - Giằng móng: `Partition Contains 'GM'`
  - Đà kiềng: `Partition Contains 'DK'`
  - Cột: `Partition Contains 'C'`
  - Dầm Lầu 1: `Partition Contains 'DL'`
  - Dầm Mái: `Partition Contains 'DM'`

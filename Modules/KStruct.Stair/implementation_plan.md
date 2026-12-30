# Kế Hoạch Nâng Cấp Toàn Diện Vẽ Thép Cầu Thang Việt Nam (`KStruct.StairRebar`)

## Mục tiêu & Bối cảnh Thực tế

Nâng cấp mô-đun [KStruct.StairRebar.csproj](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/KStruct.StairRebar.csproj) để **vẽ thành công tất cả các dạng cầu thang BTCT tại Việt Nam**, đúng **TCVN 5574:2018**, sát **biện pháp thi công thực tế ngoài công trường**, và **bám sát tuyệt đối hình học Solid bản thang đã dựng sẵn trong Revit** (không dùng đa giác giả định thoát ra ngoài bê tông).

Qua phân tích mã nguồn hiện tại và khảo sát trực tiếp các bản thang thực tế (điển hình như `BAN THANG 1`, `BAN THANG 2` dạng Model In-Place `Floors` và `THANG BTCT` dạng `Cast-In-Place Stair`), phiên bản cũ đang gặp **7 hạn chế cốt lõi**:

1. **Dùng đa giác lý tưởng hóa thay vì biên Solid thật**: [StairRebarPlanner.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairRebarPlanner.cs) dựng thanh thép từ vài thông số vô hướng (`L`, `H`, `h_b`), dẫn đến:
   - Khi chân vế cắt vát ngang theo đáy sàn/đà kiềng, thanh thép nhô cao hơn mặt bê tông sàn.
   - Khi chiếu nghỉ chẻ quạt có **cổ giật cấp đứng chữ Z** (rất phổ biến ở nhà phố VN, cao `150–750 mm`), thanh thép đi chéo xuyên qua khoảng không ngoài bê tông.
   - Khi đỉnh vế kết thúc trực tiếp vào mặt bên dầm tầng (`EndLandingLengthMm = 0`), code cũ mặc định giả định `endLandingLen = 600 mm` làm thanh thép đâm xuyên qua dầm `200 mm` bay ra khoảng không `480 mm`.
2. **Bỏ sót hoặc nhận nhầm Dầm Limon / Cạp Dầm đúc liền**: Kỹ sư VN thường dựng dầm cạp thang nghiêng (`200x300`, `250x350`) gộp chung làm một `Solid` trong cùng `BAN THANG`. Code cũ chưa đặt cốt dọc + cốt đai cho dầm limon và để các mặt dầm limon làm nhiễu phép đo chiều dày bản thang.
3. **Nhầm cơ học góc lõm ở cổ dưới**: Tại giao tuyến chiếu tới phẳng dưới – vế nghiêng, **mặt trên** mới là góc lõm `< 180°` chịu kéo âm (cần tách cắt chéo chữ X), còn **mặt đáy** là góc lồi `> 180°` (được phép uốn liền hoặc dùng thép chờ nối chồng). Ngược lại tại cổ trên (vế nghiêng – chiếu nghỉ trên), **mặt đáy** là góc lõm `< 180°` bắt buộc tách cắt chéo chữ X, còn thép mũ mặt trên là góc lồi `> 180°`.
4. **Thiếu lưới thép 2 phương cho bản chiếu nghỉ**: Hiện mới có các thanh kéo từ vế vào chiếu nghỉ trong bề rộng vế (`~900 mm`), bỏ trống cốt thép chịu lực phương ngang suốt chiều dài chiếu nghỉ (`~2000 mm`) và khe giếng thang giữa 2 vế.
5. **Chưa hỗ trợ các dạng thang đặc thù tại Việt Nam**:
   - **Thang zig-zag (bản gấp khúc dích dắc)** không có mặt đáy nghiêng phẳng.
   - **Thang cong / thang xoắn ốc** và **chiếu nghỉ chẻ quạt đáy xoắn (`RuledFace` / `CylindricalFace` / `HermiteFace`)** bị bỏ qua do chỉ lọc `PlanarFace`.
   - **Thang biến thiên bề rộng / vát xéo theo đất méo / khuyết góc cột** (1 `Rebar Set` cố định chiều dài sẽ thò ra ngoài biên xéo).
   - **Nhiều tấm `Floor` rời** hợp thành 1 cầu thang (vế vẽ bằng Sloped Floor riêng, chiếu nghỉ vẽ bằng Floor ngang riêng).
6. **Chưa ưu tiên bản thang kết cấu khi bấm trúng thang kiến trúc**: Trong Revit 2024, `Cast-In-Place Stair` (`OST_Stairs`) vẫn trả về `RebarHostData.IsValidHost() == true`, khiến [RevitStairSolidExtractor.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/RevitStairSolidExtractor.cs) nạp nhầm thang kiến trúc (có cả solid lớp đá ốp bậc `20 mm`) dù ngay bên dưới đã có `BAN THANG` kết cấu (`OST_Floors` / `OST_GenericModel`).
7. **Khả năng chịu lỗi khi tạo `Rebar` trong Revit**: Chỉ gọi `Rebar.CreateFromCurves`, chưa kết hợp `Rebar.CreateFreeForm` (`IList<CurveLoop>`) cho thanh biến thiên chiều dài, thanh không gian 3D (thang xoắn) hoặc thanh gãy nhiều khúc chữ Z không khớp `RebarShape` phẳng.

---

## Yêu cầu Người dùng Xem xét & Phê duyệt

> [!IMPORTANT]
> **Nguyên tắc "Bám sát bản thang có sẵn" & Tự động hóa cấu tạo TCVN**:
> 1. **Ưu tiên Host Kết cấu**: Khi người dùng chọn `OST_Stairs` nhưng trong mô hình có `OST_Floors` hoặc `OST_GenericModel` kết cấu hợp lệ giao trùng vị trí (>30% hộp bao vùng vế), công cụ sẽ **tự động ưu tiên ánh xạ sang bản thang kết cấu** (và lọc bỏ mọi sub-solid lớp ốp hoàn thiện mỏng `<= 45 mm` nếu đặt trực tiếp trên `Cast-In-Place Stair`).
> 2. **Hỗ trợ chọn đa cấu kiện (Multi-select)**: Cho phép chọn 1 cấu kiện nguyên khối HOẶC quét chọn nhiều tấm `Floor` nghiêng + `Floor` ngang rời để ghép thành 1 hệ thang liên hoàn.
> 3. **Cắt lát Solid thật & Kẹp biên bê tông (`Concrete Containment Clamp`)**: Mọi thanh thép đều được sinh từ mặt cắt thực của Solid bản thang + gối tựa liền kề (Dầm, Sàn, Móng/Đà kiềng, Vách/Cột), đảm bảo **không có bất kỳ đoạn thép hay mỏ neo nào nhô ra ngoài bê tông**.

---

## Câu hỏi Mở (Tùy chọn Tinh chỉnh)

> [!NOTE]
> Kế hoạch đã thiết kế sẵn tùy chọn trên giao diện cho cả 2 phương án thi công phổ biến tại công trường Việt Nam (với giá trị mặc định chuẩn nhất). Nếu bạn muốn đổi mặc định nào dưới đây, hãy cho mình biết:
> 1. **Liên kết chân thang với sàn/dầm/móng đổ trước**: Mặc định bật tùy chọn **Thép chờ chân thang (Starter Dowels chữ L nối chồng `40d`)** cho vế xuất phát từ móng/sàn tầng, hay mặc định **neo trực tiếp thanh chủ lực vế bẻ mỏ chữ L vào dầm/sàn** (có checkbox chuyển đổi sang Thép chờ)? *(Đề xuất mặc định: Neo trực tiếp + có checkbox "Tách thép chờ chân thang thi công 2 đợt")*.
> 2. **Dầm limon / cạp dầm đúc liền trong Solid bản thang**: Mặc định **tự động bố trí cốt dọc + cốt đai kín** cho dầm limon phát hiện được trong cùng Host (có checkbox bật/tắt trên UI).

---

## Kiến trúc Giải pháp Tổng thể

```mermaid
flowchart TD
    A["Chọn cấu kiện Revit (1 hoặc nhiều Floor / GenericModel / Monolithic Stair)"] --> B["RevitStairSolidExtractor"]
    B --> B1["Ưu tiên map sang Bản thang BTCT kết cấu & lọc bỏ lớp ốp bậc <= 45mm"]
    B1 --> B2["Triangulate mọi loại Face (Planar, Ruled, Cylindrical, Hermite) -> TriangulatedSolidMm"]
    B2 --> B3["Quét gối tựa lân cận: Dầm, Sàn tầng, Đài móng/Đà kiềng, Vách, Cột"]
    B3 --> C["UniversalStairTopologyAnalyzer"]
    C --> C1["Vế nghiêng chuẩn / vế ngắn / vát xéo / bậc đúc liền / cổ giật cấp chữ Z (chẻ quạt)"]
    C --> C2["Bản chiếu nghỉ / chiếu tới 2 phương (Landing Slabs)"]
    C --> C3["Dầm limon / cạp dầm nghiêng đúc liền (Integral Stringer Beams)"]
    C --> C4["Thang Zig-Zag bản gấp khúc bậc thang (Folded-Plate)"]
    C --> C5["Thang Cong / Xoắn ốc / Chiếu nghỉ đáy xoắn (Curved & Helical)"]
    C1 & C2 & C3 & C4 & C5 --> D["ConcreteSectionSlicer (Cắt lát 2D/3D trực tiếp trên Mesh + Gối tựa)"]
    D --> E["StairRebarPlanner (Cấu tạo chuẩn TCVN 5574:2018 & Thi công VN)"]
    E --> F["StairConcreteContainmentClamp (Kiểm định & Kẹp biên bê tông 100% trừ Cover)"]
    F --> G["RevitStairRebarBuilder (CreateFromCurves + Fallback/Varying CreateFreeForm)"]
    F --> H["StairRebarWindow (Review mặt cắt Solid thật + Mặt bằng + Dầm limon)"]
    G --> I["StairDetailSectionService (Mặt cắt chi tiết idempotent, Dim, Cao độ, Tag L-leader)"]
```

---

## Chi tiết Thay đổi Theo Từng Thành phần

### 1. Mô hình Hình học Lưới 3D & Máy Cắt Lát Bê Tông Thật (`Geometry & Solid Slicing`)

#### [MODIFY] [StairGeometryModels.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairGeometryModels.cs)
Mở rộng mô hình hình học độc lập Revit API (chạy được 100% trong `net8.0` test runner):
- Bổ sung `StairComponentKind`: `InclinedFlight`, `SteppedWinderFlight`, `ZigZagFoldedFlight`, `CurvedHelicalFlight`, `FlatLandingSlab`, `IntegralStringerBeam`.
- Bổ sung `MeshTriangleMm`, `SubSolidMeshMm` (lưu lưới tam giác kín + `VolumeMm3` + danh sách `SurfaceFaceSample` cho cả mặt phẳng lẫn mặt cong `IsCurvedFace`).
- Bổ sung `SupportBoxMm` mở rộng từ `BeamSupportBoxMm` với `SupportKind` (`Beam`, `FloorSlab`, `Foundation`, `Wall`, `Column`).
- Bổ sung vào `StairFlightGeometry`:
  - `LongitudinalConcreteLoop2D`: đa giác mặt cắt dọc thực tế `(u, z)` trích xuất từ phép cắt lát Solid bản thang, phản ánh chính xác chân vát ngang, **cổ giật cấp đứng chữ Z** (`StartVerticalStepMm`, `EndVerticalStepMm`, bề dày cổ đứng `StemThicknessMm`), tam giác bậc đúc liền, và hộp tiết diện dầm/sàn hai đầu (`StartSupportProfile2D`, `EndSupportProfile2D`).
  - `PlanBoundaryPolygon2D`: biên chiếu bằng `(u, v)` để phát hiện vế **vát xéo / biến thiên bề rộng / khuyết góc cột** (`IsVaryingWidthOrSkewed`, hàm nội suy `GetValidVRangeAtU(u, coverSide)` và `GetValidURangeAtV(v, coverEnd)`).
- Bổ sung `StairLandingGeometry` (bản chiếu nghỉ độc lập 2 phương `U x V`, danh sách vế nối vào, các biên kê dầm/tường) và `StairStringerBeamGeometry` (trục gãy 3D của dầm limon cạp thang, bề rộng `b`, chiều cao `h`).
- Bổ sung `ZigZagStepSegment` (danh sách bậc ngang – cổ đứng liên hoàn) và `HelicalSpineStation` (chuỗi trạm dọc trục cong 3D: `CenterMm`, `Tangent`, `RadialDir`, `NormalUp`, `WidthMm`, `ThicknessMm`).
- Bổ sung `StairSystemModel` gom toàn bộ `Flights`, `Landings`, `StringerBeams`, `ZigZagFlights`, `CurvedFlights` của tổ hợp thang.

#### [NEW] [ConcreteSectionSlicer.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/ConcreteSectionSlicer.cs)
Bộ cắt lát hình học thuần C# trên `SubSolidMeshMm`:
- `SliceMeshWithPlane(SubSolidMeshMm mesh, Point3Mm planeOrigin, Vector3Mm planeNormal, Vector3Mm axisU, Vector3Mm axisZ)`: tìm giao tuyến giữa mặt phẳng cắt dọc/ngang với tất cả tam giác `MeshTriangleMm`, nối thành các vòng đa giác kín 2D `List<List<Point2Mm>>`.
- `MeasureSectionBounds(polygon2D, u)`: đo chính xác `zBottom(u)` và `zTopWaist(u)` (loại trừ phần răng cưa mũi bậc để lấy đúng mặt trên eo bản chịu lực, đồng thời giữ biên răng cưa cho thép mũi bậc).
- `ClampPolylineInsideConcrete(...)` (`StairConcreteContainmentClamp`): kiểm tra từng đoạn của đường tim thép với tổ hợp miền bê tông (`Host Solid ∪ Adjacent Supports`), tự động thu ngắn / bẻ mỏ neo chữ L hoặc chữ U nằm gọn trong chiều rộng dầm/bản và đảm bảo khoảng hở bê tông bảo vệ `Cover`, không để bất kỳ đoạn thẳng nào `< 25 mm` gây lỗi bán kính uốn Revit.

---

### 2. Trích xuất Solid Revit Đa Cấu Kiện & Mặt Cong (`Revit Extractor`)

#### [MODIFY] [RevitStairSolidExtractor.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/RevitStairSolidExtractor.cs)
- Hỗ trợ trích xuất từ **1 hoặc nhiều `Element`** được chọn (ví dụ người dùng chọn nhiều tấm `Floor` vế + chiếu nghỉ, hoặc chọn 1 `BAN THANG` nguyên khối, hoặc `Stairs`). Each `Rebar` group sẽ giữ `HostElementId` tương ứng với tấm `Solid` chứa nó!
- **Cải tiến `ResolveValidRebarHosts`**:
  - Khi người dùng chọn `OST_Stairs` / `StairsRun` / `StairsLanding`, **luôn quét tìm bản thang kết cấu (`OST_Floors` / `OST_GenericModel` có `IsValidHost()`) giao trùng hộp bao** trước tiên. Nếu tìm thấy bản thang kết cấu có mặt nghiêng hoặc giật bậc tương ứng, tự động chuyển sang bản thang kết cấu để không đặt thép nhầm vào thang kiến trúc.
  - Nếu dự án dùng trực tiếp `Cast-In-Place Stair` làm kết cấu (không có `Floor` kết cấu riêng): trích xuất tất cả sub-solid của `Stairs` (kể cả geometry của `StairsRun` và `StairsLanding`), nhưng **lọc bỏ các sub-solid tấm mỏng hoàn thiện mặt bậc** (chiều dày đứng `<= 45 mm` và thể tích rời từng bậc).
- **Đọc đầy đủ mọi loại mặt cong bằng `Face.Triangulate()`**:
  - Không còn bỏ qua `RuledFace`, `CylindricalFace`, `HermiteFace`, `RevolvedFace` (`if (!(face is PlanarFace)) continue;` cũ được thay bằng bộ trích xuất kép: lấy thông số chính xác cho `PlanarFace` & `CylindricalFace`, đồng thời `Triangulate()` mọi mặt thành `SubSolidMeshMm`).
- **Quét đầy đủ Gối tựa lân cận (`ExtractSupportBoxesMm`)**:
  - Thu thập `OST_StructuralFraming` (Dầm), `OST_Floors` (Sàn tầng trên/dưới), `OST_StructuralFoundation` (Đài móng/Đà kiềng chân thang), `OST_Walls` (Vách BTCT), `OST_StructuralColumns` (Cột) có `RebarHostData.IsValidHost() == true`.

---

### 3. Bộ Phân Tích Hình Học Mọi Dạng Cầu Thang Việt Nam (`Universal Analyzer`)

#### [MODIFY] [StairSolidAnalyzer.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairSolidAnalyzer.cs)
Nâng cấp `StairSolidAnalyzer` thành bộ phân tích đa hình thái `AnalyzeSystem(...)` (vẫn giữ hàm `Analyze(...)` tương thích ngược với unit test cũ):

1. **Tách Dầm Limon / Cạp Dầm Đúc Liền (`DetectIntegralStringerBeams`)**:
   - Phát hiện sub-solid hoặc sườn biên có bề rộng ngang `120 mm <= b <= 350 mm` và chiều cao tiết diện `h >= 220 mm` (`h >= 1.6 * h_slab`) chạy dọc biên vế thang.
   - Đưa vào `StairSystemModel.StringerBeams` và tách khỏi tập mặt đáy bản thang để phép tính bề rộng và chiều dày eo bản `h_b` chính xác tuyệt đối.
2. **Nhận diện Vế Nghiêng Phẳng, Vế Ngắn (2–3 bậc), Vế Vát Xéo & Cổ Giật Cấp Chữ Z (Chẻ Quạt)**:
   - Hạ ngưỡng diện tích mặt đáy xuống `0.06 m²` (kèm kiểm tra tỷ lệ hình học bản thang `width >= 350 mm`, `horizLen >= 180 mm`) để bắt trọn cả các vế ngắn 2–3 bậc ở thang lệch tầng hoặc sau chiếu nghỉ chẻ quạt (như Vế 3 `horizLen = 350 mm` của `BAN THANG 1`).
   - Sử dụng `ConcreteSectionSlicer` cắt dọc Solid theo `RunDir` để nhận diện chính xác:
     - **Chân vế vát ngang phẳng** (giao trực tiếp với đáy sàn/đà kiềng).
     - **Cổ giật cấp đứng chữ Z** (`StartVerticalStepMm > 80 mm` hoặc `EndVerticalStepMm > 80 mm`) nối giữa chiếu nghỉ thấp và vế cao (hoặc chân đứng tựa lên sàn như `BAN THANG 2`).
     - **Đỉnh/chân kết thúc thẳng vào dầm/sàn/móng** mà không có chiếu nghỉ phụ (`EndLandingLengthMm = 0`, gắn `EndSupportBox`).
     - **Biên mặt bằng xéo / hình thang / khuyết cột** (`PlanBoundaryPolygon2D`).
3. **Nhận diện Bản Chiếu Nghỉ 2 Phương (`DetectLandingSlabs`)**:
   - Gom các tấm bản ngang (`|Nz| >= 0.96`, dày `70–350 mm`) thuộc cầu thang thành danh sách `StairLandingGeometry` không trùng lặp (ví dụ 1 chiếu nghỉ chữ U chung cho Vế 1 và Vế 2, hoặc 2 chiếu nghỉ góc chữ L/chẻ quạt), xác định phương nhịp chính và biên dầm/tường đỡ.
4. **Nhận diện Thang Zig-Zag Bản Gấp Khúc (`DetectZigZagFlights`)**:
   - Khi Solid (hoặc chuỗi mặt) không có mặt đáy nghiêng liên tục mà gồm chuỗi tuần hoàn `>= 2` bậc có mặt đáy ngang song song mặt bậc trên và mặt đứng cổ bậc song song nhau với chiều dày bản `70–250 mm`, ghép thành `ZigZagFoldedFlight` theo hướng đi lên.
5. **Nhận diện Thang Cong / Xoắn Ốc & Chiếu Nghỉ Đáy Xoắn (`DetectCurvedAndWarpedFlights`)**:
   - Khi mặt đáy là `RuledFace` / `HermiteFace` hoặc mặt bên là `CylindricalFace` có độ chênh cao `DeltaZ >= 250 mm`: lấy mẫu lưới UV dọc theo gradient cao độ `Z` để trích xuất đường trục cong 3D `HelicalSpineStation[]` từ chân lên đỉnh thang.

---

### 4. Bộ Lập Kế Hoạch Cốt Thép Chuẩn TCVN 5574:2018 & Thực Tế Thi Công (`Planner`)

#### [MODIFY] [StairRebarOptions.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairRebarOptions.cs)
Bổ sung các vai trò thanh (`StairBarRole`) và tùy chọn thực tế thi công Việt Nam:
- `StarterDowelStart` (thép chờ chân thang thi công 2 đợt, nối chồng `L_lap = max(40d, 300mm)`).
- `LandingBottomTransverse`, `LandingTopTransverse`, `LandingBottomLongitudinal`, `LandingTopLongitudinal` (lưới chiếu nghỉ 2 phương).
- `SteppedStemVerticalU`, `SteppedStemDist` (thép chữ U/Z và thanh phân bố góc cho cổ giật cấp đứng thang chẻ quạt).
- `StringerTopLongitudinal`, `StringerBottomLongitudinal`, `StringerStirrup` (thép dọc & đai kín dầm limon).
- `ZigZagStepLoopBar`, `ZigZagCornerDistBar` (khung thép uốn chữ U/Z lồng nhau từng bậc thang zig-zag).
- `HelicalLongitudinalBottom`, `HelicalLongitudinalTop`, `HelicalTorsionStirrup` (thép dọc không gian 3D & đai kín chống xoắn thang cong/xoắn).
- Hỗ trợ chế độ `VaryingCurveLoopsMm` (`List<List<Point3Mm>>`) trong `StairRebarGroupSpec` cho các dải thanh biến thiên chiều dài (vế vát xéo, rẻ quạt, thang xoắn) bên cạnh `PointsMm` chuẩn.

#### [MODIFY] [StairRebarPlanner.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairRebarPlanner.cs)
Triển khai đầy đủ các quy tắc cấu tạo TCVN 5574:2018 và thực tế công trường VN, kết hợp `ConcreteSectionSlicer`:

```csharp
// Minh họa quy tắc tách góc lõm TCVN & kẹp biên bê tông thực tế:
// 1. CỔ TRÊN (Vế nghiêng -> Chiếu nghỉ trên):
//    - Lớp ĐÁY là góc lõm (<180°) chịu kéo dương -> BẮT BUỘC tách chữ X:
//      + Thanh đáy vế đâm thẳng qua cổ thang lên lớp trên chiếu nghỉ đoạn >= L_an
//        (nếu chiếu nghỉ ngắn hoặc gặp biên ngoài/dầm: dừng cách biên CoverSide và bẻ mỏ 90° xuống nằm gọn trong bê tông).
//      + Thanh đáy chiếu nghỉ đâm thẳng qua cổ thang lên lớp trên bản vế đoạn >= L_an.
//    - Lớp TRÊN (mũ gối âm) là góc lồi (>180°) -> Uốn liền từ mặt trên chiếu nghỉ xuống mặt trên vế đoạn >= max(L/4, 600mm).
//
// 2. CỔ DƯỚI (Chiếu tới phẳng dưới -> Vế nghiêng):
//    - Lớp TRÊN là góc lõm (<180°) -> Tách chữ X (thanh mũ trên vế đâm thẳng xuống neo vào đáy chiếu tới/dầm;
//      thanh trên chiếu tới đâm ngang neo vào đáy vế).
//    - Lớp ĐÁY là góc lồi (>180°) -> Uốn liền trơn hoặc tách Thép chờ chân thang (Starter Dowel) nối chồng 40d.
//
// 3. ĐẦU VẾ KẾT THÚC TRỰC TIẾP VÀO DẦM/SÀN/MÓNG (Không có chiếu nghỉ phụ):
//    - Kéo vào trong tiết diện dầm/sàn đến (b_support - Cover) và bẻ mỏ 90° lên/xuống vừa khít chiều cao dầm [Z_min+Cover .. Z_max-Cover].
//
// 4. CỔ GIẬT CẤP ĐỨNG CHỮ Z (Thang chẻ quạt nhà phố):
//    - Tuyệt đối không nối chéo qua không khí; thanh đáy chiếu nghỉ dưới neo vào bản đứng & bẻ lên,
//      thanh cổ đứng chữ U/L neo nối chồng lên lớp trên/dưới vế trên theo đúng đa giác chữ Z của Solid.
```

- **Vế biến thiên bề rộng / vát xéo**: Chia bước `a = SpacingMm` dọc theo phương rải, tại mỗi lát cắt `v_i` cắt trực tiếp `PlanBoundaryPolygon2D` và `LongitudinalConcreteLoop2D(v_i)` để sinh danh sách `VaryingCurveLoopsMm` bám khít biên xéo của bản thang trừ `CoverSide`.
- **Chiếu nghỉ 2 phương**: Bố trí cốt thép phương ngang chiếu nghỉ (vuông góc hướng vế hoặc gối lên 2 dầm/tường biên) cho toàn bộ bề rộng chiếu nghỉ, tự dịch cao độ lớp thép `1*d` so với thanh dọc vế để không chồng tim thép.
- **Dầm limon đúc liền**: Bố trí thép dọc đáy & đỉnh chạy theo trục gãy của dầm limon (tách neo chéo tại góc lõm dầm limon y hệt dầm gãy khúc TCVN!) + cốt đai kín vuông góc trục dầm.
- **Thang Zig-Zag**: Sinh các vòng thép chữ U/Z lồng nhau theo từng cặp (bản ngang bậc `i` – cổ đứng bậc `i` – neo vào bậc `i+1`) cho cả hai mặt bản, kèm thanh phân bố ngang tại mọi góc gãy trong/ngoài.
- **Thang Cong / Xoắn Ốc**: Nội suy `N` sợi thép dọc lớp dưới & lớp trên theo các đường offset bán kính từ mép trong ra mép ngoài dọc `HelicalSpineStation[]` (neo móc vào dầm/sàn hai đầu), và rải cốt đai kín chữ nhật theo mặt phẳng pháp tuyến tại từng bước cung `s_k`.

---

### 5. Bộ Dựng Rebar Revit Chịu Lỗi 100% (`Builder`)

#### [MODIFY] [RevitStairRebarBuilder.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/RevitStairRebarBuilder.cs)
- Mở rộng `BuildSystemRebar(...)` nhận `StairSystemRebarPlan` (hỗ trợ đa Host khi cầu thang ghép từ nhiều tấm `Floor`), quản lý xóa/cập nhật idempotent theo Partition `KStruct_Stair_{hostId}_{componentKey}` và vẫn xóa sạch Partition cũ `KStruct_Stair_{hostId}_F{i}` để nâng cấp mượt mà.
- **Chiến lược tạo `Rebar` 2 tầng đảm bảo không bao giờ rớt thanh**:
  1. Với nhóm thanh phẳng đồng nhất (`VaryingCurveLoopsMm.Count == 0`): gọi `Rebar.CreateFromCurves(..., RebarStyle.Standard / StirrupTie, ...)` + `SetLayoutAsMaximumSpacing(...)`.
  2. Với nhóm thanh biến thiên chiều dài (vế xéo, chẻ quạt), thanh cong không gian 3D (thang xoắn), hoặc **bất kỳ nhóm nào mà `Rebar.CreateFromCurves` báo lỗi hình học uốn nhiều khúc**: tự động chuyển sang tạo `CurveLoop` cho từng thanh trong dải rải và gọi `Rebar.CreateFreeForm(doc, barType, host, curveLoops, out validationResult)`!
- Gán đầy đủ `NUMBER_PARTITION_PARAM`, `ALL_MODEL_INSTANCE_COMMENTS` (mô tả tiếng Việt rõ vai trò từng thanh để thống kê & gắn Tag), và bật `SetUnobscuredInView` cho View 3D / Section hiện hành.

---

### 6. Mặt Cắt Chi Tiết & Giao Diện Review Solid Thực Tế (`UI & Documentation`)

#### [MODIFY] [StairDetailSectionService.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairDetailSectionService.cs)
- **Idempotent Section Update**: Nếu mặt cắt `MC THANG - {host.Name} - VẾ {i}` đã tồn tại từ lần chạy trước, tái sử dụng hoặc xóa sạch mặt cắt cũ cùng tên trước khi tạo lại thay vì đẻ thêm `(2)`, `(3)` gây rác Project Browser.
- Mở rộng hộp cắt (`CropBox`) ôm trọn cả cổ giật cấp chữ Z, chân đứng, dầm đỡ hai đầu và thang zig-zag; bổ sung mặt cắt ngang cho Dầm limon / Thang xoắn khi có.
- Cải thiện Dim, SpotElevation và Tag thép L-leader `90°` xếp tầng hai phía trên/dưới không chồng chữ.

#### [MODIFY] [StairRebarEntryCommand.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairRebarEntryCommand.cs)
- Hỗ trợ nhận diện đa cấu kiện đang chọn hoặc cho phép chọn 1 cấu kiện / nhiều tấm bản thang (`PickObjects` hoặc `PickObject` linh hoạt), hiển thị tóm tắt đầy đủ số lượng Vế, Chiếu nghỉ 2 phương, Dầm limon, Vế Zig-Zag / Thang xoắn đã nhận diện.

#### [MODIFY] [StairRebarWindow.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/StairRebar/StairRebarWindow.cs)
- Nâng cấp khung **Review Mô Phỏng Revit** bên phải:
  - Vẽ **đúng đa giác mặt cắt bê tông thực `LongitudinalConcreteLoop2D`** cắt từ Solid (hiển thị trung thực chân cắt ngang, cổ giật cấp đứng chữ Z, bậc BTCT đúc liền, tiết diện dầm/sàn đỡ hai đầu, khung bậc zig-zag hoặc sơ đồ chiếu bằng cho thang cong/vế xéo) thay cho hình bình hành giả định cũ.
  - Thêm danh sách chọn xem từng thành phần trong hệ thang (Vế 1, Vế 2, Vế 3, Chiếu nghỉ, Dầm limon, Thang xoắn/Zig-Zag).
  - Bổ sung các tùy chọn thi công thực tế VN gọn gàng:
    - Checkbox **Tách thép chờ chân thang (thi công 2 đợt, nối chồng `40d`)**.
    - Checkbox **Bố trí lưới thép chiếu nghỉ 2 phương**.
    - Checkbox **Bố trí thép Dầm limon / Cạp dầm đúc liền** (tự động hiện khi phát hiện dầm limon).

---

## Kế hoạch Kiểm thử & Xác minh (`Verification Plan`)

### 1. Kiểm thử Tự động (`Automated Tests` & CI)
Mở rộng dự án [StairRebarLogic.csproj](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/tests/StairRebarLogic/StairRebarLogic.csproj) và [Program.cs](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/tests/StairRebarLogic/Program.cs) (đang được chạy tự động trong `.github/workflows/revit2024-build.yml`) để kiểm tra toàn bộ các ca cầu thang Việt Nam:
1. **Thang 1 vế thẳng & chân cắt vát ngang theo đáy sàn/đà kiềng** (đảm bảo thanh thép không nhô khỏi cao độ mặt trên sàn dưới).
2. **Thang 2 vế chữ L / chữ U có chiếu nghỉ phẳng 2 phương** (kiểm tra đủ thép dọc vế + lưới ngang chiếu nghỉ phủ kín toàn bộ bề rộng buồng thang).
3. **Thang 3 vế nhà phố có chiếu nghỉ chẻ quạt giật cấp đứng chữ Z + vế ngắn kết thúc thẳng vào dầm tầng** (mô phỏng chính xác tọa độ thực của `BAN THANG 1` và `BAN THANG 2` — kiểm định 100% đoạn thép nằm gọn trong bê tông + dầm, không có thanh nào đi xuyên qua không khí ở góc chữ Z hay bắn lố qua mặt sau dầm).
4. **Dầm limon cạp thang đúc liền (`200x300`)** (kiểm tra tách đúng dầm limon không làm sai `h_b` của bản thang, sinh đủ thép dọc gãy khúc tách chữ X + cốt đai kín).
5. **Quy tắc cơ học góc lõm TCVN ở cả Cổ trên (lớp đáy tách chữ X, lớp trên uốn lồi) và Cổ dưới (lớp trên tách chữ X, lớp dưới góc lồi / thép chờ `40d`)**.
6. **Thang vát xéo / biến thiên bề rộng theo đất méo** (kiểm tra sinh `VaryingCurveLoopsMm` bám sát biên xéo trừ `CoverSide`, không thò ra ngoài biên).
7. **Thang Zig-Zag (bản gấp khúc bậc thang)** (nhận diện không cần mặt đáy nghiêng, sinh khung thép chữ U/Z lồng nhau từng bậc + thép phân bố góc).
8. **Thang Cong / Xoắn ốc & Chiếu nghỉ đáy xoắn `RuledFace`** (nhận diện từ lưới tam giác mặt cong, sinh thép dọc xoắn 3D + đai kín chống xoắn).

Các lệnh kiểm tra chạy cục bộ:
```powershell
dotnet run --project tests/StairRebarLogic/StairRebarLogic.csproj --configuration Release
dotnet run --project tests/RibbonRegistration/RibbonRegistration.csproj --configuration Release
dotnet run --project tests/ExistingProjectRebar/ExistingProjectRebar.csproj --configuration Release
dotnet build KStruct.csproj --configuration Release
```

### 2. Kiểm thử Thực tế trên Mô hình Revit 2024 & CI GitHub Actions
- Build `KStruct.dll` và `KStruct.StairRebar.dll` bản `Release` trên máy, kiểm tra thực tế quá trình trích xuất hình học, lập phương án thép và kiểm định bao hình bê tông trên các bản thang thật (`BAN THANG 1`, `BAN THANG 2` và `THANG BTCT`) để xác nhận 100% nhóm thép hợp lệ, bám khít Solid.
- Push nhánh `chinh_sua_ve_thep`, tạo Pull Request và theo dõi cả 2 workflow (`Repository checks` và `Revit 2024 build and preferences`) xanh hoàn toàn trên đúng SHA mới nhất theo quy định trong [AGENTS.md](file:///C:/Users/Cty%20ALA/.gemini/antigravity/worktrees/KStruct/chinh_sua_ve_thep/AGENTS.md).

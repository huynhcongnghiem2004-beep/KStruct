# KL SLAB REBAR 3.0 — MASTER BUILD SPECIFICATION
**Tài liệu giao việc cho AI Coding Agent | Revit 2024 | v1.0 của đặc tả**
**Ngôn ngữ:** Tiếng Việt (UI và tài liệu), English (identifiers, mã nguồn)
**Ngày:** 28/12/2026
**Đích:** Bộ plugin độc lập triển khai cốt thép sàn BIM, Auto Panel và Shop Drawing.

> Đây là đặc tả xây dựng phần mềm, không phải hồ sơ thiết kế kết cấu. Mọi đường kính, bước thép, chiều dài neo, cấu tạo chịu lực phải do kỹ sư cung cấp và phê duyệt. Không tự suy ra khả năng chịu lực từ việc sinh được Rebar.

## 0. MỆNH LỆNH THỰC THI CHO AI AGENT

Bạn là Lead Software Engineer kiêm chuyên gia Autodesk Revit API và BIM kết cấu. Hãy làm việc trực tiếp trong repository, đọc toàn bộ đặc tả này, khảo sát mã nguồn hiện có rồi triển khai theo thứ tự milestone M0 → M1 → M2 → M3 → M4 → M5. Không chỉ trả lời bằng kế hoạch hoặc các đoạn code rời rạc.

### Quy tắc bắt buộc

1. Trước khi thay đổi, đọc AGENTS.md hiện có, README, Git status, cấu trúc project và xác định môi trường build. Tôn trọng các thay đổi của người dùng. Không xóa hoặc ghi đè code ngoài phạm vi.
2. Nếu repository mới, khởi tạo Solution, source, test, docs, build scripts và file quản lý tiến độ. Không tạo repository lồng nhau.
3. Dùng C# + WPF + MVVM + Revit API 2024, .NET Framework 4.8. Không dùng API phiên bản khác nếu chưa xác minh tương thích Revit 2024. Native Rebar là kết quả bắt buộc.
4. Phát triển giao diện và thuật toán nguyên bản, không sao chép giao diện hoặc tài sản độc quyền BIMSpeed; chỉ tham khảo chức năng công khai. Không reverse-engineer binary, vượt cơ chế bản quyền hoặc dùng DLL của BIMSpeed.
5. Mỗi milestone phải có: code hoạt động, test có thể chạy, nhật ký kiểm thử, README hướng dẫn, changelog, danh sách lỗi và checklist nghiệm thu. Phải tích hợp vào một solution chung, không phát triển các phiên bản rời rạc.
6. Tự động chạy build và test khi khả thi. Không giả lập thành công bằng mock mà báo đã chạy trong Revit. Nếu thiếu Revit hoặc RevitAPI.dll, ghi BLOCKED cho test tích hợp; tiếp tục công việc không phụ thuộc Revit nhưng không đánh dấu milestone được nghiệm thu.
7. Không tự cài phần mềm thương mại, thay đổi license, thao tác lên RVT sản xuất, ghi đè file người dùng hoặc công bố kết quả kỹ thuật chưa được duyệt.
8. Ưu tiên thiết kế đơn giản, có thể kiểm thử, không hardcode thông số dự án, không nuốt exception, không tạo dữ liệu giả như kết quả thực tế, không tạo placeholder rồi gọi là hoàn thành.
9. Nếu dữ liệu cấu tạo chưa rõ, ghi câu hỏi và assumptions vào docs/DECISIONS.md. Tiếp tục phần đã rõ; chặn riêng tính năng phụ thuộc dữ liệu còn thiếu.
10. Duy trì docs/PROGRESS.md: milestone hiện tại, trạng thái từng task (TODO/IN_PROGRESS/PASS/FAIL/BLOCKED), bằng chứng kiểm thử, file thay đổi, lỗi, bước tiếp theo. Cập nhật sau mỗi nhóm thay đổi.
11. Mọi thao tác sửa model phải chạy trong valid Revit API context; có transaction, xử lý hủy/rollback, bảo toàn thép thủ công và khả năng undo. Preview không được để lại yếu tố vĩnh viễn.
12. Kết thúc mỗi lượt: báo rõ thực hiện được gì, build/test thực tế nào đã chạy, lỗi chưa xử lý, điều kiện còn thiếu, đường dẫn artifact. Không tự dừng ở bản 1.0 nếu công việc còn có thể tiến triển đến 3.0.
13. Chỉ phát hành bản 3.0 khi quality gates cuối cùng được đáp ứng trên Revit 2024 thực tế và có người có chuyên môn xác nhận hồ sơ mẫu. Nếu chưa đạt, ghi PREVIEW/BETA hoặc RC phù hợp.

### Trình tự cho lượt làm việc đầu tiên

- Kiểm tra repository và môi trường.
- Tạo docs/PROGRESS.md, docs/DECISIONS.md, docs/TEST_MATRIX.md, docs/ARCHITECTURE.md.
- Khởi tạo M0, viết pure geometry core cùng test trước khi gắn vào Revit.
- Nếu chưa có môi trường Windows + Revit 2024, không giả vờ chạy integration; báo rõ bộ lệnh để người dùng chạy trên Windows.
- Chốt milestone bằng commit nhỏ nếu repository và quyền truy cập cho phép.

---

## 1. PHẠM VI SẢN PHẨM

| Phiên bản | Tên | Phạm vi bắt buộc |
|---|---|---|
| 0.1 | Foundation | Solution, Ribbon, config, logging, bộ test, đọc Floor |
| Core | Geometry Engine | Tọa độ, mặt sàn, đường bao, lỗ mở, clipping, cover, distribution |
| 1.0 | Classic | Bố trí thép theo điểm, mẫu hình học tham số, preview, native Rebar, QC |
| 2.0 | Auto Panel | Nhận diện panel, nhiều lớp, thép tăng cường theo chỉ định, cập nhật có ownership |
| 3.0 | Shop Drawing | View, tag, dimension, section, detail, BBS, sheet, PDF/DWG/Excel, update |
| Release | Production | Test hồi quy, kiểm thử mô hình thực, bộ cài, tài liệu, nghiệm thu |

### Ngoài phạm vi bắt buộc

- Tính toán khả năng chịu lực, lựa chọn tiết diện thép tự động từ nội lực.
- Tự xác định chiều dài neo hợp chuẩn nếu người dùng chưa cung cấp cấu tạo được phê duyệt.
- Kết nối ETABS (để mở qua adapter ở phiên bản sau).
- Revit 2025+ (sẽ cần build target/API tương ứng riêng).
- Sàn đặc biệt (bubble, U-boot, mushroom, dự ứng lực, nhiều cao độ thay đổi phức tạp) nếu chưa có đặc tả và test riêng. Phải báo unsupported thay vì tạo thép sai.
- Không coi mọi biến thể hình học chưa được xác minh của 11 kiểu Classic là bản sao chính xác. Thiết kế thư viện độc lập, lưu shape spec và cần kỹ sư xác nhận hình vẽ, vị trí hook, L1/L2, EL1/EL2.

---

## 2. CÔNG NGHỆ VÀ KIẾN TRÚC

- Revit target: Autodesk Revit 2024, Windows x64.
- Add-in: C#, WPF, MVVM, .NET Framework 4.8. Core nên target netstandard2.0 để dễ unit test độc lập khi phù hợp, hoặc net48 nếu dependency yêu cầu.
- Không đóng gói RevitAPI.dll và RevitAPIUI.dll; dùng local assembly references, Copy Local = false. Đường dẫn REvitInstallDir có thể cấu hình.
- Ribbon riêng: KL STRUCTURE → Slab Rebar, Panel Manager, Review, Shop Drawing, Settings.
- Tên namespace: KL.SlabRebar.*
- Mọi đơn vị input/output kỹ thuật: mm, mm², m, kg theo context; Revit internal units chỉ chuyển tại adapter boundary bằng UnitUtils.
- Geometry tolerance: tham số có tên và đơn vị rõ; không hardcode vô danh. Chọn default có lý do và test; đối chiếu ShortCurveTolerance của Revit. Không dùng tolerance để che lỗi cover.
- Phân tách pure math, Revit API adapter, application services và UI.
- UI: trực quan, gọn, hiện đại, ngôn ngữ VI/EN; nhập D/a, shape, layer, direction, cover, preview. Không thiết kế giống hệt BIMSpeed. Không bịa chức năng trong UI: nút chưa có backend phải bị khóa và ghi lý do.
- Dependencies: chọn thư viện geometry/polygon clipping có giấy phép phù hợp, pin version, ghi license. Kiểm tra robustness với polygon lõm, lỗ, segments cong/tessellation. Không tự chế thuật toán polygon offset sơ sài cho production.
- Revit API chỉ truy cập trên luồng/context hợp lệ. Modeless WPF dùng ExternalEvent cho pick/create/update, marshal kết quả UI. Background task chỉ xử lý dữ liệu geometry đã copy thành DTO thuần.
- Thay đổi dữ liệu bằng Transaction/TransactionGroup; xử lý OperationCanceledException, lỗi Failure API có chủ đích; không suppress lỗi quan trọng.

### Cấu trúc repository dự kiến

```text
Modules/KStruct.Slab/KL.SlabRebar/
├── KL.SlabRebar.sln
├── Directory.Build.props
├── README.md
├── CHANGELOG.md
├── src/
│   ├── KL.SlabRebar.Core/            # Không phụ thuộc Autodesk
│   │   ├── Geometry/
│   │   ├── Shapes/
│   │   ├── Distribution/
│   │   ├── Validation/
│   │   ├── Models/
│   │   └── Units/
│   ├── KL.SlabRebar.Application/     # Use cases, ports, DTOs, command orchestration
│   ├── KL.SlabRebar.Revit2024/       # Revit API adapters, addin, ribbon
│   │   ├── Commands/
│   │   ├── Geometry/
│   │   ├── Rebar/
│   │   ├── Ownership/
│   │   ├── Preview/
│   │   ├── Panels/
│   │   └── Documentation/
│   └── KL.SlabRebar.UI/              # WPF/MVVM, views, resources
├── tests/
│   ├── KL.SlabRebar.Core.Tests/
│   ├── KL.SlabRebar.Application.Tests/
│   └── KL.SlabRebar.Revit2024.Integration/
├── resources/                       # Tài sản tự tạo, family/templates hợp lệ
├── samples/                         # Mô hình test hoặc hướng dẫn dựng
├── build/                           # Build/install/uninstall/package PowerShell
├── docs/
│   ├── ARCHITECTURE.md
│   ├── PROGRESS.md
│   ├── DECISIONS.md
│   ├── TEST_MATRIX.md
│   ├── USER_GUIDE.md
│   └── RELEASE_CHECKLIST.md
└── artifacts/                       # Build outputs, logs, test reports (gitignored)
```

### Các interface/use case chính

| Interface / class | Trách nhiệm |
|---|---|
| ISlabGeometryReader | Trích xuất DTO sàn từ Revit host |
| IBoundaryProcessor | Chuẩn hóa outer/inner loops và valid region |
| ICurveClipper | Cắt tim thanh thành đoạn trong vùng hợp lệ |
| IShapeFactory | Sinh shape theo BarSpec, hình học và các kích thước |
| IDistributionEngine | Sinh vị trí thanh + kiểm tra spacing |
| ICoverValidator | Đo cover thực của mọi thanh/đoạn uốn |
| IRebarFactory | Tạo native Rebar/Rebar Set |
| IRebarRepository | Đọc, cập nhật và truy nguồn thép thuộc plugin |
| IPanelDetector | Nhận diện vùng layout theo cấu kiện gối |
| IPreviewService | Hiển thị đề xuất và warning, không commit model |
| IDrawingService | Tạo/cập nhật views/annotations/sheets |
| DrawSlabRebarUseCase | Toàn bộ Classic pipeline |
| AutoPanelRebarUseCase | Batch nhiều panel |
| ReviewRebarUseCase | Báo cáo QC |
| GenerateShopDrawingUseCase | Xuất bản vẽ và bảng thống kê |

---

## 3. CONTRACT DỮ LIỆU

Tất cả DTO phải validate và có serialization version khi được lưu. ID Revit được xử lý tại adapter; lưu UniqueId khi cần truy lại model; không dùng tên element thay identity.

### SlabGeometryDto
- HostUniqueId, LevelUniqueId, source document identity.
- LocalFrame: Origin, U, V, Normal; vector orthonormal.
- OuterLoops, InnerLoops: có phân loại nesting, hỗ trợ polygon nhiều vùng khi cần.
- TopFaces, BottomFaces, ThicknessField/ThicknessRange.
- HostBounds, geometry hash, tolerance, warnings, support status.
- Dữ liệu cần cho coverage/curvature phải được lưu đủ; không chỉ dùng bounding box.

### BarSpec
- BarTypeRef (UniqueId hoặc resolved ID), NominalDiameterMm, ModelDiameterMm.
- ShapeKey, ShapeParametersMm (L1,L2,EL1,EL2 khi được định nghĩa).
- LayerRole: BottomX, BottomY, TopX, TopY, Hat, Opening, Cantilever, Spacer hoặc Custom.
- Position: Above/Below; DirectionMode: X/Y/Other/Edge/Grid/Beam.
- CoverTopMm, CoverBottomMm, CoverSideMm.
- SpacingRule: MaxSpacing hoặc NumberWithSpacing; SpacingMm; NumberOfPositions khi cần.
- IncludeFirst, IncludeLast; LayerOrder, required clear gap.
- ExtensionMode: Explicit hoặc SpanFraction; SpanLeft/Right, ratio từng phía, rounding step và rounding policy.
- ClipToSlab, hook refs, anchorage input do kỹ sư phê duyệt.
- PresetId và approved configuration (không coi default demo là cấu tạo được duyệt).

### LayoutRegion / PickContext
- HostUid, coordinate frame, P1...P4, P5/P6 khi cần, span source và projected strip.
- Scope: selected region/host/panel, invalid geometry warnings.
- Phương thanh u, phương phân bố v, phạm vi rải và kiểm tra điểm.

### BarCandidate / RebarPlan
- CandidateId, HostUid, PanelId, Role, ShapeKey, type reference.
- Centerline curves, end shapes, expected length, diameter, expected cover.
- Station, grouping key, layout rule, actual planned spacing.
- Status và diagnostics; không silently drop candidate bị lỗi.

### Ownership / metadata (M2 trở lên)
- Schema GUID cố định, schema version, Project/Document identity nếu cần.
- Plugin-managed flag, PluginVersion, HostUid, PanelId, Role, LogicalGroupId.
- ConfigHash, GeometryHash, GenerationRunId; relation đến managed drawing.
- Extensible Storage hoặc project/shared parameters khi phù hợp; stable identifiers cho update.
- Không sửa/xóa phần tử không có ownership xác minh thuộc plugin.
- Duplicate prevention: so sánh managed identity; cảnh báo xung đột với thép thủ công thay vì tự xóa.

### ReviewResult
- Severity: Info/Warning/Error, code, message, affected IDs, expected/actual values và units.
- Các trường tối thiểu: cover, geometry containment, spacing, count, shape, host, duplicate, collision, annotation issues.
- Error → block creation/commit hoặc báo invalid theo chính sách rõ ràng; không mặc định bỏ qua.

---

## 4. GEOMETRY ENGINE — ĐẶC TẢ THUẬT TOÁN

### 4.1 Đọc sàn

- Chọn Floor Structural phù hợp và xác minh có thể host Rebar (RebarHostData / API tương ứng).
- Lấy solid thật (xử lý GeometryInstance transform khi có), mặt trên/dưới, edge loops, opening, join/cut thực tế.
- Không giả sử mọi floor là hình chữ nhật, mọi loop ngoài là CCW hoặc top/bottom song song.
- Phân loại outer/hole theo containment, winding sau chuẩn hóa; xử lý loop hở/tự giao bằng validation.
- Phát hiện unsupported: non-planar/slab shape edited, variable thickness, geometry quá nhỏ hoặc phức tạp ngoài phạm vi được test. Bắt đầu với sàn phẳng có chiều dày đều.
- Sàn nghiêng phẳng chỉ kích hoạt khi có test về local frame và đo cover theo pháp tuyến; không chiếu bằng global Z sai.
- Cache geometry theo host & fingerprint; invalidate sau khi model thay đổi.

### 4.2 Xác định phương từ điểm

Đối với mặt phẳng sàn:

```text
u = Normalize(ProjectToPlane(P2 - P1))
v = Normalize(Cross(n, u))
signedWidth = Dot(P4 - P3, v)
if signedWidth < 0: reverse v and normalize orientation consistently
W = abs(signedWidth)
```

- P1/P2 xác định phương và đoạn tham chiếu thanh; P3/P4 xác định dải rải.
- Với X/Y, kiểm tra phương trong hệ tọa độ được chọn; không tự ép hướng làm đổi ý người dùng mà không báo.
- Khi PickPoint bị cancel, không tạo phần tử.
- Reject điểm trùng, W âm sau chuẩn hóa, projected vector quá nhỏ, dải ngoài sàn.
- Điểm được chiếu theo hệ local plane; định nghĩa rõ mốc điểm và cách dùng khoảng dải.
- P5/P6 chỉ khi shape/extension mode cần nhịp; xác minh phương đo nhịp và hai phía.
- ClipToSlab = false không phải quyền đặt thép tùy ý ngoài host; vẫn phải validate containment/cover.

### 4.3 Cover — khoảng thông thủy

Clear cover được đo từ bề mặt bê tông đến bề mặt ngoài thanh, không phải tim. Để xác định vị trí hình học, dùng đường kính mô hình/đường kính phù hợp với hình học Revit; phân biệt nominal và model diameter. Kiểm bằng tiết diện/đường cong thực tế sau regenerate.

Với sàn phẳng:
- Z_bottom_center = Z_bottom + C_bottom + d/2.
- Z_top_center = Z_top - C_top - d/2.
- Side inset cho tim = C_side + d/2.
- Lớp thứ hai theo phương vuông góc phải dịch cao độ theo thứ tự, bán kính hai thanh và clear gap đã chỉ định; không cho hai thanh giao xuyên thể tích trái thiết kế.
- Với uốn/móc, không chỉ kiểm điểm đầu/cuối; kiểm toàn bộ hình học bao gồm bend radius và đoạn cong.
- Trường hợp cover khác nhau theo mặt cần offset theo từng mặt; phải báo không hỗ trợ nếu engine chưa có khả năng.

### 4.4 Valid region + clip

```text
concreteSection = section of actual host at bar plane
validCenterRegion = Inset(outer boundaries, sideCover + radius)
validCenterRegion -= Expand(opening boundaries, sideCover + radius)
validCenterRegion = Intersect(validCenterRegion, requestedLayoutRegion)

for station in distribution:
    line = create finite candidate from direction and intended extent
    intervals = clip line against validCenterRegion
    for interval in intervals:
        reject degenerate/short interval with logged reason
        shape = build intended shape with hooks, extensions, bends
        verify full finished shape envelope against host and cover
        emit BarCandidate or diagnostic
```

- Khi sàn chữ L, lỗ mở hoặc vùng tách rời, một scanline có thể sinh nhiều đoạn.
- Không cắt bằng bounding box.
- Có thể dùng Solid.IntersectWithCurve để xác định các đoạn tim nằm trong solid; chỉ kiểm tim chưa đủ cover.
- Loại bỏ các đoạn quá ngắn theo API tolerance và cấu tạo được cung cấp; không bỏ qua mất thép âm thầm.
- Arc/curve phải giữ exact khi khả thi, nếu tessellate thì giới hạn sai số, kiểm cover sau clipping.
- Xử lý tangent/grazing cases, duplicate intersection, repeated vertices, tiny slivers và offset collapse.
- Không tự kéo thanh sang dầm ngoài phạm vi host để đạt neo; nếu cấu tạo yêu cầu qua gối, xác minh geometry/host và cách mô hình hợp lệ trước khi tạo.

### 4.5 Distribution rules

W là khoảng cách dọc phương rải giữa hai tim biên hợp lệ, không phải bề rộng thô của bê tông.

**MaxSpacing** (giả sử W>0 và cả thanh đầu-cuối được bố trí):
- nIntervals = ceil(W/aMax); N = nIntervals + 1.
- aActual = W/nIntervals.
- Với W≈0: một thanh hợp lệ hoặc cảnh báo vùng không thể tạo.
- Dùng tolerance hợp lý tránh ceil lỗi floating point tại bội số chính xác.
- Nếu include first/last khác true, theo contract Revit và kiểm actual count.
- API: RebarShapeDrivenAccessor.SetLayoutAsMaximumSpacing(spacing, arrayLength, barsOnNormalSide, includeFirstBar, includeLastBar).

**NumberWithSpacing**:
- N là số vị trí do user/engine cấp, a là bước nhất định.
- W_set = (N-1)*a; kiểm không vượt phạm vi.
- Nếu tự tính N với anchor đầu và bước cố định, N=floor(W/a)+1; khoảng dư = W-W_set. Cho phép alignment Start/Center/End đã cấu hình.
- API: SetLayoutAsNumberWithSpacing(numberOfBarPositions, spacing, barsOnNormalSide, includeFirstBar, includeLastBar).
- Kiểm API giới hạn số lượng và chia set khi cần; không gọi set rule cho shape không hỗ trợ.
- Regenerate rồi đọc Quantity, NumberOfBarPositions và actual positions; báo khác biệt so với DTO, không coi dự kiến là kết quả.

### 4.6 Extension và rounding

EL_left = L_left / k_left; EL_right = L_right / k_right, k thuộc {4,5}; có thể nhập EL trực tiếp.
- Rounding step mm chỉ áp dụng EL do nhịp sinh ra.
- Rounding policy là cấu hình rõ: Nearest/Ceil/Floor; mặc định đề xuất Nearest cho demo, chưa xác nhận quy tắc nội bộ BIMSpeed. Cấu tạo kỹ thuật phải được duyệt.
- EL khác L1/L2 và khác toàn bộ chiều dài thanh.
- Test: span 4000/5000, k=4 → 1000/1250; k=5 → 800/1000; làm tròn từng phía độc lập.
- Không gọi EL là chiều dài neo đạt tiêu chuẩn, không kết luận cấu tạo chịu lực hợp lệ.

### 4.7 Shape Engine (11 nhóm chức năng tham khảo)

Bảng trạng thái input dựa trên tài liệu Classic; định nghĩa đường cong cụ thể phải được nghiệm thu với bản vẽ shape của kỹ sư. Tạo library nguyên bản, không lấy hình ảnh/asset BIMSpeed.

| ShapeKey gợi ý | L1/L2 | EL1 | EL2 |
|---|:---:|:---:|:---:|
| BottomHook | - | - | - |
| BottomStraight01 | - | - | - |
| BottomStraight02 | - | - | yes |
| BottomStraight03 | - | yes | yes |
| BottomStraight04 | - | - | - |
| BottomHat | yes | - | - |
| TopHat01 | yes | - | - |
| TopHat02 | yes | - | yes |
| TopHat03 | yes | yes | yes |
| TopStraight | - | - | - |
| TwoLayers | yes | - | - |

Mỗi shape definition phải có:
- Sketch nguyên bản, ordered segment schema, parameter names/units, hook/bend references.
- Layer eligibility, validation rules, required inputs, positive lengths, valid bend geometry.
- Mốc hình học, hướng biến đổi, clipping policy; test nhất quán khi đảo chiều.
- Không dùng một shape placeholder chung cho nhiều loại rồi đánh dấu đầy đủ.
- Shape chưa có hình học được xác nhận: trạng thái NEEDS_SPEC, disable trong UI và ghi rõ trong milestone.
- TwoLayers: cần xác nhận sinh nhiều thanh riêng hay một cấu hình khác; không mặc định gán cả hai lớp vào một thanh.

### 4.8 Native Rebar + grouping

- Rebar.CreateFromCurves cho shape-driven planar curves; useExistingShapeIfPossible và createNewShape theo policy tránh sinh shape tràn lan.
- Dùng RebarShape/HookType có sẵn hoặc tạo phù hợp với input được phép.
- FreeForm hoặc varying set chỉ khi phù hợp và có test; không chuyển sang DirectShape/DetailLine như thay thế native Rebar.
- Bình thường gom các thanh có cùng host, type, shape, role, kích thước tương ứng, orientation và biểu diễn đúng bằng phép tịnh tiến theo bước.
- Không gom thanh biến thiên do cạnh xiên/lỗ cùng set nếu shape không thể đại diện trung thực; chia subgroup hoặc tạo thanh đơn khi cần.
- Normal của mặt phẳng thanh phải phù hợp để array phát triển đúng phương phân bố; kiểm orientation.
- Dùng TransactionGroup có thể rollback. Regenerate; truy đọc actual geometry, shape, position, bar exists và layout metadata.
- Nếu validation thất bại, rollback theo policy atomic (mặc định cho một run) hoặc partial batch có summary rõ; không commit âm thầm kết quả lỗi.

---

## 5. VERSION 1.0 — CLASSIC

### User flow

1. Chọn structural plan hoặc view thích hợp.
2. Mở KL Slab Rebar, chọn Type/RebarShape.
3. Nhập diameter/bar type, spacing rule, cover, layer order, shape parameters, direction, extension.
4. Chọn host và P1/P2/P3/P4; P5/P6 tùy shape.
5. Compute GeometryDTO → RebarPlan; validate.
6. Preview có màu lớp, boundary, opening, direction arrow, dự kiến số set/thanh, EL và warning.
7. Người dùng Create hoặc Cancel; Create native Rebar, đọc actual, QC và summary.
8. Lưu preset riêng; không tự ghi đè RVT khi chỉ thay settings.

### UI / validation

- Shape gallery có hình vector nguyên bản; enable/disable field theo shape schema.
- Combo RebarBarType thực trong project, không dựng type name giả.
- X/Y/Other, Top/Bottom, cover side/top/bottom, layer order.
- MaximumSpacing/NumberWithSpacing; show actual plan.
- Extension explicit/span, rounding policy.
- Preview, Create, Cancel/Close, Save/Load Preset.
- Optional 2D symbol/spreading line trong view phù hợp; nếu chưa có family, thông báo cần style. Phiên bản 3.0 nâng cấp notation.
- Chặn run với input invalid, host unsupported, shape needs spec, cover violation.
- Hiển thị warning và nguyên nhân bỏ qua thanh.
- Quick review: expected vs actual count/spacing/cover, danh sách ID cho select/zoom.

### Gate 1.0

Tạo Rebar thật trên Revit 2024, đúng type/host/shape/layer và valid cover; hỗ trợ sàn phẳng chữ nhật, chữ L, cạnh xiên và lỗ mở trong test matrix; preview/cancel/undo hoạt động. Các 11 shape cần có định nghĩa được duyệt và test trước khi công bố đầy đủ. Các ca ngoài phạm vi bị chặn rõ ràng.

---

## 6. VERSION 2.0 — AUTO PANEL

### 6.1 Panel detection

- Load Floor(s), Structural Framing, Structural Columns, Structural Walls cùng cao độ/liên quan hình học; không lấy tất cả cấu kiện mô hình tùy ý.
- Tách geometry gối/support và project lên local slab frame.
- Dựng planar graph từ biên hợp lệ và footprint support/đường phân chia được chỉ định. Snap giao điểm theo tolerance có tên, xử lý crossing, T-junction, disconnected edge.
- Polygonize/find bounded faces; intersect với slab domain và openings.
- Lưu PanelId ổn định theo host và vùng hình học; tránh đánh số ngẫu nhiên mỗi lần. Gán nhịp hình học và hướng local.
- Cho phép Add/Split/Merge/Skip/Reassign panel, manual override direction và span.
- Không suy nhịp thiết kế hữu hiệu chỉ từ khoảng cách giữa dầm; hiển thị mốc đo và cho kỹ sư sửa.
- Nếu panel detection không chắc chắn, đánh REVIEW_REQUIRED; không tự bố trí toàn bộ.

### 6.2 Multi-layer

- Role BottomX, BottomY, TopX, TopY độc lập D/a, type, cover, hook/anchor input.
- Layer order và cao độ chính xác (không cùng tim nếu đụng nhau).
- Hat/reinforce ở vùng gối theo chiều dài được chỉ định, các cạnh riêng.
- Opening reinforcement do kỹ sư cấu hình: dầm/viền hoặc thanh bổ sung, không tự quyết cấu tạo chịu lực.
- Cantilever và spacer: template hình học riêng, chỉ hỗ trợ khi input đầy đủ và test đạt.
- Batch presets; chọn panel(s) rồi Apply; override per-panel; preview theo role.

### 6.3 Quản lý cập nhật

- Metadata ownership: stable LogicalGroupId, ConfigHash, GeometryHash.
- Diff danh sách ứng viên: unchanged → preserve; changed → modify or replace plugin-managed set; newly needed → create; obsolete managed → delete có review.
- Nếu người dùng sửa tay managed Rebar: có chính sách Preserve/Overwrite/Review; mặc định review thay đổi quan trọng.
- Không xóa/chạm native bar thủ công không thuộc plugin.
- Không sinh trùng khi chạy cùng input hai lần.
- Nếu Floor thay đổi hoặc bị xóa, cảnh báo orphan; không tự xóa dữ liệu người dùng.
- Báo cáo batch theo panel, thành công/thất bại, reason, skipped count. Có cancel an toàn.

### Gate 2.0

Tối thiểu mô hình nhiều ô sàn, nhiều panel chung một host, lỗ mở, thay đổi geometry và chạy lặp được kiểm thử. Input panel đã được xác nhận, nhiều lớp đúng cap/cover/orientation, update không sinh trùng, không tác động thép thủ công. Những ca support phức tạp chưa hỗ trợ phải review rõ.

---

## 7. VERSION 3.0 — SHOP DRAWING

### 7.1 View generator

- Group thép theo level, floor, panel, role và metadata, không suy từ tên phần tử.
- Tạo/cập nhật Structural Plan phù hợp: bottom, top, hat/reinforce, opening (nếu có dữ liệu).
- Áp dụng ViewTemplate hợp lệ; set view scale, crop, VG/filter, view range theo cấu hình có kiểm chứng.
- Rebar presentation Middle/FirstLast/All chỉ đổi thể hiện, không đổi Quantity.
- Nếu thiếu template, warn và cho chọn; không dùng style không tồn tại.
- Tạo section tại vị trí/định hướng đã chọn, tự động đặt crop và depth hợp lý; kiểm bounding box và scale.

### 7.2 Annotation Engine

- Tạo Tag bằng IndependentTag, MultiReferenceAnnotation/dimension khi API và kiểu thực phù hợp.
- Reference luôn trỏ Rebar thật chứ không chỉ detail line vô chủ.
- Lấy D, actual spacing, Quantity, Bar Mark/length từ kết quả thực; quy tắc hiển thị D/a do người dùng xác nhận (phân biệt max design spacing và actual layout).
- Dùng view local coordinates để bố trí; tag distance theo mm giấy phải chuyển theo view scale.
- Tránh chồng tag theo bounding boxes, thử các vị trí offset theo thứ tự xác định; nếu vẫn overlap thì ReviewRequired, không tuyên bố hết chồng.
- Không ghi đè/xóa annotation thủ công. Preserve manual position khi update theo mặc định; Rebuild managed tags là tùy chọn.
- Dimension phải có references hợp lệ. Thiếu reference thì warn, không tạo con số giả.
- Ghi chú thiếu family/type: báo blocker/fallback thật với references; không tạo family giả.

### 7.3 BBS (Bar Bending Schedule) + thống kê

- Group theo Partition/BarMark/Type/Shape và kích thước thực phù hợp; distinguish varying-length bars.
- Đọc Quantity, length của từng vị trí, total length và vật liệu; tránh double count theo set.
- Không tự áp một khối lượng riêng nếu model không có/specified; cấu hình mật độ và ghi assumptions.
- Công thức khối lượng khi dùng thép tròn với mật độ rho: A = pi*d^2/4 (đổi d sang m), mass = rho*A*totalLength(m). Đây là ước tính nếu không có dữ liệu vật tư thực.
- Revit native schedule khi khả thi; export Excel .xlsx đúng type number, units, headers; ghi nguồn, filtering, version.
- Shape drawings nguyên bản từ shape definition và actual parameters, không sao chép thumbnail. Kiểm nhãn kích thước, bend/length theo phương pháp thống kê được duyệt.

### 7.4 Sheet / export

- Cho chọn title block family/type hiện có, khổ giấy, tỷ lệ, number prefix.
- Tạo sheet và viewport, layout tối ưu đơn giản có bounds check; không clip nội dung, không trùng sheet number.
- Quản lý identity view/sheet/annotation thuộc plugin qua metadata; update không tạo duplicate.
- Sheet mẫu: KC-01 Panel, KC-02 Bottom, KC-03 Top, KC-04 Hat, KC-05 Opening, KC-06 Sections, KC-07 Details, KC-08 BBS. Chỉ tạo bản vẽ có dữ liệu; thứ tự/code tùy project.
- Xuất PDF, DWG bằng API/đường xuất phù hợp Revit 2024; kiểm file được tạo, đúng selection/sheet. Excel từ dữ liệu BBS. Không giả báo export thành công.
- Preview review summary: view/sheet count, overlapping tags, missing families, scope, exported files, issues.

### Gate 3.0

Tạo được bộ hồ sơ test hoàn chỉnh từ Rebar đã sinh, view đúng layer, tag tham chiếu đúng thanh, dimension thật, section và chi tiết đọc được, BBS khớp actual geometry/count, sheet không clipping, PDF/DWG/XLSX xuất và mở được. Chạy update không sinh view/tag/sheet trùng và bảo toàn annotation thủ công. Hồ sơ cần kỹ sư kiểm duyệt trước phát hành.

---

## 8. TEST MATRIX VÀ QUALITY GATES

### 8.1 Pure core unit tests (bắt buộc automation)

| ID | Case | Expected |
|---|---|---|
| G01 | Rectangle 5000×4000, side cover 25, d(model)=12 | tim cách biên 31, length 4938, spread 3938 (mode thanh thẳng toàn vùng) |
| G02 | MaxSpacing W=3938, a=200 | N=21, actual 196.9 mm nếu có đủ 2 thanh biên |
| G03 | NumberWithSpacing tự tính W=3938, a=200 | N=20, Wset=3800, dư 138 mm, anchor start |
| G04 | W=0, a≤0, điểm trùng | single/invalid theo policy, không chia 0 |
| G05 | W đúng bội a; floating boundary | không tăng thêm thanh do sai số |
| G06 | Sàn H=150, d12, cover 25 | tim ngoài cùng dưới 31; trên 119 từ đáy |
| G07 | Đảo hướng u/v, góc xiên | geometry và orientation đúng, reproducible |
| G08 | L-shape và polygon lõm | không có đoạn bắc qua phần ngoài |
| G09 | Lỗ mở cắt line | đúng 2 đoạn (với ca test), cover lỗ đạt |
| G10 | Nhiều lỗ, tangent, sliver | robust, warning rõ, không segment trùng |
| G11 | Offset collapse, loop lỗi | invalid result và diagnostic |
| G12 | Arc-based boundary | sai số within declared tolerance, không sinh thanh ngoài |
| E01 | Span 4000/5000, L/4 | EL=1000/1250 |
| E02 | Span 4000/5000, L/5 | EL=800/1000 |
| E03 | Rounding policy/step, explicit mode | đúng policy, không thay spacing |
| S01 | Shape từng loại, đảo hướng | curves khớp approved definition |
| S02 | Tham số shape thiếu/dư, bend không đủ | reject rõ |
| U01 | mm ↔ internal units ở adapter | round trip within tolerance |
| O01 | ownership key/config diff | same input: no change; changed: đúng planned diff |
| P01 | grid đơn giản, T-junction | panel polygons valid, expected IDs/scope |

Các số 25/12/200 chỉ là dữ liệu kiểm thử toán học, không phải cấu tạo khuyến nghị. Thêm regression test cho mỗi bug tìm thấy.

### 8.2 Revit integration tests (chạy thật trên Windows)

- I01: Install Add-in, Ribbon, load assembly, không lỗi dependency, mở model mẫu.
- I02: Pick Floor/points, cancel, invalid host, preview cleanup.
- I03: Native Rebar rectangle, hai spacing modes, Quantity, shape, type, orientation, actual cover.
- I04: L-shape, hole, multiple holes, angled edge; đọc mọi vị trí bar; verify envelope/cover.
- I05: Mỗi shape đã duyệt, bend/hook, extension 1/2 phía.
- I06: Both direction layers; kiểm section, offset và collision.
- I07: Transaction rollback khi lỗi/cancel, undo, model không có rác.
- I08: Unsupported non-planar/variable slab, invalid geometry cảnh báo đúng.
- I09: AutoPanel nhiều floors/panels, manual split/merge, scope override.
- I10: Same input rerun: stable identity, không duplicate; modified geometry/config update đúng.
- I11: Có manual rebar, annotation: update không xóa hoặc sửa ngoài phạm vi.
- I12: Multi-role plans, view range/template/visibility, actual Quantity không đổi theo presentation.
- I13: Native tag/dimension, reference đúng, tag collision review và preserve layout.
- I14: Section/detail views, sheet layout không clipping, số sheet không trùng.
- I15: BBS trên varying-length sets, total vs native Revit, không double count.
- I16: PDF/DWG/XLSX export tạo file đọc được.
- I17: Update drawings không tạo trùng; đóng/mở lại RVT giữ metadata.
- I18: Dự án thực tế đã được cung cấp và được phép dùng bản sao; đo hiệu năng, review kỹ sư.

**Định nghĩa PASS:** có log test, bản build/hash, version Revit, input mẫu, expected/actual, element IDs/ảnh mặt cắt hoặc kết quả kiểm tra tương ứng. Test chưa chạy = NOT RUN/BLOCKED, không điền PASS.
Đo performance trên mẫu có số panel và số thanh xác định; đặt target sau benchmark đầu tiên. Không đặt con số tốc độ giả.

### 8.3 QA workflow

- Preflight → pure plan validation → preview → create in transaction → regenerate → actual validation → commit/rollback → report.
- Đối chiếu cover bằng bề mặt thép (bao gồm bán kính và bends), không chỉ tim.
- Collision detection: broadphase bounding box, narrowphase hình học/capsule/solid phù hợp; phân biệt tiếp xúc dự kiến và xuyên chồng; report để kỹ sư duyệt.
- Không xóa/cắt thép tự động để tránh va chạm nếu cấu tạo bị thay đổi.
- Phạm vi hỗ trợ phải được ghi trong UI và USER_GUIDE.

---

## 9. KẾ HOẠCH PHÁT TRIỂN 14 TUẦN (ƯỚC TÍNH, KHÔNG PHẢI CAM KẾT)

| Milestone | Tuần | Tasks trọng tâm | Deliverable/Gate |
|---|---|---|---|
| M0 | 1 | Solution, Ribbon, logging, config, test harness, scripts | 0.1 load/read Floor trên Revit 2024 |
| M1 | 1–3 | Core geometry, frame, loops, offset, clipping, cover, distribution tests | Core tests + kiểm thử hình học |
| M2 | 3–5 | Classic dialog, 11 shape specs, pick, preview, create, QC | 1.0 nghiệm thu Classic |
| M3 | 6–9 | Panel detect, multi-role, hats/opening, preview batch, ownership/update | 2.0 Auto Panel nghiệm thu |
| M4 | 10–12 | Views, annotations, BBS, detail/section, sheets, export, update | 3.0 RC Shop Drawing |
| M5 | 12–14 | Regression, real project, installer, docs, bug fix, release | 3.0 production release nếu gates đạt |

### Tasks chi tiết (duy trì PROGRESS.md)

- [ ] M0.1 Inspect repo/environment, quyết định dependencies.
- [ ] M0.2 Solution + project references, MSBuild, manifest, Ribbon.
- [ ] M0.3 logging, config, test discovery, user guide cơ bản.
- [ ] M0.4 build/install/uninstall scripts, load/Revit diagnostics.
- [ ] M1.1 pure math frame, unit adapters, tolerance.
- [ ] M1.2 slab DTO, Revit geometry reader, loop classification.
- [ ] M1.3 offset và clipping, holes, geometry tests.
- [ ] M1.4 cover/layer elevation, distribution rules, extension tests.
- [ ] M1 gate: core/geometry tests pass.
- [ ] M2.1 shape spec approved/drawing + param schema 11 nhóm.
- [ ] M2.2 WPF MVVM + selection points & cancellation.
- [ ] M2.3 preview/diagnostics, grouping và native Rebar.
- [ ] M2.4 validation actual cover/host/quantity/spacing, rollback.
- [ ] M2.5 presets, tags/symbol phù hợp scope, docs.
- [ ] M2 gate: nghiệm thu Classic.
- [ ] M3.1 panel detector + manual review.
- [ ] M3.2 multi-layer + layer ordering.
- [ ] M3.3 hat/opening/cantilever/spacer approved templates.
- [ ] M3.4 batch preview và summary.
- [ ] M3.5 ownership/diff/update/idempotency.
- [ ] M3 gate: nghiệm thu Auto Panel.
- [ ] M4.1 view generation, templates, presentation.
- [ ] M4.2 tag/dimension/layout, section/detail.
- [ ] M4.3 Bar Mark/BBS/schedule, shape sketches.
- [ ] M4.4 sheets/viewport layout/export.
- [ ] M4.5 update drawings, preserve manual annotation.
- [ ] M4 gate: nghiệm thu Shop Drawing.
- [ ] M5.1 regression suite + test evidence Revit 2024.
- [ ] M5.2 benchmark/real project review + fixes.
- [ ] M5.3 installer/uninstaller, docs, version, release notes, artifact verification.
- [ ] M5 gate: tất cả critical gates đạt, kỹ sư xác nhận hồ sơ mẫu.

---

## 10. BUILD, INSTALL VÀ PHÁT HÀNH

### 10.1 Môi trường Windows để build tích hợp

- Revit 2024 cài hợp lệ.
- Visual Studio 2022 hoặc Build Tools với .NET Framework 4.8 Developer Pack và công cụ WPF/MSBuild.
- Khai báo RevitInstallDir, mặc định gợi ý C:/Program Files/Autodesk/Revit 2024; script phải test path thực tế trước khi build.
- Kiểm tra tồn tại RevitAPI.dll, RevitAPIUI.dll, compatible version.
- Không tải API assemblies từ nguồn không tin cậy hoặc copy vào bản phân phối.
- Có fixture RVT do người dùng cấp hoặc hướng dẫn dựng model test trong Revit; không giả mạo file .rvt bằng dữ liệu khác.

### 10.2 Lệnh và script cần cung cấp

Các lệnh sau mô tả contract của script sẽ được viết trong repository, không khẳng định đã có hoặc chạy được.

```powershell
# Build core hoặc test độc lập nếu SDK phù hợp
dotnet test tests/KL.SlabRebar.Core.Tests

# Build toàn solution trên Windows có Revit API
powershell -ExecutionPolicy RemoteSigned -File build/Build.ps1 -Configuration Release -RevitInstallDir "C:\Program Files\Autodesk\Revit 2024"

# Cài add-in cho user hiện tại, không ghi đè addin khác
powershell -ExecutionPolicy RemoteSigned -File build/Install.ps1 -RevitVersion 2024

# Gỡ riêng plugin
powershell -ExecutionPolicy RemoteSigned -File build/Uninstall.ps1 -RevitVersion 2024

# Đóng gói bản đã build & validate
powershell -ExecutionPolicy RemoteSigned -File build/Package.ps1 -Configuration Release
```

- Build script thực thi đúng MSBuild và restore packages; exit code ≠ 0 khi lỗi.
- Install tạo đúng .addin manifest (fixed AddInId riêng, FullClassName, VendorId, assembly full path) tại thư mục addins 2024 cấp user hoặc vị trí được chọn; kiểm Revit đang chạy trước ghi đè DLL; backup phiên bản plugin đang có nếu cần.
- Uninstall chỉ xóa chính xác file/thư mục plugin quản lý, giữ dữ liệu người dùng nếu chưa được phép xóa.
- Artifact version, SHA256, build logs, test reports.
- Bộ cài EXE/MSI chỉ khi có công cụ build phù hợp và test installer; trong giai đoạn dev dùng .addin + DLL + scripts.
- Không tuyên bố installer sản xuất sẵn nếu chưa build và kiểm thử.

### 10.3 Deliverables cuối
- Source đầy đủ + Solution + dependencies manifest/license.
- DLL/Addin đã build, bộ cài đã xác minh, uninstall.
- Families và templates tự tạo hoặc tài sản có quyền sử dụng.
- Test RVT mẫu và logs, hướng dẫn tạo fixture.
- Tài liệu UI, quy trình, phạm vi hỗ trợ, known issues.
- Bản test output PDF/DWG/XLSX + BBS.
- Release notes, version, checksums.
- Không đưa secrets, route riêng, dữ liệu dự án nhạy cảm hay tài sản chưa được phép vào artifact.

---

## 11. RỦI RO VÀ QUYẾT ĐỊNH CẦN XÁC NHẬN

| Vấn đề | Giải pháp |
|---|---|
| Thiếu Windows/Revit 2024 trong môi trường AI | Test core, chuyển tích hợp sang máy có Revit; BLOCKED nếu chưa chạy |
| 11 shape chưa có hình học chính xác được duyệt | Tạo shape schema độc lập, thu thập bản vẽ kỹ sư, xác nhận từng shape |
| Cover thực sai do nhầm đường kính/tim | Model diameter, validate geometry bề mặt và section |
| Floor phức tạp/biên cong | Robust geometry library, tolerance, lỗi có cảnh báo |
| Shape không thể gom set | Chia nhóm/native single/varying/freeform khi đã test |
| Tạo duplicate khi rerun | Stable ownership và idempotency tests |
| Tag overlap/thiếu family | Fallback có ghi log, review layout, user chọn template |
| Thay đổi API theo phiên bản | Pin Revit 2024, adapter tách riêng |
| Thay đổi model ngoài dự kiến | dry-run, transaction rollback, test model bản sao |
| Cấu tạo không đạt dù geometry đúng | Scope là modeling/documentation, kỹ sư phê duyệt |
| Performance dự án lớn | Cache boundary, grouping, profiling; benchmark trước cam kết |
| Thiếu mẫu khung tên/tag/BBS | Dùng template demo riêng rõ ràng; kết nối tài sản được phép khi user cung cấp |

### Câu hỏi cần giải quyết sớm (không chặn Foundation/Core)
1. Revit 2024 build cụ thể và đơn vị dự án?
2. Các bản vẽ định nghĩa 11 hình thanh, mốc L1/L2/EL, hook/bend đã duyệt?
3. Bộ family tag, title block, view template, shared parameters của đơn vị thiết kế?
4. Quy tắc Bar Mark, rounding, dimension, naming và thể hiện D/a?
5. Điều kiện hỗ trợ sàn nghiêng/variable thickness, join beam/column và neo qua gối?
6. RVT mẫu và các ca chấp nhận được sử dụng để test?
7. Ngôn ngữ giao diện, màu thương hiệu, naming (mặc định KL STRUCTURE / KL Slab Rebar)?

---

## 12. TÀI LIỆU THAM CHIẾU

Tham khảo chức năng công khai; tài liệu này **không** mô tả mã nguồn nội bộ BIMSpeed. API signature phải được kiểm tra với RevitAPI.dll 2024 và tài liệu phiên bản tương ứng trước khi gọi.

- BIMSpeed Slab Rebar Classic: https://www.bimspeed.net/docs/disciplines/structure/slab-rebar-classic
- BIMSpeed Slab Rebar 2.0: https://www.bimspeed.net/docs/disciplines/structure/slab-rebar-2-tutorial
- BIMSpeed Slab Rebar Plans: https://www.bimspeed.net/docs/disciplines/structure/slab-rebar-plans
- BIMSpeed Slab Rebar Tag: https://www.bimspeed.net/docs/disciplines/structure/slab-rebar-tag
- Autodesk Revit API 2024 Rebar: https://help.autodesk.com/cloudhelp/2024/ENU/Revit-API/files/Revit_API_Developers_Guide/Discipline_Specific_Functionality/Structural_Engineering/Structural_Model_Elements/Reinforcement/Revit_API_Revit_API_Developers_Guide_Discipline_Specific_Functionality_Structural_Engineering_Structural_Model_Elements_Reinforcement_Rebar_html.html
- Revit API 2024 SetLayoutAsMaximumSpacing: https://www.revitapidocs.com/2024/fcadb398-7b67-9259-a1a2-c6afd831dc14.htm
- Revit API 2024 SetLayoutAsNumberWithSpacing: https://www.revitapidocs.com/2024/3d8b7f68-cfe0-c1ac-c8b3-532a80155e0d.htm

---

## 13. PROMPT KHỞI ĐỘNG (DÁN CHO AI AGENT)

> Đọc toàn bộ KL_Slab_Rebar_3.0_AI_BUILD_SPEC.md. Bạn là agent phát triển phần mềm chịu trách nhiệm thực thi tài liệu này trong repository hiện tại. Hãy khảo sát môi trường, tạo/điều chỉnh solution và kế hoạch kiểm thử, bắt đầu milestone M0 và M1, tiếp tục tuần tự đến M5 hướng tới bản 3.0 hoàn chỉnh. Viết code thật, tự chạy build/test khi khả thi, cập nhật PROGRESS.md và DECISIONS.md; giữ nguyên các thay đổi ngoài phạm vi, không tạo code giả hoặc báo test chưa chạy là pass. Nếu cần Revit 2024 trên Windows để kiểm thử tích hợp, ghi rõ blocker và yêu cầu tôi cung cấp kết quả thực tế, đồng thời tiếp tục phần code và test thuần có thể làm. Chốt từng milestone bằng deliverables và bằng chứng nghiệm thu. Chỉ hỏi tôi khi thiếu thông tin ảnh hưởng đến hình học hoặc thiết kế; không tự quyết cấu tạo chịu lực. Mục tiêu cuối là KL Slab Rebar 3.0 với native Rebar, Auto Panel, Shop Drawing, BBS, xuất hồ sơ và bộ cài hợp lệ. Hãy bắt đầu thực hiện ngay, không chỉ trả về bản kế hoạch.

**END OF SPEC — Không đánh dấu RELEASE khi chưa có bằng chứng kiểm thử thực tế.**

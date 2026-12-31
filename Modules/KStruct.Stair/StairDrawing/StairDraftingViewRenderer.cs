using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Vẽ 3 Drafting View 2D chuẩn theo mẫu PDF:
    /// - KC-01: Mặt bằng định vị cầu thang
    /// - KC-02: Mặt cắt khai triển theo đường đi
    /// - KC-03: Sơ đồ cốt thép &amp; Bảng thống kê nhóm thanh T1..T5
    /// </summary>
    internal static class StairDraftingViewRenderer
    {
        private const double MmToFt = 1.0 / 304.8;

        private sealed class DrawingContext
        {
            public Document Doc;
            public ViewDrafting View;
            public TextNoteType BodyText;
            public TextNoteType TitleText;
            public GraphicsStyle LineConcrete;
            public GraphicsStyle LineThin;
            public GraphicsStyle LineDim;
            public GraphicsStyle LineArrow;
            public GraphicsStyle LineRebarRed;
            public GraphicsStyle LineRebarGreen;
            public FilledRegionType SolidDark;
            public FilledRegionType SolidLight;
        }

        public static ViewDrafting RenderPlanView(
            Document doc,
            StairDrawingSpec spec,
            int scale,
            out bool updatedExisting)
        {
            string viewName = Sanitize($"{spec.ClusterCode} - KC-01 - MAT BANG DINH VI");
            ViewDrafting view = GetOrCreateDraftingView(doc, viewName, Math.Max(10, scale), out updatedExisting);
            var ctx = BuildContext(doc, view);

            if (spec.Flights.Count == 0) return view;

            var f1 = spec.Flights[0];
            bool isTwoParallelU = spec.Flights.Count >= 2 && spec.GapWidthMm > 0;
            double runLen = f1.HorizontalRunLengthMm;
            double landLen = f1.EndLandingLengthMm > 100.0 ? f1.EndLandingLengthMm : 0.0;
            double totalL = runLen + landLen;
            double w1 = f1.WidthMm;
            double w2 = isTwoParallelU ? spec.Flights[1].WidthMm : 0.0;
            double gap = isTwoParallelU ? spec.GapWidthMm : 0.0;
            double totalW = w1 + gap + w2;

            // 1. Khung bao vế 1, khe hở, vế 2 và chiếu nghỉ
            DrawRect(ctx, 0, 0, runLen, w1, ctx.LineConcrete);
            if (isTwoParallelU)
            {
                DrawFilledRect(ctx, 0, w1, runLen, gap, ctx.SolidDark);
                DrawRect(ctx, 0, w1, runLen, gap, ctx.LineConcrete);
                DrawText(ctx, 0.5 * runLen - 180, w1 + 0.5 * gap + 40, $"KHE {gap:0}", ctx.BodyText);
                DrawRect(ctx, 0, w1 + gap, runLen, w2, ctx.LineConcrete);
            }
            if (landLen > 0)
            {
                DrawFilledRect(ctx, runLen, 0, landLen, totalW, ctx.SolidLight);
                DrawRect(ctx, runLen, 0, landLen, totalW, ctx.LineConcrete);
            }

            // 2. Đường mặt bậc và đánh số cổ bậc vế 1
            int treads1 = Math.Max(1, f1.TreadCount);
            double step1 = runLen / treads1;
            for (int i = 1; i < treads1; i++)
                DrawLine(ctx, i * step1, 0, i * step1, w1, ctx.LineThin);
            for (int i = 0; i < f1.RiserCount; i++)
            {
                double xTxt = i < treads1 ? (i + 0.15) * step1 : runLen + 45.0;
                DrawText(ctx, xTxt, 140.0, $"{f1.FirstStepNumber + i:00}", ctx.BodyText);
            }
            DrawArrow(ctx, 120, 0.5 * w1, runLen - 120, 0.5 * w1, 90, ctx.LineArrow);
            DrawText(ctx, 0.42 * runLen, 0.5 * w1 + 170, f1.Label, ctx.BodyText);

            // 3. Đường mặt bậc và đánh số cổ bậc vế 2 (nếu có thang chữ U)
            if (isTwoParallelU)
            {
                var f2 = spec.Flights[1];
                double y2 = w1 + gap;
                int treads2 = Math.Max(1, f2.TreadCount);
                double step2 = runLen / treads2;
                for (int i = 1; i < treads2; i++)
                    DrawLine(ctx, i * step2, y2, i * step2, y2 + w2, ctx.LineThin);
                for (int i = 0; i < f2.RiserCount; i++)
                {
                    double xTxt = i == 0
                        ? runLen + 45.0
                        : runLen - (i - 0.15) * step2 - 140.0;
                    DrawText(ctx, Math.Max(20.0, xTxt), y2 + 160.0, $"{f2.FirstStepNumber + i:00}", ctx.BodyText);
                }
                DrawArrow(ctx, runLen - 120, y2 + 0.5 * w2, 120, y2 + 0.5 * w2, 90, ctx.LineArrow);
                DrawText(ctx, 0.42 * runLen, y2 + 0.5 * w2 + 170, f2.Label, ctx.BodyText);
            }

            // 4. Ghi nhãn chiếu nghỉ & cao độ sàn
            if (landLen > 0)
            {
                string midElev = StairDrawingSpecBuilder.FormatElevationMeters(f1.EndElevationMm);
                DrawText(ctx, runLen + 0.25 * landLen, 0.55 * totalW + 120, $"CHIẾU NGHỈ\n{midElev}\nCN-01", ctx.BodyText);
            }
            DrawText(ctx, 20, -140, $"Sàn dưới  {StairDrawingSpecBuilder.FormatElevationMeters(0)}", ctx.BodyText);
            if (isTwoParallelU)
                DrawText(ctx, 20, totalW + 220, $"Sàn trên  {StairDrawingSpecBuilder.FormatElevationMeters(spec.TotalFloorHeightMm)}", ctx.BodyText);

            // 5. Chuỗi kích thước ngang phía trên (2 lớp)
            double yDim1 = totalW + 340.0;
            double yDim2 = totalW + 620.0;
            DrawDimSegment(ctx, 0, yDim1, runLen, yDim1, $"{treads1} × {f1.TreadDepthMm:0} = {runLen:0}", true);
            if (landLen > 0)
            {
                DrawDimSegment(ctx, runLen, yDim1, totalL, yDim1, $"{landLen:0}", true);
                DrawDimSegment(ctx, 0, yDim2, totalL, yDim2, $"{totalL:0}", true);
            }

            // 6. Chuỗi kích thước đứng bên trái (2 lớp)
            double xDim1 = -260.0;
            double xDim2 = -540.0;
            DrawDimSegment(ctx, xDim1, 0, xDim1, w1, $"{w1:0}", false);
            if (isTwoParallelU)
            {
                DrawDimSegment(ctx, xDim1, w1 + gap, xDim1, totalW, $"{w2:0}", false);
                DrawDimSegment(ctx, xDim2, 0, xDim2, totalW, $"{totalW:0}", false);
            }

            // 7. Cột ghi chú 01..04 bên phải
            double noteX = totalL + 420.0;
            DrawLine(ctx, totalL + 260.0, -240.0, totalL + 260.0, totalW + 640.0, ctx.LineThin);
            string notes =
                $"01  KÍCH THƯỚC THỰC TẾ\n" +
                $"Đơn vị kích thước: mm | Cao độ: m\n" +
                $"Chiều cao tầng: {spec.TotalFloorHeightMm:0} mm\n" +
                $"Bề rộng vế: {w1:0} mm | Khe: {gap:0} mm\n\n" +
                $"02  CÁCH ĐỌC BẢN VẼ\n" +
                $"Đánh số theo cổ bậc (tổng {spec.TotalRisers} cổ).\n" +
                $"Xem mặt cắt khai triển ở KC-02.\n\n" +
                $"03  PHẠM VI ĐO\n" +
                $"Kích thước {totalL:0} × {totalW:0} mm\n" +
                $"tính đến mép hình học bản thang.\n\n" +
                $"04  PHỐI HỢP KIẾN TRÚC\n" +
                $"Kiểm tra ô mở sàn, chiều cao thông thủy\n" +
                $"và lớp hoàn thiện trước khi thi công.";
            DrawText(ctx, noteX, totalW + 580.0, notes, ctx.BodyText);
            DrawText(ctx, 0, totalW + 920.0, $"MẶT BẰNG ĐỊNH VỊ CẦU THANG — {spec.ClusterCode} / KC-01", ctx.TitleText);

            return view;
        }

        public static ViewDrafting RenderDevelopedSectionView(
            Document doc,
            StairDrawingSpec spec,
            int scale,
            out bool updatedExisting)
        {
            string viewName = Sanitize($"{spec.ClusterCode} - KC-02 - MAT CAT KHAI TRIEN");
            ViewDrafting view = GetOrCreateDraftingView(doc, viewName, Math.Max(10, scale), out updatedExisting);
            var ctx = BuildContext(doc, view);

            if (spec.Flights.Count == 0) return view;

            double xCur = 0.0;
            double zCur = 0.0;
            double beamW = spec.BeamWidthMm;
            double beamD = spec.BeamDepthMm;
            double dimY = -620.0;

            var xBreaks = new List<double> { 0.0 };
            var xLabels = new List<string>();
            var zBreaks = new List<double> { 0.0 };
            var zLabels = new List<string>();

            // Dầm chân thang D1
            DrawFilledRect(ctx, -beamW, zCur - beamD, beamW, beamD, ctx.SolidLight);
            DrawRect(ctx, -beamW, zCur - beamD, beamW, beamD, ctx.LineConcrete);
            DrawText(ctx, -beamW + 20, zCur - beamD - 60, "D1", ctx.BodyText);
            DrawText(ctx, -beamW - 260, zCur + 220, StairDrawingSpecBuilder.FormatElevationMeters(0), ctx.BodyText);

            for (int fIdx = 0; fIdx < spec.Flights.Count; fIdx++)
            {
                var f = spec.Flights[fIdx];
                double runL = f.HorizontalRunLengthMm;
                double riseH = f.RiseHeightMm;
                double cosA = Math.Max(0.25, runL / Math.Sqrt(runL * runL + riseH * riseH));
                double dzWaist = f.WaistThicknessMm / cosA;

                // Đường răng cưa bậc
                int risers = Math.Max(2, f.RiserCount);
                int treads = Math.Max(1, f.TreadCount);
                double dxStep = runL / treads;
                double dzStep = riseH / risers;
                double sx = xCur;
                double sz = zCur;
                for (int s = 0; s < risers; s++)
                {
                    DrawLine(ctx, sx, sz, sx, sz + dzStep, ctx.LineConcrete);
                    sz += dzStep;
                    if (s < treads)
                    {
                        DrawLine(ctx, sx, sz, sx + dxStep, sz, ctx.LineConcrete);
                        DrawText(ctx, sx + 0.3 * dxStep, sz + 110.0, $"{f.FirstStepNumber + s}", ctx.BodyText);
                        sx += dxStep;
                    }
                    else
                    {
                        DrawText(ctx, sx + 30.0, sz + 110.0, $"{f.FirstStepNumber + s}", ctx.BodyText);
                    }
                }

                // Mặt đáy bản nghiêng (song song đường nối chân bậc)
                DrawLine(ctx, xCur, zCur - dzWaist, xCur + runL, zCur + riseH - dzWaist, ctx.LineConcrete);
                DrawLine(ctx, xCur, zCur, xCur, zCur - dzWaist, ctx.LineConcrete);

                xCur += runL;
                zCur += riseH;
                xBreaks.Add(xCur);
                xLabels.Add($"{treads} × {f.TreadDepthMm:0} = {runL:0}");
                zBreaks.Add(zCur);
                zLabels.Add($"{risers} × {f.RiserHeightMm:0} = {riseH:0}");

                // Dầm chiếu nghỉ D2 & bản chiếu nghỉ giữa (nếu không phải vế cuối hoặc có chiếu nghỉ)
                bool hasNextFlight = fIdx < spec.Flights.Count - 1;
                double landL = f.EndLandingLengthMm > 100.0 ? f.EndLandingLengthMm : (hasNextFlight ? spec.LandingDepthMm : 0.0);
                if (hasNextFlight && landL > 0)
                {
                    double tLand = f.EndLandingThicknessMm > 0 ? f.EndLandingThicknessMm : spec.TypicalLandingThicknessMm;
                    DrawFilledRect(ctx, xCur - 0.5 * beamW, zCur - beamD, beamW, beamD, ctx.SolidLight);
                    DrawRect(ctx, xCur - 0.5 * beamW, zCur - beamD, beamW, beamD, ctx.LineConcrete);
                    DrawText(ctx, xCur - 40, zCur - beamD - 60, "D2", ctx.BodyText);

                    DrawFilledRect(ctx, xCur + 0.5 * beamW, zCur - tLand, landL - beamW, tLand, ctx.SolidLight);
                    DrawRect(ctx, xCur, zCur - tLand, landL, tLand, ctx.LineConcrete);
                    DrawText(ctx, xCur + 0.35 * landL, zCur + 240, StairDrawingSpecBuilder.FormatElevationMeters(zCur), ctx.BodyText);

                    xCur += landL;
                    xBreaks.Add(xCur);
                    xLabels.Add($"{landL:0}");

                    DrawFilledRect(ctx, xCur - 0.5 * beamW, zCur - beamD, beamW, beamD, ctx.SolidLight);
                    DrawRect(ctx, xCur - 0.5 * beamW, zCur - beamD, beamW, beamD, ctx.LineConcrete);
                    DrawText(ctx, xCur - 40, zCur - beamD - 60, "D2", ctx.BodyText);
                }
            }

            // Dầm đỉnh thang D1
            DrawFilledRect(ctx, xCur, zCur - beamD, beamW, beamD, ctx.SolidLight);
            DrawRect(ctx, xCur, zCur - beamD, beamW, beamD, ctx.LineConcrete);
            DrawText(ctx, xCur + 30, zCur - beamD - 60, "D1", ctx.BodyText);
            DrawText(ctx, xCur - 120, zCur + 280, StairDrawingSpecBuilder.FormatElevationMeters(zCur), ctx.BodyText);

            // Chuỗi kích thước ngang bên dưới
            for (int i = 0; i < xLabels.Count; i++)
                DrawDimSegment(ctx, xBreaks[i], dimY, xBreaks[i + 1], dimY, xLabels[i], true);

            // Chuỗi kích thước đứng bên phải
            double dimRightX = xCur + beamW + 380.0;
            for (int i = 0; i < zLabels.Count; i++)
                DrawDimSegment(ctx, dimRightX, zBreaks[i], dimRightX, zBreaks[i + 1], zLabels[i], false);

            // Ghi chú kỹ thuật
            double avgSlope = spec.Flights.Average(f => f.SlopeDeg);
            string leftNote =
                $"QUY ƯỚC KHAI TRIỂN\n" +
                $"Các vế được duỗi thẳng theo đường đi từ dưới lên.\n" +
                $"Bản nghiêng dày {spec.TypicalWaistThicknessMm:0} mm (vuông góc mặt dốc).\n" +
                $"Bản chiếu nghỉ dày {spec.TypicalLandingThicknessMm:0} mm.\n" +
                $"Dầm gối D1, D2: {beamW:0} × {beamD:0} mm.";
            DrawText(ctx, -beamW, zCur + 260, leftNote, ctx.BodyText);

            string rightNote =
                $"KIỂM TRA HÌNH HỌC\n" +
                $"Tổng số cổ bậc: {spec.TotalRisers} cổ\n" +
                $"Chiều cao tầng: {zCur:0} mm\n" +
                $"Độ dốc trung bình: {avgSlope:0.0}°\n" +
                $"Đối chiếu cao độ hoàn thiện trước khi thi công.";
            DrawText(ctx, 0.52 * xCur, 0.32 * zCur, rightNote, ctx.BodyText);

            DrawText(ctx, -beamW, zCur + 680, $"MẶT CẮT KHAI TRIỂN THEO ĐƯỜNG ĐI — {spec.ClusterCode} / KC-02", ctx.TitleText);
            return view;
        }

        public static ViewDrafting RenderRebarDiagramView(
            Document doc,
            StairDrawingSpec spec,
            int scale,
            out bool updatedExisting)
        {
            string viewName = Sanitize($"{spec.ClusterCode} - KC-03 - SO DO COT THEP VA THONG KE");
            ViewDrafting view = GetOrCreateDraftingView(doc, viewName, Math.Max(10, scale), out updatedExisting);
            var ctx = BuildContext(doc, view);

            // =========================================================================
            // 01 / BẢN NGHIÊNG ĐIỂN HÌNH (TRÊN TRÁI)
            // =========================================================================
            double ox = 0.0;
            double oy = 1800.0;
            double runL = 2200.0;
            double riseH = 1200.0;
            double dzSlab = 190.0;
            double bw = 220.0;
            double bd = 420.0;

            DrawText(ctx, ox, oy + riseH + 460, "01 / BẢN NGHIÊNG ĐIỂN HÌNH (SƠ ĐỒ CỐT THÉP T1, T2, T3)", ctx.TitleText);

            // Gối thấp & Gối cao
            DrawFilledRect(ctx, ox - bw, oy - bd, bw, bd, ctx.SolidLight);
            DrawRect(ctx, ox - bw, oy - bd, bw, bd, ctx.LineConcrete);
            DrawText(ctx, ox - bw, oy - bd - 60, "Gối thấp", ctx.BodyText);

            DrawFilledRect(ctx, ox + runL, oy + riseH - bd + dzSlab, bw, bd, ctx.SolidLight);
            DrawRect(ctx, ox + runL, oy + riseH - bd + dzSlab, bw, bd, ctx.LineConcrete);
            DrawText(ctx, ox + runL, oy + riseH - bd + dzSlab - 60, "Gối cao", ctx.BodyText);

            // Khối bê tông bản nghiêng
            DrawLine(ctx, ox, oy, ox + runL, oy + riseH, ctx.LineConcrete);
            DrawLine(ctx, ox, oy + dzSlab, ox + runL, oy + riseH + dzSlab, ctx.LineConcrete);

            // T1: Thép dọc đáy (đỏ)
            DrawLine(ctx, ox - 0.6 * bw, oy + 35, ox + runL + 0.6 * bw, oy + riseH + 35, ctx.LineRebarRed);
            DrawText(ctx, ox + 0.55 * runL, oy + 0.45 * riseH - 180, "T1 (Dọc đáy)", ctx.BodyText);

            // T3: Thép mũ gối lớp trên (xanh lá)
            DrawLine(ctx, ox - 0.6 * bw, oy + dzSlab - 35, ox + 0.32 * runL, oy + 0.32 * riseH + dzSlab - 35, ctx.LineRebarGreen);
            DrawLine(ctx, ox + 0.68 * runL, oy + 0.68 * riseH + dzSlab - 35, ox + runL + 0.6 * bw, oy + riseH + dzSlab - 35, ctx.LineRebarGreen);
            DrawText(ctx, ox + 0.15 * runL, oy + 0.45 * riseH + dzSlab + 180, "T3 (Mũ gối trên)", ctx.BodyText);

            // T2: Chấm tròn thép phân bố ngang trên T1
            for (int i = 1; i <= 8; i++)
            {
                double t = i / 9.0;
                double cx = ox + t * runL;
                double cy = oy + t * riseH + 68.0;
                DrawSmallCircle(ctx, cx, cy, 18.0, ctx.LineConcrete);
            }
            DrawText(ctx, ox + 0.72 * runL, oy + 0.55 * riseH - 160, "T2 (Phân bố ngang)", ctx.BodyText);

            // =========================================================================
            // 02 / CHIẾU NGHỈ NHÌN TỪ TRÊN (TRÊN PHẢI)
            // =========================================================================
            double lx = 3100.0;
            double ly = 1800.0;
            double lw = 2100.0;
            double lh = 1150.0;
            DrawText(ctx, lx, ly + lh + 460, "02 / CHIẾU NGHỈ NHÌN TỪ TRÊN (LƯỚI T4, T5)", ctx.TitleText);

            DrawFilledRect(ctx, lx - 140, ly, 140, lh, ctx.SolidDark);
            DrawFilledRect(ctx, lx + lw, ly, 140, lh, ctx.SolidDark);
            DrawFilledRect(ctx, lx, ly, lw, lh, ctx.SolidLight);
            DrawRect(ctx, lx, ly, lw, lh, ctx.LineConcrete);

            for (int r = 1; r <= 5; r++)
            {
                double ry = ly + r * (lh / 6.0);
                DrawLine(ctx, lx - 60, ry, lx + lw + 60, ry, ctx.LineRebarRed);
            }
            for (int c = 1; c <= 7; c++)
            {
                double cx = lx + c * (lw / 8.0);
                DrawLine(ctx, cx, ly + 40, cx, ly + lh - 40, ctx.LineThin);
            }
            DrawText(ctx, lx - 120, ly - 80, "D2", ctx.BodyText);
            DrawText(ctx, lx + lw + 20, ly - 80, "D3", ctx.BodyText);
            DrawText(ctx, lx + 220, ly - 100, "T4 (ngang hình)", ctx.BodyText);
            DrawText(ctx, lx + 1150, ly - 100, "T5 (dọc hình)", ctx.BodyText);

            // =========================================================================
            // 03 / BẢNG THỐNG KÊ THEO NHÓM THANH (PHÍA DƯỚI)
            // =========================================================================
            double tx = 0.0;
            double ty = 1350.0;
            double[] colW = { 420, 820, 1400, 960, 1750 };
            double totalTableW = colW.Sum();
            double rowH = 190.0;

            DrawText(ctx, tx, ty + 200, "03 / THỐNG KÊ THEO NHÓM THANH (ĐỌC TỪ MÔ HÌNH / CẤU TẠO MẪU)", ctx.TitleText);

            // Header bảng
            DrawFilledRect(ctx, tx, ty - rowH, totalTableW, rowH, ctx.SolidLight);
            DrawTableRow(ctx, tx, ty, rowH, colW, new[] { "Mã", "Cấu kiện", "Vị trí thanh", "Ký hiệu", "Ghi chú / Thông tin kiểm tra" });

            for (int i = 0; i < spec.RebarRows.Count; i++)
            {
                var r = spec.RebarRows[i];
                double yTop = ty - (i + 1) * rowH;
                DrawTableRow(ctx, tx, yTop, rowH, colW, new[] { r.Code, r.Member, r.Position, r.Notation, r.Note });
            }

            double footerY = ty - (spec.RebarRows.Count + 1) * rowH - 120.0;
            string stdNote =
                $"TÀI LIỆU TRA CỨU & LƯU Ý KỸ THUẬT\n" +
                $"• TCVN 5574:2018 — Thiết kế kết cấu bê tông và bê tông cốt thép.\n" +
                $"• TCVN 2737:2023 — Tải trọng và tác động.\n" +
                $"• Kỹ sư kết cấu cần kiểm tra lại tải trọng, neo, nối và lớp bảo vệ trước khi phát hành thi công.";
            DrawText(ctx, tx, footerY, stdNote, ctx.BodyText);

            return view;
        }

        private static ViewDrafting GetOrCreateDraftingView(Document doc, string name, int scale, out bool updatedExisting)
        {
            ViewDrafting existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewDrafting))
                .Cast<ViewDrafting>()
                .FirstOrDefault(v => !v.IsTemplate && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                updatedExisting = true;
                var oldIds = new FilteredElementCollector(doc, existing.Id)
                    .WhereElementIsNotElementType()
                    .ToElementIds()
                    .Where(id => id != existing.Id)
                    .ToList();
                if (oldIds.Count > 0)
                {
                    try { doc.Delete(oldIds); } catch { }
                }
                try { existing.Scale = scale; } catch { }
                return existing;
            }

            updatedExisting = false;
            ViewFamilyType draftingType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(t => t.ViewFamily == ViewFamily.Drafting);
            if (draftingType == null)
                throw new InvalidOperationException("Dự án không có ViewFamilyType dạng Drafting View.");

            ViewDrafting view = ViewDrafting.Create(doc, draftingType.Id);
            view.Name = name;
            try { view.Scale = scale; } catch { }
            return view;
        }

        private static DrawingContext BuildContext(Document doc, ViewDrafting view)
        {
            var textTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .ToList();

            double GetTextSizeMm(TextNoteType t)
            {
                Parameter p = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                return p != null && p.HasValue ? p.AsDouble() * 304.8 : 2.5;
            }

            TextNoteType bodyText = textTypes.OrderBy(t => Math.Abs(GetTextSizeMm(t) - 2.5)).FirstOrDefault();
            TextNoteType titleText = textTypes.OrderBy(t => Math.Abs(GetTextSizeMm(t) - 3.5)).FirstOrDefault() ?? bodyText;

            var regionTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .ToList();
            FilledRegionType solidRegion = regionTypes.FirstOrDefault(r =>
                r.Name.IndexOf("Solid", StringComparison.OrdinalIgnoreCase) >= 0) ?? regionTypes.FirstOrDefault();

            return new DrawingContext
            {
                Doc = doc,
                View = view,
                BodyText = bodyText,
                TitleText = titleText,
                LineConcrete = GetOrCreateLineStyle(doc, "KStruct_Stair_Concrete", new Color(23, 48, 71), 4),
                LineThin = GetOrCreateLineStyle(doc, "KStruct_Stair_Thin", new Color(100, 116, 139), 1),
                LineDim = GetOrCreateLineStyle(doc, "KStruct_Stair_Dim", new Color(71, 85, 105), 1),
                LineArrow = GetOrCreateLineStyle(doc, "KStruct_Stair_Arrow", new Color(15, 118, 110), 3),
                LineRebarRed = GetOrCreateLineStyle(doc, "KStruct_Stair_RebarRed", new Color(220, 38, 38), 5),
                LineRebarGreen = GetOrCreateLineStyle(doc, "KStruct_Stair_RebarGreen", new Color(15, 118, 110), 4),
                SolidDark = solidRegion,
                SolidLight = solidRegion
            };
        }

        private static GraphicsStyle GetOrCreateLineStyle(Document doc, string name, Color color, int weight)
        {
            try
            {
                Category linesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
                if (linesCat == null) return null;
                Category sub = linesCat.SubCategories.Contains(name)
                    ? linesCat.SubCategories.get_Item(name)
                    : doc.Settings.Categories.NewSubcategory(linesCat, name);
                sub.LineColor = color;
                sub.SetLineWeight(Math.Max(1, Math.Min(16, weight)), GraphicsStyleType.Projection);
                return sub.GetGraphicsStyle(GraphicsStyleType.Projection);
            }
            catch
            {
                return null;
            }
        }

        private static void DrawLine(DrawingContext ctx, double x1, double y1, double x2, double y2, GraphicsStyle style)
        {
            XYZ p1 = new XYZ(x1 * MmToFt, y1 * MmToFt, 0);
            XYZ p2 = new XYZ(x2 * MmToFt, y2 * MmToFt, 0);
            if (p1.DistanceTo(p2) < 0.003) return;
            DetailCurve dc = ctx.Doc.Create.NewDetailCurve(ctx.View, Line.CreateBound(p1, p2));
            if (dc != null && style != null)
            {
                try { dc.LineStyle = style; } catch { }
            }
        }

        private static void DrawRect(DrawingContext ctx, double x, double y, double w, double h, GraphicsStyle style)
        {
            DrawLine(ctx, x, y, x + w, y, style);
            DrawLine(ctx, x + w, y, x + w, y + h, style);
            DrawLine(ctx, x + w, y + h, x, y + h, style);
            DrawLine(ctx, x, y + h, x, y, style);
        }

        private static void DrawFilledRect(DrawingContext ctx, double x, double y, double w, double h, FilledRegionType regionType)
        {
            if (regionType == null || w < 5.0 || h < 5.0) return;
            try
            {
                var loop = new CurveLoop();
                XYZ p0 = new XYZ(x * MmToFt, y * MmToFt, 0);
                XYZ p1 = new XYZ((x + w) * MmToFt, y * MmToFt, 0);
                XYZ p2 = new XYZ((x + w) * MmToFt, (y + h) * MmToFt, 0);
                XYZ p3 = new XYZ(x * MmToFt, (y + h) * MmToFt, 0);
                loop.Append(Line.CreateBound(p0, p1));
                loop.Append(Line.CreateBound(p1, p2));
                loop.Append(Line.CreateBound(p2, p3));
                loop.Append(Line.CreateBound(p3, p0));
                FilledRegion.Create(ctx.Doc, regionType.Id, ctx.View.Id, new List<CurveLoop> { loop });
            }
            catch { }
        }

        private static void DrawArrow(DrawingContext ctx, double x1, double y1, double x2, double y2, double headSize, GraphicsStyle style)
        {
            DrawLine(ctx, x1, y1, x2, y2, style);
            double dx = x2 - x1;
            double dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 10.0) return;
            double ux = dx / len, uy = dy / len;
            double px = -uy, py = ux;
            DrawLine(ctx, x2, y2, x2 - ux * headSize + px * 0.55 * headSize, y2 - uy * headSize + py * 0.55 * headSize, style);
            DrawLine(ctx, x2, y2, x2 - ux * headSize - px * 0.55 * headSize, y2 - uy * headSize - py * 0.55 * headSize, style);
        }

        private static void DrawSmallCircle(DrawingContext ctx, double cx, double cy, double r, GraphicsStyle style)
        {
            try
            {
                Arc a1 = Arc.Create(new XYZ(cx * MmToFt, cy * MmToFt, 0), r * MmToFt, 0, Math.PI, XYZ.BasisX, XYZ.BasisY);
                Arc a2 = Arc.Create(new XYZ(cx * MmToFt, cy * MmToFt, 0), r * MmToFt, Math.PI, 2 * Math.PI, XYZ.BasisX, XYZ.BasisY);
                DetailCurve d1 = ctx.Doc.Create.NewDetailCurve(ctx.View, a1);
                DetailCurve d2 = ctx.Doc.Create.NewDetailCurve(ctx.View, a2);
                if (style != null)
                {
                    try { d1.LineStyle = style; d2.LineStyle = style; } catch { }
                }
            }
            catch { }
        }

        private static void DrawDimSegment(DrawingContext ctx, double x1, double y1, double x2, double y2, string label, bool horizontal)
        {
            DrawLine(ctx, x1, y1, x2, y2, ctx.LineDim);
            double tick = 55.0;
            DrawLine(ctx, x1 - tick, y1 - tick, x1 + tick, y1 + tick, ctx.LineDim);
            DrawLine(ctx, x2 - tick, y2 - tick, x2 + tick, y2 + tick, ctx.LineDim);

            if (horizontal)
            {
                DrawLine(ctx, x1, y1 - 80, x1, y1 + 80, ctx.LineDim);
                DrawLine(ctx, x2, y2 - 80, x2, y2 + 80, ctx.LineDim);
                DrawText(ctx, 0.5 * (x1 + x2) - 180, y1 + 140, label, ctx.BodyText);
            }
            else
            {
                DrawLine(ctx, x1 - 80, y1, x1 + 80, y1, ctx.LineDim);
                DrawLine(ctx, x2 - 80, y2, x2 + 80, y2, ctx.LineDim);
                DrawText(ctx, x1 - 190, 0.5 * (y1 + y2) + 60, label, ctx.BodyText);
            }
        }

        private static void DrawTableRow(DrawingContext ctx, double x, double yTop, double rowH, double[] colW, string[] cells)
        {
            double curX = x;
            for (int c = 0; c < colW.Length; c++)
            {
                DrawRect(ctx, curX, yTop - rowH, colW[c], rowH, ctx.LineThin);
                if (c < cells.Length && !string.IsNullOrEmpty(cells[c]))
                    DrawText(ctx, curX + 40, yTop - 35, cells[c], ctx.BodyText);
                curX += colW[c];
            }
        }

        private static void DrawText(DrawingContext ctx, double xMm, double yMm, string text, TextNoteType type)
        {
            if (type == null || string.IsNullOrWhiteSpace(text)) return;
            try
            {
                TextNote.Create(ctx.Doc, ctx.View.Id, new XYZ(xMm * MmToFt, yMm * MmToFt, 0), text, type.Id);
            }
            catch { }
        }

        private static string Sanitize(string name)
        {
            char[] invalid = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };
            string clean = name ?? "THANG";
            foreach (char c in invalid)
                clean = clean.Replace(c, '-');
            return clean.Trim();
        }
    }
}

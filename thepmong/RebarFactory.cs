using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.FootingRebar
{
    public sealed class CreatedSet
    {
        public BarSet Set { get; }
        public ElementId RebarId { get; }
        public CreatedSet(BarSet set, ElementId id) { Set = set; RebarId = id; }
    }

    /// <summary>
    /// Lớp biến RebarPlan thành các thực thể Rebar trong Revit API.
    /// Hỗ trợ cả thanh thẳng và thanh đa giác (móc chữ L/U, đai khép kín) tuân thủ TCVN.
    /// Phải được gọi trong một Transaction đang mở.
    /// </summary>
    public static class RebarFactory
    {
        public static List<CreatedSet> Create(Document doc, FootingFrame frame, RebarPlan plan)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (plan == null) throw new ArgumentNullException(nameof(plan));

            var result = new List<CreatedSet>();
            foreach (BarSet set in plan.Sets)
            {
                RebarBarType barType = FindBarType(doc, set.Diameter);

                double minSegment = Math.Max(0.002, doc.Application.ShortCurveTolerance);
                var curves = new List<Curve>();
                if (set.FirstBarPoints != null && set.FirstBarPoints.Count >= 2)
                {
                    for (int i = 0; i < set.FirstBarPoints.Count - 1; i++)
                    {
                        XYZ p0 = frame.ToWorld(set.FirstBarPoints[i]);
                        XYZ p1 = frame.ToWorld(set.FirstBarPoints[i + 1]);
                        if (p0.DistanceTo(p1) <= minSegment)
                            throw new InvalidOperationException(
                                $"Đoạn hình học thứ {i + 1} của {set.Name} quá ngắn ({UnitConv.ToMm(p0.DistanceTo(p1)):0.##} mm) nên Revit không thể tạo thanh thép liên tục.");
                        curves.Add(Line.CreateBound(p0, p1));
                    }
                }
                else
                {
                    XYZ p0 = frame.ToWorld(set.FirstStart);
                    XYZ p1 = frame.ToWorld(set.FirstEnd);
                    if (p0.DistanceTo(p1) <= minSegment)
                        throw new InvalidOperationException($"Chiều dài thanh thép {set.Name} quá ngắn để tạo trong Revit.");
                    curves.Add(Line.CreateBound(p0, p1));
                }

                if (curves.Count == 0) continue;

                var localNormal = new XYZ(set.LocalNormal.X, set.LocalNormal.Y, set.LocalNormal.Z);
                XYZ normal = frame.ToWorldDirection(localNormal);

                RebarStyle style = set.IsStirrup ? RebarStyle.StirrupTie : RebarStyle.Standard;

                Rebar rebar = null;
                Exception createError = null;
                try
                {
                    rebar = Rebar.CreateFromCurves(
                        doc, style, barType,
                        null, null,
                        frame.Instance, normal,
                        curves,
                        RebarHookOrientation.Left, RebarHookOrientation.Left,
                        true, true);
                }
                catch (Exception ex)
                {
                    createError = ex;
                    if (set.IsStirrup)
                    {
                        // Một số project có quy tắc uốn StirrupTie chặt với vòng đai 5 đoạn có đoạn neo chồng:
                        // thử lại với RebarStyle.Standard nhưng giữ nguyên toàn bộ hình học 6 điểm, không cắt bỏ đoạn nào.
                        try
                        {
                            rebar = Rebar.CreateFromCurves(
                                doc, RebarStyle.Standard, barType,
                                null, null,
                                frame.Instance, normal,
                                curves,
                                RebarHookOrientation.Left, RebarHookOrientation.Left,
                                true, true);
                            createError = null;
                        }
                        catch (Exception exStandard)
                        {
                            createError = exStandard;
                        }
                    }
                }

                if (rebar == null)
                    throw new InvalidOperationException(
                        "Revit không tạo được thanh thép cho " + set.Name +
                        (createError != null ? ": " + createError.Message : "."), createError);

                if (set.UsesMaximumSpacing || set.UsesFixedNumber)
                {
                    double arrayLength = UnitConv.ToFeet(set.ArrayLengthMm);
                    XYZ distribution = frame.ToWorldDirection(new XYZ(set.Step.X, set.Step.Y, set.Step.Z));
                    bool barsOnNormalSide = normal.DotProduct(distribution) >= 0;
                    using (RebarShapeDrivenAccessor accessor = rebar.GetShapeDrivenAccessor())
                    {
                        if (set.UsesFixedNumber)
                            accessor.SetLayoutAsFixedNumber(set.Count, arrayLength, barsOnNormalSide, true, true);
                        else
                            accessor.SetLayoutAsMaximumSpacing(UnitConv.ToFeet(set.MaxSpacing), arrayLength, barsOnNormalSide, true, true);
                    }
                }

                result.Add(new CreatedSet(set, rebar.Id));
            }
            return result;
        }

        private static RebarBarType FindBarType(Document doc, double diameterMm)
        {
            var collector = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .ToList();

            var found = collector.FirstOrDefault(bt =>
                Math.Abs(UnitConv.ToMm(bt.BarModelDiameter) - diameterMm) < 0.5);

            if (found == null)
            {
                found = collector.FirstOrDefault(bt =>
                    Math.Abs(UnitConv.ToMm(bt.BarNominalDiameter) - diameterMm) < 0.5);
            }

            if (found == null)
            {
                // Thử tìm theo tên khớp ranh giới số nguyên (tránh "Ø10" khớp nhầm "Ø100")
                string dStr = ((int)Math.Round(diameterMm)).ToString();
                var pattern = new Regex(@"(?:^|[^0-9])" + Regex.Escape(dStr) + @"(?:$|[^0-9])", RegexOptions.IgnoreCase);
                found = collector.FirstOrDefault(bt => pattern.IsMatch(bt.Name));
            }

            if (found == null)
                throw new InvalidOperationException(
                    string.Format("Không tìm thấy RebarBarType đúng đường kính Ø{0:0.#} mm. Hãy nạp đúng loại thép; không thể tự chọn loại gần nhất vì có thể làm thay đổi lớp bảo vệ.", diameterMm));
            return found;
        }
    }
}

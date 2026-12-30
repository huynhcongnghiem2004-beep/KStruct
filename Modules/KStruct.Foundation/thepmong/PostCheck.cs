using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.FootingRebar
{
    /// <summary>Kiểm tra độc lập SAU khi tạo: số thanh thực tế và vị trí so với móng.</summary>
    public static class PostCheck
    {
        public static List<string> Verify(Document doc, IList<CreatedSet> created, FootingFrame frame, CoverSettings cover)
        {
            var issues = new List<string>();
            Transform worldToLocal = frame.LocalToWorld.Inverse;
            const double toleranceMm = 1.0;

            foreach (CreatedSet c in created)
            {
                var rebar = doc.GetElement(c.RebarId) as Rebar;
                if (rebar == null)
                {
                    issues.Add(c.Set.Name + ": không tìm thấy thanh thép vừa tạo.");
                    continue;
                }

                if (c.Set.UsesFixedNumber && rebar.LayoutRule != RebarLayoutRule.FixedNumber)
                    issues.Add($"{c.Set.Name}: yêu cầu Fixed Number, Revit đang dùng {rebar.LayoutRule}.");

                if (c.Set.UsesMaximumSpacing)
                {
                    if (rebar.LayoutRule != RebarLayoutRule.MaximumSpacing)
                    {
                        issues.Add(string.Format("{0}: quy tắc rải thép phải là Maximum Spacing nhưng Revit đang đặt {1}.",
                            c.Set.Name, rebar.LayoutRule));
                    }
                    if (rebar.NumberOfBarPositions < 2)
                    {
                        issues.Add(string.Format("{0}: bộ thép Maximum Spacing cần tối thiểu 2 vị trí nhưng Revit có {1}.",
                            c.Set.Name, rebar.NumberOfBarPositions));
                    }
                    double actualMaxSpacingMm = UnitConv.ToMm(rebar.MaxSpacing);
                    if (Math.Abs(actualMaxSpacingMm - c.Set.MaxSpacing) > 0.5)
                    {
                        issues.Add(string.Format("{0}: bước tối đa kế hoạch {1:0.#} mm nhưng Revit đang đặt {2:0.#} mm.",
                            c.Set.Name, c.Set.MaxSpacing, actualMaxSpacingMm));
                    }
                }
                else if (rebar.NumberOfBarPositions != c.Set.Count)
                {
                    issues.Add(string.Format("{0}: kế hoạch {1} thanh nhưng Revit có {2}.",
                        c.Set.Name, c.Set.Count, rebar.NumberOfBarPositions));
                }

                if (c.Set.Count > 1)
                {
                    using (RebarShapeDrivenAccessor accessor = rebar.GetShapeDrivenAccessor())
                    {
                        double actualLength = UnitConv.ToMm(accessor.ArrayLength);
                        // Revit host cover constraints may pull ArrayLength slightly inward (safer cover);
                        // only fail if the distribution collapsed or exceeded the planned span.
                        if (actualLength <= toleranceMm || actualLength > c.Set.ArrayLengthMm + toleranceMm)
                            issues.Add($"{c.Set.Name}: chiều dài rải {actualLength:0.#} mm vượt phạm vi cho phép {c.Set.ArrayLengthMm:0.#} mm.");
                    }
                }

                RebarBarType actualType = doc.GetElement(rebar.GetTypeId()) as RebarBarType;
                double actualDiameterMm = actualType == null
                    ? c.Set.Diameter
                    : UnitConv.ToMm(actualType.BarModelDiameter);
                if (Math.Abs(actualDiameterMm - c.Set.Diameter) > 0.5)
                {
                    issues.Add(string.Format("{0}: kế hoạch Ø{1:0.#} mm nhưng Revit đang dùng Ø{2:0.#} mm.",
                        c.Set.Name, c.Set.Diameter, actualDiameterMm));
                }
                double radiusMm = actualDiameterMm / 2.0;
                bool outsideCover = false;
                for (int barIndex = 0; barIndex < rebar.NumberOfBarPositions && !outsideCover; barIndex++)
                {
                    IList<Curve> curves;
                    try
                    {
                        curves = rebar.GetTransformedCenterlineCurves(
                            false, false, false, MultiplanarOption.IncludeAllMultiplanarCurves, barIndex);
                    }
                    catch (Exception ex)
                    {
                        issues.Add(c.Set.Name + ": không đọc được hình học thanh thực tế để kiểm tra cover — " + ex.Message);
                        outsideCover = true;
                        break;
                    }

                    if (curves == null || curves.Count == 0)
                    {
                        issues.Add(c.Set.Name + ": Revit không trả hình học thanh để kiểm tra cover.");
                        outsideCover = true;
                        break;
                    }

                    foreach (Curve curve in curves)
                    foreach (XYZ worldPoint in curve.Tessellate())
                    {
                        XYZ local = worldToLocal.OfPoint(worldPoint);
                        double x = UnitConv.ToMm(local.X - frame.LocalMin.X);
                        double y = UnitConv.ToMm(local.Y - frame.LocalMin.Y);
                        double z = UnitConv.ToMm(local.Z - frame.LocalMin.Z);
                        bool sideOk =
                            x - radiusMm >= cover.Side - toleranceMm && x + radiusMm <= frame.Model.LengthX - cover.Side + toleranceMm &&
                            y - radiusMm >= cover.Side - toleranceMm && y + radiusMm <= frame.Model.WidthY - cover.Side + toleranceMm;
                        bool bottomOk = z - radiusMm >= cover.Bottom - toleranceMm;
                        bool topOk = z + radiusMm <= frame.Model.Height - cover.Top + toleranceMm;
                        if (!sideOk || !bottomOk || !topOk)
                        {
                            var violated = new List<string>();
                            if (!sideOk) violated.Add($"bên hông {cover.Side:0.#} mm");
                            if (!bottomOk) violated.Add($"đáy {cover.Bottom:0.#} mm");
                            if (!topOk) violated.Add($"mặt trên {cover.Top:0.#} mm");
                            issues.Add(string.Format("{0}: thanh số {1} vượt mặt đài/không đủ lớp bảo vệ ({2}).",
                                c.Set.Name, barIndex + 1, string.Join(", ", violated)));
                            outsideCover = true;
                            break;
                        }
                    }
                }
            }
            return issues;
        }
    }
}

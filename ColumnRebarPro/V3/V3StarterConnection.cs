using System;
using System.Collections.Generic;
using System.Linq;

namespace ColumnRebarPro.V3
{
    internal static class V3StarterConnection
    {
        internal static void Resolve(IList<V3SegmentWork> works)
        {
            foreach (var w in works)
            {
                w.HasPrevious = false; w.HasNext = false; w.BottleneckToUpper = false; w.BottleneckUpperBarStart = 0; w.ConnectionPlan = null;
                w.IncomingStarterLength = 0; w.IncomingJoint = 0;
                w.IncomingContinuousStarter = false;
                w.IncomingSupplementalAnchorLengthMm = 0; w.IncomingSupplementalPositions.Clear();
                w.IncomingSpliceOffsets.Clear();
                w.IncomingStagger = false; w.StarterWarning = null;
                w.OutgoingStarterLengthMm = 0;
                w.OutgoingContinuousToTerminal = false;
                w.OutgoingRoofHook90 = false;
                w.OutgoingRoofHookLegMm = 0;
                w.OutgoingRoofTieDiameterMm = 0;
                w.TransitionUp = null; w.TransitionDown = null;
            }
            foreach (var work in works)
            {
                var c = work.Config;
                V3LegacySplice.ValidateForCreation(c);
                if (c.StarterBars && (!Finite(c.StarterLength) || c.StarterLength <= 0))
                    throw new InvalidOperationException("Nhập chiều dài thép chờ hữu hạn, lớn hơn 0 mm.");
            }
            for (int i = 0; i + 1 < works.Count; i++)
            {
                var lower = works[i]; var upper = works[i + 1];
                var a = lower.Config; var b = upper.Config;
                if (a.TerminalInwardHook90)
                    throw new InvalidOperationException("Móc 90° hướng tâm chỉ áp dụng cho cột cuối tuyến, không có cột tầng trên.");
                if (!a.StarterBars) continue;
                var g = lower.Geometry; var h = upper.Geometry;
                double gapMm = V3Units.Mm(h.Bottom - g.Top);
                double heightMm = V3Units.Mm(h.Height);
                if (!Finite(gapMm) || !Finite(heightMm) || !Finite(b.Cover) || !Finite(b.MainDiameter) ||
                    heightMm <= 0 || b.Cover <= 0 || b.MainDiameter <= 0)
                    throw new InvalidOperationException("Cao độ, chiều cao hoặc cấu hình cột tầng trên không hợp lệ.");
                // A beam/slab zone can separate the physical column solids. Keep the entered
                // extension above the lower column's top; never silently lengthen the bar.
                if (gapMm < -2 - 1e-6)
                    throw new InvalidOperationException("Tầng " + lower.Segment.LevelName + " → " + upper.Segment.LevelName +
                        ": hai cột chồng lấn chiều cao " + Math.Round(-gapMm, 1) + " mm. Kiểm tra cột trùng hoặc cao độ/offset.");
                // A zero or slightly negative gap cannot represent the entered beam zone.
                // Small overlaps are not duplicate-column overlaps, but still require a
                // matching positive beam/slab separation for a starter connection.
                if (gapMm <= 1e-6 && !lower.VerifiedBeamJoint)
                    throw new InvalidOperationException("Hai cột tiếp giáp tại 0 mm nhưng chưa xác minh được dầm giao tại nút. " +
                        "Kiểm tra cao độ, offset và hình học dầm; không dùng chiều cao dầm nhập tay để bỏ qua xác minh.");
                if (!a.BottleneckRibbed || !b.BottleneckRibbed)
                    throw new InvalidOperationException("Nối cổ chai đầu thẳng hiện áp dụng thép có gân; thép trơn cần chi tiết móc/U phù hợp theo TCVN 5574:2018.");
                double requestedIncomingMm = a.StarterLength - gapMm;
                double incomingMm = requestedIncomingMm;
                double upperEndInsetMm = b.Cover + b.MainDiameter / 2;
                double availableUpperHeightMm = heightMm - upperEndInsetMm;
                bool terminalTop = i + 2 == works.Count;
                bool continuousToTerminal = terminalTop &&
                    V3TerminalStarterPolicy.CoversTerminalColumn(incomingMm, heightMm, upperEndInsetMm);
                bool hookOutgoingStarter = continuousToTerminal && b.TerminalInwardHook90;
                if (continuousToTerminal)
                {
                    if (hookOutgoingStarter && b.StarterBars)
                        throw new InvalidOperationException("Không thể vừa dùng thép chờ đi lên vừa bật móc neo mái 90° cho cột trên cùng.");

                    incomingMm = availableUpperHeightMm;
                    lower.OutgoingStarterLengthMm = gapMm + incomingMm +
                        (b.StarterBars ? b.StarterLength : 0);
                    lower.OutgoingContinuousToTerminal = true;
                    lower.StarterWarning = "Cột " + upper.Segment.LevelName +
                        " là cột trên cùng ngắn; thép chờ được dùng liên tục làm thép dọc, không tạo nối chồng.";
                    upper.IncomingContinuousStarter = true;
                    if (a.StarterLength > gapMm + availableUpperHeightMm + 1e-6)
                        lower.StarterWarning += " Chiều dài thép chờ được giới hạn đến lớp bảo vệ đỉnh cột.";
                    if (b.StarterBars)
                        lower.StarterWarning += " Giữ phần thép chờ lên trên theo chiều dài đã nhập ở cột trên cùng.";
                    if (hookOutgoingStarter)
                    {
                        lower.OutgoingRoofHook90 = true;
                        lower.OutgoingRoofHookLegMm = b.TerminalHookLegMm;
                        lower.OutgoingRoofTieDiameterMm = b.TieDiameter;
                    }
                }
                double minimumLap = V3BottleneckRules.MinimumLap(Math.Max(a.MainDiameter, b.MainDiameter));
                if (!continuousToTerminal && incomingMm - upperEndInsetMm < minimumLap - 1e-6)
                {
                    string starterLengthDescription = lower.OutgoingRoofHook90
                        ? "chờ sau khi giới hạn còn " + Math.Round(lower.OutgoingStarterLengthMm, 1) +
                            " mm tổng cộng (" + Math.Round(incomingMm, 1) + " mm trong cột mái)"
                        : "chờ đã nhập " + Math.Round(a.StarterLength, 1) + " mm";
                    throw new InvalidOperationException("Chiều dài chờ tầng " + lower.Segment.LevelName + " chưa đủ: khoảng hở " +
                        Math.Round(Math.Max(0, gapMm), 1) + " mm, " + starterLengthDescription +
                        "; để có đoạn nối tối thiểu max(20d, 250 mm), chiều dài chờ từ đỉnh cột dưới phải ít nhất " +
                        Math.Round(gapMm + upperEndInsetMm + minimumLap, 1) + " mm. Chiều dài tính toán theo TCVN 5574 có thể lớn hơn.");
                }
                var plan = V3ConnectionAdapter.Plan(lower, upper);
                int splicedBars = plan.Bars.Count(bar => !bar.Terminated);
                int barsAtLargerSection = Math.Max(a.BarCount, b.BarCount);
                bool staggerRequired=!continuousToTerminal && splicedBars>barsAtLargerSection/2;
                if (a.BarCount != b.BarCount || staggerRequired)
                {
                    if (!Finite(a.JointBeamHeight) || a.JointBeamHeight <= 0)
                        throw new InvalidOperationException("Nút " + lower.Segment.LevelName + " → " + upper.Segment.LevelName +
                            " cần chiều cao dầm nhập theo bản vẽ để xử lý thanh dư hoặc nối so le.");
                    if (gapMm > 50 && Math.Abs(gapMm - a.JointBeamHeight) > 25)
                        throw new InvalidOperationException("Chiều cao dầm nhập " + Math.Round(a.JointBeamHeight, 1) +
                            " mm không khớp khoảng cách hình học giữa hai cột " + Math.Round(gapMm, 1) + " mm.");
                }
                foreach (var bar in plan.Bars.Where(candidate => !candidate.Terminated))
                    bar.SpliceUpperStartZMm=V3Units.Mm(h.Bottom)+upperEndInsetMm;
                if(staggerRequired)
                {
                    double availableLap=incomingMm-upperEndInsetMm;
                    double stagger=(availableLap+Math.Max(a.MainDiameter,b.MainDiameter))/3;
                    double staggeredLap=availableLap-stagger;
                    if(staggeredLap<minimumLap-1e-6)
                        throw new InvalidOperationException("Chiều dài chờ " + Math.Round(a.StarterLength,1) +
                            " mm không đủ vừa nối tối thiểu và tách hai nhóm so le 50%. Tăng chiều dài theo chi tiết được duyệt; add-in không tự dùng 800 mm/40d.");
                    double maxColumnStagger = Math.Max(100, V3Units.Mm(h.Height) - upperEndInsetMm - 100);
                    if (stagger > maxColumnStagger)
                        stagger = maxColumnStagger;
                    if (a.StarterLength - stagger <= 0)
                        stagger = Math.Max(50, a.StarterLength / 3);

                    if(stagger<=0 || V3Units.Mm(h.Height)-upperEndInsetMm<=stagger)
                        throw new InvalidOperationException("Không đủ chiều cao cột để bố trí hai nhóm nối so le 50%.");
                    int rank=0;
                    foreach(var bar in plan.Bars.Where(candidate=>!candidate.Terminated).OrderBy(candidate=>candidate.LowerIndex))
                    {
                        bool raised=(rank++%2==0);
                        double offset=raised?stagger:0;
                        bar.SpliceUpperStartZMm=V3Units.Mm(h.Bottom)+upperEndInsetMm+offset;
                        bar.SpliceEndOffsetMm=raised?0:-stagger;
                        upper.IncomingSpliceOffsets.Add(new V3PositionOffset {Position=bar.Upper,OffsetMm=offset});
                    }
                    plan.StaggerDistanceMm=stagger;
                    plan.StaggeredBarCount=splicedBars;
                }
                if (plan.UnmatchedUpperPositions.Count > 0)
                {
                    double anchorLength = b.SupplementalAnchorLengthMm;
                    if (!Finite(anchorLength) || anchorLength <= 0)
                        throw new InvalidOperationException("Tầng " + upper.Segment.LevelName + " nhiều hơn " +
                            plan.UnmatchedUpperPositions.Count + " thanh. Nhập chiều dài neo thẳng trong dầm theo chi tiết đã duyệt để tạo thép chờ bổ sung.");
                    if (a.JointBeamHeight <= 0 || anchorLength > a.JointBeamHeight + 1e-6)
                        throw new InvalidOperationException("Chiều dài neo bổ sung " + Math.Round(anchorLength, 1) +
                            " mm không nằm gọn trong chiều cao dầm đã nhập (" + Math.Round(a.JointBeamHeight, 1) + " mm).");
                    var lowerProfile = V3ConnectionAdapter.Profile(lower);
                    var lowerBars = V3ColumnPairing.Points(lowerProfile);
                    double minimumCenterDistance = (a.MainDiameter + b.MainDiameter) / 2 + a.BottleneckClearanceMm;
                    foreach (var extra in plan.UnmatchedUpperPositions)
                        if (lowerBars.Any(existing => (existing.Point - extra).Length < minimumCenterDistance - 1e-5))
                            throw new InvalidOperationException("Thép chờ bổ sung tầng " + upper.Segment.LevelName +
                                " bị xung đột với thép cột dưới trong vùng dầm; cần bố trí lại mặt cắt theo chi tiết được duyệt.");
                    upper.IncomingSupplementalAnchorLengthMm = anchorLength;
                    upper.IncomingSupplementalPositions.AddRange(plan.UnmatchedUpperPositions);
                }
                double bendHeight = plan.MaximumHeight;
                if (bendHeight >= V3Units.Mm(g.Height) - a.Cover - a.MainDiameter / 2)
                    throw new InvalidOperationException("Cột tầng " + lower.Segment.LevelName + " không đủ chiều cao để nhấn cổ chai.");
                lower.ConnectionPlan = plan;
                lower.BottleneckToUpper = true;
                lower.BottleneckUpperBarStart = h.Bottom + V3Units.Ft(upperEndInsetMm);
                if (!continuousToTerminal && incomingMm >= availableUpperHeightMm && !hookOutgoingStarter)
                    throw new InvalidOperationException("Tầng " + upper.Segment.LevelName +
                        " không đủ chiều cao hình học cho phần thép chờ đi vào cột (" + Math.Round(incomingMm, 1) + " mm).");
                upper.IncomingStarterLength = incomingMm;
                upper.IncomingJoint = h.Bottom;
                upper.IncomingStagger = staggerRequired; // Reflect the actual planned splice offsets, not an unused UI preference.
            }
            for (int i = 1; i < works.Count; i++)
            {
                var upper = works[i];var lower = works[i-1];
                if (!lower.BottleneckToUpper || upper.ConnectionPlan == null) continue;
                double straightTop = upper.Geometry.Top - V3Units.Ft(upper.ConnectionPlan.MaximumHeight);
                if (lower.Geometry.Top + V3Units.Ft(lower.Config.StarterLength) >= straightTop)
                    throw new InvalidOperationException("Thép chờ tầng " + lower.Segment.LevelName +
                        " đi vào vùng cổ chai của tầng " + upper.Segment.LevelName + "; kiểm tra lại chiều dài và vị trí nối.");
            }
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

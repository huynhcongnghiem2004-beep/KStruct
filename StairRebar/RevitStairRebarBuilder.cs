using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairRebarBuildSummary
    {
        public int CreatedRebarSets { get; set; }
        public int CreatedFreeFormSets { get; set; }
        public int DeletedOldRebars { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Dựng Rebar Set 3D thật trong Revit 2024 từ StairSystemRebarPlan / StairFlightRebarPlan:
    /// - Quản lý Partition idempotent theo HostId để cập nhật lại không trùng lặp.
    /// - Kết hợp Rebar.CreateFromCurves (Rebar Set chuẩn) và tự động fallback/varying sang Rebar.CreateFreeForm
    ///   cho các thanh vát xéo, cổ giật cấp chữ Z, thang zig-zag, đai dầm limon và thang cong/xoắn ốc.
    /// </summary>
    public static class RevitStairRebarBuilder
    {
        private const double MmToFt = 1.0 / 304.8;
        private const double MinSegLenFt = 0.0065; // ~2mm

        public static string BuildPartitionKey(ElementId hostId, int flightIndex)
        {
            return $"KStruct_Stair_{hostId.Value}_F{flightIndex}";
        }

        public static string BuildSystemPartitionPrefix(ElementId hostId)
        {
            return $"KStruct_Stair_{hostId.Value}_";
        }

        public static StairRebarBuildSummary BuildFlightRebar(
            Document doc,
            Element host,
            StairFlightRebarPlan plan,
            RebarBarType mainType,
            RebarBarType topHatType,
            RebarBarType distType,
            RebarBarType stepType,
            View activeView)
        {
            var sysPlan = new StairSystemRebarPlan();
            sysPlan.FlightPlans.Add(plan);
            return BuildSystemRebar(
                doc,
                new[] { host },
                sysPlan,
                mainType,
                topHatType,
                distType,
                stepType,
                mainType,
                distType,
                activeView);
        }

        public static StairRebarBuildSummary BuildSystemRebar(
            Document doc,
            IReadOnlyList<Element> hosts,
            StairSystemRebarPlan sysPlan,
            RebarBarType mainType,
            RebarBarType topHatType,
            RebarBarType distType,
            RebarBarType stepType,
            RebarBarType stringerMainType,
            RebarBarType stringerStirrupType,
            View activeView)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (hosts == null || hosts.Count == 0) throw new ArgumentNullException(nameof(hosts));
            if (sysPlan == null) throw new ArgumentNullException(nameof(sysPlan));

            var summary = new StairRebarBuildSummary();
            var hostMap = hosts.Where(h => h != null).ToDictionary(h => h.Id.Value, h => h);
            Element fallbackHost = hosts[0];

            // 1. Xóa thép KStruct_Stair cũ thuộc các host đang xử lý (idempotent update)
            var prefixes = hosts.Select(h => BuildSystemPartitionPrefix(h.Id)).ToList();
            var existingIds = new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(r =>
                {
                    Parameter p = r.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
                    string val = p?.AsString();
                    return !string.IsNullOrEmpty(val) && prefixes.Any(pre => val.StartsWith(pre, StringComparison.Ordinal));
                })
                .Select(r => r.Id)
                .ToList();

            if (existingIds.Count > 0)
            {
                doc.Delete(existingIds);
                summary.DeletedOldRebars = existingIds.Count;
            }

            // 2. Tạo từng nhóm Rebar Set từ FlightPlans + System Groups
            int flightCounter = 0;
            foreach (var fp in sysPlan.FlightPlans)
            {
                flightCounter++;
                string partKey = BuildPartitionKey(
                    hostMap.TryGetValue(fp.HostElementIdValue, out var fh) ? fh.Id : fallbackHost.Id,
                    fp.FlightIndex > 0 ? fp.FlightIndex : flightCounter);

                foreach (var group in fp.Groups)
                {
                    Element targetHost = hostMap.TryGetValue(group.HostElementIdValue, out var h) ? h : fallbackHost;
                    CreateGroupRebar(doc, targetHost, partKey, group, mainType, topHatType, distType, stepType, stringerMainType, stringerStirrupType, activeView, summary);
                }
            }

            foreach (var group in sysPlan.LandingGroups.Concat(sysPlan.StringerGroups).Concat(sysPlan.ZigZagGroups).Concat(sysPlan.CurvedGroups))
            {
                Element targetHost = hostMap.TryGetValue(group.HostElementIdValue, out var h) ? h : fallbackHost;
                string partKey = $"{BuildSystemPartitionPrefix(targetHost.Id)}SYS";
                CreateGroupRebar(doc, targetHost, partKey, group, mainType, topHatType, distType, stepType, stringerMainType, stringerStirrupType, activeView, summary);
            }

            return summary;
        }

        private static void CreateGroupRebar(
            Document doc,
            Element host,
            string partitionKey,
            StairRebarGroupSpec group,
            RebarBarType mainType,
            RebarBarType topHatType,
            RebarBarType distType,
            RebarBarType stepType,
            RebarBarType stringerMainType,
            RebarBarType stringerStirrupType,
            View activeView,
            StairRebarBuildSummary summary)
        {
            RebarBarType barType = ResolveBarType(group.Role, mainType, topHatType, distType, stepType, stringerMainType, stringerStirrupType);
            if (barType == null) return;

            // Trường hợp A: Nhóm thanh biến thiên chiều dài / không gian 3D / đai rải rời -> CreateFreeForm
            if (group.VaryingCurveLoopsMm.Count > 0)
            {
                var loops = new List<CurveLoop>();
                foreach (var ptsMm in group.VaryingCurveLoopsMm)
                {
                    var curves = BuildCurves(ptsMm);
                    if (curves.Count == 0) continue;
                    var loop = new CurveLoop();
                    foreach (var c in curves) loop.Append(c);
                    loops.Add(loop);
                }

                if (loops.Count > 0 && TryCreateFreeForm(doc, barType, host, loops, partitionKey, group.Description ?? group.Role.ToString(), activeView, summary))
                    return;
            }

            // Trường hợp B: Rebar Set chuẩn từ Curves phẳng
            var baseCurves = BuildCurves(group.PointsMm);
            if (baseCurves.Count == 0) return;

            XYZ normal = new XYZ(group.DistributionNormal.X, group.DistributionNormal.Y, group.DistributionNormal.Z);
            if (normal.GetLength() >= 1e-6)
            {
                normal = normal.Normalize();
                try
                {
                    RebarStyle style = group.IsStirrup ? RebarStyle.StirrupTie : RebarStyle.Standard;
                    Rebar rebar = Rebar.CreateFromCurves(
                        doc,
                        style,
                        barType,
                        null,
                        null,
                        host,
                        normal,
                        baseCurves,
                        RebarHookOrientation.Left,
                        RebarHookOrientation.Left,
                        true,
                        true);

                    if (rebar != null)
                    {
                        ApplyMetadataAndLayout(rebar, partitionKey, group, activeView);
                        summary.CreatedRebarSets++;
                        return;
                    }
                }
                catch
                {
                    // Sẽ tự động fallback sang FreeForm bên dưới nếu đường thép phức tạp/3D không khớp Shape phẳng
                }
            }

            // Trường hợp C: Fallback sang FreeForm cho thanh nhiều khúc chữ Z / Zig-Zag
            var fallbackLoops = BuildExtrudedCurveLoops(baseCurves, normal, group);
            if (fallbackLoops.Count > 0)
            {
                if (!TryCreateFreeForm(doc, barType, host, fallbackLoops, partitionKey, group.Description ?? group.Role.ToString(), activeView, summary))
                    summary.Warnings.Add($"{group.Role}: Không thể dựng thép bằng cả CreateFromCurves lẫn CreateFreeForm.");
            }
        }

        private static bool TryCreateFreeForm(
            Document doc,
            RebarBarType barType,
            Element host,
            IList<CurveLoop> loops,
            string partitionKey,
            string description,
            View activeView,
            StairRebarBuildSummary summary)
        {
            try
            {
                Rebar bar = Rebar.CreateFreeForm(doc, barType, host, loops, out RebarFreeFormValidationResult validation);
                if (bar != null && validation == RebarFreeFormValidationResult.Success)
                {
                    ApplyMetadataOnly(bar, partitionKey, description, activeView);
                    summary.CreatedFreeFormSets++;
                    summary.CreatedRebarSets++;
                    return true;
                }
                if (bar != null) doc.Delete(bar.Id);
            }
            catch
            {
                // Thử tạo từng thanh riêng lẻ nếu gộp nhiều CurveLoop không đồng nhất bị Revit từ chối
            }

            int createdSingles = 0;
            foreach (var singleLoop in loops)
            {
                try
                {
                    Rebar bar = Rebar.CreateFreeForm(doc, barType, host, new List<CurveLoop> { singleLoop }, out RebarFreeFormValidationResult validation);
                    if (bar != null && validation == RebarFreeFormValidationResult.Success)
                    {
                        ApplyMetadataOnly(bar, partitionKey, description, activeView);
                        createdSingles++;
                    }
                    else if (bar != null)
                    {
                        doc.Delete(bar.Id);
                    }
                }
                catch
                {
                }
            }

            if (createdSingles > 0)
            {
                summary.CreatedFreeFormSets++;
                summary.CreatedRebarSets++;
                return true;
            }
            return false;
        }

        private static List<CurveLoop> BuildExtrudedCurveLoops(IList<Curve> baseCurves, XYZ normal, StairRebarGroupSpec group)
        {
            var loops = new List<CurveLoop>();
            int count = 1;
            double stepFt = 0;

            if (group.IsRebarSet && group.DistributionLengthMm > 10.0 && group.SpacingMm > 10.0 && normal.GetLength() > 0.5)
            {
                count = Math.Max(2, (int)Math.Floor(group.DistributionLengthMm / group.SpacingMm) + 1);
                stepFt = (group.DistributionLengthMm * MmToFt) / Math.Max(1, count - 1);
            }

            for (int i = 0; i < count; i++)
            {
                XYZ offset = normal.GetLength() > 0.5 ? normal * (i * stepFt) : XYZ.Zero;
                var tf = Transform.CreateTranslation(offset);
                var loop = new CurveLoop();
                foreach (var c in baseCurves)
                    loop.Append(c.CreateTransformed(tf));
                loops.Add(loop);
            }
            return loops;
        }

        private static void ApplyMetadataAndLayout(Rebar rebar, string partitionKey, StairRebarGroupSpec group, View activeView)
        {
            ApplyMetadataOnly(rebar, partitionKey, group.Description ?? group.Role.ToString(), activeView);

            if (group.IsRebarSet && group.DistributionLengthMm > 10.0 && group.SpacingMm > 10.0)
            {
                var accessor = rebar.GetShapeDrivenAccessor();
                accessor.SetLayoutAsMaximumSpacing(
                    group.SpacingMm * MmToFt,
                    group.DistributionLengthMm * MmToFt,
                    true,
                    true,
                    true);
            }
        }

        private static void ApplyMetadataOnly(Rebar rebar, string partitionKey, string description, View activeView)
        {
            Parameter partParam = rebar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
            if (partParam != null && !partParam.IsReadOnly)
                partParam.Set(partitionKey);

            Parameter commentsParam = rebar.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (commentsParam != null && !commentsParam.IsReadOnly)
                commentsParam.Set(description);

            if (activeView != null && (activeView is View3D || activeView is ViewSection))
            {
                try
                {
                    rebar.SetUnobscuredInView(activeView, true);
                }
                catch
                {
                }
            }
        }

        private static RebarBarType ResolveBarType(
            StairBarRole role,
            RebarBarType mainType,
            RebarBarType topHatType,
            RebarBarType distType,
            RebarBarType stepType,
            RebarBarType stringerMainType,
            RebarBarType stringerStirrupType)
        {
            switch (role)
            {
                case StairBarRole.BottomMainFlight:
                case StairBarRole.BottomMainStartLanding:
                case StairBarRole.BottomMainEndLanding:
                case StairBarRole.StarterDowelStart:
                case StairBarRole.LandingBottomTransverse:
                case StairBarRole.LandingBottomLongitudinal:
                case StairBarRole.ZigZagStepLoopBar:
                case StairBarRole.HelicalLongitudinalBottom:
                    return mainType;

                case StairBarRole.TopHatStart:
                case StairBarRole.TopHatEnd:
                case StairBarRole.TopFullFlight:
                case StairBarRole.LandingTopTransverse:
                case StairBarRole.LandingTopLongitudinal:
                case StairBarRole.SteppedStemVerticalU:
                case StairBarRole.HelicalLongitudinalTop:
                    return topHatType ?? mainType;

                case StairBarRole.DistBottomFlight:
                case StairBarRole.DistTopFlight:
                case StairBarRole.DistLandingStart:
                case StairBarRole.DistLandingEnd:
                case StairBarRole.SteppedStemDist:
                case StairBarRole.ZigZagCornerDistBar:
                case StairBarRole.HelicalTorsionStirrup:
                    return distType ?? mainType;

                case StairBarRole.StepNosing:
                    return stepType ?? distType;

                case StairBarRole.StringerBottomLongitudinal:
                case StairBarRole.StringerTopLongitudinal:
                    return stringerMainType ?? mainType;

                case StairBarRole.StringerStirrup:
                    return stringerStirrupType ?? distType ?? mainType;

                default:
                    return mainType;
            }
        }

        private static IList<Curve> BuildCurves(IReadOnlyList<Point3Mm> pointsMm)
        {
            var curves = new List<Curve>();
            if (pointsMm == null || pointsMm.Count < 2) return curves;

            var cleanPts = new List<XYZ>();
            foreach (var p in pointsMm)
            {
                XYZ pt = new XYZ(p.X * MmToFt, p.Y * MmToFt, p.Z * MmToFt);
                if (cleanPts.Count == 0 || cleanPts[cleanPts.Count - 1].DistanceTo(pt) > MinSegLenFt)
                    cleanPts.Add(pt);
            }

            // Kiểm tra vòng kín (đai kín)
            bool isClosed = pointsMm.Count >= 4 && pointsMm[0].DistanceTo(pointsMm[pointsMm.Count - 1]) < 5.0;

            for (int i = cleanPts.Count - 2; i >= 1; i--)
            {
                XYZ v1 = (cleanPts[i] - cleanPts[i - 1]).Normalize();
                XYZ v2 = (cleanPts[i + 1] - cleanPts[i]).Normalize();
                if (v1.DotProduct(v2) > 0.9995)
                    cleanPts.RemoveAt(i);
            }

            for (int i = 0; i < cleanPts.Count - 1; i++)
            {
                if (cleanPts[i].DistanceTo(cleanPts[i + 1]) > MinSegLenFt)
                    curves.Add(Line.CreateBound(cleanPts[i], cleanPts[i + 1]));
            }

            if (isClosed && cleanPts.Count >= 3 && cleanPts[cleanPts.Count - 1].DistanceTo(cleanPts[0]) > MinSegLenFt)
                curves.Add(Line.CreateBound(cleanPts[cleanPts.Count - 1], cleanPts[0]));

            return curves;
        }
    }
}

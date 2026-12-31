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
        public int DeletedOldRebars { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Dựng Rebar Set 3D thật trong Revit 2024 từ StairFlightRebarPlan,
    /// quản lý Partition theo (HostId, FlightIndex) để cập nhật lại không trùng lặp.
    /// </summary>
    public static class RevitStairRebarBuilder
    {
        private const double MmToFt = 1.0 / 304.8;

        public static string BuildPartitionKey(ElementId hostId, int flightIndex)
        {
            return $"KStruct_Stair_{hostId.Value}_F{flightIndex}";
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
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (host == null) throw new ArgumentNullException(nameof(host));
            if (plan == null) throw new ArgumentNullException(nameof(plan));

            var summary = new StairRebarBuildSummary();
            string partitionKey = BuildPartitionKey(host.Id, plan.FlightIndex);

            // 1. Xóa thép cũ cùng Partition (idempotent update)
            var existingIds = new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(r =>
                {
                    Parameter p = r.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
                    return p != null && string.Equals(p.AsString(), partitionKey, StringComparison.Ordinal);
                })
                .Select(r => r.Id)
                .ToList();

            if (existingIds.Count > 0)
            {
                doc.Delete(existingIds);
                summary.DeletedOldRebars = existingIds.Count;
            }

            // 2. Tạo từng nhóm Rebar Set
            foreach (var group in plan.Groups)
            {
                RebarBarType barType = ResolveBarType(group.Role, mainType, topHatType, distType, stepType);
                if (barType == null) continue;

                var curves = BuildCurves(group.PointsMm);
                if (curves.Count == 0) continue;

                XYZ normal = new XYZ(group.DistributionNormal.X, group.DistributionNormal.Y, group.DistributionNormal.Z);
                if (normal.GetLength() < 1e-6) continue;
                normal = normal.Normalize();

                try
                {
                    Rebar rebar = Rebar.CreateFromCurves(
                        doc,
                        RebarStyle.Standard,
                        barType,
                        null,
                        null,
                        host,
                        normal,
                        curves,
                        RebarHookOrientation.Left,
                        RebarHookOrientation.Left,
                        true,
                        true);

                    if (rebar == null) continue;

                    Parameter partParam = rebar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
                    if (partParam != null && !partParam.IsReadOnly)
                        partParam.Set(partitionKey);

                    Parameter commentsParam = rebar.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    if (commentsParam != null && !commentsParam.IsReadOnly)
                        commentsParam.Set(group.Description ?? group.Role.ToString());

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

                    if (activeView != null && (activeView is View3D || activeView is ViewSection))
                    {
                        try
                        {
                            rebar.SetUnobscuredInView(activeView, true);
                        }
                        catch
                        {
                            // Bỏ qua nếu view đang khóa template không cho override
                        }
                    }

                    summary.CreatedRebarSets++;
                }
                catch (Exception ex)
                {
                    summary.Warnings.Add($"{group.Role}: {ex.Message}");
                }
            }

            return summary;
        }

        private static RebarBarType ResolveBarType(
            StairBarRole role,
            RebarBarType mainType,
            RebarBarType topHatType,
            RebarBarType distType,
            RebarBarType stepType)
        {
            switch (role)
            {
                case StairBarRole.BottomMainFlight:
                case StairBarRole.BottomMainStartLanding:
                case StairBarRole.BottomMainEndLanding:
                    return mainType;

                case StairBarRole.TopHatStart:
                case StairBarRole.TopHatEnd:
                case StairBarRole.TopFullFlight:
                    return topHatType ?? mainType;

                case StairBarRole.DistBottomFlight:
                case StairBarRole.DistTopFlight:
                case StairBarRole.DistLandingStart:
                case StairBarRole.DistLandingEnd:
                case StairBarRole.DistVerticalRiser:
                case StairBarRole.StairBeamStirrup:
                    return distType ?? mainType;

                case StairBarRole.StepNosing:
                    return stepType ?? distType;

                default:
                    return mainType;
            }
        }

        private static IList<Curve> BuildCurves(IReadOnlyList<Point3Mm> pointsMm)
        {
            var curves = new List<Curve>();
            if (pointsMm == null || pointsMm.Count < 2) return curves;

            // Lọc các điểm trùng hoặc đồng phương liên tiếp để tránh lỗi Revit Rebar.CreateFromCurves
            var cleanPts = new List<XYZ>();
            foreach (var p in pointsMm)
            {
                XYZ pt = new XYZ(p.X * MmToFt, p.Y * MmToFt, p.Z * MmToFt);
                if (cleanPts.Count == 0 || cleanPts[cleanPts.Count - 1].DistanceTo(pt) > 0.0065)
                    cleanPts.Add(pt);
            }

            for (int i = cleanPts.Count - 2; i >= 1; i--)
            {
                XYZ v1 = (cleanPts[i] - cleanPts[i - 1]).Normalize();
                XYZ v2 = (cleanPts[i + 1] - cleanPts[i]).Normalize();
                if (v1.DotProduct(v2) > 0.9995) // thẳng hàng
                    cleanPts.RemoveAt(i);
            }

            for (int i = 0; i < cleanPts.Count - 1; i++)
            {
                if (cleanPts[i].DistanceTo(cleanPts[i + 1]) > 0.0065)
                    curves.Add(Line.CreateBound(cleanPts[i], cleanPts[i + 1]));
            }
            return curves;
        }
    }
}

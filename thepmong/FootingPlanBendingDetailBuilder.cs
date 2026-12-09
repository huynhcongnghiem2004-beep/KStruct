using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    /// <summary>
    /// Illustrates footing plan reinforcement using native Revit 2024 RebarBendingDetail elements
    /// live-linked to hosted Rebar sets. Hides 3D model Rebar only in the generated plan view.
    /// </summary>
    internal static class FootingPlanBendingDetailBuilder
    {
        internal const string Kind = "FootingPlanBendingDetail";
        internal const string DefaultTypeName = "KStruct - Bending Detail Móng";

        internal static IList<RebarBendingDetailType> AvailableTypes(Document doc) =>
            new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBendingDetailType))
                .Cast<RebarBendingDetailType>()
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

        internal static RebarBendingDetailType ResolveOrCreateType(Document doc, FootingDrawingProfile profile, IList<string> warnings)
        {
            IList<RebarBendingDetailType> types = AvailableTypes(doc);
            if (!string.IsNullOrWhiteSpace(profile.BendingDetailTypeUniqueId))
            {
                RebarBendingDetailType exact = types.FirstOrDefault(t => t.UniqueId == profile.BendingDetailTypeUniqueId);
                if (exact != null) return exact;
            }
            if (!string.IsNullOrWhiteSpace(profile.BendingDetailTypeName))
            {
                RebarBendingDetailType byName = types.FirstOrDefault(t =>
                    string.Equals(t.Name, profile.BendingDetailTypeName, StringComparison.OrdinalIgnoreCase));
                if (byName != null) return byName;
            }

            // Auto-resolve or create a dedicated KStruct Bending Detail Type (never mutates user types).
            RebarBendingDetailType kstructType = types.FirstOrDefault(t =>
                string.Equals(t.Name, DefaultTypeName, StringComparison.OrdinalIgnoreCase));
            if (kstructType == null)
            {
                kstructType = RebarBendingDetailType.Create(doc);
                try { kstructType.Name = DefaultTypeName; }
                catch (Exception ex) { warnings?.Add("Không đổi tên được Bending Detail Type mặc định: " + ex.Message); }
                try
                {
                    kstructType.SegmentLengthDimensionsEnabled = profile.BendingDetailShowSegmentLengths;
                    kstructType.AngularDimensionsEnabled = false;
                    kstructType.BendDiameterDimensionsEnabled = false;
                }
                catch (Exception ex)
                {
                    warnings?.Add("Không thiết lập được thuộc tính hiển thị kích thước cho Bending Detail Type: " + ex.Message);
                }
            }
            else if (string.IsNullOrWhiteSpace(profile.BendingDetailTypeUniqueId) &&
                     string.IsNullOrWhiteSpace(profile.BendingDetailTypeName))
            {
                try
                {
                    if (kstructType.SegmentLengthDimensionsEnabled != profile.BendingDetailShowSegmentLengths)
                        kstructType.SegmentLengthDimensionsEnabled = profile.BendingDetailShowSegmentLengths;
                }
                catch { /* Keep existing type settings if read-only */ }
            }

            return kstructType;
        }

        internal static void Refresh(Document doc, ViewPlan view, FamilyInstance footing,
            FootingDrawingProfile profile, bool top, IList<string> warnings)
        {
            if (!profile.UsePlanBendingDetails)
            {
                FootingDrawingDetailState.Clear(view, footing, Kind);
                return;
            }

            // Clear legacy 2D Detail Component if the view switched modes.
            FootingDrawingDetailState.Clear(view, footing, FootingPlanDetailComponentBuilder.Kind);

            RebarBendingDetailType detailType = ResolveOrCreateType(doc, profile, warnings);
            if (detailType == null)
                throw new InvalidOperationException("Không tìm thấy hoặc không tạo được RebarBendingDetailType trong project.");

            var rebarCat = new ElementId(BuiltInCategory.OST_Rebar);
            if (view.CanCategoryBeHidden(rebarCat) && view.GetCategoryHidden(rebarCat))
            {
                try { view.SetCategoryHidden(rebarCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang ẩn category Rebar; Bending Detail có thể không hiển thị."); }
            }
            var detailCompCat = new ElementId(BuiltInCategory.OST_DetailComponents);
            if (view.CanCategoryBeHidden(detailCompCat) && view.GetCategoryHidden(detailCompCat))
            {
                try { view.SetCategoryHidden(detailCompCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang ẩn Detail Items; Bending Detail có thể không hiển thị."); }
            }

            BoundingBoxXYZ hostBox = footing.get_BoundingBox(null);
            if (hostBox == null) throw new InvalidOperationException("Không đọc được hình học móng để đặt Bending Detail.");
            BoundingBoxXYZ local = FootingDrawingGeometry.LocalBounds(footing);
            Transform frame = local.Transform;
            XYZ center = frame.OfPoint((local.Min + local.Max) * 0.5);
            double spanX = Math.Max(1e-3, local.Max.X - local.Min.X);
            double spanY = Math.Max(1e-3, local.Max.Y - local.Min.Y);

            XYZ viewNormal = view.ViewDirection.Normalize();
            XYZ axisX = frame.BasisX - viewNormal * frame.BasisX.DotProduct(viewNormal);
            if (axisX.GetLength() < 1e-8)
                throw new InvalidOperationException("Không xác định được trục X móng trên mặt bằng.");
            axisX = axisX.Normalize();
            XYZ axisY = viewNormal.CrossProduct(axisX).Normalize();

            XYZ viewRight = view.RightDirection.Normalize();
            double hostPlanAngleRad = Math.Atan2(
                viewNormal.DotProduct(viewRight.CrossProduct(axisX)),
                Math.Max(-1.0, Math.Min(1.0, viewRight.DotProduct(axisX))));

            var allHosted = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(r => r.GetHostId() == footing.Id).OrderBy(r => r.Id.Value).ToList();

            var layerBars = allHosted
                .Where(r => FootingDrawingVisibility.IsPrincipalBarInLayer(r, hostBox, top))
                .ToList();
            if (layerBars.Count == 0)
            {
                layerBars = allHosted
                    .Where(r => FootingDrawingVisibility.InLayer(r, hostBox, top))
                    .ToList();
            }

            // Classify each bar as AlongX or AlongY in footing local frame.
            var alongX = new List<Rebar>();
            var alongY = new List<Rebar>();
            foreach (Rebar bar in layerBars)
            {
                if (IsBarAlongX(bar, axisX, axisY)) alongX.Add(bar);
                else alongY.Add(bar);
            }

            var activeIds = new HashSet<string>(layerBars.Select(b => b.UniqueId), StringComparer.Ordinal);
            var existingOwned = FootingDrawingDetailState.Annotations(view, footing, Kind).ToList();
            foreach (string staleSource in existingOwned
                .Select(FootingDrawingDetailState.SourceId)
                .Where(id => !string.IsNullOrWhiteSpace(id) && !activeIds.Contains(id))
                .Distinct(StringComparer.Ordinal).ToList())
            {
                FootingDrawingDetailState.Clear(view, footing, Kind, staleSource);
            }

            // Refresh existing owned list after stale cleanup.
            existingOwned = FootingDrawingDetailState.Annotations(view, footing, Kind).ToList();

            if (layerBars.Count == 0)
            {
                warnings?.Add(view.Name + ": không có nhóm thép chủ thuộc lớp " + (top ? "TOP" : "BOT") + " để tạo Bending Detail.");
            }
            else
            {
                // On Update, hosted rebars may already be hidden in this plan view from the previous run.
                // Temporarily unhide layer bars that need new Bending Details so Revit accepts their references cleanly.
                var existingSources = new HashSet<string>(
                    existingOwned.Where(RebarBendingDetail.IsBendingDetail)
                        .Select(FootingDrawingDetailState.SourceId)
                        .Where(s => !string.IsNullOrWhiteSpace(s)),
                    StringComparer.Ordinal);
                var needUnhide = layerBars
                    .Where(b => !existingSources.Contains(b.UniqueId) && b.IsHidden(view))
                    .Select(b => b.Id)
                    .ToList();
                if (needUnhide.Count > 0)
                {
                    view.UnhideElements(needUnhide);
                    doc.Regenerate();
                }

                PlaceDirectionGroup(doc, view, footing, detailType, top, alongX, true, center, axisX, axisY, viewNormal, spanX, spanY, hostPlanAngleRad, existingOwned, warnings);
                PlaceDirectionGroup(doc, view, footing, detailType, top, alongY, false, center, axisX, axisY, viewNormal, spanX, spanY, hostPlanAngleRad, existingOwned, warnings);
                doc.Regenerate();
            }

            // Hide 3D model Rebar hosted by this footing ONLY in this generated plan view.
            var newlyHidden = allHosted
                .Where(r => r.CanBeHidden(view) && !r.IsHidden(view))
                .Select(r => r.Id)
                .ToList();
            if (newlyHidden.Count > 0) view.HideElements(newlyHidden);
        }

        private static void PlaceDirectionGroup(
            Document doc, ViewPlan view, FamilyInstance footing, RebarBendingDetailType detailType, bool top,
            List<Rebar> bars, bool alongX, XYZ center, XYZ axisX, XYZ axisY, XYZ viewNormal,
            double spanX, double spanY, double hostPlanAngleRad,
            IList<Element> existingOwned, IList<string> warnings)
        {
            for (int i = 0; i < bars.Count; i++)
            {
                Rebar bar = bars[i];
                int rebarIndex = PickRepresentativeBarIndex(bar);
                if (rebarIndex < 0)
                {
                    warnings?.Add(view.Name + ": nhóm thép " + bar.Id.Value + " không có thanh hoạt động để tạo Bending Detail.");
                    continue;
                }

                FootingPlanBendingDetailLayout.Placement placement = FootingPlanBendingDetailLayout.Compute(
                    alongX, i, bars.Count, spanX, spanY, hostPlanAngleRad);
                XYZ rawPos = center + axisX * placement.LocalOffsetX + axisY * placement.LocalOffsetY;
                XYZ pos = rawPos - viewNormal * (rawPos - view.Origin).DotProduct(viewNormal);

                Element existing = existingOwned.FirstOrDefault(e =>
                    string.Equals(FootingDrawingDetailState.SourceId(e), bar.UniqueId, StringComparison.Ordinal) &&
                    RebarBendingDetail.IsBendingDetail(e));

                try
                {
                    if (existing != null)
                    {
                        RebarBendingDetail.SetPosition(existing, pos);
                        RebarBendingDetail.SetRotation(existing, placement.RotationRad);
                    }
                    else
                    {
                        FootingDrawingDetailState.Clear(view, footing, Kind, bar.UniqueId);
                        Element created = RebarBendingDetail.Create(doc, view.Id, bar.Id, rebarIndex, detailType, pos, placement.RotationRad);
                        if (created == null)
                            throw new InvalidOperationException("Revit trả về null khi tạo RebarBendingDetail.");
                        FootingDrawingDetailState.Mark(created, footing, view, Kind, bar.UniqueId, top ? "TOP" : "BOT");
                    }
                }
                catch (Exception ex)
                {
                    warnings?.Add(view.Name + " / thép " + bar.Id.Value + ": không tạo/cập nhật được Bending Detail — " + ex.Message);
                }
            }
        }

        private static int PickRepresentativeBarIndex(Rebar bar)
        {
            var active = Enumerable.Range(0, bar.NumberOfBarPositions)
                .Where(idx => bar.DoesBarExistAtPosition(idx))
                .ToList();
            if (active.Count == 0) return -1;
            return active[active.Count / 2];
        }

        private static bool IsBarAlongX(Rebar bar, XYZ axisX, XYZ axisY)
        {
            int idx = PickRepresentativeBarIndex(bar);
            if (idx < 0) return true;
            try
            {
                IList<Curve> curves = bar.GetTransformedCenterlineCurves(
                    false, false, false, MultiplanarOption.IncludeAllMultiplanarCurves, idx);
                double sumX = 0, sumY = 0;
                foreach (Curve c in curves)
                {
                    XYZ d = c.GetEndPoint(1) - c.GetEndPoint(0);
                    sumX += Math.Abs(d.DotProduct(axisX));
                    sumY += Math.Abs(d.DotProduct(axisY));
                }
                return sumX >= sumY;
            }
            catch
            {
                return true;
            }
        }
    }
}

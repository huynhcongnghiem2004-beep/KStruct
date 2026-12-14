using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    // Native Revit 2024 RebarBendingDetail workflow for Plan-Top and Plan-Bot views (including Detail Callouts):
    // hides 3D Rebars in the plan view, places representative X/Y RebarBendingDetail elements
    // inside the footing boundary, and places Structural Rebar Tags directly beside each Bending Detail.
    internal static class FootingPlanBendingDetailBuilder
    {
        internal const string Kind = "FootingPlanBendingDetail";
        internal const string TagKind = "FootingPlanBendingTag";
        internal const string DefaultTypeName = "KStruct - Bending Detail Móng";

        internal static IList<RebarBendingDetailType> AvailableTypes(Document doc) =>
            new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBendingDetailType))
                .Cast<RebarBendingDetailType>()
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

        internal static RebarBendingDetailType ResolveOrCreateType(Document doc, FootingDrawingProfile profile,
            IList<string> warnings, RebarBendingDetailType chosen = null)
        {
            if (chosen != null) return chosen;
            IList<RebarBendingDetailType> all = AvailableTypes(doc);
            if (!string.IsNullOrWhiteSpace(profile.BendingDetailTypeUniqueId))
            {
                RebarBendingDetailType byId = all.FirstOrDefault(x => x.UniqueId == profile.BendingDetailTypeUniqueId);
                if (byId != null) return byId;
            }
            if (!string.IsNullOrWhiteSpace(profile.BendingDetailTypeName))
            {
                RebarBendingDetailType byName = all.FirstOrDefault(x =>
                    string.Equals(x.Name, profile.BendingDetailTypeName, StringComparison.OrdinalIgnoreCase));
                if (byName != null) return byName;
            }

            RebarBendingDetailType kstructType = all.FirstOrDefault(t =>
                string.Equals(t.Name, DefaultTypeName, StringComparison.OrdinalIgnoreCase));
            if (kstructType == null && all.Count > 0 && !profile.BendingDetailShowSegmentLengths)
            {
                return all[0];
            }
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
                    kstructType.RepresentaionOf3DShapes = BendingDetailFor3DShapesOptions.PlanView;
                    kstructType.SegmentsRepresentation = BendingDetailSegmentsRepresentation.Unfold;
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
                catch { }
            }
            return kstructType;
        }

        private static ElementType ResolveRebarTagType(Document doc, FootingDrawingProfile profile, ElementType chosen)
        {
            if (chosen != null && !(chosen is MultiReferenceAnnotationType)) return chosen;
            var all = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags)
                .WhereElementIsElementType().Cast<ElementType>()
                .OrderBy(t => t.FamilyName).ThenBy(t => t.Name).ToList();
            if (!string.IsNullOrWhiteSpace(profile.RebarTagType))
            {
                var match = all.FirstOrDefault(t => t.Name == profile.RebarTagType &&
                    (string.IsNullOrWhiteSpace(profile.RebarTagFamily) || t.FamilyName == profile.RebarTagFamily));
                if (match != null) return match;
            }
            return all.FirstOrDefault(t =>
                ((t.FamilyName ?? "") + " " + (t.Name ?? "")).IndexOf("RT_MID", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? all.FirstOrDefault();
        }

        internal static void ClearAll(View view, FamilyInstance footing)
        {
            FootingDrawingDetailState.Clear(view, footing, Kind);
            FootingDrawingDetailState.Clear(view, footing, TagKind);
        }

        internal static void Refresh(Document doc, View view, FamilyInstance footing, FootingDrawingProfile profile,
            bool top, IList<string> warnings, RebarBendingDetailType chosenBendingType = null,
            ElementType chosenRebarTag = null)
        {
            if (!profile.UsePlanBendingDetails)
            {
                ClearAll(view, footing);
                return;
            }

            // Clean up annotations from other plan modes so modes never mix.
            FootingDrawingDetailState.Clear(view, footing, FootingPlanDetailComponentBuilder.Kind);
            FootingDrawingDetailState.Clear(view, footing, FootingPlanRebarAnnotationBuilder.Kind);
            FootingDrawingDetailState.Clear(view, footing, "RebarMultiTag");
            FootingDrawingDetailState.Clear(view, footing, "RebarIndependentTag");
            ClearAll(view, footing);

            EnsureCategoryVisible(view, BuiltInCategory.OST_RebarBendingDetails, "Rebar Bending Details", warnings);
            EnsureCategoryVisible(view, BuiltInCategory.OST_RebarTags, "Structural Rebar Tags", warnings);

            BoundingBoxXYZ hostBox = footing.get_BoundingBox(null);
            if (hostBox == null) throw new InvalidOperationException("Không đọc được phạm vi hình học móng.");

            var allHostBars = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(r => r.GetHostId() == footing.Id).OrderBy(r => r.Id.Value).ToList();

            var layerBars = allHostBars.Where(r => FootingDrawingVisibility.IsPrincipalBarInLayer(r, hostBox, top)).ToList();
            if (layerBars.Count == 0)
            {
                layerBars = allHostBars.Where(r => FootingDrawingVisibility.InLayer(r, hostBox, top) && HasHorizontalRun(r))
                    .ToList();
            }

            if (layerBars.Count == 0)
            {
                HideAllHostRebars(view, allHostBars);
                warnings.Add(view.Name + ": không có Rebar lớp " + (top ? "TOP" : "BOT") + " để tạo Bending Detail.");
                return;
            }

            // Temporarily ensure selected layer bars are unhidden while creating Bending Details, then hide all 3D bars.
            EnsureCategoryVisible(view, BuiltInCategory.OST_Rebar, "Structural Rebar", warnings);
            var hiddenLayerIds = layerBars.Where(r => r.IsHidden(view)).Select(r => r.Id).ToList();
            if (hiddenLayerIds.Count > 0) view.UnhideElements(hiddenLayerIds);
            doc.Regenerate();

            RebarBendingDetailType bdType = ResolveOrCreateType(doc, profile, warnings, chosenBendingType);
            if (chosenBendingType != null)
            {
                profile.BendingDetailTypeName = bdType.Name;
                profile.BendingDetailTypeUniqueId = bdType.UniqueId;
            }

            BoundingBoxXYZ local = FootingDrawingGeometry.LocalBounds(footing);
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ axisA = ProjectVector(view, local.Transform.BasisX);
            XYZ axisB = ProjectVector(view, local.Transform.BasisY);
            if (axisA.GetLength() < 1e-8 || axisB.GetLength() < 1e-8)
            {
                axisA = right;
                axisB = up;
            }
            else
            {
                axisA = axisA.Normalize();
                axisB = axisB.Normalize();
            }

            // Choose uAxis pointing generally Right on the sheet, and vAxis pointing generally Up on the sheet.
            XYZ uAxis, vAxis;
            if (Math.Abs(axisA.DotProduct(right)) >= Math.Abs(axisB.DotProduct(right)))
            {
                uAxis = axisA.DotProduct(right) >= 0 ? axisA : -axisA;
                vAxis = axisB.DotProduct(up) >= 0 ? axisB : -axisB;
            }
            else
            {
                uAxis = axisB.DotProduct(right) >= 0 ? axisB : -axisB;
                vAxis = axisA.DotProduct(up) >= 0 ? axisA : -axisA;
            }

            List<XYZ> rect = FootingDrawingGeometry.Rectangle(footing, 0).Select(p => Project(view, p)).ToList();
            double minU = rect.Min(p => p.DotProduct(uAxis)), maxU = rect.Max(p => p.DotProduct(uAxis));
            double minV = rect.Min(p => p.DotProduct(vAxis)), maxV = rect.Max(p => p.DotProduct(vAxis));
            double centerU = (minU + maxU) * 0.5, centerV = (minV + maxV) * 0.5;
            double halfU = (maxU - minU) * 0.5, halfV = (maxV - minV) * 0.5;
            XYZ footCenter = Project(view, view.Origin +
                uAxis * (centerU - view.Origin.DotProduct(uAxis)) +
                vAxis * (centerV - view.Origin.DotProduct(vAxis)));

            double coverMm = profile.PlanDetailCoverMm > 0 ? profile.PlanDetailCoverMm : 50.0;
            try
            {
                var resolved = FootingPlanCoverResolver.Read(doc, footing, profile, top, new List<string>());
                if (resolved.Item1 > 0) coverMm = resolved.Item1;
            }
            catch { }
            double insetFt = Math.Min(UnitUtils.ConvertToInternalUnits(Math.Max(35.0, coverMm), UnitTypeId.Millimeters),
                Math.Min(halfU, halfV) * 0.25);
            double stepFt = UnitUtils.ConvertToInternalUnits(6.5 * view.Scale, UnitTypeId.Millimeters);

            var placedDetails = new List<PlacedBendingInfo>();
            int uBarIndex = 0, vBarIndex = 0;

            foreach (Rebar bar in layerBars)
            {
                XYZ barDir = PrimaryHorizontalDirection(view, bar, uAxis);
                bool alongU = Math.Abs(barDir.DotProduct(uAxis)) >= Math.Abs(barDir.DotProduct(vAxis));
                int slot = alongU ? uBarIndex++ : vBarIndex++;

                Element bd = CreateBendingDetail(doc, view, bar, bdType, footCenter, warnings);
                if (bd == null) continue;
                doc.Regenerate();

                PositionAndOrientBendingDetail(doc, view, bd, footCenter, uAxis, vAxis, halfU, halfV, insetFt, stepFt, alongU, slot);
                FootingDrawingDetailState.Mark(bd, footing, view, Kind, bar.UniqueId, top ? "TOP" : "BOT");
                placedDetails.Add(new PlacedBendingInfo { Bar = bar, BendingDetail = bd, AlongU = alongU, Slot = slot });
            }

            // Hide all 3D Rebars of this footing in the plan view so only the 2D Bending Details remain visible.
            HideAllHostRebars(view, allHostBars);
            doc.Regenerate();

            var visibleElements = new HashSet<ElementId>(new FilteredElementCollector(doc, view.Id).ToElementIds());
            foreach (PlacedBendingInfo item in placedDetails)
            {
                if (!visibleElements.Contains(item.BendingDetail.Id))
                {
                    warnings.Add(view.Name + ": Bending Detail (" + item.BendingDetail.Id.Value +
                        ") đã đặt nhưng chưa hiển thị; kiểm tra View Template / category Rebar Bending Details.");
                }
            }

            // Place Structural Rebar Tags right beside each Bending Detail (falling back to TextNote only if project has no Rebar Tag family).
            bool pileCap = FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode,
                FootingDrawingBuilder.IsPileCapForPolicy(footing));
            if (!FootingDrawingLayerPolicy.CreateNote(profile.CreateTags, profile.AnnotateTop,
                profile.AnnotateBot, top, pileCap))
                return;

            ElementType tagType = ResolveRebarTagType(doc, profile, chosenRebarTag);
            if (tagType == null)
            {
                warnings.Add(view.Name + ": chưa có Family Structural Rebar Tag trong project; dùng TextNote dự phòng.");
                FootingPlanRebarAnnotationBuilder.Refresh(doc, view, footing, top, profile, warnings);
                return;
            }
            profile.RebarTagFamily = tagType.FamilyName;
            profile.RebarTagType = tagType.Name;

            double tagGapFt = UnitUtils.ConvertToInternalUnits(3.2 * view.Scale, UnitTypeId.Millimeters);
            foreach (PlacedBendingInfo item in placedDetails)
            {
                PlaceTagNextToBendingDetail(doc, view, footing, item, tagType, footCenter, uAxis, vAxis, halfU, halfV, tagGapFt, warnings);
            }
        }

        private sealed class PlacedBendingInfo
        {
            internal Rebar Bar;
            internal Element BendingDetail;
            internal bool AlongU;
            internal int Slot;
        }

        private static Element CreateBendingDetail(Document doc, View view, Rebar bar,
            RebarBendingDetailType bdType, XYZ initialPosition, IList<string> warnings)
        {
            var active = Enumerable.Range(0, bar.NumberOfBarPositions)
                .Where(i => bar.DoesBarExistAtPosition(i)).ToList();
            var candidateKeys = new List<int>();
            if (active.Count > 0) candidateKeys.Add(active[active.Count / 2]);
            if (!candidateKeys.Contains(0)) candidateKeys.Add(0);
            if (active.Count > 0 && !candidateKeys.Contains(active[0])) candidateKeys.Add(active[0]);

            Exception lastError = null;
            foreach (int key in candidateKeys)
            {
                using (var sub = new SubTransaction(doc))
                {
                    sub.Start();
                    try
                    {
                        Element created = RebarBendingDetail.Create(doc, view.Id, bar.Id, key, bdType, initialPosition, 0.0);
                        if (created != null && sub.Commit() == TransactionStatus.Committed)
                            return created;
                        if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    }
                }
            }
            warnings.Add(view.Name + " / thép " + bar.Id.Value + ": không tạo được Bending Detail (" +
                (lastError?.Message ?? "Revit từ chối") + ").");
            return null;
        }

        private static void PositionAndOrientBendingDetail(Document doc, View view, Element bd,
            XYZ footCenter, XYZ uAxis, XYZ vAxis, double halfU, double halfV, double insetFt,
            double stepFt, bool alongU, int slot)
        {
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ targetDir = alongU ? uAxis : vAxis;
            XYZ perpDir = alongU ? vAxis : uAxis;
            double angle = Math.Atan2(targetDir.DotProduct(up), targetDir.DotProduct(right));

            RebarBendingDetail.SetRotation(bd, angle);
            doc.Regenerate();

            if (TryGetRelativeSpan(bd, view, footCenter, targetDir, out double minAlong, out double maxAlong) &&
                TryGetRelativeSpan(bd, view, footCenter, perpDir, out double minPerp, out double maxPerp))
            {
                if ((maxPerp - minPerp) > (maxAlong - minAlong) * 1.05)
                {
                    angle += Math.PI * 0.5;
                    RebarBendingDetail.SetRotation(bd, angle);
                    doc.Regenerate();
                }
            }

            // Point U-hooks inward into the footing: +vAxis for bottom U-bars, -uAxis for right V-bars.
            XYZ inward = alongU ? vAxis : -uAxis;
            XYZ currentOrigin = Project(view, RebarBendingDetail.GetPosition(bd));
            if (TryGetRelativeSpan(bd, view, currentOrigin, inward, out double relMinIn, out double relMaxIn))
            {
                double tolFt = UnitUtils.ConvertToInternalUnits(5.0, UnitTypeId.Millimeters);
                if ((-relMinIn) > relMaxIn + tolFt)
                {
                    angle += Math.PI;
                    RebarBendingDetail.SetRotation(bd, angle);
                    doc.Regenerate();
                }
            }

            if (TryGetRelativeSpan(bd, view, footCenter, uAxis, out double bdMinU, out double bdMaxU) &&
                TryGetRelativeSpan(bd, view, footCenter, vAxis, out double bdMinV, out double bdMaxV))
            {
                double deltaU, deltaV;
                if (alongU)
                {
                    deltaU = -0.5 * (bdMinU + bdMaxU);
                    deltaV = (-halfV + insetFt + slot * stepFt) - bdMinV;
                }
                else
                {
                    deltaU = (halfU - insetFt - slot * stepFt) - bdMaxU;
                    deltaV = -0.5 * (bdMinV + bdMaxV);
                }
                XYZ pos = RebarBendingDetail.GetPosition(bd);
                RebarBendingDetail.SetPosition(bd, Project(view, pos + uAxis * deltaU + vAxis * deltaV));
                doc.Regenerate();
            }
        }

        private static void PlaceTagNextToBendingDetail(Document doc, View view, FamilyInstance footing,
            PlacedBendingInfo item, ElementType tagType, XYZ footCenter, XYZ uAxis, XYZ vAxis,
            double halfU, double halfV, double tagGapFt, IList<string> warnings)
        {
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();

            double anchorU = 0, anchorV = 0;
            double headU = 0, headV = -tagGapFt;
            if (TryGetRelativeSpan(item.BendingDetail, view, footCenter, uAxis, out double bdMinU, out double bdMaxU) &&
                TryGetRelativeSpan(item.BendingDetail, view, footCenter, vAxis, out double bdMinV, out double bdMaxV))
            {
                if (item.AlongU)
                {
                    double shiftLeft = Math.Min(halfU * 0.22, UnitUtils.ConvertToInternalUnits(8.0 * view.Scale, UnitTypeId.Millimeters));
                    anchorU = 0.5 * (bdMinU + bdMaxU) - shiftLeft;
                    anchorV = bdMinV;
                    headU = anchorU;
                    headV = anchorV - tagGapFt;
                }
                else
                {
                    anchorU = bdMaxU;
                    anchorV = 0.5 * (bdMinV + bdMaxV);
                    headU = anchorU + tagGapFt;
                    headV = anchorV;
                }
            }

            XYZ anchor = Project(view, footCenter + uAxis * anchorU + vAxis * anchorV);
            XYZ head = Project(view, footCenter + uAxis * headU + vAxis * headV);
            TagOrientation orientation = item.AlongU
                ? (Math.Abs(uAxis.DotProduct(right)) >= Math.Abs(uAxis.DotProduct(up)) ? TagOrientation.Horizontal : TagOrientation.Vertical)
                : (Math.Abs(vAxis.DotProduct(up)) >= Math.Abs(vAxis.DotProduct(right)) ? TagOrientation.Vertical : TagOrientation.Horizontal);

            var candidates = new List<Reference>();
            try { candidates.Add(new Reference(item.BendingDetail)); } catch { }
            try
            {
                Reference hostRef = RebarBendingDetail.GetHost(item.BendingDetail);
                if (hostRef != null) candidates.Add(hostRef);
            }
            catch { }
            candidates.Add(new Reference(item.Bar));

            Exception lastError = null;
            foreach (Reference candidate in candidates)
            {
                using (var sub = new SubTransaction(doc))
                {
                    sub.Start();
                    try
                    {
                        // Match Mr Khoa reference plan views: leaderless tag aligned parallel to the bar right beside the detail.
                        IndependentTag tag = IndependentTag.Create(doc, tagType.Id, view.Id, candidate, false, orientation, head);
                        if (tag == null) throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
                        tag.TagHeadPosition = head;
                        doc.Regenerate();
                        var visibleTags = new FilteredElementCollector(doc, view.Id)
                            .OfCategory(BuiltInCategory.OST_RebarTags).ToElementIds();
                        if (!visibleTags.Contains(tag.Id))
                        {
                            sub.RollBack();
                            continue;
                        }
                        FootingDrawingDetailState.Mark(tag, footing, view, TagKind, item.Bar.UniqueId);
                        if (sub.Commit() == TransactionStatus.Committed) return;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                    }
                }
            }
            warnings.Add(view.Name + " / thép " + item.Bar.Id.Value +
                ": chưa gắn được Rebar Tag kế bên Bending Detail (" + (lastError?.Message ?? "kiểm tra family tag") + ").");
        }

        private static bool TryGetRelativeSpan(Element element, View view, XYZ origin, XYZ axis,
            out double min, out double max)
        {
            min = 0; max = 0;
            BoundingBoxXYZ box = element.get_BoundingBox(view);
            if (box == null) return false;
            Transform t = box.Transform ?? Transform.Identity;
            var values = new List<double>(8);
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                    {
                        XYZ world = t.OfPoint(new XYZ(
                            x == 0 ? box.Min.X : box.Max.X,
                            y == 0 ? box.Min.Y : box.Max.Y,
                            z == 0 ? box.Min.Z : box.Max.Z));
                        XYZ projected = Project(view, world);
                        values.Add((projected - origin).DotProduct(axis));
                    }
            min = values.Min();
            max = values.Max();
            return true;
        }

        private static void HideAllHostRebars(View view, IList<Rebar> bars)
        {
            var toHide = bars.Where(r => !r.IsHidden(view) && r.CanBeHidden(view)).Select(r => r.Id).ToList();
            if (toHide.Count > 0) view.HideElements(toHide);
        }

        private static void EnsureCategoryVisible(View view, BuiltInCategory bic, string label, IList<string> warnings)
        {
            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": View Template đang khóa ẩn Annotation Categories."); }
            }
            ElementId catId = new ElementId(bic);
            if (view.CanCategoryBeHidden(catId) && view.GetCategoryHidden(catId))
            {
                try { view.SetCategoryHidden(catId, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": View Template đang khóa ẩn category " + label + "."); }
            }
        }

        private static bool HasHorizontalRun(Rebar bar)
        {
            try
            {
                int pos = Enumerable.Range(0, bar.NumberOfBarPositions)
                    .Where(i => bar.DoesBarExistAtPosition(i)).DefaultIfEmpty(-1).First();
                if (pos < 0) return false;
                double horiz = 0, total = 0;
                foreach (Curve c in bar.GetTransformedCenterlineCurves(false, false, true,
                    MultiplanarOption.IncludeAllMultiplanarCurves, pos))
                {
                    var pts = c.Tessellate();
                    for (int i = 1; i < pts.Count; i++)
                    {
                        XYZ d = pts[i] - pts[i - 1];
                        total += d.GetLength();
                        horiz += Math.Sqrt(d.X * d.X + d.Y * d.Y);
                    }
                }
                return total > 1e-8 && horiz / total >= 0.45;
            }
            catch { return false; }
        }

        private static XYZ PrimaryHorizontalDirection(View view, Rebar bar, XYZ fallback)
        {
            try
            {
                int pos = Enumerable.Range(0, bar.NumberOfBarPositions)
                    .Where(i => bar.DoesBarExistAtPosition(i)).DefaultIfEmpty(-1).First();
                if (pos < 0) return fallback;
                XYZ longest = XYZ.Zero;
                foreach (Curve c in bar.GetTransformedCenterlineCurves(false, false, true,
                    MultiplanarOption.IncludeAllMultiplanarCurves, pos))
                {
                    var pts = c.Tessellate();
                    for (int i = 1; i < pts.Count; i++)
                    {
                        XYZ d = pts[i] - pts[i - 1];
                        if (Math.Abs(d.Z) > Math.Sqrt(d.X * d.X + d.Y * d.Y) * 0.25) continue;
                        XYZ p = ProjectVector(view, d);
                        if (p.GetLength() > longest.GetLength()) longest = p;
                    }
                }
                return longest.GetLength() > 1e-7 ? longest.Normalize() : fallback;
            }
            catch { return fallback; }
        }

        private static XYZ Project(View view, XYZ point) =>
            point - view.ViewDirection * (point - view.Origin).DotProduct(view.ViewDirection);

        private static XYZ ProjectVector(View view, XYZ vector) =>
            vector - view.ViewDirection * vector.DotProduct(view.ViewDirection);
    }
}

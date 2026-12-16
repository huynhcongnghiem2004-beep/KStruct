using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    /// <summary>
    /// Quy cách chuẩn cho mặt cắt móng (MẶT CẮT A-A / B-B):
    /// 1) Rebar Tag chữ L vuông góc 90 độ, mũi tên bắt chính xác vào tim thanh thép thực tế,
    ///    đầu tag căn thẳng 1 cột bên mép phải đài móng (mặc định ưu tiên @BSA3-RT_MID : A3_P_RT_DK&KC_MID).
    /// 2) Ký hiệu cao độ đỉnh móng và đáy móng ở mép trái (@BS-KH Cao do nhieu tang_A3_A4).
    /// </summary>
    internal static class FootingSectionOrthoAnnotations
    {
        private const string RebarTagKind = "SectionOrthoRebarTag";
        private const string ElevationKind = "SectionElevationSymbol";
        private const string PreferredTagFamily = "@BSA3-RT_MID";
        private const string PreferredTagType = "A3_P_RT_DK&KC_MID";

        internal static bool TryRefreshSectionTags(
            Document doc,
            FamilyInstance footing,
            View view,
            FootingDrawingProfile profile,
            ElementType chosenRebarTag,
            IList<string> warnings)
        {
            if (doc == null || footing == null || !(view is ViewSection) || profile == null)
                return false;

            if (!profile.CreateTags)
            {
                FootingDrawingDetailState.Clear(view, footing, RebarTagKind);
                FootingDrawingDetailState.Clear(view, footing, "RebarIndependentTag");
                FootingDrawingDetailState.Clear(view, footing, "RebarMultiTag");
                return true;
            }

            FamilySymbol tagSymbol = ResolveSectionTagSymbol(doc, profile, chosenRebarTag);
            if (tagSymbol == null)
                return false;

            if (!tagSymbol.IsActive)
                tagSymbol.Activate();

            FootingDrawingDetailState.Clear(view, footing, RebarTagKind);
            FootingDrawingDetailState.Clear(view, footing, "RebarIndependentTag");
            FootingDrawingDetailState.Clear(view, footing, "RebarMultiTag");

            EnsureAnnotationVisibility(view, warnings);
            doc.Regenerate();

            var bars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Rebar))
                .Cast<Rebar>()
                .Where(bar => bar.GetHostId() == footing.Id && !bar.IsHidden(view) && !IsColumnStarterBar(bar))
                .OrderBy(bar => bar.Id.Value)
                .ToList();

            if (bars.Count == 0)
                return true;

            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ normal = view.ViewDirection.Normalize();
            XYZ origin = view.Origin;

            ResolveCapExtents(footing, view, right, out double capLeftR, out double capRightR, out double capBotZ, out double capTopZ);
            double capMidZ = (capBotZ + capTopZ) * 0.5;
            double capH = Math.Max(Ft(200), capTopZ - capBotZ);

            var topBars = new List<BarAnchorInfo>();
            var midBars = new List<BarAnchorInfo>();
            var botHorizBars = new List<BarAnchorInfo>();
            var botDotBars = new List<BarAnchorInfo>();

            foreach (Rebar bar in bars)
            {
                BarAnchorInfo info = ExtractBarInfo(bar, view, origin, right, up, normal);
                if (info == null) continue;

                double z = info.CenterZ;
                if (z >= capMidZ + capH * 0.15)
                    topBars.Add(info);
                else if (z <= capMidZ - capH * 0.15)
                {
                    if (info.IsDot) botDotBars.Add(info);
                    else botHorizBars.Add(info);
                }
                else
                    midBars.Add(info);
            }

            // Head column neatly aligned on the right side (14.5 mm on paper outside footing right edge, matching sample standard)
            double scale = Math.Max(1, view.Scale);
            double headR = capRightR + Ft(14.5 * scale);
            double stepZ = Ft(5.0 * scale); // ~5 mm vertical spacing on paper (125 mm at 1:25)

            var planned = new List<PlannedOrthoTag>();

            // 1. Top bars: vertical stems UP above footing top -> 90 deg right
            topBars = topBars.OrderByDescending(b => b.CenterZ).ToList();
            for (int i = 0; i < topBars.Count; i++)
            {
                double frac = topBars.Count == 1 ? 0.80 : (0.72 + i * (0.16 / Math.Max(1, topBars.Count - 1)));
                XYZ anchor = PickBarPoint(topBars[i], frac);
                double targetZ = capTopZ + Ft(4.2 * scale) + (topBars.Count - 1 - i) * stepZ;
                planned.Add(new PlannedOrthoTag { Bar = topBars[i].Bar, Anchor = anchor, TargetZ = targetZ });
            }

            // 2. Middle ring stirrups: 90 deg right at mid-height
            midBars = midBars.OrderByDescending(b => b.CenterZ).ToList();
            for (int i = 0; i < midBars.Count; i++)
            {
                XYZ anchor = PickBarPoint(midBars[i], 0.85);
                double targetZ = capMidZ + Ft(1.6 * scale) - i * stepZ;
                planned.Add(new PlannedOrthoTag { Bar = midBars[i].Bar, Anchor = anchor, TargetZ = targetZ });
            }

            // 3. Bottom horizontal bars: short vertical stem UP inside footing -> 90 deg right
            botHorizBars = botHorizBars.OrderByDescending(b => b.CenterZ).ToList();
            for (int i = 0; i < botHorizBars.Count; i++)
            {
                double frac = 0.88 - i * 0.08;
                XYZ anchor = PickBarPoint(botHorizBars[i], Math.Max(0.55, frac));
                double targetZ = capBotZ + Ft(5.8 * scale) + i * stepZ;
                planned.Add(new PlannedOrthoTag { Bar = botHorizBars[i].Bar, Anchor = anchor, TargetZ = targetZ });
            }

            // 4. Bottom dot bars: vertical stem DOWN below footing & blinding -> 90 deg right
            botDotBars = botDotBars.OrderByDescending(b => b.CenterZ).ToList();
            for (int i = 0; i < botDotBars.Count; i++)
            {
                double frac = 0.78 - i * 0.10;
                XYZ anchor = PickBarPoint(botDotBars[i], Math.Max(0.50, frac));
                double targetZ = capBotZ - Ft(7.6 * scale) - i * stepZ;
                planned.Add(new PlannedOrthoTag { Bar = botDotBars[i].Bar, Anchor = anchor, TargetZ = targetZ });
            }

            ResolveTagHeadCollisions(planned, stepZ);

            foreach (PlannedOrthoTag item in planned)
                PlaceOrthoTag(doc, view, footing, tagSymbol, item.Bar, item.Anchor, headR, item.TargetZ, right, up, warnings);

            return true;
        }

        internal static void RefreshSectionElevations(
            Document doc,
            FamilyInstance footing,
            View view,
            IList<string> warnings,
            FootingDrawingProfile profile = null)
        {
            if (doc == null || footing == null || !(view is ViewSection))
                return;

            FootingDrawingDetailState.Clear(view, footing, ElevationKind);

            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ normal = view.ViewDirection.Normalize();
            XYZ origin = view.Origin;

            ResolveCapExtents(footing, view, right, out double capLeftR, out double capRightR, out double capBotZ, out double capTopZ);

            BoundingBoxXYZ fbb = footing.get_BoundingBox(view) ?? footing.get_BoundingBox(null);
            if (fbb == null) return;

            XYZ mid = ProjectToView((fbb.Min + fbb.Max) * 0.5, origin, normal);
            double curR = mid.DotProduct(right);
            double curZ = mid.DotProduct(up);
            double scale = Math.Max(1, view.Scale);
            double dimOffMm = profile != null ? Math.Max(1.0, profile.DimensionOffsetPaperMm) : 8.0;
            double dimGapMm = profile != null ? Math.Max(1.0, profile.DimensionGapPaperMm) : 6.5;
            double outerPaperMm = dimOffMm + dimGapMm + 4.0; // 4 mm paper past outermost vertical dim

            // 1. Preferred sample standard: native Spot Elevation ('Floor Plan') on footing top & bottom horizontal faces.
            if (TryPlaceSpotElevations(doc, footing, view, right, up, capLeftR, capRightR, capBotZ, capTopZ, scale, outerPaperMm, warnings))
                return;

            // 2. Fallback: Generic Annotation elevation symbol (@BS-KH Cao do nhieu tang_A3_A4)
            FamilySymbol sym = ResolveElevationSymbol(doc);
            if (sym == null)
                return;

            if (!sym.IsActive)
                sym.Activate();

            EnsureGenericAnnotationVisibility(view, warnings);

            double placeR = capLeftR - Ft(12.0 * scale); // ~12 mm left of footing edge on paper (300 mm at 1:25)

            PlaceElevationSymbol(doc, view, footing, sym, mid + right * (placeR - curR) + up * (capTopZ - curZ), capTopZ, "Top", warnings);
            PlaceElevationSymbol(doc, view, footing, sym, mid + right * (placeR - curR) + up * (capBotZ - curZ), capBotZ, "Bottom", warnings);
        }

        private static bool TryPlaceSpotElevations(
            Document doc,
            FamilyInstance footing,
            View view,
            XYZ right,
            XYZ up,
            double capLeftR,
            double capRightR,
            double capBotZ,
            double capTopZ,
            double scale,
            double outerPaperMm,
            IList<string> warnings)
        {
            SpotDimensionType spotType = ResolveSpotElevationType(doc);
            if (spotType == null) return false;

            EnsureSpotElevationVisibility(view, warnings);

            var horizFaces = new List<Tuple<Reference, XYZ>>();
            CollectHorizontalFaces(footing.get_Geometry(new Options { ComputeReferences = true, View = view }), Transform.Identity, horizFaces);
            if (horizFaces.Count == 0)
                CollectHorizontalFaces(footing.get_Geometry(new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine }), Transform.Identity, horizFaces);
            if (horizFaces.Count == 0) return false;

            double zTol = Ft(25.0);
            Tuple<Reference, XYZ> topFace = horizFaces
                .Where(f => Math.Abs(f.Item2.Z - capTopZ) <= zTol)
                .OrderBy(f => Math.Abs(f.Item2.Z - capTopZ))
                .FirstOrDefault()
                ?? horizFaces.OrderByDescending(f => f.Item2.Z).FirstOrDefault();
            Tuple<Reference, XYZ> botFace = horizFaces
                .Where(f => Math.Abs(f.Item2.Z - capBotZ) <= zTol)
                .OrderBy(f => Math.Abs(f.Item2.Z - capBotZ))
                .FirstOrDefault()
                ?? horizFaces.OrderBy(f => f.Item2.Z).FirstOrDefault();

            int placedCount = 0;
            // Anchor safely inside the concrete cap face (past any 100 mm blinding overhang) so Revit accepts the reference,
            // then pull the straight horizontal leader LEFT to 4 mm (paper) past the outermost vertical dimension line.
            double capSpan = Math.Max(Ft(100.0), capRightR - capLeftR);
            double anchorR = capLeftR + Math.Min(Ft(160.0), capSpan * 0.25);
            double endR = capLeftR - Ft(outerPaperMm * scale);
            XYZ viewOrigin = view.Origin;
            XYZ viewNormal = view.ViewDirection.Normalize();

            if (topFace != null && TryCreateSingleSpotElevation(doc, footing, view, spotType, topFace.Item1,
                ProjectToView(topFace.Item2, viewOrigin, viewNormal), anchorR, endR, capTopZ, right, up, "SpotTop", warnings))
                placedCount++;

            if (botFace != null && Math.Abs(capTopZ - capBotZ) > Ft(50.0) &&
                TryCreateSingleSpotElevation(doc, footing, view, spotType, botFace.Item1,
                ProjectToView(botFace.Item2, viewOrigin, viewNormal), anchorR, endR, capBotZ, right, up, "SpotBottom", warnings))
                placedCount++;

            return placedCount > 0;
        }

        private static bool TryCreateSingleSpotElevation(
            Document doc,
            FamilyInstance footing,
            View view,
            SpotDimensionType spotType,
            Reference faceRef,
            XYZ facePointOnView,
            double anchorR,
            double endR,
            double targetZ,
            XYZ right,
            XYZ up,
            string key,
            IList<string> warnings)
        {
            using (var attempt = new SubTransaction(doc))
            {
                attempt.Start();
                try
                {
                    double curR = facePointOnView.DotProduct(right);
                    double curZ = facePointOnView.DotProduct(up);
                    XYZ origin = facePointOnView + right * (anchorR - curR) + up * (targetZ - curZ);
                    // Straight horizontal leader to the left (-right), ending flush beside the outer vertical dimension.
                    XYZ end = facePointOnView + right * (endR - curR) + up * (targetZ - curZ);
                    XYZ bend = (origin + end) * 0.5;
                    SpotDimension spot = doc.Create.NewSpotElevation(view, faceRef, origin, bend, end, origin, true);
                    if (spot != null)
                    {
                        if (spot.GetTypeId() != spotType.Id)
                        {
                            try { spot.ChangeTypeId(spotType.Id); } catch { }
                        }
                        FootingDrawingDetailState.Mark(spot, footing, view, ElevationKind, key);
                        attempt.Commit();
                        return true;
                    }
                    attempt.RollBack();
                }
                catch (Exception ex)
                {
                    if (attempt.GetStatus() == TransactionStatus.Started)
                        attempt.RollBack();
                    warnings?.Add(view.Name + ": bỏ qua Spot Elevation " + key + ": " + ex.Message);
                }
            }
            return false;
        }

        private static SpotDimensionType ResolveSpotElevationType(Document doc)
        {
            var types = new FilteredElementCollector(doc)
                .OfClass(typeof(SpotDimensionType))
                .Cast<SpotDimensionType>()
                .Where(t => t.StyleType == DimensionStyleType.SpotElevation)
                .ToList();
            if (types.Count == 0) return null;
            return types.FirstOrDefault(t => string.Equals(t.Name, "Floor Plan", StringComparison.OrdinalIgnoreCase))
                ?? types.FirstOrDefault(t => (t.Name ?? string.Empty).IndexOf("Floor Plan", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? types[0];
        }

        private static void CollectHorizontalFaces(GeometryElement geometry, Transform transform, List<Tuple<Reference, XYZ>> result)
        {
            if (geometry == null) return;
            foreach (GeometryObject obj in geometry)
            {
                if (obj is Solid solid && solid.Volume > 1e-9)
                {
                    foreach (Face face in solid.Faces)
                    {
                        if (face is PlanarFace plane && plane.Reference != null)
                        {
                            XYZ n = transform.OfVector(plane.FaceNormal).Normalize();
                            if (Math.Abs(n.DotProduct(XYZ.BasisZ)) > 0.999)
                                result.Add(Tuple.Create(plane.Reference, transform.OfPoint(plane.Origin)));
                        }
                    }
                }
                else if (obj is GeometryInstance inst)
                {
                    CollectHorizontalFaces(inst.GetSymbolGeometry(), transform.Multiply(inst.Transform), result);
                }
            }
        }

        private static void EnsureSpotElevationVisibility(View view, IList<string> warnings)
        {
            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Annotation Categories."); }
            }

            ElementId spotCat = new ElementId(BuiltInCategory.OST_SpotElevations);
            if (view.CanCategoryBeHidden(spotCat) && view.GetCategoryHidden(spotCat))
            {
                try { view.SetCategoryHidden(spotCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Spot Elevations."); }
            }
        }

        private static void PlaceElevationSymbol(
            Document doc,
            View view,
            FamilyInstance footing,
            FamilySymbol sym,
            XYZ point,
            double elevationFeet,
            string key,
            IList<string> warnings)
        {
            try
            {
                FamilyInstance inst = doc.Create.NewFamilyInstance(point, sym, view);
                if (inst == null) return;

                string text = FormatElevationMeters(elevationFeet);
                SetStringParam(inst, "Tang 1", text);
                SetStringParam(inst, "Tang n", string.Empty);
                SetStringParam(inst, "...", string.Empty);
                SetIntParam(inst, "Label tang 1", 1);
                SetIntParam(inst, "Label tầng n", 0);

                FootingDrawingDetailState.Mark(inst, footing, view, ElevationKind, key);
            }
            catch (Exception ex)
            {
                warnings?.Add(view.Name + ": không đặt được ký hiệu cao độ " + key + ": " + ex.Message);
            }
        }

        private static void PlaceOrthoTag(
            Document doc,
            View view,
            FamilyInstance footing,
            FamilySymbol tagSymbol,
            Rebar bar,
            XYZ anchor,
            double headR,
            double targetZ,
            XYZ right,
            XYZ up,
            IList<string> warnings)
        {
            double curR = anchor.DotProduct(right);
            double curZ = anchor.DotProduct(up);
            XYZ elbow = anchor + up * (targetZ - curZ);
            XYZ head = elbow + right * (headR - curR);

            var references = new List<Reference> { new Reference(bar) };
            try
            {
                references.AddRange(bar.GetSubelements().Select(s => s.GetReference()).Where(r => r != null));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }

            string lastError = string.Empty;
            foreach (Reference rf in references)
            {
                using (var attempt = new SubTransaction(doc))
                {
                    attempt.Start();
                    try
                    {
                        try { bar.SetUnobscuredInView(view, true); } catch { }
                        IndependentTag tag = IndependentTag.Create(doc, tagSymbol.Id, view.Id, rf, true, TagOrientation.Horizontal, anchor);
                        if (tag != null)
                        {
                            if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                            {
                                tag.LeaderEndCondition = LeaderEndCondition.Free;
                                Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? rf;
                                tag.SetLeaderEnd(taggedRef, anchor);
                                tag.TagHeadPosition = head;
                                try { tag.SetLeaderElbow(taggedRef, elbow); } catch { }
                            }
                            else
                            {
                                tag.TagHeadPosition = head;
                            }

                            FootingDrawingDetailState.Mark(tag, footing, view, RebarTagKind, bar.UniqueId);
                            attempt.Commit();
                            return;
                        }
                        attempt.RollBack();
                    }
                    catch (Exception ex)
                    {
                        if (attempt.GetStatus() == TransactionStatus.Started)
                            attempt.RollBack();
                        lastError = ex.Message;
                    }
                }
            }

            if (!string.IsNullOrEmpty(lastError))
                warnings?.Add(view.Name + ": bỏ qua tag thép " + bar.Id.Value + ": " + lastError);
        }

        private sealed class PlannedOrthoTag
        {
            public Rebar Bar;
            public XYZ Anchor;
            public double TargetZ;
        }

        private static void ResolveTagHeadCollisions(List<PlannedOrthoTag> planned, double minStepZ)
        {
            if (planned == null || planned.Count <= 1 || minStepZ <= 0)
                return;

            // Sort from top to bottom and push lower tags down when vertical gap < minStepZ
            planned.Sort((a, b) => b.TargetZ.CompareTo(a.TargetZ));
            for (int i = 1; i < planned.Count; i++)
            {
                double maxAllowedZ = planned[i - 1].TargetZ - minStepZ;
                if (planned[i].TargetZ > maxAllowedZ)
                    planned[i].TargetZ = maxAllowedZ;
            }
        }

        private sealed class BarAnchorInfo
        {
            public Rebar Bar;
            public bool IsDot;
            public double CenterZ;
            public List<XYZ> DotPoints = new List<XYZ>();
            public XYZ HorizLeft;
            public XYZ HorizRight;
            public XYZ FallbackPoint;
        }

        private static BarAnchorInfo ExtractBarInfo(Rebar bar, View view, XYZ origin, XYZ right, XYZ up, XYZ normal)
        {
            var info = new BarAnchorInfo { Bar = bar };
            var horizSegments = new List<Tuple<XYZ, XYZ, double>>();

            int nPos = bar.NumberOfBarPositions;
            for (int idx = 0; idx < nPos; idx++)
            {
                try
                {
                    if (!bar.DoesBarExistAtPosition(idx)) continue;
                    IList<Curve> curves = bar.GetTransformedCenterlineCurves(false, false, false, MultiplanarOption.IncludeOnlyPlanarCurves, idx);
                    if (curves == null || curves.Count == 0) continue;

                    Curve best = curves.OrderByDescending(c =>
                    {
                        XYZ p0 = ProjectToView(c.GetEndPoint(0), origin, normal);
                        XYZ p1 = ProjectToView(c.GetEndPoint(1), origin, normal);
                        return Math.Abs((p1 - p0).DotProduct(right)) - Math.Abs((p1 - p0).DotProduct(up)) * 0.5;
                    }).First();

                    XYZ a = ProjectToView(best.GetEndPoint(0), origin, normal);
                    XYZ b = ProjectToView(best.GetEndPoint(1), origin, normal);
                    double spanR = Math.Abs((b - a).DotProduct(right));
                    if (spanR > Ft(50))
                    {
                        XYZ leftPt = a.DotProduct(right) <= b.DotProduct(right) ? a : b;
                        XYZ rightPt = a.DotProduct(right) <= b.DotProduct(right) ? b : a;
                        horizSegments.Add(Tuple.Create(leftPt, rightPt, (leftPt.Z + rightPt.Z) * 0.5));
                    }
                    else
                    {
                        info.DotPoints.Add(ProjectToView(best.Evaluate(0.5, true), origin, normal));
                    }
                }
                catch { }
            }

            if (info.DotPoints.Count > 0)
            {
                info.IsDot = true;
                info.DotPoints = info.DotPoints.OrderBy(p => p.DotProduct(right)).ToList();
                info.CenterZ = info.DotPoints.Average(p => p.DotProduct(up));
                return info;
            }

            if (horizSegments.Count > 0)
            {
                var topMost = horizSegments.OrderByDescending(s => s.Item3).First();
                info.IsDot = false;
                info.HorizLeft = topMost.Item1;
                info.HorizRight = topMost.Item2;
                info.CenterZ = topMost.Item3;
                return info;
            }

            BoundingBoxXYZ bb = bar.get_BoundingBox(view) ?? bar.get_BoundingBox(null);
            if (bb == null) return null;
            info.FallbackPoint = ProjectToView((bb.Min + bb.Max) * 0.5, origin, normal);
            info.CenterZ = info.FallbackPoint.DotProduct(up);
            return info;
        }

        private static XYZ PickBarPoint(BarAnchorInfo info, double fracFromLeft)
        {
            if (info.IsDot && info.DotPoints.Count > 0)
            {
                int pick = Math.Min(info.DotPoints.Count - 1, Math.Max(0, (int)Math.Round((info.DotPoints.Count - 1) * fracFromLeft)));
                return info.DotPoints[pick];
            }
            if (info.HorizLeft != null && info.HorizRight != null)
                return info.HorizLeft + (info.HorizRight - info.HorizLeft) * fracFromLeft;
            return info.FallbackPoint;
        }

        private static void ResolveCapExtents(
            FamilyInstance footing,
            View view,
            XYZ right,
            out double leftR,
            out double rightR,
            out double botZ,
            out double topZ)
        {
            List<XYZ> vertices = null;
            try { vertices = FootingDrawingGeometry.WorldVertices(footing); } catch { }
            if (vertices != null && vertices.Count > 0)
            {
                leftR = vertices.Min(v => v.DotProduct(right));
                rightR = vertices.Max(v => v.DotProduct(right));
                topZ = vertices.Max(v => v.Z);
                botZ = vertices.Min(v => v.Z);
            }
            else
            {
                BoundingBoxXYZ bb = footing.get_BoundingBox(view) ?? footing.get_BoundingBox(null);
                if (bb != null)
                {
                    double r1 = bb.Min.DotProduct(right);
                    double r2 = bb.Max.DotProduct(right);
                    leftR = Math.Min(r1, r2);
                    rightR = Math.Max(r1, r2);
                    topZ = bb.Max.Z;
                    botZ = bb.Min.Z;
                }
                else
                {
                    leftR = 0; rightR = 0; topZ = 0; botZ = -Ft(500);
                }
            }

            double thickness = ReadPositiveFeet(footing, "High Foundation");
            if (thickness <= 0)
                thickness = ReadPositiveFeet(footing.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS));
            if (thickness <= 0 && footing.Symbol != null)
                thickness = ReadPositiveFeet(footing.Symbol.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS));
            if (thickness <= 0)
                thickness = ReadPositiveFeet(footing, "Foundation Thickness");

            if (thickness > 0)
                botZ = topZ - thickness;
        }

        private static double ReadPositiveFeet(FamilyInstance inst, string paramName)
        {
            double v = ReadPositiveFeet(inst?.LookupParameter(paramName));
            if (v > 0) return v;
            return ReadPositiveFeet(inst?.Symbol?.LookupParameter(paramName));
        }

        private static double ReadPositiveFeet(Parameter p)
        {
            if (p == null || p.StorageType != StorageType.Double) return 0;
            double v = p.AsDouble();
            return v > 1e-4 ? v : 0;
        }

        private static FamilySymbol ResolveSectionTagSymbol(Document doc, FootingDrawingProfile profile, ElementType chosen)
        {
            if (chosen is FamilySymbol fs && fs.Category?.Id.Value == (long)BuiltInCategory.OST_RebarTags)
                return fs;

            var allTags = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();

            if (!string.IsNullOrWhiteSpace(profile?.RebarTagType))
            {
                FamilySymbol fromProfile = allTags.FirstOrDefault(t =>
                    string.Equals(t.Name, profile.RebarTagType, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(profile.RebarTagFamily) ||
                     string.Equals(t.FamilyName, profile.RebarTagFamily, StringComparison.OrdinalIgnoreCase)));
                if (fromProfile != null) return fromProfile;
            }

            return allTags.FirstOrDefault(t =>
                string.Equals(t.FamilyName, PreferredTagFamily, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Name, PreferredTagType, StringComparison.OrdinalIgnoreCase));
        }

        private static FamilySymbol ResolveElevationSymbol(Document doc)
        {
            var symbols = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_GenericAnnotation)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();

            return symbols.FirstOrDefault(s => string.Equals(s.Name, "@BS-KH Cao do nhieu tang_A3_A4", StringComparison.OrdinalIgnoreCase)
                                            || string.Equals(s.FamilyName, "@BS-KH Cao do nhieu tang_A3_A4", StringComparison.OrdinalIgnoreCase))
                ?? symbols.FirstOrDefault(s => (s.Name ?? string.Empty).IndexOf("Cao do nhieu tang", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsColumnStarterBar(Rebar bar)
        {
            string partition = bar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM)?.AsString() ?? string.Empty;
            return partition.StartsWith("KSTR_V3_", StringComparison.OrdinalIgnoreCase);
        }

        private static void EnsureAnnotationVisibility(View view, IList<string> warnings)
        {
            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Annotation Categories."); }
            }

            ElementId tagCat = new ElementId(BuiltInCategory.OST_RebarTags);
            if (view.CanCategoryBeHidden(tagCat) && view.GetCategoryHidden(tagCat))
            {
                try { view.SetCategoryHidden(tagCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Rebar Tags."); }
            }
        }

        private static void EnsureGenericAnnotationVisibility(View view, IList<string> warnings)
        {
            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Annotation Categories."); }
            }

            ElementId genericCat = new ElementId(BuiltInCategory.OST_GenericAnnotation);
            if (view.CanCategoryBeHidden(genericCat) && view.GetCategoryHidden(genericCat))
            {
                try { view.SetCategoryHidden(genericCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn Generic Annotations (ký hiệu cao độ)."); }
            }
        }

        private static string FormatElevationMeters(double feet)
        {
            double meters = feet * 0.3048;
            if (Math.Abs(meters) < 0.0005) return "±0.000";
            return meters > 0
                ? "+" + meters.ToString("0.000", CultureInfo.InvariantCulture)
                : meters.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private static void SetStringParam(Element e, string name, string value)
        {
            Parameter p = e?.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String)
                p.Set(value ?? string.Empty);
        }

        private static void SetIntParam(Element e, string name, int value)
        {
            Parameter p = e?.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                p.Set(value);
        }

        private static XYZ ProjectToView(XYZ pt, XYZ viewOrigin, XYZ viewNormal)
        {
            XYZ d = pt - viewOrigin;
            return pt - viewNormal * d.DotProduct(viewNormal);
        }

        private static double Ft(double mm) => mm / 304.8;
    }
}

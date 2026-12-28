using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Plans;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Plans
{
    /// <summary>
    /// Draws view-specific 2D engineering annotations matching Vietnamese slab rebar drawings:
    /// - Distribution arrow line (<---•--->) with black intersection dot at representative bar
    /// - 2D end-fold ticks for hat (M_17/M_17A) and 180-deg hooked (M_01) bars
    /// - Dashed X diagonals across slab openings
    /// - 2-tier (span + overall) Grid dimensions on all 4 sides
    /// - Floor SpotElevations (+3.950)
    /// Never modifies 3D Rebar geometry.
    /// </summary>
    internal static class SlabPlan2DAnnotator
    {
        public static bool TryPlaceDistributionFamily(
            Document doc, ViewPlan view, ExistingSlabRebarItem rb,
            FamilySymbol symbol, Action<Element> markManaged, out string error)
        {
            double z = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;
            var start = new XYZ(UnitConverter.MmToFeet(rb.RepresentativeStartXYMm.X), UnitConverter.MmToFeet(rb.RepresentativeStartXYMm.Y), z);
            var end = new XYZ(UnitConverter.MmToFeet(rb.RepresentativeEndXYMm.X), UnitConverter.MmToFeet(rb.RepresentativeEndXYMm.Y), z);
            var center = (start + end) * 0.5;
            var distributionStart = new XYZ(UnitConverter.MmToFeet(rb.DistributionStartXYMm.X), UnitConverter.MmToFeet(rb.DistributionStartXYMm.Y), z);
            var distributionEnd = new XYZ(UnitConverter.MmToFeet(rb.DistributionEndXYMm.X), UnitConverter.MmToFeet(rb.DistributionEndXYMm.Y), z);
            if (start.DistanceTo(end) <= doc.Application.ShortCurveTolerance ||
                distributionStart.DistanceTo(distributionEnd) <= doc.Application.ShortCurveTolerance)
            {
                error = "Bộ thép không có đường thanh hoặc đường rải hợp lệ.";
                return false;
            }

            var barAxis = (end - start).Normalize();
            var spreadAxis = XYZ.BasisZ.CrossProduct(barAxis);
            double spreadA = (distributionStart - center).DotProduct(spreadAxis);
            double spreadB = (distributionEnd - center).DotProduct(spreadAxis);
            double halfBar = start.DistanceTo(center);
            using (var placement = new SubTransaction(doc))
            {
                placement.Start();
                try
                {
                    if (!symbol.IsActive) symbol.Activate();
                    FamilyInstance instance;
                    switch (symbol.Family.FamilyPlacementType)
                    {
                        case FamilyPlacementType.CurveBasedDetail:
                            instance = doc.Create.NewFamilyInstance(Line.CreateBound(start, end), symbol, view);
                            break;
                        case FamilyPlacementType.ViewBased:
                            instance = doc.Create.NewFamilyInstance(center, symbol, view);
                            double angle = Math.Atan2(barAxis.DotProduct(view.UpDirection), barAxis.DotProduct(view.RightDirection));
                            if (Math.Abs(angle) > 1e-6)
                                ElementTransformUtils.RotateElement(doc, instance.Id,
                                    Line.CreateBound(center, center + view.ViewDirection), angle);
                            break;
                        default:
                            throw new InvalidOperationException("Family không phải Detail Item đặt theo điểm hoặc đường.");
                    }

                    // L1/L2 are distances along the bar; S1/S2 are the two spread extents.
                    // Leave hooks, graphic sizes, and type parameters at the family defaults.
                    SetInstanceLength(instance, "L1", halfBar);
                    SetInstanceLength(instance, "L2", halfBar);
                    SetInstanceLength(instance, "S1", Math.Max(0, -Math.Min(spreadA, spreadB)));
                    SetInstanceLength(instance, "S2", Math.Max(0, Math.Max(spreadA, spreadB)));
                    var showSpread = instance.LookupParameter("Nét Rải Thép");
                    if (showSpread != null && !showSpread.IsReadOnly && showSpread.StorageType == StorageType.Integer)
                        showSpread.Set(1);
                    markManaged(instance);
                    if (placement.Commit() != TransactionStatus.Committed)
                    {
                        error = "Revit không lưu được ký hiệu.";
                        return false;
                    }
                    error = null;
                    return true;
                }
                catch (Exception ex)
                {
                    if (placement.GetStatus() == TransactionStatus.Started) placement.RollBack();
                    error = ex.Message;
                    return false;
                }
            }
        }

        private static void SetInstanceLength(FamilyInstance instance, string name, double feet)
        {
            var parameter = instance.LookupParameter(name);
            if (parameter != null && !parameter.IsReadOnly && parameter.StorageType == StorageType.Double &&
                parameter.Definition.GetDataType() == SpecTypeId.Length)
                parameter.Set(feet);
        }

        public static int DrawDistributionArrowAndDot(
            Document doc,
            ViewPlan view,
            ExistingSlabRebarItem rb,
            ElementId solidBlackFillTypeId,
            Action<Element> markManaged)
        {
            int count = 0;
            double viewZ = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;
            int scale = Math.Max(1, view.Scale);
            double tol = doc.Application.ShortCurveTolerance;

            var pStart = new XYZ(UnitConverter.MmToFeet(rb.DistributionStartXYMm.X), UnitConverter.MmToFeet(rb.DistributionStartXYMm.Y), viewZ);
            var pEnd = new XYZ(UnitConverter.MmToFeet(rb.DistributionEndXYMm.X), UnitConverter.MmToFeet(rb.DistributionEndXYMm.Y), viewZ);
            var pDot = new XYZ(UnitConverter.MmToFeet(rb.RepresentativeMidXYMm.X), UnitConverter.MmToFeet(rb.RepresentativeMidXYMm.Y), viewZ);

            double distLen = pStart.DistanceTo(pEnd);
            if (distLen <= tol * 2.0) return 0;

            // 1. Main distribution line
            var mainCurve = doc.Create.NewDetailCurve(view, Line.CreateBound(pStart, pEnd));
            if (mainCurve != null) { markManaged(mainCurve); count++; }

            // 2. Arrowheads at both ends (<--- and --->)
            XYZ dir = (pEnd - pStart).Normalize();
            XYZ perp = new XYZ(-dir.Y, dir.X, 0).Normalize();
            double arrowLen = UnitConverter.MmToFeet(2.0 * scale);
            double arrowHalfW = UnitConverter.MmToFeet(0.7 * scale);

            if (distLen > arrowLen * 2.5 && arrowLen > tol)
            {
                CreateSafeLine(doc, view, pStart, pStart + dir * arrowLen + perp * arrowHalfW, tol, markManaged);
                CreateSafeLine(doc, view, pStart, pStart + dir * arrowLen - perp * arrowHalfW, tol, markManaged);
                CreateSafeLine(doc, view, pEnd, pEnd - dir * arrowLen + perp * arrowHalfW, tol, markManaged);
                CreateSafeLine(doc, view, pEnd, pEnd - dir * arrowLen - perp * arrowHalfW, tol, markManaged);
            }

            // 3. Solid black intersection dot (•) locking distribution line to representative bar
            double dotRadius = UnitConverter.MmToFeet(0.65 * scale);
            if (dotRadius > tol)
            {
                bool filledCreated = false;
                if (solidBlackFillTypeId != null && solidBlackFillTypeId != ElementId.InvalidElementId)
                {
                    try
                    {
                        var loop = new CurveLoop();
                        var left = pDot - XYZ.BasisX * dotRadius;
                        var right = pDot + XYZ.BasisX * dotRadius;
                        var top = pDot + XYZ.BasisY * dotRadius;
                        var bot = pDot - XYZ.BasisY * dotRadius;
                        loop.Append(Arc.Create(left, right, top));
                        loop.Append(Arc.Create(right, left, bot));
                        var region = FilledRegion.Create(doc, solidBlackFillTypeId, view.Id, new List<CurveLoop> { loop });
                        if (region != null)
                        {
                            markManaged(region);
                            filledCreated = true;
                        }
                    }
                    catch { /* fallback to detail arcs below */ }
                }

                if (!filledCreated)
                {
                    try
                    {
                        var left = pDot - XYZ.BasisX * dotRadius;
                        var right = pDot + XYZ.BasisX * dotRadius;
                        var top = pDot + XYZ.BasisY * dotRadius;
                        var bot = pDot - XYZ.BasisY * dotRadius;
                        var a1 = doc.Create.NewDetailCurve(view, Arc.Create(left, right, top));
                        var a2 = doc.Create.NewDetailCurve(view, Arc.Create(right, left, bot));
                        if (a1 != null) markManaged(a1);
                        if (a2 != null) markManaged(a2);
                    }
                    catch { }
                }
            }

            return count;
        }

        public static void DrawRepresentative2DEndFolds(
            Document doc,
            ViewPlan view,
            ExistingSlabRebarItem rb,
            OverrideGraphicSettings barStyleOgs,
            Action<Element> markManaged)
        {
            if (!rb.IsHatShape && !rb.HasVerticalLegDown && !rb.HasEndHook180)
                return;

            double viewZ = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;
            int scale = Math.Max(1, view.Scale);
            double tol = doc.Application.ShortCurveTolerance;

            var p0 = new XYZ(UnitConverter.MmToFeet(rb.RepresentativeStartXYMm.X), UnitConverter.MmToFeet(rb.RepresentativeStartXYMm.Y), viewZ);
            var p1 = new XYZ(UnitConverter.MmToFeet(rb.RepresentativeEndXYMm.X), UnitConverter.MmToFeet(rb.RepresentativeEndXYMm.Y), viewZ);
            if (p0.DistanceTo(p1) <= tol * 3.0) return;

            XYZ u = (p1 - p0).Normalize();
            XYZ perp = new XYZ(-u.Y, u.X, 0).Normalize();
            double foldLeg = UnitConverter.MmToFeet(2.4 * scale);

            var cStart = CreateSafeLine(doc, view, p0, p0 + perp * foldLeg, tol, markManaged);
            var cEnd = CreateSafeLine(doc, view, p1, p1 + perp * foldLeg, tol, markManaged);

            if (barStyleOgs != null)
            {
                if (cStart != null) view.SetElementOverrides(cStart.Id, barStyleOgs);
                if (cEnd != null) view.SetElementOverrides(cEnd.Id, barStyleOgs);
            }

            if (rb.HasEndHook180)
            {
                double retLen = UnitConverter.MmToFeet(3.2 * scale);
                var r1 = CreateSafeLine(doc, view, p0 + perp * foldLeg, p0 + perp * foldLeg + u * retLen, tol, markManaged);
                var r2 = CreateSafeLine(doc, view, p1 + perp * foldLeg, p1 + perp * foldLeg - u * retLen, tol, markManaged);
                if (barStyleOgs != null)
                {
                    if (r1 != null) view.SetElementOverrides(r1.Id, barStyleOgs);
                    if (r2 != null) view.SetElementOverrides(r2.Id, barStyleOgs);
                }
            }
        }

        public static int DrawOpeningCrossLines(
            Document doc,
            ViewPlan view,
            IReadOnlyList<SlabOpeningRectDto> openings,
            ElementId dashedPatternId,
            Action<Element> markManaged)
        {
            if (openings == null || openings.Count == 0) return 0;
            double viewZ = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;
            double tol = doc.Application.ShortCurveTolerance;
            int drawn = 0;

            OverrideGraphicSettings ogs = null;
            if (dashedPatternId != null && dashedPatternId != ElementId.InvalidElementId)
            {
                ogs = new OverrideGraphicSettings();
                ogs.SetProjectionLinePatternId(dashedPatternId);
                ogs.SetProjectionLineWeight(1);
            }

            foreach (var op in openings)
            {
                if ((op.MaxXYMm.X - op.MinXYMm.X) < 150 || (op.MaxXYMm.Y - op.MinXYMm.Y) < 150)
                    continue;

                var bl = new XYZ(UnitConverter.MmToFeet(op.MinXYMm.X), UnitConverter.MmToFeet(op.MinXYMm.Y), viewZ);
                var tr = new XYZ(UnitConverter.MmToFeet(op.MaxXYMm.X), UnitConverter.MmToFeet(op.MaxXYMm.Y), viewZ);
                var tl = new XYZ(UnitConverter.MmToFeet(op.MinXYMm.X), UnitConverter.MmToFeet(op.MaxXYMm.Y), viewZ);
                var br = new XYZ(UnitConverter.MmToFeet(op.MaxXYMm.X), UnitConverter.MmToFeet(op.MinXYMm.Y), viewZ);

                var d1 = CreateSafeLine(doc, view, bl, tr, tol, markManaged);
                var d2 = CreateSafeLine(doc, view, tl, br, tol, markManaged);
                if (ogs != null)
                {
                    if (d1 != null) view.SetElementOverrides(d1.Id, ogs);
                    if (d2 != null) view.SetElementOverrides(d2.Id, ogs);
                }
                if (d1 != null || d2 != null) drawn++;
            }

            return drawn;
        }

        public static int CreateGridDimensions(
            Document doc,
            ViewPlan view,
            BoundingBox2D slabBoundsMm,
            DimensionType dimType,
            bool allFourSides,
            Action<Element> markManaged)
        {
            if (slabBoundsMm.Width < 200 || slabBoundsMm.Height < 200) return 0;

            try { view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE)?.Set(0); } catch { }

            var grids = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Grid))
                .Cast<Grid>()
                .Where(g => !g.IsCurved)
                .ToList();

            if (grids.Count < 2) return 0;

            var vertGrids = new List<(Grid Grid, Reference Ref, double CoordFt)>();
            var horizGrids = new List<(Grid Grid, Reference Ref, double CoordFt)>();

            foreach (var g in grids)
            {
                Line ln = (g.GetCurvesInView(DatumExtentType.ViewSpecific, view).FirstOrDefault()
                           ?? g.GetCurvesInView(DatumExtentType.Model, view).FirstOrDefault()) as Line;
                if (ln == null) continue;
                Reference r = ln.Reference ?? g.Curve?.Reference;
                if (r == null) continue;

                XYZ d = ln.Direction.Normalize();
                XYZ mid = ln.Evaluate(0.5, true);
                if (Math.Abs(d.Y) > 0.98 && Math.Abs(d.X) < 0.1)
                    vertGrids.Add((g, r, mid.X));
                else if (Math.Abs(d.X) > 0.98 && Math.Abs(d.Y) < 0.1)
                    horizGrids.Add((g, r, mid.Y));
            }

            vertGrids = vertGrids.OrderBy(x => x.CoordFt).GroupBy(x => Math.Round(x.CoordFt, 3)).Select(g => g.First()).ToList();
            horizGrids = horizGrids.OrderBy(x => x.CoordFt).GroupBy(x => Math.Round(x.CoordFt, 3)).Select(g => g.First()).ToList();

            int scale = Math.Max(1, view.Scale);
            double viewZ = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;
            double tier1 = UnitConverter.MmToFeet(10.0 * scale);
            double tier2 = UnitConverter.MmToFeet(17.0 * scale);

            double minX = UnitConverter.MmToFeet(slabBoundsMm.MinX);
            double maxX = UnitConverter.MmToFeet(slabBoundsMm.MaxX);
            double minY = UnitConverter.MmToFeet(slabBoundsMm.MinY);
            double maxY = UnitConverter.MmToFeet(slabBoundsMm.MaxY);

            int created = 0;

            if (vertGrids.Count >= 2)
            {
                // Bottom chains (tier 1 span + tier 2 overall)
                created += TryCreateDimChain(doc, view, vertGrids.Select(v => v.Ref).ToList(),
                    new XYZ(minX, minY - tier1, viewZ), new XYZ(maxX, minY - tier1, viewZ), dimType, markManaged);
                if (vertGrids.Count > 2)
                {
                    created += TryCreateDimChain(doc, view, new List<Reference> { vertGrids.First().Ref, vertGrids.Last().Ref },
                        new XYZ(minX, minY - tier2, viewZ), new XYZ(maxX, minY - tier2, viewZ), dimType, markManaged);
                }

                // Top chains
                if (allFourSides)
                {
                    created += TryCreateDimChain(doc, view, vertGrids.Select(v => v.Ref).ToList(),
                        new XYZ(minX, maxY + tier1, viewZ), new XYZ(maxX, maxY + tier1, viewZ), dimType, markManaged);
                    if (vertGrids.Count > 2)
                    {
                        created += TryCreateDimChain(doc, view, new List<Reference> { vertGrids.First().Ref, vertGrids.Last().Ref },
                            new XYZ(minX, maxY + tier2, viewZ), new XYZ(maxX, maxY + tier2, viewZ), dimType, markManaged);
                    }
                }
            }

            if (horizGrids.Count >= 2)
            {
                // Left chains
                created += TryCreateDimChain(doc, view, horizGrids.Select(h => h.Ref).ToList(),
                    new XYZ(minX - tier1, minY, viewZ), new XYZ(minX - tier1, maxY, viewZ), dimType, markManaged);
                if (horizGrids.Count > 2)
                {
                    created += TryCreateDimChain(doc, view, new List<Reference> { horizGrids.First().Ref, horizGrids.Last().Ref },
                        new XYZ(minX - tier2, minY, viewZ), new XYZ(minX - tier2, maxY, viewZ), dimType, markManaged);
                }

                // Right chains
                if (allFourSides)
                {
                    created += TryCreateDimChain(doc, view, horizGrids.Select(h => h.Ref).ToList(),
                        new XYZ(maxX + tier1, minY, viewZ), new XYZ(maxX + tier1, maxY, viewZ), dimType, markManaged);
                    if (horizGrids.Count > 2)
                    {
                        created += TryCreateDimChain(doc, view, new List<Reference> { horizGrids.First().Ref, horizGrids.Last().Ref },
                            new XYZ(maxX + tier2, minY, viewZ), new XYZ(maxX + tier2, maxY, viewZ), dimType, markManaged);
                    }
                }
            }

            return created;
        }

        public static int PlaceFloorSpotElevations(
            Document doc,
            ViewPlan view,
            IReadOnlyList<SlabElevationSpotDto> spots,
            Action<Element> markManaged)
        {
            if (spots == null || spots.Count == 0) return 0;
            int placed = 0;

            foreach (var sp in spots)
            {
                var floor = doc.GetElement(sp.HostUniqueId) as Floor;
                if (floor == null) continue;

                try
                {
                    var topRefs = HostObjectUtils.GetTopFaces(floor);
                    if (topRefs == null || topRefs.Count == 0) continue;

                    var pt = new XYZ(
                        UnitConverter.MmToFeet(sp.SpotPointXYMm.X),
                        UnitConverter.MmToFeet(sp.SpotPointXYMm.Y),
                        UnitConverter.MmToFeet(sp.TopZMm));

                    var spot = doc.Create.NewSpotElevation(view, topRefs[0], pt, pt, pt, pt, hasLeader: false);
                    if (spot != null)
                    {
                        markManaged(spot);
                        placed++;
                    }
                }
                catch
                {
                    // Skip if point misses face or SpotElevation family is missing in template.
                }
            }

            return placed;
        }

        private static int TryCreateDimChain(
            Document doc,
            ViewPlan view,
            IReadOnlyList<Reference> refs,
            XYZ p0,
            XYZ p1,
            DimensionType dimType,
            Action<Element> markManaged)
        {
            if (refs == null || refs.Count < 2 || p0.DistanceTo(p1) <= doc.Application.ShortCurveTolerance)
                return 0;

            try
            {
                var arr = new ReferenceArray();
                foreach (var r in refs) arr.Append(r);
                Line dimLine = Line.CreateBound(p0, p1);
                Dimension dim = dimType != null
                    ? doc.Create.NewDimension(view, dimLine, arr, dimType)
                    : doc.Create.NewDimension(view, dimLine, arr);
                if (dim != null)
                {
                    markManaged(dim);
                    return 1;
                }
            }
            catch { }
            return 0;
        }

        private static DetailCurve CreateSafeLine(
            Document doc,
            View view,
            XYZ a,
            XYZ b,
            double tol,
            Action<Element> markManaged)
        {
            if (a.DistanceTo(b) <= tol) return null;
            try
            {
                var dc = doc.Create.NewDetailCurve(view, Line.CreateBound(a, b));
                if (dc != null) markManaged(dc);
                return dc;
            }
            catch
            {
                return null;
            }
        }
    }
}

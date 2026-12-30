using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Rebar
{
    public sealed class RevitRebarFactory : IRebarFactory
    {
        private readonly Document _doc;
        private readonly IRebarRepository _repository;
        private const double AlignmentTolFeet = 0.002; // ~0.6 mm

        public RevitRebarFactory(Document doc, IRebarRepository repository)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            _repository = repository;
        }

        public CreateRebarResult CreateNativeRebar(RebarPlan plan, OwnershipMetadata metadata)
        {
            var result = new CreateRebarResult();
            var host = _doc.GetElement(plan.HostUniqueId);
            if (host == null)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "HOST_NOT_FOUND",
                    Message = $"Không tìm thấy host {plan.HostUniqueId}."
                });
                return result;
            }

            if (!RebarHostData.IsValidHost(host))
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "HOST_CANNOT_HOST_REBAR",
                    Message = $"Phần tử '{host.Name}' không thể chứa Rebar (RebarHostData.IsValidHost = false)."
                });
                return result;
            }

            var barType = new FilteredElementCollector(_doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .FirstOrDefault(t => t.Name == plan.Spec.BarTypeRef)
                ?? new FilteredElementCollector(_doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>().FirstOrDefault();

            if (barType == null)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "NO_REBAR_BAR_TYPE",
                    Message = "Dự án chưa có RebarBarType hợp lệ."
                });
                return result;
            }

            var validCandidates = plan.Candidates
                .Where(x => x.Status == BarCandidateStatus.Valid)
                .OrderBy(x => x.StationMm)
                .ToList();

            var groups = GroupForRebarSets(validCandidates, plan.Spec.SpacingMm);

            using (var tg = new TransactionGroup(_doc, "KL Slab Rebar 3.0"))
            {
                tg.Start();
                try
                {
                    int actualTotalBars = 0;
                    double lastSpacingMm = 0;

                    using (var tx = new Transaction(_doc, "Create Native Slab Rebar"))
                    {
                        tx.Start();

                        foreach (var group in groups)
                        {
                            var anchorCurves = BuildCurves(group[0]);
                            if (anchorCurves.Count == 0) continue;

                            XYZ barNormal = ComputeCurvePlaneNormal(anchorCurves);

                            // M_01 in Revit project is a straight bar with 180-deg hooks folded back at both ends.
                            RebarHookType startHook = null;
                            RebarHookType endHook = null;
                            bool wantsM01 = string.Equals(plan.Spec.ProjectRebarShapeName, "M_01", StringComparison.OrdinalIgnoreCase) ||
                                            plan.Spec.ShapeKey == ShapeKey.BottomHook;

                            if (wantsM01)
                            {
                                // Ensure horizontal straight bar + 180-deg HookType (never fake 90-deg vertical legs).
                                if (anchorCurves.Count > 1 && group[0].CenterlineCurves.Count > 0)
                                {
                                    // Keep the main horizontal span segment.
                                    anchorCurves = new List<Curve> { anchorCurves.OrderByDescending(c => c.Length).First() };
                                    barNormal = ComputeCurvePlaneNormal(anchorCurves);
                                }
                                startHook = ResolveHookType(plan.Spec.HookStartRef, prefer180: true);
                                endHook = ResolveHookType(plan.Spec.HookEndRef, prefer180: true) ?? startHook;
                            }
                            else if (!string.IsNullOrWhiteSpace(plan.Spec.HookStartRef) ||
                                     KL.SlabRebar.Core.Shapes.ShapeCatalog.Get(plan.Spec.ShapeKey).UsesHook)
                            {
                                startHook = ResolveHookType(plan.Spec.HookStartRef, prefer180: false);
                                endHook = ResolveHookType(plan.Spec.HookEndRef, prefer180: false) ?? startHook;
                            }

                            // Prefer matching existing project shapes (M_00, M_01, M_17, M_17A) without creating duplicate shapes;
                            // fall back to createNewShape=true only if the project template lacks a matching shape.
                            Autodesk.Revit.DB.Structure.Rebar rebar;
                            try
                            {
                                rebar = Autodesk.Revit.DB.Structure.Rebar.CreateFromCurves(
                                    _doc,
                                    RebarStyle.Standard,
                                    barType,
                                    startHook,
                                    endHook,
                                    host,
                                    barNormal,
                                    anchorCurves,
                                    RebarHookOrientation.Left,
                                    RebarHookOrientation.Left,
                                    useExistingShapeIfPossible: true,
                                    createNewShape: false);
                            }
                            catch
                            {
                                rebar = Autodesk.Revit.DB.Structure.Rebar.CreateFromCurves(
                                    _doc,
                                    RebarStyle.Standard,
                                    barType,
                                    startHook,
                                    endHook,
                                    host,
                                    barNormal,
                                    anchorCurves,
                                    RebarHookOrientation.Left,
                                    RebarHookOrientation.Left,
                                    useExistingShapeIfPossible: true,
                                    createNewShape: true);
                            }

                            if (rebar == null) continue;

                            // Ensure hooks (e.g. M_01 180-deg hooks) fold INWARD into the slab so
                            // clear cover is never reduced by a downward-pointing bottom hook
                            // or an upward-pointing top hook.
                            if (startHook != null || endHook != null)
                            {
                                _doc.Regenerate();
                                EnsureHooksFoldInward(rebar, plan.Spec.Position == BarPosition.Bottom);
                            }

                            var partParam = rebar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
                            if (partParam != null && !partParam.IsReadOnly)
                                partParam.Set($"KL_SLAB_{plan.Spec.Role}");

                            if (group.Count >= 2)
                            {
                                var lastCurves = BuildCurves(group[group.Count - 1]);
                                if (lastCurves.Count > 0)
                                {
                                    XYZ delta = lastCurves[0].GetEndPoint(0) - anchorCurves[0].GetEndPoint(0);
                                    double signedDist = delta.DotProduct(barNormal);
                                    bool onNormalSide = signedDist >= 0;
                                    double arrayLenFeet = Math.Abs(signedDist);

                                    if (arrayLenFeet > _doc.Application.ShortCurveTolerance)
                                    {
                                        var accessor = rebar.GetShapeDrivenAccessor();
                                        if (accessor != null)
                                        {
                                            if (plan.Spec.SpacingRule == SpacingRuleType.MaxSpacing && plan.Spec.SpacingMm > 0)
                                            {
                                                double spacingFeet = UnitConverter.MmToFeet(plan.Spec.SpacingMm);
                                                double safeArrayLenFeet = KL.SlabRebar.Core.Distribution.MaxSpacingLayoutHelper.NormalizeArrayLength(
                                                    arrayLenFeet,
                                                    spacingFeet,
                                                    group.Count,
                                                    AlignmentTolFeet);
                                                // DistributionEngine already applied IncludeFirst/IncludeLast and
                                                // clipped subgroups define their own first/last bars.
                                                accessor.SetLayoutAsMaximumSpacing(
                                                    spacingFeet,
                                                    safeArrayLenFeet,
                                                    onNormalSide,
                                                    includeFirstBar: true,
                                                    includeLastBar: true);
                                                // Clipping at an opening can interleave several runs. Never
                                                // silently replace the planned bars with a different count.
                                                _doc.Regenerate();
                                                if (rebar.Quantity != group.Count)
                                                    throw new InvalidOperationException(
                                                        $"Maximum Spacing produced {rebar.Quantity} bars instead of {group.Count}.");
                                            }
                                            else if (plan.Spec.SpacingMm > 0)
                                            {
                                                accessor.SetLayoutAsNumberWithSpacing(
                                                    group.Count,
                                                    UnitConverter.MmToFeet(plan.Spec.SpacingMm),
                                                    onNormalSide,
                                                    includeFirstBar: true,
                                                    includeLastBar: true);
                                                _doc.Regenerate();
                                                if (rebar.Quantity != group.Count)
                                                    throw new InvalidOperationException(
                                                        $"Number With Spacing produced {rebar.Quantity} bars instead of {group.Count}.");
                                            }
                                        }
                                    }
                                }
                            }

                            result.CreatedElementIds.Add(rebar.UniqueId);
                            _repository?.SaveOwnership(rebar.UniqueId, metadata);
                        }

                        _doc.Regenerate();

                        // Read back actual quantities, spacing, and matched Revit RebarShape names.
                        var matchedShapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var uid in result.CreatedElementIds)
                        {
                            if (_doc.GetElement(uid) is Autodesk.Revit.DB.Structure.Rebar rb)
                            {
                                actualTotalBars += rb.Quantity;
                                if (rb.Quantity > 1)
                                {
                                    double maxSpacingFeet = rb.MaxSpacing;
                                    if (maxSpacingFeet > 0)
                                        lastSpacingMm = UnitConverter.FeetToMm(maxSpacingFeet);
                                }
                                var shapeElem = _doc.GetElement(rb.GetShapeId()) as RebarShape;
                                if (shapeElem != null && !string.IsNullOrEmpty(shapeElem.Name))
                                    matchedShapes.Add(shapeElem.Name);
                            }
                        }
                        result.MatchedShapeNames = matchedShapes.OrderBy(n => n).ToList();

                        tx.Commit();
                    }

                    tg.Assimilate();
                    result.Success = result.CreatedElementIds.Count > 0;
                    result.ActualBarCount = actualTotalBars;
                    result.ActualSpacingMm = lastSpacingMm;
                    string shapeText = result.MatchedShapeNames.Count > 0
                        ? string.Join(", ", result.MatchedShapeNames)
                        : "Không xác định";
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Info,
                        Code = "REBAR_SETS_CREATED",
                        Message = $"Đã tạo {result.CreatedElementIds.Count} bộ Rebar (tổng {actualTotalBars} thanh) — RebarShape: {shapeText}."
                    });
                }
                catch (Exception ex)
                {
                    tg.RollBack();
                    result.Success = false;
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "REVIT_CREATE_FAILED",
                        Message = $"Đã rollback giao dịch do lỗi: {ex.Message}"
                    });
                }
            }

            return result;
        }

        private List<List<BarCandidate>> GroupForRebarSets(IReadOnlyList<BarCandidate> ordered, double targetSpacingMm)
        {
            var groups = new List<List<BarCandidate>>();
            if (ordered == null || ordered.Count == 0) return groups;

            foreach (var cand in ordered)
            {
                var curves = BuildCurves(cand);
                if (curves.Count == 0) continue;

                bool added = false;
                // One station may yield several clipped segments (for example,
                // on both sides of an opening). Their compatible neighbours are
                // interleaved in station order, not necessarily in the last group.
                for (int i = groups.Count - 1; i >= 0; i--)
                {
                    var current = groups[i];
                    var anchor = current[0];
                    var anchorCurves = BuildCurves(anchor);

                    if (CanJoinSet(anchor, anchorCurves, current[current.Count - 1], cand, curves, targetSpacingMm))
                    {
                        current.Add(cand);
                        added = true;
                        break;
                    }
                }

                if (!added)
                    groups.Add(new List<BarCandidate> { cand });
            }

            return groups;
        }

        private static bool CanJoinSet(
            BarCandidate anchor,
            IReadOnlyList<Curve> anchorCurves,
            BarCandidate prev,
            BarCandidate next,
            IReadOnlyList<Curve> nextCurves,
            double targetSpacingMm)
        {
            if (anchor.HostUniqueId != next.HostUniqueId) return false;
            if (anchor.Role != next.Role) return false;
            if (anchor.ShapeKey != next.ShapeKey) return false;
            if (anchor.BarTypeRef != next.BarTypeRef) return false;
            if (anchor.GroupingKey != next.GroupingKey) return false;
            if (anchorCurves.Count != nextCurves.Count) return false;

            // Ensure uniform station spacing so a single Rebar Set accurately represents every bar.
            double stationGap = Math.Abs(next.StationMm - prev.StationMm);
            double expectedGap = prev.PlannedSpacingMm > 0 ? prev.PlannedSpacingMm : targetSpacingMm;
            if (expectedGap > 0 && Math.Abs(stationGap - expectedGap) > 1.0)
                return false;

            // Verify pure translation along the anchor's barNormal with matching curve lengths.
            XYZ barNormal = ComputeCurvePlaneNormal(anchorCurves);
            XYZ startOffset = nextCurves[0].GetEndPoint(0) - anchorCurves[0].GetEndPoint(0);
            XYZ parallelPart = barNormal * startOffset.DotProduct(barNormal);
            double perpDrift = (startOffset - parallelPart).GetLength();
            if (perpDrift > AlignmentTolFeet) return false;

            for (int i = 0; i < anchorCurves.Count; i++)
            {
                if (Math.Abs(anchorCurves[i].Length - nextCurves[i].Length) > AlignmentTolFeet)
                    return false;
            }

            return true;
        }

        private void EnsureHooksFoldInward(Autodesk.Revit.DB.Structure.Rebar rebar, bool foldUp)
        {
            var curves = rebar.GetCenterlineCurves(
                adjustForSelfIntersection: false,
                suppressHooks: false,
                suppressBendRadius: false,
                MultiplanarOption.IncludeAllMultiplanarCurves,
                0);
            if (curves == null || curves.Count < 2) return;

            var mainSeg = curves.OrderByDescending(c => c.Length).First();
            double mainZ = 0.5 * (mainSeg.GetEndPoint(0).Z + mainSeg.GetEndPoint(1).Z);
            double tolFeet = UnitConverter.MmToFeet(0.5);

            bool changed = false;
            var startPt = curves[0].GetEndPoint(0);
            var endPt = curves[curves.Count - 1].GetEndPoint(1);

            if ((foldUp && startPt.Z < mainZ - tolFeet) || (!foldUp && startPt.Z > mainZ + tolFeet))
            {
                var cur = rebar.GetHookOrientation(0);
                rebar.SetHookOrientation(0, cur == RebarHookOrientation.Left ? RebarHookOrientation.Right : RebarHookOrientation.Left);
                changed = true;
            }

            if ((foldUp && endPt.Z < mainZ - tolFeet) || (!foldUp && endPt.Z > mainZ + tolFeet))
            {
                var cur = rebar.GetHookOrientation(1);
                rebar.SetHookOrientation(1, cur == RebarHookOrientation.Left ? RebarHookOrientation.Right : RebarHookOrientation.Left);
                changed = true;
            }

            if (changed) _doc.Regenerate();
        }

        private RebarHookType ResolveHookType(string hookName, bool prefer180 = false)
        {
            var hooks = new FilteredElementCollector(_doc)
                .OfClass(typeof(RebarHookType))
                .Cast<RebarHookType>()
                .ToList();
            if (hooks.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(hookName))
            {
                var exact = hooks.FirstOrDefault(h => string.Equals(h.Name, hookName, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
            }

            string targetDeg = prefer180 ? "180" : "90";
            return hooks.FirstOrDefault(h => h.Name.IndexOf("Standard", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                             h.Name.IndexOf(targetDeg, StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? hooks.FirstOrDefault(h => h.Name.IndexOf(targetDeg, StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? hooks[0];
        }

        private List<Curve> BuildCurves(BarCandidate candidate)
        {
            var curves = new List<Curve>();
            foreach (var seg in candidate.CenterlineCurves)
            {
                var p0 = new XYZ(UnitConverter.MmToFeet(seg.Start.X), UnitConverter.MmToFeet(seg.Start.Y), UnitConverter.MmToFeet(seg.Start.Z));
                var p1 = new XYZ(UnitConverter.MmToFeet(seg.End.X), UnitConverter.MmToFeet(seg.End.Y), UnitConverter.MmToFeet(seg.End.Z));
                if (p0.DistanceTo(p1) > _doc.Application.ShortCurveTolerance)
                    curves.Add(Line.CreateBound(p0, p1));
            }
            return curves;
        }

        private static XYZ ComputeCurvePlaneNormal(IReadOnlyList<Curve> curves)
        {
            if (curves.Count >= 2)
            {
                XYZ d0 = curves[0].GetEndPoint(1) - curves[0].GetEndPoint(0);
                for (int i = 1; i < curves.Count; i++)
                {
                    XYZ d1 = curves[i].GetEndPoint(1) - curves[i].GetEndPoint(0);
                    XYZ cross = d0.CrossProduct(d1);
                    if (cross.GetLength() > 1e-6)
                        return cross.Normalize();
                }
            }

            // Single straight horizontal bar: pick a normal perpendicular to the bar direction and in-plane with Z.
            XYZ dir = (curves[0].GetEndPoint(1) - curves[0].GetEndPoint(0)).Normalize();
            XYZ horizNormal = XYZ.BasisZ.CrossProduct(dir);
            return horizNormal.GetLength() > 1e-6 ? horizNormal.Normalize() : XYZ.BasisX;
        }
    }
}

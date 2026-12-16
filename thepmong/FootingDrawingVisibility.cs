using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingVisibility
    {
        internal static bool IsDetailTemplateType(ViewType type) =>
            type == ViewType.Detail || type == ViewType.Section || type == ViewType.Elevation;

        internal static bool IsPlanTemplateType(ViewType type) =>
            type == ViewType.FloorPlan || type == ViewType.EngineeringPlan ||
            type == ViewType.CeilingPlan || type == ViewType.AreaPlan;

        internal static void ApplyTemplate(View view, View template, bool snapshot)
        {
            if (template != null && !view.IsValidViewTemplate(template.Id))
                throw new InvalidOperationException("View Template '" + template.Name + "' (" + template.ViewType +
                    ") không tương thích với view '" + view.Name + "' (" + view.ViewType + ").");
            if (snapshot)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
                if (template != null) view.ApplyViewTemplateParameters(template);
            }
            else if (template != null) view.ViewTemplateId = template.Id;
        }
        internal static bool InLayer(Rebar bar, BoundingBoxXYZ host, bool top)
        {
            string group=ManagedGroup(bar);
            if(group!=null)
            {
                if(group.StartsWith("Top-",StringComparison.Ordinal)) return top;
                if(group.StartsWith("Bottom-",StringComparison.Ordinal)) return !top;
                if(group=="SideTies") return true;
            }
            try
            {
                int position=Enumerable.Range(0,bar.NumberOfBarPositions).First(i=>bar.DoesBarExistAtPosition(i));
                var curves=bar.GetTransformedCenterlineCurves(false,false,true,MultiplanarOption.IncludeAllMultiplanarCurves,position);
                double weight=0, weightedZ=0;
                foreach(Curve curve in curves)
                {
                    var points=curve.Tessellate();
                    for(int i=1;i<points.Count;i++)
                    {
                        XYZ delta=points[i]-points[i-1];double horizontal=Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y);
                        if(horizontal>1e-6 && Math.Abs(delta.Z)<=horizontal*0.05)
                        {weight+=horizontal;weightedZ+=horizontal*(points[i].Z+points[i-1].Z)/2;}
                    }
                }
                if(weight<=1e-6) return true; // Upright/ambiguous bars remain visible rather than being hidden by a guessed layer.
                return top ? weightedZ/weight >= (host.Min.Z+host.Max.Z)/2 : weightedZ/weight < (host.Min.Z+host.Max.Z)/2;
            }
            catch {return true;}
        }
        // Strict membership for 2D Family envelope calculations only. Unlike InLayer(),
        // do not admit ties, side bars, vertical-only bars or uncertain layer identity.
        internal static bool IsPrincipalBarInLayer(Rebar bar, BoundingBoxXYZ host, bool top)
        {
            if (host == null) return false;
            string group;
            try { group = ManagedGroup(bar); }
            catch { return false; }
            if (!string.IsNullOrWhiteSpace(group))
            {
                if (group.StartsWith("Top-", StringComparison.Ordinal)) return top;
                if (group.StartsWith("Bottom-", StringComparison.Ordinal)) return !top;
                return false; // SideTies and any nonprincipal group are not mat reinforcement.
            }
            try
            {
                int position = Enumerable.Range(0, bar.NumberOfBarPositions)
                    .Where(i => bar.DoesBarExistAtPosition(i)).DefaultIfEmpty(-1).First();
                if (position < 0) return false;
                double horizontal = 0, total = 0, zWeighted = 0;
                foreach (Curve curve in bar.GetTransformedCenterlineCurves(false, false, true,
                    MultiplanarOption.IncludeAllMultiplanarCurves, position))
                {
                    var pts = curve.Tessellate();
                    for (int i = 1; i < pts.Count; i++)
                    {
                        XYZ a = pts[i], b = pts[i-1], d = a-b;
                        double length = d.GetLength();
                        if (length < 1e-8) continue;
                        total += length;
                        double projected = Math.Sqrt(d.X*d.X + d.Y*d.Y);
                        if (projected > 1e-8 && Math.Abs(d.Z) <= projected * 0.05)
                        {
                            horizontal += projected;
                            zWeighted += projected * (a.Z+b.Z)/2;
                        }
                    }
                }
                if (horizontal <= 1e-8 || total <= 1e-8 || horizontal / total < 0.5)
                    return false;
                double z = zWeighted / horizontal;
                double midpoint = (host.Min.Z + host.Max.Z)/2;
                double margin = UnitUtils.ConvertToInternalUnits(1, UnitTypeId.Millimeters);
                if (Math.Abs(z-midpoint) <= margin) return false; // ambiguous middle layer
                return top ? z > midpoint : z < midpoint;
            }
            catch { return false; }
        }

        private static string ManagedGroup(Rebar bar)
        {
            if (bar == null) return null;
            var host = bar.Document.GetElement(bar.GetHostId()) as FamilyInstance;
            if (host == null || !global::SDK_HD.KStruct.FootingRebar.FootingRebarHistoryStorage.IsOwned(bar, host)) return null;
            var schema = Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(new Guid("EF7389B2-91F4-4A7A-BF29-56238C352550"));
            if (schema == null) return null;
            var entity = bar.GetEntity(schema);
            if (!entity.IsValid()) return null;
            var field = schema.GetField("Group");
            return field == null ? null : entity.Get<string>(field);
        }
        internal static DrawingViewRange ConfigurePlanRangeAndDisplay(View view, FamilyInstance host,
            IList<BoundingBoxXYZ> extraBoxes = null, IList<string> warnings = null)
        {
            Document doc = view.Document;
            BoundingBoxXYZ hostBox = host.get_BoundingBox(null);
            if (hostBox == null) throw new InvalidOperationException("Không đọc được cao độ móng.");
            Level level = view.GenLevel ?? doc.GetElement(host.LevelId) as Level;
            if (level == null && view is ViewPlan) throw new InvalidOperationException("Không tìm được level cho view range.");
            var boxes = extraBoxes != null && extraBoxes.Count > 0 ? extraBoxes : null;
            double min = boxes != null ? boxes.Min(b => b.Min.Z) : hostBox.Min.Z;
            double max = boxes != null ? boxes.Max(b => b.Max.Z) : hostBox.Max.Z;
            double marginFt = UnitUtils.ConvertToInternalUnits(50, UnitTypeId.Millimeters);
            DrawingViewRange limits = FootingDrawingMath.Range(hostBox.Min.Z, hostBox.Max.Z, min, max,
                level != null ? level.Elevation : 0, marginFt);
            if (view is ViewPlan planView)
            {
                using (PlanViewRange range = planView.GetViewRange())
                {
                    PlanViewPlane[] planes = { PlanViewPlane.TopClipPlane, PlanViewPlane.CutPlane, PlanViewPlane.BottomClipPlane, PlanViewPlane.ViewDepthPlane };
                    double[] offsets = { limits.Top, limits.Cut, limits.Bottom, limits.Depth };
                    bool changed = false;
                    for (int i = 0; i < planes.Length; i++)
                    {
                        ElementId priorLevel = range.GetLevelId(planes[i]);
                        if (priorLevel == PlanViewRange.Current && planView.GenLevel != null) priorLevel = planView.GenLevel.Id;
                        changed |= priorLevel != level.Id || Math.Abs(range.GetOffset(planes[i]) - offsets[i]) > 1e-6;
                        range.SetLevelId(planes[i], level.Id); range.SetOffset(planes[i], offsets[i]);
                    }
                    var errors = planView.CheckPlanViewRangeValidity(range);
                    if (errors.Count > 0) throw new InvalidOperationException("View range không hợp lệ: " + string.Join(", ", errors));
                    if (changed)
                    {
                        try { planView.SetViewRange(range); }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                        { warnings?.Add(view.Name + ": View Template đang khóa View Range; giữ theo template."); }
                    }
                }
            }
            else if (view is ViewSection && view.IsCallout)
            {
                double minZ = Math.Min(hostBox.Min.Z, min) - marginFt;
                double requiredDepth = view.Origin.Z - minZ;
                if (requiredDepth > 1e-6)
                {
                    try
                    {
                        Parameter farClip = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_FAR_CLIPPING);
                        Parameter farOffset = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR);
                        if (farOffset != null && farOffset.StorageType == StorageType.Double && farOffset.AsDouble() + 1e-6 < requiredDepth)
                        {
                            if (farClip != null && !farClip.IsReadOnly && farClip.AsInteger() != 1)
                                farClip.Set(1);
                            if (!farOffset.IsReadOnly)
                                farOffset.Set(requiredDepth);
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings?.Add(view.Name + ": View Template đang khóa Far Clip Offset; giữ theo template."); }
                }
            }
            if (view.Discipline != ViewDiscipline.Structural)
            {
                try { view.Discipline = ViewDiscipline.Structural; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa Discipline; giữ theo template."); }
            }
            if (view.DetailLevel != ViewDetailLevel.Fine)
            {
                try { view.DetailLevel = ViewDetailLevel.Fine; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa Detail Level; giữ theo template."); }
            }
            if (view.AreModelCategoriesHidden)
            {
                try { view.AreModelCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa hiển thị Model Categories."); }
            }
            return limits;
        }
        internal static void UnhideHostRebars(View view, IEnumerable<Rebar> hostBars)
        {
            if (hostBars == null) return;
            var hiddenIds = hostBars.Where(r => r != null && r.IsHidden(view)).Select(r => r.Id).ToList();
            if (hiddenIds.Count > 0) view.UnhideElements(hiddenIds);
        }
        internal static bool IsRingBar(Rebar bar, BoundingBoxXYZ host)
        {
            if (bar == null) return false;
            string group = ManagedGroup(bar);
            if (!string.IsNullOrWhiteSpace(group))
                return string.Equals(group, "SideTies", StringComparison.OrdinalIgnoreCase);

            try
            {
                ElementId shapeId = bar.GetShapeId();
                if (shapeId != null && shapeId != ElementId.InvalidElementId)
                {
                    var shape = bar.Document.GetElement(shapeId) as RebarShape;
                    if (shape != null && shape.RebarStyle == RebarStyle.StirrupTie)
                    {
                        BoundingBoxXYZ rbb = bar.get_BoundingBox(null);
                        if (rbb != null && host != null)
                        {
                            double midZ = (host.Min.Z + host.Max.Z) * 0.5;
                            double barZ = (rbb.Min.Z + rbb.Max.Z) * 0.5;
                            double h = Math.Max(0.1, host.Max.Z - host.Min.Z);
                            return Math.Abs(barZ - midZ) <= h * 0.30;
                        }
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static bool HasRingBars(Document doc, FamilyInstance host, BoundingBoxXYZ hostBox = null)
        {
            if (doc == null || host == null) return false;
            BoundingBoxXYZ box = hostBox ?? host.get_BoundingBox(null);
            return new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Any(r => r.GetHostId() == host.Id && IsRingBar(r, box));
        }

        internal static void ApplyPlanRingUnobscured(View view, FamilyInstance host, IList<string> warnings,
            IEnumerable<Rebar> hostBars = null, BoundingBoxXYZ hostBox = null)
        {
            if (view == null || host == null) return;
            Document doc = view.Document;
            BoundingBoxXYZ box = hostBox ?? host.get_BoundingBox(null);
            var bars = hostBars != null
                ? hostBars.Where(r => r != null).ToList()
                : new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Where(r => r.GetHostId() == host.Id).ToList();
            UnhideHostRebars(view, bars);
            foreach (Rebar rebar in bars)
            {
                bool show = IsRingBar(rebar, box);
                try
                {
                    rebar.SetUnobscuredInView(view, show);
                }
                catch (Exception ex)
                {
                    warnings?.Add((show ? "Không bật" : "Không tắt") +
                        " được View Unobscured cho thép vòng " + rebar.Id.Value + " trong " + view.Name + ": " + ex.Message);
                }
            }
        }

        internal static bool IsColumnStarterBar(Rebar bar, BoundingBoxXYZ footingBox = null)
        {
            if (bar == null) return false;
            string partition = bar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM)?.AsString() ?? string.Empty;
            if (partition.StartsWith("KSTR_V3_", StringComparison.OrdinalIgnoreCase))
                return true;

            Document doc = bar.Document;
            Element host = doc?.GetElement(bar.GetHostId());
            if (host?.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns)
                return true;

            if (footingBox != null)
            {
                BoundingBoxXYZ rbb = bar.get_BoundingBox(null);
                if (rbb != null && rbb.Max.Z > footingBox.Max.Z + UnitUtils.ConvertToInternalUnits(100.0, UnitTypeId.Millimeters))
                    return true;
            }
            return false;
        }

        internal static void ClearColumnBarsUnobscuredInSection(View view, FamilyInstance footing, IList<string> warnings)
        {
            if (view == null || footing == null) return;
            Document doc = view.Document;
            BoundingBoxXYZ footingBox = footing.get_BoundingBox(null);

            var seen = new HashSet<long>();
            var candidates = new List<Rebar>();
            foreach (Rebar r in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Rebar)).Cast<Rebar>())
                if (seen.Add(r.Id.Value)) candidates.Add(r);
            foreach (Rebar r in new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>().Where(x => x.GetHostId() == footing.Id))
                if (seen.Add(r.Id.Value)) candidates.Add(r);

            foreach (Rebar bar in candidates)
            {
                if (!IsColumnStarterBar(bar, footingBox)) continue;
                try
                {
                    bar.SetUnobscuredInView(view, false);
                }
                catch (Exception ex)
                {
                    warnings?.Add("Không tắt được View Unobscured cho thép cột " + bar.Id.Value + " trong " + view.Name + ": " + ex.Message);
                }
            }
        }

        internal static void ClearPlanRebarUnobscured(View view, FamilyInstance host, IList<string> warnings,
            IEnumerable<Rebar> hostBars = null)
        {
            if (view == null || host == null) return;
            Document doc = view.Document;
            var bars = hostBars != null
                ? hostBars.Where(r => r != null).ToList()
                : new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Where(r => r.GetHostId() == host.Id).ToList();
            foreach (Rebar rebar in bars)
            {
                try
                {
                    rebar.SetUnobscuredInView(view, false);
                }
                catch (Exception ex)
                {
                    warnings?.Add("Không tắt được View Unobscured cho thép " + rebar.Id.Value + " trong " + view.Name + ": " + ex.Message);
                }
            }
        }
        internal static void ApplyPlanLayerUnobscured(View view, FamilyInstance host, bool top, IList<string> warnings,
            IEnumerable<Rebar> hostBars = null, BoundingBoxXYZ hostBox = null)
        {
            if (view == null || host == null) return;
            Document doc = view.Document;
            BoundingBoxXYZ box = hostBox ?? host.get_BoundingBox(null);
            if (box == null) return;
            var bars = hostBars != null
                ? hostBars.Where(r => r != null).ToList()
                : new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>()
                    .Where(r => r.GetHostId() == host.Id).ToList();
            foreach (Rebar rebar in bars)
            {
                bool show = InLayer(rebar, box, top);
                try
                {
                    rebar.SetUnobscuredInView(view, show);
                }
                catch (Exception ex)
                {
                    warnings?.Add((show ? "Không bật" : "Không tắt") +
                        " được View Unobscured cho thép " + rebar.Id.Value + " trong " + view.Name + ": " + ex.Message);
                }
            }
        }
        internal static void Configure(View view, FamilyInstance host, bool top, IList<string> warnings)
        {
            Document doc=view.Document;
            var bars=new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>().Where(r=>r.GetHostId()==host.Id).ToList();
            BoundingBoxXYZ hostBox=host.get_BoundingBox(null);
            if(hostBox==null) throw new InvalidOperationException("Không đọc được cao độ móng.");
            var selected=bars.Where(r=>InLayer(r,hostBox,top)).ToList();
            var boxes=selected.Select(r=>r.get_BoundingBox(null)).Where(b=>b!=null).ToList();
            DrawingViewRange limits = ConfigurePlanRangeAndDisplay(view, host, boxes, warnings);
            Level level=view.GenLevel ?? doc.GetElement(host.LevelId) as Level;
            if(view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_Rebar)))
            {
                try { view.SetCategoryHidden(new ElementId(BuiltInCategory.OST_Rebar),false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name + ": View Template đang khóa ẩn category Rebar."); }
            }
            UnhideHostRebars(view, bars);
            var rebarCategoryId = new ElementId(BuiltInCategory.OST_Rebar);
            foreach(ElementId filterId in view.GetFilters())
            {
                if(view.GetFilterVisibility(filterId)) continue;
                Element filter=doc.GetElement(filterId);
                ElementFilter elementFilter = filter is ParameterFilterElement parameterFilter &&
                    parameterFilter.GetCategories().Contains(rebarCategoryId)
                    ? parameterFilter.GetElementFilter()
                    : null;
                bool matches=(elementFilter!=null && selected.Any(r=>elementFilter.PassesFilter(doc,r.Id))) ||
                    (filter is SelectionFilterElement selectionFilter && selected.Any(r=>selectionFilter.GetElementIds().Contains(r.Id)));
                if(matches)
                {
                    try
                    {
                        view.SetFilterVisibility(filterId,true);
                        warnings.Add("Đã bật filter đang ẩn thép trong view "+view.Name+"; template gốc giữ nguyên.");
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings.Add("Filter ẩn thép trong view "+view.Name+" đang bị View Template khóa."); }
                }
            }
            ApplyPlanLayerUnobscured(view, host, top, warnings, bars, hostBox);
            doc.Regenerate();
            if (view is ViewPlan planView)
            {
                bool hasActiveTemplate = planView.ViewTemplateId != ElementId.InvalidElementId;
                using(PlanViewRange actual=planView.GetViewRange())
                {
                    PlanViewPlane[] planes={PlanViewPlane.TopClipPlane,PlanViewPlane.CutPlane,PlanViewPlane.BottomClipPlane,PlanViewPlane.ViewDepthPlane};
                    double[] offsets={limits.Top,limits.Cut,limits.Bottom,limits.Depth};
                    for(int i=0;i<planes.Length;i++)
                    {
                        ElementId actualLevel=actual.GetLevelId(planes[i]);
                        if(actualLevel==PlanViewRange.Current && planView.GenLevel!=null)actualLevel=planView.GenLevel.Id;
                        if(actualLevel!=level.Id || Math.Abs(actual.GetOffset(planes[i])-offsets[i])>1e-6)
                        {
                            if(hasActiveTemplate)
                            {
                                warnings?.Add(planView.Name + ": View Template đang khóa View Range; giữ theo template (có thể cần bật 'Áp template một lần' nếu lớp thép chưa hiện đúng).");
                                break;
                            }
                            throw new InvalidOperationException("Callout/template không nhận view range riêng. Hãy chọn áp template một lần hoặc template khác.");
                        }
                    }
                }
            }
            if(selected.Count>0)
            {
                var visible=new HashSet<ElementId>(new FilteredElementCollector(doc,view.Id).OfClass(typeof(Rebar)).ToElementIds());
                int missing=selected.Count(bar=>!visible.Contains(bar.Id));
                if(missing>0) warnings.Add(view.Name+": "+missing+" nhóm thép vẫn không được view trả về; kiểm tra phase, workset/design option và filter đồ họa.");
            }
            if(selected.Count==0) warnings.Add("Không có Rebar thuộc lớp được chọn trong "+view.Name+"; lệnh không tự sinh thép mới.");
        }
    }
}

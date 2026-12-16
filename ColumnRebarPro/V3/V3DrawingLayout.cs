using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace ColumnRebarPro.V3
{
    internal sealed partial class V3DrawingBuilder
    {
        private List<ElementId> BuildStack(Document doc,IList<V3SegmentWork> works)
        {
            var result=new List<ElementId>();if(!Enabled)return result;
            if(works==null||works.Count==0)return result;
            RemoveExistingKStructV3Sheet(doc, works);
            var sections = BuildSectionViews(doc, works, out ViewSection longitudinal);
            var first = works[0];
            string stackMark=first.Column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string markName=string.IsNullOrWhiteSpace(stackMark)?("C"+first.Column.Id.Value):stackMark.Trim();
            string sheetName=SafeSheetTitle(B("UseMarkForSheetName")?markName:S("SheetName"), 240);
            var sheet=ViewSheet.Create(doc,Id("TitleBlock"));sheet.SheetNumber=SheetNumberFor();
            sheet.Name=sheetName;
            doc.Regenerate();PlaceStack(doc,sheet,longitudinal,sections);
            InspectCompleteSheetLayout(doc, sheet);
            V4SheetOwnership.Stamp(doc, sheet, works);
            result.Add(sheet.Id);return result;
        }

        internal List<View> BuildSectionViews(Document doc, IList<V3SegmentWork> works, out ViewSection longitudinal, bool labelReviewCuts = false)
        {
            var first=works[0];var baseGeometry=first.Geometry;
            XYZ x=baseGeometry.X,y=new XYZ(-x.Y,x.X,0),origin=baseGeometry.Center;
            var points=new List<XYZ>();
            foreach(var w in works)
                foreach(double a in new[]{-w.Geometry.Width/2,w.Geometry.Width/2})
                    foreach(double b in new[]{-w.Geometry.Depth/2,w.Geometry.Depth/2})points.Add(w.Geometry.At(a,b,0)-new XYZ(origin.X,origin.Y,0));
            var ordered=works.OrderBy(w=>w.Geometry.Bottom).ToList();
            double? footingBottomZ = ResolveFootingBottomZ(doc, ordered[0]);
            double bottom=works.Min(w=>w.Geometry.Bottom);
            if(footingBottomZ.HasValue) bottom=Math.Min(bottom, footingBottomZ.Value);
            double top=works.Max(w=>w.Geometry.Top+V3Units.Ft(w.Config.StarterBars
                ? (w.OutgoingStarterLengthMm > 0 ? w.OutgoingStarterLengthMm : w.Config.StarterLength)
                : 0));
            foreach(var bar in new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>())
            {
                string part = bar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM)?.AsString();
                if(!works.Any(w => V3RebarOwnership.Matches(w.Column.Id.Value, part))) continue;
                var box=bar.get_BoundingBox(null);if(box==null)continue;
                foreach(double bx in new[]{box.Min.X,box.Max.X})
                foreach(double by in new[]{box.Min.Y,box.Max.Y})
                foreach(double bz in new[]{box.Min.Z,box.Max.Z})
                {
                    XYZ p=box.Transform.OfPoint(new XYZ(bx,by,bz));
                    points.Add(p-new XYZ(origin.X,origin.Y,0));bottom=Math.Min(bottom,p.Z);top=Math.Max(top,p.Z);
                }
            }
            if(footingBottomZ.HasValue) bottom=Math.Min(bottom, footingBottomZ.Value);
            double minX=points.Min(p=>p.DotProduct(x)),maxX=points.Max(p=>p.DotProduct(x));
            double minY=points.Min(p=>p.DotProduct(y)),maxY=points.Max(p=>p.DotProduct(y));
            var aggregate=new V3Geometry {
                Center=new XYZ(origin.X,origin.Y,0)+x*((minX+maxX)/2)+y*((minY+maxY)/2),X=x,Y=y,
                Width=maxX-minX,Depth=maxY-minY,Bottom=bottom,Top=top
            };
            var overview=new V3SegmentWork {Column=first.Column,Segment=first.Segment,Geometry=aggregate,Config=first.Config};
            longitudinal=Section(doc,overview,"Long",aggregate.Bottom,top);
            string mark=first.Column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string safeMark = SafeDrawingLabel(mark);
            string markName = string.IsNullOrWhiteSpace(safeMark) ? ("C" + first.Column.Id.Value) : safeMark;
            longitudinal.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION)?.Set(string.IsNullOrWhiteSpace(mark)?"MẶT CẮT DỌC TUYẾN CỘT":markName+"_MCD1");
            doc.Regenerate();
            foreach(var w in works) { Annotate(doc,w,longitudinal,"Long"); ZoneDetail(doc,w,longitudinal); StarterDim(doc,w,longitudinal); }
            BreakLines(doc,works,longitudinal);
            DrawBarShapes(doc,works,longitudinal,aggregate);
            FitLongitudinalCrop(doc,longitudinal,aggregate,footingBottomZ);
            var sections=new List<View>();int mcnIndex=1;
            var keepReferenceViewers = new HashSet<long>();
            foreach(var w in ordered)
            {
                // Đoạn cột ngắn (< 1000 mm, ví dụ cột mái) chỉ cắt 1 mặt cắt giữa để tránh 2 ký hiệu chồng sát nhau.
                double height=w.Geometry.Height;
                double inset=Math.Min(V3Units.Ft(100),height*0.12);
                var levels = height < V3Units.Ft(1000)
                    ? new[] { Tuple.Create("MID", w.Geometry.Bottom + height / 2) }
                    : new[] {
                        Tuple.Create("MID", w.Geometry.Bottom + height / 2),
                        Tuple.Create("NODE", w.Geometry.Top - inset)
                    };
                foreach(var level in levels)
                {
                    var cross=Section(doc,w,"Cross",level.Item2,w.Geometry.Top);
                    string crossTitle = markName + "_MCN" + mcnIndex;
                    cross.Name = UniqueViewName(doc, crossTitle);
                    cross.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION)?.Set(crossTitle);
                    doc.Regenerate();Annotate(doc,w,cross,"Cross");
                    var table = B("CrossShowValue") ? FamilySectionTable(doc, w, cross) : null;
                    FitCrop(doc, cross, table);
                    XYZ cut = Project(longitudinal, w.Geometry.At(0, 0, level.Item2));
                    XYZ span = longitudinal.RightDirection *
                        (w.Geometry.Width / 2 + V3DrawStyle.P(longitudinal, 3));
                    var beforeViewers = new HashSet<long>(new FilteredElementCollector(doc, longitudinal.Id)
                        .OfCategory(BuiltInCategory.OST_Viewers).WhereElementIsNotElementType().Select(v => v.Id.Value));
                    ViewSection.CreateReferenceSection(doc, longitudinal.Id, cross.Id, cut - span, cut + span);
                    doc.Regenerate();
                    foreach (Element vw in new FilteredElementCollector(doc, longitudinal.Id)
                        .OfCategory(BuiltInCategory.OST_Viewers).WhereElementIsNotElementType())
                        if (!beforeViewers.Contains(vw.Id.Value)) keepReferenceViewers.Add(vw.Id.Value);
                    if (labelReviewCuts)
                    {
                        // These annotations exist only inside the review transaction, which is rolled back.
                        doc.Create.NewDetailCurve(longitudinal, Line.CreateBound(cut - span, cut + span));
                        ElementId textType = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
                        if (textType == ElementId.InvalidElementId)
                            throw new InvalidOperationException("Project chưa có Text Note Type để đánh dấu mặt cắt trong review.");
                        XYZ labelPosition = cut + longitudinal.RightDirection * V3DrawStyle.P(longitudinal, 1)
                            + longitudinal.UpDirection * V3DrawStyle.P(longitudinal, 2);
                        TextNote.Create(doc, longitudinal.Id, labelPosition, mcnIndex + "-" + mcnIndex, textType);
                    }
                    sections.Add(cross);mcnIndex++;
                }
            }
            // Ẩn các ký hiệu mặt cắt gốc (tránh trùng đôi với ReferenceSection) và ký hiệu từ các sheet/cột khác trong MCD.
            ViewSection longView = longitudinal;
            var extraViewers = new FilteredElementCollector(doc, longView.Id)
                .OfCategory(BuiltInCategory.OST_Viewers).WhereElementIsNotElementType()
                .Where(v => !keepReferenceViewers.Contains(v.Id.Value) && v.CanBeHidden(longView))
                .Select(v => v.Id).ToList();
            if (extraViewers.Count > 0) longView.HideElements(extraViewers);
            return sections;
        }

        // Inspect the completed sheet, including any non-revision schedules.
        private void InspectCompleteSheetLayout(Document doc, ViewSheet sheet)
        {
            doc.Regenerate();
            double pad = V3Units.Ft(12);
            double reserve = V3Units.Ft(double.Parse(S("SheetRightMargin"),
                System.Globalization.CultureInfo.InvariantCulture));
            var outline = sheet.Outline;
            var allowed = new V4SheetLayoutGuard.Rect(outline.Min.U + pad,
                outline.Min.V + pad, outline.Max.U - pad - reserve, outline.Max.V - pad);
            var boxes = new List<V4SheetLayoutGuard.Rect>();
            foreach (var viewport in sheet.GetAllViewports()
                .Select(id => doc.GetElement(id) as Viewport).Where(item => item != null))
            {
                var box = viewport.GetBoxOutline();
                boxes.Add(new V4SheetLayoutGuard.Rect(box.MinimumPoint.X, box.MinimumPoint.Y,
                    box.MaximumPoint.X, box.MaximumPoint.Y));
            }
            foreach (var instance in new FilteredElementCollector(doc)
                .OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>()
                .Where(item => item.OwnerViewId == sheet.Id && !item.IsTitleblockRevisionSchedule))
            {
                var box = instance.get_BoundingBox(sheet);
                if (box == null)
                    throw new InvalidOperationException("Không xác định được phạm vi bảng thống kê trên Sheet.");
                boxes.Add(new V4SheetLayoutGuard.Rect(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y));
            }
            if (V4SheetLayoutGuard.Inspect(allowed, boxes).Count == 0) return;
            const string suffix = " - CẦN CHỈNH VIEWPORT";
            string name = sheet.Name ?? "";
            if (!name.EndsWith(suffix, StringComparison.Ordinal))
                sheet.Name = SafeSheetTitle(name, 240 - suffix.Length) + suffix;
        }

        // Hai chuỗi Dim bên trái cột:
        // - Lớp 1 (trong): Dim trực tiếp từ mặt dầm/chân cột đến các thanh đai kết thúc từng vùng đai (không vẽ Detail Line giả).
        // - Lớp 2 (ngoài): Dim tổng chiều cao tầng trực tiếp vào mặt cột/dầm.
        private void ZoneDetail(Document doc,V3SegmentWork work,View view)
        {
            if(!B("LongShowValue"))return;
            var g=work.Geometry;
            var type=doc.GetElement(Id("LongDimension")) as DimensionType;
            if(type==null)return;

            var faceRefs = CollectHorizontalBoundaryFaceRefs(doc, work, view);
            var stirrupBands = CollectStirrupZoneEndRefs(doc, work, view);

            // Lớp 1 (trong): mặt dầm dưới/chân cột -> đai kết thúc vùng đai dưới -> đai đầu vùng đai trên -> mặt đáy dầm trên -> mặt đỉnh cột/dầm trên.
            var innerPoints = new List<Tuple<double, Reference>>();
            var bottomFace = FindNearestRef(faceRefs, g.Bottom, V3Units.Ft(30));
            if (bottomFace != null) innerPoints.Add(bottomFace);

            if (stirrupBands.Count >= 3)
            {
                // 3 vùng đai: lấy thanh đai trên cùng của vùng dưới và thanh đai dưới cùng của vùng trên.
                innerPoints.Add(stirrupBands[0].Item2);                       // kết thúc vùng đai dưới
                innerPoints.Add(stirrupBands[stirrupBands.Count - 1].Item1);  // bắt đầu vùng đai trên (kết thúc vùng giữa)
            }
            else if (stirrupBands.Count == 2)
            {
                innerPoints.Add(stirrupBands[0].Item2);
            }
            else if (stirrupBands.Count == 1)
            {
                innerPoints.Add(stirrupBands[0].Item2);
            }

            // Nếu có mặt đáy dầm trên nằm trong đoạn cột (dưới g.Top), thêm vào chuỗi lớp 1 để Dim từ đai tới đáy dầm và chiều cao dầm.
            var upperBeamBottom = faceRefs
                .Where(r => r.Item1 < g.Top - V3Units.Ft(50) && r.Item1 > g.Bottom + g.Height * 0.5)
                .OrderByDescending(r => r.Item1)
                .FirstOrDefault();
            if (upperBeamBottom != null) innerPoints.Add(upperBeamBottom);

            var topFace = FindNearestRef(faceRefs, g.Top, V3Units.Ft(30));
            if (topFace != null) innerPoints.Add(topFace);

            CreateDirectVerticalChain(doc, view, g, innerPoints, V3DrawStyle.ZoneChainOffset, type);

            // Lớp 2 (ngoài): tổng chiều cao đoạn cột trực tiếp vào mặt cột/dầm.
            var outerPoints = new List<Tuple<double, Reference>>();
            if (bottomFace != null) outerPoints.Add(bottomFace);
            if (topFace != null) outerPoints.Add(topFace);
            CreateDirectVerticalChain(doc, view, g, outerPoints, V3DrawStyle.TotalChainOffset, type);

            ExtendCropLeft(view,g,V3DrawStyle.TotalChainOffset);
        }

        private static Tuple<double, Reference> FindNearestRef(List<Tuple<double, Reference>> refs, double targetZ, double tol)
        {
            return refs.Where(r => Math.Abs(r.Item1 - targetZ) <= tol)
                .OrderBy(r => Math.Abs(r.Item1 - targetZ))
                .FirstOrDefault();
        }

        // Lấy Reference thật của các mặt nằm ngang (mặt trên/dưới dầm giao với cột và mặt đáy/đỉnh cột).
        private static List<Tuple<double, Reference>> CollectHorizontalBoundaryFaceRefs(Document doc, V3SegmentWork work, View view)
        {
            var result = new List<Tuple<double, Reference>>();
            var g = work.Geometry;
            var opt = new Options { View = view, ComputeReferences = true, IncludeNonVisibleObjects = false };
            double xyTol = V3Units.Ft(100), zTol = V3Units.Ft(100);

            Action<Element> scanFaces = el =>
            {
                if (el == null) return;
                GeometryElement ge = el.get_Geometry(opt);
                if (ge == null) return;
                Action<GeometryElement> walk = null;
                walk = geom =>
                {
                    foreach (GeometryObject obj in geom)
                    {
                        Solid sol = obj as Solid;
                        if (sol != null && sol.Volume > 1e-6)
                        {
                            foreach (Face f in sol.Faces)
                            {
                                PlanarFace pf = f as PlanarFace;
                                if (pf != null && pf.Reference != null && Math.Abs(pf.FaceNormal.Z) > 0.99)
                                    result.Add(Tuple.Create(pf.Origin.Z, pf.Reference));
                            }
                        }
                        GeometryInstance gi = obj as GeometryInstance;
                        if (gi != null) walk(gi.GetInstanceGeometry());
                    }
                };
                walk(ge);
            };

            // Ưu tiên mặt dầm giao với cột trước, sau đó bổ sung mặt cột.
            foreach (Element beam in new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType())
            {
                BoundingBoxXYZ bb = beam.get_BoundingBox(null);
                if (bb == null) continue;
                bool touchesXY = bb.Max.X >= g.Center.X - g.Width / 2 - xyTol && bb.Min.X <= g.Center.X + g.Width / 2 + xyTol &&
                                 bb.Max.Y >= g.Center.Y - g.Depth / 2 - xyTol && bb.Min.Y <= g.Center.Y + g.Depth / 2 + xyTol;
                bool touchesZ = bb.Max.Z >= g.Bottom - zTol && bb.Min.Z <= g.Top + zTol;
                if (touchesXY && touchesZ) scanFaces(beam);
            }
            scanFaces(work.Column);
            return result;
        }

        // Lấy Reference thật của thanh đai thấp nhất (Item1) và cao nhất (Item2) trong mỗi bộ thép đai của đoạn cột.
        private static List<Tuple<Tuple<double, Reference>, Tuple<double, Reference>>> CollectStirrupZoneEndRefs(
            Document doc, V3SegmentWork work, View view)
        {
            var bands = new List<Tuple<Tuple<double, Reference>, Tuple<double, Reference>>>();
            var opt = new Options { View = view, ComputeReferences = true, IncludeNonVisibleObjects = false };
            XYZ right = view.RightDirection.Normalize();
            var stirrups = ColumnRebars(doc, work, view).Where(IsStirrupBar).ToList();

            foreach (Rebar bar in stirrups)
            {
                GeometryElement ge = bar.get_Geometry(opt);
                if (ge == null) continue;
                Tuple<double, Reference> lowest = null, highest = null;
                Action<GeometryElement> walk = null;
                walk = geom =>
                {
                    foreach (GeometryObject obj in geom)
                    {
                        Line ln = obj as Line;
                        if (ln != null && ln.IsBound && ln.Reference != null)
                        {
                            XYZ d = (ln.GetEndPoint(1) - ln.GetEndPoint(0)).Normalize();
                            // Chỉ lấy đoạn đai nằm ngang song song trục ngang view để Dim đứng bắt điểm ổn định.
                            if (Math.Abs(d.Z) < 0.05 && Math.Abs(d.DotProduct(right)) > 0.7)
                            {
                                double z = (ln.GetEndPoint(0).Z + ln.GetEndPoint(1).Z) / 2.0;
                                if (lowest == null || z < lowest.Item1) lowest = Tuple.Create(z, ln.Reference);
                                if (highest == null || z > highest.Item1) highest = Tuple.Create(z, ln.Reference);
                            }
                        }
                        GeometryInstance gi = obj as GeometryInstance;
                        if (gi != null) walk(gi.GetInstanceGeometry());
                    }
                };
                walk(ge);
                if (lowest != null && highest != null)
                    bands.Add(Tuple.Create(lowest, highest));
            }
            return bands.OrderBy(b => b.Item1.Item1).ToList();
        }

        private static void CreateDirectVerticalChain(Document doc, View view, V3Geometry g,
            List<Tuple<double, Reference>> points, double offsetPaper, DimensionType type)
        {
            if (points == null || points.Count < 2 || type == null) return;
            double minGap = V3Units.Ft(15);
            var ordered = new List<Tuple<double, Reference>>();
            foreach (var pt in points.OrderBy(p => p.Item1))
            {
                if (ordered.Count == 0 || pt.Item1 - ordered[ordered.Count - 1].Item1 > minGap)
                    ordered.Add(pt);
            }
            if (ordered.Count < 2) return;

            XYZ edge = Project(view, g.At(0, 0, 0)) - view.RightDirection * (g.Width / 2);
            XYZ lineBase = edge - view.RightDirection * V3DrawStyle.P(view, offsetPaper);
            var references = new ReferenceArray();
            foreach (var pt in ordered) references.Append(pt.Item2);

            Line dimLine = Line.CreateBound(lineBase + XYZ.BasisZ * ordered[0].Item1,
                lineBase + XYZ.BasisZ * ordered[ordered.Count - 1].Item1);
            try
            {
                doc.Create.NewDimension(view, dimLine, references, type);
            }
            catch
            {
                // Nếu một cặp reference không tương thích (hiếm gặp), bỏ qua thay vì sinh DetailLine giả.
            }
        }

        // Thép chờ lên tầng trên: Dim chiều dài thép chờ phía trên đỉnh cột, cùng đường Dim với chuỗi vùng đai.
        private void StarterDim(Document doc,V3SegmentWork work,View view)
        {
            if(!AnnotationEnabled("LongDimensionEnabled", "LongShowValue"))return;
            if(!work.Config.StarterBars)return;
            var g=work.Geometry;
            double starterLength = work.OutgoingStarterLengthMm > 0
                ? work.OutgoingStarterLengthMm : work.Config.StarterLength;
            double lap=V3Units.Ft(starterLength);
            if(lap<doc.Application.ShortCurveTolerance)return;
            ChainLeft(doc,view,g,new[]{g.Top,g.Top+lap},V3DrawStyle.ZoneChainOffset);
        }

        // Một chuỗi Dim dọc: đường Dim cách mép trái cột offsetPaper mm giấy, chân Dim (Detail Line ngắn) tại mép cột.
        private void ChainLeft(Document doc,View view,V3Geometry g,double[] zs,double offsetPaper)
        {
            var type=doc.GetElement(Id("LongDimension")) as DimensionType;
            if(type==null)return;
            XYZ edge=Project(view,g.At(0,0,0))-view.RightDirection*(g.Width/2);
            XYZ line=edge-view.RightDirection*V3DrawStyle.P(view,offsetPaper);
            double tick=V3DrawStyle.P(view,V3DrawStyle.TickLength),tol=doc.Application.ShortCurveTolerance;
            var references=new ReferenceArray();var used=new List<double>();
            foreach(double z in zs.OrderBy(v=>v))
            {
                if(used.Count>0&&Math.Abs(z-used.Last())<tol)continue;
                XYZ face=edge+XYZ.BasisZ*z;
                var stub=doc.Create.NewDetailCurve(view,Line.CreateBound(face-view.RightDirection*tick,face));
                references.Append(stub.GeometryCurve.Reference);used.Add(z);
            }
            if(used.Count<2)return;
            doc.Regenerate();
            doc.Create.NewDimension(view,Line.CreateBound(line+XYZ.BasisZ*used.First(),line+XYZ.BasisZ*used.Last()),references,type);
        }

        private void ExtendCropLeft(View view,V3Geometry g,double offsetPaper)
        {
            XYZ p=Project(view,g.At(0,0,0))-view.RightDirection*(g.Width/2+V3DrawStyle.P(view,offsetPaper+V3DrawStyle.CropMargin));
            var box=view.CropBox;XYZ q=box.Transform.Inverse.OfPoint(p);
            box.Min=new XYZ(Math.Min(box.Min.X,q.X),box.Min.Y,box.Min.Z);view.CropBox=box;
        }

        // Bảng thép dưới mặt cắt: canh mép trái theo mặt cắt, khung đỏ, 3 dòng như bản vẽ mẫu.
        private FamilyInstance FamilySectionTable(Document doc, V3SegmentWork work, View view)
        {
            const string familyOrTypeName = "BS_Rebar_Detail 2D";
            FamilySymbol symbol = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(item => string.Equals(item.FamilyName, familyOrTypeName, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(item.Name, familyOrTypeName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (symbol == null)
                throw new InvalidOperationException(
                    "Project chưa có Detail Family 'BS_Rebar_Detail 2D'. Không dựng bảng bằng TextNote/DetailLine thay thế.");

            if (!symbol.IsActive)
            {
                symbol.Activate();
                doc.Regenerate();
            }

            var c = work.Config;
            bool fixedNumber = c.TieLayout == V3TieLayout.FixedNumber;
            XYZ concreteBottom = Project(view, work.Geometry.At(0, 0, work.Geometry.Bottom)) -
                                 view.UpDirection * (work.Geometry.Depth / 2);
            XYZ anchor = concreteBottom - view.RightDirection * (work.Geometry.Width / 2) -
                         view.UpDirection * V3DrawStyle.P(view, 10);
            FamilyInstance table;
            try
            {
                table = doc.Create.NewFamilyInstance(anchor, symbol, view);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "Không đặt được family bảng 'BS_Rebar_Detail 2D' vào mặt cắt ngang.", ex);
            }

            // Never edit a shared family type used by existing tables. If this family
            // stores table data on its type, give this new table a private type first.
            string[] tableFields = { "Quantity", "Bar Diameter_Main Rebar", "Bar Diameter_StirrupTop&Bot",
                "Bar Diameter_Stirrup Mid", "Spacing_Stirrup Top&Bot", "Spacing_Stirrup Mid", "VNI", "ENG" };
            if (tableFields.Any(name => FindTableParameter(table, name) == null &&
                                       FindTableParameter(table.Symbol, name) != null))
            {
                table.Symbol = (FamilySymbol)table.Symbol.Duplicate("KSTR_Table_" + Guid.NewGuid().ToString("N"));
                doc.Regenerate();
            }

            SetTableNumber(table, "Quantity", c.BarCount, false);
            SetTableNumber(table, "Bar Diameter_Main Rebar", c.MainDiameter, true);
            SetTableNumber(table, "Bar Diameter_StirrupTop&Bot", c.TieDiameter, true);
            SetTableNumber(table, "Bar Diameter_Stirrup Mid", c.TieDiameter, true);
            SetTableStirrupSpacing(table, "Spacing_Stirrup Top&Bot", fixedNumber, c.EndTieCount, c.EndSpacing);
            SetTableStirrupSpacing(table, "Spacing_Stirrup Mid", fixedNumber, c.MidTieCount, c.MidSpacing);
            SetTableBoolean(table, "VNI", true);
            SetTableBoolean(table, "ENG", false);

            // Detail families can have their insertion point away from the top edge.
            doc.Regenerate();
            var bounds = table.get_BoundingBox(view);
            if (bounds == null)
                throw new InvalidOperationException("Không xác định được mép trên của bảng thép.");
            XYZ up = view.UpDirection;
            double actualTop = (from x in new[] { bounds.Min.X, bounds.Max.X }
                                from y in new[] { bounds.Min.Y, bounds.Max.Y }
                                from z in new[] { bounds.Min.Z, bounds.Max.Z }
                                select bounds.Transform.OfPoint(new XYZ(x, y, z)).DotProduct(up)).Max();
            double shift = anchor.DotProduct(up) - actualTop;
            if (Math.Abs(shift) > 1e-8)
                ElementTransformUtils.MoveElement(doc, table.Id, up * shift);
            return table;
        }

        private static void SetTableStirrupSpacing(FamilyInstance table, string name, bool fixedNumber, int count, double spacingMm)
        {
            if (!fixedNumber)
            {
                SetTableNumber(table, name, spacingMm, true);
                return;
            }
            Parameter parameter = RequireTableParameter(table, name);
            if (parameter.StorageType == StorageType.Double)
            {
                var dataType = parameter.Definition.GetDataType();
                bool usesMillimeters = dataType != SpecTypeId.Number &&
                    UnitUtils.IsMeasurableSpec(dataType) &&
                    UnitUtils.IsValidUnit(dataType, UnitTypeId.Millimeters);
                if (usesMillimeters)
                {
                    SetTableNumber(table, name, spacingMm > 0 ? spacingMm : count, true);
                    return;
                }
            }
            SetTableNumber(table, name, count, false);
        }

        private static void SetTableNumber(FamilyInstance table, string name, double value, bool isLength)
        {
            Parameter parameter = RequireTableParameter(table, name);
            if (parameter.StorageType == StorageType.String)
            {
                string text = value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                if (parameter.AsString() == text) return;
                RequireWritableTableParameter(table, parameter, name);
                if (!parameter.Set(text)) throw new InvalidOperationException("Không ghi được tham số bảng: " + name);
                return;
            }
            if (parameter.StorageType == StorageType.Integer)
            {
                if (Math.Abs(value - Math.Round(value)) > 1e-6)
                    throw new InvalidOperationException("Tham số bảng Integer không thể chứa giá trị " + value + ": " + name);
                int integer = checked((int)Math.Round(value));
                if (parameter.AsInteger() == integer && parameter.HasValue) return;
                RequireWritableTableParameter(table, parameter, name);
                if (!parameter.Set(integer)) throw new InvalidOperationException("Không ghi được tham số bảng: " + name);
                return;
            }
            if (parameter.StorageType != StorageType.Double)
                throw new InvalidOperationException("Property bảng không phải Number/Length: " + name);
            var dataType = parameter.Definition.GetDataType();
            bool usesMillimeters = dataType != SpecTypeId.Number &&
                UnitUtils.IsMeasurableSpec(dataType) &&
                UnitUtils.IsValidUnit(dataType, UnitTypeId.Millimeters);
            if (!isLength && dataType != SpecTypeId.Number)
                throw new InvalidOperationException("Tham số số lượng không phải Number: " + name +
                    " (data type: " + dataType.TypeId + ")");
            if (isLength && dataType != SpecTypeId.Number && !usesMillimeters)
                throw new InvalidOperationException("Tham số bảng không hỗ trợ đơn vị mm: " + name +
                    " (data type: " + dataType.TypeId + ")");
            double stored = usesMillimeters
                ? UnitUtils.ConvertToInternalUnits(value, UnitTypeId.Millimeters) : value;
            if (parameter.HasValue && Math.Abs(parameter.AsDouble() - stored) < 1e-8) return;
            RequireWritableTableParameter(table, parameter, name);
            if (!parameter.Set(stored)) throw new InvalidOperationException("Không ghi được tham số bảng: " + name);
        }

        private static void SetTableBoolean(FamilyInstance table, string name, bool value)
        {
            Parameter parameter = RequireTableParameter(table, name);
            if (parameter.StorageType != StorageType.Integer)
                throw new InvalidOperationException("Property bảng không phải Yes/No: " + name);
            int stored = value ? 1 : 0;
            if (parameter.HasValue && parameter.AsInteger() == stored) return;
            RequireWritableTableParameter(table, parameter, name);
            if (!parameter.Set(stored)) throw new InvalidOperationException("Không ghi được tham số bảng: " + name);
        }

        private static Parameter FindTableParameter(Element element, string name)
        {
            var parameters = element.Parameters.Cast<Parameter>().ToList();
            int index = V3TableParameterNames.Find(parameters.Select(p => p.Definition.Name).ToList(), name);
            return index < 0 ? null : parameters[index];
        }

        private static Parameter RequireTableParameter(FamilyInstance table, string name)
        {
            var parameter = FindTableParameter(table, name) ?? FindTableParameter(table.Symbol, name);
            if (parameter != null)
            {
                if (parameter.IsReadOnly) table.Document.Regenerate();
                return parameter;
            }
            string available = string.Join(", ", table.Parameters.Cast<Parameter>()
                .Concat(table.Symbol.Parameters.Cast<Parameter>()).Select(p => p.Definition.Name)
                .Where(n => n.IndexOf("Stirrup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Diameter", StringComparison.OrdinalIgnoreCase) >= 0)
                .Distinct().OrderBy(n => n));
            throw new InvalidOperationException("Family bảng '" + table.Symbol.FamilyName + " : " + table.Symbol.Name +
                "' thiếu tham số '" + name + "' trên cả Instance và Type. Các tham số thép hiện có: " + available);
        }

        private static void RequireWritableTableParameter(FamilyInstance table, Parameter parameter, string name)
        {
            if (parameter.IsReadOnly)
                throw new InvalidOperationException("Family bảng '" + table.Symbol.FamilyName + "': tham số '" +
                    name + "' chỉ đọc/có công thức và giá trị hiện tại không khớp thép cột. Cần sửa tham số đầu vào của family.");
        }

        // Legacy implementation retained for source compatibility only. New
        // sheets use the project family above so its labels and Property values
        // remain controlled by the office template.
        private void LegacyTextSectionTable(Document doc,V3SegmentWork w,View view)
        {
            var c=w.Config;var g=w.Geometry;
            double width=V3DrawStyle.P(view,V3DrawStyle.TableWidth),row=V3DrawStyle.P(view,V3DrawStyle.TableRow);
            double split=V3DrawStyle.TableSplit;
            XYZ at=Project(view,g.At(0,0,g.Bottom+g.Height/2))-view.RightDirection*(g.Width/2)-
                view.UpDirection*(g.Depth/2+V3DrawStyle.P(view,V3DrawStyle.TableGap));
            bool fixedN=c.TieLayout==V3TieLayout.FixedNumber;
            string[,] data={ {"THÉP CHỦ",c.BarCount+"Ø"+c.MainDiameter},
                {"THÉP ĐAI TOP & BOT", "Ø"+c.TieDiameter+(fixedN?" | "+c.EndTieCount+" vị trí/vùng":"a"+c.EndSpacing)},
                {"THÉP ĐAI MID", "Ø"+c.TieDiameter+(fixedN?" | "+c.MidTieCount+" vị trí/vùng":"a"+c.MidSpacing)} };
            var red=V3DrawStyle.Line(doc,"KSTR Bảng đỏ",new Color(255,0,0),2,null);
            for(int r=0;r<=3;r++)
                doc.Create.NewDetailCurve(view,Line.CreateBound(at-view.UpDirection*row*r,at+view.RightDirection*width-view.UpDirection*row*r)).LineStyle=red;
            foreach(double col in new[]{0.0,split,1.0})
                doc.Create.NewDetailCurve(view,Line.CreateBound(at+view.RightDirection*(width*col),at+view.RightDirection*(width*col)-view.UpDirection*row*3)).LineStyle=red;
            for(int r=0;r<3;r++)for(int col=0;col<2;col++)
                TextNote.Create(doc,view.Id,at+view.RightDirection*(width*(col==0?.02:split+.02))-view.UpDirection*(row*(r+.15)),data[r,col],Id("CrossTextType"));
            // Detail lines must lie inside the model crop as well as the annotation region.
            var box=view.CropBox;Transform inverse=box.Transform.Inverse;
            var corners=new[]{at,at+view.RightDirection*width,at-view.UpDirection*row*3,at+view.RightDirection*width-view.UpDirection*row*3}.Select(p=>inverse.OfPoint(p)).ToList();
            box.Min=new XYZ(Math.Min(box.Min.X,corners.Min(p=>p.X))-V3Units.Ft(30),Math.Min(box.Min.Y,corners.Min(p=>p.Y))-V3Units.Ft(30),box.Min.Z);
            box.Max=new XYZ(Math.Max(box.Max.X,corners.Max(p=>p.X))+V3Units.Ft(30),Math.Max(box.Max.Y,corners.Max(p=>p.Y))+V3Units.Ft(30),box.Max.Z);
            view.CropBox=box;
        }

        // Revit 2024 rejects names containing these punctuation/control characters.
        // Keep Unicode Vietnamese letters while replacing invalid punctuation with '-'.
        private static string SafeSheetTitle(string proposed, int maxLength)
        {
            if (maxLength < 1) throw new ArgumentOutOfRangeException(nameof(maxLength));
            var forbidden = new HashSet<char>("{ }[ ]|;<>?`~\\:".Replace(" ", "").ToCharArray());
            var normalized = new string((proposed ?? "").Select(ch =>
                char.IsControl(ch) || forbidden.Contains(ch) ? '-' : ch).ToArray()).Trim();
            if (normalized.Length > maxLength) normalized = normalized.Substring(0, maxLength).Trim();
            if (string.IsNullOrWhiteSpace(normalized))
                throw new InvalidOperationException("Không có tên Sheet hợp lệ sau khi chuẩn hóa.");
            if (!NamingUtils.IsValidName(normalized))
                throw new InvalidOperationException("Tên Sheet vẫn chứa ký tự không được Revit cho phép: " + normalized);
            return normalized;
        }

        private void PlaceStack(Document doc,ViewSheet sheet,View longitudinal,IList<View> sections)
        {
            var bounds=sheet.Outline;
            double pad=V3Units.Ft(12),gap=V3Units.Ft(12);
            double reserve=V3Units.Ft(double.Parse(S("SheetRightMargin"),System.Globalization.CultureInfo.InvariantCulture));
            double left=bounds.Min.U+pad,right=bounds.Max.U-pad-reserve,bottom=bounds.Min.V+pad,top=bounds.Max.V-pad;
            if(right<=left)throw new InvalidOperationException("Vùng chừa khung tên vượt bề rộng sheet.");
            var longPort=Viewport.Create(doc,sheet.Id,longitudinal.Id,XYZ.Zero);
            ApplyViewportType(doc, longPort, "BS - Tên view MB, MĐ");
            var ports=sections.Select(v=>Viewport.Create(doc,sheet.Id,v.Id,XYZ.Zero)).ToList();
            foreach (var p in ports) ApplyViewportType(doc, p, "BS - Tên view MC");
            doc.Regenerate();
            var longBox=longPort.GetBoxOutline();double longWidth=longBox.MaximumPoint.X-longBox.MinimumPoint.X;
            double longHeight=longBox.MaximumPoint.Y-longBox.MinimumPoint.Y;
            var widths=ports.Select(p=>p.GetBoxOutline().MaximumPoint.X-p.GetBoxOutline().MinimumPoint.X).ToList();
            var heights=ports.Select(p=>p.GetBoxOutline().MaximumPoint.Y-p.GetBoxOutline().MinimumPoint.Y).ToList();
            double labelSpace=V3Units.Ft(12),crossWidth=widths.Max();
            longPort.SetBoxCenter(new XYZ(left+longWidth/2,top-longHeight/2,0));
            longPort.get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.Set("1");
            // Bố trí mặt cắt ngang từ bên phải mặt cắt dọc đi sang phải, tự xuống cột kế tiếp để không chồng lên MCD.
            double cursorY = top;
            double currentColLeft = left + longWidth + gap;
            double currentColWidth = 0;
            for (int i = 0; i < ports.Count; i++)
            {
                double hNeeded = heights[i] + labelSpace + gap;
                if (cursorY - hNeeded < bottom && cursorY < top - 0.01)
                {
                    currentColLeft += currentColWidth + gap;
                    currentColWidth = 0;
                    cursorY = top;
                }
                ports[i].SetBoxCenter(new XYZ(currentColLeft + widths[i] / 2, cursorY - heights[i] / 2, 0));
                ports[i].get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.Set((i + 2).ToString());
                currentColWidth = Math.Max(currentColWidth, widths[i]);
                cursorY -= hNeeded;
            }

            // Canh giữa tiêu đề viewport dưới khung view.
            doc.Regenerate();
            CenterViewportTitle(doc, longPort);
            foreach (var port in ports) CenterViewportTitle(doc, port);

            // Validate model viewports against the printable region before commit.
            // The transaction will rollback a stack that does not fit instead of
            // silently leaving cross sections outside the sheet or overlapping.
            doc.Regenerate();
            var viewportRects = new[] { longPort }.Concat(ports).Select(port =>
            {
                Outline box = port.GetBoxOutline();
                return new V4SheetLayoutGuard.Rect(
                    box.MinimumPoint.X, box.MinimumPoint.Y,
                    box.MaximumPoint.X, box.MaximumPoint.Y);
            }).ToList();
            // The operator prefers a generated sheet even when all viewports cannot
            // fit. Inspect the placement but do not roll back for overlap/overflow.
            // All views remain editable in Revit for manual layout corrections.
            var layoutWarnings = V4SheetLayoutGuard.Inspect(
                new V4SheetLayoutGuard.Rect(left, bottom, right, top), viewportRects);
            if (layoutWarnings.Count > 0)
            {
                // Square brackets are forbidden by Revit for element names.
                const string suffix = " - CẦN CHỈNH VIEWPORT";
                string currentName = sheet.Name ?? "";
                sheet.Name = SafeSheetTitle(currentName, 240 - suffix.Length) + suffix;
            }

            // Không tự chèn schedule đầu tiên của project: nó có thể thống kê toàn mô hình,
            // không giới hạn vào tuyến cột đang triển khai. Tạo schedule riêng qua nút nhóm "Tạo thép cột".
        }

        private static void ApplyViewportType(Document doc, Viewport viewport, params string[] preferredNames)
        {
            if (doc == null || viewport == null || preferredNames == null || preferredNames.Length == 0) return;
            var validIds = viewport.GetValidTypes();
            if (validIds == null || validIds.Count == 0) return;
            foreach (string preferred in preferredNames)
            {
                if (string.IsNullOrWhiteSpace(preferred)) continue;
                foreach (ElementId typeId in validIds)
                {
                    Element type = doc.GetElement(typeId);
                    if (type != null && string.Equals(type.Name?.Trim(), preferred.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        if (viewport.GetTypeId() != typeId) viewport.ChangeTypeId(typeId);
                        return;
                    }
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingBeamBreaks
    {
        private static readonly string[] PreferredBreakLineFamilies =
        {
            "BS_BreakLine",
            "@BS-Break Line _Nhieu ty le",
            "_Break Line_MultiScale",
            "_Break Line"
        };

        internal static FamilySymbol Resolve(Document doc, FootingDrawingProfile p, View view = null)
        {
            var candidates = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .Where(s => s.Family != null &&
                    (s.Family.FamilyPlacementType == FamilyPlacementType.CurveBasedDetail ||
                     s.Family.FamilyPlacementType == FamilyPlacementType.ViewBased))
                .ToList();

            if (!string.IsNullOrWhiteSpace(p?.BreakLineFamily))
            {
                FamilySymbol exact = candidates.FirstOrDefault(s =>
                    s.FamilyName == p.BreakLineFamily &&
                    (string.IsNullOrWhiteSpace(p.BreakLineType) || s.Name == p.BreakLineType));
                if (exact != null) return exact;
            }

            string scaleTag = view != null ? ("1-" + Math.Max(1, view.Scale)) : "1-25";
            foreach (string familyName in PreferredBreakLineFamilies)
            {
                var familyMatches = candidates.Where(s =>
                    string.Equals(s.FamilyName, familyName, StringComparison.OrdinalIgnoreCase)).ToList();
                if (familyMatches.Count == 0) continue;
                FamilySymbol byScale = familyMatches.FirstOrDefault(s =>
                    string.Equals(s.Name, scaleTag, StringComparison.OrdinalIgnoreCase) ||
                    (s.Name ?? string.Empty).IndexOf(scaleTag, StringComparison.OrdinalIgnoreCase) >= 0);
                if (byScale != null) return byScale;
                return familyMatches.FirstOrDefault(s =>
                    (s.Name ?? string.Empty).IndexOf("1-25", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (s.Name ?? string.Empty).IndexOf("1-20", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? familyMatches[0];
            }

            var generic = candidates.Where(s =>
                (s.FamilyName ?? string.Empty).IndexOf("Break", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (generic.Count > 0)
            {
                return generic.FirstOrDefault(s =>
                    string.Equals(s.Name, scaleTag, StringComparison.OrdinalIgnoreCase))
                    ?? generic[0];
            }
            return null;
        }

        internal static void Refresh(Document doc,FamilyInstance host,View view,FootingDrawingProfile profile,IList<string> warnings)
        {
            if(!profile.CreateBeamBreakLines){FootingDrawingDetailState.Clear(view,host,"BeamBreak");return;}
            if(double.IsNaN(profile.BreakLinePaddingPaperMm) || double.IsInfinity(profile.BreakLinePaddingPaperMm) || profile.BreakLinePaddingPaperMm<0)
                throw new InvalidOperationException("Khoảng dư Breakline không hợp lệ.");
            FamilySymbol symbol=Resolve(doc,profile,view);
            if(symbol==null){warnings.Add("Chưa chọn/nạp family Breakline cho "+view.Name+"; không tự vẽ ký hiệu thay thế.");return;}
            if(symbol.Family.FamilyPlacementType!=FamilyPlacementType.CurveBasedDetail&&symbol.Family.FamilyPlacementType!=FamilyPlacementType.ViewBased)
                throw new InvalidOperationException("Breakline phải là Detail Item đặt theo đường hoặc điểm.");
            if(!symbol.IsActive){symbol.Activate();doc.Regenerate();}
            IList<CurveLoop> shapes=view.GetCropRegionShapeManager().GetCropShape();
            if(shapes.Count!=1){warnings.Add("Không đặt Breakline cho crop tách vùng: "+view.Name);return;}
            // GetCropShape already returns curves in model/project coordinates.
            var edges=shapes[0].ToList();if(edges.Any(e=>!(e is Line))){warnings.Add("Breakline yêu cầu crop có cạnh thẳng: "+view.Name);return;}
            FootingDrawingDetailState.Clear(view,host,"BeamBreak");
            if(view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden=false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name+": View Template đang khóa ẩn Annotation Categories."); }
            }
            if(view.AreModelCategoriesHidden)
            {
                try { view.AreModelCategoriesHidden=false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name+": View Template đang khóa ẩn Model Categories."); }
            }
            var detailCompCat = new ElementId(BuiltInCategory.OST_DetailComponents);
            if(view.CanCategoryBeHidden(detailCompCat) && view.GetCategoryHidden(detailCompCat))
            {
                try { view.SetCategoryHidden(detailCompCat,false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings?.Add(view.Name+": View Template đang khóa ẩn Detail Items (Breakline)."); }
            }
            XYZ normal=view.ViewDirection.Normalize(),right=view.RightDirection.Normalize(),up=view.UpDirection.Normalize(),origin=view.Origin;
            Func<XYZ,XYZ> project=p=>p-normal*(p-origin).DotProduct(normal);
            Func<XYZ,DrawingPoint2> screen=p=>new DrawingPoint2((p-origin).DotProduct(right),(p-origin).DotProduct(up));
            XYZ center=edges.Select(e=>e.GetEndPoint(0)).Aggregate(XYZ.Zero,(sum,p)=>sum+p)/edges.Count;
            double pad=UnitUtils.ConvertToInternalUnits(profile.BreakLinePaddingPaperMm*view.Scale,UnitTypeId.Millimeters);
            double inset=UnitUtils.ConvertToInternalUnits(1,UnitTypeId.Millimeters);
            var hostBox=host.get_BoundingBox(null);
            foreach(FamilyInstance beam in new FilteredElementCollector(doc,view.Id).OfCategory(BuiltInCategory.OST_StructuralFraming)
                .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(f=>f.StructuralType==Autodesk.Revit.DB.Structure.StructuralType.Beam))
            {
                BoundingBoxXYZ beamBox=beam.get_BoundingBox(null);
                if(!Touches(hostBox,beamBox,UnitUtils.ConvertToInternalUnits(10,UnitTypeId.Millimeters)))continue;
                var triangles=new List<XYZ[]>();
                try{Collect(beam.get_Geometry(new Options{View=view}),triangles,view);}
                catch(Exception ex){warnings.Add("Không cắt được solid dầm "+beam.Id.Value+" theo chiều sâu "+view.Name+": "+ex.Message);continue;}
                foreach(Curve edge in edges)
                {
                    XYZ a=project(edge.GetEndPoint(0)),b=project(edge.GetEndPoint(1));double length=a.DistanceTo(b);
                    if(length<=doc.Application.ShortCurveTolerance)continue;
                    DrawingPoint2 sa=screen(a),sb=screen(b);
                    var spans=new List<DrawingInterval>();
                    foreach(XYZ[] triangle in triangles)
                    {
                        var polygon=ClipToViewDepth(view,triangle);
                        for(int i=1;i+1<polygon.Count;i++)
                        {
                            DrawingInterval? clipped=FootingDrawingMath.ClipTriangle(sa,sb,screen(polygon[0]),screen(polygon[i]),screen(polygon[i+1]));
                            if(clipped.HasValue)spans.Add(clipped.Value);
                        }
                    }
                    foreach(DrawingInterval span in FootingDrawingMath.Merge(spans))
                    {
                        XYZ tangent=(b-a)/length;
                        XYZ inward=normal.CrossProduct(tangent).Normalize();if(inward.DotProduct(center-(a+b)/2)<0)inward=-inward;
                        XYZ start=a+tangent*Math.Max(0,span.Start*length-pad)+inward*inset;
                        XYZ end=a+tangent*Math.Min(length,span.End*length+pad)+inward*inset;
                        if(start.DistanceTo(end)<=doc.Application.ShortCurveTolerance)continue;
                        bool insideLeft=FootingDrawingMath.InteriorOnLeft(sa,sb,screen(center));
                        if((!insideLeft) ^ profile.ReverseBreakLineMask){XYZ swap=start;start=end;end=swap;}
                        using(var sub=new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                FamilyInstance instance=Place(doc,view,symbol,start,end);
                                FootingDrawingDetailState.Mark(instance,host,view,"BeamBreak",beam.UniqueId);
                                if(sub.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Không commit được Breakline.");
                            }
                            catch(Exception ex){if(sub.GetStatus()==TransactionStatus.Started)sub.RollBack();warnings.Add("Breakline dầm "+beam.Id.Value+" / "+view.Name+": "+ex.Message);}
                        }
                    }
                }
            }
        }
        private static FamilyInstance Place(Document doc,View view,FamilySymbol symbol,XYZ a,XYZ b)
        {
            if(symbol.Family.FamilyPlacementType==FamilyPlacementType.CurveBasedDetail)return doc.Create.NewFamilyInstance(Line.CreateBound(a,b),symbol,view);
            XYZ mid=(a+b)/2;FamilyInstance instance=doc.Create.NewFamilyInstance(mid,symbol,view);
            XYZ normal=view.ViewDirection.Normalize(),direction=(b-a).Normalize();
            Transform instT=instance.GetTransform();
            XYZ current=instT.BasisX-normal*instT.BasisX.DotProduct(normal);
            if(current.GetLength()<1e-8) current=instT.BasisY-normal*instT.BasisY.DotProduct(normal);
            if(current.GetLength()<1e-8) current=view.RightDirection-normal*view.RightDirection.DotProduct(normal);
            current=current.Normalize();
            double angle=Math.Atan2(normal.DotProduct(current.CrossProduct(direction)),Math.Max(-1.0,Math.Min(1.0,current.DotProduct(direction))));
            if(Math.Abs(angle)>1e-9) ElementTransformUtils.RotateElement(doc,instance.Id,Line.CreateBound(mid,mid+normal),angle);
            doc.Regenerate();
            BoundingBoxXYZ box=instance.get_BoundingBox(view);
            if(box==null)throw new InvalidOperationException("Không đọc được phạm vi family Breakline.");
            var points=new List<XYZ>();for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++)
                points.Add(box.Transform.OfPoint(new XYZ(x==0?box.Min.X:box.Max.X,y==0?box.Min.Y:box.Max.Y,z==0?box.Min.Z:box.Max.Z)));
            double width=points.Max(p=>p.DotProduct(direction))-points.Min(p=>p.DotProduct(direction));
            if(width+doc.Application.ShortCurveTolerance<a.DistanceTo(b))throw new InvalidOperationException("Family đặt theo điểm chưa đủ rộng che dầm; hãy chọn type lớn hơn hoặc family theo đường.");
            return instance;
        }
        private static IList<XYZ> ClipToViewDepth(View view,XYZ[] triangle)
        {
            if(!(view is ViewSection) || view.IsCallout)return triangle;
            BoundingBoxXYZ crop=view.CropBox;Transform inv=crop.Transform.Inverse;
            var polygon=FootingDrawingMath.ClipDepth(triangle.Select(p=>{XYZ q=inv.OfPoint(p);return new DrawingPoint3(q.X,q.Y,q.Z);}),crop.Min.Z,crop.Max.Z);
            return polygon.Select(p=>crop.Transform.OfPoint(new XYZ(p.X,p.Y,p.Z))).ToList();
        }
        private static bool Touches(BoundingBoxXYZ a,BoundingBoxXYZ b,double tol)=>a!=null&&b!=null&&
            b.Max.X>=a.Min.X-tol&&b.Min.X<=a.Max.X+tol&&b.Max.Y>=a.Min.Y-tol&&b.Min.Y<=a.Max.Y+tol&&b.Max.Z>=a.Min.Z-tol&&b.Min.Z<=a.Max.Z+tol;
        private static void Collect(GeometryElement geometry,List<XYZ[]> triangles,View view)
        {
            if(geometry==null)return;
            foreach(GeometryObject item in geometry)
            {
                if(item is Solid solid&&solid.Volume>1e-9)
                {
                    Solid visible=solid;
                    if(view is ViewSection && !view.IsCallout)
                    {
                        // Clip the solid first, retaining cap faces when both original beam ends lie outside the slab.
                        BoundingBoxXYZ crop=view.CropBox;XYZ z=crop.Transform.BasisZ.Normalize();
                        XYZ low=crop.Transform.OfPoint(new XYZ(0,0,crop.Min.Z)),high=crop.Transform.OfPoint(new XYZ(0,0,crop.Max.Z));
                        visible=BooleanOperationsUtils.CutWithHalfSpace(visible,Plane.CreateByNormalAndOrigin(z,low));
                        if(visible==null||visible.Volume<=1e-9)continue;
                        visible=BooleanOperationsUtils.CutWithHalfSpace(visible,Plane.CreateByNormalAndOrigin(-z,high));
                        if(visible==null||visible.Volume<=1e-9)continue;
                    }
                    foreach(Face face in visible.Faces){Mesh mesh=face.Triangulate();if(mesh==null)continue;for(int i=0;i<mesh.NumTriangles;i++)
                    {MeshTriangle triangle=mesh.get_Triangle(i);triangles.Add(new[]{triangle.get_Vertex(0),triangle.get_Vertex(1),triangle.get_Vertex(2)});}}
                }
                else if(item is GeometryInstance instance)Collect(instance.GetInstanceGeometry(),triangles,view);
            }
        }
    }
}

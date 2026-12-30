using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairExtractionResult
    {
        public Element HostElement { get; set; }
        public List<Element> HostElements { get; } = new List<Element>();
        public StairSystemModel SystemModel { get; set; }
        public List<StairFlightGeometry> Flights { get; set; } = new List<StairFlightGeometry>();
        public string Note { get; set; }
    }

    /// <summary>
    /// Trích xuất hình học Solid 3D từ đối tượng cầu thang trong Revit (1 hoặc nhiều Floor, Model In-Place,
    /// GenericModel, Monolithic Cast-In-Place Stairs), triangulate cả mặt phẳng lẫn mặt cong (Ruled/Cylindrical/Hermite)
    /// và thu thập toàn bộ gối tựa lân cận (Dầm, Sàn, Móng/Đà kiềng, Vách, Cột).
    /// </summary>
    public static class RevitStairSolidExtractor
    {
        private const double FtToMm = 304.8;
        private const double Ft2ToMm2 = 304.8 * 304.8;
        private const double Ft3ToMm3 = 304.8 * 304.8 * 304.8;

        public static StairExtractionResult Extract(Document doc, Element selectedElement)
        {
            if (selectedElement == null) throw new ArgumentNullException(nameof(selectedElement));
            return Extract(doc, new[] { selectedElement });
        }

        public static StairExtractionResult Extract(Document doc, IReadOnlyList<Element> selectedElements)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (selectedElements == null || selectedElements.Count == 0)
                throw new ArgumentNullException(nameof(selectedElements));

            var hosts = ResolveValidRebarHosts(doc, selectedElements, out string note);
            if (hosts.Count == 0)
            {
                return new StairExtractionResult
                {
                    HostElement = null,
                    Note = "Đối tượng được chọn không hỗ trợ đặt cốt thép (RebarHostData.IsValidHost = false) và không tìm thấy bản thang BTCT liền kề."
                };
            }

            var allFaces = new List<PlanarFaceSample>();
            var allMeshes = new List<SubSolidMeshMm>();

            foreach (var host in hosts)
            {
                bool isArchStair = host is Stairs || host is StairsRun || host is StairsLanding;
                ExtractMeshesAndFacesMm(host, isArchStair, allMeshes, allFaces);
            }

            var supports = ExtractNearbySupportsMm(doc, hosts);
            var systemModel = new StairSolidAnalyzer().AnalyzeSystem(allFaces, supports, allMeshes);
            foreach (var h in hosts)
                systemModel.HostElementIds.Add(h.Id.Value);

            return new StairExtractionResult
            {
                HostElement = hosts[0],
                SystemModel = systemModel,
                Flights = systemModel.Flights,
                Note = note
            }.AlsoAddHosts(hosts);
        }

        private static StairExtractionResult AlsoAddHosts(this StairExtractionResult res, IEnumerable<Element> hosts)
        {
            res.HostElements.AddRange(hosts);
            return res;
        }

        public static Element ResolveValidRebarHost(Document doc, Element selected, out string note)
        {
            var list = ResolveValidRebarHosts(doc, new[] { selected }, out note);
            return list.FirstOrDefault();
        }

        public static List<Element> ResolveValidRebarHosts(
            Document doc,
            IReadOnlyList<Element> selectedElements,
            out string note)
        {
            var notes = new List<string>();
            var resolved = new Dictionary<long, Element>();

            foreach (var selected in selectedElements)
            {
                if (selected == null) continue;

                // Nếu người dùng chọn Stairs / StairsRun / StairsLanding (thang kiến trúc hoặc Monolithic Stair),
                // luôn ưu tiên kiểm tra xem bên dưới/trùng vị trí có Bản thang BTCT (OST_Floors / OST_GenericModel) hay không.
                if (selected is Stairs || selected is StairsRun || selected is StairsLanding)
                {
                    Element structuralTwin = FindOverlappingStructuralStairHost(doc, selected);
                    if (structuralTwin != null)
                    {
                        resolved[structuralTwin.Id.Value] = structuralTwin;
                        notes.Add($"Đã tự động ánh xạ sang bản thang BTCT '{structuralTwin.Name}' (ID {structuralTwin.Id.Value}) thay cho thang kiến trúc '{selected.Name}'.");
                        continue;
                    }
                }

                var hostData = RebarHostData.GetRebarHostData(selected);
                if (hostData != null && hostData.IsValidHost())
                {
                    resolved[selected.Id.Value] = selected;
                    continue;
                }

                Element fallback = FindOverlappingStructuralStairHost(doc, selected);
                if (fallback != null)
                {
                    resolved[fallback.Id.Value] = fallback;
                    notes.Add($"Đã tự động ánh xạ sang bản thang BTCT '{fallback.Name}' (ID {fallback.Id.Value}) vì '{selected.Name}' không phải Rebar Host.");
                }
            }

            note = notes.Count > 0 ? string.Join(" ", notes.Distinct()) : null;
            return resolved.Values.ToList();
        }

        private static Element FindOverlappingStructuralStairHost(Document doc, Element selected)
        {
            BoundingBoxXYZ bb = selected.get_BoundingBox(null);
            if (bb == null) return null;

            var outline = new Outline(bb.Min - new XYZ(1.0, 1.0, 1.5), bb.Max + new XYZ(1.0, 1.0, 1.5));
            var filter = new BoundingBoxIntersectsFilter(outline);

            var candidates = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .WherePasses(filter)
                .Where(e => e.Id != selected.Id
                    && e.Category != null
                    && (e.Category.Id.Value == (long)BuiltInCategory.OST_Floors
                        || e.Category.Id.Value == (long)BuiltInCategory.OST_GenericModel))
                .ToList();

            Element bestCand = null;
            double bestScore = 0.0;

            foreach (var cand in candidates)
            {
                var chd = RebarHostData.GetRebarHostData(cand);
                if (chd == null || !chd.IsValidHost()) continue;

                BoundingBoxXYZ cbb = cand.get_BoundingBox(null);
                if (cbb == null) continue;

                double overlapVol = ComputeBoxOverlapVolume(bb, cbb);
                if (overlapVol <= 1e-3) continue;

                var tempMeshes = new List<SubSolidMeshMm>();
                var tempFaces = new List<PlanarFaceSample>();
                ExtractMeshesAndFacesMm(cand, false, tempMeshes, tempFaces);

                bool hasStairInclinedOrCurved = tempFaces.Any(f =>
                    (f.Normal.Z < -0.15 && f.Normal.Z > -0.96 && f.AreaMm2 >= 60000.0)
                    || (f.IsCurvedFace && f.AreaMm2 >= 100000.0));

                if (hasStairInclinedOrCurved && overlapVol > bestScore)
                {
                    bestScore = overlapVol;
                    bestCand = cand;
                }
            }

            return bestCand;
        }

        private static double ComputeBoxOverlapVolume(BoundingBoxXYZ a, BoundingBoxXYZ b)
        {
            double dx = Math.Max(0.0, Math.Min(a.Max.X, b.Max.X) - Math.Max(a.Min.X, b.Min.X));
            double dy = Math.Max(0.0, Math.Min(a.Max.Y, b.Max.Y) - Math.Max(a.Min.Y, b.Min.Y));
            double dz = Math.Max(0.0, Math.Min(a.Max.Z, b.Max.Z) - Math.Max(a.Min.Z, b.Min.Z));
            return dx * dy * dz;
        }

        private static void ExtractMeshesAndFacesMm(
            Element element,
            bool filterThinFinishSolids,
            List<SubSolidMeshMm> meshes,
            List<PlanarFaceSample> faces)
        {
            var opt = new Options
            {
                ComputeReferences = false,
                DetailLevel = ViewDetailLevel.Fine,
                IncludeNonVisibleObjects = false
            };

            GeometryElement geom = element.get_Geometry(opt);
            if (geom == null) return;

            int subSolidCounter = 0;
            CollectFromGeometry(geom, element.Id.Value, filterThinFinishSolids, ref subSolidCounter, meshes, faces);
        }

        private static void CollectFromGeometry(
            GeometryElement geom,
            long hostIdValue,
            bool filterThinFinishSolids,
            ref int subSolidCounter,
            List<SubSolidMeshMm> meshes,
            List<PlanarFaceSample> faces)
        {
            foreach (GeometryObject obj in geom)
            {
                if (obj is GeometryInstance gi)
                {
                    GeometryElement instGeom = gi.GetInstanceGeometry();
                    if (instGeom != null)
                        CollectFromGeometry(instGeom, hostIdValue, filterThinFinishSolids, ref subSolidCounter, meshes, faces);
                    continue;
                }

                if (obj is Solid solid && solid.Volume > 1e-6)
                {
                    var solidPts = new List<Point3Mm>();
                    foreach (Edge edge in solid.Edges)
                    {
                        foreach (XYZ p in edge.Tessellate())
                            solidPts.Add(new Point3Mm(p.X * FtToMm, p.Y * FtToMm, p.Z * FtToMm));
                    }
                    if (solidPts.Count == 0) continue;

                    double minX = solidPts.Min(p => p.X), maxX = solidPts.Max(p => p.X);
                    double minY = solidPts.Min(p => p.Y), maxY = solidPts.Max(p => p.Y);
                    double minZ = solidPts.Min(p => p.Z), maxZ = solidPts.Max(p => p.Z);
                    double volMm3 = solid.Volume * Ft3ToMm3;

                    // Lọc bỏ tấm đá ốp / lớp hoàn thiện mặt bậc mỏng (<= 45mm) trên thang kiến trúc
                    if (filterThinFinishSolids && (maxZ - minZ) <= 48.0 && volMm3 < 2.5e7)
                        continue;

                    int subIdx = ++subSolidCounter;
                    var subMesh = new SubSolidMeshMm
                    {
                        HostElementIdValue = hostIdValue,
                        SubSolidIndex = subIdx,
                        VolumeMm3 = volMm3,
                        MinMm = new Point3Mm(minX, minY, minZ),
                        MaxMm = new Point3Mm(maxX, maxY, maxZ)
                    };

                    foreach (Face face in solid.Faces)
                    {
                        // 1. Triangulate mọi loại mặt (Planar, Ruled, Cylindrical, Hermite, Revolved)
                        Mesh revitMesh = null;
                        try { revitMesh = face.Triangulate(0.4); } catch { }
                        if (revitMesh == null)
                        {
                            try { revitMesh = face.Triangulate(); } catch { }
                        }

                        if (revitMesh != null)
                        {
                            for (int i = 0; i < revitMesh.NumTriangles; i++)
                            {
                                MeshTriangle mt = revitMesh.get_Triangle(i);
                                var a = mt.get_Vertex(0);
                                var b = mt.get_Vertex(1);
                                var c = mt.get_Vertex(2);
                                subMesh.Triangles.Add(new MeshTriangleMm(
                                    new Point3Mm(a.X * FtToMm, a.Y * FtToMm, a.Z * FtToMm),
                                    new Point3Mm(b.X * FtToMm, b.Y * FtToMm, b.Z * FtToMm),
                                    new Point3Mm(c.X * FtToMm, c.Y * FtToMm, c.Z * FtToMm)));
                            }
                        }

                        // 2. Thu thập mẫu Face (cả Planar lẫn Curved)
                        var pts = new List<Point3Mm>();
                        foreach (EdgeArray loop in face.EdgeLoops)
                        {
                            foreach (Edge edge in loop)
                            {
                                foreach (XYZ p in edge.Tessellate())
                                    pts.Add(new Point3Mm(p.X * FtToMm, p.Y * FtToMm, p.Z * FtToMm));
                            }
                        }

                        if (pts.Count < 3) continue;

                        PlanarFace pf = face as PlanarFace;
                        Point3Mm originMm;
                        Vector3Mm normal;
                        bool isCurved = pf == null;

                        if (pf != null)
                        {
                            originMm = new Point3Mm(pf.Origin.X * FtToMm, pf.Origin.Y * FtToMm, pf.Origin.Z * FtToMm);
                            normal = new Vector3Mm(pf.FaceNormal.X, pf.FaceNormal.Y, pf.FaceNormal.Z).Normalize();
                        }
                        else
                        {
                            BoundingBoxUV uv = face.GetBoundingBox();
                            UV midUv = new UV(0.5 * (uv.Min.U + uv.Max.U), 0.5 * (uv.Min.V + uv.Max.V));
                            XYZ evalPt = face.Evaluate(midUv);
                            XYZ evalN = face.ComputeNormal(midUv);
                            originMm = new Point3Mm(evalPt.X * FtToMm, evalPt.Y * FtToMm, evalPt.Z * FtToMm);
                            normal = new Vector3Mm(evalN.X, evalN.Y, evalN.Z).Normalize();
                        }

                        var sample = new PlanarFaceSample
                        {
                            HostElementIdValue = hostIdValue,
                            SubSolidIndex = subIdx,
                            OriginMm = originMm,
                            Normal = normal,
                            AreaMm2 = face.Area * Ft2ToMm2,
                            IsCurvedFace = isCurved,
                            SurfaceTypeName = face.GetType().Name,
                            BoundaryPointsMm = pts
                        };

                        subMesh.Faces.Add(sample);
                        faces.Add(sample);
                    }

                    meshes.Add(subMesh);
                }
            }
        }

        private static List<BeamSupportBoxMm> ExtractNearbySupportsMm(Document doc, IReadOnlyList<Element> hosts)
        {
            var result = new List<BeamSupportBoxMm>();
            var hostIds = new HashSet<long>(hosts.Select(h => h.Id.Value));

            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            bool hasBox = false;

            foreach (var h in hosts)
            {
                BoundingBoxXYZ bb = h.get_BoundingBox(null);
                if (bb == null) continue;
                hasBox = true;
                minX = Math.Min(minX, bb.Min.X);
                minY = Math.Min(minY, bb.Min.Y);
                minZ = Math.Min(minZ, bb.Min.Z);
                maxX = Math.Max(maxX, bb.Max.X);
                maxY = Math.Max(maxY, bb.Max.Y);
                maxZ = Math.Max(maxZ, bb.Max.Z);
            }
            if (!hasBox) return result;

            var outline = new Outline(new XYZ(minX - 2.0, minY - 2.0, minZ - 2.0), new XYZ(maxX + 2.0, maxY + 2.0, maxZ + 2.0));
            var filter = new BoundingBoxIntersectsFilter(outline);

            var supportCats = new[]
            {
                BuiltInCategory.OST_StructuralFraming,
                BuiltInCategory.OST_Floors,
                BuiltInCategory.OST_StructuralFoundation,
                BuiltInCategory.OST_Walls,
                BuiltInCategory.OST_StructuralColumns
            };
            var catFilter = new ElementMulticategoryFilter(supportCats);

            var elements = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .WherePasses(catFilter)
                .WherePasses(filter)
                .Where(e => !hostIds.Contains(e.Id.Value))
                .ToList();

            foreach (Element el in elements)
            {
                var rhd = RebarHostData.GetRebarHostData(el);
                if (rhd == null || !rhd.IsValidHost()) continue;

                BoundingBoxXYZ bbb = el.get_BoundingBox(null);
                if (bbb == null) continue;

                long catId = el.Category?.Id.Value ?? 0;
                SupportKind kind = SupportKind.Beam;
                if (catId == (long)BuiltInCategory.OST_Floors) kind = SupportKind.FloorSlab;
                else if (catId == (long)BuiltInCategory.OST_StructuralFoundation) kind = SupportKind.Foundation;
                else if (catId == (long)BuiltInCategory.OST_Walls) kind = SupportKind.Wall;
                else if (catId == (long)BuiltInCategory.OST_StructuralColumns) kind = SupportKind.Column;

                result.Add(new BeamSupportBoxMm
                {
                    ElementIdValue = el.Id.Value,
                    Kind = kind,
                    Name = el.Name,
                    MinMm = new Point3Mm(bbb.Min.X * FtToMm, bbb.Min.Y * FtToMm, bbb.Min.Z * FtToMm),
                    MaxMm = new Point3Mm(bbb.Max.X * FtToMm, bbb.Max.Y * FtToMm, bbb.Max.Z * FtToMm)
                });
            }

            return result;
        }
    }
}

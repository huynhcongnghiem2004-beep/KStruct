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
        public List<StairFlightGeometry> Flights { get; set; } = new List<StairFlightGeometry>();
        public string Note { get; set; }
    }

    /// <summary>
    /// Trích xuất hình học Solid 3D từ đối tượng cầu thang trong Revit (Model In-Place Floors,
    /// Sloped Floor, GenericModel hoặc Monolithic Stairs) và tìm Host Rebar hợp lệ.
    /// </summary>
    public static class RevitStairSolidExtractor
    {
        private const double FtToMm = 304.8;
        private const double Ft2ToMm2 = 304.8 * 304.8;

        public static StairExtractionResult Extract(Document doc, Element selectedElement)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (selectedElement == null) throw new ArgumentNullException(nameof(selectedElement));

            Element host = ResolveValidRebarHost(doc, selectedElement, out string note);
            if (host == null)
            {
                return new StairExtractionResult
                {
                    HostElement = null,
                    Note = "Đối tượng được chọn không hỗ trợ đặt cốt thép (RebarHostData.IsValidHost = false) và không tìm thấy bản thang BTCT liền kề."
                };
            }

            var faces = ExtractPlanarFacesMm(host);
            var beams = ExtractNearbyBeamsMm(doc, host);
            var flights = new StairSolidAnalyzer().Analyze(faces, beams);

            return new StairExtractionResult
            {
                HostElement = host,
                Flights = flights,
                Note = note
            };
        }

        public static Element ResolveValidRebarHost(Document doc, Element selected, out string note)
        {
            note = null;
            var hostData = RebarHostData.GetRebarHostData(selected);
            if (hostData != null && hostData.IsValidHost())
                return selected;

            // Nếu người dùng chọn nhầm lớp bậc hoàn thiện (OST_Stairs / StairsRun không host được thép),
            // tự động dò tìm bản thang BTCT (Model In-Place Floors / GenericModel / Floor) nằm trùng BoundingBox.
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
                        || e.Category.Id.Value == (long)BuiltInCategory.OST_GenericModel
                        || e.Category.Id.Value == (long)BuiltInCategory.OST_Stairs))
                .ToList();

            foreach (var cand in candidates)
            {
                var chd = RebarHostData.GetRebarHostData(cand);
                if (chd == null || !chd.IsValidHost()) continue;

                var faces = ExtractPlanarFacesMm(cand);
                if (faces.Any(f => f.Normal.Z < -0.15 && f.Normal.Z > -0.96 && f.AreaMm2 >= 150000.0))
                {
                    note = $"Đã tự động ánh xạ sang bản thang BTCT '{cand.Name}' (ID {cand.Id.Value}) vì đối tượng '{selected.Name}' chỉ là lớp bậc hoàn thiện.";
                    return cand;
                }
            }

            return null;
        }

        private static List<PlanarFaceSample> ExtractPlanarFacesMm(Element element)
        {
            var result = new List<PlanarFaceSample>();
            var opt = new Options
            {
                ComputeReferences = false,
                DetailLevel = ViewDetailLevel.Fine,
                IncludeNonVisibleObjects = false
            };

            GeometryElement geom = element.get_Geometry(opt);
            if (geom == null) return result;

            CollectFacesFromGeometry(geom, result);
            return result;
        }

        private static void CollectFacesFromGeometry(GeometryElement geom, List<PlanarFaceSample> result)
        {
            foreach (GeometryObject obj in geom)
            {
                if (obj is GeometryInstance gi)
                {
                    GeometryElement instGeom = gi.GetInstanceGeometry();
                    if (instGeom != null)
                        CollectFacesFromGeometry(instGeom, result);
                    continue;
                }

                if (obj is Solid solid && solid.Volume > 1e-6)
                {
                    foreach (Face face in solid.Faces)
                    {
                        if (!(face is PlanarFace pf)) continue;

                        var pts = new List<Point3Mm>();
                        foreach (EdgeArray loop in pf.EdgeLoops)
                        {
                            foreach (Edge edge in loop)
                            {
                                var tess = edge.Tessellate();
                                foreach (XYZ p in tess)
                                {
                                    pts.Add(new Point3Mm(p.X * FtToMm, p.Y * FtToMm, p.Z * FtToMm));
                                }
                            }
                        }

                        if (pts.Count < 3) continue;

                        result.Add(new PlanarFaceSample
                        {
                            OriginMm = new Point3Mm(pf.Origin.X * FtToMm, pf.Origin.Y * FtToMm, pf.Origin.Z * FtToMm),
                            Normal = new Vector3Mm(pf.FaceNormal.X, pf.FaceNormal.Y, pf.FaceNormal.Z).Normalize(),
                            AreaMm2 = pf.Area * Ft2ToMm2,
                            BoundaryPointsMm = pts
                        });
                    }
                }
            }
        }

        private static List<BeamSupportBoxMm> ExtractNearbyBeamsMm(Document doc, Element host)
        {
            var result = new List<BeamSupportBoxMm>();
            BoundingBoxXYZ bb = host.get_BoundingBox(null);
            if (bb == null) return result;

            var outline = new Outline(bb.Min - new XYZ(2.0, 2.0, 2.0), bb.Max + new XYZ(2.0, 2.0, 2.0));
            var filter = new BoundingBoxIntersectsFilter(outline);

            var beams = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .WherePasses(filter)
                .ToElements();

            foreach (Element beam in beams)
            {
                BoundingBoxXYZ bbb = beam.get_BoundingBox(null);
                if (bbb == null) continue;
                result.Add(new BeamSupportBoxMm
                {
                    ElementIdValue = beam.Id.Value,
                    MinMm = new Point3Mm(bbb.Min.X * FtToMm, bbb.Min.Y * FtToMm, bbb.Min.Z * FtToMm),
                    MaxMm = new Point3Mm(bbb.Max.X * FtToMm, bbb.Max.Y * FtToMm, bbb.Max.Z * FtToMm)
                });
            }

            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public sealed class StairDetailSectionResult
    {
        public ViewSection SectionView { get; set; }
        public int DimensionsCreated { get; set; }
        public int SpotElevationsCreated { get; set; }
        public int TagsCreated { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Tự động tạo mặt cắt chi tiết dọc vế thang (ViewFamily.Detail - BS-17-MC-Thang Bộ),
    /// gắn View Template (BS-28-MC-Thang Bộ), Dim kích thước, SpotElevation và Tag thép L-leader 90°.
    /// </summary>
    public static class StairDetailSectionService
    {
        private const double MmToFt = 1.0 / 304.8;

        public static ViewFamilyType FindDefaultDetailViewType(Document doc)
        {
            var types = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .Where(t => t.ViewFamily == ViewFamily.Detail)
                .ToList();

            return types.FirstOrDefault(t => t.Name.IndexOf("BS-17-MC-Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? types.FirstOrDefault(t => t.Name.IndexOf("Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? types.FirstOrDefault();
        }

        public static View FindDefaultStairViewTemplate(Document doc)
        {
            var templates = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate && (v.ViewType == ViewType.Detail || v.ViewType == ViewType.Section))
                .ToList();

            return templates.FirstOrDefault(t => t.Name.IndexOf("BS-28-MC-Thang", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? templates.FirstOrDefault(t => t.Name.IndexOf("MC THANG", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static StairDetailSectionResult CreateFlightDetailSection(
            Document doc,
            Element host,
            StairFlightGeometry flight,
            ViewFamilyType detailType,
            View viewTemplate)
        {
            var res = new StairDetailSectionResult();
            if (detailType == null)
            {
                res.Warnings.Add("Không tìm thấy ViewFamilyType dạng Detail trong dự án.");
                return res;
            }

            // Hệ trục mặt cắt dọc vế thang:
            // RightDirection = RunDir (trái -> phải theo hướng đi lên)
            // UpDirection = BasisZ
            // ViewDirection = RightDirection x UpDirection = -WidthDir (nhìn vuông góc vào vế)
            XYZ rightDir = new XYZ(flight.RunDir.X, flight.RunDir.Y, 0).Normalize();
            XYZ upDir = XYZ.BasisZ;
            XYZ viewDir = rightDir.CrossProduct(upDir).Normalize();

            double uPadStart = Math.Max(600.0, flight.StartLandingLengthMm + 350.0);
            double uPadEnd = Math.Max(700.0, flight.EndLandingLengthMm + 350.0);
            double minU = -uPadStart * MmToFt;
            double maxU = (flight.HorizontalRunLengthMm + uPadEnd) * MmToFt;

            double minZ = -550.0 * MmToFt;
            double maxZ = (flight.EndTopZMm - flight.SoffitStartCenterMm.Z + 650.0) * MmToFt;

            double halfDepth = Math.Max(0.45 * flight.WidthMm * MmToFt, 0.5);

            XYZ origin = new XYZ(
                flight.SoffitStartCenterMm.X * MmToFt,
                flight.SoffitStartCenterMm.Y * MmToFt,
                flight.SoffitStartCenterMm.Z * MmToFt);

            var box = new BoundingBoxXYZ
            {
                Transform = Transform.Identity,
                Min = new XYZ(minU, minZ, -halfDepth),
                Max = new XYZ(maxU, maxZ, halfDepth)
            };

            Transform t = Transform.Identity;
            t.Origin = origin;
            t.BasisX = rightDir;
            t.BasisY = upDir;
            t.BasisZ = viewDir;
            box.Transform = t;

            string desiredName = SanitizeViewName($"MC THANG - {host.Name} - VẾ {flight.FlightIndex}");
            var existingView = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSection))
                .Cast<ViewSection>()
                .FirstOrDefault(v => string.Equals(v.Name, desiredName, StringComparison.OrdinalIgnoreCase));

            if (existingView != null && doc.ActiveView?.Id != existingView.Id)
            {
                try { doc.Delete(existingView.Id); } catch { }
            }

            ViewSection section = ViewSection.CreateDetail(doc, detailType.Id, box);
            if (section == null)
            {
                res.Warnings.Add($"Không thể tạo Detail Section cho vế {flight.FlightIndex}.");
                return res;
            }

            section.Name = BuildUniqueViewName(doc, desiredName);

            if (viewTemplate != null)
            {
                try
                {
                    section.ViewTemplateId = viewTemplate.Id;
                }
                catch (Exception ex)
                {
                    res.Warnings.Add("Không gắn được View Template: " + ex.Message);
                }
            }
            else
            {
                section.Scale = 25;
                section.DetailLevel = ViewDetailLevel.Fine;
            }

            res.SectionView = section;
            doc.Regenerate();

            // 1. Tạo Dim kích thước ngang (2 lớp: thành phần & tổng) + chiều dày bản thang
            res.DimensionsCreated += CreateStairDimensions(doc, section, flight, origin, rightDir, upDir, viewDir);

            // 2. Đặt SpotElevation tại chân thang & chiếu nghỉ/đỉnh thang
            res.SpotElevationsCreated += CreateStairSpotElevations(doc, section, host, flight, viewDir);

            // 3. Tag các thanh thép thuộc vế này với L-leader 90°
            res.TagsCreated += CreateRebarTags(doc, section, host.Id, flight);

            return res;
        }

        private static string SanitizeViewName(string raw)
        {
            return raw.Replace(':', '-').Replace('/', '-').Replace('{', '(').Replace('}', ')');
        }

        private static string BuildUniqueViewName(Document doc, string baseName)
        {
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name),
                StringComparer.OrdinalIgnoreCase);

            string clean = SanitizeViewName(baseName);
            if (!existing.Contains(clean)) return clean;

            for (int i = 2; i < 100; i++)
            {
                string candidate = $"{clean} ({i})";
                if (!existing.Contains(candidate)) return candidate;
            }
            return clean + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static int CreateStairDimensions(
            Document doc,
            ViewSection view,
            StairFlightGeometry g,
            XYZ origin,
            XYZ rightDir,
            XYZ upDir,
            XYZ viewDir)
        {
            int count = 0;
            // Đặt mặt phẳng phác thảo trùng mặt phẳng nhìn của View để tạo DetailCurve cho Dim
            Plane sketchPlaneDef = Plane.CreateByNormalAndOrigin(viewDir, origin);
            SketchPlane sp = SketchPlane.Create(doc, sketchPlaneDef);
            view.SketchPlane = sp;

            double L = g.HorizontalRunLengthMm * MmToFt;
            double startLand = g.StartLandingLengthMm * MmToFt;
            double endLand = g.EndLandingLengthMm * MmToFt;
            double zTopMax = (g.EndTopZMm - g.SoffitStartCenterMm.Z) * MmToFt;

            // Tọa độ các mốc ngang cần Dim: [-startLand (nếu có), 0, L, L + endLand (nếu có)]
            var uMarks = new List<double>();
            if (startLand > 100 * MmToFt) uMarks.Add(-startLand);
            uMarks.Add(0.0);
            uMarks.Add(L);
            if (endLand > 100 * MmToFt) uMarks.Add(L + endLand);

            // Tạo các đường gióng ẩn/nhỏ để lấy Reference tạo Dim chuẩn xác tuyệt đối
            double zRefBase = -150 * MmToFt;
            double zDimTier1 = zTopMax + 250 * MmToFt;
            double zDimTier2 = zTopMax + 500 * MmToFt;

            var refArrayTier1 = new ReferenceArray();
            var refArrayTier2 = new ReferenceArray();

            for (int i = 0; i < uMarks.Count; i++)
            {
                double u = uMarks[i];
                XYZ p1 = origin + rightDir * u + upDir * zRefBase;
                XYZ p2 = origin + rightDir * u + upDir * (zTopMax + 120 * MmToFt);
                DetailCurve dc = doc.Create.NewDetailCurve(view, Line.CreateBound(p1, p2));
                if (dc?.GeometryCurve?.Reference != null)
                {
                    refArrayTier1.Append(dc.GeometryCurve.Reference);
                    if (i == 0 || i == uMarks.Count - 1)
                        refArrayTier2.Append(dc.GeometryCurve.Reference);
                }
            }

            if (refArrayTier1.Size >= 2)
            {
                Line dimLine1 = Line.CreateBound(
                    origin + rightDir * uMarks.First() + upDir * zDimTier1,
                    origin + rightDir * uMarks.Last() + upDir * zDimTier1);
                if (doc.Create.NewDimension(view, dimLine1, refArrayTier1) != null) count++;
            }

            if (refArrayTier2.Size >= 2 && uMarks.Count > 2)
            {
                Line dimLine2 = Line.CreateBound(
                    origin + rightDir * uMarks.First() + upDir * zDimTier2,
                    origin + rightDir * uMarks.Last() + upDir * zDimTier2);
                if (doc.Create.NewDimension(view, dimLine2, refArrayTier2) != null) count++;
            }

            // Dim chiều dày bản thang hb ở giữa vế
            double uMid = 0.5 * L;
            double zSoffitMid = 0.5 * g.RiseHeightMm * MmToFt;
            XYZ nSlab = new XYZ(g.SlabUpNormal.X, g.SlabUpNormal.Y, g.SlabUpNormal.Z).Normalize();
            XYZ pBot = origin + rightDir * uMid + upDir * zSoffitMid;
            XYZ pTop = pBot + nSlab * (g.WaistThicknessMm * MmToFt);
            XYZ perpAlongSlope = new XYZ(rightDir.X * g.SlopeCos, rightDir.Y * g.SlopeCos, g.SlopeSin).Normalize();

            DetailCurve dcBot = doc.Create.NewDetailCurve(view, Line.CreateBound(pBot - perpAlongSlope * 0.15, pBot + perpAlongSlope * 0.15));
            DetailCurve dcTop = doc.Create.NewDetailCurve(view, Line.CreateBound(pTop - perpAlongSlope * 0.15, pTop + perpAlongSlope * 0.15));
            if (dcBot?.GeometryCurve?.Reference != null && dcTop?.GeometryCurve?.Reference != null)
            {
                var thickRefs = new ReferenceArray();
                thickRefs.Append(dcBot.GeometryCurve.Reference);
                thickRefs.Append(dcTop.GeometryCurve.Reference);
                Line thickDimLine = Line.CreateBound(pBot + perpAlongSlope * 0.35, pTop + perpAlongSlope * 0.35);
                if (doc.Create.NewDimension(view, thickDimLine, thickRefs) != null) count++;
            }

            return count;
        }

        private static int CreateStairSpotElevations(
            Document doc,
            ViewSection view,
            Element host,
            StairFlightGeometry g,
            XYZ viewDir)
        {
            int count = 0;
            var opt = new Options
            {
                ComputeReferences = true,
                DetailLevel = ViewDetailLevel.Fine,
                IncludeNonVisibleObjects = false
            };

            GeometryElement geom = host.get_Geometry(opt);
            if (geom == null) return 0;

            var topFaces = new List<PlanarFace>();
            CollectTopHorizontalFaces(geom, topFaces);
            if (topFaces.Count == 0) return 0;

            // Tìm mặt ngang trên gần cao độ StartTopZMm và EndTopZMm
            var targets = new List<(double uOffsetMm, double targetZMm)>
            {
                (-Math.Min(250.0, g.StartLandingLengthMm * 0.5), g.StartTopZMm),
                (g.HorizontalRunLengthMm + Math.Max(250.0, g.EndLandingLengthMm * 0.5), g.EndTopZMm)
            };

            foreach (var tgt in targets)
            {
                XYZ probe = new XYZ(
                    (g.SoffitStartCenterMm.X + g.RunDir.X * tgt.uOffsetMm) * MmToFt,
                    (g.SoffitStartCenterMm.Y + g.RunDir.Y * tgt.uOffsetMm) * MmToFt,
                    tgt.targetZMm * MmToFt);

                PlanarFace best = topFaces
                    .Where(f => f.Reference != null && Math.Abs(f.Origin.Z * 304.8 - tgt.targetZMm) < 120.0)
                    .OrderBy(f => f.Project(probe)?.Distance ?? double.MaxValue)
                    .FirstOrDefault();

                if (best == null) continue;

                IntersectionResult proj = best.Project(probe);
                XYZ origin = proj != null ? proj.XYZPoint : best.Origin;
                XYZ bend = origin + XYZ.BasisZ * (250.0 * MmToFt);
                XYZ end = bend + new XYZ(g.RunDir.X, g.RunDir.Y, 0).Normalize() * (350.0 * MmToFt);

                try
                {
                    SpotDimension spot = doc.Create.NewSpotElevation(view, best.Reference, origin, bend, end, origin, true);
                    if (spot != null) count++;
                }
                catch
                {
                    // Bỏ qua nếu vị trí nằm ngoài biên chiếu của face trong view
                }
            }

            return count;
        }

        private static void CollectTopHorizontalFaces(GeometryElement geom, List<PlanarFace> output)
        {
            foreach (GeometryObject obj in geom)
            {
                if (obj is GeometryInstance gi)
                {
                    var inst = gi.GetInstanceGeometry();
                    if (inst != null) CollectTopHorizontalFaces(inst, output);
                }
                else if (obj is Solid s && s.Volume > 1e-6)
                {
                    foreach (Face f in s.Faces)
                    {
                        if (f is PlanarFace pf && pf.FaceNormal.Z > 0.95 && pf.Reference != null)
                            output.Add(pf);
                    }
                }
            }
        }

        private static int CreateRebarTags(Document doc, ViewSection view, ElementId hostId, StairFlightGeometry g)
        {
            // Kiểm tra xem dự án có Family Tag cốt thép (OST_RebarTags) hay không
            bool hasTagType = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .WhereElementIsElementType()
                .Any();
            if (!hasTagType) return 0;

            string partKey = RevitStairRebarBuilder.BuildPartitionKey(hostId, g.FlightIndex);
            var rebars = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Rebar))
                .Cast<Rebar>()
                .Where(r =>
                {
                    Parameter p = r.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
                    return p != null && string.Equals(p.AsString(), partKey, StringComparison.Ordinal);
                })
                .ToList();

            if (rebars.Count == 0) return 0;

            int tagged = 0;
            double legFt = 10.0 * view.Scale * MmToFt; // Chân ngang L-leader chuẩn 10 x ViewScale
            XYZ rightDir = new XYZ(g.RunDir.X, g.RunDir.Y, 0).Normalize();

            int slot = 0;
            foreach (Rebar rebar in rebars)
            {
                BoundingBoxXYZ rbb = rebar.get_BoundingBox(view);
                if (rbb == null) continue;

                XYZ anchor = 0.5 * (rbb.Min + rbb.Max);
                // Xếp tầng leader L 90 độ xen kẽ lên/xuống để không đè chữ
                double zSign = (slot % 2 == 0) ? 1.0 : -1.0;
                XYZ elbow = anchor + XYZ.BasisZ * (zSign * (350.0 + slot * 120.0) * MmToFt);
                XYZ head = elbow + rightDir * legFt;

                try
                {
                    IndependentTag tag = IndependentTag.Create(
                        doc,
                        view.Id,
                        new Reference(rebar),
                        true,
                        TagMode.TM_ADDBY_CATEGORY,
                        TagOrientation.Horizontal,
                        head);

                    if (tag != null)
                    {
                        tag.LeaderEndCondition = LeaderEndCondition.Free;
                        tag.SetLeaderElbow(new Reference(rebar), elbow);
                        tag.SetLeaderEnd(new Reference(rebar), anchor);
                        tagged++;
                    }
                }
                catch
                {
                    // Bỏ qua nếu thanh không hiển thị cắt qua view
                }
                slot++;
            }

            return tagged;
        }
    }
}

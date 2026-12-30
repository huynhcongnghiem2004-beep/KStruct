using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Bộ phân tích hình học đa hình thái cho mọi dạng cầu thang BTCT tại Việt Nam:
    /// - Vế nghiêng phẳng (1 vế, 2 vế chữ U/L, 3 vế, nhiều tầng, vế ngắn 2-3 bậc, vế vát xéo/biến thiên bề rộng)
    /// - Cổ giật cấp đứng chữ Z (chiếu nghỉ chẻ quạt nhà phố)
    /// - Bản chiếu nghỉ / chiếu tới 2 phương
    /// - Dầm limon / cạp dầm nghiêng đúc liền
    /// - Thang Zig-Zag (bản gấp khúc bậc thang)
    /// - Thang Cong / Xoắn ốc / Chiếu nghỉ đáy xoắn (RuledFace / CylindricalFace / HermiteFace)
    /// </summary>
    public sealed class StairSolidAnalyzer
    {
        private const double MinInclinedAbsNz = 0.15;
        private const double MaxInclinedAbsNz = 0.96;
        private const double MinHorizontalAbsNz = 0.96;
        private const double DefaultWaistThicknessMm = 120.0;
        private const double DefaultLandingThicknessMm = 120.0;
        private const double MinFlightAreaMm2 = 55000.0; // 0.055 m2 để bắt được cả vế ngắn 2-3 bậc

        public List<StairFlightGeometry> Analyze(
            IReadOnlyList<PlanarFaceSample> faces,
            IReadOnlyList<BeamSupportBoxMm> nearbyBeams = null)
        {
            return AnalyzeSystem(faces, nearbyBeams, null).Flights;
        }

        public StairSystemModel AnalyzeSystem(
            IReadOnlyList<PlanarFaceSample> faces,
            IReadOnlyList<BeamSupportBoxMm> nearbySupports = null,
            IReadOnlyList<SubSolidMeshMm> meshes = null)
        {
            var model = new StairSystemModel();
            if (faces == null || faces.Count == 0)
                return model;

            var supports = nearbySupports ?? Array.Empty<BeamSupportBoxMm>();
            model.Supports.AddRange(supports);
            if (meshes != null)
                model.Meshes.AddRange(meshes);

            // 1. Tách Dầm Limon / Cạp Dầm đúc liền (nếu có nhiều SubSolid hoặc sườn hẹp sâu)
            var stringerSubSolidKeys = new HashSet<(long hostId, int subIdx)>();
            DetectIntegralStringerBeams(faces, meshes, model, stringerSubSolidKeys);

            var slabFaces = faces
                .Where(f => f != null && !stringerSubSolidKeys.Contains((f.HostElementIdValue, f.SubSolidIndex)))
                .ToList();

            var soffits = slabFaces
                .Where(f => !f.IsCurvedFace
                    && f.AreaMm2 >= MinFlightAreaMm2
                    && f.Normal.Z < -MinInclinedAbsNz
                    && f.Normal.Z > -MaxInclinedAbsNz
                    && f.BoundaryPointsMm != null
                    && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var topInclinedFaces = slabFaces
                .Where(f => !f.IsCurvedFace
                    && f.AreaMm2 >= MinFlightAreaMm2
                    && f.Normal.Z > MinInclinedAbsNz
                    && f.Normal.Z < MaxInclinedAbsNz
                    && f.BoundaryPointsMm != null
                    && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var horizontalDownFaces = slabFaces
                .Where(f => !f.IsCurvedFace && f.Normal.Z <= -MinHorizontalAbsNz && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var horizontalUpFaces = slabFaces
                .Where(f => !f.IsCurvedFace && f.Normal.Z >= MinHorizontalAbsNz && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            // 2. Phân tích từng vế thang nghiêng phẳng
            foreach (var soffit in soffits)
            {
                var flight = BuildFlightFromSoffit(
                    soffit,
                    topInclinedFaces,
                    horizontalUpFaces,
                    horizontalDownFaces,
                    supports,
                    meshes);

                if (flight != null)
                    model.Flights.Add(flight);
            }

            // Sắp xếp vế theo cao độ chân vế tăng dần
            model.Flights.Sort((a, b) =>
            {
                int cmp = Math.Round(a.SoffitStartCenterMm.Z, 1).CompareTo(Math.Round(b.SoffitStartCenterMm.Z, 1));
                if (cmp != 0) return cmp;
                cmp = Math.Round(a.SoffitStartCenterMm.Y, 1).CompareTo(Math.Round(b.SoffitStartCenterMm.Y, 1));
                if (cmp != 0) return cmp;
                return Math.Round(a.SoffitStartCenterMm.X, 1).CompareTo(Math.Round(b.SoffitStartCenterMm.X, 1));
            });

            for (int i = 0; i < model.Flights.Count; i++)
                model.Flights[i].FlightIndex = i + 1;

            // 3. Phân tích Bản chiếu nghỉ 2 phương độc lập
            DetectLandingSlabs(horizontalUpFaces, horizontalDownFaces, supports, model);

            // 4. Phân tích Thang Zig-Zag (nếu có SubSolid chỉ gồm các bậc gấp khúc ngang-đứng)
            DetectZigZagFlights(slabFaces, supports, model);

            // 5. Phân tích Thang Cong / Xoắn ốc / Chiếu nghỉ đáy xoắn
            DetectCurvedAndWarpedFlights(slabFaces, meshes, model);

            return model;
        }

        private static void DetectIntegralStringerBeams(
            IReadOnlyList<PlanarFaceSample> faces,
            IReadOnlyList<SubSolidMeshMm> meshes,
            StairSystemModel model,
            HashSet<(long hostId, int subIdx)> stringerKeys)
        {
            var groups = faces
                .Where(f => f != null && f.SubSolidIndex > 0)
                .GroupBy(f => (f.HostElementIdValue, f.SubSolidIndex))
                .ToList();

            if (groups.Count <= 1) return;

            // Kiểm tra xem có ít nhất 1 sub-solid dạng bản rộng (>= 450mm) không
            bool hasWideSlab = false;
            var candidateStats = new List<(long hostId, int subIdx, PlanarFaceSample soffit, double width, double depth, List<PlanarFaceSample> subFaces)>();

            foreach (var grp in groups)
            {
                var subFaces = grp.ToList();
                var soffit = subFaces
                    .Where(f => !f.IsCurvedFace && f.Normal.Z < -MinInclinedAbsNz && f.Normal.Z > -MaxInclinedAbsNz && f.AreaMm2 >= MinFlightAreaMm2)
                    .OrderByDescending(f => f.AreaMm2)
                    .FirstOrDefault();

                if (soffit == null) continue;

                var runDir = new Vector3Mm(soffit.Normal.X, soffit.Normal.Y, 0).Normalize();
                if (runDir.Length < 1e-6) continue;
                var widthDir = new Vector3Mm(-runDir.Y, runDir.X, 0).Normalize();

                var allPts = subFaces.SelectMany(f => f.BoundaryPointsMm).ToList();
                double minV = allPts.Min(p => widthDir.Dot(p));
                double maxV = allPts.Max(p => widthDir.Dot(p));
                double width = maxV - minV;

                // Đo chiều cao tiết diện lớn nhất vuông góc phương nghiêng hoặc thẳng đứng
                double maxSideDepth = 0;
                var sideFaces = subFaces.Where(f => Math.Abs(f.Normal.Z) < 0.1 && Math.Abs(f.Normal.Dot(widthDir)) > 0.85).ToList();
                if (sideFaces.Count > 0)
                {
                    var sf = sideFaces.OrderByDescending(f => f.AreaMm2).First();
                    double uSpan = sf.BoundaryPointsMm.Max(p => runDir.Dot(p)) - sf.BoundaryPointsMm.Min(p => runDir.Dot(p));
                    if (uSpan > 200.0)
                        maxSideDepth = Math.Min(450.0, Math.Max(220.0, (sf.AreaMm2 / uSpan) * 1.15));
                }

                if (width >= 450.0)
                    hasWideSlab = true;

                candidateStats.Add((grp.Key.HostElementIdValue, grp.Key.SubSolidIndex, soffit, width, maxSideDepth, subFaces));
            }

            if (!hasWideSlab) return;

            int beamIdx = 0;
            foreach (var c in candidateStats)
            {
                if (c.width >= 100.0 && c.width <= 360.0)
                {
                    stringerKeys.Add((c.hostId, c.subIdx));

                    var runDir = new Vector3Mm(c.soffit.Normal.X, c.soffit.Normal.Y, 0).Normalize();
                    var widthDir = new Vector3Mm(-runDir.Y, runDir.X, 0).Normalize();
                    var allPts = c.subFaces.SelectMany(f => f.BoundaryPointsMm).ToList();
                    double midV = 0.5 * (allPts.Min(p => widthDir.Dot(p)) + allPts.Max(p => widthDir.Dot(p)));

                    var beam = new StairStringerBeamGeometry
                    {
                        BeamIndex = ++beamIdx,
                        HostElementIdValue = c.hostId,
                        SubSolidIndex = c.subIdx,
                        WidthMm = Math.Round(c.width, 1),
                        DepthMm = c.depth > 150.0 ? Math.Round(c.depth, 1) : 300.0,
                        RunDir = runDir,
                        WidthDir = widthDir,
                        HasReEntrantCorner = true
                    };

                    // Trích xuất đường tim đáy và đỉnh dầm theo mặt cắt giữa dầm
                    var subMeshes = meshes?.Where(m => m.HostElementIdValue == c.hostId && m.SubSolidIndex == c.subIdx).ToList();
                    if (subMeshes != null && subMeshes.Count > 0)
                    {
                        var origin = new Point3Mm(widthDir.X * midV, widthDir.Y * midV, 0);
                        var loops = ConcreteSectionSlicer.SliceMeshesWithPlane(subMeshes, origin, widthDir, runDir, new Vector3Mm(0, 0, 1));
                        if (loops.Count > 0)
                        {
                            var mainLoop = loops.OrderByDescending(l => l.Count).First();
                            double uMin = mainLoop.Min(p => p.X);
                            double uMax = mainLoop.Max(p => p.X);
                            int samples = 8;
                            for (int s = 0; s <= samples; s++)
                            {
                                double u = uMin + (uMax - uMin) * s / samples;
                                if (ConcreteSectionSlicer.TryGetIntervalAtX(mainLoop, u, out double zBot, out double zTop))
                                {
                                    beam.BottomSpinePointsMm.Add(new Point3Mm(runDir.X * u + widthDir.X * midV, runDir.Y * u + widthDir.Y * midV, zBot));
                                    beam.TopSpinePointsMm.Add(new Point3Mm(runDir.X * u + widthDir.X * midV, runDir.Y * u + widthDir.Y * midV, zTop));
                                }
                            }
                        }
                    }

                    if (beam.BottomSpinePointsMm.Count < 2)
                    {
                        // Fallback từ soffit
                        double minU = c.soffit.BoundaryPointsMm.Min(p => runDir.Dot(p));
                        double maxU = c.soffit.BoundaryPointsMm.Max(p => runDir.Dot(p));
                        var pStart = ProjectToSoffitPlane(runDir, widthDir, c.soffit.OriginMm, c.soffit.Normal, minU, midV);
                        var pEnd = ProjectToSoffitPlane(runDir, widthDir, c.soffit.OriginMm, c.soffit.Normal, maxU, midV);
                        beam.BottomSpinePointsMm.Add(pStart);
                        beam.BottomSpinePointsMm.Add(pEnd);
                        beam.TopSpinePointsMm.Add(new Point3Mm(pStart.X, pStart.Y, pStart.Z + beam.DepthMm));
                        beam.TopSpinePointsMm.Add(new Point3Mm(pEnd.X, pEnd.Y, pEnd.Z + beam.DepthMm));
                    }

                    model.StringerBeams.Add(beam);
                }
            }
        }

        private static StairFlightGeometry BuildFlightFromSoffit(
            PlanarFaceSample soffit,
            IReadOnlyList<PlanarFaceSample> topInclinedFaces,
            IReadOnlyList<PlanarFaceSample> horizontalUpFaces,
            IReadOnlyList<PlanarFaceSample> horizontalDownFaces,
            IReadOnlyList<BeamSupportBoxMm> supports,
            IReadOnlyList<SubSolidMeshMm> meshes)
        {
            var n = soffit.Normal.Normalize();
            var runDir = new Vector3Mm(n.X, n.Y, 0).Normalize();
            if (runDir.Length < 1e-6)
                return null;

            var widthDir = new Vector3Mm(-runDir.Y, runDir.X, 0).Normalize();
            double slopeAngle = Math.Acos(Math.Min(1.0, Math.Abs(n.Z)));
            var slabUpNormal = (-n).Normalize();

            double minU = double.MaxValue, maxU = double.MinValue;
            double minV = double.MaxValue, maxV = double.MinValue;
            double minZ = double.MaxValue, maxZ = double.MinValue;

            foreach (var pt in soffit.BoundaryPointsMm)
            {
                double u = runDir.Dot(pt);
                double v = widthDir.Dot(pt);
                if (u < minU) minU = u;
                if (u > maxU) maxU = u;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
                if (pt.Z < minZ) minZ = pt.Z;
                if (pt.Z > maxZ) maxZ = pt.Z;
            }

            double horizLen = maxU - minU;
            double width = maxV - minV;
            double rise = maxZ - minZ;

            if (horizLen < 180.0 || width < 300.0)
                return null;

            double midV = 0.5 * (minV + maxV);
            var soffitStart = ProjectToSoffitPlane(runDir, widthDir, soffit.OriginMm, n, minU, midV);
            var soffitEnd = ProjectToSoffitPlane(runDir, widthDir, soffit.OriginMm, n, maxU, midV);

            double waistThickness = EstimateWaistThickness(
                soffit, slabUpNormal, runDir, widthDir, minU, maxU, minV, maxV,
                topInclinedFaces, horizontalUpFaces);

            double verticalThickness = waistThickness / Math.Max(0.25, Math.Cos(slopeAngle));

            DetectLandingAndSupport(
                isEnd: false,
                boundaryU: minU,
                boundaryZ: soffitStart.Z,
                midV: midV,
                halfWidth: 0.5 * width,
                defaultThickness: waistThickness,
                runDir: runDir,
                widthDir: widthDir,
                horizontalUpFaces: horizontalUpFaces,
                horizontalDownFaces: horizontalDownFaces,
                supports: supports,
                out double startLandingLen,
                out double startLandingThick,
                out double startTopZ,
                out bool hasStartBeam,
                out double startBeamW,
                out double startBeamD,
                out SupportKind startSupportKind,
                out BeamSupportBoxMm startSupportBox);

            DetectLandingAndSupport(
                isEnd: true,
                boundaryU: maxU,
                boundaryZ: soffitEnd.Z,
                midV: midV,
                halfWidth: 0.5 * width,
                defaultThickness: waistThickness,
                runDir: runDir,
                widthDir: widthDir,
                horizontalUpFaces: horizontalUpFaces,
                horizontalDownFaces: horizontalDownFaces,
                supports: supports,
                out double endLandingLen,
                out double endLandingThick,
                out double endTopZ,
                out bool hasEndBeam,
                out double endBeamW,
                out double endBeamD,
                out SupportKind endSupportKind,
                out BeamSupportBoxMm endSupportBox);

            if (double.IsNaN(startTopZ))
                startTopZ = soffitStart.Z + verticalThickness;
            if (double.IsNaN(endTopZ))
                endTopZ = soffitEnd.Z + verticalThickness;

            // Cắt lát Solid thực tế tại mặt cắt giữa vế (midV)
            var concreteLoop = new List<Point2Mm>();
            double startVertStep = 0;
            double endVertStep = 0;
            double stemThick = waistThickness;

            if (meshes != null && meshes.Count > 0)
            {
                var targetMeshes = meshes
                    .Where(m => m.HostElementIdValue == soffit.HostElementIdValue
                        && (soffit.SubSolidIndex == 0 || m.SubSolidIndex == soffit.SubSolidIndex))
                    .ToList();
                if (targetMeshes.Count == 0) targetMeshes = meshes.ToList();

                var loops = ConcreteSectionSlicer.SliceMeshesWithPlane(
                    targetMeshes,
                    soffitStart,
                    widthDir,
                    runDir,
                    new Vector3Mm(0, 0, 1));

                var matchedLoop = loops
                    .Where(l => l.Count >= 3 && l.Max(p => p.X) >= -100 && l.Min(p => p.X) <= horizLen + 100)
                    .OrderByDescending(l => l.Max(p => p.X) - l.Min(p => p.X))
                    .FirstOrDefault();

                if (matchedLoop != null)
                {
                    // Chuyển Y từ tọa độ tương đối (so với soffitStart.Z) sang cao độ Z tuyệt đối (mm)
                    // để đồng bộ với hệ tọa độ (u, z) của StairRebarPlanner.
                    concreteLoop = matchedLoop
                        .Select(pt => new Point2Mm(pt.X, pt.Y + soffitStart.Z))
                        .ToList();
                    // Kiểm tra cổ giật cấp đứng chữ Z tại đầu dưới (u gần 0) và đầu trên (u gần horizLen)
                    if (ConcreteSectionSlicer.TryGetIntervalAtX(concreteLoop, 15.0, out double zB0, out double zT0))
                    {
                        double h0 = zT0 - zB0;
                        if (h0 > verticalThickness + 90.0)
                            startVertStep = Math.Round(h0 - verticalThickness, 1);
                    }
                    if (ConcreteSectionSlicer.TryGetIntervalAtX(concreteLoop, horizLen - 15.0, out double zBL, out double zTL))
                    {
                        double hL = zTL - zBL;
                        if (hL > verticalThickness + 90.0)
                            endVertStep = Math.Round(hL - verticalThickness, 1);
                    }
                }
            }

            // Phân tích biên mặt bằng (u_local, v_local) để phát hiện vế xéo / biến thiên bề rộng
            var planPoly = BuildPlanPolygonLocal(soffit.BoundaryPointsMm, runDir, widthDir, minU, midV);
            bool isVaryingWidth = CheckVaryingWidthOrSkewed(planPoly, horizLen, width);

            // Đếm số bậc nếu có mặt bậc nằm ngang
            var treadFaces = horizontalUpFaces
                .Where(f =>
                {
                    if (f.BoundaryPointsMm.Count == 0) return false;
                    double avgU = f.BoundaryPointsMm.Average(p => runDir.Dot(p));
                    double avgV = f.BoundaryPointsMm.Average(p => widthDir.Dot(p));
                    double z = f.OriginMm.Z;
                    return avgU >= minU - 50 && avgU <= maxU + 50
                        && avgV >= minV - 50 && avgV <= maxV + 50
                        && z > soffitStart.Z + 50 && z <= endTopZ + 50
                        && f.AreaMm2 < width * 450.0;
                })
                .ToList();

            int steps = treadFaces.Count;
            double treadDepth = steps > 0 ? horizLen / steps : 0;
            double riserHeight = steps > 0 ? rise / steps : 0;

            return new StairFlightGeometry
            {
                HostElementIdValue = soffit.HostElementIdValue,
                SubSolidIndex = soffit.SubSolidIndex,
                ComponentKind = (startVertStep > 80 || endVertStep > 80)
                    ? StairComponentKind.SteppedWinderFlight
                    : StairComponentKind.InclinedFlight,
                SoffitStartCenterMm = soffitStart,
                SoffitEndCenterMm = soffitEnd,
                RunDir = runDir,
                WidthDir = widthDir,
                SlabUpNormal = slabUpNormal,
                SlopeAngleRad = slopeAngle,
                WidthMm = width,
                HorizontalRunLengthMm = horizLen,
                RiseHeightMm = rise,
                WaistThicknessMm = waistThickness,
                StartTopZMm = startTopZ,
                EndTopZMm = endTopZ,
                StartLandingLengthMm = startLandingLen,
                StartLandingThicknessMm = startLandingThick,
                HasStartBeam = hasStartBeam,
                StartBeamWidthMm = startBeamW,
                StartBeamDepthMm = startBeamD,
                StartSupportKind = startSupportKind,
                StartSupportBox = startSupportBox,
                EndLandingLengthMm = endLandingLen,
                EndLandingThicknessMm = endLandingThick,
                HasEndBeam = hasEndBeam,
                EndBeamWidthMm = endBeamW,
                EndBeamDepthMm = endBeamD,
                EndSupportKind = endSupportKind,
                EndSupportBox = endSupportBox,
                StartVerticalStepMm = startVertStep,
                EndVerticalStepMm = endVertStep,
                StemThicknessMm = stemThick,
                LongitudinalConcreteLoop2D = concreteLoop,
                IsVaryingWidthOrSkewed = isVaryingWidth,
                PlanBoundaryPolygon2D = planPoly,
                NumberOfSteps = steps,
                RiserHeightMm = riserHeight,
                TreadDepthMm = treadDepth
            };
        }

        private static List<Point2Mm> BuildPlanPolygonLocal(
            IReadOnlyList<Point3Mm> pts,
            Vector3Mm runDir,
            Vector3Mm widthDir,
            double baseU,
            double baseV)
        {
            var raw = new List<Point2Mm>();
            foreach (var p in pts)
            {
                var p2 = new Point2Mm(runDir.Dot(p) - baseU, widthDir.Dot(p) - baseV);
                if (!raw.Any(x => x.DistanceTo(p2) < 5.0))
                    raw.Add(p2);
            }
            if (raw.Count < 3) return raw;

            double cx = raw.Average(p => p.X);
            double cy = raw.Average(p => p.Y);
            return raw.OrderBy(p => Math.Atan2(p.Y - cy, p.X - cx)).ToList();
        }

        private static bool CheckVaryingWidthOrSkewed(List<Point2Mm> planPoly, double horizLen, double fullWidth)
        {
            if (planPoly == null || planPoly.Count < 3 || horizLen < 100.0) return false;

            double[] fracs = { 0.12, 0.50, 0.88 };
            var widths = new List<double>();
            var centers = new List<double>();

            foreach (double f in fracs)
            {
                if (ConcreteSectionSlicer.TryGetIntervalAtX(planPoly, f * horizLen, out double minV, out double maxV))
                {
                    widths.Add(maxV - minV);
                    centers.Add(0.5 * (minV + maxV));
                }
            }

            if (widths.Count < 2) return false;
            double wSpread = widths.Max() - widths.Min();
            double cSpread = centers.Max() - centers.Min();
            return wSpread > 45.0 || cSpread > 45.0 || (fullWidth - widths.Min() > 45.0);
        }

        private static Point3Mm ProjectToSoffitPlane(
            Vector3Mm runDir,
            Vector3Mm widthDir,
            Point3Mm origin,
            Vector3Mm normal,
            double targetU,
            double targetV)
        {
            double x = runDir.X * targetU + widthDir.X * targetV;
            double y = runDir.Y * targetU + widthDir.Y * targetV;
            double z = origin.Z - ((x - origin.X) * normal.X + (y - origin.Y) * normal.Y) / normal.Z;
            return new Point3Mm(x, y, z);
        }

        private static double EstimateWaistThickness(
            PlanarFaceSample soffit,
            Vector3Mm slabUpNormal,
            Vector3Mm runDir,
            Vector3Mm widthDir,
            double minU,
            double maxU,
            double minV,
            double maxV,
            IReadOnlyList<PlanarFaceSample> topInclinedFaces,
            IReadOnlyList<PlanarFaceSample> horizontalUpFaces)
        {
            foreach (var top in topInclinedFaces)
            {
                var tn = top.Normal.Normalize();
                if (tn.Dot(slabUpNormal) > 0.98)
                {
                    double avgU = top.BoundaryPointsMm.Average(p => runDir.Dot(p));
                    double avgV = top.BoundaryPointsMm.Average(p => widthDir.Dot(p));
                    if (avgU >= minU - 200 && avgU <= maxU + 200 && avgV >= minV - 200 && avgV <= maxV + 200)
                    {
                        double dist = (top.OriginMm - soffit.OriginMm).Dot(slabUpNormal);
                        if (dist >= 60.0 && dist <= 400.0)
                            return Math.Round(dist, 1);
                    }
                }
            }

            double minStepDist = double.MaxValue;
            foreach (var hf in horizontalUpFaces)
            {
                foreach (var pt in hf.BoundaryPointsMm)
                {
                    double u = runDir.Dot(pt);
                    double v = widthDir.Dot(pt);
                    if (u > minU + 40 && u < maxU - 40 && v >= minV - 20 && v <= maxV + 20)
                    {
                        double d = (pt - soffit.OriginMm).Dot(slabUpNormal);
                        if (d >= 70.0 && d < minStepDist)
                            minStepDist = d;
                    }
                }
            }

            if (minStepDist < 350.0)
                return Math.Round(minStepDist, 1);

            return DefaultWaistThicknessMm;
        }

        private static void DetectLandingAndSupport(
            bool isEnd,
            double boundaryU,
            double boundaryZ,
            double midV,
            double halfWidth,
            double defaultThickness,
            Vector3Mm runDir,
            Vector3Mm widthDir,
            IReadOnlyList<PlanarFaceSample> horizontalUpFaces,
            IReadOnlyList<PlanarFaceSample> horizontalDownFaces,
            IReadOnlyList<BeamSupportBoxMm> supports,
            out double landingLen,
            out double landingThick,
            out double topZ,
            out bool hasBeam,
            out double beamW,
            out double beamD,
            out SupportKind supportKind,
            out BeamSupportBoxMm matchedSupport)
        {
            landingLen = 0;
            landingThick = Math.Max(defaultThickness, DefaultLandingThicknessMm);
            topZ = double.NaN;
            hasBeam = false;
            beamW = 0;
            beamD = 0;
            supportKind = SupportKind.None;
            matchedSupport = null;

            double expectedTopZ = boundaryZ + defaultThickness;
            PlanarFaceSample matchedTop = null;
            double bestScore = double.MaxValue;

            foreach (var hf in horizontalUpFaces)
            {
                if (hf.AreaMm2 < 250000.0) continue;
                double z = hf.OriginMm.Z;
                if (Math.Abs(z - expectedTopZ) > 300.0) continue;

                double fMinU = hf.BoundaryPointsMm.Min(p => runDir.Dot(p));
                double fMaxU = hf.BoundaryPointsMm.Max(p => runDir.Dot(p));
                double fMinV = hf.BoundaryPointsMm.Min(p => widthDir.Dot(p));
                double fMaxV = hf.BoundaryPointsMm.Max(p => widthDir.Dot(p));

                bool vOverlap = fMaxV >= midV - halfWidth - 100 && fMinV <= midV + halfWidth + 100;
                if (!vOverlap) continue;

                double gapU = isEnd ? Math.Abs(fMinU - boundaryU) : Math.Abs(fMaxU - boundaryU);
                if (gapU <= 450.0 && gapU < bestScore)
                {
                    bestScore = gapU;
                    matchedTop = hf;
                }
            }

            if (matchedTop != null)
            {
                double fMinU = matchedTop.BoundaryPointsMm.Min(p => runDir.Dot(p));
                double fMaxU = matchedTop.BoundaryPointsMm.Max(p => runDir.Dot(p));
                landingLen = Math.Max(0, isEnd ? (fMaxU - boundaryU) : (boundaryU - fMinU));
                topZ = matchedTop.OriginMm.Z;

                foreach (var df in horizontalDownFaces)
                {
                    double dz = df.OriginMm.Z;
                    double thick = topZ - dz;
                    if (thick >= 70.0 && thick <= 350.0)
                    {
                        double dMinU = df.BoundaryPointsMm.Min(p => runDir.Dot(p));
                        double dMaxU = df.BoundaryPointsMm.Max(p => runDir.Dot(p));
                        if ((isEnd && dMaxU > boundaryU + 100) || (!isEnd && dMinU < boundaryU - 100))
                        {
                            landingThick = Math.Round(thick, 1);
                            break;
                        }
                    }
                }
            }

            // Tìm gối tựa lân cận (Dầm ưu tiên trước, sau đó đến Sàn/Móng/Vách)
            double bestSupportDist = double.MaxValue;
            foreach (var b in supports)
            {
                var corners = new[]
                {
                    new Point3Mm(b.MinMm.X, b.MinMm.Y, b.MinMm.Z),
                    new Point3Mm(b.MaxMm.X, b.MinMm.Y, b.MinMm.Z),
                    new Point3Mm(b.MaxMm.X, b.MaxMm.Y, b.MaxMm.Z),
                    new Point3Mm(b.MinMm.X, b.MaxMm.Y, b.MaxMm.Z)
                };
                double bMinU = corners.Min(c => runDir.Dot(c));
                double bMaxU = corners.Max(c => runDir.Dot(c));
                double bMinV = corners.Min(c => widthDir.Dot(c));
                double bMaxV = corners.Max(c => widthDir.Dot(c));

                bool vOverlap = bMaxV >= midV - halfWidth && bMinV <= midV + halfWidth;
                bool zNear = b.MaxMm.Z >= boundaryZ - 200 && b.MinMm.Z <= boundaryZ + 500;
                double targetU = isEnd ? boundaryU + Math.Min(landingLen, 300) : boundaryU;
                bool uNear = (bMinU <= targetU + 350 && bMaxU >= targetU - 350)
                    || (landingLen > 0 && isEnd && bMinU <= boundaryU + landingLen + 250 && bMaxU >= boundaryU + landingLen - 350)
                    || (landingLen > 0 && !isEnd && bMaxU >= boundaryU - landingLen - 250 && bMinU <= boundaryU - landingLen + 350);

                if (vOverlap && zNear && uNear)
                {
                    double priorityPenalty = b.Kind == SupportKind.Beam ? 0.0 : 500.0;
                    double dist = Math.Abs(0.5 * (bMinU + bMaxU) - targetU) + priorityPenalty;
                    if (dist < bestSupportDist)
                    {
                        bestSupportDist = dist;
                        matchedSupport = b;
                        supportKind = b.Kind;
                        hasBeam = b.Kind == SupportKind.Beam || b.Kind == SupportKind.Foundation || b.Kind == SupportKind.FloorSlab;
                        beamW = Math.Round(Math.Abs(bMaxU - bMinU), 1);
                        beamD = Math.Round(b.HeightZ, 1);
                    }
                }
            }
        }

        private static void DetectLandingSlabs(
            IReadOnlyList<PlanarFaceSample> horizontalUpFaces,
            IReadOnlyList<PlanarFaceSample> horizontalDownFaces,
            IReadOnlyList<BeamSupportBoxMm> supports,
            StairSystemModel model)
        {
            var candidates = horizontalUpFaces
                .Where(f => f.AreaMm2 >= 450000.0)
                .ToList();

            var byElev = new List<(double zTop, List<PlanarFaceSample> faces)>();
            foreach (var f in candidates)
            {
                double z = f.OriginMm.Z;
                var grp = byElev.FirstOrDefault(g => Math.Abs(g.zTop - z) <= 35.0);
                if (grp.faces == null)
                    byElev.Add((z, new List<PlanarFaceSample> { f }));
                else
                    grp.faces.Add(f);
            }

            int idx = 0;
            foreach (var grp in byElev.OrderBy(g => g.zTop))
            {
                var pts = grp.faces.SelectMany(f => f.BoundaryPointsMm).ToList();
                double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
                double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
                double lenX = maxX - minX;
                double lenY = maxY - minY;
                if (lenX < 450.0 || lenY < 450.0) continue;

                // Tìm chiều dày tương ứng từ mặt đáy ngang gần nhất
                double thick = DefaultLandingThicknessMm;
                var bot = horizontalDownFaces
                    .Where(df => grp.zTop - df.OriginMm.Z >= 70.0 && grp.zTop - df.OriginMm.Z <= 350.0)
                    .OrderBy(df => grp.zTop - df.OriginMm.Z)
                    .FirstOrDefault();
                if (bot != null)
                    thick = Math.Round(grp.zTop - bot.OriginMm.Z, 1);

                var dirU = lenX <= lenY ? new Vector3Mm(1, 0, 0) : new Vector3Mm(0, 1, 0);
                var dirV = new Vector3Mm(-dirU.Y, dirU.X, 0);
                double lenU = Math.Min(lenX, lenY);
                double lenV = Math.Max(lenX, lenY);

                var landing = new StairLandingGeometry
                {
                    LandingIndex = ++idx,
                    HostElementIdValue = grp.faces[0].HostElementIdValue,
                    TopZMm = Math.Round(grp.zTop, 1),
                    BottomZMm = Math.Round(grp.zTop - thick, 1),
                    ThicknessMm = thick,
                    CenterMm = new Point3Mm(0.5 * (minX + maxX), 0.5 * (minY + maxY), grp.zTop),
                    DirU = dirU,
                    DirV = dirV,
                    LengthUMm = Math.Round(lenU, 1),
                    LengthVMm = Math.Round(lenV, 1),
                    HasBeamSupport = supports.Any(s =>
                        s.MaxMm.Z >= grp.zTop - thick - 150 && s.MinMm.Z <= grp.zTop + 100
                        && s.MaxMm.X >= minX - 100 && s.MinMm.X <= maxX + 100
                        && s.MaxMm.Y >= minY - 100 && s.MinMm.Y <= maxY + 100)
                };

                foreach (var fl in model.Flights)
                {
                    if (Math.Abs(fl.EndTopZMm - landing.TopZMm) <= 120.0 || Math.Abs(fl.StartTopZMm - landing.TopZMm) <= 120.0)
                        landing.ConnectedFlightIndices.Add(fl.FlightIndex);
                }

                model.Landings.Add(landing);
            }
        }

        private static void DetectZigZagFlights(
            IReadOnlyList<PlanarFaceSample> slabFaces,
            IReadOnlyList<BeamSupportBoxMm> supports,
            StairSystemModel model)
        {
            var subGroups = slabFaces
                .GroupBy(f => (f.HostElementIdValue, f.SubSolidIndex))
                .ToList();

            int zzIdx = 0;
            foreach (var grp in subGroups)
            {
                bool alreadyHasInclined = model.Flights.Any(fl =>
                    fl.HostElementIdValue == grp.Key.HostElementIdValue && fl.SubSolidIndex == grp.Key.SubSolidIndex);
                if (alreadyHasInclined) continue;

                var hDown = grp
                    .Where(f => !f.IsCurvedFace && f.Normal.Z <= -MinHorizontalAbsNz && f.AreaMm2 >= 80000.0)
                    .OrderBy(f => f.OriginMm.Z)
                    .ToList();
                var hUp = grp
                    .Where(f => !f.IsCurvedFace && f.Normal.Z >= MinHorizontalAbsNz && f.AreaMm2 >= 80000.0)
                    .OrderBy(f => f.OriginMm.Z)
                    .ToList();

                // Nếu có ít nhất 3 bậc đáy ngang tăng dần đều không có mặt đáy nghiêng => Thang Zig-Zag
                if (hDown.Count < 3 || hUp.Count < 3) continue;

                var centers = hUp.Select(f => new Point3Mm(
                    f.BoundaryPointsMm.Average(p => p.X),
                    f.BoundaryPointsMm.Average(p => p.Y),
                    f.OriginMm.Z)).ToList();

                var dirRaw = centers[centers.Count - 1] - centers[0];
                var runDir = new Vector3Mm(dirRaw.X, dirRaw.Y, 0).Normalize();
                if (runDir.Length < 1e-6) continue;
                var widthDir = new Vector3Mm(-runDir.Y, runDir.X, 0).Normalize();

                double minV = hUp.SelectMany(f => f.BoundaryPointsMm).Min(p => widthDir.Dot(p));
                double maxV = hUp.SelectMany(f => f.BoundaryPointsMm).Max(p => widthDir.Dot(p));
                double width = maxV - minV;
                if (width < 400.0) continue;

                double waist = DefaultWaistThicknessMm;
                var zz = new StairZigZagFlightGeometry
                {
                    FlightIndex = ++zzIdx,
                    HostElementIdValue = grp.Key.HostElementIdValue,
                    SubSolidIndex = grp.Key.SubSolidIndex,
                    OriginMm = new Point3Mm(
                        runDir.X * hUp[0].BoundaryPointsMm.Min(p => runDir.Dot(p)) + widthDir.X * 0.5 * (minV + maxV),
                        runDir.Y * hUp[0].BoundaryPointsMm.Min(p => runDir.Dot(p)) + widthDir.Y * 0.5 * (minV + maxV),
                        hDown[0].OriginMm.Z),
                    RunDir = runDir,
                    WidthDir = widthDir,
                    WidthMm = Math.Round(width, 1),
                    WaistThicknessMm = waist,
                    HasStartBeam = supports.Any(s => s.MaxMm.Z >= hDown[0].OriginMm.Z - 150 && s.MinMm.Z <= hUp[0].OriginMm.Z + 100),
                    HasEndBeam = supports.Any(s => s.MaxMm.Z >= hDown[hDown.Count - 1].OriginMm.Z - 150 && s.MinMm.Z <= hUp[hUp.Count - 1].OriginMm.Z + 100)
                };

                double baseU = runDir.Dot(zz.OriginMm);
                for (int i = 0; i < hUp.Count; i++)
                {
                    double uStart = hUp[i].BoundaryPointsMm.Min(p => runDir.Dot(p)) - baseU;
                    double uEnd = hUp[i].BoundaryPointsMm.Max(p => runDir.Dot(p)) - baseU;
                    double zTop = hUp[i].OriginMm.Z;
                    double zBot = i < hDown.Count ? hDown[i].OriginMm.Z : (zTop - waist);
                    if (zTop - zBot > 350.0 || zTop - zBot < 60.0) zBot = zTop - waist;

                    zz.Steps.Add(new ZigZagStepSegment
                    {
                        UStartMm = uStart,
                        UEndMm = uEnd,
                        ZBottomMm = zBot,
                        ZTopMm = zTop
                    });
                }

                if (zz.Steps.Count >= 3)
                    model.ZigZagFlights.Add(zz);
            }
        }

        private static void DetectCurvedAndWarpedFlights(
            IReadOnlyList<PlanarFaceSample> slabFaces,
            IReadOnlyList<SubSolidMeshMm> meshes,
            StairSystemModel model)
        {
            var curvedSoffits = slabFaces
                .Where(f => f.IsCurvedFace
                    && f.AreaMm2 >= 150000.0
                    && f.Normal.Z < -0.15
                    && f.Normal.Z > -0.98
                    && f.BoundaryPointsMm != null
                    && f.BoundaryPointsMm.Count >= 4)
                .GroupBy(f => (f.HostElementIdValue, f.SubSolidIndex))
                .ToList();

            int cIdx = 0;
            foreach (var grp in curvedSoffits)
            {
                var pts = grp.SelectMany(f => f.BoundaryPointsMm).ToList();
                double minZ = pts.Min(p => p.Z);
                double maxZ = pts.Max(p => p.Z);
                if (maxZ - minZ < 200.0) continue;

                // Lấy mẫu dọc theo cao độ Z để dựng đường trục cong 3D
                int stationCount = 12;
                var stations = new List<HelicalSpineStation>();
                for (int i = 0; i <= stationCount; i++)
                {
                    double targetZ = minZ + (maxZ - minZ) * i / stationCount;
                    var nearPts = pts.Where(p => Math.Abs(p.Z - targetZ) <= Math.Max(80.0, (maxZ - minZ) / stationCount)).ToList();
                    if (nearPts.Count == 0) continue;

                    double cx = nearPts.Average(p => p.X);
                    double cy = nearPts.Average(p => p.Y);
                    double maxDist = nearPts.Max(p => Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy)));

                    stations.Add(new HelicalSpineStation
                    {
                        StationIndex = stations.Count,
                        CenterMm = new Point3Mm(cx, cy, targetZ),
                        WidthMm = Math.Max(600.0, Math.Round(maxDist * 2.0, 1)),
                        ThicknessMm = DefaultWaistThicknessMm,
                        UpNormal = new Vector3Mm(0, 0, 1)
                    });
                }

                if (stations.Count < 3) continue;

                double totalArc = 0;
                for (int i = 0; i < stations.Count; i++)
                {
                    Vector3Mm tan = i < stations.Count - 1
                        ? (stations[i + 1].CenterMm - stations[i].CenterMm).Normalize()
                        : (stations[i].CenterMm - stations[i - 1].CenterMm).Normalize();
                    var horizTan = new Vector3Mm(tan.X, tan.Y, 0).Normalize();
                    var radial = new Vector3Mm(-horizTan.Y, horizTan.X, 0).Normalize();
                    stations[i].Tangent = tan;
                    stations[i].RadialDir = radial;
                    stations[i].UpNormal = radial.Cross(tan).Normalize();
                    if (i > 0)
                        totalArc += stations[i].CenterMm.DistanceTo(stations[i - 1].CenterMm);
                }

                model.CurvedFlights.Add(new StairCurvedFlightGeometry
                {
                    FlightIndex = ++cIdx,
                    HostElementIdValue = grp.Key.HostElementIdValue,
                    SubSolidIndex = grp.Key.SubSolidIndex,
                    TotalArcLengthMm = Math.Round(totalArc, 1),
                    AverageWidthMm = Math.Round(stations.Average(s => s.WidthMm), 1),
                    AverageThicknessMm = DefaultWaistThicknessMm
                });
                model.CurvedFlights[model.CurvedFlights.Count - 1].Stations.AddRange(stations);
            }
        }
    }
}

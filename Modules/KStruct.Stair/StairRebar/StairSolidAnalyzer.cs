using System;
using System.Collections.Generic;
using System.Linq;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    /// <summary>
    /// Phân tích 3D Solid của cầu thang (Model In-Place, Sloped Floor, Monolithic Stair)
    /// thành danh sách các vế thang độc lập kèm chiếu nghỉ và dầm đỡ lân cận.
    /// </summary>
    public sealed class StairSolidAnalyzer
    {
        private const double MinInclinedAbsNz = 0.15;
        private const double MaxInclinedAbsNz = 0.96;
        private const double MinHorizontalAbsNz = 0.96;
        private const double DefaultWaistThicknessMm = 120.0;
        private const double DefaultLandingThicknessMm = 120.0;
        private const double MinFlightAreaMm2 = 150000.0; // 0.15 m2 để bỏ qua mặt vát nhỏ

        public List<StairFlightGeometry> Analyze(
            IReadOnlyList<PlanarFaceSample> faces,
            IReadOnlyList<BeamSupportBoxMm> nearbyBeams = null)
        {
            if (faces == null || faces.Count == 0)
                return new List<StairFlightGeometry>();

            var beams = nearbyBeams ?? Array.Empty<BeamSupportBoxMm>();

            var soffits = faces
                .Where(f => f != null
                    && f.AreaMm2 >= MinFlightAreaMm2
                    && f.Normal.Z < -MinInclinedAbsNz
                    && f.Normal.Z > -MaxInclinedAbsNz
                    && f.BoundaryPointsMm != null
                    && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var topInclinedFaces = faces
                .Where(f => f != null
                    && f.AreaMm2 >= MinFlightAreaMm2
                    && f.Normal.Z > MinInclinedAbsNz
                    && f.Normal.Z < MaxInclinedAbsNz
                    && f.BoundaryPointsMm != null
                    && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var horizontalDownFaces = faces
                .Where(f => f != null && f.Normal.Z <= -MinHorizontalAbsNz && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var horizontalUpFaces = faces
                .Where(f => f != null && f.Normal.Z >= MinHorizontalAbsNz && f.BoundaryPointsMm.Count >= 3)
                .ToList();

            var flights = new List<StairFlightGeometry>();

            foreach (var soffit in soffits)
            {
                var flight = BuildFlightFromSoffit(
                    soffit,
                    topInclinedFaces,
                    horizontalUpFaces,
                    horizontalDownFaces,
                    beams);

                if (flight != null)
                    flights.Add(flight);
            }

            // Sắp xếp theo cao độ chân vế tăng dần, nếu cùng cao độ thì theo tọa độ Y rồi X
            flights = flights
                .OrderBy(f => Math.Round(f.SoffitStartCenterMm.Z, 1))
                .ThenBy(f => Math.Round(f.SoffitStartCenterMm.Y, 1))
                .ThenBy(f => Math.Round(f.SoffitStartCenterMm.X, 1))
                .ToList();

            for (int i = 0; i < flights.Count; i++)
                flights[i].FlightIndex = i + 1;

            // Nhận diện chiếu nghỉ chung giữa 2 vế song song ngược chiều (ví dụ thang chữ U 2 vế)
            for (int i = 0; i < flights.Count - 1; i++)
            {
                var prev = flights[i];
                var next = flights[i + 1];
                bool oppositeParallel = prev.RunDir.Dot(next.RunDir) < -0.85;
                bool sameLandingElev = Math.Abs(prev.EndTopZMm - next.StartTopZMm) <= 50.0;
                bool bothHaveLanding = prev.EndLandingLengthMm > 150.0 && next.StartLandingLengthMm > 150.0;
                bool noStepRiser = next.SoffitStartCenterMm.Z <= next.StartTopZMm + 50.0;
                if (oppositeParallel && sameLandingElev && bothHaveLanding && noStepRiser)
                {
                    next.HasSharedStartLandingWithPrev = true;
                }
            }

            return flights;
        }

        private static StairFlightGeometry BuildFlightFromSoffit(
            PlanarFaceSample soffit,
            IReadOnlyList<PlanarFaceSample> topInclinedFaces,
            IReadOnlyList<PlanarFaceSample> horizontalUpFaces,
            IReadOnlyList<PlanarFaceSample> horizontalDownFaces,
            IReadOnlyList<BeamSupportBoxMm> beams)
        {
            var n = soffit.Normal.Normalize();
            // Mặt đáy hướng xuống (n.Z < 0): hướng đi lên trên mặt phẳng nằm ngang là (n.X, n.Y, 0) chuẩn hóa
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

            if (horizLen < 200.0 || width < 300.0)
                return null;

            double midV = 0.5 * (minV + maxV);
            // Tâm mặt đáy tại đầu dưới (u = minU, z = minZ) và đầu trên (u = maxU, z = maxZ)
            var soffitStart = ProjectToSoffitPlane(runDir, widthDir, soffit.OriginMm, n, minU, midV);
            var soffitEnd = ProjectToSoffitPlane(runDir, widthDir, soffit.OriginMm, n, maxU, midV);

            // Tính chiều dày bản thang h_b
            double waistThickness = EstimateWaistThickness(
                soffit, slabUpNormal, runDir, widthDir, minU, maxU, minV, maxV,
                topInclinedFaces, horizontalUpFaces);

            // Chuyển đổi từ mặt đáy lên mặt trên bản thang theo phương đứng
            double verticalThickness = waistThickness / Math.Max(0.25, Math.Cos(slopeAngle));

            // Tìm chiếu nghỉ / chiếu tới ở đầu dưới (u <= minU) và đầu trên (u >= maxU)
            DetectLandingAndBeam(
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
                beams: beams,
                out double startLandingLen,
                out double startLandingThick,
                out double startTopZ,
                out double startOffMinV,
                out double startOffMaxV,
                out bool hasStartBeam,
                out bool hasStartOuterBeam,
                out double startBeamW,
                out double startBeamD);

            DetectLandingAndBeam(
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
                beams: beams,
                out double endLandingLen,
                out double endLandingThick,
                out double endTopZ,
                out double endOffMinV,
                out double endOffMaxV,
                out bool hasEndBeam,
                out bool hasEndOuterBeam,
                out double endBeamW,
                out double endBeamD);

            if (double.IsNaN(startTopZ))
                startTopZ = soffitStart.Z + verticalThickness;
            if (double.IsNaN(endTopZ))
                endTopZ = soffitEnd.Z + verticalThickness;

            // Đếm số bậc nếu có các mặt bậc nằm ngang trong khoảng [minU, maxU]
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
                        && f.AreaMm2 < width * 500.0; // mặt bậc hẹp, không phải chiếu nghỉ rộng
                })
                .ToList();

            int steps = treadFaces.Count;
            double treadDepth = steps > 0 ? horizLen / steps : 0;
            double riserHeight = steps > 0 ? rise / steps : 0;

            return new StairFlightGeometry
            {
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
                StartLandingOffsetMinVMm = startOffMinV,
                StartLandingOffsetMaxVMm = startOffMaxV,
                HasStartBeam = hasStartBeam,
                HasStartOuterBeam = hasStartOuterBeam,
                StartBeamWidthMm = startBeamW,
                StartBeamDepthMm = startBeamD,
                EndLandingLengthMm = endLandingLen,
                EndLandingThicknessMm = endLandingThick,
                EndLandingOffsetMinVMm = endOffMinV,
                EndLandingOffsetMaxVMm = endOffMaxV,
                HasEndBeam = hasEndBeam,
                HasEndOuterBeam = hasEndOuterBeam,
                EndBeamWidthMm = endBeamW,
                EndBeamDepthMm = endBeamD,
                NumberOfSteps = steps,
                RiserHeightMm = riserHeight,
                TreadDepthMm = treadDepth
            };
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
            // (pt - origin) . normal = 0 => (x - ox)*nx + (y - oy)*ny + (z - oz)*nz = 0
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
            double best = double.MaxValue;

            // 1. Mặt trên nghiêng song song (dạng bản trơn như Floors 5)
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
                        if (dist >= 60.0 && dist <= 400.0 && dist < best)
                            best = dist;
                    }
                }
            }

            // 2. Nếu có bậc đúc liền: đo khoảng cách vuông góc nhỏ nhất từ các đỉnh lõm chân bậc tới soffit
            foreach (var hf in horizontalUpFaces)
            {
                foreach (var pt in hf.BoundaryPointsMm)
                {
                    double u = runDir.Dot(pt);
                    double v = widthDir.Dot(pt);
                    if (u > minU + 40 && u < maxU - 40 && v >= minV - 20 && v <= maxV + 20)
                    {
                        double d = (pt - soffit.OriginMm).Dot(slabUpNormal);
                        if (d >= 50.0 && d < best)
                            best = d;
                    }
                }
            }

            if (best < 400.0)
                return Math.Round(best, 1);

            return DefaultWaistThicknessMm;
        }

        private static void DetectLandingAndBeam(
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
            IReadOnlyList<BeamSupportBoxMm> beams,
            out double landingLen,
            out double landingThick,
            out double topZ,
            out double offMinV,
            out double offMaxV,
            out bool hasBeam,
            out bool hasOuterBeam,
            out double beamW,
            out double beamD)
        {
            landingLen = 0;
            landingThick = Math.Max(defaultThickness, DefaultLandingThicknessMm);
            topZ = double.NaN;
            offMinV = -halfWidth;
            offMaxV = halfWidth;
            hasBeam = false;
            hasOuterBeam = false;
            beamW = 0;
            beamD = 0;

            // Tìm mặt ngang trên gần cao độ boundaryZ + defaultThickness
            double expectedTopZ = boundaryZ + defaultThickness;
            PlanarFaceSample matchedTop = null;
            double bestScore = double.MaxValue;

            foreach (var hf in horizontalUpFaces)
            {
                if (hf.AreaMm2 < 300000.0) continue; // bỏ qua mặt bậc nhỏ
                double z = hf.OriginMm.Z;
                if (Math.Abs(z - expectedTopZ) > 350.0) continue;

                double fMinU = hf.BoundaryPointsMm.Min(p => runDir.Dot(p));
                double fMaxU = hf.BoundaryPointsMm.Max(p => runDir.Dot(p));
                double fMinV = hf.BoundaryPointsMm.Min(p => widthDir.Dot(p));
                double fMaxV = hf.BoundaryPointsMm.Max(p => widthDir.Dot(p));

                bool vOverlap = fMaxV >= midV - halfWidth - 100 && fMinV <= midV + halfWidth + 100;
                if (!vOverlap) continue;

                double gapU = isEnd ? Math.Abs(fMinU - boundaryU) : Math.Abs(fMaxU - boundaryU);
                if (gapU <= 500.0 && gapU < bestScore)
                {
                    bestScore = gapU;
                    matchedTop = hf;
                }
            }

            if (matchedTop != null)
            {
                double fMinU = matchedTop.BoundaryPointsMm.Min(p => runDir.Dot(p));
                double fMaxU = matchedTop.BoundaryPointsMm.Max(p => runDir.Dot(p));
                double fMinV = matchedTop.BoundaryPointsMm.Min(p => widthDir.Dot(p));
                double fMaxV = matchedTop.BoundaryPointsMm.Max(p => widthDir.Dot(p));
                landingLen = Math.Max(0, isEnd ? (fMaxU - boundaryU) : (boundaryU - fMinU));
                topZ = matchedTop.OriginMm.Z;
                offMinV = Math.Min(-halfWidth, fMinV - midV);
                offMaxV = Math.Max(halfWidth, fMaxV - midV);

                // Tìm mặt đáy chiếu nghỉ tương ứng
                foreach (var df in horizontalDownFaces)
                {
                    double dz = df.OriginMm.Z;
                    double thick = topZ - dz;
                    if (thick >= 70.0 && thick <= 350.0)
                    {
                        double dMinU = df.BoundaryPointsMm.Min(p => runDir.Dot(p));
                        double dMaxU = df.BoundaryPointsMm.Max(p => runDir.Dot(p));
                        double dMinV = df.BoundaryPointsMm.Min(p => widthDir.Dot(p));
                        double dMaxV = df.BoundaryPointsMm.Max(p => widthDir.Dot(p));
                        bool dVOverlap = dMaxV >= midV - halfWidth - 100 && dMinV <= midV + halfWidth + 100;
                        if (dVOverlap && ((isEnd && dMaxU > boundaryU + 100) || (!isEnd && dMinU < boundaryU - 100)))
                        {
                            landingThick = Math.Round(thick, 1);
                            break;
                        }
                    }
                }
            }

            // Tìm dầm đỡ lân cận ở đầu vế hoặc cuối chiếu nghỉ
            foreach (var b in beams)
            {
                var corners = new[]
                {
                    new Point3Mm(b.MinMm.X, b.MinMm.Y, b.MinMm.Z),
                    new Point3Mm(b.MaxMm.X, b.MaxMm.Y, b.MaxMm.Z)
                };
                double bMinU = Math.Min(runDir.Dot(corners[0]), runDir.Dot(corners[1]));
                double bMaxU = Math.Max(runDir.Dot(corners[0]), runDir.Dot(corners[1]));
                double bMinV = Math.Min(widthDir.Dot(corners[0]), widthDir.Dot(corners[1]));
                double bMaxV = Math.Max(widthDir.Dot(corners[0]), widthDir.Dot(corners[1]));

                double bSpanU = Math.Abs(bMaxU - bMinU);
                double bOverlapV = Math.Min(bMaxV, midV + halfWidth) - Math.Max(bMinV, midV - halfWidth);
                // Bỏ qua dầm chạy dọc song song với hướng vế thang (không phải dầm đỡ ngang)
                if (bSpanU > 600.0 && bOverlapV < halfWidth * 0.6)
                    continue;

                bool vOverlap = bOverlapV > 0;
                bool zNear = b.MaxMm.Z >= boundaryZ - 150 && b.MinMm.Z <= boundaryZ + 450;
                double targetU = isEnd ? boundaryU + Math.Min(landingLen, 300) : boundaryU;
                bool uNear = (bMinU <= targetU + 400 && bMaxU >= targetU - 400)
                    || (landingLen > 0 && isEnd && bMinU <= boundaryU + landingLen + 200 && bMaxU >= boundaryU + landingLen - 400)
                    || (landingLen > 0 && !isEnd && bMaxU >= boundaryU - landingLen - 200 && bMinU <= boundaryU - landingLen + 400);

                if (vOverlap && zNear && uNear)
                {
                    hasBeam = true;
                    double outerU = isEnd ? boundaryU + landingLen : boundaryU - landingLen;
                    if (bMinU <= outerU + 150 && bMaxU >= outerU - 150)
                        hasOuterBeam = true;
                    double beyondU = isEnd ? Math.Max(0.0, bMaxU - boundaryU) : Math.Max(0.0, boundaryU - bMinU);
                    double candidateW = Math.Round(Math.Min(bSpanU, Math.Max(150.0, beyondU)), 1);
                    if (candidateW > beamW) beamW = candidateW;
                    if (b.HeightZ > beamD) beamD = Math.Round(b.HeightZ, 1);
                }
            }
        }
    }
}

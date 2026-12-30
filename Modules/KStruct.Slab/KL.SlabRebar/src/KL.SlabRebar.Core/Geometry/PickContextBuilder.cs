using System;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Geometry
{
    public static class PickContextBuilder
    {
        /// <summary>
        /// Computes orthonormal bar direction u, distribution direction v, and width W from picked points P1..P4.
        /// Mirrors spec section 4.2.
        /// </summary>
        public static PickContext Build(
            string hostUniqueId,
            Vector3D slabNormal,
            Point3D p1,
            Point3D p2,
            Point3D p3,
            Point3D p4,
            ToleranceConfig tol = null)
        {
            tol = tol ?? ToleranceConfig.Default;
            var n = slabNormal.Normalize();

            var rawU = p2 - p1;
            var projU = rawU - n * rawU.Dot(n);
            if (projU.Length < tol.PointMergeMm)
                throw new ArgumentException("Điểm P1 và P2 quá gần hoặc trùng nhau sau khi chiếu lên mặt sàn.");

            var u = projU.Normalize();
            var v = n.Cross(u).Normalize();

            var rawSpread = p4 - p3;
            var projSpread = rawSpread - n * rawSpread.Dot(n);
            double signedWidth = projSpread.Dot(v);
            if (signedWidth < 0)
            {
                v = v.Negate();
                signedWidth = Math.Abs(signedWidth);
            }

            return new PickContext
            {
                HostUniqueId = hostUniqueId,
                Frame = new LocalFrame(p1, u, v, n),
                P1 = p1,
                P2 = p2,
                P3 = p3,
                P4 = p4,
                BarDirectionU = u,
                DistributionDirectionV = v,
                DistributionWidthMm = signedWidth
            };
        }
    }
}

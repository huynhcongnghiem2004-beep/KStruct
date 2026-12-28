using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Core.Models
{
    public enum SlabSupportStatus
    {
        Supported,
        UnsupportedNonPlanar,
        UnsupportedVariableThickness,
        UnsupportedShapeEdited,
        UnsupportedComplexGeometry,
        InvalidGeometry
    }

    public sealed class LocalFrame
    {
        public Point3D Origin { get; }
        public Vector3D U { get; }
        public Vector3D V { get; }
        public Vector3D Normal { get; }

        public LocalFrame(Point3D origin, Vector3D u, Vector3D v, Vector3D normal)
        {
            Origin = origin;
            U = u.Normalize();
            V = v.Normalize();
            Normal = normal.Normalize();
        }

        public static LocalFrame WorldXY(double zMm = 0)
        {
            return new LocalFrame(new Point3D(0, 0, zMm), Vector3D.UnitX, Vector3D.UnitY, Vector3D.UnitZ);
        }

        public static LocalFrame FromPoints(Point3D p1, Point3D p2, Vector3D normal, double minLenMm = 1e-3)
        {
            var n = normal.Normalize();
            var raw = p2 - p1;
            var projected = raw - n * raw.Dot(n);
            if (projected.Length < minLenMm)
                throw new ArgumentException("Projected direction vector P2-P1 is too short.");

            var u = projected.Normalize();
            var v = n.Cross(u).Normalize();
            return new LocalFrame(p1, u, v, n);
        }

        public Point2D ToLocal2D(Point3D world)
        {
            var d = world - Origin;
            return new Point2D(d.Dot(U), d.Dot(V));
        }

        public double ToLocalNormal(Point3D world)
        {
            return (world - Origin).Dot(Normal);
        }

        public Point3D ToWorld(Point2D local, double normalOffsetMm = 0)
        {
            return Origin + U * local.X + V * local.Y + Normal * normalOffsetMm;
        }

        public bool IsOrthonormal(double tol = 1e-6)
        {
            return Math.Abs(U.Dot(V)) < tol &&
                   Math.Abs(U.Dot(Normal)) < tol &&
                   Math.Abs(V.Dot(Normal)) < tol &&
                   Math.Abs(U.Length - 1.0) < tol &&
                   Math.Abs(V.Length - 1.0) < tol &&
                   Math.Abs(Normal.Length - 1.0) < tol;
        }
    }

    public sealed class PolygonLoop
    {
        public string Id { get; set; }
        public List<Point2D> Vertices { get; set; } = new List<Point2D>();
        public bool IsHole { get; set; }
        public bool IsFromArcTessellation { get; set; }
    }

    public sealed class SlabGeometryDto
    {
        public int SerializationVersion { get; set; } = 1;
        public string HostUniqueId { get; set; } = string.Empty;
        public string LevelUniqueId { get; set; } = string.Empty;
        public string DocumentIdentity { get; set; } = string.Empty;
        public LocalFrame LocalFrame { get; set; } = LocalFrame.WorldXY();
        public double ThicknessMm { get; set; }
        public double MinThicknessMm { get; set; }
        public double MaxThicknessMm { get; set; }
        public List<PolygonLoop> OuterLoops { get; set; } = new List<PolygonLoop>();
        public List<PolygonLoop> InnerLoops { get; set; } = new List<PolygonLoop>();
        public string GeometryHash { get; set; } = string.Empty;
        public ToleranceConfig Tolerance { get; set; } = ToleranceConfig.Default;
        public SlabSupportStatus SupportStatus { get; set; } = SlabSupportStatus.Supported;
        public List<string> Warnings { get; set; } = new List<string>();
    }
}

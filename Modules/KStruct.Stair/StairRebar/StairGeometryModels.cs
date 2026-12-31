using System;
using System.Collections.Generic;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public struct Point3Mm
    {
        public double X;
        public double Y;
        public double Z;

        public Point3Mm(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Point3Mm operator +(Point3Mm a, Vector3Mm b) => new Point3Mm(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point3Mm operator -(Point3Mm a, Vector3Mm b) => new Point3Mm(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3Mm operator -(Point3Mm a, Point3Mm b) => new Vector3Mm(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public double DistanceTo(Point3Mm other) => (this - other).Length;
    }

    public struct Vector3Mm
    {
        public double X;
        public double Y;
        public double Z;

        public Vector3Mm(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vector3Mm Normalize()
        {
            double len = Length;
            if (len < 1e-9) return new Vector3Mm(0, 0, 0);
            return new Vector3Mm(X / len, Y / len, Z / len);
        }

        public double Dot(Vector3Mm other) => X * other.X + Y * other.Y + Z * other.Z;
        public double Dot(Point3Mm other) => X * other.X + Y * other.Y + Z * other.Z;

        public Vector3Mm Cross(Vector3Mm other) => new Vector3Mm(
            Y * other.Z - Z * other.Y,
            Z * other.X - X * other.Z,
            X * other.Y - Y * other.X);

        public static Vector3Mm operator +(Vector3Mm a, Vector3Mm b) => new Vector3Mm(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3Mm operator -(Vector3Mm a, Vector3Mm b) => new Vector3Mm(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3Mm operator -(Vector3Mm a) => new Vector3Mm(-a.X, -a.Y, -a.Z);
        public static Vector3Mm operator *(Vector3Mm a, double s) => new Vector3Mm(a.X * s, a.Y * s, a.Z * s);
        public static Vector3Mm operator *(double s, Vector3Mm a) => new Vector3Mm(a.X * s, a.Y * s, a.Z * s);
    }

    public sealed class PlanarFaceSample
    {
        public Point3Mm OriginMm { get; set; }
        public Vector3Mm Normal { get; set; }
        public double AreaMm2 { get; set; }
        public List<Point3Mm> BoundaryPointsMm { get; set; } = new List<Point3Mm>();
    }

    public sealed class BeamSupportBoxMm
    {
        public long ElementIdValue { get; set; }
        public Point3Mm MinMm { get; set; }
        public Point3Mm MaxMm { get; set; }

        public double WidthX => MaxMm.X - MinMm.X;
        public double WidthY => MaxMm.Y - MinMm.Y;
        public double HeightZ => MaxMm.Z - MinMm.Z;
    }

    public sealed class StairFlightGeometry
    {
        public int FlightIndex { get; set; }

        /// <summary>Điểm gốc tại chân vế trên mặt đáy (soffit), ở giữa bề rộng vế.</summary>
        public Point3Mm SoffitStartCenterMm { get; set; }

        /// <summary>Điểm đỉnh vế trên mặt đáy (soffit), ở giữa bề rộng vế.</summary>
        public Point3Mm SoffitEndCenterMm { get; set; }

        /// <summary>Vector đơn vị nằm ngang theo chiều đi lên của vế thang.</summary>
        public Vector3Mm RunDir { get; set; }

        /// <summary>Vector đơn vị nằm ngang vuông góc RunDir (theo bề rộng vế thang).</summary>
        public Vector3Mm WidthDir { get; set; }

        /// <summary>Pháp tuyến hướng lên vuông góc mặt bản thang (nằm trong mặt phẳng thẳng đứng chứa RunDir).</summary>
        public Vector3Mm SlabUpNormal { get; set; }

        public double SlopeAngleRad { get; set; }
        public double SlopeCos => Math.Cos(SlopeAngleRad);
        public double SlopeSin => Math.Sin(SlopeAngleRad);

        public double WidthMm { get; set; }
        public double HorizontalRunLengthMm { get; set; }
        public double RiseHeightMm { get; set; }
        public double WaistThicknessMm { get; set; }

        /// <summary>Cao độ mặt trên bản/sàn tại chân vế (mm).</summary>
        public double StartTopZMm { get; set; }

        /// <summary>Cao độ mặt trên chiếu nghỉ/sàn tại đỉnh vế (mm).</summary>
        public double EndTopZMm { get; set; }

        /// <summary>Chiều dài đoạn chiếu tới / sàn phẳng đầu dưới ăn liền với vế (mm).</summary>
        public double StartLandingLengthMm { get; set; }
        public double StartLandingThicknessMm { get; set; }
        public double StartLandingOffsetMinVMm { get; set; }
        public double StartLandingOffsetMaxVMm { get; set; }
        public bool HasSharedStartLandingWithPrev { get; set; }
        public bool HasStartBeam { get; set; }
        public bool HasStartOuterBeam { get; set; }
        public double StartBeamWidthMm { get; set; }
        public double StartBeamDepthMm { get; set; }

        /// <summary>Chiều dài đoạn chiếu nghỉ / sàn phẳng đầu trên ăn liền với vế (mm).</summary>
        public double EndLandingLengthMm { get; set; }
        public double EndLandingThicknessMm { get; set; }
        public double EndLandingOffsetMinVMm { get; set; }
        public double EndLandingOffsetMaxVMm { get; set; }
        public bool HasEndBeam { get; set; }
        public bool HasEndOuterBeam { get; set; }
        public double EndBeamWidthMm { get; set; }
        public double EndBeamDepthMm { get; set; }

        public int NumberOfSteps { get; set; }
        public double RiserHeightMm { get; set; }
        public double TreadDepthMm { get; set; }
    }
}

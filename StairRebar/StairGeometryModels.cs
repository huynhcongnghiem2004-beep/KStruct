using System;
using System.Collections.Generic;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public struct Point2Mm
    {
        public double X;
        public double Y;

        public Point2Mm(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double DistanceTo(Point2Mm other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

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

    public enum StairComponentKind
    {
        InclinedFlight = 0,
        SteppedWinderFlight = 1,
        ZigZagFoldedFlight = 2,
        CurvedHelicalFlight = 3,
        FlatLandingSlab = 4,
        IntegralStringerBeam = 5
    }

    public enum SupportKind
    {
        None = 0,
        Beam = 1,
        FloorSlab = 2,
        Foundation = 3,
        Wall = 4,
        Column = 5
    }

    public sealed class PlanarFaceSample
    {
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public Point3Mm OriginMm { get; set; }
        public Vector3Mm Normal { get; set; }
        public double AreaMm2 { get; set; }
        public bool IsCurvedFace { get; set; }
        public string SurfaceTypeName { get; set; }
        public List<Point3Mm> BoundaryPointsMm { get; set; } = new List<Point3Mm>();
    }

    public struct MeshTriangleMm
    {
        public Point3Mm A;
        public Point3Mm B;
        public Point3Mm C;
        public Vector3Mm Normal;

        public MeshTriangleMm(Point3Mm a, Point3Mm b, Point3Mm c)
        {
            A = a;
            B = b;
            C = c;
            Normal = (b - a).Cross(c - a).Normalize();
        }
    }

    public sealed class SubSolidMeshMm
    {
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public double VolumeMm3 { get; set; }
        public Point3Mm MinMm { get; set; }
        public Point3Mm MaxMm { get; set; }
        public List<MeshTriangleMm> Triangles { get; } = new List<MeshTriangleMm>();
        public List<PlanarFaceSample> Faces { get; } = new List<PlanarFaceSample>();
    }

    public class BeamSupportBoxMm
    {
        public long ElementIdValue { get; set; }
        public SupportKind Kind { get; set; } = SupportKind.Beam;
        public string Name { get; set; }
        public Point3Mm MinMm { get; set; }
        public Point3Mm MaxMm { get; set; }

        public double WidthX => MaxMm.X - MinMm.X;
        public double WidthY => MaxMm.Y - MinMm.Y;
        public double HeightZ => MaxMm.Z - MinMm.Z;
    }

    public sealed class StairFlightGeometry
    {
        public int FlightIndex { get; set; }
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public StairComponentKind ComponentKind { get; set; } = StairComponentKind.InclinedFlight;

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
        public bool HasStartBeam { get; set; }
        public double StartBeamWidthMm { get; set; }
        public double StartBeamDepthMm { get; set; }
        public SupportKind StartSupportKind { get; set; }
        public BeamSupportBoxMm StartSupportBox { get; set; }

        /// <summary>Chiều dài đoạn chiếu nghỉ / sàn phẳng đầu trên ăn liền với vế (mm).</summary>
        public double EndLandingLengthMm { get; set; }
        public double EndLandingThicknessMm { get; set; }
        public bool HasEndBeam { get; set; }
        public double EndBeamWidthMm { get; set; }
        public double EndBeamDepthMm { get; set; }
        public SupportKind EndSupportKind { get; set; }
        public BeamSupportBoxMm EndSupportBox { get; set; }

        /// <summary>Độ cao cổ giật cấp đứng chữ Z tại đầu dưới / đầu trên (chiếu nghỉ chẻ quạt, mm).</summary>
        public double StartVerticalStepMm { get; set; }
        public double EndVerticalStepMm { get; set; }
        public double StemThicknessMm { get; set; }

        /// <summary>Đa giác mặt cắt dọc (u, z) thực tế cắt từ Solid bản thang (u=0 tại chân vế).</summary>
        public List<Point2Mm> LongitudinalConcreteLoop2D { get; set; } = new List<Point2Mm>();

        /// <summary>Biên mặt bằng (u, v) theo tọa độ cục bộ (u=0 tại chân vế, v=0 tại tim vế) để xử lý vế vát xéo/rẻ quạt.</summary>
        public bool IsVaryingWidthOrSkewed { get; set; }
        public List<Point2Mm> PlanBoundaryPolygon2D { get; set; } = new List<Point2Mm>();

        public int NumberOfSteps { get; set; }
        public double RiserHeightMm { get; set; }
        public double TreadDepthMm { get; set; }
    }

    public sealed class StairLandingGeometry
    {
        public int LandingIndex { get; set; }
        public long HostElementIdValue { get; set; }
        public double TopZMm { get; set; }
        public double BottomZMm { get; set; }
        public double ThicknessMm { get; set; }
        public Point3Mm CenterMm { get; set; }
        public Vector3Mm DirU { get; set; }
        public Vector3Mm DirV { get; set; }
        public double LengthUMm { get; set; }
        public double LengthVMm { get; set; }
        public bool HasBeamSupport { get; set; }
        public List<Point2Mm> BoundaryPolygon2D { get; set; } = new List<Point2Mm>();
        public List<int> ConnectedFlightIndices { get; } = new List<int>();
    }

    public sealed class StairStringerBeamGeometry
    {
        public int BeamIndex { get; set; }
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public double WidthMm { get; set; }
        public double DepthMm { get; set; }
        public Vector3Mm WidthDir { get; set; }
        public Vector3Mm RunDir { get; set; }
        public bool HasReEntrantCorner { get; set; }
        public List<Point3Mm> BottomSpinePointsMm { get; } = new List<Point3Mm>();
        public List<Point3Mm> TopSpinePointsMm { get; } = new List<Point3Mm>();
    }

    public sealed class ZigZagStepSegment
    {
        public double UStartMm { get; set; }
        public double UEndMm { get; set; }
        public double ZBottomMm { get; set; }
        public double ZTopMm { get; set; }
    }

    public sealed class StairZigZagFlightGeometry
    {
        public int FlightIndex { get; set; }
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public Point3Mm OriginMm { get; set; }
        public Vector3Mm RunDir { get; set; }
        public Vector3Mm WidthDir { get; set; }
        public double WidthMm { get; set; }
        public double WaistThicknessMm { get; set; }
        public double StartLandingLengthMm { get; set; }
        public double EndLandingLengthMm { get; set; }
        public bool HasStartBeam { get; set; }
        public bool HasEndBeam { get; set; }
        public double StartBeamDepthMm { get; set; }
        public double EndBeamDepthMm { get; set; }
        public List<ZigZagStepSegment> Steps { get; } = new List<ZigZagStepSegment>();
    }

    public sealed class HelicalSpineStation
    {
        public int StationIndex { get; set; }
        public Point3Mm CenterMm { get; set; }
        public Vector3Mm Tangent { get; set; }
        public Vector3Mm RadialDir { get; set; }
        public Vector3Mm UpNormal { get; set; }
        public double WidthMm { get; set; }
        public double ThicknessMm { get; set; }
    }

    public sealed class StairCurvedFlightGeometry
    {
        public int FlightIndex { get; set; }
        public long HostElementIdValue { get; set; }
        public int SubSolidIndex { get; set; }
        public double TotalArcLengthMm { get; set; }
        public double AverageWidthMm { get; set; }
        public double AverageThicknessMm { get; set; }
        public List<HelicalSpineStation> Stations { get; } = new List<HelicalSpineStation>();
    }

    public sealed class StairSystemModel
    {
        public List<long> HostElementIds { get; } = new List<long>();
        public List<StairFlightGeometry> Flights { get; } = new List<StairFlightGeometry>();
        public List<StairLandingGeometry> Landings { get; } = new List<StairLandingGeometry>();
        public List<StairStringerBeamGeometry> StringerBeams { get; } = new List<StairStringerBeamGeometry>();
        public List<StairZigZagFlightGeometry> ZigZagFlights { get; } = new List<StairZigZagFlightGeometry>();
        public List<StairCurvedFlightGeometry> CurvedFlights { get; } = new List<StairCurvedFlightGeometry>();
        public List<BeamSupportBoxMm> Supports { get; } = new List<BeamSupportBoxMm>();
        public List<SubSolidMeshMm> Meshes { get; } = new List<SubSolidMeshMm>();

        public int TotalComponentCount =>
            Flights.Count + Landings.Count + StringerBeams.Count + ZigZagFlights.Count + CurvedFlights.Count;
    }
}

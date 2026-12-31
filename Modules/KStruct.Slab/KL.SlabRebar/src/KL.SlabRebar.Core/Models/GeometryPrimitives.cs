using System;

namespace KL.SlabRebar.Core.Models
{
    public readonly struct Point2D : IEquatable<Point2D>
    {
        public double X { get; }
        public double Y { get; }

        public Point2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static Point2D operator +(Point2D a, Vector2D b) => new Point2D(a.X + b.X, a.Y + b.Y);
        public static Point2D operator -(Point2D a, Vector2D b) => new Point2D(a.X - b.X, a.Y - b.Y);
        public static Vector2D operator -(Point2D a, Point2D b) => new Vector2D(a.X - b.X, a.Y - b.Y);

        public double DistanceTo(Point2D other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public bool Equals(Point2D other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Point2D p && Equals(p);
        public override int GetHashCode() => (X.GetHashCode() * 397) ^ Y.GetHashCode();
        public override string ToString() => $"({X:F2}, {Y:F2})";
    }

    public readonly struct Vector2D
    {
        public double X { get; }
        public double Y { get; }

        public Vector2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double Length => Math.Sqrt(X * X + Y * Y);
        public double Dot(Vector2D other) => X * other.X + Y * other.Y;
        public double Cross(Vector2D other) => X * other.Y - Y * other.X;
        public Vector2D PerpLeft() => new Vector2D(-Y, X);
        public Vector2D Negate() => new Vector2D(-X, -Y);

        public Vector2D Normalize()
        {
            double len = Length;
            if (len < 1e-12) throw new InvalidOperationException("Cannot normalize a zero-length 2D vector.");
            return new Vector2D(X / len, Y / len);
        }

        public static Vector2D operator *(Vector2D v, double s) => new Vector2D(v.X * s, v.Y * s);
        public static Vector2D operator +(Vector2D a, Vector2D b) => new Vector2D(a.X + b.X, a.Y + b.Y);
        public static Vector2D operator -(Vector2D a, Vector2D b) => new Vector2D(a.X - b.X, a.Y - b.Y);
        public override string ToString() => $"<{X:F4}, {Y:F4}>";
    }

    public readonly struct Point3D
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public Point3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Point3D operator +(Point3D a, Vector3D b) => new Point3D(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point3D operator -(Point3D a, Vector3D b) => new Point3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3D operator -(Point3D a, Point3D b) => new Vector3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public double DistanceTo(Point3D other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            double dz = Z - other.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
    }

    public readonly struct Vector3D
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public Vector3D(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vector3D UnitX => new Vector3D(1, 0, 0);
        public static Vector3D UnitY => new Vector3D(0, 1, 0);
        public static Vector3D UnitZ => new Vector3D(0, 0, 1);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public double Dot(Vector3D other) => X * other.X + Y * other.Y + Z * other.Z;

        public Vector3D Cross(Vector3D other) => new Vector3D(
            Y * other.Z - Z * other.Y,
            Z * other.X - X * other.Z,
            X * other.Y - Y * other.X);

        public Vector3D Negate() => new Vector3D(-X, -Y, -Z);

        public Vector3D Normalize()
        {
            double len = Length;
            if (len < 1e-12) throw new InvalidOperationException("Cannot normalize a zero-length 3D vector.");
            return new Vector3D(X / len, Y / len, Z / len);
        }

        public static Vector3D operator *(Vector3D v, double s) => new Vector3D(v.X * s, v.Y * s, v.Z * s);
        public static Vector3D operator +(Vector3D a, Vector3D b) => new Vector3D(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3D operator -(Vector3D a, Vector3D b) => new Vector3D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public override string ToString() => $"<{X:F4}, {Y:F4}, {Z:F4}>";
    }

    public readonly struct Segment2D
    {
        public Point2D Start { get; }
        public Point2D End { get; }

        public Segment2D(Point2D start, Point2D end)
        {
            Start = start;
            End = end;
        }

        public double Length => Start.DistanceTo(End);
        public Point2D Midpoint => new Point2D((Start.X + End.X) * 0.5, (Start.Y + End.Y) * 0.5);
    }

    public readonly struct Segment3D
    {
        public Point3D Start { get; }
        public Point3D End { get; }

        public Segment3D(Point3D start, Point3D end)
        {
            Start = start;
            End = end;
        }

        public double Length => Start.DistanceTo(End);
    }

    public readonly struct BoundingBox2D
    {
        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        public BoundingBox2D(double minX, double minY, double maxX, double maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public double Width => Math.Max(0, MaxX - MinX);
        public double Height => Math.Max(0, MaxY - MinY);

        public bool Intersects(BoundingBox2D other, double padding = 0)
        {
            return !(MaxX + padding < other.MinX ||
                     other.MaxX + padding < MinX ||
                     MaxY + padding < other.MinY ||
                     other.MaxY + padding < MinY);
        }

        public bool Contains(Point2D p, double tol = 0)
        {
            return p.X >= MinX - tol && p.X <= MaxX + tol && p.Y >= MinY - tol && p.Y <= MaxY + tol;
        }
    }
}

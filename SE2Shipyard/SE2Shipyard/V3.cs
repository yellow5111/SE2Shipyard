using System;

namespace SE2Shipyard;

internal readonly struct V3(int x, int y, int z) : IEquatable<V3>
{
	public readonly int X = x;

	public readonly int Y = y;

	public readonly int Z = z;

	public static readonly V3 Zero = new V3(0, 0, 0);

	public bool AllEven
	{
		get
		{
			if ((X & 1) == 0 && (Y & 1) == 0)
			{
				return (Z & 1) == 0;
			}
			return false;
		}
	}

	public V3 Half => new V3(X >> 1, Y >> 1, Z >> 1);

	public static V3 operator +(V3 a, V3 b)
	{
		return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
	}

	public static V3 operator -(V3 a, V3 b)
	{
		return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
	}

	public static V3 operator -(V3 a)
	{
		return new V3(-a.X, -a.Y, -a.Z);
	}

	public static V3 operator *(V3 a, int s)
	{
		return new V3(a.X * s, a.Y * s, a.Z * s);
	}

	public static bool operator ==(V3 a, V3 b)
	{
		return a.Equals(b);
	}

	public static bool operator !=(V3 a, V3 b)
	{
		return !a.Equals(b);
	}

	public static V3 Cross(V3 a, V3 b)
	{
		return new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
	}

	public static int Dot(V3 a, V3 b)
	{
		return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
	}

	public static V3 Min(V3 a, V3 b)
	{
		return new V3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
	}

	public static V3 Max(V3 a, V3 b)
	{
		return new V3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
	}

	public bool Equals(V3 o)
	{
		if (X == o.X && Y == o.Y)
		{
			return Z == o.Z;
		}
		return false;
	}

	public override bool Equals(object o)
	{
		if (o is V3 o2)
		{
			return Equals(o2);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(X, Y, Z);
	}

	public override string ToString()
	{
		return $"({X},{Y},{Z})";
	}

	public int[] ToArray()
	{
		return new int[3] { X, Y, Z };
	}

	public static V3 From(int[] a)
	{
		if (a != null && a.Length >= 3)
		{
			return new V3(a[0], a[1], a[2]);
		}
		return Zero;
	}

	public static V3 Axis(float x, float y, float z)
	{
		float num = Math.Abs(x);
		float num2 = Math.Abs(y);
		float num3 = Math.Abs(z);
		if (num >= num2 && num >= num3)
		{
			return new V3((Math.Sign(x) >= 0) ? 1 : (-1), 0, 0);
		}
		if (num2 >= num3)
		{
			return new V3(0, (Math.Sign(y) >= 0) ? 1 : (-1), 0);
		}
		return new V3(0, 0, (Math.Sign(z) >= 0) ? 1 : (-1));
	}

	public string AxisName()
	{
		if (X > 0)
		{
			return "+X";
		}
		if (X < 0)
		{
			return "-X";
		}
		if (Y > 0)
		{
			return "+Y";
		}
		if (Y < 0)
		{
			return "-Y";
		}
		if (Z > 0)
		{
			return "+Z";
		}
		return "-Z";
	}
}

namespace SE2Shipyard;

internal readonly struct Rot(int[] m)
{
	public readonly int[] M = m;

	public static Rot Identity => new Rot(new int[9] { 1, 0, 0, 0, 1, 0, 0, 0, 1 });

	public V3 Apply(V3 v)
	{
		return new V3(M[0] * v.X + M[1] * v.Y + M[2] * v.Z, M[3] * v.X + M[4] * v.Y + M[5] * v.Z, M[6] * v.X + M[7] * v.Y + M[8] * v.Z);
	}

	public static Rot FromPairs(V3 a1, V3 a2, V3 b1, V3 b2)
	{
		V3 a3 = V3.Cross(a1, a2);
		V3 b3 = V3.Cross(b1, b2);
		int[] m = new int[9];
		Add(b1, a1);
		Add(b2, a2);
		Add(b3, a3);
		return new Rot(m);
		void Add(V3 v, V3 v2)
		{
			m[0] += v.X * v2.X;
			m[1] += v.X * v2.Y;
			m[2] += v.X * v2.Z;
			m[3] += v.Y * v2.X;
			m[4] += v.Y * v2.Y;
			m[5] += v.Y * v2.Z;
			m[6] += v.Z * v2.X;
			m[7] += v.Z * v2.Y;
			m[8] += v.Z * v2.Z;
		}
	}

	public static V3 Turn(V3 v, V3 n, int quarterTurns)
	{
		quarterTurns = (quarterTurns % 4 + 4) % 4;
		for (int i = 0; i < quarterTurns; i++)
		{
			v = V3.Cross(n, v);
		}
		return v;
	}

	public override string ToString()
	{
		return "[" + string.Join(",", M) + "]";
	}
}

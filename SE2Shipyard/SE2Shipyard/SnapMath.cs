using System;
using System.Collections.Generic;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class SnapMath
{
	public const float Half = 0.125f;

	private static int _matrixMode;

	public static Vector3I ToVI(V3 v)
	{
		return new Vector3I(v.X, v.Y, v.Z);
	}

	public static V3 ToV3(Vector3I v)
	{
		return new V3(v.X, v.Y, v.Z);
	}

	public static MatrixI ToMatrixI(Rot r)
	{
		Rot rot = ((_matrixMode == 1) ? Transpose(r) : r);
		V3 v = rot.Apply(new V3(0, 0, -1));
		V3 v2 = rot.Apply(new V3(0, 1, 0));
		return new MatrixI(Vector3I.Zero, ToVI(v), ToVI(v2));
	}

	private static Rot Transpose(Rot r)
	{
		return new Rot(new int[9]
		{
			r.M[0],
			r.M[3],
			r.M[6],
			r.M[1],
			r.M[4],
			r.M[7],
			r.M[2],
			r.M[5],
			r.M[8]
		});
	}

	private static bool Matches(Rot r)
	{
		MatrixI transformation = ToMatrixI(r);
		V3[] array = new V3[3]
		{
			new V3(1, 2, 3),
			new V3(-4, 5, 7),
			new V3(0, 0, 1)
		};
		foreach (V3 v in array)
		{
			if (ToV3(Vector3I.Transform(ToVI(v), in transformation)) != r.Apply(v))
			{
				return false;
			}
		}
		return true;
	}

	public static void SelfTest()
	{
		try
		{
			int[] array = new int[2] { 0, 1 };
			for (int i = 0; i < array.Length; i++)
			{
				int value = (_matrixMode = array[i]);
				bool flag = true;
				foreach (Rot item in All24())
				{
					if (!Matches(item))
					{
						flag = false;
						break;
					}
				}
				if (flag)
				{
					Log.Info($"Matrix self-test OK (mode {value})");
					return;
				}
			}
			_matrixMode = 0;
			Log.Warn("Matrix self-test FAILED: snapped rotations may be wrong");
		}
		catch (Exception e)
		{
			Log.Error("Matrix self-test crashed", e);
		}
	}

	public static IEnumerable<Rot> All24()
	{
		V3[] axes = new V3[6]
		{
			new V3(1, 0, 0),
			new V3(-1, 0, 0),
			new V3(0, 1, 0),
			new V3(0, -1, 0),
			new V3(0, 0, 1),
			new V3(0, 0, -1)
		};
		V3[] array = axes;
		foreach (V3 a in array)
		{
			V3[] array2 = axes;
			foreach (V3 v in array2)
			{
				if (V3.Dot(a, v) == 0)
				{
					yield return Rot.FromPairs(new V3(1, 0, 0), new V3(0, 1, 0), a, v);
				}
			}
		}
	}

	public static WorldTransform GridTransform(CubeGridComponent grid)
	{
		return grid.Entity.Data.GetWorldTransform();
	}

	public static Vector3D LocalHalfToWorld(V3 halfUnits, WorldTransform wt)
	{
		return WorldTransform.Transform(new Vector3D((float)halfUnits.X * 0.125f, (float)halfUnits.Y * 0.125f, (float)halfUnits.Z * 0.125f), in wt);
	}

	public static Vector3D Dir(V3 axis, WorldTransform wt)
	{
		return WorldTransform.TransformDirection(new Vector3D(axis.X, axis.Y, axis.Z), wt);
	}

	public static Vector3D WorldToLocalHalf(Vector3D world, WorldTransform wt)
	{
		Vector3D vector3D = WorldTransform.TransformInv(world, wt);
		return new Vector3D(vector3D.X / 0.125, vector3D.Y / 0.125, vector3D.Z / 0.125);
	}

	public static V3 WorldDirToLocalAxis(Vector3 dir, WorldTransform wt)
	{
		Vector3 vector = WorldTransform.TransformDirectionInv(dir, wt);
		return V3.Axis(vector.X, vector.Y, vector.Z);
	}

	public static V3 FaceCenter(BoundingBoxI aabb, V3 n)
	{
		return new V3(C(aabb.Min.X, aabb.Max.X, n.X), C(aabb.Min.Y, aabb.Max.Y, n.Y), C(aabb.Min.Z, aabb.Max.Z, n.Z));
		static int C(int min, int max, int dir)
		{
			if (dir <= 0)
			{
				if (dir >= 0)
				{
					return min + max;
				}
				return 2 * min - 1;
			}
			return 2 * max + 1;
		}
	}

	public static string GridName(CubeGridComponent g)
	{
		try
		{
			return g?.DisplayName.EvaluateText()?.Trim();
		}
		catch
		{
			return null;
		}
	}
}

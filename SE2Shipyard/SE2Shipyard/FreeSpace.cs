using System;
using System.Collections.Generic;
using Keen.Game2.Simulation.GameSystems.Physicss;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;

namespace SE2Shipyard;

internal static class FreeSpace
{
	public static WorldTransform Find(CubeGridComponent ship, WorldTransform desired, out double moved, out bool checkedOk)
	{
		moved = 0.0;
		checkedOk = false;
		Quaternion orientation = desired.Orientation;
		orientation = Quaternion.Normalize(orientation);
		desired = new WorldTransform(desired.Position, orientation);
		IPhysicsCollider physicsCollider = null;
		try
		{
			Session client = SnapSystem.Client;
			IPhysics physics = client.Get<IPhysics>();
			IFindFreeSpace findFreeSpace = client.Get<IFindFreeSpace>();
			BoundingBox boundingBox = BoundingBoxData.Get(ship.Entity);
			Vector3 halfExtents = new Vector3((boundingBox.Max.X - boundingBox.Min.X) / 2f + 0.75f, (boundingBox.Max.Y - boundingBox.Min.Y) / 2f + 0.75f, (boundingBox.Max.Z - boundingBox.Min.Z) / 2f + 0.75f);
			Vector3 center = new Vector3((boundingBox.Max.X + boundingBox.Min.X) / 2f, (boundingBox.Max.Y + boundingBox.Min.Y) / 2f, (boundingBox.Max.Z + boundingBox.Min.Z) / 2f);
			BoxColliderArgs args = new BoxColliderArgs(center, halfExtents);
			physicsCollider = physics.Colliders.AllocateBox(in args);
			QueryFilteringInfo value = new QueryFilteringInfo
			{
				IgnoredEntity = ship.Entity.DEntity,
				IgnoreFloatingObjects = true
			};
			checkedOk = true;
			if (findFreeSpace.IsSpaceFree(desired, physicsCollider, value))
			{
				return desired;
			}
			double num = Math.Max(6.0, (double)Math.Max(halfExtents.X, Math.Max(halfExtents.Y, halfExtents.Z)) * 1.2);
			Vector3D value2 = V(Vector3.Transform(new Vector3(0f, 1f, 0f), orientation));
			Vector3D value3 = V(Vector3.Transform(new Vector3(0f, 0f, -1f), orientation));
			Vector3D value4 = V(Vector3.Transform(new Vector3(1f, 0f, 0f), orientation));
			List<Vector3D> list = new List<Vector3D>
			{
				value2,
				value3,
				Add(value2, value3),
				-value3,
				Add(value2, -value3),
				value4,
				-value4,
				Add(value2, value4),
				Add(value2, -value4),
				Add(value3, value4),
				Add(value3, -value4),
				Add(Add(value2, value3), value4),
				Add(Add(value2, value3), -value4),
				-value2
			};
			for (int i = 1; i <= 8; i++)
			{
				foreach (Vector3D item in list)
				{
					Vector3D vector3D = Norm(item);
					Vector3D position = new Vector3D(desired.Position.X + vector3D.X * num * (double)i, desired.Position.Y + vector3D.Y * num * (double)i, desired.Position.Z + vector3D.Z * num * (double)i);
					WorldTransform worldTransform = new WorldTransform(position, orientation);
					if (findFreeSpace.IsSpaceFree(worldTransform, physicsCollider, value))
					{
						moved = num * (double)i;
						return worldTransform;
					}
				}
			}
			Log.Warn("Free space: no free spot found near the planned one; placing it high above");
			moved = num * 10.0;
			return new WorldTransform(new Vector3D(desired.Position.X + value2.X * moved, desired.Position.Y + value2.Y * moved, desired.Position.Z + value2.Z * moved), orientation);
		}
		catch (Exception ex)
		{
			Log.Warn("Free space check failed: " + ex.Message);
			return desired;
		}
		finally
		{
			try
			{
				physicsCollider?.Dispose();
			}
			catch
			{
			}
		}
	}

	private static Vector3D V(Vector3 v)
	{
		return new Vector3D(v.X, v.Y, v.Z);
	}

	private static Vector3D Add(Vector3D a, Vector3D b)
	{
		return new Vector3D(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
	}

	private static Vector3D Norm(Vector3D a)
	{
		double num = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
		if (!(num < 1E-09))
		{
			return new Vector3D(a.X / num, a.Y / num, a.Z / num);
		}
		return a;
	}
}

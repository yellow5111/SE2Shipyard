using System;
using System.Collections.Generic;
using System.Linq;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.AdminTools;
using Keen.Game2.Simulation.Replication;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class Clamps
{
	private sealed class Hold
	{
		public CubeGridComponent Grid;

		public WorldTransform At;

		public bool UntilBoarded;

		public ulong LastFix;
	}

	private static readonly Dictionary<CubeGridComponent, Hold> Holds = new Dictionary<CubeGridComponent, Hold>();

	public static bool IsHeld(CubeGridComponent g)
	{
		if (g != null)
		{
			return Holds.ContainsKey(g);
		}
		return false;
	}

	public static void Grab(CubeGridComponent g, WorldTransform? at = null, bool untilBoarded = false)
	{
		if (g == null || g.GridClosing)
		{
			return;
		}
		Holds[g] = new Hold
		{
			Grid = g,
			At = (at ?? SnapMath.GridTransform(g)),
			UntilBoarded = untilBoarded
		};
		try
		{
			SnapSystem.Client.Get<IGameHost>().StopEntityMovement(g.Entity);
		}
		catch
		{
		}
	}

	public static void Release(CubeGridComponent g)
	{
		if (g != null)
		{
			Holds.Remove(g);
		}
	}

	public static void ReleaseAll()
	{
		Holds.Clear();
	}

	public static void Update()
	{
		if (Holds.Count == 0 || SnapSystem.Frame % 5 != 0L)
		{
			return;
		}
		foreach (Hold item in Holds.Values.ToList())
		{
			CubeGridComponent grid = item.Grid;
			if (grid.GridClosing)
			{
				Holds.Remove(grid);
				continue;
			}
			if (item.UntilBoarded && PlayerSeatedOn(grid))
			{
				Holds.Remove(grid);
				SnapSystem.Notify("Clamps released", SnapMath.GridName(grid) + " is yours. Fly safe.", 3.0);
				Log.Info("Clamps released: player boarded '" + SnapMath.GridName(grid) + "'");
				continue;
			}
			WorldTransform worldTransform = SnapMath.GridTransform(grid);
			double num = worldTransform.Position.X - item.At.Position.X;
			double num2 = worldTransform.Position.Y - item.At.Position.Y;
			double num3 = worldTransform.Position.Z - item.At.Position.Z;
			double num4 = Math.Sqrt(num * num + num2 * num2 + num3 * num3);
			Quaternion orientation = worldTransform.Orientation;
			Quaternion orientation2 = item.At.Orientation;
			bool flag = (double)Math.Abs(orientation.X * orientation2.X + orientation.Y * orientation2.Y + orientation.Z * orientation2.Z + orientation.W * orientation2.W) < 0.99999;
			if ((!(num4 < 0.01) || flag) && SnapSystem.Frame - item.LastFix >= 10)
			{
				item.LastFix = SnapSystem.Frame;
				try
				{
					SnapSystem.Client.Get<IGameHost>().StopEntityMovement(grid.Entity);
					EntityAdmin.TeleportEntity(grid.Entity, item.At).SkipWait();
				}
				catch (Exception ex)
				{
					Log.Warn("Clamp: " + ex.Message);
				}
			}
		}
	}

	private static bool PlayerSeatedOn(CubeGridComponent g)
	{
		try
		{
			PlayerControllerComponent playerControllerComponent = SnapSystem.Players?.LocalPlayerController;
			List<(IControllable, Entity)> list = playerControllerComponent?.ControlledEntities;
			if (list == null)
			{
				return false;
			}
			for (int i = 0; i < list.Count; i++)
			{
				if (list[i].Item2?.TryGet<CubeBlockComponent>()?.Grid == g)
				{
					return true;
				}
				try
				{
					if (list[i].Item1?.Entity?.TryGet<CubeBlockComponent>()?.Grid == g)
					{
						return true;
					}
				}
				catch
				{
				}
			}
			if (playerControllerComponent.ControllableCount > 1)
			{
				Entity entity = playerControllerComponent.GetBottomControllable()?.Entity;
				if (entity != null)
				{
					Vector3D position = entity.Data.GetWorldTransform().Position;
					Vector3D position2 = SnapMath.GridTransform(g).Position;
					double num = position.X - position2.X;
					double num2 = position.Y - position2.Y;
					double num3 = position.Z - position2.Z;
					if (Math.Sqrt(num * num + num2 * num2 + num3 * num3) < 150.0)
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}
}

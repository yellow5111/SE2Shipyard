using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.GameSystems.AdminTools;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.Blueprints;
using Keen.Game2.Simulation.Replication;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class Shipyard
{
	private enum Phase
	{
		None,
		Departing,
		Entering,
		Editing,
		Returning,
		Leaving
	}

	private sealed class SavedVisit
	{
		public double[] Origin { get; set; }

		public double[] ReturnPos { get; set; }

		public float[] ReturnRot { get; set; }
	}

	private sealed class FirstModule
	{
		public string Name;

		public List<Port> Ports;

		public List<BoundingBoxI> Blocks;

		public HashSet<CubeGridComponent> Before;

		public ulong Frame;

		public GridAssembly Assembly;
	}

	private static Phase _phase;

	private static WorldTransform _return;

	private static Vector3D _stationPos;

	private static Vector3D _origin;

	private static CubeGridComponent _original;

	private static WorldTransform _originalWt;

	private static string _originalName;

	private static int _originalBlocks;

	private static ulong _phaseFrame;

	private static int _blocks;

	private static ulong _countFrame;

	private static bool _confirmHeld;

	private static bool _cancelHeld;

	private static bool _openHeld;

	private static bool _saveHeld;

	private static bool _saving;

	private static string _confirm;

	private static string _hover;

	private static string _shipName;

	private static List<ShipDesign> _loadList;

	private static ulong _attachFrame;

	private static bool _recoveryChecked;

	private static Vector3D _eye;

	private static string _thrustLog;

	private static CubeGridComponent _virtualCopy;

	private static bool _spawnRequested;

	private static Task<EntityBundle> _snapshot;

	private static ulong _characterFix;

	private static FirstModule _firstPending;

	private static bool _loadingFirst;

	private static CubeGridComponent _launched;

	private static WorldTransform _launchWt;

	private static bool _launchDone;

	private static HashSet<string> _known;

	public static bool Active => _phase != Phase.None;

	private static string VisitFile => Path.Combine(Store.AssemblyDir, "shipyard-visit.json");

	private static ulong Frame => SnapSystem.Frame;

	public static Vector3D Origin => _origin;

	public static Quaternion StageOrientation => Quaternion.Identity;

	public static ShipStats Stats { get; private set; }

	public static double EyeDistance { get; private set; } = 32.0;

	private static Quaternion StageOrientationLook
	{
		get
		{
			Vector3 value = new Vector3((float)(_origin.X - _eye.X), (float)(_origin.Y - _eye.Y), (float)(_origin.Z - _eye.Z));
			value = Vector3.Normalize(value);
			Vector3 vector = Vector3.Normalize(Vector3.Cross(value, new Vector3(0f, 1f, 0f)));
			return Quaternion.CreateFromForwardUp(value, Vector3.Normalize(Vector3.Cross(vector, value)));
		}
	}

	private static Vector3D CharacterSpot => new Vector3D(_origin.X, _origin.Y - Math.Max(Config.Current.HangarSize, Gizmos.Room.Valid ? (Gizmos.Room.Half * 2.0) : 0.0) * 2.0 - 300.0, _origin.Z);

	public static bool ConfirmOpen => _confirm != null;

	public static bool NeedsFirstModule
	{
		get
		{
			if (_phase == Phase.Editing && (Builder.Ship == null || Builder.Ship.GridClosing) && _firstPending == null)
			{
				return !_loadingFirst;
			}
			return false;
		}
	}

	public static string ShipName
	{
		get
		{
			object obj = _shipName;
			if (obj == null)
			{
				obj = ((Builder.Ship != null) ? SnapMath.GridName(Builder.Ship) : null);
				if (obj == null)
				{
					if (_original == null)
					{
						return "New ship";
					}
					obj = _originalName;
				}
			}
			return (string)obj;
		}
	}

	private static string KnownFile => Path.Combine(Store.AssemblyDir, "shipyard-ships.json");

	private static void SaveVisit()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(VisitFile));
			WorldTransform worldTransform = _return;
			File.WriteAllText(VisitFile, JsonSerializer.Serialize(new SavedVisit
			{
				Origin = new double[3] { _origin.X, _origin.Y, _origin.Z },
				ReturnPos = new double[3]
				{
					worldTransform.Position.X,
					worldTransform.Position.Y,
					worldTransform.Position.Z
				},
				ReturnRot = new float[4]
				{
					worldTransform.Orientation.X,
					worldTransform.Orientation.Y,
					worldTransform.Orientation.Z,
					worldTransform.Orientation.W
				}
			}));
		}
		catch (Exception ex)
		{
			Log.Warn("Saving shipyard visit: " + ex.Message);
		}
	}

	private static void ClearVisit()
	{
		try
		{
			if (File.Exists(VisitFile))
			{
				File.Delete(VisitFile);
			}
		}
		catch
		{
		}
	}

	private static void RecoverIfNeeded()
	{
		_recoveryChecked = true;
		try
		{
			if (!File.Exists(VisitFile))
			{
				return;
			}
			SavedVisit savedVisit = JsonSerializer.Deserialize<SavedVisit>(File.ReadAllText(VisitFile));
			ClearVisit();
			if (savedVisit?.Origin == null || savedVisit.ReturnPos == null || savedVisit.ReturnRot == null)
			{
				return;
			}
			_origin = new Vector3D(savedVisit.Origin[0], savedVisit.Origin[1], savedVisit.Origin[2]);
			_original = null;
			Entity entity = Character();
			if (entity != null)
			{
				Vector3D position = entity.Data.GetWorldTransform().Position;
				DeleteVirtualLeftovers(null);
				if (Dist(position, _origin) <= (double)Config.Current.VirtualSpaceRadius)
				{
					EntityAdmin.TeleportPlayer(targetTransform: new WorldTransform(new Vector3D(savedVisit.ReturnPos[0], savedVisit.ReturnPos[1], savedVisit.ReturnPos[2]), new Quaternion(savedVisit.ReturnRot[0], savedVisit.ReturnRot[1], savedVisit.ReturnRot[2], savedVisit.ReturnRot[3])), sessionContext: SnapSystem.Client, preferedCharacter: default, teleportIfInShip: false, clearMotion: true).SkipWait();
					SnapSystem.Notify("Shipyard", "You left the virtual shipyard without paying: back at the station, nothing was built.", 6.0);
				}
				Log.Info("Shipyard: cleaned up an unfinished visit from the last session");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Shipyard recovery: " + ex.Message);
		}
	}

	public static void Update()
	{
		if (Active)
		{
			SE2PrototypePack.ModeLock.Take("shipyard");
		}
		else
		{
			SE2PrototypePack.ModeLock.Release("shipyard");
		}
		Clamps.Update();
		if (!_recoveryChecked && _phase == Phase.None)
		{
			if (_attachFrame == 0L)
			{
				_attachFrame = Frame;
			}
			else if (Frame - _attachFrame > 300)
			{
				RecoverIfNeeded();
			}
		}
		Config current = Config.Current;
		bool flag = current.ShipyardOpen.IsHeld();
		bool flag2 = flag && !_openHeld;
		_openHeld = flag;
		bool flag3 = current.ShipyardConfirm.IsHeld();
		bool flag4 = current.ShipyardCancel.IsHeld();
		if (flag3)
		{
			_ = !_confirmHeld;
		}
		else
			_ = 0;
		if (flag4)
		{
			_ = !_cancelHeld;
		}
		else
			_ = 0;
		_confirmHeld = flag3;
		_cancelHeld = flag4;
		bool flag5 = current.ShipyardSaveBlueprint.IsHeld();
		if (flag5)
		{
			_ = !_saveHeld;
		}
		else
			_ = 0;
		_saveHeld = flag5;
		switch (_phase)
		{
		case Phase.None:
			if (flag2 && !SnapSystem.CursorVisible())
			{
				if (!Hooks.ShipyardFeature.On)
				{
					SnapSystem.Notify("Shipyard", "The shipyard is unavailable on this game build: " + (Hooks.ShipyardFeature.OffReason ?? "see the plugin log") + ".", 6.0);
				}
				else
				{
					Enter("Ctrl+J");
				}
			}
			break;
		case Phase.Departing:
			if (Frame - _phaseFrame >= 24)
			{
				EntityAdmin.TeleportPlayer(SnapSystem.Client, new WorldTransform(_eye, StageOrientationLook), default, teleportIfInShip: false, clearMotion: true).SkipWait();
				_phase = Phase.Entering;
				_phaseFrame = Frame;
			}
			break;
		case Phase.Entering:
			UpdateEntering();
			break;
		case Phase.Editing:
		{
			if (Frame - _countFrame > 20)
			{
				_countFrame = Frame;
				_blocks = CountBlocks(Builder.Ship);
				Stats = ShipStats.Of(Builder.Ship);
				if (OrbitCam.Active)
				{
					var (center, radius) = StageCenter();
					OrbitCam.Track(center, radius);
				}
				if (Stats != null)
				{
					string text = string.Join(", ", from i in Enumerable.Range(0, 6)
						select $"{ShipStats.Sides[i]} {Stats.SideCount[i]} ({Stats.Accel(i):0.0} m/s²)");
					if (text != _thrustLog)
					{
						_thrustLog = text;
						Log.Info($"Ship stats: {Stats.Blocks} blocks, {Stats.MassKg:0} kg, thrust {text}{(Stats.ThrustEstimated ? " [directions estimated]" : "")}");
					}
				}
			}
			if (Frame % 8 == 0L)
			{
				foreach (CubeGridComponent item in GridsNear(_origin, Config.Current.VirtualSpaceRadius))
				{
					if (!Clamps.IsHeld(item))
					{
						Clamps.Grab(item, Leveled(item));
					}
				}
				KeepCharacterAway();
			}
			OrbitCam.Update(uiOpen: false);
			ShipyardInput.Update();
			if (Frame % 30 == 0L && Palette.Visible)
			{
				Palette.Sync(Builder.Catalog);
				Palette.RefreshHud();
			}
			if (_firstPending != null)
			{
				WatchFirstModule();
			}
			if (Hud.TakeEditedName(out var name))
			{
				SetShipName(name);
			}
			break;
		}
		case Phase.Returning:
			if (Frame - _phaseFrame >= 24)
			{
				EntityAdmin.TeleportPlayer(SnapSystem.Client, _return, default, teleportIfInShip: false, clearMotion: true).SkipWait();
				_phase = Phase.Leaving;
				_phaseFrame = Frame;
			}
			break;
		case Phase.Leaving:
			if (_launched != null && !_launchDone && Frame - _phaseFrame >= 75)
			{
				PlaceLaunchedShip();
			}
			if (Frame - _phaseFrame > (ulong)((_launched != null) ? 110 : 40))
			{
				Finish();
			}
			break;
		}
	}

	private static WorldTransform Leveled(CubeGridComponent g)
	{
		WorldTransform worldTransform = SnapMath.GridTransform(g);
		try
		{
			Quaternion orientation = worldTransform.Orientation;
			Vector3 vector = Axis(Quaternion.GetUp(orientation), null);
			Quaternion quaternion = Quaternion.CreateFromForwardUp(Axis(Quaternion.GetForward(orientation), vector), vector);
			double num = Math.Abs(orientation.X * quaternion.X + orientation.Y * quaternion.Y + orientation.Z * quaternion.Z + orientation.W * quaternion.W);
			if (num > 0.99999)
			{
				return worldTransform;
			}
			ShipStats shipStats = ShipStats.Of(g);
			Vector3 value = ((shipStats == null) ? new Vector3(0f, 0f, 0f) : new Vector3((float)(shipStats.Min.X + shipStats.Max.X) * 0.125f, (float)(shipStats.Min.Y + shipStats.Max.Y) * 0.125f, (float)(shipStats.Min.Z + shipStats.Max.Z) * 0.125f));
			Vector3D vector3D = WorldTransform.Transform(new Vector3D(value.X, value.Y, value.Z), in worldTransform);
			Vector3 vector2 = Vector3.Transform(value, quaternion);
			WorldTransform result = new WorldTransform(new Vector3D(vector3D.X - (double)vector2.X, vector3D.Y - (double)vector2.Y, vector3D.Z - (double)vector2.Z), quaternion);
			Log.Info($"Leveled '{SnapMath.GridName(g)}' ({Math.Acos(Math.Min(1.0, num)) * 2.0 * 180.0 / Math.PI:0.0}° off level)");
			return result;
		}
		catch (Exception ex)
		{
			Log.Warn("Level grid: " + ex.Message);
			return worldTransform;
		}
	}

	private static Vector3 Axis(Vector3 v, Vector3? not)
	{
		float value = v.X;
		float value2 = v.Y;
		float value3 = v.Z;
		if (not.HasValue)
		{
			Vector3 valueOrDefault = not.GetValueOrDefault();
			if (Math.Abs(valueOrDefault.X) > 0.5f)
			{
				value = 0f;
			}
			if (Math.Abs(valueOrDefault.Y) > 0.5f)
			{
				value2 = 0f;
			}
			if (Math.Abs(valueOrDefault.Z) > 0.5f)
			{
				value3 = 0f;
			}
		}
		float num = Math.Abs(value);
		float num2 = Math.Abs(value2);
		float num3 = Math.Abs(value3);
		if (num >= num2 && num >= num3)
		{
			return new Vector3((Math.Sign(value) >= 0) ? 1 : (-1), 0f, 0f);
		}
		if (num2 >= num3)
		{
			return new Vector3(0f, (Math.Sign(value2) >= 0) ? 1 : (-1), 0f);
		}
		return new Vector3(0f, 0f, (Math.Sign(value3) >= 0) ? 1 : (-1));
	}

	private static void Enter(string why)
	{
		Entity entity = Character();
		if (entity == null)
		{
			SnapSystem.Notify("Shipyard", "No character to move.", 3.0);
			return;
		}
		if (SnapSystem.EditorOn)
		{
			SnapSystem.SetEditor(on: false);
		}
		if (Builder.Active)
		{
			Builder.SetActive(on: false);
		}
		_return = entity.Data.GetWorldTransform();
		_stationPos = _return.Position;
		_origin = VirtualOrigin(_stationPos);
		_original = FindPlayerShip(_return.Position);
		_originalName = SnapMath.GridName(_original);
		_originalWt = ((_original != null) ? SnapMath.GridTransform(_original) : default(WorldTransform));
		_originalBlocks = CountBlocks(_original);
		_blocks = 0;
		_virtualCopy = null;
		_spawnRequested = false;
		Log.Info($"Shipyard ({why}): station {Fmt(_stationPos)}, virtual space {Fmt(_origin)}, " + ((_original != null) ? $"modifying '{_originalName}' ({_originalBlocks} blocks)" : "new ship"));
		double num;
		if (_original == null)
		{
			num = 32.0;
		}
		else
		{
			ShipStats shipStats = ShipStats.Of(_original);
			num = Math.Max(30.0, (shipStats != null) ? (shipStats.Radius * 2.2) : 30.0);
		}
		double num2 = num;
		_eye = new Vector3D(_origin.X, _origin.Y + num2 * 0.35, _origin.Z + num2);
		EyeDistance = num2;
		Stats = null;
		Hud.Fade(on: true, "VIRTUAL SHIPYARD", (_original != null) ? ("Preparing " + _originalName) : "New ship");
		SaveVisit();
		_phase = Phase.Departing;
		_phaseFrame = Frame;
	}

	private static void UpdateEntering()
	{
		ulong num = Frame - _phaseFrame;
		if (num == 120)
		{
			Vector3D vector3D = Character()?.Data.GetWorldTransform().Position ?? _return.Position;
			if (Dist(vector3D, _origin) > (double)Config.Current.VirtualSpaceRadius)
			{
				Log.Warn("Shipyard: the player didn't arrive in the virtual space (at " + Fmt(vector3D) + ")");
				SnapSystem.Notify("Shipyard", "Couldn't enter the shipyard. Leave your seat and try again.", 5.0);
				_phase = Phase.None;
				ClearVisit();
				Hud.Fade(on: false);
				Hud.Hide();
				return;
			}
		}
		if (num < 120)
		{
			return;
		}
		if (_original == null)
		{
			StartEditing(null);
			return;
		}
		if (!_spawnRequested)
		{
			_spawnRequested = true;
			_snapshot = SnapshotAsync(_original);
		}
		if (_snapshot != null && _snapshot.IsCompleted)
		{
			EntityBundle entityBundle = (_snapshot.IsCompletedSuccessfully ? _snapshot.Result : null);
			_snapshot = null;
			if (entityBundle == null || !SpawnAt(entityBundle, new WorldTransform(_origin, StageOrientation)))
			{
				SnapSystem.Notify("Shipyard", "Couldn't copy your ship into the shipyard; starting a new ship instead.", 5.0);
				_original = null;
				StartEditing(null);
				return;
			}
		}
		if (_virtualCopy == null && num % 10 == 0L)
		{
			_virtualCopy = FindGridNear(_origin, 400.0, _originalName, _original);
		}
		if (_virtualCopy != null && num > 140)
		{
			Assemblies.CloneFor(_original, _virtualCopy);
			StartEditing(_virtualCopy);
		}
		else if (num > 1020)
		{
			Log.Warn("Shipyard: the ship copy never appeared");
			SnapSystem.Notify("Shipyard", "Couldn't copy your ship into the shipyard; starting a new ship instead.", 5.0);
			_original = null;
			StartEditing(null);
		}
	}

	private static async Task<EntityBundle> SnapshotAsync(CubeGridComponent g)
	{
		try
		{
			return (await BlueprintHelpers.SerializeGrid(g, null)).Value;
		}
		catch (Exception e)
		{
			Log.Error("Shipyard: copying the ship", e);
			return null;
		}
	}

	private static bool SpawnAt(EntityBundle bundle, WorldTransform at)
	{
		try
		{
			EntityBundle entityBundle = bundle.DeepClone();
			if (entityBundle.Roots == 0)
			{
				return false;
			}
			WorldTransform worldTransform = entityBundle.GetWorldTransform(0, new WorldTransform(new Vector3D(0.0, 0.0, 0.0), Quaternion.Identity));
			entityBundle.TransformInvBundle(worldTransform);
			entityBundle.TransformBundle(at);
			IGameHost gameServer = SnapSystem.Client.Get<IGameHost>();
			Span<EntityObjectBuilder> rootBuilders = entityBundle.RootBuilders;
			for (int i = 0; i < rootBuilders.Length; i++)
			{
				gameServer.SpawnEntity(rootBuilders[i]);
			}
			Log.Info($"Shipyard: spawned {rootBuilders.Length} root(s) of the ship copy at {Fmt(at.Position)}");
			return true;
		}
		catch (Exception e)
		{
			Log.Error("Shipyard: spawning the ship copy", e);
			return false;
		}
	}

	private static void StartEditing(CubeGridComponent ship)
	{
		_phase = Phase.Editing;
		_phaseFrame = Frame;
		_confirm = null;
		_hover = null;
		_shipName = null;
		_firstPending = null;
		_loadingFirst = false;
		Worlds.Forget();
		Builder.SetActive(on: true, ship);
		_blocks = CountBlocks(ship);
		Stats = ShipStats.Of(ship);
		if (ship != null)
		{
			Clamps.Grab(ship);
		}
		if (Config.Current.OrbitCamera)
		{
			var (center, radius) = StageCenter();
			OrbitCam.Start(center, radius, _eye);
			ShipyardInput.Reset();
			Palette.Show();
			Palette.Sync(Builder.Catalog);
			Hud.SetControls(ShipyardInput.ShowControls);
			EntityAdmin.TeleportPlayer(SnapSystem.Client, new WorldTransform(CharacterSpot, StageOrientationLook), default, teleportIfInShip: false, clearMotion: true).SkipWait();
			_characterFix = Frame;
		}
		Hud.Fade(on: false);
	}

	private static void KeepCharacterAway()
	{
		if (!OrbitCam.Active || Frame - _characterFix < 120)
		{
			return;
		}
		Entity entity = Character();
		if (entity != null)
		{
			Vector3D position = entity.Data.GetWorldTransform().Position;
			Vector3D characterSpot = CharacterSpot;
			if (!(Dist(position, characterSpot) < 40.0))
			{
				_characterFix = Frame;
				Log.Info($"Character was {Dist(position, characterSpot):0} m from its waiting spot ({Dist(position, _origin):0} m from the stage): moved back out of sight");
				EntityAdmin.TeleportPlayer(SnapSystem.Client, new WorldTransform(characterSpot, StageOrientationLook), default, teleportIfInShip: false, clearMotion: true).SkipWait();
			}
		}
	}

	public static (Vector3D Center, double Radius) StageCenter()
	{
		CubeGridComponent ship = Builder.Ship;
		ShipStats stats = Stats;
		if (ship == null || ship.GridClosing || stats == null || stats.Blocks == 0)
		{
			return (Center: _origin, Radius: 12.0);
		}
		WorldTransform worldTransform = SnapMath.GridTransform(ship);
		return (Center: WorldTransform.Transform(new Vector3D((double)(stats.Min.X + stats.Max.X) * 0.125, (double)(stats.Min.Y + stats.Max.Y) * 0.125, (double)(stats.Min.Z + stats.Max.Z) * 0.125), in worldTransform), Radius: Math.Max(4.0, stats.Radius));
	}

	private static void Pay()
	{
		CubeGridComponent ship = Builder.Ship;
		if (Builder.Busy)
		{
			return;
		}
		if (ship == null || ship.GridClosing || CountBlocks(ship) == 0)
		{
			SnapSystem.Notify("Shipyard", "Nothing built yet.", 2.0);
			return;
		}
		ApplyShipName(ship);
		if (_shipName != null)
		{
			Remember(_shipName);
		}
		_blocks = CountBlocks(ship);
		int num = Cost();
		IGameHost gameServer = SnapSystem.Client.Get<IGameHost>();
		WorldTransform launchWt;
		if (_original != null && !_original.GridClosing)
		{
			launchWt = _originalWt;
			Assemblies.Forget(_original);
			gameServer.DeleteEntity(_original.Entity);
		}
		else
		{
			Vector3D vector3D = Forward(_return.Orientation);
			Vector3D position = _return.Position + vector3D * Config.Current.LaunchDistance;
			launchWt = new WorldTransform(position, _return.Orientation);
		}
		_launched = ship;
		_launchWt = launchWt;
		_launchDone = false;
		DeleteVirtualLeftovers(ship);
		Log.Info($"Shipyard: '{SnapMath.GridName(ship)}' ({_blocks} blocks, would cost {num} cr) launched at {Fmt(launchWt.Position)}");
		Leave("SHIP COMMISSIONED", SnapMath.GridName(ship) + "   ·   " + ((num >= 0) ? $"value {num:N0} cr" : $"{-num:N0} cr less than before"));
	}

	public static void SetHover(string id)
	{
		_hover = id;
	}

	public static void Button(string id)
	{
		if (_phase != Phase.Editing || id == null)
		{
			return;
		}
		bool flag = Builder.Ship != null && !Builder.Ship.GridClosing && CountBlocks(Builder.Ship) > 0;
		switch (id)
		{
		case "pay":
		case "save":
			if (!flag)
			{
				SnapSystem.Notify("Shipyard", "Nothing built yet.", 2.0);
			}
			else if (Builder.Busy || PasteSnap.PasteActive)
			{
				SnapSystem.Notify("Shipyard", "Place or put away the module you hold first.", 2.0);
			}
			else
			{
				_confirm = id;
			}
			break;
		case "discard":
			_confirm = id;
			break;
		case "no":
			_confirm = null;
			break;
		case "yes":
		{
			string confirm = _confirm;
			_confirm = null;
			switch (confirm)
			{
			case "pay":
				Pay();
				break;
			case "save":
				SaveBlueprint();
				break;
			case "discard":
				Discard();
				break;
			}
			break;
		}
		case "rename":
			_confirm = null;
			Hud.BeginEditName();
			break;
		case "load":
			if (Builder.Busy || PasteSnap.PasteActive)
			{
				SnapSystem.Notify("Shipyard", "Place or put away the module you hold first.", 2.0);
				break;
			}
			_loadList = Designs.All();
			_confirm = "load";
			break;
		default:
		{
			if (id.StartsWith("load:", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out var result) && _loadList != null && result >= 0 && result < _loadList.Count)
			{
				_confirm = null;
				LoadDesign(_loadList[result]);
			}
			break;
		}
		}
	}

	private static void SetShipName(string name)
	{
		Hud.EditEndedFrame = Frame;
		if (!string.IsNullOrWhiteSpace(name))
		{
			name = name.Trim();
			_shipName = name;
			Log.Info("Shipyard: ship named '" + name + "'");
			ApplyShipName(Builder.Ship);
		}
	}

	private static void ApplyShipName(CubeGridComponent g)
	{
		if (g == null || g.GridClosing || string.IsNullOrEmpty(_shipName))
		{
			return;
		}
		try
		{
			string old = SnapMath.GridName(g);
			if (old == _shipName)
			{
				return;
			}
			GridAssembly gridAssembly = Assemblies.Of(g, create: false);
			if (gridAssembly != null)
			{
				gridAssembly.Grid = _shipName;
				Assemblies.MarkDirty();
			}
			Vector3D pos = SnapMath.GridTransform(g).Position;
			string name = _shipName;
			ServerBridge.Post((Session server) =>
			{
				foreach (Entity entity in server.Entities)
				{
					CubeGridComponent cubeGridComponent = entity.TryGet<CubeGridComponent>();
					if (cubeGridComponent != null && !cubeGridComponent.GridClosing && !(SnapMath.GridName(cubeGridComponent) != old) && !(Dist(entity.Data.GetWorldTransform().Position, pos) > 5.0))
					{
						cubeGridComponent.DisplayName = name;
						Log.Info($"Shipyard: grid '{old}' renamed to '{name}' on the server");
						return;
					}
				}
				Log.Warn("Shipyard: couldn't find '" + old + "' on the server to rename it");
			});
		}
		catch (Exception ex)
		{
			Log.Warn("Renaming the ship: " + ex.Message);
		}
	}

	public static void PlaceFirst(CatalogEntry c)
	{
		if (c?.Blueprint != null && NeedsFirstModule)
		{
			_loadingFirst = true;
			Log.Info("Shipyard: first module '" + c.Name + "' placed on the pad");
			PlaceFirstAsync(c);
		}
	}

	private static async Task PlaceFirstAsync(CatalogEntry c)
	{
		EntityBundle bundle = null;
		try
		{
			bundle = (await c.Blueprint.TryLoadGridAsync(Builder.Life))?.Bundle;
		}
		catch (Exception e)
		{
			Log.Error("Shipyard: loading the first module", e);
		}
		Builder.Post(() =>
		{
			_loadingFirst = false;
			if (bundle == null)
			{
				SnapSystem.Notify("Can't load module", c.Name, 3.0);
				return;
			}
			try
			{
				BlockPlacerNetworkStories.TryRemoveSubgrids(SnapSystem.Client, SnapSystem.Players.LocalPlayerIdentity, bundle);
				List<BoundingBoxI> list = PasteSnap.BundleBlocks(bundle);
				double num = 0.0;
				double num2 = 0.0;
				double num3 = 0.0;
				if (list.Count > 0)
				{
					int num4 = list.Min((BoundingBoxI b) => b.Min.X);
					int num5 = list.Max((BoundingBoxI b) => b.Max.X);
					int num6 = list.Min((BoundingBoxI b) => b.Min.Y);
					int num7 = list.Max((BoundingBoxI b) => b.Max.Y);
					int num8 = list.Min((BoundingBoxI b) => b.Min.Z);
					int num9 = list.Max((BoundingBoxI b) => b.Max.Z);
					num = (double)(num4 + num5) * 0.125;
					num2 = (double)(num6 + num7) * 0.125;
					num3 = (double)(num8 + num9) * 0.125;
				}
				HashSet<CubeGridComponent> before = new HashSet<CubeGridComponent>(GridsNear(_origin, Config.Current.VirtualSpaceRadius));
				if (!SpawnAt(at: new WorldTransform(new Vector3D(_origin.X - num, _origin.Y - num2, _origin.Z - num3), StageOrientation), bundle: bundle))
				{
					SnapSystem.Notify("Can't place module", c.Name, 3.0);
				}
				else
				{
					_firstPending = new FirstModule
					{
						Name = c.Name,
						Ports = c.Ports.Select((Port p) => p.Clone()).ToList(),
						Blocks = list,
						Before = before,
						Frame = Frame
					};
				}
			}
			catch (Exception e2)
			{
				Log.Error("Shipyard: placing the first module", e2);
			}
		});
	}

	private static void WatchFirstModule()
	{
		FirstModule firstPending = _firstPending;
		if (Frame - firstPending.Frame > 600)
		{
			_firstPending = null;
			Log.Warn("Shipyard: the first module never appeared");
			SnapSystem.Notify("Can't place module", firstPending.Name, 3.0);
		}
		else
		{
			if (Frame % 5 != 0L)
			{
				return;
			}
			foreach (CubeGridComponent item in GridsNear(_origin, Config.Current.VirtualSpaceRadius))
			{
				if (!firstPending.Before.Contains(item) && !item.GridClosing)
				{
					_firstPending = null;
					Builder.AdoptShip(item);
					if (firstPending.Assembly != null)
					{
						Assemblies.BindCopy(item, firstPending.Assembly);
					}
					else
					{
						PasteSnap.RecordNewGrid(item, firstPending.Name, firstPending.Ports, firstPending.Blocks);
					}
					Clamps.Grab(item);
					ApplyShipName(item);
					Log.Info("Shipyard: first module '" + firstPending.Name + "' is the ship now");
					break;
				}
			}
		}
	}

	private static void LoadDesign(ShipDesign d)
	{
		if (!_loadingFirst && _firstPending == null)
		{
			_loadingFirst = true;
			Log.Info($"Shipyard: loading design '{d.Name}' (blueprint '{d.BlueprintId}')");
			SnapSystem.Notify("Loading design", d.Name, 2.0);
			LoadDesignAsync(d);
		}
	}

	private static async Task LoadDesignAsync(ShipDesign d)
	{
		EntityBundle bundle = null;
		string problem = null;
		try
		{
			IBlueprints blueprints = SnapSystem.Client?.TryGet<IBlueprints>();
			Blueprint bp = null;
			if (blueprints != null)
			{
				await foreach (Blueprint item in blueprints.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal))
				{
					if (item.Id.ToString() == d.BlueprintId)
					{
						bp = item;
						break;
					}
				}
			}
			if (bp == null)
			{
				problem = "Its blueprint isn't in your blueprints any more.";
			}
			else
			{
				bundle = (await bp.TryLoadGridAsync(Builder.Life))?.Bundle;
			}
			if (bp != null && bundle == null)
			{
				problem = "The blueprint couldn't be loaded.";
			}
		}
		catch (Exception ex)
		{
			Log.Error("Shipyard: loading design", ex);
			problem = ex.Message;
		}
		Builder.Post(() =>
		{
			_loadingFirst = false;
			if (bundle == null)
			{
				SnapSystem.Notify("Can't load " + d.Name, problem ?? "", 4.0);
				return;
			}
			try
			{
				Builder.ClearShip();
				DeleteVirtualLeftovers(null);
				BlockPlacerNetworkStories.TryRemoveSubgrids(SnapSystem.Client, SnapSystem.Players.LocalPlayerIdentity, bundle);
				List<BoundingBoxI> list = PasteSnap.BundleBlocks(bundle);
				double num = 0.0;
				double num2 = 0.0;
				double num3 = 0.0;
				if (list.Count > 0)
				{
					int num4 = list.Min((BoundingBoxI b) => b.Min.X);
					int num5 = list.Max((BoundingBoxI b) => b.Max.X);
					int num6 = list.Min((BoundingBoxI b) => b.Min.Y);
					int num7 = list.Max((BoundingBoxI b) => b.Max.Y);
					int num8 = list.Min((BoundingBoxI b) => b.Min.Z);
					int num9 = list.Max((BoundingBoxI b) => b.Max.Z);
					num = (double)(num4 + num5) * 0.125;
					num2 = (double)(num6 + num7) * 0.125;
					num3 = (double)(num8 + num9) * 0.125;
				}
				HashSet<CubeGridComponent> before = new HashSet<CubeGridComponent>(GridsNear(_origin, Config.Current.VirtualSpaceRadius));
				if (!SpawnAt(at: new WorldTransform(new Vector3D(_origin.X - num, _origin.Y - num2, _origin.Z - num3), StageOrientation), bundle: bundle))
				{
					SnapSystem.Notify("Can't load", d.Name, 3.0);
				}
				else
				{
					_shipName = d.Name;
					_firstPending = new FirstModule
					{
						Name = d.Name,
						Ports = new List<Port>(),
						Blocks = list,
						Before = before,
						Frame = Frame,
						Assembly = d.Assembly
					};
				}
			}
			catch (Exception e)
			{
				Log.Error("Shipyard: placing the loaded design", e);
			}
		});
	}

	private static void SaveBlueprint()
	{
		CubeGridComponent ship = Builder.Ship;
		if (!_saving && !Builder.Busy)
		{
			if (ship == null || ship.GridClosing || CountBlocks(ship) == 0)
			{
				SnapSystem.Notify("Shipyard", "Nothing built yet.", 2.0);
				return;
			}
			string text = ShipName ?? "Shipyard Ship";
			ApplyShipName(ship);
			_saving = true;
			SnapSystem.Notify("Saving blueprint", text, 2.0);
			GridAssembly gridAssembly = Assemblies.Of(ship, create: false);
			SaveBlueprintAsync(ship, text, (gridAssembly != null) ? Designs.CopyOf(gridAssembly) : null, CountBlocks(ship), (gridAssembly?.Modules.Count ?? 0) + ((gridAssembly?.CoreDesign != null) ? 1 : 0));
		}
	}

	private static async Task SaveBlueprintAsync(CubeGridComponent ship, string name, GridAssembly asm, int blocks, int modules)
	{
		string result = null;
		try
		{
			EntityBundle bundle = (await BlueprintHelpers.SerializeGrid(ship, null)).Value;
			IBlueprints blueprints = SnapSystem.Client?.TryGet<IBlueprints>();
			if (bundle == null || blueprints == null)
			{
				result = "Couldn't copy the ship.";
				return;
			}
			BlueprintWriter writer = await blueprints.CreateAsync(name);
			writer.UserInfo.DisplayName = name;
			await writer.UpdateGridData(new BlueprintEntityBundle(bundle));
			await writer.CommitAsync();
			string text = writer.Blueprint?.Id.ToString() ?? name;
			Log.Info($"Shipyard: saved '{name}' as blueprint '{text}' ({blocks} blocks)");
			if (asm != null && asm.Modules.Count > 0)
			{
				Designs.Save(new ShipDesign
				{
					BlueprintId = text,
					Name = name,
					Saved = DateTime.Now,
					Blocks = blocks,
					Modules = modules,
					Assembly = asm
				});
				result = "Saved as '" + text + "'. Load it here any time with Load design.";
			}
			else
			{
				result = "Saved as blueprint '" + text + "'.";
			}
		}
		catch (Exception ex)
		{
			Log.Error("Shipyard: saving blueprint", ex);
			result = "Saving failed: " + ex.Message;
		}
		finally
		{
			string msg = result;
			Builder.Post(() =>
			{
				_saving = false;
				SnapSystem.Notify("Blueprint", msg ?? "Saving failed.", 4.0);
			});
		}
	}

	private static void PlaceLaunchedShip()
	{
		_launchDone = true;
		CubeGridComponent launched = _launched;
		if (launched != null && !launched.GridClosing)
		{
			WorldTransform worldTransform = FreeSpace.Find(launched, _launchWt, out var moved, out var checkedOk);
			Clamps.Release(launched);
			EntityAdmin.TeleportEntity(launched.Entity, worldTransform).SkipWait();
			Clamps.Grab(launched, worldTransform, untilBoarded: true);
			_launchWt = worldTransform;
			Log.Info("Shipyard: '" + SnapMath.GridName(launched) + "' placed at " + Fmt(worldTransform.Position) + ((moved > 0.0) ? $" ({moved:0} m from the planned spot, which was blocked)" : "") + (checkedOk ? "" : " [free space not checked]"));
			if (moved > 0.0)
			{
				SnapSystem.Notify("Ship ready", $"The planned spot was blocked: your ship is parked {moved:0} m away.", 5.0);
			}
		}
	}

	private static void Discard()
	{
		if (!Builder.Busy)
		{
			DeleteVirtualLeftovers(null);
			Log.Info("Shipyard: discarded");
			_launched = null;
			Leave("SHIPYARD CLOSED", (_original != null) ? "Changes discarded · your ship is unchanged" : "Design discarded");
		}
	}

	private static void Leave(string title, string sub)
	{
		OrbitCam.Stop();
		Palette.Hide();
		Hud.SetControls(show: false);
		ShipyardInput.Reset();
		Builder.SetActive(on: false);
		Hud.Fade(on: true, title, sub);
		_phase = Phase.Returning;
		_phaseFrame = Frame;
	}

	private static void Finish()
	{
		if (_launched != null && !_launched.GridClosing)
		{
			try
			{
				SnapSystem.Client.Get<IGameHost>().StopEntityMovement(_launched.Entity);
				Remember(SnapMath.GridName(_launched));
			}
			catch (Exception ex)
			{
				Log.Warn("Shipyard: stopping the launched ship: " + ex.Message);
			}
		}
		_launched = null;
		_original = null;
		_phase = Phase.None;
		Stats = null;
		ClearVisit();
		Hud.HideShipyard();
		Hud.Fade(on: false);
	}

	private static void DeleteVirtualLeftovers(CubeGridComponent keep)
	{
		IGameHost gameServer = SnapSystem.Client.Get<IGameHost>();
		int num = 0;
		foreach (CubeGridComponent item in GridsNear(_origin, Config.Current.VirtualSpaceRadius))
		{
			if (item != keep && item != _original)
			{
				Assemblies.Forget(item);
				Clamps.Release(item);
				gameServer.DeleteEntity(item.Entity);
				num++;
			}
		}
		if (num > 0)
		{
			Log.Info($"Shipyard: deleted {num} virtual grid(s)");
		}
	}

	public static void Reset()
	{
		_phase = Phase.None;
		_original = null;
		_launched = null;
		Stats = null;
		Clamps.ReleaseAll();
		OrbitCam.Stop();
		Palette.Hide();
		Hud.SetControls(show: false);
		_known = null;
		_attachFrame = 0uL;
		_recoveryChecked = false;
	}

	public static int Cost()
	{
		int num = _blocks - _originalBlocks;
		Config current = Config.Current;
		if (num < 0)
		{
			return (int)Math.Round((float)(num * current.PricePerBlock) * current.RefundRate);
		}
		return num * current.PricePerBlock;
	}

	private static int CountBlocks(CubeGridComponent g)
	{
		if (g == null || g.GridClosing)
		{
			return 0;
		}
		int n = 0;
		g.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated)
			{
				n++;
			}
		}, includeSubgrids: false);
		return n;
	}

	public static (string Title, string Text, int Tone) Status()
	{
		if (_phase != Phase.Editing)
		{
			return (Title: null, Text: null, Tone: 0);
		}
		if (OrbitCam.Active && !Builder.Carrying && !PasteSnap.PasteActive)
		{
			ShipModule hover = Builder.Hover;
			ShipModule picked = Builder.Picked;
			if (hover != null)
			{
				bool flag = picked != null && (((object)picked.Instance) ?? ((object)picked.Grid)) == (((object)hover.Instance) ?? ((object)hover.Grid));
				if (hover.IsCore && Builder.CoreHasModules(hover))
				{
					return (Title: hover.Name, Text: "Core: the rest of the ship is built on it", Tone: 0);
				}
				return (Title: hover.Name, Text: flag ? "Selected" : null, Tone: 0);
			}
			if (picked != null)
			{
				return (Title: picked.Name, Text: "Selected", Tone: 0);
			}
			return (Title: null, Text: null, Tone: 0);
		}
		var (text, text2, item) = Builder.Status();
		if (text == "SHIP BUILDER")
		{
			return (Title: null, Text: null, Tone: 0);
		}
		IEnumerable<string> values = from p in (text2 ?? "").Split(new string[1] { "   " }, StringSplitOptions.RemoveEmptyEntries)
			where !p.Contains('[') && !p.Contains("RMB") && !p.Contains("LMB")
			select p.Trim();
		string text3 = string.Join(" · ", values);
		string text4 = text;
		if (!string.IsNullOrEmpty(text4) && text4.ToUpperInvariant() == text4 && text4.Any(char.IsLetter))
		{
			text4 = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text4.ToLowerInvariant());
		}
		return (Title: text4, Text: (text3.Length > 0) ? text3 : null, Tone: item);
	}

	public static ShipyardView View()
	{
		if (_phase != Phase.Editing)
		{
			return null;
		}
		Config current = Config.Current;
		ShipStats st = Stats;
		int cost = Cost();
		bool flag = st != null && st.Blocks > 0;
		ShipyardView v = new ShipyardView
		{
			Name = ShipName,
			Mode = ((_original != null) ? "MODIFYING" : "NEW DESIGN"),
			Cost = cost,
			CanPay = flag,
			PayKey = current.ShipyardConfirm.Text.ToUpperInvariant(),
			SaveKey = current.ShipyardSaveBlueprint.Text.ToUpperInvariant(),
			CancelKey = current.ShipyardCancel.Text.ToUpperInvariant(),
			Controls = ((OrbitCam.Active && !ShipyardInput.ShowControls) ? "H: show controls" : null),
			Hover = _hover,
			Editing = Hud.EditingName,
			Confirm = _confirm
		};
		switch (_confirm)
		{
		case "pay":
			v.ConfirmText = "Launch '" + ShipName + "'? It's free in this showcase.";
			v.ConfirmYes = "LAUNCH";
			break;
		case "save":
			v.ConfirmText = "Save '" + ShipName + "' as a blueprint? It's free; you keep building.";
			v.ConfirmYes = "SAVE";
			break;
		case "load":
			v.ConfirmText = (flag ? "Load a design. It replaces what's on the pad now." : "Load a design:");
			v.LoadList = (from d in (_loadList ?? new List<ShipDesign>()).Take(8)
				select (Name: d.Name, $"{d.Modules} modules  ·  {d.Blocks:N0} blocks  ·  {d.Saved:d MMM HH:mm}")).ToList();
			break;
		case "discard":
			v.ConfirmText = ((_original != null) ? "Discard your changes? Your ship stays as it was." : "Discard this design? Nothing is built.");
			v.ConfirmYes = "DISCARD";
			break;
		}
		if (!flag)
		{
			v.Issues.Add(("Pick a hull module below: it's placed in the middle of the pad", 1));
			return v;
		}
		Config current2 = Config.Current;
		bool flag2 = st.CargoKg > 0.0;
		double num = st.PowerUseKw + st.ThrustUseKw;
		double num2 = st.TurnSeconds(loaded: false);
		double num3 = st.TurnSeconds(loaded: true);
		v.Sections.Add(new ShipyardView.Section
		{
			Title = "SHIP"
		}.Add("Modules", st.Modules.ToString(), 0, $"{st.Blocks:N0} blocks  ·  {st.SizeX:0.0} × {st.SizeY:0.0} × {st.SizeZ:0.0} m").Add("Mass", Kg(st.MassKg), 0, flag2 ? (Kg(st.FullMassKg) + " with full cargo") : null).Add("Cargo", flag2 ? Kg(st.CargoKg) : "none", 0, (st.Cargo > 0) ? $"{st.Cargo} cargo block{((st.Cargo == 1) ? "" : "s")}" : null));
		ShipyardView.Section section = new ShipyardView.Section
		{
			Title = "POWER"
		};
		section.Add("Supply", (st.PowerSupplyKw > 0.0) ? Kw(st.PowerSupplyKw) : "no source", (st.PowerSupplyKw > 0.0) ? ((num > st.PowerSupplyKw) ? 1 : 0) : ((!(num > 0.0)) ? 1 : 2), (st.Power > 0) ? $"{st.Power} power block{((st.Power == 1) ? "" : "s")}" : null);
		if (st.BatteryKwh > 0.0)
		{
			section.Add("Batteries", Kw(st.BatteryKwh) + "h", 0, $"{st.Batteries} batter{((st.Batteries == 1) ? "y" : "ies")}");
		}
		section.Add("Max use", (num > 0.0) ? Kw(num) : "none", 0, (num > 0.0) ? "everything on, all thrusters firing" : null);
		v.Sections.Add(section);
		v.Sections.Add(new ShipyardView.Section
		{
			Title = "HANDLING"
		}.Add("Cockpits", st.Cockpits.ToString(), (st.Cockpits == 0) ? 2 : 0).Add("Gyroscopes", st.Gyros.ToString(), (st.Gyros == 0) ? 2 : ((num2 > (double)current2.MaxTurnSeconds) ? 1 : 0)).Add("90° turn", (st.Gyros == 0) ? "can't turn" : $"{num2:0.0} s", (st.Gyros == 0) ? 2 : ((num2 > (double)current2.MaxTurnSeconds) ? 1 : ((flag2 && num3 > (double)current2.MaxTurnSeconds) ? 1 : 0)), ((st.Gyros > 0) & flag2) ? $"{num3:0.0} s with full cargo" : null));
		if (st.Weapons > 0)
		{
			v.Sections[0].Add("Weapons", st.Weapons.ToString());
		}
		for (int num4 = 0; num4 < 6; num4++)
		{
			double num5 = st.Accel(num4);
			double num6 = st.AccelLoaded(num4);
			bool flag3 = st.SideForce[num4] > 0.0;
			double num7 = ((num4 <= 1) ? current2.MinMainAccel : current2.MinSideAccel);
			int num8 = ((st.SideCount[num4] != 0) ? ((!flag3) ? 2 : ((!(num5 >= num7)) ? 1 : 2)) : 0);
			int num9 = ((st.SideCount[num4] != 0) ? ((!flag3) ? 2 : ((!(num6 >= num7)) ? 1 : 2)) : 0);
			string item;
			if (st.SideCount[num4] != 0)
			{
				if (flag3)
				{
					item = (flag2 ? $"{num5:0.0}  ·  full {num6:0.0} m/s²" : $"{num5:0.0} m/s²");
				}
				else
				{
					item = "";
				}
			}
			else
			{
				item = "none";
			}
			double num10;
			if (flag3)
			{
				num10 = Math.Min(1.0, num5 / (num7 * 2.0));
			}
			else
			{
				num10 = ((st.SideCount[num4] > 0) ? 0.5 : 0.0);
			}
			double item2 = ((flag3 & flag2) ? Math.Min(1.0, num6 / (num7 * 2.0)) : num10);
			v.Thrust.Add((ShipStats.Sides[num4], st.SideCount[num4], item, num8, num10, item2, num9));
			v.ThrustLevel = Math.Max(v.ThrustLevel, (num8 == 0) ? 2 : ((num8 == 1 || num9 == 1) ? 1 : 0));
		}
		v.ThrustLegend = (flag2 ? "bright: full cargo  ·  faded: empty" : null);
		v.ThrustTitle = "THRUST IN SPACE";
		v.ThrustInfo = ((st.ThrustClasses.Count == 0) ? null : (string.Join("  ·  ", from k in st.ThrustClasses
			orderby k.Value descending
			select $"{k.Value} {k.Key.ToLowerInvariant()}") + " thrusters"));
		if (st.Thrusters > 0)
		{
			double num11 = st.SideForceAt(2, 0f);
			double num12 = st.SideForceAt(2, 1f);
			double g = ((st.MassKg > 0.0) ? (num11 / (st.MassKg * 9.81)) : 0.0);
			double g2 = ((st.FullMassKg > 0.0) ? (num11 / (st.FullMassKg * 9.81)) : 0.0);
			double g3 = ((st.MassKg > 0.0) ? (num12 / (st.MassKg * 9.81)) : 0.0);
			double g4 = ((st.FullMassKg > 0.0) ? (num12 / (st.FullMassKg * 9.81)) : 0.0);
			ShipyardView.Section section2 = new ShipyardView.Section
			{
				Title = "LIFT-OFF",
				After = true,
				Note = "The strongest gravity the ship can take off in (1 g = 9.81 m/s²)."
			};
			section2.Add("Without air", (num11 > 0.0) ? ("up to " + G(g)) : "can't", 0, ((num11 > 0.0) & flag2) ? (G(g2) + " with full cargo") : "moons, airless worlds");
			string text;
			if (!(num11 > 0.0) || !(num12 < 0.001))
			{
				text = ((num12 < num11 * 0.999 && num12 > 0.0) ? $"thrusters at {num12 / num11 * 100.0:0}% in air" : null);
			}
			else
			{
				text = (st.ThrustClasses.ContainsKey("Ion") ? "ion thrusters don't work in air" : "these thrusters don't work in air");
			}
			section2.Add("In air", (num12 > 0.001) ? ("up to " + G(g3)) : "can't", 0, ((num12 > 0.001) & flag2) ? (G(g4) + " with full cargo" + ((text != null) ? ("  ·  " + text) : "")) : text);
			v.Sections.Add(section2);
		}
		new List<string>();
		if (st.Cockpits == 0)
		{
			v.Issues.Add(("No cockpit", 2));
		}
		if (st.Thrusters == 0)
		{
			v.Issues.Add(("No thrusters", 2));
		}
		else
		{
			if (st.SideCount[0] == 0)
			{
				v.Issues.Add(("No forward thrust", 2));
			}
			if (st.SideCount[1] == 0)
			{
				v.Issues.Add(("Can't brake: no backward thrust", 2));
			}
			List<string> list = (from i in new int[4] { 2, 3, 4, 5 }
				where st.SideCount[i] == 0
				select ShipStats.Sides[i].ToLowerInvariant()).ToList();
			if (list.Count > 0)
			{
				v.Issues.Add(("No thrust " + string.Join(", ", list), 2));
			}
			List<string> list2 = (from i in Enumerable.Range(0, 6)
				where v.Thrust[i].Level == 1
				select ShipStats.Sides[i].ToLowerInvariant()).ToList();
			if (list2.Count > 0)
			{
				v.Issues.Add(("Weak thrust in space: " + string.Join(", ", list2), 1));
			}
			List<string> list3 = (from i in Enumerable.Range(0, 6)
				where v.Thrust[i].Level == 2 && v.Thrust[i].LoadedLevel == 1
				select ShipStats.Sides[i].ToLowerInvariant()).ToList();
			if (list3.Count > 0)
			{
				v.Issues.Add(("Weak with full cargo: " + string.Join(", ", list3), 1));
			}
		}
		if (st.PowerSupplyKw <= 0.0)
		{
			v.Issues.Add(("No power source", (!(num > 0.0)) ? 1 : 2));
		}
		else if (num > st.PowerSupplyKw)
		{
			v.Issues.Add(("Not enough power at full use (" + Kw(num - st.PowerSupplyKw) + " short)", 1));
		}
		if (st.Gyros == 0)
		{
			v.Issues.Add(("No gyroscopes: the ship can't turn", 2));
		}
		else if (num2 > (double)current2.MaxTurnSeconds)
		{
			v.Issues.Add(($"Turns slowly (90° in {num2:0.0} s): add gyroscopes", 1));
		}
		else if (flag2 && num3 > (double)current2.MaxTurnSeconds)
		{
			v.Issues.Add(($"Turns slowly with full cargo ({num3:0.0} s)", 1));
		}
		v.Issues.Sort(((string Text, int Level) x, (string Text, int Level) y) => y.Level.CompareTo(x.Level));
		int num13 = Builder.Editable.Count((CubeGridComponent x) => x != null && !x.GridClosing && x != Builder.Ship);
		if (num13 > 0)
		{
			v.Notes.Add((num13 == 1) ? "1 piece set aside: snap it on, or it isn't built" : $"{num13} pieces set aside: snap them on, or they aren't built");
		}
		if (st.Cockpits == 0 && st.Thrusters > 0)
		{
			v.Notes.Add("No cockpit: thrust sides are the grid's own axes");
		}
		if (st.ThrustEstimated)
		{
			v.Notes.Add("Some thruster directions estimated");
		}
		if (st.UsesHydrogen)
		{
			v.Notes.Add("Hydrogen use isn't counted in power");
		}
		return v;
		static string G(double num14)
		{
			if (num14 >= 0.995)
			{
				return $"{num14:0.0} g";
			}
			return $"{num14:0.00} g";
		}
	}

	private static string Kg(double kg)
	{
		if (kg >= 1000.0)
		{
			return $"{kg / 1000.0:0.0} t";
		}
		return $"{kg:0} kg";
	}

	private static string Kw(double kw)
	{
		if (!(kw >= 1000.0))
		{
			if (kw >= 10.0)
			{
				return $"{kw:0} kW";
			}
			return $"{kw:0.0} kW";
		}
		return $"{kw / 1000.0:0.00} MW";
	}

	private static Entity Character()
	{
		try
		{
			return SnapSystem.Players?.LocalPlayerController?.GetBottomControllable()?.Entity;
		}
		catch
		{
			return null;
		}
	}

	private static Vector3D VirtualOrigin(Vector3D station)
	{
		Config current = Config.Current;
		double num = Math.Sqrt(station.X * station.X + station.Y * station.Y + station.Z * station.Z);
		Vector3D vector3D = ((num > 1.0) ? new Vector3D(station.X / num, station.Y / num, station.Z / num) : new Vector3D(0.0, 0.0, 1.0));
		return new Vector3D(station.X + vector3D.X * (double)current.VirtualSpaceDistance, station.Y + vector3D.Y * (double)current.VirtualSpaceDistance, station.Z + vector3D.Z * (double)current.VirtualSpaceDistance);
	}

	private static CubeGridComponent FindPlayerShip(Vector3D near)
	{
		HashSet<string> hashSet = Known();
		CubeGridComponent result = null;
		double num = Config.Current.ModifyRadius;
		foreach (Entity entity in SnapSystem.Client.Entities)
		{
			CubeGridComponent cubeGridComponent = entity.TryGet<CubeGridComponent>();
			if (cubeGridComponent == null || cubeGridComponent.GridClosing)
			{
				continue;
			}
			string text = SnapMath.GridName(cubeGridComponent);
			if (text == null || !hashSet.Contains(text))
			{
				GridAssembly gridAssembly = Assemblies.Of(cubeGridComponent, create: false);
				if (gridAssembly == null || gridAssembly.Modules.Count <= 0)
				{
					continue;
				}
			}
			double num2 = Dist(SnapMath.GridTransform(cubeGridComponent).Position, near);
			if (num2 < num)
			{
				num = num2;
				result = cubeGridComponent;
			}
		}
		return result;
	}

	private static IEnumerable<CubeGridComponent> GridsNear(Vector3D p, double r)
	{
		List<CubeGridComponent> list = new List<CubeGridComponent>();
		foreach (Entity entity in SnapSystem.Client.Entities)
		{
			CubeGridComponent cubeGridComponent = entity.TryGet<CubeGridComponent>();
			if (cubeGridComponent != null && !cubeGridComponent.GridClosing && Dist(SnapMath.GridTransform(cubeGridComponent).Position, p) <= r)
			{
				list.Add(cubeGridComponent);
			}
		}
		return list;
	}

	private static CubeGridComponent FindGridNear(Vector3D p, double r, string name, CubeGridComponent except)
	{
		foreach (CubeGridComponent item in GridsNear(p, r))
		{
			if (item != except && (name == null || SnapMath.GridName(item) == name))
			{
				return item;
			}
		}
		return null;
	}

	private static Vector3D Forward(Quaternion q)
	{
		Vector3 vector = Vector3.Transform(new Vector3(0f, 0f, -1f), q);
		return new Vector3D(vector.X, vector.Y, vector.Z);
	}

	private static double Dist(Vector3D a, Vector3D b)
	{
		double num = a.X - b.X;
		double num2 = a.Y - b.Y;
		double num3 = a.Z - b.Z;
		return Math.Sqrt(num * num + num2 * num2 + num3 * num3);
	}

	private static string Fmt(Vector3D v)
	{
		return $"({v.X:F0}, {v.Y:F0}, {v.Z:F0})";
	}

	private static HashSet<string> Known()
	{
		if (_known != null)
		{
			return _known;
		}
		_known = new HashSet<string>(StringComparer.Ordinal);
		try
		{
			if (File.Exists(KnownFile))
			{
				_known.UnionWith(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(KnownFile)) ?? new List<string>());
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Shipyard ships list: " + ex.Message);
		}
		return _known;
	}

	private static void Remember(string name)
	{
		if (string.IsNullOrEmpty(name) || !Known().Add(name))
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(KnownFile));
			File.WriteAllText(KnownFile, JsonSerializer.Serialize(_known.ToList()));
		}
		catch (Exception ex)
		{
			Log.Warn("Saving shipyard ships list: " + ex.Message);
		}
	}
}

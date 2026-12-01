using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.GameSystems;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.GridPrefabs;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2Shipyard;

internal static class PasteSnap
{
	private sealed class Placement
	{
		public Port Module;

		public Rot R;

		public V3 T;

		public int Fit;
	}

	private sealed class PressCapture
	{
		public string Name;

		public List<Port> Ports;

		public List<BoundingBoxI> Blocks;

		public (bool Carrying, ShipModule Moving) Builder;

		public bool ModuleBlueprint;
	}

	private sealed class PendingNewGrid
	{
		public CubeGridComponent Grid;

		public string Name;

		public List<Port> Ports;

		public List<BoundingBoxI> Blocks;

		public ulong Frame;
	}

	private static AccessTools.FieldRef<BlockPlacerEntityComponent, BlockPlacerEntityComponent.PlacementCaches> CachesRef;

	private static AccessTools.FieldRef<BlockPlacerEntityComponent, BlockPlacerSessionComponent> PlacerData;

	private static volatile BlockPlacerEntityComponent _placer;

	private static ulong _placerFrame;

	public static bool PasteActive;

	public static int LoadedModuleCount;

	private static bool _fromModuleBlueprint;

	public static bool LoadedFromBuilder;

	private static object _bundleKey;

	private static List<Port> _modulePorts = new List<Port>();

	private static List<BoundingBoxI> _moduleBlocks = new List<BoundingBoxI>();

	private static string _moduleName;

	private static string _moduleSource;

	private static volatile SnapResult _snap;

	private static int _cycle;

	private static int _roll;

	private static bool _enabled = true;

	private static SnapResult _pending;

	private static PlacementTarget _setGrid;

	private static CubeGridComponent _setGridOwner;

	private static BlockPlacementTarget _setBlock;

	private static CubeBlockComponent _setBlockOwner;

	private static string _appliedKey;

	private static string _validatedKey;

	public static BuildResultEnum LastCanPlace;

	public static bool LastNewGrid;

	private static bool _depthWarned;

	public static bool LastFreeNewGrid = true;

	public static BuildResultEnum LastFreeCanPlace = BuildResultEnum.Success;

	private static MethodInfo BuildMethod;

	private static ulong _releaseAt;

	private static readonly Dictionary<(CubeGridComponent, string), bool> FitCache = new Dictionary<(CubeGridComponent, string), bool>();

	private static object _fitBundle;

	private static ulong _fitFrame;

	private static bool _pressBlocked;

	private static MethodInfo SetCanPlace;

	private static BuildResultEnum? _redReason;

	private static (Rot R, V3 T)? _released;

	private static PressCapture _press;

	private static readonly List<PendingNewGrid> PendingNew = new List<PendingNewGrid>();

	private static readonly List<(CubeGridComponent Grid, ModuleInstance Inst, ulong Frame)> Verify = new List<(CubeGridComponent, ModuleInstance, ulong)>();

	public static int ModulePortCount => _modulePorts.Count;

	public static string ModuleName => _moduleName;

	public static IReadOnlyList<Port> ModulePorts => _modulePorts;

	public static SnapResult Current => _snap;

	public static bool MustSnap
	{
		get
		{
			if (PasteActive && _enabled && _modulePorts.Count > 0 && Builder.Active && Builder.Ship != null && !Builder.Ship.GridClosing)
			{
				return !SetAsideOk;
			}
			return false;
		}
	}

	public static bool SetAsideOk
	{
		get
		{
			if (_snap == null && SnapSystem.Aim.Grid == null)
			{
				return LastFreeNewGrid;
			}
			return false;
		}
	}

	public static bool SetAsideFits
	{
		get
		{
			if (SetAsideOk)
			{
				return LastFreeCanPlace == BuildResultEnum.Success;
			}
			return false;
		}
	}

	public static bool CanDrop
	{
		get
		{
			if (PasteActive)
			{
				if (!OverridingNow() || LastCanPlace != BuildResultEnum.Success)
				{
					if (_snap == null)
					{
						if (!SetAsideFits)
						{
							return !MustSnap;
						}
						return true;
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	public static bool HidePreview => false;

	internal static void DeclareMembers(Feature f)
	{
		FieldInfo fieldInfo = f.NeedField(typeof(BlockPlacerEntityComponent), "_placerCaches");
		if (fieldInfo != null)
		{
			CachesRef = AccessTools.FieldRefAccess<BlockPlacerEntityComponent, BlockPlacerEntityComponent.PlacementCaches>(fieldInfo);
		}
		FieldInfo fieldInfo2 = f.NeedField(typeof(BlockPlacerEntityComponent), "_data");
		if (fieldInfo2 != null)
		{
			PlacerData = AccessTools.FieldRefAccess<BlockPlacerEntityComponent, BlockPlacerSessionComponent>(fieldInfo2);
		}
		BuildMethod = f.NeedMethod(typeof(BlockPlacerEntityComponent), "Build", new Type[2]
		{
			typeof(bool),
			typeof(ControlActivation)
		}) as MethodInfo;
		SetCanPlace = f.NeedProperty(typeof(BlockPlacementValidation), "CanPlace")?.GetSetMethod(nonPublic: true);
		f.Need("BlockPlacementValidation.CanPlace setter", () => SetCanPlace != null);
	}

	public static void OnPlacerActive(BlockPlacerEntityComponent placer)
	{
		_placer = placer;
		_placerFrame = SnapSystem.Frame;
	}

	public static void Update()
	{
		ReleaseBuildIfDue();
		if (PendingNew.Count > 0)
		{
			ProcessPendingNew();
		}
		if (Verify.Count > 0)
		{
			ProcessVerify();
		}
		BlockPlacerEntityComponent placer = _placer;
		if (placer == null || SnapSystem.Frame - _placerFrame > 3 || !placer.IsPasteMode || placer.ActivePrefab == null)
		{
			if (PasteActive)
			{
				Log.Info("Paste tool closed");
			}
			PasteActive = false;
			_snap = null;
			_bundleKey = null;
			_modulePorts = new List<Port>();
			return;
		}
		PasteActive = true;
		FollowCursorDepth(placer);
		ActiveBundleData activePrefab = placer.ActivePrefab;
		if (activePrefab != _bundleKey)
		{
			_bundleKey = activePrefab;
			_snap = null;
			LoadModule(activePrefab);
			_cycle = 0;
			_roll = 0;
		}
		if (placer.AlignedBlock?.Target is CubeBlockPlacementTarget { Block: var block } cubeBlockPlacementTarget && block?.Grid != null && cubeBlockPlacementTarget.Block.Grid != _snap?.Grid)
		{
			SnapSystem.Touch(cubeBlockPlacementTarget.Block.Grid);
		}
		_snap = ((_enabled && _modulePorts.Count > 0) ? ComputeSnap(_snap) : null);
	}

	private static void FollowCursorDepth(BlockPlacerEntityComponent placer)
	{
		if (!Shipyard.Active || !OrbitCam.Active)
		{
			return;
		}
		float num = OrbitCam.FocusDepth();
		if (num <= 0f)
		{
			return;
		}
		try
		{
			AccessTools.FieldRef<BlockPlacerEntityComponent, BlockPlacerSessionComponent> placerData = PlacerData;
			BlockPlacerSessionComponent blockPlacerSessionComponent = ((placerData != null) ? placerData(placer) : null);
			if (blockPlacerSessionComponent != null)
			{
				blockPlacerSessionComponent.BuildDistance = num;
			}
		}
		catch (Exception ex)
		{
			if (!_depthWarned)
			{
				_depthWarned = true;
				Log.Warn("Held module depth: " + ex.Message);
			}
		}
	}

	private static void LoadModule(ActiveBundleData ap)
	{
		_modulePorts = new List<Port>();
		_moduleBlocks = new List<BoundingBoxI>();
		_moduleSource = null;
		EntityBundle b = ap.Bundle?.Bundle;
		_moduleName = BundleGridName(b) ?? "Module";
		LoadedModuleCount++;
		LoadedFromBuilder = false;
		_fromModuleBlueprint = false;
		if (Builder.TryTakeOverride(out var name, out var ports))
		{
			LoadedFromBuilder = true;
			_moduleName = name;
			_modulePorts = ports;
			_moduleSource = "ship builder";
			try
			{
				_moduleBlocks = BundleBlocks(b);
			}
			catch (Exception ex)
			{
				Log.Warn("Bundle block scan failed: " + ex.Message);
			}
			Log.Info($"Paste tool: module '{_moduleName}' from the ship builder -> {_modulePorts.Count} snap points, {_moduleBlocks.Count} blocks");
			return;
		}
		IPrefabOrigin prefabOrigin = ap.PrefabOrigin;
		string text = null;
		if (prefabOrigin is Blueprint { Id: var id })
		{
			text = id.ToString();
		}
		else if (prefabOrigin is BlueprintToolbarTile { BlueprintId: var blueprintId })
		{
			text = blueprintId.ToString();
		}
		List<Port> list = null;
		if (text != null)
		{
			list = BlueprintLink.ReadBlueprintPorts(text, out var path);
			if (list != null)
			{
				_moduleSource = "blueprint file " + path;
				_fromModuleBlueprint = true;
			}
		}
		if (list == null)
		{
			List<BoundingBoxI> blocks = null;
			try
			{
				blocks = BundleBlocks(b);
			}
			catch
			{
			}
			string text2 = ((blocks == null) ? null : Store.FindFittingDesign(_moduleName, new HashSet<V3>(blocks.Select((BoundingBoxI boundingBoxI) => SnapMath.ToV3(boundingBoxI.Min))), (V3 cell) => blocks.Any((BoundingBoxI boundingBoxI) => cell.X >= boundingBoxI.Min.X && cell.X <= boundingBoxI.Max.X && cell.Y >= boundingBoxI.Min.Y && cell.Y <= boundingBoxI.Max.Y && cell.Z >= boundingBoxI.Min.Z && cell.Z <= boundingBoxI.Max.Z)));
			List<Port> list2 = ((text2 != null) ? Store.Design(text2) : null);
			if (list2 != null)
			{
				list = list2.Select((Port p) => p.Clone()).ToList();
				_moduleSource = "design '" + text2 + "'";
				_moduleName = text2;
			}
		}
		_modulePorts = list ?? new List<Port>();
		foreach (Port modulePort in _modulePorts)
		{
			modulePort.Module = null;
		}
		try
		{
			_moduleBlocks = BundleBlocks(b);
		}
		catch (Exception ex2)
		{
			Log.Warn("Bundle block scan failed: " + ex2.Message);
		}
		Log.Info($"Paste tool: module '{_moduleName}' origin={prefabOrigin?.GetType().Name ?? "none"} blueprint={text ?? "-"} -> {_modulePorts.Count} snap points" + ((_moduleSource != null) ? (" from " + _moduleSource) : "") + $", {_moduleBlocks.Count} blocks");
	}

	private static SnapResult ComputeSnap(SnapResult prev)
	{
		Aim aim = SnapSystem.Aim;
		if (!aim.Valid)
		{
			return null;
		}
		Config current = Config.Current;
		List<(CubeGridComponent, Port, double)> list = new List<(CubeGridComponent, Port, double)>();
		IEnumerable<CubeGridComponent> enumerable;
		if (!Builder.Active)
		{
			IEnumerable<CubeGridComponent> keys = SnapSystem.KnownGrids.Keys;
			enumerable = keys;
		}
		else
		{
			enumerable = Builder.SnapTargets;
		}
		foreach (CubeGridComponent item in enumerable)
		{
			if (item.GridClosing)
			{
				continue;
			}
			WorldTransform wt = SnapMath.GridTransform(item);
			foreach (var item2 in SnapSystem.PortsOf(item))
			{
				var (p, flag, design) = item2;
				if (flag || Builder.IsMovingPort(item, p, design) || !_modulePorts.Any((Port m) => Port.Compatible(m, p)))
				{
					continue;
				}
				Vector3D vector3D = SnapMath.LocalHalfToWorld(p.Pos, wt) - aim.Origin;
				double num = vector3D.X * aim.Dir.X + vector3D.Y * aim.Dir.Y + vector3D.Z * aim.Dir.Z;
				if (!(num < 0.5) && !(num > OrbitCam.SnapReach))
				{
					double num2 = vector3D.X - aim.Dir.X * num;
					double num3 = vector3D.Y - aim.Dir.Y * num;
					double num4 = vector3D.Z - aim.Dir.Z * num;
					double num5 = Math.Sqrt(num2 * num2 + num3 * num3 + num4 * num4);
					bool flag2 = prev != null && prev.Grid == item && prev.Host.Key == p.Key;
					double num6 = OrbitCam.SnapTolerance(num);
					if (!(num5 > num6 * (flag2 ? 1.5 : 1.0)))
					{
						list.Add((item, p, num5 / num6 * (double)current.SnapRadius + 0.01 * num - (flag2 ? 0.75 : 0.0)));
					}
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		list.Sort(((CubeGridComponent Grid, Port Port, double Score) x, (CubeGridComponent Grid, Port Port, double Score) y) => x.Score.CompareTo(y.Score));
		CubeGridComponent cubeGridComponent = null;
		Port port = null;
		List<Placement> list2 = null;
		int num7 = 0;
		foreach (var h in list.Take(8))
		{
			List<Port> free = (from x in SnapSystem.PortsOf(h.Item1)
				where !x.Mated && !Builder.IsMovingPort(h.Item1, x.Port, x.Design)
				select x.Port).ToList();
			List<Placement> list3 = Placements(h.Item2, free);
			if (list3.Count == 0)
			{
				num7++;
				continue;
			}
			cubeGridComponent = h.Item1;
			port = h.Item2;
			list2 = list3;
			break;
		}
		bool flag3 = false;
		if (cubeGridComponent == null)
		{
			(CubeGridComponent Grid, Port Port, double Score) h2 = list[0];
			List<Port> free2 = (from x in SnapSystem.PortsOf(h2.Grid)
				where !x.Mated && !Builder.IsMovingPort(h2.Grid, x.Port, x.Design)
				select x.Port).ToList();
			List<Placement> list4 = new List<Placement>();
			for (int num8 = 0; num8 < 4; num8++)
			{
				V3 b = Rot.Turn(h2.Port.Up, h2.Port.Normal, num8);
				foreach (Port modulePort in _modulePorts)
				{
					if (Port.Compatible(modulePort, h2.Port))
					{
						Rot r = Rot.FromPairs(modulePort.Normal, modulePort.Up, -h2.Port.Normal, b);
						V3 v = h2.Port.Pos - r.Apply(modulePort.Pos);
						if (v.AllEven)
						{
							list4.Add(new Placement
							{
								Module = modulePort,
								R = r,
								T = v.Half,
								Fit = FitCount(r, v.Half, free2)
							});
						}
					}
				}
			}
			if (prev == null || prev.Problem == null || prev.Host.Key != h2.Port.Key)
			{
				Log.Info($"No full match at {h2.Port.Label}@{h2.Port.Pos} on '{SnapMath.GridName(h2.Grid)}': the module's snap points on that face don't all line up with free host snap points");
			}
			if (list4.Count == 0 || !Builder.Active || Builder.Ship == null)
			{
				return new SnapResult
				{
					Grid = h2.Grid,
					Host = h2.Port,
					Module = _modulePorts.First((Port m) => Port.Compatible(m, h2.Port)),
					Key = "nomatch|" + h2.Port.Key,
					Problem = "its snap points don't all line up here"
				};
			}
			cubeGridComponent = h2.Grid;
			port = h2.Port;
			list2 = list4.OrderByDescending((Placement x) => x.Fit).Take(1).ToList();
			flag3 = true;
		}
		int num9 = ((_cycle + _roll) % list2.Count + list2.Count) % list2.Count;
		Placement placement = list2[num9];
		Port module = placement.Module;
		string text = $"{(flag3 ? "nomatch|" : "")}{_bundleKey?.GetHashCode()}|{cubeGridComponent.GetHashCode()}|{port.Key}|{num9}|{list2.Count}";
		if (prev != null && prev.Key == text)
		{
			return prev;
		}
		SnapResult r2 = new SnapResult
		{
			Grid = cubeGridComponent,
			Host = port,
			Module = module,
			ModuleIndex = num9,
			ModuleCount = list2.Count,
			Key = text,
			Fit = placement.Fit,
			ModuleTotal = _modulePorts.Count
		};
		r2.R = placement.R;
		V3 v2 = port.Pos - r2.R.Apply(module.Pos);
		r2.T = v2.Half;
		r2.Matrix = SnapMath.ToMatrixI(r2.R);
		V3 cell = (port.Pos - port.Normal).Half;
		cubeGridComponent.VisitAllBlocksWithComponent((CubeBlockComponent cubeBlockComponent) =>
		{
			if (r2.Block == null && !cubeBlockComponent.Generated)
			{
				BoundingBoxI aABB = cubeBlockComponent.AABB;
				if (cell.X >= aABB.Min.X && cell.X <= aABB.Max.X && cell.Y >= aABB.Min.Y && cell.Y <= aABB.Max.Y && cell.Z >= aABB.Min.Z && cell.Z <= aABB.Max.Z)
				{
					r2.Block = cubeBlockComponent;
				}
			}
		}, includeSubgrids: false);
		if (r2.Block == null)
		{
			r2.Problem = "no block behind the host snap point";
			Log.Warn($"Snap {module.Label}->{port.Label} on '{SnapMath.GridName(cubeGridComponent)}': {r2.Problem} (cell {cell})");
			return r2;
		}
		if (flag3)
		{
			r2.PreviewOnly = true;
			r2.Problem = "its snap points don't all line up here";
			return r2;
		}
		r2.Valid = true;
		Log.Info($"Snap target: module {module.Label}@{module.Pos}{module.Normal.AxisName()} -> host {port.Label}@{port.Pos}{port.Normal.AxisName()} on '{SnapMath.GridName(cubeGridComponent)}', R={r2.R} T={r2.T} roll={_roll}");
		return r2;
	}

	private static int Dot(V3 a, V3 b)
	{
		return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
	}

	private static List<Placement> Placements(Port h, List<Port> free)
	{
		List<Placement> list = new List<Placement>();
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < 4; i++)
		{
			V3 b = Rot.Turn(h.Up, h.Normal, i);
			foreach (Port modulePort in _modulePorts)
			{
				if (!Port.Compatible(modulePort, h))
				{
					continue;
				}
				Rot r = Rot.FromPairs(modulePort.Normal, modulePort.Up, -h.Normal, b);
				V3 v = h.Pos - r.Apply(modulePort.Pos);
				if (v.AllEven)
				{
					V3 half = v.Half;
					if (hashSet.Add(r.ToString() + "|" + half) && FaceMatches(modulePort, h, r, half, free))
					{
						list.Add(new Placement
						{
							Module = modulePort,
							R = r,
							T = half,
							Fit = FitCount(r, half, free)
						});
					}
				}
			}
		}
		return list.OrderByDescending((Placement x) => x.Fit).ToList();
	}

	private static bool FaceMatches(Port m, Port h, Rot r, V3 t, List<Port> free)
	{
		if (m.Kind == PortKind.Plug)
		{
			foreach (Port modulePort in _modulePorts)
			{
				if (modulePort.Kind == PortKind.Plug)
				{
					Port tp = modulePort.Transformed(r, t);
					if (!free.Any((Port hp) => hp.Pos == tp.Pos && hp.Normal == -tp.Normal && Port.Compatible(tp, hp)))
					{
						return false;
					}
				}
			}
		}
		int plane = Dot(m.Pos, m.Normal);
		List<Port> list = (from x in _modulePorts
			where x.Normal == m.Normal && Dot(x.Pos, x.Normal) == plane
			select x.Transformed(r, t)).ToList();
		foreach (Port tp2 in list)
		{
			if (!free.Any((Port hp) => hp.Pos == tp2.Pos && hp.Normal == -tp2.Normal && Port.Compatible(tp2, hp)))
			{
				return false;
			}
		}
		int num = list.Min((Port x) => x.Pos.X);
		int num2 = list.Max((Port x) => x.Pos.X);
		int num3 = list.Min((Port x) => x.Pos.Y);
		int num4 = list.Max((Port x) => x.Pos.Y);
		int num5 = list.Min((Port x) => x.Pos.Z);
		int num6 = list.Max((Port x) => x.Pos.Z);
		int num7 = Dot(h.Pos, h.Normal);
		foreach (Port item in free)
		{
			if (!(item.Normal != h.Normal) && Dot(item.Pos, item.Normal) == num7)
			{
				V3 q = item.Pos;
				if (q.X >= num && q.X <= num2 && q.Y >= num3 && q.Y <= num4 && q.Z >= num5 && q.Z <= num6 && !list.Any((Port port) => port.Pos == q))
				{
					return false;
				}
			}
		}
		return true;
	}

	private static int FitCount(Rot r, V3 t, List<Port> free)
	{
		int num = 0;
		foreach (Port modulePort in _modulePorts)
		{
			Port port = modulePort.Transformed(r, t);
			foreach (Port item in free)
			{
				if (item.Pos == port.Pos && item.Normal == -port.Normal && Port.Compatible(port, item))
				{
					num++;
					break;
				}
			}
		}
		return num;
	}

	private static int FitCount(Port m, Port h, V3 hostUp, List<Port> free)
	{
		Rot r = Rot.FromPairs(m.Normal, m.Up, -h.Normal, hostUp);
		V3 v = h.Pos - r.Apply(m.Pos);
		if (!v.AllEven)
		{
			return 0;
		}
		V3 half = v.Half;
		int num = 0;
		foreach (Port modulePort in _modulePorts)
		{
			Port port = modulePort.Transformed(r, half);
			foreach (Port item in free)
			{
				if (item.Pos == port.Pos && item.Normal == -port.Normal && Port.Compatible(port, item))
				{
					num++;
					break;
				}
			}
		}
		return num;
	}

	public static void CyclePort()
	{
		_cycle++;
		SnapSystem.Notify("Snap point", (_snap != null) ? $"Using module snap point {(_snap.ModuleIndex + 1) % Math.Max(1, _snap.ModuleCount) + 1}/{_snap.ModuleCount}" : "Next snap point", 1.5);
	}

	public static void CycleRoll()
	{
		_roll = (_roll + 1) % 4;
	}

	public static void ToggleEnabled()
	{
		_enabled = !_enabled;
		SnapSystem.Notify("Module snapping " + (_enabled ? "ON" : "OFF"), _enabled ? "Pasted modules snap to free snap points." : "Normal paste placement.", 2.0);
		Log.Info("Snapping " + (_enabled ? "enabled" : "disabled"));
	}

	public static (string Title, string Text, int Tone) Status()
	{
		Config current = Config.Current;
		string text = _moduleName?.ToUpperInvariant();
		if (!_enabled)
		{
			return (Title: text, Text: $"Snapping off   [{current.SnapToggle}] on", Tone: 0);
		}
		SnapResult snap = _snap;
		if (snap == null)
		{
			if (Builder.Active && Builder.Ship != null)
			{
				if (SetAsideFits)
				{
					return (Title: text, Text: OrbitCam.Active ? "Release here to set it aside in open space" : "LMB set aside here", Tone: 0);
				}
				if (SetAsideOk)
				{
					return (Title: text + "  ✕", Text: "Something is in the way", Tone: 2);
				}
				return (Title: text + "  ✕", Text: OrbitCam.Active ? "Move to a green snap point, or off the ship to set it aside" : "Aim at a highlighted snap point, or at empty space to set it aside", Tone: 2);
			}
			return (Title: text, Text: "Aim at a highlighted snap point, or place freely", Tone: 0);
		}
		if (!snap.Valid)
		{
			return (Title: text + "  ✕", Text: "Doesn't fit here", Tone: 2);
		}
		if (LastCanPlace != BuildResultEnum.Success)
		{
			return (Title: text + "  ✕", Text: "Blocked", Tone: 2);
		}
		string text2 = ((snap.ModuleCount > 1) ? $"   [{(OrbitCam.Active ? "R" : current.Roll.ToString())}] next fit ({snap.ModuleIndex + 1}/{snap.ModuleCount})" : "");
		return (Title: text + "  ✓", Text: (OrbitCam.Active ? "Click or release here to place" : "LMB place") + text2, Tone: 1);
	}

	public static string StatusText()
	{
		return Status().Text;
	}

	public static void DropHere()
	{
		if (PasteActive)
		{
			if (CanDrop)
			{
				PressBuild();
				return;
			}
			Log.Info("Drop: no fit here, drag cancelled");
			Gizmos.FlashRefusal();
			CancelCarry();
		}
	}

	public static void PressBuild()
	{
		BlockPlacerEntityComponent placer = _placer;
		if (placer == null || BuildMethod == null)
		{
			return;
		}
		try
		{
			BuildMethod.Invoke(placer, new object[2]
			{
				true,
				ControlActivation.Start
			});
			_releaseAt = SnapSystem.Frame + 2;
		}
		catch (Exception ex)
		{
			Log.Warn("Drop: " + ex.Message);
		}
	}

	private static void ReleaseBuildIfDue()
	{
		if (_releaseAt == 0L || SnapSystem.Frame < _releaseAt)
		{
			return;
		}
		_releaseAt = 0uL;
		BlockPlacerEntityComponent placer = _placer;
		if (placer == null || BuildMethod == null)
		{
			return;
		}
		try
		{
			BuildMethod.Invoke(placer, new object[2]
			{
				false,
				ControlActivation.End
			});
		}
		catch (Exception ex)
		{
			Log.Warn("Drop release: " + ex.Message);
		}
	}

	public static void CancelCarry()
	{
		try
		{
			ToolbarInputHandlerComponent toolbarInputHandlerComponent = SnapSystem.ToolbarHandler();
			AccessTools.Method(toolbarInputHandlerComponent?.GetType(), "DeactivateCopyPaste", new Type[1] { typeof(bool) })?.Invoke(toolbarInputHandlerComponent, new object[1] { true });
		}
		catch (Exception ex)
		{
			Log.Warn("Cancel carry: " + ex.Message);
		}
	}

	public static bool Fits(CubeGridComponent grid, Port p)
	{
		if (_fitBundle != _bundleKey || SnapSystem.Frame - _fitFrame > 15)
		{
			FitCache.Clear();
			_fitBundle = _bundleKey;
			_fitFrame = SnapSystem.Frame;
		}
		if (FitCache.TryGetValue((grid, p.Key), out var value))
		{
			return value;
		}
		List<Port> free = (from x in SnapSystem.PortsOf(grid)
			where !x.Mated && !Builder.IsMovingPort(grid, x.Port, x.Design)
			select x.Port).ToList();
		value = Placements(p, free).Count > 0;
		FitCache[(grid, p.Key)] = value;
		return value;
	}

	public static bool AllowBuild(BlockPlacerEntityComponent placer, bool value)
	{
		if (!placer.IsPasteMode)
		{
			return true;
		}
		if (value)
		{
			if (Palette.CursorOver)
			{
				_pressBlocked = true;
				return false;
			}
			_pressBlocked = MustSnap && !OverridingNow();
			if (_pressBlocked)
			{
				Gizmos.FlashRefusal();
			}
			return !_pressBlocked;
		}
		if (_pressBlocked)
		{
			_pressBlocked = false;
			return false;
		}
		return true;
	}

	public static bool OverridingNow()
	{
		SnapResult snap = _snap;
		BlockPlacerEntityComponent placer = _placer;
		if (_enabled && snap != null && snap.Valid && placer != null && placer.IsPasteMode && placer.Building == null)
		{
			return !snap.Grid.GridClosing;
		}
		return false;
	}

	public static bool PositioningNow()
	{
		SnapResult snap = _snap;
		BlockPlacerEntityComponent placer = _placer;
		if (_enabled && snap != null && (snap.Valid || snap.PreviewOnly) && placer != null && placer.IsPasteMode && placer.Building == null)
		{
			return !snap.Grid.GridClosing;
		}
		return false;
	}

	private static BuildResultEnum RedReason()
	{
		if (_redReason.HasValue)
		{
			return _redReason.Value;
		}
		BuildResultEnum buildResultEnum = BuildResultEnum.Success;
		try
		{
			if (_placer?.Definition != null)
			{
				buildResultEnum = _placer.Definition.PreviewHidingReasons;
			}
		}
		catch
		{
		}
		BuildResultEnum[] array = new BuildResultEnum[5]
		{
			BuildResultEnum.FailedOccupiedCollision,
			BuildResultEnum.FailedOccupiedGridCells,
			BuildResultEnum.FailedGameplayRules,
			BuildResultEnum.FailedMissingMountPoint,
			BuildResultEnum.FailedUnsupported
		};
		foreach (BuildResultEnum buildResultEnum2 in array)
		{
			if ((buildResultEnum & buildResultEnum2) == 0)
			{
				_redReason = buildResultEnum2;
				break;
			}
		}
		BuildResultEnum valueOrDefault = _redReason.GetValueOrDefault();
		if (!_redReason.HasValue)
		{
			valueOrDefault = BuildResultEnum.FailedOccupiedCollision;
			_redReason = valueOrDefault;
		}
		Log.Info($"Red preview reason: {_redReason} (preview hidden for: {buildResultEnum})");
		return _redReason.Value;
	}

	public static void Override(ref BlockPlacerEntityComponent.TransformsData transforms, ref PlacementTarget alignedGrid)
	{
		BlockPlacerEntityComponent placer = _placer;
		if (placer == null)
		{
			return;
		}
		if (!PositioningNow())
		{
			if (_appliedKey != null && placer.Building == null)
			{
				_appliedKey = null;
				_setGrid = null;
				_setGridOwner = null;
				_setBlock = null;
				_setBlockOwner = null;
				Invalidate(placer);
			}
			return;
		}
		SnapResult snap = _snap;
		if (placer.AlignedGrid.Target != _setGrid || _setGridOwner != snap.Grid)
		{
			_setGrid = new GridPlacementTarget(snap.Grid);
			_setGridOwner = snap.Grid;
			placer.AlignedGrid.SetTarget(_setGrid);
		}
		if (placer.AlignedBlock.Target != _setBlock || _setBlockOwner != snap.Block)
		{
			_setBlock = new CubeBlockPlacementTarget(snap.Block);
			_setBlockOwner = snap.Block;
			placer.AlignedBlock.SetTarget(_setBlock);
		}
		alignedGrid = placer.AlignedGrid.Target ?? _setGrid;
		transforms.AlignedTransform = alignedGrid.WorldTransform;
		transforms.RayPosition = SnapMath.ToVI(snap.T);
		transforms.PositionOffset = Vector3I.Zero;
		transforms.MountPoint = null;
		transforms.Rotation = snap.Matrix;
		if (_appliedKey != snap.Key)
		{
			_appliedKey = snap.Key;
			Invalidate(placer);
		}
	}

	private static void Invalidate(BlockPlacerEntityComponent c)
	{
		try
		{
			AccessTools.FieldRef<BlockPlacerEntityComponent, BlockPlacerEntityComponent.PlacementCaches> cachesRef = CachesRef;
			BlockPlacerEntityComponent.PlacementCaches obj = ((cachesRef != null) ? cachesRef(c) : null);
			obj?.InvalidateLocalCaches();
			obj?.InvalidateWorldCaches();
		}
		catch (Exception ex)
		{
			Log.Warn("Cache invalidation failed: " + ex.Message);
		}
	}

	public static void AfterValidate(BlockPlacementValidation v)
	{
		if (!OverridingNow())
		{
			if (_placer != null && _placer.IsPasteMode && !PositioningNow())
			{
				LastFreeNewGrid = v.NewGrid;
				LastFreeCanPlace = v.CanPlace;
			}
			if (_placer?.Building != null)
			{
				return;
			}
			SnapResult snap = _snap;
			if ((snap == null || !snap.Valid) && (PositioningNow() || MustSnap))
			{
				try
				{
					SetCanPlace?.Invoke(v, new object[1] { RedReason() });
				}
				catch (Exception ex)
				{
					Log.Warn("Red preview: " + ex.Message);
				}
			}
		}
		else
		{
			LastCanPlace = v.CanPlace;
			LastNewGrid = v.NewGrid;
			string text = _snap?.Key;
			if (text != null && text != _validatedKey)
			{
				_validatedKey = text;
				Log.Info($"Snap validation: CanPlace={v.CanPlace} NewGrid={v.NewGrid}");
			}
		}
	}

	public static void RecordNewGrid(CubeGridComponent grid, string name, List<Port> ports, List<BoundingBoxI> blocks)
	{
		PendingNew.Add(new PendingNewGrid
		{
			Grid = grid,
			Name = name,
			Ports = ports,
			Blocks = blocks,
			Frame = SnapSystem.Frame
		});
	}

	public static void OnBuild(BlockPlacerEntityComponent placer, bool value)
	{
		if (!placer.IsPasteMode)
		{
			return;
		}
		if (value)
		{
			_pending = (OverridingNow() ? _snap : null);
			_released = null;
			_press = new PressCapture
			{
				Name = _moduleName,
				Ports = _modulePorts.Select((Port x) => x.Clone()).ToList(),
				Blocks = _moduleBlocks.ToList(),
				Builder = Builder.CaptureOnPress(),
				ModuleBlueprint = (_fromModuleBlueprint && _modulePorts.Count > 0)
			};
			if (_pending != null)
			{
				Log.Info($"Build pressed while snapped ({_pending.Module.Label} -> {_pending.Host.Label})");
			}
		}
		else
		{
			List<BlockPlacerNetworkStories.VolumePlacementArgs> list = placer.Building?.PlacementVolumes;
			if (list != null && list.Count > 0)
			{
				BlockPlacerNetworkStories.VolumePlacementArgs volumePlacementArgs = list[0];
				_released = (FromOrientation(volumePlacementArgs.Rotation), SnapMath.ToV3(volumePlacementArgs.Mountpoint));
				Log.Info($"Paste released: R={_released.Value.R} T={_released.Value.T}" + ((_pending != null) ? $" (snap: R={_pending.R} T={_pending.T})" : " (not snapped)"));
			}
		}
	}

	private static Rot FromOrientation(IntegerOrientation o)
	{
		MatrixI transformation = new MatrixI(o);
		V3 v = SnapMath.ToV3(Vector3I.Transform(new Vector3I(1, 0, 0), in transformation));
		V3 v2 = SnapMath.ToV3(Vector3I.Transform(new Vector3I(0, 1, 0), in transformation));
		V3 v3 = SnapMath.ToV3(Vector3I.Transform(new Vector3I(0, 0, 1), in transformation));
		return new Rot(new int[9] { v.X, v2.X, v3.X, v.Y, v2.Y, v3.Y, v.Z, v2.Z, v3.Z });
	}

	public static void OnPlaced(BlockPlacerEntityComponent placer, BlockPlacerEntityComponent.PlacedBlocksData data)
	{
		if (!placer.IsPasteMode)
		{
			return;
		}
		SnapResult pending = _pending;
		(Rot, V3)? released = _released;
		PressCapture pressCapture = _press ?? new PressCapture
		{
			Name = _moduleName,
			Ports = _modulePorts.ToList(),
			Blocks = _moduleBlocks.ToList(),
			Builder = Builder.CaptureOnPress()
		};
		_pending = null;
		_released = null;
		_press = null;
		ModuleInstance committed = null;
		CubeGridComponent cubeGridComponent = data.Grid?.TryGet<CubeGridComponent>();
		if ((pending != null || pressCapture.Builder.Carrying || pressCapture.ModuleBlueprint) && cubeGridComponent != null)
		{
			if (data.IsNewGrid)
			{
				if (pending != null)
				{
					Log.Warn("Snapped paste was placed as a NEW grid (the game found no mount contact)");
					SnapSystem.Notify("Placed as a separate grid", "The blocks at the snap points don't mount to each other. Use faces that can attach (e.g. armor to armor).", 5.0);
				}
				PendingNew.Add(new PendingNewGrid
				{
					Grid = cubeGridComponent,
					Name = pressCapture.Name,
					Ports = pressCapture.Ports,
					Blocks = pressCapture.Blocks,
					Frame = SnapSystem.Frame
				});
			}
			else if (pending != null)
			{
				committed = Record(cubeGridComponent, pending.R, pending.T, pending, pressCapture.Name, pressCapture.Ports, pressCapture.Blocks, newGrid: false);
			}
			else if (released.HasValue)
			{
				committed = Record(cubeGridComponent, released.Value.Item1, released.Value.Item2, null, pressCapture.Name, pressCapture.Ports, pressCapture.Blocks, newGrid: false);
			}
			else
			{
				Log.Warn("Placed onto a grid but the placement transform is unknown; module not recorded");
			}
		}
		Builder.OnPlaced(data, committed, cubeGridComponent, pressCapture.Builder);
	}

	private static void ProcessPendingNew()
	{
		for (int num = PendingNew.Count - 1; num >= 0; num--)
		{
			PendingNewGrid pendingNewGrid = PendingNew[num];
			if (pendingNewGrid.Grid.GridClosing)
			{
				PendingNew.RemoveAt(num);
			}
			else
			{
				int count = 0;
				Vector3I? min = null;
				pendingNewGrid.Grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
				{
					if (!b.Generated)
					{
						count++;
						min = ((!min.HasValue) ? b.AABB.Min : Vector3I.Min(min.Value, b.AABB.Min));
					}
				}, includeSubgrids: false);
				if (count < pendingNewGrid.Blocks.Count && (SnapSystem.Frame - pendingNewGrid.Frame <= 120 || count <= 0))
				{
					if (SnapSystem.Frame - pendingNewGrid.Frame > 600)
					{
						PendingNew.RemoveAt(num);
						Log.Warn("Gave up recording new grid of '" + pendingNewGrid.Name + "'");
					}
				}
				else
				{
					PendingNew.RemoveAt(num);
					V3 v = ((pendingNewGrid.Blocks.Count > 0) ? pendingNewGrid.Blocks.Select((BoundingBoxI b) => SnapMath.ToV3(b.Min)).Aggregate(V3.Min) : V3.Zero);
					V3 off = SnapMath.ToV3(min.Value) - v;
					Record(pendingNewGrid.Grid, Rot.Identity, off, null, pendingNewGrid.Name, pendingNewGrid.Ports, pendingNewGrid.Blocks, newGrid: true);
				}
			}
		}
	}

	private static ModuleInstance Record(CubeGridComponent host, Rot rot, V3 off, SnapResult s, string moduleName, List<Port> modulePorts, List<BoundingBoxI> moduleBlocks, bool newGrid)
	{
		List<(Port, bool, bool)> list = SnapSystem.PortsOf(host);
		GridAssembly gridAssembly = Assemblies.Of(host, create: true);
		if (newGrid)
		{
			gridAssembly.CoreDesign = null;
		}
		string text = Guid.NewGuid().ToString("N").Substring(0, 8);
		int num = 0;
		foreach (Port modulePort in modulePorts)
		{
			Port port = modulePort.Transformed(rot, off);
			port.Module = text;
			foreach (var item in list)
			{
				var (port2, _, _) = item;
				if (!item.Item2 && !(port2.Pos != port.Pos) && !(port2.Normal != -port.Normal) && Port.Compatible(port, port2))
				{
					if (!gridAssembly.Mated.Contains(port2.Key))
					{
						gridAssembly.Mated.Add(port2.Key);
					}
					if (!gridAssembly.Mated.Contains(port.Key))
					{
						gridAssembly.Mated.Add(port.Key);
					}
					num++;
				}
			}
			gridAssembly.Ports.Add(PortDto.From(port));
		}
		ModuleInstance moduleInstance = new ModuleInstance
		{
			Id = text,
			Source = moduleName,
			Rotation = rot.M,
			Offset = off.ToArray(),
			HostPort = s?.Host.Key,
			ModulePort = s?.Module.Key,
			Placed = DateTime.Now
		};
		foreach (BoundingBoxI moduleBlock in moduleBlocks)
		{
			V3 a = rot.Apply(SnapMath.ToV3(moduleBlock.Min));
			V3 b = rot.Apply(SnapMath.ToV3(moduleBlock.Max));
			moduleInstance.BlockMins.Add((V3.Min(a, b) + off).ToArray());
		}
		gridAssembly.Modules.Add(moduleInstance);
		Assemblies.MarkDirty();
		SnapSystem.InvalidatePorts(host);
		Verify.Add((host, moduleInstance, SnapSystem.Frame));
		string value = SnapMath.GridName(host);
		Log.Info($"Module recorded: '{moduleName}' -> '{value}' id={text} blocks={moduleInstance.BlockMins.Count} connections={num} R={rot} T={off}{(newGrid ? " (own grid)" : "")}");
		if (!newGrid && s != null)
		{
			SnapSystem.Notify("Module attached", $"{moduleName} -> {value} ({num} connection{((num == 1) ? "" : "s")})", 3.0);
		}
		return moduleInstance;
	}

	private static void ProcessVerify()
	{
		for (int num = Verify.Count - 1; num >= 0; num--)
		{
			var (g, inst, num2) = Verify[num];
			if (SnapSystem.Frame - num2 >= 60)
			{
				Verify.RemoveAt(num);
				if (!g.GridClosing)
				{
					int num3 = inst.BlockMins.Count((int[] k) => SnapSystem.BlockAt(g, new V3(k[0], k[1], k[2]))?.AABB.Min == new Vector3I(k[0], k[1], k[2]));
					if (num3 == inst.BlockMins.Count)
					{
						Log.Info($"Verified module {inst.Id} '{inst.Source}': all {num3} blocks where recorded");
					}
					else
					{
						Log.Warn($"Module {inst.Id} '{inst.Source}': only {num3}/{inst.BlockMins.Count} blocks found where recorded");
						if (num3 < inst.BlockMins.Count / 2)
						{
							GridAssembly gridAssembly = Assemblies.Of(g, create: false);
							gridAssembly?.Modules.RemoveAll((ModuleInstance m) => m.Id == inst.Id);
							gridAssembly?.Ports.RemoveAll((PortDto d) => d.Module == inst.Id);
							Assemblies.MarkDirty();
							SnapSystem.InvalidatePorts(g);
							Log.Warn("Module " + inst.Id + " record dropped (its blocks are not where expected)");
						}
					}
				}
			}
		}
	}

	public static string BundleGridName(EntityBundle b)
	{
		try
		{
			if (b == null || b.Roots == 0)
			{
				return null;
			}
			string text = b.Builders[0].TryGetOB<CubeGridComponent, CubeGridObjectBuilder>()?.DisplayName.EvaluateText();
			return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
		}
		catch
		{
			return null;
		}
	}

	internal static List<BoundingBoxI> BundleBlocks(EntityBundle b)
	{
		List<BoundingBoxI> list = new List<BoundingBoxI>();
		if (b == null || b.Roots == 0)
		{
			return list;
		}
		HierarchyComponentObjectBuilder hierarchyComponentObjectBuilder = b.Builders[0].TryGetOB<HierarchyComponent, HierarchyComponentObjectBuilder>();
		if (hierarchyComponentObjectBuilder == null)
		{
			return list;
		}
		foreach (EntityObjectBuilder child in hierarchyComponentObjectBuilder.Children)
		{
			CubeBlockDefinition cubeBlockDefinition = child.Definition.TryGetDefinition<CubeBlockComponent, CubeBlockDefinition>();
			ChildTransformComponentObjectBuilder childTransformComponentObjectBuilder = child.TryGetOB<ChildTransformComponent, ChildTransformComponentObjectBuilder>();
			if (cubeBlockDefinition != null && childTransformComponentObjectBuilder != null)
			{
				list.Add(cubeBlockDefinition.ComputeBlockBoundsAndRotation(childTransformComponentObjectBuilder.Transform).Bounds);
			}
		}
		return list;
	}
}

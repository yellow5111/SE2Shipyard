using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.GameSystems.PlayerControl.Helpers;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.Blueprints;
using Keen.Game2.Simulation.GameSystems.GridPrefabs;
using Keen.Game2.Simulation.GameSystems.UndoRedo;
using Keen.Game2.Simulation.GameSystems.UndoRedo.UndoableActions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Multiplayer;

namespace SE2Shipyard;

internal static class Builder
{
	public static bool Active;

	public static ShipModule Hover;

	public static readonly HashSet<CubeGridComponent> Editable = new HashSet<CubeGridComponent>();

	public static CubeGridComponent Ship;

	private static readonly ConcurrentQueue<Action> MainQueue = new ConcurrentQueue<Action>();

	internal static readonly object Life = new object();

	private static List<CatalogEntry> _catalog = new List<CatalogEntry>();

	private static int _selected;

	private static ulong _catalogFrame;

	private static bool _catalogLoading;

	private static bool _lmbBefore;

	private static bool _busy;

	private static readonly Dictionary<CubeGridComponent, (ulong Frame, int AsmCount, Dictionary<Vector3I, string> Map)> ModuleMaps = new Dictionary<CubeGridComponent, (ulong, int, Dictionary<Vector3I, string>)>();

	private static ShipModule _moving;

	private static bool _carrying;

	private static bool _sawPaste;

	private static ulong _closedFrame;

	private static ulong _carryFrame;

	private static (string Name, List<Port> Ports)? _override;

	private static ulong _overrideFrame;

	private static bool _overrideTaken;

	private static ulong _unblockAt;

	private static bool _removeHeld;

	private static bool _suppressClick;

	private static bool _allTbHeld;

	private static ulong _hoverFrame;

	private static int _adoptLogged;

	private static ulong _busyFrame;

	private static readonly object DeleteLock = new object();

	private static HashSet<Vector3I> _exactDeleteKeys;

	private static readonly HashSet<CubeGridComponent> HeldServerGrids = new HashSet<CubeGridComponent>();

	private static int _splitLogged;

	private static bool _forceNext;

	private static ulong _libScanFrame;

	private static ShipModule _selectedModule;

	public static IEnumerable<CubeGridComponent> SnapTargets
	{
		get
		{
			if (Ship != null)
			{
				return Editable;
			}
			return SnapSystem.KnownGrids.Keys;
		}
	}

	public static ShipModule Picked { get; set; }

	public static bool ExternalMouse
	{
		get
		{
			if (Shipyard.Active)
			{
				return OrbitCam.Active;
			}
			return false;
		}
	}

	public static IReadOnlyList<CatalogEntry> Catalog => _catalog;

	public static CatalogEntry Selected
	{
		get
		{
			if (_catalog.Count != 0)
			{
				return _catalog[Math.Min(_selected, _catalog.Count - 1)];
			}
			return null;
		}
	}

	private static bool AllWorlds => string.Equals(Config.Current.ModuleScope, "All", StringComparison.OrdinalIgnoreCase);

	public static bool Busy
	{
		get
		{
			if (!_busy)
			{
				return _carrying;
			}
			return true;
		}
	}

	public static ShipModule MovingOriginal => _moving;

	public static ShipModule SelectedModule
	{
		get
		{
			ShipModule shipModule = _selectedModule;
			if (shipModule == null)
			{
				if (!Shipyard.Active)
				{
					return null;
				}
				shipModule = Picked;
			}
			return shipModule;
		}
	}

	public static bool Carrying => _carrying;

	public static void Post(Action a)
	{
		MainQueue.Enqueue(a);
	}

	private static void PulseToolbar()
	{
		SnapSystem.BlockToolbar();
		_unblockAt = SnapSystem.Frame + 3;
	}

	private static async Task PrepareModuleToolbarAsync()
	{
		SetBusy(on: true);
		try
		{
			IBlueprints blueprints = SnapSystem.Client?.TryGet<IBlueprints>();
			if (blueprints == null)
			{
				return;
			}
			Dictionary<string, (Blueprint Bp, List<Port> Ports)> have = new Dictionary<string, (Blueprint, List<Port>)>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, (Blueprint Bp, List<Port> Ports)> other = new Dictionary<string, (Blueprint, List<Port>)>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> worldNames = WorldGridNames();
			await foreach (Blueprint item2 in blueprints.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal))
			{
				List<Port> list = BlueprintLink.ReadBlueprintPorts(item2.Id.ToString(), out var path, quiet: true);
				if (list != null && list.Count != 0)
				{
					string text = item2.Meta.BaseMetadata?.Title ?? item2.Id.ToString();
					if (AllWorlds || InThisWorld(path, text, worldNames))
					{
						have[text] = (item2, list);
					}
					else
					{
						other[text] = (item2, list);
					}
				}
			}
			if (have.Count == 0 && worldNames.Count == 0)
			{
				foreach (KeyValuePair<string, (Blueprint, List<Port>)> item3 in other)
				{
					have[item3.Key] = item3.Value;
				}
				if (other.Count > 0)
				{
					Log.Info("Module toolbar: no modules made in this world, offering all module blueprints");
				}
			}
			else if (other.Count > 0)
			{
				Log.Info($"Module toolbar: {have.Count} modules from this world, {other.Count} from other worlds left out (ModuleScope = All shows them)");
			}
			List<(CatalogEntry Entry, HashSet<Vector3I> Keep)> toSave = new List<(CatalogEntry, HashSet<Vector3I>)>();
			TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
			MainQueue.Enqueue(() =>
			{
				foreach (CatalogEntry item4 in _catalog)
				{
					if (item4.Grid != null && !item4.Grid.GridClosing && !have.ContainsKey(item4.Name))
					{
						HashSet<Vector3I> keep = null;
						Dictionary<Vector3I, string> map = ModuleMap(item4.Grid, Assemblies.Of(item4.Grid, create: false));
						if (map.Count > 0)
						{
							keep = new HashSet<Vector3I>();
							item4.Grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
							{
								if (!b.Generated && !map.ContainsKey(b.AABB.Min))
								{
									keep.Add(b.AABB.Min);
								}
							}, includeSubgrids: false);
						}
						toSave.Add((item4, keep));
					}
				}
				done.SetResult(result: true);
			});
			await done.Task;
			foreach (var (c, keepBlocks) in toSave)
			{
				try
				{
					Blueprint item = await ModuleLibrary.SaveAsync(c.Grid, c.Name, c.Ports, keepBlocks);
					have[c.Name] = (item, c.Ports);
				}
				catch (Exception e)
				{
					Log.Error("Saving module '" + c.Name + "' as blueprint", e);
				}
			}
			List<(BlueprintId Id, string Name, string Kind)> list2 = (from kv in have
				select (Id: kv.Value.Bp.Id, Name: kv.Key, Kind: KindOf(kv.Key, kv.Value.Ports)) into x
				orderby KindOrder(x.Kind), Unnamed(x.Name)
				select x).ThenBy(((BlueprintId Id, string Name, string Kind) x) => x.Name, NaturalName.Instance).ToList();
			MainQueue.Enqueue(() =>
			{
				if (Active)
				{
					if (list2.Count == 0)
					{
						SnapSystem.Notify("No modules", $"Design modules with {Config.Current.EditorToggle} first.", 4.0);
					}
					else
					{
						ModuleLibrary.ApplyModuleToolbar(list2);
						SnapSystem.Notify("Module toolbar ready", $"{list2.Count(((BlueprintId Id, string Name, string Kind) x) => x.Kind == "Hull")} hull modules, {list2.Count(((BlueprintId Id, string Name, string Kind) x) => x.Kind != "Hull")} attachments" + ((toSave.Count > 0) ? $" ({toSave.Count} saved as blueprints)" : ""), 4.0);
					}
				}
			});
		}
		catch (Exception e2)
		{
			Log.Error("Preparing the module toolbar", e2);
		}
		finally
		{
			MainQueue.Enqueue(() =>
			{
				SetBusy(on: false);
			});
		}
	}

	public static void Reset()
	{
		Active = false;
		Hover = null;
		ModuleMaps.Clear();
		_catalog = new List<CatalogEntry>();
		_catalogFrame = 0uL;
		EndCarry();
	}

	public static void SetActive(bool on)
	{
		SetActive(on, SnapSystem.Aim.Grid);
	}

	public static void SetActive(bool on, CubeGridComponent ship)
	{
		if (on == Active)
		{
			return;
		}
		if (on && SnapSystem.EditorOn)
		{
			SnapSystem.SetEditor(on: false);
		}
		Active = on;
		Log.Info("Ship builder " + (on ? "on" : "off"));
		if (on)
		{
			Editable.Clear();
			Ship = ship;
			if (Ship != null)
			{
				Editable.Add(Ship);
				SnapSystem.Touch(Ship);
			}
			Log.Info("Builder ship: '" + (SnapMath.GridName(Ship) ?? "(none yet: click a grid)") + "'");
			PulseToolbar();
			RefreshCatalog();
			if (!Shipyard.Active)
			{
				PrepareModuleToolbarAsync();
			}
			if (!Shipyard.Active)
			{
				SnapSystem.Notify("Ship builder", $"Your toolbar now holds modules. Pick one and place it on a free snap point. Look at a module: LMB move, {Config.Current.BuilderRemove} remove.  {Config.Current.BuilderToggle}: exit", 6.0);
			}
			return;
		}
		EndCarry();
		ModuleLibrary.RestoreToolbar();
		PulseToolbar();
		lock (DeleteLock)
		{
			HeldServerGrids.Clear();
		}
	}

	public static void Update()
	{
		Action result;
		while (MainQueue.TryDequeue(out result))
		{
			try
			{
				result();
			}
			catch (Exception e)
			{
				Log.Error("Builder main-thread action", e);
			}
		}
		if (_unblockAt != 0L && SnapSystem.Frame >= _unblockAt)
		{
			_unblockAt = 0uL;
			SnapSystem.UnblockToolbar();
		}
		if (!Active && SnapSystem.Frame > 600 && SnapSystem.Frame - _libScanFrame > 1800 && !Shipyard.Active)
		{
			_libScanFrame = SnapSystem.Frame;
			RefreshCatalog();
		}
		if (!Active)
		{
			Hover = null;
			return;
		}
		ModuleLibrary.VerifyLayout();
		if (SnapSystem.Frame - _catalogFrame > 600)
		{
			RefreshCatalog();
		}
		if (_busy && SnapSystem.Frame - _busyFrame > 600)
		{
			Log.Warn("Builder: gave up waiting for the game");
			SetBusy(on: false);
		}
		if (_carrying)
		{
			Hover = null;
			if (PasteSnap.PasteActive)
			{
				_sawPaste = true;
				_closedFrame = 0uL;
				if (PasteSnap.LoadedModuleCount > 0 && !PasteSnap.LoadedFromBuilder)
				{
					Log.Info("Paste tool switched to another prefab: carry cancelled");
					EndCarry();
					return;
				}
			}
			else if (_sawPaste && _closedFrame == 0L)
			{
				_closedFrame = SnapSystem.Frame;
			}
			bool num;
			if (!_sawPaste)
			{
				num = SnapSystem.Frame - _carryFrame > 300;
			}
			else
			{
				if (_closedFrame == 0L)
				{
					return;
				}
				num = SnapSystem.Frame - _closedFrame > 90;
			}
			if (num)
			{
				Log.Info("Carry ended without placing" + ((_moving != null) ? (" ('" + _moving.Name + "' stays where it was)") : ""));
				EndCarry();
			}
			return;
		}
		Aim aim = SnapSystem.Aim;
		Editable.RemoveWhere((CubeGridComponent g) => g.GridClosing);
		if (PasteSnap.PasteActive)
		{
			Hover = null;
			return;
		}
		if (Ship != null && Ship.GridClosing)
		{
			Ship = null;
		}
		if (!aim.Valid || aim.Block == null || !Editable.Contains(aim.Grid))
		{
			Hover = null;
		}
		else if (Hover == null || Hover.Grid != aim.Grid || SnapSystem.Frame - _hoverFrame >= 30 || !Hover.Blocks.Contains(aim.Block))
		{
			Hover = FindModule(aim.Grid, aim.Block);
			_hoverFrame = SnapSystem.Frame;
		}
	}

	private static void EndCarry()
	{
		_carrying = false;
		_sawPaste = false;
		_closedFrame = 0uL;
		_moving = null;
		_selectedModule = null;
		_override = null;
		_overrideTaken = false;
	}

	public static void PollInput(bool uiOpen)
	{
		if (uiOpen || _busy)
		{
			_lmbBefore = KeyCombo.MouseHeld(1);
			return;
		}
		bool flag = KeyCombo.MouseHeld(1);
		bool flag2 = _lmbBefore && !flag;
		_lmbBefore = flag;
		if (_suppressClick)
		{
			if (!flag)
			{
				_suppressClick = false;
			}
		}
		else
		{
			if (_carrying || PasteSnap.PasteActive || ExternalMouse)
			{
				return;
			}
			if (Config.Current.BuilderRemove.IsHeld() && !_removeHeld && Hover != null)
			{
				Remove(Hover);
			}
			_removeHeld = Config.Current.BuilderRemove.IsHeld();
			bool flag3 = Config.Current.AllToToolbar.IsHeld();
			if (flag3 && !_allTbHeld)
			{
				RefreshCatalog();
				PrepareModuleToolbarAsync();
			}
			_allTbHeld = flag3;
			if (!flag2)
			{
				return;
			}
			if (Ship == null)
			{
				CubeGridComponent grid = SnapSystem.Aim.Grid;
				if (grid != null)
				{
					Ship = grid;
					Editable.Add(grid);
					Log.Info("Builder ship: '" + SnapMath.GridName(grid) + "'");
				}
			}
			else if (Hover != null)
			{
				StartMove(Hover);
			}
		}
	}

	private static Dictionary<Vector3I, string> ModuleMap(CubeGridComponent grid, GridAssembly asm)
	{
		int num = asm?.Modules.Count ?? 0;
		if (ModuleMaps.TryGetValue(grid, out (ulong, int, Dictionary<Vector3I, string>) value) && value.Item2 == num && SnapSystem.Frame - value.Item1 < 120)
		{
			return value.Item3;
		}
		if (asm != null)
		{
			Assemblies.Prune(grid, asm);
		}
		num = asm?.Modules.Count ?? 0;
		Dictionary<Vector3I, string> dictionary = new Dictionary<Vector3I, string>();
		if (asm != null)
		{
			foreach (ModuleInstance module in asm.Modules)
			{
				foreach (int[] blockMin in module.BlockMins)
				{
					dictionary[new Vector3I(blockMin[0], blockMin[1], blockMin[2])] = module.Id;
				}
			}
		}
		if (asm != null && asm.Modules.Count > 0)
		{
			AdoptLooseBlocks(grid, asm, dictionary);
		}
		if (ModuleMaps.Count > 32)
		{
			ModuleMaps.Clear();
		}
		ModuleMaps[grid] = (SnapSystem.Frame, num, dictionary);
		return dictionary;
	}

	private static void AdoptLooseBlocks(CubeGridComponent grid, GridAssembly asm, Dictionary<Vector3I, string> map)
	{
		HashSet<V3> core = null;
		if (asm.CoreDesign != null)
		{
			core = Store.DesignMeta(asm.CoreDesign).Blocks;
			if (core == null || core.Count == 0)
			{
				return;
			}
		}
		List<(string Id, Vector3I Min, Vector3I Max, long Vol)> boxes = new List<(string, Vector3I, Vector3I, long)>();
		foreach (ModuleInstance module in asm.Modules)
		{
			if (module.BlockMins.Count == 0)
			{
				continue;
			}
			Vector3I vector3I = new Vector3I(int.MaxValue, int.MaxValue, int.MaxValue);
			Vector3I vector3I2 = new Vector3I(int.MinValue, int.MinValue, int.MinValue);
			foreach (int[] blockMin in module.BlockMins)
			{
				vector3I = new Vector3I(Math.Min(vector3I.X, blockMin[0]), Math.Min(vector3I.Y, blockMin[1]), Math.Min(vector3I.Z, blockMin[2]));
				vector3I2 = new Vector3I(Math.Max(vector3I2.X, blockMin[0]), Math.Max(vector3I2.Y, blockMin[1]), Math.Max(vector3I2.Z, blockMin[2]));
			}
			vector3I = new Vector3I(vector3I.X - 1, vector3I.Y - 1, vector3I.Z - 1);
			vector3I2 = new Vector3I(vector3I2.X + 4, vector3I2.Y + 4, vector3I2.Z + 4);
			boxes.Add((module.Id, vector3I, vector3I2, (long)(vector3I2.X - vector3I.X + 1) * (long)(vector3I2.Y - vector3I.Y + 1) * (vector3I2.Z - vector3I.Z + 1)));
		}
		if (boxes.Count == 0)
		{
			return;
		}
		int adopted = 0;
		grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated)
			{
				Vector3I min = b.AABB.Min;
				if (!map.ContainsKey(min) && (core == null || !core.Contains(SnapMath.ToV3(min))))
				{
					Vector3I vector3I3 = new Vector3I((b.AABB.Min.X + b.AABB.Max.X) / 2, (b.AABB.Min.Y + b.AABB.Max.Y) / 2, (b.AABB.Min.Z + b.AABB.Max.Z) / 2);
					string text = null;
					long num = long.MaxValue;
					foreach (var (text2, vector3I4, vector3I5, num2) in boxes)
					{
						if (vector3I3.X >= vector3I4.X && vector3I3.X <= vector3I5.X && vector3I3.Y >= vector3I4.Y && vector3I3.Y <= vector3I5.Y && vector3I3.Z >= vector3I4.Z && vector3I3.Z <= vector3I5.Z && num2 < num)
						{
							text = text2;
							num = num2;
						}
					}
					if (text != null)
					{
						map[min] = text;
						adopted++;
					}
				}
			}
		}, includeSubgrids: false);
		if (adopted > 0 && _adoptLogged++ < 20)
		{
			Log.Info($"'{SnapMath.GridName(grid)}': {adopted} added block(s) belong to the modules they sit in");
		}
	}

	private static void Unused()
	{
	}

	public static ShipModule FindModule(CubeGridComponent grid, CubeBlockComponent block)
	{
		if (grid == null || block == null)
		{
			return null;
		}
		string text = SnapMath.GridName(grid);
		ShipModule sm = new ShipModule
		{
			Grid = grid,
			GridName = text
		};
		GridAssembly gridAssembly = Assemblies.Of(grid, create: false);
		Dictionary<Vector3I, string> map = ModuleMap(grid, gridAssembly);
		map.TryGetValue(block.AABB.Min, out var id);
		sm.Instance = ((id == null) ? null : gridAssembly.Modules.FirstOrDefault((ModuleInstance m) => m.Id == id));
		if (sm.Instance == null)
		{
			id = null;
		}
		sm.Name = sm.Instance?.Source ?? Assemblies.CoreDesign(grid) ?? text ?? "Ship";
		grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated)
			{
				map.TryGetValue(b.AABB.Min, out var value);
				if (value == id)
				{
					sm.Blocks.Add(b);
				}
			}
		}, includeSubgrids: false);
		if (sm.Blocks.Count == 0)
		{
			return null;
		}
		Vector3I vector3I = sm.Blocks[0].AABB.Min;
		Vector3I vector3I2 = sm.Blocks[0].AABB.Max;
		foreach (CubeBlockComponent block2 in sm.Blocks)
		{
			vector3I = Vector3I.Min(vector3I, block2.AABB.Min);
			vector3I2 = Vector3I.Max(vector3I2, block2.AABB.Max);
		}
		sm.Bounds = new BoundingBoxI(vector3I, vector3I2);
		return sm;
	}

	private static List<Port> PortsOfModule(ShipModule m)
	{
		if (m.Instance == null)
		{
			string text = Assemblies.CoreDesign(m.Grid);
			List<Port> list;
			if (text != null)
			{
				list = Store.Design(text)?.Select((Port p) => p.Clone()).ToList();
				if (list == null)
				{
					return new List<Port>();
				}
			}
			else
			{
				list = new List<Port>();
			}
			return list;
		}
		return Assemblies.Of(m.Grid, create: false)?.Ports.Where((PortDto d) => d.Module == m.Instance.Id).Select((PortDto d) =>
		{
			Port port = d.ToPort();
			port.Module = null;
			return port;
		}).ToList() ?? new List<Port>();
	}

	public static void BeginMove(ShipModule m)
	{
		if (!_carrying && !_busy && m != null)
		{
			StartMove(m);
		}
	}

	public static void ClearShip()
	{
		EndCarry();
		Picked = null;
		Hover = null;
		Ship = null;
		Editable.Clear();
	}

	public static void AdoptShip(CubeGridComponent g)
	{
		if (g != null)
		{
			Editable.Add(g);
			if (Ship == null)
			{
				Ship = g;
			}
			SnapSystem.Touch(g);
			Log.Info("Builder ship: '" + SnapMath.GridName(g) + "' (first module)");
		}
	}

	public static void Take(CatalogEntry c)
	{
		if (c == null)
		{
			return;
		}
		if (_carrying || _busy)
		{
			Log.Info($"Take '{c.Name}': busy (carrying={_carrying}, busy={_busy})");
			return;
		}
		int num = _catalog.FindIndex((CatalogEntry e) => e.Name == c.Name && e.Blueprint != null == (c.Blueprint != null));
		if (num < 0)
		{
			num = _catalog.FindIndex((CatalogEntry e) => e.Name == c.Name);
		}
		if (num < 0)
		{
			Log.Warn("Take '" + c.Name + "': not in the catalog any more");
			return;
		}
		Log.Info("Take '" + c.Name + "' from the palette");
		_selected = num;
		TakeFromCatalog();
	}

	public static void RemoveModule(ShipModule m)
	{
		if (m != null && !_busy && !_carrying)
		{
			Remove(m);
		}
	}

	private static void StartMove(ShipModule m)
	{
		if (m.IsCore && HasModules(m))
		{
			SnapSystem.Notify("Core of the ship", "Modules are attached to this part. Move or remove those first.", 3.0);
			return;
		}
		SetBusy(on: true);
		_selectedModule = m;
		List<Port> ports = PortsOfModule(m);
		CopyAsync(m.Blocks[0], new HashSet<Vector3I>(m.Blocks.Select((CubeBlockComponent b) => b.AABB.Min))).ContinueWith((Task<EntityBundle> t) =>
		{
			EntityBundle bundle = (t.IsCompletedSuccessfully ? t.Result : null);
			if (t.Exception != null)
			{
				Log.Error("Copy for move failed", t.Exception);
			}
			MainQueue.Enqueue(() =>
			{
				SetBusy(on: false);
				if (bundle == null)
				{
					_selectedModule = null;
					SnapSystem.Notify("Can't pick up", "Copying the module failed.", 3.0);
				}
				else
				{
					StartCarry(bundle, null, m.Name, ports, m);
				}
			});
		});
	}

	private static bool HasModules(ShipModule m)
	{
		GridAssembly gridAssembly = Assemblies.Of(m.Grid, create: false);
		if (gridAssembly == null)
		{
			return false;
		}
		return gridAssembly.Modules.Count > 0;
	}

	private static async Task<EntityBundle> CopyAsync(CubeBlockComponent anyBlock, HashSet<Vector3I> keep)
	{
		EntityBundle entityBundle = (await BlockPlacerNetworkStories.TryCopy(copyMode: new HashSetReader<ConnectionGroupDefinition>(new HashSet<ConnectionGroupDefinition>()), targetEntity: anyBlock.Entity)).Value?.Bundle;
		if (entityBundle == null)
		{
			return null;
		}
		if (keep != null)
		{
			int num = Prune(entityBundle, keep);
			Log.Info($"Copied grid, kept {num}/{keep.Count} blocks");
			if (num == 0)
			{
				return null;
			}
		}
		return entityBundle;
	}

	private static void StartCarry(EntityBundle bundle, IPrefabOrigin origin, string name, List<Port> ports, ShipModule moving)
	{
		PlayerControllerComponent playerControllerComponent = SnapSystem.Players?.LocalPlayerController;
		if (playerControllerComponent != null)
		{
			_override = ((ports != null) ? new (string, List<Port>)?((name, ports)) : (((string, List<Port>)?)null));
			_overrideFrame = SnapSystem.Frame;
			_overrideTaken = false;
			_moving = moving;
			_carrying = true;
			_sawPaste = false;
			_carryFrame = SnapSystem.Frame;
			SnapSystem.UnblockToolbar();
			bool flag = CopyPasteHelper.TryActivatePasteForPlayer(playerControllerComponent, bundle, null, origin);
			Log.Info($"Carry '{name}' ({ports?.Count ?? (-1)} snap points, moving={moving != null}): paste tool {(flag ? "active" : "FAILED")}");
			if (!flag)
			{
				EndCarry();
			}
		}
	}

	public static bool TryTakeOverride(out string name, out List<Port> ports)
	{
		name = null;
		ports = null;
		if (!_override.HasValue || _overrideTaken || SnapSystem.Frame - _overrideFrame > 600)
		{
			return false;
		}
		_overrideTaken = true;
		name = _override.Value.Name;
		ports = _override.Value.Ports.Select((Port p) => p.Clone()).ToList();
		return true;
	}

	public static (bool Carrying, ShipModule Moving) CaptureOnPress()
	{
		return (Carrying: _carrying, Moving: _moving);
	}

	public static void OnPlaced(BlockPlacerEntityComponent.PlacedBlocksData data, ModuleInstance committed, CubeGridComponent host, (bool Carrying, ShipModule Moving) press)
	{
		if (Active && host != null)
		{
			Editable.Add(host);
			if (Ship == null)
			{
				Ship = host;
				Log.Info("Builder ship: '" + SnapMath.GridName(host) + "' (first module placed on it)");
			}
		}
		if (!press.Carrying)
		{
			return;
		}
		_suppressClick = true;
		if (host != null)
		{
			Editable.Add(host);
		}
		ShipModule item = press.Moving;
		if (item != null)
		{
			if (committed != null || data.IsNewGrid)
			{
				DeleteModule(item, item.Blocks, "moved");
			}
			else
			{
				Log.Warn("'" + item.Name + "' was placed but couldn't be recorded; the original is kept");
			}
		}
		EndCarry();
		MainQueue.Enqueue(() =>
		{
			if (Active)
			{
				PulseToolbar();
			}
		});
	}

	private static void Remove(ShipModule m)
	{
		if (m.IsCore)
		{
			SnapSystem.Notify("Core of the ship", "The core can't be removed. Remove the modules attached to it, or pick it up with LMB.", 3.0);
			return;
		}
		DeleteModule(m, m.Blocks, "removed");
		SnapSystem.Notify("Module removed", m.Name + ". The ship holds together, so you can put another module in the gap.", 3.0);
	}

	private static void DeleteModule(ShipModule m, List<CubeBlockComponent> blocks, string why)
	{
		if (blocks.Count == 0)
		{
			return;
		}
		HashSet<Vector3I> hashSet = new HashSet<Vector3I>(blocks.Select((CubeBlockComponent b) => b.AABB.Min));
		List<BoundingBoxI> volumes = hashSet.Select((Vector3I k) => new BoundingBoxI(k, k)).ToList();
		lock (DeleteLock)
		{
			_exactDeleteKeys = hashSet;
		}
		SetBusy(on: true);
		Hover = null;
		Log.Info($"Module '{m.Name}' {why}: deleting {blocks.Count} blocks from '{m.GridName}'");
		DeleteAsync(m.Grid, volumes).ContinueWith((Task<int> t) =>
		{
			lock (DeleteLock)
			{
				_exactDeleteKeys = null;
			}
			int deleted = (t.IsCompletedSuccessfully ? t.Result : 0);
			if (t.Exception != null)
			{
				Log.Error("Delete failed", t.Exception);
			}
			MainQueue.Enqueue(() =>
			{
				SetBusy(on: false);
				if (deleted == 0)
				{
					SnapSystem.Notify("Nothing removed", "The game refused to remove the blocks (creative mode is needed in this prototype).", 4.0);
				}
				else
				{
					if (m.Instance != null)
					{
						GridAssembly gridAssembly = Assemblies.Of(m.Grid, create: false);
						if (gridAssembly != null)
						{
							gridAssembly.Modules.RemoveAll((ModuleInstance x) => x.Id == m.Instance.Id);
							gridAssembly.Ports.RemoveAll((PortDto p) => p.Module == m.Instance.Id);
							Assemblies.MarkDirty();
						}
					}
					SnapSystem.InvalidatePorts(m.Grid);
					ModuleMaps.Remove(m.Grid);
					Hover = null;
				}
			});
		});
	}

	private static async Task<int> DeleteAsync(CubeGridComponent grid, List<BoundingBoxI> volumes)
	{
		BlockPlacerNetworkStories.DeletionResult? deletionResult = await BlockPlacerNetworkStories.DeleteBlocksInVolume(grid.Entity, volumes);
		Log.Info($"Deleted {deletionResult?.BlocksDeleted ?? 0}/{volumes.Count} blocks");
		return deletionResult?.BlocksDeleted ?? 0;
	}

	private static void SetBusy(bool on)
	{
		_busy = on;
		_busyFrame = SnapSystem.Frame;
	}

	public static bool ServerDelete(ReplicationEventContext context, Entity targetEntity, ref BlockPlacerNetworkStories.DeletionResult? result)
	{
		HashSet<Vector3I> keys;
		lock (DeleteLock)
		{
			keys = _exactDeleteKeys;
			_exactDeleteKeys = null;
		}
		if (keys == null)
		{
			return true;
		}
		CubeGridComponent cubeGridComponent = targetEntity?.TryGet<CubeGridComponent>();
		if (cubeGridComponent == null)
		{
			return true;
		}
		lock (DeleteLock)
		{
			HeldServerGrids.Add(cubeGridComponent);
		}
		List<Entity> list = new List<Entity>();
		cubeGridComponent.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated && keys.Contains(b.AABB.Min))
			{
				list.Add(b.Entity);
			}
		}, includeSubgrids: false);
		if (list.Count > 0)
		{
			UndoServerSessionComponent undoServerSessionComponent = context.Session.Get<UndoServerSessionComponent>();
			if (cubeGridComponent.Entity.Get<HierarchyComponent>().Children.Count == list.Count)
			{
				undoServerSessionComponent.AddAction(new RemoveGridAction(cubeGridComponent.Entity), context.ClientId);
			}
			else
			{
				undoServerSessionComponent.AddAction(new RemoveBlocksAction(cubeGridComponent.Entity, list), context.ClientId);
			}
			foreach (Entity item in list)
			{
				cubeGridComponent.RemoveBlock(item.Get<CubeBlockComponent>());
			}
		}
		Log.Info($"Server: removed {list.Count}/{keys.Count} module blocks; grid held together");
		result = new BlockPlacerNetworkStories.DeletionResult
		{
			BlocksDeleted = list.Count
		};
		return false;
	}

	public static bool AllowSplit(CubeGridComponent serverGrid, int groups)
	{
		lock (DeleteLock)
		{
			if (serverGrid == null || !HeldServerGrids.Contains(serverGrid))
			{
				return true;
			}
		}
		if (_splitLogged++ < 20)
		{
			Log.Info($"Held grid together ({groups} loose part(s)) after a module was removed");
		}
		return false;
	}

	private static void RefreshCatalog()
	{
		_catalogFrame = SnapSystem.Frame;
		List<CatalogEntry> list = new List<CatalogEntry>();
		try
		{
			Dictionary<string, List<Port>> dictionary = new Dictionary<string, List<Port>>(StringComparer.OrdinalIgnoreCase);
			if (Directory.Exists(Store.DesignDir))
			{
				string[] files = Directory.GetFiles(Store.DesignDir, "*.json");
				for (int i = 0; i < files.Length; i++)
				{
					string text = ReadDesignName(files[i]);
					List<Port> list2 = ((text == null) ? null : Store.Design(text));
					if (list2 != null && list2.Count > 0)
					{
						dictionary[text] = list2;
					}
				}
			}
			Dictionary<string, (CubeGridComponent, int)> dictionary2 = new Dictionary<string, (CubeGridComponent, int)>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, (CubeGridComponent, int, string)> dictionary3 = new Dictionary<string, (CubeGridComponent, int, string)>(StringComparer.OrdinalIgnoreCase);
			foreach (Entity entity in SnapSystem.Client.Entities)
			{
				CubeGridComponent cubeGridComponent = entity.TryGet<CubeGridComponent>();
				if (cubeGridComponent == null || cubeGridComponent.GridClosing)
				{
					continue;
				}
				string text2 = Assemblies.CoreDesign(cubeGridComponent);
				if (text2 != null && dictionary.ContainsKey(text2))
				{
					int count = 0;
					cubeGridComponent.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
					{
						count++;
					}, includeSubgrids: false);
					int num = count;
					GridAssembly gridAssembly = Assemblies.Of(cubeGridComponent, create: false);
					int num2 = num + ((gridAssembly != null && gridAssembly.Modules.Count > 0) ? 1000000 : 0);
					if (!dictionary2.TryGetValue(text2, out var value) || num2 < value.Item2)
					{
						dictionary2[text2] = (cubeGridComponent, num2);
					}
					string text3 = SnapMath.GridName(cubeGridComponent);
					if (text3 != null && Library.IsModuleName(text3) && (!dictionary3.TryGetValue(text3, out var value2) || num2 < value2.Item2))
					{
						dictionary3[text3] = (cubeGridComponent, num2, text2);
					}
				}
			}
			foreach (KeyValuePair<string, (CubeGridComponent, int)> item in dictionary2)
			{
				list.Add(new CatalogEntry
				{
					Name = item.Key,
					Grid = item.Value.Item1,
					Ports = dictionary[item.Key],
					Kind = KindOf(item.Key, dictionary[item.Key])
				});
			}
			try
			{
				Library.Offer(dictionary3.Select((KeyValuePair<string, (CubeGridComponent Grid, int Score, string Design)> kv) => (Key: kv.Key, Grid: kv.Value.Grid, kv.Value.Score < 1000000, Design: kv.Value.Design)));
			}
			catch (Exception ex)
			{
				Log.Warn("Module library offer: " + ex.Message);
			}
		}
		catch (Exception e)
		{
			Log.Error("Catalog (world grids)", e);
		}
		string prevName = Selected?.Name;
		_catalog = Sort(list.Concat(_catalog.Where((CatalogEntry c) => c.Blueprint != null && !list.Any((CatalogEntry l) => l.Name == c.Name))));
		if (prevName != null)
		{
			_selected = Math.Max(0, _catalog.FindIndex((CatalogEntry c) => c.Name == prevName));
		}
		bool flag = false;
		try
		{
			flag = Library.Install();
		}
		catch (Exception ex2)
		{
			Log.Warn("Module library install: " + ex2.Message);
		}
		if (!_catalogLoading)
		{
			LoadBlueprintCatalogAsync(flag || _forceNext);
		}
		else if (flag)
		{
			_forceNext = true;
		}
	}

	public static void RefreshCatalogNow(bool force)
	{
		if (force)
		{
			_forceNext = true;
		}
		RefreshCatalog();
	}

	private static List<CatalogEntry> Sort(IEnumerable<CatalogEntry> e)
	{
		return (from c in e
			orderby KindOrder(c.Kind), Unnamed(c.Name)
			select c).ThenBy((CatalogEntry c) => c.Name, NaturalName.Instance).ToList();
	}

	public static string KindOfName(string name)
	{
		return KindOf(name, new List<Port>());
	}

	public static int KindOrder(string kind)
	{
		if (!(kind == "Hull"))
		{
			if (!(kind == "Hull End"))
			{
				return 2;
			}
			return 1;
		}
		return 0;
	}

	private static string KindOf(string name, List<Port> ports)
	{
		string text = (name ?? "").TrimStart();
		if (text.StartsWith("Hull End", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Hull-End", StringComparison.OrdinalIgnoreCase))
		{
			return "Hull End";
		}
		if (text.StartsWith("Hull", StringComparison.OrdinalIgnoreCase))
		{
			return "Hull";
		}
		if (text.StartsWith("Attach", StringComparison.OrdinalIgnoreCase) || text.Contains("Attachment", StringComparison.OrdinalIgnoreCase))
		{
			return "Attachment";
		}
		if (!ports.Any((Port p) => p.Kind == PortKind.Plug) || ports.Any((Port p) => p.Kind == PortKind.Hull))
		{
			return "Hull";
		}
		return "Attachment";
	}

	private static int Unnamed(string n)
	{
		if (n != null && !(n == "Grid") && !n.StartsWith("Grid ") && !n.StartsWith("Large Grid") && !n.StartsWith("Small Grid"))
		{
			return 0;
		}
		return 1;
	}

	private static string ReadDesignName(string file)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(file));
			JsonElement value;
			return jsonDocument.RootElement.TryGetProperty("Name", out value) ? value.GetString() : null;
		}
		catch
		{
			return null;
		}
	}

	private static bool InThisWorld(string path, string title, ICollection<string> worldGridNames)
	{
		string text = Store.FileWorld(path);
		if (text != null)
		{
			return string.Equals(text, Store.World, StringComparison.OrdinalIgnoreCase);
		}
		if (worldGridNames.Contains(title))
		{
			Store.TagWorld(path);
			return true;
		}
		return string.Equals(Store.DesignWorld(title), Store.World, StringComparison.OrdinalIgnoreCase);
	}

	private static HashSet<string> WorldGridNames()
	{
		return new HashSet<string>(from c in _catalog
			where c.Grid != null
			select c.Name, StringComparer.OrdinalIgnoreCase);
	}

	private static async Task LoadBlueprintCatalogAsync(bool force = false)
	{
		_catalogLoading = true;
		_forceNext = false;
		try
		{
			IBlueprints blueprints = SnapSystem.Client?.TryGet<IBlueprints>();
			if (blueprints == null)
			{
				return;
			}
			List<CatalogEntry> found = new List<CatalogEntry>();
			List<CatalogEntry> other = new List<CatalogEntry>();
			HashSet<string> worldNames = WorldGridNames();
			int unlocked = 0;
			await foreach (Blueprint item2 in blueprints.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal, force))
			{
				List<Port> list = BlueprintLink.ReadBlueprintPorts(item2.Id.ToString(), out var path, quiet: true);
				if (list != null && list.Count != 0)
				{
					string text = item2.Meta.BaseMetadata?.Title ?? item2.Id.ToString();
					CatalogEntry item = new CatalogEntry
					{
						Name = text,
						Blueprint = item2,
						Ports = list,
						Kind = KindOf(text, list)
					};
					bool flag = Library.Has(item2.Id.ToString());
					if (flag)
					{
						unlocked++;
					}
					(((Library.Count > 0) ? flag : (AllWorlds || InThisWorld(path, text, worldNames))) ? found : other).Add(item);
				}
			}
			if (found.Count == 0 && worldNames.Count == 0 && Library.Count == 0)
			{
				found = other;
			}
			MainQueue.Enqueue(() =>
			{
				string prevName = Selected?.Name;
				IEnumerable<CatalogEntry> second = _catalog.Where((CatalogEntry c) => c.Grid != null && !found.Any((CatalogEntry f) => f.Name == c.Name));
				_catalog = Sort(found.Concat(second));
				if (prevName != null)
				{
					_selected = Math.Max(0, _catalog.FindIndex((CatalogEntry c) => c.Name == prevName));
				}
				if (found.Count > 0)
				{
					Log.Info($"Catalog: {found.Count} blueprints with snap points ({unlocked} from the module library), {_catalog.Count} modules total");
				}
			});
		}
		catch (Exception ex)
		{
			Log.Warn("Blueprint catalog: " + ex.Message);
		}
		finally
		{
			_catalogLoading = false;
		}
	}

	private static void TakeFromCatalog()
	{
		CatalogEntry c = Selected;
		if (c == null)
		{
			SnapSystem.Notify("No modules", "Design modules first (Ctrl+H) or save blueprints with snap points.", 3.0);
			return;
		}
		SetBusy(on: true);
		if (c.Blueprint != null)
		{
			LoadBlueprintAsync(c);
			return;
		}
		if (c.Grid == null || c.Grid.GridClosing)
		{
			SetBusy(on: false);
			RefreshCatalog();
			return;
		}
		CubeBlockComponent any = null;
		HashSet<Vector3I> keep = new HashSet<Vector3I>();
		Dictionary<Vector3I, string> map = ModuleMap(c.Grid, Assemblies.Of(c.Grid, create: false));
		c.Grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated && !map.ContainsKey(b.AABB.Min))
			{
				if (any == null)
				{
					any = b;
				}
				keep.Add(b.AABB.Min);
			}
		}, includeSubgrids: false);
		if (any == null)
		{
			SetBusy(on: false);
			return;
		}
		List<Port> ports = c.Ports.Select((Port p) => p.Clone()).ToList();
		CopyAsync(any, (map.Count > 0) ? keep : null).ContinueWith((Task<EntityBundle> t) =>
		{
			EntityBundle bundle = (t.IsCompletedSuccessfully ? t.Result : null);
			MainQueue.Enqueue(() =>
			{
				SetBusy(on: false);
				if (bundle == null)
				{
					SnapSystem.Notify("Can't take module", c.Name, 3.0);
				}
				else
				{
					StartCarry(bundle, null, c.Name, ports, null);
				}
			});
		});
	}

	private static async Task LoadBlueprintAsync(CatalogEntry c)
	{
		try
		{
			BlueprintEntityBundle beb = await c.Blueprint.TryLoadGridAsync(Life);
			MainQueue.Enqueue(() =>
			{
				SetBusy(on: false);
				if (beb?.Bundle == null)
				{
					SnapSystem.Notify("Can't load blueprint", c.Name, 3.0);
				}
				else
				{
					ClientPlayersSessionComponent players = SnapSystem.Players;
					BlockPlacerNetworkStories.TryRemoveSubgrids(SnapSystem.Client, players.LocalPlayerIdentity, beb.Bundle);
					StartCarry(beb.Bundle, c.Blueprint, c.Name, c.Ports.Select((Port p) => p.Clone()).ToList(), null);
				}
			});
		}
		catch (Exception e)
		{
			Log.Error("Loading blueprint " + c.Name, e);
			MainQueue.Enqueue(() =>
			{
				_busy = false;
			});
		}
	}

	private static async Task ToToolbarAsync(List<CatalogEntry> entries, bool toolbar)
	{
		SetBusy(on: true);
		List<(CatalogEntry, HashSet<Vector3I>)> list = new List<(CatalogEntry, HashSet<Vector3I>)>();
		foreach (CatalogEntry entry in entries)
		{
			HashSet<Vector3I> keep = null;
			if (entry.Blueprint == null && entry.Grid != null && !entry.Grid.GridClosing)
			{
				Dictionary<Vector3I, string> map = ModuleMap(entry.Grid, Assemblies.Of(entry.Grid, create: false));
				if (map.Count > 0)
				{
					keep = new HashSet<Vector3I>();
					entry.Grid.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
					{
						if (!b.Generated && !map.ContainsKey(b.AABB.Min))
						{
							keep.Add(b.AABB.Min);
						}
					}, includeSubgrids: false);
				}
			}
			list.Add((entry, keep));
		}
		ModuleLibrary.ClearReservations();
		int saved = 0;
		int added = 0;
		int failed = 0;
		foreach (var item in list)
		{
			var (c, keepBlocks) = item;
			try
			{
				if (c.Blueprint != null && toolbar)
				{
					goto IL_02be;
				}
				if (c.Grid == null || c.Grid.GridClosing)
				{
					failed++;
					continue;
				}
				CatalogEntry catalogEntry = c;
				catalogEntry.Blueprint = await ModuleLibrary.SaveAsync(c.Grid, c.Name, c.Ports, keepBlocks);
				saved++;
				goto IL_02be;
				IL_02be:
				if (!toolbar)
				{
					continue;
				}
				Blueprint bp = c.Blueprint;
				TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
				MainQueue.Enqueue(() =>
				{
					done.SetResult(ModuleLibrary.AddToToolbar(bp.Id, c.Name));
				});
				if (await done.Task)
				{
					added++;
					continue;
				}
				MainQueue.Enqueue(() =>
				{
					SnapSystem.Notify("Toolbar full", "No free toolbar slot left.", 3.0);
				});
				break;
			}
			catch (Exception e)
			{
				failed++;
				Log.Error("Module '" + c.Name + "' to blueprint/toolbar", e);
			}
		}
		MainQueue.Enqueue(() =>
		{
			SetBusy(on: false);
			SnapSystem.Notify(toolbar ? "Modules on toolbar" : "Module blueprint saved", (toolbar ? $"{added} added" : "") + ((saved > 0) ? $"{(toolbar ? ", " : "")}{saved} saved as blueprints" : "") + ((failed > 0) ? $", {failed} failed" : ""), 4.0);
			RefreshCatalog();
		});
	}

	private static bool TryBlockKey(EntityObjectBuilder ob, out Vector3I key)
	{
		key = default;
		CubeBlockDefinition cubeBlockDefinition = ob.Definition.TryGetDefinition<CubeBlockComponent, CubeBlockDefinition>();
		if (cubeBlockDefinition == null)
		{
			return false;
		}
		ChildTransformComponentObjectBuilder childTransformComponentObjectBuilder = ob.TryGetOB<ChildTransformComponent, ChildTransformComponentObjectBuilder>();
		if (childTransformComponentObjectBuilder == null)
		{
			return false;
		}
		key = cubeBlockDefinition.ComputeBlockBoundsAndRotation(childTransformComponentObjectBuilder.Transform).Bounds.Min;
		return true;
	}

	internal static int Prune(EntityBundle b, HashSet<Vector3I> keep)
	{
		int num = 0;
		for (int num2 = b.Builders.Count - 1; num2 >= 0; num2--)
		{
			EntityObjectBuilder entityObjectBuilder = b.Builders[num2];
			Vector3I key2;
			if (num2 < b.Roots)
			{
				if (num2 > 0)
				{
					b.RemoveAt(num2);
				}
				else
				{
					HierarchyComponentObjectBuilder hierarchyComponentObjectBuilder = entityObjectBuilder.TryGetOB<HierarchyComponent, HierarchyComponentObjectBuilder>();
					if (hierarchyComponentObjectBuilder != null)
					{
						for (int num3 = hierarchyComponentObjectBuilder.Children.Count - 1; num3 >= 0; num3--)
						{
							if (TryBlockKey(hierarchyComponentObjectBuilder.Children[num3], out var key))
							{
								if (keep.Contains(key))
								{
									num++;
								}
								else
								{
									hierarchyComponentObjectBuilder.Children.RemoveAt(num3);
								}
							}
						}
					}
				}
			}
			else if (TryBlockKey(entityObjectBuilder, out key2) && !keep.Contains(key2))
			{
				b.RemoveAt(num2);
			}
		}
		return num;
	}

	public static (string Title, string Text, int Tone) Status()
	{
		Config current = Config.Current;
		if (_busy)
		{
			return (Title: "SHIP BUILDER", Text: "Working...", Tone: 0);
		}
		if (_carrying || PasteSnap.PasteActive)
		{
			string item;
			string text;
			int item2;
			if (PasteSnap.PasteActive && PasteSnap.ModulePortCount > 0)
			{
				(item, text, item2) = PasteSnap.Status();
			}
			else
			{
				string text2 = (_override?.Name ?? PasteSnap.ModuleName)?.ToUpperInvariant();
				item2 = 0;
				text = "";
				item = text2;
			}
			return (Title: item, Text: (text + "   RMB cancel").Trim(), Tone: item2);
		}
		if (Hover != null)
		{
			if (Hover.IsCore && HasModules(Hover))
			{
				return (Title: Hover.Name.ToUpperInvariant(), Text: "Core", Tone: 0);
			}
			if (Hover.IsCore)
			{
				return (Title: Hover.Name.ToUpperInvariant(), Text: "LMB move", Tone: 0);
			}
			return (Title: Hover.Name.ToUpperInvariant(), Text: $"LMB move   [{current.BuilderRemove}] remove", Tone: 0);
		}
		if (Ship == null)
		{
			return (Title: "SHIP BUILDER", Text: "Pick a module (1-9) or click your ship", Tone: 0);
		}
		return (Title: "SHIP BUILDER", Text: $"Pick a module (1-9)   [{current.BuilderToggle}] exit", Tone: 0);
	}

	public static string StatusText()
	{
		return Status().Text;
	}

	public static bool CoreHasModules(ShipModule m)
	{
		return HasModules(m);
	}

	public static bool IsMovingPort(CubeGridComponent grid, Port p, bool design)
	{
		ShipModule moving = _moving;
		if (moving == null || moving.Grid != grid)
		{
			return false;
		}
		if (moving.Instance == null)
		{
			return design;
		}
		return p.Module == moving.Instance.Id;
	}
}

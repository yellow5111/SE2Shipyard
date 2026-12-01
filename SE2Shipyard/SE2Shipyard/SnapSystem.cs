using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Client.Input;
using Keen.Game2.Client.UI.InGame;
using Keen.Game2.Client.UI.Shared.SystemNotification;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.EntityDetection;
using Keen.Game2.Simulation.RuntimeSystems.Saves;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Input;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class SnapSystem
{
	private struct CURSORINFO
	{
		public int cbSize;

		public int flags;

		public nint hCursor;

		public int x;

		public int y;
	}

	public struct EditTarget
	{
		public CubeGridComponent Grid;

		public string Name;

		public string DesignName;

		public List<Port> Design;

		public V3 FacePos;

		public V3 Normal;

		public Port Existing;

		public bool Valid;
	}

	public static Session Client;

	public static ClientPlayersSessionComponent Players;

	private static HotKeysSessionComponent _hotkeys;

	private static InGameUI _ui;

	public static ulong Frame;

	public static Aim Aim;

	public static readonly Dictionary<CubeGridComponent, ulong> KnownGrids = new Dictionary<CubeGridComponent, ulong>();

	public static bool EditorOn;

	private static PortKind _brushKind = PortKind.Hull;

	private static string _brushSize = "M";

	private static string _statusText;

	private static readonly Dictionary<KeyCombo, bool> Held = new Dictionary<KeyCombo, bool>();

	private static readonly Dictionary<CubeGridComponent, (ulong Frame, List<(Port, bool, bool)> List)> PortCache = new Dictionary<CubeGridComponent, (ulong, List<(Port, bool, bool)>)>();

	private static readonly ConditionalWeakTable<CubeGridComponent, GridPlacementTarget> Occupancy = new ConditionalWeakTable<CubeGridComponent, GridPlacementTarget>();

	private static int _staleLogged;

	private static readonly KeyCombo Lmb = new KeyCombo
	{
		Vk = 1,
		Text = "LMB"
	};

	private static readonly KeyCombo Rmb = new KeyCombo
	{
		Vk = 2,
		Text = "RMB"
	};

	private static readonly KeyCombo Mmb = new KeyCombo
	{
		Vk = 4,
		Text = "MMB"
	};

	private static readonly Dictionary<int, bool> MouseHeldBefore = new Dictionary<int, bool>();

	private static bool _loggedWheel;

	public static readonly object EditorBlocker = new object();

	public static readonly object BuilderBlocker = new object();

	private static readonly Dictionary<object, ToolbarInputHandlerComponent> Blocked = new Dictionary<object, ToolbarInputHandlerComponent>();

	private static int _noToolbarLogged;

	private static bool _hintLeft;

	public static string BrushLabel => new Port
	{
		Kind = _brushKind,
		Size = _brushSize
	}.Label;

	public static PortKind BrushKind => _brushKind;

	public static string BrushSize => _brushSize;

	public static void OnSessionUpdate(Session session)
	{
		if (session == Client && session.IsUnloading && Builder.Active)
		{
			Log.Warn("World unloading while in the ship builder: giving the toolbar back");
			try
			{
				Builder.SetActive(on: false);
			}
			catch (Exception e)
			{
				Log.Error("Leaving builder on unload", e);
			}
		}
		if (session != Client)
		{
			ClientPlayersSessionComponent clientPlayersSessionComponent = session.TryGet<ClientPlayersSessionComponent>();
			if (clientPlayersSessionComponent == null)
			{
				ServerBridge.Tick(session);
				return;
			}
			if (Client != null && !Client.IsUnloading)
			{
				return;
			}
			Attach(session, clientPlayersSessionComponent);
		}
		Frame++;
		if (Frame % 60 == 0L)
		{
			Config.ReloadIfChanged();
		}
		Aim = ComputeAim();
		if (Aim.Grid != null)
		{
			Touch(Aim.Grid);
		}
		PruneGrids();
		PasteSnap.Update();
		Builder.Update();
		Assemblies.Update();
		if (GameFocused())
		{
			PollKeys();
		}
		UpdateStatus();
		Gizmos.Build();
	}

	private static void Attach(Session session, ClientPlayersSessionComponent players)
	{
		Client = session;
		Players = players;
		_hotkeys = session.TryGet<HotKeysSessionComponent>();
		_ui = session.TryGet<InGameUI>();
		KnownGrids.Clear();
		Store.ForgetCache();
		EditorOn = false;
		Blocked.Clear();
		Builder.Reset();
		Shipyard.Reset();
		string text = null;
		try
		{
			GameSaveInfoSessionComponent gameSaveInfoSessionComponent = session.TryGet<GameSaveInfoSessionComponent>();
			if (gameSaveInfoSessionComponent != null)
			{
				text = gameSaveInfoSessionComponent.PersistentID.ToString("N");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("World id unavailable: " + ex.Message);
		}
		Hud.Hide();
		Store.SetWorld(text);
		Assemblies.Load(Store.AssemblyDir);
		Log.Info($"Client session attached (hotkeys={_hotkeys != null}, ui={_ui != null}, world={text})");
		Notify("Snap modules active", $"{Config.Current.EditorToggle}: snap point editor (mouse to edit). Paste a module next to a free snap point to snap it.", 8.0);
	}

	private static Aim ComputeAim()
	{
		Aim result = default;
		PlayerControllerComponent playerControllerComponent = Players?.LocalPlayerController;
		if (playerControllerComponent == null || _hotkeys == null)
		{
			return result;
		}
		RaycastEntityDetectorComponent component = null;
		playerControllerComponent.TryGetTopControllableWithComponent<RaycastEntityDetectorComponent>(_hotkeys.Definition.CopyGridRaycastDetectorTag, out component);
		if (component == null)
		{
			return result;
		}
		if (Shipyard.Active && OrbitCam.Active)
		{
			Reach.Extend(component);
		}
		else if (Reach.Extended)
		{
			Reach.Restore();
		}
		DetectionResult detectionResult = component.Detect(new DetectionArgs
		{
			DetectChildEntities = true,
			DetectTopMostEntities = true,
			Occlusion = true,
			IgnoredEntity = component.Entity.DEntity
		});
		try
		{
			result.Valid = true;
			result.Origin = detectionResult.DetectionOrigin.Position;
			Vector3 forward = detectionResult.DetectionOrigin.Orientation.GetForward();
			result.Dir = new Vector3D(forward.X, forward.Y, forward.Z);
			int num = Math.Min(detectionResult.Entities.Count, Math.Min(detectionResult.Positions.Count, detectionResult.Normals.Count));
			for (int i = 0; i < num; i++)
			{
				CubeBlockComponent cubeBlockComponent = detectionResult.Entities[i]?.TryGet<CubeBlockComponent>();
				if (cubeBlockComponent != null && cubeBlockComponent.Grid != null)
				{
					result.Block = cubeBlockComponent;
					result.Grid = cubeBlockComponent.Grid;
					result.HitPos = detectionResult.Positions[i];
					result.HitNormal = detectionResult.Normals[i];
					break;
				}
			}
		}
		finally
		{
			detectionResult.Dispose();
		}
		return result;
	}

	public static void Touch(CubeGridComponent g)
	{
		if (g != null && !g.GridClosing)
		{
			KnownGrids[g] = Frame;
		}
	}

	private static void PruneGrids()
	{
		if (Frame % 30 != 0L || KnownGrids.Count == 0)
		{
			return;
		}
		foreach (CubeGridComponent item in KnownGrids.Keys.ToList())
		{
			if (item.GridClosing || Frame - KnownGrids[item] > 36000)
			{
				KnownGrids.Remove(item);
			}
		}
	}

	public static void InvalidatePorts(CubeGridComponent g)
	{
		PortCache.Remove(g);
	}

	public static CubeBlockComponent BlockAt(CubeGridComponent grid, V3 cell)
	{
		try
		{
			return (Occupancy.GetValue(grid, (CubeGridComponent g) => new GridPlacementTarget(g)).GetBlock(SnapMath.ToVI(cell)) as CubeBlockPlacementTarget)?.Block;
		}
		catch
		{
			return null;
		}
	}

	public static bool HasBlock(CubeGridComponent grid, V3 cell)
	{
		return BlockAt(grid, cell) != null;
	}

	public static V3 InsideCell(Port p)
	{
		return (p.Pos - p.Normal).Half;
	}

	public static V3 OutsideCell(Port p)
	{
		return (p.Pos + p.Normal).Half;
	}

	public static List<(Port Port, bool Mated, bool Design)> PortsOf(CubeGridComponent grid)
	{
		if (PortCache.TryGetValue(grid, out (ulong, List<(Port, bool, bool)>) value) && value.Item1 == Frame)
		{
			return value.Item2;
		}
		if (PortCache.Count > 64)
		{
			PortCache.Clear();
		}
		List<(Port, bool, bool)> list = new List<(Port, bool, bool)>();
		PortCache[grid] = (Frame, list);
		string name = SnapMath.GridName(grid);
		GridAssembly gridAssembly = Assemblies.Of(grid, create: false);
		HashSet<string> mated = ((gridAssembly != null) ? new HashSet<string>(gridAssembly.Mated) : null);
		string text = Assemblies.CoreDesign(grid);
		List<Port> list2 = ((text != null) ? Store.Design(text) : null);
		if (list2 != null)
		{
			foreach (Port item2 in list2)
			{
				Add(item2, design: true);
			}
		}
		if (gridAssembly != null)
		{
			Dictionary<string, HashSet<Vector3I>> dictionary = new Dictionary<string, HashSet<Vector3I>>();
			foreach (ModuleInstance module in gridAssembly.Modules)
			{
				if (module.BlockMins.Count > 0)
				{
					dictionary[module.Id] = new HashSet<Vector3I>(module.BlockMins.Select((int[] k) => new Vector3I(k[0], k[1], k[2])));
				}
			}
			foreach (PortDto port2 in gridAssembly.Ports)
			{
				Port port = port2.ToPort();
				if (port.Module != null && dictionary.TryGetValue(port.Module, out var value2))
				{
					CubeBlockComponent cubeBlockComponent = BlockAt(grid, InsideCell(port));
					if (cubeBlockComponent != null && !value2.Contains(cubeBlockComponent.AABB.Min))
					{
						if (_staleLogged++ < 20)
						{
							Log.Info($"Snap point {port.Label} at {port.Pos} on '{name}' is not on a block of its module {port.Module}: ignored");
						}
						continue;
					}
				}
				Add(port, design: false);
			}
		}
		return list;
		void Add(Port p, bool design)
		{
			if (!HasBlock(grid, InsideCell(p)))
			{
				if (_staleLogged++ < 20)
				{
					Log.Info($"Snap point {p.Label} at {p.Pos} on '{name}' has no block behind it ({(design ? "design" : ("from module " + p.Module))})");
				}
				if (!design || !EditorOn)
				{
					return;
				}
			}
			HashSet<string> hashSet = mated;
			bool item = hashSet != null && hashSet.Contains(p.Key) && HasBlock(grid, OutsideCell(p));
			list.Add((p, item, design));
		}
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint pid);

	public static bool GameFocused()
	{
		nint foregroundWindow = GetForegroundWindow();
		if (foregroundWindow == IntPtr.Zero)
		{
			return false;
		}
		GetWindowThreadProcessId(foregroundWindow, out var pid);
		return pid == (uint)Environment.ProcessId;
	}

	private static bool Pressed(KeyCombo k)
	{
		bool flag = k.IsHeld();
		Held.TryGetValue(k, out var value);
		Held[k] = flag;
		if (flag)
		{
			return !value;
		}
		return false;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorInfo(ref CURSORINFO pci);

	public static bool CursorVisible()
	{
		if (OrbitCam.Active)
		{
			return false;
		}
		CURSORINFO pci = new CURSORINFO
		{
			cbSize = Marshal.SizeOf<CURSORINFO>()
		};
		if (GetCursorInfo(ref pci))
		{
			return (pci.flags & 1) != 0;
		}
		return false;
	}

	private static bool _mouseDown(KeyCombo k)
	{
		return KeyCombo.MouseHeld(k.Vk);
	}

	private static bool Clicked(KeyCombo k)
	{
		bool flag = _mouseDown(k);
		MouseHeldBefore.TryGetValue(k.Vk, out var value);
		MouseHeldBefore[k.Vk] = flag;
		if (flag)
		{
			return !value;
		}
		return false;
	}

	public static int WheelSteps()
	{
		try
		{
			float valueOrDefault = ((Client?.Get<IInputManager>())?.Mouse?.GetAnalogState(MouseInputs.VerticalWheel)).GetValueOrDefault();
			if (valueOrDefault != 0f && !_loggedWheel)
			{
				_loggedWheel = true;
				Log.Info($"Mouse wheel value: {valueOrDefault}");
			}
			return (valueOrDefault > 0f) ? 1 : ((valueOrDefault < 0f) ? (-1) : 0);
		}
		catch (Exception ex)
		{
			if (!_loggedWheel)
			{
				_loggedWheel = true;
				Log.Warn("Mouse wheel unavailable: " + ex.Message);
			}
			return 0;
		}
	}

	private static void PollKeys()
	{
		Config current = Config.Current;
		Shipyard.Update();
		if (Shipyard.Active)
		{
			if (!Builder.Active)
			{
				return;
			}
			Builder.PollInput(CursorVisible());
			if (PasteSnap.PasteActive)
			{
				if (Pressed(current.CycleType))
				{
					PasteSnap.CyclePort();
				}
				if (Pressed(current.Roll))
				{
					PasteSnap.CycleRoll();
				}
			}
			return;
		}
		if (Pressed(current.EditorToggle))
		{
			SetEditor(!EditorOn);
		}
		if (current.FreeBuilder && !string.Equals(current.BuilderToggle.Text, current.ShipyardOpen.Text, StringComparison.OrdinalIgnoreCase) && Pressed(current.BuilderToggle))
		{
			Builder.SetActive(!Builder.Active);
		}
		if (Builder.Active)
		{
			Builder.PollInput(CursorVisible());
			if (PasteSnap.PasteActive)
			{
				if (Pressed(current.CycleType))
				{
					PasteSnap.CyclePort();
				}
				if (Pressed(current.Roll))
				{
					PasteSnap.CycleRoll();
				}
			}
			return;
		}
		bool flag = Pressed(current.CycleType);
		bool flag2 = Pressed(current.Roll);
		bool flag3 = Pressed(current.SnapToggle);
		if (Pressed(current.SaveModule) && EditorOn)
		{
			SaveAimedModule();
		}
		if (PasteSnap.PasteActive && !EditorOn)
		{
			if (flag)
			{
				PasteSnap.CyclePort();
			}
			if (flag2)
			{
				PasteSnap.CycleRoll();
			}
			if (flag3)
			{
				PasteSnap.ToggleEnabled();
			}
			return;
		}
		if (flag3)
		{
			PasteSnap.ToggleEnabled();
		}
		if (!EditorOn)
		{
			return;
		}
		KeepEditorToolbarAway();
		bool flag4 = CursorVisible();
		bool num = Clicked(Lmb) && !flag4;
		bool flag5 = Clicked(Rmb) && !flag4;
		bool flag6 = Clicked(Mmb) && !flag4;
		int num2 = ((!flag4) ? WheelSteps() : 0);
		EditTarget t = EditorTarget();
		if (num)
		{
			if (t.Existing != null)
			{
				DeletePort(t);
			}
			else
			{
				AddPort(t);
			}
		}
		if (flag5 | flag)
		{
			if (t.Existing != null)
			{
				t.Existing.Kind = Next(t.Existing.Kind);
				SaveDesign(t);
			}
			else
			{
				_brushKind = Next(_brushKind);
			}
		}
		if (num2 != 0)
		{
			if (t.Existing != null)
			{
				t.Existing.Size = current.NextSize(t.Existing.Size, num2);
				SaveDesign(t);
			}
			else
			{
				_brushSize = current.NextSize(_brushSize, num2);
			}
		}
		if ((flag6 | flag2) && t.Existing != null)
		{
			t.Existing.Up = Rot.Turn(t.Existing.Up, t.Existing.Normal, 1);
			SaveDesign(t);
		}
	}

	public static void SetEditor(bool on)
	{
		if (on != EditorOn)
		{
			if (on && Builder.Active)
			{
				Builder.SetActive(on: false);
			}
			EditorOn = on;
			Config current = Config.Current;
			Log.Info("Editor " + (on ? "on" : "off"));
			if (on)
			{
				BlockToolbar(EditorBlocker);
			}
			else
			{
				UnblockToolbar(EditorBlocker);
			}
			Notify(on ? "Snap point editor ON" : "Snap point editor OFF", on ? $"Toolbar put away.  LMB add/remove   RMB type   Wheel size   MMB turn up arrow   {current.EditorToggle} exit" : "Tools are back.", 5.0);
		}
	}

	public static ToolbarInputHandlerComponent ToolbarHandler()
	{
		List<(IControllable, Entity)> list = Players?.LocalPlayerController?.ControlledEntities;
		ToolbarInputHandlerComponent toolbarInputHandlerComponent = null;
		if (list != null)
		{
			int num = list.Count - 1;
			while (num >= 0 && toolbarInputHandlerComponent == null)
			{
				toolbarInputHandlerComponent = list[num].Item2?.TryGet<ToolbarInputHandlerComponent>();
				num--;
			}
		}
		return toolbarInputHandlerComponent;
	}

	public static void BlockToolbar(object owner = null)
	{
		if (owner == null)
		{
			owner = BuilderBlocker;
		}
		try
		{
			ToolbarInputHandlerComponent toolbarInputHandlerComponent = ToolbarHandler();
			if (toolbarInputHandlerComponent == null)
			{
				if (_noToolbarLogged++ < 3)
				{
					Log.Warn("No toolbar handler found - tools stay usable");
				}
				return;
			}
			if (Blocked.TryGetValue(owner, out var value))
			{
				if (value == toolbarInputHandlerComponent)
				{
					return;
				}
				try
				{
					value.RemoveBlocker(owner);
				}
				catch
				{
				}
			}
			toolbarInputHandlerComponent.AddBlocker(owner);
			Blocked[owner] = toolbarInputHandlerComponent;
		}
		catch (Exception e)
		{
			Log.Error("BlockToolbar", e);
		}
	}

	public static void UnblockToolbar(object owner = null)
	{
		if (owner == null)
		{
			owner = BuilderBlocker;
		}
		if (!Blocked.Remove(owner, out var value))
		{
			return;
		}
		try
		{
			value.RemoveBlocker(owner);
		}
		catch (Exception ex)
		{
			Log.Warn("UnblockToolbar: " + ex.Message);
		}
	}

	private static void KeepEditorToolbarAway()
	{
		if (Frame % 10 != 0L)
		{
			return;
		}
		ToolbarInputHandlerComponent toolbarInputHandlerComponent = ToolbarHandler();
		if (toolbarInputHandlerComponent == null)
		{
			return;
		}
		if (!Blocked.TryGetValue(EditorBlocker, out var value) || value != toolbarInputHandlerComponent)
		{
			BlockToolbar(EditorBlocker);
		}
		else if (toolbarInputHandlerComponent.IsToolbarActive)
		{
			Log.Warn("Editor: toolbar came back, putting it away again");
			try
			{
				toolbarInputHandlerComponent.RemoveBlocker(EditorBlocker);
			}
			catch
			{
			}
			toolbarInputHandlerComponent.AddBlocker(EditorBlocker);
		}
	}

	private static void SaveAimedModule()
	{
		EditTarget t = EditorTarget();
		if (!t.Valid || t.Design == null || t.Design.Count == 0)
		{
			Notify("No module", "Look at a module grid with snap points.", 2.0);
			return;
		}
		List<Port> ports = t.Design.Select((Port p) => p.Clone()).ToList();
		Notify("Saving blueprint", t.DesignName, 2.0);
		ModuleLibrary.SaveAsync(t.Grid, t.DesignName, ports, null).ContinueWith((Task<Blueprint> r) =>
		{
			if (r.Exception != null)
			{
				Log.Error("Saving module blueprint", r.Exception);
			}
			else
			{
				Builder.Post(() =>
				{
					Notify("Module blueprint saved", $"{t.DesignName} ({ports.Count} snap points). Add it to your toolbar in the ship builder ({Config.Current.ToToolbar}).", 4.0);
				});
			}
		});
	}

	private static PortKind Next(PortKind k)
	{
		return (PortKind)((int)(k + 1) % 3);
	}

	public static EditTarget EditorTarget()
	{
		EditTarget result = default;
		if (!Aim.Valid || Aim.Grid == null || Aim.Block == null)
		{
			return result;
		}
		WorldTransform wt = SnapMath.GridTransform(Aim.Grid);
		result.Grid = Aim.Grid;
		result.Name = SnapMath.GridName(Aim.Grid);
		result.Normal = SnapMath.WorldDirToLocalAxis(Aim.HitNormal, wt);
		result.FacePos = SnapMath.FaceCenter(Aim.Block.AABB, result.Normal);
		string text = Assemblies.CoreDesign(Aim.Grid);
		result.DesignName = text ?? (string.IsNullOrEmpty(result.Name) ? null : Store.UniqueDesignName(result.Name));
		result.Design = ((text != null) ? Store.Design(text) : null);
		result.Valid = true;
		if (result.Design != null)
		{
			Vector3D vector3D = SnapMath.WorldToLocalHalf(Aim.HitPos, wt);
			double num = double.MaxValue;
			foreach (Port item in result.Design)
			{
				if (!(item.Normal != result.Normal))
				{
					double num2 = vector3D.X - (double)item.Pos.X;
					double num3 = vector3D.Y - (double)item.Pos.Y;
					double num4 = vector3D.Z - (double)item.Pos.Z;
					double num5 = Math.Abs(num2 * (double)item.Normal.X + num3 * (double)item.Normal.Y + num4 * (double)item.Normal.Z);
					double num6 = num2 * num2 + num3 * num3 + num4 * num4 - num5 * num5;
					double num7 = Config.Current.SizeMeters(item.Size) / 2f / 0.125f;
					if (!(num5 > 4.0) && !(num6 > num7 * num7 * 2.0) && num6 < num)
					{
						num = num6;
						result.Existing = item;
					}
				}
			}
		}
		return result;
	}

	private static void AddPort(EditTarget t)
	{
		if (!t.Valid)
		{
			Notify("No block", "Look at a block face of the module grid.", 2.0);
			return;
		}
		if (string.IsNullOrEmpty(t.Name))
		{
			Notify("Unnamed grid", "Give the module grid a name first (the snap points are saved under the grid name).", 4.0);
			return;
		}
		List<Port> list = t.Design ?? new List<Port>();
		if (list.Any((Port p) => p.Pos == t.FacePos && p.Normal == t.Normal))
		{
			Notify("Already there", "This face already has a snap point.", 2.0);
			return;
		}
		Port port = new Port
		{
			Kind = _brushKind,
			Size = _brushSize,
			Pos = t.FacePos,
			Normal = t.Normal,
			Up = Port.DefaultUp(t.Normal)
		};
		list.Add(port);
		Store.SaveDesign(t.DesignName, list, Assemblies.CoreBlockMins(t.Grid));
		Assemblies.SetCoreDesign(t.Grid, t.DesignName);
		if (!string.Equals(t.DesignName, t.Name, StringComparison.OrdinalIgnoreCase) || IsDefaultName(t.Name))
		{
			Notify("Name this module", "Saved as '" + t.DesignName + "'. Give the grid its own name in the terminal, so the module (and its blueprint) gets a clear name.", 5.0);
		}
		Log.Info($"Design '{t.DesignName}': added {port.Label} at {port.Pos} facing {port.Normal.AxisName()} ({list.Count} total)");
		Notify("Snap point added", $"{port.Label} on '{t.DesignName}' ({list.Count} snap points)", 2.0);
	}

	private static bool IsDefaultName(string n)
	{
		if (n != null && !(n == "Grid") && !n.StartsWith("Grid ") && !n.StartsWith("Large Grid"))
		{
			return n.StartsWith("Small Grid");
		}
		return true;
	}

	private static void DeletePort(EditTarget t)
	{
		if (t.Existing == null || t.Design == null)
		{
			Notify("No snap point", "Look at a snap point to delete it.", 2.0);
			return;
		}
		t.Design.Remove(t.Existing);
		Store.SaveDesign(t.DesignName, t.Design, Assemblies.CoreBlockMins(t.Grid));
		Log.Info($"Design '{t.DesignName}': removed {t.Existing.Label} at {t.Existing.Pos}");
		Notify("Snap point removed", $"'{t.DesignName}' has {t.Design.Count} snap points", 2.0);
	}

	private static void SaveDesign(EditTarget t)
	{
		Store.SaveDesign(t.DesignName, t.Design, Assemblies.CoreBlockMins(t.Grid));
		Log.Info($"Design '{t.DesignName}': {t.Existing.Label} at {t.Existing.Pos} up {t.Existing.Up.AxisName()}");
	}

	private static void UpdateStatus()
	{
		string text = null;
		string text2 = null;
		int tone = 0;
		Config current = Config.Current;
		if (Shipyard.Active)
		{
			(text, text2, tone) = Shipyard.Status();
			Hud.SetShipyard(Shipyard.View());
			if (!_hintLeft)
			{
				_hintLeft = true;
				Hud.SetHintSide(right: false);
			}
		}
		else if (Builder.Active)
		{
			(text, text2, tone) = Builder.Status();
		}
		else if (PasteSnap.PasteActive && PasteSnap.ModulePortCount > 0)
		{
			(text, text2, tone) = PasteSnap.Status();
		}
		else if (EditorOn)
		{
			text = "SNAP POINT EDITOR";
			EditTarget editTarget = EditorTarget();
			string value = (editTarget.Valid ? (editTarget.DesignName ?? "(unnamed grid)") : "-");
			int value2 = editTarget.Design?.Count ?? 0;
			text2 = ((editTarget.Existing != null) ? $"'{value}': {editTarget.Existing.Label}, up {editTarget.Existing.Up.AxisName()}   LMB remove   RMB type   Wheel size   MMB turn" : $"'{value}' ({value2} snap points)   LMB add {BrushLabel}   RMB type   Wheel size   [{current.SaveModule}] save as blueprint   [{current.EditorToggle}] exit");
		}
		if (!Shipyard.Active && _hintLeft)
		{
			_hintLeft = false;
			Hud.SetHintSide(Config.Current.HudRight);
			Hud.HideShipyard();
		}
		string text3 = text + "|" + text2 + "|" + tone;
		if (!(text3 == _statusText))
		{
			_statusText = text3;
			if (Shipyard.Active && OrbitCam.Active)
			{
				Hud.Set(null, null);
			}
			else
			{
				Hud.Set(text, text2?.Replace("   ", "\n").Trim(), tone);
			}
		}
	}

	public static IDisposable Notify(string title, string content, double seconds)
	{
		try
		{
			return _ui?.DisplayNotification(new NotificationViewModel(title, content, TimeSpan.FromSeconds(seconds)));
		}
		catch (Exception ex)
		{
			Log.Warn("Notify failed: " + ex.Message);
			return null;
		}
	}
}

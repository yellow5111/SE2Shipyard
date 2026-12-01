using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Simulation.GameSystems.Blueprints;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Threading;
using Keen.VRage.Multiplayer.Sessions;

namespace SE2Shipyard;

internal static class ModuleLibrary
{
	private static readonly HashSet<(int, int)> _reserved = new HashSet<(int, int)>();

	private static List<List<ToolbarTile>> _backup;

	private static ToolbarTile[,] _layout;

	private static ulong _verifyAt;

	private static int _verifyTries;

	private static string[,] _pageNames;

	private static string[] _pageKinds;

	public static bool ModuleToolbarActive => _backup != null;

	public static async System.Threading.Tasks.Task<Blueprint> SaveAsync(CubeGridComponent grid, string title, List<Port> ports, HashSet<Vector3I> keepBlocks)
	{
		IBlueprints bps = SnapSystem.Client?.TryGet<IBlueprints>();
		if (bps == null)
		{
			throw new InvalidOperationException("Blueprint system not available");
		}
		EntityBundle bundle = (await BlueprintHelpers.SerializeGrid(grid, null)).Value;
		if (bundle == null)
		{
			throw new InvalidOperationException("Could not capture the grid");
		}
		if (keepBlocks != null)
		{
			Log.Info($"Blueprint '{title}': kept {Builder.Prune(bundle, keepBlocks)}/{keepBlocks.Count} blocks (things snapped onto it left out)");
		}
		Blueprint existing = null;
		await foreach (Blueprint item in bps.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal))
		{
			if (string.Equals(item.Meta.BaseMetadata?.Title, title, StringComparison.Ordinal))
			{
				existing = item;
				break;
			}
		}
		BlueprintWriter blueprintWriter = ((existing == null) ? null : (await existing.TryGetWriter()));
		BlueprintWriter writer = blueprintWriter;
		if (writer == null)
		{
			writer = await bps.CreateAsync(title);
			writer.UserInfo.DisplayName = title;
		}
		await writer.UpdateGridData(new BlueprintEntityBundle(bundle));
		string json = Store.DesignJson(title, ports);
		(await writer.Blueprint.Container.GetWritableFileHandleAsync("snaps.json")).WriteAllText(json);
		await writer.CommitAsync();
		Blueprint blueprint = writer.Blueprint;
		string text = blueprint.Id.ToString();
		string text2 = Path.Combine(Log.DataDir, "SnapBlueprints");
		Directory.CreateDirectory(text2);
		File.WriteAllText(Path.Combine(text2, Store.Safe(text) + ".json"), json);
		Log.Info($"Blueprint '{title}' {((existing != null) ? "updated" : "created")} (id {text}, {ports.Count} snap points)");
		return blueprint;
	}

	public static bool AddToToolbar(BlueprintId id, string title)
	{
		Session client = SnapSystem.Client;
		PlayerToolbarStateSessionComponent playerToolbarStateSessionComponent = client?.TryGet<PlayerToolbarStateSessionComponent>();
		if (playerToolbarStateSessionComponent == null)
		{
			Log.Warn("Toolbar state not found");
			return false;
		}
		ObservableCollection<ObservableCollection<ToolbarTile>> tiles = playerToolbarStateSessionComponent.Tiles;
		for (int i = 0; i < tiles.Count; i++)
		{
			for (int j = 0; j < tiles[i].Count; j++)
			{
				if (tiles[i][j] is BlueprintToolbarTile { BlueprintId: var blueprintId } && blueprintId.ToString() == id.ToString())
				{
					SnapSystem.Notify("Already on the toolbar", $"{title}: toolbar {i + 1}, slot {j + 1}", 2.0);
					return true;
				}
			}
		}
#if SE2_40
		int toolbarIndexIndex = playerToolbarStateSessionComponent.Selection.ToolbarIndexIndex;
#else
		int toolbarIndexIndex = playerToolbarStateSessionComponent.Selection.Group;
#endif
		for (int k = 0; k < tiles.Count; k++)
		{
			int num = (toolbarIndexIndex + k) % tiles.Count;
			for (int l = 0; l < tiles[num].Count; l++)
			{
				ToolbarTile toolbarTile = tiles[num][l];
				if ((toolbarTile == null || toolbarTile is EmptyToolbarTile) && !_reserved.Contains((num, l)))
				{
					ReleaseToServer<ToolbarTile> tile = client.Get<IObservableReplication>().Release((ToolbarTile?)new BlueprintToolbarTile(id));
					PlayerToolbarServerSessionComponent.RequestSetTile(client, new ToolbarSelection(num, l), tile).Task.SkipWait();
					_reserved.Add((num, l));
					Log.Info($"Toolbar {num + 1} slot {l + 1}: '{title}'");
					return true;
				}
			}
		}
		return false;
	}

	public static void ApplyModuleToolbar(List<(BlueprintId Id, string Name, string Kind)> modules)
	{
		Session client = SnapSystem.Client;
		PlayerToolbarStateSessionComponent playerToolbarStateSessionComponent = client?.TryGet<PlayerToolbarStateSessionComponent>();
		if (playerToolbarStateSessionComponent == null)
		{
			Log.Warn("Toolbar state not found");
			return;
		}
		ObservableCollection<ObservableCollection<ToolbarTile>> tiles = playerToolbarStateSessionComponent.Tiles;
		if (_backup == null)
		{
			_backup = tiles.Select((ObservableCollection<ToolbarTile> page) => page.Select((ToolbarTile t) => (t != null && !(t is EmptyToolbarTile)) ? SafeClone(t) : null).ToList()).ToList();
			Log.Info($"Toolbar kept aside: {_backup.Sum((List<ToolbarTile> p) => p.Count((ToolbarTile t) => t != null))} tiles on {_backup.Count} pages");
		}
		int count = tiles.Count;
		int num = ((count > 0) ? tiles[0].Count : 0);
		int num2 = Math.Max(1, num - 1);
		ToolbarTile[,] array = new ToolbarTile[count, num];
		int num3 = 0;
		int num4 = 0;
		string text = null;
		foreach (var module in modules)
		{
			if (text != null && module.Kind != text && num4 > 0)
			{
				num3++;
				num4 = 0;
			}
			text = module.Kind;
			if (num4 >= num2)
			{
				num3++;
				num4 = 0;
			}
			if (num3 >= count)
			{
				Log.Warn("Not enough toolbar slots for all modules");
				break;
			}
			array[num3, num4++] = new BlueprintToolbarTile(module.Id);
		}
		_pageNames = new string[count, num];
		_pageKinds = new string[count];
		int num5 = 0;
		int num6 = 0;
		string text2 = null;
		foreach (var module2 in modules)
		{
			if (text2 != null && module2.Kind != text2 && num6 > 0)
			{
				num5++;
				num6 = 0;
			}
			text2 = module2.Kind;
			if (num6 >= num2)
			{
				num5++;
				num6 = 0;
			}
			if (num5 >= count)
			{
				break;
			}
			_pageKinds[num5] = module2.Kind;
			_pageNames[num5, num6++] = module2.Name;
		}
		_layout = array;
		_verifyAt = SnapSystem.Frame + 90;
		_verifyTries = 0;
		int num7 = 0;
		for (int num8 = 0; num8 < count; num8++)
		{
			for (int num9 = 0; num9 < tiles[num8].Count && num9 < num; num9++)
			{
				Set(client, num8, num9, array[num8, num9]);
				num7++;
			}
		}
		try
		{
			playerToolbarStateSessionComponent.Selection = new ToolbarSelection(0, num - 1);
		}
		catch (Exception ex)
		{
			Log.Warn("Switching to toolbar 1: " + ex.Message);
		}
		Log.Info($"Module toolbar: {modules.Count} modules on {Math.Min(count, num3 + 1)} page(s) ({num7} slots written): " + string.Join(", ", modules.Select(((BlueprintId Id, string Name, string Kind) m) => m.Name)));
	}

	public static void VerifyLayout()
	{
		if (_backup == null || _layout == null || _verifyAt == 0L || SnapSystem.Frame < _verifyAt)
		{
			return;
		}
		_verifyAt = 0uL;
		Session client = SnapSystem.Client;
		PlayerToolbarStateSessionComponent playerToolbarStateSessionComponent = client?.TryGet<PlayerToolbarStateSessionComponent>();
		if (playerToolbarStateSessionComponent == null)
		{
			return;
		}
		ObservableCollection<ObservableCollection<ToolbarTile>> tiles = playerToolbarStateSessionComponent.Tiles;
		List<(int, int)> list = new List<(int, int)>();
		for (int i = 0; i < tiles.Count && i < _layout.GetLength(0); i++)
		{
			for (int j = 0; j < tiles[i].Count && j < _layout.GetLength(1); j++)
			{
				BlueprintId? blueprintId = (_layout[i, j] as BlueprintToolbarTile)?.BlueprintId;
				BlueprintToolbarTile blueprintToolbarTile = tiles[i][j] as BlueprintToolbarTile;
				bool num;
				if (blueprintId.HasValue)
				{
					if (blueprintToolbarTile == null)
					{
						goto IL_00d2;
					}
					num = blueprintToolbarTile.BlueprintId.Equals(blueprintId.Value);
				}
				else
				{
					num = blueprintToolbarTile == null;
				}
				if (num)
				{
					continue;
				}
				goto IL_00d2;
				IL_00d2:
				list.Add((i, j));
			}
		}
		if (list.Count == 0)
		{
			Log.Info("Module toolbar verified: every slot as intended");
			return;
		}
		Log.Warn($"Module toolbar: {list.Count} slot(s) not as intended ({string.Join(", ", list.Take(12).Select(((int P, int S) w) => $"{w.P + 1}/{(w.S + 1) % 10}"))}), writing them again");
		if (_verifyTries++ >= 3)
		{
			return;
		}
		foreach (var (num2, num3) in list)
		{
			Set(client, num2, num3, (_layout[num2, num3] == null) ? null : SafeClone(_layout[num2, num3]));
		}
		_verifyAt = SnapSystem.Frame + 90;
	}

	public static string CurrentPageText()
	{
		if (_backup == null || _pageNames == null)
		{
			return "";
		}
		try
		{
			PlayerToolbarStateSessionComponent playerToolbarStateSessionComponent = SnapSystem.Client?.TryGet<PlayerToolbarStateSessionComponent>();
			if (playerToolbarStateSessionComponent == null)
			{
				return "";
			}
#if SE2_40
			int toolbarIndexIndex = playerToolbarStateSessionComponent.Selection.ToolbarIndexIndex;
#else
			int toolbarIndexIndex = playerToolbarStateSessionComponent.Selection.Group;
#endif
			if (toolbarIndexIndex < 0 || toolbarIndexIndex >= _pageKinds.Length || _pageKinds[toolbarIndexIndex] == null)
			{
				return "";
			}
			StringBuilder stringBuilder = new StringBuilder($"   Toolbar {toolbarIndexIndex + 1}: {((_pageKinds[toolbarIndexIndex] == "Hull") ? "hull modules" : "attachments")}");
			for (int i = 0; i < _pageNames.GetLength(1); i++)
			{
				if (_pageNames[toolbarIndexIndex, i] != null)
				{
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 2, stringBuilder2);
					handler.AppendLiteral("   ");
					handler.AppendFormatted((i + 1) % 10);
					handler.AppendLiteral("  ");
					handler.AppendFormatted(_pageNames[toolbarIndexIndex, i]);
					stringBuilder2.Append(ref handler);
				}
			}
			return stringBuilder.ToString();
		}
		catch
		{
			return "";
		}
	}

	public static void RestoreToolbar()
	{
		if (_backup == null)
		{
			return;
		}
		Session client = SnapSystem.Client;
		PlayerToolbarStateSessionComponent playerToolbarStateSessionComponent = client?.TryGet<PlayerToolbarStateSessionComponent>();
		if (playerToolbarStateSessionComponent == null)
		{
			_backup = null;
			return;
		}
		ObservableCollection<ObservableCollection<ToolbarTile>> tiles = playerToolbarStateSessionComponent.Tiles;
		for (int i = 0; i < tiles.Count && i < _backup.Count; i++)
		{
			for (int j = 0; j < tiles[i].Count && j < _backup[i].Count; j++)
			{
				Set(client, i, j, (_backup[i][j] == null) ? null : SafeClone(_backup[i][j]));
			}
		}
		Log.Info("Toolbar restored");
		_backup = null;
		_pageNames = null;
		_layout = null;
	}

	private static void Set(Session session, int page, int slot, ToolbarTile tile)
	{
		ReleaseToServer<ToolbarTile> tile2 = session.Get<IObservableReplication>().Release(tile);
		PlayerToolbarServerSessionComponent.RequestSetTile(session, new ToolbarSelection(page, slot), tile2).Task.SkipWait();
	}

	private static ToolbarTile SafeClone(ToolbarTile t)
	{
		try
		{
			return t.DeepClone();
		}
		catch (Exception ex)
		{
			Log.Warn("Toolbar tile " + t.GetType().Name + " can't be copied: " + ex.Message);
			return null;
		}
	}

	public static void ClearReservations()
	{
		_reserved.Clear();
	}
}

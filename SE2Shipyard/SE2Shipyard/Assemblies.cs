using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class Assemblies
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		IncludeFields = true
	};

	private static readonly Dictionary<CubeGridComponent, GridAssembly> Bound = new Dictionary<CubeGridComponent, GridAssembly>();

	private static readonly Dictionary<CubeGridComponent, ulong> Checked = new Dictionary<CubeGridComponent, ulong>();

	private static List<GridAssembly> _records = new List<GridAssembly>();

	private static string _file;

	private static bool _dirty;

	private static ulong _dirtyFrame;

	private static readonly Dictionary<CubeGridComponent, (ulong Frame, string Design)> DesignCache = new Dictionary<CubeGridComponent, (ulong, string)>();

	private static readonly Dictionary<string, int> NoMatchLogged = new Dictionary<string, int>();

	public static void Load(string worldDir)
	{
		Bound.Clear();
		Checked.Clear();
		_records = new List<GridAssembly>();
		_file = Path.Combine(worldDir, "assemblies.json");
		try
		{
			if (File.Exists(_file))
			{
				_records = JsonSerializer.Deserialize<List<GridAssembly>>(File.ReadAllText(_file), Json) ?? new List<GridAssembly>();
			}
		}
		catch (Exception e)
		{
			Log.Error("Reading " + _file, e);
		}
		Log.Info($"Assemblies: {_records.Count} saved in {_file}");
	}

	public static GridAssembly Of(CubeGridComponent grid, bool create)
	{
		if (grid == null)
		{
			return null;
		}
		if (Bound.TryGetValue(grid, out var value))
		{
			return value;
		}
		if (!Checked.TryGetValue(grid, out var value2) || SnapSystem.Frame - value2 > 600)
		{
			Checked[grid] = SnapSystem.Frame;
			value = TryBind(grid);
			if (value != null)
			{
				Bound[grid] = value;
				return value;
			}
		}
		if (!create)
		{
			return null;
		}
		string grid2 = SnapMath.GridName(grid);
		value = new GridAssembly
		{
			Grid = grid2,
			CoreDesign = FittingDesign(grid)
		};
		_records.Add(value);
		Bound[grid] = value;
		return value;
	}

	public static string CoreDesign(CubeGridComponent grid)
	{
		GridAssembly gridAssembly = Of(grid, create: false);
		if (gridAssembly != null)
		{
			return gridAssembly.CoreDesign;
		}
		return FittingDesign(grid);
	}

	public static void ForgetDesignCache()
	{
		DesignCache.Clear();
	}

	public static string FittingDesign(CubeGridComponent grid)
	{
		if (grid == null)
		{
			return null;
		}
		if (DesignCache.TryGetValue(grid, out (ulong, string) value) && SnapSystem.Frame - value.Item1 < 120)
		{
			return value.Item2;
		}
		if (DesignCache.Count > 128)
		{
			DesignCache.Clear();
		}
		string text = Store.FindFittingDesign(SnapMath.GridName(grid), CoreBlockMins(grid), (V3 cell) => SnapSystem.HasBlock(grid, cell));
		DesignCache[grid] = (SnapSystem.Frame, text);
		return text;
	}

	public static HashSet<V3> CoreBlockMins(CubeGridComponent grid)
	{
		HashSet<Vector3I> skip = new HashSet<Vector3I>();
		GridAssembly gridAssembly = (Bound.TryGetValue(grid, out var value) ? value : null);
		if (gridAssembly != null)
		{
			foreach (ModuleInstance module in gridAssembly.Modules)
			{
				foreach (int[] blockMin in module.BlockMins)
				{
					skip.Add(new Vector3I(blockMin[0], blockMin[1], blockMin[2]));
				}
			}
		}
		HashSet<V3> set = new HashSet<V3>();
		grid.VisitAllBlocksWithComponent((CubeBlockComponent x) =>
		{
			if (!x.Generated && !skip.Contains(x.AABB.Min))
			{
				set.Add(SnapMath.ToV3(x.AABB.Min));
			}
		}, includeSubgrids: false);
		return set;
	}

	public static void SetCoreDesign(CubeGridComponent grid, string name)
	{
		DesignCache[grid] = (SnapSystem.Frame, name);
		GridAssembly gridAssembly = Of(grid, create: false);
		if (gridAssembly != null)
		{
			gridAssembly.CoreDesign = name;
			MarkDirty();
		}
	}

	public static void CloneFor(CubeGridComponent original, CubeGridComponent copy)
	{
		GridAssembly gridAssembly = Of(original, create: false);
		if (gridAssembly != null && copy != null)
		{
			GridAssembly gridAssembly2 = JsonSerializer.Deserialize<GridAssembly>(JsonSerializer.Serialize(gridAssembly, Json), Json);
			gridAssembly2.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
			_records.Add(gridAssembly2);
			Bound[copy] = gridAssembly2;
			Checked[copy] = SnapSystem.Frame;
			MarkDirty();
			Log.Info($"Assembly {gridAssembly.Id} copied as {gridAssembly2.Id} for the shipyard copy ({gridAssembly2.Modules.Count} modules)");
		}
	}

	public static void BindCopy(CubeGridComponent grid, GridAssembly a)
	{
		if (grid != null && a != null)
		{
			GridAssembly gridAssembly = Designs.CopyOf(a);
			gridAssembly.Grid = SnapMath.GridName(grid) ?? gridAssembly.Grid;
			_records.Add(gridAssembly);
			Bound[grid] = gridAssembly;
			Checked[grid] = SnapSystem.Frame;
			MarkDirty();
			Log.Info($"Assembly {gridAssembly.Id} ({gridAssembly.Modules.Count} modules) bound to the loaded design");
		}
	}

	public static void Forget(CubeGridComponent grid)
	{
		if (grid != null && Bound.TryGetValue(grid, out var value))
		{
			Bound.Remove(grid);
			_records.Remove(value);
			MarkDirty();
		}
	}

	private static GridAssembly TryBind(CubeGridComponent grid)
	{
		string text = SnapMath.GridName(grid);
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		HashSet<GridAssembly> hashSet = new HashSet<GridAssembly>(Bound.Values);
		foreach (GridAssembly record in _records)
		{
			if (hashSet.Contains(record) || !string.Equals(record.Grid, text, StringComparison.Ordinal) || record.Modules.Count == 0)
			{
				continue;
			}
			int num = 0;
			int num2 = 0;
			foreach (ModuleInstance module in record.Modules)
			{
				foreach (int[] blockMin in module.BlockMins)
				{
					num++;
					if (HasBlockAt(grid, new Vector3I(blockMin[0], blockMin[1], blockMin[2])))
					{
						num2++;
					}
				}
			}
			if (num > 0 && (double)num2 >= (double)num * 0.7)
			{
				Log.Info($"Assembly {record.Id} bound to grid '{text}' ({record.Modules.Count} modules, {num2}/{num} blocks present)");
				return record;
			}
			NoMatchLogged.TryGetValue(record.Id, out var value);
			if (value < 3)
			{
				NoMatchLogged[record.Id] = value + 1;
				Log.Info($"Assembly {record.Id} named '{text}' doesn't match this grid ({num2}/{num} module blocks present)");
			}
		}
		return null;
	}

	private static bool HasBlockAt(CubeGridComponent grid, Vector3I min)
	{
		CubeBlockComponent cubeBlockComponent = SnapSystem.BlockAt(grid, SnapMath.ToV3(min));
		if (cubeBlockComponent == null)
		{
			return false;
		}
		return cubeBlockComponent.AABB.Min == min;
	}

	public static void MarkDirty()
	{
		_dirty = true;
		_dirtyFrame = SnapSystem.Frame;
	}

	public static void Update()
	{
		if (SnapSystem.Frame % 120 == 0L)
		{
			foreach (CubeGridComponent item in Bound.Keys.Where((CubeGridComponent cubeGridComponent2) => cubeGridComponent2.GridClosing).ToList())
			{
				Bound.Remove(item);
				Checked.Remove(item);
			}
		}
		if (!_dirty || SnapSystem.Frame - _dirtyFrame < 30 || _file == null)
		{
			return;
		}
		_dirty = false;
		try
		{
			foreach (var (g, gridAssembly2) in Bound)
			{
				string text = SnapMath.GridName(g);
				if (!string.IsNullOrEmpty(text))
				{
					gridAssembly2.Grid = text;
				}
			}
			List<GridAssembly> list = _records.Where((GridAssembly r) => r.Modules.Count > 0 || r.Ports.Count > 0 || r.Mated.Count > 0).ToList();
			foreach (GridAssembly item2 in list)
			{
				item2.Saved = DateTime.Now;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(_file));
			File.WriteAllText(_file, JsonSerializer.Serialize(list, Json));
		}
		catch (Exception e)
		{
			Log.Error("Saving assemblies", e);
		}
	}

	public static void Prune(CubeGridComponent grid, GridAssembly a)
	{
		if (a == null || a.Modules.Count == 0)
		{
			return;
		}
		List<string> gone = (from m in a.Modules
			where (DateTime.Now - m.Placed).TotalSeconds > 15.0 && m.BlockMins.All((int[] k) => !HasBlockAt(grid, new Vector3I(k[0], k[1], k[2])))
			select m.Id).ToList();
		if (gone.Count != 0)
		{
			a.Modules.RemoveAll((ModuleInstance m) => gone.Contains(m.Id));
			a.Ports.RemoveAll((PortDto p) => p.Module != null && gone.Contains(p.Module));
			MarkDirty();
			Log.Info($"Forgot {gone.Count} module(s) of '{a.Grid}' whose blocks are gone");
		}
	}
}

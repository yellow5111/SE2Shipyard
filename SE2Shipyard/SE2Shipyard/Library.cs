using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.GameSystems.Blueprints;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;

namespace SE2Shipyard;

internal static class Library
{
	private const string Info = ".container-info";

	private const string Grid = "grid.json.vrb";

	private static HashSet<string> _names;

	private static bool _installed;

	private static readonly HashSet<string> Checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly Queue<(CubeGridComponent Grid, string Name)> Pending = new Queue<(CubeGridComponent, string)>();

	private static bool _working;

	private static int _added;

	private const string Manifest = "library.json";

	private static readonly HashSet<string> Captured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public static string Dir => Path.Combine(Log.Dir ?? ".", "ModuleLibrary");

	public static int Count
	{
		get
		{
			if (_names == null)
			{
				Rescan();
			}
			return _names.Count;
		}
	}

	public static bool IsModuleName(string n)
	{
		n = (n ?? "").TrimStart();
		if (!n.StartsWith("Hull", StringComparison.OrdinalIgnoreCase))
		{
			return n.StartsWith("Attach", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool Has(string id)
	{
		if (_names == null)
		{
			Rescan();
		}
		if (id != null)
		{
			return _names.Contains(id);
		}
		return false;
	}

	private static void Rescan()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			if (Directory.Exists(Dir))
			{
				string[] directories = Directory.GetDirectories(Dir);
				foreach (string text in directories)
				{
					if (File.Exists(Path.Combine(text, "grid.json.vrb")))
					{
						hashSet.Add(Path.GetFileName(text));
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Module library: " + ex.Message);
		}
		_names = hashSet;
	}

	public static string GameDir()
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		string[] array = new string[3]
		{
			BlueprintLink.Root,
			Path.Combine(folderPath, "SpaceEngineers2", "AppData", "Blueprints"),
			Path.Combine(folderPath, "SpaceEngineers2", "Blueprints")
		};
		foreach (string text in array)
		{
			if (!string.IsNullOrEmpty(text) && Directory.Exists(text))
			{
				return text;
			}
		}
		return null;
	}

	public static bool Install(bool force = false)
	{
		if (_installed && !force)
		{
			return false;
		}
		_installed = true;
		Rescan();
		string text = GameDir();
		if (text == null)
		{
			Log.Warn("Module library: the game's blueprint folder wasn't found; library modules can't be installed");
			return false;
		}
		int num = 0;
		foreach (string name in _names)
		{
			try
			{
				string text2 = Path.Combine(Dir, name);
				string text3 = Path.Combine(text, name);
				if (!Directory.Exists(text3) || !SameFile(Path.Combine(text2, "grid.json.vrb"), Path.Combine(text3, "grid.json.vrb")) || !SameFile(Path.Combine(text2, "snaps.json"), Path.Combine(text3, "snaps.json")))
				{
					CopyDir(text2, text3);
					num++;
					Log.Info("Module library: installed '" + name + "' into the game's blueprints");
				}
			}
			catch (Exception ex)
			{
				Log.Warn("Module library: installing '" + name + "': " + ex.Message);
			}
		}
		Log.Info($"Module library: {_names.Count} modules in {Dir}" + ((num > 0) ? $", {num} installed" : ", all installed"));
		return num > 0;
	}

	private static bool SameFile(string a, string b)
	{
		try
		{
			if (!File.Exists(a) || !File.Exists(b))
			{
				return !File.Exists(a) && !File.Exists(b);
			}
			FileInfo fileInfo = new FileInfo(a);
			FileInfo fileInfo2 = new FileInfo(b);
			return fileInfo.Length == fileInfo2.Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
		}
		catch
		{
			return false;
		}
	}

	private static void CopyDir(string src, string dst)
	{
		Directory.CreateDirectory(dst);
		string[] files = Directory.GetFiles(src);
		foreach (string text in files)
		{
			File.Copy(text, Path.Combine(dst, Path.GetFileName(text)), overwrite: true);
		}
		files = Directory.GetDirectories(src);
		foreach (string text2 in files)
		{
			CopyDir(text2, Path.Combine(dst, Path.GetFileName(text2)));
		}
	}

	public static void Offer(IEnumerable<(string Name, CubeGridComponent Grid, bool Pristine, string Design)> grids)
	{
		if (Shipyard.Active)
		{
			return;
		}
		foreach (var (text, cubeGridComponent, flag, text2) in grids)
		{
			if (!IsModuleName(text) || cubeGridComponent == null || cubeGridComponent.GridClosing)
			{
				continue;
			}
			Seen.Add(Store.Safe(text));
			if (!flag || Checked.Contains(text))
			{
				continue;
			}
			Checked.Add(text);
			if (text2 != null && !string.Equals(text2, text, StringComparison.OrdinalIgnoreCase))
			{
				List<Port> list = Store.Design(text);
				if (list == null || list.Count == 0)
				{
					List<Port> list2 = Store.Design(text2);
					if (list2 != null && list2.Count > 0)
					{
						Store.SaveDesign(text, list2.Select((Port p) => p.Clone()).ToList(), Assemblies.CoreBlockMins(cubeGridComponent));
						Assemblies.SetCoreDesign(cubeGridComponent, text);
						Log.Info($"Module library: grid '{text}' had the snap points of '{text2}': saved them under its own name");
					}
				}
			}
			Pending.Enqueue((cubeGridComponent, text));
		}
		if (!_working && Pending.Count > 0)
		{
			Next();
		}
	}

	private static void Next()
	{
		if (Pending.Count == 0)
		{
			_working = false;
			return;
		}
		_working = true;
		var (g, name) = Pending.Dequeue();
		CheckAsync(g, name);
	}

	private static async Task CheckAsync(CubeGridComponent g, string name)
	{
		bool changed = false;
		try
		{
			if (g.GridClosing)
			{
				return;
			}
			EntityBundle bundle = (await BlueprintHelpers.SerializeGrid(g, null)).Value;
			if (bundle == null)
			{
				Log.Warn("Module library: couldn't copy '" + name + "'");
				return;
			}
			int blocks = BlueprintHelpers.CountBlocks(bundle).Blocks;
			List<Port> ports = Store.Design(name);
			if (ports == null || ports.Count == 0)
			{
				return;
			}
			string folder = Path.Combine(Dir, Store.Safe(name));
			int num = LibraryBlockCount(folder);
			bool flag = File.Exists(Path.Combine(folder, "library.json"));
			if ((num == blocks) & flag)
			{
				string text = Path.Combine(folder, "snaps.json");
				string contents = Store.DesignJson(name, ports);
				if (!SamePorts(text, ports))
				{
					File.WriteAllText(text, contents);
					changed = true;
					Log.Info("Module library: '" + name + "' snap points updated");
				}
				return;
			}
			Log.Info($"Module library: capturing '{name}' ({blocks} blocks; library had {((num < 0) ? "none" : (flag ? num.ToString() : "an older copy"))})");
			if (_added == 0)
			{
				SnapSystem.Notify("Module library", "Saving this world's module grids to the shipyard library...", 3.0);
			}
			IBlueprints blueprints = SnapSystem.Client?.TryGet<IBlueprints>();
			if (blueprints == null)
			{
				return;
			}
			BlueprintWriter writer = await blueprints.CreateAsync(name);
			writer.UserInfo.DisplayName = name;
			await writer.UpdateGridData(new BlueprintEntityBundle(bundle));
			await writer.CommitAsync();
			string text2 = BlueprintLink.AbsolutePath(await writer.Blueprint.Container.GetLocalFileSystemAsync());
			if (string.IsNullOrEmpty(text2) || !Directory.Exists(text2))
			{
				Log.Warn("Module library: blueprint folder of '" + name + "' not found");
				return;
			}
			File.WriteAllText(Path.Combine(text2, "snaps.json"), Store.DesignJson(name, ports));
			if (Directory.Exists(folder))
			{
				string[] files = Directory.GetFiles(folder);
				for (int i = 0; i < files.Length; i++)
				{
					File.Delete(files[i]);
				}
			}
			CopyDir(text2, folder);
			File.WriteAllText(Path.Combine(folder, "library.json"), JsonSerializer.Serialize(new
			{
				Name = name,
				Kind = Builder.KindOfName(name),
				Blocks = blocks,
				World = Store.World,
				Captured = DateTime.Now
			}, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			Captured.Add(Store.Safe(name));
			changed = true;
			_added++;
			Log.Info("Module library: '" + name + "' saved to " + folder);
			if (!string.Equals(Path.GetFileName(text2.TrimEnd(new char[2] { '\\', '/' })), Store.Safe(name), StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					await writer.DeleteAsync();
				}
				catch (Exception ex)
				{
					Log.Warn("Module library: removing the temporary blueprint of '" + name + "': " + ex.Message);
				}
			}
		}
		catch (Exception e)
		{
			Log.Error("Module library: capturing '" + name + "'", e);
		}
		finally
		{
			Builder.Post(() =>
			{
				if (changed)
				{
					Install(force: true);
					Builder.RefreshCatalogNow(force: true);
				}
				if (Pending.Count == 0 && Seen.Count > 0)
				{
					PurgeOld();
				}
				if (Pending.Count == 0 && _added > 0)
				{
					SnapSystem.Notify("Modules unlocked", $"{_added} module{((_added == 1) ? "" : "s")} added to the shipyard library. They're available in every world now.", 5.0);
					_added = 0;
				}
				Next();
			});
		}
	}

	private static void PurgeOld()
	{
		try
		{
			if (!Directory.Exists(Dir))
			{
				return;
			}
			int num = 0;
			string[] directories = Directory.GetDirectories(Dir);
			foreach (string text in directories)
			{
				string fileName = Path.GetFileName(text);
				if (Seen.Contains(fileName) || Captured.Contains(fileName))
				{
					continue;
				}
				string text2 = ManifestWorld(text);
				if (text2 == null || string.Equals(text2, Store.World, StringComparison.OrdinalIgnoreCase))
				{
					string[] files = Directory.GetFiles(text, "*", SearchOption.AllDirectories);
					for (int j = 0; j < files.Length; j++)
					{
						File.Delete(files[j]);
					}
					Directory.Delete(text, recursive: true);
					num++;
					Log.Info("Module library: removed '" + fileName + "' (no module grid of that name in this world)");
				}
			}
			if (num > 0)
			{
				Rescan();
				Builder.RefreshCatalogNow(force: true);
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Module library cleanup: " + ex.Message);
		}
	}

	private static string ManifestWorld(string folder)
	{
		try
		{
			string path = Path.Combine(folder, "library.json");
			if (!File.Exists(path))
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
			JsonElement value;
			return jsonDocument.RootElement.TryGetProperty("World", out value) ? value.GetString() : null;
		}
		catch
		{
			return null;
		}
	}

	private static int LibraryBlockCount(string folder)
	{
		try
		{
			string path = Path.Combine(folder, ".container-info");
			if (!File.Exists(path) || !File.Exists(Path.Combine(folder, "grid.json.vrb")))
			{
				return -1;
			}
			string path2 = Path.Combine(folder, "library.json");
			if (File.Exists(path2))
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path2));
				if (jsonDocument.RootElement.TryGetProperty("Blocks", out var value))
				{
					return value.GetInt32();
				}
			}
			using JsonDocument jsonDocument2 = JsonDocument.Parse(File.ReadAllText(path));
			return jsonDocument2.RootElement.GetProperty("$Value").GetProperty("Meta").GetProperty("BlockCount")
				.GetInt32();
		}
		catch
		{
			return -1;
		}
	}

	private static bool SamePorts(string snapsFile, List<Port> ports)
	{
		List<Port> list = Store.TryReadDesign(snapsFile);
		if (list == null || list.Count != ports.Count)
		{
			return false;
		}
		List<string> first = (from k in list.Select(K)
			orderby k
			select k).ToList();
		List<string> second = (from k in ports.Select(K)
			orderby k
			select k).ToList();
		return first.SequenceEqual(second);
		static string K(Port p)
		{
			return $"{p.Key}|{p.Kind}|{p.Size}|{p.Up}";
		}
	}
}

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Threading;

namespace SE2Shipyard;

internal static class BlueprintLink
{
	private sealed class Pending
	{
		public string GridName;

		public List<Port> Ports;
	}

	public const string FileName = "snaps.json";

	private static Pending _captured;

	private static readonly ConditionalWeakTable<BlueprintWriter, Pending> ByWriter = new ConditionalWeakTable<BlueprintWriter, Pending>();

	private static readonly ConcurrentDictionary<string, string> KnownDirs = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static string _root;

	public static string Root => _root;

	public static void OnCapture(CubeGridComponent grid)
	{
		string text = SnapMath.GridName(grid);
		List<Port> list = (from x in SnapSystem.PortsOf(grid)
			where !x.Mated
			select x).Select(((Port Port, bool Mated, bool Design) x) =>
		{
			Port port = x.Port.Clone();
			port.Module = null;
			return port;
		}).ToList();
		_captured = ((list.Count > 0) ? new Pending
		{
			GridName = text,
			Ports = list
		} : null);
		Log.Info($"Blueprint capture of '{text}': {list.Count} free snap points");
	}

	public static void OnUpdateGridData(BlueprintWriter writer)
	{
		Pending captured = _captured;
		_captured = null;
		ByWriter.Remove(writer);
		if (captured != null)
		{
			ByWriter.Add(writer, captured);
		}
	}

	public static void OnCommit(BlueprintWriter writer, Keen.VRage.Library.Threading.Task commit)
	{
		if (ByWriter.TryGetValue(writer, out var value))
		{
			WriteAfterCommit(writer, value, commit);
		}
	}

	private static async System.Threading.Tasks.Task WriteAfterCommit(BlueprintWriter writer, Pending p, Keen.VRage.Library.Threading.Task commit)
	{
		_ = 1;
		try
		{
			await commit;
			Blueprint bp = writer.Blueprint;
			string text = AbsolutePath(await bp.Container.GetLocalFileSystemAsync());
			string text2 = bp.Id.ToString();
			if (string.IsNullOrEmpty(text) || !Directory.Exists(text))
			{
				Log.Warn($"Blueprint '{text2}': folder not found ('{text}'), snap points kept in the plugin library only");
				text = null;
			}
			string contents = Store.DesignJson(p.GridName, p.Ports, Store.World);
			if (text != null)
			{
				File.WriteAllText(Path.Combine(text, "snaps.json"), contents);
				KnownDirs[text2] = text;
				_root = Path.GetDirectoryName(text.TrimEnd(new char[2] { '\\', '/' }));
				Log.Info($"Blueprint '{text2}': wrote {p.Ports.Count} snap points to {Path.Combine(text, "snaps.json")}");
			}
			string text3 = Path.Combine(Log.DataDir, "SnapBlueprints");
			Directory.CreateDirectory(text3);
			File.WriteAllText(Path.Combine(text3, Store.Safe(text2) + ".json"), contents);
			SnapSystem.Notify("Blueprint snap points saved", $"{text2}: {p.Ports.Count} snap points", 3.0);
		}
		catch (Exception e)
		{
			Log.Error("Writing blueprint snap points", e);
		}
	}

	public static string AbsolutePath(object fs)
	{
		Type type = typeof(IFileSystem).Assembly.GetType("Keen.VRage.Library.Filesystem.IAbsolutePathResolver");
		MethodInfo methodInfo = type?.GetMethod("GetAbsolutePath");
		if (methodInfo == null || fs == null || !type.IsInstanceOfType(fs))
		{
			return null;
		}
		return methodInfo.Invoke(fs, new object[1] { "" }) as string;
	}

	public static List<Port> ReadBlueprintPorts(string name, out string path, bool quiet = false)
	{
		path = null;
		List<string> list = new List<string>();
		if (KnownDirs.TryGetValue(name, out var value))
		{
			list.Add(Path.Combine(value, "snaps.json"));
		}
		if (_root != null)
		{
			list.Add(Path.Combine(_root, name, "snaps.json"));
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		_003C_003Ey__InlineArray5<string> buffer = default;
		buffer[0] = folderPath;
		buffer[1] = "SpaceEngineers2";
		buffer[2] = "Blueprints";
		buffer[3] = name;
		buffer[4] = "snaps.json";
		list.Add(Path.Combine(buffer));
		_003C_003Ey__InlineArray6<string> buffer2 = default;
		buffer2[0] = folderPath;
		buffer2[1] = "SpaceEngineers2";
		buffer2[2] = "AppData";
		buffer2[3] = "Blueprints";
		buffer2[4] = name;
		buffer2[5] = "snaps.json";
		list.Add(Path.Combine(buffer2));
		list.Add(Path.Combine(Log.DataDir, "SnapBlueprints", Store.Safe(name) + ".json"));
		list.Add(Path.Combine(Library.Dir, name, "snaps.json"));
		foreach (string item in list)
		{
			List<Port> list2 = Store.TryReadDesign(item);
			if (list2 != null)
			{
				path = item;
				return list2;
			}
		}
		if (!quiet)
		{
			Log.Info($"Blueprint '{name}': no {"snaps.json"} (looked in {string.Join("; ", list)})");
		}
		return null;
	}

	public static string Screenshot(string id)
	{
		try
		{
			List<string> list = new List<string>();
			if (KnownDirs.TryGetValue(id, out var value))
			{
				list.Add(value);
			}
			if (_root != null)
			{
				list.Add(Path.Combine(_root, id));
			}
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			_003C_003Ey__InlineArray5<string> buffer = default;
			buffer[0] = folderPath;
			buffer[1] = "SpaceEngineers2";
			buffer[2] = "AppData";
			buffer[3] = "Blueprints";
			buffer[4] = id;
			list.Add(Path.Combine(buffer));
			list.Add(Path.Combine(folderPath, "SpaceEngineers2", "Blueprints", id));
			list.Add(Path.Combine(Library.Dir, id));
			foreach (string item in list)
			{
				string path = Path.Combine(item, "screenshots");
				if (Directory.Exists(path))
				{
					List<string> list2 = (from f in Directory.GetFiles(path)
						where f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
						select f).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList();
					if (list2.Count > 0)
					{
						return list2[list2.Count - 1];
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}
}

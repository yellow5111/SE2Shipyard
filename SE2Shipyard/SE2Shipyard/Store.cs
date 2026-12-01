using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SE2Shipyard;

internal static class Store
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		IncludeFields = true
	};

	private static readonly Dictionary<string, List<Port>> Designs = new Dictionary<string, List<Port>>(StringComparer.OrdinalIgnoreCase);

	private static string _world = "default";

	private static readonly Dictionary<string, (string World, HashSet<V3> Blocks)> Meta = new Dictionary<string, (string, HashSet<V3>)>(StringComparer.OrdinalIgnoreCase);

	private static List<string> _designNames;

	public static string World => _world;

	public static string DesignDir => Path.Combine(Log.DataDir, "SnapDesigns");

	public static string AssemblyDir => Path.Combine(Log.DataDir, "SnapAssemblies", _world);

	public static void SetWorld(string worldId)
	{
		_world = (string.IsNullOrWhiteSpace(worldId) ? "default" : Safe(worldId));
		Log.Info("Assembly folder: " + AssemblyDir);
	}

	public static string Safe(string name)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string text = new string((name ?? "unnamed").Select((char c) => (!bad.Contains(c)) ? c : '_').ToArray()).Trim();
		if (text.Length != 0)
		{
			return text;
		}
		return "unnamed";
	}

	public static List<Port> Design(string gridName)
	{
		if (string.IsNullOrEmpty(gridName))
		{
			return null;
		}
		if (Designs.TryGetValue(gridName, out var value))
		{
			return value;
		}
		value = TryReadDesign(Path.Combine(DesignDir, Safe(gridName) + ".json"));
		Designs[gridName] = value;
		if (value != null)
		{
			Log.Info($"Loaded design '{gridName}' ({value.Count} snap points)");
		}
		return value;
	}

	public static List<Port> TryReadDesign(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<DesignFile>(File.ReadAllText(path), Json)?.Ports?.Select((PortDto p) => p.ToPort()).ToList() ?? new List<Port>();
		}
		catch (Exception e)
		{
			Log.Error("Reading design " + path, e);
			return null;
		}
	}

	public static string DesignJson(string name, List<Port> ports, string world = null, IEnumerable<V3> blocks = null)
	{
		return JsonSerializer.Serialize(new DesignFile
		{
			Name = name,
			Saved = DateTime.Now,
			World = (world ?? DesignWorld(name) ?? _world),
			Blocks = blocks?.Select((V3 b) => b.ToArray()).ToList(),
			Ports = ports.Select(PortDto.From).ToList()
		}, Json);
	}

	public static (string World, HashSet<V3> Blocks) DesignMeta(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return (World: null, Blocks: null);
		}
		if (Meta.TryGetValue(name, out (string, HashSet<V3>) value))
		{
			return value;
		}
		value = (null, null);
		try
		{
			string path = Path.Combine(DesignDir, Safe(name) + ".json");
			if (File.Exists(path))
			{
				DesignFile designFile = JsonSerializer.Deserialize<DesignFile>(File.ReadAllText(path), Json);
				value = (designFile?.World, (designFile?.Blocks == null) ? null : new HashSet<V3>(designFile.Blocks.Select(V3.From)));
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Reading design meta '" + name + "': " + ex.Message);
		}
		Meta[name] = value;
		return value;
	}

	public static string DesignWorld(string name)
	{
		return DesignMeta(name).World;
	}

	public static string FileWorld(string path)
	{
		try
		{
			return (path == null || !File.Exists(path)) ? null : JsonSerializer.Deserialize<DesignFile>(File.ReadAllText(path), Json)?.World;
		}
		catch
		{
			return null;
		}
	}

	public static void TagWorld(string path)
	{
		try
		{
			if (_world != null && path != null && File.Exists(path))
			{
				DesignFile designFile = JsonSerializer.Deserialize<DesignFile>(File.ReadAllText(path), Json);
				if (designFile != null && designFile.World == null)
				{
					designFile.World = _world;
					File.WriteAllText(path, JsonSerializer.Serialize(designFile, Json));
					Log.Info($"Tagged {Path.GetFileName(Path.GetDirectoryName(path))}/{Path.GetFileName(path)} with world {_world}");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Tagging '" + path + "': " + ex.Message);
		}
	}

	public static void SaveDesign(string gridName, List<Port> ports, IEnumerable<V3> blocks = null)
	{
		try
		{
			Designs[gridName] = ports;
			IEnumerable<V3> blocks2 = blocks ?? DesignMeta(gridName).Blocks;
			string world = DesignWorld(gridName) ?? _world;
			Meta.Remove(gridName);
			_designNames = null;
			Assemblies.ForgetDesignCache();
			Directory.CreateDirectory(DesignDir);
			string path = Path.Combine(DesignDir, Safe(gridName) + ".json");
			if (ports.Count == 0)
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				Designs[gridName] = null;
			}
			else
			{
				File.WriteAllText(path, DesignJson(gridName, ports, world, blocks2));
			}
		}
		catch (Exception e)
		{
			Log.Error("Saving design " + gridName, e);
		}
	}

	public static List<string> DesignNames()
	{
		if (_designNames != null)
		{
			return _designNames;
		}
		List<string> list = new List<string>();
		try
		{
			if (Directory.Exists(DesignDir))
			{
				string[] files = Directory.GetFiles(DesignDir, "*.json");
				foreach (string path in files)
				{
					try
					{
						DesignFile designFile = JsonSerializer.Deserialize<DesignFile>(File.ReadAllText(path), Json);
						if (!string.IsNullOrEmpty(designFile?.Name))
						{
							list.Add(designFile.Name);
						}
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Listing designs: " + ex.Message);
		}
		return _designNames = list;
	}

	public static string FindFittingDesign(string gridName, HashSet<V3> blockMins, Func<V3, bool> hasBlockAt)
	{
		string result = null;
		double num = 0.0;
		foreach (string item2 in DesignNames())
		{
			List<Port> list = Design(item2);
			if (list == null || list.Count == 0)
			{
				continue;
			}
			HashSet<V3> item = DesignMeta(item2).Blocks;
			bool flag = !string.IsNullOrEmpty(gridName) && SameFamily(item2, gridName);
			double num4;
			if (item != null && item.Count > 0 && blockMins != null && blockMins.Count > 0)
			{
				int num2 = 0;
				foreach (V3 item3 in item)
				{
					if (blockMins.Contains(item3))
					{
						num2++;
					}
				}
				double num3 = (double)num2 / (double)(item.Count + blockMins.Count - num2);
				if (num3 < 0.8)
				{
					continue;
				}
				num4 = 1.0 + num3 + (flag ? 0.001 : 0.0);
			}
			else
			{
				if (!flag || hasBlockAt == null)
				{
					continue;
				}
				double num5 = (double)list.Count((Port p) => hasBlockAt((p.Pos - p.Normal).Half)) / (double)list.Count;
				bool flag2 = string.Equals(item2, gridName, StringComparison.OrdinalIgnoreCase);
				if (num5 < (flag2 ? 0.75 : 1.0))
				{
					continue;
				}
				num4 = num5 * 0.9 + (flag2 ? 0.05 : 0.0);
			}
			if (num4 > num)
			{
				num = num4;
				result = item2;
			}
		}
		return result;
	}

	private static bool SameFamily(string design, string gridName)
	{
		if (string.Equals(design, gridName, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (!design.StartsWith(gridName + " ", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		int result;
		return int.TryParse(design.Substring(gridName.Length + 1), out result);
	}

	public static string UniqueDesignName(string gridName)
	{
		HashSet<string> hashSet = new HashSet<string>(DesignNames(), StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(gridName))
		{
			return gridName;
		}
		int num = 2;
		while (hashSet.Contains($"{gridName} {num}"))
		{
			num++;
		}
		return $"{gridName} {num}";
	}

	public static void ForgetCache()
	{
		_designNames = null;
		Meta.Clear();
		Designs.Clear();
	}
}

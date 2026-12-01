using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SE2Shipyard;

internal static class Designs
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		IncludeFields = true
	};

	public static string Dir => Path.Combine(Log.Dir ?? ".", "ShipDesigns");

	public static void Save(ShipDesign d)
	{
		try
		{
			Directory.CreateDirectory(Dir);
			File.WriteAllText(Path.Combine(Dir, Store.Safe(d.BlueprintId) + ".json"), JsonSerializer.Serialize(d, Json));
			Log.Info($"Ship design '{d.Name}' saved (blueprint '{d.BlueprintId}', {d.Modules} modules)");
		}
		catch (Exception ex)
		{
			Log.Warn("Saving ship design: " + ex.Message);
		}
	}

	public static List<ShipDesign> All()
	{
		List<ShipDesign> list = new List<ShipDesign>();
		try
		{
			if (Directory.Exists(Dir))
			{
				string[] files = Directory.GetFiles(Dir, "*.json");
				foreach (string path in files)
				{
					try
					{
						ShipDesign shipDesign = JsonSerializer.Deserialize<ShipDesign>(File.ReadAllText(path), Json);
						if (shipDesign != null && shipDesign.BlueprintId != null && shipDesign.Assembly != null)
						{
							list.Add(shipDesign);
						}
					}
					catch (Exception ex)
					{
						Log.Warn("Ship design " + Path.GetFileName(path) + ": " + ex.Message);
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Log.Warn("Ship designs: " + ex2.Message);
		}
		return list.OrderByDescending((ShipDesign d) => d.Saved).ToList();
	}

	public static GridAssembly CopyOf(GridAssembly a)
	{
		GridAssembly? gridAssembly = JsonSerializer.Deserialize<GridAssembly>(JsonSerializer.Serialize(a, Json), Json);
		gridAssembly.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
		return gridAssembly;
	}
}

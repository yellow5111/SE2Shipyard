using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Keen.Game2.Simulation.GameSystems.Movement;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Atmosphere;
using Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Movement;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.GameSystems.Gravity;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.Sessions;
using Keen.VRage.Voxels.Components;

namespace SE2Shipyard;

internal static class Worlds
{
	private static readonly object Lock = new object();

	private static Dictionary<string, ThrustClassData> _classes;

	private static Dictionary<string, WorldBody> _known;

	private static string _knownWorld;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		IncludeFields = true,
		WriteIndented = true
	};

	private static string File => Path.Combine(Store.AssemblyDir, "planets.json");

	public static IReadOnlyList<WorldBody> Bodies
	{
		get
		{
			lock (Lock)
			{
				Load();
				return (from x in _known.Values
					orderby x.Moon, x.Gravity descending
					select x).ToList();
			}
		}
	}

	public static void Forget()
	{
	}

	private static void Load()
	{
		if (_known != null && _knownWorld == Store.World)
		{
			return;
		}
		_knownWorld = Store.World;
		_known = new Dictionary<string, WorldBody>();
		try
		{
			if (!System.IO.File.Exists(File))
			{
				return;
			}
			foreach (WorldBody item in JsonSerializer.Deserialize<List<WorldBody>>(System.IO.File.ReadAllText(File), Json) ?? new List<WorldBody>())
			{
				if (item != null && item.Name != null)
				{
					_known[item.Name] = item;
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Planets file: " + ex.Message);
		}
	}

	public static void Refresh()
	{
		ServerBridge.Post(Scan);
	}

	public static string ClassLabel(string cls)
	{
		if (string.IsNullOrEmpty(cls))
		{
			return "Thruster";
		}
		string text = cls.ToLowerInvariant();
		if (text.Contains("ion"))
		{
			return "Ion";
		}
		if (text.Contains("atmo"))
		{
			return "Atmospheric";
		}
		if (text.Contains("hydro"))
		{
			return "Hydrogen";
		}
		return cls;
	}

	public static double ThrustEfficiency(string cls, float density)
	{
		if (cls == null)
		{
			return 1.0;
		}
		try
		{
			if (_classes == null)
			{
				_classes = LoadClasses();
			}
			if (!_classes.TryGetValue(cls, out var value))
			{
				return 1.0;
			}
			return GridMovementCollectorComponent.GetThrustEfficiency(in value, density, 0f);
		}
		catch
		{
			return 1.0;
		}
	}

	private static Dictionary<string, ThrustClassData> LoadClasses()
	{
		Dictionary<string, ThrustClassData> dictionary = new Dictionary<string, ThrustClassData>();
		try
		{
			foreach (KeyValuePair<StringId, ThrustClassData> thrustClass in Singleton<DefinitionManager>.Instance.GetConfiguration<ThrustClassesConfiguration>().ThrustClasses)
			{
				dictionary[thrustClass.Key.ToString()] = thrustClass.Value;
				Log.Info($"Thrust class '{thrustClass.Key}': full thrust at air density {thrustClass.Value.MaxThrustAirDensity}, none at {thrustClass.Value.MinThrustAirDensity}");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Thrust classes: " + ex.Message);
		}
		return dictionary;
	}

	private static void Scan(Session session)
	{
		List<WorldBody> list = new List<WorldBody>();
		try
		{
			IGravitySystem gravitySystem = null;
			try
			{
				gravitySystem = session?.TryGet<IGravitySystem>();
			}
			catch
			{
			}
			foreach (Entity entity in session.Entities)
			{
				VoxelPlanetComponent voxelPlanetComponent = null;
				try
				{
					voxelPlanetComponent = entity.TryGet<VoxelPlanetComponent>();
				}
				catch
				{
				}
				if (voxelPlanetComponent == null)
				{
					continue;
				}
				WorldBody worldBody = new WorldBody
				{
					Name = Pretty(voxelPlanetComponent.Name),
					Moon = (voxelPlanetComponent.Generator?.IsMoon ?? false)
				};
				Vector3D position = entity.Data.GetWorldTransform().Position;
				Vector3D worldPosition = new Vector3D(position.X, position.Y + (double)voxelPlanetComponent.Radius, position.Z);
				try
				{
					if (gravitySystem != null)
					{
						Vector3 gravityForGeneratorAtPoint = gravitySystem.GetGravityForGeneratorAtPoint(entity, worldPosition);
						worldBody.Gravity = Math.Sqrt(gravityForGeneratorAtPoint.X * gravityForGeneratorAtPoint.X + gravityForGeneratorAtPoint.Y * gravityForGeneratorAtPoint.Y + gravityForGeneratorAtPoint.Z * gravityForGeneratorAtPoint.Z);
					}
				}
				catch
				{
				}
				List<Definition> list2 = new List<Definition>();
				try
				{
					list2.AddRange(session.Get<IReplicationMapping>().GetServerComposite(entity.GetComposition()).Definitions);
				}
				catch
				{
				}
				try
				{
					list2.AddRange(entity.GetComposition().Definitions);
				}
				catch
				{
				}
				GravityGeneratorDefinition gravityGeneratorDefinition = list2.OfType<GravityGeneratorDefinition>().FirstOrDefault();
				AtmosphereGeneratorDefinition atmosphereGeneratorDefinition = list2.OfType<AtmosphereGeneratorDefinition>().FirstOrDefault();
				if (worldBody.Gravity < 0.01)
				{
					try
					{
						worldBody.Gravity = entity.TryGet<GravityGeneratorComponent>()?.GravitationalAcceleration ?? 0f;
					}
					catch
					{
					}
				}
				if (worldBody.Gravity < 0.01 && gravityGeneratorDefinition != null)
				{
					worldBody.Gravity = gravityGeneratorDefinition.MaxGravitationalAcceleration;
					worldBody.GravityGuessed = true;
				}
				if (worldBody.Gravity < 0.01)
				{
					worldBody.Gravity = (worldBody.Moon ? 2.45 : 9.81);
					worldBody.GravityGuessed = true;
				}
				else
				{
					worldBody.GravityGuessed = false;
				}
				worldBody.AirDensity = atmosphereGeneratorDefinition?.Density ?? ((voxelPlanetComponent.AtmosphereRadius > voxelPlanetComponent.Radius * 1.001f) ? 1f : 0f);
				Log.Info($"World body (server) '{worldBody.Name}'{(worldBody.Moon ? " (moon)" : "")}: radius {voxelPlanetComponent.Radius:0} m, gravity {worldBody.Gravity:0.00} m/s²{(worldBody.GravityGuessed ? " (estimated)" : "")}, air density {worldBody.AirDensity:0.00}{((atmosphereGeneratorDefinition == null) ? " (estimated)" : "")}");
				list.Add(worldBody);
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Planets: " + ex.Message);
		}
		if (list.Count == 0)
		{
			return;
		}
		lock (Lock)
		{
			Load();
			foreach (WorldBody item in from x in list
				group x by x.Name into g
				select g.First())
			{
				if (!_known.TryGetValue(item.Name, out var value) || value.GravityGuessed || !item.GravityGuessed)
				{
					_known[item.Name] = item;
				}
			}
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(File));
				System.IO.File.WriteAllText(File, JsonSerializer.Serialize(_known.Values.ToList(), Json));
			}
			catch (Exception ex2)
			{
				Log.Warn("Saving planets: " + ex2.Message);
			}
		}
	}

	private static string Pretty(string n)
	{
		if (string.IsNullOrEmpty(n))
		{
			return "Planet";
		}
		n = n.Replace('_', ' ');
		return char.ToUpperInvariant(n[0]) + n.Substring(1);
	}
}

using System;
using System.Collections.Generic;
using System.Linq;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production.ItemConverters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Units;
using Keen.VRage.Multiplayer.Sessions;

namespace SE2Shipyard;

internal sealed class ShipStats
{
	private sealed class BlockInfo
	{
		public double CargoKg;

		public double InventoryKg;

		public double GenKw;

		public double BatteryKwh;

		public double BatteryOutKw;

		public double UseKw;

		public double ThrustKw;

		public double Torque;

		public bool Hydrogen;
	}

	public int Blocks;

	public int Modules;

	public int Thrusters;

	public int Power;

	public int Cargo;

	public int Cockpits;

	public int Weapons;

	public int Gyros;

	public int Batteries;

	public double CargoKg;

	public double PowerSupplyKw;

	public double PowerGenKw;

	public double BatteryKwh;

	public double PowerUseKw;

	public double ThrustUseKw;

	public bool UsesHydrogen;

	public double GyroTorque;

	public readonly double[] Inertia = new double[3];

	public static readonly string[] Sides = new string[6] { "Forward", "Backward", "Up", "Down", "Left", "Right" };

	public readonly int[] SideCount = new int[6];

	public readonly double[] SideForce = new double[6];

	public bool ThrustEstimated;

	private readonly List<(Vector3I Dir, double Force, string Class)> _thrust = new List<(Vector3I, double, string)>();

	private readonly List<(double Force, string Class)>[] _sideThrust = (from _ in Enumerable.Range(0, 6)
		select new List<(double, string)>()).ToArray();

	public readonly Dictionary<string, int> ThrustClasses = new Dictionary<string, int>();

	private IntegerOrientation? _cockpit;

	public double MassKg;

	public Vector3I Min;

	public Vector3I Max;

	private static readonly Dictionary<object, int> Kinds = new Dictionary<object, int>();

	private readonly List<(Vector3D P, double M)> _masses = new List<(Vector3D, double)>();

	private static readonly Dictionary<object, BlockInfo> Infos = new Dictionary<object, BlockInfo>();

	public double FullMassKg => MassKg + CargoKg;

	public double SizeX => (double)(Max.X - Min.X + 1) * 0.25;

	public double SizeY => (double)(Max.Y - Min.Y + 1) * 0.25;

	public double SizeZ => (double)(Max.Z - Min.Z + 1) * 0.25;

	public double Radius => Math.Sqrt(SizeX * SizeX + SizeY * SizeY + SizeZ * SizeZ) / 2.0;

	public double AccelLoaded(int side)
	{
		if (!(FullMassKg > 0.0))
		{
			return 0.0;
		}
		return SideForce[side] / FullMassKg;
	}

	public double TurnSeconds(bool loaded)
	{
		double num = Inertia.Max() * ((loaded && MassKg > 0.0) ? (FullMassKg / MassKg) : 1.0);
		if (GyroTorque <= 0.0 || num <= 0.0)
		{
			return double.PositiveInfinity;
		}
		double num2 = GyroTorque / num;
		return 2.0 * Math.Sqrt(Math.PI / 2.0 / num2);
	}

	public double SideForceAt(int side, float airDensity)
	{
		double num = 0.0;
		foreach (var item3 in _sideThrust[side])
		{
			double item = item3.Force;
			string item2 = item3.Class;
			num += item * Worlds.ThrustEfficiency(item2, airDensity);
		}
		return num;
	}

	public double Accel(int side)
	{
		if (!(MassKg > 0.0))
		{
			return 0.0;
		}
		return SideForce[side] / MassKg;
	}

	private static bool IsElectric(ResourceTypeDefinition t)
	{
		if (t == null)
		{
			return false;
		}
		try
		{
			if (t.FlowRateUnits == Unit.Kilowatts || t.StorageUnits == Unit.KilowattHours)
			{
				return true;
			}
		}
		catch
		{
		}
		string text = (t.DebugName ?? "").ToLowerInvariant();
		if (!text.Contains("electric") && !text.Contains("power"))
		{
			return text.Contains("energy");
		}
		return true;
	}

	private static BlockInfo Info(CubeBlockComponent b, CubeBlockDefinition d)
	{
		if (Infos.TryGetValue(d, out var value))
		{
			return value;
		}
		value = new BlockInfo();
		try
		{
			List<Definition> list = new List<Definition>();
			Entity entity = b.Entity;
			if (entity != null)
			{
				try
				{
					list.AddRange(SnapSystem.Client.Get<IReplicationMapping>().GetServerComposite(entity.GetComposition()).Definitions);
				}
				catch
				{
				}
				try
				{
					list.AddRange(entity.GetComposition().Definitions);
				}
				catch
				{
				}
			}
			ResourceTypeDefinition resourceTypeDefinition = null;
			double num = 0.0;
			string text = null;
			foreach (Definition item in list.Where((Definition x) => x != null).Distinct())
			{
				if (!(item is ResourceContainerDefinition resourceContainerDefinition))
				{
					if (!(item is InventoryDefinition inventoryDefinition))
					{
						if (!(item is GyroscopeDefinition gyroscopeDefinition))
						{
							if (!(item is ThrusterDefinition { ResourcesRequiredToThrust: var resourcesRequiredToThrust } thrusterDefinition))
							{
								if (!(item is SolarGeneratorDefinition solarGeneratorDefinition))
								{
									if (!(item is WindTurbineDefinition windTurbineDefinition))
									{
										if (!(item is ItemToResourceConverterDefinition itemToResourceConverterDefinition))
										{
											if (!(item is PowerableBlockDefinition { ConsumedResource: var consumedResource }))
											{
												if (item is ItemConverterDefinition itemConverterDefinition)
												{
													value.UseKw += (float)itemConverterDefinition.ConsumedResource;
												}
											}
											else if (consumedResource.HasValue)
											{
												ResourceUnitTyped valueOrDefault = consumedResource.GetValueOrDefault();
												resourceTypeDefinition = valueOrDefault.Type;
												if (IsElectric(valueOrDefault.Type))
												{
													value.UseKw += (float)valueOrDefault.Amount;
												}
												else
												{
													value.Hydrogen = true;
												}
											}
											continue;
										}
										bool flag = IsElectric(itemToResourceConverterDefinition.ResourceProduced);
										try
										{
											if (!itemToResourceConverterDefinition.ResourcesProduced.IsDefaultOrEmpty)
											{
												flag |= itemToResourceConverterDefinition.ResourcesProduced.Any((ResourceConversion r) => IsElectric(r.Resource));
											}
										}
										catch
										{
										}
										if (flag)
										{
											value.GenKw += (float)itemToResourceConverterDefinition.MaxResourceProduction;
										}
									}
									else if (IsElectric(windTurbineDefinition.ResourceType))
									{
										value.GenKw += (float)windTurbineDefinition.MaxOutput;
									}
								}
								else if (IsElectric(solarGeneratorDefinition.ResourceType))
								{
									value.GenKw += (float)solarGeneratorDefinition.MaxOutput;
								}
							}
							else
							{
								if (resourcesRequiredToThrust.HasValue)
								{
									FixedPoint valueOrDefault2 = resourcesRequiredToThrust.GetValueOrDefault();
									num += (double)(float)valueOrDefault2;
								}
								text = thrusterDefinition.ThrustClass.ToString();
							}
						}
						else
						{
							value.Torque += gyroscopeDefinition.MaxTorque;
						}
					}
					else if (!inventoryDefinition.ExcludeFromCapacityStats)
					{
						value.InventoryKg += (float)inventoryDefinition.MaxMass;
					}
				}
				else if (IsElectric(resourceContainerDefinition.ResourceType))
				{
					value.BatteryKwh += (float)resourceContainerDefinition.MaxCapacity;
					value.BatteryOutKw += (float)resourceContainerDefinition.MaxDischargeRate;
				}
				else
				{
					value.Hydrogen = true;
				}
			}
			string text2 = (((Definition)(object)d).DebugName ?? "").ToLowerInvariant();
			if (text2.Contains("cargo") || text2.Contains("container") || text2.Contains("storage") || text2.Contains("locker") || (value.GenKw == 0.0 && value.BatteryKwh == 0.0 && num == 0.0 && value.Torque == 0.0 && !text2.Contains("reactor") && !text2.Contains("battery") && !text2.Contains("generator") && !text2.Contains("refinery") && !text2.Contains("assembler") && !text2.Contains("cockpit") && !text2.Contains("seat")))
			{
				value.CargoKg = value.InventoryKg;
			}
			if (text2.Contains("battery") || text2.Contains("reactor") || text2.Contains("generator") || text2.Contains("solar") || text2.Contains("wind") || text2.Contains("engine"))
			{
				Log.Info("Block type '" + ((Definition)(object)d).DebugName + "' parts: " + string.Join(", ", (from x in list
					where x != null
					select x.GetType().Name).Distinct()));
			}
			if (num > 0.0)
			{
				if ((resourceTypeDefinition != null) ? IsElectric(resourceTypeDefinition) : (!(text ?? "").ToLowerInvariant().Contains("hydro")))
				{
					value.ThrustKw += num;
				}
				else
				{
					value.Hydrogen = true;
				}
			}
			if (value.InventoryKg > 0.0 || value.GenKw > 0.0 || value.BatteryKwh > 0.0 || value.UseKw > 0.0 || value.ThrustKw > 0.0 || value.Torque > 0.0)
			{
				Log.Info($"Block type '{((Definition)(object)d).DebugName}': cargo {value.CargoKg:0} kg (inventory {value.InventoryKg:0}), power +{value.GenKw:0.###} kW, battery {value.BatteryKwh:0.###} kWh ({value.BatteryOutKw:0.###} kW), use {value.UseKw:0.###} kW, thrust use {value.ThrustKw:0.###} kW{(value.Hydrogen ? " (hydrogen)" : "")}, torque {value.Torque:0} N·m");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Block info '" + ((Definition)(object)d).DebugName + "': " + ex.Message);
		}
		Infos[d] = value;
		return value;
	}

	public static ShipStats Of(CubeGridComponent g)
	{
		if (g == null || g.GridClosing)
		{
			return null;
		}
		ShipStats s = new ShipStats
		{
			Min = new Vector3I(int.MaxValue, int.MaxValue, int.MaxValue),
			Max = new Vector3I(int.MinValue, int.MinValue, int.MinValue)
		};
		g.VisitAllBlocksWithComponent((CubeBlockComponent b) =>
		{
			if (!b.Generated)
			{
				s.Blocks++;
				BoundingBoxI aABB = b.AABB;
				s.Min = new Vector3I(Math.Min(s.Min.X, aABB.Min.X), Math.Min(s.Min.Y, aABB.Min.Y), Math.Min(s.Min.Z, aABB.Min.Z));
				s.Max = new Vector3I(Math.Max(s.Max.X, aABB.Max.X), Math.Max(s.Max.Y, aABB.Max.Y), Math.Max(s.Max.Z, aABB.Max.Z));
				CubeBlockDefinition definition = b.Definition;
				if (definition != null)
				{
					double num7 = 0.0;
					try
					{
						num7 = definition.Mass;
						s.MassKg += num7;
					}
					catch
					{
					}
					s._masses.Add((new Vector3D((double)(aABB.Min.X + aABB.Max.X) * 0.125, (double)(aABB.Min.Y + aABB.Max.Y) * 0.125, (double)(aABB.Min.Z + aABB.Max.Z) * 0.125), num7));
					int num8 = KindOf(b, definition);
					BlockInfo blockInfo = Info(b, definition);
					switch (num8)
					{
					case 1:
						s.Thrusters++;
						s.AddThruster(b);
						break;
					case 3:
						s.Cargo++;
						break;
					case 4:
					{
						s.Cockpits++;
						ShipStats shipStats = s;
						IntegerOrientation valueOrDefault = shipStats._cockpit.GetValueOrDefault();
						if (!shipStats._cockpit.HasValue)
						{
							valueOrDefault = b.BlockOrientation;
							shipStats._cockpit = valueOrDefault;
						}
						break;
					}
					case 5:
						s.Weapons++;
						break;
					}
					if (num8 == 0 && blockInfo.CargoKg > 0.0)
					{
						s.Cargo++;
					}
					s.CargoKg += blockInfo.CargoKg;
					if (blockInfo.GenKw > 0.0 || blockInfo.BatteryKwh > 0.0)
					{
						s.Power++;
					}
					if (blockInfo.BatteryKwh > 0.0)
					{
						s.Batteries++;
					}
					s.PowerGenKw += blockInfo.GenKw;
					s.PowerSupplyKw += blockInfo.GenKw + blockInfo.BatteryOutKw;
					s.BatteryKwh += blockInfo.BatteryKwh;
					s.PowerUseKw += blockInfo.UseKw;
					s.ThrustUseKw += blockInfo.ThrustKw;
					s.UsesHydrogen |= blockInfo.Hydrogen;
					if (blockInfo.Torque > 0.0)
					{
						s.Gyros++;
						s.GyroTorque += blockInfo.Torque;
					}
				}
			}
		}, includeSubgrids: false);
		if (s.MassKg > 0.0 && s._masses.Count > 0)
		{
			double num = 0.0;
			double num2 = 0.0;
			double num3 = 0.0;
			foreach (var mass in s._masses)
			{
				Vector3D item = mass.P;
				double item2 = mass.M;
				num += item.X * item2;
				num2 += item.Y * item2;
				num3 += item.Z * item2;
			}
			num /= s.MassKg;
			num2 /= s.MassKg;
			num3 /= s.MassKg;
			foreach (var mass2 in s._masses)
			{
				Vector3D item3 = mass2.P;
				double item4 = mass2.M;
				double num4 = item3.X - num;
				double num5 = item3.Y - num2;
				double num6 = item3.Z - num3;
				s.Inertia[0] += item4 * (num5 * num5 + num6 * num6);
				s.Inertia[1] += item4 * (num4 * num4 + num6 * num6);
				s.Inertia[2] += item4 * (num4 * num4 + num5 * num5);
			}
		}
		s._masses.Clear();
		if (s.Blocks == 0)
		{
			s.Min = (s.Max = default);
		}
		s.SortThrust();
		GridAssembly gridAssembly = Assemblies.Of(g, create: false);
		s.Modules = (gridAssembly?.Modules.Count ?? 0) + ((gridAssembly?.CoreDesign != null) ? 1 : 0);
		if (s.Modules == 0 && s.Blocks > 0)
		{
			s.Modules = 1;
		}
		return s;
	}

	private void AddThruster(CubeBlockComponent b)
	{
		IntegerOrientation blockOrientation = b.BlockOrientation;
		double item = 0.0;
		string text = null;
		ThrusterComponent thrusterComponent = b.Entity?.TryGet<ThrusterComponent>();
		Base6Directions.Direction dir;
		if (thrusterComponent?.Definition != null)
		{
			dir = blockOrientation.TransformDirection(thrusterComponent.Definition.ThrustDirection);
			item = thrusterComponent.Definition.ThrustPower;
			try
			{
				text = thrusterComponent.Definition.ThrustClass.ToString();
			}
			catch
			{
			}
		}
		else
		{
			dir = blockOrientation.Backward;
			ThrustEstimated = true;
		}
		Vector3I item2 = dir.GetIntVector();
		if (Config.Current.FlipThrust)
		{
			item2 = new Vector3I(-item2.X, -item2.Y, -item2.Z);
		}
		_thrust.Add((item2, item, text));
		string key = Worlds.ClassLabel(text);
		ThrustClasses[key] = ((!ThrustClasses.TryGetValue(key, out var value)) ? 1 : (value + 1));
	}

	private void SortThrust()
	{
		IntegerOrientation integerOrientation = _cockpit ?? new IntegerOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
		Vector3I[] array = new Base6Directions.Direction[6] { integerOrientation.Forward, integerOrientation.Backward, integerOrientation.Up, integerOrientation.Down, integerOrientation.Left, integerOrientation.Right }.Select(Base6Directions.GetIntVector).ToArray();
		foreach (var item4 in _thrust)
		{
			Vector3I item = item4.Dir;
			double item2 = item4.Force;
			string item3 = item4.Class;
			for (int i = 0; i < 6; i++)
			{
				if (array[i] == item)
				{
					SideCount[i]++;
					SideForce[i] += item2;
					_sideThrust[i].Add((item2, item3));
					break;
				}
			}
		}
	}

	private static int KindOf(CubeBlockComponent b, CubeBlockDefinition d)
	{
		if (Kinds.TryGetValue(d, out var value))
		{
			return value;
		}
		value = KindOf(d);
		try
		{
			List<string> list = new List<string>();
			Entity entity = b.Entity;
			if (entity != null)
			{
				try
				{
					foreach (Type type in SnapSystem.Client.Get<IReplicationMapping>().GetServerComposite(entity.GetComposition()).Types)
					{
						list.Add(type.Name);
					}
				}
				catch
				{
				}
				try
				{
					foreach (Type type2 in entity.GetComposition().Types)
					{
						list.Add(type2.Name);
					}
				}
				catch
				{
				}
			}
			bool flag = list.Any((string n) =>
			{
				switch (n)
				{
				default:
					return n == "ManagedWorldAreaPilotableComponent";
				case "CockpitComponent":
				case "CockpitControllableComponent":
				case "CockpitInputHandlerComponent":
					return true;
				}
			});
			bool flag2 = list.Any((string n) => n == "SeatComponent" || n == "SeatableComponent");
			bool flag3 = list.Any((string n) => n == "ThrusterComponent");
			if (flag)
			{
				value = 4;
			}
			else if (flag3)
			{
				value = 1;
			}
			else if (flag2 && value == 0)
			{
				value = 4;
			}
			if ((flag | flag2) || value == 4)
			{
				Log.Info($"Block type '{((Definition)(object)d).DebugName}': {((value == 4) ? "cockpit" : ("kind " + value))} (cockpit={flag}, seat={flag2})");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Block kind: " + ex.Message);
		}
		Kinds[d] = value;
		return value;
	}

	private static int KindOf(CubeBlockDefinition d)
	{
		string text = "";
		try
		{
			text = ((Definition)(object)d).DebugName + " " + d.LocalizableBlockTypeDisplayName.EvaluateText();
		}
		catch
		{
			text = ((Definition)(object)d).DebugName ?? "";
		}
		text = text.ToLowerInvariant();
		if (!text.Contains("thrust"))
		{
			if (!text.Contains("battery") && !text.Contains("reactor") && !text.Contains("solar") && !text.Contains("generator") && !text.Contains("power"))
			{
				if (!text.Contains("cargo") && !text.Contains("container") && !text.Contains("storage"))
				{
					if (!text.Contains("cockpit") && !text.Contains("seat") && !text.Contains("control") && !text.Contains("helm"))
					{
						if (!text.Contains("turret") && !text.Contains("gun") && !text.Contains("weapon") && !text.Contains("cannon") && !text.Contains("missile"))
						{
							return 0;
						}
						return 5;
					}
					return 4;
				}
				return 3;
			}
			return 2;
		}
		return 1;
	}
}

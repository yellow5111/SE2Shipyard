using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Simulation.GameSystems.EntityDetection;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Shipyard;

internal static class Reach
{
	public const float Distance = 2500f;

	private static BlockPlacerConfiguration _cfg;

	private static float _cfgSaved = -1f;

	private static readonly Dictionary<RaycastEntityDetectorDefinition, float> Detectors = new Dictionary<RaycastEntityDetectorDefinition, float>();

	private static FieldInfo CfgField;

	private static bool _logged;

	private static PropertyInfo LengthProp;

	private static AccessTools.FieldRef<RaycastEntityDetectorComponent, RaycastEntityDetectorDefinition> DetDef;

	public static bool Extended
	{
		get
		{
			if (!(_cfgSaved >= 0f))
			{
				return Detectors.Count > 0;
			}
			return true;
		}
	}

	internal static void Declare(Feature f)
	{
		CfgField = f.NeedField(typeof(BlockPlacerConfiguration), "<MaxDistance>k__BackingField");
		LengthProp = f.NeedProperty(typeof(RaycastEntityDetectorDefinition), "MaxLength");
		FieldInfo fieldInfo = f.NeedField(typeof(RaycastEntityDetectorComponent), "_definition");
		if (fieldInfo != null)
		{
			DetDef = AccessTools.FieldRefAccess<RaycastEntityDetectorComponent, RaycastEntityDetectorDefinition>(fieldInfo);
		}
	}

	public static void Extend(RaycastEntityDetectorComponent det)
	{
		try
		{
			if (_cfgSaved < 0f && CfgField != null)
			{
				_cfg = Singleton<DefinitionManager>.Instance.GetConfiguration<BlockPlacerConfiguration>();
				if (_cfg != null)
				{
					_cfgSaved = _cfg.MaxDistance;
					CfgField.SetValue(_cfg, Math.Max(_cfgSaved, 2500f));
				}
			}
			RaycastEntityDetectorDefinition raycastEntityDetectorDefinition = ((det != null && DetDef != null) ? DetDef(det) : null);
			if (raycastEntityDetectorDefinition != null && !Detectors.ContainsKey(raycastEntityDetectorDefinition))
			{
				Detectors[raycastEntityDetectorDefinition] = raycastEntityDetectorDefinition.MaxLength;
				LengthProp?.SetValue(raycastEntityDetectorDefinition, Math.Max(raycastEntityDetectorDefinition.MaxLength, 2500f));
			}
			if (!_logged)
			{
				_logged = true;
				Log.Info($"Shipyard reach: build distance {_cfgSaved:0} -> {_cfg?.MaxDistance ?? 0f:0} m, aim ray {((raycastEntityDetectorDefinition != null) ? Detectors[raycastEntityDetectorDefinition] : 0f):0} -> {raycastEntityDetectorDefinition?.MaxLength ?? 0f:0} m");
			}
		}
		catch (Exception ex)
		{
			if (!_logged)
			{
				_logged = true;
				Log.Warn("Shipyard reach: " + ex.Message);
			}
		}
	}

	public static void Restore()
	{
		if (!Extended)
		{
			return;
		}
		try
		{
			if (_cfgSaved >= 0f && _cfg != null)
			{
				CfgField?.SetValue(_cfg, _cfgSaved);
			}
			foreach (KeyValuePair<RaycastEntityDetectorDefinition, float> detector in Detectors)
			{
				LengthProp?.SetValue(detector.Key, detector.Value);
			}
			Log.Info("Shipyard reach: back to normal");
		}
		catch (Exception ex)
		{
			Log.Warn("Shipyard reach restore: " + ex.Message);
		}
		_cfgSaved = -1f;
		_cfg = null;
		Detectors.Clear();
		_logged = false;
	}
}

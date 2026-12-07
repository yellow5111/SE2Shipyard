using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Keen.Game2.Client.GameSystems;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.Game2.Client.UI.HUD.Toolbar;
using Keen.Game2.Client.WorldObjects.Character;
using Keen.Game2.Client.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.GameSystems.EntityDetection;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.BlockOctrees;
using Keen.Game2.Simulation.WorldObjects.Movement;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Input;
using Keen.VRage.Library.Collections;
using Keen.VRage.Library.Threading;
using Keen.VRage.Multiplayer;
using SE2Core;

namespace SE2Shipyard;

[FeatureDeclarations]
internal static class Hooks
{
	public static Feature SnapModules;

	public static Feature ShipyardFeature;

	public static Feature HangarVisuals;

	public static Feature OrbitCamera;

	public static Feature ModuleSnapping;

	public static Feature ModuleRemoval;

	public static Feature BlueprintSnaps;

	public static Feature CleanHud;

	private static int _errors;

	private static AccessTools.FieldRef<BlockOctreeComponent, CubeGridComponent> OctreeGrid;

	public static void Declare()
	{
		SnapModules = Feature.Define("Snap modules", (Feature f) =>
		{
			f.Postfix(typeof(Session), "Update", typeof(Hooks), "SessionUpdatePostfix", new Type[1] { typeof(bool) });
			Type type = f.NeedType("Keen.VRage.UI.AvaloniaInterface.AvaloniaApp");
			f.NeedField(type, "Instance");
			FieldInfo fieldInfo = f.NeedField(type, "MainWindow");
			if (fieldInfo != null)
			{
				f.NeedField(fieldInfo.FieldType, "TopPanel");
			}
		});
		HangarVisuals = Feature.Define("Hangar visuals", (Feature f) =>
		{
			f.Prefix(typeof(UI3DSessionComponent), "Draw", typeof(Hooks), "UI3DDrawPrefix", Type.EmptyTypes);
		}, SnapModules);
		OrbitCamera = Feature.Define("Orbit camera", (Feature f) =>
		{
			f.Postfix(typeof(CharacterApproximateToolOriginProviderComponent), "get_WorldTransform", typeof(Hooks), "ToolOriginPostfix");
			f.Postfix(typeof(CharacterDummyToolOriginProviderComponent), "get_WorldTransform", typeof(Hooks), "ToolOriginPostfix");
			f.Postfix(typeof(RaycastEntityDetectorComponent), "GetTransform", typeof(Hooks), "ToolOriginPostfix");
			f.Prefix(typeof(CharacterMovementControlComponent), "RequestMovementChange", typeof(Hooks), "MovementPrefix");
			f.Prefix(typeof(ToolbarScreenViewModel), "SelectAdjacentTile", typeof(Hooks), "ToolbarSelectPrefix");
			f.Prefix(typeof(ToolbarScreenViewModel), "SelectAdjacentToolbar", typeof(Hooks), "ToolbarSelectPrefix");
			f.Prefix(typeof(ToolbarScreenViewModel), "SelectAdjacentVariant", typeof(Hooks), "ToolbarSelectPrefix");
			f.Prefix(typeof(ToolbarScreenViewModel), "SelectTile", typeof(Hooks), "ToolbarSelectPrefix");
			f.Prefix(typeof(ToolbarScreenViewModel), "SelectToolbar", typeof(Hooks), "ToolbarSelectPrefix");
			Reach.Declare(f);
		}, SnapModules);
		ModuleSnapping = Feature.Define("Module snapping", (Feature f) =>
		{
			f.Prefix(typeof(BlockPlacerEntityComponent), "BlockPlacerActive", typeof(Hooks), "PlacerActivePrefix", Type.EmptyTypes);
			f.Prefix(typeof(BlockPlacementAlignment), "UpdateAlignedGrid", typeof(Hooks), "UpdateAlignedGridPrefix", new Type[2]
			{
				typeof(bool),
				typeof(bool)
			});
			f.Prefix(typeof(BlockPlacementValidation), "ValidatePlacement", typeof(Hooks), "ValidatePrefix");
			f.Postfix(typeof(BlockPlacementValidation), "ValidatePlacement", typeof(Hooks), "ValidatePostfix");
			f.Prefix(typeof(BlockPlacerEntityComponent), "Build", typeof(Hooks), "BuildPrefix", new Type[2]
			{
				typeof(bool),
				typeof(ControlActivation)
			});
			f.Prefix(typeof(BlockPlacementPreview), "UpdatePreviewVisibility", typeof(Hooks), "PreviewVisibilityPrefix");
			f.Postfix(typeof(BlockPlacerEntityComponent), "OnPlaceBlock", typeof(Hooks), "OnPlaceBlockPostfix", new Type[1] { typeof(BlockPlacerEntityComponent.PlacedBlocksData) });
			PasteSnap.DeclareMembers(f);
			PreviewHider.Declare(f);
		}, SnapModules);
		ModuleRemoval = Feature.Define("Module removal", (Feature f) =>
		{
			f.Prefix(typeof(BlockPlacerNetworkStories), "DeleteBlocksInVolumeImpl", typeof(Hooks), "DeleteImplPrefix");
			f.Prefix(typeof(BlockOctreeComponent), "SplitDisconnectedBlocks", typeof(Hooks), "SplitPrefix");
			FieldInfo fieldInfo = f.NeedField(typeof(BlockOctreeComponent), "_grid");
			if (fieldInfo != null)
			{
				OctreeGrid = AccessTools.FieldRefAccess<BlockOctreeComponent, CubeGridComponent>(fieldInfo);
			}
		}, SnapModules);
		BlueprintSnaps = Feature.Define("Blueprint snap points", (Feature f) =>
		{
			f.Prefix(typeof(BlueprintCreationToolComponent), "CreateBlueprintFromGridAsync", typeof(Hooks), "CreateBlueprintPrefix", new Type[2]
			{
				typeof(CubeGridComponent),
				typeof(CubeBlockComponent)
			});
			f.Prefix(typeof(BlueprintWriter), "UpdateGridData", typeof(Hooks), "UpdateGridDataPrefix", new Type[1] { typeof(BlueprintEntityBundle) });
			f.Postfix(typeof(BlueprintWriter), "CommitAsync", typeof(Hooks), "CommitPostfix", Type.EmptyTypes);
		}, SnapModules);
		ShipyardFeature = Feature.Define("Shipyard", (Feature f) =>
		{
			f.Prefix(typeof(BlueprintCreationToolComponent), "CaptureBlueprint", typeof(Hooks), "CaptureBlueprintPrefix", Type.EmptyTypes);
		}, SnapModules, HangarVisuals, OrbitCamera, ModuleSnapping, ModuleRemoval);
		CleanHud = Feature.Define("Clean hangar HUD", (Feature f) =>
		{
			f.Prefix(typeof(GPSMarkerRenderSessionComponent), "DrawHUDMarkers", typeof(Hooks), "HudMarkersPrefix");
			f.Prefix(typeof(TargetingGridClientComponent), "DrawHUDMarkers", typeof(Hooks), "HudMarkersPrefix");
		}, ShipyardFeature);
	}

	private static void Fail(string where, Exception e)
	{
		if (Interlocked.Increment(ref _errors) <= 30)
		{
			Log.Error(where, e);
		}
	}

	public static void SessionUpdatePostfix(Session __instance)
	{
		try
		{
			SnapSystem.OnSessionUpdate(__instance);
		}
		catch (Exception e)
		{
			Fail("Session.Update hook", e);
		}
	}

	public static void UI3DDrawPrefix(UI3DSessionComponent __instance)
	{
		try
		{
			Gizmos.Draw(__instance);
		}
		catch (Exception e)
		{
			Fail("UI3D.Draw hook", e);
		}
	}

	public static void PlacerActivePrefix(BlockPlacerEntityComponent __instance)
	{
		try
		{
			PasteSnap.OnPlacerActive(__instance);
		}
		catch (Exception e)
		{
			Fail("BlockPlacerActive hook", e);
		}
	}

	public static bool UpdateAlignedGridPrefix()
	{
		try
		{
			return !PasteSnap.PositioningNow();
		}
		catch (Exception e)
		{
			Fail("UpdateAlignedGrid hook", e);
			return true;
		}
	}

	public static void ValidatePrefix(ref BlockPlacerEntityComponent.TransformsData transforms, ref PlacementTarget alignedGrid)
	{
		try
		{
			PasteSnap.Override(ref transforms, ref alignedGrid);
		}
		catch (Exception e)
		{
			Fail("ValidatePlacement prefix", e);
		}
	}

	public static void ValidatePostfix(BlockPlacementValidation __instance)
	{
		try
		{
			PasteSnap.AfterValidate(__instance);
		}
		catch (Exception e)
		{
			Fail("ValidatePlacement postfix", e);
		}
	}

	public static bool BuildPrefix(BlockPlacerEntityComponent __instance, bool value)
	{
		try
		{
			if (!PasteSnap.AllowBuild(__instance, value))
			{
				return false;
			}
			PasteSnap.OnBuild(__instance, value);
		}
		catch (Exception e)
		{
			Fail("Build hook", e);
		}
		return true;
	}

	public static bool HudMarkersPrefix()
	{
		return !Shipyard.Active;
	}

	public static bool CaptureBlueprintPrefix()
	{
		return !Shipyard.Active;
	}

	// Runs before other plugins' toolbar prefixes (Block Groups) so the orbit camera keeps the mouse wheel.
	[HarmonyPriority(Priority.First)]
	public static bool ToolbarSelectPrefix()
	{
		if (Shipyard.Active)
		{
			return !OrbitCam.Active;
		}
		return true;
	}

	public static void ToolOriginPostfix(ref WorldTransform __result)
	{
		if (OrbitCam.TryGetRay(out var ray))
		{
			__result = ray;
		}
	}

	public static void MovementPrefix(ref MovementInputs movementInputs)
	{
		if (OrbitCam.Active)
		{
			movementInputs = default;
		}
	}

	public static bool PreviewVisibilityPrefix(BlockPlacementPreview __instance)
	{
		try
		{
			if (!PasteSnap.HidePreview)
			{
				return true;
			}
			PreviewHider.Hide(__instance);
			return false;
		}
		catch (Exception e)
		{
			Fail("Preview visibility hook", e);
			return true;
		}
	}

	public static void OnPlaceBlockPostfix(BlockPlacerEntityComponent __instance, BlockPlacerEntityComponent.PlacedBlocksData placedBlocks)
	{
		try
		{
			PasteSnap.OnPlaced(__instance, placedBlocks);
		}
		catch (Exception e)
		{
			Fail("OnPlaceBlock hook", e);
		}
	}

	public static void CreateBlueprintPrefix(CubeGridComponent grid)
	{
		try
		{
			BlueprintLink.OnCapture(grid);
		}
		catch (Exception e)
		{
			Fail("CreateBlueprintFromGrid hook", e);
		}
	}

	public static bool DeleteImplPrefix(ReplicationEventContext context, Entity targetEntity, ref BlockPlacerNetworkStories.DeletionResult? __result)
	{
		try
		{
			return Builder.ServerDelete(context, targetEntity, ref __result);
		}
		catch (Exception e)
		{
			Fail("DeleteBlocksInVolumeImpl hook", e);
			return true;
		}
	}

	public static bool SplitPrefix(BlockOctreeComponent __instance, PooledList<HashSet<CubeBlockComponent>> disconnectedBlocks)
	{
		try
		{
			if (disconnectedBlocks == null || disconnectedBlocks.Count == 0)
			{
				return true;
			}
			if (Builder.AllowSplit(OctreeGrid(__instance), disconnectedBlocks.Count))
			{
				return true;
			}
			disconnectedBlocks.Clear();
			return false;
		}
		catch (Exception e)
		{
			Fail("Split hook", e);
			return true;
		}
	}

	public static void UpdateGridDataPrefix(BlueprintWriter __instance)
	{
		try
		{
			BlueprintLink.OnUpdateGridData(__instance);
		}
		catch (Exception e)
		{
			Fail("BlueprintWriter.UpdateGridData hook", e);
		}
	}

	public static void CommitPostfix(BlueprintWriter __instance, Task __result)
	{
		try
		{
			BlueprintLink.OnCommit(__instance, __result);
		}
		catch (Exception e)
		{
			Fail("BlueprintWriter.CommitAsync hook", e);
		}
	}
}

using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.Render;
using SE2Core;

namespace SE2Shipyard;

internal static class PreviewHider
{
	private static AccessTools.FieldRef<BlockPlacementPreview, List<PreviewHostComponent>> Hosts;

	private static AccessTools.FieldRef<BlockPlacementPreview, bool> Visible;

	internal static void Declare(Feature f)
	{
		FieldInfo fieldInfo = f.NeedField(typeof(BlockPlacementPreview), "_activeHosts");
		FieldInfo fieldInfo2 = f.NeedField(typeof(BlockPlacementPreview), "_previewVisible");
		if (fieldInfo != null)
		{
			Hosts = AccessTools.FieldRefAccess<BlockPlacementPreview, List<PreviewHostComponent>>(fieldInfo);
		}
		if (fieldInfo2 != null)
		{
			Visible = AccessTools.FieldRefAccess<BlockPlacementPreview, bool>(fieldInfo2);
		}
	}

	public static void Hide(BlockPlacementPreview p)
	{
		if (!Visible(p))
		{
			return;
		}
		foreach (PreviewHostComponent item in Hosts(p))
		{
			item.Hide();
		}
		Visible(p) = false;
	}
}

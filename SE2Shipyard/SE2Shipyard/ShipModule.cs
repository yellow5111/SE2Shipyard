using System.Collections.Generic;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal sealed class ShipModule
{
	public CubeGridComponent Grid;

	public string GridName;

	public ModuleInstance Instance;

	public string Name;

	public List<CubeBlockComponent> Blocks = new List<CubeBlockComponent>();

	public BoundingBoxI Bounds;

	public bool IsCore => Instance == null;
}

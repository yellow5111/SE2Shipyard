using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal sealed class SnapResult
{
	public CubeGridComponent Grid;

	public CubeBlockComponent Block;

	public Rot R;

	public MatrixI Matrix;

	public V3 T;

	public Port Host;

	public Port Module;

	public int ModuleIndex;

	public int ModuleCount;

	public int Fit;

	public int ModuleTotal;

	public string Key;

	public bool Valid;

	public bool PreviewOnly;

	public string Problem;
}

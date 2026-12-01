using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal struct Aim
{
	public bool Valid;

	public Vector3D Origin;

	public Vector3D Dir;

	public CubeGridComponent Grid;

	public CubeBlockComponent Block;

	public Vector3D HitPos;

	public Vector3 HitNormal;
}

using System;
using System.Collections.Generic;

namespace SE2Shipyard;

internal sealed class ModuleInstance
{
	public string Id;

	public string Source;

	public int[] Rotation;

	public int[] Offset;

	public string HostPort;

	public string ModulePort;

	public List<int[]> BlockMins = new List<int[]>();

	public DateTime Placed;
}

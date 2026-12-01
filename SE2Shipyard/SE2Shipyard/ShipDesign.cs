using System;

namespace SE2Shipyard;

internal sealed class ShipDesign
{
	public string BlueprintId { get; set; }

	public string Name { get; set; }

	public DateTime Saved { get; set; }

	public int Blocks { get; set; }

	public int Modules { get; set; }

	public GridAssembly Assembly { get; set; }
}

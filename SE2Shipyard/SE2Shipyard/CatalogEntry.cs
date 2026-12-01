using System.Collections.Generic;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;

namespace SE2Shipyard;

internal sealed class CatalogEntry
{
	public string Name;

	public string Kind;

	public List<Port> Ports;

	public CubeGridComponent Grid;

	public Blueprint Blueprint;

	public override string ToString()
	{
		return Name;
	}
}

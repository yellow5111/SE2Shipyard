using System;
using System.Collections.Generic;

namespace SE2Shipyard;

internal sealed class DesignFile
{
	public string Format { get; set; } = "SE2SnapModules.Design/1";

	public string Name { get; set; }

	public DateTime Saved { get; set; }

	public string World { get; set; }

	public List<int[]> Blocks { get; set; }

	public List<PortDto> Ports { get; set; } = new List<PortDto>();
}

using System;
using System.Collections.Generic;

namespace SE2Shipyard;

internal sealed class GridAssembly
{
	public string Format { get; set; } = "SE2SnapModules.Assembly/2";

	public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 12);

	public string Grid { get; set; }

	public string CoreDesign { get; set; }

	public List<PortDto> Ports { get; set; } = new List<PortDto>();

	public List<string> Mated { get; set; } = new List<string>();

	public List<ModuleInstance> Modules { get; set; } = new List<ModuleInstance>();

	public DateTime Saved { get; set; }
}

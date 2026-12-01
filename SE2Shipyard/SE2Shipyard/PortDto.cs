using System;
using System.Text.Json.Serialization;

namespace SE2Shipyard;

internal sealed class PortDto
{
	public string Kind { get; set; }

	public string Size { get; set; }

	public int[] Pos { get; set; }

	public int[] Normal { get; set; }

	public int[] Up { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string Module { get; set; }

	public static PortDto From(Port p)
	{
		return new PortDto
		{
			Kind = p.Kind.ToString(),
			Size = p.Size,
			Pos = p.Pos.ToArray(),
			Normal = p.Normal.ToArray(),
			Up = p.Up.ToArray(),
			Module = p.Module
		};
	}

	public Port ToPort()
	{
		PortKind result;
		return new Port
		{
			Kind = (Enum.TryParse<PortKind>(Kind, ignoreCase: true, out result) ? result : PortKind.Hull),
			Size = (Size ?? "M"),
			Pos = V3.From(Pos),
			Normal = V3.From(Normal),
			Up = V3.From(Up),
			Module = Module
		};
	}
}

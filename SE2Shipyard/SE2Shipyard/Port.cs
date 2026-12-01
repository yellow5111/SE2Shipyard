using System;

namespace SE2Shipyard;

internal sealed class Port
{
	public PortKind Kind;

	public string Size = "M";

	public V3 Pos;

	public V3 Normal;

	public V3 Up;

	public string Module;

	public string Key => Pos.ToString() + "|" + Normal.AxisName();

	public string Label => Kind switch
	{
		PortKind.Hull => "HULL", 
		PortKind.Socket => "SOCKET", 
		_ => "PLUG", 
	} + " " + Size;

	public Port Clone()
	{
		return (Port)MemberwiseClone();
	}

	public Port Transformed(Rot r, V3 offsetCells)
	{
		return new Port
		{
			Kind = Kind,
			Size = Size,
			Pos = r.Apply(Pos) + offsetCells * 2,
			Normal = r.Apply(Normal),
			Up = r.Apply(Up),
			Module = Module
		};
	}

	public static bool Compatible(Port m, Port h)
	{
		if (!string.Equals(m.Size, h.Size, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		PortKind kind = m.Kind;
		PortKind kind2 = h.Kind;
		switch (kind)
		{
		case PortKind.Hull:
			if (kind2 != PortKind.Hull)
			{
				break;
			}
			return true;
		case PortKind.Plug:
			if (kind2 != PortKind.Socket)
			{
				break;
			}
			return true;
		case PortKind.Socket:
			if (kind2 != PortKind.Plug)
			{
				break;
			}
			return true;
		}
		return false;
	}

	public static V3 DefaultUp(V3 n)
	{
		if (n.Y == 0)
		{
			return new V3(0, 1, 0);
		}
		return new V3(0, 0, -1);
	}
}

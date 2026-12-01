using System;
using System.Runtime.InteropServices;

namespace SE2Shipyard;

internal sealed class KeyCombo
{
	public bool Ctrl;

	public bool Shift;

	public bool Alt;

	public int Vk;

	public string Text;

	public static KeyCombo Parse(string text)
	{
		KeyCombo keyCombo = new KeyCombo
		{
			Text = text.Trim()
		};
		string[] array = keyCombo.Text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].ToUpperInvariant();
			switch (text2)
			{
			case "CTRL":
			case "CONTROL":
				keyCombo.Ctrl = true;
				break;
			case "SHIFT":
				keyCombo.Shift = true;
				break;
			case "ALT":
				keyCombo.Alt = true;
				break;
			default:
				keyCombo.Vk = ToVk(text2);
				break;
			}
		}
		if (keyCombo.Vk == 0)
		{
			throw new FormatException("No key in '" + text + "'");
		}
		return keyCombo;
	}

	private static int ToVk(string p)
	{
		if (p.Length == 1 && ((p[0] >= 'A' && p[0] <= 'Z') || (p[0] >= '0' && p[0] <= '9')))
		{
			return p[0];
		}
		if (p.StartsWith("NUMPAD") && int.TryParse(p.Substring(6), out var result) && result >= 0 && result <= 9)
		{
			return 96 + result;
		}
		if (p.StartsWith("F") && int.TryParse(p.Substring(1), out var result2) && result2 >= 1 && result2 <= 24)
		{
			return 111 + result2;
		}
		switch (p)
		{
		case "DELETE":
		case "DEL":
			return 46;
		case "INSERT":
		case "INS":
			return 45;
		case "HOME":
			return 36;
		case "END":
			return 35;
		case "PAGEUP":
		case "PGUP":
			return 33;
		case "PGDN":
		case "PAGEDOWN":
			return 34;
		case "BACKSPACE":
			return 8;
		case "RETURN":
		case "ENTER":
			return 13;
		case "TAB":
			return 9;
		case "MOUSE3":
		case "MIDDLEMOUSE":
			return 4;
		default:
			throw new FormatException("Unknown key '" + p + "'");
		}
	}

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vk);

	public static bool MouseHeld(int vk)
	{
		return (GetAsyncKeyState(vk) & 0x8000) != 0;
	}

	private static bool Down(int vk)
	{
		return (GetAsyncKeyState(vk) & 0x8000) != 0;
	}

	public bool IsHeld()
	{
		if (!Down(Vk))
		{
			return false;
		}
		if (Down(17) == Ctrl && Down(16) == Shift)
		{
			return Down(18) == Alt;
		}
		return false;
	}

	public override string ToString()
	{
		return Text;
	}
}

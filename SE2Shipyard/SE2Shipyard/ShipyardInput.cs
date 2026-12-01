using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SE2Shipyard;

internal static class ShipyardInput
{
	private enum Mode
	{
		None,
		PendingModule,
		PendingEmpty,
		PendingCard,
		Orbit,
		DragModule,
		DragCard
	}

	private struct RECT
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private static Mode _mode;

	private static ShipModule _pressModule;

	private static PaletteItem _pressCard;

	private static int _pressX;

	private static int _pressY;

	private static int _lastX;

	private static int _lastY;

	private static bool _lmb;

	private static bool _rmb;

	private static bool _mmb;

	private static bool _rmbMoved;

	private static int _rmbX;

	private static int _rmbY;

	private static readonly bool[] _numHeld = new bool[9];

	private static bool _delHeld;

	private static bool _rHeld;

	private const int DragPixels = 6;

	public static bool ShowControls = true;

	private static bool _hHeld;

	private static int _pressLogs;

	public static (int W, int H) ClientSize
	{
		get
		{
			nint foregroundWindow = GetForegroundWindow();
			if (foregroundWindow == IntPtr.Zero || !GetClientRect(foregroundWindow, out var r))
			{
				return (W: 0, H: 0);
			}
			return (W: r.R - r.L, H: r.B - r.T);
		}
	}

	public static (int X, int Y) Cursor
	{
		get
		{
			GetCursorPos(out var p);
			nint foregroundWindow = GetForegroundWindow();
			if (foregroundWindow != IntPtr.Zero)
			{
				ScreenToClient(foregroundWindow, ref p);
			}
			return (X: p.X, Y: p.Y);
		}
	}

	public static string Hint => "Drag: look around   Wheel: zoom   ·   Click a card: pick up   Drag a part: move   Del: remove   R: turn";

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vk);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT p);

	[DllImport("user32.dll")]
	private static extern bool ScreenToClient(nint hWnd, ref POINT p);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool GetClientRect(nint hWnd, out RECT r);

	private static bool Down(int vk)
	{
		return (GetAsyncKeyState(vk) & 0x8000) != 0;
	}

	private static List<(string, string)> Hints(bool carrying)
	{
		List<(string, string)> list = new List<(string, string)>();
		if (carrying)
		{
			list.Add(("LMB", "Place module"));
			list.Add(("R", "Rotate module"));
			list.Add(("RMB", "Cancel"));
		}
		else if (Builder.Picked != null)
		{
			list.Add(("LMB", "Drag to move part"));
			list.Add(("Del", "Remove part"));
			list.Add(("RMB", "Deselect"));
		}
		else
		{
			list.Add(("LMB", "Pick a module below"));
			list.Add(("LMB", "Select / drag a part"));
		}
		list.Add((null, null));
		list.Add(("RMB", "Hold to orbit"));
		list.Add(("MMB", "Hold to pan"));
		list.Add(("Wheel", "Zoom"));
		list.Add(("F", "Focus ship"));
		list.Add(("H", "Hide hints"));
		return list;
	}

	public static void Reset()
	{
		_mode = Mode.None;
		_pressModule = null;
		_pressCard = null;
		Builder.Picked = null;
	}

	public static void Update()
	{
		if (!OrbitCam.Active || !SnapSystem.GameFocused())
		{
			return;
		}
		(int X, int Y) cursor = Cursor;
		int item = cursor.X;
		int item2 = cursor.Y;
		int dx = item - _lastX;
		int dy = item2 - _lastY;
		_lastX = item;
		_lastY = item2;
		if (Hud.EditingName)
		{
			bool flag = Down(1);
			bool flag2 = Down(2);
			if ((flag && !_lmb) || (flag2 && !_rmb))
			{
				Hud.FinishEditFromGame();
			}
			_lmb = flag;
			_rmb = flag2;
			_mmb = Down(4);
			_mode = Mode.None;
			return;
		}
		string text = Hud.ButtonAt(item, item2);
		Shipyard.SetHover(text);
		bool flag3 = Palette.CursorOver || Hud.CursorOverShipPanel;
		bool flag4 = Builder.Carrying || PasteSnap.PasteActive;
		Palette.SetHover(flag3 ? Palette.CardAt(item, item2) : (-1));
		Palette.SetActive(flag4 ? (PasteSnap.ModuleName ?? null) : null);
		int num = SnapSystem.WheelSteps();
		if (num != 0)
		{
			if (Palette.CursorOver)
			{
				Palette.Page(-num);
			}
			else if (!Hud.CursorOverShipPanel)
			{
				OrbitCam.Zoom(num);
			}
		}
		bool flag5 = Down(1);
		if (flag5 && !_lmb && text != null)
		{
			_mode = Mode.None;
			_lmb = flag5;
			Shipyard.Button(text);
			return;
		}
		if (flag5 && !_lmb)
		{
			Press(item, item2, flag3, flag4);
		}
		else if (flag5 && _lmb)
		{
			Hold(item, item2, dx, dy, flag3);
		}
		else if (!flag5 && _lmb)
		{
			Release(flag3);
		}
		_lmb = flag5;
		bool flag6 = Down(2);
		if (flag6 && !_rmb)
		{
			_rmbX = item;
			_rmbY = item2;
			_rmbMoved = false;
		}
		else if (flag6 && _rmb && !flag4)
		{
			if (!_rmbMoved && (Math.Abs(item - _rmbX) > 6 || Math.Abs(item2 - _rmbY) > 6))
			{
				_rmbMoved = true;
			}
			if (_rmbMoved)
			{
				OrbitCam.Orbit(dx, dy);
			}
		}
		else if (!flag6 && _rmb && !_rmbMoved)
		{
			if (flag4)
			{
				PasteSnap.CancelCarry();
			}
			else if (Shipyard.ConfirmOpen)
			{
				Shipyard.Button("no");
			}
			else
			{
				Builder.Picked = null;
			}
		}
		_rmb = flag6;
		bool flag7 = Down(4);
		if (flag7 && _mmb)
		{
			OrbitCam.Pan(dx, dy);
		}
		_mmb = flag7;
		Keys(flag4);
		var (title, status, tone) = Shipyard.Status();
		Hud.SetHints(Hints(Builder.Carrying || PasteSnap.PasteActive), title, status, tone);
	}

	private static void Press(int x, int y, bool overPalette, bool carrying)
	{
		if (_pressLogs++ < 6)
		{
			Log.Info($"Shipyard click at ({x},{y}) over palette={overPalette} card={Palette.CardAt(x, y)} carrying={carrying} hover={Builder.Hover?.Name ?? "-"}");
		}
		_pressX = x;
		_pressY = y;
		_pressModule = null;
		_pressCard = null;
		if (overPalette)
		{
			if (Palette.ClickChrome(x, y))
			{
				_mode = Mode.None;
				return;
			}
			_pressCard = Palette.ItemAt(Palette.CardAt(x, y));
			_mode = ((_pressCard != null) ? Mode.PendingCard : Mode.None);
		}
		else if (carrying)
		{
			_mode = Mode.None;
		}
		else if (Builder.Hover != null)
		{
			_pressModule = Builder.Hover;
			_mode = Mode.PendingModule;
		}
		else
		{
			_mode = Mode.PendingEmpty;
		}
	}

	private static void Hold(int x, int y, int dx, int dy, bool overPalette)
	{
		bool flag = Math.Abs(x - _pressX) > 6 || Math.Abs(y - _pressY) > 6;
		switch (_mode)
		{
		case Mode.PendingModule:
			if (flag)
			{
				if (_pressModule.IsCore && (_pressModule.Grid == Builder.Ship || Builder.CoreHasModules(_pressModule)))
				{
					_mode = Mode.Orbit;
					break;
				}
				Builder.Picked = null;
				Builder.BeginMove(_pressModule);
				_mode = Mode.DragModule;
			}
			break;
		case Mode.PendingEmpty:
			if (flag)
			{
				_mode = Mode.Orbit;
			}
			break;
		case Mode.PendingCard:
			if (!overPalette)
			{
				if (Shipyard.NeedsFirstModule)
				{
					Shipyard.PlaceFirst(_pressCard.Entry);
					_mode = Mode.None;
				}
				else
				{
					Builder.Take(_pressCard.Entry);
					_mode = Mode.DragCard;
				}
			}
			break;
		case Mode.Orbit:
			OrbitCam.Orbit(dx, dy);
			break;
		}
	}

	private static void Release(bool overPalette)
	{
		switch (_mode)
		{
		case Mode.PendingModule:
			Builder.Picked = _pressModule;
			break;
		case Mode.PendingEmpty:
			Builder.Picked = null;
			break;
		case Mode.PendingCard:
			if (Shipyard.NeedsFirstModule)
			{
				Shipyard.PlaceFirst(_pressCard.Entry);
			}
			else
			{
				Builder.Take(_pressCard.Entry);
			}
			break;
		case Mode.DragModule:
		case Mode.DragCard:
			if (overPalette)
			{
				PasteSnap.CancelCarry();
			}
			else if (PasteSnap.PasteActive)
			{
				PasteSnap.DropHere();
			}
			break;
		}
		_mode = Mode.None;
	}

	private static void Keys(bool carrying)
	{
		Config current = Config.Current;
		for (int i = 0; i < 8; i++)
		{
			bool flag = Down(49 + i);
			if (flag && !_numHeld[i] && !carrying)
			{
				CatalogEntry c = Palette.ItemAt(i)?.Entry;
				if (Shipyard.NeedsFirstModule)
				{
					Shipyard.PlaceFirst(c);
				}
				else
				{
					Builder.Take(c);
				}
			}
			_numHeld[i] = flag;
		}
		int num;
		if (!Down(46))
		{
			num = (current.BuilderRemove.IsHeld() ? 1 : 0);
			if (num == 0)
			{
				goto IL_0096;
			}
		}
		else
		{
			num = 1;
		}
		if (!_delHeld && !carrying && Builder.Picked != null)
		{
			Builder.RemoveModule(Builder.Picked);
			Builder.Picked = null;
		}
		goto IL_0096;
		IL_0096:
		_delHeld = (byte)num != 0;
		bool flag2 = Down(72);
		if (flag2 && !_hHeld)
		{
			ShowControls = !ShowControls;
			Hud.SetControls(ShowControls);
		}
		_hHeld = flag2;
		bool flag3 = Down(82);
		if ((flag3 && !_rHeld) & carrying)
		{
			PasteSnap.CycleRoll();
		}
		_rHeld = flag3;
	}
}

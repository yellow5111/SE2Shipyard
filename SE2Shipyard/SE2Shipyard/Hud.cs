using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HarmonyLib;

namespace SE2Shipyard;

internal static class Hud
{
	private static Border _panel;

	private static Border _bar;

	private static TextBlock _title;

	private static TextBlock _body;

	private static Grid _host;

	private static bool _failed;

	private static bool _creating;

	private static string _lastTitle;

	private static string _lastBody;

	private static int _lastTone;

	private static Border _fade;

	private static TextBlock _fadeTitle;

	private static TextBlock _fadeSub;

	private static DispatcherTimer _fadeTimer;

	private static double _fadeTarget;

	private static double _fadeStep;

	private static Border _ship;

	private static string _shipKey;

	private static readonly Color Cyan = Color.FromRgb(90, 200, byte.MaxValue);

	private static readonly Color Amber = Color.FromRgb(byte.MaxValue, 190, 80);

	private static readonly Color Red = Color.FromRgb(byte.MaxValue, 90, 80);

	private static readonly Color Dim = Color.FromRgb(140, 160, 180);

	private static readonly object RectLock = new object();

	private static readonly Dictionary<string, PixelRect> Rects = new Dictionary<string, PixelRect>();

	private static readonly Dictionary<string, Control> RectCtls = new Dictionary<string, Control>();

	private static PixelRect _shipRect;

	private static TextBox _nameBox;

	private static volatile bool _editing;

	private static string _editResult;

	private static bool _editDone;

	public static ulong EditEndedFrame;

	private static Border _controls;

	private static bool _controlsOn;

	private static string _hintKey;

	public static bool EditingName => _editing;

	public static bool CursorOverShipPanel
	{
		get
		{
			var (x, y) = Palette.ToUi(ShipyardInput.Cursor.X, ShipyardInput.Cursor.Y);
			lock (RectLock)
			{
				return _ship != null && Contains(_shipRect, x, y);
			}
		}
	}

	private static Color ToneColor(int tone)
	{
		return tone switch
		{
			1 => Color.FromRgb(90, 230, 120), 
			2 => Color.FromRgb(byte.MaxValue, 80, 70), 
			_ => Color.FromRgb(120, 210, byte.MaxValue), 
		};
	}

	public static void Set(string title, string body, int tone = 0)
	{
		if (title == _lastTitle && body == _lastBody && tone == _lastTone)
		{
			return;
		}
		_lastTitle = title;
		_lastBody = body;
		_lastTone = tone;
		if (_failed)
		{
			return;
		}
		try
		{
			Dispatcher.UIThread.Post(() =>
			{
				try
				{
					if (title == null && body == null)
					{
						if (_panel != null)
						{
							_panel.IsVisible = false;
						}
					}
					else if (Ensure())
					{
						_title.Text = title ?? "";
						SolidColorBrush solidColorBrush = new SolidColorBrush(ToneColor(tone));
						_title.Foreground = solidColorBrush;
						if (_bar != null)
						{
							_bar.Background = solidColorBrush;
						}
						_body.IsVisible = !string.IsNullOrEmpty(body);
						_title.IsVisible = !string.IsNullOrEmpty(title);
						_body.Text = body ?? "";
						_panel.IsVisible = true;
					}
				}
				catch (Exception e2)
				{
					_failed = true;
					Log.Error("HUD update failed (falling back to nothing)", e2);
				}
			});
		}
		catch (Exception e)
		{
			_failed = true;
			Log.Error("HUD post failed", e);
		}
	}

	public static void Hide()
	{
		Set(null, null);
	}

	private static bool Ensure()
	{
		if (_panel != null && _panel.Parent != null)
		{
			return true;
		}
		if (_creating)
		{
			return false;
		}
		_creating = true;
		try
		{
			Type type = AccessTools.TypeByName("Keen.VRage.UI.AvaloniaInterface.AvaloniaApp");
			object obj = AccessTools.Field(type, "Instance")?.GetValue(null);
			object obj2 = ((obj == null) ? null : AccessTools.Field(type, "MainWindow")?.GetValue(obj));
			_host = ((obj2 == null) ? null : (AccessTools.Field(obj2.GetType(), "TopPanel")?.GetValue(obj2) as Grid));
			if (_host == null)
			{
				Log.Warn("HUD: main window panel not found");
				_failed = true;
				return false;
			}
			Config current = Config.Current;
			_title = new TextBlock
			{
				FontSize = 15.0,
				FontWeight = FontWeight.Bold,
				Foreground = new SolidColorBrush(Color.FromRgb(120, 210, byte.MaxValue))
			};
			_body = new TextBlock
			{
				FontSize = 14.0,
				Foreground = Brushes.White,
				TextWrapping = TextWrapping.Wrap,
				MaxWidth = 460.0
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Vertical,
				Spacing = 2.0
			};
			stackPanel.Children.Add(_title);
			stackPanel.Children.Add(_body);
			_bar = new Border
			{
				Width = 3.0,
				Background = new SolidColorBrush(ToneColor(0))
			};
			DockPanel dockPanel = new DockPanel();
			DockPanel.SetDock(_bar, Dock.Left);
			dockPanel.Children.Add(_bar);
			dockPanel.Children.Add(new Border
			{
				Padding = new Thickness(12.0, 8.0),
				Child = stackPanel
			});
			_panel = new Border
			{
				Child = dockPanel,
				Background = new SolidColorBrush(Color.FromArgb(200, 8, 12, 18)),
				HorizontalAlignment = ((!current.HudRight) ? HorizontalAlignment.Left : HorizontalAlignment.Right),
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness((!current.HudRight) ? 24 : 0, current.HudTop, current.HudRight ? 24 : 0, 0.0),
				IsHitTestVisible = false,
				ZIndex = 1000
			};
			_host.Children.Add(_panel);
			Log.Info("HUD panel created");
			return true;
		}
		catch (Exception e)
		{
			_failed = true;
			Log.Error("HUD create failed", e);
			return false;
		}
		finally
		{
			_creating = false;
		}
	}

	private static Grid Host()
	{
		if (_host != null)
		{
			return _host;
		}
		Type type = AccessTools.TypeByName("Keen.VRage.UI.AvaloniaInterface.AvaloniaApp");
		object obj = AccessTools.Field(type, "Instance")?.GetValue(null);
		object obj2 = ((obj == null) ? null : AccessTools.Field(type, "MainWindow")?.GetValue(obj));
		_host = ((obj2 == null) ? null : (AccessTools.Field(obj2.GetType(), "TopPanel")?.GetValue(obj2) as Grid));
		return _host;
	}

	private static void Ui(Action a)
	{
		if (_failed)
		{
			return;
		}
		try
		{
			Dispatcher.UIThread.Post(() =>
			{
				try
				{
					a();
				}
				catch (Exception e2)
				{
					Log.Error("Shipyard UI", e2);
				}
			});
		}
		catch (Exception e)
		{
			Log.Error("Shipyard UI post", e);
		}
	}

	public static void Fade(bool on, string title = null, string sub = null)
	{
		Ui(() =>
		{
			Grid grid = Host();
			if (grid != null)
			{
				if (_fade == null)
				{
					_fadeTitle = new TextBlock
					{
						FontSize = 34.0,
						FontWeight = FontWeight.Light,
						Foreground = new SolidColorBrush(Colors.White),
						HorizontalAlignment = HorizontalAlignment.Center,
						LetterSpacing = 8.0
					};
					_fadeSub = new TextBlock
					{
						FontSize = 16.0,
						Foreground = new SolidColorBrush(Cyan),
						HorizontalAlignment = HorizontalAlignment.Center,
						LetterSpacing = 2.0,
						Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
					};
					Border item = new Border
					{
						Height = 1.0,
						Width = 360.0,
						Background = new SolidColorBrush(Color.FromArgb(160, Cyan.R, Cyan.G, Cyan.B)),
						Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
					};
					StackPanel stackPanel = new StackPanel
					{
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center
					};
					stackPanel.Children.Add(_fadeTitle);
					stackPanel.Children.Add(item);
					stackPanel.Children.Add(_fadeSub);
					_fade = new Border
					{
						Background = new SolidColorBrush(Color.FromRgb(3, 6, 10)),
						Child = stackPanel,
						Opacity = 0.0,
						IsHitTestVisible = false,
						ZIndex = 2000,
						HorizontalAlignment = HorizontalAlignment.Stretch,
						VerticalAlignment = VerticalAlignment.Stretch
					};
					_fadeTimer = new DispatcherTimer
					{
						Interval = TimeSpan.FromMilliseconds(16L, 0L)
					};
					_fadeTimer.Tick += (object? _, EventArgs _) =>
					{
						double opacity = _fade.Opacity;
						opacity = ((_fadeTarget > opacity) ? Math.Min(_fadeTarget, opacity + _fadeStep) : Math.Max(_fadeTarget, opacity - _fadeStep));
						_fade.Opacity = opacity;
						if (Math.Abs(opacity - _fadeTarget) < 0.001)
						{
							_fadeTimer.Stop();
							if (opacity <= 0.0)
							{
								_fade.IsVisible = false;
							}
						}
					};
				}
				if (_fade.Parent == null)
				{
					grid.Children.Add(_fade);
				}
				if (title != null)
				{
					_fadeTitle.Text = title;
				}
				_fadeSub.Text = sub ?? "";
				_fadeTarget = (on ? 1 : 0);
				_fadeStep = (on ? 0.05 : 0.025);
				_fade.IsVisible = true;
				_fadeTimer.Start();
			}
		});
	}

	public static bool TakeEditedName(out string name)
	{
		lock (RectLock)
		{
			name = _editResult;
			if (!_editDone)
			{
				return false;
			}
			_editDone = false;
			_editResult = null;
			return true;
		}
	}

	public static string ButtonAt(int cx, int cy)
	{
		var (x, y) = Palette.ToUi(cx, cy);
		lock (RectLock)
		{
			foreach (KeyValuePair<string, PixelRect> rect in Rects)
			{
				if (Contains(rect.Value, x, y))
				{
					return rect.Key;
				}
			}
		}
		return null;
	}

	private static bool Contains(PixelRect r, int x, int y)
	{
		if (r.Width > 0 && x >= r.X && y >= r.Y && x < r.X + r.Width)
		{
			return y < r.Y + r.Height;
		}
		return false;
	}

	public static void SetShipyard(ShipyardView v)
	{
		if (v == null)
		{
			HideShipyard();
			return;
		}
		string text = v.Key();
		if (text == _shipKey)
		{
			return;
		}
		_shipKey = text;
		Ui(() =>
		{
			Grid grid = Host();
			if (grid != null)
			{
				if (_ship == null)
				{
					_ship = new Border
					{
						Background = new SolidColorBrush(Color.FromArgb(222, 8, 14, 22)),
						HorizontalAlignment = HorizontalAlignment.Right,
						VerticalAlignment = VerticalAlignment.Stretch,
						Width = 372.0,
						Margin = new Thickness(0.0, 26.0, 26.0, 26.0),
						IsHitTestVisible = false,
						ZIndex = 1001
					};
					_ship.LayoutUpdated += (object? _, EventArgs _) =>
					{
						MeasureShip();
					};
				}
				if (_ship.Parent == null)
				{
					grid.Children.Add(_ship);
				}
				Border border = new Border
				{
					Height = 2.0,
					Background = new SolidColorBrush(Cyan)
				};
				Control item = Build(v);
				DockPanel dockPanel = new DockPanel();
				DockPanel.SetDock(border, Dock.Top);
				dockPanel.Children.Add(border);
				dockPanel.Children.Add(item);
				_ship.Child = dockPanel;
				_ship.IsVisible = true;
				if (v.Editing && _nameBox != null)
				{
					Dispatcher.UIThread.Post(() =>
					{
						_nameBox?.Focus();
						_nameBox?.SelectAll();
					}, DispatcherPriority.Background);
				}
				Dispatcher.UIThread.Post(MeasureShip, DispatcherPriority.Background);
			}
		});
	}

	public static void HideShipyard()
	{
		_shipKey = null;
		_editing = false;
		lock (RectLock)
		{
			Rects.Clear();
			_shipRect = default;
		}
		Ui(() =>
		{
			if (_ship != null)
			{
				_ship.IsVisible = false;
			}
			RectCtls.Clear();
		});
	}

	public static void BeginEditName()
	{
		_editing = true;
		_shipKey = null;
	}

	public static void FinishEditFromGame()
	{
		Ui(() =>
		{
			if (_editing)
			{
				EndEdit(_nameBox?.Text?.Trim());
			}
		});
	}

	private static void EndEdit(string name)
	{
		lock (RectLock)
		{
			_editResult = name;
			_editDone = true;
		}
		_editing = false;
		_shipKey = null;
	}

	private static void MeasureShip()
	{
		if (_ship == null || !_ship.IsVisible)
		{
			return;
		}
		TopLevel top = TopLevel.GetTopLevel(_ship);
		if (top == null)
		{
			return;
		}
		lock (RectLock)
		{
			_shipRect = R(_ship);
			Rects.Clear();
			foreach (KeyValuePair<string, Control> rectCtl in RectCtls)
			{
				Rects[rectCtl.Key] = R(rectCtl.Value);
			}
		}
		PixelRect R(Control c)
		{
			if (c == null || c.GetVisualRoot() == null)
			{
				return default;
			}
			Point? point = c.TranslatePoint(new Point(0.0, 0.0), top);
			if (point.HasValue)
			{
				return new PixelRect((int)point.Value.X, (int)point.Value.Y, (int)c.Bounds.Width, (int)c.Bounds.Height);
			}
			return default;
		}
	}

	private static Color LevelColor(int level)
	{
		if (level < 2)
		{
			if (level != 1)
			{
				return Colors.White;
			}
			return Amber;
		}
		return Red;
	}

	private static Control Build(ShipyardView v)
	{
		RectCtls.Clear();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(22.0, 16.0, 22.0, 18.0),
			LastChildFill = true
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Text("VIRTUAL SHIPYARD  ·  " + v.Mode, 11.0, Cyan, FontWeight.DemiBold, 2.0));
		if (v.Editing)
		{
			_nameBox = new TextBox
			{
				Text = (v.Name ?? ""),
				FontSize = 22.0,
				Foreground = Brushes.White,
				Background = new SolidColorBrush(Color.FromArgb(60, Cyan.R, Cyan.G, Cyan.B)),
				BorderBrush = new SolidColorBrush(Cyan),
				BorderThickness = new Thickness(1.0),
				MaxLength = 48,
				Margin = new Thickness(0.0, 6.0, 0.0, 4.0),
				Focusable = true,
				IsHitTestVisible = true
			};
			_nameBox.KeyDown += (object? _, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return)
				{
					EndEdit(_nameBox.Text?.Trim());
					e.Handled = true;
				}
				else if (e.Key == Key.Escape)
				{
					EndEdit(null);
					e.Handled = true;
				}
			};
			_nameBox.LostFocus += (object? _, RoutedEventArgs _) =>
			{
				if (_editing)
				{
					EndEdit(_nameBox.Text?.Trim());
				}
			};
			stackPanel.Children.Add(_nameBox);
			stackPanel.Children.Add(Text("Type a name, Enter to keep it, Escape to cancel", 10.5, Dim, FontWeight.Normal, 0.3, new Thickness(0.0, 0.0, 0.0, 10.0)));
		}
		else
		{
			_nameBox = null;
			Grid grid = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,Auto"),
				Margin = new Thickness(0.0, 4.0, 0.0, 10.0)
			};
			TextBlock item = new TextBlock
			{
				Text = (v.Name ?? ""),
				FontSize = 24.0,
				FontWeight = FontWeight.DemiBold,
				Foreground = Brushes.White,
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center
			};
			grid.Children.Add(item);
			Border border = Button("RENAME", "rename", v.Hover == "rename", primary: false, enabled: true, danger: false, small: true);
			border.VerticalAlignment = VerticalAlignment.Center;
			Grid.SetColumn(border, 1);
			grid.Children.Add(border);
			stackPanel.Children.Add(grid);
		}
		stackPanel.Children.Add(Rule());
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(Rule());
		Grid grid2 = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto"),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		TextBlock textBlock = Text((v.Cost >= 0) ? "COST" : "COST CHANGE", 11.0, Dim, FontWeight.Normal, 1.5);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		TextBlock textBlock2 = Text(((v.Cost < 0) ? "-" : "") + $"{Math.Abs(v.Cost):N0} cr", 26.0, Colors.White, FontWeight.DemiBold, 0.0);
		textBlock2.HorizontalAlignment = HorizontalAlignment.Right;
		Grid.SetColumn(textBlock2, 1);
		grid2.Children.Add(textBlock);
		grid2.Children.Add(textBlock2);
		stackPanel2.Children.Add(grid2);
		TextBlock textBlock3 = Text("FREE IN THIS SHOWCASE", 11.0, Dim, FontWeight.Normal, 1.0);
		textBlock3.HorizontalAlignment = HorizontalAlignment.Right;
		stackPanel2.Children.Add(textBlock3);
		stackPanel2.Children.Add(Spacer(12.0));
		if (v.Confirm == "load")
		{
			Border border2 = new Border
			{
				Background = new SolidColorBrush(Color.FromArgb(70, Cyan.R, Cyan.G, Cyan.B)),
				Padding = new Thickness(12.0, 10.0, 12.0, 12.0),
				CornerRadius = new CornerRadius(3.0)
			};
			StackPanel stackPanel3 = new StackPanel
			{
				Spacing = 6.0
			};
			TextBlock textBlock4 = Text(v.ConfirmText, 13.0, Colors.White, FontWeight.DemiBold, 0.0);
			textBlock4.TextWrapping = TextWrapping.Wrap;
			stackPanel3.Children.Add(textBlock4);
			if (v.LoadList == null || v.LoadList.Count == 0)
			{
				TextBlock textBlock5 = Text("No saved designs yet. Build a ship and press Save blueprint: it can be loaded here later.", 11.5, Dim, FontWeight.Normal, 0.2);
				textBlock5.TextWrapping = TextWrapping.Wrap;
				stackPanel3.Children.Add(textBlock5);
			}
			else
			{
				for (int num = 0; num < v.LoadList.Count; num++)
				{
					stackPanel3.Children.Add(ListButton(v.LoadList[num].Name, v.LoadList[num].Sub, "load:" + num, v.Hover == "load:" + num));
				}
			}
			stackPanel3.Children.Add(Button("CANCEL", "no", v.Hover == "no", primary: false));
			border2.Child = stackPanel3;
			stackPanel2.Children.Add(border2);
		}
		else if (v.Confirm != null)
		{
			Border border3 = new Border
			{
				Background = new SolidColorBrush(Color.FromArgb(70, Cyan.R, Cyan.G, Cyan.B)),
				Padding = new Thickness(12.0, 10.0, 12.0, 12.0),
				CornerRadius = new CornerRadius(3.0)
			};
			StackPanel stackPanel4 = new StackPanel
			{
				Spacing = 10.0
			};
			TextBlock textBlock6 = Text(v.ConfirmText, 14.0, Colors.White, FontWeight.DemiBold, 0.0);
			textBlock6.TextWrapping = TextWrapping.Wrap;
			stackPanel4.Children.Add(textBlock6);
			Grid grid3 = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,10,*")
			};
			Border item2 = Button(v.ConfirmYes, "yes", v.Hover == "yes", primary: true, enabled: true, v.Confirm == "discard");
			Border border4 = Button("CANCEL", "no", v.Hover == "no", primary: false);
			Grid.SetColumn(border4, 2);
			grid3.Children.Add(item2);
			grid3.Children.Add(border4);
			stackPanel4.Children.Add(grid3);
			border3.Child = stackPanel4;
			stackPanel2.Children.Add(border3);
		}
		else
		{
			stackPanel2.Children.Add(Button("LAUNCH", "pay", v.Hover == "pay", primary: true, v.CanPay));
			Grid grid4 = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,10,*"),
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			};
			Border item3 = Button("SAVE BLUEPRINT", "save", v.Hover == "save", primary: false, v.CanPay);
			Border border5 = Button("LOAD DESIGN", "load", v.Hover == "load", primary: false);
			Grid.SetColumn(border5, 2);
			grid4.Children.Add(item3);
			grid4.Children.Add(border5);
			stackPanel2.Children.Add(grid4);
			Border border6 = Button("DISCARD", "discard", v.Hover == "discard", primary: false);
			border6.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
			stackPanel2.Children.Add(border6);
		}
		if (!string.IsNullOrEmpty(v.Controls))
		{
			stackPanel2.Children.Add(Text(v.Controls, 10.5, Dim, FontWeight.Normal, 0.3, new Thickness(0.0, 10.0, 0.0, 0.0)));
		}
		DockPanel.SetDock(stackPanel2, Dock.Bottom);
		dockPanel.Children.Add(stackPanel2);
		StackPanel s = new StackPanel
		{
			Spacing = 0.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		Sections(after: false);
		if (v.Thrust.Count > 0)
		{
			Grid grid5 = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("*,Auto"),
				Margin = new Thickness(0.0, 14.0, 0.0, 6.0)
			};
			Controls children = grid5.Children;
			string t = v.ThrustTitle ?? "THRUST BY SIDE";
			Color c;
			if (v.ThrustLevel >= 2)
			{
				c = Red;
			}
			else
			{
				c = ((v.ThrustLevel == 1) ? Amber : Cyan);
			}
			children.Add(Text(t, 11.0, c, FontWeight.DemiBold, 2.0));
			if (!string.IsNullOrEmpty(v.ThrustLegend))
			{
				TextBlock textBlock7 = Text(v.ThrustLegend, 9.5, Dim, FontWeight.Normal, 0.3);
				textBlock7.VerticalAlignment = VerticalAlignment.Bottom;
				Grid.SetColumn(textBlock7, 1);
				grid5.Children.Add(textBlock7);
			}
			s.Children.Add(grid5);
			if (!string.IsNullOrEmpty(v.ThrustInfo))
			{
				s.Children.Add(Text(v.ThrustInfo, 10.5, Dim, FontWeight.Normal, 0.3, new Thickness(0.0, -2.0, 0.0, 6.0)));
			}
			Grid grid6 = new Grid
			{
				ColumnDefinitions = new ColumnDefinitions("78,26,*"),
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			};
			int num2 = 0;
			foreach (var item8 in v.Thrust)
			{
				Color color;
				if (item8.Level != 0)
				{
					color = ((item8.Level == 1) ? Amber : Cyan);
				}
				else
				{
					color = Red;
				}
				grid6.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
				Color c2;
				if (item8.Level != 0)
				{
					c2 = ((item8.Level == 1 || item8.LoadedLevel == 1) ? Amber : Dim);
				}
				else
				{
					c2 = Red;
				}
				TextBlock textBlock8 = Text(item8.Side.ToUpperInvariant(), 11.0, c2, FontWeight.Normal, 1.2, new Thickness(0.0, 4.0, 0.0, 4.0));
				TextBlock textBlock9 = Text(item8.Count.ToString(), 13.0, (item8.Count == 0) ? Red : Colors.White, FontWeight.DemiBold, 0.0);
				textBlock9.HorizontalAlignment = HorizontalAlignment.Right;
				textBlock9.Margin = new Thickness(0.0, 2.0, 8.0, 2.0);
				Grid grid7 = new Grid
				{
					VerticalAlignment = VerticalAlignment.Center,
					Height = 16.0,
					Width = 196.0,
					HorizontalAlignment = HorizontalAlignment.Left
				};
				grid7.Children.Add(new Border
				{
					Height = 4.0,
					VerticalAlignment = VerticalAlignment.Center,
					Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					CornerRadius = new CornerRadius(2.0)
				});
				bool flag = item8.LoadedBar < item8.Bar - 0.001;
				grid7.Children.Add(new Border
				{
					Height = 4.0,
					Width = Math.Max((item8.Count > 0) ? 6 : 0, 196.0 * item8.Bar),
					HorizontalAlignment = HorizontalAlignment.Left,
					VerticalAlignment = VerticalAlignment.Center,
					Background = new SolidColorBrush(flag ? Color.FromArgb(110, color.R, color.G, color.B) : color),
					CornerRadius = new CornerRadius(2.0)
				});
				if (flag)
				{
					Color color2;
					if (item8.LoadedLevel != 0)
					{
						color2 = ((item8.LoadedLevel == 1) ? Amber : Cyan);
					}
					else
					{
						color2 = Red;
					}
					grid7.Children.Add(new Border
					{
						Height = 4.0,
						Width = Math.Max((item8.Count > 0) ? 4 : 0, 196.0 * item8.LoadedBar),
						HorizontalAlignment = HorizontalAlignment.Left,
						VerticalAlignment = VerticalAlignment.Center,
						Background = new SolidColorBrush(color2),
						CornerRadius = new CornerRadius(2.0)
					});
				}
				grid7.Children.Add(new Border
				{
					Width = 1.5,
					Height = 12.0,
					HorizontalAlignment = HorizontalAlignment.Left,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(98.0, 0.0, 0.0, 0.0),
					Background = new SolidColorBrush(Color.FromArgb(170, byte.MaxValue, byte.MaxValue, byte.MaxValue))
				});
				TextBlock textBlock10 = Text(item8.Detail, 10.0, (item8.Level == 0) ? Red : Dim, FontWeight.Normal, 0.5);
				textBlock10.HorizontalAlignment = HorizontalAlignment.Right;
				textBlock10.Margin = new Thickness(0.0, -3.0, 0.0, 0.0);
				StackPanel stackPanel5 = new StackPanel
				{
					HorizontalAlignment = HorizontalAlignment.Left,
					Width = 196.0
				};
				stackPanel5.Children.Add(grid7);
				if (!string.IsNullOrEmpty(item8.Detail))
				{
					stackPanel5.Children.Add(textBlock10);
				}
				Grid.SetRow(textBlock8, num2);
				Grid.SetRow(textBlock9, num2);
				Grid.SetRow(stackPanel5, num2);
				Grid.SetColumn(textBlock9, 1);
				Grid.SetColumn(stackPanel5, 2);
				grid6.Children.Add(textBlock8);
				grid6.Children.Add(textBlock9);
				grid6.Children.Add(stackPanel5);
				num2++;
			}
			s.Children.Add(grid6);
			s.Children.Add(Text("The white mark is what each side needs in space.", 9.5, Dim, FontWeight.Normal, 0.2, new Thickness(0.0, 2.0, 0.0, 0.0)));
		}
		Sections(after: true);
		if (v.Issues.Count > 0)
		{
			int num3 = v.Issues.Max(((string Text, int Level) i) => i.Level);
			s.Children.Add(Text("ISSUES", 11.0, (num3 >= 2) ? Red : Amber, FontWeight.DemiBold, 2.0, new Thickness(0.0, 16.0, 0.0, 6.0)));
			foreach (var issue in v.Issues)
			{
				string item4 = issue.Text;
				int item5 = issue.Level;
				DockPanel dockPanel2 = new DockPanel
				{
					Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
				};
				Border border7 = new Border
				{
					Width = 3.0,
					Background = new SolidColorBrush((item5 >= 2) ? Red : Amber),
					Margin = new Thickness(0.0, 1.0, 8.0, 1.0)
				};
				DockPanel.SetDock(border7, Dock.Left);
				dockPanel2.Children.Add(border7);
				TextBlock textBlock11 = Text(item4, 13.0, (item5 >= 2) ? Red : Amber, FontWeight.Normal, 0.3);
				textBlock11.TextWrapping = TextWrapping.Wrap;
				dockPanel2.Children.Add(textBlock11);
				s.Children.Add(dockPanel2);
			}
		}
		foreach (string note in v.Notes)
		{
			TextBlock textBlock12 = Text(note, 11.0, Dim, FontWeight.Normal, 0.3, new Thickness(0.0, 6.0, 0.0, 0.0));
			textBlock12.TextWrapping = TextWrapping.Wrap;
			s.Children.Add(textBlock12);
		}
		dockPanel.ClipToBounds = true;
		s.Width = 328.0;
		s.VerticalAlignment = VerticalAlignment.Top;
		Viewbox item6 = new Viewbox
		{
			Child = s,
			Stretch = Stretch.Uniform,
			StretchDirection = StretchDirection.DownOnly,
			VerticalAlignment = VerticalAlignment.Top,
			HorizontalAlignment = HorizontalAlignment.Left
		};
		dockPanel.Children.Add(item6);
		return dockPanel;
		void Sections(bool after)
		{
			foreach (ShipyardView.Section item9 in v.Sections.Where((ShipyardView.Section x) => x.After == after))
			{
				string title = item9.Title;
				Color c3;
				if (item9.Level >= 2)
				{
					c3 = Red;
				}
				else
				{
					c3 = ((item9.Level == 1) ? Amber : Cyan);
				}
				TextBlock item7 = Text(title, 11.0, c3, FontWeight.DemiBold, 2.0, new Thickness(0.0, 10.0, 0.0, 3.0));
				s.Children.Add(item7);
				foreach (var row in item9.Rows)
				{
					s.Children.Add(StatRow(row.Label, row.Value, row.Level, row.Sub));
				}
				if (!string.IsNullOrEmpty(item9.Note))
				{
					s.Children.Add(Text(item9.Note, 9.5, Dim, FontWeight.Normal, 0.2, new Thickness(0.0, 2.0, 0.0, 0.0)));
				}
			}
		}
	}

	private static Control StatRow(string label, string value, int level, string sub)
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		Border border = new Border
		{
			Width = 3.0,
			Margin = new Thickness(0.0, 1.0, (level > 0) ? 7 : 0, 1.0),
			Background = new SolidColorBrush((level >= 2) ? Red : ((level == 1) ? Amber : Color.FromArgb(0, 0, 0, 0)))
		};
		if (level == 0)
		{
			border.Width = 0.0;
		}
		TextBlock textBlock = Text(label.ToUpperInvariant(), 11.0, (level > 0) ? LevelColor(level) : Dim, FontWeight.Normal, 1.5);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right
		};
		TextBlock textBlock2 = Text(value, 14.0, LevelColor(level), (level > 0) ? FontWeight.DemiBold : FontWeight.Normal, 0.0);
		textBlock2.HorizontalAlignment = HorizontalAlignment.Right;
		stackPanel.Children.Add(textBlock2);
		if (!string.IsNullOrEmpty(sub))
		{
			TextBlock textBlock3 = Text(sub, 10.0, Dim, FontWeight.Normal, 0.3);
			textBlock3.HorizontalAlignment = HorizontalAlignment.Right;
			textBlock3.TextAlignment = TextAlignment.Right;
			textBlock3.TextWrapping = TextWrapping.Wrap;
			textBlock3.MaxWidth = 240.0;
			stackPanel.Children.Add(textBlock3);
		}
		Grid.SetColumn(textBlock, 1);
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(border);
		grid.Children.Add(textBlock);
		grid.Children.Add(stackPanel);
		return grid;
	}

	private static Border ListButton(string name, string sub, string id, bool hover)
	{
		StackPanel stackPanel = new StackPanel();
		TextBlock item = new TextBlock
		{
			Text = name,
			FontSize = 13.0,
			FontWeight = FontWeight.DemiBold,
			Foreground = Brushes.White,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		stackPanel.Children.Add(item);
		stackPanel.Children.Add(new TextBlock
		{
			Text = sub,
			FontSize = 10.0,
			Foreground = new SolidColorBrush(Dim)
		});
		Border border = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb((byte)(hover ? 110u : 45u), Cyan.R, Cyan.G, Cyan.B)),
			BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(hover ? 255u : 110u), Cyan.R, Cyan.G, Cyan.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(3.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			Child = stackPanel
		};
		RectCtls[id] = border;
		return border;
	}

	private static Control ButtonText(string text, string key, bool small, Color fg)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = (small ? 10.0 : 12.5),
			FontWeight = FontWeight.DemiBold,
			LetterSpacing = 1.2,
			Foreground = new SolidColorBrush(fg),
			HorizontalAlignment = HorizontalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		if (string.IsNullOrEmpty(key))
		{
			return textBlock;
		}
		return new StackPanel
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			Children = 
			{
				(Control)textBlock,
				(Control)new TextBlock
				{
					Text = key,
					FontSize = 9.5,
					LetterSpacing = 1.0,
					Foreground = new SolidColorBrush(Color.FromArgb(170, fg.R, fg.G, fg.B)),
					HorizontalAlignment = HorizontalAlignment.Center
				}
			}
		};
	}

	private static Border Button(string text, string id, bool hover, bool primary, bool enabled = true, bool danger = false, bool small = false)
	{
		string key = null;
		int num = text.IndexOf("   ", StringComparison.Ordinal);
		if (num > 0)
		{
			key = text.Substring(num).Trim();
			text = text.Substring(0, num);
		}
		Color color = (danger ? Red : Cyan);
		byte a = (byte)((!enabled) ? 18u : ((!primary) ? (hover ? 90u : 40u) : (hover ? 230u : 180u)));
		Color color2 = ((primary & enabled) ? Color.FromArgb(a, color.R, color.G, color.B) : Color.FromArgb(a, color.R, color.G, color.B));
		Color fg;
		if (enabled)
		{
			if (primary)
			{
				fg = Color.FromRgb(4, 12, 20);
			}
			else
			{
				fg = (hover ? Colors.White : Color.FromRgb(210, 225, 240));
			}
		}
		else
		{
			fg = Dim;
		}
		Border border = new Border
		{
			Background = new SolidColorBrush(color2),
			BorderBrush = new SolidColorBrush(Color.FromArgb((byte)((!enabled) ? 50u : (hover ? 255u : 150u)), color.R, color.G, color.B)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(3.0),
			Padding = (small ? new Thickness(8.0, 3.0, 8.0, 3.0) : new Thickness(10.0, 9.0, 10.0, 9.0)),
			Child = ButtonText(text, key, small, fg)
		};
		if (enabled)
		{
			RectCtls[id] = border;
		}
		return border;
	}

	private static TextBlock Text(string t, double size, Color c, FontWeight w, double spacing, Thickness? margin = null)
	{
		return new TextBlock
		{
			Text = t,
			FontSize = size,
			Foreground = new SolidColorBrush(c),
			FontWeight = w,
			LetterSpacing = spacing,
			Margin = (margin ?? new Thickness(0.0))
		};
	}

	private static Border Rule()
	{
		return new Border
		{
			Height = 1.0,
			Background = new SolidColorBrush(Color.FromArgb(70, Cyan.R, Cyan.G, Cyan.B))
		};
	}

	private static Control Spacer(double h)
	{
		return new Border
		{
			Height = h
		};
	}

	private static Control Prompt(string key, string action, Color accent)
	{
		Border item = new Border
		{
			BorderBrush = new SolidColorBrush(accent),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(3.0),
			Padding = new Thickness(7.0, 2.0, 7.0, 3.0),
			Background = new SolidColorBrush(Color.FromArgb(40, accent.R, accent.G, accent.B)),
			Child = Text((key ?? "").ToUpperInvariant(), 11.0, accent, FontWeight.DemiBold, 1.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 7.0,
			Children = { (Control)item }
		};
		TextBlock textBlock = Text(action, 13.0, Colors.White, FontWeight.Normal, 0.0);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		stackPanel.Children.Add(textBlock);
		return stackPanel;
	}

	public static Control Accent(Control content, Color c, Thickness padding)
	{
		return new StackPanel
		{
			Children = 
			{
				(Control)new Border
				{
					Height = 2.0,
					Background = new SolidColorBrush(c)
				},
				(Control)new Border
				{
					Padding = padding,
					Child = content
				}
			}
		};
	}

	public static void SetControls(bool show)
	{
		_controlsOn = show;
		_hintKey = null;
		if (show)
		{
			return;
		}
		Ui(() =>
		{
			if (_controls != null)
			{
				_controls.IsVisible = false;
			}
		});
	}

	public static void SetHints(IReadOnlyList<(string Key, string Action)> rows, string title, string status, int tone)
	{
		if (!_controlsOn)
		{
			return;
		}
		string text = title + "|" + status + "|" + tone + "|" + string.Join(";", rows.Select(((string Key, string Action) r) => r.Key + r.Action));
		if (text == _hintKey)
		{
			return;
		}
		_hintKey = text;
		List<(string Key, string Action)> list = rows.ToList();
		Ui(() =>
		{
			Grid grid = Host();
			if (grid != null)
			{
				StackPanel stackPanel = new StackPanel
				{
					Spacing = 0.0
				};
				if (!string.IsNullOrEmpty(title))
				{
					Color c = ((tone == 1) ? Color.FromRgb(120, 230, 150) : ((tone == 2) ? Red : Cyan));
					TextBlock textBlock = Text(title, 12.0, c, FontWeight.DemiBold, 1.2, new Thickness(0.0, 0.0, 0.0, 2.0));
					textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
					stackPanel.Children.Add(textBlock);
					if (!string.IsNullOrEmpty(status))
					{
						TextBlock textBlock2 = Text(status, 11.0, (tone == 2) ? Red : Colors.White, FontWeight.Normal, 0.2, new Thickness(0.0, 0.0, 0.0, 8.0));
						textBlock2.TextWrapping = TextWrapping.Wrap;
						stackPanel.Children.Add(textBlock2);
					}
				}
				Grid grid2 = new Grid
				{
					ColumnDefinitions = new ColumnDefinitions("Auto,*")
				};
				int num = 0;
				foreach (var (text2, t) in list)
				{
					grid2.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
					if (text2 == null)
					{
						Border border = new Border
						{
							Height = 1.0,
							Margin = new Thickness(0.0, 5.0, 0.0, 5.0),
							Background = new SolidColorBrush(Color.FromArgb(50, byte.MaxValue, byte.MaxValue, byte.MaxValue))
						};
						Grid.SetRow(border, num);
						Grid.SetColumnSpan(border, 2);
						grid2.Children.Add(border);
						num++;
					}
					else
					{
						Border border2 = new Border
						{
							BorderBrush = new SolidColorBrush(Color.FromArgb(200, 220, 230, 240)),
							BorderThickness = new Thickness(1.0),
							CornerRadius = new CornerRadius(3.0),
							Padding = new Thickness(6.0, 1.0, 6.0, 2.0),
							Margin = new Thickness(0.0, 2.0, 10.0, 2.0),
							MinWidth = 26.0,
							Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
							HorizontalAlignment = HorizontalAlignment.Left,
							Child = new TextBlock
							{
								Text = text2.ToUpperInvariant(),
								FontSize = 10.5,
								FontWeight = FontWeight.DemiBold,
								LetterSpacing = 0.6,
								Foreground = Brushes.White,
								HorizontalAlignment = HorizontalAlignment.Center
							}
						};
						TextBlock textBlock3 = Text(t, 12.0, Color.FromRgb(215, 225, 235), FontWeight.Normal, 0.0);
						textBlock3.VerticalAlignment = VerticalAlignment.Center;
						Grid.SetRow(border2, num);
						Grid.SetRow(textBlock3, num);
						Grid.SetColumn(textBlock3, 1);
						grid2.Children.Add(border2);
						grid2.Children.Add(textBlock3);
						num++;
					}
				}
				stackPanel.Children.Add(grid2);
				if (_controls == null)
				{
					_controls = new Border
					{
						Background = new SolidColorBrush(Color.FromArgb(200, 6, 11, 18)),
						HorizontalAlignment = HorizontalAlignment.Left,
						VerticalAlignment = VerticalAlignment.Bottom,
						Margin = new Thickness(26.0, 0.0, 0.0, 26.0),
						Width = 300.0,
						IsHitTestVisible = false,
						ZIndex = 1001
					};
				}
				_controls.Child = new Border
				{
					Padding = new Thickness(14.0, 10.0, 14.0, 12.0),
					Child = stackPanel
				};
				if (_controls.Parent == null)
				{
					grid.Children.Add(_controls);
				}
				_controls.IsVisible = _controlsOn;
			}
		});
	}

	public static void SetHintSide(bool right)
	{
		Ui(() =>
		{
			if (_panel != null)
			{
				_panel.HorizontalAlignment = ((!right) ? HorizontalAlignment.Left : HorizontalAlignment.Right);
				_panel.Margin = new Thickness((!right) ? 24 : 0, Config.Current.HudTop, right ? 24 : 0, 0.0);
			}
		});
	}
}

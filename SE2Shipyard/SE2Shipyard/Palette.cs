using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HarmonyLib;

namespace SE2Shipyard;

internal static class Palette
{
	public const int PerPage = 8;

	private static List<PaletteItem> _all = new List<PaletteItem>();

	private static string _key;

	private static int _tab;

	private static int _page;

	private static int _hover = -1;

	private static string _active;

	private static bool _visible;

	private static readonly object RectLock = new object();

	private static PixelRect _panelRect;

	private static PixelRect _prev;

	private static PixelRect _next;

	private static PixelRect[] _tabRects = new PixelRect[3];

	public static readonly string[] Kinds = new string[3] { "Hull", "Hull End", "Attachment" };

	private static readonly string[] TabNames = new string[3] { "HULL", "HULL ENDS", "ATTACHMENTS" };

	private static PixelRect[] _cards = Array.Empty<PixelRect>();

	private static Border _root;

	private static Grid _host;

	private static readonly Dictionary<string, Bitmap> Thumbs = new Dictionary<string, Bitmap>();

	private static readonly HashSet<Control> HiddenToolbars = new HashSet<Control>();

	private static readonly Color Cyan = Color.FromRgb(90, 200, byte.MaxValue);

	private static readonly Color Amber = Color.FromRgb(byte.MaxValue, 190, 80);

	private static readonly Color Mint = Color.FromRgb(110, 230, 170);

	private static readonly Color Dim = Color.FromRgb(140, 160, 180);

	private static int _rectLogs;

	private static int _loggedCards = -1;

	private static double _uiW;

	private static double _uiH;

	private static Border _prevCtl;

	private static Border _nextCtl;

	private static readonly Border[] _tabCtls = new Border[3];

	private static readonly List<Control> _cardCtls = new List<Control>();

	public static bool Visible => _visible;

	public static int Tab => _tab;

	private static List<PaletteItem> TabItems => _all.Where((PaletteItem i) => Bucket(i.Kind) == KindOfTab(_tab)).ToList();

	private static int Pages => Math.Max(1, (TabItems.Count + 8 - 1) / 8);

	public static IReadOnlyList<PaletteItem> PageItems => TabItems.Skip(_page * 8).Take(8).ToList();

	public static bool CursorOver
	{
		get
		{
			if (!_visible)
			{
				return false;
			}
			var (x, y) = ToUi(ShipyardInput.Cursor.X, ShipyardInput.Cursor.Y);
			lock (RectLock)
			{
				return Contains(_panelRect, x, y);
			}
		}
	}

	private static Color AccentOf(string kind)
	{
		if (!(kind == "Hull"))
		{
			if (!(kind == "Hull End"))
			{
				return Amber;
			}
			return Mint;
		}
		return Cyan;
	}

	private static string KindOfTab(int t)
	{
		return Kinds[Math.Clamp(t, 0, Kinds.Length - 1)];
	}

	private static string Bucket(string kind)
	{
		if (!(kind == "Hull") && !(kind == "Hull End"))
		{
			return "Attachment";
		}
		return kind;
	}

	public static void Sync(IReadOnlyList<CatalogEntry> catalog)
	{
		List<CatalogEntry> source = catalog.Where((CatalogEntry c) => c.Blueprint != null).ToList();
		string text = string.Join("|", source.Select((CatalogEntry e) => e.Name + e.Kind));
		if (!(text == _key))
		{
			_key = text;
			_all = source.Select(Make).ToList();
			_page = Math.Min(_page, Pages - 1);
			Render();
		}
	}

	private static PaletteItem Make(CatalogEntry c)
	{
		List<string> list = c.Name.Split(new string[1] { " - " }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
		if (list.Count > 1 && (list[0].StartsWith("Hull", StringComparison.OrdinalIgnoreCase) || list[0].StartsWith("Attach", StringComparison.OrdinalIgnoreCase) || list[0].StartsWith("Module", StringComparison.OrdinalIgnoreCase)))
		{
			list.RemoveAt(0);
		}
		string text;
		if (list.Count <= 0)
		{
			text = c.Name;
		}
		else
		{
			text = list[list.Count - 1];
		}
		string title = text;
		string text2 = ((list.Count > 1) ? string.Join(" · ", list.Take(list.Count - 1)) : "");
		List<Port> source = c.Ports ?? new List<Port>();
		int num = source.Count((Port p) => p.Kind == PortKind.Hull);
		int num2 = source.Count((Port p) => p.Kind == PortKind.Socket);
		int num3 = source.Count((Port p) => p.Kind == PortKind.Plug);
		string text3 = string.Join("/", source.Select((Port p) => p.Size).Distinct());
		List<string> list2 = new List<string>();
		if (num > 0)
		{
			list2.Add($"{num} hull");
		}
		if (num2 > 0)
		{
			list2.Add($"{num2} mount");
		}
		if (num3 > 0)
		{
			list2.Add((num3 == 1) ? "attaches" : $"{num3} plugs");
		}
		string thumb = null;
		try
		{
			thumb = BlueprintLink.Screenshot(c.Blueprint.Id.ToString());
		}
		catch
		{
		}
		return new PaletteItem
		{
			Entry = c,
			Title = title,
			Group = text2.ToUpperInvariant(),
			Kind = c.Kind,
			Info = string.Join(" · ", list2) + ((text3.Length > 0) ? ("  (" + text3 + ")") : ""),
			Thumb = thumb
		};
	}

	private static bool Contains(PixelRect r, int x, int y)
	{
		if (r.Width > 0 && x >= r.X && y >= r.Y && x < r.X + r.Width)
		{
			return y < r.Y + r.Height;
		}
		return false;
	}

	public static int CardAt(int x, int y)
	{
		(x, y) = ToUi(x, y);
		lock (RectLock)
		{
			for (int i = 0; i < _cards.Length; i++)
			{
				if (Contains(_cards[i], x, y))
				{
					return i;
				}
			}
		}
		return -1;
	}

	public static PaletteItem ItemAt(int index)
	{
		IReadOnlyList<PaletteItem> pageItems = PageItems;
		if (index < 0 || index >= pageItems.Count)
		{
			return null;
		}
		return pageItems[index];
	}

	public static bool ClickChrome(int x, int y)
	{
		(x, y) = ToUi(x, y);
		PixelRect[] tabRects;
		PixelRect prev;
		PixelRect next;
		lock (RectLock)
		{
			tabRects = _tabRects;
			prev = _prev;
			next = _next;
		}
		for (int i = 0; i < tabRects.Length; i++)
		{
			if (Contains(tabRects[i], x, y))
			{
				SetTab(i);
				return true;
			}
		}
		if (Contains(prev, x, y))
		{
			Page(-1);
			return true;
		}
		if (Contains(next, x, y))
		{
			Page(1);
			return true;
		}
		return false;
	}

	public static void SetTab(int t)
	{
		if (t != _tab)
		{
			_tab = t;
			_page = 0;
			Render();
		}
	}

	public static void NextTab()
	{
		for (int i = 1; i <= Kinds.Length; i++)
		{
			int t = (_tab + i) % Kinds.Length;
			if (t == _tab || _all.Any((PaletteItem paletteItem) => Bucket(paletteItem.Kind) == Kinds[t]))
			{
				SetTab(t);
				break;
			}
		}
	}

	public static void Page(int d)
	{
		int num = Math.Clamp(_page + d, 0, Pages - 1);
		if (num != _page)
		{
			_page = num;
			Render();
		}
	}

	public static void SetHover(int i)
	{
		if (i != _hover)
		{
			_hover = i;
			Render();
		}
	}

	public static void SetActive(string name)
	{
		if (!(name == _active))
		{
			_active = name;
			Render();
		}
	}

	public static void Show()
	{
		_visible = true;
		Render();
	}

	public static void Hide()
	{
		_visible = false;
		_key = null;
		lock (RectLock)
		{
			_panelRect = default;
			_cards = Array.Empty<PixelRect>();
		}
		Ui(() =>
		{
			if (_root != null)
			{
				_root.IsVisible = false;
			}
			foreach (Control hiddenToolbar in HiddenToolbars)
			{
				hiddenToolbar.IsVisible = true;
			}
			HiddenToolbars.Clear();
		});
	}

	private static void Ui(Action a)
	{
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
					Log.Error("Palette UI", e2);
				}
			});
		}
		catch (Exception e)
		{
			Log.Error("Palette UI post", e);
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

	private static void Render()
	{
		if (!_visible)
		{
			return;
		}
		IReadOnlyList<PaletteItem> items = PageItems;
		int tab = _tab;
		int page = _page;
		int pages = Pages;
		int hover = _hover;
		string active = _active;
		int[] counts = Kinds.Select((string k) => _all.Count((PaletteItem i) => Bucket(i.Kind) == k)).ToArray();
		Ui(() =>
		{
			Grid grid = Host();
			if (grid != null)
			{
				HideGameToolbar(grid);
				if (_root == null)
				{
					_root = new Border
					{
						Background = new SolidColorBrush(Color.FromArgb(225, 6, 11, 18)),
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Bottom,
						Margin = new Thickness(0.0, 0.0, 0.0, 22.0),
						IsHitTestVisible = false,
						ZIndex = 1002
					};
					_root.LayoutUpdated += (object? _, EventArgs _) =>
					{
						MeasureRects();
					};
				}
				if (_root.Parent == null)
				{
					grid.Children.Add(_root);
				}
				_root.Child = Hud.Accent(Build(items, tab, page, pages, hover, active, counts), AccentOf(KindOfTab(tab)), new Thickness(16.0, 10.0, 16.0, 14.0));
				_root.IsVisible = true;
				Dispatcher.UIThread.Post(MeasureRects, DispatcherPriority.Background);
			}
		});
	}

	internal static (int X, int Y) ToUi(int x, int y)
	{
		var (num, num2) = ShipyardInput.ClientSize;
		if (num <= 0 || num2 <= 0 || _uiW <= 0.0 || _uiH <= 0.0)
		{
			return (X: x, Y: y);
		}
		return (X: (int)((double)x * _uiW / (double)num), Y: (int)((double)y * _uiH / (double)num2));
	}

	private static Control Build(IReadOnlyList<PaletteItem> items, int tab, int page, int pages, int hover, string active, int[] counts)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		for (int i = 0; i < Kinds.Length; i++)
		{
			_tabCtls[i] = TabCtl($"{TabNames[i]}  {counts[i]}", tab == i, AccentOf(Kinds[i]));
			stackPanel2.Children.Add(_tabCtls[i]);
		}
		grid.Children.Add(stackPanel2);
		TextBlock textBlock = Txt("Click a module, or drag it onto a green snap point", 11.0, Dim);
		textBlock.HorizontalAlignment = HorizontalAlignment.Center;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_prevCtl = Arrow("‹", page > 0);
		_nextCtl = Arrow("›", page < pages - 1);
		stackPanel3.Children.Add(_prevCtl);
		stackPanel3.Children.Add(Txt($"{page + 1} / {pages}", 12.0, Dim));
		stackPanel3.Children.Add(_nextCtl);
		Grid.SetColumn(stackPanel3, 2);
		grid.Children.Add(stackPanel3);
		stackPanel.Children.Add(grid);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0
		};
		_cardCtls.Clear();
		for (int j = 0; j < 8; j++)
		{
			Control item = ((j < items.Count) ? Card(items[j], j, j == hover, items[j].Entry.Name == active) : new Border
			{
				Width = 132.0,
				Height = 170.0,
				Opacity = 0.0
			});
			_cardCtls.Add(item);
			stackPanel4.Children.Add(item);
		}
		if (items.Count == 0)
		{
			stackPanel4.Children.Clear();
			_cardCtls.Clear();
			stackPanel4.Children.Add(Txt(tab switch
			{
				1 => "No hull ends yet (name a module \"Hull End - ...\").", 
				0 => "No hull modules yet. Design modules with snap points (Ctrl+H): a module grid in any world joins the library.", 
				_ => "No attachments yet.", 
			}, 13.0, Dim));
		}
		stackPanel.Children.Add(stackPanel4);
		return stackPanel;
	}

	private static Border TabCtl(string text, bool on, Color a)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new Border
		{
			Padding = new Thickness(12.0, 4.0, 12.0, 4.0),
			Child = Txt(text, 12.0, on ? Colors.White : Dim, FontWeight.DemiBold, 2.0)
		});
		stackPanel.Children.Add(new Border
		{
			Height = 2.0,
			Background = new SolidColorBrush(on ? a : Color.FromArgb(70, a.R, a.G, a.B))
		});
		return new Border
		{
			Background = new SolidColorBrush(on ? Color.FromArgb(60, a.R, a.G, a.B) : Color.FromArgb(0, 0, 0, 0)),
			Child = stackPanel
		};
	}

	private static Border Arrow(string t, bool enabled)
	{
		return new Border
		{
			Width = 26.0,
			Height = 22.0,
			CornerRadius = new CornerRadius(2.0),
			Background = new SolidColorBrush(Color.FromArgb((byte)(enabled ? 50u : 15u), Cyan.R, Cyan.G, Cyan.B)),
			Child = new TextBlock
			{
				Text = t,
				FontSize = 16.0,
				Foreground = new SolidColorBrush(enabled ? Colors.White : Dim),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, -3.0, 0.0, 0.0)
			}
		};
	}

	private static Control Card(PaletteItem it, int index, bool hover, bool active)
	{
		Color color = AccentOf(it.Kind);
		Color color2;
		if (active)
		{
			color2 = color;
		}
		else
		{
			color2 = (hover ? Color.FromArgb(230, color.R, color.G, color.B) : Color.FromArgb(60, 160, 190, 220));
		}
		Border border = new Border
		{
			Width = 132.0,
			Height = 170.0,
			CornerRadius = new CornerRadius(3.0),
			BorderBrush = new SolidColorBrush(color2),
			BorderThickness = new Thickness((!active) ? 1 : 2),
			Background = new SolidColorBrush((hover | active) ? Color.FromArgb(235, 18, 30, 44) : Color.FromArgb(220, 12, 20, 30)),
			ClipToBounds = true
		};
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid
		{
			Height = 86.0
		};
		Bitmap bitmap = Thumb(it.Thumb);
		if (bitmap != null)
		{
			grid.Children.Add(new Image
			{
				Source = bitmap,
				Stretch = Stretch.UniformToFill,
				Opacity = ((hover | active) ? 1.0 : 0.85)
			});
		}
		else
		{
			grid.Children.Add(new Border
			{
				Background = new SolidColorBrush(Color.FromArgb(90, color.R, color.G, color.B))
			});
			List<Point> list = new List<Point>();
			if (it.Kind == "Hull")
			{
				for (int i = 0; i < 6; i++)
				{
					double num = Math.PI / 6.0 + (double)i * Math.PI / 3.0;
					list.Add(new Point(26.0 + 22.0 * Math.Cos(num), 26.0 + 22.0 * Math.Sin(num)));
				}
			}
			else if (it.Kind == "Hull End")
			{
				list.AddRange(new Point[5]
				{
					new Point(4.0, 8.0),
					new Point(34.0, 8.0),
					new Point(50.0, 26.0),
					new Point(34.0, 44.0),
					new Point(4.0, 44.0)
				});
			}
			else
			{
				list.AddRange(new Point[4]
				{
					new Point(26.0, 2.0),
					new Point(50.0, 26.0),
					new Point(26.0, 50.0),
					new Point(2.0, 26.0)
				});
			}
			grid.Children.Add(new Polygon
			{
				Points = list,
				Stroke = new SolidColorBrush(Color.FromArgb(200, color.R, color.G, color.B)),
				StrokeThickness = 2.0,
				Fill = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)),
				Width = 52.0,
				Height = 52.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			});
			if (!string.IsNullOrEmpty(it.Group))
			{
				grid.Children.Add(new TextBlock
				{
					Text = it.Group.Split(' ')[0],
					FontSize = 11.0,
					FontWeight = FontWeight.DemiBold,
					Foreground = new SolidColorBrush(Colors.White),
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				});
			}
		}
		if (index < 9)
		{
			grid.Children.Add(new Border
			{
				Width = 20.0,
				Height = 20.0,
				CornerRadius = new CornerRadius(2.0),
				Margin = new Thickness(6.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Background = new SolidColorBrush(Color.FromArgb(200, 4, 8, 12)),
				BorderBrush = new SolidColorBrush(Color.FromArgb(120, color.R, color.G, color.B)),
				BorderThickness = new Thickness(1.0),
				Child = new TextBlock
				{
					Text = (index + 1).ToString(),
					FontSize = 11.0,
					FontWeight = FontWeight.DemiBold,
					Foreground = Brushes.White,
					HorizontalAlignment = HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			});
		}
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(new Border
		{
			Height = 2.0,
			Background = new SolidColorBrush(Color.FromArgb((byte)((hover | active) ? 255u : 120u), color.R, color.G, color.B))
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(9.0, 6.0, 9.0, 6.0),
			Spacing = 2.0
		};
		if (!string.IsNullOrEmpty(it.Group))
		{
			stackPanel2.Children.Add(Txt(it.Group, 10.0, color, FontWeight.DemiBold, 1.5));
		}
		TextBlock textBlock = Txt(it.Title, 13.0, Colors.White, FontWeight.DemiBold);
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.MaxHeight = 36.0;
		stackPanel2.Children.Add(textBlock);
		TextBlock textBlock2 = Txt(it.Info, 10.0, Dim);
		textBlock2.TextWrapping = TextWrapping.Wrap;
		stackPanel2.Children.Add(textBlock2);
		stackPanel.Children.Add(stackPanel2);
		border.Child = stackPanel;
		return border;
	}

	private static TextBlock Txt(string t, double size, Color c, FontWeight? w = null, double spacing = 0.0)
	{
		return new TextBlock
		{
			Text = (t ?? ""),
			FontSize = size,
			Foreground = new SolidColorBrush(c),
			FontWeight = (w ?? FontWeight.Normal),
			LetterSpacing = spacing
		};
	}

	private static Bitmap Thumb(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		if (Thumbs.TryGetValue(path, out var value))
		{
			return value;
		}
		try
		{
			using FileStream stream = File.OpenRead(path);
			value = Bitmap.DecodeToWidth(stream, 264);
		}
		catch (Exception ex)
		{
			Log.Warn("Thumbnail '" + path + "': " + ex.Message);
			value = null;
		}
		Thumbs[path] = value;
		return value;
	}

	private static void MeasureRects()
	{
		TopLevel top;
		double sc;
		if (_root != null && _root.IsVisible)
		{
			top = TopLevel.GetTopLevel(_root);
			sc = 1.0;
			if (top != null)
			{
				_uiW = top.Bounds.Width;
				_uiH = top.Bounds.Height;
			}
			PixelRect[] array = _cardCtls.Select(R).ToArray();
			lock (RectLock)
			{
				_panelRect = R(_root);
				_tabRects = _tabCtls.Select(R).ToArray();
				_prev = R(_prevCtl);
				_next = R(_nextCtl);
				_cards = array;
			}
			if (array.Length != _loggedCards && _rectLogs++ < 6)
			{
				_loggedCards = array.Length;
				var (value, value2) = ShipyardInput.ClientSize;
				Log.Info($"Palette at {_panelRect} in UI {_uiW:0}x{_uiH:0} (window {value}x{value2}), {array.Length} cards, first {((array.Length != 0) ? array[0].ToString() : "-")}");
			}
		}
		PixelRect R(Control c)
		{
			if (c == null || top == null || c.GetVisualRoot() == null)
			{
				return default;
			}
			Point? point = c.TranslatePoint(new Point(0.0, 0.0), top);
			if (!point.HasValue)
			{
				return default;
			}
			return new PixelRect((int)(point.Value.X * sc), (int)(point.Value.Y * sc), (int)(c.Bounds.Width * sc), (int)(c.Bounds.Height * sc));
		}
	}

	private static void HideGameToolbar(Grid host)
	{
		try
		{
			foreach (Visual visualDescendant in ((host.GetVisualRoot() as Visual) ?? host).GetVisualDescendants())
			{
				if (!(visualDescendant is Control { IsVisible: not false } control) || control == _root || HiddenToolbars.Contains(control))
				{
					continue;
				}
				Type type = control.GetType();
				bool flag = ((type.Namespace ?? "").StartsWith("Keen.Game2.Client.UI.HUD", StringComparison.Ordinal) && !type.Name.EndsWith("Item", StringComparison.Ordinal)) || type.Name.Contains("ControlHints", StringComparison.Ordinal);
				if (!flag)
				{
					bool flag2;
					switch (type.Name)
					{
					case "MissionScreen":
					case "OnboardingTooltipsScreen":
					case "TutorialOverlayScreen":
					case "DamageOverlayScreen":
					case "AlphaBannerOverlayScreen":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				if (flag && !(type.Name == "HUDNotificationsScreen"))
				{
					control.IsVisible = false;
					HiddenToolbars.Add(control);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Hiding the HUD: " + ex.Message);
		}
	}

	public static void RefreshHud()
	{
		if (!_visible)
		{
			return;
		}
		Ui(() =>
		{
			Grid grid = Host();
			if (grid != null)
			{
				HideGameToolbar(grid);
			}
		});
	}
}

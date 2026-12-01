using System;
using System.Collections.Generic;
using System.Linq;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.Game2.Simulation.GameSystems.BlockPlacement;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Render;
using Keen.VRage.Library.Mathematics;

namespace SE2Shipyard;

internal static class Gizmos
{
	private struct Line
	{
		public Vector3D A;

		public Vector3D B;

		public ColorSRGB C;

		public ColorSRGB C2;

		public float T;

		public UI3DSessionComponent.DepthBehavior D;
	}

	private struct Quad
	{
		public Vector3D P0;

		public Vector3D P1;

		public Vector3D P2;

		public Vector3D P3;

		public ColorSRGB C0;

		public ColorSRGB C1;

		public ColorSRGB C2;

		public ColorSRGB C3;
	}

	private struct Text
	{
		public Vector3D P;

		public string S;

		public ColorSRGB C;

		public float Scale;

		public int Prio;
	}

	private enum Style
	{
		Marker,
		Square,
		Full,
		Cross
	}

	private struct Box
	{
		public OrientedBoundingBoxD B;

		public ColorSRGB C;

		public float T;

		public float Corner;

		public float Dash;

		public float Face;
	}

	private static List<Quad> _quads = new List<Quad>();

	private static List<Quad> _nextQuads = new List<Quad>();

	private static List<Line> _lines = new List<Line>();

	private static List<Line> _nextLines = new List<Line>();

	private static List<Text> _texts = new List<Text>();

	private static List<Text> _nextTexts = new List<Text>();

	private static readonly object Lock = new object();

	private static bool _loggedDraw;

	private static readonly ColorSRGB HullC = new ColorSRGB(0, 220, 255);

	private static readonly ColorSRGB SocketC = new ColorSRGB(255, 150, 0);

	private static readonly ColorSRGB PlugC = new ColorSRGB(90, 255, 90);

	private static readonly ColorSRGB MatedC = new ColorSRGB(140, 140, 140, 110);

	private static readonly ColorSRGB Highlight = new ColorSRGB(255, 255, 60);

	private static readonly ColorSRGB Ghost = new ColorSRGB(255, 255, 255, 140);

	private static readonly ColorSRGB Bad = new ColorSRGB(255, 50, 50);

	private static readonly ColorSRGB Preview = new ColorSRGB(255, 255, 255, 220);

	private static readonly ColorSRGB Good = new ColorSRGB(90, 235, 120);

	private static ulong _flashUntil;

	private static List<Box> _boxes = new List<Box>();

	private static List<Box> _nextBoxes = new List<Box>();

	private static readonly ColorSRGB ModuleC = new ColorSRGB(80, 200, 255);

	private static readonly ColorSRGB CoreC = new ColorSRGB(200, 200, 200, 200);

	private static readonly ColorSRGB MovingC = new ColorSRGB(255, 160, 40);

	private static readonly ColorSRGB HoverC = new ColorSRGB(90, 210, 255);

	private static readonly ColorSRGB CoreHoverC = new ColorSRGB(225, 232, 240);

	private static readonly ColorSRGB SelectC = new ColorSRGB(255, 176, 64);

	private static readonly ColorSRGB SubtleC = new ColorSRGB(200, 210, 220);

	private static readonly object[] _fadeKey = new object[2];

	private static readonly int[] _fadeFrames = new int[2];

	public static (bool Valid, WorldTransform Frame, double Cx, double Cz, double Floor, double Half, double Top) Room;

	private static UI3DSessionComponent.DepthBehavior _depth;

	private static ColorSRGB KindColor(PortKind k, byte alpha = byte.MaxValue)
	{
		ColorSRGB colorSRGB = k switch
		{
			PortKind.Hull => HullC, 
			PortKind.Socket => SocketC, 
			_ => PlugC, 
		};
		return new ColorSRGB(colorSRGB.R, colorSRGB.G, colorSRGB.B, alpha);
	}

	public static void FlashRefusal()
	{
		_flashUntil = SnapSystem.Frame + 24;
	}

	private static ColorSRGB A(ColorSRGB c, double a)
	{
		return new ColorSRGB(c.R, c.G, c.B, (byte)Math.Clamp(a * 255.0, 0.0, 255.0));
	}

	private static double Ease(double t)
	{
		return 1.0 - Math.Pow(1.0 - Math.Clamp(t, 0.0, 1.0), 3.0);
	}

	private static OrientedBoundingBoxD ModuleBox(ShipModule m, WorldTransform wt, double grow)
	{
		OrientedBoundingBoxD result = CubeGridCoords.GridToWorldOriented(m.Bounds, wt);
		result.HalfExtent = new Vector3D(result.HalfExtent.X + grow, result.HalfExtent.Y + grow, result.HalfExtent.Z + grow);
		return result;
	}

	private static void AddModuleHighlight(ShipModule m, bool selected)
	{
		WorldTransform wt = SnapMath.GridTransform(m.Grid);
		double num = (double)SnapSystem.Frame / 60.0;
		object obj = ((object)m.Instance) ?? ((object)m.Grid);
		if (obj != _fadeKey[selected ? 1u : 0u])
		{
			_fadeKey[selected ? 1u : 0u] = obj;
			_fadeFrames[selected ? 1u : 0u] = 0;
		}
		double num2 = Ease((double)(++_fadeFrames[selected ? 1u : 0u]) / 9.0);
		ColorSRGB c;
		if (selected)
		{
			c = SelectC;
		}
		else
		{
			c = (m.IsCore ? CoreHoverC : HoverC);
		}
		double num3 = (selected ? (0.5 + 0.5 * Math.Sin(num * Math.PI * 2.0 * 1.6)) : (0.5 + 0.5 * Math.Sin(num * Math.PI * 2.0 * 0.5)));
		double grow = 0.12 + (selected ? (0.06 * num3) : 0.0) + 0.25 * (1.0 - num2);
		_nextBoxes.Add(new Box
		{
			B = ModuleBox(m, wt, grow),
			C = A(c, num2 * (selected ? 0.95 : 0.8)),
			T = Config.Current.LineThickness * (selected ? 1.15f : 0.9f),
			Corner = (selected ? 0.22f : 0.16f),
			Dash = (selected ? 0.35f : 0f),
			Face = (float)(num2 * (selected ? (0.1 + 0.08 * num3) : (m.IsCore ? 0.03 : (0.05 + 0.025 * num3))))
		});
		if (m.Instance != null)
		{
			GridAssembly gridAssembly = Assemblies.Of(m.Grid, create: false);
			if (gridAssembly != null)
			{
				HashSet<string> hashSet = new HashSet<string>(gridAssembly.Mated);
				foreach (PortDto port2 in gridAssembly.Ports)
				{
					if (!(port2.Module != m.Instance.Id))
					{
						Port port = port2.ToPort();
						if (hashSet.Contains(port.Key))
						{
							AddRing(port, wt, A(c, num2), Config.Current.LineThickness * 0.9f);
						}
					}
				}
			}
		}
		double s = 0.6 + 0.25 * (1.0 - num2);
		Vector3D p = SnapMath.LocalHalfToWorld(new V3(m.Bounds.Min.X + m.Bounds.Max.X, 2 * m.Bounds.Max.Y + 1, m.Bounds.Min.Z + m.Bounds.Max.Z), wt);
		Vector3D d = SnapMath.Dir(new V3(0, 1, 0), wt);
		string s2;
		if (selected)
		{
			s2 = (Builder.Carrying ? "Moving · " : "Selected · ") + m.Name;
		}
		else
		{
			s2 = (m.IsCore ? (m.Name + " (core)") : m.Name);
		}
		Config current2 = Config.Current;
		if (!Shipyard.Active)
		{
			_nextTexts.Add(new Text
			{
				P = Add(p, d, s),
				S = s2,
				C = A(c, num2),
				Scale = current2.LabelScale * 1f,
				Prio = 10
			});
		}
	}

	private static void AddRing(Port p, WorldTransform wt, ColorSRGB col, float thick)
	{
		_depth = UI3DSessionComponent.DepthBehavior.Both;
		Vector3D p2 = Add(SnapMath.LocalHalfToWorld(p.Pos, wt), SnapMath.Dir(p.Normal, wt), 0.04);
		Vector3D d = SnapMath.Dir(p.Up, wt);
		Vector3D d2 = SnapMath.Dir(V3.Cross(p.Normal, p.Up), wt);
		double num = Math.Min(0.6, (double)Config.Current.SizeMeters(p.Size) * 0.18);
		Vector3D a = default;
		for (int i = 0; i <= 8; i++)
		{
			double num2 = (double)i * Math.PI / 4.0;
			Vector3D vector3D = Add(Add(p2, d, Math.Cos(num2) * num), d2, Math.Sin(num2) * num);
			if (i > 0)
			{
				AddLine(a, vector3D, col, thick);
			}
			a = vector3D;
		}
	}

	private static void BuildBuilder(Config cfg, Aim aim, bool pasting)
	{
		ShipModule selectedModule = Builder.SelectedModule;
		if (selectedModule != null)
		{
			AddModuleHighlight(selectedModule, selected: true);
		}
		if (Builder.Carrying || PasteSnap.PasteActive)
		{
			if (pasting)
			{
				BuildPaste(cfg, aim);
			}
			return;
		}
		ShipModule hover = Builder.Hover;
		if (hover != null && (selectedModule == null || (((object)hover.Instance) ?? ((object)hover.Grid)) != (((object)selectedModule.Instance) ?? ((object)selectedModule.Grid))))
		{
			AddModuleHighlight(hover, selected: false);
		}
		else if (hover == null)
		{
			_fadeKey[0] = null;
		}
		if (selectedModule == null)
		{
			_fadeKey[1] = null;
		}
		foreach (CubeGridComponent item in Builder.Editable)
		{
			if (item.GridClosing)
			{
				continue;
			}
			WorldTransform wt = SnapMath.GridTransform(item);
			foreach (var item2 in SnapSystem.PortsOf(item))
			{
				var (port, _, _) = item2;
				if (!item2.Mated)
				{
					Vector3D vector3D = SnapMath.LocalHalfToWorld(port.Pos, wt);
					if (!(Dist(vector3D, aim.Origin) > (double)(OrbitCam.Active ? 2500f : cfg.ShowPortsDistance)) && FacesCamera(port, wt, vector3D, aim.Origin))
					{
						AddPort(port, wt, KindColor(port.Kind, 120), cfg.LineThickness * 0.5f, Style.Marker, UI3DSessionComponent.DepthBehavior.InFront);
					}
				}
			}
		}
	}

	public static void Build()
	{
		_nextLines.Clear();
		_nextTexts.Clear();
		Config current = Config.Current;
		Aim aim = SnapSystem.Aim;
		bool flag = PasteSnap.PasteActive && PasteSnap.ModulePortCount > 0 && current.ShowPortsWhilePasting && !SnapSystem.EditorOn;
		_nextBoxes.Clear();
		_nextQuads.Clear();
		if (Shipyard.Active)
		{
			BuildShipyard(current);
		}
		if (aim.Valid && Builder.Active)
		{
			BuildBuilder(current, aim, flag);
		}
		else if (aim.Valid && (SnapSystem.EditorOn | flag))
		{
			if (flag)
			{
				BuildPaste(current, aim);
			}
			else
			{
				BuildEditor(current, aim);
			}
		}
		Declutter(aim);
		lock (Lock)
		{
			List<Line> nextLines = _nextLines;
			List<Line> lines = _lines;
			_lines = nextLines;
			_nextLines = lines;
			List<Text> nextTexts = _nextTexts;
			List<Text> texts = _texts;
			_texts = nextTexts;
			_nextTexts = texts;
			List<Box> nextBoxes = _nextBoxes;
			List<Box> boxes = _boxes;
			_boxes = nextBoxes;
			_nextBoxes = boxes;
			List<Quad> nextQuads = _nextQuads;
			List<Quad> quads = _quads;
			_quads = nextQuads;
			_nextQuads = quads;
		}
	}

	private static void BuildPaste(Config cfg, Aim aim)
	{
		SnapResult current = PasteSnap.Current;
		IEnumerable<CubeGridComponent> enumerable;
		if (!Builder.Active)
		{
			IEnumerable<CubeGridComponent> keys = SnapSystem.KnownGrids.Keys;
			enumerable = keys;
		}
		else
		{
			enumerable = Builder.SnapTargets;
		}
		foreach (CubeGridComponent item in enumerable)
		{
			if (item.GridClosing)
			{
				continue;
			}
			WorldTransform wt = SnapMath.GridTransform(item);
			foreach (var (port, flag, design) in SnapSystem.PortsOf(item))
			{
				if (flag || Builder.IsMovingPort(item, port, design))
				{
					continue;
				}
				bool flag2 = false;
				foreach (Port modulePort in PasteSnap.ModulePorts)
				{
					if (Port.Compatible(modulePort, port))
					{
						flag2 = true;
						break;
					}
				}
				if (!flag2)
				{
					continue;
				}
				Vector3D vector3D = SnapMath.LocalHalfToWorld(port.Pos, wt);
				if (Dist(vector3D, aim.Origin) > (double)(OrbitCam.Active ? 2500f : cfg.ShowPortsDistance))
				{
					continue;
				}
				bool num = current != null && current.Grid == item && current.Host.Key == port.Key;
				bool flag3 = SnapSystem.Frame < _flashUntil;
				if (num)
				{
					if (!current.Valid)
					{
						AddPort(port, wt, Bad, cfg.LineThickness * (flag3 ? 2.2f : 1.4f), Style.Cross, UI3DSessionComponent.DepthBehavior.Both);
						continue;
					}
					bool flag4 = PasteSnap.LastCanPlace == BuildResultEnum.Success;
					AddPort(port, wt, flag4 ? Good : Bad, cfg.LineThickness * 1.4f, flag4 ? Style.Full : Style.Cross, UI3DSessionComponent.DepthBehavior.Both, "");
				}
				else if (FacesCamera(port, wt, vector3D, aim.Origin) && PasteSnap.Fits(item, port))
				{
					Style style = ((RayDistance(vector3D, aim) < OrbitCam.SnapTolerance(Dist(vector3D, aim.Origin)) * 2.5) ? Style.Square : Style.Marker);
					AddPort(port, wt, KindColor(port.Kind, (byte)((style == Style.Square) ? 190 : 130)), cfg.LineThickness * 0.6f, style, UI3DSessionComponent.DepthBehavior.InFront);
				}
			}
		}
		if (SnapSystem.Frame < _flashUntil && current == null && aim.Valid)
		{
			_depth = UI3DSessionComponent.DepthBehavior.Both;
			Vector3D hitPos = aim.HitPos;
			double num2 = 0.5;
			AddLine(new Vector3D(hitPos.X - num2, hitPos.Y - num2, hitPos.Z), new Vector3D(hitPos.X + num2, hitPos.Y + num2, hitPos.Z), Bad, cfg.LineThickness * 2f);
			AddLine(new Vector3D(hitPos.X - num2, hitPos.Y + num2, hitPos.Z), new Vector3D(hitPos.X + num2, hitPos.Y - num2, hitPos.Z), Bad, cfg.LineThickness * 2f);
			AddLine(new Vector3D(hitPos.X, hitPos.Y - num2, hitPos.Z - num2), new Vector3D(hitPos.X, hitPos.Y + num2, hitPos.Z + num2), Bad, cfg.LineThickness * 2f);
			AddLine(new Vector3D(hitPos.X, hitPos.Y + num2, hitPos.Z - num2), new Vector3D(hitPos.X, hitPos.Y - num2, hitPos.Z + num2), Bad, cfg.LineThickness * 2f);
		}
	}

	private static void BuildEditor(Config cfg, Aim aim)
	{
		SnapSystem.EditTarget editTarget = SnapSystem.EditorTarget();
		foreach (CubeGridComponent key in SnapSystem.KnownGrids.Keys)
		{
			if (key.GridClosing)
			{
				continue;
			}
			WorldTransform wt = SnapMath.GridTransform(key);
			foreach (var item4 in SnapSystem.PortsOf(key))
			{
				Port item = item4.Port;
				bool item2 = item4.Mated;
				bool item3 = item4.Design;
				Vector3D vector3D = SnapMath.LocalHalfToWorld(item.Pos, wt);
				if (!(Dist(vector3D, aim.Origin) > (double)(OrbitCam.Active ? 2500f : cfg.ShowPortsDistance)))
				{
					if (editTarget.Existing != null && editTarget.Existing == item && editTarget.Grid == key)
					{
						AddPort(item, wt, Highlight, cfg.LineThickness * 1.4f, Style.Full, UI3DSessionComponent.DepthBehavior.Both);
						continue;
					}
					if (item2)
					{
						AddPort(item, wt, MatedC, cfg.LineThickness * 0.5f, Style.Marker, UI3DSessionComponent.DepthBehavior.InFront);
						continue;
					}
					bool flag = FacesCamera(item, wt, vector3D, aim.Origin);
					AddPort(item, wt, KindColor(item.Kind, (byte)(item3 ? 220 : 130)), cfg.LineThickness * 0.7f, flag ? Style.Square : Style.Marker, UI3DSessionComponent.DepthBehavior.InFront);
				}
			}
		}
		if (editTarget.Valid && editTarget.Existing == null)
		{
			WorldTransform wt2 = SnapMath.GridTransform(editTarget.Grid);
			Port port = new Port
			{
				Kind = SnapSystem.BrushKind,
				Size = SnapSystem.BrushSize,
				Pos = editTarget.FacePos,
				Normal = editTarget.Normal,
				Up = Port.DefaultUp(editTarget.Normal)
			};
			AddPort(port, wt2, Ghost, cfg.LineThickness * 0.8f, Style.Full, UI3DSessionComponent.DepthBehavior.Both, "+ " + port.Label);
		}
	}

	private static void Declutter(Aim aim)
	{
		if (_nextTexts.Count < 2 || !aim.Valid)
		{
			return;
		}
		Vector3D dir = aim.Dir;
		Vector3D a = Cross(b: new Vector3D(0.0, 1.0, 0.0), a: dir);
		if (Len(a) < 0.001)
		{
			a = Cross(dir, new Vector3D(1.0, 0.0, 0.0));
		}
		a = Norm(a);
		Vector3D vector3D = Norm(Cross(a, dir));
		List<(double, double, double, double)> list = new List<(double, double, double, double)>();
		List<Text> list2 = new List<Text>();
		foreach (Text item in _nextTexts.OrderByDescending((Text t) => t.Prio))
		{
			Vector3D vector3D2 = new Vector3D(item.P.X - aim.Origin.X, item.P.Y - aim.Origin.Y, item.P.Z - aim.Origin.Z);
			double num = vector3D2.X * dir.X + vector3D2.Y * dir.Y + vector3D2.Z * dir.Z;
			if (num <= 0.1)
			{
				continue;
			}
			double num2 = (vector3D2.X * a.X + vector3D2.Y * a.Y + vector3D2.Z * a.Z) / num;
			double num3 = (vector3D2.X * vector3D.X + vector3D2.Y * vector3D.Y + vector3D2.Z * vector3D.Z) / num;
			double num4 = 0.022 * (double)item.Scale;
			double num5 = Math.Max(0.02, (double)(item.S?.Length ?? 0) * 0.0105 * (double)item.Scale);
			bool flag = false;
			foreach (var item2 in list)
			{
				if (Math.Abs(num2 - item2.Item1) < (num5 + item2.Item3) / 2.0 && Math.Abs(num3 - item2.Item2) < (num4 + item2.Item4) / 2.0)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				list.Add((num2, num3, num5, num4));
				list2.Add(item);
			}
		}
		_nextTexts.Clear();
		_nextTexts.AddRange(list2);
	}

	private static Vector3D Cross(Vector3D a, Vector3D b)
	{
		return new Vector3D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
	}

	private static double Len(Vector3D a)
	{
		return Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
	}

	private static Vector3D Norm(Vector3D a)
	{
		double num = Len(a);
		if (!(num < 1E-09))
		{
			return new Vector3D(a.X / num, a.Y / num, a.Z / num);
		}
		return a;
	}

	private static ColorSRGB Holo(byte a)
	{
		return new ColorSRGB(90, 200, 255, (int)a);
	}

	private static ColorSRGB Soft(byte a)
	{
		return new ColorSRGB(220, 240, 255, (int)a);
	}

	private static void BuildShipyard(Config cfg)
	{
		ShipStats stats = Shipyard.Stats;
		CubeGridComponent ship = Builder.Ship;
		if (stats == null || ship == null || ship.GridClosing || stats.Blocks == 0)
		{
			BuildEmptyStage();
			return;
		}
		WorldTransform wt = SnapMath.GridTransform(ship);
		double num = ((double)stats.Min.X - 0.5) * 0.25;
		double num2 = ((double)stats.Max.X + 0.5) * 0.25;
		double num3 = ((double)stats.Min.Y - 0.5) * 0.25;
		double num4 = ((double)stats.Max.Y + 0.5) * 0.25;
		double num5 = ((double)stats.Min.Z - 0.5) * 0.25;
		double num6 = ((double)stats.Max.Z + 0.5) * 0.25;
		double cx = (num + num2) / 2.0;
		double cz = (num5 + num6) / 2.0;
		double py = num3 - Math.Max(6.0, (num4 - num3) * 0.6);
		double r = Math.Max(num2 - num, num6 - num5) * 0.62 + 3.0;
		SetRoom(wt, cx, py, cz, r);
		DrawRoom(L, cx, py, cz, r);
		DrawStage(L, cx, py, cz, r, num4 + 2.0);
		_depth = UI3DSessionComponent.DepthBehavior.InFront;
		ColorSRGB c = Soft(170);
		double num7 = (num2 - num) * 0.14;
		double num8 = (num4 - num3) * 0.14;
		double num9 = (num6 - num5) * 0.14;
		double[] array = new double[2] { num, num2 };
		foreach (double num10 in array)
		{
			double[] array2 = new double[2] { num3, num4 };
			foreach (double num11 in array2)
			{
				double[] array3 = new double[2] { num5, num6 };
				foreach (double num12 in array3)
				{
					Vector3D a = L(num10, num11, num12);
					AddLine(a, L(num10 + ((num10 == num) ? num7 : (0.0 - num7)), num11, num12), c, 2f);
					AddLine(a, L(num10, num11 + ((num11 == num3) ? num8 : (0.0 - num8)), num12), c, 2f);
					AddLine(a, L(num10, num11, num12 + ((num12 == num5) ? num9 : (0.0 - num9))), c, 2f);
				}
			}
		}
		Dir(wt, 0.0, 1.0, 0.0);
		Vector3D tickDir = Dir(wt, 1.0, 0.0, 0.0);
		Vector3D tickDir2 = Dir(wt, 0.0, 0.0, 1.0);
		Dim(L(num, num3, num6 + 1.0), L(num2, num3, num6 + 1.0), tickDir2, num2 - num);
		Dim(L(num2 + 1.0, num3, num5), L(num2 + 1.0, num3, num6), tickDir, num6 - num5);
		Dim(L(num2 + 1.0, num3, num6 + 1.0), L(num2 + 1.0, num4, num6 + 1.0), tickDir, num4 - num3);
		double num13 = (Math.Sin((double)SnapSystem.Frame / 60.0 * Math.PI * 2.0 / 6.0) + 1.0) / 2.0;
		double y = num3 + (num4 - num3) * num13;
		double num14 = 0.6;
		ColorSRGB c2 = Holo(110);
		Vector3D vector3D = L(num - num14, y, num5 - num14);
		Vector3D vector3D2 = L(num2 + num14, y, num5 - num14);
		Vector3D vector3D3 = L(num2 + num14, y, num6 + num14);
		Vector3D vector3D4 = L(num - num14, y, num6 + num14);
		AddLine(vector3D, vector3D2, c2, 1.5f);
		AddLine(vector3D2, vector3D3, c2, 1.5f);
		AddLine(vector3D3, vector3D4, c2, 1.5f);
		AddLine(vector3D4, vector3D, c2, 1.5f);
		void Dim(Vector3D vector3D5, Vector3D b, Vector3D vector3D6, double len)
		{
			ColorSRGB c3 = Holo(200);
			AddLine(vector3D5, b, c3, 1.5f);
			AddLine(vector3D5, vector3D5 + vector3D6 * 0.6, c3, 1.5f);
			AddLine(b, b + vector3D6 * 0.6, c3, 1.5f);
			Vector3D p = new Vector3D((vector3D5.X + b.X) / 2.0, (vector3D5.Y + b.Y) / 2.0, (vector3D5.Z + b.Z) / 2.0) + vector3D6 * 0.9;
			_nextTexts.Add(new Text
			{
				P = p,
				S = $"{len:0.0} m",
				C = Soft(230),
				Scale = cfg.LabelScale * 0.9f
			});
		}
		Vector3D L(double x, double y2, double z)
		{
			return WorldTransform.Transform(new Vector3D(x, y2, z), in wt);
		}
	}

	private static void BuildEmptyStage()
	{
		Vector3D origin = Shipyard.Origin;
		WorldTransform wt = new WorldTransform(origin, Shipyard.StageOrientation);
		SetRoom(wt, 0.0, -10.0, 0.0, 14.0);
		DrawRoom(L, 0.0, -10.0, 0.0, 14.0);
		DrawStage(L, 0.0, -10.0, 0.0, 14.0, 10.0);
		Vector3D L(double x, double y, double z)
		{
			return WorldTransform.Transform(new Vector3D(x, y, z), in wt);
		}
	}

	private static void AddQuad(Vector3D p0, ColorSRGB c0, Vector3D p1, ColorSRGB c1, Vector3D p2, ColorSRGB c2, Vector3D p3, ColorSRGB c3)
	{
		_nextQuads.Add(new Quad
		{
			P0 = p0,
			P1 = p1,
			P2 = p2,
			P3 = p3,
			C0 = c0,
			C1 = c1,
			C2 = c2,
			C3 = c3
		});
	}

	private static ColorSRGB Mix(ColorSRGB a, ColorSRGB b, double t)
	{
		t = Math.Clamp(t, 0.0, 1.0);
		return new ColorSRGB((int)((double)(int)a.R + (double)(b.R - a.R) * t), (int)((double)(int)a.G + (double)(b.G - a.G) * t), (int)((double)(int)a.B + (double)(b.B - a.B) * t), (int)((double)(int)a.A + (double)(b.A - a.A) * t));
	}

	private static double RoomHalf(double R)
	{
		return Math.Max(Math.Max(Config.Current.HangarSize / 2f, R * 5.0), Shipyard.EyeDistance + 60.0);
	}

	private static void SetRoom(WorldTransform wt, double cx, double py, double cz, double R)
	{
		double num = RoomHalf(R);
		double num2 = py - 0.25;
		Room = (Valid: true, Frame: wt, Cx: cx, Cz: cz, Floor: num2, Half: num, Top: num2 + num * 1.2);
	}

	private static void DrawRoom(Func<double, double, double, Vector3D> L, double cx, double py, double cz, double R)
	{
		double H = RoomHalf(R);
		double num = py - 0.25;
		double num2 = num + H * 1.2;
		ColorSRGB floorGlow = new ColorSRGB(24, 44, 64);
		ColorSRGB floorEdge = new ColorSRGB(7, 11, 17);
		ColorSRGB a = new ColorSRGB(18, 34, 50);
		ColorSRGB b = new ColorSRGB(3, 5, 9);
		ColorSRGB colorSRGB = new ColorSRGB(2, 4, 7);
		int num3 = 10;
		for (int i = 0; i < num3; i++)
		{
			for (int j = 0; j < num3; j++)
			{
				double num4 = cx - H + 2.0 * H * (double)i / (double)num3;
				double num5 = cx - H + 2.0 * H * (double)(i + 1) / (double)num3;
				double num6 = cz - H + 2.0 * H * (double)j / (double)num3;
				double num7 = cz - H + 2.0 * H * (double)(j + 1) / (double)num3;
				AddQuad(L(num4, num, num6), FC(num4, num6), L(num5, num, num6), FC(num5, num6), L(num5, num, num7), FC(num5, num7), L(num4, num, num7), FC(num4, num7));
			}
		}
		double[] array = new double[6] { 0.0, 0.04, 0.12, 0.3, 0.6, 1.0 };
		(double, double)[] array2 = new (double, double)[4]
		{
			(cx - H, cz - H),
			(cx + H, cz - H),
			(cx + H, cz + H),
			(cx - H, cz + H)
		};
		for (int k = 0; k < 4; k++)
		{
			(double, double) tuple = array2[k];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			(double, double) tuple2 = array2[(k + 1) % 4];
			double item3 = tuple2.Item1;
			double item4 = tuple2.Item2;
			for (int l = 0; l < array.Length - 1; l++)
			{
				double arg = num + (num2 - num) * array[l];
				double arg2 = num + (num2 - num) * array[l + 1];
				ColorSRGB colorSRGB2 = Mix(a, b, Math.Pow(array[l], 0.6));
				ColorSRGB colorSRGB3 = Mix(a, b, Math.Pow(array[l + 1], 0.6));
				AddQuad(L(item, arg, item2), colorSRGB2, L(item3, arg, item4), colorSRGB2, L(item3, arg2, item4), colorSRGB3, L(item, arg2, item2), colorSRGB3);
			}
			_depth = UI3DSessionComponent.DepthBehavior.InFront;
			AddLine(L(item, num + 0.3, item2), L(item3, num + 0.3, item4), Holo(90), 2f);
			double num8 = Math.Sqrt((item3 - item) * (item3 - item) + (item4 - item2) * (item4 - item2));
			int num9 = Math.Max(4, (int)(num8 / 12.0));
			for (int m = 1; m < num9; m++)
			{
				double num10 = (double)m / (double)num9;
				double arg3 = item + (item3 - item) * num10;
				double arg4 = item2 + (item4 - item2) * num10;
				AddLine(L(arg3, num, arg4), L(arg3, num + (num2 - num) * 0.45, arg4), Holo(28), Holo(0), 1f);
			}
		}
		AddQuad(L(cx - H, num2, cz - H), colorSRGB, L(cx + H, num2, cz - H), colorSRGB, L(cx + H, num2, cz + H), colorSRGB, L(cx - H, num2, cz + H), colorSRGB);
		ColorSRGB FC(double x, double z)
		{
			return Mix(floorGlow, floorEdge, Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)) / H);
		}
	}

	private static Vector3D Dir(WorldTransform wt, double x, double y, double z)
	{
		return WorldTransform.TransformDirection(new Vector3D(x, y, z), wt);
	}

	private static void DrawStage(Func<double, double, double, Vector3D> L, double cx, double py, double cz, double R, double top)
	{
		_depth = UI3DSessionComponent.DepthBehavior.InFront;
		double num = (double)SnapSystem.Frame / 60.0;
		Circle(R, Holo(190), 2.5f);
		Circle(R * 0.97, Holo(70), 1.2f);
		Circle(R * 0.66, Holo(60), 1f, 48);
		Circle(R * 0.33, Holo(45), 1f, 32);
		double num2 = num * 0.08;
		for (int i = 0; i < 72; i++)
		{
			double num3 = num2 + (double)i * Math.PI * 2.0 / 72.0;
			double num4 = ((i % 6 == 0) ? 1.2 : 0.5);
			AddLine(L(cx + Math.Cos(num3) * (R + 0.4), py, cz + Math.Sin(num3) * (R + 0.4)), L(cx + Math.Cos(num3) * (R + 0.4 + num4), py, cz + Math.Sin(num3) * (R + 0.4 + num4)), Holo((byte)((i % 6 == 0) ? 200 : 110)), 1.5f);
		}
		double num5 = ((R > 30.0) ? 4 : 2);
		ColorSRGB c = Holo(0);
		for (double num6 = 0.0 - R + num5; num6 < R; num6 += num5)
		{
			double num7 = Math.Sqrt(Math.Max(0.0, R * R - num6 * num6)) * 0.96;
			byte a = (byte)Math.Max(8.0, 55.0 * (1.0 - Math.Abs(num6) / R));
			AddLine(L(cx + num6, py, cz), L(cx + num6, py, cz + num7), Holo(a), c, 1f);
			AddLine(L(cx + num6, py, cz), L(cx + num6, py, cz - num7), Holo(a), c, 1f);
			AddLine(L(cx, py, cz + num6), L(cx + num7, py, cz + num6), Holo(a), c, 1f);
			AddLine(L(cx, py, cz + num6), L(cx - num7, py, cz + num6), Holo(a), c, 1f);
		}
		bool flag = (int)(num * 1.5) % 2 == 0;
		for (int j = 0; j < 4; j++)
		{
			double num8 = Math.PI / 4.0 + (double)j * Math.PI / 2.0;
			double num9 = cx + Math.Cos(num8) * R * 0.98;
			double arg = cz + Math.Sin(num8) * R * 0.98;
			Vector3D a2 = L(num9, py, arg);
			Vector3D b = L(num9, top, arg);
			AddLine(a2, b, Holo(150), Holo(40), 2f);
			double arg2 = cx + Math.Cos(num8) * R * 0.82;
			double arg3 = cz + Math.Sin(num8) * R * 0.82;
			for (double num10 = py + 3.0; num10 < top; num10 += 4.0)
			{
				AddLine(L(num9, num10, arg), L(arg2, num10, arg3), Holo(70), 1f);
			}
			if (flag)
			{
				AddLine(L(num9 - 0.3, top, arg), L(num9 + 0.3, top, arg), new ColorSRGB(255, 190, 80), 3f);
				AddLine(L(num9, top - 0.3, arg), L(num9, top + 0.3, arg), new ColorSRGB(255, 190, 80), 3f);
			}
		}
		void Circle(double r, ColorSRGB c2, float th, int seg = 72)
		{
			Vector3D a3 = default;
			for (int k = 0; k <= seg; k++)
			{
				double num11 = (double)k * Math.PI * 2.0 / (double)seg;
				Vector3D vector3D = L(cx + Math.Cos(num11) * r, py, cz + Math.Sin(num11) * r);
				if (k > 0)
				{
					AddLine(a3, vector3D, c2, th);
				}
				a3 = vector3D;
			}
		}
	}

	private static bool FacesCamera(Port p, WorldTransform wt, Vector3D w, Vector3D cam)
	{
		Vector3D vector3D = SnapMath.Dir(p.Normal, wt);
		return (cam.X - w.X) * vector3D.X + (cam.Y - w.Y) * vector3D.Y + (cam.Z - w.Z) * vector3D.Z > 0.0;
	}

	private static double RayDistance(Vector3D w, Aim aim)
	{
		double num = w.X - aim.Origin.X;
		double num2 = w.Y - aim.Origin.Y;
		double num3 = w.Z - aim.Origin.Z;
		double num4 = Math.Max(0.0, num * aim.Dir.X + num2 * aim.Dir.Y + num3 * aim.Dir.Z);
		double num5 = num - aim.Dir.X * num4;
		double num6 = num2 - aim.Dir.Y * num4;
		double num7 = num3 - aim.Dir.Z * num4;
		return Math.Sqrt(num5 * num5 + num6 * num6 + num7 * num7);
	}

	private static double Dist(Vector3D a, Vector3D b)
	{
		double num = a.X - b.X;
		double num2 = a.Y - b.Y;
		double num3 = a.Z - b.Z;
		return Math.Sqrt(num * num + num2 * num2 + num3 * num3);
	}

	private static void AddLine(Vector3D a, Vector3D b, ColorSRGB c, float t)
	{
		_nextLines.Add(new Line
		{
			A = a,
			B = b,
			C = c,
			C2 = c,
			T = t,
			D = _depth
		});
	}

	private static void AddLine(Vector3D a, Vector3D b, ColorSRGB c, ColorSRGB c2, float t)
	{
		_nextLines.Add(new Line
		{
			A = a,
			B = b,
			C = c,
			C2 = c2,
			T = t,
			D = _depth
		});
	}

	private static Vector3D Add(Vector3D p, Vector3D d, double s)
	{
		return new Vector3D(p.X + d.X * s, p.Y + d.Y * s, p.Z + d.Z * s);
	}

	private static void AddPort(Port p, WorldTransform wt, ColorSRGB col, float thick, Style style, UI3DSessionComponent.DepthBehavior depth, string text = null)
	{
		_depth = depth;
		Vector3D p2 = SnapMath.LocalHalfToWorld(p.Pos, wt);
		Vector3D d = SnapMath.Dir(p.Normal, wt);
		Vector3D d2 = SnapMath.Dir(p.Up, wt);
		Vector3D d3 = SnapMath.Dir(V3.Cross(p.Normal, p.Up), wt);
		double num = Config.Current.SizeMeters(p.Size) / 2f;
		p2 = Add(p2, d, 0.03);
		if (style == Style.Marker)
		{
			double num2 = Math.Min(0.3, num * 0.3);
			AddLine(Add(p2, d2, num2), Add(p2, d2, 0.0 - num2), col, thick);
			AddLine(Add(p2, d3, num2), Add(p2, d3, 0.0 - num2), col, thick);
			return;
		}
		Vector3D vector3D = Add(Add(p2, d2, num), d3, num);
		Vector3D vector3D2 = Add(Add(p2, d2, num), d3, 0.0 - num);
		Vector3D vector3D3 = Add(Add(p2, d2, 0.0 - num), d3, 0.0 - num);
		Vector3D vector3D4 = Add(Add(p2, d2, 0.0 - num), d3, num);
		AddLine(vector3D, vector3D2, col, thick);
		AddLine(vector3D2, vector3D3, col, thick);
		AddLine(vector3D3, vector3D4, col, thick);
		AddLine(vector3D4, vector3D, col, thick);
		switch (style)
		{
		case Style.Cross:
			AddLine(vector3D, vector3D3, col, thick);
			AddLine(vector3D2, vector3D4, col, thick);
			return;
		case Style.Square:
			AddLine(p2, Add(p2, d, Math.Min(0.4, num * 0.3)), col, thick);
			return;
		}
		Vector3D vector3D5 = Add(p2, d2, num * 0.75);
		AddLine(p2, vector3D5, col, thick);
		AddLine(vector3D5, Add(Add(vector3D5, d2, (0.0 - num) * 0.25), d3, num * 0.2), col, thick);
		AddLine(vector3D5, Add(Add(vector3D5, d2, (0.0 - num) * 0.25), d3, (0.0 - num) * 0.2), col, thick);
		double num3 = Math.Max(0.6, num * 0.8);
		Vector3D vector3D6 = Add(p2, d, num3);
		AddLine(p2, vector3D6, col, thick);
		AddLine(vector3D6, Add(Add(vector3D6, d, (0.0 - num3) * 0.25), d2, num3 * 0.15), col, thick);
		AddLine(vector3D6, Add(Add(vector3D6, d, (0.0 - num3) * 0.25), d2, (0.0 - num3) * 0.15), col, thick);
		if (text != "")
		{
			_nextTexts.Add(new Text
			{
				P = Add(vector3D6, d, 0.2),
				S = (text ?? p.Label),
				C = col,
				Scale = Config.Current.LabelScale
			});
		}
	}

	public static void Draw(UI3DSessionComponent ui)
	{
		List<Line> lines;
		List<Text> texts;
		lock (Lock)
		{
			lines = _lines;
			texts = _texts;
			foreach (Quad quad in _quads)
			{
				ui.DrawQuad(quad.P0, quad.C0, quad.P1, quad.C1, quad.P2, quad.C2, quad.P3, quad.C3);
				ui.DrawQuad(quad.P3, quad.C3, quad.P2, quad.C2, quad.P1, quad.C1, quad.P0, quad.C0);
			}
			foreach (Box box in _boxes)
			{
				ui.DrawSensorField(box.B, box.C, box.T, box.Corner, box.Dash, box.Face);
			}
			if (lines.Count == 0 && texts.Count == 0)
			{
				return;
			}
			foreach (Line item in lines)
			{
				ui.DrawLine(item.A, item.C, item.B, item.C2, item.T, item.D);
			}
			foreach (Text item2 in texts)
			{
				Vector3D worldPos = item2.P;
				float scale = item2.Scale * (OrbitCam.Active ? Config.Current.ShipyardLabelScale : 1f);
				ui.AddText(in worldPos, item2.S, item2.C, null, scale, IMeshConsumer.TextAlignmentEnum.AlignCenter, ignoreBounds: false, depth: false, TimeSpan.Zero);
			}
		}
		if (!_loggedDraw)
		{
			_loggedDraw = true;
			Log.Info($"Gizmos drawing ({lines.Count} lines, {texts.Count} labels)");
		}
	}
}

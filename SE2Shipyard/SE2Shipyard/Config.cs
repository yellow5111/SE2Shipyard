using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SE2Shipyard;

internal sealed class Config
{
	public KeyCombo EditorToggle = KeyCombo.Parse("Ctrl+H");

	public KeyCombo BuilderToggle = KeyCombo.Parse("Ctrl+J");

	public KeyCombo BuilderRemove = KeyCombo.Parse("Delete");

	public KeyCombo SaveModule = KeyCombo.Parse("Ctrl+Shift+S");

	public KeyCombo ToToolbar = KeyCombo.Parse("Ctrl+Shift+T");

	public KeyCombo AllToToolbar = KeyCombo.Parse("Ctrl+Shift+Y");

	public string ModuleScope = "World";

	public KeyCombo ShipyardOpen = KeyCombo.Parse("Ctrl+J");

	public KeyCombo ShipyardConfirm = KeyCombo.Parse("Enter");

	public KeyCombo ShipyardSaveBlueprint = KeyCombo.Parse("Ctrl+B");

	public float MaxTurnSeconds = 4f;

	public float MinLiftRatio = 1.2f;

	public float ShipyardLabelScale = 0.5f;

	public KeyCombo ShipyardCancel = KeyCombo.Parse("Ctrl+J");

	public int PricePerBlock = 25;

	public float RefundRate = 0.5f;

	public float LaunchDistance = 60f;

	public float VirtualSpaceDistance = 40000f;

	public float VirtualSpaceRadius = 1500f;

	public float ModifyRadius = 300f;

	public bool FreeBuilder;

	public bool FlipThrust;

	public bool OrbitCamera = true;

	public float HangarSize = 320f;

	public float OrbitMaxDistance = 250f;

	public float OrbitKeySpeed = 1.6f;

	public float OrbitMouseSpeed = 1f;

	public float MinMainAccel = 4f;

	public float MinSideAccel = 2f;

	public float MinLiftAccel = 9.81f;

	public bool HudRight = true;

	public float HudTop = 140f;

	public KeyCombo CycleType = KeyCombo.Parse("Ctrl+Shift+1");

	public KeyCombo Roll = KeyCombo.Parse("Ctrl+Shift+3");

	public KeyCombo SnapToggle = KeyCombo.Parse("Ctrl+Shift+F");

	public List<(string Tag, float Meters)> Sizes = new List<(string, float)>
	{
		("S", 1.25f),
		("M", 2.5f),
		("L", 5f),
		("XL", 7.5f)
	};

	public float SnapRadius = 4f;

	public float SnapMaxDistance = 80f;

	public float ShowPortsDistance = 150f;

	public bool ShowPortsWhilePasting = true;

	public float LineThickness = 3f;

	public float LabelScale = 1f;

	private static DateTime _stamp;

	private const int Version = 7;

	private const string Default = "# SE2Shipyard settings. Saved changes are picked up while the game runs.\n# Keys: A-Z, 0-9, F1-F24, Numpad0-Numpad9, Delete, Insert, Home, End, PageUp, PageDown, with Ctrl/Shift/Alt.\nConfigVersion = 7\n\n# ---- Snap point editor (for module designers) ----\n# Enter / exit edit mode. In edit mode your tools are put away and the mouse edits snap points:\n#   LMB  add a snap point on the block face you look at, or remove the one you look at\n#   RMB  change type (Hull / Socket / Plug) of the snap point you look at, or of the brush\n#   Wheel  change size tag     MMB  turn the snap point's up arrow 90 degrees\nEditorToggle = Ctrl+H\n# Editor: save the module you look at as a blueprint (with its snap points). Builder: save the module chosen in the catalog.\nSaveModule = Ctrl+Shift+S\n\n# ---- Shipyard ----\n# Press ShipyardOpen anywhere (on foot) to go to the virtual shipyard. Build with your module blueprints; Launch puts\n# the ship where you opened it, ShipyardCancel (or ShipyardOpen again) discards everything. Come back with the ship to\n# modify it. Building is free in this showcase: the price is shown only.\nShipyardOpen = Ctrl+J\nShipyardConfirm = Enter\nShipyardCancel = Ctrl+J\n# Save the ship you're building as a blueprint (free, nothing is built).\nShipyardSaveBlueprint = Ctrl+B\n# Price shown in the panel: credits per added block; removed blocks count RefundRate of that back. Nothing is charged.\nPricePerBlock = 25\nRefundRate = 0.5\n# A new ship appears this many meters in front of where you stood. Modified ships stay where they were.\nLaunchDistance = 60\n# The virtual space: this far from where you opened it (away from the world origin), and everything within VirtualSpaceRadius of it is shipyard space.\nVirtualSpaceDistance = 40000\nVirtualSpaceRadius = 1500\n# Your ship (launched by the shipyard or built from modules) is found within this distance of you.\nModifyRadius = 300\n# true: the ship builder (BuilderToggle) also works outside the shipyard.\nFreeBuilder = false\n# Thrust check in the ship panel: acceleration (m/s²) a side needs to count as enough. Forward/backward, sides, and up\n# (9.81 = can lift off against 1 g). FlipThrust = true if thrusters show up on the opposite side.\nMinMainAccel = 4\nMinSideAccel = 2\nMinLiftAccel = 9.81\n# Rotation check: a 90° turn on the slowest axis may take at most this many seconds (with the gyroscopes).\nMaxTurnSeconds = 4\n# Planets and moons: lift-off is comfortable with up thrust at least this many times the ship's weight there.\nMinLiftRatio = 1.2\nFlipThrust = false\n# Orbit camera in the shipyard: A/D or middle-mouse drag turn around the ship, W/S zoom, Q/E tilt, F re-centres;\n# the mouse cursor points and LMB clicks. false = first-person building with the jetpack.\nOrbitCamera = true\n# Size (m) of the virtual hangar room; the camera stays inside it. It grows with big ships.\nHangarSize = 320\nOrbitMaxDistance = 250\nOrbitKeySpeed = 1.6\nOrbitMouseSpeed = 1\n\n# ---- Ship builder (players) ----\n# Enter / exit the ship builder. Look at a module of your ship:\n#   LMB  pick the module up and move it (snaps to free snap points; place it in empty space to set it aside)\n#   Delete  remove the module (the ship holds together so you can put another module in the gap)\n# Not looking at a module: Wheel chooses a module from the catalog, LMB takes it. RMB cancels while carrying.\nBuilderToggle = Ctrl+J\nBuilderRemove = Delete\n# Put the module chosen in the catalog on your toolbar (saved as a blueprint first if needed) / put all modules on the toolbar.\nToToolbar = Ctrl+Shift+T\nAllToToolbar = Ctrl+Shift+Y\n# Which modules the builder's module toolbar offers: World = modules made in this world (all, if this world has none), All = every module blueprint.\nModuleScope = World\n\n# ---- Snapping while pasting ----\n# Choose which snap point of the pasted module is used.\nCycleType = Ctrl+Shift+1\n# Roll the module 90 degrees around the snap axis (also turns the up arrow in edit mode).\nRoll = Ctrl+Shift+3\nSnapToggle = Ctrl+Shift+F\n# How close (meters) your aim ray must pass to a free snap point to lock onto it.\nSnapRadius = 4\nSnapMaxDistance = 80\n\n# Size tags in cycle order and the edge length (meters) of the drawn square. Only equal tags mate.\nSizes = S:1.25, M:2.5, L:5, XL:7.5\n\n# Info panel: top-right (true) or top-left (false) corner, distance from the top in pixels.\nHudRight = true\nHudTop = 140\n\n# Drawing\nShowPortsDistance = 150\nShowPortsWhilePasting = true\nLineThickness = 3\nLabelScale = 1\n";

	private static string PathCfg => Path.Combine(Log.Dir ?? ".", "SE2Shipyard.cfg");

	public static Config Current { get; private set; } = new Config();

	public float SizeMeters(string tag)
	{
		foreach (var size in Sizes)
		{
			if (string.Equals(size.Tag, tag, StringComparison.OrdinalIgnoreCase))
			{
				return size.Meters;
			}
		}
		return 2.5f;
	}

	public string NextSize(string tag, int step = 1)
	{
		int num = Sizes.FindIndex(((string Tag, float Meters) s) => string.Equals(s.Tag, tag, StringComparison.OrdinalIgnoreCase));
		int count = Sizes.Count;
		return Sizes[((num + step) % count + count) % count].Tag;
	}

	public static void ReloadIfChanged()
	{
		try
		{
			if (!File.Exists(PathCfg))
			{
				File.WriteAllText(PathCfg, "# SE2Shipyard settings. Saved changes are picked up while the game runs.\n# Keys: A-Z, 0-9, F1-F24, Numpad0-Numpad9, Delete, Insert, Home, End, PageUp, PageDown, with Ctrl/Shift/Alt.\nConfigVersion = 7\n\n# ---- Snap point editor (for module designers) ----\n# Enter / exit edit mode. In edit mode your tools are put away and the mouse edits snap points:\n#   LMB  add a snap point on the block face you look at, or remove the one you look at\n#   RMB  change type (Hull / Socket / Plug) of the snap point you look at, or of the brush\n#   Wheel  change size tag     MMB  turn the snap point's up arrow 90 degrees\nEditorToggle = Ctrl+H\n# Editor: save the module you look at as a blueprint (with its snap points). Builder: save the module chosen in the catalog.\nSaveModule = Ctrl+Shift+S\n\n# ---- Shipyard ----\n# Press ShipyardOpen anywhere (on foot) to go to the virtual shipyard. Build with your module blueprints; Launch puts\n# the ship where you opened it, ShipyardCancel (or ShipyardOpen again) discards everything. Come back with the ship to\n# modify it. Building is free in this showcase: the price is shown only.\nShipyardOpen = Ctrl+J\nShipyardConfirm = Enter\nShipyardCancel = Ctrl+J\n# Save the ship you're building as a blueprint (free, nothing is built).\nShipyardSaveBlueprint = Ctrl+B\n# Price shown in the panel: credits per added block; removed blocks count RefundRate of that back. Nothing is charged.\nPricePerBlock = 25\nRefundRate = 0.5\n# A new ship appears this many meters in front of where you stood. Modified ships stay where they were.\nLaunchDistance = 60\n# The virtual space: this far from where you opened it (away from the world origin), and everything within VirtualSpaceRadius of it is shipyard space.\nVirtualSpaceDistance = 40000\nVirtualSpaceRadius = 1500\n# Your ship (launched by the shipyard or built from modules) is found within this distance of you.\nModifyRadius = 300\n# true: the ship builder (BuilderToggle) also works outside the shipyard.\nFreeBuilder = false\n# Thrust check in the ship panel: acceleration (m/s²) a side needs to count as enough. Forward/backward, sides, and up\n# (9.81 = can lift off against 1 g). FlipThrust = true if thrusters show up on the opposite side.\nMinMainAccel = 4\nMinSideAccel = 2\nMinLiftAccel = 9.81\n# Rotation check: a 90° turn on the slowest axis may take at most this many seconds (with the gyroscopes).\nMaxTurnSeconds = 4\n# Planets and moons: lift-off is comfortable with up thrust at least this many times the ship's weight there.\nMinLiftRatio = 1.2\nFlipThrust = false\n# Orbit camera in the shipyard: A/D or middle-mouse drag turn around the ship, W/S zoom, Q/E tilt, F re-centres;\n# the mouse cursor points and LMB clicks. false = first-person building with the jetpack.\nOrbitCamera = true\n# Size (m) of the virtual hangar room; the camera stays inside it. It grows with big ships.\nHangarSize = 320\nOrbitMaxDistance = 250\nOrbitKeySpeed = 1.6\nOrbitMouseSpeed = 1\n\n# ---- Ship builder (players) ----\n# Enter / exit the ship builder. Look at a module of your ship:\n#   LMB  pick the module up and move it (snaps to free snap points; place it in empty space to set it aside)\n#   Delete  remove the module (the ship holds together so you can put another module in the gap)\n# Not looking at a module: Wheel chooses a module from the catalog, LMB takes it. RMB cancels while carrying.\nBuilderToggle = Ctrl+J\nBuilderRemove = Delete\n# Put the module chosen in the catalog on your toolbar (saved as a blueprint first if needed) / put all modules on the toolbar.\nToToolbar = Ctrl+Shift+T\nAllToToolbar = Ctrl+Shift+Y\n# Which modules the builder's module toolbar offers: World = modules made in this world (all, if this world has none), All = every module blueprint.\nModuleScope = World\n\n# ---- Snapping while pasting ----\n# Choose which snap point of the pasted module is used.\nCycleType = Ctrl+Shift+1\n# Roll the module 90 degrees around the snap axis (also turns the up arrow in edit mode).\nRoll = Ctrl+Shift+3\nSnapToggle = Ctrl+Shift+F\n# How close (meters) your aim ray must pass to a free snap point to lock onto it.\nSnapRadius = 4\nSnapMaxDistance = 80\n\n# Size tags in cycle order and the edge length (meters) of the drawn square. Only equal tags mate.\nSizes = S:1.25, M:2.5, L:5, XL:7.5\n\n# Info panel: top-right (true) or top-left (false) corner, distance from the top in pixels.\nHudRight = true\nHudTop = 140\n\n# Drawing\nShowPortsDistance = 150\nShowPortsWhilePasting = true\nLineThickness = 3\nLabelScale = 1\n");
			}
			else if (!File.ReadAllText(PathCfg).Contains("ConfigVersion = " + 7))
			{
				File.Copy(PathCfg, PathCfg + ".old", overwrite: true);
				File.WriteAllText(PathCfg, "# SE2Shipyard settings. Saved changes are picked up while the game runs.\n# Keys: A-Z, 0-9, F1-F24, Numpad0-Numpad9, Delete, Insert, Home, End, PageUp, PageDown, with Ctrl/Shift/Alt.\nConfigVersion = 7\n\n# ---- Snap point editor (for module designers) ----\n# Enter / exit edit mode. In edit mode your tools are put away and the mouse edits snap points:\n#   LMB  add a snap point on the block face you look at, or remove the one you look at\n#   RMB  change type (Hull / Socket / Plug) of the snap point you look at, or of the brush\n#   Wheel  change size tag     MMB  turn the snap point's up arrow 90 degrees\nEditorToggle = Ctrl+H\n# Editor: save the module you look at as a blueprint (with its snap points). Builder: save the module chosen in the catalog.\nSaveModule = Ctrl+Shift+S\n\n# ---- Shipyard ----\n# Press ShipyardOpen anywhere (on foot) to go to the virtual shipyard. Build with your module blueprints; Launch puts\n# the ship where you opened it, ShipyardCancel (or ShipyardOpen again) discards everything. Come back with the ship to\n# modify it. Building is free in this showcase: the price is shown only.\nShipyardOpen = Ctrl+J\nShipyardConfirm = Enter\nShipyardCancel = Ctrl+J\n# Save the ship you're building as a blueprint (free, nothing is built).\nShipyardSaveBlueprint = Ctrl+B\n# Price shown in the panel: credits per added block; removed blocks count RefundRate of that back. Nothing is charged.\nPricePerBlock = 25\nRefundRate = 0.5\n# A new ship appears this many meters in front of where you stood. Modified ships stay where they were.\nLaunchDistance = 60\n# The virtual space: this far from where you opened it (away from the world origin), and everything within VirtualSpaceRadius of it is shipyard space.\nVirtualSpaceDistance = 40000\nVirtualSpaceRadius = 1500\n# Your ship (launched by the shipyard or built from modules) is found within this distance of you.\nModifyRadius = 300\n# true: the ship builder (BuilderToggle) also works outside the shipyard.\nFreeBuilder = false\n# Thrust check in the ship panel: acceleration (m/s²) a side needs to count as enough. Forward/backward, sides, and up\n# (9.81 = can lift off against 1 g). FlipThrust = true if thrusters show up on the opposite side.\nMinMainAccel = 4\nMinSideAccel = 2\nMinLiftAccel = 9.81\n# Rotation check: a 90° turn on the slowest axis may take at most this many seconds (with the gyroscopes).\nMaxTurnSeconds = 4\n# Planets and moons: lift-off is comfortable with up thrust at least this many times the ship's weight there.\nMinLiftRatio = 1.2\nFlipThrust = false\n# Orbit camera in the shipyard: A/D or middle-mouse drag turn around the ship, W/S zoom, Q/E tilt, F re-centres;\n# the mouse cursor points and LMB clicks. false = first-person building with the jetpack.\nOrbitCamera = true\n# Size (m) of the virtual hangar room; the camera stays inside it. It grows with big ships.\nHangarSize = 320\nOrbitMaxDistance = 250\nOrbitKeySpeed = 1.6\nOrbitMouseSpeed = 1\n\n# ---- Ship builder (players) ----\n# Enter / exit the ship builder. Look at a module of your ship:\n#   LMB  pick the module up and move it (snaps to free snap points; place it in empty space to set it aside)\n#   Delete  remove the module (the ship holds together so you can put another module in the gap)\n# Not looking at a module: Wheel chooses a module from the catalog, LMB takes it. RMB cancels while carrying.\nBuilderToggle = Ctrl+J\nBuilderRemove = Delete\n# Put the module chosen in the catalog on your toolbar (saved as a blueprint first if needed) / put all modules on the toolbar.\nToToolbar = Ctrl+Shift+T\nAllToToolbar = Ctrl+Shift+Y\n# Which modules the builder's module toolbar offers: World = modules made in this world (all, if this world has none), All = every module blueprint.\nModuleScope = World\n\n# ---- Snapping while pasting ----\n# Choose which snap point of the pasted module is used.\nCycleType = Ctrl+Shift+1\n# Roll the module 90 degrees around the snap axis (also turns the up arrow in edit mode).\nRoll = Ctrl+Shift+3\nSnapToggle = Ctrl+Shift+F\n# How close (meters) your aim ray must pass to a free snap point to lock onto it.\nSnapRadius = 4\nSnapMaxDistance = 80\n\n# Size tags in cycle order and the edge length (meters) of the drawn square. Only equal tags mate.\nSizes = S:1.25, M:2.5, L:5, XL:7.5\n\n# Info panel: top-right (true) or top-left (false) corner, distance from the top in pixels.\nHudRight = true\nHudTop = 140\n\n# Drawing\nShowPortsDistance = 150\nShowPortsWhilePasting = true\nLineThickness = 3\nLabelScale = 1\n");
				Log.Info("Settings file upgraded to version " + 7 + " (old one saved as .cfg.old)");
			}
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(PathCfg);
			if (lastWriteTimeUtc == _stamp)
			{
				return;
			}
			_stamp = lastWriteTimeUtc;
			Config config = new Config();
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			string[] array = File.ReadAllLines(PathCfg);
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (text.Length == 0 || text.StartsWith("#"))
				{
					continue;
				}
				int num = text.IndexOf('=');
				if (num < 0)
				{
					continue;
				}
				string text2 = text.Substring(0, num).Trim().ToLowerInvariant();
				string text3 = text.Substring(num + 1).Trim();
				try
				{
					if (text2 == null)
					{
						continue;
					}
					switch (text2.Length)
					{
					case 12:
						switch (text2[5])
						{
						case 'r':
							if (text2 == "editortoggle")
							{
								config.EditorToggle = KeyCombo.Parse(text3);
							}
							break;
						case 't':
							if (text2 == "alltotoolbar")
							{
								config.AllToToolbar = KeyCombo.Parse(text3);
							}
							break;
						case 'a':
							if (text2 == "shipyardopen")
							{
								config.ShipyardOpen = KeyCombo.Parse(text3);
							}
							break;
						case 'f':
							if (!(text2 == "minliftratio"))
							{
								if (text2 == "minliftaccel")
								{
									config.MinLiftAccel = float.Parse(text3, invariantCulture);
								}
							}
							else
							{
								config.MinLiftRatio = float.Parse(text3, invariantCulture);
							}
							break;
						case 'y':
							if (text2 == "modifyradius")
							{
								config.ModifyRadius = float.Parse(text3, invariantCulture);
							}
							break;
						case 'i':
							if (text2 == "minmainaccel")
							{
								config.MinMainAccel = float.Parse(text3, invariantCulture);
							}
							break;
						case 'd':
							if (text2 == "minsideaccel")
							{
								config.MinSideAccel = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 13:
						switch (text2[8])
						{
						case 'o':
							if (text2 == "buildertoggle")
							{
								config.BuilderToggle = KeyCombo.Parse(text3);
							}
							break;
						case 'e':
							if (text2 == "builderremove")
							{
								config.BuilderRemove = KeyCombo.Parse(text3);
							}
							break;
						case 'b':
							if (text2 == "priceperblock")
							{
								config.PricePerBlock = int.Parse(text3, invariantCulture);
							}
							break;
						case 's':
							if (text2 == "orbitkeyspeed")
							{
								config.OrbitKeySpeed = float.Parse(text3, invariantCulture);
							}
							break;
						case 'k':
							if (text2 == "linethickness")
							{
								config.LineThickness = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 10:
						switch (text2[2])
						{
						case 'v':
							if (text2 == "savemodule")
							{
								config.SaveModule = KeyCombo.Parse(text3);
							}
							break;
						case 'f':
							if (text2 == "refundrate")
							{
								config.RefundRate = float.Parse(text3, invariantCulture);
							}
							break;
						case 'i':
							if (text2 == "flipthrust")
							{
								config.FlipThrust = bool.Parse(text3);
							}
							break;
						case 'n':
							if (text2 == "hangarsize")
							{
								config.HangarSize = float.Parse(text3, invariantCulture);
							}
							break;
						case 'a':
							if (!(text2 == "snaptoggle"))
							{
								if (text2 == "snapradius")
								{
									config.SnapRadius = float.Parse(text3, invariantCulture);
								}
							}
							else
							{
								config.SnapToggle = KeyCombo.Parse(text3);
							}
							break;
						case 'b':
							if (text2 == "labelscale")
							{
								config.LabelScale = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 9:
						switch (text2[0])
						{
						case 't':
							if (text2 == "totoolbar")
							{
								config.ToToolbar = KeyCombo.Parse(text3);
							}
							break;
						case 'c':
							if (text2 == "cycletype")
							{
								config.CycleType = KeyCombo.Parse(text3);
							}
							break;
						}
						break;
					case 11:
						switch (text2[0])
						{
						case 'm':
							if (text2 == "modulescope")
							{
								config.ModuleScope = text3;
							}
							break;
						case 'f':
							if (text2 == "freebuilder")
							{
								config.FreeBuilder = bool.Parse(text3);
							}
							break;
						case 'o':
							if (text2 == "orbitcamera")
							{
								config.OrbitCamera = bool.Parse(text3);
							}
							break;
						}
						break;
					case 15:
						switch (text2[1])
						{
						case 'h':
							if (text2 == "shipyardconfirm")
							{
								config.ShipyardConfirm = KeyCombo.Parse(text3);
							}
							break;
						case 'r':
							if (text2 == "orbitmousespeed")
							{
								config.OrbitMouseSpeed = float.Parse(text3, invariantCulture);
							}
							break;
						case 'n':
							if (text2 == "snapmaxdistance")
							{
								config.SnapMaxDistance = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 21:
						switch (text2[2])
						{
						case 'i':
							if (text2 == "shipyardsaveblueprint")
							{
								config.ShipyardSaveBlueprint = KeyCombo.Parse(text3);
							}
							break;
						case 'o':
							if (text2 == "showportswhilepasting")
							{
								config.ShowPortsWhilePasting = bool.Parse(text3);
							}
							break;
						}
						break;
					case 14:
						switch (text2[0])
						{
						case 'm':
							if (text2 == "maxturnseconds")
							{
								config.MaxTurnSeconds = float.Parse(text3, invariantCulture);
							}
							break;
						case 's':
							if (text2 == "shipyardcancel")
							{
								config.ShipyardCancel = KeyCombo.Parse(text3);
							}
							break;
						case 'l':
							if (text2 == "launchdistance")
							{
								config.LaunchDistance = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 18:
						switch (text2[0])
						{
						case 's':
							if (text2 == "shipyardlabelscale")
							{
								config.ShipyardLabelScale = float.Parse(text3, invariantCulture);
							}
							break;
						case 'v':
							if (text2 == "virtualspaceradius")
							{
								config.VirtualSpaceRadius = float.Parse(text3, invariantCulture);
							}
							break;
						}
						break;
					case 20:
						if (text2 == "virtualspacedistance")
						{
							config.VirtualSpaceDistance = float.Parse(text3, invariantCulture);
						}
						break;
					case 16:
						if (text2 == "orbitmaxdistance")
						{
							config.OrbitMaxDistance = float.Parse(text3, invariantCulture);
						}
						break;
					case 8:
						if (text2 == "hudright")
						{
							config.HudRight = bool.Parse(text3);
						}
						break;
					case 6:
						if (text2 == "hudtop")
						{
							config.HudTop = float.Parse(text3, invariantCulture);
						}
						break;
					case 4:
						if (text2 == "roll")
						{
							config.Roll = KeyCombo.Parse(text3);
						}
						break;
					case 17:
						if (text2 == "showportsdistance")
						{
							config.ShowPortsDistance = float.Parse(text3, invariantCulture);
						}
						break;
					case 5:
						if (text2 == "sizes")
						{
							List<(string, float)> list = new List<(string, float)>();
							string[] array2 = text3.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
							for (int j = 0; j < array2.Length; j++)
							{
								string[] array3 = array2[j].Split(':');
								list.Add((array3[0].Trim(), (array3.Length > 1) ? float.Parse(array3[1].Trim(), invariantCulture) : 2.5f));
							}
							if (list.Count > 0)
							{
								config.Sizes = list;
							}
						}
						break;
					case 7:
					case 19:
						break;
					}
				}
				catch (Exception ex)
				{
					Log.Warn("Config: bad value for '" + text2 + "': " + ex.Message);
				}
			}
			Current = config;
			Log.Info($"Config loaded: Editor={config.EditorToggle} Sizes={string.Join(",", config.Sizes.Select(((string Tag, float Meters) s) => s.Tag))}");
		}
		catch (Exception e)
		{
			Log.Error("Config load failed", e);
		}
	}
}

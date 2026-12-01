using System;
using System.Collections.Generic;
using System.Linq;

namespace SE2Shipyard;

internal sealed class ShipyardView
{
	public sealed class Section
	{
		public string Title;

		public string Note;

		public bool After;

		public int Level;

		public List<(string Label, string Value, int Level, string Sub)> Rows = new List<(string, string, int, string)>();

		public Section Add(string label, string value, int level = 0, string sub = null)
		{
			Rows.Add((label, value, level, sub));
			Level = Math.Max(Level, level);
			return this;
		}
	}

	public string Name;

	public string Mode;

	public string PayKey;

	public string SaveKey;

	public string CancelKey;

	public string Controls;

	public string ThrustLegend;

	public string ThrustTitle;

	public string ThrustInfo;

	public string Confirm;

	public string ConfirmText;

	public string ConfirmYes;

	public string ConfirmYesKey;

	public string Hover;

	public List<(string Name, string Sub)> LoadList;

	public bool Editing;

	public bool CanPay;

	public int Cost;

	public int ThrustLevel;

	public List<Section> Sections = new List<Section>();

	public List<(string Side, int Count, string Detail, int Level, double Bar, double LoadedBar, int LoadedLevel)> Thrust = new List<(string, int, string, int, double, double, int)>();

	public List<(string Text, int Level)> Issues = new List<(string, int)>();

	public List<string> Notes = new List<string>();

	public string Key()
	{
		_003C_003Ey__InlineArray20<object> buffer = default;
		buffer[0] = Name;
		buffer[1] = Mode;
		buffer[2] = Controls;
		buffer[3] = Cost;
		buffer[4] = CanPay;
		buffer[5] = PayKey;
		buffer[6] = SaveKey;
		buffer[7] = CancelKey;
		buffer[8] = Confirm;
		buffer[9] = ConfirmText;
		buffer[10] = Hover;
		buffer[11] = Editing;
		buffer[12] = ((LoadList == null) ? "" : string.Join(";", LoadList.Select(((string Name, string Sub) l) => l.Name)));
		buffer[13] = string.Join(",", Sections.Select((Section x) => x.Title + ":" + string.Join(";", x.Rows.Select(((string Label, string Value, int Level, string Sub) r) => $"{r.Label}={r.Value}{r.Level}{r.Sub}"))));
		buffer[14] = string.Join(",", Issues.Select(((string Text, int Level) i) => i.Text + i.Level));
		buffer[15] = string.Join(",", Thrust.Select(((string Side, int Count, string Detail, int Level, double Bar, double LoadedBar, int LoadedLevel) t) => $"{t.Side}{t.Count}{t.Detail}{t.Level}{t.LoadedBar:0.00}"));
		buffer[16] = string.Join(",", Notes);
		buffer[17] = ThrustLegend;
		buffer[18] = ThrustTitle;
		buffer[19] = ThrustInfo;
		return string.Join("|", (ReadOnlySpan<object?>)buffer);
	}
}

using System;
using System.IO;
using System.Reflection;

namespace SE2Shipyard;

internal static class DataSeed
{
	private const string Prefix = "ShipyardData/";

	public static void Unpack()
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		Assembly assembly = typeof(DataSeed).Assembly;
		string[] manifestResourceNames = assembly.GetManifestResourceNames();
		foreach (string text in manifestResourceNames)
		{
			if (!text.StartsWith("ShipyardData/", StringComparison.Ordinal))
			{
				continue;
			}
			string text2 = text.Substring("ShipyardData/".Length).Replace('\\', '/');
			if (text2.Length == 0 || text2.Contains(".."))
			{
				continue;
			}
			string path = Path.Combine(Log.DataDir, text2.Replace('/', Path.DirectorySeparatorChar));
			try
			{
				if (File.Exists(path))
				{
					num2++;
					continue;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				using Stream stream = assembly.GetManifestResourceStream(text);
				using FileStream destination = File.Create(path);
				stream.CopyTo(destination);
				num++;
			}
			catch (Exception ex)
			{
				if (num3++ < 3)
				{
					Log.Warn("Module data: couldn't unpack '" + text2 + "': " + ex.Message);
				}
			}
		}
		Log.Info($"Module data: {num} file(s) unpacked into {Log.DataDir}, {num2} already there" + ((num3 > 0) ? $", {num3} failed" : ""));
	}
}

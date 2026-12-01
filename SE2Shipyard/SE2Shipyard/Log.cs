using System;
using System.IO;
using SE2Core;

namespace SE2Shipyard;

internal static class Log
{
	public static string Dir { get; private set; }

	public static string DataDir => Dir ?? ".";

	public static void Init()
	{
		try
		{
			Dir = Path.GetDirectoryName(typeof(Log).Assembly.Location) ?? ".";
			if (!Writable(Dir))
			{
				Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "Shipyard", "Data");
			}
			SE2Core.Log.Init("Shipyard");
		}
		catch
		{
		}
	}

	private static bool Writable(string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
			string path = Path.Combine(dir, ".write-test-" + Environment.ProcessId);
			File.WriteAllText(path, "");
			File.Delete(path);
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static void Info(string msg)
	{
		Write("INFO ", msg);
	}

	public static void Warn(string msg)
	{
		Write("WARN ", msg);
	}

	public static void Error(string msg, Exception e = null)
	{
		Write("ERROR", (e == null) ? msg : (msg + Environment.NewLine + e));
	}

	private static void Write(string level, string msg)
	{
		try
		{
			SE2Core.Log.Write(level + " " + msg);
		}
		catch
		{
		}
	}
}

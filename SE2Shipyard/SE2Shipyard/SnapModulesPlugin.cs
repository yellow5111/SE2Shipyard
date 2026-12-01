using System;
using System.Threading;
using HarmonyLib;
using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Shipyard;

public sealed class SnapModulesPlugin : IPlugin, IDisposable
{
	private static Harmony _harmony;

	private Timer _timer;

	private Timer _flush;

	private int _installed;

	public SnapModulesPlugin(PluginHost host)
	{
		Log.Init();
		Log.Info("Plugin loaded (SE2Shipyard v" + typeof(SnapModulesPlugin).Assembly.GetName().Version?.ToString() + ")");
		_flush = new Timer((object? _) =>
		{
			SE2Core.Log.Flush();
		}, null, 250, 250);
		_timer = new Timer((object? _) =>
		{
			TryInstall();
		}, null, 500, 500);
	}

	private void TryInstall()
	{
		try
		{
			if (ManualSingleton<VRageCore>.HasValue && Interlocked.Exchange(ref _installed, 1) != 1)
			{
				_timer?.Dispose();
				_timer = null;
				DataSeed.Unpack();
				Config.ReloadIfChanged();
				_harmony = new Harmony("keen.se2.prototype.shipyard");
				Feature.InstallAll(_harmony);
				Log.Info("Hooks installed");
				SnapMath.SelfTest();
			}
		}
		catch (Exception e)
		{
			Log.Error("Hook install failed", e);
		}
	}

	public void Dispose()
	{
		try
		{
			_timer?.Dispose();
			_flush?.Dispose();
			_harmony?.UnpatchAll(_harmony.Id);
			SE2Core.Log.Close();
		}
		catch
		{
		}
	}
}

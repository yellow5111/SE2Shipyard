using System;
using System.Collections.Concurrent;
using Keen.VRage.Core.Game.Systems;

namespace SE2Shipyard;

internal static class ServerBridge
{
	private static readonly ConcurrentQueue<Action<Session>> Pending = new ConcurrentQueue<Action<Session>>();

	public static Session Server { get; private set; }

	public static void Post(Action<Session> a)
	{
		Pending.Enqueue(a);
	}

	public static void Tick(Session server)
	{
		Server = server;
		Action<Session> result;
		while (Pending.TryDequeue(out result))
		{
			try
			{
				result(server);
			}
			catch (Exception e)
			{
				Log.Error("Server-side shipyard action", e);
			}
		}
	}
}

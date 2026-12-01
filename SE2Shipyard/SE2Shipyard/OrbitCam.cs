using System;
using System.Runtime.InteropServices;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.VRage.Core;
using Keen.VRage.Core.Platform;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;

namespace SE2Shipyard;

internal static class OrbitCam
{
	private struct POINT
	{
		public int X;

		public int Y;
	}

	private static Vector3D _center;

	private static Vector3D _centerTarget;

	private static double _yaw = Math.PI / 4.0;

	private static double _pitch = 0.42;

	private static double _dist = 40.0;

	private static double _yawT;

	private static double _pitchT;

	private static double _distT;

	private static double _radius = 10.0;

	private static WorldTransform _pose;

	private static volatile bool _rayValid;

	private static WorldTransform _ray;

	private static readonly object RayLock = new object();

	private static long _lastTicks;

	private static bool _fHeld;

	private static Vector3D _pan;

	private const double MinPitch = -0.7;

	private const double MaxPitch = 1.45;

	private static bool _rayWarned;

	private static bool _cursorShown;

	public static bool Active { get; private set; }

	private static double MinDist => Math.Max(6.0, _radius * 1.1);

	private static double MaxDist => Math.Min(Gizmos.Room.Valid ? (Gizmos.Room.Half * 1.1) : ((double)Config.Current.OrbitMaxDistance), Math.Max(40.0, _radius * 8.0));

	public static double SnapReach => Active ? 2500f : Config.Current.SnapMaxDistance;

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vk);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT p);

	private static bool Down(int vk)
	{
		return (GetAsyncKeyState(vk) & 0x8000) != 0;
	}

	public static void Start(Vector3D center, double radius, Vector3D eye)
	{
		_center = (_centerTarget = center);
		_radius = Math.Max(4.0, radius);
		Vector3D vector3D = new Vector3D(eye.X - center.X, eye.Y - center.Y, eye.Z - center.Z);
		double num = Math.Max(1.0, Math.Sqrt(vector3D.X * vector3D.X + vector3D.Y * vector3D.Y + vector3D.Z * vector3D.Z));
		_dist = (_distT = Math.Clamp(num, MinDist, MaxDist));
		_yaw = (_yawT = Math.Atan2(vector3D.X, vector3D.Z));
		_pitch = (_pitchT = Math.Clamp(Math.Asin(vector3D.Y / num), -0.7, 1.45));
		_lastTicks = DateTime.UtcNow.Ticks;
		_pan = default;
		Active = true;
		Log.Info($"Orbit camera on (radius {_radius:0.0} m, distance {_dist:0.0} m)");
	}

	public static void Stop()
	{
		if (Active)
		{
			Active = false;
			_rayValid = false;
			Reach.Restore();
			try
			{
				Camera()?.SetTransformOverride(null);
			}
			catch (Exception ex)
			{
				Log.Warn("Orbit camera off: " + ex.Message);
			}
			SetCursor(show: false);
			Log.Info("Orbit camera off");
		}
	}

	public static void Orbit(int dx, int dy)
	{
		double num = 0.0055 * (double)Config.Current.OrbitMouseSpeed;
		_yawT -= (double)dx * num;
		_pitchT += (double)dy * num;
	}

	public static void Zoom(int steps)
	{
		_distT = Math.Clamp(_distT * Math.Pow(0.87, steps), MinDist, MaxDist);
	}

	public static void Pan(int dx, int dy)
	{
		double num = _dist * 0.0016;
		Quaternion orientation = _pose.Orientation;
		Vector3 vector = Vector3.Transform(new Vector3(1f, 0f, 0f), orientation);
		Vector3 vector2 = Vector3.Transform(new Vector3(0f, 1f, 0f), orientation);
		_pan = new Vector3D(_pan.X - (double)(vector.X * (float)dx - vector2.X * (float)dy) * num, _pan.Y - (double)(vector.Y * (float)dx - vector2.Y * (float)dy) * num, _pan.Z - (double)(vector.Z * (float)dx - vector2.Z * (float)dy) * num);
		double num2 = Math.Sqrt(_pan.X * _pan.X + _pan.Y * _pan.Y + _pan.Z * _pan.Z);
		double num3 = _radius * 2.5;
		if (num2 > num3)
		{
			_pan = new Vector3D(_pan.X * num3 / num2, _pan.Y * num3 / num2, _pan.Z * num3 / num2);
		}
	}

	public static void ResetView()
	{
		_yawT = Math.Round(_yawT / (Math.PI * 2.0)) * Math.PI * 2.0 + Math.PI / 4.0;
		_pitchT = 0.42;
		_distT = Math.Max(MinDist, _radius * 2.6);
		_pan = default;
	}

	public static void Track(Vector3D center, double radius)
	{
		_centerTarget = center;
		_radius = Math.Max(4.0, radius);
		_distT = Math.Clamp(_distT, MinDist, MaxDist);
	}

	public static void Update(bool uiOpen)
	{
		if (!Active)
		{
			return;
		}
		long ticks = DateTime.UtcNow.Ticks;
		double num = Math.Clamp((double)(ticks - _lastTicks) / 10000000.0, 0.0, 0.1);
		_lastTicks = ticks;
		_ = Config.Current;
		if (!uiOpen && SnapSystem.GameFocused())
		{
			int num2;
			if (!Hud.EditingName)
			{
				num2 = (Down(70) ? 1 : 0);
				if (num2 != 0 && !_fHeld)
				{
					ResetView();
				}
			}
			else
			{
				num2 = 0;
			}
			_fHeld = (byte)num2 != 0;
		}
		_pitchT = Math.Clamp(_pitchT, -0.7, 1.45);
		_distT = Math.Clamp(_distT, MinDist, MaxDist);
		double num3 = 1.0 - Math.Exp((0.0 - num) * 9.0);
		_yaw += (_yawT - _yaw) * num3;
		_pitch += (_pitchT - _pitch) * num3;
		_dist += (_distT - _dist) * num3;
		Vector3D vector3D = new Vector3D(_centerTarget.X + _pan.X, _centerTarget.Y + _pan.Y, _centerTarget.Z + _pan.Z);
		_center = new Vector3D(_center.X + (vector3D.X - _center.X) * num3, _center.Y + (vector3D.Y - _center.Y) * num3, _center.Z + (vector3D.Z - _center.Z) * num3);
		double num4 = Math.Cos(_pitch);
		Vector3D pos = new Vector3D(_center.X + _dist * num4 * Math.Sin(_yaw), _center.Y + _dist * Math.Sin(_pitch), _center.Z + _dist * num4 * Math.Cos(_yaw));
		pos = KeepInHangar(pos);
		Vector3 vector = Vector3.Normalize(new Vector3((float)(_center.X - pos.X), (float)(_center.Y - pos.Y), (float)(_center.Z - pos.Z)));
		Vector3 up = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(Vector3.Cross(vector, new Vector3(0f, 1f, 0f))), vector));
		_pose = new WorldTransform(pos, Quaternion.CreateFromForwardUp(vector, up));
		CameraComponent cameraComponent = Camera();
		if (cameraComponent != null)
		{
			try
			{
				cameraComponent.SetTransformOverride(_pose);
			}
			catch (Exception ex)
			{
				Log.Warn("Orbit camera: " + ex.Message);
			}
			SetCursor(!uiOpen);
			UpdateRay(cameraComponent, vector, up);
		}
	}

	private static Vector3D KeepInHangar(Vector3D pos)
	{
		(bool, WorldTransform, double, double, double, double, double) room = Gizmos.Room;
		if (!room.Item1)
		{
			return pos;
		}
		WorldTransform worldTransform = room.Item2;
		Vector3D vector3D = WorldTransform.TransformInv(pos, worldTransform);
		double num = 4.0;
		double num2 = Math.Clamp(vector3D.X, room.Item3 - room.Item6 + num, room.Item3 + room.Item6 - num);
		double num3 = Math.Clamp(vector3D.Z, room.Item4 - room.Item6 + num, room.Item4 + room.Item6 - num);
		double num4 = Math.Clamp(vector3D.Y, room.Item5 + 1.5, room.Item7 - num);
		if (num2 == vector3D.X && num4 == vector3D.Y && num3 == vector3D.Z)
		{
			return pos;
		}
		return WorldTransform.Transform(new Vector3D(num2, num4, num3), in worldTransform);
	}

	private static void UpdateRay(CameraComponent cam, Vector3 fallbackFwd, Vector3 up)
	{
		try
		{
			Vector2 screenPosition = Window()?.ClientMousePosition ?? default(Vector2);
			float ndcZ = 1f;
			float ndcZ2 = 0.5f;
			Vector3D vector3D = cam.ScreenToWorldPoint(in screenPosition, in ndcZ);
			Vector3D vector3D2 = cam.ScreenToWorldPoint(in screenPosition, in ndcZ2);
			Vector3D vector3D3 = new Vector3D(vector3D2.X - vector3D.X, vector3D2.Y - vector3D.Y, vector3D2.Z - vector3D.Z);
			double num = Math.Sqrt(vector3D3.X * vector3D3.X + vector3D3.Y * vector3D3.Y + vector3D3.Z * vector3D3.Z);
			Vector3 vector = ((num > 1E-06) ? new Vector3((float)(vector3D3.X / num), (float)(vector3D3.Y / num), (float)(vector3D3.Z / num)) : fallbackFwd);
			if (Vector3.Dot(vector, fallbackFwd) < 0f)
			{
				vector = -vector;
			}
			WorldTransform ray = new WorldTransform(_pose.Position, Quaternion.CreateFromForwardUp(vector, OrthoUp(vector, up)));
			lock (RayLock)
			{
				_ray = ray;
				_rayValid = true;
			}
		}
		catch (Exception ex)
		{
			lock (RayLock)
			{
				_ray = _pose;
				_rayValid = true;
			}
			if (!_rayWarned)
			{
				_rayWarned = true;
				Log.Warn("Cursor ray: " + ex.Message + " (aiming from the screen centre)");
			}
		}
	}

	private static Vector3 OrthoUp(Vector3 f, Vector3 up)
	{
		Vector3 value = Vector3.Cross(f, up);
		if (value.LengthSquared() < 1E-06f)
		{
			value = Vector3.Cross(f, new Vector3(1f, 0f, 0f));
		}
		return Vector3.Normalize(Vector3.Cross(Vector3.Normalize(value), f));
	}

	public static float FocusDepth()
	{
		if (!Active || !_rayValid)
		{
			return -1f;
		}
		WorldTransform ray;
		lock (RayLock)
		{
			ray = _ray;
		}
		Vector3 forward = Quaternion.GetForward(ray.Orientation);
		Vector3 forward2 = Quaternion.GetForward(_pose.Orientation);
		Vector3D vector3D = new Vector3D(_center.X - ray.Position.X, _center.Y - ray.Position.Y, _center.Z - ray.Position.Z);
		double num = vector3D.X * (double)forward2.X + vector3D.Y * (double)forward2.Y + vector3D.Z * (double)forward2.Z;
		double val = forward.X * forward2.X + forward.Y * forward2.Y + forward.Z * forward2.Z;
		return (float)Math.Clamp(num / Math.Max(0.25, val), 5.0, 2250.0);
	}

	public static double SnapTolerance(double t)
	{
		if (!Active)
		{
			return Config.Current.SnapRadius;
		}
		return Math.Max(Config.Current.SnapRadius, t * 0.05);
	}

	public static bool TryGetRay(out WorldTransform ray)
	{
		if (!Active || !_rayValid)
		{
			ray = default;
			return false;
		}
		lock (RayLock)
		{
			ray = _ray;
		}
		return true;
	}

	private static CameraComponent Camera()
	{
		try
		{
			return ((SnapSystem.Players?.LocalPlayerController)?.CameraSystem?.RenderCameraEntity)?.TryGet<CameraComponent>();
		}
		catch
		{
			return null;
		}
	}

	private static IPlatformWindow Window()
	{
		try
		{
			return Singleton<VRageCore>.Instance.Engine.Single<IPlatformWindows>()?.Window;
		}
		catch
		{
			return null;
		}
	}

	private static void SetCursor(bool show)
	{
		IPlatformWindow platformWindow = Window();
		if (platformWindow == null)
		{
			return;
		}
		try
		{
			if (show)
			{
				platformWindow.CaptureCursor = false;
				platformWindow.ShowCursor = true;
				_cursorShown = true;
			}
			else if (_cursorShown)
			{
				platformWindow.ShowCursor = false;
				platformWindow.CaptureCursor = true;
				_cursorShown = false;
			}
		}
		catch (Exception ex)
		{
			Log.Warn("Cursor: " + ex.Message);
		}
	}
}

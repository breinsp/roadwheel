#nullable enable
namespace Roadwheel;

using Godot;

/// <summary>All state a vehicle needs to carry on from here: for netcode, replays and saved games.</summary>
public sealed record VehicleSnapshot(
  Transform3D Transform,
  Vector3 Velocity,
  Vector3 Spin,
  DriveState Drive,
  WheelState[] Wheels,
  float[] TrackSpeeds,
  Vector3[] Turrets
);

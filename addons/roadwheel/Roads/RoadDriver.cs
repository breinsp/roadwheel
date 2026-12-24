#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>Drives a vehicle along a road through the same input a player has.</summary>
public sealed class RoadDriver {
  private readonly RoadPath _path;
  private float? _at;

  /// <summary>m/s, on a straight.</summary>
  public float Cruise { get; set; } = 18f;
  /// <summary>Sideways acceleration it takes bends at, m/s².</summary>
  public float Cornering { get; set; } = 3.5f;
  /// <summary>What it brakes with before a bend, m/s².</summary>
  public float Braking { get; set; } = 3f;
  /// <summary>Distance from the middle of the road, right positive.</summary>
  public float Lane { get; set; }

  public RoadDriver(RoadPath path) => _path = path;

  /// <summary>Where on the road the vehicle was last seen, m from the start.</summary>
  public float Distance => _at ?? 0f;

  /// <summary>How far the vehicle was from its lane, m.</summary>
  public float Error { get; private set; }

  public VehicleInput Drive(Vehicle vehicle) {
    var place = vehicle.GlobalPosition;
    var speed = vehicle.Speed;
    _at = _path.Project(place, _at);
    var here = _path.Sample(_at.Value);
    Error = (place - here.Position).Dot(here.Right) - Lane;

    // Pure pursuit: the circle that meets the lane some way ahead.
    var look = 4f + (vehicle.Spec.Size.Z * 0.5f) + (MathF.Abs(speed) * 0.45f);
    var goal = _path.Sample(_at.Value + look);
    var target = goal.Position + (goal.Right * Lane) - place;
    var local = vehicle.GlobalBasis.Transposed() * target;
    var distance = MathF.Max(1f, (local.X * local.X) + (local.Z * local.Z));
    var curvature = 2f * local.X / distance;
    var steer = vehicle.Sim.SteerFor(curvature, speed);

    var wanted = Cruise;
    // With something left to correct the line, which a tank needs more than a car.
    var cornering = MathF.Min(Cornering, vehicle.Spec.Steering.MaxLateral * 0.45f);
    for (var ahead = 0f; ahead < 8f + (speed * speed / Braking * 0.6f); ahead += 4f) {
      var bend = MathF.Abs(_path.Sample(_at.Value + ahead).Curvature);
      var allowed = MathF.Sqrt(cornering / MathF.Max(bend, 1e-4f));
      wanted = MathF.Min(wanted, MathF.Sqrt((allowed * allowed) + (2f * Braking * ahead)));
    }
    if (!_path.Closed) {
      wanted = MathF.Min(wanted, MathF.Sqrt(2f * Braking * MathF.Max(0f, _path.Length - _at.Value - 2f)));
    }
    var error = wanted - speed;
    return error < -0.7f
      ? new VehicleInput(0f, steer, Math.Clamp(-error * 0.22f, 0f, 1f))
      : new VehicleInput(Math.Clamp((error * 0.5f) + 0.12f, 0f, 1f), steer);
  }
}

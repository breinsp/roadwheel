namespace Roadwheel.Test;

using System;
using Godot;

/// <summary>A vehicle on an endless plane, without a physics engine: only the simulation.</summary>
public sealed class Bench {
  public const float Tick = 1f / 60f;

  public VehicleSpec Spec { get; }
  public VehicleSim Sim { get; }
  public BodyState Body;
  public Vector3 Normal { get; }
  public Surface Surface { get; set; } = Surface.Asphalt;
  public Vector3 Start { get; private set; }

  /// <param name="slope">Rise per meter toward -Z.</param>
  public Bench(VehicleSpec spec, float slope = 0f) {
    Spec = spec;
    Sim = new VehicleSim(spec);
    var angle = MathF.Atan(slope);
    var basis = new Basis(Vector3.Right, angle);
    Normal = basis.Y;
    Body = new BodyState { Rotation = basis, Center = basis * spec.CenterOfMass };
    Start = Body.Center;
  }

  public Vector3 Ahead => -Body.Rotation.Z;
  public float Speed => Body.Velocity.Dot(Ahead);
  public float Time { get; private set; }
  /// <summary>Of the wheels above the plane, if it is level.</summary>
  public float Height => Body.Center.Y - Spec.CenterOfMass.Y;

  public void Run(float seconds, VehicleInput input) => Run(seconds, _ => input);

  public void Run(float seconds, Func<Bench, VehicleInput> driver) {
    for (var t = 0; t < (int)MathF.Round(seconds / Tick); t++) {
      for (var i = 0; i < Spec.Wheels.Count; i++) {
        var wheel = Spec.Wheels[i];
        var down = -Body.Rotation.Y;
        var top = Body.Center + (Body.Rotation * (wheel.Mount - Spec.CenterOfMass + (Vector3.Up * wheel.Travel)));
        var distance = top.Dot(Normal) / MathF.Max(0.01f, -down.Dot(Normal));
        var compression = wheel.Travel + wheel.Radius - distance;
        Sim.Contacts[i] = new WheelContact {
          Touching = compression > 0f && down.Dot(Normal) < -0.2f, Compression = compression,
          Point = top + (down * distance), Normal = Normal, Surface = Surface,
        };
      }
      Sim.Height = Height;
      Sim.Step(ref Body, driver(this), Vector3.Down * 9.8f, Tick, out _);
      Body.Center += Body.Velocity * Tick;
      var spin = Body.Spin.Length();
      if (spin > 1e-6f) { Body.Rotation = (new Basis(Body.Spin / spin, spin * Tick) * Body.Rotation).Orthonormalized(); }
      Time += Tick;
    }
  }

  /// <summary>Speed with full drive once it no longer rises.</summary>
  public float ReachTopSpeed(float limit = 120f) {
    var before = -1f;
    while (Time < limit) {
      Run(5f, new VehicleInput(1f, 0f));
      if (Speed - before < 0.1f && Time > 20f) { break; }
      before = Speed;
    }
    return Speed;
  }
}

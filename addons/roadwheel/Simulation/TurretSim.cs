#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>Turns a turret and its gun toward a direction in the world, at the rates it has.</summary>
public sealed class TurretSim {
  public TurretSpec Spec { get; }
  /// <summary>Radians to the left of straight ahead.</summary>
  public float Yaw { get; set; }
  /// <summary>Radians above level.</summary>
  public float Pitch { get; set; }
  /// <summary>Seconds until it can fire again.</summary>
  public float Reload { get; set; }

  /// <summary>The left one of two is next. See <see cref="TurretSpec.Apart"/>.</summary>
  public bool Left { get; internal set; }

  /// <summary>Neither turns nor tilts.</summary>
  public bool Stuck { get; internal set; }
  /// <summary>Does not fire.</summary>
  public bool Silent { get; internal set; }
  /// <summary>Nothing holds the barrel up.</summary>
  internal bool Drops { get; set; }

  public TurretSim(TurretSpec spec) => Spec = spec;

  /// <summary>Unit direction of the barrel in the vehicle's space.</summary>
  public Vector3 Direction => new(
    -MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), -MathF.Cos(Yaw) * MathF.Cos(Pitch));

  /// <summary>End of the barrel in the vehicle's space.</summary>
  public Vector3 Muzzle =>
    Spec.Pivot + Spec.Trunnion.Rotated(Vector3.Up, Yaw) + (Direction * Spec.BarrelLength);

  /// <summary>Moves toward <paramref name="target"/> (in the vehicle's space); null holds still.</summary>
  public void Step(Vector3? target, float dt) {
    Reload = MathF.Max(0f, Reload - dt);
    if (Drops) { Pitch = Mathf.MoveToward(Pitch, Spec.MinPitch, 0.6f * dt); }
    if (Stuck) { return; }
    if (target is not { } to || to.LengthSquared() < 1e-6f) { return; }
    to = to.Normalized();
    var pitch = Math.Clamp(MathF.Asin(Math.Clamp(to.Y, -1f, 1f)), Spec.MinPitch, Spec.MaxPitch);
    Pitch = Mathf.MoveToward(Pitch, pitch, Spec.PitchRate * dt);
    if ((to.X * to.X) + (to.Z * to.Z) < 1e-6f) { return; }

    var yaw = MathF.Atan2(-to.X, -to.Z);
    if (Spec.YawLimit >= MathF.PI) {
      var way = Mathf.Wrap(yaw - Yaw, -MathF.PI, MathF.PI);
      Yaw = Mathf.Wrap(Yaw + Math.Clamp(way, -Spec.YawRate * dt, Spec.YawRate * dt), -MathF.PI, MathF.PI);
    }
    else {
      Yaw = Mathf.MoveToward(Yaw, Math.Clamp(yaw, -Spec.YawLimit, Spec.YawLimit), Spec.YawRate * dt);
    }
  }

  /// <summary>True if a shot left the barrel; the reload starts.</summary>
  public bool TryFire() {
    if (Reload > 0f || Silent) { return false; }
    Reload = Spec.ReloadTime;
    return true;
  }
}

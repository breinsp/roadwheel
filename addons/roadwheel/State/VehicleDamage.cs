#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>What a hit can break.</summary>
public enum VehiclePart { Hull, Engine, Wheel, Track, Turret, Gun, Rotor, TailRotor }

/// <summary>
/// What is broken on a vehicle: everything one sees and feels of it follows from this, so it is all
/// that has to be sent. It fits into eight bytes, see <see cref="ToBits"/>. Whether something breaks is
/// up to you; give the result to <see cref="Vehicle.Break"/>.
/// </summary>
public readonly record struct VehicleDamage {
  /// <summary>0 is as new, 1 as bad as it gets: soot, dents, and loose parts that are gone.</summary>
  public float Wear { get; init; }
  /// <summary>One bit for each wheel without a tire. Wheels in a track have none to lose.</summary>
  public uint Wheels { get; init; }
  /// <summary>One bit for each track that came off.</summary>
  public byte Tracks { get; init; }
  /// <summary>One bit for each turret that no longer turns, nor its gun with it.</summary>
  public byte Turrets { get; init; }
  /// <summary>One bit for each turret whose gun no longer fires.</summary>
  public byte Guns { get; init; }
  /// <summary>One bit for each turret that was blown off.</summary>
  public byte Lost { get; init; }
  /// <summary>It does not run anymore.</summary>
  public bool Engine { get; init; }
  /// <summary>Its rotor no longer carries it: down it goes.</summary>
  public bool Rotor { get; init; }
  /// <summary>Nothing holds it against the turning of its rotor. Fast, its tail still does a little.</summary>
  public bool TailRotor { get; init; }
  /// <summary>Burnt out: nothing works, and it looks like it.</summary>
  public bool Wreck { get; init; }

  public static VehicleDamage None => default;

  /// <summary>The same with one more part broken.</summary>
  public VehicleDamage With(VehiclePart part, int index = 0) => part switch {
    VehiclePart.Engine => this with { Engine = true },
    VehiclePart.Wheel => this with { Wheels = Wheels | (1u << index) },
    VehiclePart.Track => this with { Tracks = (byte)(Tracks | (1 << index)) },
    VehiclePart.Turret => this with { Turrets = (byte)(Turrets | (1 << index)) },
    VehiclePart.Gun => this with { Guns = (byte)(Guns | (1 << index)) },
    VehiclePart.Rotor => this with { Rotor = true },
    VehiclePart.TailRotor => this with { TailRotor = true },
    _ => this,
  };

  /// <summary>Whether a part is broken.</summary>
  public bool Has(VehiclePart part, int index = 0) => Wreck || part switch {
    VehiclePart.Engine => Engine,
    VehiclePart.Wheel => (Wheels & (1u << index)) != 0,
    VehiclePart.Track => (Tracks & (1 << index)) != 0,
    VehiclePart.Turret => ((Turrets | Lost) & (1 << index)) != 0,
    VehiclePart.Gun => ((Guns | Lost) & (1 << index)) != 0,
    VehiclePart.Rotor => Rotor,
    VehiclePart.TailRotor => TailRotor,
    _ => false,
  };

  /// <summary>Burnt out, on its rims. What was broken before stays so.</summary>
  /// <param name="turretsOff">Blows its turrets off as well.</param>
  public VehicleDamage Wrecked(VehicleSpec spec, bool turretsOff = false) => this with {
    Wear = 1f, Wreck = true, Engine = true,
    Wheels = spec.IsTracked ? Wheels : (1u << spec.Wheels.Count) - 1u,
    Lost = turretsOff ? (byte)((1 << spec.Turrets.Count) - 1) : Lost,
  };

  /// <summary>All of it in one number, with the wear in steps of 1/255.</summary>
  public ulong ToBits() =>
    (ulong)MathF.Round(Math.Clamp(Wear, 0f, 1f) * 255f) | ((ulong)Wheels << 8) | ((ulong)(Tracks & 15) << 40)
    | ((ulong)(Turrets & 15) << 44) | ((ulong)(Guns & 15) << 48) | ((ulong)(Lost & 15) << 52) | (Engine ? 1UL << 56 : 0UL) | (Wreck ? 1UL << 57 : 0UL)
    | (Rotor ? 1UL << 58 : 0UL) | (TailRotor ? 1UL << 59 : 0UL);

  public static VehicleDamage FromBits(ulong bits) => new() {
    Wear = (bits & 255) / 255f, Wheels = (uint)(bits >> 8), Tracks = (byte)((bits >> 40) & 15), Turrets = (byte)((bits >> 44) & 15),
    Guns = (byte)((bits >> 48) & 15), Lost = (byte)((bits >> 52) & 15), Engine = (bits & (1UL << 56)) != 0, Wreck = (bits & (1UL << 57)) != 0,
    Rotor = (bits & (1UL << 58)) != 0, TailRotor = (bits & (1UL << 59)) != 0,
  };

  /// <summary>What is behind a place on the outside, in the vehicle's space, and which one of them.</summary>
  /// <param name="yaw">How far its first turret is turned, radians.</param>
  public static (VehiclePart Part, int Index) PartAt(VehicleSpec spec, Vector3 at, float yaw = 0f) {
    if (spec.Rotor is { } rotor) {
      if (rotor.TailRadius > 0f && at.DistanceTo(rotor.TailHub) < rotor.TailRadius * 0.7f) { return (VehiclePart.TailRotor, 0); }
      var mast = at - rotor.Hub;
      if (mast.Y > -0.55f && new Vector2(mast.X, mast.Z).Length() < rotor.Radius * 0.12f) { return (VehiclePart.Rotor, 0); }
    }
    // The last ones first, as they sit on the others.
    for (var t = spec.Turrets.Count - 1; t >= 0; t--) {
      var turret = spec.Turrets[t];
      var local = (at - turret.Pivot).Rotated(Vector3.Up, t == 0 ? -yaw : 0f);
      if (turret.On >= 0) {
        var carrier = spec.Turrets[turret.On];
        // Whichever way it points.
        var there = (at - carrier.Pivot).Rotated(Vector3.Up, turret.On == 0 ? -yaw : 0f) - turret.Pivot;
        if (!turret.Coaxial && there.Y > 0.05f && there.Length() < 0.7f) { return (VehiclePart.Gun, t); }
        continue;
      }
      var gun = local - turret.Trunnion;
      if (turret.Fixed) {
        // The tubes on either side.
        var aside = MathF.Abs(gun.X) - (turret.Apart / 2f);
        if (MathF.Abs(aside) < turret.BarrelRadius + 0.3f && MathF.Abs(gun.Y) < 0.4f && MathF.Abs(gun.Z) < turret.BarrelLength + 0.2f) { return (VehiclePart.Gun, t); }
        continue;
      }
      // One that hangs under the hull is upside down.
      var up = turret.Trunnion.Y < 0f ? -local.Y : local.Y;
      // Not only the thin barrel: also where it goes into the turret.
      if (gun.Z < 0f && gun.Z > -turret.BarrelLength - 0.3f && MathF.Abs(gun.X) < turret.BarrelRadius + 0.3f && MathF.Abs(gun.Y) < 0.9f && up > 0.05f) {
        return (VehiclePart.Gun, t);
      }
      var reach = MathF.Abs(turret.Trunnion.Z) + 0.8f;
      if (up > 0.05f && new Vector2(local.X, local.Z).Length() < reach) { return (VehiclePart.Turret, t); }
    }
    var (nearest, best) = (-1, float.MaxValue);
    for (var i = 0; i < spec.Wheels.Count; i++) {
      var wheel = spec.Wheels[i];
      if (wheel.Skid) { continue; }
      var off = at - wheel.Mount - (Vector3.Up * (wheel.Travel * 0.4f));
      var away = new Vector2(off.Y, off.Z).Length() - wheel.Radius;
      if (MathF.Abs(off.X) > (wheel.Width * 0.5f) + 0.25f || away > 0.25f || away >= best) { continue; }
      (nearest, best) = (i, away);
    }
    if (nearest >= 0) {
      var track = spec.Wheels[nearest].Track;
      return track >= 0 ? (VehiclePart.Track, track) : (VehiclePart.Wheel, nearest);
    }
    var engine = at - spec.EngineAt;
    return MathF.Abs(engine.Z) < MathF.Min(1.5f, spec.Size.Z * 0.22f) && MathF.Abs(engine.X) < spec.Size.X * 0.5f ? (VehiclePart.Engine, 0) : (VehiclePart.Hull, 0);
  }
}

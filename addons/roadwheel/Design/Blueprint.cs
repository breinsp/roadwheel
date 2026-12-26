#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public enum BodyStyle { Buggy, Pickup, Van, Truck, Armored, Tank, Helicopter, Plane }

public enum DriveLayout { Front, Rear, All }

/// <summary>Where one wheel goes and what it does. What is left out comes from the blueprint.</summary>
public sealed record WheelPlacement {
  /// <summary>Middle of the wheel to the right of the vehicle's middle, m.</summary>
  public float X { get; init; }
  /// <summary>Behind the vehicle's middle, m; negative is in front of it.</summary>
  public float Z { get; init; }
  /// <summary>Puts the same wheel on the other side too.</summary>
  public bool Mirror { get; init; } = true;
  public float? Radius { get; init; }
  public float? Width { get; init; }
  public bool Steer { get; init; }
  public bool Drive { get; init; }
  public bool Brake { get; init; } = true;
  /// <summary>Held by the handbrake; by default if it does not steer.</summary>
  public bool? Handbrake { get; init; }
  /// <summary>Runs in the track of its side, together with all others that do.</summary>
  public bool Track { get; init; }
  /// <summary>A spot of a skid that rests on the ground there: it never turns, and the parts of the hull show it.</summary>
  public bool Skid { get; init; }
  public float? Sag { get; init; }
  public float? Travel { get; init; }
}

/// <summary>Where the ends of a track are. What is left out follows from the road wheels.</summary>
public sealed record TrackPlacement {
  /// <summary>The front wheel's [z, y], m.</summary>
  public Vector2? Idler { get; init; }
  /// <summary>The [z, y] of the wheel that drives it, m.</summary>
  public Vector2? Sprocket { get; init; }
  /// <summary>Of both, with the belt, m.</summary>
  public float? Radius { get; init; }
}

/// <summary>A turret by hand. What is left out comes from the style and the caliber.</summary>
public sealed record TurretPlacement {
  /// <summary>Where the gun tilts, from the middle of the turret's ring, m.</summary>
  public Vector3? Gun { get; init; }
  /// <summary>From there to the muzzle, m.</summary>
  public float? BarrelLength { get; init; }
  public float? BarrelRadius { get; init; }
  /// <summary>Seconds between shots.</summary>
  public float? Reload { get; init; }
  /// <summary>Degrees per second, to the side and up.</summary>
  public Vector2? Rate { get; init; }
  /// <summary>Lowest and highest angle of the gun, degrees.</summary>
  public Vector2? Pitch { get; init; }
  /// <summary>From the middle of its ring.</summary>
  public IReadOnlyList<PartSpec>? Parts { get; init; }
  /// <summary>What tilts with the gun, from where it tilts, instead of a plain barrel.</summary>
  public IReadOnlyList<PartSpec>? GunParts { get; init; }
}

/// <summary>A rotor by hand. What is left out follows from size, weight and power.</summary>
public sealed record RotorPlacement {
  /// <summary>Where the blades meet, from the middle of the vehicle on the ground, m.</summary>
  public Vector3? Hub { get; init; }
  public float? Radius { get; init; }
  public int? Blades { get; init; }
  /// <summary>Width of a blade, m.</summary>
  public float? Chord { get; init; }
  public Vector3? TailHub { get; init; }
  /// <summary>0 is no rotor at the tail.</summary>
  public float? TailRadius { get; init; }
  public int? TailBlades { get; init; }
  /// <summary>Between the two blades of a pair, degrees, if the pairs at the tail cross like scissors.</summary>
  public float? TailAngle { get; init; }
  /// <summary>What notes its gears make at full speed, Hz, up to four, the deepest first.</summary>
  public IReadOnlyList<float>? Gears { get; init; }
  /// <summary>How far it leans to speed up, degrees.</summary>
  public float? Tilt { get; init; }
  /// <summary>How far it leans into a bend at speed, degrees.</summary>
  public float? Bank { get; init; }
  /// <summary>Up and down, m/s.</summary>
  public float? ClimbRate { get; init; }
  public float? SinkRate { get; init; }
  /// <summary>On the spot, degrees per second.</summary>
  public float? TurnRate { get; init; }
  /// <summary>How fast it leans while the pilot holds it himself, degrees per second.</summary>
  public float? PitchRate { get; init; }
  public float? RollRate { get; init; }
}

/// <summary>Wings by hand. What is left out follows from size and weight.</summary>
public sealed record WingPlacement {
  /// <summary>m².</summary>
  public float? Area { get; init; }
  /// <summary>From tip to tip, m.</summary>
  public float? Span { get; init; }
  /// <summary>Of all engines together, kN.</summary>
  public float? Thrust { get; init; }
  /// <summary>A flame behind it at full power.</summary>
  public bool Burner { get; init; }
  /// <summary>Seconds from idling to full power.</summary>
  public float? Spool { get; init; }
  /// <summary>How hard it can pull, as a multiple of its weight.</summary>
  public float? MaxLoad { get; init; }
  /// <summary>Degrees per second.</summary>
  public float? RollRate { get; init; }
  public float? PitchRate { get; init; }
  /// <summary>How steeply the air may meet them, degrees.</summary>
  public float? Stall { get; init; }
}

/// <summary>Another gun: beside the main one, on the turret or on the hull. What is left out comes from the caliber.</summary>
public sealed record GunPlacement {
  /// <summary>mm.</summary>
  public float Caliber { get; init; } = 7.62f;
  /// <summary>Beside the main gun, and pointing where that points: the gunner's second trigger.</summary>
  public bool Coaxial { get; init; }
  /// <summary>The gun whose gunner fires this one with their other trigger, wherever it is.</summary>
  public int? SecondOf { get; init; }
  /// <summary>Two of them this far apart that fire in turn, m.</summary>
  public float Apart { get; init; }
  /// <summary>Push of one shot, N·s. A rocket has next to none.</summary>
  public float? Recoil { get; init; }
  /// <summary>On the hull, although there is a turret.</summary>
  public bool OnHull { get; init; }
  /// <summary>
  /// Where it turns, in the space of the turret or the hull; one beside the main gun has its muzzle that far from
  /// where the main gun tilts, m.
  /// </summary>
  public Vector3 Place { get; init; }
  /// <summary>Where it tilts, from there, m.</summary>
  public Vector3 Gun { get; init; }
  /// <summary>From where it tilts to the muzzle, m.</summary>
  public float? BarrelLength { get; init; }
  /// <summary>Seconds between shots.</summary>
  public float? Reload { get; init; }
  /// <summary>Degrees per second, to the side and up.</summary>
  public Vector2 Rate { get; init; } = new(120f, 90f);
  /// <summary>Lowest and highest angle, degrees.</summary>
  public Vector2 Pitch { get; init; } = new(-10f, 50f);
  /// <summary>Degrees to either side; 180 is all the way round, and 0 with a single <see cref="Pitch"/> is fixed.</summary>
  public float Arc { get; init; } = 180f;
  /// <summary>What turns with it, from where it turns.</summary>
  public IReadOnlyList<PartSpec>? Parts { get; init; }
  /// <summary>What tilts with it, from where it tilts, instead of a plain barrel.</summary>
  public IReadOnlyList<PartSpec>? GunParts { get; init; }
}

/// <summary>
/// A vehicle in the few numbers a person would give. <see cref="Build"/> works out the rest the way
/// an engineer would: springs from the load and how soft the ride should be, gears from the top
/// speed, brakes from the grip.
/// </summary>
public sealed record Blueprint {
  public string Name { get; init; } = "Vehicle";
  public BodyStyle Style { get; init; } = BodyStyle.Pickup;
  public float Length { get; init; } = 4.6f;
  public float Width { get; init; } = 1.9f;
  public float Height { get; init; } = 1.7f;
  /// <summary>Gap between the ground and the hull.</summary>
  public float Clearance { get; init; } = 0.3f;
  public float Mass { get; init; } = 1600f;
  public float PowerKw { get; init; } = 120f;
  /// <summary>m/s.</summary>
  public float TopSpeed { get; init; } = 45f;
  public float RedlineRpm { get; init; } = 5500f;
  /// <summary>For the sound. By default slow engines are diesels.</summary>
  public EngineKind? Engine { get; init; }
  /// <summary>For the sound; by default as many as the power needs.</summary>
  public int? Cylinders { get; init; }
  /// <summary>How deep and rough it sounds, 0 to 1.</summary>
  public float Growl { get; init; }
  /// <summary>Whether a turbo can be heard; by default in diesels.</summary>
  public bool? Turbo { get; init; }
  public int Gears { get; init; } = 5;
  /// <summary>
  /// The slope it can climb, on grass: 0.6 rises 6 m over 10 m. Where <see cref="Gears"/> are too high for that it gets
  /// a low one more, for hills only. By default 0.6 where every wheel or belt drives, and what the gears give where they
  /// do not. Tires without grip still stop it earlier.
  /// </summary>
  public float? Climbs { get; init; }
  /// <summary>Axles, or road wheels on each side of a tracked vehicle.</summary>
  public int Axles { get; init; } = 2;
  public int SteeredAxles { get; init; } = 1;
  public DriveLayout Drive { get; init; } = DriveLayout.Rear;
  public float WheelRadius { get; init; } = 0.38f;
  public float WheelWidth { get; init; } = 0.26f;
  /// <summary>Sag of the springs under the vehicle's own weight, m. More is softer.</summary>
  public float Sag { get; init; } = 0.12f;
  public float Travel { get; init; } = 0.28f;
  /// <summary>1 is critically damped.</summary>
  public float Damping { get; init; } = 0.4f;
  public float Grip { get; init; } = 1f;
  /// <summary>0 is a road tire, 1 a coarse one for soft ground. Tracks always count as coarse.</summary>
  public float Tread { get; init; } = 0.3f;
  /// <summary>How much the driven wheels are held at one speed, 0 to 1.</summary>
  public float DiffLock { get; init; } = 0.3f;
  public bool TractionControl { get; init; } = true;
  public bool AntiLock { get; init; } = true;
  /// <summary>How much it brakes by itself while no pedal is pressed, 0 to 1. Heavy vehicles have retarders for that.</summary>
  public float CoastBrake { get; init; } = 0.1f;
  /// <summary>How firmly the steering corrects pushing straight on and sliding out, 0 to 3.</summary>
  public float SteerAssist { get; init; } = 1.5f;
  public float MaxSteerDegrees { get; init; } = 34f;
  public int Passengers { get; init; } = 1;
  /// <summary>Barrel caliber in mm; 0 is no turret.</summary>
  public float GunCaliber { get; init; }
  /// <summary>Where the turret turns; by default where the style puts it.</summary>
  public Vector3? TurretAt { get; init; }
  public Color Paint { get; init; } = new(0.55f, 0.2f, 0.14f);

  /// <summary>
  /// Every wheel by hand. Then <see cref="Axles"/>, <see cref="SteeredAxles"/> and <see cref="Drive"/>
  /// do not count. Null spreads the axles over the length.
  /// </summary>
  public IReadOnlyList<WheelPlacement>? Wheels { get; init; }
  /// <summary>How far behind the vehicle's middle its weight is; by default in the middle of the wheels.</summary>
  public float? BalanceZ { get; init; }
  /// <summary>Hull made of parts, instead of the one of the style.</summary>
  public IReadOnlyList<PartSpec>? Parts { get; init; }
  /// <summary>Parts on top of the hull, whichever it is.</summary>
  public IReadOnlyList<PartSpec>? Details { get; init; }
  public TurretPlacement? Turret { get; init; }
  /// <summary>More guns than the one of the turret. For seats they are turret 1, 2 and so on, or from 0 without a turret.</summary>
  public IReadOnlyList<GunPlacement>? Guns { get; init; }
  public TrackPlacement? Track { get; init; }
  public RotorPlacement? Rotor { get; init; }
  public WingPlacement? Wings { get; init; }
  /// <summary>Of the wheels, inside the tires; bare metal by default.</summary>
  public Color? Rims { get; init; }
  /// <summary>Seats by hand, instead of the ones of the style. The first is the first to be taken.</summary>
  public IReadOnlyList<SeatSpec>? Seats { get; init; }

  /// <summary>Exhaust pipes by hand, instead of the ones of the style. An empty list is an electric one.</summary>
  public IReadOnlyList<ExhaustSpec>? Exhausts { get; init; }
  /// <summary>Where the engine is, for its sound and for smoke; by default where the style has it.</summary>
  public Vector3? EngineAt { get; init; }

  public bool Flies => Style is BodyStyle.Helicopter or BodyStyle.Plane;

  public bool IsTracked => Wheels is null ? Style == BodyStyle.Tank : Wheels.Any(w => w.Track);

  /// <exception cref="ArgumentException">The wheels cannot carry or drive a vehicle; the message says why.</exception>
  public VehicleSpec Build() {
    var weight = Mass * 9.8f;
    var wings = Style == BodyStyle.Plane ? MakeWings() : null;
    var places = Layout();
    var balance = BalanceZ ?? places.Average(w => w.Z);
    var loads = Loads(places, weight, balance);
    var center = new Vector3(0f, Clearance + ((Height - Clearance) * (Flies ? 0.4f : IsTracked ? 0.32f : 0.24f)), balance);
    var wheels = MakeWheels(places, loads);
    var belts = IsTracked ? Belts(places, weight, SprocketRadius(places)) : Array.Empty<TrackSpec>();
    // The presets are balanced by hand.
    var safe = Wheels is null ? (Side: float.MaxValue, Along: float.MaxValue) : SafeAcceleration(places, center, backs: wings is null);
    var braking = (wheels.Sum(w => w.BrakeTorque / w.Radius) + belts.Sum(t => t.BrakeTorque / t.SprocketRadius)) / Mass;
    if (braking > safe.Along) {
      var share = safe.Along / braking;
      wheels = wheels.ConvertAll(w => w with { BrakeTorque = w.BrakeTorque * share });
      belts = Array.ConvertAll(belts, t => t with { BrakeTorque = t.BrakeTorque * share });
    }
    var inertia = BoxInertia(Mass, Width * 0.85f, (Height - Clearance) * 0.8f, Length * 0.8f);
    var steersByTracks = IsTracked && !places.Any(w => w.Steer);

    var redline = RedlineRpm * MathF.Tau / 60f;
    var peakTorque = PowerKw * 1000f / (redline * 0.82f);
    var sprocket = SprocketRadius(places);
    var radius = IsTracked ? sprocket : (places.Find(w => w.Drive) ?? places[0]).Radius!.Value;
    var top = redline * 0.96f / (TopSpeed / radius);
    var spread = MathF.Min(1.62f, MathF.Pow(IsTracked ? 9f : Mass > 5000f ? 8f : 4.6f, 1f / MathF.Max(1, Gears - 1)));
    var ratios = new List<float>();
    for (var gear = 0; gear < Gears; gear++) {
      ratios.Add(top * MathF.Pow(spread, Gears - 1 - gear));
    }
    var climbs = Flies ? 0f : Climbs ?? (IsTracked || places.All(w => w.Drive) ? 0.6f : 0f);
    // With a tenth to spare over its weight and the grass, from the torque there is as the clutch bites.
    var slope = MathF.Atan(climbs);
    var low = weight * (MathF.Sin(slope) + (0.05f * MathF.Cos(slope))) * 1.1f * radius / (peakTorque * 0.9f * 0.9f);
    var hasLow = climbs > 0f && low > ratios[0] * 1.05f;
    // Backwards there is only one gear: between the low one and the first, slow but good for most hills.
    var reverse = 0.95f * (hasLow ? MathF.Sqrt(low * ratios[0]) : ratios[0]);
    if (hasLow) { ratios.Insert(0, low); }

    var rotor = Style == BodyStyle.Helicopter ? MakeRotor() : null;
    var kind = Engine ?? (Flies ? EngineKind.Turbine : RedlineRpm < 3500f ? EngineKind.Diesel : EngineKind.Petrol);
    var body = Bodywork.Of(this, places);
    AddGuns(body.Turrets);
    foreach (var seat in Seats ?? body.Seats) {
      Need(seat.Turret < body.Turrets.Count, $"the seat \"{seat.Name}\" is in turret {seat.Turret}, which is not there.");
      Need(!seat.Aims || (seat.Turret >= 0 && body.Turrets[seat.Turret].SecondOf < 0), $"the seat \"{seat.Name}\" cannot aim that gun.");
    }
    return new VehicleSpec {
      Name = Name,
      Mass = Mass,
      CenterOfMass = center,
      Inertia = inertia,
      // What flies leans to go forward, and this ends that at its top speed.
      DragArea = rotor is not null ? Mass * 9.8f * MathF.Tan(rotor.MaxTilt) / (0.6f * TopSpeed * TopSpeed)
        : wings is not null ? wings.Thrust / (0.6f * TopSpeed * TopSpeed) : Width * Height * (Style is BodyStyle.Truck or BodyStyle.Armored or BodyStyle.Tank ? 0.75f : 0.42f),
      Wheels = wheels,
      Tracks = belts,
      Engine = new EngineSpec {
        Kind = kind,
        Growl = Math.Clamp(Growl, 0f, 1f),
        Cylinders = Cylinders ?? (kind == EngineKind.Diesel
          ? PowerKw switch { < 120f => 4, < 370f => 6, < 650f => 8, _ => 12 }
          : PowerKw switch { < 115f => 4, < 200f => 6, _ => 8 }),
        Turbo = Turbo ?? kind == EngineKind.Diesel,
        PeakTorque = peakTorque,
        IdleRpm = MathF.Max(600f, RedlineRpm * 0.15f),
        RedlineRpm = RedlineRpm,
        Inertia = 0.0009f * peakTorque,
        Friction = peakTorque * 0.22f,
      },
      Gearbox = new GearboxSpec {
        Forward = [.. ratios],
        HasLow = hasLow,
        Reverse = reverse,
        ShiftTime = Mass > 5000f ? 0.35f : 0.22f,
        ClutchTorque = peakTorque * 1.8f,
        Lock = DiffLock * weight * Grip * WheelRadius / wheels.Count,
      },
      Rotor = rotor,
      Wings = wings,
      TractionControl = TractionControl,
      AntiLock = AntiLock,
      CoastBrake = CoastBrake,
      Steering = new SteeringSpec {
        MaxAngle = Mathf.DegToRad(MaxSteerDegrees),
        Rate = Mass > 5000f ? 4f : 6f,
        MaxLateral = MathF.Min((steersByTracks ? 5f : IsTracked ? 7f : 11f) * Grip, safe.Side),
        Assist = SteerAssist,
        TrackTorque = weight * sprocket * 0.8f,
      },
      Seats = Seats ?? body.Seats,
      Turrets = body.Turrets.ConvertAll(t => t with { Parts = Whole(t.Parts), GunParts = Whole(t.GunParts) }),
      Parts = Whole((Parts ?? body.Parts).Concat(Details ?? [])),
      Exhausts = Exhausts ?? body.Exhausts,
      EngineAt = EngineAt ?? body.EngineAt,
      Paint = Paint,
      Rims = Rims ?? new Color(0.46f, 0.46f, 0.44f),
      Size = new Vector3(Width, Height, Length),
    };
  }

  private void AddGuns(List<TurretSpec> turrets) {
    var main = turrets.Count > 0 ? 0 : -1;
    foreach (var gun in Guns ?? []) {
      var caliber = gun.Caliber / 1000f;
      Need(!gun.Coaxial || main >= 0, "there is no gun for one to be beside.");
      Need(caliber > 0f, "a gun needs a \"caliber\".");
      turrets.Add(new TurretSpec {
        On = gun.OnHull ? -1 : main, Coaxial = gun.Coaxial, Pivot = gun.Place, Trunnion = gun.Coaxial ? Vector3.Zero : gun.Gun,
        // One beside the main gun is drawn with it.
        BarrelLength = gun.BarrelLength ?? (gun.Coaxial ? 0f : Math.Clamp(caliber * 80f, 0.5f, 3f)), BarrelRadius = caliber * 1.5f,
        YawRate = Mathf.DegToRad(gun.Rate.X), PitchRate = Mathf.DegToRad(gun.Rate.Y),
        MinPitch = Mathf.DegToRad(gun.Pitch.X), MaxPitch = Mathf.DegToRad(gun.Pitch.Y), YawLimit = Mathf.DegToRad(gun.Arc),
        SecondOf = gun.Coaxial ? main : gun.SecondOf ?? -1, Apart = gun.Apart,
        Recoil = gun.Recoil ?? Recoil(caliber), ReloadTime = gun.Reload ?? (caliber < 0.01f ? 0.08f : 0.12f),
        Parts = gun.Parts ?? [], GunParts = gun.GunParts ?? [],
      });
    }
    Need(turrets.TrueForAll(t => t.SecondOf < turrets.Count && (t.SecondOf < 0 || t.SecondOf != turrets.IndexOf(t))), "a gun is the second of one that is not there.");
    Need(turrets.Count <= 4, "it can have four guns at most, those beside others included.");
  }

  /// <summary>Of one shot: a shell of 13 000 kg/m³ × caliber³ or so, at 900 m/s, and the gas behind it, N·s.</summary>
  internal static float Recoil(float caliber) => 3000f * MathF.Pow(caliber, 3f) * 1300f * 2f;

  private List<PartSpec> Whole(IEnumerable<PartSpec> parts) {
    foreach (var part in parts) {
      Need(part.Outline is null || (part.Outline.Count is >= 3 and <= 32 && IsConvex(part.Outline)), $"the outline of the part at {part.Center} is not convex, or has too few or too many corners.");
      Need(part.Round is 0 or (>= 3 and <= 32), $"the part at {part.Center} cannot have {part.Round} sides.");
      Need(part.Repeat is >= 1 and <= 100, $"the part at {part.Center} cannot be there {part.Repeat} times.");
    }
    return PartSpec.Expand(parts, Paint);
  }

  private static bool IsConvex(IReadOnlyList<Vector2> outline) {
    var (left, right) = (false, false);
    for (var i = 0; i < outline.Count; i++) {
      var (a, b, c) = (outline[i], outline[(i + 1) % outline.Count], outline[(i + 2) % outline.Count]);
      var bend = (b - a).Cross(c - b);
      left |= bend > 1e-5f;
      right |= bend < -1e-5f;
    }
    return left != right;
  }

  /// <summary>Every single wheel, both sides, with nothing left out: left before right, front first.</summary>
  internal List<WheelPlacement> Layout() {
    var all = new List<WheelPlacement>();
    foreach (var wheel in Wheels ?? Spread()) {
      var full = wheel with {
        Mirror = false,
        Radius = wheel.Radius ?? WheelRadius, Width = wheel.Width ?? WheelWidth,
        Sag = wheel.Sag ?? Sag, Travel = wheel.Travel ?? Travel,
        Handbrake = wheel.Handbrake ?? !wheel.Steer,
      };
      if (wheel.Mirror && wheel.X != 0f) {
        all.Add(full with { X = -MathF.Abs(wheel.X) });
        all.Add(full with { X = MathF.Abs(wheel.X) });
      }
      else { all.Add(full); }
    }
    Check(all);
    return [.. all.OrderBy(w => w.Z).ThenBy(w => w.X)];
  }

  private void Check(List<WheelPlacement> all) {
    foreach (var w in all) {
      Need(w.Radius > 0.05f && w.Width > 0.02f, $"the wheel at x {w.X}, z {w.Z} needs a radius and a width.");
      Need(w.Sag > 0f && w.Travel > w.Sag, $"the wheel at x {w.X}, z {w.Z} needs a travel longer than its sag.");
      Need(!(w.Track && w.Steer), $"the wheel at x {w.X}, z {w.Z} runs in a track, so it cannot steer.");
      Need(!(w.Skid && (w.Track || w.Steer || w.Drive)), $"the skid at x {w.X}, z {w.Z} does not turn, so it cannot steer, drive or run in a track.");
    }
    Need(all.Count >= 3, "it needs three wheels to stand on.");
    Need(Flies || all.Any(w => w.Drive || w.Track), "no wheel has \"drive\" or \"track\".");
    var belt = all.Where(w => w.Track).ToList();
    Need(belt.Count == 0 || (belt.Count(w => w.X < 0f) >= 2 && belt.Count(w => w.X > 0f) >= 2), "a track needs two wheels on each side.");
    Need(Flies || belt.Count > 0 || all.Any(w => w.Steer), "no wheel has \"steer\".");
  }

  private void Need(bool ok, string otherwise) {
    if (!ok) { throw new ArgumentException($"{Name}: {otherwise}"); }
  }

  private RotorSpec MakeRotor() {
    var radius = Rotor?.Radius ?? (Length * 0.52f);
    // What a rotor of this size makes of that power, hovering: most of it goes into the air it throws down.
    var power = PowerKw * 1000f * 0.6f;
    var lift = MathF.Pow(power, 2f / 3f) * MathF.Pow(2f * 1.2f * MathF.PI * radius * radius, 1f / 3f);
    Need(lift > Mass * 9.8f * 1.1f, $"{PowerKw:0} kW and a rotor of {radius:0.#} m lift {lift / 9.8f:0} kg, too little for {Mass:0} kg.");
    var tail = Rotor?.TailRadius ?? (radius * 0.2f);
    var (tailBlades, angle) = (Rotor?.TailBlades ?? 4, Rotor?.TailAngle ?? 0f);
    Need(angle == 0f || (tailBlades % 2 == 0 && angle > 0f && angle < 720f / tailBlades), $"{tailBlades} blades at the tail can't cross in pairs at {angle:0} degrees.");
    Need(Rotor?.Gears is not { } gears || (gears.Count <= 4 && gears.All(hertz => hertz is > 0f and < 6000f)), "a rotor has up to four gears, of 1 to 6000 Hz.");
    return new RotorSpec {
      Hub = Rotor?.Hub ?? new Vector3(0f, Height, Length * -0.12f),
      Radius = radius,
      Blades = Rotor?.Blades ?? 4,
      Chord = Rotor?.Chord ?? (radius * 0.065f),
      // The tips stay well below the speed of sound.
      Speed = 220f / radius,
      Lift = lift,
      MaxTilt = Mathf.DegToRad(Rotor?.Tilt ?? 20f),
      MaxBank = Mathf.DegToRad(Rotor?.Bank ?? 38f),
      ClimbRate = Rotor?.ClimbRate ?? 9f,
      SinkRate = Rotor?.SinkRate ?? 8f,
      TurnRate = Mathf.DegToRad(Rotor?.TurnRate ?? 50f),
      PitchRate = Mathf.DegToRad(Rotor?.PitchRate ?? 32f),
      RollRate = Mathf.DegToRad(Rotor?.RollRate ?? 48f),
      TailHub = Rotor?.TailHub ?? new Vector3(Width * 0.12f, Height * 0.95f, Length * 0.47f),
      TailRadius = tail,
      TailBlades = tailBlades,
      TailAngle = Mathf.DegToRad(angle),
      Gears = Rotor?.Gears ?? [],
    };
  }

  private WingSpec MakeWings() {
    var usual = new WingSpec { Area = 1f, Span = 1f, Thrust = 1f };
    var wings = usual with {
      Area = Wings?.Area ?? (Mass / 340f),
      Span = Wings?.Span ?? Width,
      Thrust = (Wings?.Thrust * 1000f) ?? (Mass * 9.8f * 0.6f),
      Burner = Wings?.Burner ?? false,
      SpoolTime = Wings?.Spool ?? usual.SpoolTime,
      MaxLoad = Wings?.MaxLoad ?? usual.MaxLoad,
      RollRate = Wings?.RollRate is { } roll ? Mathf.DegToRad(roll) : usual.RollRate,
      PitchRate = Wings?.PitchRate is { } pitch ? Mathf.DegToRad(pitch) : usual.PitchRate,
      Stall = Wings?.Stall is { } stall ? Mathf.DegToRad(stall) : usual.Stall,
    };
    Need(wings is { Area: > 0f, Thrust: > 0f, SpoolTime: > 0f, MaxLoad: > 1f, RollRate: > 0f, PitchRate: > 0f, Stall: > 0f }, "its wings need an area, a thrust, and rates above 0.");
    var slowest = wings.StallSpeed(Mass);
    Need(TopSpeed > slowest * 1.5f, $"wings of {wings.Area:0} m² carry {Mass:0} kg from {slowest:0} m/s on, too close to its top speed of {TopSpeed:0} m/s.");
    return wings;
  }

  private WheelPlacement[] Spread() {
    if (Style == BodyStyle.Plane) {
      return [
        new WheelPlacement { Z = Length * -0.3f, Radius = WheelRadius * 0.8f, Steer = true, Brake = false },
        new WheelPlacement { X = MathF.Max(1f, Length * 0.12f), Z = Length * 0.06f, Handbrake = true },
      ];
    }
    if (Flies) {
      return [
        new WheelPlacement { X = (Width - WheelWidth) / 2f, Z = Length * -0.24f, Handbrake = true },
        new WheelPlacement { Z = Length * 0.32f, Radius = WheelRadius * 0.7f, Width = WheelWidth * 0.8f, Brake = false, Handbrake = false },
      ];
    }
    var z = AxlePositions();
    var wheels = new WheelPlacement[Axles];
    for (var axle = 0; axle < Axles; axle++) {
      wheels[axle] = new WheelPlacement {
        X = (Width - WheelWidth) / 2f,
        Z = z[axle],
        Track = Style == BodyStyle.Tank,
        Steer = Style != BodyStyle.Tank && axle < SteeredAxles,
        Drive = Drive == DriveLayout.All || (Drive == DriveLayout.Front ? axle == 0 : axle >= (Axles > 2 ? 1 : Axles - 1)),
        Handbrake = axle > 0 || Axles > 2,
      };
    }
    return wheels;
  }

  /// <summary>Where the axles are along the vehicle, front first.</summary>
  private float[] AxlePositions() {
    var z = new float[Axles];
    if (Style == BodyStyle.Tank) {
      var run = Length * 0.68f;
      for (var i = 0; i < Axles; i++) {
        z[i] = (run * i / MathF.Max(1, Axles - 1)) - (run / 2f);
      }
      return z;
    }
    var front = (-Length / 2f) + (Length * 0.05f) + (WheelRadius * 1.25f);
    var rear = (Length / 2f) - (Length * 0.07f) - (WheelRadius * 1.25f);
    if (Style == BodyStyle.Truck && Axles > 2) {
      // Trucks carry their load on a group of axles at the back.
      var gap = WheelRadius * 2.35f;
      z[0] = front;
      for (var i = 1; i < Axles; i++) {
        z[i] = rear - (gap * (Axles - 1 - i));
      }
      return z;
    }
    for (var i = 0; i < Axles; i++) {
      z[i] = Mathf.Lerp(front, rear, i / MathF.Max(1f, Axles - 1));
    }
    return z;
  }

  /// <summary>
  /// What each wheel carries at rest. The load changes evenly along and across the vehicle, just so
  /// that it balances; springs chosen for these loads make it stand level.
  /// </summary>
  private float[] Loads(List<WheelPlacement> wheels, float weight, float balance) {
    // Load = a + b·x + c·z, with sum = weight and no torque around the center of mass.
    float n = wheels.Count, x = 0f, z = 0f, xx = 0f, xz = 0f, zz = 0f;
    foreach (var w in wheels) {
      var dz = w.Z - balance;
      x += w.X;
      z += dz;
      xx += w.X * w.X;
      xz += w.X * dz;
      zz += dz * dz;
    }
    var sums = new Basis(new Vector3(n, x, z), new Vector3(x, xx, xz), new Vector3(z, xz, zz));
    Need(MathF.Abs(sums.Determinant()) > 1e-3f, "its wheels are in one line, so it would fall over.");
    var fit = sums.Inverse() * new Vector3(weight, 0f, 0f);
    var loads = new float[wheels.Count];
    for (var i = 0; i < loads.Length; i++) {
      loads[i] = fit.X + (fit.Y * wheels[i].X) + (fit.Z * (wheels[i].Z - balance));
      Need(loads[i] > weight * 0.01f, $"the wheel at x {wheels[i].X}, z {wheels[i].Z} would carry nothing. Move the wheels or \"balanceZ\" (now {balance:0.##}).");
    }
    return loads;
  }

  /// <summary>
  /// How hard it may corner and brake, m/s², without falling over. A narrow, short or high vehicle, or
  /// one on three wheels, would do so before its tires slide.
  /// </summary>
  private static (float Side, float Along) SafeAcceleration(List<WheelPlacement> wheels, Vector3 center, bool backs = true) {
    var (side, along) = (float.MaxValue, float.MaxValue);
    foreach (var a in wheels) {
      foreach (var b in wheels) {
        // Lines between two wheels with all others on the same side: those it can tip over.
        var (dx, dz) = (b.X - a.X, b.Z - a.Z);
        var length = MathF.Sqrt((dx * dx) + (dz * dz));
        if (length < 0.05f || wheels.Any(w => (dz * (w.X - a.X)) - (dx * (w.Z - a.Z)) < -0.001f)) { continue; }
        var (nx, nz) = (MathF.Abs(dz) / length, MathF.Abs(dx) / length);
        var most = 9.8f * ((dz * -a.X) - (dx * (center.Z - a.Z))) / length / center.Y;
        // Cornering and braking both push it over a slanted line, so they share what it bears.
        var slanted = nx > 0.1f && nz > 0.1f;
        if (nx > 0.1f) { side = MathF.Min(side, (slanted ? 0.5f : 0.75f) * most / nx); }
        // What never drives backward does not brake onto its tail.
        if (!backs && !slanted && a.Z > center.Z) { continue; }
        if (nz > 0.1f) { along = MathF.Min(along, (slanted ? 0.3f : 0.75f) * most / nz); }
      }
    }
    return (side, along);
  }

  private List<WheelSpec> MakeWheels(List<WheelPlacement> places, float[] loads) {
    var front = places.Where(w => !w.Track).Select(w => w.Z).DefaultIfEmpty(0f).Min();
    var wheels = new List<WheelSpec>();
    for (var i = 0; i < places.Count; i++) {
      var w = places[i];
      var (radius, width, load) = (w.Radius!.Value, w.Width!.Value, loads[i]);
      var spring = load / w.Sag!.Value;
      var damping = 2f * Damping * MathF.Sqrt(spring * load / 9.8f);
      var common = new WheelSpec {
        Mount = new Vector3(w.X, radius - w.Sag.Value, w.Z),
        Radius = radius,
        Width = width,
        Travel = w.Travel!.Value,
        Spring = spring,
        Bump = damping * 0.8f,
        Rebound = damping * 1.2f,
        RestLoad = load,
        Grip = Grip,
        Tread = w.Track ? 1f : Tread,
      };
      if (w.Track) {
        // The outer road wheels carry the dampers, which keeps the hull from pitching.
        var outer = !places.Any(o => o.Track && o.Z < w.Z) || !places.Any(o => o.Track && o.Z > w.Z);
        wheels.Add(common with {
          Bump = damping * (outer ? 1.5f : 0.6f),
          Rebound = damping * (outer ? 1.5f : 0.6f),
          SideGrip = 0.62f,
          Relaxation = 0.8f,
          PeakSlip = 0.12f,
          Track = w.X < 0f ? 0 : 1,
        });
        continue;
      }
      var most = Grip * load * radius;
      var mass = 260f * radius * radius * width * 1.9f;
      wheels.Add(common with {
        Inertia = 0.5f * mass * radius * radius * 1.3f,
        Relaxation = radius * 0.9f,
        Steered = w.Steer,
        Driven = w.Drive,
        Skid = w.Skid,
        // The front brakes harder, since braking shifts the weight there.
        BrakeTorque = w.Brake ? most * (w.Z <= front ? 1.25f : 0.85f) : 0f,
        HandbrakeTorque = w.Handbrake!.Value ? most * 1.6f : 0f,
        Partner = places.FindIndex(o => !o.Track && o.X == -w.X && o.Z == w.Z && o.X != 0f),
        AntiRoll = spring * (w.Z <= front ? 0.55f : 0.3f),
      });
    }
    return wheels;
  }

  private float SprocketRadius(List<WheelPlacement> places) =>
    Track?.Radius ?? 0.85f * (places.Find(w => w.Track)?.Radius ?? 0.5f);

  private TrackSpec[] Belts(List<WheelPlacement> places, float weight, float sprocket) {
    var belts = new TrackSpec[2];
    var run = places.Where(w => w.Track).ToList();
    var (front, back) = ((-Length * 0.5f) + (sprocket * 1.15f), (Length * 0.5f) - (sprocket * 1.15f));
    var hub = Clearance + ((Height - Clearance) * 0.28f);
    if (Wheels is not null) {
      // Just past the outer wheels, and above them.
      var reach = run[0].Radius!.Value + (sprocket * 1.1f);
      (front, back) = (run.Min(w => w.Z) - reach, run.Max(w => w.Z) + reach);
      hub = MathF.Max(run[0].Radius!.Value * 2.1f, sprocket + 0.25f);
    }
    var beltMass = Mass * 0.045f;
    for (var side = 0; side < 2; side++) {
      var wheel = run.First(w => w.X < 0f == (side == 0));
      belts[side] = new TrackSpec {
        X = wheel.X,
        Width = wheel.Width!.Value,
        SprocketRadius = sprocket,
        Sprocket = Track?.Sprocket is { } s ? new Vector3(wheel.X, s.Y, s.X) : new Vector3(wheel.X, hub, back),
        IdlerRadius = Track?.Radius ?? (sprocket * 0.95f),
        Idler = Track?.Idler is { } i ? new Vector3(wheel.X, i.Y, i.X) : new Vector3(wheel.X, hub, front),
        Inertia = beltMass * sprocket * sprocket,
        BrakeTorque = weight * 0.5f * Grip * sprocket,
      };
    }
    return belts;
  }

  private static Vector3 BoxInertia(float mass, float x, float y, float z) => new(
    mass / 12f * ((y * y) + (z * z)),
    mass / 12f * ((x * x) + (z * z)),
    mass / 12f * ((x * x) + (y * y)));
}

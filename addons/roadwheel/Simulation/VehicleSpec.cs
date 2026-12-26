#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>One wheel. Forward is -Z, right is +X, and y = 0 is the ground of a vehicle at rest.</summary>
public sealed record WheelSpec {
  /// <summary>The hub with the suspension fully extended.</summary>
  public required Vector3 Mount { get; init; }
  public required float Radius { get; init; }
  public required float Width { get; init; }
  /// <summary>How far the hub can move up from <see cref="Mount"/>, m.</summary>
  public required float Travel { get; init; }
  /// <summary>N/m.</summary>
  public required float Spring { get; init; }
  /// <summary>Damping while the wheel moves up, N·s/m.</summary>
  public required float Bump { get; init; }
  /// <summary>Damping while the wheel moves down, N·s/m.</summary>
  public required float Rebound { get; init; }
  /// <summary>The load the wheel carries at rest, N. Tire stiffness follows from it.</summary>
  public required float RestLoad { get; init; }
  /// <summary>kg·m². For wheels in a track, the track's <see cref="TrackSpec.Inertia"/> counts instead.</summary>
  public float Inertia { get; init; } = 1f;
  public float Grip { get; init; } = 1f;
  /// <summary>0 is a road tire, 1 a coarse one, which holds better on soft ground: see <see cref="Surface.Bite"/>.</summary>
  public float Tread { get; init; }
  /// <summary>Sideways grip relative to <see cref="Grip"/>. Tracks have less, or they could not turn.</summary>
  public float SideGrip { get; init; } = 1f;
  /// <summary>Slip ratio, or tangent of the slip angle, at which the tire grips best on asphalt.</summary>
  public float PeakSlip { get; init; } = 0.13f;
  /// <summary>Length the tire has to roll to build up its force, m.</summary>
  public float Relaxation { get; init; } = 0.35f;
  public bool Steered { get; init; }
  public bool Driven { get; init; }
  /// <summary>Not a wheel but a spot of a skid: it never turns, is not drawn, and has no tire to lose.</summary>
  public bool Skid { get; init; }
  /// <summary>N·m.</summary>
  public float BrakeTorque { get; init; }
  /// <summary>N·m.</summary>
  public float HandbrakeTorque { get; init; }
  /// <summary>The other wheel of the axle, for the anti-roll bar, or -1.</summary>
  public int Partner { get; init; } = -1;
  /// <summary>N per m of difference between the two wheels.</summary>
  public float AntiRoll { get; init; }
  /// <summary>The track this wheel runs in, or -1.</summary>
  public int Track { get; init; } = -1;
  /// <summary>Rays across the wheel. More of them climb curbs and rubble more smoothly.</summary>
  public int Rays { get; init; } = 3;
}

/// <summary>A belt around road wheels: they all turn with it.</summary>
public sealed record TrackSpec {
  public required float X { get; init; }
  public required float Width { get; init; }
  public required float SprocketRadius { get; init; }
  public required Vector3 Sprocket { get; init; }
  public required float IdlerRadius { get; init; }
  public required Vector3 Idler { get; init; }
  /// <summary>Belt, sprocket and road wheels together, seen from the sprocket, kg·m².</summary>
  public required float Inertia { get; init; }
  public required float BrakeTorque { get; init; }
}

/// <summary>
/// What burns in an engine, and how. A turbine has no cylinders. The last two are for fighters: one large engine, or
/// two, sharper than a <see cref="Turbine"/>.
/// </summary>
public enum EngineKind { Petrol, Diesel, Turbine, Turbofan, TwinTurbofan }

public sealed record EngineSpec {
  // How it sounds; what it can do is in the rest.
  public EngineKind Kind { get; init; } = EngineKind.Petrol;
  public int Cylinders { get; init; } = 4;
  public bool Turbo { get; init; }
  /// <summary>
  /// 0 fires evenly. Up to 1 it fires in uneven pairs through a longer, tighter exhaust: deeper and rougher, with less of a
  /// whine from its turbo.
  /// </summary>
  public float Growl { get; init; }
  /// <summary>N·m at the best speed.</summary>
  public required float PeakTorque { get; init; }
  public required float IdleRpm { get; init; }
  public required float RedlineRpm { get; init; }
  public required float Inertia { get; init; }
  /// <summary>Engine braking at the redline, N·m.</summary>
  public required float Friction { get; init; }

  /// <summary>Full-throttle torque at a speed.</summary>
  public float TorqueAt(float rpm) {
    var x = rpm / RedlineRpm;
    return x > 1.02f ? 0f : PeakTorque * MathF.Max(0f, 1f - (0.9f * (x - 0.55f) * (x - 0.55f)));
  }
}

public sealed record GearboxSpec {
  /// <summary>Overall ratios, final drive included, first gear first.</summary>
  public required float[] Forward { get; init; }
  /// <summary>Whether the first of them is only for hills. Elsewhere it starts in the second.</summary>
  public bool HasLow { get; init; }
  public required float Reverse { get; init; }
  public required float ShiftTime { get; init; }
  public required float ClutchTorque { get; init; }
  public float Efficiency { get; init; } = 0.9f;

  /// <summary>What a driver calls a gear: R, N, L for the low one, and 1 upward.</summary>
  public string NameOf(int gear) => gear switch { < 0 => "R", 0 => "N", 1 when HasLow => "L", _ => (HasLow ? gear - 1 : gear).ToString() };

  /// <summary>Torque that holds driven wheels at one speed, N·m. 0 is an open differential.</summary>
  public float Lock { get; init; }
}

public sealed record SteeringSpec {
  /// <summary>Of an imaginary wheel in the middle of the front axle, radians.</summary>
  public float MaxAngle { get; init; } = Mathf.DegToRad(34f);
  /// <summary>Straight ahead to full lock per second. The way back is half as fast again.</summary>
  public float Rate { get; init; } = 3f;
  /// <summary>
  /// Full steering asks for no more than this sideways acceleration, m/s², and for less where the ground
  /// under the wheels gives less.
  /// </summary>
  public float MaxLateral { get; init; } = 13f;
  /// <summary>
  /// How firmly the steering makes the vehicle turn as fast as was asked, 0 to 3: more angle when it pushes
  /// straight on, less or the other way when its back comes around. 0 leaves all of that to who drives.
  /// </summary>
  public float Assist { get; init; }
  /// <summary>Tracked: turning rate on the spot, rad/s.</summary>
  public float PivotRate { get; init; } = 0.8f;
  /// <summary>Tracked: what the steering gear can shift from one side to the other, N·m.</summary>
  public float TrackTorque { get; init; }
}

/// <summary>A rotor that carries a vehicle, and the small one at the tail that keeps it from turning.</summary>
public sealed record RotorSpec {
  /// <summary>Where the blades meet, in the vehicle's space.</summary>
  public required Vector3 Hub { get; init; }
  public required float Radius { get; init; }
  public int Blades { get; init; } = 4;
  /// <summary>Width of a blade, m.</summary>
  public float Chord { get; init; } = 0.5f;
  /// <summary>rad/s, always the same while it flies: only the angle of the blades changes.</summary>
  public required float Speed { get; init; }
  /// <summary>The most it can push at full speed, N.</summary>
  public required float Lift { get; init; }
  /// <summary>Seconds from standing still to full speed. Coming to a stop takes twice as long.</summary>
  public float SpoolTime { get; init; } = 7f;
  /// <summary>How far it leans to speed up, radians.</summary>
  public float MaxTilt { get; init; } = Mathf.DegToRad(20f);
  /// <summary>How far it leans into a bend at speed, radians.</summary>
  public float MaxBank { get; init; } = Mathf.DegToRad(38f);
  /// <summary>m/s.</summary>
  public float ClimbRate { get; init; } = 9f;
  /// <summary>m/s, less close to the ground.</summary>
  public float SinkRate { get; init; } = 8f;
  /// <summary>Turning on the spot, rad/s.</summary>
  public float TurnRate { get; init; } = 0.9f;
  /// <summary>How fast it leans forward and to the side while the pilot holds it himself, rad/s.</summary>
  public float PitchRate { get; init; } = Mathf.DegToRad(32f);
  public float RollRate { get; init; } = Mathf.DegToRad(48f);
  public Vector3 TailHub { get; init; }
  /// <summary>0 is none.</summary>
  public float TailRadius { get; init; }
  public int TailBlades { get; init; } = 4;
  /// <summary>From one blade of a pair to the other, radians, for a small rotor of two pairs that cross like scissors. 0 is even.</summary>
  public float TailAngle { get; init; }
  /// <summary>What notes its gears make at full speed, Hz, the deepest first. Empty is usual ones for its size.</summary>
  public IReadOnlyList<float> Gears { get; init; } = [];

  /// <summary>Where a blade of the small rotor is, radians.</summary>
  public float TailTurn(int blade) => TailAngle > 0f
    ? ((blade / 2) * MathF.Tau / (TailBlades / 2)) + (blade % 2 * TailAngle)
    : MathF.Tau * blade / TailBlades;
}

/// <summary>Wings, and the engine that keeps the air going over them.</summary>
public sealed record WingSpec {
  /// <summary>m².</summary>
  public required float Area { get; init; }
  /// <summary>From tip to tip, m.</summary>
  public required float Span { get; init; }
  /// <summary>How much more they carry the steeper the air meets them, per radian.</summary>
  public float Slope { get; init; } = 4.6f;
  /// <summary>Steeper than this the air no longer follows them, radians.</summary>
  public float Stall { get; init; } = Mathf.DegToRad(16f);
  /// <summary>How much steeper the flaps can make them, radians. They set themselves, to carry the weight.</summary>
  public float Flaps { get; init; } = Mathf.DegToRad(9f);
  /// <summary>Of the engines together, N.</summary>
  public required float Thrust { get; init; }
  /// <summary>Burns more behind the turbine at full power: a flame one sees and hears.</summary>
  public bool Burner { get; init; }
  /// <summary>Seconds from idling to full power.</summary>
  public float SpoolTime { get; init; } = 3f;
  /// <summary>How hard it can pull, as a multiple of its weight.</summary>
  public float MaxLoad { get; init; } = 6f;
  /// <summary>rad/s, less where that would be more than <see cref="MaxLoad"/>.</summary>
  public float PitchRate { get; init; } = Mathf.DegToRad(45f);
  public float RollRate { get; init; } = Mathf.DegToRad(120f);
  /// <summary>By the rudder alone, rad/s.</summary>
  public float YawRate { get; init; } = Mathf.DegToRad(8f);
  /// <summary>Drag of the brakes in the air, relative to <see cref="Area"/>.</summary>
  public float AirBrake { get; init; } = 0.07f;

  /// <summary>Slower than this they do not carry it, m/s.</summary>
  public float StallSpeed(float mass) => MathF.Sqrt(2f * mass * 9.8f / (1.2f * Area * Slope * ((Stall * 0.92f) + Flaps)));
}

public enum SeatRole { Driver, Gunner, Commander, Passenger }

/// <summary>How somebody is in a seat: on it, on their feet, or behind plates where nobody sees them.</summary>
public enum SeatPose { Sitting, Standing, Inside }

public sealed record SeatSpec {
  public required string Name { get; init; }
  public required SeatRole Role { get; init; }
  /// <summary>Where the occupant's eyes are. In the turret's space if <see cref="Turret"/> is set and not <see cref="OnHull"/>.</summary>
  public required Vector3 Eye { get; init; }
  /// <summary>Where one gets in and out, in the vehicle's space.</summary>
  public required Vector3 Door { get; init; }
  /// <summary>The turret that this seat aims, or that carries it, or -1.</summary>
  public int Turret { get; init; } = -1;
  public bool Aims { get; init; }
  /// <summary>Aims its gun from the hull, and does not turn with it: <see cref="Eye"/> is in the vehicle's space.</summary>
  public bool OnHull { get; init; }
  /// <summary>For whoever draws the people. The vehicle itself has no use for it, nor for what follows.</summary>
  public SeatPose Pose { get; init; }
  /// <summary>Which way the seat looks, degrees to the left of ahead: 90 for a bench on the right, 180 for backwards.</summary>
  public float Facing { get; init; }
  /// <summary>On a bench or a step outside of the hull, with nothing in front of them.</summary>
  public bool Outside { get; init; }
  /// <summary>How far below the eyes the feet stand.</summary>
  public float Floor { get; init; } = 1.05f;
  /// <summary>The middle of what both hands hold, a wheel or the grips of a gun, in the space of <see cref="Eye"/>.</summary>
  public Vector3? Hands { get; init; }
}

public sealed record TurretSpec {
  /// <summary>The turret that carries this one, which has to come before it, or -1 for the hull.</summary>
  public int On { get; init; } = -1;
  /// <summary>
  /// A second barrel beside the gun of the turret that carries it: it points where that one does, and whoever aims
  /// that one fires it with their other trigger. <see cref="Pivot"/> is then from where that gun tilts.
  /// </summary>
  public bool Coaxial { get; init; }
  /// <summary>The gun whose gunner fires this one with their other trigger, or -1. For a <see cref="Coaxial"/> one that is what carries it.</summary>
  public int SecondOf { get; init; } = -1;
  /// <summary>Tubes that neither turn nor tilt: whoever steers the vehicle aims them.</summary>
  public bool Fixed => !Coaxial && YawLimit <= 0f && MinPitch >= MaxPitch;
  /// <summary>Two of them this far apart, m, that fire in turn: the right one first.</summary>
  public float Apart { get; init; }
  /// <summary>Where the turret turns, in the space of what carries it.</summary>
  public required Vector3 Pivot { get; init; }
  /// <summary>Where the gun tilts, in the turret's space.</summary>
  public required Vector3 Trunnion { get; init; }
  public required float BarrelLength { get; init; }
  public required float BarrelRadius { get; init; }
  public float YawRate { get; init; } = Mathf.DegToRad(40f);
  public float PitchRate { get; init; } = Mathf.DegToRad(25f);
  public float MinPitch { get; init; } = Mathf.DegToRad(-8f);
  public float MaxPitch { get; init; } = Mathf.DegToRad(20f);
  /// <summary>Largest angle to either side, radians. Pi or more turns all the way round.</summary>
  public float YawLimit { get; init; } = MathF.PI;
  /// <summary>Push of one shot, N·s.</summary>
  public float Recoil { get; init; }
  public float ReloadTime { get; init; } = 4f;
  public IReadOnlyList<PartSpec> Parts { get; init; } = Array.Empty<PartSpec>();
  /// <summary>What tilts with the gun, from its trunnion, instead of a plain barrel.</summary>
  public IReadOnlyList<PartSpec> GunParts { get; init; } = Array.Empty<PartSpec>();
}

/// <summary>
/// A box whose top may be smaller than its bottom and shifted: enough for a low-poly hull. With
/// <see cref="Round"/> it is a cylinder or a cone instead, and with <see cref="Outline"/> anything flat
/// on both ends.
/// </summary>
/// <param name="Center">Its middle, in the space of the hull, the turret or the gun.</param>
/// <param name="Size">Along x, y and z before it is turned, m.</param>
/// <param name="Color">Without a color (alpha 0) it takes the paint of the vehicle. One can see through it with an alpha below 1.</param>
public sealed record PartSpec(Vector3 Center, Vector3 Size, Color Color) {
  /// <summary>Size of the top relative to the bottom, along x and z.</summary>
  public Vector2 Top { get; init; } = Vector2.One;
  /// <summary>How far the top is moved along z, m.</summary>
  public float Lean { get; init; }
  public bool Solid { get; init; }
  /// <summary>Not drawn: with <see cref="Solid"/>, what a hollow cab collides with.</summary>
  public bool Hidden { get; init; }
  internal bool IsClear => Color.A is > 0f and < 1f;
  public float Roughness { get; init; } = 0.75f;
  /// <summary>Sides of a cylinder that stands on its lower end; 0 is a box.</summary>
  public int Round { get; init; }
  /// <summary>The shape seen from above as [x, z] from the center, m; convex. Then only the height of <see cref="Size"/> counts.</summary>
  public IReadOnlyList<Vector2>? Outline { get; init; }
  /// <summary>Turned about its center: degrees around x, y and z, applied z first.</summary>
  public Vector3 Turn { get; init; }
  /// <summary>Darker than its color below 1, lighter above.</summary>
  public float Shade { get; init; } = 1f;
  /// <summary>The same once more on the other side.</summary>
  public bool Mirror { get; init; }
  /// <summary>Comes off when the vehicle is damaged: lamps, boxes, plates. See <see cref="VehicleDamage"/>.</summary>
  public bool Loose { get; init; }
  /// <summary>Shines while the lights are on; of the hull only. See <see cref="VehicleLights"/>.</summary>
  public Lamp Lamp { get; init; }
  /// <summary>Part of the wheels of something with wings: not there while they are in.</summary>
  public bool Gear { get; init; }
  /// <summary>Moves with the controls of something with wings: a rudder, an aileron, a flap.</summary>
  public SurfaceSpec? Moves { get; init; }
  /// <summary>How many there are in a row, each <see cref="Step"/> from the last.</summary>
  public int Repeat { get; init; } = 1;
  public Vector3 Step { get; init; }

  /// <summary>Every single part, painted, with nothing left to repeat or mirror.</summary>
  public static List<PartSpec> Expand(IEnumerable<PartSpec> parts, Color paint) {
    var all = new List<PartSpec>();
    foreach (var part in parts) {
      var color = part.Color.A > 0f ? part.Color : paint;
      color = part.Shade <= 1f ? color.Darkened(1f - part.Shade) : color.Lightened(part.Shade - 1f);
      for (var i = 0; i < Math.Max(1, part.Repeat); i++) {
        var one = part with { Center = part.Center + (part.Step * i), Color = color, Shade = 1f, Mirror = false, Repeat = 1, Step = Vector3.Zero };
        all.Add(one);
        if (!part.Mirror) { continue; }
        all.Add(one with {
          Center = one.Center * new Vector3(-1f, 1f, 1f),
          Turn = one.Turn * new Vector3(1f, -1f, -1f),
          Outline = one.Outline?.Select(p => p * new Vector2(-1f, 1f)).ToArray(),
        });
      }
    }
    return all;
  }
}

/// <summary>Where the engine blows its smoke out.</summary>
/// <param name="Place">The end of the pipe, in the vehicle's space.</param>
/// <param name="Direction">Which way it blows, of length 1.</param>
/// <param name="Radius">Of the pipe, m.</param>
public sealed record ExhaustSpec(Vector3 Place, Vector3 Direction, float Radius);

/// <summary>A whole vehicle as plain data. <see cref="Blueprint"/> works one out from a few numbers.</summary>
public sealed record VehicleSpec {
  public required string Name { get; init; }
  public required float Mass { get; init; }
  public required Vector3 CenterOfMass { get; init; }
  /// <summary>Around x, y and z through the center of mass, kg·m².</summary>
  public required Vector3 Inertia { get; init; }
  /// <summary>Drag coefficient times frontal area, m².</summary>
  public required float DragArea { get; init; }
  public required IReadOnlyList<WheelSpec> Wheels { get; init; }
  public IReadOnlyList<TrackSpec> Tracks { get; init; } = Array.Empty<TrackSpec>();
  public required EngineSpec Engine { get; init; }
  public required GearboxSpec Gearbox { get; init; }
  public required SteeringSpec Steering { get; init; }
  /// <summary>What it flies with; null for what stays on the ground.</summary>
  public RotorSpec? Rotor { get; init; }
  public WingSpec? Wings { get; init; }
  public bool Flies => Rotor is not null || Wings is not null;
  /// <summary>Eases the throttle when driven wheels spin. Wheeled vehicles only.</summary>
  public bool TractionControl { get; init; }
  /// <summary>Share of the brakes that comes on by itself while no pedal is pressed, so that it does not roll on forever.</summary>
  public float CoastBrake { get; init; }
  /// <summary>Lets go of a brake before its wheels lock, so that it still steers. The handbrake locks them all the same.</summary>
  public bool AntiLock { get; init; }
  public IReadOnlyList<SeatSpec> Seats { get; init; } = Array.Empty<SeatSpec>();
  public IReadOnlyList<TurretSpec> Turrets { get; init; } = Array.Empty<TurretSpec>();
  public IReadOnlyList<PartSpec> Parts { get; init; } = Array.Empty<PartSpec>();
  public IReadOnlyList<ExhaustSpec> Exhausts { get; init; } = Array.Empty<ExhaustSpec>();
  /// <summary>Where the engine is, for its sound and for smoke.</summary>
  public Vector3 EngineAt { get; init; }
  public Color Paint { get; init; } = Colors.Gray;
  /// <summary>Of the wheels, inside the tires.</summary>
  public Color Rims { get; init; } = new(0.46f, 0.46f, 0.44f);
  /// <summary>Length, height and width of the box around the vehicle, as x = width, y = height, z = length.</summary>
  public Vector3 Size { get; init; }

  public bool IsTracked => Tracks.Count > 0;

  /// <summary>Two belts and no steered wheel: it turns by driving them at different speeds.</summary>
  public bool SteersByTracks {
    get {
      foreach (var wheel in Wheels) {
        if (wheel.Steered) { return false; }
      }
      return Tracks.Count == 2;
    }
  }
}

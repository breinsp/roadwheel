#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

public enum BodyStyle { Buggy, Pickup, Van, Truck, Armored, Tank }

public enum DriveLayout { Front, Rear, All }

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
  public int Gears { get; init; } = 5;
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
  /// <summary>How much the driven wheels are held at one speed, 0 to 1.</summary>
  public float DiffLock { get; init; } = 0.3f;
  public bool TractionControl { get; init; } = true;
  public float MaxSteerDegrees { get; init; } = 34f;
  public int Passengers { get; init; } = 1;
  /// <summary>Barrel caliber in mm; 0 is no turret.</summary>
  public float GunCaliber { get; init; }
  public Color Paint { get; init; } = new(0.55f, 0.2f, 0.14f);

  public bool IsTracked => Style == BodyStyle.Tank;

  public VehicleSpec Build() {
    var weight = Mass * 9.8f;
    var wheels = IsTracked ? RoadWheels(weight) : Axled(weight);
    var center = new Vector3(0f, Clearance + ((Height - Clearance) * (IsTracked ? 0.32f : 0.24f)), MeanZ(wheels));
    var inertia = BoxInertia(Mass, Width * 0.85f, (Height - Clearance) * 0.8f, Length * 0.8f);

    var redline = RedlineRpm * MathF.Tau / 60f;
    var peakTorque = PowerKw * 1000f / (redline * 0.82f);
    var radius = IsTracked ? SprocketRadius : WheelRadius;
    var top = redline * 0.96f / (TopSpeed / radius);
    var spread = MathF.Min(1.62f, MathF.Pow(IsTracked ? 9f : Mass > 5000f ? 8f : 4.6f, 1f / MathF.Max(1, Gears - 1)));
    var ratios = new float[Gears];
    for (var gear = 0; gear < Gears; gear++) {
      ratios[gear] = top * MathF.Pow(spread, Gears - 1 - gear);
    }

    var body = Bodywork.Of(this);
    return new VehicleSpec {
      Name = Name,
      Mass = Mass,
      CenterOfMass = center,
      Inertia = inertia,
      DragArea = Width * Height * (Style is BodyStyle.Truck or BodyStyle.Armored or BodyStyle.Tank ? 0.75f : 0.42f),
      Wheels = wheels,
      Tracks = IsTracked ? Belts(weight) : Array.Empty<TrackSpec>(),
      Engine = new EngineSpec {
        PeakTorque = peakTorque,
        IdleRpm = MathF.Max(600f, RedlineRpm * 0.15f),
        RedlineRpm = RedlineRpm,
        Inertia = 0.0009f * peakTorque,
        Friction = peakTorque * 0.22f,
      },
      Gearbox = new GearboxSpec {
        Forward = ratios,
        Reverse = ratios[0] * 0.95f,
        ShiftTime = Mass > 5000f ? 0.35f : 0.22f,
        ClutchTorque = peakTorque * 1.8f,
        Lock = DiffLock * weight * Grip * WheelRadius / wheels.Count,
      },
      TractionControl = TractionControl,
      Steering = new SteeringSpec {
        MaxAngle = Mathf.DegToRad(MaxSteerDegrees),
        Rate = Mass > 5000f ? 1.8f : 2.8f,
        MaxLateral = (IsTracked ? 5f : 11f) * Grip,
        TrackTorque = weight * SprocketRadius * 0.55f,
      },
      Seats = body.Seats,
      Turrets = body.Turrets,
      Parts = body.Parts,
      Paint = Paint,
      Size = new Vector3(Width, Height, Length),
    };
  }

  internal float SprocketRadius => WheelRadius * 0.85f;

  private float RestHub => WheelRadius - Sag;

  /// <summary>Where the axles are along the vehicle, front first.</summary>
  internal float[] AxlePositions() {
    var z = new float[Axles];
    if (IsTracked) {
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

  private List<WheelSpec> Axled(float weight) {
    var axles = AxlePositions();
    var load = weight / (Axles * 2);
    var spring = load / Sag;
    var damping = 2f * Damping * MathF.Sqrt(spring * load / 9.8f);
    var most = Grip * load * WheelRadius;
    var wheels = new List<WheelSpec>();
    for (var axle = 0; axle < Axles; axle++) {
      var steered = axle < SteeredAxles;
      var driven = Drive == DriveLayout.All
        || (Drive == DriveLayout.Front ? axle == 0 : axle >= (Axles > 2 ? 1 : Axles - 1));
      for (var side = -1; side <= 1; side += 2) {
        wheels.Add(new WheelSpec {
          Mount = new Vector3(side * (Width - WheelWidth) / 2f, RestHub, axles[axle]),
          Radius = WheelRadius,
          Width = WheelWidth,
          Travel = Travel,
          Spring = spring,
          Bump = damping * 0.8f,
          Rebound = damping * 1.2f,
          RestLoad = load,
          Inertia = 0.5f * WheelMass * WheelRadius * WheelRadius * 1.3f,
          Grip = Grip,
          Relaxation = WheelRadius * 0.9f,
          Steered = steered,
          Driven = driven,
          // The front brakes harder, since braking shifts the weight there.
          BrakeTorque = most * (axle == 0 ? 1.25f : 0.85f),
          HandbrakeTorque = axle == 0 && Axles == 2 ? 0f : most * 1.6f,
          Partner = (axle * 2) + (side < 0 ? 1 : 0),
          AntiRoll = spring * (axle == 0 ? 0.55f : 0.3f),
        });
      }
    }
    return wheels;
  }

  private float WheelMass => 260f * WheelRadius * WheelRadius * WheelWidth * 1.9f;

  private List<WheelSpec> RoadWheels(float weight) {
    var z = AxlePositions();
    var load = weight / (Axles * 2);
    var spring = load / Sag;
    var damping = 2f * Damping * MathF.Sqrt(spring * load / 9.8f);
    var wheels = new List<WheelSpec>();
    for (var side = 0; side < 2; side++) {
      for (var i = 0; i < Axles; i++) {
        wheels.Add(new WheelSpec {
          Mount = new Vector3((side == 0 ? -1f : 1f) * (Width - WheelWidth) / 2f, RestHub, z[i]),
          Radius = WheelRadius,
          Width = WheelWidth,
          Travel = Travel,
          Spring = spring,
          // The outer road wheels carry the dampers, which keeps the hull from pitching.
          Bump = damping * (i == 0 || i == Axles - 1 ? 1.5f : 0.6f),
          Rebound = damping * (i == 0 || i == Axles - 1 ? 1.5f : 0.6f),
          RestLoad = load,
          Grip = Grip,
          SideGrip = 0.62f,
          Relaxation = 0.8f,
          PeakSlip = 0.12f,
          Track = side,
          // The wheels are close together; the next one finds what this one misses.
          Rays = 1,
        });
      }
    }
    return wheels;
  }

  private TrackSpec[] Belts(float weight) {
    var belts = new TrackSpec[2];
    var hub = Clearance + ((Height - Clearance) * 0.28f);
    var beltMass = Mass * 0.045f;
    for (var side = 0; side < 2; side++) {
      var x = (side == 0 ? -1f : 1f) * (Width - WheelWidth) / 2f;
      belts[side] = new TrackSpec {
        X = x,
        Width = WheelWidth,
        SprocketRadius = SprocketRadius,
        Sprocket = new Vector3(x, hub, (Length * 0.5f) - (SprocketRadius * 1.15f)),
        IdlerRadius = SprocketRadius * 0.95f,
        Idler = new Vector3(x, hub, (-Length * 0.5f) + (SprocketRadius * 1.15f)),
        Inertia = beltMass * SprocketRadius * SprocketRadius,
        BrakeTorque = weight * 0.5f * Grip * SprocketRadius,
      };
    }
    return belts;
  }

  private static float MeanZ(List<WheelSpec> wheels) {
    // Above the mean of the axles, so that every spring carries the same load.
    var sum = 0f;
    foreach (var wheel in wheels) {
      sum += wheel.Mount.Z;
    }
    return sum / wheels.Count;
  }

  private static Vector3 BoxInertia(float mass, float x, float y, float z) => new(
    mass / 12f * ((y * y) + (z * z)),
    mass / 12f * ((x * x) + (z * z)),
    mass / 12f * ((x * x) + (y * y)));
}

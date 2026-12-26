#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// The part that flies with wings. They push across the air that meets them, the more the steeper it does, up to
/// where it no longer follows them: a stall. Flaps that set themselves carry the weight, so the nose points where
/// it goes. A stabilizer turns it as fast as the stick says, and never so far that it stalls by that alone.
/// </summary>
public sealed partial class VehicleSim {
  /// <summary>How fast the lever of the engine and the flaps move, shares and radians per second.</summary>
  private const float LeverRate = 0.7f, FlapRate = 0.12f;
  /// <summary>The nose comes up no further than this while the wheels are on the ground, or the tail would hit it.</summary>
  private const float LiftOff = 0.17f;
  /// <summary>How far above the ground they have to be to come out, m.</summary>
  private const float RoomForWheels = 0.2f;
  /// <summary>What lift costs in drag, by its square.</summary>
  private const float LiftDrag = 0.045f;

  /// <summary>Whether the wheels are out. They go in and out by themselves, unless the pilot does it: see <see cref="VehicleInput.Wheels"/>.</summary>
  public bool WheelsOut => Spec.Wings is null || Drive.Gear != 0;

  /// <summary>Where its rudders, ailerons and flaps are.</summary>
  public ControlSurfaces Surfaces { get; private set; }

  /// <summary>How steeply the air meets the wings, radians.</summary>
  public static float AngleOfAttack(in BodyState body) {
    var local = body.Rotation.Transposed() * body.Velocity;
    return local.LengthSquared() < 1f ? 0f : MathF.Atan2(-local.Y, -local.Z);
  }

  /// <summary>What wings and engine do in this tick, as a force.</summary>
  /// <param name="firm">How firmly it can be turned about each of its axes, 0 to 1.</param>
  /// <param name="spin">How it should turn, rad/s in the world.</param>
  private Vector3 Soar(WingSpec wings, in VehicleInput input, in BodyState body, float dt, out Vector3 firm, out Vector3 spin) {
    var (right, up, ahead) = (body.Rotation.X, body.Rotation.Y, -body.Rotation.Z);
    var speed = body.Velocity.Length();
    var weight = Spec.Mass * Gravity;
    var (climb, side) = (Math.Clamp(input.Climb, -1f, 1f), Math.Clamp(input.Side, -1f, 1f));
    var stands = Stands();
    var slowest = wings.StallSpeed(Spec.Mass);

    // The lever stays where it is put. Left behind on the ground, it is off.
    var lever = Drive.Throttle + (Math.Clamp(input.Drive, -1f, 1f) * LeverRate * dt);
    Drive.Throttle = stands && input.Handbrake ? 0f : Math.Clamp(lever, 0f, 1f);
    var (idle, full) = (Spec.Engine.IdleRpm / RpmPerRad, Spec.Engine.RedlineRpm / RpmPerRad);
    var runs = Powered && Runs;
    var wanted = runs ? idle + ((full - idle) * Drive.Throttle) : full * 0.12f * MathF.Min(1f, speed / 100f);
    Drive.EngineSpeed = Mathf.MoveToward(Drive.EngineSpeed, wanted, (full - idle) / wings.SpoolTime * dt);
    Load = runs ? Math.Clamp((Drive.EngineSpeed - idle) / (full - idle), 0f, 1f) : 0f;

    // Under a belly that lies on the ground there is no room for them, and a bump on the way to taking off does not fold them.
    Drive.Gear = input.Wheels switch {
      WheelLever.In => stands || Height < RoomForWheels ? Drive.Gear : 0,
      WheelLever.Out => Drive.Gear != 0 || Height > RoomForWheels ? 1 : 0,
      _ when Drive.Gear != 0 && !stands && Height > 12f && speed > slowest * 1.35f => 0,
      _ when Drive.Gear == 0 && Height is > RoomForWheels and < 45f && speed < slowest * 1.6f => 1,
      _ => Drive.Gear,
    };

    var force = ahead * (wings.Thrust * Load);
    var pressure = 0.5f * AirDensity * speed * speed * wings.Area;
    var angle = AngleOfAttack(body);
    // On its back they push the other way, or it would fly lower than its nose points. On its wheels they are flat, so that it stays there until the pilot pulls.
    var needed = pressure > 1f && !(stands && climb <= 0f) ? weight * up.Y / (pressure * wings.Slope) : 0f;
    Drive.Flaps = Mathf.MoveToward(Drive.Flaps, Math.Clamp(needed, -wings.Flaps, wings.Flaps), FlapRate * dt);
    // The faster it is, the less of them it takes.
    var share = Math.Clamp(slowest * 1.8f / MathF.Max(speed, 1f), 0.4f, 1f);
    Surfaces = Surfaces.Toward(new ControlSurfaces(
      side * share, climb * share, Math.Clamp(input.Steer, -1f, 1f) * share, MathF.Max(0f, Drive.Flaps) / MathF.Max(wings.Flaps, 0.01f),
      Drive.Throttle <= 0f && input.Drive < 0f ? 1f : 0f), dt);
    if (speed > 1f) {
      var way = body.Velocity / speed;
      var over = Math.Clamp((MathF.Abs(angle) - wings.Stall) / 0.15f, 0f, 1f);
      var lift = wings.Slope * (Math.Clamp(angle, -wings.Stall, wings.Stall) + Drive.Flaps) * (1f - (0.6f * over)) * MathF.Max(0f, MathF.Cos(angle));
      var across = (up - (way * up.Dot(way))).Normalized();
      var brake = Drive.Throttle <= 0f && input.Drive < 0f ? wings.AirBrake : 0f;
      var drag = (LiftDrag * lift * lift) + (over * MathF.Sin(angle) * MathF.Sin(angle)) + (WheelsOut ? 0.012f : 0f) + brake;
      var slip = Math.Clamp(MathF.Asin(Math.Clamp(way.Dot(right), -1f, 1f)), -0.5f, 0.5f);
      force += pressure * ((across * lift) - (way * drag) - (right * (0.9f * slip)));
      spin = Turn(wings, climb, side, input.Free, angle, slip, speed, stands, body);
    }
    else { spin = Vector3.Zero; }

    var hold = Math.Clamp(speed * speed / (slowest * slowest), 0f, 1f);
    firm = _damage.Wreck ? Vector3.Zero : stands ? new Vector3(climb > 0f ? hold : hold * 0.25f, 0f, 0f) : Vector3.One * hold;
    return force;
  }

  private Vector3 Turn(WingSpec wings, float climb, float side, bool free, float angle, float slip, float speed, bool stands, in BodyState body) {
    var pitch = climb * MathF.Min(wings.PitchRate, (climb > 0f ? wings.MaxLoad : wings.MaxLoad * 0.5f) * Gravity / speed);
    pitch = Math.Clamp(pitch, ((wings.Stall * -0.6f) - angle) * 3f, ((wings.Stall * 0.92f) - angle) * 3f);
    if (stands) { pitch = MathF.Min(pitch, (LiftOff - MathF.Asin(Math.Clamp(-body.Rotation.Z.Y, -1f, 1f))) * 2f); }
    // Hands off, its wings come level, if the pilot wants that.
    var roll = !free && side == 0f && climb == 0f && body.Rotation.Y.Y > 0f
      ? Math.Clamp(body.Rotation.X.Y * 1.5f, wings.RollRate * -0.5f, wings.RollRate * 0.5f)
      : side * wings.RollRate;
    // The tail turns it into the wind, and what it weighs draws it to the side it leans to.
    var yaw = (slip * 2.5f) - (Gravity * body.Rotation.X.Y / MathF.Max(speed, 20f)) + (Math.Clamp(Drive.Steer, -1f, 1f) * wings.YawRate);
    return body.Rotation * new Vector3(pitch, -yaw, -roll);
  }

  /// <summary>Whether any of its wheels touches the ground.</summary>
  public bool Stands() {
    foreach (ref readonly var contact in Contacts.AsSpan()) {
      if (contact.Touching) { return true; }
    }
    return false;
  }

  /// <summary>
  /// The controls that bring the nose of something with wings to a direction, for a pilot who points where to go:
  /// it leans into the bend and pulls, and is level again when it is there.
  /// </summary>
  /// <param name="way">In the world.</param>
  /// <param name="drive">As in <see cref="VehicleInput.Drive"/>.</param>
  public VehicleInput Toward(in BodyState body, Vector3 way, float drive = 0f) {
    if (Spec.Wings is not { } wings || way.LengthSquared() < 1e-8f) { return new VehicleInput(drive, 0f); }
    var local = body.Rotation.Transposed() * way.Normalized();
    var beside = new Vector2(local.X, local.Y);
    var off = MathF.Atan2(beside.Length(), -local.Z);
    var error = beside.LengthSquared() > 1e-10f ? beside.Normalized() * off : new Vector2(0f, off);
    var speed = MathF.Max(body.Velocity.Length(), 20f);

    // How its path has to bend, and what the wings have to push against for that.
    var bend = ((body.Rotation.X * error.X) + (body.Rotation.Y * error.Y)) * (speed * 1.5f);
    var pull = bend.LimitLength(wings.MaxLoad * Gravity * 0.9f) + (Vector3.Up * Gravity);
    // A little down is pushed, not flown on its back.
    if (off < 0.6f && pull.Y < Gravity * 0.35f) {
      // With nearly all of it down, the wings stay nearly level: on its side it would have what is below beside the tip
      // of a wing, where neither pushing nor pulling brings it nearer. The more of it is to the side, the more it banks.
      var level = new Vector2(pull.X, pull.Z).Length();
      var share = MathF.Pow(Math.Clamp(2.2f * level / ((Gravity * 0.35f) - pull.Y), 0f, 1f), 6f);
      pull *= share;
      pull.Y = Gravity * Mathf.Lerp(1f, 0.35f, share);
    }
    var (across, over) = (pull.Dot(body.Rotation.X), pull.Dot(body.Rotation.Y));
    var lean = MathF.Atan2(across, over) * Math.Clamp(new Vector2(across, over).Length() / (Gravity * 0.3f), 0f, 1f);

    var quickest = MathF.Min(wings.PitchRate, wings.MaxLoad * Gravity / speed);
    var rudder = error.X * 5f * Math.Clamp(2f - (off / 0.12f), 0f, 1f);
    return new VehicleInput(
      drive, Math.Clamp(rudder, -1f, 1f),
      Climb: Math.Clamp(error.Y * 2.2f / quickest, -1f, 1f), Side: Math.Clamp(lean * 2.5f / wings.RollRate, -1f, 1f));
  }
}

#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// The part that flies. The rotor pushes along the vehicle's up axis and nothing else, as a real one does:
/// to go forward, a helicopter has to lean forward. A stabilizer holds that lean, and the height, so a
/// pilot says where to go and not how to stay in the air.
/// </summary>
public sealed partial class VehicleSim {
  private const float Gravity = 9.8f;
  /// <summary>How fast the push of the rotor can change, in shares of its most, per second.</summary>
  private const float LiftRate = 1.6f;
  /// <summary>How fast air from below turns a rotor without an engine, as a share of its full speed.</summary>
  private const float WindmillSpeed = 1f;
  /// <summary>Falling this fast, m/s, it is turned half of that.</summary>
  private const float WindmillFall = 3.2f;
  /// <summary>How much better it carries just above the ground, where the air cannot get away.</summary>
  private const float Cushion = 0.25f;

  /// <summary>What a broken rotor still carries, as a share of the weight.</summary>
  private const float Limp = 0.88f;
  /// <summary>Without its tail rotor it turns this fast on the spot, and at speed, rad/s.</summary>
  private const float Whirl = 2.4f, WhirlFast = 0.35f;

  /// <summary>Whether the engine is on, for a rotor. Wheels do not ask.</summary>
  public bool Powered { get; set; } = true;

  /// <summary>
  /// How far the ground is below the wheels, m, as far as somebody looked. It comes down slower close to it.
  /// </summary>
  public float Height { get; set; } = float.MaxValue;

  /// <summary>How fast the rotor turns, 0 to 1.</summary>
  public float RotorShare => Spec.Rotor is { } rotor ? Drive.RotorSpeed / rotor.Speed : 0f;

  /// <summary>What the rotor does in this tick.</summary>
  /// <param name="hold">How firmly it can be turned, 0 to 1: not at all while it stands on its wheels.</param>
  /// <param name="spin">How it should turn, rad/s in the world.</param>
  private Vector3 Fly(RotorSpec rotor, in VehicleInput input, in BodyState body, float dt, out float hold, out Vector3 spin) {
    var up = body.Rotation.Y;
    var velocity = body.Velocity;
    var weight = Spec.Mass * Gravity;

    // Air from below keeps it turning when the engine does not.
    var through = MathF.Max(0f, -velocity.Dot(up));
    var windmill = rotor.Speed * WindmillSpeed * (through * through / ((through * through) + (WindmillFall * WindmillFall)));
    var wanted = Powered && Runs ? rotor.Speed : _damage.Wreck ? 0f : windmill;
    var change = rotor.Speed / rotor.SpoolTime * (wanted > Drive.RotorSpeed ? 1f : 0.5f);
    Drive.RotorSpeed = Mathf.MoveToward(Drive.RotorSpeed, wanted, change * dt);
    var share = RotorShare;
    var most = rotor.Lift * share * share * (1f + (Cushion * Math.Clamp(1f - (Height / rotor.Radius), 0f, 1f)));
    if (_damage.Rotor) { most = MathF.Min(most, weight * Limp); }

    // Up and down.
    var climb = Math.Clamp(input.Climb, -1f, 1f);
    var standing = false;
    foreach (ref readonly var contact in Contacts.AsSpan()) { standing |= contact.Touching; }
    var rise = climb > 0f ? climb * rotor.ClimbRate : climb * MathF.Min(rotor.SinkRate, 0.9f + (MathF.Max(0f, Height) * 0.3f));
    var push = weight * (1f + (Math.Clamp((rise - velocity.Y) * 1.5f, -6f, 6f) / Gravity)) / MathF.Max(0.6f, up.Y);
    // On its wheels it lets go, or it would dance on them.
    if (up.Y < 0.2f || _damage.Wreck || (standing && climb <= 0f)) { push = 0f; }
    Drive.Lift = MathF.Min(Mathf.MoveToward(Drive.Lift, Math.Clamp(push, 0f, most), rotor.Lift * LiftRate * dt), most);
    Load = Powered && Runs ? Drive.Lift / rotor.Lift : 0f;
    hold = Math.Clamp((Drive.Lift / weight * 2f) - 0.6f, 0f, 1f);

    // Along the ground, seen from its nose.
    var ahead = -body.Rotation.Z;
    ahead.Y = 0f;
    ahead = ahead.LengthSquared() > 1e-4f ? ahead.Normalized() : Vector3.Forward;
    var right = ahead.Cross(Vector3.Up);
    var (speed, side) = (velocity.Dot(ahead), velocity.Dot(right));
    var steepest = Gravity * MathF.Tan(rotor.MaxTilt);
    var drive = Math.Clamp(input.Drive, -1f, 1f);
    var lean = Math.Clamp(input.Side, -1f, 1f);
    // Left alone, it comes to a stop.
    var along = drive != 0f ? drive * steepest : Math.Clamp(speed * -0.5f, steepest * -0.6f, steepest * 0.6f);

    // Fast, it flies through bends instead of sideways: leaning turns it, and turning makes it lean.
    var fast = Math.Clamp((MathF.Abs(speed) - 8f) / 12f, 0f, 1f);
    var turn = Math.Clamp(Drive.Steer, -1f, 1f) * rotor.TurnRate;
    var bank = Gravity * MathF.Tan(Mathf.Lerp(rotor.MaxTilt, rotor.MaxBank, fast));
    var tightest = bank / MathF.Max(1f, MathF.Abs(speed));
    turn = Math.Clamp(turn, -tightest, tightest);
    var across = (lean * bank) + (turn * speed) - (side * 0.8f * (lean == 0f ? 1f : fast));
    turn += fast * lean * bank / (speed < 0f ? MathF.Min(speed, -8f) : MathF.Max(speed, 8f));
    // Whatever the pilot does: it turns against its rotor, the more that has to carry.
    if (_damage.TailRotor && rotor.TailRadius > 0f) { turn = Mathf.Lerp(Whirl, WhirlFast, fast) * Math.Clamp(Drive.Lift / weight, 0f, 1.2f); }
    // Both at once would lean it further than its rotor can carry it.
    var pull = new Vector2(along, Math.Clamp(across, -bank * 1.05f, bank * 1.05f)).LimitLength(MathF.Max(steepest * 1.4f, bank * 1.05f));

    var stand = ((ahead * pull.X) + (right * pull.Y) + (Vector3.Up * Gravity)).Normalized();
    spin = (up.Cross(stand) * 2.4f).LimitLength(1.1f) - (Vector3.Up * turn);
    return up * Drive.Lift;
  }

  /// <summary>What turns it the way the stabilizer wants, N·m.</summary>
  private Vector3 Stabilize(in BodyState body, Vector3 spin, Vector3 firm) =>
    body.Rotation * (body.Rotation.Transposed() * (spin - body.Spin) * Spec.Inertia * firm * 5f);
}

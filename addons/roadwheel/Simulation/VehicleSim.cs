#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>The rigid body as the simulation sees it.</summary>
public struct BodyState {
  /// <summary>Center of mass in the world.</summary>
  public Vector3 Center;
  public Basis Rotation;
  public Vector3 Velocity;
  public Vector3 Spin;
}

/// <summary>What is under one wheel this tick.</summary>
public struct WheelContact {
  public bool Touching;
  /// <summary>How far the hub is pushed up from full droop, m. May exceed the travel.</summary>
  public float Compression;
  public Vector3 Point;
  public Vector3 Normal;
  /// <summary>Velocity of the ground itself, for driving on things that move.</summary>
  public Vector3 GroundVelocity;
  public Surface Surface;
}

/// <summary>What one wheel does. Everything here is state that a snapshot has to carry.</summary>
public struct WheelState {
  /// <summary>rad/s, forward positive. Wheels of a track follow their belt.</summary>
  public float Speed;
  /// <summary>Radians, right positive.</summary>
  public float SteerAngle;
  /// <summary>How far the contact patch is bent forward, m.</summary>
  public float BendLong;
  /// <summary>How far the contact patch is bent to the right, m.</summary>
  public float BendSide;
  /// <summary>Whether it stood on something in the last tick.</summary>
  public bool Grounded;
  /// <summary>The compression this tick should find if the ground goes on evenly, m.</summary>
  public float Expected;
  /// <summary>What is left to climb (negative) or to come down from an edge, m, and how fast that changes.</summary>
  public float Step, StepSpeed;
  /// <summary>Where the hub is above full droop, m. In the air it drops at a limited speed.</summary>
  public float Hub;
}

/// <summary>Results of the last tick, for looks, sound and debugging. Not needed to continue.</summary>
public struct WheelReport {
  public bool Touching;
  public float Compression;
  public float Load;
  /// <summary>Speed of the tire over the ground, m/s.</summary>
  public float SlipSpeed;
  /// <summary>Force on the vehicle along and across the wheel, N.</summary>
  public Vector2 Force;
  /// <summary>Impulse of the whole tick on the vehicle, N·s.</summary>
  public Vector3 Impulse;
}

/// <summary>Engine, gearbox and steering: the part of the state that is not in the wheels.</summary>
public struct DriveState {
  /// <summary>rad/s.</summary>
  public float EngineSpeed;
  /// <summary>-1 reverse, 0 neutral, 1 and up forward. With wings: 1 while the wheels are out, 0 when they are not.</summary>
  public int Gear;
  /// <summary>Seconds until the clutch closes again.</summary>
  public float ShiftLeft;
  /// <summary>Seconds since the last shift.</summary>
  public float SinceShift;
  /// <summary>Where the steering is, -1 to 1. It follows the input at a limited rate.</summary>
  public float Steer;
  /// <summary>rad/s.</summary>
  public float RotorSpeed;
  /// <summary>How hard the rotor pushes, N.</summary>
  public float Lift;
  /// <summary>With wings: where the lever of the engine is, 0 to 1.</summary>
  public float Throttle;
  /// <summary>With wings: how much steeper the flaps make them, radians.</summary>
  public float Flaps;
}

/// <summary>
/// Drives a vehicle: suspension, tires, brakes, engine, gearbox, tracks. No nodes and no physics
/// server: contacts go in, an impulse comes out, so it runs in a unit test and can be replayed.
/// <para>
/// Every tick is cut into <see cref="Substeps"/>. In each of them the simulation moves its own copy
/// of the body's velocity, so stiff springs and tires stay stable at 60 ticks a second.
/// </para>
/// <para>
/// A tire is a patch of rubber that bends (a brush model with a relaxation length). Standing still
/// it is a spring and holds the vehicle on a slope without creeping; rolling, the bend is
/// proportional to the slip; past the peak it slides.
/// </para>
/// </summary>
public sealed partial class VehicleSim {
  public const int Substeps = 8;
  private const float RpmPerRad = 60f / MathF.Tau;
  private const float AirDensity = 1.2f;
  /// <summary>How fast a spring pushes down a wheel that lost the ground, m/s.</summary>
  private const float DropSpeed = 2.5f;
  /// <summary>How much of the sideways grip full steering asks for.</summary>
  private const float SteerShare = 1f, TrackSteerShare = 0.85f;
  /// <summary>With tracks, while it turns as sharply as it can: the speed of the engine, as a share of the most, and its load.</summary>
  private const float TurningRevs = 0.6f, TurningLoad = 0.6f;

  public VehicleSpec Spec { get; }
  public DriveState Drive;
  public readonly WheelContact[] Contacts;
  public readonly WheelState[] Wheels;
  public readonly WheelReport[] Reports;
  /// <summary>Angular speed of each track's sprocket, rad/s.</summary>
  public readonly float[] TrackSpeeds;

  // A spinner is anything that turns as one: a wheel, or a belt with all its road wheels.
  private readonly int[] _spinnerOf;
  private readonly float[] _radius, _inertia, _brakeTorque, _handbrakeTorque, _speed, _torque, _tireTorque, _stiffness, _hold;
  private readonly bool[] _drives, _driven, _skids;
  /// <summary>Tracks that came off and wheels without a tire: how far they sink, m, or 0.</summary>
  private readonly float[] _sunk;
  private VehicleDamage _damage;
  /// <summary>Radius relative to the first driven spinner, so that all of them ask for one road speed.</summary>
  private readonly float[] _scale;
  private readonly bool _steersByTracks;
  private int _drivenCount;
  private readonly float _steerReference, _wheelbase, _trackGauge;
  private readonly float[] _force;
  /// <summary>How fast the ground goes by under each spinner, m/s, at how much slip it grips best, and how many wheels say so.</summary>
  private readonly float[] _ground, _best;
  private readonly int[] _touching;
  private readonly float[] _dLong;
  private readonly Vector3[] _forward, _across;

  public VehicleSim(VehicleSpec spec) {
    Spec = spec;
    var count = spec.Wheels.Count;
    Contacts = new WheelContact[count];
    Wheels = new WheelState[count];
    Reports = new WheelReport[count];
    TrackSpeeds = new float[spec.Tracks.Count];
    _spinnerOf = new int[count];
    _force = new float[count];
    _dLong = new float[count];
    _forward = new Vector3[count];
    _across = new Vector3[count];

    var free = 0;
    foreach (var wheel in spec.Wheels) {
      free += wheel.Track < 0 ? 1 : 0;
    }
    var spinners = spec.Tracks.Count + free;
    _radius = new float[spinners];
    _inertia = new float[spinners];
    _brakeTorque = new float[spinners];
    _handbrakeTorque = new float[spinners];
    _skids = new bool[spinners];
    _speed = new float[spinners];
    _torque = new float[spinners];
    _tireTorque = new float[spinners];
    _stiffness = new float[spinners];
    _hold = new float[spinners];
    _ground = new float[spinners];
    _best = new float[spinners];
    _touching = new int[spinners];
    _drives = new bool[spinners];
    _driven = new bool[spinners];
    _sunk = new float[count];
    _scale = new float[spinners];

    for (var t = 0; t < spec.Tracks.Count; t++) {
      var track = spec.Tracks[t];
      _radius[t] = track.SprocketRadius;
      _inertia[t] = track.Inertia;
      _brakeTorque[t] = track.BrakeTorque;
      _handbrakeTorque[t] = track.BrakeTorque;
      _drives[t] = true;
    }
    var next = spec.Tracks.Count;
    float fixedSum = 0f, all = 0f;
    int steered = 0, unsteered = 0;
    for (var i = 0; i < count; i++) {
      var wheel = spec.Wheels[i];
      all += wheel.Mount.Z;
      if (wheel.Steered) { steered++; }
      else { unsteered++; fixedSum += wheel.Mount.Z; }
      if (wheel.Track >= 0) {
        _spinnerOf[i] = wheel.Track;
        continue;
      }
      _spinnerOf[i] = next;
      _radius[next] = wheel.Radius;
      _inertia[next] = wheel.Inertia;
      _brakeTorque[next] = wheel.BrakeTorque;
      _handbrakeTorque[next] = wheel.HandbrakeTorque;
      _skids[next] = wheel.Skid;
      _drives[next] = wheel.Driven;
      next++;
    }
    TakeDamage();
    _steerReference = unsteered > 0 ? fixedSum / unsteered : all / Math.Max(1, count);
    _wheelbase = 0.5f;
    foreach (var wheel in spec.Wheels) {
      if (wheel.Steered) { _wheelbase = MathF.Max(_wheelbase, MathF.Abs(_steerReference - wheel.Mount.Z)); }
    }
    _steersByTracks = spec.SteersByTracks;
    var reference = DrivenRadius();
    for (var s = 0; s < spinners; s++) {
      _scale[s] = _radius[s] / reference;
    }
    _trackGauge = spec.Tracks.Count == 2 ? MathF.Abs(spec.Tracks[0].X - spec.Tracks[1].X) : 1f;
    Reset();
  }

  // Of the load on them. Road wheels without their belt dig in: with less, the other belt would push it on almost as fast as both do.
  private const float BareDrag = 0.5f;

  /// <summary>Without its engine it only rolls, the side of a track that came off is only dragged along, and a bare rim hardly grips.</summary>
  public VehicleDamage Damage {
    get => _damage;
    set {
      _damage = value;
      TakeDamage();
    }
  }

  private void TakeDamage() {
    _drivenCount = 0;
    for (var s = 0; s < _drives.Length; s++) {
      _driven[s] = _drives[s] && (s >= Spec.Tracks.Count || (_damage.Tracks & (1 << s)) == 0);
      _drivenCount += _driven[s] ? 1 : 0;
    }
    for (var i = 0; i < _sunk.Length; i++) {
      var wheel = Spec.Wheels[i];
      _sunk[i] = wheel.Track >= 0
        ? (_damage.Tracks & (1 << wheel.Track)) != 0 ? VehicleModel.BeltThickness : 0f
        : (_damage.Wheels & (1u << i)) != 0 ? wheel.Radius * (1f - MeshKit.BareRadius) : 0f;
    }
  }

  private bool Runs => !_damage.Engine && !_damage.Wreck;

  public float EngineRpm => Drive.EngineSpeed * RpmPerRad;

  /// <summary>How hard the engine works, 0 to 1: how far the throttle is open.</summary>
  public float Load { get; private set; }

  /// <summary>Back to standing still with the engine idling.</summary>
  public void Reset() {
    Drive = new DriveState { EngineSpeed = Spec.Engine.IdleRpm / RpmPerRad, Gear = Spec.Gearbox.HasLow ? 2 : 1, SinceShift = 10f };
    Array.Clear(Wheels);
    Array.Clear(Reports);
    Array.Clear(TrackSpeeds);
    for (var i = 0; i < Contacts.Length; i++) {
      Contacts[i] = new WheelContact { Surface = Surface.Asphalt, Normal = Vector3.Up };
    }
  }

  /// <summary>
  /// How belts and engine turn in something that is moved along its way without being driven, m/s: for whoever sees and
  /// hears it from afar. It goes through its gears, so the engine does not simply follow the belts.
  /// </summary>
  public void Pretend(float speed) {
    var before = TrackSpeeds.Length > 0 ? TrackSpeeds[0] * Spec.Tracks[0].SprocketRadius : speed;
    for (var t = 0; t < TrackSpeeds.Length; t++) { TrackSpeeds[t] = speed / Spec.Tracks[t].SprocketRadius; }
    var (ratios, redline) = (Spec.Gearbox.Forward, Spec.Engine.RedlineRpm);
    var turns = MathF.Abs(speed) / _radius[0] * _scale[0] * RpmPerRad;
    var gear = Math.Clamp(Drive.Gear, 1, ratios.Length);
    while (gear < ratios.Length && turns * ratios[gear - 1] > redline * 0.8f) { gear++; }
    while (gear > 1 && turns * ratios[gear - 2] < redline * 0.62f) { gear--; }
    Drive.Gear = gear;
    Drive.EngineSpeed = Math.Clamp(turns * ratios[gear - 1], Spec.Engine.IdleRpm, redline) / RpmPerRad;
    Load = MathF.Abs(speed) < 0.1f ? 0f : speed > before + 0.005f ? 0.85f : speed < before - 0.005f ? 0.1f : 0.45f;
  }

  /// <summary>The steering that drives a circle of this curvature (1/m, right positive).</summary>
  public float SteerFor(float curvature, float speed) {
    var most = MaxCurvature(speed);
    return Math.Clamp(curvature / most, -1f, 1f);
  }

  /// <summary>The tightest circle that full steering asks for at a speed, 1/m.</summary>
  public float MaxCurvature(float speed) {
    var v = MathF.Max(MathF.Abs(speed), 0.5f);
    var grip = MathF.Min(Spec.Steering.MaxLateral, SideGrip()) / (v * v);
    return _steersByTracks
      ? MathF.Min(Spec.Steering.PivotRate / v, grip)
      : MathF.Min(MathF.Tan(Spec.Steering.MaxAngle) / _wheelbase, grip);
  }

  /// <summary>
  /// The sideways acceleration that the ground under the wheels gives, m/s². Wheels turned further than
  /// that takes only slide, and push less.
  /// </summary>
  private float SideGrip() {
    var (sum, count) = (0f, 0);
    for (var i = 0; i < Contacts.Length; i++) {
      if (!Contacts[i].Touching) { continue; }
      var wheel = Spec.Wheels[i];
      sum += Contacts[i].Surface.GripFor(wheel.Tread) * wheel.Grip * wheel.SideGrip;
      count++;
    }
    return count == 0 ? float.MaxValue : sum / count * 9.8f * (_steersByTracks ? TrackSteerShare : SteerShare);
  }

  /// <summary>
  /// One physics tick. Fill <see cref="Contacts"/> first. <paramref name="body"/> comes back with the
  /// velocity after this tick, gravity included; the result is the impulse without gravity, for an
  /// engine that adds gravity itself.
  /// </summary>
  /// <param name="angular">The angular impulse around the center of mass.</param>
  public Vector3 Step(ref BodyState body, in VehicleInput input, Vector3 gravity, float dt, out Vector3 angular) {
    var h = dt / Substeps;
    var up = body.Rotation.Y;
    var ahead = -body.Rotation.Z;
    var speed = body.Velocity.Dot(ahead);

    if (!WheelsOut) {
      for (var i = 0; i < Contacts.Length; i++) { Contacts[i].Touching = false; }
    }
    // On the ground what flies only rolls: it has brakes, and with wings a wheel to steer by.
    var pedals = Spec.Rotor is not null ? new VehicleInput(0f, input.Steer, input.Brake, input.Handbrake)
      : Spec.Wings is not null ? new VehicleInput(0f, Math.Clamp(input.Steer + (Stands() ? input.Side : 0f), -1f, 1f), input.Brake, input.Handbrake)
      : input;
    PrepareControls(pedals, speed, -gravity.Dot(ahead), dt, out var throttle, out var brake);
    var (lift, firm, wanted) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
    if (Spec.Rotor is { } rotor) {
      throttle = Powered ? Math.Clamp(((Spec.Engine.RedlineRpm * 0.95f) - EngineRpm) / (Spec.Engine.RedlineRpm * 0.1f), 0f, 1f) : 0f;
      lift = Fly(rotor, input, body, dt, out var hold, out wanted);
      firm = Vector3.One * hold;
    }
    else if (Spec.Wings is { } wings) {
      lift = Soar(wings, input, body, dt, out firm, out wanted);
      // The engine pushes against whatever would hold it, and back on the lever is the brake.
      if (Drive.Throttle > 0.02f) { brake = Math.Clamp(input.Brake, 0f, 1f); }
      else if (input.Drive < 0f) { brake = MathF.Max(brake, -input.Drive); }
    }
    var work = Load;
    // Sliding sideways is speed too, or a vehicle that slides would be asked to turn even faster.
    var course = body.Velocity - (up * body.Velocity.Dot(up));
    AimWheels(speed, course.Length(), body.Velocity.Dot(body.Rotation.X), -body.Spin.Dot(up), dt);
    LoadSpinners();
    for (var i = 0; i < _sunk.Length; i++) {
      if (_sunk[i] == 0f || !Contacts[i].Touching) { continue; }
      Contacts[i].Compression -= _sunk[i];
      Contacts[i].Touching = Contacts[i].Compression > 0f;
    }
    SmoothSteps(MathF.Abs(speed), dt);

    var inverseMass = 1f / Spec.Mass;
    var inverseInertia = new Vector3(1f / Spec.Inertia.X, 1f / Spec.Inertia.Y, 1f / Spec.Inertia.Z);
    var linear = Vector3.Zero;
    angular = Vector3.Zero;
    for (var i = 0; i < Reports.Length; i++) {
      Reports[i] = default;
      if (!Contacts[i].Touching) { continue; }
      // The body hardly turns within a tick, so these hold for all of it.
      _forward[i] = Heading(i, up, ahead, Contacts[i].Normal);
      _across[i] = _forward[i].Cross(Contacts[i].Normal);
    }

    for (var step = 0; step < Substeps; step++) {
      var force = lift - (0.5f * AirDensity * Spec.DragArea * body.Velocity.Length() * body.Velocity);
      var torque = firm != Vector3.Zero ? Stabilize(body, wanted, firm) : Vector3.Zero;
      Array.Clear(_torque);
      Array.Clear(_tireTorque);
      Array.Clear(_stiffness);
      Array.Clear(_hold);
      Array.Clear(_ground);
      Array.Clear(_best);
      Array.Clear(_touching);

      if (Spec.Wings is null) { TurnEngine(throttle, h); }
      SteerTracks(speed, course.Length(), -body.Spin.Dot(up));

      for (var i = 0; i < Wheels.Length; i++) {
        Tire(i, ref body, up, h, ref force, ref torque);
      }
      TurnSpinners(brake, input.Handbrake, h);

      // What the wheels gained or lost in this step also changes the push on the road.
      for (var i = 0; i < Wheels.Length; i++) {
        ref var contact = ref Contacts[i];
        if (!contact.Touching || _dLong[i] == 0f) { continue; }
        var s = _spinnerOf[i];
        var change = (_speed[s] - _hold[s]) * _radius[s];
        Wheels[i].BendLong += change * h;
        var extra = _forward[i] * (change * _dLong[i]);
        force += extra;
        torque += (contact.Point - body.Center).Cross(extra);
        Reports[i].Impulse += extra * h;
      }

      linear += force * h;
      angular += torque * h;
      body.Velocity += ((force * inverseMass) + gravity) * h;
      var local = body.Rotation.Transposed() * torque;
      body.Spin += body.Rotation * (local * inverseInertia) * h;
    }

    if (Spec.Flies) { Load = work; }
    StoreSpinners();
    for (var i = 0; i < Wheels.Length; i++) {
      ref var wheel = ref Wheels[i];
      wheel.Grounded = Contacts[i].Touching;
      wheel.Expected = Contacts[i].Compression;
      var height = wheel.Grounded ? Math.Clamp(wheel.Expected, 0f, Spec.Wheels[i].Travel) : 0f;
      wheel.Hub = MathF.Max(height, wheel.Hub - (DropSpeed * dt));
      Reports[i].Compression = wheel.Hub;
    }
    return linear;
  }

  /// <summary>Writes what one sees of the wheels and the engine. The hull is not known here.</summary>
  internal void ReadInto(VehiclePose pose) {
    (pose.Steer, pose.EngineSpeed, pose.Gear, pose.Load) = (Drive.Steer, Drive.EngineSpeed, Drive.Gear, Load);
    TrackSpeeds.CopyTo(pose.Speeds, 0);
    if (Spec.Rotor is not null) { pose.Speeds[^1] = Drive.RotorSpeed; }
    else if (Spec.Wings is not null) { (pose.Speeds[^1], pose.Surfaces) = (Drive.Throttle, Surfaces); }
    for (var i = 0; i < Wheels.Length; i++) {
      pose.Hubs[i] = Wheels[i].Hub;
      if (Spec.Wheels[i].Track < 0) { pose.Speeds[_spinnerOf[i]] = Wheels[i].Speed; }
    }
  }

  /// <summary>Looks like a pose, without simulating anything.</summary>
  internal void Show(VehiclePose pose) {
    (Drive.Steer, Drive.EngineSpeed, Drive.Gear, Load) = (pose.Steer, pose.EngineSpeed, pose.Gear, pose.Load);
    if (Spec.Rotor is { } rotor) { (Drive.RotorSpeed, Drive.Lift) = (pose.Speeds[^1], pose.Load * rotor.Lift); }
    else if (Spec.Wings is not null) { (Drive.Throttle, Surfaces) = (Math.Clamp(pose.Speeds[^1], 0f, 1f), pose.Surfaces); }
    var speed = pose.Velocity.Dot(pose.Rotation * Vector3.Forward);
    AimWheels(speed, MathF.Abs(speed), 0f, 0f, 0f);
    for (var t = 0; t < TrackSpeeds.Length; t++) { TrackSpeeds[t] = pose.Speeds[t]; }
    for (var i = 0; i < Wheels.Length; i++) {
      var s = _spinnerOf[i];
      Wheels[i].Speed = pose.Speeds[s] * _radius[s] / Spec.Wheels[i].Radius;
      Wheels[i].Hub = Reports[i].Compression = pose.Hubs[i];
      // Nothing carries over once it is simulated again.
      Wheels[i].Grounded = false;
      Wheels[i].BendLong = Wheels[i].BendSide = Wheels[i].Step = Wheels[i].StepSpeed = 0f;
    }
  }

  /// <summary>
  /// Rays see an edge all at once, but a round wheel climbs it. What the ground jumps by from one
  /// tick to the next is taken off again and fades over about the wheel's radius of travel, so hub
  /// and spring move evenly. The body's own movement is not delayed, which would make it bounce.
  /// </summary>
  private void SmoothSteps(float speed, float dt) {
    for (var i = 0; i < Wheels.Length; i++) {
      ref var wheel = ref Wheels[i];
      ref var contact = ref Contacts[i];
      if (!contact.Touching) {
        wheel.Step = wheel.StepSpeed = 0f;
        continue;
      }
      if (wheel.Grounded) { wheel.Step = wheel.Expected - contact.Compression; }
      // A critically damped spring to zero, solved exactly.
      var rate = Math.Clamp((Spec.Wheels[i].Track >= 0 ? 2.5f : 4f) * speed / Spec.Wheels[i].Radius, 15f, 60f);
      var fade = MathF.Exp(-rate * dt);
      var push = (wheel.StepSpeed + (rate * wheel.Step)) * dt;
      wheel.StepSpeed = (wheel.StepSpeed - (rate * push)) * fade;
      wheel.Step = (wheel.Step + push) * fade;
      contact.Compression += wheel.Step;
    }
  }

  /// <summary>From here on it chooses its gears for a hill: what its weight takes off its speed, m/s².</summary>
  private const float _hill = 0.5f;

  /// <param name="uphill">What its weight takes off its speed, m/s².</param>
  private void PrepareControls(in VehicleInput input, float speed, float uphill, float dt, out float throttle, out float brake) {
    var drive = Math.Clamp(input.Drive, -1f, 1f);
    brake = Math.Clamp(input.Brake, 0f, 1f);
    throttle = 0f;

    // The pedal against the direction of travel is the brake; the gear changes once it has stopped.
    var turning = _steersByTracks && MathF.Abs(input.Steer) > 0.05f;
    if (drive > 0f && speed < -0.8f) { brake = MathF.Max(brake, drive); }
    else if (drive < 0f && speed > 0.8f) { brake = MathF.Max(brake, -drive); }
    else if (drive > 0f) {
      throttle = drive;
      if (Drive.Gear < 1 || (Drive.Gear == 1 && uphill < _hill && MathF.Abs(speed) < 0.5f)) { Shift(Start(throttle, uphill)); }
    }
    else if (drive < 0f) {
      throttle = -drive;
      if (Drive.Gear != -1) { Shift(-1); }
    }
    else if (MathF.Abs(speed) < 0.6f && !turning) {
      brake = 1f;
    }
    else if (!turning) { brake = MathF.Max(brake, Spec.CoastBrake); }
    if (input.Handbrake || brake > 0f) { throttle *= 1f - MathF.Max(brake, input.Handbrake ? 1f : 0f); }

    if (Spec.TractionControl) {
      // Eases off once the fastest driven wheel turns faster than the road goes by.
      var spin = 0f;
      for (var i = 0; i < Wheels.Length; i++) {
        if (Spec.Wheels[i].Driven) { spin = MathF.Max(spin, MathF.Abs(Wheels[i].Speed) * Spec.Wheels[i].Radius); }
      }
      var slip = spin - MathF.Abs(speed) - 0.8f - (0.08f * MathF.Abs(speed));
      throttle *= Math.Clamp(1f - (slip * 0.6f), 0.1f, 1f);
    }

    var target = Math.Clamp(input.Steer, -1f, 1f);
    // Letting go and steering against it are quicker than turning in.
    var easing = target * Drive.Steer < 0f || MathF.Abs(target) < MathF.Abs(Drive.Steer);
    Drive.Steer = Mathf.MoveToward(Drive.Steer, target, Spec.Steering.Rate * (easing ? 1.5f : 1f) * dt);
    Drive.ShiftLeft = MathF.Max(0f, Drive.ShiftLeft - dt);
    Drive.SinceShift = MathF.Min(10f, Drive.SinceShift + dt);
    ChooseGear(MathF.Abs(speed), throttle, uphill);
  }

  /// <summary>The gear to start in: the low one only on a hill that is too steep for the next.</summary>
  private int Start(float throttle, float uphill) =>
    Spec.Gearbox.HasLow && (uphill < _hill || Holds(0f, Spec.Gearbox.Forward[1], throttle, uphill, 1.12f, 1.2f)) ? 2 : 1;

  private void Shift(int gear) {
    if (Drive.Gear == gear) { return; }
    Drive.Gear = gear;
    Drive.ShiftLeft = Spec.Gearbox.ShiftTime;
    Drive.SinceShift = 0f;
  }

  private void ChooseGear(float speed, float throttle, float uphill) {
    if (Drive.Gear < 1 || Drive.SinceShift < Spec.Gearbox.ShiftTime + 0.35f) { return; }
    // By road speed rather than wheel speed, so spinning wheels do not shift up.
    var perRatio = speed / DrivenRadius() * RpmPerRad;
    var ratios = Spec.Gearbox.Forward;
    var redline = Spec.Engine.RedlineRpm;
    var gear = Drive.Gear;
    var hill = uphill > _hill && throttle > 0f;
    var road = perRatio * ratios[gear - 1];
    // Who lets go on a hill keeps the gear, as the next one would be the wrong one a moment later.
    // On soft ground the wheels always turn a bit faster than the road goes by, so the engine can be done with a gear first.
    var done = road > redline * Mathf.Lerp(0.5f, 0.93f, throttle) || (EngineRpm > redline * 0.96f && road > redline * 0.78f);
    if (gear < ratios.Length && done
        && (uphill <= _hill || (hill && Holds(speed - (uphill * (Spec.Gearbox.ShiftTime + 0.1f)), ratios[gear], throttle, uphill, 1.08f, 1.2f)))) {
      Shift(gear + 1);
    }
    else if (gear > (Spec.Gearbox.HasLow && !hill ? 2 : 1) && perRatio * ratios[gear - 2] < redline * Mathf.Lerp(0.36f, 0.72f, throttle)
        && (!hill || !Holds(speed, ratios[gear - 1], throttle, uphill, 1.02f, 1.05f))) {
      Shift(gear - 1);
    }
  }

  /// <summary>
  /// Whether the engine keeps the speed up a hill in a gear, with some to spare. Where it does, that gear is good enough
  /// even at few turns, so it does not change up and down all the way.
  /// </summary>
  /// <param name="spare">How much more than the hill takes, as a factor.</param>
  /// <param name="slipping">The same on top while the clutch slips.</param>
  private bool Holds(float speed, float ratio, float throttle, float uphill, float spare, float slipping) {
    var rpm = speed / DrivenRadius() * RpmPerRad * ratio;
    var least = Spec.Engine.IdleRpm * 1.4f;
    if (rpm < least) {
      // The clutch slips, which has to be over soon: it takes more than just enough.
      rpm = least;
      spare *= slipping;
    }
    var rolling = 0f;
    for (var i = 0; i < Contacts.Length; i++) {
      if (Contacts[i].Touching) { rolling += Contacts[i].Surface.Rolling * 9.8f / Contacts.Length; }
    }
    var pull = throttle * Spec.Engine.TorqueAt(rpm) * ratio * Spec.Gearbox.Efficiency / DrivenRadius();
    return pull > (Spec.Mass * ((uphill * spare) + rolling)) + (0.6f * Spec.DragArea * speed * speed);
  }

  private float DrivenRadius() {
    for (var s = 0; s < _driven.Length; s++) {
      if (_drives[s]) { return _radius[s]; }
    }
    return 1f;
  }

  /// <param name="course">Speed over the ground in any direction, m/s.</param>
  /// <param name="side">Speed to the right, m/s.</param>
  /// <param name="yaw">How fast it turns to the right, rad/s.</param>
  /// <param name="dt">0 aims at once and looks at nothing but the steering.</param>
  private void AimWheels(float speed, float course, float side, float yaw, float dt) {
    if (_steersByTracks) { return; }
    var curvature = Drive.Steer * MaxCurvature(course);
    var assist = dt > 0f ? Math.Clamp((MathF.Abs(speed) - 2f) / 3f, 0f, 1f) : 0f;
    if (assist > 0f) {
      var tightest = MathF.Tan(Spec.Steering.MaxAngle) / _wheelbase;
      curvature += assist * Spec.Steering.Assist * (curvature - (yaw / speed));
      curvature = Math.Clamp(curvature, -tightest, tightest);
    }
    for (var i = 0; i < Wheels.Length; i++) {
      var wheel = Spec.Wheels[i];
      if (!wheel.Steered) { continue; }
      // Ackermann: all wheels point along circles around one center.
      var forward = _steerReference - wheel.Mount.Z;
      var angle = MathF.Atan(forward * curvature / MathF.Max(0.2f, 1f - (curvature * wheel.Mount.X)));
      if (assist > 0f && Spec.Steering.Assist > 0f) {
        // Not further across the way this wheel goes than where it grips best.
        var way = MathF.Atan((side + (yaw * (Spec.CenterOfMass.Z - wheel.Mount.Z))) / speed);
        var most = MathF.Atan(wheel.PeakSlip * Contacts[i].Surface.Softness) * 1.1f;
        angle = Mathf.Lerp(angle, Math.Clamp(angle, way - most, way + most), assist);
        angle = Math.Clamp(angle, -Spec.Steering.MaxAngle * 1.2f, Spec.Steering.MaxAngle * 1.2f);
      }
      Wheels[i].SteerAngle = dt > 0f ? Mathf.MoveToward(Wheels[i].SteerAngle, angle, Spec.Steering.Rate * dt) : angle;
    }
  }

  private void LoadSpinners() {
    for (var t = 0; t < TrackSpeeds.Length; t++) {
      _speed[t] = TrackSpeeds[t];
    }
    for (var i = 0; i < Wheels.Length; i++) {
      if (Spec.Wheels[i].Track < 0) { _speed[_spinnerOf[i]] = Wheels[i].Speed; }
    }
  }

  private void StoreSpinners() {
    for (var t = 0; t < TrackSpeeds.Length; t++) {
      TrackSpeeds[t] = _speed[t];
    }
    for (var i = 0; i < Wheels.Length; i++) {
      var s = _spinnerOf[i];
      Wheels[i].Speed = _speed[s] * _radius[s] / Spec.Wheels[i].Radius;
    }
  }

  private void TurnEngine(float throttle, float h) {
    var engine = Spec.Engine;
    var box = Spec.Gearbox;
    var rpm = EngineRpm;
    // Tracks take a lot of power to turn a vehicle, so the engine speeds up for it. As long as nobody asks it to drive,
    // it does so with the clutch open: on the spot it is to turn, not to creep ahead.
    var turns = _steersByTracks && Runs ? Math.Clamp((MathF.Abs(Drive.Steer) - 0.05f) / 0.95f, 0f, 1f) : 0f;
    var holds = throttle > 0f ? engine.IdleRpm : Mathf.Lerp(engine.IdleRpm, MathF.Max(engine.IdleRpm, engine.RedlineRpm * TurningRevs), turns);
    // The governor opens the throttle by itself.
    var governed = MathF.Max(throttle, Math.Clamp((holds - rpm) / (holds * 0.2f), 0f, 1f));
    if (!Runs) { governed = 0f; }
    Load = Drive.ShiftLeft > 0f || !Runs ? 0f : MathF.Max(throttle, turns * TurningLoad);
    var torque = (governed * engine.TorqueAt(rpm)) - ((1f - governed) * engine.Friction * ((rpm / engine.RedlineRpm) + (Runs ? 0f : 0.2f)));

    float mean = 0f, inertia = 0f;
    for (var s = 0; s < _speed.Length; s++) {
      if (!_driven[s]) { continue; }
      mean += _speed[s] * _scale[s] / _drivenCount;
      inertia += _inertia[s] / (_scale[s] * _scale[s]);
    }

    var ratio = Drive.Gear switch { 0 => 0f, < 0 => -box.Reverse, _ => box.Forward[Drive.Gear - 1] };
    var clutch = 0f;
    var open = throttle <= 0f && turns > 0f && MathF.Abs(mean * ratio) * RpmPerRad < holds;
    if (ratio != 0f && Drive.ShiftLeft <= 0f && _drivenCount > 0 && !open) {
      // It bites as the engine picks up speed, so the engine never stalls.
      var bite = Math.Clamp((rpm - (engine.IdleRpm * 1.05f)) / (engine.IdleRpm * 0.8f), 0f, 1f);
      var capacity = box.ClutchTorque * bite;
      var difference = Drive.EngineSpeed - (mean * ratio);
      clutch = Math.Clamp(difference / (h * ((1f / engine.Inertia) + (ratio * ratio / inertia))), -capacity, capacity);
    }
    Drive.EngineSpeed = MathF.Max(0f, Drive.EngineSpeed + ((torque - clutch) * h / engine.Inertia));

    if (_drivenCount == 0) { return; }
    // At a crawl it takes hold before a wheel spins, since one with little weight on it, as in front on a steep hill, would hold up all others.
    var firm = Mathf.Lerp(0.9f, 0.3f, Math.Clamp((MathF.Abs(mean) - 3f) / 3f, 0f, 1f));
    var share = clutch * ratio * (clutch * ratio * mean >= 0f ? box.Efficiency : 1f) / _drivenCount;
    for (var s = 0; s < _speed.Length; s++) {
      if (!_driven[s]) { continue; }
      _torque[s] += share * _scale[s];
      if (!_steersByTracks && box.Lock > 0f) {
        _torque[s] += Math.Clamp(((mean / _scale[s]) - _speed[s]) * _inertia[s] / h * firm, -box.Lock, box.Lock);
      }
    }
  }

  private void SteerTracks(float speed, float course, float turning) {
    if (!_steersByTracks || !Runs) { return; }
    // A steering gear that makes one belt faster by as much as it slows the other.
    var yaw = Drive.Steer * MaxCurvature(course) * MathF.Max(course, 0.5f);
    var backward = Drive.Gear < 0 && speed < 0.3f ? -1f : 1f;
    var left = Spec.Tracks[0].X < Spec.Tracks[1].X ? 0 : 1;
    var right = 1 - left;
    // Belts slip while they turn a vehicle, so ask for more than the bare geometry.
    var correction = Spec.Steering.Assist * ((yaw * backward) - turning);
    var wanted = ((yaw * backward * 1.5f) + correction) * _trackGauge / _radius[left];
    var error = wanted - (_speed[left] - _speed[right]);
    var most = Spec.Steering.TrackTorque;
    // With one belt gone there is no difference left to steer by: it goes where the other one pulls.
    var torque = _drivenCount < 2 ? Drive.Steer * backward * most * 0.5f : Math.Clamp(error * most * 0.6f, -most, most);
    if (_driven[left]) { _torque[left] += torque; }
    if (_driven[right]) { _torque[right] -= torque; }
  }

  private Vector3 Heading(int i, Vector3 up, Vector3 ahead, Vector3 normal) {
    var angle = Wheels[i].SteerAngle;
    var direction = angle == 0f ? ahead : ahead.Rotated(up, -angle);
    return (direction - (normal * direction.Dot(normal))).Normalized();
  }

  private void Tire(int i, ref BodyState body, Vector3 up, float h, ref Vector3 force, ref Vector3 torque) {
    _dLong[i] = 0f;
    ref var contact = ref Contacts[i];
    ref var wheel = ref Wheels[i];
    ref var report = ref Reports[i];
    var spec = Spec.Wheels[i];
    var s = _spinnerOf[i];
    if (!contact.Touching) {
      wheel.BendLong = wheel.BendSide = 0f;
      return;
    }

    var normal = contact.Normal;
    var arm = contact.Point - body.Center;
    var velocity = body.Velocity + body.Spin.Cross(arm) - contact.GroundVelocity;
    var closing = -velocity.Dot(normal);

    // Suspension.
    contact.Compression += closing * h;
    var x = contact.Compression;
    if (x <= 0f) {
      wheel.BendLong = wheel.BendSide = 0f;
      return;
    }
    var press = (spec.Spring * x) + ((closing > 0f ? spec.Bump : spec.Rebound) * closing);
    if (x > spec.Travel) {
      press += (x - spec.Travel) * spec.Spring * 8f;
    }
    if (spec.Partner >= 0) {
      var other = Contacts[spec.Partner].Touching ? Math.Clamp(Contacts[spec.Partner].Compression, 0f, spec.Travel) : 0f;
      press += (MathF.Min(x, spec.Travel) - other) * spec.AntiRoll;
    }
    var load = MathF.Max(0f, press) * MathF.Max(0f, normal.Dot(up));

    // Tire.
    var forward = _forward[i];
    var side = _across[i];
    var surface = contact.Surface;
    var belt = _speed[s] * _radius[s];
    var slipLong = belt - velocity.Dot(forward);
    var slipSide = -velocity.Dot(side);
    _ground[s] += belt - slipLong;
    _best[s] += spec.PeakSlip * surface.Softness;
    _touching[s]++;

    var relative = load / spec.RestLoad;
    var peak = spec.PeakSlip * surface.Softness * spec.Relaxation;
    var grip = spec.Grip * surface.GripFor(spec.Tread) * Math.Clamp(1.1f - (0.1f * relative), 0.7f, 1.1f);
    if (_sunk[i] > 0f) { grip *= 0.6f; }
    var decay = 1f / (1f + (MathF.Abs(belt) * h / spec.Relaxation));
    var bendLong = (wheel.BendLong + (slipLong * h)) * decay;
    var bendSide = (wheel.BendSide + (slipSide * h)) * decay;
    var bend = MathF.Sqrt((bendLong * bendLong) + (bendSide * bendSide));
    var sliding = bend > peak;
    if (sliding) {
      bendLong *= peak / bend;
      bendSide *= peak / bend;
      bend = peak;
    }

    var slipSpeed = MathF.Sqrt((slipLong * slipLong) + (slipSide * slipSide));
    var excess = MathF.Max(0f, slipSpeed - (MathF.Abs(belt) * spec.PeakSlip * surface.Softness));
    grip *= surface.Slide + ((1f - surface.Slide) / (1f + (excess * 0.4f)));

    // Rises with a slope of 1.5 and is flat at the peak.
    var most = grip * load;
    var share = bend / peak;
    var pull = most * (1.5f - (0.5f * share * share)) / peak;
    var damping = 0.5f * MathF.Sqrt(1.5f * spec.Grip * spec.RestLoad / peak * spec.RestLoad / 9.8f) * MathF.Min(1f, relative);
    var along = (pull * bendLong) + (damping * (bendLong - wheel.BendLong) / h);
    var across = ((pull * bendSide) + (damping * (bendSide - wheel.BendSide) / h)) * spec.SideGrip;
    var total = MathF.Sqrt((along * along) + (across * across));
    if (total > most) {
      along *= most / total;
      across *= most / total;
      sliding = true;
    }
    wheel.BendLong = bendLong;
    wheel.BendSide = bendSide;

    // How strongly the push depends on the wheel's speed, to solve the light wheel implicitly.
    _dLong[i] = sliding ? 0f : ((pull * h) + damping) * decay;
    _tireTorque[s] += along * _radius[s];
    _stiffness[s] += _dLong[i] * _radius[s] * _radius[s];
    report.Load = load;

    var push = (normal * load) + (forward * along) + (side * across);
    force += push;
    torque += arm.Cross(push);

    // Rolling resistance works as a small brake.
    _force[i] = (surface.Rolling + (_sunk[i] == 0f ? 0f : spec.Track >= 0 ? BareDrag : 0.07f)) * load * _radius[s];

    report.Touching = true;
    report.SlipSpeed = sliding ? slipSpeed : 0f;
    report.Force = new Vector2(along, across);
    report.Impulse += push * h;
  }

  /// <summary>Anti-lock: how much of the brake stays on, by how far the wheel already lags behind the ground.</summary>
  private float Release(int s) {
    if (!Spec.AntiLock || _touching[s] == 0) { return 1f; }
    var ground = MathF.Abs(_ground[s] / _touching[s]);
    if (ground < 1.5f) { return 1f; }
    var slip = (ground - MathF.Abs(_speed[s] * _radius[s])) / ground;
    return Math.Clamp(2f - (slip * _touching[s] / _best[s]), 0f, 1f);
  }

  private void TurnSpinners(float brake, bool handbrake, float h) {
    for (var s = 0; s < _speed.Length; s++) {
      _hold[s] = _speed[s];
      if (_skids[s]) {
        _speed[s] = 0f;
        continue;
      }
      var resistance = MathF.Max(brake * _brakeTorque[s] * Release(s), handbrake ? _handbrakeTorque[s] : 0f);
      if (_drives[s] && !_driven[s]) { resistance = 0f; }
      for (var i = 0; i < Wheels.Length; i++) {
        if (_spinnerOf[i] == s && Contacts[i].Touching) { resistance += _force[i]; }
      }
      var effective = _inertia[s] + (h * _stiffness[s]);
      var free = _speed[s] + (h * (_torque[s] - _tireTorque[s]) / effective);
      _speed[s] = Mathf.MoveToward(free, 0f, resistance * h / effective);
    }
  }
}

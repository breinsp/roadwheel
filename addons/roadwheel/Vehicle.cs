#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// A drivable vehicle: a <see cref="RigidBody3D"/> that <see cref="VehicleSim"/> pushes around.
/// Make one with <see cref="Create"/>, add it to the scene and set <see cref="Input"/>.
/// </summary>
public partial class Vehicle : RigidBody3D {
  /// <summary>Seconds of standing still, without input, until a vehicle costs nothing.</summary>
  private const float RestAfter = 1f;
  /// <summary>Longer than its landing gear needs to fold, s.</summary>
  private const float SettlesAfter = 3f;

  private RayCast3D[][] _rays = [];
  private Rid[] _groundIds = [];
  private Surface[] _surfaces = [];
  private RigidBody3D?[] _movingGround = [];
  private VehicleModel? _model;
  private RayCast3D? _altimeter;
  private float _still;
  private bool _displayOnly;
  private readonly List<(int Turret, CollisionShape3D Shape)> _turretShapes = [];
  private VehiclePose? _shown;
  // What everything was moved to last, and for how long nothing has had to be moved since.
  private VehiclePose? _moved;
  private float _settled;
  private bool _ran;
  private bool _lights;

  public VehicleSpec Spec { get; private set; } = null!;
  public VehicleSim Sim { get; private set; } = null!;
  public Crew Crew { get; private set; } = null!;
  public TurretSim[] Turrets { get; private set; } = [];
  /// <summary>Direction in the world that each turret turns to; null holds still.</summary>
  public Vector3?[] Aims { get; private set; } = [];
  public VehicleModel? Model => _model;

  /// <summary>What the driver does. It stays until it is set again.</summary>
  public VehicleInput Input { get; set; } = VehicleInput.Parked;

  /// <summary>
  /// Whether its lights are on. Like the damage it is not part of a pose: whoever simulates it has to tell the others.
  /// </summary>
  public bool Lights {
    get => _lights;
    set {
      if (value == _lights) { return; }
      _lights = value;
      _model?.ShowLights();
    }
  }

  /// <summary>Whether it was built with any.</summary>
  public bool HasLights => VehicleLights.Has(Spec);

  /// <summary>
  /// Overrides the surface of the ground by place, for a terrain that is one body of many
  /// materials. Return null for the collider's own surface.
  /// </summary>
  public Func<Vector3, Surface?>? SurfaceAt { get; set; }

  /// <summary>
  /// Has the last word on every shot of a loaded gun: turret, and who aims it (0 for nobody). Null
  /// allows all of them.
  /// </summary>
  public Func<int, long, bool>? AllowFire { get; set; }

  /// <summary>
  /// Shows a vehicle that is simulated somewhere else: it follows <see cref="Timeline"/>, pushes others
  /// aside but is not pushed, and costs little. It can be changed at any time, for example when
  /// the player takes the wheel.
  /// </summary>
  public bool DisplayOnly {
    get => _displayOnly;
    set {
      if (value == _displayOnly) { return; }
      if (value) { ReadPose(_shown ??= new VehiclePose(Spec)); }
      _displayOnly = value;
      FreezeMode = FreezeModeEnum.Kinematic;
      Freeze = value;
      Unsettle();
      WakeEffects();
      SetProcess(value);
      if (value) {
        Timeline.Clear();
        return;
      }
      Sleeping = false;
      _still = 0f;
      LinearVelocity = _shown!.Velocity;
      AngularVelocity = _shown.Spin;
    }
  }

  /// <summary>Where the poses for <see cref="DisplayOnly"/> go.</summary>
  public PoseTimeline Timeline { get; private set; } = null!;

  /// <summary>When the engine is on, for its sound and exhaust. By default while somebody is at the wheel.</summary>
  public Func<bool>? Running { get; set; }

  /// <summary>Whether the engine is on. A broken one never is.</summary>
  public bool EngineRuns => !Damage.Engine && (Running?.Invoke() ?? Crew.Driver != Crew.Nobody);

  /// <summary>Engine, wheels and tracks to be heard; null if made without.</summary>
  public VehicleSound? Sound { get; internal set; }

  /// <summary>A gun fired: turret, and the end of its barrel with -Z along the shot.</summary>
  public event Action<int, Transform3D>? Fired;

  public Vector3 Forward => -GlobalBasis.Z;
  /// <summary>m/s, also of a vehicle that is only shown.</summary>
  public Vector3 Velocity => _displayOnly ? _shown!.Velocity : LinearVelocity;
  /// <summary>m/s, negative backward.</summary>
  public float Speed => Velocity.Dot(Forward);
  /// <summary>Parked and asleep in the physics engine.</summary>
  public bool IsResting => Sleeping;
  /// <summary>Nothing of it moves, simulated or only shown, so there is nothing to bring up to date. Its engine may run.</summary>
  public bool IsSettled => _displayOnly ? _settled >= SettlesAfter : Sleeping;

  /// <param name="visuals">False on a dedicated server: no meshes are made.</param>
  /// <param name="effects">Exhaust, dust and smoke; only with visuals.</param>
  /// <param name="sound">Engine, wheels and tracks; only with visuals.</param>
  public static Vehicle Create(VehicleSpec spec, bool visuals = true, bool effects = true, bool sound = true) {
    var vehicle = new Vehicle { Name = "Vehicle" };
    vehicle.Setup(spec, visuals, effects, sound);
    return vehicle;
  }

  private void Setup(VehicleSpec spec, bool visuals, bool effects, bool sound) {
    Spec = spec;
    Sim = new VehicleSim(spec);
    Crew = new Crew(spec.Seats);
    Crew.Changed += OnCrewChanged;
    Timeline = new PoseTimeline(spec, Engine.PhysicsTicksPerSecond);
    Turrets = new TurretSim[spec.Turrets.Count];
    Aims = new Vector3?[spec.Turrets.Count];
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i] = new TurretSim(spec.Turrets[i]);
    }

    Mass = spec.Mass;
    CenterOfMassMode = CenterOfMassModeEnum.Custom;
    CenterOfMass = spec.CenterOfMass;
    Inertia = spec.Inertia;
    LinearDampMode = DampMode.Replace;
    LinearDamp = 0f;
    AngularDampMode = DampMode.Replace;
    AngularDamp = 0.05f;
    // Metal on ground slides; the grip is in the tires.
    PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.45f };

    foreach (var part in spec.Parts) {
      if (part.Solid) { AddShape(part, Vector3.Zero); }
    }
    for (var number = 0; number < spec.Turrets.Count; number++) {
      var turret = spec.Turrets[number];
      foreach (var part in turret.Parts) {
        if (part.Solid) { _turretShapes.Add((number, AddShape(part, TurretFrame(number).Origin))); }
      }
    }

    var count = spec.Wheels.Count;
    _rays = new RayCast3D[count][];
    _groundIds = new Rid[count];
    _surfaces = new Surface[count];
    _movingGround = new RigidBody3D?[count];
    Array.Fill(_surfaces, Surface.Asphalt);
    for (var i = 0; i < count; i++) {
      _rays[i] = MakeRays(spec.Wheels[i]);
    }
    if (spec.Flies) {
      // From inside, high enough to be above the ground when it lies on its belly.
      _altimeter = new RayCast3D { Enabled = false, Position = Vector3.Up * (Spec.Wings is null ? 1f : 2f), TargetPosition = Vector3.Down * 60f, CollisionMask = CollisionMask };
      AddChild(_altimeter);
    }
    if (visuals) {
      _model = VehicleModel.Create(this, effects);
      AddChild(_model);
      if (sound) { AddChild(Sound = VehicleSound.Create(this)); }
    }
  }

  private CollisionShape3D AddShape(PartSpec part, Vector3 offset) {
    using var shape = new ConvexPolygonShape3D { Points = MeshKit.Corners(part) };
    var node = new CollisionShape3D { Shape = shape, Position = offset };
    AddChild(node);
    return node;
  }

  private RayCast3D[] MakeRays(WheelSpec wheel) {
    var rays = new RayCast3D[Math.Max(1, wheel.Rays)];
    for (var r = 0; r < rays.Length; r++) {
      rays[r] = new RayCast3D {
        // Updated by hand, right when the simulation needs it.
        Enabled = false,
        Position = wheel.Mount + new Vector3(0f, wheel.Travel + (wheel.Radius * 0.5f), RayOffset(wheel, r, rays.Length)),
        TargetPosition = Vector3.Down * (wheel.Travel + (wheel.Radius * 1.5f)),
        CollisionMask = CollisionMask,
      };
      AddChild(rays[r]);
    }
    return rays;
  }

  private static float RayOffset(WheelSpec wheel, int ray, int count) =>
    count == 1 ? 0f : wheel.Radius * ((1.5f * ray / (count - 1)) - 0.75f);

  /// <summary>Which layers the wheels roll on. Separate from what the hull collides with.</summary>
  public void SetGroundMask(uint mask) {
    foreach (var rays in _rays) {
      foreach (var ray in rays) {
        ray.CollisionMask = mask;
      }
    }
    if (_altimeter is { } altimeter) { altimeter.CollisionMask = mask; }
  }

  // Only needed while it is shown and not simulated.
  public override void _Ready() => SetProcess(_displayOnly);

  public override void _PhysicsProcess(double delta) {
    if (!_displayOnly) { Simulate((float)delta); }
    else if (IsPhysicsInterpolatedAndEnabled()) { Follow(delta); }
    else if (!IsProcessing()) { SetProcess(true); }
  }

  public override void _Process(double delta) {
    // With physics interpolation the engine smooths between ticks; without, every frame is its own.
    if (!_displayOnly || IsPhysicsInterpolatedAndEnabled()) { SetProcess(false); }
    else { Follow(delta); }
  }

  private void Follow(double delta) {
    var pose = _shown!;
    var from = pose.Position;
    foreach (var turret in Turrets) { turret.Reload = MathF.Max(0f, turret.Reload - (float)delta); }
    if (!Timeline.Advance(delta, pose)) { return; }
    // Most vehicles are parked. Somebody else may have moved it, too.
    var stands = _moved is { } moved && pose.StandsLike(moved) && GlobalPosition.DistanceSquaredTo(moved.Position) < 1e-4f && TurretsAre(pose);
    if (stands) { _settled += (float)delta; }
    else { Unsettle(); }
    if (IsSettled) {
      if (EngineRuns != _ran) {
        _ran = !_ran;
        WakeEffects();
      }
      return;
    }
    (_moved ??= new VehiclePose(Spec)).CopyFrom(pose);
    GlobalTransform = pose.Transform;
    var far = 2f + (2f * pose.Velocity.Length() * (float)delta);
    if (from.DistanceSquaredTo(pose.Position) > far * far) {
      ResetPhysicsInterpolation();
      _model?.Moved();
    }
    Sim.Show(pose);
    for (var i = 0; i < Turrets.Length; i++) {
      (Turrets[i].Yaw, Turrets[i].Pitch) = (pose.Turrets[i].X, pose.Turrets[i].Y);
    }
    _model?.Refresh((float)delta);
  }

  private void Unsettle() {
    if (_settled >= SettlesAfter) { WakeEffects(); }
    _settled = 0f;
  }

  // Smoke and sound switch themselves off while there is none.
  private void WakeEffects() {
    Sound?.SetProcess(true);
    _model?.Effects?.SetProcess(true);
  }

  private bool TurretsAre(VehiclePose pose) {
    for (var i = 0; i < Turrets.Length; i++) {
      if (MathF.Abs(Turrets[i].Yaw - pose.Turrets[i].X) > 0.002f || MathF.Abs(Turrets[i].Pitch - pose.Turrets[i].Y) > 0.002f) { return false; }
    }
    return true;
  }

  /// <summary>The controls that bring the nose of something with wings to a direction. See <see cref="VehicleSim.Toward"/>.</summary>
  public VehicleInput Toward(Vector3 way, float drive = 0f) {
    var body = new BodyState { Center = GlobalTransform * Spec.CenterOfMass, Rotation = GlobalBasis.Orthonormalized(), Velocity = LinearVelocity, Spin = AngularVelocity };
    return Sim.Toward(body, way, drive);
  }

  // One that somebody fires with their other trigger, and that turns by itself, goes where they aim.
  private Vector3? AimOf(int turret) => Spec.Turrets[turret].SecondOf is >= 0 and var first ? Aims[first] : Aims[turret];

  // From that speed on it could be through a wall within a tick, m/s.
  private const float Sweeps = 40f;
  private bool _sweeps;

  // Swept, a body stops at whatever is in its way, also at what its collision mask leaves out: at somebody who walks, for as long as they stand there.
  // So only what is too fast to do without is swept.
  private void Sweep(Vector3 velocity) {
    var sweeps = velocity.LengthSquared() > Sweeps * Sweeps;
    if (sweeps != _sweeps) { ContinuousCd = _sweeps = sweeps; }
  }

  private void Simulate(float dt) {
    var spec = Spec.Turrets;
    for (var i = 0; i < Turrets.Length; i++) {
      var on = spec[i].On;
      Turrets[i].Step(
        AimOf(i) is not { } aim || spec[i].Coaxial || spec[i].Fixed ? null
        : on < 0 ? GlobalBasis.Transposed() * aim : (GlobalBasis * TurretFrame(on).Basis).Transposed() * aim, dt);
    }
    if (Sleeping) {
      if (Input.IsIdle && !Turning) {
        if (Turrets.Length > 0) { _model?.Refresh(0f); }
        return;
      }
      Sleeping = false;
    }

    // Every question to the engine costs, so ask once.
    var at = GlobalTransform;
    var toLocal = at.AffineInverse();
    for (var i = 0; i < _rays.Length; i++) {
      Sim.Contacts[i] = Feel(i, at.Basis.Y, toLocal);
    }
    var body = new BodyState {
      Center = at * Spec.CenterOfMass,
      Rotation = at.Basis.Orthonormalized(),
      Velocity = LinearVelocity,
      Spin = AngularVelocity,
    };
    Sweep(body.Velocity);
    if (_altimeter is { } altimeter) {
      Sim.Powered = EngineRuns;
      altimeter.TargetPosition = altimeter.Basis.Inverse() * (at.Basis.Transposed() * (Vector3.Down * 60f));
      altimeter.ForceRaycastUpdate();
      Sim.Height = altimeter.IsColliding() ? at.Origin.Y + at.Basis.Y.Y - altimeter.GetCollisionPoint().Y - 1f : 60f;
    }
    var linear = Sim.Step(ref body, Input, GetGravity(), dt, out var angular);
    ApplyCentralImpulse(linear);
    ApplyTorqueImpulse(angular);
    for (var i = 0; i < _movingGround.Length; i++) {
      // Whatever carries the wheel is pushed back.
      if (Sim.Contacts[i].Touching && _movingGround[i] is { } ground && IsInstanceValid(ground)) {
        ground.ApplyImpulse(-Sim.Reports[i].Impulse, Sim.Contacts[i].Point - ground.GlobalPosition);
      }
    }
    Rest(dt);
    _model?.Refresh(dt);
  }

  /// <summary>Whether the engine of something that flies turns, or is about to.</summary>
  private bool Turning => Spec.Flies && (EngineRuns || Sim.Drive.RotorSpeed > 0f);

  private void Rest(float dt) {
    var still = Input.IsIdle && !Turning && LinearVelocity.LengthSquared() < 0.0025f && AngularVelocity.LengthSquared() < 0.0025f;
    foreach (var ground in _movingGround) {
      still &= ground is null;
    }
    _still = still ? _still + dt : 0f;
    if (_still < RestAfter) { return; }
    _still = 0f;
    Sleeping = true;
  }

  private WheelContact Feel(int index, Vector3 up, in Transform3D toLocal) {
    var wheel = Spec.Wheels[index];
    var best = new WheelContact { Surface = _surfaces[index], Normal = Vector3.Up };
    RayCast3D? hit = null;
    var rays = _rays[index];
    for (var r = 0; r < rays.Length; r++) {
      var ray = rays[r];
      ray.ForceRaycastUpdate();
      if (!ray.IsColliding()) { continue; }
      var point = ray.GetCollisionPoint();
      var across = RayOffset(wheel, r, rays.Length);
      var lowest = wheel.Mount.Y - MathF.Sqrt(MathF.Max(0f, (wheel.Radius * wheel.Radius) - (across * across)));
      var compression = (toLocal * point).Y - lowest;
      if (compression <= 0f || compression <= best.Compression) { continue; }
      var normal = ray.GetCollisionNormal();
      if (normal.Dot(up) < 0.2f) { continue; }
      best.Touching = true;
      best.Compression = compression;
      best.Point = point;
      best.Normal = normal;
      hit = ray;
    }
    if (hit is null) {
      _movingGround[index] = null;
      _groundIds[index] = default;
      return best;
    }

    // Asking for the collider itself makes garbage, so only when it is another one.
    var id = hit.GetColliderRid();
    if (id != _groundIds[index]) {
      _groundIds[index] = id;
      var collider = hit.GetCollider();
      _surfaces[index] = Surface.Of(collider);
      _movingGround[index] = collider as RigidBody3D;
    }
    best.Surface = SurfaceAt?.Invoke(best.Point) ?? _surfaces[index];
    if (_movingGround[index] is { } ground) {
      var arm = best.Point - (ground.GlobalTransform * ground.CenterOfMass);
      best.GroundVelocity = ground.LinearVelocity + ground.AngularVelocity.Cross(arm);
    }
    return best;
  }

  /// <summary>
  /// What a wheel stands on and where, for effects; null in the air. A vehicle that is only shown
  /// looks for it, which costs a ray.
  /// </summary>
  internal (Surface Surface, Vector3 Point)? GroundUnder(int wheel) {
    if (!_displayOnly) {
      return Sim.Contacts[wheel].Touching ? (Sim.Contacts[wheel].Surface, Sim.Contacts[wheel].Point) : null;
    }
    var found = Feel(wheel, GlobalBasis.Y, GlobalTransform.AffineInverse());
    return found.Touching ? (found.Surface, found.Point) : null;
  }

  /// <summary>
  /// The ground a rotor blows at, however far below, and how far the wheels are above it. Looks for it anew
  /// each time.
  /// </summary>
  internal (Surface Surface, Vector3 Point, float Height)? GroundBelow() {
    if (_altimeter is not { } altimeter) { return null; }
    var at = GlobalTransform;
    altimeter.TargetPosition = at.Basis.Transposed() * (Vector3.Down * 60f);
    altimeter.ForceRaycastUpdate();
    if (!altimeter.IsColliding()) { return null; }
    var point = altimeter.GetCollisionPoint();
    var surface = SurfaceAt?.Invoke(point) ?? Surface.Of(altimeter.GetCollider());
    return (surface, point, at.Origin.Y - point.Y);
  }

  private void OnCrewChanged(long occupant, int before, int after) {
    if (before >= 0) {
      var seat = Spec.Seats[before];
      if (seat.Role == SeatRole.Driver) { Input = VehicleInput.Parked; }
      if (seat.Aims) { Aims[seat.Turret] = null; }
    }
  }

  /// <summary>Where the eyes in a seat are, in the world, turned with the turret if it is in one.</summary>
  public Transform3D SeatTransform(int seat) {
    var spec = Spec.Seats[seat];
    var local = spec.Turret >= 0 && !spec.OnHull
      ? TurretFrame(spec.Turret)
      : Transform3D.Identity;
    var body = IsInsideTree() ? GetGlobalTransformInterpolated() : Transform;
    return body * local * new Transform3D(Basis.Identity, spec.Eye);
  }

  /// <summary>A turret as it is turned, in the vehicle's space.</summary>
  private Transform3D TurretFrame(int turret) {
    var spec = Spec.Turrets[turret];
    var own = new Transform3D(new Basis(Vector3.Up, Turrets[turret].Yaw), spec.Pivot);
    return spec.On < 0 ? own : (spec.Coaxial ? GunFrame(spec.On) : TurretFrame(spec.On)) * own;
  }

  private Transform3D GunFrame(int turret) =>
    TurretFrame(turret) * new Transform3D(new Basis(Vector3.Right, Turrets[turret].Pitch), Spec.Turrets[turret].Trunnion);

  /// <summary>Where a gun tilts, in the world, -Z along its barrel: what a target has to be seen from to aim at it.</summary>
  public Transform3D GunTransform(int turret) => GlobalTransform * GunFrame(turret);

  /// <summary>End of a barrel in the world, -Z along the shot.</summary>
  public Transform3D MuzzleTransform(int turret) =>
    GlobalTransform * GunFrame(turret) * new Transform3D(Basis.Identity, new Vector3(Spec.Turrets[turret].Apart * (Turrets[turret].Left ? -0.5f : 0.5f), 0f, -Spec.Turrets[turret].BarrelLength));

  /// <summary>What whoever aims a turret fires with their other trigger, such as the barrel beside its gun; or -1.</summary>
  /// <param name="other">Which of them, if there are several: 0 for the first.</param>
  public int BesideGun(int turret, int other = 0) {
    for (var i = 0; i < Spec.Turrets.Count; i++) {
      if (Spec.Turrets[i].SecondOf == turret && other-- == 0) { return i; }
    }
    return -1;
  }

  /// <summary>A gunner's tick: aims, and fires what a trigger is pulled for and may. True if anything went off.</summary>
  public bool Operate(int turret, GunInput input) {
    Aims[turret] = input.Aim;
    var fired = input.Fire && TryFire(turret);
    return (input.Second && BesideGun(turret, input.Other) is >= 0 and var beside && TryFire(beside)) || fired;
  }

  /// <summary>Whoever aims a turret, or the gun it is the second of; <see cref="Crew.Nobody"/> if nobody does.</summary>
  public long GunnerOf(int turret) {
    if (Spec.Turrets[turret].SecondOf is >= 0 and var first) { turret = first; }
    for (var seat = 0; seat < Spec.Seats.Count; seat++) {
      if (Spec.Seats[seat].Aims && Spec.Seats[seat].Turret == turret) { return Crew[seat]; }
    }
    return Crew.Nobody;
  }

  /// <summary>
  /// Fires if the gun is loaded and <see cref="AllowFire"/> agrees: raises <see cref="Fired"/> and rocks
  /// the vehicle. A vehicle that is only shown does not fire by itself; see <see cref="Fire"/>.
  /// </summary>
  public bool TryFire(int turret) {
    if (_displayOnly || Turrets[turret].Reload > 0f || Turrets[turret].Silent || AllowFire?.Invoke(turret, GunnerOf(turret)) == false) { return false; }
    Fire(turret);
    return true;
  }

  /// <summary>Fires without asking anybody, for a shot that was decided elsewhere.</summary>
  public void Fire(int turret) {
    Turrets[turret].Reload = Spec.Turrets[turret].ReloadTime;
    var muzzle = MuzzleTransform(turret);
    Turrets[turret].Left = !Turrets[turret].Left;
    if (_displayOnly) {
      Fired?.Invoke(turret, muzzle);
      return;
    }
    Sleeping = false;
    _still = 0f;
    ApplyImpulse(muzzle.Basis.Z * Spec.Turrets[turret].Recoil, GunTransform(turret).Origin - GlobalPosition);
    Fired?.Invoke(turret, muzzle);
  }

  /// <summary>Puts the vehicle back on its wheels where it lies: also one that has landed without.</summary>
  public void Righten() {
    var heading = MathF.Atan2(GlobalBasis.Z.X, GlobalBasis.Z.Z);
    Place(new Transform3D(new Basis(Vector3.Up, heading), GlobalPosition + (Vector3.Up * (1.2f - (Sim.WheelsOut ? 0f : MathF.Min(0f, Sim.Height))))));
  }

  /// <summary>Moves the vehicle somewhere else, standing still.</summary>
  public void Place(Transform3D at) {
    GlobalTransform = at;
    LinearVelocity = AngularVelocity = Vector3.Zero;
    Sim.Reset();
    Sleeping = false;
    _still = 0f;
    Unsettle();
    if (_displayOnly) { ReadPose(_shown!); }
    if (IsInsideTree()) { ResetPhysicsInterpolation(); }
    _model?.Moved();
  }

  /// <summary>Everything, to go on from here later or elsewhere.</summary>
  public VehicleSnapshot Capture() {
    var turrets = new Vector3[Turrets.Length];
    for (var i = 0; i < turrets.Length; i++) {
      turrets[i] = new Vector3(Turrets[i].Yaw, Turrets[i].Pitch, Turrets[i].Reload);
    }
    return new VehicleSnapshot(GlobalTransform, Velocity, _displayOnly ? _shown!.Spin : AngularVelocity, Input, Sim.Drive,
      (WheelState[])Sim.Wheels.Clone(), (float[])Sim.TrackSpeeds.Clone(), turrets, (Vector3?[])Aims.Clone(), Crew.Capture()) { Damage = Damage };
  }

  /// <summary>What is broken; see <see cref="Break"/>.</summary>
  public VehicleDamage Damage => Sim.Damage;

  /// <summary>Raised after something broke or was mended.</summary>
  public event Action<VehicleDamage>? Broken;

  /// <summary>
  /// Breaks what is broken in <paramref name="damage"/> and mends everything else. Also for a vehicle that
  /// is only shown.
  /// </summary>
  /// <param name="sudden">It happens now, so parts fly off. False for someone who joins later.</param>
  public void Break(VehicleDamage damage, bool sudden = true) {
    for (var i = 0; i < Turrets.Length; i++) {
      // What a turret carries goes with it.
      if (Spec.Turrets[i].On is >= 0 and var on && (damage.Lost & (1 << on)) != 0) { damage = damage with { Lost = (byte)(damage.Lost | (1 << i)) }; }
    }
    var before = Sim.Damage;
    if (damage == before) { return; }
    Sim.Damage = damage;
    Unsettle();
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i].Stuck = damage.Has(VehiclePart.Turret, i);
      Turrets[i].Silent = damage.Has(VehiclePart.Gun, i);
      Turrets[i].Drops = damage.Wreck;
    }
    foreach (var (turret, shape) in _turretShapes) {
      shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, (damage.Lost & (1 << turret)) != 0);
    }
    if (!_displayOnly) {
      // It may sag, or roll away.
      Sleeping = false;
      _still = 0f;
    }
    _model?.Show(before, damage, sudden);
    Broken?.Invoke(damage);
  }

  /// <summary>Goes on from a captured state, seats included.</summary>
  /// <exception cref="ArgumentException">It is the state of another kind of vehicle.</exception>
  public void Restore(VehicleSnapshot snapshot) {
    if (snapshot.Wheels.Length != Sim.Wheels.Length || snapshot.TrackSpeeds.Length != Sim.TrackSpeeds.Length
      || snapshot.Turrets.Length != Turrets.Length || snapshot.Seats.Length != Crew.Count) {
      throw new ArgumentException($"This is not the state of a {Spec.Name}.");
    }
    DisplayOnly = false;
    Break(snapshot.Damage, sudden: false);
    Sleeping = false;
    _still = 0f;
    if (IsInsideTree()) {
      var far = GlobalPosition.DistanceSquaredTo(snapshot.Transform.Origin) > 4f;
      GlobalTransform = snapshot.Transform;
      if (far) { ResetPhysicsInterpolation(); }
    }
    else { Transform = snapshot.Transform; }
    LinearVelocity = snapshot.Velocity;
    AngularVelocity = snapshot.Spin;
    Sim.Drive = snapshot.Drive;
    snapshot.Wheels.CopyTo(Sim.Wheels, 0);
    snapshot.TrackSpeeds.CopyTo(Sim.TrackSpeeds, 0);
    // People first: someone who leaves the wheel or the gun lets go of it.
    Crew.Apply(snapshot.Seats);
    Input = snapshot.Input;
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i].Yaw = snapshot.Turrets[i].X;
      Turrets[i].Pitch = snapshot.Turrets[i].Y;
      Turrets[i].Reload = snapshot.Turrets[i].Z;
      Aims[i] = snapshot.Aims[i];
    }
  }

  /// <summary>Writes what one sees now into a pose that can be used again and again.</summary>
  public void ReadPose(VehiclePose pose) {
    var at = IsInsideTree() ? GlobalTransform : Transform;
    pose.Position = at.Origin;
    pose.Rotation = at.Basis.GetRotationQuaternion();
    // Of a vehicle that is only shown, the body itself knows no speed.
    pose.Velocity = _displayOnly && _shown is { } shown ? shown.Velocity : LinearVelocity;
    pose.Spin = _displayOnly && _shown is { } same ? same.Spin : AngularVelocity;
    Sim.ReadInto(pose);
    for (var i = 0; i < Turrets.Length; i++) {
      pose.Turrets[i] = new Vector2(Turrets[i].Yaw, Turrets[i].Pitch);
    }
  }

  /// <summary>Turrets that nobody aims here are where they are elsewhere.</summary>
  internal void TakeTurrets(VehiclePose pose) {
    for (var i = 0; i < Turrets.Length; i++) {
      if (AimOf(i) is null) { (Turrets[i].Yaw, Turrets[i].Pitch) = (pose.Turrets[i].X, pose.Turrets[i].Y); }
    }
  }

  /// <summary>See <see cref="Prediction"/>.</summary>
  internal void Correct(Prediction.Deviation error, float later) {
    if (_displayOnly) { return; }
    var from = GlobalPosition;
    var (position, rotation, velocity, spin) = (from, GlobalBasis.GetRotationQuaternion(), LinearVelocity, AngularVelocity);
    error.Remove(later, ref position, ref rotation, ref velocity, ref spin);
    GlobalTransform = new Transform3D(new Basis(rotation), position);
    LinearVelocity = velocity;
    AngularVelocity = spin;
    if (from.DistanceSquaredTo(position) > 4f) { ResetPhysicsInterpolation(); }
  }
}

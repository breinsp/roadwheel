#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// A drivable vehicle: a <see cref="RigidBody3D"/> that <see cref="VehicleSim"/> pushes around.
/// Make one with <see cref="Create"/>, add it to the scene and set <see cref="Input"/>.
/// </summary>
public partial class Vehicle : RigidBody3D {
  /// <summary>Seconds of standing still, without input, until a vehicle costs nothing.</summary>
  private const float RestAfter = 1f;

  private RayCast3D[][] _rays = [];
  private Rid[] _groundIds = [];
  private Surface[] _surfaces = [];
  private RigidBody3D?[] _movingGround = [];
  private VehicleModel? _model;
  private float _still;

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
  /// Overrides the surface of the ground by place, for a terrain that is one body of many
  /// materials. Return null for the collider's own surface.
  /// </summary>
  public Func<Vector3, Surface?>? SurfaceAt { get; set; }

  /// <summary>A gun fired: turret, and the end of its barrel with -Z along the shot.</summary>
  public event Action<int, Transform3D>? Fired;

  public Vector3 Forward => -GlobalBasis.Z;
  /// <summary>m/s, negative backward.</summary>
  public float Speed => LinearVelocity.Dot(Forward);
  /// <summary>Parked and asleep in the physics engine.</summary>
  public bool IsResting => Sleeping;

  /// <param name="visuals">False on a dedicated server: no meshes are made.</param>
  public static Vehicle Create(VehicleSpec spec, bool visuals = true) {
    var vehicle = new Vehicle { Name = "Vehicle" };
    vehicle.Setup(spec, visuals);
    return vehicle;
  }

  private void Setup(VehicleSpec spec, bool visuals) {
    Spec = spec;
    Sim = new VehicleSim(spec);
    Crew = new Crew(spec.Seats);
    Crew.Changed += OnCrewChanged;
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
    ContinuousCd = true;
    // Metal on ground slides; the grip is in the tires.
    PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.45f };

    foreach (var part in spec.Parts) {
      if (part.Solid) { AddShape(part, Vector3.Zero); }
    }
    foreach (var turret in spec.Turrets) {
      foreach (var part in turret.Parts) {
        if (part.Solid) { AddShape(part, turret.Pivot); }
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
    if (visuals) {
      _model = VehicleModel.Create(this);
      AddChild(_model);
    }
  }

  private void AddShape(PartSpec part, Vector3 offset) {
    using var shape = new ConvexPolygonShape3D { Points = MeshKit.Corners(part) };
    AddChild(new CollisionShape3D { Shape = shape, Position = offset });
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
  }

  public override void _PhysicsProcess(double delta) => Simulate((float)delta);

  private void Simulate(float dt) {
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i].Step(Aims[i] is { } aim ? GlobalBasis.Transposed() * aim : null, dt);
    }
    if (Sleeping) {
      if (Input.IsIdle) {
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

  private void Rest(float dt) {
    var still = Input.IsIdle && LinearVelocity.LengthSquared() < 0.0025f && AngularVelocity.LengthSquared() < 0.0025f;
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
    var local = spec.Turret >= 0
      ? new Transform3D(new Basis(Vector3.Up, Turrets[spec.Turret].Yaw), Spec.Turrets[spec.Turret].Pivot)
      : Transform3D.Identity;
    var body = IsInsideTree() ? GetGlobalTransformInterpolated() : Transform;
    return body * local * new Transform3D(Basis.Identity, spec.Eye);
  }

  /// <summary>End of a barrel in the world, -Z along the shot.</summary>
  public Transform3D MuzzleTransform(int turret) {
    var sim = Turrets[turret];
    var basis = new Basis(Vector3.Up, sim.Yaw) * new Basis(Vector3.Right, sim.Pitch);
    return GlobalTransform * new Transform3D(basis, sim.Muzzle);
  }

  /// <summary>Fires if the gun is loaded: raises <see cref="Fired"/> and rocks the vehicle.</summary>
  public bool TryFire(int turret) {
    if (!Turrets[turret].TryFire()) { return false; }
    var muzzle = MuzzleTransform(turret);
    Sleeping = false;
    _still = 0f;
    var trunnion = GlobalTransform * (Spec.Turrets[turret].Pivot + Spec.Turrets[turret].Trunnion);
    ApplyImpulse(muzzle.Basis.Z * Spec.Turrets[turret].Recoil, trunnion - GlobalPosition);
    Fired?.Invoke(turret, muzzle);
    return true;
  }

  /// <summary>Puts the vehicle back on its wheels where it lies.</summary>
  public void Righten() {
    var heading = MathF.Atan2(GlobalBasis.Z.X, GlobalBasis.Z.Z);
    Place(new Transform3D(new Basis(Vector3.Up, heading), GlobalPosition + (Vector3.Up * 1.2f)));
  }

  /// <summary>Moves the vehicle somewhere else, standing still.</summary>
  public void Place(Transform3D at) {
    GlobalTransform = at;
    LinearVelocity = AngularVelocity = Vector3.Zero;
    Sim.Reset();
    Sleeping = false;
    _still = 0f;
    if (IsInsideTree()) { ResetPhysicsInterpolation(); }
  }

  public VehicleSnapshot Capture() {
    var turrets = new Vector3[Turrets.Length];
    for (var i = 0; i < turrets.Length; i++) {
      turrets[i] = new Vector3(Turrets[i].Yaw, Turrets[i].Pitch, Turrets[i].Reload);
    }
    return new VehicleSnapshot(GlobalTransform, LinearVelocity, AngularVelocity, Sim.Drive,
      (WheelState[])Sim.Wheels.Clone(), (float[])Sim.TrackSpeeds.Clone(), turrets);
  }

  public void Restore(VehicleSnapshot snapshot) {
    Sleeping = false;
    _still = 0f;
    GlobalTransform = snapshot.Transform;
    LinearVelocity = snapshot.Velocity;
    AngularVelocity = snapshot.Spin;
    Sim.Drive = snapshot.Drive;
    snapshot.Wheels.CopyTo(Sim.Wheels, 0);
    snapshot.TrackSpeeds.CopyTo(Sim.TrackSpeeds, 0);
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i].Yaw = snapshot.Turrets[i].X;
      Turrets[i].Pitch = snapshot.Turrets[i].Y;
      Turrets[i].Reload = snapshot.Turrets[i].Z;
    }
  }
}

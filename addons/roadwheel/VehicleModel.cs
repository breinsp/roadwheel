#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;

/// <summary>What one sees of a vehicle: hull, wheels, belts and turrets, built from its spec.</summary>
public partial class VehicleModel : Node3D {
  internal const float BeltThickness = 0.06f;
  /// <summary>Wear changes what one sees in this many steps.</summary>
  private const int Steps = 6;

  // Vehicles with the same parts share their meshes: one for each step of wear, and one burnt.
  private static readonly ConditionalWeakTable<IReadOnlyList<PartSpec>, Shapes> _shapes = [];
  private static Task _workshop = Task.CompletedTask;

  private Vehicle _vehicle = null!;
  private MeshInstance3D[] _wheels = [];
  private float[] _angles = [];
  private Belt[] _belts = [];
  private Node3D[] _turrets = [];
  private Node3D[] _guns = [];
  private MeshInstance3D _hull = null!;
  private MeshInstance3D[] _turretBodies = [];
  private MeshInstance3D?[] _gunBodies = [];
  private ArrayMesh[] _tires = [];
  private Wreckage? _wreckage;
  private Node3D? _rotor, _tailRotor;
  private MeshInstance3D? _sweep, _tailSweep;
  private float _turned;
  private MeshInstance3D? _gear;
  private MeshInstance3D[] _flames = [];
  private Surface[] _surfaces = [];
  private MeshInstance3D[] _surfaceBodies = [];
  /// <summary>How far the wheels are in, 0 to 1.</summary>
  private float _folded = -1f;

  private sealed class Belt {
    public required TrackBelt Path;
    public required MultiMesh Mesh;
    public required int[] RoadWheels;
    public required MultiMeshInstance3D Node;
    public required Node3D[] Ends;
    public required float[] Buffer;
    public float Offset;
    public float Angle;
  }

  /// <summary>Its lamps and what they light up; null without lamps.</summary>
  public VehicleLights? Lights { get; private set; }

  /// <summary>Exhaust, dust and smoke; null if made without.</summary>
  public VehicleEffects? Effects { get; private set; }

  public static VehicleModel Create(Vehicle vehicle, bool effects = true) {
    var model = new VehicleModel { Name = "Model", _vehicle = vehicle };
    model.Build(vehicle.Spec);
    if (effects) { model.AddChild(model.Effects = VehicleEffects.Create(vehicle)); }
    return model;
  }

  /// <summary>The node that turns with a turret, for a camera or an effect of your own.</summary>
  public Node3D Turret(int index) => _turrets[index];

  /// <summary>Hides the hull and turrets, for a camera inside.</summary>
  public void ShowHull(bool visible) => _hull.Visible = visible;

  private static int StepOf(VehicleDamage damage) => damage.Wreck ? Steps + 1 : (int)MathF.Ceiling(Math.Clamp(damage.Wear, 0f, 1f) * Steps);

  /// <summary>Whether a loose part is gone at a step of wear: always the same ones, some early and some late.</summary>
  internal static bool IsGone(PartSpec part, int index, int step) {
    if (!part.Loose || step == 0) { return false; }
    var luck = Mathf.PosMod(MathF.Sin((index * 12.9898f) + 4.1f) * 43758.547f, 1f);
    return step > Steps ? luck < 0.85f : step / (float)Steps > 0.25f + (luck * 0.9f);
  }

  private readonly record struct Kits(MeshKit Paint, MeshKit Glass, MeshKit Clear);

  /// <summary>
  /// The meshes for a list of parts. Working out a worn one takes long enough to be felt, so another thread does
  /// that ahead of the first hit, and only what is needed goes to the graphics card.
  /// </summary>
  private sealed class Shapes {
    private readonly ArrayMesh?[] _made = new ArrayMesh?[Steps + 2];
    private readonly Lazy<Kits>?[] _kits = new Lazy<Kits>?[Steps + 2];
    private bool _ahead;

    public Shapes(IReadOnlyList<PartSpec> parts) {
      for (var i = 0; i < _kits.Length; i++) {
        var step = i;
        _kits[i] = new Lazy<Kits>(() => WorkOut(parts, step));
      }
    }

    /// <summary>Not before one of them is in a world: all worn meshes of a vehicle take several MB.</summary>
    public void WorkAhead() {
      if (_ahead) { return; }
      _ahead = true;
      // One after the other, and the wreck first: a single hit can lead there.
      var ahead = (Lazy<Kits>?[])_kits.Clone();
      _workshop = _workshop.ContinueWith(before => {
        for (var i = ahead.Length - 1; i > 0; i--) { _ = ahead[i]?.Value; }
      }, TaskScheduler.Default);
    }

    public ArrayMesh this[int step] {
      get {
        if (_made[step] is { } mesh) { return mesh; }
        var (paint, glass, clear) = _kits[step]!.Value;
        _kits[step] = null;
        return _made[step] = clear.Build(0.1f, glass.Build(0.12f, paint.Build(step > Steps ? 0.95f : 0.7f)), clear: true);
      }
    }
  }

  private static ArrayMesh Hull(IReadOnlyList<PartSpec> parts, int step = 0) => _shapes.GetValue(parts, static parts => new Shapes(parts))[step];

  public override void _EnterTree() {
    WorkAhead(_vehicle.Spec.Parts);
    foreach (var surface in _surfaces) { WorkAhead(surface.Parts); }
    foreach (var turret in _vehicle.Spec.Turrets) {
      WorkAhead(turret.Parts);
      WorkAhead(turret.GunParts);
    }
  }

  private static void WorkAhead(IReadOnlyList<PartSpec> parts) {
    if (_shapes.TryGetValue(parts, out var shapes)) { shapes.WorkAhead(); }
  }

  private static Kits WorkOut(IReadOnlyList<PartSpec> parts, int step) {
    var paint = new MeshKit();
    var glass = new MeshKit();
    var clear = new MeshKit();
    // Glass does not last in a fire.
    var burnt = step > Steps;
    for (var i = 0; i < parts.Count; i++) {
      if (IsGone(parts[i], i, step) || parts[i].Hidden || parts[i].Gear || parts[i].Moves is not null) { continue; }
      if (parts[i].IsClear) {
        if (!burnt) { clear.Part(parts[i]); }
      }
      else { (parts[i].Roughness < 0.3f && !burnt ? glass : paint).Part(parts[i]); }
    }
    paint.Weather(MathF.Min(1f, step / (float)Steps), burnt);
    paint.Trim();
    glass.Trim();
    clear.Trim();
    return new Kits(paint, glass, clear);
  }

  /// <summary>Changes from one damage to another.</summary>
  internal void Show(VehicleDamage before, VehicleDamage damage, bool sudden) {
    var spec = _vehicle.Spec;
    var (from, to) = (StepOf(before), StepOf(damage));
    sudden &= IsInsideTree();
    if (_wreckage is null) { AddChild(_wreckage = Wreckage.Create(_vehicle)); }
    if (to < from || (before.Lost & ~damage.Lost) != 0 || (before.Tracks & ~damage.Tracks) != 0) {
      _wreckage.Clear();
      // Who is mended in part still has not got the rest back.
      (before, from) = (default, to);
    }
    if (from != to || _hull.Mesh != Hull(spec.Parts, to)) {
      _hull.Mesh = Hull(spec.Parts, to);
      for (var i = 0; i < _surfaces.Length; i++) { _surfaceBodies[i].Mesh = Hull(_surfaces[i].Parts, to); }
      if (sudden) { Shed(spec.Parts, from, to, GlobalTransform); }
      for (var t = 0; t < _turrets.Length; t++) {
        _turretBodies[t].Mesh = Hull(spec.Turrets[t].Parts, to);
        if (_gunBodies[t] is { } gun) { gun.Mesh = Hull(spec.Turrets[t].GunParts, to); }
        if (sudden && (damage.Lost & (1 << t)) == 0) { Shed(spec.Turrets[t].Parts, from, to, _turrets[t].GlobalTransform); }
      }
    }
    for (var i = 0; i < _wheels.Length; i++) {
      if (spec.Wheels[i] is { Track: < 0, Skid: false }) {
        _wheels[i].Mesh = (damage.Wheels & (1u << i)) != 0
          ? MeshKit.BareWheel(spec.Wheels[i].Radius, spec.Wheels[i].Width, spec.Rims, damage.Wreck) : _tires[i];
      }
    }
    for (var t = 0; t < _belts.Length; t++) {
      var off = (damage.Tracks & (1 << t)) != 0;
      _belts[t].Node.Visible = !off;
      if (off && (before.Tracks & (1 << t)) == 0 && sudden) { LayDown(_belts[t], spec.Tracks[t]); }
    }
    for (var t = 0; t < _turrets.Length; t++) {
      var off = (damage.Lost & (1 << t)) != 0;
      _turrets[t].Visible = !off;
      // What sits on another one goes with it.
      if (off && (before.Lost & (1 << t)) == 0 && spec.Turrets[t].On < 0) { BlowOff(t, to, sudden); }
    }
    ShowLights();
    if (Effects is { } effects) {
      effects.Damage = damage.Wreck ? 1f : MathF.Max(damage.Engine ? 0.6f : 0f, Math.Clamp((damage.Wear - 0.5f) * 1.4f, 0f, 0.7f));
      effects.Fire = damage.Wreck ? 1f : 0f;
      if (sudden && damage.Wreck && !before.Wreck) { effects.Explode(); }
    }
    Refresh(0f);
  }

  internal void ShowLights() => Lights?.Show(_vehicle.Spec, StepOf(_vehicle.Damage), _vehicle.Damage.Wreck, _vehicle.Lights);

  /// <summary>It was put somewhere else: what came off lies around it there.</summary>
  internal void Moved() {
    if (_wreckage is null) { return; }
    _wreckage.Clear();
    for (var t = 0; t < _turrets.Length; t++) {
      if ((_vehicle.Damage.Lost & (1 << t)) != 0 && _vehicle.Spec.Turrets[t].On < 0) { BlowOff(t, StepOf(_vehicle.Damage), sudden: false); }
    }
  }

  /// <summary>What comes off between two steps of wear flies away.</summary>
  private void Shed(IReadOnlyList<PartSpec> parts, int from, int to, Transform3D space) {
    var random = new Random(to);
    for (var i = 0; i < parts.Count; i++) {
      if (parts[i].Hidden || IsGone(parts[i], i, from) || !IsGone(parts[i], i, to)) { continue; }
      var kit = new MeshKit();
      kit.Part(parts[i] with { Center = Vector3.Zero });
      kit.Weather(0.8f, to > Steps);
      var mesh = kit.Build(0.8f);
      var away = space * parts[i].Center;
      var outward = (away - (GlobalTransform * _vehicle.Spec.CenterOfMass)).Normalized();
      var force = to > Steps ? 7f : 2.5f;
      _wreckage!.Throw(new MeshInstance3D { Mesh = mesh }, new Transform3D(space.Basis.Orthonormalized(), away), mesh.GetAabb().Size / 2f,
        (_vehicle.Velocity * 0.7f) + (outward * (force * (0.5f + random.NextSingle()))) + (Vector3.Up * (force * (0.3f + random.NextSingle()))),
        new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 14f);
    }
  }

  /// <summary>Where a turret lands follows from where it was, so it is much the same for everybody.</summary>
  private void BlowOff(int index, int step, bool sudden) {
    var spec = _vehicle.Spec.Turrets[index];
    var solid = new Aabb(spec.Trunnion, Vector3.Zero);
    foreach (var part in spec.Parts) {
      if (!part.Solid) { continue; }
      foreach (var corner in MeshKit.Corners(part)) { solid = solid.Expand(corner); }
    }
    var look = new Node3D();
    var middle = solid.GetCenter();
    Copy(_turrets[index], new Transform3D(Basis.Identity, -middle));
    void Copy(Node from, Transform3D at) {
      foreach (var child in from.GetChildren()) {
        if (child is MeshInstance3D mesh) { look.AddChild(new MeshInstance3D { Mesh = mesh.Mesh, Transform = at * mesh.Transform }); }
        else if (child is Node3D node) { Copy(node, at * node.Transform); }
      }
    }
    var random = new Random((int)(_vehicle.Mass / 10f) + index);
    // To one side, never straight back onto the hull.
    var angle = (random.NextSingle() < 0.5f ? 1f : -1f) * (1.1f + (0.9f * random.NextSingle()));
    var way = _vehicle.GlobalBasis * new Vector3(MathF.Sin(angle), 0f, -MathF.Cos(angle));
    // It rises and falls for about two seconds.
    var velocity = (way * (2f + (_vehicle.Spec.Size.X * 0.45f))) + (Vector3.Up * 9f);
    var spin = (way.Cross(Vector3.Up).Normalized() * -(1.6f + random.NextSingle())) + (Vector3.Up * 0.9f);
    _wreckage!.Throw(look, _vehicle.GlobalTransform * new Transform3D(_turrets[index].Basis, _turrets[index].Position) * new Transform3D(Basis.Identity, middle),
      solid.Size / 2f, velocity, spin, stays: true, landed: !sudden);
  }

  /// <summary>The belt that came off lies where it was, a little out and back.</summary>
  private void LayDown(Belt belt, TrackSpec track) {
    var strip = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = belt.Mesh.Mesh, InstanceCount = belt.Mesh.InstanceCount * 2 / 3 };
    var length = belt.Path.Length * 2f / 3f;
    var side = MathF.Sign(track.X);
    for (var i = 0; i < strip.InstanceCount; i++) {
      var s = i / (float)strip.InstanceCount;
      var bend = side * MathF.Sin(s * 3.6f) * 0.55f;
      var turn = new Basis(Vector3.Up, side * MathF.Cos(s * 3.6f) * 1.98f / length);
      strip.SetInstanceTransform(i, new Transform3D(turn, new Vector3(bend, 0f, (s - 0.35f) * length)));
    }
    _wreckage!.Throw(new MultiMeshInstance3D { Multimesh = strip }, GlobalTransform * new Transform3D(Basis.Identity, new Vector3(track.X, 0.25f, 0f)),
      new Vector3(0.3f, BeltThickness * 0.7f, 0.3f), Vector3.Zero, Vector3.Zero, stays: true);
  }

  private void Build(VehicleSpec spec) {
    _hull = new MeshInstance3D { Name = "Hull", Mesh = Hull(spec.Parts) };
    AddChild(_hull);

    _wheels = new MeshInstance3D[spec.Wheels.Count];
    _tires = new ArrayMesh[spec.Wheels.Count];
    _angles = new float[spec.Wheels.Count];
    var meshes = new Dictionary<(float, float, bool), ArrayMesh>();
    for (var i = 0; i < _wheels.Length; i++) {
      var wheel = spec.Wheels[i];
      var tracked = wheel.Track >= 0;
      var key = (wheel.Radius, wheel.Width, tracked);
      if (wheel.Skid) {
        AddChild(_wheels[i] = new MeshInstance3D { Name = $"Wheel{i}" });
        continue;
      }
      if (!meshes.TryGetValue(key, out var mesh)) {
        meshes[key] = mesh = MeshKit.Wheel(tracked ? wheel.Radius - BeltThickness : wheel.Radius, tracked ? wheel.Width * 0.8f : wheel.Width, !tracked, spec.Rims);
      }
      _tires[i] = mesh;
      _wheels[i] = new MeshInstance3D { Name = $"Wheel{i}", Mesh = mesh };
      AddChild(_wheels[i]);
    }

    _belts = new Belt[spec.Tracks.Count];
    for (var t = 0; t < _belts.Length; t++) {
      _belts[t] = MakeBelt(spec, t);
    }

    _turrets = new Node3D[spec.Turrets.Count];
    _guns = new Node3D[spec.Turrets.Count];
    _turretBodies = new MeshInstance3D[spec.Turrets.Count];
    _gunBodies = new MeshInstance3D?[spec.Turrets.Count];
    for (var t = 0; t < _turrets.Length; t++) {
      var turret = spec.Turrets[t];
      _turrets[t] = new Node3D { Name = $"Turret{t}", Position = turret.Pivot };
      _turrets[t].AddChild(_turretBodies[t] = new MeshInstance3D { Mesh = Hull(turret.Parts) });
      _guns[t] = new Node3D { Name = "Gun", Position = turret.Trunnion };
      _turrets[t].AddChild(_guns[t]);
      (turret.On < 0 ? this : turret.Coaxial ? _guns[turret.On] : _turrets[turret.On]).AddChild(_turrets[t]);
      if (turret.GunParts.Count > 0) {
        _guns[t].AddChild(_gunBodies[t] = new MeshInstance3D { Mesh = Hull(turret.GunParts) });
        continue;
      }
      if (turret.Coaxial) { continue; }
      var barrel = new MeshKit();
      var paint = spec.Paint.Darkened(0.15f);
      var r = turret.BarrelRadius;
      var l = turret.BarrelLength;
      barrel.Lathe([new(0f, 0f), new(0f, r * 1.7f), new(l * 0.18f, r * 1.6f), new(l * 0.18f, r), new(l * 0.5f, r), new(l * 0.5f, r * 1.4f), new(l * 0.62f, r * 1.4f), new(l * 0.62f, r * 0.9f), new(l, r * 0.85f), new(l, 0f)], 10, paint);
      _guns[t].AddChild(new MeshInstance3D { Mesh = barrel.Build(0.6f), Rotation = new Vector3(0f, MathF.PI / 2f, 0f) });
    }
    if (VehicleLights.Has(spec)) { AddChild(Lights = VehicleLights.Create(spec)); }
    if (spec.Rotor is { } rotor) {
      AddChild(_rotor = new MeshInstance3D { Name = "Rotor", Position = rotor.Hub, Mesh = Blades(rotor.Radius, rotor.Blades, i => MathF.Tau * i / rotor.Blades, rotor.Chord, rotor.Radius * 0.018f) });
      _rotor.AddChild(_sweep = Sweep(rotor.Radius, rotor.Blades, rotor.Speed / 50f, rotor.Radius * -0.012f));
      if (rotor.TailRadius > 0f) {
        // On its side, so that it pushes across.
        AddChild(_tailRotor = new Node3D { Name = "TailRotor", Position = rotor.TailHub, Rotation = new Vector3(0f, 0f, MathF.PI / 2f) });
        _tailRotor.AddChild(new MeshInstance3D { Mesh = Blades(rotor.TailRadius, rotor.TailBlades, rotor.TailTurn, rotor.Chord * 0.5f, 0f) });
        _tailRotor.GetChild(0).AddChild(_tailSweep = Sweep(rotor.TailRadius, rotor.TailBlades, MathF.Tau / rotor.TailBlades, 0f));
      }
    }
    if (spec.Wings is { } wings) {
      AddChild(_gear = new MeshInstance3D { Name = "Gear", Mesh = _gears.GetValue(spec.Parts, Legs) });
      _surfaces = _movable.GetValue(spec.Parts, Surface.Of);
      _surfaceBodies = new MeshInstance3D[_surfaces.Length];
      for (var i = 0; i < _surfaces.Length; i++) {
        AddChild(_surfaceBodies[i] = new MeshInstance3D { Name = $"Surface{i}", Mesh = Hull(_surfaces[i].Parts), Position = _surfaces[i].Hinge.Place });
      }
      if (wings.Burner) {
        _flames = new MeshInstance3D[spec.Exhausts.Count];
        for (var i = 0; i < _flames.Length; i++) { AddChild(_flames[i] = Flame(spec.Exhausts[i])); }
      }
    }
    Refresh(0f);
  }

  private static readonly ConditionalWeakTable<IReadOnlyList<PartSpec>, ArrayMesh> _gears = [];
  private static readonly ConditionalWeakTable<IReadOnlyList<PartSpec>, Surface[]> _movable = [];

  /// <summary>A part that turns about its hinge, as a list of its own: that is what meshes are shared by.</summary>
  private sealed record Surface(Hinge Hinge, SurfaceSpec Moves, IReadOnlyList<PartSpec> Parts) {
    public static Surface[] Of(IReadOnlyList<PartSpec> parts) {
      var all = new List<Surface>();
      foreach (var part in parts) {
        if (part.Moves is not { } moves || part.Hidden) { continue; }
        var hinge = Hinge.Of(part);
        all.Add(new Surface(hinge, moves, [part with { Center = part.Center - hinge.Place, Moves = null, Loose = false }]));
      }
      return [.. all];
    }
  }

  private static ArrayMesh Legs(IReadOnlyList<PartSpec> parts) {
    var kit = new MeshKit();
    foreach (var part in parts) {
      if (part.Gear) { kit.Part(part); }
    }
    return kit.Build(0.5f);
  }

  private static MeshInstance3D Flame(ExhaustSpec pipe) {
    var length = pipe.Radius * 9f;
    var side = MathF.Abs(pipe.Direction.Y) > 0.99f ? Vector3.Right : Vector3.Up;
    // A cylinder stands along y: its thin end goes the way the pipe blows.
    var turn = Basis.LookingAt(pipe.Direction, side) * new Basis(Vector3.Right, -MathF.PI / 2f);
    return new MeshInstance3D {
      Name = "Flame", Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
      Mesh = new CylinderMesh { TopRadius = pipe.Radius * 0.15f, BottomRadius = pipe.Radius * 0.85f, Height = length, RadialSegments = 10, Rings = 1, CapTop = false, CapBottom = false },
      MaterialOverride = new StandardMaterial3D {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        AlbedoColor = new Color(1f, 0.55f, 0.24f, 0.55f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
      },
      Transform = new Transform3D(turn, pipe.Place + (pipe.Direction * (length / 2f))),
    };
  }

  /// <summary>The wheels fold up into the body, and a flame stands behind an engine that gives all it has.</summary>
  private void RefreshWings(float dt) {
    var sim = _vehicle.Sim;
    var wanted = sim.WheelsOut ? 0f : 1f;
    _folded = _folded < 0f ? wanted : Mathf.MoveToward(_folded, wanted, dt / 1.6f);
    var visible = _folded < 1f;
    var up = Vector3.Up * (_vehicle.Spec.Size.Y * 0.25f * _folded);
    _gear!.Visible = visible;
    _gear.Position = up;
    foreach (var wheel in _wheels) {
      wheel.Visible = visible;
      wheel.Position += up;
    }
    for (var i = 0; i < _surfaces.Length; i++) { _surfaceBodies[i].Basis = _surfaces[i].Hinge.Turned(_surfaces[i].Moves, sim.Surfaces); }
    var burns = Math.Clamp((sim.Load - 0.86f) / 0.1f, 0f, 1f);
    _turned = Mathf.PosMod(_turned + (dt * 71f), MathF.Tau);
    for (var i = 0; i < _flames.Length; i++) {
      _flames[i].Visible = burns > 0f && !_vehicle.Damage.Wreck;
      _flames[i].Transparency = 1f - (burns * (0.85f + (0.15f * MathF.Sin(_turned + i))));
    }
  }

  /// <summary>What the eye sees of blades that are too fast for it: a shade that trails behind each.</summary>
  /// <param name="angle">How far it trails, radians.</param>
  private static MeshInstance3D Sweep(float radius, int count, float angle, float height) {
    const int Pieces = 5;
    var kit = new MeshKit();
    angle = MathF.Min(angle, MathF.Tau / count);
    for (var i = 0; i < count; i++) {
      for (var p = 0; p < Pieces; p++) {
        var (a, b) = ((MathF.Tau * i / count) - (angle * p / Pieces), (MathF.Tau * i / count) - (angle * (p + 1) / Pieces));
        // The same way as the blades turn: around the up axis.
        Vector3 At(float turn, float far) => new(MathF.Cos(turn) * far, height, -MathF.Sin(turn) * far);
        kit.Quad(At(a, radius * 0.08f), At(a, radius), At(b, radius), At(b, radius * 0.08f), Vector3.Down * 9f, new Color(0.13f, 0.13f, 0.13f, 0.34f * (1f - (p / (float)Pieces))));
      }
    }
    var mesh = kit.Build(1f, clear: true);
    if (mesh.SurfaceGetMaterial(0) is StandardMaterial3D shade) {
      shade.CullMode = BaseMaterial3D.CullModeEnum.Disabled; // lit as the blades are, or it would be brighter than the sky at night
    }
    return new MeshInstance3D { Name = "Sweep", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
  }

  /// <param name="at">Where each blade is, radians.</param>
  /// <param name="droop">How far the tips hang down, m.</param>
  private static ArrayMesh Blades(float radius, int count, Func<int, float> at, float chord, float droop) {
    var kit = new MeshKit();
    var dark = new Color(0.12f, 0.12f, 0.12f);
    kit.Box(Vector3.Zero, new Vector3(chord * 1.6f, chord * 0.5f, chord * 1.6f), dark.Lightened(0.08f));
    var root = radius * 0.06f;
    for (var i = 0; i < count; i++) {
      var turn = new Vector3(0f, Mathf.RadToDeg(at(i)), 0f);
      var way = new Basis(Vector3.Up, at(i));
      // Two pieces, the outer one lower: enough to look heavy.
      var (inner, outer) = (radius * 0.55f, radius);
      kit.Part(new PartSpec(way * new Vector3((root + inner) / 2f, 0f, 0f), new Vector3(inner - root, 0.05f, chord), dark) { Turn = turn });
      kit.Part(new PartSpec(way * new Vector3((inner + outer) / 2f, droop * -0.4f, 0f), new Vector3(outer - inner, 0.045f, chord), dark) {
        Turn = turn with { Z = -Mathf.RadToDeg(droop * 0.8f / (outer - inner)) },
      });
    }
    return kit.Build(0.6f);
  }

  private Belt MakeBelt(VehicleSpec spec, int index) {
    var track = spec.Tracks[index];
    var road = new List<int>();
    for (var i = 0; i < spec.Wheels.Count; i++) {
      if (spec.Wheels[i].Track == index) { road.Add(i); }
    }
    road.Sort((a, b) => spec.Wheels[a].Mount.Z.CompareTo(spec.Wheels[b].Mount.Z));

    var path = new TrackBelt(road.Count + 2);
    var links = Math.Clamp((int)(spec.Size.Z * 2.25f / 0.17f), 40, 140);
    var pitch = spec.Size.Z * 2.25f / links;
    var kit = new MeshKit();
    var steel = new Color(0.2f, 0.19f, 0.18f);
    kit.Box(Vector3.Zero, new Vector3(track.Width, BeltThickness * 0.6f, pitch * 0.86f), steel);
    kit.Box(new Vector3(0f, -BeltThickness * 0.4f, 0f), new Vector3(track.Width * 0.92f, BeltThickness * 0.5f, pitch * 0.3f), steel.Lightened(0.08f));
    kit.Box(new Vector3(0f, BeltThickness * 0.8f, 0f), new Vector3(track.Width * 0.12f, BeltThickness * 1.4f, pitch * 0.35f), steel);
    var mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = kit.Build(0.65f), InstanceCount = links };
    var node = new MultiMeshInstance3D {
      Name = $"Belt{index}", Multimesh = mesh,
      CustomAabb = new Aabb(-spec.Size, spec.Size * 2f),
    };
    // It is part of what is drawn between two ticks, but its links are not: they are where they are for a tick. The engine would
    // work out all of them in every picture, and it does so on the wrong thread where drawing has one of its own.
    node.TreeEntered += () => RenderingServer.MultimeshSetPhysicsInterpolated(mesh.GetRid(), false);
    AddChild(node);

    var ends = new Node3D[2];
    for (var e = 0; e < 2; e++) {
      var radius = (e == 0 ? track.IdlerRadius : track.SprocketRadius) - BeltThickness;
      ends[e] = new MeshInstance3D { Mesh = MeshKit.Wheel(radius, track.Width * 0.7f, e == 1, spec.Rims), Position = e == 0 ? track.Idler : track.Sprocket };
      AddChild(ends[e]);
    }
    return new Belt { Path = path, Mesh = mesh, Node = node, RoadWheels = [.. road], Ends = ends, Buffer = new float[links * 12] };
  }

  /// <summary>Moves everything to where the simulation is.</summary>
  public void Refresh(float dt) {
    var spec = _vehicle.Spec;
    var sim = _vehicle.Sim;
    for (var i = 0; i < _wheels.Length; i++) {
      var wheel = spec.Wheels[i];
      _angles[i] = Mathf.PosMod(_angles[i] - (sim.Wheels[i].Speed * dt), MathF.Tau);
      var hub = wheel.Mount + (Vector3.Up * sim.Reports[i].Compression);
      var turn = new Basis(Vector3.Up, -sim.Wheels[i].SteerAngle) * new Basis(Vector3.Right, _angles[i]);
      // The outside of the mesh is at +x.
      if (wheel.Mount.X < 0f) { turn *= new Basis(Vector3.Up, MathF.PI); }
      _wheels[i].Transform = new Transform3D(turn, hub);
    }
    if (_gear is not null) { RefreshWings(dt); }
    if (_rotor is not null) {
      _turned = Mathf.PosMod(_turned + (sim.Drive.RotorSpeed * dt), MathF.Tau);
      _rotor.Rotation = new Vector3(0f, _turned, 0f);
      if (_tailRotor?.GetChild(0) is Node3D blades) { blades.Rotation = new Vector3(0f, Mathf.PosMod(_turned * 5f, MathF.Tau), 0f); }
      _rotor.Visible = !_vehicle.Damage.Wreck;
      if (_tailRotor is not null) { _tailRotor.Visible = !_vehicle.Damage.Has(VehiclePart.TailRotor); }
      // Slow blades can be seen as they are.
      var blur = Math.Clamp((sim.RotorShare - 0.35f) / 0.5f, 0f, 1f);
      foreach (var sweep in (ReadOnlySpan<MeshInstance3D?>)[_sweep, _tailSweep]) {
        if (sweep is not null) { (sweep.Visible, sweep.Transparency) = (blur > 0f, 1f - blur); }
      }
    }
    for (var t = 0; t < _belts.Length; t++) {
      RefreshBelt(_belts[t], spec.Tracks[t], sim.TrackSpeeds[t], dt);
    }
    for (var t = 0; t < _turrets.Length; t++) {
      _turrets[t].Rotation = new Vector3(0f, _vehicle.Turrets[t].Yaw, 0f);
      _guns[t].Rotation = new Vector3(_vehicle.Turrets[t].Pitch, 0f, 0f);
    }
  }

  private void RefreshBelt(Belt belt, TrackSpec track, float speed, float dt) {
    var spec = _vehicle.Spec;
    var half = BeltThickness * 0.45f;
    belt.Path.SetCircle(0, track.Idler.Z, track.Idler.Y, track.IdlerRadius - half);
    for (var i = 0; i < belt.RoadWheels.Length; i++) {
      var index = belt.RoadWheels[i];
      var wheel = spec.Wheels[index];
      belt.Path.SetCircle(i + 1, wheel.Mount.Z, wheel.Mount.Y + _vehicle.Sim.Reports[index].Compression, wheel.Radius - half);
    }
    belt.Path.SetCircle(belt.RoadWheels.Length + 1, track.Sprocket.Z, track.Sprocket.Y, track.SprocketRadius - half);
    belt.Path.Lay();
    // Driving forward, the lower run stays on the ground while the hull moves over it: backward.
    belt.Offset = Mathf.PosMod(belt.Offset + (speed * track.SprocketRadius * dt), belt.Path.Length);
    belt.Angle = Mathf.PosMod(belt.Angle - (speed * dt), MathF.Tau);
    foreach (var end in belt.Ends) {
      end.Rotation = new Vector3(belt.Angle, 0f, 0f);
    }

    var count = belt.Buffer.Length / 12;
    Span<Vector2> places = stackalloc Vector2[count];
    Span<Vector2> directions = stackalloc Vector2[count];
    belt.Path.Links(belt.Offset, places, directions);
    var b = belt.Buffer;
    for (var i = 0; i < count; i++) {
      var d = directions[i];
      var o = i * 12;
      // Rows of the matrix: x stays, y is the normal toward the wheels, z runs along the belt.
      b[o] = 1f; b[o + 1] = 0f; b[o + 2] = 0f; b[o + 3] = track.X;
      b[o + 4] = 0f; b[o + 5] = d.X; b[o + 6] = d.Y; b[o + 7] = places[i].Y;
      b[o + 8] = 0f; b[o + 9] = -d.Y; b[o + 10] = d.X; b[o + 11] = places[i].X;
    }
    belt.Mesh.Buffer = b;
  }
}

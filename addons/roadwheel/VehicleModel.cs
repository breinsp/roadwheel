#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>What one sees of a vehicle: hull, wheels, belts and turrets, built from its spec.</summary>
public partial class VehicleModel : Node3D {
  private const float BeltThickness = 0.06f;

  private Vehicle _vehicle = null!;
  private MeshInstance3D[] _wheels = [];
  private float[] _angles = [];
  private Belt[] _belts = [];
  private Node3D[] _turrets = [];
  private Node3D[] _guns = [];
  private MeshInstance3D _hull = null!;

  private sealed class Belt {
    public required TrackBelt Path;
    public required MultiMesh Mesh;
    public required int[] RoadWheels;
    public required Node3D[] Ends;
    public required float[] Buffer;
    public float Offset;
    public float Angle;
  }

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

  private static ArrayMesh Hull(IReadOnlyList<PartSpec> parts) {
    var paint = new MeshKit();
    var glass = new MeshKit();
    foreach (var part in parts) {
      (part.Roughness < 0.3f ? glass : paint).Part(part);
    }
    return glass.Build(0.12f, paint.Build(0.7f));
  }

  private void Build(VehicleSpec spec) {
    _hull = new MeshInstance3D { Name = "Hull", Mesh = Hull(spec.Parts) };
    AddChild(_hull);

    _wheels = new MeshInstance3D[spec.Wheels.Count];
    _angles = new float[spec.Wheels.Count];
    var meshes = new Dictionary<(float, float, bool), ArrayMesh>();
    for (var i = 0; i < _wheels.Length; i++) {
      var wheel = spec.Wheels[i];
      var tracked = wheel.Track >= 0;
      var key = (wheel.Radius, wheel.Width, tracked);
      if (!meshes.TryGetValue(key, out var mesh)) {
        meshes[key] = mesh = MeshKit.Wheel(tracked ? wheel.Radius - BeltThickness : wheel.Radius, tracked ? wheel.Width * 0.8f : wheel.Width, !tracked, spec.Rims);
      }
      _wheels[i] = new MeshInstance3D { Name = $"Wheel{i}", Mesh = mesh };
      AddChild(_wheels[i]);
    }

    _belts = new Belt[spec.Tracks.Count];
    for (var t = 0; t < _belts.Length; t++) {
      _belts[t] = MakeBelt(spec, t);
    }

    _turrets = new Node3D[spec.Turrets.Count];
    _guns = new Node3D[spec.Turrets.Count];
    for (var t = 0; t < _turrets.Length; t++) {
      var turret = spec.Turrets[t];
      _turrets[t] = new Node3D { Name = $"Turret{t}", Position = turret.Pivot };
      _turrets[t].AddChild(new MeshInstance3D { Mesh = Hull(turret.Parts) });
      _guns[t] = new Node3D { Name = "Gun", Position = turret.Trunnion };
      _turrets[t].AddChild(_guns[t]);
      AddChild(_turrets[t]);
      if (turret.GunParts.Count > 0) {
        _guns[t].AddChild(new MeshInstance3D { Mesh = Hull(turret.GunParts) });
        continue;
      }
      var barrel = new MeshKit();
      var paint = spec.Paint.Darkened(0.15f);
      var r = turret.BarrelRadius;
      var l = turret.BarrelLength;
      barrel.Lathe([new(0f, 0f), new(0f, r * 1.7f), new(l * 0.18f, r * 1.6f), new(l * 0.18f, r), new(l * 0.5f, r), new(l * 0.5f, r * 1.4f), new(l * 0.62f, r * 1.4f), new(l * 0.62f, r * 0.9f), new(l, r * 0.85f), new(l, 0f)], 10, paint);
      _guns[t].AddChild(new MeshInstance3D { Mesh = barrel.Build(0.6f), Rotation = new Vector3(0f, MathF.PI / 2f, 0f) });
    }
    Refresh(0f);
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
    AddChild(new MultiMeshInstance3D {
      Name = $"Belt{index}", Multimesh = mesh,
      CustomAabb = new Aabb(-spec.Size, spec.Size * 2f),
    });

    var ends = new Node3D[2];
    for (var e = 0; e < 2; e++) {
      var radius = (e == 0 ? track.IdlerRadius : track.SprocketRadius) - BeltThickness;
      ends[e] = new MeshInstance3D { Mesh = MeshKit.Wheel(radius, track.Width * 0.7f, e == 1, spec.Rims), Position = e == 0 ? track.Idler : track.Sprocket };
      AddChild(ends[e]);
    }
    return new Belt { Path = path, Mesh = mesh, RoadWheels = [.. road], Ends = ends, Buffer = new float[links * 12] };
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

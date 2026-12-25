namespace Roadwheel.Demo;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>Hills with roads through them, a flat yard in the middle and some trees.</summary>
public partial class Landscape : Node3D {
  private const float Half = 300f;
  private const float Cell = 3f;
  private const int Chunk = 25;
  public const float YardRadius = 75f;
  /// <summary>Where what has wings starts, to the north.</summary>
  public static readonly Vector3 Strip = new(345f, 0f, 60f);

  private readonly RoadBed _bed = new(reach: 18f);
  private FastNoiseLite _noise = null!;

  public Road Circuit { get; private set; } = null!;
  public Road Track { get; private set; } = null!;

  public override void _Ready() {
    _noise = new FastNoiseLite { Seed = 11, Frequency = 0.0055f, FractalOctaves = 4 };
    Circuit = AddRoad(RoadStyle.Asphalt, true, [
      new(0, 0, -85), new(75, 0, -90), new(150, 0, -130), new(225, 0, -90), new(235, 0, 10), new(170, 0, 70), new(185, 0, 160),
      new(110, 0, 225), new(10, 0, 190), new(-60, 0, 235), new(-170, 0, 215), new(-215, 0, 120), new(-165, 0, 40), new(-225, 0, -60),
      new(-190, 0, -170), new(-100, 0, -205), new(-60, 0, -110)]);
    Track = AddRoad(RoadStyle.Gravel, false, [
      new(0, 0, 50), new(10, 0, 95), new(-35, 0, 130), new(-100, 0, 110), new(-120, 0, 60), new(-105, 0, 0), new(-130, 0, -60), new(-125, 0, -110)]);
    BuildGround();
    BuildStrip();
    PlantTrees();
  }

  /// <summary>A flat field beside the hills with a runway on it, and water around it all.</summary>
  private void BuildStrip() {
    const float length = 1300f;
    var field = new StaticBody3D { Name = "Strip", Position = Strip + new Vector3(0f, 0f, 60f - (length / 2f)) };
    var kit = new MeshKit();
    kit.Box(Vector3.Down * 10f, new Vector3(90f, 20f, length), new Color(0.33f, 0.38f, 0.18f));
    kit.Box(new Vector3(0f, 0.02f, 0f), new Vector3(34f, 0.06f, length - 40f), new Color(0.2f, 0.2f, 0.21f));
    for (var z = (length / -2f) + 60f; z < (length / 2f) - 50f; z += 40f) {
      kit.Box(new Vector3(0f, 0.05f, z), new Vector3(0.7f, 0.04f, 18f), new Color(0.8f, 0.8f, 0.76f));
    }
    field.AddChild(new MeshInstance3D { Mesh = kit.Build(0.95f) });
    field.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(90f, 20f, length) }, Position = Vector3.Down * 10f });
    field.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(34f, 1f, length - 40f) }, Position = Vector3.Down * 0.45f });
    AddChild(field);
    var water = new StaticBody3D { Name = "Water", Position = Vector3.Down * 14f };
    water.AddChild(new MeshInstance3D {
      Mesh = new PlaneMesh { Size = Vector2.One * 16000f },
      MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.27f, 0.33f), Roughness = 0.35f },
    });
    water.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });
    AddChild(water);
  }

  private Road AddRoad(RoadStyle style, bool closed, Vector3[] control) {
    for (var i = 0; i < control.Length; i++) {
      control[i].Y = (Natural(control[i].X, control[i].Z) * 0.75f) + 0.1f;
    }
    var path = new RoadPath(control, closed);
    _bed.Add(path, style);
    var road = Road.Create(path, style);
    AddChild(road);
    return road;
  }

  private float Natural(float x, float z) {
    var hills = (_noise.GetNoise2D(x, z) * 26f) + 3f;
    var away = Mathf.SmoothStep(YardRadius * 0.8f, YardRadius * 1.7f, MathF.Sqrt((x * x) + (z * z)));
    return hills * away * (1f - Mathf.SmoothStep(255f, 298f, x));
  }

  public float Height(float x, float z) => _bed.Height(x, z, Natural(x, z));

  private void BuildGround() {
    var ground = new StaticBody3D { Name = "Ground" };
    Surface.Grass.ApplyTo(ground);
    var faces = new List<Vector3>();
    var cells = (int)(2f * Half / Cell);
    var heights = new Vector3[cells + 1, cells + 1];
    for (var i = 0; i <= cells; i++) {
      for (var j = 0; j <= cells; j++) {
        var (x, z) = ((i * Cell) - Half, (j * Cell) - Half);
        heights[i, j] = new Vector3(x, Height(x, z), z);
      }
    }
    for (var ci = 0; ci < cells; ci += Chunk) {
      for (var cj = 0; cj < cells; cj += Chunk) {
        var kit = new MeshKit();
        for (var i = ci; i < Math.Min(ci + Chunk, cells); i++) {
          for (var j = cj; j < Math.Min(cj + Chunk, cells); j++) {
            var (a, b, c, d) = (heights[i, j], heights[i + 1, j], heights[i + 1, j + 1], heights[i, j + 1]);
            Face(kit, faces, a, b, c);
            Face(kit, faces, a, c, d);
          }
        }
        ground.AddChild(new MeshInstance3D { Mesh = kit.Build(0.95f) });
      }
    }
    using var shape = new ConcavePolygonShape3D();
    shape.SetFaces([.. faces]);
    ground.AddChild(new CollisionShape3D { Shape = shape });
    AddChild(ground);
  }

  private void Face(MeshKit kit, List<Vector3> faces, Vector3 a, Vector3 b, Vector3 c) {
    var middle = (a + b + c) / 3f;
    var steep = 1f - MathF.Abs((b - a).Cross(c - a).Normalized().Y);
    var patch = (_noise.GetNoise2D(middle.X * 9f, middle.Z * 9f) + 1f) / 2f;
    var color = new Color(0.27f, 0.36f, 0.16f).Lerp(new Color(0.4f, 0.41f, 0.2f), patch);
    color = color.Lerp(new Color(0.42f, 0.36f, 0.27f), Math.Clamp((steep - 0.06f) * 7f, 0f, 1f));
    var yard = middle.Length();
    if (yard < YardRadius * 0.72f) { color = new Color(0.42f, 0.4f, 0.36f).Lightened(patch * 0.06f); }
    kit.Triangle(a, b, c, middle + (Vector3.Down * 10f), color);
    // Clockwise from above, like the mesh.
    faces.AddRange([a, b, c]);
  }

  private void PlantTrees() {
    var kit = new MeshKit();
    kit.Box(new Vector3(0f, 0.8f, 0f), new Vector3(0.32f, 1.8f, 0.32f), new Color(0.28f, 0.2f, 0.13f));
    foreach (var (y, w, h) in new[] { (1.5f, 3.4f, 2.4f), (3f, 2.7f, 2.2f), (4.5f, 1.9f, 2.2f) }) {
      kit.Part(new PartSpec(new Vector3(0f, y + (h / 2f), 0f), new Vector3(w, h, w), new Color(0.13f, 0.25f, 0.13f).Lightened(y * 0.015f)) { Top = new Vector2(0.12f, 0.12f) });
    }
    var random = new Random(5);
    var places = new List<Transform3D>();
    var trunks = new StaticBody3D { Name = "Trunks" };
    using var trunk = new CylinderShape3D { Radius = 0.22f, Height = 4f };
    while (places.Count < 900) {
      var (x, z) = (((float)random.NextDouble() * 580f) - 290f, ((float)random.NextDouble() * 580f) - 290f);
      if ((x * x) + (z * z) < YardRadius * YardRadius * 1.3f || _noise.GetNoise2D((x * 2.2f) + 900f, z * 2.2f) < 0.02f) { continue; }
      if (_bed.Nearest(x, z, out var distance, out _) && distance < 5f) { continue; }
      var scale = 0.8f + ((float)random.NextDouble() * 0.9f);
      var at = new Vector3(x, Height(x, z) - 0.15f, z);
      places.Add(new Transform3D(new Basis(Vector3.Up, (float)random.NextDouble() * 6f).Scaled(Vector3.One * scale), at));
      trunks.AddChild(new CollisionShape3D { Shape = trunk, Position = at + (Vector3.Up * 2f) });
    }
    AddChild(trunks);
    var trees = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = kit.Build(0.95f), InstanceCount = places.Count };
    for (var i = 0; i < places.Count; i++) {
      trees.SetInstanceTransform(i, places[i]);
    }
    AddChild(new MultiMeshInstance3D { Multimesh = trees });
  }
}

#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

public sealed record RoadStyle {
  /// <summary>Of the carriageway, m.</summary>
  public float Width { get; init; } = 7f;
  public float Shoulder { get; init; } = 1f;
  /// <summary>How deep the shoulder's outer edge goes, so that no gap shows over rough ground.</summary>
  public float Skirt { get; init; } = 0.45f;
  public Surface Surface { get; init; } = Surface.Asphalt;
  public Color Color { get; init; } = new(0.17f, 0.17f, 0.18f);
  public Color ShoulderColor { get; init; } = new(0.36f, 0.33f, 0.27f);
  /// <summary>Painted lines: at the edges, and dashes in the middle.</summary>
  public bool Lines { get; init; } = true;

  public static readonly RoadStyle Asphalt = new();
  public static readonly RoadStyle Gravel = new() {
    Width = 5f, Shoulder = 0.8f, Surface = Surface.Gravel, Lines = false,
    Color = new Color(0.47f, 0.43f, 0.36f), ShoulderColor = new Color(0.4f, 0.37f, 0.29f),
  };
  public static readonly RoadStyle Dirt = new() {
    Width = 4f, Shoulder = 0.8f, Surface = Surface.Dirt, Lines = false,
    Color = new Color(0.36f, 0.27f, 0.18f), ShoulderColor = new Color(0.33f, 0.28f, 0.17f),
  };
}

/// <summary>A road one can drive on: mesh, markings and collision along a <see cref="RoadPath"/>.</summary>
public partial class Road : StaticBody3D {
  private const int PointsPerPiece = 48;

  public RoadPath Path { get; private set; } = null!;
  public RoadStyle Style { get; private set; } = null!;

  public static Road Create(RoadPath path, RoadStyle style, bool visuals = true) {
    var road = new Road { Name = "Road", Path = path, Style = style };
    style.Surface.ApplyTo(road);
    road.Build(visuals);
    return road;
  }

  private void Build(bool visuals) {
    var count = Path.Points.Count;
    var last = Path.Closed ? count : count - 1;
    var faces = new List<Vector3>();
    // In pieces, so that the renderer can leave out what is not in view.
    for (var from = 0; from < last; from += PointsPerPiece) {
      var to = Math.Min(from + PointsPerPiece, last);
      var kit = new MeshKit();
      for (var i = from; i < to; i++) {
        var (a, b) = (Edges(Path.Points[i]), Edges(Path.Points[(i + 1) % count]));
        for (var strip = 0; strip + 1 < a.Length; strip++) {
          var color = strip is 0 or 3 ? Style.ShoulderColor : Style.Color;
          var below = ((a[strip] + b[strip + 1]) / 2f) + (Vector3.Down * 10f);
          kit.Quad(a[strip], a[strip + 1], b[strip + 1], b[strip], below, color);
          faces.AddRange([a[strip], b[strip + 1], a[strip + 1], a[strip], b[strip], b[strip + 1]]);
        }
        if (Style.Lines) { Paint(kit, i, count); }
      }
      if (visuals) {
        AddChild(new MeshInstance3D { Mesh = kit.Build(0.92f) });
      }
    }
    using var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
    shape.SetFaces([.. faces]);
    AddChild(new CollisionShape3D { Shape = shape });
  }

  private Vector3[] Edges(RoadPoint point) {
    var half = Style.Width / 2f;
    var right = point.Right;
    var down = Vector3.Down * Style.Skirt;
    return [
      point.Position - (right * (half + Style.Shoulder)) + down,
      point.Position - (right * half),
      point.Position,
      point.Position + (right * half),
      point.Position + (right * (half + Style.Shoulder)) + down,
    ];
  }

  private void Paint(MeshKit kit, int i, int count) {
    var white = new Color(0.8f, 0.8f, 0.77f);
    var (a, b) = (Path.Points[i], Path.Points[(i + 1) % count]);
    var edge = (Style.Width / 2f) - 0.22f;
    Line(-edge);
    Line(edge);
    if (i % 5 < 2) { Line(0f); }

    void Line(float across) {
      var lift = Vector3.Up * 0.025f;
      var (ra, rb) = (a.Right, b.Right);
      var pa = a.Position + (ra * across) + lift;
      var pb = b.Position + (rb * across) + lift;
      kit.Quad(pa - (ra * 0.07f), pa + (ra * 0.07f), pb + (rb * 0.07f), pb - (rb * 0.07f), pa + (Vector3.Down * 10f), white);
    }
  }
}

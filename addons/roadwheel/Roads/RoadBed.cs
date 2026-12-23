#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Fits a terrain to roads: cuts through hills and fills up hollows. Ask it for the height of every
/// point of your terrain while you build it.
/// </summary>
public sealed class RoadBed {
  private const float Cell = 16f;

  private readonly List<(RoadPath Path, float Half)> _roads = [];
  private readonly Dictionary<(int X, int Z), List<(int Road, int Point)>> _cells = [];
  private readonly float _slope;

  /// <summary>How far beside a road the ground may still be changed, m.</summary>
  public float Reach { get; }

  /// <param name="reach">Width of the bank between the road and the ground as it was.</param>
  /// <param name="below">How far under the road surface the terrain stays, m.</param>
  public RoadBed(float reach = 14f, float below = 0.25f) {
    Reach = reach;
    _slope = below;
  }

  public void Add(RoadPath path, RoadStyle style) {
    var half = (style.Width / 2f) + style.Shoulder;
    var index = _roads.Count;
    _roads.Add((path, half));
    var cells = (int)MathF.Ceiling((half + Reach) / Cell);
    for (var i = 0; i < path.Points.Count; i++) {
      var (x, z) = CellOf(path.Points[i].Position.X, path.Points[i].Position.Z);
      for (var dx = -cells; dx <= cells; dx++) {
        for (var dz = -cells; dz <= cells; dz++) {
          var key = (x + dx, z + dz);
          if (!_cells.TryGetValue(key, out var list)) { _cells[key] = list = []; }
          list.Add((index, i));
        }
      }
    }
  }

  /// <summary>The height the terrain should have at a place where it would have <paramref name="natural"/>.</summary>
  public float Height(float x, float z, float natural) {
    if (!Nearest(x, z, out var distance, out var road)) { return natural; }
    var t = Math.Clamp(distance / Reach, 0f, 1f);
    return Mathf.Lerp(road - _slope, natural, t * t * (3f - (2f * t)));
  }

  /// <summary>Distance to the edge of the nearest road, 0 on it; false if none is within reach.</summary>
  public bool Nearest(float x, float z, out float distance, out float height) {
    distance = float.MaxValue;
    height = 0f;
    if (!_cells.TryGetValue(CellOf(x, z), out var near)) { return false; }
    foreach (var (index, i) in near) {
      var (path, half) = _roads[index];
      var point = path.Points[i];
      var away = new Vector3(x - point.Position.X, 0f, z - point.Position.Z);
      var along = away.Dot(point.Ahead);
      // Points are close together, so what lies further along belongs to the next one.
      if (MathF.Abs(along) > RoadPath.Step * 1.5f && (path.Closed || (i > 0 && i < path.Points.Count - 1))) { continue; }
      var across = away.Dot(point.Right);
      var gap = MathF.Max(0f, away.Length() - half);
      if (gap >= distance) { continue; }
      distance = gap;
      height = point.Position.Y + (point.Ahead.Y * along) + (point.Right.Y * Math.Clamp(across, -half, half));
    }
    return distance < Reach;
  }

  private static (int X, int Z) CellOf(float x, float z) => ((int)MathF.Floor(x / Cell), (int)MathF.Floor(z / Cell));
}

#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>The line a belt takes around sprocket, idler and road wheels, in the plane (z, y).</summary>
public sealed class TrackBelt {
  /// <summary>Center z, center y, radius.</summary>
  private readonly Vector3[] _circles;
  private readonly List<Vector2> _points = [];
  private readonly List<float> _lengths = [];

  public TrackBelt(int circles) => _circles = new Vector3[circles];

  public float Length { get; private set; }

  /// <summary>Circles in order: idler at the front, road wheels front to back, sprocket at the back.</summary>
  public void SetCircle(int index, float z, float y, float radius) => _circles[index] = new Vector3(z, y, radius);

  /// <summary>Lays the belt tightly around the circles.</summary>
  public void Lay() {
    _points.Clear();
    _lengths.Clear();
    var count = _circles.Length;
    for (var i = 0; i < count; i++) {
      var enter = NormalAngle(_circles[(i + count - 1) % count], _circles[i]);
      var leave = NormalAngle(_circles[i], _circles[(i + 1) % count]);
      var turn = Mathf.Wrap(leave - enter, -MathF.PI * 0.5f, MathF.PI * 1.5f);
      // Bent the other way, the belt only touches the wheel.
      var steps = turn <= 0f ? 0 : 1 + (int)(turn / 0.35f);
      for (var s = 0; s <= steps; s++) {
        var angle = steps == 0 ? enter + (turn / 2f) : enter + (turn * s / steps);
        var circle = _circles[i];
        _points.Add(new Vector2(circle.X - (MathF.Cos(angle) * circle.Z), circle.Y - (MathF.Sin(angle) * circle.Z)));
      }
    }
    Length = 0f;
    for (var i = 0; i < _points.Count; i++) {
      _lengths.Add(Length);
      Length += _points[i].DistanceTo(_points[(i + 1) % _points.Count]);
    }
  }

  /// <summary>
  /// Fills one place for each link, evenly along the belt. The first is <paramref name="offset"/>
  /// along it; the direction is the one the lower run lies in, front to back.
  /// </summary>
  public void Links(float offset, Span<Vector2> places, Span<Vector2> directions) {
    var pitch = Length / places.Length;
    for (var i = 0; i < places.Length; i++) {
      var at = Mathf.PosMod(offset + (pitch * i), Length);
      var segment = _lengths.BinarySearch(at);
      if (segment < 0) { segment = Math.Max(0, ~segment - 1); }
      var from = _points[segment];
      var to = _points[(segment + 1) % _points.Count];
      var step = to - from;
      var length = MathF.Max(1e-5f, step.Length());
      directions[i] = step / length;
      places[i] = from + (directions[i] * (at - _lengths[segment]));
    }
  }

  /// <summary>Angle of the normal, pointing to the wheels, of the outer tangent between two circles.</summary>
  private static float NormalAngle(Vector3 a, Vector3 b) {
    var z = b.X - a.X;
    var y = b.Y - a.Y;
    var distance = MathF.Max(1e-4f, MathF.Sqrt((z * z) + (y * y)));
    return MathF.Atan2(y, z) + MathF.Acos(Math.Clamp((b.Z - a.Z) / distance, -1f, 1f));
  }
}

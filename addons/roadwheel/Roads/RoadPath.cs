#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>One place along a road.</summary>
/// <param name="Position">Middle of the road.</param>
/// <param name="Ahead">Unit vector along it.</param>
/// <param name="Curvature">1/m, positive in a right-hand bend.</param>
/// <param name="Bank">Radians the road leans into the bend; positive leans right.</param>
public readonly record struct RoadPoint(Vector3 Position, Vector3 Ahead, float Curvature, float Bank) {
  /// <summary>Unit vector to the right, in the banked surface.</summary>
  public Vector3 Right => Ahead.Cross(Vector3.Up).Normalized().Rotated(Ahead, Bank);
}

/// <summary>A smooth line through control points, cut into even steps and banked in its bends.</summary>
public sealed class RoadPath {
  public const float Step = 2f;

  private readonly RoadPoint[] _points;

  public bool Closed { get; }
  public float Length { get; }
  public IReadOnlyList<RoadPoint> Points => _points;

  /// <param name="bankPerG">Bank for a bend that takes 1 g at <paramref name="designSpeed"/>, radians.</param>
  public RoadPath(IReadOnlyList<Vector3> control, bool closed = false, float designSpeed = 20f, float bankPerG = 0.22f, float maxBank = 0.1f) {
    if (control.Count < (closed ? 3 : 2)) {
      throw new ArgumentException("A road needs two control points, a closed one three.", nameof(control));
    }
    Closed = closed;
    var line = Even(Dense(control, closed), closed, out var step);
    var count = line.Length;
    Length = step * (closed ? count : count - 1);

    var ahead = new Vector3[count];
    var bend = new float[count];
    for (var i = 0; i < count; i++) {
      ahead[i] = (line[At(i + 1)] - line[At(i - 1)]).Normalized();
    }
    for (var i = 0; i < count; i++) {
      var (a, b) = (ahead[At(i - 1)], ahead[At(i + 1)]);
      var turn = MathF.Atan2((a.X * b.Z) - (a.Z * b.X), (a.X * b.X) + (a.Z * b.Z));
      var span = !closed && (i == 0 || i == count - 1) ? step : 2f * step;
      bend[i] = turn / span;
    }
    // A driver feels every kink, and so does the bank.
    for (var pass = 0; pass < 6; pass++) {
      var smooth = new float[count];
      for (var i = 0; i < count; i++) {
        smooth[i] = (bend[At(i - 1)] + (2f * bend[i]) + bend[At(i + 1)]) / 4f;
      }
      bend = smooth;
    }
    _points = new RoadPoint[count];
    for (var i = 0; i < count; i++) {
      var bank = Math.Clamp(bend[i] * designSpeed * designSpeed / 9.8f * bankPerG, -maxBank, maxBank);
      _points[i] = new RoadPoint(line[i], ahead[i], bend[i], bank);
    }

    int At(int i) => closed ? (i + count) % count : Math.Clamp(i, 0, count - 1);
  }

  /// <summary>The road at a distance from its start. Closed roads go round.</summary>
  public RoadPoint Sample(float distance) {
    var count = _points.Length;
    var at = Closed ? Mathf.PosMod(distance, Length) : Math.Clamp(distance, 0f, Length);
    var step = Length / (Closed ? count : count - 1);
    var index = Math.Min((int)(at / step), Closed ? count - 1 : count - 2);
    var (a, b) = (_points[index], _points[(index + 1) % count]);
    var t = Math.Clamp((at / step) - index, 0f, 1f);
    return new RoadPoint(a.Position.Lerp(b.Position, t), a.Ahead.Lerp(b.Ahead, t).Normalized(),
      Mathf.Lerp(a.Curvature, b.Curvature, t), Mathf.Lerp(a.Bank, b.Bank, t));
  }

  /// <summary>
  /// Distance along the road of the place nearest to a point. With <paramref name="near"/>, an
  /// earlier answer, it only looks around there, which is fast and stays on one of two crossing arms.
  /// </summary>
  public float Project(Vector3 point, float? near = null) {
    var count = _points.Length;
    var step = Length / (Closed ? count : count - 1);
    var (from, to) = (0, count - 1);
    if (near is { } hint) {
      var middle = (int)MathF.Round(hint / step);
      (from, to) = (middle - 12, middle + 12);
    }
    var best = 0;
    var least = float.MaxValue;
    for (var k = from; k <= to; k++) {
      var i = Closed ? ((k % count) + count) % count : Math.Clamp(k, 0, count - 1);
      var away = _points[i].Position - point;
      var distance = (away.X * away.X) + (away.Z * away.Z) + (away.Y * away.Y * 0.25f);
      if (distance < least) { (least, best) = (distance, i); }
    }
    var found = _points[best];
    var along = Math.Clamp((point - found.Position).Dot(found.Ahead), -step, step);
    var at = (best * step) + along;
    return Closed ? Mathf.PosMod(at, Length) : Math.Clamp(at, 0f, Length);
  }

  private static List<Vector3> Dense(IReadOnlyList<Vector3> control, bool closed) {
    var line = new List<Vector3>();
    var count = control.Count;
    var spans = closed ? count : count - 1;
    for (var i = 0; i < spans; i++) {
      var (p0, p1, p2, p3) = (Control(i - 1), Control(i), Control(i + 1), Control(i + 2));
      var steps = Math.Max(4, (int)(p1.DistanceTo(p2) / 0.5f));
      // Centripetal Catmull-Rom: no loops or cusps, however uneven the points are.
      var t1 = Knot(p0, p1);
      var t2 = t1 + Knot(p1, p2);
      var t3 = t2 + Knot(p2, p3);
      for (var s = 0; s < steps; s++) {
        var t = Mathf.Lerp(t1, t2, s / (float)steps);
        var a1 = p0.Lerp(p1, t / t1);
        var a2 = p1.Lerp(p2, (t - t1) / (t2 - t1));
        var a3 = p2.Lerp(p3, (t - t2) / (t3 - t2));
        line.Add(a1.Lerp(a2, t / t2).Lerp(a2.Lerp(a3, (t - t1) / (t3 - t1)), (t - t1) / (t2 - t1)));
      }
    }
    if (!closed) { line.Add(control[count - 1]); }
    return line;

    Vector3 Control(int i) {
      if (closed) { return control[((i % count) + count) % count]; }
      if (i < 0) { return (2f * control[0]) - control[1]; }
      return i >= count ? (2f * control[count - 1]) - control[count - 2] : control[i];
    }

    static float Knot(Vector3 a, Vector3 b) => MathF.Max(0.01f, MathF.Sqrt(a.DistanceTo(b)));
  }

  private static Vector3[] Even(List<Vector3> line, bool closed, out float step) {
    var total = 0f;
    var lengths = new float[line.Count + (closed ? 1 : 0)];
    for (var i = 1; i < lengths.Length; i++) {
      total += line[i - 1].DistanceTo(line[i % line.Count]);
      lengths[i] = total;
    }
    var pieces = Math.Max(closed ? 3 : 1, (int)MathF.Round(total / Step));
    step = total / pieces;
    var even = new Vector3[closed ? pieces : pieces + 1];
    var at = 0;
    for (var i = 0; i < even.Length; i++) {
      var wanted = i * step;
      while (at < lengths.Length - 2 && lengths[at + 1] < wanted) { at++; }
      var span = MathF.Max(1e-5f, lengths[at + 1] - lengths[at]);
      even[i] = line[at].Lerp(line[(at + 1) % line.Count], Math.Clamp((wanted - lengths[at]) / span, 0f, 1f));
    }
    return even;
  }
}

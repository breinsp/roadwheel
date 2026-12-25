#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// Where the movable parts of something with wings are, for the eye alone: how it flies does not depend on them.
/// Shares of what each <see cref="SurfaceSpec"/> can do.
/// </summary>
/// <param name="Roll">-1 to 1, for leaning to the right.</param>
/// <param name="Pitch">-1 to 1, for the nose up.</param>
/// <param name="Yaw">-1 to 1, for the nose to the right.</param>
/// <param name="Flaps">0 to 1.</param>
/// <param name="Brake">0 to 1.</param>
public readonly record struct ControlSurfaces(float Roll, float Pitch, float Yaw, float Flaps, float Brake) {
  internal const int ByteSize = 5;
  /// <summary>From the middle to the end in a tenth of a second; flaps and brakes are slower.</summary>
  private const float Quick = 10f, Slow = 1.2f;

  internal ControlSurfaces Toward(ControlSurfaces wanted, float dt) => new(
    Mathf.MoveToward(Roll, wanted.Roll, Quick * dt), Mathf.MoveToward(Pitch, wanted.Pitch, Quick * dt), Mathf.MoveToward(Yaw, wanted.Yaw, Quick * dt),
    Mathf.MoveToward(Flaps, wanted.Flaps, Slow * dt), Mathf.MoveToward(Brake, wanted.Brake, Slow * dt));

  internal static ControlSurfaces Blend(ControlSurfaces a, ControlSurfaces b, float s) => new(
    Mathf.Lerp(a.Roll, b.Roll, s), Mathf.Lerp(a.Pitch, b.Pitch, s), Mathf.Lerp(a.Yaw, b.Yaw, s), Mathf.Lerp(a.Flaps, b.Flaps, s), Mathf.Lerp(a.Brake, b.Brake, s));

  internal void Write(Span<byte> to) {
    (to[0], to[1], to[2], to[3], to[4]) = (Pack(Roll), Pack(Pitch), Pack(Yaw), Pack(Flaps), Pack(Brake));
    static byte Pack(float share) => (byte)(sbyte)MathF.Round((float.IsFinite(share) ? Math.Clamp(share, -1f, 1f) : 0f) * 127f);
  }

  internal static ControlSurfaces Read(ReadOnlySpan<byte> from) {
    return new(Unpack(from[0]), Unpack(from[1]), Unpack(from[2]), MathF.Max(0f, Unpack(from[3])), MathF.Max(0f, Unpack(from[4])));
    static float Unpack(byte share) => MathF.Max(-1f, (sbyte)share / 127f);
  }
}

/// <summary>
/// How a part of something with wings moves: about its front edge, by so many degrees for each control. The rear edge
/// goes the way that has the effect, on either side of the vehicle; a negative number turns it around.
/// </summary>
public sealed record SurfaceSpec {
  /// <summary>An aileron: up on the side it leans to, down on the other.</summary>
  public float Roll { get; init; }
  /// <summary>An elevator behind the wings: up for the nose up.</summary>
  public float Pitch { get; init; }
  /// <summary>A rudder: to the right for the nose to the right.</summary>
  public float Yaw { get; init; }
  /// <summary>A flap: down when it is slow.</summary>
  public float Flaps { get; init; }
  /// <summary>An air brake: down, or up if negative. Two halves of one part can open like that.</summary>
  public float Brake { get; init; }
}

/// <summary>Where a movable part is hinged, worked out from its shape.</summary>
internal readonly record struct Hinge(Vector3 Place, Vector3 Axis, float Up, float Right) {
  /// <summary>
  /// The front edge: of the part's three directions the one that points back most is how deep it is, and the longer
  /// of the others is the hinge.
  /// </summary>
  public static Hinge Of(PartSpec part) {
    var turn = Basis.FromEuler(part.Turn * (MathF.PI / 180f));
    var (low, high) = (part.Size / -2f, part.Size / 2f);
    if (part.Outline is { } outline) {
      (low.X, low.Z, high.X, high.Z) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
      foreach (var corner in outline) {
        (low.X, low.Z) = (MathF.Min(low.X, corner.X), MathF.Min(low.Z, corner.Y));
        (high.X, high.Z) = (MathF.Max(high.X, corner.X), MathF.Max(high.Z, corner.Y));
      }
    }
    var size = high - low;
    var back = 0;
    for (var i = 1; i < 3; i++) {
      if (MathF.Abs(turn[i].Z) > MathF.Abs(turn[back].Z)) { back = i; }
    }
    var (one, other) = ((back + 1) % 3, (back + 2) % 3);
    var axis = turn[size[one] >= size[other] ? one : other];
    var middle = (low + high) / 2f;
    middle[back] = turn[back].Z > 0f ? low[back] : high[back];
    // Which way its rear edge goes when it turns.
    var way = axis.Cross(Vector3.Back);
    return new Hinge(part.Center + (turn * middle), axis, Sign(way.Y), Sign(way.X));
    static float Sign(float share) => MathF.Abs(share) < 0.02f ? 0f : MathF.Sign(share);
  }

  public Basis Turned(SurfaceSpec moves, ControlSurfaces to) {
    var up = (to.Roll * moves.Roll * MathF.Sign(Place.X)) + (to.Pitch * moves.Pitch) - (to.Flaps * moves.Flaps) - (to.Brake * moves.Brake);
    return new Basis(Axis, Mathf.DegToRad((up * Up) + (to.Yaw * moves.Yaw * Right)));
  }
}

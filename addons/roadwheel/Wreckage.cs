#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// What came off a vehicle, flying and then lying around. Only to look at: nothing collides with it, and
/// it costs one ray a tick for each piece that still moves.
/// </summary>
public partial class Wreckage : Node3D {
  private const int Most = 16;
  private const float Gravity = 9.8f, SmallStayFor = 45f;

  private sealed class Piece {
    public required Node3D Node;
    public required Vector3 Half;
    public required bool Stays;
    public Vector3 Velocity, Spin;
    public float Age;
    public bool Rests, Unseen;
  }

  private readonly List<Piece> _pieces = [];
  private Vehicle _vehicle = null!;

  /// <summary>What pieces fall on.</summary>
  public static uint GroundMask { get; set; } = 1;

  internal static Wreckage Create(Vehicle vehicle) => new() { Name = "Wreckage", TopLevel = true, _vehicle = vehicle };

  public override void _Ready() => SetPhysicsProcess(_pieces.Count > 0);

  /// <param name="look">Around its own middle.</param>
  /// <param name="half">Half its size along its own axes, m.</param>
  /// <param name="stays">Lies there until the vehicle is mended, and is always upright or upside down.</param>
  /// <param name="landed">It came off long ago: it is lying there already.</param>
  internal void Throw(Node3D look, Transform3D from, Vector3 half, Vector3 velocity, Vector3 spin, bool stays = false, bool landed = false) {
    if (!stays && _pieces.Count >= Most) {
      look.Free();
      return;
    }
    AddChild(look);
    look.GlobalTransform = from;
    look.ResetPhysicsInterpolation();
    look.Visible = !landed;
    _pieces.Add(new Piece { Node = look, Half = half, Velocity = velocity, Spin = spin, Stays = stays, Unseen = landed });
    SetPhysicsProcess(true);
  }

  public void Clear() {
    foreach (var piece in _pieces) { piece.Node.QueueFree(); }
    _pieces.Clear();
    SetPhysicsProcess(false);
  }

  public override void _PhysicsProcess(double delta) {
    var moving = false;
    for (var i = _pieces.Count - 1; i >= 0; i--) {
      var piece = _pieces[i];
      if (piece.Unseen) {
        // All of its flight at once.
        for (var tick = 0; tick < 900 && !piece.Rests; tick++) { Move(piece, 1f / 60f); }
        piece.Unseen = false;
        piece.Node.Visible = true;
        piece.Node.ResetPhysicsInterpolation();
      }
      if (!piece.Rests) { Move(piece, (float)delta); }
      piece.Age += (float)delta;
      if (!piece.Stays && piece.Age > SmallStayFor) {
        piece.Node.QueueFree();
        _pieces.RemoveAt(i);
        continue;
      }
      moving |= !piece.Rests || !piece.Stays;
    }
    if (!moving) { SetPhysicsProcess(false); }
  }

  private void Move(Piece piece, float dt) {
    piece.Velocity += Vector3.Down * (Gravity * dt);
    var at = piece.Node.GlobalPosition;
    var basis = piece.Node.GlobalBasis;
    var turning = piece.Spin.Length();
    if (turning > 1e-4f) { basis = (new Basis(piece.Spin / turning, turning * dt) * basis).Orthonormalized(); }
    var below = Reach(basis, piece.Half);
    var to = at + (piece.Velocity * dt);
    using var ray = PhysicsRayQueryParameters3D.Create(at, to + (Vector3.Down * below), GroundMask, [_vehicle.GetRid()]);
    using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
    if (hit.Count > 0 && piece.Velocity.Y < 0f) {
      var normal = (Vector3)hit["normal"];
      var into = piece.Velocity.Dot(normal);
      piece.Velocity = ((piece.Velocity - (normal * into)) * 0.55f) - (normal * (into * 0.28f));
      piece.Spin *= 0.45f;
      if (MathF.Abs(into) < 1.6f || piece.Age > 12f) {
        basis = Flat(basis, normal, piece.Half, piece.Stays);
        below = Reach(basis, piece.Half, normal);
        piece.Rests = true;
      }
      to = (Vector3)hit["position"] + (normal * below);
    }
    else if (to.Y < _vehicle.GlobalPosition.Y - 200f) {
      piece.Rests = true;
    }
    piece.Node.GlobalTransform = new Transform3D(basis, to);
  }

  private static float Reach(Basis basis, Vector3 half) => Reach(basis, half, Vector3.Up);

  private static float Reach(Basis basis, Vector3 half, Vector3 up) =>
    (MathF.Abs(basis.X.Dot(up)) * half.X) + (MathF.Abs(basis.Y.Dot(up)) * half.Y) + (MathF.Abs(basis.Z.Dot(up)) * half.Z);

  /// <summary>Lays it on its flat side.</summary>
  private static Basis Flat(Basis basis, Vector3 normal, Vector3 half, bool upright) {
    var axis = basis.Y;
    if (!upright) {
      axis = half.X < half.Y && half.X < half.Z ? basis.X : half.Z < half.Y ? basis.Z : axis;
    }
    if (axis.Dot(normal) < 0f) { axis = -axis; }
    var around = axis.Cross(normal);
    return around.LengthSquared() < 1e-6f ? basis : new Basis(around.Normalized(), axis.AngleTo(normal)) * basis;
  }
}

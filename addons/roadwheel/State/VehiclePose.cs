#nullable enable
namespace Roadwheel;

using System;
using System.Buffers.Binary;
using Godot;

/// <summary>
/// What one sees of a vehicle in one tick, small enough to be sent every tick: about 50 bytes for a
/// tank. It cannot be driven on from; <see cref="VehicleSnapshot"/> can. Made to be reused, so
/// nothing here makes garbage.
/// </summary>
public sealed class VehiclePose {
  private const int FixedSize = 12 + 6 + 6 + 6 + 1 + 2 + 1 + 1;
  private const float SmallestThree = 23169f; // 2^14 * sqrt(2)

  public VehicleSpec Spec { get; }
  public Vector3 Position;
  public Quaternion Rotation = Quaternion.Identity;
  public Vector3 Velocity;
  public Vector3 Spin;
  /// <summary>Where the steering is, -1 to 1.</summary>
  public float Steer;
  /// <summary>rad/s, for the sound.</summary>
  public float EngineSpeed;
  public int Gear;
  /// <summary>How hard the engine works, 0 to 1, for its sound and smoke.</summary>
  public float Load;
  /// <summary>Height of each hub above full droop, m.</summary>
  public readonly float[] Hubs;
  /// <summary>rad/s of each track's sprocket, then of each wheel that is in no track, then of the rotor. With wings, the last is the throttle lever.</summary>
  public readonly float[] Speeds;
  /// <summary>Yaw and pitch of each turret, radians.</summary>
  public readonly Vector2[] Turrets;
  /// <summary>Of something with wings.</summary>
  public ControlSurfaces Surfaces;
  private readonly int _turning;

  public VehiclePose(VehicleSpec spec) {
    Spec = spec;
    var free = 0;
    foreach (var wheel in spec.Wheels) { free += wheel.Track < 0 ? 1 : 0; }
    Hubs = new float[spec.Wheels.Count];
    Speeds = new float[spec.Tracks.Count + free + (spec.Flies ? 1 : 0)];
    Turrets = new Vector2[spec.Turrets.Count];
    foreach (var turret in spec.Turrets) { _turning += turret.Coaxial || turret.Fixed ? 0 : 1; }
  }

  /// <summary>The same for every pose of a vehicle.</summary>
  public int ByteSize => FixedSize + Hubs.Length + (Speeds.Length * 2) + (_turning * 4) + (Spec.Wings is null ? 0 : ControlSurfaces.ByteSize);

  public Transform3D Transform => new(new Basis(Rotation), Position);

  public void CopyFrom(VehiclePose other) {
    (Position, Rotation, Velocity, Spin) = (other.Position, other.Rotation, other.Velocity, other.Spin);
    (Steer, EngineSpeed, Gear, Load) = (other.Steer, other.EngineSpeed, other.Gear, other.Load);
    Surfaces = other.Surfaces;
    other.Hubs.CopyTo(Hubs, 0);
    other.Speeds.CopyTo(Speeds, 0);
    other.Turrets.CopyTo(Turrets, 0);
  }

  /// <summary>Becomes the pose between two others, <paramref name="span"/> seconds apart.</summary>
  /// <param name="share">0 is the first, 1 the second.</param>
  public void Blend(VehiclePose a, VehiclePose b, float share, float span) {
    // A curve that leaves and arrives with the right speed, so a few poses a second look smooth too.
    var (s, s2, s3) = (share, share * share, share * share * share);
    Position = a.Position + ((b.Position - a.Position) * ((3f * s2) - (2f * s3)))
      + (a.Velocity * span * (s3 - (2f * s2) + s)) + (b.Velocity * span * (s3 - s2));
    Rotation = a.Rotation.Slerp(b.Rotation, s).Normalized();
    Velocity = a.Velocity.Lerp(b.Velocity, s);
    Spin = a.Spin.Lerp(b.Spin, s);
    Steer = Mathf.Lerp(a.Steer, b.Steer, s);
    EngineSpeed = Mathf.Lerp(a.EngineSpeed, b.EngineSpeed, s);
    Gear = s < 0.5f ? a.Gear : b.Gear;
    Load = Mathf.Lerp(a.Load, b.Load, s);
    Surfaces = ControlSurfaces.Blend(a.Surfaces, b.Surfaces, s);
    for (var i = 0; i < Hubs.Length; i++) { Hubs[i] = Mathf.Lerp(a.Hubs[i], b.Hubs[i], s); }
    for (var i = 0; i < Speeds.Length; i++) { Speeds[i] = Mathf.Lerp(a.Speeds[i], b.Speeds[i], s); }
    for (var i = 0; i < Turrets.Length; i++) {
      Turrets[i] = new Vector2(Mathf.LerpAngle(a.Turrets[i].X, b.Turrets[i].X, s), Mathf.Lerp(a.Turrets[i].Y, b.Turrets[i].Y, s));
    }
  }

  /// <summary>How far apart two poses are turned, radians. Exact for small angles, unlike a cosine.</summary>
  public float TurnedFrom(VehiclePose other) {
    var (a, b) = (Rotation, other.Rotation);
    return 2f * MathF.Asin(MathF.Min(1f, MathF.Min((a - b).Length(), (a + b).Length()) / 2f)) * 2f;
  }

  /// <summary>Whether it stands still, nothing on it turns, and nobody could tell it from another pose.</summary>
  public bool StandsLike(VehiclePose other) {
    if (Velocity.LengthSquared() > 0.0004f || Spin.LengthSquared() > 0.0004f || Position.DistanceSquaredTo(other.Position) > 1e-6f || TurnedFrom(other) > 1e-3f) { return false; }
    if (MathF.Abs(Steer - other.Steer) > 0.01f || MathF.Abs(EngineSpeed - other.EngineSpeed) > 0.5f || MathF.Abs(Load - other.Load) > 0.01f || Gear != other.Gear || !Surfaces.Equals(other.Surfaces)) { return false; }
    for (var i = 0; i < Speeds.Length; i++) {
      if (MathF.Abs(Speeds[i]) > 0.02f || MathF.Abs(other.Speeds[i]) > 0.02f) { return false; }
    }
    for (var i = 0; i < Hubs.Length; i++) {
      if (MathF.Abs(Hubs[i] - other.Hubs[i]) > 0.001f) { return false; }
    }
    for (var i = 0; i < Turrets.Length; i++) {
      if (Turrets[i].DistanceSquaredTo(other.Turrets[i]) > 1e-6f) { return false; }
    }
    return true;
  }

  /// <summary>Goes on straight for a while.</summary>
  public void Advance(float seconds) {
    Position += Velocity * seconds;
    var turn = Spin.Length() * seconds;
    if (turn > 1e-5f) { Rotation = (new Quaternion(Spin.Normalized(), turn) * Rotation).Normalized(); }
  }

  /// <summary>Writes <see cref="ByteSize"/> bytes.</summary>
  public void Write(Span<byte> to) {
    var at = 0;
    for (var i = 0; i < 3; i++) { BinaryPrimitives.WriteSingleLittleEndian(to[(at + (i * 4))..], Position[i]); }
    at += 12;
    WriteRotation(to[at..]);
    at += 6;
    for (var i = 0; i < 3; i++) {
      BinaryPrimitives.WriteHalfLittleEndian(to[(at + (i * 2))..], (Half)Velocity[i]);
      BinaryPrimitives.WriteHalfLittleEndian(to[(at + 6 + (i * 2))..], (Half)Spin[i]);
    }
    at += 12;
    to[at++] = (byte)(sbyte)MathF.Round(Math.Clamp(Steer, -1f, 1f) * 127f);
    BinaryPrimitives.WriteHalfLittleEndian(to[at..], (Half)EngineSpeed);
    at += 2;
    to[at++] = (byte)(sbyte)Gear;
    to[at++] = (byte)MathF.Round(Math.Clamp(Load, 0f, 1f) * 255f);
    for (var i = 0; i < Hubs.Length; i++) {
      to[at++] = (byte)MathF.Round(Math.Clamp(Hubs[i] / Spec.Wheels[i].Travel, 0f, 1f) * 255f);
    }
    foreach (var speed in Speeds) {
      BinaryPrimitives.WriteHalfLittleEndian(to[at..], (Half)speed);
      at += 2;
    }
    for (var i = 0; i < Turrets.Length; i++) {
      if (Spec.Turrets[i].Coaxial || Spec.Turrets[i].Fixed) { continue; }
      BinaryPrimitives.WriteInt16LittleEndian(to[at..], Angle.Pack(Turrets[i].X));
      BinaryPrimitives.WriteInt16LittleEndian(to[(at + 2)..], Angle.Pack(Turrets[i].Y));
      at += 4;
    }
    if (Spec.Wings is not null) { Surfaces.Write(to[at..]); }
  }

  /// <summary>False, and nothing changed, if these bytes are no pose of this vehicle.</summary>
  public bool TryRead(ReadOnlySpan<byte> from) {
    if (from.Length < ByteSize) { return false; }
    var position = new Vector3(
      BinaryPrimitives.ReadSingleLittleEndian(from), BinaryPrimitives.ReadSingleLittleEndian(from[4..]), BinaryPrimitives.ReadSingleLittleEndian(from[8..]));
    var velocity = ReadHalves(from[18..]);
    var spin = ReadHalves(from[24..]);
    var engine = (float)BinaryPrimitives.ReadHalfLittleEndian(from[31..]);
    var wheels = from[(FixedSize + Hubs.Length)..];
    var fine = position.IsFinite() && velocity.IsFinite() && spin.IsFinite() && float.IsFinite(engine);
    for (var i = 0; i < Speeds.Length; i++) { fine &= Half.IsFinite(BinaryPrimitives.ReadHalfLittleEndian(wheels[(i * 2)..])); }
    if (!fine) { return false; }

    (Position, Velocity, Spin, EngineSpeed) = (position, velocity, spin, engine);
    Rotation = ReadRotation(from[12..]);
    Steer = MathF.Max(-1f, (sbyte)from[30] / 127f);
    Gear = (sbyte)from[33];
    Load = from[34] / 255f;
    for (var i = 0; i < Hubs.Length; i++) { Hubs[i] = from[FixedSize + i] / 255f * Spec.Wheels[i].Travel; }
    for (var i = 0; i < Speeds.Length; i++) { Speeds[i] = (float)BinaryPrimitives.ReadHalfLittleEndian(wheels[(i * 2)..]); }
    var turrets = wheels[(Speeds.Length * 2)..];
    if (Spec.Wings is not null) { Surfaces = ControlSurfaces.Read(turrets[(_turning * 4)..]); }
    for (var (i, at) = (0, 0); i < Turrets.Length; i++) {
      if (Spec.Turrets[i].Coaxial || Spec.Turrets[i].Fixed) { continue; }
      Turrets[i] = new Vector2(
        Angle.Unpack(BinaryPrimitives.ReadInt16LittleEndian(turrets[at..])),
        Angle.Unpack(BinaryPrimitives.ReadInt16LittleEndian(turrets[(at + 2)..])));
      at += 4;
    }
    return true;
  }

  private static Vector3 ReadHalves(ReadOnlySpan<byte> from) => new(
    (float)BinaryPrimitives.ReadHalfLittleEndian(from),
    (float)BinaryPrimitives.ReadHalfLittleEndian(from[2..]),
    (float)BinaryPrimitives.ReadHalfLittleEndian(from[4..]));

  /// <summary>The three smallest parts in 15 bits each, and which one is missing.</summary>
  private void WriteRotation(Span<byte> to) {
    var q = Rotation.Normalized();
    var largest = 0;
    for (var i = 1; i < 4; i++) {
      if (MathF.Abs(q[i]) > MathF.Abs(q[largest])) { largest = i; }
    }
    var sign = q[largest] < 0f ? -1f : 1f;
    var bits = (ulong)largest;
    for (var i = 0; i < 4; i++) {
      if (i == largest) { continue; }
      bits = (bits << 15) | (uint)((int)MathF.Round(Math.Clamp(q[i] * sign * SmallestThree, -16383f, 16383f)) + 16384);
    }
    BinaryPrimitives.WriteUInt32LittleEndian(to, (uint)bits);
    BinaryPrimitives.WriteUInt16LittleEndian(to[4..], (ushort)(bits >> 32));
  }

  private static Quaternion ReadRotation(ReadOnlySpan<byte> from) {
    var bits = BinaryPrimitives.ReadUInt32LittleEndian(from) | ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(from[4..]) << 32);
    var largest = (int)((bits >> 45) & 3);
    var q = default(Quaternion);
    var rest = 1f;
    for (var i = 3; i >= 0; i--) {
      if (i == largest) { continue; }
      q[i] = ((int)(bits & 0x7fff) - 16384) / SmallestThree;
      rest -= q[i] * q[i];
      bits >>= 15;
    }
    q[largest] = MathF.Sqrt(MathF.Max(0f, rest));
    return q.Normalized();
  }
}

#nullable enable
namespace Roadwheel;

using System;
using System.IO;
using Godot;

/// <summary>
/// All state a vehicle needs to carry on from here: for someone who joins, for replays and saved
/// games. Exact, and some hundred bytes; see <see cref="VehiclePose"/> for every tick.
/// </summary>
public sealed record VehicleSnapshot(
  Transform3D Transform,
  Vector3 Velocity,
  Vector3 Spin,
  VehicleInput Input,
  DriveState Drive,
  WheelState[] Wheels,
  float[] TrackSpeeds,
  /// <summary>Yaw, pitch and seconds until it is loaded.</summary>
  Vector3[] Turrets,
  Vector3?[] Aims,
  /// <summary>Who is in each seat, as in <see cref="Crew"/>.</summary>
  long[] Seats
) {
  private const byte Version = 4;

  public VehicleDamage Damage { get; init; }

  public byte[] ToBytes() {
    using var stream = new MemoryStream(512);
    using var to = new BinaryWriter(stream);
    to.Write(Version);
    to.Write((byte)Wheels.Length);
    to.Write((byte)TrackSpeeds.Length);
    to.Write((byte)Turrets.Length);
    to.Write((byte)Seats.Length);
    Write(Transform.Basis.X);
    Write(Transform.Basis.Y);
    Write(Transform.Basis.Z);
    Write(Transform.Origin);
    Write(Velocity);
    Write(Spin);
    to.Write(Input.Drive);
    to.Write(Input.Steer);
    to.Write(Input.Brake);
    to.Write((byte)((Input.Handbrake ? 1 : 0) | (Input.Free ? 2 : 0)));
    to.Write(Input.Climb);
    to.Write(Input.Side);
    to.Write(Drive.EngineSpeed);
    to.Write((sbyte)Drive.Gear);
    to.Write(Drive.ShiftLeft);
    to.Write(Drive.SinceShift);
    to.Write(Drive.Steer);
    to.Write(Drive.RotorSpeed);
    to.Write(Drive.Lift);
    to.Write(Drive.Throttle);
    to.Write(Drive.Flaps);
    foreach (var wheel in Wheels) {
      to.Write(wheel.Speed);
      to.Write(wheel.SteerAngle);
      to.Write(wheel.BendLong);
      to.Write(wheel.BendSide);
      to.Write(wheel.Grounded);
      to.Write(wheel.Expected);
      to.Write(wheel.Step);
      to.Write(wheel.StepSpeed);
      to.Write(wheel.Hub);
    }
    foreach (var speed in TrackSpeeds) { to.Write(speed); }
    for (var i = 0; i < Turrets.Length; i++) {
      Write(Turrets[i]);
      to.Write(Aims[i] is not null);
      Write(Aims[i] ?? Vector3.Zero);
    }
    foreach (var seat in Seats) { to.Write(seat); }
    to.Write(Damage.ToBits());
    to.Flush();
    return stream.ToArray();

    void Write(Vector3 v) {
      to.Write(v.X);
      to.Write(v.Y);
      to.Write(v.Z);
    }
  }

  /// <exception cref="FormatException">The bytes are cut off, or of another version.</exception>
  public static VehicleSnapshot FromBytes(byte[] bytes) {
    using var from = new BinaryReader(new MemoryStream(bytes, writable: false));
    try {
      var version = from.ReadByte();
      // Those before knew no wings, and no rotors, and are the same otherwise.
      if (version is not (2 or 3 or Version)) { throw new FormatException("This state is from another version of Roadwheel."); }
      var wheels = new WheelState[from.ReadByte()];
      var tracks = new float[from.ReadByte()];
      var turrets = new Vector3[from.ReadByte()];
      var seats = new long[from.ReadByte()];
      var aims = new Vector3?[turrets.Length];
      var transform = new Transform3D(new Basis(Vector(), Vector(), Vector()), Vector());
      var (velocity, spin) = (Vector(), Vector());
      var (ahead, steer, brake, held) = (Number(), Number(), Number(), from.ReadByte());
      var input = new VehicleInput(ahead, steer, brake, (held & 1) != 0, Flying(), Flying(), (held & 2) != 0);
      var drive = new DriveState { EngineSpeed = Number(), Gear = from.ReadSByte(), ShiftLeft = Number(), SinceShift = Number(), Steer = Number(), RotorSpeed = Flying(), Lift = Flying(), Throttle = Winged(), Flaps = Winged() };
      float Flying() => version > 2 ? Number() : 0f;
      float Winged() => version > 3 ? Number() : 0f;
      for (var i = 0; i < wheels.Length; i++) {
        wheels[i] = new WheelState {
          Speed = Number(), SteerAngle = Number(), BendLong = Number(), BendSide = Number(), Grounded = from.ReadBoolean(),
          Expected = Number(), Step = Number(), StepSpeed = Number(), Hub = Number(),
        };
      }
      for (var i = 0; i < tracks.Length; i++) { tracks[i] = Number(); }
      for (var i = 0; i < turrets.Length; i++) {
        turrets[i] = Vector();
        var aimed = from.ReadBoolean();
        var aim = Vector();
        aims[i] = aimed ? aim : null;
      }
      for (var i = 0; i < seats.Length; i++) { seats[i] = from.ReadInt64(); }
      return new VehicleSnapshot(transform, velocity, spin, input, drive, wheels, tracks, turrets, aims, seats) { Damage = VehicleDamage.FromBits(from.ReadUInt64()) };
    }
    catch (EndOfStreamException e) {
      throw new FormatException("This state is cut off.", e);
    }

    Vector3 Vector() => new(Number(), Number(), Number());

    float Number() {
      var number = from.ReadSingle();
      // One of these in a rigid body, and it is nowhere for good.
      return float.IsFinite(number) ? number : throw new FormatException("This state is damaged.");
    }
  }
}

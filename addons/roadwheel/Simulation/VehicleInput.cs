#nullable enable
namespace Roadwheel;

using System;
using System.Buffers.Binary;
using Godot;

/// <summary>Where the lever for the wheels of what has wings is.</summary>
public enum WheelLever : byte {
  /// <summary>Nobody has a hand on it: they go in and out by height and speed.</summary>
  Itself,
  Out,
  In,
}

/// <summary>
/// Everything a driver can do in one physics tick. Players, AI and the network all drive a vehicle
/// through this and nothing else.
/// </summary>
/// <param name="Drive">1 forward, -1 backward. Against the direction of travel it brakes first.</param>
/// <param name="Steer">1 right, -1 left.</param>
/// <param name="Brake">0 to 1, on every wheel.</param>
/// <param name="Handbrake">Locks the wheels that have one.</param>
/// <param name="Climb">What flies: 1 up, -1 down, 0 holds its height.</param>
/// <param name="Side">What flies: 1 leans to the right, -1 to the left.</param>
/// <param name="Free">
/// What flies stays as it leans when the pilot lets go, instead of coming level: <paramref name="Drive"/>,
/// <paramref name="Side"/> and <paramref name="Steer"/> say how fast a rotor pitches, rolls and turns, and not how far.
/// </param>
/// <param name="Wheels">
/// What has wings: where its pilot wants the wheels. It is a place of a lever and no press of a button, so a lost input
/// changes nothing. They stay out while the vehicle stands on them.
/// </param>
public readonly record struct VehicleInput(float Drive, float Steer, float Brake = 0f, bool Handbrake = false, float Climb = 0f, float Side = 0f, bool Free = false, WheelLever Wheels = WheelLever.Itself) {
  public static readonly VehicleInput Parked = new(0f, 0f, 0f, true);

  public const int ByteSize = 6;

  public bool IsIdle => Drive == 0f && Steer == 0f && Climb == 0f && Side == 0f;

  /// <summary>
  /// As it arrives after <see cref="Write"/> and <see cref="Read"/>. Whoever predicts has to drive with
  /// this, or the two sides drive a little differently.
  /// </summary>
  public VehicleInput Rounded() {
    Span<byte> bytes = stackalloc byte[ByteSize];
    Write(bytes);
    return Read(bytes);
  }

  public void Write(Span<byte> to) {
    to[0] = (byte)Pack(Drive);
    to[1] = (byte)Pack(Steer);
    to[2] = (byte)MathF.Round((float.IsFinite(Brake) ? Math.Clamp(Brake, 0f, 1f) : 0f) * 255f);
    to[3] = Held;
    to[4] = (byte)Pack(Climb);
    to[5] = (byte)Pack(Side);
  }

  /// <summary>Whatever the bytes are, the result is within its limits.</summary>
  public static VehicleInput Read(ReadOnlySpan<byte> from) =>
    new(Unpack((sbyte)from[0]), Unpack((sbyte)from[1]), from[2] / 255f, (from[3] & 1) != 0, Unpack((sbyte)from[4]), Unpack((sbyte)from[5]), (from[3] & 2) != 0, LeverOf(from[3]));

  /// <summary>What is on or off, as one byte.</summary>
  internal byte Held => (byte)((Handbrake ? 1 : 0) | (Free ? 2 : 0) | ((int)Wheels << 2));
  internal static WheelLever LeverOf(byte held) => ((held >> 2) & 3) switch { 1 => WheelLever.Out, 2 => WheelLever.In, _ => WheelLever.Itself };

  private static sbyte Pack(float value) => (sbyte)MathF.Round((float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0f) * 127f);
  private static float Unpack(sbyte value) => MathF.Max(-1f, value / 127f);
}

/// <summary>Everything a gunner can do in one physics tick. See <see cref="Vehicle.Operate"/>.</summary>
/// <param name="Aim">Direction in the world to turn the gun to; null holds still.</param>
/// <param name="Fire">The trigger is pulled. It fires as soon as the gun is loaded.</param>
/// <param name="Second">The same for the barrel beside it, if there is one.</param>
/// <param name="Other">Which of several beside it <paramref name="Second"/> fires: 0 for the first, up to <see cref="MostOthers"/>.</param>
public readonly record struct GunInput(Vector3? Aim, bool Fire = false, bool Second = false, int Other = 0) {
  public const int ByteSize = 5;
  public const int MostOthers = 7;

  /// <summary>As it arrives after <see cref="Write"/> and <see cref="Read"/>.</summary>
  public GunInput Rounded() {
    Span<byte> bytes = stackalloc byte[ByteSize];
    Write(bytes);
    return Read(bytes);
  }

  public void Write(Span<byte> to) {
    var aims = Aim is { } some && some.IsFinite() && some.LengthSquared() > 1e-9f;
    var aim = aims ? Aim!.Value.Normalized() : Vector3.Forward;
    BinaryPrimitives.WriteInt16LittleEndian(to, Angle.Pack(MathF.Atan2(-aim.X, -aim.Z)));
    BinaryPrimitives.WriteInt16LittleEndian(to[2..], Angle.Pack(MathF.Asin(Math.Clamp(aim.Y, -1f, 1f))));
    to[4] = (byte)((Fire ? 1 : 0) | (aims ? 2 : 0) | (Second ? 4 : 0) | (Math.Clamp(Other, 0, MostOthers) << 3));
  }

  public static GunInput Read(ReadOnlySpan<byte> from) {
    if ((from[4] & 2) == 0) { return new GunInput(null, (from[4] & 1) != 0, (from[4] & 4) != 0, (from[4] >> 3) & MostOthers); }
    var yaw = Angle.Unpack(BinaryPrimitives.ReadInt16LittleEndian(from));
    var pitch = Angle.Unpack(BinaryPrimitives.ReadInt16LittleEndian(from[2..]));
    return new GunInput(
      new Vector3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch)),
      (from[4] & 1) != 0, (from[4] & 4) != 0, (from[4] >> 3) & MostOthers);
  }
}

/// <summary>An angle as two bytes, a tenth of a milliradian apart.</summary>
internal static class Angle {
  public static short Pack(float radians) =>
    (short)MathF.Round((float.IsFinite(radians) ? Math.Clamp(radians / MathF.PI, -1f, 1f) : 0f) * short.MaxValue);
  public static float Unpack(short value) => MathF.Max(-1f, value / (float)short.MaxValue) * MathF.PI;
}

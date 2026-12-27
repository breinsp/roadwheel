#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// For the vehicle a player drives, where another machine has the last word. It runs here at once and
/// remembers where it was after each input; when the other machine says where it really was after one of
/// them, the vehicle now is moved by as much as it was off then. Bodies cannot be simulated again for
/// the ticks in between, so the error itself is carried forward: a wrong place or heading stays, a wrong
/// slide or spin is ended by the tyres.
/// </summary>
public sealed class Prediction {
  private const int Capacity = 128;
  /// <summary>In which time tyres and dampers end most of a slide, a spin or a bounce, s.</summary>
  private const float Settling = 0.1f;
  /// <summary>How long another gear can be a shift that only one has made so far, s.</summary>
  private const float Shifting = 0.6f;

  /// <summary>Up to that much is put right at once however it eases: nobody sees it, m.</summary>
  private const float Unseen = 0.02f;
  /// <summary>What is further off has not slipped, it was put there: that far, m, and what it drives in that time, s.</summary>
  private const float Elsewhere = 2f, ElsewhereFor = 0.1f;

  private readonly Vehicle _vehicle;
  private readonly VehiclePose[] _poses = new VehiclePose[Capacity];
  private readonly uint[] _numbers = new uint[Capacity];
  private readonly VehiclePose _incoming;
  private readonly float _tick;
  private int _first, _count;
  /// <summary>Since which input the gears have differed.</summary>
  private uint? _apart;

  public Prediction(Vehicle vehicle) {
    _vehicle = vehicle;
    _incoming = new VehiclePose(vehicle.Spec);
    _tick = 1f / Engine.PhysicsTicksPerSecond;
    for (var i = 0; i < Capacity; i++) { _poses[i] = new VehiclePose(vehicle.Spec); }
  }

  /// <summary>
  /// Which share of a wrong place and heading each answer puts right. With 1 the vehicle is where it should be
  /// at once, and jumps if that is far away; with 0.1 and 30 answers a second it slides there in half a second.
  /// How fast it goes is put right at once either way, so it does not go on getting worse.
  /// </summary>
  public float Eases { get; init; } = 1f;

  /// <summary>How far off the last answer found it, m.</summary>
  public float Error { get; private set; }

  /// <summary>Forgets everything, as after getting in or being put somewhere else.</summary>
  public void Clear() => (_count, _apart) = (0, null);

  /// <summary>Remembers where the vehicle is now, one physics tick after it got input number so-and-so.</summary>
  public void Record(uint number) {
    if (_count == Capacity) { Drop(1); }
    var at = (_first + _count) % Capacity;
    _numbers[at] = number;
    _vehicle.ReadPose(_poses[at]);
    _count++;
  }

  /// <summary>Takes a pose as it came. False if it is damaged, or of an input that is not remembered.</summary>
  public bool Correct(uint number, ReadOnlySpan<byte> bytes) => _incoming.TryRead(bytes) && Correct(number, _incoming);

  /// <summary>Puts the vehicle right.</summary>
  /// <param name="number">The last input that had been applied.</param>
  /// <param name="truth">Where the vehicle really was one tick later.</param>
  /// <returns>False for an answer that is older than another one, or of an input that is not remembered.</returns>
  public bool Correct(uint number, VehiclePose truth) {
    var index = 0;
    while (index < _count && _numbers[(_first + index) % Capacity] != number) { index++; }
    if (index == _count) { return false; }
    Drop(index);
    var then = _poses[_first];
    Error = then.Position.DistanceTo(truth.Position);
    // Below what a pose can say. Without this a parked vehicle would never come to rest.
    var off = Error > 0.002f || then.TurnedFrom(truth) > 0.002f || then.Velocity.DistanceTo(truth.Velocity) > 0.03f;
    if (off) {
      var share = Error > Elsewhere + (truth.Velocity.Length() * ElsewhereFor) ? 1f : Math.Clamp(MathF.Max(Eases, Unseen / MathF.Max(Error, Unseen)), 0f, 1f);
      var error = new Deviation(then, truth, share);
      for (var i = 1; i < _count; i++) {
        var pose = _poses[(_first + i) % Capacity];
        error.Remove(i * _tick, ref pose.Position, ref pose.Rotation, ref pose.Velocity, ref pose.Spin);
      }
      _vehicle.Correct(error, (_count - 1) * _tick);
    }
    // A lever stays where it was put, so an input that got lost would be felt for good.
    if (_vehicle.Spec.Wings is not null) {
      var moved = truth.Speeds[^1] - then.Speeds[^1];
      if (MathF.Abs(moved) > 0.002f) {
        for (var i = 1; i < _count; i++) { _poses[(_first + i) % Capacity].Speeds[^1] += moved; }
        _vehicle.Sim.Drive.Throttle = Math.Clamp(_vehicle.Sim.Drive.Throttle + moved, 0f, 1f);
      }
    }
    TakeGear(number, then.Gear, truth.Gear);
    // The poses left are as good as if they had been right from here on.
    Drop(1);
    _vehicle.TakeTurrets(truth);
    return true;
  }

  /// <summary>Up a hill either of two gears may do, so after a shift that only one of them made they would stay apart. With wings it is whether the wheels are out, where a bump may be felt by one of them only.</summary>
  private void TakeGear(uint number, int then, int truth) {
    if (then == truth) { _apart = null; return; }
    _apart ??= number;
    if ((number - _apart.Value) * _tick < Shifting) { return; }
    _apart = null;
    for (var i = 1; i < _count; i++) { _poses[(_first + i) % Capacity].Gear = truth; }
    (_vehicle.Sim.Drive.Gear, _vehicle.Sim.Drive.SinceShift) = (truth, 0f);
  }

  private void Drop(int poses) {
    _first = (_first + poses) % Capacity;
    _count -= poses;
  }

  /// <summary>How wrong a vehicle was, and what becomes of that.</summary>
  internal readonly struct Deviation {
    private readonly Vector3 _pivot, _place, _kept, _fading, _spin, _forward;
    private readonly Quaternion _turn;
    private readonly bool _grounded;

    /// <summary>With a share of less than 1 the poses are moved by as much as the vehicle, so the next answer finds what is left.</summary>
    public Deviation(VehiclePose then, VehiclePose truth, float share = 1f) {
      (_pivot, _place) = (then.Position, then.Position.Lerp(truth.Position, share));
      _turn = (truth.Rotation * then.Rotation.Inverse()).Normalized();
      if (share < 1f) { _turn = Quaternion.Identity.Slerp(_turn, share).Normalized(); }
      _forward = truth.Rotation * Vector3.Forward;
      var speed = truth.Velocity - (_turn * then.Velocity);
      _spin = truth.Spin - (_turn * then.Spin);
      foreach (var hub in truth.Hubs) { _grounded |= hub > 0f; }
      // In the air nothing ends a slide; on the ground only the speed ahead lasts.
      _kept = _grounded ? _forward * speed.Dot(_forward) : speed;
      _fading = speed - _kept;
    }

    public void Remove(float later, ref Vector3 position, ref Quaternion rotation, ref Vector3 velocity, ref Vector3 spin) {
      var left = _grounded ? MathF.Exp(-later / Settling) : 1f;
      // For how long it went on at full strength, all in all.
      var lasted = _grounded ? Settling * (1f - left) : later;
      var more = _spin * lasted;
      var angle = more.Length();
      var turn = angle > 1e-6f ? new Quaternion(more / angle, angle) * _turn : _turn;
      position = _place + (_turn * (position - _pivot)) + (_kept * later) + (_fading * lasted);
      rotation = (turn * rotation).Normalized();
      velocity = (turn * velocity) + _kept + (_fading * left);
      spin = (turn * spin) + (_spin * left);
    }
  }
}

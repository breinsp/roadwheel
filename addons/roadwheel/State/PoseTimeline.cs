#nullable enable
namespace Roadwheel;

using System;

/// <summary>
/// The last poses of a vehicle that is simulated elsewhere, played back a little late so that there
/// is nearly always one on either side to blend. Missing ones are bridged; if none come at all, the
/// vehicle goes on straight for a moment and then waits.
/// </summary>
public sealed class PoseTimeline {
  private const int Capacity = 32;
  /// <summary>Further off than this, the clock jumps instead of hurrying.</summary>
  private const double Resync = 15d;

  private readonly VehiclePose[] _poses = new VehiclePose[Capacity];
  private readonly uint[] _ticks = new uint[Capacity];
  private readonly VehiclePose _incoming;
  private int _count, _newest = -1;
  /// <summary>Ticks behind the newest pose; negative is ahead of it.</summary>
  private double _behind;
  /// <summary>How far off the wanted delay on average; it swings with every pose that arrives.</summary>
  private double _off;

  /// <summary>How late to play, in ticks. More hides a worse connection; at least one gap between two poses.</summary>
  public double Delay { get; set; } = 3d;
  /// <summary>How long to go on without news, in ticks.</summary>
  public double Coast { get; set; } = 8d;
  public double TicksPerSecond { get; set; }

  public PoseTimeline(VehicleSpec spec, double ticksPerSecond = 60d) {
    TicksPerSecond = ticksPerSecond;
    _incoming = new VehiclePose(spec);
    for (var i = 0; i < Capacity; i++) { _poses[i] = new VehiclePose(spec); }
  }

  public bool IsEmpty => _count == 0;
  public uint NewestTick => IsEmpty ? 0u : _ticks[_newest];
  /// <summary>How far the picture is behind the newest pose, s.</summary>
  public double Lag => _behind / TicksPerSecond;

  public void Clear() => (_count, _newest) = (0, -1);

  /// <summary>Takes a pose as it came. False if it is damaged, or not newer than the last.</summary>
  public bool Push(uint tick, ReadOnlySpan<byte> bytes) => _incoming.TryRead(bytes) && Push(tick, _incoming);

  /// <summary>Copies a pose. False if it is not newer than the last one.</summary>
  public bool Push(uint tick, VehiclePose pose) {
    // The difference stays right when the count starts over at zero.
    var step = IsEmpty ? 0 : (int)(tick - NewestTick);
    if (!IsEmpty && step <= 0) { return false; }
    (_behind, _off) = IsEmpty ? (Delay, 0d) : (_behind + step, _off);
    _newest = (_newest + 1) % Capacity;
    _ticks[_newest] = tick;
    _poses[_newest].CopyFrom(pose);
    _count = Math.Min(_count + 1, Capacity);
    return true;
  }

  /// <summary>Lets time pass and writes what is to be seen now. False without any pose.</summary>
  public bool Advance(double seconds, VehiclePose into) {
    if (IsEmpty) { return false; }
    var off = _behind - Delay;
    var ticks = seconds * TicksPerSecond;
    if (off > Resync) { (_behind, _off) = (Delay, 0d); }
    else {
      // Runs up to a tenth faster or slower to get back to the wanted delay.
      _off += (off - _off) * Math.Min(1d, ticks * 0.02d);
      _behind = Math.Max(_behind - (ticks * (1d + Math.Clamp(_off * 0.01d, -0.1d, 0.1d))), -Coast);
    }

    var last = _poses[_newest];
    if (_behind <= 0d) {
      into.CopyFrom(last);
      into.Advance((float)(-_behind / TicksPerSecond));
      return true;
    }
    var later = _newest;
    for (var i = 1; i < _count; i++) {
      var earlier = (_newest - i + Capacity) % Capacity;
      var age = (uint)(NewestTick - _ticks[earlier]);
      if (age < _behind) {
        later = earlier;
        continue;
      }
      var (a, b) = (_poses[earlier], _poses[later]);
      var gap = age - (uint)(NewestTick - _ticks[later]);
      var span = (float)(gap / TicksPerSecond);
      var far = 2f + (2f * span * MathF.Max(a.Velocity.Length(), b.Velocity.Length()));
      // It was put somewhere else, so there is nothing in between.
      if (a.Position.DistanceSquaredTo(b.Position) > far * far) { into.CopyFrom(b); }
      else { into.Blend(a, b, (float)((age - _behind) / gap), span); }
      return true;
    }
    into.CopyFrom(_poses[later]);
    return true;
  }
}

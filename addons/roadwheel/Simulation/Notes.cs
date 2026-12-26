#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

/// <summary>
/// Eight notes at once, for gears and turbines. Each strays a little by itself: held quite still, they would be an organ.
/// How high they are and how loud is set anew every few samples only, which is all that can be heard of it.
/// </summary>
internal sealed class Notes {
  /// <summary>Samples from one <see cref="Set"/> to the next.</summary>
  private const int Every = 8;

  private readonly float _follows, _bends, _swells;
  private Vector256<float> _phases, _strays, _steps, _swell = Vector256<float>.One;
  private uint _seed;
  private int _left;

  /// <param name="follows">How quickly a note strays, as a share for each sample.</param>
  /// <param name="bends">How far that changes how high it is.</param>
  /// <param name="swells">And how loud.</param>
  public Notes(uint seed, float follows, float bends, float swells) => (_seed, _follows, _bends, _swells) = (seed, follows * Every, bends, swells);

  /// <summary>Whether it is time to say again how high they are.</summary>
  public bool IsDue => _left == 0;

  /// <param name="hertz">How high each of them is.</param>
  public void Set(Vector256<float> hertz) {
    _left = Every;
    // As wide as it would be with one draw for each sample.
    var draws = Vector256.Create(Draw(), Draw(), Draw(), Draw(), Draw(), Draw(), Draw(), Draw()) * (1f / MathF.Sqrt(Every));
    _strays += (draws - _strays) * _follows;
    _steps = hertz * (Vector256<float>.One + (_strays * _bends)) * (1f / VehicleVoice.Rate);
    _swell = Vector256<float>.One + (_strays * _swells);
  }

  /// <summary>One sample of each, -1 to 1.</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public Vector256<float> Next() {
    _left--;
    _phases += _steps;
    // As in VehicleVoice.Sine.
    _phases -= Vector256.Floor(_phases + Vector256.Create(0.5f));
    var wave = (_phases * 8f) - (_phases * Vector256.Abs(_phases) * 16f);
    return wave * (Vector256.Create(0.775f) + (Vector256.Abs(wave) * 0.225f)) * _swell;
  }

  private float Draw() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

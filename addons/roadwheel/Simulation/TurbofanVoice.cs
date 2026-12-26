#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using static VehicleVoice;

/// <summary>
/// The engines of a fighter: one large one, or two smaller ones that are never quite in tune. A fan howls ahead of it
/// and buzzes like a saw at full power, and behind it the gas is so fast that it tears and crackles. The burner
/// lights with a thud, one engine after the other, and is so deep that it carries for kilometers. No Godot in here.
/// </summary>
internal sealed class TurbofanVoice {
  /// <summary>How high the notes are at full power, Hz: the fans and their overtones, then what drives them.</summary>
  private static readonly Vector256<float>
    _one = Vector256.Create(610f, 1220f, 1830f, 2440f, 3350f, 4180f, 5230f, 6900f),
    _two = Vector256.Create(790f, 803f, 1580f, 1606f, 3150f, 3190f, 5400f, 7300f),
    _loudOne = Vector256.Create(0.020f, 0.030f, 0.016f, 0.018f, 0.042f, 0.020f, 0.016f, 0.006f),
    _loudTwo = Vector256.Create(0.016f, 0.015f, 0.022f, 0.021f, 0.034f, 0.032f, 0.020f, 0.008f);

  private readonly bool _twin, _burner;
  /// <summary>Two smaller nozzles are brighter than a large one.</summary>
  private readonly float _bright, _low;
  private readonly Notes _notes = new(88675123, 0.0009f, 0.3f, 13f);
  private readonly float[] _teeth = new float[17];
  private uint _seed = 362436069;
  private float _shaft, _buzz, _wander, _roar, _roarSlow, _hiss;
  private float _tear, _tearSlow, _deep, _deepSlow, _crackle, _boom, _boomSlow, _flutter, _lit, _litToo, _thud, _throb;

  public TurbofanVoice(bool twin, bool burner) {
    (_twin, _burner) = (twin, burner);
    (_bright, _low) = twin ? (1.35f, 0.75f) : (1f, 1.15f);
    // No blade is quite like the next, which is why a fan does not only whistle at full power.
    for (var i = 0; i < _teeth.Length; i++) { _teeth[i] = 0.5f + (0.5f * Noise()); }
  }

  /// <summary>How strongly the burner of a jet burns at a power, 0 to 1.</summary>
  public static float Burns(float load) => Math.Clamp((load - 0.86f) * 10f, 0f, 1f);

  /// <summary>One sample of what goes ahead.</summary>
  /// <param name="spool">0 to 1, how fast it turns.</param>
  /// <param name="load">0 to 1, the power it has.</param>
  /// <param name="burns">The part of it that is gas, which goes behind as well.</param>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public float Ahead(float noise, float spool, float load, out float burns) {
    burns = 0f;
    if (spool < 0.01f) { return 0f; }
    _wander += (noise - _wander) * 0.0006f;
    if (_notes.IsDue) { _notes.Set((_twin ? _two : _one) * Vector256.Create(Vector128.Create(0.25f + (0.75f * spool)), Vector128.Create(0.42f + (0.58f * spool)))); }
    var whine = Vector256.Dot(_notes.Next(), _twin ? _loudTwo : _loudOne);

    // The tips of the blades get faster than sound: each sends a small shock ahead.
    _shaft = Turn(_shaft, (_twin ? 172f : 131f) * (0.25f + (0.75f * spool)) * (1f + (0.2f * _wander)));
    var tooth = _shaft * _teeth.Length;
    var blade = Math.Min((int)tooth, _teeth.Length - 1);
    _buzz += (((0.5f - (tooth - blade)) * _teeth[blade]) - _buzz) * 0.6f;
    var buzz = _buzz * Math.Clamp((spool - 0.62f) * 3.2f, 0f, 1f) * 0.15f;

    _roar += (noise - _roar) * (0.06f + (0.12f * spool));
    _roarSlow += (_roar - _roarSlow) * 0.035f;
    _hiss += (noise - _hiss) * 0.6f;
    burns = (_roar - _roarSlow) * (0.5f + (0.9f * load)) * (1f + (9f * _wander)) * (0.3f + (0.7f * spool));
    return ((whine + buzz) * (0.35f + (0.65f * spool))) + burns + ((_hiss - _roar) * spool * 0.07f);
  }

  /// <summary>One sample of the gas behind it.</summary>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public float Behind(float noise, float spool, float load) {
    if (spool < 0.01f) { return 0f; }
    _deep += (noise - _deep) * (0.022f + (0.05f * load)) * _bright;
    _deepSlow += (_deep - _deepSlow) * 0.007f;
    var roar = _deep - _deepSlow;
    // Over it, what makes it sharp.
    _tear += (noise - _tear) * MathF.Min(0.6f, (0.14f + (0.24f * load)) * _bright);
    _tearSlow += (_tear - _tearSlow) * 0.09f;
    var tear = _tear - _tearSlow;
    // Waves so strong that they stand up steeply, now and then.
    _crackle += ((MathF.Max(0f, roar - 0.10f) * noise) - _crackle) * 0.65f;

    // The second engine lights a moment after the first.
    // Never quite out: numbers too small to be told from nothing take a processor far longer.
    var wanted = _burner ? MathF.Max(1e-9f, Burns(load)) : 0f;
    _lit += (wanted - _lit) * 0.0009f;
    _litToo += ((_twin ? _lit : wanted) - _litToo) * (_twin ? 0.00022f : 0.0009f);
    var lit = 0.5f * (_lit + _litToo);
    _thud += (lit - _thud) * 0.00025f;
    // It burns in gusts, a dozen a second and none like another.
    _flutter += (Noise() - _flutter) * 0.004f;
    _boom += (noise - _boom) * 0.015f * _bright;
    _boomSlow += (_boom - _boomSlow) * 0.0035f;
    var boom = (_boom - _boomSlow) * ((3.4f * lit) + (9f * MathF.Max(0f, lit - _thud))) * (1f + Math.Clamp(9f * _flutter, -0.6f, 0.6f));

    // Two that do not turn at quite the same speed swell and fade against each other, which one hears for kilometers.
    if (_twin) { _throb = Turn(_throb, 1.1f + (0.5f * load) + (60f * _wander)); }
    var throbs = _twin ? 1f + (0.32f * Sine(_throb)) : 1f;

    var strong = load * MathF.Sqrt(load);
    // It dies away with the turbine.
    return 0.8f * MathF.Min(1f, spool * 4f) * ((((roar * (0.3f + (2.3f * strong) + (0.9f * lit))) + (boom * _low)) * throbs)
      + (tear * ((0.07f + (0.6f * strong)) * (1f + (0.3f * lit)))) + (_crackle * strong * (3.6f + (4.6f * lit))));
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

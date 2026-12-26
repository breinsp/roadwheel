#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using static VehicleVoice;

/// <summary>
/// What a jet sounds like to whoever sits in it. Its roar stays behind: what comes through the frame is a growl, over
/// which the turbines sing. The air conditioning hisses, the air rushes along the canopy, more than anything else once
/// it is fast, and everything shakes when the wings are near what they can bear. No Godot in here.
/// </summary>
internal sealed class JetCabin {
  // The fans in front, and what drives them, Hz at full power, and how loud. Its two engines never turn at quite the same speed.
  private static readonly Vector256<float>
    _hertz = Vector256.Create(412f, 416.3f, 824f, 1236f, 1730f, 1743f, 3460f, 5190f),
    _loud = Vector256.Create(0.026f, 0.024f, 0.010f, 0.005f, 0.0085f, 0.0080f, 0.0035f, 0.0015f),
    // One large engine, and two fast ones.
    _hertzOne = Vector256.Create(305f, 610f, 915f, 1220f, 2440f, 3350f, 4180f, 6900f),
    _loudOne = Vector256.Create(0.030f, 0.026f, 0.008f, 0.012f, 0.0085f, 0.0110f, 0.0040f, 0.0015f),
    _hertzTwo = Vector256.Create(395f, 401.5f, 790f, 803f, 1580f, 1606f, 3150f, 3190f),
    _loudTwo = Vector256.Create(0.022f, 0.021f, 0.018f, 0.017f, 0.0080f, 0.0075f, 0.0080f, 0.0075f);

  private readonly Notes _notes = new(88675123, 0.0008f, 0.25f, 12f);
  private readonly Vector256<float> _notesAt, _notesLoud;
  private readonly bool _burner;
  private readonly float _near, _kick;
  private Ring _panel = Ring.At(265f, 0.012f), _panel2 = Ring.At(910f, 0.006f), _frame = Ring.At(58f, 0.03f);
  private uint _seed = 521288629;
  private float _air, _strain, _inside, _airStep, _strainStep, _insideStep, _on;
  private float _pink0, _pink1, _pink2, _growl, _growl2, _growlSlow, _rush, _rush2, _rushSlow, _hiss, _gust, _gustSlow, _shakes, _shake, _shakeSlow, _knock, _lit, _thud;

  public JetCabin(EngineKind kind, bool burner) {
    _burner = burner;
    _kick = kind is EngineKind.Turbofan or EngineKind.TwinTurbofan ? 0.3f : 0f;
    // A large engine right behind the seat shakes it more.
    _near = kind switch { EngineKind.Turbofan => 1.35f, EngineKind.TwinTurbofan => 1.2f, _ => 1f };
    (_notesAt, _notesLoud) = kind switch { EngineKind.Turbofan => (_hertzOne, _loudOne), EngineKind.TwinTurbofan => (_hertzTwo, _loudTwo), _ => (_hertz, _loud) };
  }

  /// <summary>How far one sits in it, at this sample.</summary>
  public float Inside => _inside;

  /// <summary>Whether nobody sits in it, or no air goes by.</summary>
  public bool IsStill(in VoiceInput input) => (input.Inside <= 0f && _inside <= 0f) || (input.Air < 1f && _air < 1f);

  /// <summary>What it does during the next piece. False if nobody sits in it.</summary>
  public bool Begin(int samples, in VoiceInput input) {
    _airStep = (Math.Clamp(input.Air, 0f, 500f) - _air) / samples;
    _strainStep = (Math.Clamp(input.Sink, 0f, 1f) - _strain) / samples;
    _insideStep = (Math.Clamp(input.Inside, 0f, 1f) - _inside) / samples;
    // Whoever gets in while it burns has not heard it light.
    if (_inside <= 0f && _burner) { _lit = _thud = MathF.Max(1e-9f, TurbofanVoice.Burns(input.Load)); }
    return input.Inside > 0f || _inside > 0f;
  }

  /// <summary>One sample.</summary>
  /// <param name="spool">0 to 1, how fast its turbines turn.</param>
  /// <param name="load">0 to 1, the power it has.</param>
  /// <param name="wheels">What its wheels and its starter make.</param>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public float Next(float spool, float load, float wheels) {
    (_air, _strain) = (MathF.Max(0f, _air + _airStep), Math.Clamp(_strain + _strainStep, 0f, 1f));
    _inside = Math.Clamp(_inside + _insideStep, 0f, 1f);
    var noise = Noise();
    // Noise with as much in each octave as in the next.
    _pink0 = (0.99765f * _pink0) + (noise * 0.0990460f);
    _pink1 = (0.96300f * _pink1) + (noise * 0.2965164f);
    _pink2 = (0.57000f * _pink2) + (noise * 1.0526913f);
    var pink = _pink0 + _pink1 + _pink2 + (noise * 0.1848f);
    _gust += (Noise() - _gust) * 0.0004f;
    _gustSlow += (_gust - _gustSlow) * 0.0006f;

    // The gas behind it, through ten metres of metal.
    var burns = _burner ? MathF.Max(1e-9f, TurbofanVoice.Burns(load)) : 0f;
    _lit += (burns - _lit) * 0.0012f;
    // It lights with a kick.
    _thud += (_lit - _thud) * 0.0003f;
    var kicks = MathF.Max(0f, _lit - _thud);
    _growl += (pink - _growl) * (0.022f + (0.022f * load));
    _growl2 += (_growl - _growl2) * 0.09f;
    _growlSlow += (_growl2 - _growlSlow) * 0.005f;
    var growl = (_growl2 - _growlSlow) * spool * (0.11f + (0.12f * load) + (0.12f * _lit) + (_kick * kicks)) * _near * (1f + (14f * _gust * (0.4f + _lit)));

    var whines = 0f;
    if (spool > 0.01f) {
      if (_notes.IsDue) {
        // The fans slow down more than what drives them.
        _notes.Set(_notesAt * Vector256.Create(Vector128.Create(0.2f + (0.8f * spool)), Vector128.Create(0.45f + (0.55f * spool))));
      }
      whines = Vector256.Dot(_notes.Next(), _notesLoud) * MathF.Min(1f, spool * 2f) * (1.1f + (0.5f * load));
    }

    // The faster, the louder and the higher.
    var fast = MathF.Min(1.6f, _air / 200f);
    _rush += (pink - _rush) * (0.05f + (0.16f * fast));
    _rush2 += (_rush - _rush2) * (0.12f + (0.3f * fast));
    _rushSlow += (_rush2 - _rushSlow) * 0.016f;
    var rush = (_rush2 - _rushSlow) * fast * MathF.Min(1f, fast * 1.4f) * 0.25f * (1f + Math.Clamp((9f * _gust) + (14f * _gustSlow), -0.5f, 0.5f));

    // Cold air out of the nozzles, for as long as an engine runs.
    _on += (MathF.Min(1f, spool * 3f) - _on) * 0.00006f;
    _hiss += (pink - _hiss) * 0.45f;
    var hiss = (_hiss - _rush) * 0.04f * _on;

    // Air that leaves the wings hits the tail in lumps, a dozen a second and none like another, and all that is screwed on answers.
    var shaking = _strain * _strain * MathF.Min(1f, _air / 60f);
    _shakes += (Noise() - _shakes) * 0.0045f;
    _shake += (_shakes - _shake) * 0.0045f;
    _shakeSlow += (_shake - _shakeSlow) * 0.0009f;
    var lump = Math.Clamp((_shake - _shakeSlow) * 34f, -1.5f, 1.5f);
    // Never quite nothing: numbers too small to be told from it take a processor far longer.
    var strikes = MathF.Max(1e-9f, (MathF.Abs(lump) - 0.25f) * shaking);
    _knock += ((strikes * noise) - _knock) * 0.3f;
    var buffets = (_frame.Next(strikes * _growl * 0.10f) * 0.09f) + ((_growl2 - _growlSlow) * strikes * 0.42f)
      + (_panel.Next(_knock) * 0.075f) + (_panel2.Next(_knock) * 0.03f) + (_rush2 * strikes * 0.10f);

    return ((growl + whines + rush + hiss + buffets) * 0.85f) + (wheels * 0.45f);
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

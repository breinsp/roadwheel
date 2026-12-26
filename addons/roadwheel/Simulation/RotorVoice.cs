#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using static VehicleVoice;

/// <summary>
/// The sound of a helicopter: its blades, its small rotor, its turbines and the gears between them, from outside and
/// from the cockpit. The blades work harder the more they carry, which makes them louder and slows them down for a
/// moment, until the turbines have caught up. Measured against recordings. No Godot in here.
/// </summary>
internal sealed class RotorVoice {
  // Where the teeth of its gears meet, and then its turbines turn, Hz, and how loud that is in the cockpit and outside.
  private static readonly Vector256<float>
    _usual = Vector256.Create(467f, 934f, 1410f, 2115f, 2790f, 2826f, 4640f, 5580f),
    _in = Vector256.Create(0.016f, 0.009f, 0.006f, 0.0025f, 0.0025f, 0.002f, 0.001f, 0.0004f),
    _out = Vector256.Create(0.012f, 0.020f, 0.018f, 0.012f, 0.011f, 0.010f, 0.009f, 0.006f);

  /// <summary>What notes they make here, at full speed.</summary>
  private readonly Vector256<float> _hertz;
  private readonly float _blades, _tailBlades, _hitFades, _hitRises, _deepens;
  private readonly float[] _trim, _tailTrim, _tailGaps;
  // What is deeper than this is lost from its small rotor, and how loud the rest is.
  private readonly float _tailCut, _tailLoud;
  private readonly Notes _notes = new(362436069, 0.0012f, 0.35f, 14f);
  private Vector256<float> _loudIn, _loudOut;
  private Ring _slap, _slap2, _panel, _panel2, _frame;
  private uint _seed = 88172645;
  private float _turns, _sink, _air, _inside, _turnStep, _sinkStep, _airStep, _insideStep;
  private float _blade, _beats = 1f, _late = 1f, _hits, _blow, _blowSlow, _slapped, _snap, _snapped, _snapSlow, _rushes, _thump, _thumpSlow;
  private int _passes, _tailPasses;
  private float _tail, _tailBeats = 1f, _tailBlow, _tailSlow, _tailHit, _buzzes, _padded;
  private float _pink0, _pink1, _pink2, _wash, _washSlow, _hush, _wind, _windSlow, _hum, _humSlow, _drift, _gust, _carries, _shakes, _burnt;

  public RotorVoice(RotorSpec rotor) {
    // Blades that pass in a second, at full speed.
    _blades = rotor.Speed * rotor.Blades / MathF.Tau;
    // Five times as fast as the large one, or faster if it is so small that its tips would be slow.
    _tailBlades = rotor.TailRadius > 0f ? MathF.Max(rotor.Speed * 5f, MathF.Min(200f / rotor.TailRadius, 320f)) * rotor.TailBlades / MathF.Tau : 0f;
    _hertz = _usual * (1f + (0.38f * Lightness(rotor)));
    for (var i = 0; i < Math.Min(4, rotor.Gears.Count); i++) { _hertz = _hertz.WithElement(i, rotor.Gears[i]); }
    // Large blades are deeper.
    _deepens = MathF.Sqrt(8f / rotor.Radius);
    (_slap, _slap2) = (Ring.At(420f * _deepens, 0.003f), Ring.At(260f * _deepens, 0.004f));
    // The floor, and what is screwed to the walls.
    (_frame, _panel, _panel2) = (Ring.At(74f * _deepens, 0.02f), Ring.At(310f, 0.009f), Ring.At(1270f, 0.005f));
    (_hitFades, _hitRises) = (MathF.Exp(-_deepens / (0.0035f * Rate)), 0.045f * _deepens);
    _trim = Uneven(rotor.Blades, 0.2f);
    _tailTrim = Uneven(rotor.TailBlades, 0.15f);
    // Crossed pairs growl higher than even blades hum.
    (_tailCut, _tailLoud) = rotor.TailAngle > 0f ? (0.055f, 0.85f) : (0.012f, 0.42f);
    // How long until the next one, 1 when they are even. Pairs that cross like scissors growl: their blows add up at three
    // and four times what a pair makes, and nearly cancel each other at five times.
    _tailGaps = new float[_tailTrim.Length];
    for (var i = 0; i < _tailGaps.Length; i++) {
      var next = i + 1 < _tailGaps.Length ? rotor.TailTurn(i + 1) : MathF.Tau;
      _tailGaps[i] = (next - rotor.TailTurn(i)) * _tailGaps.Length / MathF.Tau;
    }
  }

  /// <summary>1 for a small helicopter for a few people, 0 from the size of a transport on.</summary>
  public static float Lightness(RotorSpec rotor) => Math.Clamp((6.5f - rotor.Radius) / 2.3f, 0f, 1f);

  /// <summary>Whether it stands still, and is to.</summary>
  public bool Stands(in VoiceInput input) => input.Rotor < 0.02f && _turns < 0.02f;

  /// <summary>What it does during the next piece.</summary>
  public void Begin(int samples, in VoiceInput input) {
    _turnStep = (Math.Clamp(input.Rotor, 0f, 1.2f) - _turns) / samples;
    _sinkStep = (Math.Clamp(input.Sink, 0f, 1f) - _sink) / samples;
    _airStep = (Math.Clamp(input.Air, 0f, 150f) - _air) / samples;
    _insideStep = (Math.Clamp(input.Inside, 0f, 1f) - _inside) / samples;
  }

  /// <summary>One sample, without the slap of its blades, which goes ahead of it.</summary>
  /// <param name="noise">-1 to 1.</param>
  /// <param name="starts">What else is to be heard: the starter, and the turbine as it runs up.</param>
  /// <param name="burns">The gas of the turbine.</param>
  /// <param name="load">0 to 1, how much the blades carry.</param>
  /// <param name="slap">The slap of the blades. In the cockpit there is none.</param>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public float Next(float noise, float starts, float burns, float load, out float slap) {
    slap = 0f;
    // On the way down to nothing, rounding may lead past it.
    (_turns, _sink) = (MathF.Max(0f, _turns + _turnStep), MathF.Max(0f, _sink + _sinkStep));
    (_air, _inside) = (MathF.Max(0f, _air + _airStep), Math.Clamp(_inside + _insideStep, 0f, 1f));
    // One hears the turbines run up until the blades are louder.
    var full = MathF.Min(1f, _turns);
    var runsUp = 0.5f - (0.36f * full);
    var (startsInside, burnsInside) = (0.42f - (0.36f * full), 0.25f * (1f - full));
    if (_turns < 0.02f) { return ((starts + burns) * runsUp * (1f - _inside)) + (((starts * startsInside) + (burns * burnsInside)) * 1.2f * _inside); }

    // Pulled up hard, the blades slow down for a second, and the turbines work to get them back.
    _carries += (load - _carries) * (1f / (0.9f * Rate));
    var pulls = Math.Clamp(load - _carries, -0.4f, 0.4f);
    var speed = _turns * (1f - (0.11f * pulls));
    var works = Math.Clamp(load + (pulls * 0.8f), 0f, 1.2f);
    // Between hovering and flying it flies out of its own wash, and shakes; and again near the fastest it can.
    var leaves = MathF.Max(0f, 1f - (MathF.Abs(_air - 11f) / 8f));
    var fast = Math.Clamp((_air - 45f) / 35f, 0f, 1f);
    _shakes += (Math.Clamp((0.8f * leaves) + (0.5f * fast) + (0.9f * _sink) + (1.6f * MathF.Abs(pulls)), 0f, 1.4f) - _shakes) * 0.0004f;

    _blade += _blades * speed * _late / Rate;
    if (_blade >= 1f) {
      _blade -= 1f;
      _passes = (_passes + 1) % _trim.Length;
      _late = 1f + (0.012f * Noise());
      _beats = MathF.Max(0.25f, _trim[_passes] + (0.4f * Noise()));
      (_hits, _snap) = (1f, _beats);
    }
    // A blow is a push and a pull right after it, so that it does not hum. The more a blade carries, the harder it is.
    _hits *= _hitFades;
    _blow += ((_hits * _beats) - _blow) * _hitRises * (0.35f + (0.65f * full)) * (1f + (0.5f * works) + (0.8f * fast));
    _blowSlow += (_blow - _blowSlow) * 0.022f;
    var blow = _blow - _blowSlow;
    _slapped += ((_hits * _hits * _hits * _beats) - _slapped) * 0.3f;
    // The faster the blade that comes forward, the steeper the wave it pushes ahead: a crack, over in three milliseconds.
    _snap *= 0.972f;
    _snapped += ((_snap * (0.85f + (0.4f * noise))) - _snapped) * 0.4f;
    _snapSlow += (_snapped - _snapSlow) * 0.09f;
    // The rush comes a little before the blade and goes a little after it.
    var after = MathF.Min(_blade, 1f - _blade) * (_blade > 0.5f ? 1.3f : 1f);
    var near = MathF.Max(0f, 1f - (after * 3.2f));
    _rushes += ((near * near * _beats) - _rushes) * 0.01f;

    // The small rotor: as many blows, five times as fast, which is a buzz.
    _tail += _tailBlades * speed * (1f + _drift) / (_tailGaps[_tailPasses] * Rate);
    if (_tail >= 1f) {
      _tail -= 1f;
      _tailPasses = (_tailPasses + 1) % _tailTrim.Length;
      _tailBeats = _tailTrim[_tailPasses] + (0.12f * Noise());
      _tailHit = 1f;
    }
    _tailHit *= 0.982f;
    _tailBlow += ((_tailHit * _tailBeats) - _tailBlow) * 0.13f;
    _tailSlow += (_tailBlow - _tailSlow) * _tailCut;
    var buzz = (_tailBlow - _tailSlow) * (0.6f + (0.5f * works));

    // Noise with as much in each octave as in the next.
    _pink0 = (0.99765f * _pink0) + (noise * 0.0990460f);
    _pink1 = (0.96300f * _pink1) + (noise * 0.2965164f);
    _pink2 = (0.57000f * _pink2) + (noise * 1.0526913f);
    var pink = _pink0 + _pink1 + _pink2 + (noise * 0.1848f);
    _wash += (pink - _wash) * 0.16f;
    _washSlow += (_wash - _washSlow) * 0.03f;
    _hush += (pink - _hush) * 0.42f;
    var (deep, high) = (_wash - _washSlow, _hush - _wash);
    _drift += (noise - _drift) * 0.00004f;
    _gust += (Noise() - _gust) * 0.00025f;

    // Slow blades still sweep by to be heard.
    var strong = _turns * MathF.Sqrt(_turns) * (0.3f + (0.9f * MathF.Min(1.1f, works)));
    var (outside, inside) = (0f, 0f);
    var whines = Whine(speed, works, out var cabin);

    if (_inside < 0.999f) {
      // Now a little louder and now a little less, as the wind carries it.
      var carried = 1f + Math.Clamp(_drift * 60f, -0.3f, 0.3f);
      var air = (deep * (0.055f + (0.27f * _rushes))) + (high * (0.045f + ((0.09f + (0.05f * works) + (0.12f * _sink)) * _rushes)));
      var slaps = (_slap.Next(_slapped * noise) * (0.1f + (0.25f * works * fast) + (0.32f * _sink))) + (_slap2.Next(_slapped * _slapped) * (0.03f + (0.08f * fast) + (0.12f * _sink)));
      var cracks = 0.12f + (0.75f * Math.Clamp((_air - 12f) / 40f, 0f, 1f)) + (0.3f * fast) + (0.35f * _sink);
      slap = strong * (_snapped - _snapSlow) * cracks * (1f - _inside);
      outside = (strong * carried * 1.65f * ((blow * (0.66f + (0.3f * _sink))) + slaps + air + (buzz * _tailLoud)))
        + (starts * runsUp) + (burns * (0.5f - (0.28f * full) + (0.2f * full * works))) + (whines * full);
    }

    if (_inside > 0.001f) {
      // The steps of the blades come through the frame, deep, and everything loose answers.
      _thump += (((_hits * _hits * _beats) + (0.25f * blow)) - _thump) * 0.05f;
      _thumpSlow += (_thump - _thumpSlow) * 0.022f;
      var thump = _thump - _thumpSlow;
      var hit = _slapped * noise * _shakes;
      var rattles = (_panel.Next(hit) * 0.07f) + (_panel2.Next(hit) * 0.014f) + (_frame.Next(_slapped * 0.3f) * (0.03f + (0.035f * _shakes)));
      // The air along the glass: nothing in a hover, and most of what one hears at full speed.
      _wind += (pink - _wind) * (0.1f + (0.1f * fast));
      _windSlow += (_wind - _windSlow) * 0.02f;
      var rushes = MathF.Min(1.3f, _air / 80f);
      var beats = 0.3f + (2.4f * _rushes);
      var wind = (_wind - _windSlow) * rushes * rushes * (0.17f + (4f * _gust)) * (0.5f + (0.5f * beats));
      // Turbines and gears over one's head.
      _hum += (pink - _hum) * 0.06f;
      _humSlow += (_hum - _humSlow) * 0.014f;
      _buzzes += ((buzz * _tailLoud) - _buzzes) * 0.09f;
      _burnt += (burns - _burnt) * 0.12f;
      var roar = ((_hum - _humSlow) * (0.12f + (0.13f * works)) * (0.6f + (0.4f * beats))) + (_burnt * (0.06f + (0.14f * works)) * beats);
      var noises = (strong * ((thump * (0.55f + (0.3f * _shakes))) + rattles + (_buzzes * 0.4f) + (((deep * 0.2f) + (high * 0.015f)) * _rushes)))
        + (full * roar) + (cabin * full * (0.6f + (0.4f * beats)));
      // The padding of the cabin swallows what is high.
      _padded += (noises - _padded) * 0.2f;
      inside = (_padded * 1.1f) + wind + (starts * startsInside) + (burns * burnsInside);
    }
    return outside + (((inside * 1.2f) - outside) * _inside);
  }

  /// <summary>The song of its gears and turbines.</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Whine(float speed, float works, out float cabin) {
    if (_notes.IsDue) {
      // The gears turn with the blades. The turbines turn faster the more there is to do.
      static Vector256<float> Both(float gears, float turbines) => Vector256.Create(Vector128.Create(gears), Vector128.Create(turbines));
      _notes.Set(_hertz * Both(speed, 0.45f + (0.47f * MathF.Min(1f, speed)) + (0.1f * works)));
      _loudIn = _in * Both(0.35f + (0.9f * works), 0.6f + (0.6f * works));
      _loudOut = _out * Both(0.4f + (0.6f * works), 0.7f + (0.5f * works));
    }
    var waves = _notes.Next();
    cabin = Vector256.Dot(waves, _loudIn);
    return Vector256.Dot(waves, _loudOut);
  }

  private float[] Uneven(int count, float how) {
    var trim = new float[Math.Max(1, count)];
    for (var i = 0; i < trim.Length; i++) { trim[i] = 1f + (how * Noise()); }
    return trim;
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

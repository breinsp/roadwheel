#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using static VehicleVoice;

/// <summary>
/// What runs on tracks, below its engine. Both belts turn at a speed of their own. Each of their links falls on the
/// ground, is run over by the road wheels and bites into the sprocket: steel on steel, some of it worn and loose, so
/// that a belt has a pattern that comes round again. Its upper half slaps on the rollers, the final drives howl, and
/// where it is dragged round a bend it squeals. The weight of it all makes the ground rumble, and with the lowest notes
/// of the engine that is a growl one hears long before one sees it. No Godot in here.
/// </summary>
internal sealed class TrackVoice {
  /// <summary>One belt, whose links ring at eight frequencies at once.</summary>
  private sealed class Belt {
    public readonly float[] Links;
    public readonly Vector256<float> Turns, Fades, Gains;
    public Vector256<float> Now, Before;
    public float At, Strike, Lands, Joint, Speed, Step;
    public int Link, Wheel;

    public Belt(int links, float higher, Func<float> noise) {
      Links = new float[links];
      for (var i = 0; i < links; i++) {
        var worn = (noise() * 0.5f) + 0.5f;
        // Most lie well, a few are loose.
        Links[i] = 0.24f + (0.3f * worn * worn) + (worn > 0.87f ? 1.1f + (12f * (worn - 0.87f)) : 0f);
      }
      var (turns, fades, gains) = (new float[8], new float[8], new float[8]);
      for (var i = 0; i < 8; i++) {
        var hertz = MathF.Min(_hertz[i] * higher * (1f + (0.04f * noise())), Rate * 0.42f);
        var fade = MathF.Exp(-MathF.PI * hertz / _rings[i] / Rate);
        var turn = MathF.Tau * hertz / Rate;
        (turns[i], fades[i], gains[i]) = (2f * fade * MathF.Cos(turn), -fade * fade, MathF.Sin(turn) * _loud[i]);
      }
      (Turns, Fades, Gains) = (Vector256.Create(turns), Vector256.Create(fades), Vector256.Create(gains));
    }
  }

  // A plate of steel as thick as a hand: no two of its notes fit together, and none lasts long enough to be a bell.
  private static readonly float[] _hertz = [205f, 347f, 561f, 893f, 1370f, 2090f, 3150f, 4700f];
  private static readonly float[] _rings = [7f, 9f, 12f, 16f, 20f, 23f, 24f, 20f];
  private static readonly float[] _loud = [0.34f, 0.32f, 0.33f, 0.34f, 0.30f, 0.26f, 0.19f, 0.10f];
  // Of the crankshaft: the halves are what makes it growl.
  private static readonly Vector256<float>
    _orders = Vector256.Create(1.5f, 2f, 2.5f, 3f, 3.5f, 4.5f, 6f, 7.5f),
    _depth = Vector256.Create(0.80f, 0.55f, 0.65f, 1.0f, 0.55f, 0.75f, 0.60f, 0.25f),
    // A turbine has no pistons to growl higher up, and its whine is there to be heard.
    _deepOnly = Vector256.Create(0.80f, 0.55f, 0.65f, 1.0f, 0.55f, 0.75f, 0.22f, 0.08f);

  private readonly Belt[] _belts;
  private readonly Notes _growls = new(2654435769, 0.0035f, 0.10f, 7f), _howls = new(1597334677, 0.0015f, 0.05f, 5f);
  private readonly float _weight, _pitch, _teeth, _howl, _depths;
  private readonly bool _turbine;
  private uint _seed = 362436069;
  private float _speed, _slip, _inside, _speedStep, _slipStep, _insideStep;
  private float _ground, _ground2, _groundSlow, _scrape, _scrapeSlow, _sway, _slaps, _slap, _slapSlow;
  private float _squeal, _squeals, _squealAt, _squealFor, _squealSwell, _rough, _engine, _shut, _shut2;
  private Ring _skirt = Ring.At(168f, 0.02f), _skirt2 = Ring.At(415f, 0.012f), _hull = Ring.At(74f, 0.022f);

  /// <summary>How far one sits in it, at this sample.</summary>
  public float Inside => _inside;

  public TrackVoice(VehicleSpec spec) {
    _weight = Weight(spec);
    _turbine = spec.Engine.Kind == EngineKind.Turbine;
    _pitch = 0.13f + (0.06f * _weight);
    // The heavier, the thicker the links and the lower they ring.
    var higher = 1.45f - (0.5f * _weight);
    _belts = [new Belt(96 - (int)(16f * _weight), higher, Noise), new Belt(95 - (int)(16f * _weight), higher * 1.07f, Noise)];
    _belts[1].At = 0.37f;
    _teeth = _turbine ? 14f : 9f;
    _howl = _turbine ? 0.055f : 0.022f;
    _depths = 0.10f + (0.12f * _weight);
  }

  /// <summary>0 for the lightest there is on tracks, 1 for a battle tank.</summary>
  public static float Weight(VehicleSpec spec) => Math.Clamp((spec.Mass - 10000f) / 45000f, 0f, 1f);

  /// <summary>What it does during the next piece.</summary>
  public void Begin(int samples, in VoiceInput input) {
    _speedStep = (MathF.Abs(input.Speed) - _speed) / samples;
    // Each at a speed of its own: in a bend one of them may stand, on the spot they run against each other.
    for (var b = 0; b < _belts.Length; b++) {
      var speed = b == 0 ? input.Belt : input.OtherBelt;
      _belts[b].Step = ((speed < 0f ? MathF.Abs(input.Speed) : speed) - _belts[b].Speed) / samples;
    }
    _slipStep = (Math.Clamp(input.Slip, 0f, 1f) - _slip) / samples;
    _insideStep = (Math.Clamp(input.Inside, 0f, 1f) - _inside) / samples;
  }

  /// <summary>One sample.</summary>
  /// <param name="engine">What the engine makes.</param>
  /// <param name="rpm">Speed of its crankshaft.</param>
  /// <param name="load">0 to 1, how far the throttle is open.</param>
  /// <param name="burns">Whether it runs, 0 to 1.</param>
  /// <param name="grit">0 is a smooth road, 1 loose stones.</param>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public float Next(float engine, float rpm, float load, float burns, float grit) {
    _speed = MathF.Max(0f, _speed + _speedStep);
    _slip = Math.Clamp(_slip + _slipStep, 0f, 1f);
    _inside = Math.Clamp(_inside + _insideStep, 0f, 1f);
    var noise = Noise();
    var (clatter, joints) = (0f, 0f);
    var rolls = _speed > 0.1f;
    var fast = MathF.Min(1.3f, _speed / 11f);
    _sway += (noise - _sway) * 0.0004f;
    for (var b = 0; b < _belts.Length; b++) {
      var belt = _belts[b];
      belt.Speed = MathF.Max(0f, belt.Speed + belt.Step);
      var runs = MathF.Min(1.3f, belt.Speed / 11f);
      if (belt.Speed > 0.1f) {
        // Slowly, each link falls by itself; fast, they are thrown.
        var hard = 0.42f + (0.58f * runs);
        // No two belts are worn alike, or they would fall into step.
        belt.At += belt.Speed * (b == 0 ? 1.012f : 0.988f) / _pitch / Rate;
        if (belt.At >= 1f) {
          belt.At -= 1f;
          belt.Link = belt.Link + 1 == belt.Links.Length ? 0 : belt.Link + 1;
          belt.Wheel = 0;
          belt.Strike += belt.Links[belt.Link] * hard * (0.8f + (0.3f * Noise()));
          belt.Joint = 1f;
        }
        else if (belt.Wheel < 3 && belt.At > 0.24f * (belt.Wheel + 1)) {
          // The road wheels run over other links meanwhile.
          belt.Wheel++;
          belt.Strike += belt.Links[(belt.Link + (belt.Wheel * 11)) % belt.Links.Length] * hard * 0.22f * (0.7f + (0.6f * Noise()));
        }
      }
      // Never quite nothing, here and below: numbers too small to be told from it take a processor far longer.
      belt.Strike = MathF.Max(1e-9f, belt.Strike * 0.962f);
      belt.Joint = MathF.Max(1e-9f, belt.Joint * 0.9965f);
      joints += belt.Joint;
      belt.Lands += ((belt.Strike * (0.25f + noise)) - belt.Lands) * 0.62f;
      // Between two blows steel still grinds on steel.
      var hit = belt.Lands + (noise * runs * (0.022f + (0.05f * _slip)));
      var next = (belt.Gains * hit) + (belt.Turns * belt.Now) + (belt.Fades * belt.Before);
      (belt.Before, belt.Now) = (belt.Now, next);
      clatter += Vector256.Sum(next);
    }

    // The upper half of the belts slaps against rollers and skirts, a few times a second and never quite in time.
    _slaps -= rolls ? (1.2f + (6.5f * fast)) / Rate : 0f;
    if (_slaps <= 0f) {
      _slaps += 0.55f + ((Noise() + 1f) * 0.5f);
      _slap += fast * (0.55f + (0.45f * Noise()));
    }
    _slap = MathF.Max(1e-9f, _slap * 0.9915f);
    _slapSlow += ((_slap * noise) - _slapSlow) * 0.30f;
    var slaps = ((_skirt.Next(_slapSlow) * 0.21f) + (_skirt2.Next(_slapSlow) * 0.15f)) * (0.7f + (0.3f * _weight));

    // Tons that roll over earth, in time with the links.
    _ground += (noise - _ground) * 0.034f;
    _ground2 += (_ground - _ground2) * 0.050f;
    _groundSlow += (_ground2 - _groundSlow) * 0.0075f;
    var earth = (_ground2 - _groundSlow) * MathF.Min(1.2f, _speed / 7f) * (0.45f + (0.55f * joints)) * (1.2f + (1.7f * _weight)) * (1f + (14f * _sway));
    _scrape += (noise - _scrape) * 0.42f;
    _scrapeSlow += (_scrape - _scrapeSlow) * 0.16f;
    var stones = (_scrape - _scrapeSlow) * fast * (0.05f + (0.09f * grit)) * (0.5f + (0.5f * joints));

    var howls = 0f;
    if (rolls) {
      if (_howls.IsDue) {
        var teeth = _speed / _pitch * _teeth;
        _howls.Set(Vector256.Create(teeth, teeth * 1.013f, teeth * 2f, teeth * 2.026f, teeth * 4f, teeth * 4.05f, teeth * 6f, teeth * 0.5f));
      }
      howls = Vector256.Dot(_howls.Next(), Vector256.Create(0.55f, 0.45f, 0.8f, 0.6f, 0.35f, 0.3f, 0.2f, 0.5f)) * _howl * MathF.Min(1f, _speed / 6f);
    }

    var tracks = (clatter * (0.21f + (0.12f * _weight))) + slaps + stones + howls + Squeals(noise, rolls, fast, grit);

    // Below the engine: what is left of it over a kilometer.
    var growl = 0f;
    if (burns > 0.01f) {
      if (_growls.IsDue) { _growls.Set(_orders * ((_turbine ? 19f + (13f * load) : MathF.Max(rpm, 200f) / 60f) * (1f + (0.4f * _sway)))); }
      growl = Vector256.Dot(_growls.Next(), _turbine ? _deepOnly : _depth) * _depths * (0.24f + (0.76f * load)) * burns * (_turbine ? 1.1f : 1f);
      growl += (_ground2 - _groundSlow) * burns * (_turbine ? 0.2f + (0.3f * load) : 0.3f + (1.8f * load)) * (0.7f + (0.9f * _weight));
    }

    var outside = (engine * 0.5f) + (tracks * 1.15f) + ((earth + growl) * 0.5f);
    if (_inside <= 0f) { return outside; }

    // Through plates as thick as an arm: the hull hums with it, the engine is behind a wall, and the links beat right below the feet.
    _engine += (engine - _engine) * 0.16f;
    _shut += (tracks - _shut) * 0.34f;
    _shut2 += (_shut - _shut2) * 0.60f;
    var inside = (_engine * 0.5f) + (_shut2 * 1.5f) + ((earth + growl) * 0.36f) + (_hull.Next((_slapSlow * 0.35f) + (joints * _ground2 * fast * 0.5f)) * 0.10f);
    return outside + ((inside - outside) * MathF.Min(1f, _inside * 1.3f));
  }

  /// <summary>
  /// A dry pin that sticks and slips: a moment of it now and then on the way, and hardly an end of it in a bend. It is
  /// rough, and wanders, or it would be a whistle.
  /// </summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Squeals(float noise, bool rolls, float fast, float grit) {
    _squealFor -= 1f / Rate;
    if (_squealFor <= 0f) {
      var often = rolls ? 0.35f + (7f * _slip) : 0f;
      // Asked every fiftieth of a second.
      var begins = ((Noise() + 1f) * 0.5f) < often / 50f;
      _squealFor = begins ? 0.12f + (0.22f * (Noise() + 1f)) + (0.2f * _slip) : 0.02f;
      _squeals = begins ? 0.35f + (0.3f * (Noise() + 1f)) + (0.3f * _slip) : 0f;
      if (begins) { _squealAt = (640f + (330f * (Noise() + 1f))) * (1.35f - (0.45f * _weight)); }
    }
    _squealSwell += ((_squeals * MathF.Min(1f, 0.3f + (_speed / 4f))) - _squealSwell) * 0.0011f;
    _squealSwell = MathF.Max(1e-9f, _squealSwell);
    if (_squealSwell < 0.002f) { return 0f; }
    _rough += (noise - _rough) * 0.02f;
    _squeal = Turn(_squeal, _squealAt * (1f + (0.55f * _rough) + (0.06f * fast)));
    var wave = Sine(_squeal);
    var torn = wave * wave * wave;
    return _squealSwell * (1f - (0.4f * grit)) * ((0.14f * wave) + (0.26f * torn) + (0.16f * Sine(_squeal * 2f)) + (0.09f * Sine(_squeal * 3f))) * (0.7f + (2.2f * MathF.Abs(_rough)));
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

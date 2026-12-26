#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using static VehicleVoice;

/// <summary>
/// What runs on tracks, below its engine. Both belts turn at a speed of their own. Each of their links falls on the
/// ground and is run over by the road wheels. In recordings of real tanks that is no clang: every link is a soft burst
/// of noise, some hundredths of a second long, about as loud as the one before and as far from it. At a crawl one can
/// count them, faster they flow into a heavy rustle. None of them rings, and nothing squeals, not even as they brake.
/// The final drives hum below. The weight of it all makes the ground rumble, and with the lowest notes of the engine
/// that is a growl one hears long before one sees it. No Godot in here.
/// </summary>
internal sealed class TrackVoice {
  /// <summary>One belt. Its noise is coloured by eight wide bands at once.</summary>
  private sealed class Belt {
    public readonly float[] Links;
    public readonly Vector256<float> Turns, Fades, Gains;
    public Vector256<float> Now, Before;
    public float At, Next = 1f, Strike, Swell, Joint, Speed, Step, Dies = 0.99f;
    public int Link;

    public Belt(int links, float higher, Func<float> noise) {
      Links = new float[links];
      // Some a bit more worn than others, in stretches rather than one by one, or it would rattle.
      var worn = 0f;
      for (var i = 0; i < links; i++) {
        worn += (noise() - worn) * 0.3f;
        Links[i] = 1f + (0.45f * worn) + (0.08f * noise());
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

  // How a heavy belt is coloured. The bands are so wide that nothing in them is a note.
  private static readonly float[] _hertz = [150f, 270f, 470f, 780f, 1250f, 1950f, 2900f, 4200f];
  private static readonly float[] _rings = [1.6f, 1.5f, 1.4f, 1.4f, 1.4f, 1.4f, 1.4f, 1.4f];
  private static readonly float[] _loud = [0.075f, 0.105f, 0.120f, 0.110f, 0.092f, 0.076f, 0.054f, 0.026f];
  // Of the crankshaft: the halves are what makes it growl.
  private static readonly Vector256<float>
    _orders = Vector256.Create(1.5f, 2f, 2.5f, 3f, 3.5f, 4.5f, 6f, 7.5f),
    _depth = Vector256.Create(0.80f, 0.55f, 0.65f, 1.0f, 0.55f, 0.75f, 0.60f, 0.25f),
    // A turbine has no pistons to growl higher up, and its whine is there to be heard.
    _deepOnly = Vector256.Create(0.80f, 0.55f, 0.65f, 1.0f, 0.55f, 0.75f, 0.22f, 0.08f);

  private readonly Belt[] _belts;
  private readonly Notes _growls = new(2654435769, 0.0035f, 0.10f, 7f), _howls = new(1597334677, 0.0015f, 0.05f, 5f);
  private readonly float _weight, _pitch, _teeth, _howl, _depths, _dies;
  private readonly bool _turbine;
  private uint _seed = 362436069;
  private float _speed, _slip, _inside, _speedStep, _slipStep, _insideStep;
  private float _ground, _ground2, _groundSlow, _scrape, _scrapeSlow, _sway;
  private float _engine, _shut, _shut2;
  private Ring _hull = Ring.At(74f, 0.022f);

  /// <summary>How far one sits in it, at this sample.</summary>
  public float Inside => _inside;

  public TrackVoice(VehicleSpec spec) {
    _weight = Weight(spec);
    _turbine = spec.Engine.Kind == EngineKind.Turbine;
    _pitch = 0.13f + (0.06f * _weight);
    // The heavier, the thicker the links and the lower they ring.
    var higher = 1.3f - (0.35f * _weight);
    _belts = [new Belt(96 - (int)(16f * _weight), higher, Noise), new Belt(95 - (int)(16f * _weight), higher * 1.07f, Noise)];
    _belts[1].At = 0.37f;
    _teeth = _turbine ? 14f : 9f;
    _howl = _turbine ? 0.016f : 0.010f;
    // The heavier a link, the longer it takes to lie still.
    _dies = 0.012f + (0.006f * _weight);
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
      // Fast, the next link cuts it short: they are to be heard as a beat, however quick, and not as a hiss.
      _belts[b].Dies = MathF.Exp(-1f / (Rate * MathF.Min(_dies, 0.42f * _pitch / MathF.Max(1f, _belts[b].Speed))));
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
        // No two belts are worn alike, or they would fall into step.
        belt.At += belt.Speed * (b == 0 ? 1.012f : 0.988f) / _pitch / Rate;
        if (belt.At >= belt.Next) {
          belt.At -= belt.Next;
          belt.Next = 1f + (0.07f * Noise());
          belt.Link = belt.Link + 1 == belt.Links.Length ? 0 : belt.Link + 1;
          // Fast, there are more of them, and each has less time to fall.
          belt.Strike += belt.Links[belt.Link] * (1.15f - (0.10f * runs));
          belt.Joint = 1f;
        }
      }
      // Never quite nothing, here and below: numbers too small to be told from it take a processor far longer.
      belt.Strike = MathF.Max(1e-9f, belt.Strike * belt.Dies);
      belt.Joint = MathF.Max(1e-9f, belt.Joint * 0.9965f);
      joints += belt.Joint;
      // It swells in some thousandths of a second: steel on earth, no hammer.
      belt.Swell += (belt.Strike - belt.Swell) * 0.03f;
      // The road wheels roll over all the others meanwhile, and in a bend it scrapes.
      var hit = noise * (belt.Swell + (runs * (0.12f + (0.30f * _slip))));
      var next = (belt.Gains * hit) + (belt.Turns * belt.Now) + (belt.Fades * belt.Before);
      (belt.Before, belt.Now) = (belt.Now, next);
      clatter += Vector256.Sum(next);
    }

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
        _howls.Set(Vector256.Create(teeth, teeth * 1.013f, teeth * 2f, teeth * 2.026f, teeth * 0.5f, teeth * 0.506f, teeth * 1.5f, teeth * 0.25f));
      }
      howls = Vector256.Dot(_howls.Next(), Vector256.Create(0.6f, 0.5f, 0.2f, 0.15f, 0.7f, 0.6f, 0.2f, 0.5f)) * _howl * MathF.Min(1f, _speed / 6f);
    }

    var tracks = (clatter * (0.21f + (0.12f * _weight))) + stones + howls;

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
    var inside = (_engine * 0.5f) + (_shut2 * 1.5f) + ((earth + growl) * 0.36f) + (_hull.Next((joints * _ground2 * fast * 0.5f) + (noise * 1e-9f)) * 0.10f);
    return outside + ((inside - outside) * MathF.Min(1f, _inside * 1.3f));
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

#nullable enable
namespace Roadwheel;

using System;
using System.Runtime.CompilerServices;

/// <summary>What a vehicle does while a piece of its sound is made.</summary>
/// <param name="Running">Whether the engine is on. It starts and dies away by itself.</param>
/// <param name="Rpm">Speed of the crankshaft.</param>
/// <param name="Load">0 to 1, how far the throttle is open.</param>
/// <param name="Speed">Of wheels or tracks over the ground, m/s.</param>
/// <param name="Slip">0 to 1, how much the tires squeal, or the tracks, dragged round a bend.</param>
/// <param name="Grit">0 is a smooth road, 1 loose stones.</param>
/// <param name="Rotor">0 to 1, how fast its rotor turns.</param>
/// <param name="Sink">0 to 1, how much its blades cut through their own wake: coming down, or in a tight bend.</param>
public readonly record struct VoiceInput(bool Running, float Rpm, float Load, float Speed, float Slip, float Grit, float Rotor = 0f, float Sink = 0f);

/// <summary>
/// The sound of a vehicle, worked out from what makes it. Cylinders fire in turn and push a pulse into
/// their exhaust pipe, which runs to the open end and is thrown back, so that the length of the pipe
/// can be heard. The gas roars as it rushes out. Each stroke, valve and gear strikes the block, which
/// rings at many frequencies; the intake and the fan hiss, the turbo spools up behind the load. No two
/// strokes are alike: a real engine repeats itself by a third or so. A gas turbine whines and roars.
/// Below it all, tires or the links of a track. No Godot in here.
/// </summary>
public sealed class VehicleVoice {
  public const int Rate = 22050;

  private const float HotGas = 480f;  // speed of sound in the pipe, m/s
  private const float Starter = 0.75f;  // s

  /// <summary>Two poles that ring at a frequency.</summary>
  private struct Ring {
    private float _a, _b, _gain, _y1, _y2;

    public static Ring At(float hertz, float seconds) {
      var r = MathF.Exp(-1f / (seconds * Rate));
      var turn = MathF.Tau * MathF.Min(hertz, Rate * 0.45f) / Rate;
      return new Ring { _a = 2f * r * MathF.Cos(turn), _b = -r * r, _gain = MathF.Sin(turn) };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float hit) {
      var y = (_gain * hit) + (_a * _y1) + (_b * _y2);
      (_y2, _y1) = (_y1, y);
      return y;
    }
  }

  private sealed class Pipe(int length) {
    private readonly float[] _wave = new float[Math.Max(2, length)];
    private int _at;
    private float _end, _slow, _fast;

    /// <summary>The valves let out some more gas.</summary>
    public void Blow(float strength) {
      _slow += strength;
      _fast += strength;
    }

    /// <summary>How much gas is on its way out right now.</summary>
    public float Flow => _slow - _fast;

    /// <summary>What leaves the open end.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float slowFades, float fastFades) {
      (_slow, _fast) = (_slow * slowFades, _fast * fastFades);
      var arrives = _wave[_at];
      // An open end throws a wave back upside down, the high ones less.
      _end += (arrives - _end) * 0.45f;
      _wave[_at] = _slow - _fast - (_end * 0.62f);
      _at = _at + 1 == _wave.Length ? 0 : _at + 1;
      return arrives;
    }
  }

  private static readonly float[] _tones = [310f, 540f, 860f, 1350f, 2050f, 3000f];
  private static readonly float[] _loud = [0.05f, 0.09f, 0.12f, 0.14f, 0.15f, 0.12f];
  private static readonly float[] _clanks = [0.053f, 0.067f, 0.065f, 0.041f];

  private readonly EngineSpec _engine;
  private readonly Pipe[] _pipes;
  private readonly float[] _trim;
  private readonly bool _diesel, _turbine;
  private readonly float _size, _link, _growl, _heavy;
  private uint _seed = 2463534242;
  private readonly Ring[] _block;
  private Ring _plate;
  private readonly Ring[] _clank = [Ring.At(235f, 0.03f), Ring.At(520f, 0.022f), Ring.At(1180f, 0.014f), Ring.At(2350f, 0.007f)];
  private Ring _squeak = Ring.At(1420f, 0.045f), _squeak2 = Ring.At(2130f, 0.03f);
  private float _cycle, _rpm, _load, _spool, _speed, _slip, _starting;
  private int _next;
  private float _muffler, _muffler2, _rumbleSlow, _rush, _rushSlow, _air, _airSlow, _hit, _untilClatter;
  private float _roar, _roarSlow, _hiss, _wander, _tire, _tireSlow;
  private readonly float _blades, _tailBlades;
  private Ring _slap, _slap2;
  private readonly float[] _bladeTrim = [1f];
  private readonly float _hitFades, _hitRises;
  private float _rotor, _sink, _blade, _tail, _beats = 1f, _late = 1f, _wash, _washSlow, _hits, _blow, _blowSlow, _slapped, _rushes, _pink0, _pink1, _pink2, _drift, _hush;
  private int _passes;
  private readonly bool _jet, _burner;
  private float _deep, _deepSlow, _crackle, _burns;
  private float _whine, _whine2, _starter, _squeal, _links, _strike, _lands, _trembles;

  /// <summary>Speed of the crankshaft as it sounds: it takes a moment to start and to stop.</summary>
  public float Rpm => _rpm;

  /// <summary>Nothing to hear, and nothing to make.</summary>
  public bool IsSilent { get; private set; } = true;

  public VehicleVoice(VehicleSpec spec) {
    _engine = spec.Engine;
    _turbine = _engine.Kind == EngineKind.Turbine;
    _diesel = _engine.Kind == EngineKind.Diesel;
    // By the torque of each cylinder: big ones are slow and deep.
    var cylinders = Math.Max(1, _engine.Cylinders);
    _size = Math.Clamp(MathF.Pow(_engine.PeakTorque / cylinders / 60f, 0.33f), 0.6f, 2.2f);
    _link = spec.IsTracked ? 0.16f : 0f;
    _growl = _engine.Growl;
    // Pistons are louder than a turbine, and tracks are to be heard over either.
    _heavy = _turbine ? 1f : 1.6f;
    var length = Math.Clamp(spec.Size.Z * 0.55f, 1f, 5f) * (1f + (0.7f * _growl));
    _pipes = new Pipe[cylinders >= 8 ? 2 : 1];
    // The second bank has a slightly longer way out.
    for (var i = 0; i < _pipes.Length; i++) { _pipes[i] = new Pipe((int)(length * (1f + (0.13f * i)) / HotGas * Rate)); }
    // No two cylinders are alike, which is what makes an engine sound like one.
    _trim = new float[cylinders];
    for (var i = 0; i < cylinders; i++) { _trim[i] = 1f + (Noise() * 0.13f); }
    for (var i = 0; i < cylinders; i++) { _trim[i] *= 1f + (i % 2 == 0 ? 0.35f * _growl : -0.35f * _growl); }
    // The block, its covers and the sump, from a dull thud to the click of a valve.
    _block = new Ring[_tones.Length];
    for (var i = 0; i < _tones.Length; i++) { _block[i] = Ring.At(_tones[i] / MathF.Sqrt(_size) / (1f + (0.45f * _growl)) * (1f + (0.06f * Noise())), 2.2f / _tones[i]); }
    if (spec.Rotor is { } rotor) {
      // Blades that pass in a second, at full speed.
      (_blades, _tailBlades) = (rotor.Speed * rotor.Blades / MathF.Tau, rotor.TailRadius > 0f ? rotor.Speed * 5f * rotor.TailBlades / MathF.Tau : 0f);
      // Large blades are deeper.
      var deep = MathF.Sqrt(8f / rotor.Radius);
      (_slap, _slap2) = (Ring.At(420f * deep, 0.003f), Ring.At(260f * deep, 0.004f));
      (_hitFades, _hitRises) = (MathF.Exp(-deep / (0.0035f * Rate)), 0.045f * deep);
      _bladeTrim = new float[Math.Max(1, rotor.Blades)];
      for (var i = 0; i < _bladeTrim.Length; i++) { _bladeTrim[i] = 1f + (0.2f * Noise()); }
    }
    (_jet, _burner) = (spec.Wings is not null, spec.Wings?.Burner ?? false);
    _plate = Ring.At(2150f, 0.006f);
  }

  /// <summary>Whether it sounds different from the front and from behind.</summary>
  public bool HasSides => _jet;

  /// <summary>Makes the next piece, about -1 to 1.</summary>
  public void Render(Span<float> to, in VoiceInput input) => Render(to, default, input);

  /// <summary>
  /// The same in two parts, for something with <see cref="HasSides"/>: what it sends ahead, and the gas behind it.
  /// </summary>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  public void Render(Span<float> to, Span<float> behind, in VoiceInput input) {
    IsSilent = !input.Running && _rpm < 40f && input.Speed < 0.3f && _speed < 0.3f && _spool < 0.02f && (_blades == 0f || (input.Rotor < 0.02f && _rotor < 0.02f));
    if (IsSilent || to.Length == 0) {
      to.Clear();
      behind.Clear();
      (_rpm, _starting) = (0f, 0f);
      return;
    }

    var seconds = to.Length / (float)Rate;
    if (input.Running && _rpm < 40f) { _starting = Starter; }
    _starting = input.Running ? MathF.Max(0f, _starting - seconds) : 0f;
    var cranks = _starting > 0f;
    // The starter turns it, then it catches; without fuel it runs out.
    var wanted = !input.Running ? 0f : cranks ? 210f : MathF.Max(input.Rpm, _engine.IdleRpm * 0.8f);
    var pace = !input.Running ? 2.2f : cranks ? 9f : 28f;
    var rpm = wanted + ((_rpm - wanted) * MathF.Exp(-seconds * pace));
    var load = cranks || !input.Running ? 0f : Math.Clamp(input.Load, 0f, 1f);
    // The fire in a turbine never follows a throttle that trembles.
    if (_turbine) { load += (_load - load) * MathF.Exp(-seconds * 7f); }
    var (rpmStep, loadStep) = ((rpm - _rpm) / to.Length, (load - _load) / to.Length);
    var speedStep = (MathF.Abs(input.Speed) - _speed) / to.Length;
    var slipStep = (Math.Clamp(input.Slip, 0f, 1f) - _slip) / to.Length;
    var rotorStep = (Math.Clamp(input.Rotor, 0f, 1.2f) - _rotor) / to.Length;
    var sinkStep = (Math.Clamp(input.Sink, 0f, 1f) - _sink) / to.Length;
    var fires = input.Running && !cranks ? 1f : 0.16f;

    // Gas leaves a cylinder during part of a turn, so the pulses get shorter with the speed.
    var turn = MathF.Max(rpm, 150f) / 60f / Rate;
    var slowFades = MathF.Exp(-turn / 0.075f);
    var fastFades = MathF.Exp(-turn / 0.018f);
    var share = Math.Clamp(rpm / _engine.RedlineRpm, 0f, 1.1f);
    var opens = MathF.Min(0.9f, (0.07f + (0.1f * load) + (0.12f * share)) / _size / (1f + (0.5f * _growl)));
    var spool = (_turbine ? MathF.Max(input.Running ? 0.34f : 0f, MathF.Max(load, share * 0.8f)) : _engine.Turbo ? load * share : 0f);
    var spools = 1f - MathF.Exp(-1f / (Rate * (_turbine ? 1.1f : 0.6f)));
    var grit = Math.Clamp(input.Grit, 0f, 1f);

    for (var i = 0; i < to.Length; i++) {
      // On the way down to nothing, rounding may lead past it, and roots and powers of less than that are no numbers.
      (_rpm, _load) = (MathF.Max(0f, _rpm + rpmStep), MathF.Max(0f, _load + loadStep));
      (_speed, _slip) = (MathF.Max(0f, _speed + speedStep), MathF.Max(0f, _slip + slipStep));
      _spool += (spool - _spool) * spools;
      var noise = Noise();
      var sound = _turbine ? Turbine(noise) : Pistons(noise, fires, slowFades, fastFades, opens, share);
      if (cranks) {
        _starter = Turn(_starter, 95f + (0.45f * _rpm));
        sound += 0.05f * Sine(_starter * 3f) + (0.03f * Sine(_starter * 8f));
      }
      if (_blades > 0f) {
        (_rotor, _sink) = (MathF.Max(0f, _rotor + rotorStep), MathF.Max(0f, _sink + sinkStep));
        // One hears the turbines until the blades are louder.
        sound = (sound * (0.5f - (0.3f * MathF.Min(1f, _rotor)))) + Rotor(noise);
      }
      else if (_jet && behind.Length > 0) {
        behind[i] = MathF.Tanh((_burns * 0.7f) + Jet(noise));
        sound = ((sound - _burns) * 0.7f) + Tires(noise, grit);
      }
      else if (_jet) { sound = (sound * 0.7f) + Jet(noise) + Tires(noise, grit); }
      else { sound += _link > 0f ? Tracks(noise, grit) * _heavy : Tires(noise, grit); }
      to[i] = MathF.Tanh(sound * (1f + (0.5f * _growl)));
    }
  }

  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Pistons(float noise, float fires, float slowFades, float fastFades, float opens, float share) {
    var many = _trim.Length;
    var step = _rpm / 120f / Rate * many;
    _cycle += step;
    if (_cycle >= 1f) {
      // Never quite on time. Coasting, what burns burns badly, and unevenly.
      _cycle -= 1f + (Noise() * 0.05f) + (_next % 2 == 0 ? 0.24f * _growl : -0.24f * _growl);
      var uneven = 0.14f + (0.2f * (1f - _load));
      var strength = fires * _trim[_next] * (0.3f + (0.7f * _load)) * (1f + (Noise() * uneven));
      _pipes[_next % _pipes.Length].Blow(strength);
      // A diesel hits its fuel all at once; most to be heard while there is little else.
      _hit += fires * (_diesel ? 0.38f + (0.35f * _load) : 0.12f + (0.3f * _load)) * (0.75f + (0.5f * Noise()));
      _next = _next + 1 == many ? 0 : _next + 1;
    }
    // Valves, injectors and gears, a few for each stroke.
    _untilClatter -= step * 3f;
    if (_untilClatter <= 0f) {
      _untilClatter += 1f + (0.5f * Noise());
      _hit += (0.17f + (0.15f * share)) * (0.7f + (0.6f * Noise()));
    }
    _hit *= 0.975f;  // a blow takes two milliseconds

    var (pipes, flow) = (0f, 0f);
    foreach (var pipe in _pipes) {
      pipes += pipe.Next(slowFades, fastFades);
      flow += pipe.Flow;
    }
    _muffler += (pipes - _muffler) * opens;
    _muffler2 += (_muffler - _muffler2) * MathF.Min(0.95f, opens * 2.2f);
    _rumbleSlow += (_muffler2 - _rumbleSlow) * (0.012f * (1f - (0.35f * _growl)));
    // The gas tears as it leaves: noise that comes in puffs.
    _rush += ((noise * MathF.Abs(flow)) - _rush) * 0.35f;
    _rushSlow += (_rush - _rushSlow) * 0.06f;

    // Fan, belts and the air sucked in between the strokes.
    var sucks = 0.5f - (0.5f * Sine(_cycle + 0.25f));
    _air += (noise - _air) * (0.2f + (0.25f * share));
    _airSlow += (_air - _airSlow) * 0.05f;
    var air = (_air - _airSlow) * (0.6f + (0.8f * sucks * _load)) * (0.03f + (0.11f * share * (0.4f + (0.6f * _load))));

    var blow = _hit * noise;
    var ring = 0f;
    for (var i = 0; i < _block.Length; i++) { ring += _loud[i] * _block[i].Next(blow); }
    var turbo = 0f;
    if (_spool > 0.02f) {
      _whine = Turn(_whine, 1900f + (4600f * _spool));
      turbo = _spool * _spool * (1f - (0.75f * _growl)) * ((0.018f * Sine(_whine)) + (0.04f * (noise - _air)));
    }
    return ((_muffler2 - _rumbleSlow) * ((_diesel ? 0.85f : 0.95f) + (0.45f * _load)) * (1f + (0.6f * _growl))) + ((_rush - _rushSlow) * (0.8f - (0.3f * _load))) + air + ring + turbo;
  }

  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Turbine(float noise) {
    _burns = 0f;
    if (_spool < 0.01f) { return 0f; }
    // The shafts are never quite steady, and the flame flutters.
    _wander += (noise - _wander) * 0.0006f;
    _whine = Turn(_whine, (260f + (1500f * _spool)) * (1f + (0.4f * _wander)));
    _whine2 = Turn(_whine2, (1130f + (3350f * _spool)) * (1f + (0.4f * _wander)));
    _roar += (noise - _roar) * (0.04f + (0.08f * _spool));
    _roarSlow += (_roar - _roarSlow) * 0.03f;
    _hiss += (noise - _hiss) * 0.45f;
    var whine = (0.02f * Sine(_whine)) + (0.045f * Sine(_whine2)) + (0.02f * Sine(_whine2 * 2f));
    var burns = (_roar - _roarSlow) * (0.6f + (1.1f * _load)) * (1f + (9f * _wander));
    _burns = burns * (0.3f + (0.7f * _spool));
    return ((whine + burns) * (0.3f + (0.7f * _spool))) + ((_hiss - _roar) * _spool * 0.045f);
  }

  /// <summary>
  /// The gas of a jet tears the air behind it: a deep roar, which crackles at full power as if cloth were torn.
  /// </summary>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Jet(float noise) {
    if (_spool < 0.01f) { return 0f; }
    _deep += (noise - _deep) * (0.018f + (0.05f * _load));
    _deepSlow += (_deep - _deepSlow) * 0.006f;
    var roar = _deep - _deepSlow;
    // Waves so strong that they stand up steeply, now and then.
    _crackle += ((MathF.Max(0f, roar - 0.12f) * noise) - _crackle) * 0.5f;
    var strong = _load * MathF.Sqrt(_load);
    var burns = _burner ? Math.Clamp((_load - 0.86f) * 10f, 0f, 1f) : 0f;
    return (roar * (0.35f + (2.6f * strong) + (1.2f * burns))) + (_crackle * strong * (2.2f + (2.8f * burns)));
  }

  /// <summary>
  /// Each blade pushes a wave of air ahead of it: a short blow as it passes, no two alike, and a rush of air that is
  /// loudest then and never dies away. One that meets the wake of the blade before slaps. Measured against recordings.
  /// </summary>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Rotor(float noise) {
    if (_rotor < 0.02f) { return 0f; }
    var strong = _rotor * _rotor * (0.45f + (0.55f * MathF.Min(1f, _load * 1.3f)));
    _blade += _blades * _rotor * _late / Rate;
    if (_blade >= 1f) {
      _blade -= 1f;
      _passes = (_passes + 1) % _bladeTrim.Length;
      _late = 1f + (0.012f * Noise());
      _beats = MathF.Max(0.25f, _bladeTrim[_passes] + (0.5f * Noise()));
      _hits = 1f;
    }
    // A blow is a push and a pull right after it, so that it does not hum.
    _hits *= _hitFades;
    _blow += ((_hits * _beats) - _blow) * _hitRises;
    _blowSlow += (_blow - _blowSlow) * 0.022f;
    var blow = _blow - _blowSlow;
    _slapped += ((_hits * _hits * _hits * _beats) - _slapped) * 0.3f;
    // The rush comes a little before the blade and goes a little after it.
    var after = MathF.Min(_blade, 1f - _blade) * (_blade > 0.5f ? 1.3f : 1f);
    var near = MathF.Max(0f, 1f - (after * 3.2f));
    _rushes += ((near * near * _beats) - _rushes) * 0.01f;

    // Noise with as much in each octave as in the next.
    _pink0 = (0.99765f * _pink0) + (noise * 0.0990460f);
    _pink1 = (0.96300f * _pink1) + (noise * 0.2965164f);
    _pink2 = (0.57000f * _pink2) + (noise * 1.0526913f);
    var pink = _pink0 + _pink1 + _pink2 + (noise * 0.1848f);
    _wash += (pink - _wash) * 0.16f;
    _washSlow += (_wash - _washSlow) * 0.03f;
    // From up there little of the highest arrives.
    _hush += (pink - _hush) * 0.42f;
    var (deep, high) = (_wash - _washSlow, _hush - _wash);
    // Now a little louder and now a little less, as the wind carries it.
    _drift += (noise - _drift) * 0.00004f;
    var carried = 1f + Math.Clamp(_drift * 60f, -0.3f, 0.3f);

    _tail = Turn(_tail, _tailBlades * _rotor * (1f + (0.3f * _wander)));
    var tail = (0.022f * Sine(_tail)) + (0.02f * Sine(_tail * 2f)) + (0.012f * Sine(_tail * 3f)) + (0.008f * Sine(_tail * 4f));
    var air = (deep * (0.065f + (0.25f * _rushes))) + (high * (0.05f + (0.07f * _rushes) + (0.12f * _sink * _rushes)));
    return strong * carried * 1.6f * ((blow * (0.62f + (0.3f * _sink))) + (_slap.Next(_slapped * noise) * (0.1f + (0.3f * _sink))) + (_slap2.Next(_slapped * _slapped) * (0.03f + (0.11f * _sink))) + air + tail);
  }

  /// <summary>
  /// A layer of its own over the engine: links that clank as they land on the sprocket, road wheels that rumble over
  /// their joints, and steel that squeals now and then where it is dragged round a bend.
  /// </summary>
  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Tracks(float noise, float grit) {
    var rolls = _speed >= 0.1f;
    if (rolls) {
      _links += _speed / _link / Rate;
      if (_links >= 1f) {
        _links -= 1f;
        _strike = (0.65f + (0.35f * Noise())) * MathF.Min(0.6f, 0.35f + (_speed / 12f));
      }
    }
    // A blow of three milliseconds: steel lands on steel, it does not click.
    _strike *= 0.985f;
    _lands += ((_strike * (0.35f + (0.65f * noise))) - _lands) * 0.5f;
    var sound = 0f;
    for (var i = 0; i < _clank.Length; i++) { sound += _clanks[i] * _clank[i].Next(_lands); }

    _trembles += (noise - _trembles) * 0.0025f;
    var drags = rolls ? Math.Clamp(0.35f + (_trembles * 14f), 0f, 1f) * _slip * (1f - (0.5f * grit)) * MathF.Min(1f, _speed / 1.5f) * noise * 0.0156f : 0f;
    sound += _squeak.Next(drags) + _squeak2.Next(drags);
    if (!rolls) { return sound; }

    _tire += (noise - _tire) * 0.05f;
    _tireSlow += (_tire - _tireSlow) * 0.007f;
    var joint = 1f - (0.4f * MathF.Abs((2f * _links) - 1f));
    return sound + ((_tire - _tireSlow) * MathF.Min(1.2f, _speed / 9f) * joint * 1.7f);
  }

  [MethodImpl(MethodImplOptions.AggressiveOptimization)]
  private float Tires(float noise, float grit) {
    if (_speed < 0.1f && _slip < 0.01f) { return 0f; }
    var fast = MathF.Min(1.5f, _speed / 24f);
    _tire += (noise - _tire) * (0.05f + (0.09f * fast));
    _tireSlow += (_tire - _tireSlow) * 0.01f;
    var rolls = (_tire - _tireSlow) * MathF.Pow(fast, 1.4f) * (0.5f + grit);
    // Single stones, more of them the faster it goes.
    var stone = grit > 0f && Chance() < grit * _speed * 6f / Rate ? noise : 0f;
    rolls += _plate.Next(stone) * 0.09f;
    if (_slip > 0.01f) {
      _squeal = Turn(_squeal, 820f + (160f * _slip) + (900f * _tire));
      var wave = Sine(_squeal);
      rolls += _slip * (1f - grit) * ((0.13f * wave) + (0.05f * wave * wave * wave) + (0.25f * (_tire - _tireSlow)));
    }
    return rolls;
  }

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private static float Turn(float phase, float hertz) {
    phase += hertz / Rate;
    return phase >= 1f ? phase - 1f : phase;
  }

  /// <summary>The sine of a phase in turns, off by a thousandth at most.</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private static float Sine(float turns) {
    var x = turns - MathF.Floor(turns + 0.5f);
    var y = (8f * x) - (16f * x * MathF.Abs(x));
    return y * (0.775f + (0.225f * MathF.Abs(y)));
  }

  private float Chance() => (Noise() * 0.5f) + 0.5f;

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

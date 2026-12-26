#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// The way of a sound from what makes it to whoever hears it. It takes its time, 343 m each second, and comes from
/// where the vehicle was when it made it. As that way gets shorter and longer, the pitch rises and falls by itself.
/// The air swallows the high tones first, wind and warm air make it swell and fade, and the ground throws it back,
/// which is why something that flies by seems to whistle through a pipe. No nodes in here, and no numbers that are none.
/// </summary>
public sealed class SoundPath {
  public const float Speed = 343f;  // m/s

  private const int Rate = VehicleVoice.Rate;
  private const float Ear = 1.7f;  // m, over the ground
  private const float Between = 1f / 30f;  // s, from one remembered place to the next
  private const float Jump = 60f;  // m: that far in one step, nobody flew there

  private readonly record struct Place(double At, Vector3 Position, Vector3 Forward);

  private readonly float _reach, _unit, _falls;
  private readonly bool _flies, _slaps;
  private readonly float[] _front;
  private readonly float[]? _behind;
  private readonly Place[] _places;
  private int _oldest, _count;
  private Place _source;
  private Vector3 _velocity, _firstVelocity, _ear, _earVelocity;
  private double _heard, _pace = 1.0;
  private long _made;
  private float _lag, _late, _level, _frontLevel, _behindLevel, _echo, _echoLag;
  private float _low, _low2, _swell, _swellSlow, _aboard;
  private bool _begins = true;
  private uint _seed = 88172645;

  /// <summary>How long ago what is heard now was made, s.</summary>
  public float Late => _late * (1f - _aboard);

  /// <summary>As much louder it is at every distance.</summary>
  public float Times { get; set; } = 1f;

  /// <summary>As much louder as it gets close by, at most. Blades that pass overhead may be a third louder than for who goes along.</summary>
  public float Most { get; set; } = 1.41f;

  /// <summary>Where the vehicle was when it made what is heard now.</summary>
  public Vector3 From { get; private set; }

  /// <param name="reach">Beyond that nothing is heard, m.</param>
  /// <param name="unit">As loud as it was made at this distance, m.</param>
  /// <param name="falls">1 is half as loud at twice the distance; less carries farther.</param>
  /// <param name="flies">Ground, wind and direction change what flies, and what is heard as far.</param>
  /// <param name="hasSides">Whether it sounds different from the front and from behind.</param>
  /// <param name="slaps">What goes ahead are the blades of a rotor, and the rest goes everywhere.</param>
  public SoundPath(float reach, float unit, float falls, bool flies, bool hasSides, bool slaps = false) {
    (_reach, _unit, _falls, _flies, _slaps) = (reach, unit, falls, flies, slaps);
    var length = (int)((reach / Speed * 1.5f + 1f) * Rate);
    _front = new float[length];
    _behind = hasSides ? new float[length] : null;
    _places = new Place[(int)((reach / Speed * 1.5f + 2f) / Between)];
  }

  /// <summary>How loud something is from a distance, 1 as it was made.</summary>
  public static float Gain(float distance, float reach, float unit, float falls, bool flies, float times = 1f, float most = 1.41f) {
    if (!(distance < reach)) { return 0f; }
    var near = unit / MathF.Max(distance, 0.01f);
    var ends = 1f - (distance / reach);
    return MathF.Min(most, times * (near < 1f ? MathF.Pow(near, falls) : near)) * (flies ? MathF.Min(1f, ends * 4f) : ends);
  }

  /// <summary>
  /// Above this the air swallows more than half, Hz. It takes 5 dB of 1 kHz on each kilometer, and more the higher.
  /// </summary>
  public static float Brightness(float distance) => Math.Clamp(1000f * MathF.Pow(1200f / MathF.Max(distance, 1f), 0.83f), 180f, 9000f);

  /// <summary>Where both are now. Whoever hears it and what makes it may both be shown in steps; the sound is not.</summary>
  /// <param name="aboard">Whoever hears it rides in it, wherever they look at it from.</param>
  public void Follow(double seconds, Vector3 ear, Vector3 source, Vector3 velocity, Vector3 forward, bool aboard = false) {
    if (!ear.IsFinite() || !source.IsFinite() || !velocity.IsFinite() || !forward.IsFinite() || seconds <= 0.0) { return; }
    var dt = (float)seconds;
    var now = _source.At + seconds;
    var share = 1f - MathF.Exp(-dt * 5f);
    if (_begins || (_ear + (_earVelocity * dt)).DistanceTo(ear) > Jump) { (_ear, _earVelocity) = (ear, _begins || velocity.Length() * dt < Jump ? Vector3.Zero : velocity); }
    else {
      var off = ear - (_ear + (_earVelocity * dt));
      _ear += (_earVelocity * dt) + (off * share);
      _earVelocity += off * share * 2.5f;
    }
    var expected = _source.Position + (velocity * dt);
    if (_begins || expected.DistanceTo(source) > Jump) { (_count, _source, _firstVelocity) = (0, new Place(now, source, forward), velocity); }
    else { _source = new Place(now, expected + ((source - expected) * share), forward); }
    _velocity = velocity;
    if (_count == 0 || now - _places[(_oldest + _count - 1) % _places.Length].At >= Between) {
      if (_count == _places.Length) { (_oldest, _count) = ((_oldest + 1) % _places.Length, _count - 1); }
      _places[(_oldest + _count++) % _places.Length] = _source;
    }
    // What is played is made in pieces, now more and now less of it. Its clock is not to go by those.
    var behind = now - _heard;
    if (_begins || Math.Abs(behind) > 0.5) { (_heard, _pace) = (now, 1.0); }
    else { _pace = 1.0 + Math.Clamp(behind * 0.2, -0.02, 0.02); }
    if (_begins) {
      _begins = false;
      (_late, From) = (Solve(now, _ear.DistanceTo(source) / Speed), source);
      _aboard = aboard ? 1f : 0f;
      _lag = Math.Clamp(_late * (1f - _aboard) * Rate, 3f, _front.Length - 1024f);
    }
    // For whoever goes along with it the way is always the same.
    var along = aboard || (_velocity.Length() > 5f && (_velocity - _earVelocity).Length() < 3f + (0.15f * _velocity.Length()) && _ear.DistanceTo(_source.Position) < 40f);
    _aboard = Mathf.MoveToward(_aboard, along ? 1f : 0f, dt);
  }

  /// <summary>Forgets where everything was, and what is still on its way.</summary>
  public void Reset() {
    (_begins, _count, _made, _aboard) = (true, 0, 0, 0f);
    (_level, _echo, _low, _low2) = (0f, 0f, 0f, 0f);
  }

  /// <summary>Takes in what was made before anybody listened.</summary>
  public void Fill(ReadOnlySpan<float> front, ReadOnlySpan<float> behind) {
    for (var i = 0; i < front.Length; i++) {
      var at = (int)(_made++ % _front.Length);
      _front[at] = front[i];
      if (_behind is not null) { _behind[at] = behind[i]; }
    }
  }

  /// <summary>Takes in a piece as it is made, and gives back what arrives meanwhile.</summary>
  public void Pass(ReadOnlySpan<float> front, ReadOnlySpan<float> behind, Span<float> to) {
    Fill(front, behind);
    var length = to.Length;
    _heard += length / (double)Rate * _pace;
    var ear = _ear + (_earVelocity * (float)(_heard - _source.At));
    _late = Solve(_heard, _late);
    var (from, forward) = At(_heard - _late);
    // What takes them along is where it is, and not where it was: ahead of a jet that would be far behind.
    if (_aboard > 0f) { from = from.Lerp(_source.Position + (_velocity * (float)(_heard - _source.At)), _aboard); }
    From = from;
    var way = ear - from;
    var distance = MathF.Max(way.Length(), 0.1f);

    var (wanted, level) = (Math.Clamp(_late * (1f - _aboard) * Rate, 3f, _front.Length - length - 2048f), Gain(distance, _reach, _unit, _falls, _flies, Times, Most * (_slaps ? 1.35f - (0.35f * _aboard) : 1f)));
    var change = wanted - _lag;
    var jumps = MathF.Abs(change) > 0.3f * Rate;
    // As fast as it can still be told to be the same sound. If it cannot be, it dies away and comes back there.
    if (jumps) { (level, change) = (0f, 0f); }
    else { change = Math.Clamp(change, -2.5f * length, 0.7f * length); }

    var (frontLevel, behindLevel, echo, echoLag) = (1f, 1f, 0f, _echoLag);
    if (_flies) {
      var free = 1f - _aboard;
      if (_behind is not null) {
        // The fan sings ahead, the gas roars behind, most of all half to the side.
        var back = (1f - (forward.Dot(way) / distance)) * 0.5f;
        if (_slaps) { frontLevel = Mathf.Lerp(1f, Mathf.Lerp(2.2f, 0.15f, Mathf.SmoothStep(0.05f, 0.75f, back)), free); }
        else {
          frontLevel = Mathf.Lerp(1f, 3.2f - (2.85f * back), free);
          behindLevel = Mathf.Lerp(1f, 0.4f + (0.8f * Mathf.SmoothStep(0.2f, 0.75f, back)) - (0.25f * Mathf.SmoothStep(0.85f, 1f, back)), free);
        }
      }
      var rises = MathF.Max(0f, -way.Y / distance);
      echo = 0.5f * free * Mathf.SmoothStep(0.01f, 0.06f, rises);
      echoLag = 2f * Ear * rises / Speed * Rate;
      // Slowly, now more and now less: the more air is in between, the more of it.
      var seconds = length / (float)Rate;
      _swell += (Noise() - _swell) * seconds * 1.6f;
      _swellSlow += (Noise() - _swellSlow) * seconds * 0.35f;
      var swings = Math.Clamp(((_swell * 4.5f) + (_swellSlow * 9f)) * MathF.Sqrt(length / 256f), -1f, 1f);
      level *= 1f + (swings * free * 0.65f * Math.Clamp(distance / 2500f, 0f, 1f));
    }

    var passes = 1f - MathF.Exp(-MathF.Tau * Brightness(distance) / Rate);
    var step = 1f / length;
    var start = _made - length;
    for (var i = 0; i < length; i++) {
      var t = (i + 1) * step;
      // As a double: after some minutes there are more samples than a float can tell apart, and it would crackle.
      var at = start + i - (double)(_lag + (change * t));
      var (f, b) = (Mathf.Lerp(_frontLevel, frontLevel, t), Mathf.Lerp(_behindLevel, behindLevel, t));
      var sound = Read(at, f, b);
      var throws = Mathf.Lerp(_echo, echo, t);
      if (throws > 0.001f) { sound = (sound + (throws * Read(at - Mathf.Lerp(_echoLag, echoLag, t), f, b))) / (1f + (0.5f * throws)); }
      _low += (sound - _low) * passes;
      _low2 += (_low - _low2) * passes;
      to[i] = _low2 * Mathf.Lerp(_level, level, t);
    }
    _lag = jumps ? wanted : _lag + change;
    (_level, _frontLevel, _behindLevel, _echo, _echoLag) = (level, frontLevel, behindLevel, echo, echoLag);
  }

  /// <summary>How long ago the sound that arrives at a moment set out.</summary>
  private float Solve(double when, float guess) {
    var ear = _ear + (_earVelocity * (float)(when - _source.At));
    var most = _reach / Speed * 1.4f;
    // Slower than sound, each round brings it closer.
    for (var i = 0; i < 8; i++) { guess = Math.Clamp(ear.DistanceTo(At(when - guess).Position) / Speed, 0f, most); }
    return guess;
  }

  private (Vector3 Position, Vector3 Forward) At(double when) {
    if (when >= _source.At) { return (_source.Position + (_velocity * (float)(when - _source.At)), _source.Forward); }
    var first = _places[_oldest];
    // Before anybody looked it came straight on.
    if (when <= first.At) { return (first.Position + (_firstVelocity * (float)(when - first.At)), first.Forward); }
    var (low, high) = (0, _count);
    while (high - low > 1) {
      var middle = (low + high) / 2;
      if (_places[(_oldest + middle) % _places.Length].At <= when) { low = middle; }
      else { high = middle; }
    }
    var a = _places[(_oldest + low) % _places.Length];
    var b = high == _count ? _source : _places[(_oldest + high) % _places.Length];
    var share = b.At > a.At ? (float)((when - a.At) / (b.At - a.At)) : 0f;
    return (a.Position.Lerp(b.Position, share), a.Forward.Lerp(b.Forward, share));
  }

  /// <summary>Between the samples, along a curve through the four around it. Before the first there was silence.</summary>
  private float Read(double at, float front, float behind) {
    var whole = (long)Math.Floor(at);
    if (whole < 1 || whole + 2 >= _made || whole <= _made - _front.Length) { return 0f; }
    var x = (float)(at - whole);
    var i1 = (int)(whole % _front.Length);
    var i0 = i1 == 0 ? _front.Length - 1 : i1 - 1;
    var i2 = i1 + 1 == _front.Length ? 0 : i1 + 1;
    var i3 = i2 + 1 == _front.Length ? 0 : i2 + 1;
    var sound = front * Curve(_front[i0], _front[i1], _front[i2], _front[i3], x);
    return _behind is null ? sound : sound + (behind * Curve(_behind[i0], _behind[i1], _behind[i2], _behind[i3], x));
  }

  private static float Curve(float a, float b, float c, float d, float x) =>
    b + (0.5f * x * (c - a + (x * ((2f * a) - (5f * b) + (4f * c) - d + (x * ((3f * (b - c)) + d - a))))));

  private float Noise() {
    _seed ^= _seed << 13;
    _seed ^= _seed >> 17;
    _seed ^= _seed << 5;
    return (int)_seed * (1f / 2147483648f);
  }
}

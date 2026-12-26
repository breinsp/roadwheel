#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Godot;

/// <summary>
/// Plays the <see cref="VehicleVoice"/> of a vehicle, as it arrives over its <see cref="SoundPath"/>: from where its
/// engine was when it made it. It is made while it plays, a few milliseconds ahead, and only within <see cref="Reach"/>
/// of the listener. A thread of its own does that, so that it goes on while the picture stands still. Bus, volume and
/// the loudest it may get are those of the player.
/// </summary>
public partial class VehicleSound : AudioStreamPlayer3D {
  private const float Ahead = 0.12f;  // s
  private const float Furthest = 0.35f;  // s, for a computer that is too slow for that
  private const float Alone = 1.5f;  // s it goes on without hearing of its vehicle
  private const int Piece = 256;
  private const int Turn = 24;  // pieces of one before it is the next one's turn

  // Whoever changes it or reads it on another thread than the main one holds it.
  private static readonly List<VehicleSound> _playing = [];
  private static Thread? _maker;

  /// <summary>How many vehicles can be heard at once; the loudest are.</summary>
  public static int Most { get; set; } = 12;

  private readonly float[] _piece = new float[Piece], _behind = new float[Piece], _arrives = new float[Piece];
  private readonly Vector2[] _frames = new Vector2[Piece];
  private readonly object _making = new();  // held for one piece at a time, so that a frame hardly ever waits
  private Vehicle _vehicle = null!;
  private VehicleVoice _voice = null!;
  private AudioStreamGeneratorPlayback? _playback;
  private VoiceInput _input;
  private SoundPath? _path;
  private double _waited, _quiet;
  private float _inside, _lets = 1f, _loud, _runs, _reach, _unit, _falls;
  private int _before, _holds, _gaps;
  private float _ahead = Ahead;
  private long _made, _heardOf;
  private bool _knows, _full;

  /// <summary>
  /// 0 outside, 1 for a listener shut in a cab: only the deep part gets through. What flies or runs on tracks has a sound
  /// of its own in there.
  /// </summary>
  public float Muffled { get; set; }

  /// <summary>
  /// Whether whoever listens rides in it. They hear it at once and as it is made, from whatever side they look at it.
  /// </summary>
  public bool Aboard { get; set; }

  /// <summary>
  /// How far away it can still be heard, m. What flies is a rumble at the end of it, and takes half a minute to arrive.
  /// </summary>
  public float Reach {
    get => _reach;
    set {
      if (_reach == value) { return; }
      Hush();
      (_reach, _path) = (value, null);
    }
  }

  /// <summary>How quickly it gets quieter: 1 is half as loud at twice the distance, less carries farther.</summary>
  public float Falls {
    get => _falls;
    set {
      if (_falls == value) { return; }
      Hush();
      (_falls, _path) = (value, null);
    }
  }

  /// <summary>How often the sound card has found nothing to play since it began. 0, unless the computer is too slow.</summary>
  public int Gaps { get; private set; }

  /// <summary>How long ago what is heard now was made, s.</summary>
  public float Late => _path?.Late ?? 0f;

  public static VehicleSound Create(Vehicle vehicle) => new() {
    Name = "Sound",
    _vehicle = vehicle,
    _voice = new VehicleVoice(vehicle.Spec),
    Position = vehicle.Spec.EngineAt,
    Stream = new AudioStreamGenerator { MixRate = VehicleVoice.Rate, BufferLength = Furthest },
    // A fighter is louder yet than what flies slowly.
    _unit = IsFighter(vehicle.Spec) ? 72f : vehicle.Spec.Wings is not null ? 38f : vehicle.Spec.Rotor is { } rotor ? 60f - (24f * RotorVoice.Lightness(rotor)) : vehicle.Spec.IsTracked ? 13f + (6f * TrackVoice.Weight(vehicle.Spec)) : Math.Clamp(4f * MathF.Pow(vehicle.Spec.Engine.PeakTorque / 300f, 0.3f), 3f, 14f),
    // One hears what flies long before one sees it, and a tank before it comes over the hill.
    _reach = IsFighter(vehicle.Spec) ? 14000f : vehicle.Spec.Wings is not null ? 10000f : vehicle.Spec.Rotor is { } blades ? 6000f - (2000f * RotorVoice.Lightness(blades)) : vehicle.Spec.IsTracked ? 2200f + (1800f * TrackVoice.Weight(vehicle.Spec)) : 400f,
    _falls = vehicle.Spec.Wings is not null || vehicle.Spec.Rotor is not null || vehicle.Spec.IsTracked ? 0.62f : 1f,
    // The way it takes does all of that.
    MaxDistance = 0f,
    AttenuationFilterCutoffHz = 20500f,
    AttenuationModel = AttenuationModelEnum.Disabled,
  };

  public override void _ExitTree() => Hush();

  private static bool IsFighter(VehicleSpec spec) => spec.Wings is not null && spec.Engine.Kind is (EngineKind.Turbofan or EngineKind.TwinTurbofan);

  /// <summary>Whether it is heard over kilometers, where wind and warm air have a say in it.</summary>
  private static bool Carries(VehicleSpec spec) => spec.Wings is not null || spec.Rotor is not null || spec.IsTracked;

  public override void _Process(double delta) {
    // Parked, as most are: it makes no sound, and none is on its way.
    if (_playback is null && _vehicle.IsSettled && _vehicle.Sim.Drive.RotorSpeed <= 0.02f && !_vehicle.EngineRuns) {
      _runs = 0f;
      if (_vehicle.DisplayOnly) { SetProcess(false); } // the vehicle switches it on again
      return;
    }
    var ear = GetViewport().GetCamera3D()?.GlobalPosition;
    var engine = _vehicle.GlobalTransform * _vehicle.Spec.EngineAt;
    var away = ear?.DistanceTo(engine) ?? float.MaxValue;
    // Asked first: how long it has been running decides whether it can already be heard from afar.
    _runs = _vehicle.EngineRuns ? MathF.Min(_runs + (float)delta, 3600f) : 0f;
    if (away > Reach) {
      Hush();
      return;
    }

    var input = Listen();
    // Without its engine a jet still has the wind to be heard, by whoever sits in it.
    var glides = _vehicle.Spec.Wings is not null && input.Inside > 0f && input.Air >= 1f;
    var makesNone = !input.Running && input.Speed < 0.3f && input.Rotor < 0.02f && !glides;
    _loud = SoundPath.Gain(away, Reach, _unit, Falls, Carries(_vehicle.Spec)) * (_vehicle.Spec.IsTracked ? 0.6f + (0.4f * input.Load) : 0.3f + (0.7f * input.Load));
    if (_playback is null && (makesNone || !Begin())) { return; }
    _waited += delta;
    // What was made last is still on its way for a while.
    _quiet = makesNone ? _quiet + delta : 0.0;
    // It is made on the other thread, which only has to be told how things stand.
    lock (_making) {
      _path!.Follow(_waited, ear!.Value, engine, _vehicle.Velocity, _vehicle.Forward, Aboard);
      // The player itself is never louder than that, and cannot know how near this is.
      var plays = MathF.Min(VolumeDb, MaxDb);
      (_path.Times, _path.Most) = (Mathf.DbToLinear(VolumeDb - plays), Mathf.DbToLinear(MaxDb - plays));
      _waited = 0.0;
      // Where it is drawn, as the camera of whoever rides in it is.
      GlobalPosition = Aboard ? _vehicle.GetGlobalTransformInterpolated() * _vehicle.Spec.EngineAt : _path.From;
      if (_voice.IsSilent && makesNone && _made > 0 && _quiet > _path.Late + 1f) {
        Hush();
        return;
      }
      // It did not begin when somebody came near enough to hear it.
      if (!_knows) { _before = (int)(MathF.Min(_path.Late, _runs) * VehicleVoice.Rate) / Piece; }
      (_input, _lets) = (input, _voice.HasCockpit ? 1f : Mathf.Lerp(1f, 0.09f, Math.Clamp(Muffled, 0f, 1f)));
      (_heardOf, _knows) = (Stopwatch.GetTimestamp(), true);
    }
  }

  /// <summary>Makes what all of them need, in turns, until none plays any more.</summary>
  private static void MakeAll() {
    var turn = new List<VehicleSound>();
    while (true) {
      lock (_playing) {
        if (_playing.Count == 0) {
          _maker = null;
          return;
        }
        turn.Clear();
        turn.AddRange(_playing);
      }
      var more = false;
      foreach (var sound in turn) {
        try { more |= sound.MakeSome(); }
        catch (Exception e) {
          GD.PushError($"{e}");
          lock (sound._making) { sound._knows = false; }
        }
      }
      if (!more) { Thread.Sleep(5); }
    }
  }

  /// <summary>Whether it needs more than that right now.</summary>
  private bool MakeSome() {
    for (var i = 0; i < Turn; i++) {
      lock (_making) {
        if (_playback is null || !_knows || Stopwatch.GetElapsedTime(_heardOf).TotalSeconds > Alone) { return false; }
        if (_before > 0) {
          _before--;
          Voice(_input);
          _path!.Fill(_piece, _behind);
          continue;
        }
        var free = _playback.GetFramesAvailable();
        if (_holds - free >= (int)(_ahead * VehicleVoice.Rate) || free < Piece) {
          KeepUp();
          return false;
        }
        Make(_frames, _path!, _input);
        _playback.PushBuffer(_frames);
        _made += Piece;
      }
    }
    return true;
  }

  /// <summary>
  /// Fills the frames. Never with anything that is no number: a single one would stay in every filter and echo it
  /// gets to, and silence all there is to hear. A voice that made one begins anew.
  /// </summary>
  internal void Make(Span<Vector2> frames, SoundPath path, in VoiceInput input) {
    for (var at = 0; at < frames.Length; at += Piece) {
      Voice(input);
      path.Pass(_piece, _behind, _arrives);
      for (var i = 0; i < Piece; i++) {
        _inside += (_arrives[i] - _inside) * _lets;
        frames[at + i] = new Vector2(_inside, _inside);
      }
    }
  }

  private void Voice(in VoiceInput input) {
    _voice.Render(_piece, _voice.HasSides ? _behind : default, input);
    if (IsSound(_piece) && IsSound(_behind)) { return; }
    Array.Clear(_piece);
    Array.Clear(_behind);
    _voice = new VehicleVoice(_vehicle.Spec);
  }

  /// <summary>
  /// How far ahead to make it, s. As little as possible, since the engine answers the pedal that much later, but each
  /// gap crackles: after one it is made further ahead, and slowly less far again.
  /// </summary>
  private void KeepUp() {
    var gaps = _playback!.GetSkips();
    // It always begins with one, as nothing is made yet.
    var late = _full && gaps > _gaps;
    Gaps += late ? gaps - _gaps : 0;
    _ahead = late ? MathF.Min(Furthest, _ahead + 0.05f) : MathF.Max(Ahead, _ahead - 0.00001f);
    (_gaps, _full) = (gaps, true);
  }

  /// <summary>A way that begins now.</summary>
  internal SoundPath Path() {
    _path ??= new SoundPath(Reach, _unit, Falls, Carries(_vehicle.Spec), _voice.HasSides, slaps: _vehicle.Spec.Rotor is not null);
    _path.Reset();
    return _path;
  }

  private static bool IsSound(ReadOnlySpan<float> piece) {
    var sum = 0f;  // which is no number if one of them is none
    foreach (var sample in piece) { sum += sample; }
    return float.IsFinite(sum);
  }

  private bool Begin() {
    if (_playing.Count >= Most) {
      var quietest = _playing[0];
      foreach (var other in _playing) {
        if (other._loud < quietest._loud) { quietest = other; }
      }
      if (quietest._loud * 1.3f > _loud) { return false; }
      quietest.Hush();
    }
    Play();
    _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
    if (_playback is null) { return false; }
    Path();
    (_made, _before, _waited, _quiet) = (0, 0, 1.0 / 60.0, 0.0);
    (_holds, _gaps, Gaps, _ahead) = (_playback.GetFramesAvailable(), 0, 0, Ahead);
    (_knows, _full) = (false, false);
    lock (_playing) {
      _playing.Add(this);
      if (_maker is null) {
        _maker = new Thread(MakeAll) { Name = "Vehicle sounds", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _maker.Start();
      }
    }
    return true;
  }

  private void Hush() {
    lock (_playing) { _playing.Remove(this); }
    lock (_making) {
      if (_playback is null) { return; }
      (_playback, _knows) = (null, false);
    }
    Stop();
  }

  internal VoiceInput Listen() {
    var (sim, spec) = (_vehicle.Sim, _vehicle.Spec);
    var speed = 0f;
    if (spec.IsTracked) {
      for (var i = 0; i < sim.TrackSpeeds.Length; i++) { speed = MathF.Max(speed, MathF.Abs(sim.TrackSpeeds[i]) * spec.Tracks[i].SprocketRadius); }
    }
    else { speed = _vehicle.Velocity.Length(); }
    var (slip, grit) = (0f, 0f);
    var (belt, other) = (-1f, -1f);
    // One belt faster than the other drags both of them sideways over the ground.
    if (spec.IsTracked && sim.TrackSpeeds.Length > 1) {
      (belt, other) = (MathF.Abs(sim.TrackSpeeds[0]) * spec.Tracks[0].SprocketRadius, MathF.Abs(sim.TrackSpeeds[1]) * spec.Tracks[1].SprocketRadius);
      var apart = MathF.Abs((sim.TrackSpeeds[0] * spec.Tracks[0].SprocketRadius) - (sim.TrackSpeeds[1] * spec.Tracks[1].SprocketRadius));
      slip = Math.Clamp((apart - 0.6f) / 3f, 0f, 1f);
    }
    // Only one wheel is asked: a vehicle that is only shown has to look for its ground.
    if (speed > 0.5f && _vehicle.GroundUnder(spec.Wheels.Count - 1) is { } ground) {
      var spray = ground.Surface.Spray;
      grit = spray.Weight < 0.5f ? spray.Amount : 0f;
      if (spray.Amount <= 0f && !spec.IsTracked) {
        var sideways = MathF.Abs(_vehicle.Velocity.Dot(_vehicle.GlobalBasis.X));
        var spins = MathF.Abs((sim.Wheels[^1].Speed * spec.Wheels[^1].Radius) - _vehicle.Speed);
        slip = Math.Clamp((MathF.Max(sideways, spins) - 2.5f) / 6f, 0f, 1f);
      }
    }
    if (spec.Rotor is not null) {
      var (velocity, up) = (_vehicle.Velocity, _vehicle.GlobalBasis.Y);
      var sinks = Math.Clamp((-velocity.Y - 1f) / 6f, 0f, 1f) * Math.Clamp(velocity.Length() / 12f, 0.3f, 1f);
      var bends = Math.Clamp((0.94f - up.Y) / 0.16f, 0f, 1f) * Math.Clamp(velocity.Length() / 40f, 0f, 1f);
      return new VoiceInput(_vehicle.EngineRuns, sim.EngineRpm, sim.Load, 0f, 0f, 0f, _vehicle.Damage.Wreck ? 0f : sim.RotorShare, MathF.Max(sinks, bends),
        // Behind a canopy hardly anything comes from outside, however well it is shut.
        velocity.Length(), Math.Clamp(Muffled * 1.5f, 0f, 1f));
    }
    // In the air there is nothing for its tires to roll on.
    if (spec.Wings is { } wings) {
      var flies = _vehicle.GroundUnder(spec.Wheels.Count - 1) is null;
      if (flies) { (speed, slip) = (0f, 0f); }
      return new VoiceInput(_vehicle.EngineRuns, sim.EngineRpm, sim.Load, speed, slip, grit, Sink: flies ? Strain(wings) : 0f, Air: _vehicle.Velocity.Length(), Inside: Math.Clamp(Muffled * 1.5f, 0f, 1f));
    }
    return new VoiceInput(_vehicle.EngineRuns, sim.EngineRpm, sim.Load, speed, slip, grit, Inside: spec.IsTracked ? Math.Clamp(Muffled * 1.5f, 0f, 1f) : 0f, Belt: belt, OtherBelt: other);
  }

  /// <summary>How much air tears off its wings: near a stall, pulling as hard as it can, or behind its brakes and wheels.</summary>
  internal float Strain(WingSpec wings) {
    var (velocity, basis) = (_vehicle.Velocity, _vehicle.GlobalBasis);
    var speed = velocity.Length();
    if (speed < 25f) { return 0f; }
    var angle = MathF.Abs(MathF.Atan2(-velocity.Dot(basis.Y), -velocity.Dot(basis.Z)));
    // As hard as its stick lets it, it pulls some two thirds of what its wings could do.
    var stalls = Mathf.SmoothStep(0.38f, 0.72f, angle / wings.Stall);
    var pulls = 0.6f * speed * speed * wings.Area * wings.Slope * angle / (_vehicle.Spec.Mass * 9.8f);
    var bears = Mathf.SmoothStep(wings.MaxLoad * 0.4f, wings.MaxLoad * 0.8f, pulls);
    var drags = (0.45f * _vehicle.Sim.Surfaces.Brake) + (_vehicle.Sim.WheelsOut ? 0.3f * MathF.Min(1f, speed / 90f) : 0f);
    return MathF.Min(1f, MathF.Max(MathF.Max(stalls, bears), drags) + (0.3f * drags));
  }
}

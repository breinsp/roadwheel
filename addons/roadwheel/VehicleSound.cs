#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

/// <summary>
/// Plays the <see cref="VehicleVoice"/> of a vehicle where its engine is. It is made while it plays, a
/// few milliseconds ahead, and only within <see cref="AudioStreamPlayer3D.MaxDistance"/> of the
/// listener. Bus and volume are those of the player.
/// </summary>
public partial class VehicleSound : AudioStreamPlayer3D, IThreadPoolWorkItem {
  private const float Ahead = 0.15f;  // s, longer than two slow frames
  private const int Piece = 256;

  private static readonly List<VehicleSound> _playing = [];

  /// <summary>How many vehicles can be heard at once; the nearest are.</summary>
  public static int Most { get; set; } = 12;

  private readonly float[] _piece = new float[Piece];
  private readonly Vector2[] _frames = new Vector2[Piece * 12];
  private Vehicle _vehicle = null!;
  private VehicleVoice _voice = null!;
  private AudioStreamGeneratorPlayback? _playback;
  private VoiceInput _input;
  private float _inside, _lets = 1f, _away;
  private int _ready, _wanted;
  private long _made;
  private volatile bool _working;

  /// <summary>0 outside, 1 for a listener shut in a cab: only the deep part gets through.</summary>
  public float Muffled { get; set; }

  public static VehicleSound Create(Vehicle vehicle) => new() {
    Name = "Sound",
    _vehicle = vehicle,
    _voice = new VehicleVoice(vehicle.Spec),
    Position = vehicle.Spec.EngineAt,
    Stream = new AudioStreamGenerator { MixRate = VehicleVoice.Rate, BufferLength = Ahead },
    UnitSize = vehicle.Spec.Wings is not null ? 38f : vehicle.Spec.Rotor is not null ? 26f : Math.Clamp(4f * MathF.Pow(vehicle.Spec.Engine.PeakTorque / 300f, 0.3f), 3f, 14f),
    // One hears what flies long before one sees it.
    MaxDistance = vehicle.Spec.Wings is not null ? 3000f : vehicle.Spec.Rotor is null ? 400f : 1800f,
    // By default a vehicle ten metres off already sounds as if behind a wall.
    AttenuationFilterCutoffHz = 9000f,
    AttenuationFilterDb = -14f,
    AttenuationModel = AttenuationModelEnum.InverseDistance,
  };

  public override void _ExitTree() => Hush();

  public override void _Process(double delta) {
    var ear = GetViewport().GetCamera3D();
    var away = ear?.GlobalPosition.DistanceTo(GlobalPosition) ?? float.MaxValue;
    if (away > MaxDistance) {
      Hush();
      return;
    }

    var input = Listen();
    if (_playback is null && ((!input.Running && input.Speed < 0.3f && input.Rotor < 0.02f) || !Begin(away))) { return; }
    _away = away;
    if (_working) { return; }
    // What was made since the last frame goes out, and the next piece is made meanwhile, on another thread.
    if (_ready > 0) {
      _playback!.PushBuffer(_ready == _frames.Length ? _frames : _frames[.._ready]);
      _ready = 0;
    }
    if (_voice.IsSilent && !input.Running && input.Speed < 0.3f && input.Rotor < 0.02f && _made > 0) {
      Hush();
      return;
    }
    var room = Math.Min(_playback!.GetFramesAvailable(), _frames.Length) / Piece * Piece;
    if (room == 0) { return; }
    (_input, _wanted, _lets) = (input, room, Mathf.Lerp(1f, 0.09f, Math.Clamp(Muffled, 0f, 1f)));
    _working = true;
    ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
  }

  void IThreadPoolWorkItem.Execute() {
    Make(_frames.AsSpan(0, _wanted), _input);
    (_ready, _made) = (_wanted, _made + _wanted);
    _working = false;
  }

  /// <summary>
  /// Fills the frames. Never with anything that is no number: a single one would stay in every filter and echo it
  /// gets to, and silence all there is to hear. A voice that made one begins anew.
  /// </summary>
  internal void Make(Span<Vector2> frames, in VoiceInput input) {
    for (var at = 0; at < frames.Length; at += Piece) {
      _voice.Render(_piece, input);
      if (!IsSound(_piece)) {
        Array.Clear(_piece);
        _voice = new VehicleVoice(_vehicle.Spec);
      }
      for (var i = 0; i < Piece; i++) {
        _inside += (_piece[i] - _inside) * _lets;
        frames[at + i] = new Vector2(_inside, _inside);
      }
    }
  }

  private static bool IsSound(ReadOnlySpan<float> piece) {
    var sum = 0f;  // which is no number if one of them is none
    foreach (var sample in piece) { sum += sample; }
    return float.IsFinite(sum);
  }

  private bool Begin(float away) {
    if (_playing.Count >= Most) {
      var farthest = _playing[0];
      foreach (var other in _playing) {
        if (other._away > farthest._away) { farthest = other; }
      }
      if (farthest._away < away * 1.2f) { return false; }
      farthest.Hush();
    }
    Play();
    _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
    if (_playback is null) { return false; }
    _made = 0;
    _playing.Add(this);
    return true;
  }

  private void Hush() {
    if (_playback is null) { return; }
    _playback = null;
    _playing.Remove(this);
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
      return new VoiceInput(_vehicle.EngineRuns, sim.EngineRpm, sim.Load, 0f, 0f, 0f, sim.RotorShare, MathF.Max(sinks, bends));
    }
    // In the air there is nothing for its tires to roll on.
    if (spec.Wings is not null && _vehicle.GroundUnder(spec.Wheels.Count - 1) is null) { (speed, slip) = (0f, 0f); }
    return new VoiceInput(_vehicle.EngineRuns, sim.EngineRpm, sim.Load, speed, slip, grit);
  }
}

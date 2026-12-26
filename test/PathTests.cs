namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>How a sound arrives from something that goes by, measured.</summary>
public static class PathTests {
  private const int Rate = VehicleVoice.Rate;

  public static void Register(Tests tests) {
    tests.Add("path", "A sound arrives as late as its way is long", Late);
    tests.Add("path", "What goes by gets lower in pitch, as much as it should", Falls);
    tests.Add("path", "The same with frames of any length, and places told now and then", Uneven);
    tests.Add("path", "From afar only the deep part arrives", Deep);
    tests.Add("path", "A jet sings ahead and roars behind", Sides);
    tests.Add("path", "The blades of a helicopter slap ahead of it as it flies fast", Slaps);
    tests.Add("path", "Whoever goes along hears it as it is made", Aboard);
    tests.Add("path", "Whoever rides in a jet hears the same from every side of it", AllAround);
    tests.Add("path", "Something that jumps does not click", Jumps);
    tests.Add("path", "Nothing that flies anyhow makes a sound that is no number", StaysFinite);
    tests.Add("path", "A jet that has been running is heard at once, as it was", () => Begins(tests));
    tests.Add("listen", "A jet and a helicopter fly by", FlyBys);
  }

  /// <summary>What arrives at the middle of the world, on the ground.</summary>
  private static float[] Hear(SoundPath path, Func<double, float> made, Func<double, Vector3> at, double from, double to, Func<int, double>? frame = null, double told = 0.0, Func<double, Vector3>? ear = null, List<float>? late = null) {
    var (front, piece, heard) = (new float[256], new float[256], new List<float>());
    var (sample, time, debt, last, shown) = (0L, from, 0.0, double.MinValue, Vector3.Zero);
    var velocity = Vector3.Zero;
    for (var count = 0; time < to; count++) {
      var seconds = frame?.Invoke(count) ?? 1.0 / 60.0;
      time += seconds;
      debt += seconds * Rate;
      if (time - last >= told) {
        (last, shown) = (time, at(time));
        velocity = (at(time + 0.005) - at(time - 0.005)) / 0.01f;
      }
      path.Follow(seconds, ear?.Invoke(time) ?? new Vector3(0f, 1.7f, 0f), shown + (velocity * (float)(time - last)), velocity, velocity.Normalized());
      while (debt >= 256) {
        for (var i = 0; i < 256; i++) { front[i] = made(sample++ / (double)Rate); }
        path.Pass(front, front, piece);
        heard.AddRange(piece);
        late?.Add(path.Late);
        debt -= 256;
      }
    }
    return [.. heard];
  }

  private static float Tone(double t) => 0.4f * MathF.Sin((float)(t * 400.0 % 1.0 * Math.Tau));

  /// <summary>By how often it rises through zero.</summary>
  private static float Pitch(float[] sound, double from, double seconds) {
    var (rises, first, last) = (0, 0.0, 0.0);
    for (var i = (int)(from * Rate) + 1; i < (int)((from + seconds) * Rate); i++) {
      if (sound[i - 1] >= 0f || sound[i] < 0f) { continue; }
      last = i - (sound[i] / (sound[i] - sound[i - 1]));
      if (rises++ == 0) { first = last; }
    }
    return (float)((rises - 1) / (last - first) * Rate);
  }

  private static float Level(IEnumerable<float> sound) => MathF.Sqrt(sound.Average(s => s * s));

  private static void Late() {
    foreach (var distance in new[] { 343f, 1715f }) {
      var path = new SoundPath(6000f, 38f, 0.8f, flies: false, hasSides: false);
      var sound = Hear(path, t => t < 0.5 ? 0f : Tone(t), _ => new Vector3(0f, 1.7f, -distance), 0.0, 8.0);
      var first = Array.FindIndex(sound, s => MathF.Abs(s) > 1e-4f) / (float)Rate;
      Check(MathF.Abs(first - 0.5f - (distance / 343f)) < 0.06f, $"{distance} m: arrives after {first - 0.5f} s");
    }
  }

  private static void Falls() => Falls(null, 0.0, 0.012f);

  private static void Uneven() {
    var random = new Random(3);
    var frames = Enumerable.Range(0, 4000).Select(_ => 0.004 + (random.NextDouble() * 0.03)).ToArray();
    Falls(i => frames[i], 0.15, 0.03f);
  }

  private static void Falls(Func<int, double>? frame, double told, float off) {
    var path = new SoundPath(6000f, 38f, 0.8f, flies: false, hasSides: false);
    // It passes a hundred meters off after ten seconds, at 150 m/s.
    var sound = Hear(path, Tone, t => new Vector3(100f, 1.7f, (float)(1500.0 - (150.0 * t))), 0.0, 20.0, frame, told);
    var (comes, goes) = (Pitch(sound, 6.0, 1.0), Pitch(sound, 14.0, 1.0));
    GD.Print($"      400 Hz comes with {comes:0} Hz and goes with {goes:0} Hz");
    Check(MathF.Abs((comes / (400f / (1f - (150f / 343f)))) - 1f) < off, $"comes with {comes} Hz");
    Check(MathF.Abs((goes / (400f / (1f + (150f / 343f)))) - 1f) < off, $"goes with {goes} Hz");
    // Steady in itself: a tone that trembles sounds broken.
    var parts = Enumerable.Range(0, 10).Select(i => Pitch(sound, 14.0 + (i * 0.1), 0.1)).ToArray();
    Check(parts.Max() - parts.Min() < 400f * off, $"trembles from {parts.Min()} to {parts.Max()} Hz");
  }

  private static void Deep() {
    float Share(float hertz, float distance) {
      var path = new SoundPath(10000f, 38f, 0.8f, flies: false, hasSides: false);
      var sound = Hear(path, t => 0.4f * MathF.Sin((float)(t * hertz % 1.0 * Math.Tau)), _ => new Vector3(0f, 1.7f, -distance), 0.0, (distance / 343.0) + 2.0);
      return Level(sound.TakeLast(Rate));
    }

    Check(Share(2000f, 100f) > Share(80f, 100f) * 0.7f, "sounds dull close by");
    Check(Share(2000f, 8000f) < Share(80f, 8000f) * 0.05f, "sounds bright from afar");
    Check(Share(80f, 8000f) > 0.0005f, $"{Share(80f, 8000f)} arrives from 8 km");
  }

  private static void Sides() {
    var levels = new List<(float Whine, float Roar)>();
    foreach (var way in new[] { 1f, -1f }) {
      float Of(bool front) {
        var (path, made, piece) = (new SoundPath(10000f, 38f, 0.8f, flies: true, hasSides: true), new float[256], new float[256]);
        var (none, sum) = (new float[256], 0f);
        for (var i = 0; i < 400; i++) {
          for (var k = 0; k < 256; k++) { made[k] = Tone(((i * 256) + k) / (double)Rate); }
          path.Follow(256.0 / Rate, Vector3.Zero, Vector3.Forward * 200f, Vector3.Zero, Vector3.Back * way);
          path.Pass(front ? made : none, front ? none : made, piece);
          if (i > 200) { sum += Level(piece); }
        }
        return sum;
      }

      levels.Add((Of(front: true), Of(front: false)));
    }
    Check(levels[0].Whine > levels[0].Roar * 3f, $"{levels[0].Whine} whine and {levels[0].Roar} roar ahead");
    Check(levels[1].Roar > levels[1].Whine * 2f, $"{levels[1].Whine} whine and {levels[1].Roar} roar behind");
  }

  private static void Slaps() {
    var spec = Garage.Helicopter.Build();
    // How loud it is 300 m away, and how far its peaks stand out, coming and going.
    (float Level, float Peak) Of(float way, float speed) {
      var (voice, path) = (new VehicleVoice(spec), new SoundPath(6000f, 60f, 0.62f, flies: true, hasSides: true, slaps: true));
      var (front, rest, piece, heard) = (new float[256], new float[256], new float[256], new List<float>());
      for (var i = 0; i < 1200; i++) {
        voice.Render(front, rest, new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.7f, 0f, 0f, 0f, Rotor: 1f, Air: speed));
        path.Follow(256.0 / Rate, Vector3.Zero, new Vector3(0f, 40f, -300f), Vector3.Zero, Vector3.Back * way);
        path.Pass(front, rest, piece);
        if (i > 850) { heard.AddRange(piece); }
      }
      return (Level(heard), heard.Max(MathF.Abs) / Level(heard));
    }
    var (comes, goes, hovers) = (Of(1f, 60f), Of(-1f, 60f), Of(1f, 0f));
    GD.Print($"      coming {comes.Level:0.000} with peaks of {comes.Peak:0.0}, going {goes.Level:0.000} with {goes.Peak:0.0}, hovering {hovers.Level:0.000} with {hovers.Peak:0.0}");
    Check(comes.Peak > goes.Peak * 1.15f && comes.Peak > hovers.Peak * 1.15f && comes.Level > goes.Level, $"{comes} coming, {goes} going, {hovers} hovering");
  }

  private static void Aboard() {
    var path = new SoundPath(10000f, 38f, 0.8f, flies: true, hasSides: true);
    Vector3 Flies(double t) => new((float)(Math.Sin(t * 0.5) * 100.0), 300f, (float)(-150.0 * t));
    var sound = Hear(path, t => Tone(t) * 0.5f, Flies, 0.0, 12.0, ear: t => Flies(t) + new Vector3(0f, 1f, -3f));
    var pitches = Enumerable.Range(0, 20).Select(i => Pitch(sound, 4.0 + (i * 0.3), 0.3)).ToArray();
    Check(pitches.All(p => MathF.Abs(p - 400f) < 1f), $"from {pitches.Min()} to {pitches.Max()} Hz");
    // Both halves at once, and the three decibels close by.
    var level = Level(sound.Skip(4 * Rate)) / Level(Enumerable.Range(0, Rate).Select(i => Tone(i / (double)Rate)));
    Check(MathF.Abs(level - 1.41f) < 0.1f, $"{level} times as loud");
  }

  // The camera of whoever flies it: ahead of it, behind it, and swung around it faster than anything flies.
  private static void AllAround() {
    foreach (var speed in new[] { 60f, 150f, 300f }) {
      var heard = new List<(float Level, float Pitch)>();
      foreach (var around in new Func<double, double>[] { _ => 0.0, _ => Math.PI, _ => Math.PI / 2.0, t => t * 4.0 }) {
        var path = new SoundPath(10000f, 38f, 0.62f, flies: true, hasSides: true);
        var (made, none, piece, sound) = (new float[256], new float[256], new float[256], new List<float>());
        for (var i = 0; i < 700; i++) {
          var t = i * 256.0 / Rate;
          for (var k = 0; k < 256; k++) { made[k] = Tone(t + (k / (double)Rate)) * 0.5f; }
          var jet = new Vector3(0f, 500f, (float)(-speed * t));
          path.Follow(256.0 / Rate, jet + (new Vector3((float)Math.Sin(around(t)), 0.1f, (float)Math.Cos(around(t))) * 20f), jet, Vector3.Forward * speed, Vector3.Forward, aboard: true);
          path.Pass(made, none, piece);
          sound.AddRange(piece);
        }
        Check(path.Late == 0f, $"late by {path.Late} s");
        heard.Add((Level(sound.Skip(Rate)), Pitch([.. sound], 2.0, 4.0)));
      }
      GD.Print($"      at {speed} m/s: {string.Join(", ", heard.Select(one => $"{one.Level:0.000} at {one.Pitch:0.0} Hz"))}");
      Check(heard.All(one => MathF.Abs(one.Level - heard[0].Level) < heard[0].Level * 0.02f && MathF.Abs(one.Pitch - 400f) < 1f), $"differs at {speed} m/s");
    }
  }

  private static void Jumps() {
    var path = new SoundPath(6000f, 38f, 0.8f, flies: false, hasSides: false);
    var sound = Hear(path, Tone, t => new Vector3(0f, 1.7f, t < 3.0 ? -200f : t < 6.0 ? -1200f : -50f), 0.0, 9.0);
    var steepest = 0f;
    for (var i = 1; i < sound.Length; i++) { steepest = MathF.Max(steepest, MathF.Abs(sound[i] - sound[i - 1])); }
    Check(steepest < 0.4f * MathF.Tau * 400f / Rate * 1.2f, $"steps by {steepest}");
    Check(Level(sound.TakeLast(Rate)) > 0.1f, "does not come back");
  }

  private static void StaysFinite() {
    var random = new Random(5);
    var (path, front, piece) = (new SoundPath(10000f, 38f, 0.8f, flies: true, hasSides: true), new float[256], new float[256]);
    Vector3 Any(float most) => new(random.NextSingle() * most, random.NextSingle() * most, random.NextSingle() * most);
    for (var i = 0; i < 20000; i++) {
      for (var k = 0; k < 256; k++) { front[k] = (random.NextSingle() * 2f) - 1f; }
      var wild = random.Next(50) == 0;
      path.Follow(random.NextDouble() * 0.05, wild ? Any(20000f) : Vector3.Zero, random.Next(80) == 0 ? new Vector3(float.NaN, 0f, 0f) : random.Next(9) == 0 ? Vector3.Zero : Any(wild ? 20000f : 300f), Any(random.Next(4) == 0 ? 900f : 100f), random.Next(5) == 0 ? Vector3.Zero : Any(1f));
      path.Pass(front, front, piece);
      if (random.Next(500) == 0) { path.Reset(); }
      Check(piece.All(s => float.IsFinite(s) && MathF.Abs(s) < 6f), $"broken at {i}: {piece.Max()}");
    }
  }

  private static async Task Begins(Tests tests) {
    var camera = new Camera3D { Position = new Vector3(0f, 2f, 12000f), Far = 20000f };
    tests.AddChild(camera);
    camera.MakeCurrent();
    var jet = Vehicle.Create(Garage.Plane.Build(), visuals: true);
    jet.Position = Vector3.Up * 2f;
    jet.Freeze = true;
    tests.AddChild(jet);
    jet.Crew.TrySit(1, 0);
    await tests.Ticks(30);
    Check(!jet.Sound!.Playing, "can be heard beyond its reach");
    camera.Position = new Vector3(0f, 2f, 5000f);
    for (var i = 0; i < 600 && jet.Sound.Late == 0f; i++) { await tests.Ticks(1); }
    Check(jet.Sound.Playing && MathF.Abs(jet.Sound.Late - (5000f / 343f)) < 0.5f, $"late by {jet.Sound.Late} s");
    jet.Sound.Reach = 3000f;
    await tests.Ticks(2);
    Check(!jet.Sound.Playing, "still plays with a shorter reach");
    jet.QueueFree();
    camera.QueueFree();
  }

  /// <summary>To artifacts/voices, as one hears them standing in a field: for the ear, and to compare with recordings.</summary>
  private static void FlyBys() {
    foreach (var (name, file, distance, height, speed, load, unit, reach) in new[] {
      ("jet-100m", "a-10", 60f, 80f, 150f, 0.9f, 38f, 10000f), ("jet-2km", "a-10", 1900f, 600f, 150f, 0.9f, 38f, 10000f),
      ("helicopter-100m", "uh-60", 60f, 80f, 65f, 0.65f, 60f, 6000f) }) {
      var spec = VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build();
      var voice = new VehicleVoice(spec);
      var input = new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, load, 0f, 0f, 0f, spec.Rotor is null ? 0f : 1f, Air: speed);
      var path = new SoundPath(reach, unit, 0.62f, flies: true, voice.HasSides, slaps: spec.Rotor is not null);
      var (front, behind, piece, heard) = (new float[256], new float[256], new float[256], new List<short>());
      const float Before = 25f, After = 35f;
      var highest = 0f;
      for (var t = -Before; t < After; t += 256f / Rate) {
        path.Follow(256.0 / Rate, new Vector3(0f, 1.7f, 0f), new Vector3(distance, height, -speed * t), Vector3.Forward * speed, Vector3.Forward);
        if (t == -Before) {
          for (var i = 0; i < 30f * Rate / 256f; i++) {
            voice.Render(front, voice.HasSides ? behind : default, input);
            path.Fill(front, behind);
          }
        }
        voice.Render(front, voice.HasSides ? behind : default, input);
        path.Pass(front, behind, piece);
        foreach (var s in piece) {
          highest = MathF.Max(highest, MathF.Abs(s));
          heard.Add((short)(Math.Clamp(s, -1f, 1f) * 32000f));
        }
      }
      GD.Print($"      {name}: highest {highest:0.00}");
      VoiceTests.Save(name, [.. heard], Rate);
    }
  }
}

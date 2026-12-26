namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>What a vehicle sounds like, measured: nobody listens in here.</summary>
public static class VoiceTests {
  private const int Rate = VehicleVoice.Rate;

  public static void Register(Tests tests) {
    foreach (var blueprint in Garage.All) {
      tests.Add("voice", $"{blueprint.Name} fires as often as it turns", () => Fires(blueprint));
      tests.Add("voice", $"{blueprint.Name} is louder and brighter with the pedal down", () => Load(blueprint));
      tests.Add("voice", $"{blueprint.Name} is as uneven and as rich as a real engine", () => IsAlive(blueprint));
      tests.Add("voice", $"{blueprint.Name} starts, idles and stops", () => StartsAndStops(blueprint));
    }
    tests.Add("voice", "Growl makes an engine deeper, not quieter", Growls);
    tests.Add("voice", "A turbine has no beat, and whines", Turbine);
    tests.Add("voice", "A rotor beats as often as its blades pass, and slaps coming down", Beats);
    tests.Add("voice", "A helicopter sounds different in its cockpit, and louder with load and speed", Cockpit);
    tests.Add("voice", "A jet sounds different in its cockpit, louder with speed, and shakes in a hard turn", Cabin);
    tests.Add("voice", "Fighters are sharper than a slow jet, and their burner carries for kilometers", Fighters);
    tests.Add("voice", "The wings of a jet strain in a hard turn, and not in level flight", () => Strains(tests));
    tests.Add("voice", "A small helicopter sings higher and does not carry as far", Small);
    tests.Add("voice", "Blades that cross like scissors at the tail growl, three and four times what a pair makes", Crosses);
    tests.Add("voice", "Turned off, a helicopter runs down by ear: its beat gets slower, and quieter", RunsDown);
    tests.Add("voice", "Pulled up hard, a rotor slows down for a moment", Sags);
    tests.Add("voice", "Tracks and tires can be heard rolling", Rolls);
    tests.Add("voice", "The links of a track fall evenly: no hiss, no rattle", Clatters);
    foreach (var blueprint in Garage.All.Append(Garage.Helicopter).Append(Garage.Plane).Append(Fighter(EngineKind.Turbofan)).Append(Fighter(EngineKind.TwinTurbofan))) {
      tests.Add("voice", $"{blueprint.Name} never makes a sound that is no number", () => StaysFinite(blueprint));
    }
    tests.Add("voice", "A jet that goes to idle from any power can still be heard", Idles);
    tests.Add("voice", "A sound that broke comes back", Mends);
    tests.Add("voice", "Twenty voices cost little", Cost);
    tests.Add("hum", "A helicopter in steady flight, for the ear", Hum);
    foreach (var blueprint in Garage.All.Append(Garage.Helicopter).Append(Garage.Plane).Append(Garage.Tank with { Name = "Turbine", Engine = EngineKind.Turbine })) {
      tests.Add("listen", $"{blueprint.Name} drives off, changes gear, coasts and stops", () => Record(tests, blueprint));
    }
  }

  /// <summary>After a second to settle, `seconds` of a steady state.</summary>
  private static float[] Steady(VehicleVoice voice, VoiceInput input, float seconds = 1f, int settle = 2) {
    var piece = new float[256];
    for (var t = 0; t < settle * Rate / 256; t++) { voice.Render(piece, input); }
    var made = new float[(int)(seconds * Rate) / 256 * 256];
    for (var i = 0; i < made.Length; i += 256) { voice.Render(made.AsSpan(i, 256), input); }
    return made;
  }

  private static float Level(float[] sound) => MathF.Sqrt(sound.Average(s => s * s));

  /// <summary>How much of a frequency there is.</summary>
  private static float At(float[] sound, float hertz) {
    var (re, im) = (0.0, 0.0);
    for (var i = 0; i < sound.Length; i++) {
      var window = 0.5 - (0.5 * Math.Cos(Math.Tau * i / sound.Length));
      var turn = Math.Tau * hertz * i / Rate;
      re += sound[i] * window * Math.Cos(turn);
      im += sound[i] * window * Math.Sin(turn);
    }
    return (float)(Math.Sqrt((re * re) + (im * im)) / sound.Length);
  }

  private static void Fires(Blueprint blueprint) {
    var spec = blueprint.Build();
    var rpm = spec.Engine.RedlineRpm * 0.6f;
    var sound = Steady(new VehicleVoice(spec), new VoiceInput(true, rpm, 1f, 0f, 0f, 0f));
    var beat = rpm / 120f * spec.Engine.Cylinders;
    var on = MathF.Max(At(sound, beat), At(sound, beat * 2f));
    foreach (var off in new[] { beat * 0.83f, beat * 1.21f, beat * 1.37f }) {
      Check(on > At(sound, off) * 4f, $"{on} at {beat} Hz, {At(sound, off)} at {off} Hz");
    }
    Check(sound.All(s => float.IsFinite(s) && MathF.Abs(s) <= 1f), "leaves its range");
  }

  /// <summary>Everything goes up and down and back to nothing, thousands of times.</summary>
  private static void StaysFinite(Blueprint blueprint) {
    var (voice, random, piece) = (new VehicleVoice(blueprint.Build()), new Random(7), new float[256]);
    float Some(float most) => random.Next(3) == 0 ? 0f : random.NextSingle() * most;
    for (var change = 0; change < 1500; change++) {
      var input = new VoiceInput(random.Next(12) != 0, Some(6000f), Some(1f), Some(40f), Some(1f), Some(1f), Some(1f), Some(1f), Some(120f), Some(1f));
      for (var i = 0; i < 2; i++) {
        voice.Render(piece, input);
        Check(piece.All(float.IsFinite), $"broken at change {change}, with {input}");
      }
    }
  }

  private static void Idles() {
    var (spec, piece) = (Garage.Plane.Build(), new float[256]);
    var voice = new VehicleVoice(spec);
    for (var power = 1; power <= 2000; power++) {
      foreach (var load in new[] { power / 2000f, 0f }) {
        for (var i = 0; i < 4; i++) {
          voice.Render(piece, new VoiceInput(true, 3000f, load, 0f, 0f, 0f));
          Check(piece.All(float.IsFinite), $"broken at {load}, with {power / 20f} % of its power before");
        }
      }
      Check(Level(piece) > 0.001f, $"silent at idle after {power / 20f} % of its power");
    }
  }

  private static void Mends() {
    var vehicle = Vehicle.Create(Garage.Plane.Build(), visuals: false);
    var sound = VehicleSound.Create(vehicle);
    var frames = new Vector2[2048];
    var path = sound.Path();
    path.Follow(0.1, Vector3.Zero, Vector3.Forward * 10f, Vector3.Zero, Vector3.Forward);
    var runs = new VoiceInput(true, 3000f, 0.8f, 0f, 0f, 0f);
    sound.Make(frames, path, runs with { Speed = float.NaN });
    Check(frames.All(frame => frame.IsFinite()), "passes on what is no number");
    for (var i = 0; i < 20; i++) { sound.Make(frames, path, runs); }
    Check(frames.All(frame => frame.IsFinite()) && frames.Any(frame => MathF.Abs(frame.X) > 0.01f), "stays silent");
    sound.Free();
    vehicle.Free();
  }

  private static void Load(Blueprint blueprint) {
    var spec = blueprint.Build();
    var rpm = spec.Engine.RedlineRpm * 0.6f;
    var (coasts, pulls) = (Steady(new VehicleVoice(spec), new VoiceInput(true, rpm, 0f, 0f, 0f, 0f)), Steady(new VehicleVoice(spec), new VoiceInput(true, rpm, 1f, 0f, 0f, 0f)));
    Check(Level(pulls) > Level(coasts) * 1.6f, $"{Level(coasts)} coasting, {Level(pulls)} pulling");
    Check(Level(pulls) is > 0.08f and < 0.6f, $"{Level(pulls)} pulling");
  }

  /// <summary>
  /// Recorded engines repeat one turn of the camshaft by 15 to 55 percent, and have a tenth or more of their
  /// strength in each octave between 500 Hz and 3 kHz.
  /// </summary>
  private static void IsAlive(Blueprint blueprint) {
    var spec = blueprint.Build();
    foreach (var (rpm, load) in new[] { (spec.Engine.IdleRpm, 0.05f), (spec.Engine.RedlineRpm * 0.7f, 1f) }) {
      var sound = Steady(new VehicleVoice(spec), new VoiceInput(true, rpm, load, 0f, 0f, 0f), seconds: 2f);
      var turn = 120f / rpm * Rate;
      var most = 0f;
      for (var lag = (int)(turn * 0.96f); lag < turn * 1.04f; lag++) {
        var sum = 0f;
        for (var i = lag; i < sound.Length; i++) { sum += sound[i] * sound[i - lag]; }
        most = MathF.Max(most, sum);
      }
      most /= sound.Sum(s => s * s);
      Check(most < 0.8f, $"repeats itself by {most} at {rpm}");

      var (low, high, middle) = (0f, 0f, 0f);
      foreach (var s in sound) {
        low += (s - low) * 0.13f;
        high += (s - high) * 0.57f;
        middle += (high - low) * (high - low);
      }
      Check(MathF.Sqrt(middle / sound.Length) > Level(sound) * 0.35f, $"has {MathF.Sqrt(middle / sound.Length)} of {Level(sound)} in the middle at {rpm}");
    }
  }

  private static void StartsAndStops(Blueprint blueprint) {
    var spec = blueprint.Build();
    var voice = new VehicleVoice(spec);
    var piece = new float[256];
    voice.Render(piece, default);
    Check(voice.IsSilent && piece.All(s => s == 0f), "sounds while off");
    var on = new VoiceInput(true, spec.Engine.IdleRpm, 0f, 0f, 0f, 0f);
    voice.Render(piece, on);
    Check(voice.Rpm < spec.Engine.IdleRpm * 0.5f, "is at once at its speed");
    var idle = Steady(voice, on);
    Check(MathF.Abs(voice.Rpm - spec.Engine.IdleRpm) < 30f, $"idles at {voice.Rpm}");
    Check(Level(idle) is > 0.015f and < 0.3f, $"idles at a level of {Level(idle)}");
    Steady(voice, default, 3f);
    Check(voice.IsSilent, $"still turns with {voice.Rpm}");
  }

  /// <summary>In uneven pairs, so half as often as it fires.</summary>
  private static void Growls() {
    var plain = Garage.Carrier with { Growl = 0f };
    foreach (var (share, load) in new[] { (0.55f, 0.4f), (0.75f, 1f) }) {
      var made = new List<(float Deep, float Level)>();
      foreach (var blueprint in new[] { plain, plain with { Growl = 0.7f } }) {
        var spec = blueprint.Build();
        var rpm = spec.Engine.RedlineRpm * share;
        var sound = Steady(new VehicleVoice(spec), new VoiceInput(true, rpm, load, 0f, 0f, 0f), seconds: 2f);
        made.Add((At(sound, rpm / 240f * spec.Engine.Cylinders) / Level(sound), Level(sound)));
      }
      Check(made[1].Deep > made[0].Deep * 2f, $"{made[0].Deep} at half its beat without, {made[1].Deep} with");
      Check(made[1].Level > made[0].Level && made[1].Level < 0.6f, $"{made[0].Level} without, {made[1].Level} with");
    }
  }

  private static void Turbine() {
    var spec = (Garage.Tank with { Engine = EngineKind.Turbine }).Build();
    var sound = Steady(new VehicleVoice(spec), new VoiceInput(true, 2000f, 1f, 0f, 0f, 0f), settle: 9);
    var high = Enumerable.Range(-20, 41).Max(i => At(sound, 4480f + i));
    Check(high > At(sound, 200f), $"{high} high up, {At(sound, 200f)} at 200 Hz");
    Check(Level(sound) is > 0.08f and < 0.6f, $"{Level(sound)}");
  }

  private static void Beats() {
    var spec = Garage.Helicopter.Build();
    var flies = new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.6f, 0f, 0f, 0f, Rotor: 1f);
    var sound = Steady(new VehicleVoice(spec), flies, seconds: 4f, settle: 6);
    // How loud it is from one moment to the next beats, not the wave itself.
    var loud = new float[sound.Length];
    var level = 0f;
    for (var i = 0; i < sound.Length; i++) { loud[i] = level += (MathF.Abs(sound[i]) - level) * 0.02f; }
    var mean = loud.Average();
    for (var i = 0; i < loud.Length; i++) { loud[i] -= mean; }
    var beat = spec.Rotor!.Speed * spec.Rotor.Blades / MathF.Tau;
    foreach (var off in new[] { beat * 0.7f, beat * 1.35f, beat * 1.6f }) {
      Check(At(loud, beat) > At(loud, off) * 4f, $"{At(loud, beat)} at {beat} Hz, {At(loud, off)} at {off} Hz");
    }
    var slaps = Steady(new VehicleVoice(spec), flies with { Sink = 1f }, seconds: 4f, settle: 6);
    GD.Print($"      level {Level(sound):0.00}, coming down {Level(slaps):0.00}");
    Check(Level(sound) is > 0.1f and < 0.6f && Level(slaps) > Level(sound) * 1.05f, $"{Level(sound)}, coming down {Level(slaps)}");
    var voice = new VehicleVoice(spec);
    Steady(voice, flies);
    Steady(voice, default, 1f, settle: 16);
    Check(voice.IsSilent, "never falls silent");
  }

  private static void Cockpit() {
    var spec = Garage.Helicopter.Build();
    Check(new VehicleVoice(spec).HasCockpit && !new VehicleVoice(Garage.Truck.Build()).HasCockpit, "a cockpit where there is none, or none");
    var hovers = new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.6f, 0f, 0f, 0f, Rotor: 1f, Inside: 1f);
    float[] Hear(VoiceInput input) => Steady(new VehicleVoice(spec), input, seconds: 4f, settle: 6);
    var (inside, outside) = (Hear(hovers), Hear(hovers with { Inside = 0f }));
    var (bright, brightOutside) = (Bright(inside) / Level(inside), Bright(outside) / Level(outside));
    Check(bright < brightOutside * 0.7f, $"as bright inside, {bright}, as outside, {brightOutside}");
    var (fast, pulls) = (Level(Hear(hovers with { Air = 70f })), Level(Hear(hovers with { Load = 1f })));
    GD.Print($"      level inside {Level(inside):0.00}, fast {fast:0.00}, pulling up {pulls:0.00}, outside {Level(outside):0.00}");
    Check(Level(inside) is > 0.08f and < 0.4f && fast > Level(inside) * 1.15f && pulls > Level(inside) * 1.1f, $"{Level(inside)}, fast {fast}, pulling up {pulls}");
  }

  private static void Cabin() {
    var spec = Garage.Plane.Build();
    Check(new VehicleVoice(spec).HasCockpit, "no cockpit");
    var flies = new VoiceInput(true, spec.Engine.RedlineRpm * 0.7f, 0.6f, 0f, 0f, 0f, Air: 60f, Inside: 1f);
    float[] Hear(VoiceInput input) => Steady(new VehicleVoice(spec), input, seconds: 4f, settle: 6);
    var (inside, outside) = (Hear(flies), Hear(flies with { Inside = 0f }));
    var (bright, brightOutside) = (Bright(inside) / Level(inside), Bright(outside) / Level(outside));
    Check(bright < brightOutside * 0.8f, $"as bright inside, {bright}, as outside, {brightOutside}");
    var (fast, turns) = (Level(Hear(flies with { Air = 180f })), Level(Hear(flies with { Air = 180f, Sink = 1f })));
    GD.Print($"      level inside {Level(inside):0.00}, fast {fast:0.00}, in a hard turn {turns:0.00}, outside {Level(outside):0.00}");
    Check(Level(inside) is > 0.04f and < 0.4f && fast > Level(inside) * 1.3f && turns > fast * 1.2f, $"{Level(inside)}, fast {fast}, in a hard turn {turns}");

    // Outside, neither speed nor a hard turn changes anything, and inside nothing is left of what goes out behind it.
    Check(Hear(flies with { Inside = 0f, Air = 180f, Sink = 1f }).SequenceEqual(outside), "the cockpit is heard outside");
    var (voice, piece, behind) = (new VehicleVoice(spec), new float[256], new float[256]);
    for (var i = 0; i < 40; i++) { voice.Render(piece, behind, flies); }
    Check(Level(behind) < 1e-6f && Level(piece) > 0.01f, $"{Level(behind)} behind it, {Level(piece)} in it");
  }

  private static Blueprint Fighter(EngineKind engine) => Garage.Plane with { Name = $"{engine}", Engine = engine, Wings = new WingPlacement { Burner = true } };

  private static void Fighters() {
    float[] Behind(Blueprint blueprint, float load) {
      var (voice, piece, behind) = (new VehicleVoice(blueprint.Build()), new float[256], new float[256]);
      var made = new List<float>();
      for (var i = 0; i < 7 * Rate / 256; i++) {
        voice.Render(piece, behind, new VoiceInput(true, 15000f, load, 0f, 0f, 0f));
        if (i > 4 * Rate / 256) { made.AddRange(behind); }
      }
      return [.. made];
    }
    // What is left of it after some kilometers of air.
    float Far(float[] sound) {
      var (low, far) = (0f, new float[sound.Length]);
      for (var i = 0; i < sound.Length; i++) { far[i] = low += (sound[i] - low) * 0.04f; }
      return Level(far);
    }
    var slow = Behind(Garage.Plane, 0.8f);
    foreach (var engine in new[] { EngineKind.Turbofan, EngineKind.TwinTurbofan }) {
      var (dry, burns) = (Behind(Fighter(engine), 0.8f), Behind(Fighter(engine), 1f));
      GD.Print($"      {engine}: bright {Bright(dry) / Level(dry):0.00}, slow jet {Bright(slow) / Level(slow):0.00}; from afar {Far(dry):0.000}, burning {Far(burns):0.000}");
      Check(Bright(dry) / Level(dry) > Bright(slow) / Level(slow) * 1.15f, $"{engine} is not sharper");
      Check(Far(burns) > Far(dry) * 1.6f, $"{engine} burning {Far(burns)}, else {Far(dry)}");
    }
  }

  private static void Strains(Tests tests) {
    var vehicle = Vehicle.Create(Garage.Plane.Build(), visuals: false);
    tests.AddChild(vehicle);
    var sound = VehicleSound.Create(vehicle);
    var wings = vehicle.Spec.Wings!;
    float At(float speed, float angle) {
      vehicle.LinearVelocity = new Vector3(0f, -MathF.Sin(angle), -MathF.Cos(angle)) * speed;
      return sound.Strain(wings);
    }
    var fast = wings.StallSpeed(vehicle.Spec.Mass) * 2f;
    // Its wheels are still out.
    Check(At(fast, 0.02f) < 0.45f, $"{At(fast, 0.02f)} in level flight");
    Check(At(fast, wings.Stall * 0.65f) > At(fast, 0.02f) + 0.4f, $"{At(fast, wings.Stall * 0.65f)} in a hard turn");
    Check(At(10f, wings.Stall) == 0f, "on the way to the runway");
    sound.Free();
    vehicle.Free();
  }

  /// <summary>How much of it is above some 1500 Hz.</summary>
  private static float Bright(float[] sound) {
    var (low, high) = (0f, new float[sound.Length]);
    for (var i = 0; i < sound.Length; i++) { high[i] = sound[i] - (low += (sound[i] - low) * 0.35f); }
    return Level(high);
  }

  private static void Small() {
    var (large, small) = (Garage.Helicopter.Build(), VehicleConfig.Load("res://demo/vehicles/mh-6.json").Build());
    // The fan in the tail of a Ka-60 has short blades, and many: a note, no beat.
    var fan = VehicleConfig.Load("res://demo/vehicles/ka-60.json").Build();
    float[] Hear(VehicleSpec spec) => Steady(new VehicleVoice(spec), new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.5f, 0f, 0f, 0f, Rotor: 1f), seconds: 2f, settle: 6);
    // Blades of the small rotor that pass in a second, and how clearly they stand out.
    foreach (var (spec, hertz) in new[] { (small, 200f / 0.71f * 4f / MathF.Tau), (fan, 200f / 0.7f * 11f / MathF.Tau) }) {
      var sound = Hear(spec);
      float Near(float at) => Enumerable.Range(-20, 41).Max(i => At(sound, at * (1f + (i / 1000f))));
      GD.Print($"      {spec.Name}: {Near(hertz):0.000} at {hertz:0} Hz, {Near(hertz * 1.12f):0.000} beside it");
      Check(Near(hertz) > Near(hertz * 1.12f) * 1.6f, $"{spec.Name} has no small rotor at {hertz} Hz");
    }
    float Reach(VehicleSpec spec) {
      var vehicle = Vehicle.Create(spec, visuals: false);
      var sound = VehicleSound.Create(vehicle);
      var reach = sound.Reach;
      sound.Free();
      vehicle.Free();
      return reach;
    }
    Check(Reach(small) < Reach(large) * 0.8f, $"{Reach(small)} m, large {Reach(large)} m");
  }

  // As measured on recordings of an AH-64, whose small rotor makes 142 and 189 Hz, and next to nothing at 236.
  private static void Crosses() {
    var spec = VehicleConfig.Load("res://demo/vehicles/ah-64.json").Build();
    var pair = spec.Rotor!.Speed * 5f * 2f / MathF.Tau;
    float[] Heard(RotorSpec rotor) {
      var sound = Steady(new VehicleVoice(spec with { Rotor = rotor }), new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.5f, 0f, 0f, 0f, Rotor: 1f), seconds: 4f, settle: 6);
      return [.. Enumerable.Range(1, 5).Select(times => Enumerable.Range(-12, 25).Max(i => At(sound, pair * times * (1f + (i / 1000f)))))];
    }
    var (crossed, even) = (Heard(spec.Rotor), Heard(spec.Rotor with { TailAngle = 0f }));
    GD.Print($"      crossed {string.Join(' ', crossed.Select(at => $"{at:0.000}"))}, even {string.Join(' ', even.Select(at => $"{at:0.000}"))}");
    Check(crossed[2] > even[2] * 2f && crossed[2] > crossed[0] && crossed[2] > crossed[4] * 3f && crossed[3] > crossed[4] * 2f, $"{string.Join(' ', crossed)} at {pair} Hz and its multiples");
    Check(MathF.Abs(spec.Rotor.TailTurn(1) - Mathf.DegToRad(55f)) < 0.001f && MathF.Abs(spec.Rotor.TailTurn(2) - MathF.PI) < 0.001f, "the blades are elsewhere");
  }

  private static void RunsDown() {
    var spec = Garage.Helicopter.Build();
    var voice = new VehicleVoice(spec);
    Steady(voice, new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.5f, 0f, 0f, 0f, Rotor: 1f), settle: 6);
    var last = float.MaxValue;
    foreach (var turns in new[] { 0.75f, 0.5f, 0.25f }) {
      var sound = Steady(voice, new VoiceInput(false, 0f, 0f, 0f, 0f, 0f, Rotor: turns), seconds: 4f, settle: 4);
      var (loud, level) = (new float[sound.Length], 0f);
      for (var i = 0; i < sound.Length; i++) { loud[i] = level += (MathF.Abs(sound[i]) - level) * 0.02f; }
      var mean = loud.Average();
      for (var i = 0; i < loud.Length; i++) { loud[i] -= mean; }
      var beat = spec.Rotor!.Speed * spec.Rotor.Blades / MathF.Tau * turns;
      GD.Print($"      at {turns:0.00}: level {Level(sound):0.000}, {At(loud, beat):0.0000} at {beat:0.0} Hz, {At(loud, beat * 1.4f):0.0000} beside it");
      Check(At(loud, beat) > At(loud, beat * 1.4f) * 3f && Level(sound) < last && Level(sound) > 0.004f, $"{Level(sound)} loud at {turns}, {At(loud, beat)} at {beat} Hz");
      last = Level(sound);
    }
  }

  private static void Sags() {
    var spec = Garage.Helicopter.Build();
    var (voice, flies) = (new VehicleVoice(spec), new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, 0.5f, 0f, 0f, 0f, Rotor: 1f));
    Steady(voice, flies, settle: 6);
    var pulls = Steady(voice, flies with { Load = 1f }, seconds: 0.75f, settle: 0);
    var after = Steady(voice, flies with { Load = 1f }, seconds: 0.75f, settle: 6);
    // The small rotor hums with the large one.
    var hums = spec.Rotor!.Speed * 5f * spec.Rotor.TailBlades / MathF.Tau;
    float Pitch(float[] sound) => Enumerable.Range(-60, 81).Select(i => hums * (1f + (i / 1000f))).MaxBy(hertz => At(sound, hertz));
    Check(Pitch(pulls) < Pitch(after) * 0.99f, $"{Pitch(pulls)} Hz as it pulls up, {Pitch(after)} Hz after");
  }

  private static void Clatters() {
    var spec = Garage.Tank.Build();
    foreach (var (speed, inside) in new[] { (2f, 0f), (2f, 1f), (5f, 0f), (9f, 0f), (9f, 1f) }) {
      // The engine is off, so there is nothing else to hear.
      var sound = Steady(new VehicleVoice(spec), new VoiceInput(false, 0f, 0f, speed, 0f, 0f, Inside: inside), 8f, 1);
      var bursts = sound.Zip(sound.Skip(1), (before, now) => (now - before) * (now - before)).Chunk(Rate / 100).Select(piece => MathF.Sqrt(piece.Average())).Order().ToArray();
      var (quiet, loudest) = (bursts[bursts.Length / 10] / bursts.Average(), bursts[^(bursts.Length / 200)] / bursts.Average());
      Check(loudest < (speed < 3f ? 4f : 2.4f), $"at {speed} m/s, inside {inside}, one is {loudest} times as loud as usual");
      Check(speed > 3f || quiet < 0.5f, $"at {speed} m/s, inside {inside}, there is {quiet} between two of them");
    }
  }

  private static void Rolls() {
    foreach (var blueprint in new[] { Garage.Tank, Garage.Pickup }) {
      var spec = blueprint.Build();
      var (slow, fast) = (Level(Steady(new VehicleVoice(spec), new VoiceInput(false, 0f, 0f, 3f, 0f, 0f))), Level(Steady(new VehicleVoice(spec), new VoiceInput(false, 0f, 0f, 14f, 0f, 0f))));
      Check(slow > 0.0005f && fast > slow * 1.5f && fast < 0.4f, $"{blueprint.Name}: {slow} slow, {fast} fast");
    }
  }

  /// <summary>Drives a while and writes what that sounds like to artifacts/voices, for somebody with ears.</summary>
  /// <summary>Steady flight, to be compared with recordings.</summary>
  private static void Hum() {
    var spec = VehicleConfig.Load("res://demo/vehicles/uh-60.json").Build();
    foreach (var (name, load, sink, rotor) in new[] { ("hover", 0.65f, 0f, 1f), ("cruise", 0.65f, 0.1f, 1f), ("sinking", 0.5f, 1f, 1f), ("slow", 0.1f, 0f, 0.4f) }) {
      var sound = Steady(new VehicleVoice(spec), new VoiceInput(true, spec.Engine.RedlineRpm * 0.95f, load, 0f, 0f, 0f, rotor, sink), 12f, 6);
      GD.Print($"      {name}: level {Level(sound):0.00}, highest {sound.Max(MathF.Abs):0.00}");
      Save(name, [.. sound.Select(s => (short)(s * 32000f))], Rate);
    }
  }

  internal static void Save(string name, short[] made, int rate) {
    var bytes = new byte[made.Length * 2];
    Buffer.BlockCopy(made, 0, bytes, 0, bytes.Length);
    DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("res://artifacts/voices"));
    using var wav = new AudioStreamWav { Data = bytes, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate };
    Check(wav.SaveToWav($"res://artifacts/voices/{name}.wav") == Error.Ok, "cannot be written");
  }

  private static async Task Record(Tests tests, Blueprint blueprint) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000f, 2f, 4000f) }, Position = Vector3.Down });
    tests.AddChild(floor);
    var vehicle = Vehicle.Create(blueprint.Build());
    vehicle.Position = Vector3.Up * 0.3f;
    tests.AddChild(vehicle);
    var voice = new VehicleVoice(vehicle.Spec);
    var made = new List<short>();
    var piece = new float[Rate / 60];
    await tests.Ticks(30);
    for (var tick = 0; tick < 60 * 24; tick++) {
      var second = tick / 60f;
      if (tick == 30) { vehicle.Crew.TrySit(1, 0); }
      if (tick == 60 * 21) { vehicle.Crew.Leave(1); }
      vehicle.Input = vehicle.Spec.Rotor is not null
        ? second switch { < 9f => default, < 13f => new VehicleInput(0f, 0f, Climb: 1f), < 17f => new VehicleInput(1f, 0f), _ => new VehicleInput(0f, 0f, Climb: -1f) }
        : second switch { < 4f => default, < 13f => new VehicleInput(1f, 0f), < 16f => default, < 20f => new VehicleInput(-1f, 0f), _ => VehicleInput.Parked };
      await tests.Ticks(1);
      voice.Render(piece, vehicle.Sound!.Listen());
      foreach (var s in piece) { made.Add((short)(s * 32000f)); }
    }
    Save(blueprint.Name.Split(' ')[0].ToLowerInvariant(), [.. made], piece.Length * 60);
  }

  private static void Cost() {
    var voices = Enumerable.Range(0, 20).Select(i => new VehicleVoice(Garage.All[i % Garage.All.Count].Build())).ToArray();
    var piece = new float[256];
    foreach (var voice in voices) { voice.Render(piece, new VoiceInput(true, 2000f, 1f, 10f, 0.5f, 0.5f)); }
    // The best of some short rounds: other suites run beside this one, and what they take is not its cost.
    var spent = double.MaxValue;
    for (var round = 0; round < 10; round++) {
      var clock = Stopwatch.StartNew();
      for (var made = 0; made < Rate / 5; made += 256) {
        foreach (var voice in voices) { voice.Render(piece, new VoiceInput(true, 2000f, 1f, 10f, 0.5f, 0.5f)); }
      }
      spent = Math.Min(spent, clock.Elapsed.TotalMilliseconds * 5.0);
    }
    GD.Print($"      20 voices: {spent:0} ms for each second");
    // A fifth of this with optimized code.
    Check(spent < 500.0, $"{spent} ms for each second");
  }
}

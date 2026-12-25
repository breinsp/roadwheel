namespace Roadwheel.Test;

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Prints what the presets can do: <c>-- --suite=figures</c>.</summary>
public static class Figures {
  public static void Register(Tests tests) {
    tests.Add("figures", "fleet", () => Fleet(tests));
    foreach (var file in DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json"))) {
      var blueprint = VehicleConfig.Load($"res://demo/vehicles/{file}");
      if (!blueprint.Flies) { tests.Add("climb", file, () => Hills(blueprint)); }
    }
    foreach (var blueprint in Garage.All) {
      tests.Add("climb", blueprint.Name, () => Hills(blueprint));
      tests.Add("figures", blueprint.Name, () => Print(blueprint));
      tests.Add("feel", $"{blueprint.Name} steers", () => Steering(blueprint));
      tests.Add("grip", $"{blueprint.Name} on soft ground", () => OnGround(blueprint));
      tests.Add("feel", $"{blueprint.Name} over beams", () => Beams(tests, blueprint));
    }
  }

  /// <summary>What a tick costs with many vehicles in the physics engine, and the garbage it makes.</summary>
  private static async Task Fleet(Tests tests) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000f, 2f, 4000f) }, Position = Vector3.Down });
    tests.AddChild(floor);
    var fleet = new Vehicle[60];
    for (var i = 0; i < fleet.Length; i++) {
      fleet[i] = Vehicle.Create(Garage.All[i % 6].Build(), visuals: false);
      fleet[i].Position = new Vector3((i % 10 * 150f) - 750f, 0.2f, (i / 10 * 150f) - 400f);
      tests.AddChild(fleet[i]);
    }
    await tests.Ticks(120);
    for (var pass = 0; pass < 2; pass++) {
      foreach (var vehicle in fleet) { vehicle.Input = pass == 0 ? new VehicleInput(0.6f, 0.3f) : VehicleInput.Parked; }
      await tests.Ticks(pass == 0 ? 120 : 900);
      var bytes = GC.GetTotalAllocatedBytes();
      var wall = Stopwatch.StartNew();
      await tests.Ticks(300);
      var all = wall.Elapsed.TotalMilliseconds / 300d;
      bytes = GC.GetTotalAllocatedBytes() - bytes;
      // The vehicles alone, without the physics engine's own work. A hundred pushes in one tick would throw them about.
      var states = Array.ConvertAll(fleet, vehicle => vehicle.Capture());
      var own = Stopwatch.StartNew();
      for (var i = 0; i < 100; i++) {
        foreach (var vehicle in fleet) { vehicle._PhysicsProcess(Bench.Tick); }
      }
      var script = own.Elapsed.TotalMilliseconds / 100d;
      for (var i = 0; i < fleet.Length; i++) { fleet[i].Restore(states[i]); }
      await tests.Ticks(1);
      GD.Print($"60 vehicles {(pass == 0 ? "driving" : "parked")}: {all:0.00} ms a tick, {script:0.00} ms of it in vehicles, {bytes / 300} bytes of garbage");
    }
  }

  /// <summary>Up slopes for 30 s: the speed at the end, and how often it changed gears.</summary>
  private static void Hills(Blueprint blueprint) {
    foreach (var surface in new[] { Surface.Grass, Surface.Asphalt }) { Hills(blueprint, surface); }
  }

  private static void Hills(Blueprint blueprint, Surface surface) {
    var line = $"{blueprint.Name,-15} {surface.Name,-8}";
    foreach (var slope in new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f }) {
      var bench = new Bench(blueprint.Build(), slope) { Surface = surface };
      bench.Run(1f, VehicleInput.Parked);
      var (gear, shifts) = (1, 0);
      bench.Run(30f, b => {
        if (b.Sim.Drive.Gear != gear) { (gear, shifts) = (b.Sim.Drive.Gear, shifts + 1); }
        return new VehicleInput(1f, 0f);
      });
      line += $" | {slope:0.0}: {bench.Speed * 3.6f,5:0.0} km/h {shifts,2}";
    }
    var flat = new Bench(blueprint.Build());
    flat.Run(1f, VehicleInput.Parked);
    while (flat.Speed < 40f / 3.6f && flat.Time < 60f) { flat.Run(Bench.Tick, new VehicleInput(1f, 0f)); }
    line += $" | 0 to 40 in {flat.Time - 1f:0.0} s, top {new Bench(blueprint.Build()).ReachTopSpeed() * 3.6f:0} km/h";
    GD.Print(line);
  }

  /// <summary>Seconds from turning the wheel to 80 % of the turn, and back to 20 % after letting go.</summary>
  private static void Steering(Blueprint blueprint) {
    var line = $"{blueprint.Name,-12}";
    foreach (var speed in new[] { 5f, 12f, 20f }) {
      var bench = new Bench(blueprint.Build());
      VehicleInput Hold(Bench b, float steer) => new(Math.Clamp((speed - b.Speed) * 0.5f, 0f, 1f), steer);
      while (bench.Speed < speed - 0.2f && bench.Time < 60f) { bench.Run(Bench.Tick, b => Hold(b, 0f)); }
      if (bench.Speed < speed - 1f) { continue; }
      var yaw = new float[120];
      for (var i = 0; i < yaw.Length; i++) {
        bench.Run(Bench.Tick, b => Hold(b, 1f));
        yaw[i] = -bench.Body.Spin.Y;
      }
      var steady = yaw[^1];
      var into = Array.FindIndex(yaw, y => y > 0.8f * steady);
      var back = 0;
      while (-bench.Body.Spin.Y > 0.2f * steady && back < 200) { bench.Run(Bench.Tick, b => Hold(b, 0f)); back++; }
      line += $" | {speed,2} m/s: in {(into + 1) / 60f:0.00} s, out {back / 60f:0.00} s, {yaw[14]:0.00} rad/s after 0.25 s, {steady:0.00} after 2 s at {bench.Speed:0.0} m/s";
    }
    GD.Print(line);
  }

  /// <summary>Full steering at a held speed and with the pedal down, on three kinds of ground.</summary>
  private static void OnGround(Blueprint blueprint) {
    foreach (var surface in new[] { Surface.Asphalt, Surface.Dirt, Surface.Grass, Surface.Mud }) {
      var line = $"{blueprint.Name,-12} {surface.Name,-8}";
      foreach (var (speed, floored) in new[] { (6f, false), (11f, false), (16f, false), (11f, true) }) {
        var bench = new Bench(blueprint.Build()) { Surface = surface };
        while (bench.Speed < speed && bench.Time < 60f) { bench.Run(Bench.Tick, new VehicleInput(1f, 0f)); }
        var (turned, quarter, most, slide) = (0f, 0f, 0f, 0f);
        var from = bench.Time;
        bench.Run(8f, b => {
          turned -= b.Body.Spin.Y * Bench.Tick;
          if (quarter == 0f && turned > MathF.PI / 2f) { quarter = b.Time - from; }
          most = MathF.Max(most, Slip(b));
          slide += Slip(b) / 480f;
          return new VehicleInput(floored ? 1f : Math.Clamp((speed - b.Speed) * 0.5f, 0f, 1f), 1f);
        });
        var g = MathF.Abs(bench.Body.Velocity.Length() * bench.Body.Spin.Y) / 9.8f;
        line += $" | {(floored ? "floored" : $"{speed} m/s")}: 90° in {quarter:0.0} s, {g:0.00} g, slides {slide:0}° (most {most:0}°), {bench.Speed:0.0} m/s";
      }
      foreach (var (what, input) in new[] { ("braking in a bend", new VehicleInput(-1f, 1f)), ("rolling out", default) }) {
        var bench = new Bench(blueprint.Build()) { Surface = surface };
        while (bench.Speed < 14f && bench.Time < 60f) { bench.Run(Bench.Tick, new VehicleInput(1f, 0f)); }
        var (from, at, turned) = (bench.Time, bench.Body.Center, 0f);
        while (bench.Speed > 3f && bench.Time - from < 60f) {
          bench.Run(Bench.Tick, b => { turned -= b.Body.Spin.Y * Bench.Tick; return input; });
        }
        line += $" | {what}: {bench.Time - from:0.0} s, {(bench.Body.Center - at).Length():0} m, {Mathf.RadToDeg(turned):0}°";
      }
      GD.Print(line);
    }

    // The angle between where it points and where it goes.
    static float Slip(Bench b) {
      var flat = b.Body.Velocity;
      return flat.Length() < 1f ? 0f : Mathf.RadToDeg(MathF.Abs(MathF.Atan2(flat.Dot(b.Body.Rotation.X), flat.Dot(b.Ahead))));
    }
  }

  /// <summary>The largest move of a wheel against the hull in a tick, and the largest change of that move.</summary>
  private static async Task Beams(Tests tests, Blueprint blueprint) {
    void Box(Vector3 size, Vector3 at) {
      var body = new StaticBody3D { Position = at };
      body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
      tests.AddChild(body);
    }
    Box(new Vector3(200f, 2f, 400f), Vector3.Down);
    for (var i = 0; i < 6; i++) { Box(new Vector3(12f, 0.24f, 0.4f), new Vector3(0f, 0f, -20f - (i * 2.5f))); }
    var vehicle = Vehicle.Create(blueprint.Build());
    vehicle.Position = Vector3.Up * 0.1f;
    tests.AddChild(vehicle);
    await tests.Ticks(60);
    var count = vehicle.Spec.Wheels.Count;
    var (hub, move) = (new float[count], new float[count]);
    var (fastest, roughest, hull, before, high) = (0f, 0f, 0f, 0f, 0f);
    var (deepest, depth, samples) = (0f, 0f, 0);
    for (var t = 0; t < 900 && vehicle.GlobalPosition.Z > -42f; t++) {
      vehicle.Input = new VehicleInput(Math.Clamp(5f - vehicle.Speed, 0f, 1f), 0f);
      await tests.Ticks(1);
      for (var i = 0; i < count; i++) {
        var now = vehicle.Sim.Reports[i].Compression;
        var by = now - hub[i];
        if (t > 60) {
          fastest = MathF.Max(fastest, MathF.Abs(by));
          roughest = MathF.Max(roughest, MathF.Abs(by - move[i]));
        }
        (hub[i], move[i]) = (now, by);
        var sunk = MathF.Max(0f, -vehicle.Sim.Wheels[i].Step);
        deepest = MathF.Max(deepest, sunk);
        if (sunk > 0.005f) { depth += sunk; samples++; }
      }
      hull = MathF.Max(hull, MathF.Abs(vehicle.LinearVelocity.Y - before));
      before = vehicle.LinearVelocity.Y;
      high = MathF.Max(high, vehicle.GlobalPosition.Y);
    }
    GD.Print($"{blueprint.Name,-12} beams at {vehicle.Speed:0.0} m/s: wheel moves {fastest * 1000f:0} mm in a tick, changes by {roughest * 1000f:0} mm, sinks in {deepest * 1000f:0} mm for {samples / 60f / count / 6f * 1000f:0} ms, {depth / Math.Max(1, samples) * 1000f:0} on average | hull jolts {hull * 60f:0.0} m/s², rises {high:0.00} m");
  }

  private static void Print(Blueprint blueprint) {
    var spec = blueprint.Build();
    var go = new VehicleInput(1f, 0f);
    var bench = new Bench(spec);
    bench.Run(1f, VehicleInput.Parked);
    var from = bench.Time;
    while (bench.Speed < 50f / 3.6f && bench.Time < 60f) { bench.Run(Bench.Tick, go); }
    var sprint = bench.Time - from;
    var at = bench.Body.Center;
    while (bench.Speed > 0.1f && bench.Time < 90f) { bench.Run(Bench.Tick, new VehicleInput(0f, 0f, 1f)); }
    var stop = (bench.Body.Center - at).Length();
    var top = new Bench(spec).ReachTopSpeed() * 3.6f;

    var circle = new Bench(spec);
    circle.Run(20f, b => new VehicleInput(b.Speed < 3f ? 0.5f : 0f, 1f));
    var tight = 2f * MathF.Abs(circle.Speed / circle.Body.Spin.Y);
    var fast = new Bench(spec);
    var g = 0f;
    fast.Run(20f, b => {
      if (b.Time > 14f) { g += MathF.Abs(b.Speed * b.Body.Spin.Y) / 9.8f / 360f; }
      return new VehicleInput(Math.Clamp(12f - b.Speed, 0f, 1f), b.Time < 8f ? 0f : 1f);
    });

    var timer = Stopwatch.StartNew();
    new Bench(spec).Run(100f, go);
    var cost = timer.Elapsed.TotalMilliseconds * 1000d / 6000d;
    GD.Print($"{blueprint.Name,-12} 0-50 km/h {sprint,5:0.0} s | top {top,4:0} km/h | 50-0 {stop,5:0.0} m | circle {tight,5:0.0} m | corner {g:0.00} g at {fast.Speed:0.0} m/s | tick {cost:0.0} µs");
  }
}

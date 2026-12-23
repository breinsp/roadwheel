namespace Roadwheel.Test;

using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;

/// <summary>Prints what the presets can do: <c>-- --suite=figures</c>.</summary>
public static class Figures {
  public static void Register(Tests tests) {
    tests.Add("figures", "fleet", () => Fleet(tests));
    foreach (var blueprint in Garage.All) {
      tests.Add("figures", blueprint.Name, () => Print(blueprint));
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
      fleet[i].Position = new Vector3((i % 10 * 40f) - 200f, 0.2f, i / 10 * 40f);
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
      // The vehicles alone, without the physics engine's own work.
      var own = Stopwatch.StartNew();
      for (var i = 0; i < 100; i++) {
        foreach (var vehicle in fleet) { vehicle._PhysicsProcess(Bench.Tick); }
      }
      var script = own.Elapsed.TotalMilliseconds / 100d;
      await tests.Ticks(1);
      GD.Print($"60 vehicles {(pass == 0 ? "driving" : "parked")}: {all:0.00} ms a tick, {script:0.00} ms of it in vehicles, {bytes / 300} bytes of garbage");
    }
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

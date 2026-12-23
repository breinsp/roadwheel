namespace Roadwheel.Test;

using System;
using System.Linq;
using Godot;
using static Tests;

public static class SimTests {
  private static readonly VehicleInput _go = new(1f, 0f);
  private static readonly VehicleInput _stop = new(0f, 0f, 1f);

  public static void Register(Tests tests) {
    foreach (var blueprint in Garage.All) {
      var name = blueprint.Name;
      var spec = blueprint.Build();
      tests.Add("sim", $"{name} stands level on its springs", () => Stands(spec, blueprint));
      tests.Add("sim", $"{name} holds on a slope without creeping", () => Holds(spec));
      tests.Add("sim", $"{name} reaches its top speed", () => TopSpeed(spec, blueprint));
      tests.Add("sim", $"{name} stops as its grip allows", () => Stops(spec, blueprint));
      tests.Add("sim", $"{name} turns the way it is steered, on its wheels", () => Turns(spec));
      tests.Add("sim", $"{name} drives backward, after it has stopped", () => Reverses(spec));
      tests.Add("sim", $"{name} climbs", () => Climbs(spec));
    }
    tests.Add("sim", "Ice takes far longer to stop on than asphalt", Ice);
    tests.Add("sim", "A locked wheel does not steer", LockedWheel);
    tests.Add("sim", "The handbrake lets the back out", Handbrake);
    tests.Add("sim", "A tank turns on the spot", Pivot);
    tests.Add("sim", "The same input gives the same drive, bit for bit", SameTwice);
    tests.Add("sim", "A state put back carries on the same", PutBack);
    tests.Add("seeds", "Vehicles of 200 seeds stand, drive and stay on their wheels", Seeds);
  }

  private static void Stands(VehicleSpec spec, Blueprint blueprint) {
    var bench = new Bench(spec);
    bench.Run(5f, VehicleInput.Parked);
    var moved = bench.Body.Center - bench.Start;
    Check(moved.Length() < 0.02f, $"moved {moved}");
    Check(bench.Body.Rotation.Y.Dot(Vector3.Up) > 0.9999f, $"leans, up is {bench.Body.Rotation.Y}");
    var load = bench.Sim.Reports.Sum(r => r.Load);
    Check(MathF.Abs((load / (spec.Mass * 9.8f)) - 1f) < 0.01f, $"wheels carry {load} N of {spec.Mass * 9.8f}");
    foreach (var report in bench.Sim.Reports) {
      Check(MathF.Abs(report.Compression - blueprint.Sag) < 0.02f, $"sags {report.Compression}, not {blueprint.Sag}");
    }
  }

  private static void Holds(VehicleSpec spec) {
    var bench = new Bench(spec, 0.35f);
    bench.Run(3f, VehicleInput.Parked);
    var settled = bench.Body.Center;
    bench.Run(20f, VehicleInput.Parked);
    var crept = (bench.Body.Center - settled).Length();
    Check(crept < 0.005f, $"crept {crept * 1000f:0.0} mm in 20 s");
  }

  private static void TopSpeed(VehicleSpec spec, Blueprint blueprint) {
    var speed = new Bench(spec).ReachTopSpeed();
    Check(speed > blueprint.TopSpeed * 0.85f && speed < blueprint.TopSpeed * 1.1f, $"{speed * 3.6f:0} km/h, wanted {blueprint.TopSpeed * 3.6f:0}");
  }

  private static void Stops(VehicleSpec spec, Blueprint blueprint) {
    var bench = new Bench(spec);
    bench.Run(1f, VehicleInput.Parked);
    var speed = blueprint.TopSpeed * 0.6f;
    bench.Run(60f, b => b.Speed < speed ? _go : new VehicleInput(0f, 0f));
    var (from, at) = (bench.Speed, bench.Body.Center);
    while (bench.Speed > 0.1f && bench.Time < 100f) { bench.Run(Bench.Tick, _stop); }
    var distance = (bench.Body.Center - at).Length();
    var g = from * from / (2f * distance) / 9.8f;
    var low = spec.IsTracked ? 0.4f : 0.55f;
    Check(g > low && g < 1.1f, $"{g:0.00} g from {from * 3.6f:0} km/h, {distance:0} m");
    bench.Run(3f, _stop);
    Check(bench.Body.Velocity.Length() < 0.02f, $"still moves at {bench.Body.Velocity.Length()} m/s");
  }

  private static void Turns(VehicleSpec spec) {
    foreach (var way in new[] { 1f, -1f }) {
      foreach (var speed in new[] { 5f, 16f }) {
        var bench = new Bench(spec);
        bench.Run(1f, VehicleInput.Parked);
        while (bench.Speed < speed && bench.Time < 60f) { bench.Run(0.1f, _go); }
        var turned = 0f;
        var least = 1f;
        bench.Run(4f, b => {
          turned += -b.Body.Spin.Y * Bench.Tick;
          least = MathF.Min(least, b.Body.Rotation.Y.Y);
          return new VehicleInput(b.Speed < speed ? 0.6f : 0f, way);
        });
        Check(turned * way > 0.6f, $"turned {Mathf.RadToDeg(turned):0}° for steering {way} at {speed} m/s");
        Check(least > 0.94f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}° at {speed} m/s");
      }
    }
  }

  private static void Reverses(VehicleSpec spec) {
    var bench = new Bench(spec);
    bench.Run(5f, _go);
    Check(bench.Speed > 3f, $"only {bench.Speed} m/s after 5 s");
    bench.Run(12f, new VehicleInput(-1f, 0f));
    Check(bench.Speed < -2f, $"{bench.Speed} m/s after 12 s of driving back");
    Check(bench.Sim.Drive.Gear == -1, $"gear {bench.Sim.Drive.Gear}");
  }

  private static void Climbs(VehicleSpec spec) {
    var bench = new Bench(spec, 0.3f);
    bench.Run(1f, VehicleInput.Parked);
    bench.Run(8f, _go);
    var up = (bench.Body.Center - bench.Start).Y;
    Check(up > 3f && bench.Speed > 1f, $"climbed {up:0.0} m of a 30 % slope, {bench.Speed:0.0} m/s");
  }

  private static float StopFrom(VehicleSpec spec, Surface surface, float speed) {
    var bench = new Bench(spec);
    while (bench.Speed < speed && bench.Time < 60f) { bench.Run(0.1f, _go); }
    var at = bench.Body.Center;
    bench.Surface = surface;
    while (bench.Speed > 0.1f && bench.Time < 120f) { bench.Run(Bench.Tick, _stop); }
    return (bench.Body.Center - at).Length();
  }

  private static void Ice() {
    var spec = Garage.Pickup.Build();
    var (asphalt, gravel, ice) = (StopFrom(spec, Surface.Asphalt, 15f), StopFrom(spec, Surface.Gravel, 15f), StopFrom(spec, Surface.Ice, 15f));
    Check(gravel > asphalt * 1.2f && ice > asphalt * 5f, $"asphalt {asphalt:0} m, gravel {gravel:0} m, ice {ice:0} m");
  }

  private static void LockedWheel() {
    var spec = Garage.Pickup.Build();
    // Brakes strong enough to lock on ice at once.
    float Turned(VehicleInput input) {
      var bench = new Bench(spec);
      while (bench.Speed < 15f && bench.Time < 60f) { bench.Run(0.1f, _go); }
      bench.Surface = Surface.Snow;
      var turned = 0f;
      bench.Run(1.5f, b => { turned -= b.Body.Spin.Y * Bench.Tick; return input; });
      return MathF.Abs(turned);
    }
    var (rolling, locked) = (Turned(new VehicleInput(0f, 0.5f)), Turned(new VehicleInput(0f, 0.5f, 1f)));
    Check(rolling > 0.1f && locked < rolling * 0.35f, $"turned {rolling} rad rolling, {locked} rad locked");
  }

  private static void Handbrake() {
    var spec = Garage.Buggy.Build();
    float Slip(bool handbrake) {
      var bench = new Bench(spec);
      while (bench.Speed < 14f && bench.Time < 60f) { bench.Run(0.1f, _go); }
      var most = 0f;
      bench.Run(1.2f, b => {
        most = MathF.Max(most, MathF.Abs(b.Body.Velocity.Normalized().Dot(b.Body.Rotation.X)));
        return new VehicleInput(0f, 0.8f, 0f, handbrake);
      });
      return most;
    }
    var (without, with) = (Slip(false), Slip(true));
    Check(with > 0.3f && with > without * 2f, $"slides {without:0.00} without, {with:0.00} with the handbrake");
  }

  private static void Pivot() {
    var bench = new Bench(Garage.Tank.Build());
    bench.Run(1f, VehicleInput.Parked);
    var turned = 0f;
    bench.Run(5f, b => { turned -= b.Body.Spin.Y * Bench.Tick; return new VehicleInput(0f, 1f); });
    var moved = (bench.Body.Center - bench.Start).Length();
    Check(turned > 1.5f && moved < 1f, $"turned {Mathf.RadToDeg(turned):0}°, moved {moved:0.0} m");
  }

  private static VehicleInput Wander(float time) => new(MathF.Sin(time * 0.4f) + 0.4f, MathF.Sin(time * 1.3f), 0f, time % 7f > 6.3f);

  private static void SameTwice() {
    foreach (var blueprint in Garage.All) {
      var (a, b) = (new Bench(blueprint.Build()), new Bench(blueprint.Build()));
      a.Run(15f, x => Wander(x.Time));
      b.Run(15f, x => Wander(x.Time));
      Check(a.Body.Center == b.Body.Center && a.Body.Spin == b.Body.Spin, $"{blueprint.Name}: {a.Body.Center} and {b.Body.Center}");
    }
  }

  private static void PutBack() {
    var spec = Garage.Carrier.Build();
    var a = new Bench(spec);
    a.Run(6f, _ => new VehicleInput(1f, 0.3f));
    var b = new Bench(spec) { Body = a.Body };
    b.Sim.Drive = a.Sim.Drive;
    a.Sim.Wheels.CopyTo(b.Sim.Wheels, 0);
    a.Run(5f, new VehicleInput(1f, -0.5f));
    b.Run(5f, new VehicleInput(1f, -0.5f));
    Check(a.Body.Center == b.Body.Center, $"{a.Body.Center} and {b.Body.Center}");
  }

  private static void Seeds() {
    for (var seed = 1UL; seed <= 200UL; seed++) {
      var blueprint = Garage.Random(seed);
      Check(blueprint == Garage.Random(seed), $"seed {seed} gives two vehicles");
      var bench = new Bench(blueprint.Build());
      bench.Run(2f, VehicleInput.Parked);
      Check((bench.Body.Center - bench.Start).Length() < 0.05f, $"{blueprint.Name} does not stand still: {bench.Body.Center - bench.Start}");
      var (least, driven) = (1f, 0f);
      bench.Run(10f, b => { least = MathF.Min(least, b.Body.Rotation.Y.Y); driven += b.Speed * Bench.Tick; return new VehicleInput(1f, MathF.Sin(b.Time * 1.5f)); });
      Check(driven > 20f, $"{blueprint.Name} only drove {driven} m");
      Check(least > 0.85f, $"{blueprint.Name} leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°");
    }
  }
}

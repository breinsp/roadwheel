namespace Roadwheel.Test;

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

public static class ConfigTests {
  private static Tests _tests = null!;

  public static void Register(Tests tests) {
    _tests = tests;
    foreach (var file in DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json"))) {
      tests.Add("config", $"{file} stands level, drives, turns and stops", () => Drives(VehicleConfig.Load($"res://demo/vehicles/{file}")));
      tests.Add("config", $"{file} does so in the physics engine", () => InWorld(VehicleConfig.Load($"res://demo/vehicles/{file}")));
    }
    tests.Add("config", "The examples in the documentation work", Documented);
    tests.Add("config", "Wheels are where the file puts them", Places);
    tests.Add("config", "What a file leaves out comes from its style", Rest);
    tests.Add("config", "Every preset survives being written and read", RoundTrip);
    tests.Add("config", "A wrong file says what is wrong", Wrong);
    tests.Add("config", "Rear wheels steer the other way", RearSteer);
  }

  private static void Drives(Blueprint blueprint) {
    var spec = blueprint.Build();
    var bench = new Bench(spec);
    bench.Run(4f, VehicleInput.Parked);
    var moved = bench.Body.Center - bench.Start;
    Check(moved.Length() < 0.03f && bench.Body.Rotation.Y.Y > 0.9999f, $"moved {moved}, up is {bench.Body.Rotation.Y}");
    var turned = 0f;
    var least = 1f;
    void Run(float seconds, Func<Bench, VehicleInput> driver) => bench.Run(seconds, b => {
      turned -= b.Body.Spin.Y * Bench.Tick;
      least = MathF.Min(least, b.Body.Rotation.Y.Y);
      return driver(b);
    });
    Run(6f, _ => new VehicleInput(1f, 0f));
    Check(bench.Speed > 4f, $"{bench.Speed} m/s after 6 s");
    // As rough as it gets: full steering at full speed, and full brakes in the bend.
    Run(2f, _ => new VehicleInput(1f, 1f));
    Run(10f, _ => new VehicleInput(0f, 1f, 1f));
    Check(least > 0.9f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°");
    Check(bench.Body.Velocity.Length() < 0.02f, $"still moves at {bench.Body.Velocity.Length()} m/s");
    turned = 0f;
    Run(6f, b => new VehicleInput(b.Speed < 5f ? 0.6f : 0f, 1f));
    Check(turned > 0.8f, $"turned {Mathf.RadToDeg(turned):0}° to the right");
    Run(6f, _ => new VehicleInput(0f, 0f, 1f));
    Check(least > 0.9f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}° later");
    Check(bench.Body.Velocity.Length() < 0.02f, $"still moves at {bench.Body.Velocity.Length()} m/s at the end");
  }

  private static async Task InWorld(Blueprint blueprint) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(500f, 2f, 500f) }, Position = Vector3.Down });
    _tests.AddChild(floor);
    var vehicle = Vehicle.Create(blueprint.Build());
    vehicle.Position = Vector3.Up * 0.3f;
    _tests.AddChild(vehicle);
    await _tests.Ticks(360);
    Check(vehicle.IsResting && MathF.Abs(vehicle.GlobalPosition.Y) < 0.03f, $"stands at {vehicle.GlobalPosition}, resting: {vehicle.IsResting}");
    vehicle.Input = new VehicleInput(1f, 0f);
    await _tests.Ticks(240);
    Check(vehicle.Speed > 3f && MathF.Abs(vehicle.GlobalPosition.X) < 0.5f, $"{vehicle.Speed} m/s, {vehicle.GlobalPosition.X} m to the side");
  }

  private static void Documented() {
    foreach (var page in new[] { "README.md", "docs/config.md" }) {
      var blocks = FileAccess.GetFileAsString($"res://{page}").Split("```json").Skip(1).Select(b => b.Split("```")[0]).ToArray();
      Check(blocks.Length > 0, $"no example in {page}");
      foreach (var block in blocks) { Drives(VehicleConfig.Parse(block)); }
    }
  }

  private static void Places() {
    var spec = VehicleConfig.Parse("""
      { "style": "buggy", "wheels": [
        { "x": 0.7, "z": -1.2, "radius": 0.3, "width": 0.2, "steer": true },
        { "x": 0.9, "z": 1.1, "radius": 0.45, "drive": true, "sag": 0.1, "travel": 0.25 } ] }
      """).Build();
    var wheels = spec.Wheels;
    Check(wheels.Count == 4, $"{wheels.Count} wheels");
    Check(wheels[0].Mount.X == -0.7f && wheels[1].Mount.X == 0.7f && wheels[0].Mount.Z == -1.2f, $"front at {wheels[0].Mount}, {wheels[1].Mount}");
    Check(wheels[2].Mount.X == -0.9f && wheels[3].Mount.X == 0.9f && wheels[3].Mount.Z == 1.1f, $"back at {wheels[2].Mount}, {wheels[3].Mount}");
    Check(wheels[0].Steered && !wheels[0].Driven && wheels[2].Driven && !wheels[2].Steered, "steers or drives the wrong ones");
    Check(wheels[0].Radius == 0.3f && wheels[0].Width == 0.2f && wheels[2].Radius == 0.45f && wheels[2].Width == Garage.Buggy.WheelWidth, "sizes are wrong");
    Check(wheels[2].Travel == 0.25f && wheels[0].Travel == Garage.Buggy.Travel, "travel is wrong");
    Check(wheels[0].Partner == 1 && wheels[3].Partner == 2, "the wrong wheels share an anti-roll bar");
  }

  private static void Rest() {
    // Colors are kept in 8 bits.
    Check(VehicleConfig.Parse("""{ "style": "tank" }""") with { Paint = Garage.Tank.Paint } == Garage.Tank, "a bare style is not its preset");
    var heavy = VehicleConfig.Parse("""{ "style": "van", "mass": 2500, "paint": "#ff0000", /* and */ "gunCaliber": 0, }""");
    Check(heavy == Garage.Van with { Mass = 2500f, Paint = new Color(1f, 0f, 0f) }, $"{heavy}");
  }

  private static void RoundTrip() {
    foreach (var blueprint in Garage.All) {
      // Colors are kept in 8 bits.
      var back = VehicleConfig.Parse(VehicleConfig.Write(blueprint));
      Check(back with { Paint = blueprint.Paint } == blueprint, $"{blueprint} became {back}");
    }
  }

  private static void Wrong() {
    foreach (var (json, part) in new[] {
      ("""{ "mass": 5 }""", "style"),
      ("""{ "style": "boat" }""", "style"),
      ("""{ "style": "van", "lenght": 5 }""", "lenght"),
      ("""{ "style": "van", """, "LineNumber"),
      ("""{ "style": "van", "paint": "reddish" }""", "color"),
      ("""{ "style": "van", "wheels": [] }""", "three wheels"),
      ("""{ "style": "van", "wheels": [{ "x": 1, "z": -1, "steer": true }, { "x": 1, "z": 1 }] }""", "drive"),
      ("""{ "style": "van", "wheels": [{ "x": 1, "z": -1 }, { "x": 1, "z": 1, "drive": true }] }""", "steer"),
      ("""{ "style": "van", "wheels": [{ "x": 1, "z": 0, "steer": true, "drive": true }, { "x": 0.5, "z": 0 }] }""", "one line"),
      ("""{ "style": "van", "balanceZ": 3, "wheels": [{ "x": 1, "z": -1, "steer": true, "drive": true }, { "x": 1, "z": 1 }] }""", "balanceZ"),
    }) {
      var message = "";
      try { VehicleConfig.Parse(json); }
      catch (FormatException e) { message = e.Message; }
      Check(message.Contains(part, StringComparison.Ordinal), $"{json} says \"{message}\", without \"{part}\"");
    }
  }

  private static void RearSteer() {
    var bench = new Bench(VehicleConfig.Load("res://demo/vehicles/loader.json").Build());
    bench.Run(2f, VehicleInput.Parked);
    bench.Run(2f, new VehicleInput(0.5f, 1f));
    Check(bench.Sim.Wheels[2].SteerAngle < -0.1f && bench.Sim.Wheels[0].SteerAngle == 0f, $"{bench.Sim.Wheels[2].SteerAngle} rad at the back");
  }
}

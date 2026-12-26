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
      if (VehicleConfig.Load($"res://demo/vehicles/{file}").Flies) { continue; }
      tests.Add("config", $"{file} stands level, drives, turns and stops", () => Drives(VehicleConfig.Load($"res://demo/vehicles/{file}")));
      tests.Add("config", $"{file} gets up steep hills without changing gears all the way", () => Climbs(VehicleConfig.Load($"res://demo/vehicles/{file}")));
      tests.Add("config", $"{file} does so in the physics engine", () => InWorld(VehicleConfig.Load($"res://demo/vehicles/{file}")));
    }
    tests.Add("config", "The examples in the documentation work", Documented);
    tests.Add("config", "Wheels are where the file puts them", Places);
    tests.Add("config", "What a file leaves out comes from its style", Rest);
    tests.Add("config", "Every preset survives being written and read", RoundTrip);
    tests.Add("config", "A wrong file says what is wrong", Wrong);
    tests.Add("config", "Rear wheels steer the other way", RearSteer);
    tests.Add("config", "Parts are mirrored, repeated, turned and painted", PartsUnfold);
    tests.Add("config", "Every file survives being written and read", FilesRoundTrip);
    tests.Add("config", "Real vehicles have their real size", RealSizes);
    tests.Add("config", "An M109A6 aims at the sky, and firing does not throw it about", () => Lobs("m109a6", 75f));
    tests.Add("config", "A 2S3 aims at the sky, and firing does not throw it about", () => Lobs("2s3", 60f));
    tests.Add("config", "Missiles on a turret go where its gunner aims", Missiles);
    tests.Add("config", "Cars and trucks after real ones have their size", RealCarSizes);
    tests.Add("config", "Windows are see-through, and what is hidden still collides", Windows);
    tests.Add("config", "A seat says how somebody is in it", Seats);
  }

  private static void Climbs(Blueprint blueprint) {
    var spec = blueprint.Build();
    var all = spec.Wheels.All(w => w.Driven || w.Track >= 0);
    var flat = new Bench(spec);
    var least = int.MaxValue;
    flat.Run(12f, b => { least = Math.Min(least, b.Sim.Drive.Gear); return new VehicleInput(b.Time < 6f ? 1f : -0.5f, 0f); });
    Check(!spec.Gearbox.HasLow || least != 1, "needs its low gear where it is level");
    if (all) {
      // Down there is no way on: back up again, from a standstill.
      var back = new Bench(spec, -0.4f) { Surface = Surface.Grass };
      back.Run(1f, VehicleInput.Parked);
      back.Run(10f, _ => new VehicleInput(-1f, 0f));
      Check(back.Speed < -0.5f, $"{back.Speed:0.0} m/s backwards up a slope of 0.4");
    }
    foreach (var surface in new[] { Surface.Asphalt, Surface.Grass }) {
      foreach (var slope in new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f }) {
        // What only some of its wheels drive gets as far as those hold.
        if (!all && slope > 0.2f) { continue; }
        var bench = new Bench(spec, slope) { Surface = surface };
        bench.Run(1f, VehicleInput.Parked);
        var (gear, shifts) = (bench.Sim.Drive.Gear, 0);
        bench.Run(30f, b => {
          if (b.Sim.Drive.Gear != gear) { (gear, shifts) = (b.Sim.Drive.Gear, shifts + 1); }
          return new VehicleInput(1f, 0f);
        });
        gear = bench.Sim.Drive.Gear;
        bench.Run(0.6f, _ => new VehicleInput(0f, 0f));
        Check(slope < 0.3f || bench.Sim.Drive.Gear <= gear, $"changes up to {bench.Sim.Drive.Gear} from {gear} when let go up a slope of {slope}");
        bench.Run(8f, _ => new VehicleInput(1f, 0f));
        Check(bench.Speed > 0.8f, $"{bench.Speed:0.0} m/s up a slope of {slope} on {surface.Name}");
        Check(shifts <= spec.Gearbox.Forward.Length + 1, $"changed gears {shifts} times up a slope of {slope} on {surface.Name}");
      }
    }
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
    Run(8f, _ => new VehicleInput(0f, 1f, 1f));
    // With tracks alone it goes on turning on the spot for as long as the steering is held.
    Run(2f, _ => new VehicleInput(0f, blueprint.IsTracked && !spec.Wheels.Any(w => w.Steered) ? 0f : 1f, 1f));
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
    foreach (var blueprint in Garage.All.Append(Garage.Helicopter).Append(Garage.Plane)) {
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
      ("""{ "style": "van", "details": [{ "center": [0, 1, 0], "size": [1, 1, 1], "outline": [[0, 0], [1, 0]] }] }""", "outline"),
      ("""{ "style": "van", "details": [{ "center": [0, 1, 0], "size": [1, 1, 1], "outline": [[-1, -1], [1, -1], [0, 0], [1, 1], [-1, 1]] }] }""", "convex"),
      ("""{ "style": "van", "details": [{ "center": [0, 1, 0], "size": [1, 1, 1], "round": 2 }] }""", "sides"),
      ("""{ "style": "van", "balanceZ": 3, "wheels": [{ "x": 1, "z": -1, "steer": true, "drive": true }, { "x": 1, "z": 1 }] }""", "balanceZ"),
      ("""{ "style": "helicopter", "rotor": { "tailBlades": 3, "tailAngle": 55 } }""", "pairs"),
      ("""{ "style": "helicopter", "rotor": { "gears": [600, 9000] } }""", "gears"),
    }) {
      var message = "";
      try { VehicleConfig.Parse(json); }
      catch (FormatException e) { message = e.Message; }
      Check(message.Contains(part, StringComparison.Ordinal), $"{json} says \"{message}\", without \"{part}\"");
    }
  }

  private static void PartsUnfold() {
    var spec = VehicleConfig.Parse("""
      { "style": "van", "paint": "#ff0000", "parts": [
        { "center": [1, 2, 3], "size": [0.2, 0.4, 0.6], "turn": [10, 20, 30], "mirror": true, "repeat": 2, "step": [0, 0, 1] },
        { "center": [0, 1, 0], "size": [0, 2, 0], "turn": [0, 0, 90], "color": "#00ff00", "outline": [[0, -3], [0.5, 0], [0, 3]] },
        { "center": [0, 1, 0], "size": [1, 2, 1], "round": 8, "top": [0.5, 0.5], "color": "paint" } ] }
      """).Build();
    var parts = spec.Parts;
    Check(parts.Count == 6, $"{parts.Count} parts");
    Check(parts[0].Color.IsEqualApprox(new Color(1f, 0f, 0f)) && parts[5].Color.IsEqualApprox(new Color(1f, 0f, 0f)) && parts[4].Color.G > 0.99f, "the paint is wrong");
    Check(parts[2].Center == new Vector3(1f, 2f, 4f) && parts[3].Center == new Vector3(-1f, 2f, 4f), $"at {parts[2].Center} and {parts[3].Center}");
    var (right, left) = (MeshKit.Corners(parts[0]), MeshKit.Corners(parts[1]));
    Check(right.All(r => left.Any(l => l.DistanceTo(r * new Vector3(-1f, 1f, 1f)) < 1e-4f)), "the left one is not a mirror image");
    // An outline turned on its side is a side view: its first number is up, and "size" y the width.
    var side = MeshKit.Corners(parts[4]);
    Check(MathF.Abs(side.Max(c => c.Y) - 1.5f) < 1e-4f && MathF.Abs(side.Max(c => c.X) - 1f) < 1e-4f && MathF.Abs(side.Max(c => c.Z) - 3f) < 1e-4f, "the side view lies wrong");
    Check(MeshKit.Corners(parts[5]).Length == 16, "eight sides have sixteen corners");
  }

  private static void FilesRoundTrip() {
    foreach (var file in DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json"))) {
      var text = VehicleConfig.Write(VehicleConfig.Load($"res://demo/vehicles/{file}"));
      Check(VehicleConfig.Write(VehicleConfig.Parse(text)) == text, $"{file} changes when it is written and read");
    }
  }

  private static void RealSizes() {
    foreach (var (file, length, width, height, muzzle) in new[] { ("m1a1", 7.92f, 3.66f, 2.38f, 9.83f), ("lav-25", 6.39f, 2.5f, 2.69f, 0f), ("t-72b", 6.95f, 3.59f, 2.23f, 9.53f),
      ("btr-80a", 7.65f, 2.9f, 2.8f, 0f), ("m1126", 6.95f, 2.72f, 2.64f, 0f), ("brdm-2", 5.75f, 2.35f, 2.31f, 0f), ("m2-bradley", 6.55f, 3.28f, 2.7f, 0f), ("bmp-2", 6.74f, 3.15f, 2.07f, 0f), ("m109a6", 6.19f, 3.15f, 2.85f, 9.05f), ("2s3", 7.77f, 3.25f, 2.62f, 8.4f) }) {
      var spec = VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build();
      var hull = spec.Parts.SelectMany(MeshKit.Corners).ToArray();
      // Without drums and logs that hang on behind.
      var firm = spec.Parts.Where(p => !p.Loose).SelectMany(MeshKit.Corners).ToArray();
      var roof = spec.Turrets[0].Pivot.Y + spec.Turrets[0].Parts.Where(p => p.Solid).SelectMany(MeshKit.Corners).Max(c => c.Y);
      var (l, w) = (firm.Max(c => c.Z) - firm.Min(c => c.Z), hull.Max(c => c.X) - hull.Min(c => c.X));
      Check(MathF.Abs(l - length) < 0.12f && MathF.Abs(w - width) < 0.12f, $"{file} is {l:0.00} m long and {w:0.00} m wide");
      Check(roof <= height + 0.02f && roof > height - 0.3f, $"the roof of {file} is {roof:0.00} m high");
      if (muzzle > 0f) {
        var gun = spec.Turrets[0];
        var forward = firm.Max(c => c.Z) - (gun.Pivot.Z + gun.Trunnion.Z - gun.BarrelLength);
        Check(MathF.Abs(forward - muzzle) < 0.12f, $"{file} is {forward:0.00} m long with its gun");
      }
    }
    // What flies, from the tip of its probe to its tail, from wing tip to wing tip, and up to its fin.
    foreach (var (file, length, span, height) in new[] { ("f-16", 15.06f, 9.96f, 4.88f), ("mig-29", 17.32f, 11.36f, 4.73f) }) {
      var body = VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build().Parts.SelectMany(MeshKit.Corners).ToArray();
      var (l, w, h) = (body.Max(c => c.Z) - body.Min(c => c.Z), body.Max(c => c.X) - body.Min(c => c.X), body.Max(c => c.Y));
      Check(MathF.Abs(l - length) < 0.12f && MathF.Abs(w - span) < 0.12f && MathF.Abs(h - height) < 0.12f, $"{file} is {l:0.00} m long, {w:0.00} m wide and {h:0.00} m high");
    }
  }

  // They have a pivot of their own, and nobody but whoever aims the main gun.
  private static async Task Missiles() {
    foreach (var file in new[] { "m2-bradley", "bmp-2" }) {
      var vehicle = Vehicle.Create(VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build());
      vehicle.Freeze = true;
      vehicle.Position = Vector3.Up * 50f;
      _tests.AddChild(vehicle);
      Check(vehicle.BesideGun(0) == 1 && vehicle.BesideGun(0, 1) == 2, $"the other triggers of {file}");
      var aim = new Vector3(1f, 0.15f, 0.2f).Normalized();
      vehicle.Crew.TrySit(1, vehicle.Spec.Seats.ToList().FindIndex(s => s.Aims));
      vehicle.Operate(0, new GunInput(aim));
      await _tests.Ticks(600);
      foreach (var turret in new[] { 0, 2 }) {
        var off = Mathf.RadToDeg((-vehicle.MuzzleTransform(turret).Basis.Z).AngleTo(aim));
        Check(off < 1f, $"gun {turret} of {file} is {off:0}° off");
      }
      vehicle.Free();
    }
  }

  private static async Task Lobs(string file, float highest) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(100f, 2f, 100f) }, Position = Vector3.Down });
    _tests.AddChild(floor);
    var vehicle = Vehicle.Create(VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build());
    vehicle.Position = Vector3.Up * 0.3f;
    _tests.AddChild(vehicle);
    // To the side, level and as high as it goes: across the tracks it stands the least firmly.
    foreach (var (aim, up) in new[] { (Vector3.Right, 0f), (new Vector3(0.05f, 1f, 0f), highest) }) {
      vehicle.Aims[0] = aim;
      await _tests.Ticks(900);
      var gun = vehicle.Turrets[0];
      Check(MathF.Abs(Mathf.RadToDeg(gun.Pitch) - up) < 1f, $"its gun is at {Mathf.RadToDeg(gun.Pitch):0}° instead of {up}°");
      var before = vehicle.GlobalPosition;
      Check(vehicle.TryFire(0), "is not loaded");
      var (least, farthest) = (1f, 0f);
      for (var i = 0; i < 240; i++) {
        await _tests.Ticks(1);
        (least, farthest) = (MathF.Min(least, vehicle.GlobalBasis.Y.Y), MathF.Max(farthest, vehicle.GlobalPosition.DistanceTo(before)));
      }
      GD.Print($"      {vehicle.Spec.Name}: a shot at {up:0}° leans it by {Mathf.RadToDeg(MathF.Acos(MathF.Min(1f, least))):0.0}° and moves it {farthest * 100f:0} cm");
      Check(least > 0.98f && farthest < 0.6f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°, moved {farthest:0.00} m");
    }
  }

  private static void RealCarSizes() {
    foreach (var (file, length, width, height) in new[] {
      ("pickup", 5.33f, 1.86f, 1.82f), ("desert-buggy", 4.08f, 2.11f, 2.01f), ("humvee", 4.84f, 2.16f, 1.83f), ("ambulance", 5.16f, 2.16f, 2.59f), ("m925", 8.43f, 2.48f, 3.07f), ("uaz-469", 4.03f, 1.79f, 2.02f), ("ural-4320", 7.37f, 2.5f, 3.05f),
    }) {
      // Without mirrors, antennas and stowage.
      var hull = VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build().Parts.Where(p => !p.Loose).SelectMany(MeshKit.Corners).ToArray();
      var size = hull.Aggregate((a, b) => a.Max(b)) - hull.Aggregate((a, b) => a.Min(b));
      Check(MathF.Abs(size.X - width) < 0.12f && MathF.Abs(size.Z - length) < 0.12f, $"{file} is {size.Z:0.00} m long and {size.X:0.00} m wide");
      Check(MathF.Abs(hull.Max(c => c.Y) - height) < 0.1f, $"the roof of {file} is {hull.Max(c => c.Y):0.00} m high");
    }
  }

  private static void Seats() {
    var humvee = VehicleConfig.Parse(VehicleConfig.Write(VehicleConfig.Load("res://demo/vehicles/humvee.json"))).Build();
    Check(humvee.Seats[0] is { Pose: SeatPose.Sitting, Hands: not null } && humvee.Seats[1].Pose == SeatPose.Standing, "the driver sits at a wheel, the gunner stands");
    Check(VehicleConfig.Load("res://demo/vehicles/m925.json").Build().Seats[^1].Facing == 90f, "the bench on the right looks to the left");
    Check(VehicleConfig.Load("res://demo/vehicles/m1a1.json").Build().Seats.All(s => s.Pose == SeatPose.Inside), "nobody sees the crew of a tank");
  }

  private static void Windows() {
    var text = VehicleConfig.Write(VehicleConfig.Load("res://demo/vehicles/humvee.json"));
    var humvee = Vehicle.Create(VehicleConfig.Parse(text).Build(), effects: false);
    var mesh = (ArrayMesh)humvee.Model!.GetNode<MeshInstance3D>("Hull").Mesh;
    var clear = Enumerable.Range(0, mesh.GetSurfaceCount())
      .Count(i => ((StandardMaterial3D)mesh.SurfaceGetMaterial(i)).Transparency == BaseMaterial3D.TransparencyEnum.Alpha);
    Check(clear == 1, $"{clear} surfaces of {mesh.GetSurfaceCount()} are see-through");
    var solid = humvee.Spec.Parts.Count(p => p.Solid) + humvee.Spec.Turrets[0].Parts.Count(p => p.Solid);
    var shapes = humvee.GetChildren().OfType<CollisionShape3D>().Count();
    Check(humvee.Spec.Parts.Any(p => p.Hidden) && shapes == solid, $"{shapes} shapes for {solid} solid parts");
    humvee.Free();
  }

  private static void RearSteer() {
    var bench = new Bench(VehicleConfig.Load("res://demo/vehicles/loader.json").Build());
    bench.Run(2f, VehicleInput.Parked);
    bench.Run(2f, new VehicleInput(0.5f, 1f));
    Check(bench.Sim.Wheels[2].SteerAngle < -0.1f && bench.Sim.Wheels[0].SteerAngle == 0f, $"{bench.Sim.Wheels[2].SteerAngle} rad at the back");
  }
}

namespace Roadwheel.Test;

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>With nodes and the physics engine.</summary>
public static class WorldTests {
  private static Tests _tests = null!;

  public static void Register(Tests tests) {
    _tests = tests;
    foreach (var blueprint in Garage.All) {
      tests.Add("world", $"{blueprint.Name} lands, drives and falls asleep", () => LandsAndDrives(blueprint));
      tests.Add("road", $"{blueprint.Name} drives a lap in its lane", () => Lap(blueprint));
    }
    tests.Add("world", "A resting vehicle wakes when something hits it", Wakes);
    tests.Add("world", "Wheels climb a curb", Curb);
    foreach (var blueprint in new[] { Garage.Tank, Garage.Pickup }) {
      tests.Add("world", $"{blueprint.Name} wheels move evenly over an edge", () => Edge(blueprint));
    }
    tests.Add("world", "Whoever its mask leaves out does not hold it up", Walker);
    tests.Add("world", "Ground is what its body says", Ground);
    tests.Add("world", "A rider gets in, changes seats and gets out", Rides);
    tests.Add("world", "Nobody gets out into a wall", WallBesideDoor);
    tests.Add("world", "A shot needs a loaded gun and rocks the tank", Shot);
    tests.Add("world", "A vehicle on its roof can be put back", Righted);
    tests.Add("world", "A captured state can be put back", Snapshot);
    tests.Add("world", "Exhaust and dust come and go", Smokes);
    tests.Add("world", "Lamps shine until they are switched off or fall off", Lights);
    tests.Add("world", "Smoke of twenty vehicles costs little", SmokeCost);
  }

  private static StaticBody3D Floor(Surface? surface = null) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2000f, 2f, 2000f) }, Position = Vector3.Down });
    surface?.ApplyTo(floor);
    _tests.AddChild(floor);
    return floor;
  }

  private static Vehicle Spawn(Blueprint blueprint, float height = 0.3f) {
    var vehicle = Vehicle.Create(blueprint.Build());
    vehicle.Position = Vector3.Up * height;
    _tests.AddChild(vehicle);
    return vehicle;
  }

  private static Task Lights() {
    foreach (var spec in new[] { Garage.All[0].Build(), VehicleConfig.Load("res://demo/vehicles/m1a1.json").Build() }) {
      var vehicle = Vehicle.Create(spec);
      _tests.AddChild(vehicle);
      var lights = vehicle.Model!.Lights!;
      Check(vehicle.HasLights && !lights.Visible && !lights.Shines, $"{spec.Name} is dark at first");
      vehicle.Lights = true;
      Check(lights.Visible && lights.Shines, $"{spec.Name} shines");
      lights.Beams = false;
      Check(lights.Visible && !lights.Shines, $"{spec.Name} only glows");
      lights.Beams = true;
      vehicle.Break(VehicleDamage.None.Wrecked(spec, turretsOff: false));
      Check(!lights.Visible, $"{spec.Name} shines as a wreck");
      vehicle.Break(VehicleDamage.None);
      Check(lights.Shines, $"{spec.Name} shines again when mended");
      vehicle.Lights = false;
      Check(!lights.Visible, $"{spec.Name} is dark again");
    }
    var plane = VehicleConfig.Load("res://demo/vehicles/a-10.json").Build();
    var dark = Vehicle.Create(plane);
    _tests.AddChild(dark);
    dark.Lights = true;
    Check(!dark.HasLights && dark.Model!.Lights is null, "no lamps, no lights");
    return Task.CompletedTask;
  }

  private static async Task Smokes() {
    Floor(Surface.Dirt);
    var camera = new Camera3D { Position = new Vector3(0f, 4f, 12f) };
    _tests.AddChild(camera);
    camera.MakeCurrent();
    foreach (var blueprint in Garage.All) {
      var vehicle = Spawn(blueprint);
      var effects = vehicle.Model!.Effects!;
      await _tests.Ticks(60);
      Check(effects.Count == 0, $"{blueprint.Name} smokes with nobody in it: {effects.Count}");
      vehicle.Crew.TrySit(1, 0);
      await _tests.Ticks(60);
      var idle = effects.Count;
      Check(idle > 0, $"{blueprint.Name} has no exhaust");
      vehicle.Input = new VehicleInput(1f, 0f);
      var load = 0f;
      for (var t = 0; t < 150; t++) {
        await _tests.Ticks(1);
        load = MathF.Max(load, vehicle.Sim.Load);
      }
      Check(effects.Count > idle * 2, $"{blueprint.Name} throws up nothing: {idle}, then {effects.Count}");
      Check(load > 0.5f, $"{blueprint.Name} works at {load}");

      // The same for one that is only shown.
      vehicle.DisplayOnly = true;
      Check(vehicle.GroundUnder(0) is { } ground && ground.Surface == Surface.Dirt, $"{blueprint.Name} does not know its ground");
      vehicle.DisplayOnly = false;
      vehicle.Crew.Leave(1);
      vehicle.Place(new Transform3D(Basis.Identity, Vector3.Up * 0.3f));
      await _tests.Ticks(400);
      Check(effects.Count == 0, $"{effects.Count} puffs of {blueprint.Name} never go");
      vehicle.Free();
    }
    var bare = Vehicle.Create(Garage.Tank.Build(), effects: false);
    Check(bare.Model!.Effects is null, "made without effects, it has some");
    bare.Free();
  }

  private static async Task SmokeCost() {
    Floor(Surface.Sand);
    var camera = new Camera3D { Position = new Vector3(0f, 30f, 60f) };
    _tests.AddChild(camera);
    camera.MakeCurrent();
    var all = new Vehicle[20];
    for (var i = 0; i < all.Length; i++) {
      all[i] = Spawn(i % 2 == 0 ? Garage.Tank : Garage.Truck);
      all[i].Place(new Transform3D(Basis.Identity, new Vector3((i - 10) * 8f, 0.3f, 0f)));
      all[i].Crew.TrySit(i, 0);
      all[i].Input = new VehicleInput(1f, 0f);
      all[i].Model!.Effects!.Damage = 0.5f;
    }
    await _tests.Ticks(240);
    var puffs = all.Sum(v => v.Model!.Effects!.Count);
    var clock = System.Diagnostics.Stopwatch.StartNew();
    for (var i = 0; i < 100; i++) {
      foreach (var vehicle in all) { vehicle.Model!.Effects!._Process(1.0 / 60.0); }
    }
    var each = clock.Elapsed.TotalMilliseconds / 100.0;
    GD.Print($"      {puffs} puffs of 20 vehicles: {each:0.00} ms a frame");
    Check(puffs > 500, $"only {puffs} puffs");
    Check(each < 4.0, $"{each} ms a frame");
  }

  private static async Task Edge(Blueprint blueprint) {
    Floor();
    var beam = new StaticBody3D { Position = new Vector3(0f, 0f, -12f) };
    beam.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(12f, 0.24f, 1f) } });
    _tests.AddChild(beam);
    var vehicle = Spawn(blueprint, 0.05f);
    await _tests.Ticks(60);
    var hub = vehicle.Sim.Reports[0].Compression;
    var (fastest, highest, rest) = (0f, 0f, hub);
    for (var t = 0; t < 600 && vehicle.GlobalPosition.Z > -20f; t++) {
      vehicle.Input = new VehicleInput(Math.Clamp(5f - vehicle.Speed, 0f, 1f), 0f);
      await _tests.Ticks(1);
      var now = vehicle.Sim.Reports[0].Compression;
      fastest = MathF.Max(fastest, MathF.Abs(now - hub));
      highest = MathF.Max(highest, now);
      hub = now;
    }
    Check(vehicle.GlobalPosition.Z <= -20f, $"stuck at {vehicle.GlobalPosition.Z}");
    Check(highest > rest + 0.07f, $"rises only {highest - rest} m on a beam of 0.12 m");
    Check(fastest < 0.05f, $"moves {fastest} m in one tick");
  }

  private static async Task LandsAndDrives(Blueprint blueprint) {
    Floor();
    var vehicle = Spawn(blueprint);
    await _tests.Ticks(360);
    Check(vehicle.IsResting, $"does not rest: {vehicle.LinearVelocity.Length()} m/s, {vehicle.AngularVelocity.Length()} rad/s");
    Check(MathF.Abs(vehicle.GlobalPosition.Y) < 0.03f, $"stands at {vehicle.GlobalPosition.Y} m");
    vehicle.Input = new VehicleInput(1f, 0f);
    await _tests.Ticks(300);
    Check(vehicle.Speed > 4f, $"{vehicle.Speed} m/s after 5 s");
    Check(MathF.Abs(vehicle.GlobalPosition.X) < 0.5f, $"drifts {vehicle.GlobalPosition.X} m to the side");
    vehicle.Input = VehicleInput.Parked;
    await _tests.Ticks(900);
    Check(vehicle.IsResting, $"does not rest again: {vehicle.LinearVelocity.Length()} m/s");
  }

  private static async Task Lap(Blueprint blueprint) {
    Vector3[] ring = [new(0, 2, -90), new(70, 5, -70), new(95, 9, 0), new(50, 5, 60), new(0, 3, 45), new(-50, 6, 70), new(-90, 8, 10), new(-60, 4, -60)];
    var path = new RoadPath(ring, closed: true);
    _tests.AddChild(Road.Create(path, RoadStyle.Asphalt));
    var vehicle = Vehicle.Create(blueprint.Build());
    var start = path.Sample(0f);
    vehicle.Position = start.Position + (Vector3.Up * 0.4f);
    vehicle.Basis = Basis.LookingAt(start.Ahead, Vector3.Up);
    _tests.AddChild(vehicle);
    var driver = new RoadDriver(path) { Cruise = 14f };
    float driven = 0f, before = 0f, worst = 0f;
    for (var tick = 0; tick < 60 * 120 && driven < path.Length; tick++) {
      vehicle.Input = driver.Drive(vehicle);
      await _tests.Ticks(1);
      driven += Mathf.Wrap(driver.Distance - before, -path.Length / 2f, path.Length / 2f);
      before = driver.Distance;
      worst = MathF.Max(worst, MathF.Abs(driver.Error));
    }
    Check(driven >= path.Length, $"got {driven:0} of {path.Length:0} m, now {driver.Error:0.0} m off at {vehicle.Speed:0.0} m/s");
    GD.Print($"      {blueprint.Name}: at most {worst:0.00} m off its lane");
    Check(worst < 1.6f, $"was {worst:0.0} m off its lane");
  }

  private static async Task Wakes() {
    Floor();
    var vehicle = Spawn(Garage.Buggy);
    await _tests.Ticks(300);
    Check(vehicle.IsResting, "does not rest");
    var ball = new RigidBody3D { Mass = 800f, Position = new Vector3(6f, 0.8f, 0f), LinearVelocity = new Vector3(-14f, 0f, 0f) };
    ball.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.5f } });
    _tests.AddChild(ball);
    await _tests.Ticks(60);
    Check(vehicle.GlobalPosition.X < -0.3f, $"was pushed only to {vehicle.GlobalPosition.X} m");
    await _tests.Ticks(400);
    Check(vehicle.GlobalPosition.Y is > -0.1f and < 0.1f, $"and hangs at {vehicle.GlobalPosition.Y} m");
  }

  private static async Task Curb() {
    foreach (var blueprint in new[] { Garage.Pickup, Garage.Tank }) {
      var floor = Floor();
      var curb = new StaticBody3D { Position = new Vector3(0f, 0f, -31f) };
      curb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(20f, 0.3f, 40f) } });
      _tests.AddChild(curb);
      var vehicle = Spawn(blueprint);
      await _tests.Ticks(60);
      var speed = 0f;
      for (var i = 0; i < 480; i++) {
        vehicle.Input = new VehicleInput(vehicle.Speed < 4f ? 0.7f : 0f, 0f);
        await _tests.Ticks(1);
        speed = MathF.Max(speed, MathF.Abs(vehicle.LinearVelocity.Y));
      }
      Check(vehicle.GlobalPosition.Z < -17f && vehicle.GlobalPosition.Y > 0.1f, $"{blueprint.Name} got to {vehicle.GlobalPosition}");
      Check(speed < 2.5f, $"{blueprint.Name} was thrown up at {speed} m/s");
      foreach (var node in new Node[] { floor, curb, vehicle }) { node.QueueFree(); }
      await _tests.Ticks(2);
    }
  }

  private static async Task Walker() {
    var floor = Floor();
    var walker = new CharacterBody3D { CollisionLayer = 2, CollisionMask = 1, Position = new Vector3(0f, 0.9f, -8f) };
    walker.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.4f, Height = 1.8f } });
    _tests.AddChild(walker);
    var vehicle = Spawn(Garage.Pickup);
    await _tests.Ticks(60);
    vehicle.Input = new VehicleInput(0.6f, 0f);
    vehicle.LinearVelocity = vehicle.Forward * 7f;
    await _tests.Ticks(2);
    var (last, held) = (vehicle.GlobalPosition, 0);
    for (var i = 0; i < 120; i++) {
      await _tests.Ticks(1);
      if ((vehicle.GlobalPosition - last).Length() < vehicle.Velocity.Length() / 60f * 0.7f) { held++; }
      last = vehicle.GlobalPosition;
    }
    Check(last.Z < -6f, $"it got as far as the walker ({last.Z:0.0})");
    Check(held == 0, $"it stood still for {held} ticks although it moved");
    vehicle.QueueFree();
    walker.QueueFree();
    floor.QueueFree();
  }

  private static async Task Ground() {
    Floor(Surface.Mud);
    var vehicle = Spawn(Garage.Pickup);
    await _tests.Ticks(60);
    Check(vehicle.Sim.Contacts.All(c => c.Touching && c.Surface == Surface.Mud), "wheels do not feel mud");
    vehicle.SurfaceAt = at => at.X < 0f ? Surface.Ice : null;
    vehicle.Input = new VehicleInput(0.1f, 0f);
    await _tests.Ticks(5);
    Check(vehicle.Sim.Contacts[0].Surface == Surface.Ice && vehicle.Sim.Contacts[1].Surface == Surface.Mud, "the override does not count");
  }

  private static async Task Rides() {
    Floor();
    var tank = Spawn(Garage.Tank);
    var rider = new Rider { Position = new Vector3(-2.7f, 0.1f, 0f) };
    _tests.AddChild(rider);
    await _tests.Ticks(60);
    Check(rider.Use() && rider.Seat == 0, $"sits in {rider.Seat}");
    Check(rider.NextSeat() && rider.Seat == 1 && rider.FromInside, "does not reach the gun");
    Check(tank.Crew.Driver == Crew.Nobody && tank.Input == VehicleInput.Parked, "left the tank driving by itself");
    // Look to the right: the turret follows, the hull stays.
    rider.Look(-1.2f, 0f);
    await _tests.Ticks(240);
    Check(tank.Turrets[0].Yaw is < -1.1f and > -1.3f, $"turret at {tank.Turrets[0].Yaw} rad");
    Check(rider.TakeSeat(0) && rider.Seat == 0, "cannot go back to the front");
    Check(rider.Use() && rider.Vehicle is null, "cannot get out");
    await _tests.Ticks(30);
    Check(rider.IsOnFloor() && MathF.Abs(rider.GlobalPosition.X) > 1.9f, $"stands at {rider.GlobalPosition}");
    Check(tank.Crew.SeatOf(rider.Id) == -1, "still counts as crew");
    rider.GlobalPosition = new Vector3(30f, 0f, 0f);
    Check(rider.Nearest() is null, "reaches a tank 30 m away");
  }

  private static async Task WallBesideDoor() {
    Floor();
    var van = Spawn(Garage.Van);
    var wall = new StaticBody3D { Position = new Vector3(-1.4f, 1f, 0f) };
    wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.3f, 4f, 20f) } });
    _tests.AddChild(wall);
    var rider = new Rider { Position = new Vector3(2f, 0.1f, 0f) };
    _tests.AddChild(rider);
    await _tests.Ticks(30);
    Check(rider.Enter(van) && rider.Leave(), "cannot get in and out");
    Check(rider.GlobalPosition.X > 1f, $"came out at {rider.GlobalPosition}");
  }

  private static async Task Shot() {
    Floor();
    var tank = Spawn(Garage.Tank);
    await _tests.Ticks(300);
    var shots = 0;
    tank.Fired += (_, muzzle) => { shots++; Check(-muzzle.Basis.Z.Z > 0.99f || muzzle.Basis.Z.Z > 0.99f, "shoots sideways"); };
    Check(tank.TryFire(0) && !tank.TryFire(0) && shots == 1, $"{shots} shots");
    var rocked = 0f;
    for (var i = 0; i < 40; i++) {
      await _tests.Ticks(1);
      rocked = MathF.Max(rocked, MathF.Abs(Mathf.RadToDeg(tank.Rotation.X)));
    }
    Check(rocked is > 0.2f and < 8f, $"rocked by {rocked}°");
    await _tests.Ticks(280);
    Check(tank.TryFire(0), "is not loaded again after 5 s");
  }

  private static async Task Righted() {
    Floor();
    var vehicle = Spawn(Garage.Pickup, 1.5f);
    vehicle.Rotation = new Vector3(0f, 0.5f, MathF.PI);
    await _tests.Ticks(240);
    Check(vehicle.GlobalBasis.Y.Y < 0f, "does not lie on its roof");
    vehicle.Righten();
    await _tests.Ticks(240);
    Check(vehicle.GlobalBasis.Y.Y > 0.999f && vehicle.GlobalPosition.Y < 0.05f, $"up is {vehicle.GlobalBasis.Y}, at {vehicle.GlobalPosition}");
  }

  private static async Task Snapshot() {
    Floor();
    var vehicle = Spawn(Garage.Carrier);
    vehicle.Input = new VehicleInput(1f, 0.2f);
    await _tests.Ticks(240);
    var state = vehicle.Capture();
    await _tests.Ticks(60);
    var first = vehicle.GlobalPosition;
    vehicle.Restore(state);
    await _tests.Ticks(60);
    var off = vehicle.GlobalPosition.DistanceTo(first);
    Check(first.DistanceTo(state.Transform.Origin) > 3f, "did not drive");
    Check(off < 0.05f, $"ended {off} m from the first time");
  }
}

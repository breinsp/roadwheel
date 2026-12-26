namespace Roadwheel.Test;

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>What has wings: in the simulation alone, and in the physics engine.</summary>
public static class WingTests {
  private static readonly VehicleInput _full = new(1f, 0f), _pull = new(1f, 0f, Climb: 0.6f), _none = new(0f, 0f), _brake = new(-1f, 0f);

  private static Tests _tests = null!;

  public static void Register(Tests tests) {
    _tests = tests;
    tests.Add("wings", "It stands on its wheels with the engine idling", Stands);
    tests.Add("wings", "It rolls, takes off when pulled, and puts its wheels away", TakesOff);
    tests.Add("wings", "It does not take off by itself", Rolls);
    tests.Add("wings", "It reaches its top speed, and flies on level with no hands", Cruises);
    tests.Add("wings", "It turns to where the pilot points, and stays there", Points);
    tests.Add("wings", "Its nose comes down onto what is below and a little to the side", Below);
    tests.Add("wings", "Slow, it sinks instead of standing on its tail, and flies on once it is fast", Stalls);
    tests.Add("wings", "It pulls no harder than it may", Loads);
    tests.Add("wings", "Loops both ways and rolls bring it back to where it was", Loops);
    tests.Add("wings", "On its back it flies where its nose points, as it does upright", OnItsBack);
    tests.Add("wings", "It comes down, touches softly, and brakes to a stop", Lands);
    tests.Add("wings", "Without its engine it glides", Glides);
    tests.Add("wings", "Wild sticks break nothing", Wild);
    tests.Add("wings", "A captured flight goes on the same", GoesOn);
    tests.Add("wings", "200 of them from seeds all fly", Seeds);
    tests.Add("wings", "Every file with wings takes off, reaches its top speed, and lands", Files);
    tests.Add("wings", "Its pilot puts the wheels in and out by hand, but not from under it", ByHand);
    tests.Add("wings", "With its wheels in it slides on its belly until it is put back on them", OnItsBelly);
    tests.Add("wings", "In the physics engine it takes off from the ground", InWorld);
    tests.Add("wings", "Its pilot sees it at once, and a lost input does not leave the lever elsewhere", Predicted);
    tests.Add("wings", "Its rudders, ailerons and flaps follow the stick", Moves);
    tests.Add("wings", "Each of them moves the way that has the effect", Hinges);
    tests.Add("wings", "The planes after real ones have all of them", HaveSurfaces);
    tests.Add("wings", "Whoever watches sees them move, and one without them flies as before", Watched);
    tests.Add("wings", "Wings too small are an error that says so", Small);
  }

  private static Vehicle Spawn(Node parent) {
    var vehicle = Vehicle.Create(VehicleConfig.Load("res://demo/vehicles/a-10.json").Build());
    vehicle.Position = Vector3.Up * 0.05f;
    parent.AddChild(vehicle);
    return vehicle;
  }

  private static Node World() {
    var world = new SubViewport { OwnWorld3D = true, Size = new Vector2I(2, 2) };
    _tests.AddChild(world);
    var ground = new StaticBody3D();
    ground.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });
    world.AddChild(ground);
    return world;
  }

  private static async Task InWorld() {
    var vehicle = Spawn(World());
    await _tests.Ticks(180);
    Check(vehicle.IsResting && vehicle.Sim.WheelsOut, "does not rest with nobody in it");
    vehicle.Crew.TrySit(1, 0);
    vehicle.Input = _full;
    for (var i = 0; i < 40 * 60 && vehicle.GlobalPosition.Y < 80f; i++) {
      if (vehicle.Speed > 62f) { vehicle.Input = vehicle.Toward(new Vector3(0f, 0.2f, -1f), 1f); }
      await _tests.Ticks(1);
    }
    Check(vehicle.GlobalPosition.Y >= 80f && !vehicle.Sim.WheelsOut && MathF.Abs(vehicle.GlobalPosition.X) < 5f, $"{vehicle.GlobalPosition}, {vehicle.Speed} m/s");
  }

  private static void Moves() {
    var spec = Garage.Plane.Build();
    var slowest = spec.Wings!.StallSpeed(spec.Mass);
    var slow = Flying(spec, 200f, slowest * 1.3f);
    slow.Run(0.05f, _ => new VehicleInput(0f, 1f, Climb: 1f, Side: -1f, Free: true));
    Check(slow.Sim.Surfaces is { Roll: > -0.7f and < -0.3f, Pitch: > 0.3f and < 0.7f, Yaw: > 0.3f and < 0.7f }, $"at once: {slow.Sim.Surfaces}");
    slow.Run(0.2f, _ => new VehicleInput(0f, 1f, Climb: 1f, Side: -1f, Free: true));
    Check(slow.Sim.Surfaces is { Roll: < -0.9f, Pitch: > 0.9f, Yaw: > 0.9f, Flaps: > 0.1f }, $"not all the way: {slow.Sim.Surfaces}");
    slow.Run(0.3f, _ => new VehicleInput(0f, 0f, Free: true));
    Check(slow.Sim.Surfaces is { Roll: 0f, Pitch: 0f, Yaw: 0f, Brake: 0f }, $"not back: {slow.Sim.Surfaces}");
    var fast = Flying(spec, 200f, slowest * 3.5f);
    fast.Run(0.3f, _ => new VehicleInput(1f, 0f, Side: 1f, Free: true));
    Check(fast.Sim.Surfaces.Roll is > 0.35f and < 0.7f, $"fast: {fast.Sim.Surfaces}");
    fast.Run(3f, _ => new VehicleInput(-1f, 0f, Free: true));
    Check(fast.Sim.Surfaces.Brake > 0.9f, $"no brake: {fast.Sim.Surfaces}");
  }

  private static void Hinges() {
    var flat = new PartSpec(new Vector3(4f, 1f, 2f), new Vector3(3f, 0.1f, 0.5f), Colors.White);
    var fin = new PartSpec(new Vector3(0f, 2f, 5f), new Vector3(0.1f, 2f, 0.5f), Colors.White);
    // Where the rear edge goes.
    Vector3 Goes(PartSpec part, SurfaceSpec moves, ControlSurfaces to) {
      var hinge = Hinge.Of(part);
      return hinge.Turned(moves, to) * Vector3.Back;
    }
    var (right, up, side) = (new ControlSurfaces(1f, 0f, 0f, 0f, 0f), new ControlSurfaces(0f, 1f, 0f, 0f, 0f), new ControlSurfaces(0f, 0f, 1f, 0f, 0f));
    var (flaps, brake) = (new ControlSurfaces(0f, 0f, 0f, 1f, 0f), new ControlSurfaces(0f, 0f, 0f, 0f, 1f));
    var other = PartSpec.Expand([flat with { Mirror = true, Turn = new Vector3(0f, 3f, 7f) }], Colors.White);
    Check(Hinge.Of(flat).Place.DistanceTo(new Vector3(4f, 1f, 1.75f)) < 0.001f, $"hinged at {Hinge.Of(flat).Place}");
    Check(Goes(other[0], new SurfaceSpec { Roll = 20f }, right).Y > 0.3f && Goes(other[1], new SurfaceSpec { Roll = 20f }, right).Y < -0.3f, "ailerons");
    foreach (var one in other) {
      Check(Goes(one, new SurfaceSpec { Pitch = 20f }, up).Y > 0.3f && Goes(one, new SurfaceSpec { Flaps = 20f }, flaps).Y < -0.3f, "elevators or flaps");
      Check(Goes(one, new SurfaceSpec { Brake = 40f }, brake).Y < -0.5f && Goes(one, new SurfaceSpec { Brake = -40f }, brake).Y > 0.5f, "brakes");
    }
    Check(Goes(fin, new SurfaceSpec { Yaw = 20f }, side).X > 0.3f, "a rudder");
    // The same fin as an outline on its side, and a tail in the shape of a V that does two things.
    var drawn = new PartSpec(fin.Center, new Vector3(1f, 0.1f, 1f), Colors.White) { Outline = [new(-1f, -0.2f), new(1f, -0.1f), new(1f, 0.3f), new(-1f, 0.3f)], Turn = new Vector3(0f, 0f, 90f) };
    Check(Goes(drawn, new SurfaceSpec { Yaw = 20f }, side).X > 0.3f, "a drawn rudder");
    foreach (var one in PartSpec.Expand([flat with { Mirror = true, Turn = new Vector3(0f, 0f, 45f) }], Colors.White)) {
      var both = new SurfaceSpec { Yaw = 20f, Pitch = 20f };
      Check(Goes(one, both, side).X > 0.2f && Goes(one, both, up).Y > 0.2f, "a tail like a V");
    }
  }

  private static void HaveSurfaces() {
    foreach (var name in new[] { "a-10", "su-25", "f-16", "mig-29" }) {
      var moves = VehicleConfig.Load($"res://demo/vehicles/{name}.json").Build().Parts.Where(part => part.Moves is not null).Select(part => part.Moves!).ToList();
      Check(moves.Any(m => m.Roll != 0f) && moves.Any(m => m.Pitch != 0f) && moves.Any(m => m.Yaw != 0f) && moves.Any(m => m.Flaps != 0f), $"{name}: {moves.Count} of them");
      Check(moves.Any(m => m.Brake > 0f) && moves.Any(m => m.Brake < 0f), $"{name}: its air brakes do not open both ways");
    }
  }

  private static async Task Watched() {
    var world = World();
    var (flown, seen) = (Spawn(world), Spawn(world));
    var pose = new VehiclePose(flown.Spec);
    flown.Crew.TrySit(1, 0);
    flown.Input = new VehicleInput(0f, 1f, Side: 1f, Climb: 1f);
    await _tests.Ticks(30);
    flown.ReadPose(pose);
    seen.Sim.Show(pose);
    seen.Model!.Refresh(0f);
    flown.Model!.Refresh(0f);
    var count = 0;
    foreach (var child in flown.Model.GetChildren()) {
      if (child is not MeshInstance3D surface || !surface.Name.ToString().StartsWith("Surface")) { continue; }
      count++;
      Check(seen.Model.GetNode<Node3D>(surface.Name.ToString()).Basis.IsEqualApprox(surface.Basis), $"{surface.Name} is elsewhere");
    }
    Check(count == 12 && pose.Surfaces is { Roll: 1f, Pitch: 1f, Yaw: 1f }, $"{count} of them, {pose.Surfaces}");
    var plain = Garage.Plane.Build();
    var bare = Vehicle.Create(plain with { Parts = [.. plain.Parts.Where(part => part.Moves is null)] });
    world.AddChild(bare);
    bare.Model!.Refresh(0f);
  }

  private static void ByHand() {
    var spec = Garage.Plane.Build();
    var (level, slowest) = (Vector3.Forward, spec.Wings!.StallSpeed(spec.Mass));
    var fast = Flying(spec);
    Check(!fast.Sim.WheelsOut, "they are out at speed by themselves");
    fast.Run(1f, b => b.Sim.Toward(b.Body, level, 0f) with { Wheels = WheelLever.Out });
    Check(fast.Sim.WheelsOut, "they do not come out by hand");
    fast.Run(1f, b => b.Sim.Toward(b.Body, level, 0f) with { Wheels = WheelLever.In });
    Check(!fast.Sim.WheelsOut, "they do not go in by hand");
    var slow = Flying(spec, 40f, slowest * 1.4f);
    slow.Run(1f, b => b.Sim.Toward(b.Body, level, 1f) with { Wheels = WheelLever.In });
    Check(!slow.Sim.WheelsOut, "low and slow they come out although the lever says in");
    var stands = new Bench(spec);
    stands.Run(3f, _none with { Wheels = WheelLever.In });
    Check(stands.Sim.WheelsOut && MathF.Abs(stands.Height) < 0.05f, "they go in from under it");
    stands.Body.Center += Vector3.Up * 0.12f;
    stands.Run(1f, _none with { Wheels = WheelLever.In });
    Check(stands.Sim.WheelsOut && MathF.Abs(stands.Height) < 0.05f, "a bump folds them");
    foreach (var lever in Enum.GetValues<WheelLever>()) {
      var input = new VehicleInput(0f, 0f, Handbrake: true, Free: true, Wheels: lever);
      Check(input.Rounded() == input, $"{lever} arrives as {input.Rounded().Wheels}");
    }
  }

  private static async Task OnItsBelly() {
    var vehicle = Spawn(World());
    vehicle.Crew.TrySit(1, 0);
    vehicle.Place(new Transform3D(Basis.Identity, Vector3.Up * 1.5f));
    vehicle.LinearVelocity = Vector3.Forward * 60f;
    vehicle.Sim.Drive.Gear = 0;
    vehicle.Input = _brake with { Wheels = WheelLever.In };
    var (from, ticks) = (vehicle.GlobalPosition, 0);
    for (; ticks < 60 * 60 && (ticks < 60 || vehicle.Velocity.Length() > 0.2f); ticks++) {
      // Halfway they are asked for, and have no room.
      vehicle.Input = vehicle.Input with { Wheels = ticks is > 60 and < 90 ? WheelLever.Out : WheelLever.In };
      await _tests.Ticks(1);
      Check(ticks < 30 || !vehicle.Sim.WheelsOut, $"wheels out under a belly at {vehicle.Velocity.Length()} m/s, {vehicle.Sim.Height} m");
    }
    var (low, way) = (vehicle.GlobalPosition.Y, vehicle.GlobalPosition.DistanceTo(from));
    vehicle.Input = VehicleInput.Parked;
    await _tests.Ticks(90);
    Check(!vehicle.Sim.WheelsOut, "left alone, they come out under a belly");
    vehicle.Righten();
    await _tests.Ticks(300);
    GD.Print($"      slides {way:0} m in {ticks / 60f:0} s, lies at {low:0.00} m, then stands at {vehicle.GlobalPosition.Y:0.00} m");
    Check(low < -0.2f && way is > 60f and < 1200f && vehicle.GlobalBasis.Y.Y > 0.99f, $"slid {way} m, at {low} m, up {vehicle.GlobalBasis.Y.Y}");
    Check(vehicle.Sim.WheelsOut && MathF.Abs(vehicle.GlobalPosition.Y) < 0.1f, $"then at {vehicle.GlobalPosition.Y} m");
  }

  private static async Task Predicted() {
    var (server, client) = (Spawn(World()), Spawn(World()));
    foreach (var vehicle in new[] { server, client }) {
      vehicle.Crew.TrySit(1, 0);
      vehicle.Place(new Transform3D(Basis.Identity, Vector3.Up * 800f));
      vehicle.LinearVelocity = Vector3.Forward * 130f;
      vehicle.Sim.Drive.Throttle = 0.5f;
    }
    var prediction = new Prediction(client);
    var pose = new VehiclePose(server.Spec);
    var sent = new System.Collections.Generic.Queue<VehicleInput>();
    var answers = new System.Collections.Generic.Queue<(uint, byte[])>();
    var worst = 0f;
    for (var tick = 1u; tick < 20u * 60u; tick++) {
      var time = tick / 60f;
      var input = (time < 4f ? _none : time < 4.5f ? _full : time < 10f ? new VehicleInput(0f, 0f, Climb: 0.5f, Side: 0.3f) : _none).Rounded();
      client.Input = input;
      sent.Enqueue(input);
      // For a fifth of a second the lever moves only here.
      if (sent.Count > 6 && sent.Dequeue() is var late) { server.Input = time is > 4.2f and < 4.4f ? _none : late; }
      await _tests.Ticks(1);
      prediction.Record(tick);
      if (tick <= 6) { continue; }
      server.ReadPose(pose);
      var bytes = new byte[pose.ByteSize];
      pose.Write(bytes);
      answers.Enqueue((tick - 6, bytes));
      if (answers.Count <= 6) { continue; }
      var (number, answer) = answers.Dequeue();
      prediction.Correct(number, answer);
      if (time > 7f) { worst = MathF.Max(worst, prediction.Error); }
    }
    var lever = client.Sim.Drive.Throttle - server.Sim.Drive.Throttle;
    GD.Print($"      off by at most {worst:0.000} m, lever by {lever:0.000}");
    Check(worst < 0.25f && MathF.Abs(lever) < 0.01f, $"off by {worst} m, lever by {lever}");
  }

  private static float Bank(Bench b) => Mathf.RadToDeg(MathF.Atan2(-b.Body.Rotation.X.Y, b.Body.Rotation.Y.Y));

  private static Bench Flying(VehicleSpec spec, float height = 1000f, float speed = 140f) {
    var bench = new Bench(spec);
    bench.Body.Center += Vector3.Up * height;
    bench.Body.Velocity = Vector3.Forward * speed;
    bench.Sim.Drive.Throttle = 0.7f;
    bench.Run(4f, b => b.Sim.Toward(b.Body, Vector3.Forward));
    return bench;
  }

  private static void Stands() {
    var bench = new Bench(Garage.Plane.Build());
    bench.Run(10f, _none);
    Check((bench.Body.Center - bench.Start).Length() < 0.05f, $"moved {bench.Body.Center - bench.Start}");
  }

  private static void TakesOff() {
    var spec = Garage.Plane.Build();
    var bench = new Bench(spec);
    var slowest = spec.Wings!.StallSpeed(spec.Mass);
    var side = 0f;
    while (bench.Height < 15f && bench.Time < 40f) {
      bench.Run(0.1f, b => b.Speed > slowest * 1.1f ? _pull : _full);
      side = MathF.Max(side, MathF.Abs(bench.Body.Center.X));
    }
    GD.Print($"      stalls at {slowest * 3.6f:0} km/h; 15 m up after {bench.Start.DistanceTo(bench.Body.Center):0} m and {bench.Time:0.0} s, at {bench.Speed * 3.6f:0} km/h");
    Check(bench.Height >= 15f && side < 1f, $"at {bench.Height} m after {bench.Time} s, {side} m to the side");
    bench.Run(5f, b => b.Sim.Toward(b.Body, new Vector3(0f, 0.2f, -1f), 1f));
    Check(!bench.Sim.WheelsOut && bench.Height > 40f, $"wheels out: {bench.Sim.WheelsOut}, {bench.Height} m");
  }

  private static void Rolls() {
    var bench = new Bench(Garage.Plane.Build());
    var highest = 0f;
    bench.Run(14f, b => { highest = MathF.Max(highest, b.Height); return _full; });
    Check(highest < 0.3f, $"{highest} m up at {bench.Speed} m/s");
  }

  private static void Cruises() {
    var bench = Flying(Garage.Plane.Build());
    bench.Run(90f, b => b.Sim.Toward(b.Body, Vector3.Forward, 1f));
    Check(MathF.Abs(bench.Speed - Garage.Plane.TopSpeed) < Garage.Plane.TopSpeed * 0.08f, $"{bench.Speed} m/s, wanted {Garage.Plane.TopSpeed}");
    var height = bench.Height;
    var held = Flying(Garage.Plane.Build());
    held.Run(0.5f, new VehicleInput(0f, 0f, Side: 0.5f, Free: true));
    held.Run(0.5f, new VehicleInput(0f, 0f, Free: true));
    var bank = Bank(held);
    held.Run(4f, new VehicleInput(0f, 0f, Free: true));
    Check(bank > 20f && MathF.Abs(Bank(held) - bank) < 6f, $"held at {bank}°, then {Bank(held)}°");
    bench.Run(1f, new VehicleInput(0f, 0f, Side: 0.5f));
    Check(MathF.Abs(Bank(bench)) > 20f, $"leans {Bank(bench)}°");
    bench.Run(30f, _none);
    Check(MathF.Abs(Bank(bench)) < 1f && MathF.Abs(bench.Height - height) < 250f, $"leans {Bank(bench)}°, from {height} to {bench.Height} m");
  }

  private static void Points() {
    foreach (var spec in new[] { Garage.Plane.Build(), VehicleConfig.Load("res://demo/vehicles/a-10.json").Build(), VehicleConfig.Load("res://demo/vehicles/su-25.json").Build(), VehicleConfig.Load("res://demo/vehicles/f-16.json").Build(), VehicleConfig.Load("res://demo/vehicles/mig-29.json").Build() }) {
      foreach (var (yaw, pitch) in new[] { (90f, 0f), (-90f, 0f), (170f, 0f), (3f, 0f), (0f, 30f), (0f, -20f), (20f, -40f), (-120f, 40f) }) {
        var bench = Flying(spec);
        var way = new Basis(Vector3.Up, Mathf.DegToRad(-yaw)) * new Basis(Vector3.Right, Mathf.DegToRad(pitch)) * Vector3.Forward;
        float Off() => Mathf.RadToDeg(bench.Ahead.AngleTo(way));
        var (from, height) = (bench.Time, bench.Height);
        while (Off() > 2f && bench.Time < from + 40f) { bench.Run(0.1f, b => b.Sim.Toward(b.Body, way)); }
        var took = bench.Time - from;
        bench.Run(4f, b => b.Sim.Toward(b.Body, way));
        var worst = 0f;
        bench.Run(5f, b => { worst = MathF.Max(worst, Off()); return b.Sim.Toward(b.Body, way); });
        GD.Print($"      {yaw,4:0}° aside, {pitch,3:0}° up: there in {took:0.0} s, then {worst:0.00}° off, leaning {Bank(bench):0}°, {bench.Height - height:+0;-0} m, {bench.Speed:0} m/s");
        // Close to a stall, as at the end of a steep climb with a full load, the air holds it less firmly.
        var slow = bench.Speed < spec.Wings!.StallSpeed(spec.Mass) * 1.3f;
        Check(took < 25f && worst < (slow ? 1f : 0.5f), $"{spec.Name} {yaw}/{pitch}: took {took} s, {worst}° off at {bench.Speed} m/s");
        Check(MathF.Abs(pitch) > 35f || MathF.Abs(Bank(bench)) < 3f, $"{yaw}/{pitch}: leans {Bank(bench)}°");
      }
    }
  }

  private static void Below() {
    foreach (var side in new[] { 0f, 20f, -45f }) {
      var bench = Flying(VehicleConfig.Load("res://demo/vehicles/a-10.json").Build());
      var target = bench.Body.Center + new Vector3(side, -310f, -1150f);
      var (least, inLine) = (float.MaxValue, 0f);
      while (bench.Body.Center.DistanceTo(target) > 450f && bench.Body.Center.Z > target.Z) {
        bench.Run(0.05f, b => b.Sim.Toward(b.Body, target - b.Body.Center));
        var off = bench.Ahead.AngleTo(target - bench.Body.Center);
        least = MathF.Min(least, off);
        inLine += off < 0.03f ? 0.05f : 0f;
      }
      GD.Print($"      {side,3:0} m aside: in line for {inLine:0.0} s, {Mathf.RadToDeg(least):0.0}° off at best");
      Check(inLine > 0.3f, $"{side} m aside it is in line for {inLine} s only, {least} rad off at best");
    }
  }

  private static void Stalls() {
    var bench = Flying(Garage.Plane.Build(), 2500f, 100f);
    bench.Run(3f, _brake);
    var most = 0f;
    bench.Run(25f, b => { most = MathF.Max(most, MathF.Abs(VehicleSim.AngleOfAttack(b.Body))); return new VehicleInput(-1f, 0f, Climb: 1f); });
    GD.Print($"      {bench.Speed:0} m/s and {bench.Body.Velocity.Y:0} m/s down after 25 s of pulling without power, {Mathf.RadToDeg(most):0}° at most to the air");
    Check(bench.Body.Velocity.Y < -3f, $"does not sink: {bench.Body.Velocity}");
    bench.Run(25f, b => b.Sim.Toward(b.Body, new Vector3(b.Body.Velocity.X, 0f, b.Body.Velocity.Z), 1f));
    Check(bench.Body.Velocity.Y > -3f && bench.Speed > 70f && bench.Height > 100f, $"{bench.Body.Velocity}, {bench.Height} m");
  }

  /// <summary>Those that fly, as their files say.</summary>
  private static VehicleSpec[] Planes() => [.. new[] { "a-10", "su-25", "f-16", "mig-29" }.Select(name => VehicleConfig.Load($"res://demo/vehicles/{name}.json").Build())];

  private static void OnItsBack() {
    var hold = new VehicleInput(0f, 0f, Free: true);
    foreach (var spec in Planes()) {
      foreach (var bank in new[] { 0f, 60f, -60f, 90f, -90f, 135f, 180f }) {
        var bench = Flying(spec);
        bench.Body.Rotation *= new Basis(Vector3.Forward, Mathf.DegToRad(bank));
        bench.Run(5f, hold); // the wings take a moment to push the other way
        var off = Mathf.RadToDeg(bench.Ahead.AngleTo(bench.Body.Velocity));
        var (nose, aside) = (Mathf.RadToDeg(MathF.Asin(bench.Ahead.Y)), Mathf.RadToDeg(MathF.Atan2(bench.Ahead.X, -bench.Ahead.Z)));
        GD.Print($"      {spec.Name} at {bank:0}°: nose {nose:+0.0;-0.0}° up, {aside:+0.0;-0.0}° to the right after 5 s, {off:0.00}° beside its path");
        Check(off < 0.5f, $"{spec.Name} at {bank}°: flies {off}° beside its nose");
        Check(MathF.Abs(nose) < 1f || (nose < 0f && MathF.Abs(bank) is > 45f and < 150f), $"{spec.Name} at {bank}°: nose {nose}°");
        // It turns to the side it leans to.
        Check(bank == 0f || MathF.Abs(bank) >= 90f || aside * bank > 0f, $"{spec.Name} at {bank}°: went {aside}°");
      }
    }
  }

  private static void Loops() {
    foreach (var spec in Planes()) {
      foreach (var stick in new[] { 1f, -1f }) {
        var bench = Flying(spec, 3000f, 170f);
        var (turned, from) = (0f, bench.Time);
        while (MathF.Abs(turned) < Mathf.Tau && bench.Time < from + 60f) {
          bench.Run(Bench.Tick, new VehicleInput(1f, 0f, Climb: stick, Free: true));
          turned += bench.Body.Spin.Dot(bench.Body.Rotation.X) * Bench.Tick;
        }
        var off = Mathf.RadToDeg(bench.Ahead.AngleTo(Vector3.Forward));
        Check(MathF.Abs(turned) >= Mathf.Tau && off < 2f && bench.Body.Rotation.Y.Y > 0.99f, $"{spec.Name}: a loop of {stick} ends {off}° off after {bench.Time - from} s");
      }
      var roll = Flying(spec);
      var (rolled, began) = (0f, roll.Time);
      while (rolled < Mathf.Tau && roll.Time < began + 10f) {
        roll.Run(Bench.Tick, new VehicleInput(0f, 0f, Side: 1f, Free: true));
        rolled -= roll.Body.Spin.Dot(roll.Body.Rotation.Z) * Bench.Tick;
      }
      var fell = Mathf.RadToDeg(roll.Ahead.AngleTo(Vector3.Forward));
      Check(rolled >= Mathf.Tau && roll.Body.Rotation.Y.Y > 0.97f && fell < 10f, $"{spec.Name}: after a roll it points {fell}° elsewhere");
    }
  }

  private static void Loads() {
    var spec = Garage.Plane.Build();
    var bench = Flying(spec, speed: 210f);
    var (before, most) = (bench.Body.Velocity, 0f);
    bench.Run(3f, b => {
      var pull = ((b.Body.Velocity - before) / Bench.Tick) + (Vector3.Up * 9.8f);
      most = MathF.Max(most, pull.Dot(b.Body.Rotation.Y) / 9.8f);
      before = b.Body.Velocity;
      return new VehicleInput(1f, 0f, Climb: 1f);
    });
    Check(most > spec.Wings!.MaxLoad * 0.7f && most < spec.Wings.MaxLoad * 1.35f, $"{most} times its weight");
  }

  private static void Files() {
    foreach (var file in DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json", StringComparison.Ordinal))) {
      var blueprint = VehicleConfig.Load($"res://demo/vehicles/{file}");
      if (blueprint.Style != BodyStyle.Plane) { continue; }
      var spec = blueprint.Build();
      var bench = new Bench(spec);
      var slowest = spec.Wings!.StallSpeed(spec.Mass);
      while (bench.Height < 15f && bench.Time < 60f) { bench.Run(0.1f, b => b.Speed > slowest * 1.1f ? _pull : _full); }
      GD.Print($"      {file}: stalls at {slowest * 3.6f:0} km/h; 15 m up after {bench.Start.DistanceTo(bench.Body.Center):0} m and {bench.Time:0.0} s");
      Check(bench.Height >= 15f && bench.Start.DistanceTo(bench.Body.Center) < 1100f, $"{file}: {bench.Height} m after {bench.Time} s");
      bench.Run(100f, b => b.Sim.Toward(b.Body, Vector3.Forward, 1f));
      Check(MathF.Abs(bench.Speed - blueprint.TopSpeed) < blueprint.TopSpeed * 0.1f, $"{file}: {bench.Speed} m/s");
      Land(spec);
    }
  }

  private static void Lands() => Land(Garage.Plane.Build());

  private static void Land(VehicleSpec spec) {
    var slowest = spec.Wings!.StallSpeed(spec.Mass);
    var bench = Flying(spec, 150f, slowest * 1.5f);
    var (touch, at, before) = (0f, Vector3.Zero, bench.Speed);
    bench.Run(130f, b => {
      var stands = b.Sim.Contacts.Any(c => c.Touching);
      if (stands && at == Vector3.Zero) { (touch, at) = (b.Body.Velocity.Y, b.Body.Center); }
      if (at != Vector3.Zero) { return _brake; }
      var gains = (b.Speed - before) / Bench.Tick;
      before = b.Speed;
      // Down a slope of 4 degrees, and flat just above the ground.
      var sink = -MathF.Min(b.Height * 0.09f, slowest * 0.08f) - 0.4f;
      var angle = (sink / slowest) + ((sink - b.Body.Velocity.Y) * 0.02f) + VehicleSim.AngleOfAttack(b.Body);
      return b.Sim.Toward(b.Body, new Vector3(0f, angle, -1f), b.Height < 2f ? (b.Sim.Drive.Throttle > 0f ? -1f : 0f) : Math.Clamp((((slowest * 1.25f) - b.Speed) * 0.15f) - (gains * 0.6f), -1f, 1f));
    });
    GD.Print($"      touches at {touch:0.0} m/s and stops after {bench.Body.Center.DistanceTo(at):0} m");
    Check(touch is < 0f and > -2f, $"touched the ground at {touch} m/s");
    Check(bench.Body.Velocity.Length() < 0.1f && MathF.Abs(bench.Height) < 0.05f && bench.Body.Rotation.Y.Y > 0.99f, $"{bench.Body.Velocity}, {bench.Height} m");
  }

  private static void Glides() {
    var bench = Flying(Garage.Plane.Build());
    bench.Sim.Powered = false;
    var from = bench.Body.Center;
    bench.Run(60f, b => b.Sim.Toward(b.Body, new Vector3(0f, -0.1f, -1f)));
    var way = bench.Body.Center - from;
    GD.Print($"      {-way.Z:0} m far and {-way.Y:0} m down in a minute, at {bench.Speed:0} m/s");
    Check(bench.Sim.Load == 0f && -way.Z / -way.Y > 5f && bench.Speed > 50f, $"{way}, {bench.Speed} m/s");
  }

  private static void Wild() {
    var random = new Random(4);
    var bench = Flying(Garage.Plane.Build(), 20_000f);
    for (var i = 0; i < 600; i++) {
      float Any() => random.Next(-1, 2);
      var stick = new VehicleInput(Any(), Any(), Climb: Any(), Side: Any());
      bench.Run(0.1f + random.NextSingle(), stick);
      Check(bench.Body.Velocity.IsFinite() && bench.Body.Velocity.Length() < 500f && bench.Body.Spin.Length() < 6f, $"{bench.Body.Velocity}, {bench.Body.Spin}");
    }
    bench.Run(30f, b => b.Sim.Toward(b.Body, Vector3.Forward, 1f));
    Check(bench.Ahead.AngleTo(Vector3.Forward) < 0.02f, $"flies to {bench.Ahead}");
  }

  private static void GoesOn() {
    var spec = Garage.Plane.Build();
    var (one, other) = (Flying(spec), new Bench(spec));
    one.Run(1f, _pull with { Side = 0.4f });
    var kept = new VehicleSnapshot(new Transform3D(one.Body.Rotation, one.Body.Center), one.Body.Velocity, one.Body.Spin, _pull, one.Sim.Drive, one.Sim.Wheels, one.Sim.TrackSpeeds, [], [], new long[spec.Seats.Count]);
    var read = VehicleSnapshot.FromBytes(kept.ToBytes());
    Check(read.Drive.Equals(one.Sim.Drive), $"{read.Drive.Throttle}, {read.Drive.Flaps}");
    (other.Body, other.Sim.Drive) = (one.Body, read.Drive);
    read.Wheels.CopyTo(other.Sim.Wheels, 0);
    one.Run(5f, _pull with { Side = -0.4f });
    other.Run(5f, _pull with { Side = -0.4f });
    Check(one.Body.Center == other.Body.Center, $"{one.Body.Center} and {other.Body.Center}");
  }

  private static void Seeds() {
    for (var seed = 0UL; seed < 200; seed++) {
      var spec = Garage.Random(seed, BodyStyle.Plane).Build();
      var bench = new Bench(spec);
      var slowest = spec.Wings!.StallSpeed(spec.Mass);
      while (bench.Height < 60f && bench.Time < 60f) {
        bench.Run(0.1f, b => b.Height > 5f ? b.Sim.Toward(b.Body, new Vector3(0f, 0.15f, -1f), 1f) : b.Speed > slowest * 1.1f ? _pull : _full);
      }
      bench.Run(15f, b => b.Sim.Toward(b.Body, new Vector3(1f, 0.1f, 0f), 1f));
      Check(bench.Height > 50f && bench.Ahead.X > 0.98f, $"seed {seed}: {bench.Height} m, to {bench.Ahead}");
    }
  }

  private static void Small() {
    try { (Garage.Plane with { Wings = new WingPlacement { Area = 2f } }).Build(); }
    catch (ArgumentException e) { Check(e.Message.Contains("m²", StringComparison.Ordinal), e.Message); return; }
    Check(false, "it was built");
  }
}

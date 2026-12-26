namespace Roadwheel.Test;

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>What has a rotor: in the simulation alone, and in the physics engine.</summary>
public static class FlightTests {
  private static readonly VehicleInput _up = new(0f, 0f, Climb: 1f), _down = new(0f, 0f, Climb: -1f), _hover = new(0f, 0f), _ahead = new(1f, 0f);
  private static Tests _tests = null!;

  public static void Register(Tests tests) {
    _tests = tests;
    tests.Add("flight", "It stands on its wheels while the rotor speeds up", Stands);
    tests.Add("flight", "It climbs, and holds its height when the pilot lets go", Climbs);
    tests.Add("flight", "It hovers where it is", Hovers);
    tests.Add("flight", "It leans forward, reaches its top speed, and stops by itself", Cruises);
    tests.Add("flight", "It turns on the spot, and stays there", Turns);
    tests.Add("flight", "Fast, it leans into a bend and does not slide sideways", Bends);
    tests.Add("flight", "It lands softly with the stick held down", Lands);
    tests.Add("flight", "Wild sticks do not turn it over", Wild);
    tests.Add("flight", "Held by its pilot it stays as it leans, and flies there", Holds);
    tests.Add("flight", "Held by its pilot it hovers, climbs and lands softly", HoldsHeight);
    tests.Add("flight", "Held by its pilot it goes where its nose points", FollowsNose);
    tests.Add("flight", "Held by its pilot it flies a bend by leaning", HeldBends);
    tests.Add("flight", "Wild hands do not turn it over, and the stabilizer catches it", HeldWild);
    tests.Add("flight", "Without its engine it sinks, and can still be landed", EngineOut);
    tests.Add("flight", "A burnt one falls", Falls);
    tests.Add("flight", "Without its tail rotor it whirls on the spot, and can still fly fast", NoTail);
    tests.Add("flight", "With a broken rotor it cannot stay up", BrokenRotor);
    tests.Add("flight", "A hit finds the rotors", FindsRotors);
    tests.Add("flight", "Too little power is an error that says so", Weak);
    tests.Add("flight", "200 of them from seeds all fly", Seeds);
    tests.Add("flight", "Every file with a rotor flies, and lands on its wheels", Files);
    tests.Add("flight", "On skids it slides to a stop, and has no tire to lose", OnSkids);
    tests.Add("flight", "In the physics engine a pilot takes off, flies and lands, and it falls asleep", InWorld);
    tests.Add("flight", "A captured flight goes on the same", GoesOn);
    tests.Add("flight", "A state from before there were rotors can still be read", OldState);
    tests.Add("flight", "Rockets leave from both sides in turn, along the nose, and do not push", Rockets);
    tests.Add("flight", "A pilot runs ahead and is put right", Predicted);
  }

  private static Bench Flying(VehicleSpec spec, float height = 60f) {
    var bench = new Bench(spec);
    bench.Run(8f, VehicleInput.Parked);
    while (bench.Height < height && bench.Time < 60f) { bench.Run(0.1f, _up); }
    bench.Run(4f, _hover);
    Check(MathF.Abs(bench.Body.Velocity.Y) < 0.1f && bench.Height > height - 1f, $"at {bench.Height:0.0} m, {bench.Body.Velocity}");
    return bench;
  }

  private static float Lean(Bench bench) => Mathf.RadToDeg(MathF.Acos(Math.Clamp(bench.Body.Rotation.Y.Y, -1f, 1f)));

  private static void Stands() {
    var bench = new Bench(Garage.Helicopter.Build());
    bench.Run(12f, _hover);
    Check((bench.Body.Center - bench.Start).Length() < 0.03f, $"moved {bench.Body.Center - bench.Start}");
    Check(bench.Sim.RotorShare > 0.99f, $"rotor at {bench.Sim.RotorShare:0.00}");
    bench.Run(3f, _ahead with { Side = 1f, Steer = 1f });
    Check((bench.Body.Center - bench.Start).Length() < 0.05f, $"slides on the ground: {bench.Body.Center - bench.Start}");
  }

  private static void Climbs() {
    var spec = Garage.Helicopter.Build();
    var bench = new Bench(spec);
    bench.Run(9f, VehicleInput.Parked);
    bench.Run(4f, _up);
    Check(MathF.Abs(bench.Body.Velocity.Y - spec.Rotor!.ClimbRate) < 0.5f, $"climbs at {bench.Body.Velocity.Y} m/s");
    bench.Run(3f, _hover);
    var height = bench.Height;
    bench.Run(30f, _hover);
    Check(MathF.Abs(bench.Height - height) < 0.3f, $"went from {height} to {bench.Height} m");
  }

  private static void Hovers() {
    var bench = Flying(Garage.Helicopter.Build());
    var at = bench.Body.Center;
    bench.Run(60f, _hover);
    Check(bench.Body.Center.DistanceTo(at) < 0.5f && Lean(bench) < 0.5f, $"drifted {bench.Body.Center - at}, leans {Lean(bench)}°");
  }

  private static void Cruises() {
    var bench = Flying(Garage.Helicopter.Build(), 100f);
    var height = bench.Height;
    var lowest = height;
    bench.Run(5f, _ahead);
    var early = bench.Speed;
    bench.Run(55f, b => { lowest = MathF.Min(lowest, b.Height); return _ahead; });
    var top = Garage.Helicopter.TopSpeed;
    GD.Print($"      {early * 3.6f:0} km/h after 5 s, {bench.Speed * 3.6f:0} after a minute, leaning {Lean(bench):0}°, {bench.Height - height:0.0} m higher");
    Check(early > 10f, $"{early} m/s after 5 s");
    Check(MathF.Abs(bench.Speed - top) < top * 0.08f, $"{bench.Speed} m/s, wanted {top}");
    Check(lowest > height - 3f, $"sank {height - lowest} m");
    var (at, from) = (bench.Body.Center, bench.Time);
    while (bench.Speed > 1f && bench.Time < from + 90f) { bench.Run(0.1f, new VehicleInput(-1f, 0f)); }
    GD.Print($"      stops within {bench.Body.Center.DistanceTo(at):0} m and {bench.Time - from:0} s");
    bench.Run(12f, _hover);
    Check(bench.Body.Velocity.Length() < 0.3f, $"still moves at {bench.Body.Velocity}");
  }

  private static void Turns() {
    foreach (var way in new[] { 1f, -1f }) {
      var bench = Flying(Garage.Helicopter.Build());
      var (at, turned) = (bench.Body.Center, 0f);
      bench.Run(6f, b => { turned -= b.Body.Spin.Y * Bench.Tick; return new VehicleInput(0f, way); });
      Check(turned * way > 4f, $"turned {Mathf.RadToDeg(turned):0}° for {way}");
      bench.Run(2f, _hover);
      Check(MathF.Abs(bench.Body.Spin.Y) < 0.02f, $"goes on turning at {bench.Body.Spin.Y}");
      Check(bench.Body.Center.DistanceTo(at) < 1f, $"wandered off {bench.Body.Center - at}");
    }
  }

  private static void Bends() {
    foreach (var (what, stick) in new[] { ("leaning", _ahead with { Side = 1f }), ("pedals", _ahead with { Steer = 1f }) }) {
      var bench = Flying(Garage.Helicopter.Build(), 100f);
      bench.Run(25f, _ahead);
      var (turned, slide, height) = (0f, 0f, bench.Height);
      bench.Run(8f, b => {
        turned -= b.Body.Spin.Y * Bench.Tick;
        if (turned > 0.4f) { slide = MathF.Max(slide, MathF.Abs(b.Body.Velocity.Dot(b.Body.Rotation.X)) / b.Body.Velocity.Length()); }
        return stick;
      });
      GD.Print($"      {what}: {Mathf.RadToDeg(turned):0}° in 8 s at {bench.Speed * 3.6f:0} km/h, leaning {Lean(bench):0}°, sideways {slide:0.00}");
      Check(turned > 0.7f, $"{what}: turned {Mathf.RadToDeg(turned):0}°");
      Check(slide < 0.25f, $"{what}: slides sideways, {slide:0.00} of its speed");
      Check(-bench.Body.Rotation.X.Y > 0.1f, $"{what}: leans the wrong way, {bench.Body.Rotation.X.Y}");
      Check(MathF.Abs(bench.Height - height) < 6f, $"{what}: from {height} to {bench.Height} m");
    }
  }

  private static void Lands() {
    var bench = Flying(Garage.Helicopter.Build(), 40f);
    var (touch, least) = (0f, 1f);
    bench.Run(25f, b => {
      if (touch == 0f && b.Sim.Contacts.Any(c => c.Touching)) { touch = b.Body.Velocity.Y; }
      least = MathF.Min(least, b.Body.Rotation.Y.Y);
      return _down;
    });
    Check(touch is < 0f and > -1.8f, $"touched the ground at {touch} m/s");
    Check(least > 0.99f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°");
    Check(MathF.Abs(bench.Height) < 0.05f && bench.Body.Velocity.Length() < 0.05f, $"at {bench.Height} m, {bench.Body.Velocity}");
  }

  private static void Wild() {
    var random = new Random(4);
    var bench = Flying(Garage.Helicopter.Build(), 300f);
    var (least, stick) = (1f, default(VehicleInput));
    for (var i = 0; i < 400; i++) {
      float Any() => random.Next(-1, 2);
      stick = new VehicleInput(Any(), Any(), Climb: bench.Height < 150f ? 1f : Any(), Side: Any());
      bench.Run(0.1f + (random.NextSingle() * 0.8f), b => { least = MathF.Min(least, b.Body.Rotation.Y.Y); return stick; });
    }
    Check(least > 0.62f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°");
    bench.Run(40f, _hover);
    Check(bench.Body.Velocity.Length() < 0.2f && Lean(bench) < 1f, $"does not calm down: {bench.Body.Velocity}");
  }

  private static readonly VehicleInput _held = new(0f, 0f, Free: true);

  private static float NoseDown(Bench b) => Mathf.RadToDeg(MathF.Asin(Math.Clamp(b.Body.Rotation.Z.Y, -1f, 1f)));
  private static float LeanRight(Bench b) => Mathf.RadToDeg(MathF.Asin(Math.Clamp(-b.Body.Rotation.X.Y, -1f, 1f)));

  private static void Holds() {
    var bench = Flying(Garage.Helicopter.Build(), 200f);
    bench.Run(0.5f, _held with { Drive = 1f });
    bench.Run(0.5f, _held);
    var nose = NoseDown(bench);
    Check(nose is > 11f and < 22f, $"{nose}° after half a second");
    bench.Run(10f, _held);
    Check(MathF.Abs(NoseDown(bench) - nose) < 0.5f && MathF.Abs(LeanRight(bench)) < 0.5f, $"from {nose}° to {NoseDown(bench)}°, {LeanRight(bench)}° aside");
    Check(bench.Speed > 18f, $"{bench.Speed} m/s");
    var side = Flying(Garage.Helicopter.Build(), 200f);
    side.Run(0.3f, _held with { Side = 1f });
    side.Run(0.5f, _held);
    var lean = LeanRight(side);
    side.Run(2f, _held);
    Check(lean > 8f && MathF.Abs(LeanRight(side) - lean) < 1f && side.Body.Velocity.Dot(side.Body.Rotation.X) > 3f, $"from {lean}° to {LeanRight(side)}°, {side.Body.Velocity}");
    var turn = Flying(Garage.Helicopter.Build());
    turn.Run(1f, _held with { Steer = 1f });
    turn.Run(0.7f, _held);
    var ahead = turn.Ahead;
    turn.Run(5f, _held);
    Check(turn.Ahead.X > 0.5f && turn.Ahead.AngleTo(ahead) < 0.02f && Lean(turn) < 1f, $"to {ahead}, then {turn.Ahead}");
  }

  private static void HoldsHeight() {
    var spec = Garage.Helicopter.Build();
    var bench = new Bench(spec);
    bench.Run(9f, _held with { Climb = -1f });
    Check((bench.Body.Center - bench.Start).Length() < 0.05f, $"moved {bench.Body.Center - bench.Start}");
    bench.Run(7f, _held with { Climb = 1f });
    Check(MathF.Abs(bench.Body.Velocity.Y - spec.Rotor!.ClimbRate) < 0.7f, $"climbs at {bench.Body.Velocity.Y}");
    bench.Run(6f, _held);
    var height = bench.Height;
    bench.Run(20f, _held);
    Check(MathF.Abs(bench.Height - height) < 0.5f && Lean(bench) < 0.5f, $"from {height} to {bench.Height} m, leans {Lean(bench)}°");
    var touch = 0f;
    bench.Run(25f, b => {
      if (touch == 0f && b.Sim.Contacts.Any(c => c.Touching)) { touch = b.Body.Velocity.Y; }
      return _held with { Climb = -1f };
    });
    Check(touch is < 0f and > -2f && MathF.Abs(bench.Height) < 0.05f && bench.Body.Velocity.Length() < 0.05f, $"touched at {touch}, now at {bench.Height}");
  }

  private static void FollowsNose() {
    foreach (var (what, stick) in new[] { ("as it is", 0f), ("nose up", -1f), ("nose down", 1f) }) {
      var bench = Flying(Garage.Helicopter.Build(), 400f);
      bench.Run(40f, _ahead);
      var (nose, height, speed) = (NoseDown(bench), bench.Height, bench.Speed);
      bench.Run(0.4f, _held with { Drive = stick });
      bench.Run(6f, _held);
      GD.Print($"      {what}: from {nose:0}° to {NoseDown(bench):0}° down, {bench.Height - height:+0;-0} m in 6 s, from {speed * 3.6f:0} to {bench.Speed * 3.6f:0} km/h");
      Check(stick == 0f ? MathF.Abs(bench.Height - height) < 15f : -stick * (bench.Height - height) > 35f, $"{what}: {bench.Height - height} m");
      Check(stick == 0f || stick * (bench.Speed - speed) > 1f, $"{what}: from {speed} to {bench.Speed} m/s");
    }
  }

  private static void HeldBends() {
    var bench = Flying(Garage.Helicopter.Build(), 400f);
    bench.Run(25f, _ahead);
    bench.Run(0.8f, _held with { Side = 1f });
    bench.Run(0.8f, _held);
    var (turned, slide, lean, height) = (0f, 0f, LeanRight(bench), bench.Height);
    bench.Run(8f, b => {
      turned -= b.Body.Spin.Y * Bench.Tick;
      if (turned > 0.4f) { slide = MathF.Max(slide, MathF.Abs(b.Body.Velocity.Dot(b.Body.Rotation.X)) / b.Body.Velocity.Length()); }
      return _held;
    });
    GD.Print($"      {Mathf.RadToDeg(turned):0}° in 8 s at {bench.Speed * 3.6f:0} km/h, leaning {lean:0}° and then {LeanRight(bench):0}°, sideways {slide:0.00}, {bench.Height - height:+0;-0} m");
    Check(turned > 0.6f && slide < 0.25f && MathF.Abs(LeanRight(bench) - lean) < 6f, $"turned {turned}, slides {slide}, from {lean}° to {LeanRight(bench)}°");
  }

  private static void HeldWild() {
    var random = new Random(4);
    var (least, longest) = (1f, 0f);
    for (var i = 0; i < 60; i++) {
      var bench = Flying(Garage.Helicopter.Build(), 60f);
      bench.Body.Center += Vector3.Up * 2000f;
      for (var j = 0; j < 8; j++) {
        float Any() => random.Next(-1, 2);
        var stick = new VehicleInput(Any(), Any(), Climb: Any(), Side: Any(), Free: true);
        bench.Run(0.1f + (random.NextSingle() * 2f), b => { least = MathF.Min(least, b.Body.Rotation.Y.Y); return stick; });
      }
      var from = bench.Time;
      while ((Lean(bench) > 13f || MathF.Abs(bench.Body.Velocity.Y) > 1f) && bench.Time < from + 30f) { bench.Run(0.1f, _hover); }
      longest = MathF.Max(longest, bench.Time - from);
    }
    GD.Print($"      leans up to {Mathf.RadToDeg(MathF.Acos(least)):0}°, and is caught within {longest:0.0} s");
    Check(least > 0.12f, $"leaned {Mathf.RadToDeg(MathF.Acos(least)):0}°");
    Check(longest < 18f, $"not caught after {longest} s");
  }

  private static void EngineOut() {
    var bench = Flying(Garage.Helicopter.Build(), 150f);
    bench.Sim.Damage = VehicleDamage.None.With(VehiclePart.Engine);
    var touch = 0f;
    var fastest = 0f;
    bench.Run(40f, b => {
      if (touch == 0f && b.Sim.Contacts.Any(c => c.Touching)) { touch = b.Body.Velocity.Y; }
      fastest = MathF.Min(fastest, b.Body.Velocity.Y);
      // Lets it fall to keep the rotor turning, and pulls up at the end.
      return b.Height > 14f ? _down : _hover;
    });
    GD.Print($"      falls at up to {-fastest:0.0} m/s, touches at {-touch:0.0}");
    Check(touch != 0f, $"never came down, {bench.Height} m");
    Check(touch > -7f, $"hit the ground at {touch} m/s");
    Check(fastest > -30f, $"fell at {fastest} m/s");
  }

  private static void Falls() {
    var bench = Flying(Garage.Helicopter.Build(), 80f);
    bench.Sim.Damage = VehicleDamage.None.Wrecked(bench.Spec);
    bench.Run(3f, _up);
    Check(bench.Body.Velocity.Y < -20f, $"{bench.Body.Velocity.Y} m/s after 3 s");
  }

  private static void NoTail() {
    var bench = Flying(Garage.Helicopter.Build(), 120f);
    bench.Sim.Damage = VehicleDamage.None.With(VehiclePart.TailRotor);
    var turned = 0f;
    bench.Run(6f, b => { turned += MathF.Abs(b.Body.Spin.Y) * Bench.Tick; return _hover; });
    Check(turned > MathF.Tau, $"turned only {Mathf.RadToDeg(turned):0}°");
    var fast = Flying(Garage.Helicopter.Build(), 120f);
    fast.Run(25f, _ahead);
    fast.Sim.Damage = VehicleDamage.None.With(VehiclePart.TailRotor);
    var (height, slow) = (fast.Height, 0f);
    fast.Run(6f, b => { slow += MathF.Abs(b.Body.Spin.Y) * Bench.Tick; return _ahead; });
    Check(slow < turned * 0.4f && fast.Height > height - 15f, $"turned {Mathf.RadToDeg(slow):0}° at speed, from {height} to {fast.Height} m");
  }

  private static void BrokenRotor() {
    var bench = Flying(Garage.Helicopter.Build(), 60f);
    bench.Sim.Damage = VehicleDamage.None.With(VehiclePart.Rotor);
    bench.Run(4f, _up);
    Check(bench.Body.Velocity.Y is < -2.5f and > -12f, $"{bench.Body.Velocity.Y} m/s after 4 s");
  }

  private static void FindsRotors() {
    var spec = VehicleConfig.Load("res://demo/vehicles/uh-60.json").Build();
    Check(VehicleDamage.PartAt(spec, new(0.2f, 3.5f, -2.3f)).Part == VehiclePart.Rotor, "not the mast");
    Check(VehicleDamage.PartAt(spec, new(0.2f, 3.2f, 7.3f)).Part == VehiclePart.TailRotor, "not the tail rotor");
    Check(VehicleDamage.PartAt(spec, new(0.9f, 2.7f, -0.9f)).Part == VehiclePart.Engine, "not the engine");
    Check(VehicleDamage.PartAt(spec, new(0.4f, 1.6f, 3.5f)).Part == VehiclePart.Hull, "not the boom");
    Check(spec.Size.X is > 2.2f and < 4.6f && spec.Size.Z is > 14.5f and < 17f, $"it is {spec.Size}");
    foreach (var (name, mast, tail, engine, boom, length) in new[] {
      ("mi-8", new Vector3(0.1f, 4.3f, -3.7f), new Vector3(-0.5f, 4.44f, 9.1f), new Vector3(0.4f, 3f, -5f), new Vector3(0.1f, 2.4f, 5f), 18.3f),
      ("mi-24", new Vector3(0.1f, 3.9f, -2.9f), new Vector3(-0.4f, 3.7f, 7.8f), new Vector3(0.3f, 2.8f, -4.7f), new Vector3(0.1f, 2.1f, 4f), 17.5f),
    }) {
      spec = VehicleConfig.Load($"res://demo/vehicles/{name}.json").Build();
      var found = new[] { mast, tail, engine, boom }.Select(at => VehicleDamage.PartAt(spec, at).Part).ToArray();
      Check(found is [VehiclePart.Rotor, VehiclePart.TailRotor, VehiclePart.Engine, VehiclePart.Hull], $"{name}: {string.Join(", ", found)}");
      Check(MathF.Abs(spec.Size.Z - length) < 1.2f, $"{name}: it is {spec.Size}");
    }
  }

  private static void Weak() {
    try { (Garage.Helicopter with { PowerKw = 500f }).Build(); }
    catch (ArgumentException e) when (e.Message.Contains("too little")) { return; }
    Check(false, "it was built");
  }

  private static void Seeds() {
    for (var seed = 0UL; seed < 200UL; seed++) {
      var blueprint = Garage.Random(seed, BodyStyle.Helicopter);
      var bench = Flying(blueprint.Build(), 30f);
      bench.Run(10f, _ahead);
      Check(bench.Speed > 15f && bench.Height > 25f && Lean(bench) < 30f, $"seed {seed}: {bench.Speed} m/s at {bench.Height} m");
    }
  }

  private static void Files() {
    foreach (var file in DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json"))) {
      var blueprint = VehicleConfig.Load($"res://demo/vehicles/{file}");
      if (blueprint.Style != BodyStyle.Helicopter) { continue; }
      var bench = Flying(blueprint.Build(), 40f);
      bench.Run(10f, _ahead);
      Check(bench.Speed > 15f, $"{file}: {bench.Speed} m/s");
      bench.Run(20f, _hover);
      bench.Run(25f, _down);
      Check(MathF.Abs(bench.Height) < 0.05f && Lean(bench) < 0.5f && bench.Body.Velocity.Length() < 0.05f, $"{file}: at {bench.Height} m, leaning {Lean(bench)}°");
    }
  }

  private static void OnSkids() {
    var blueprint = VehicleConfig.Load("res://demo/vehicles/mh-6.json");
    var spec = blueprint.Build();
    Check(spec.Wheels.Count == 4 && spec.Wheels.All(w => w.Skid), "it stands on something else");
    Check(spec.Seats.Count(s => s.Outside) == 6, $"{spec.Seats.Count(s => s.Outside)} sit outside");
    var bench = new Bench(spec);
    bench.Run(1f, VehicleInput.Parked);
    var from = bench.Body.Center;
    bench.Body.Velocity = Vector3.Forward * 6f;
    bench.Run(5f, new VehicleInput(0f, 0f));
    var slid = (bench.Body.Center - from).Length();
    Check(bench.Body.Velocity.Length() < 0.05f && slid is > 1f and < 8f, $"slid {slid:0.0} m, and still at {bench.Body.Velocity.Length():0.00} m/s");
    Check(bench.Sim.Wheels.All(w => w.Speed == 0f), "a skid turns");
    foreach (var wheel in spec.Wheels) {
      Check(VehicleDamage.PartAt(spec, wheel.Mount).Part != VehiclePart.Wheel, "a hit finds a tire");
    }
    try { (blueprint with { Wheels = [.. blueprint.Wheels!.Select(w => w with { Steer = true })] }).Build(); }
    catch (ArgumentException e) when (e.Message.Contains("skid")) { return; }
    Check(false, "a skid that steers was built");
  }

  private static Vehicle Spawn(Node parent) {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000f, 2f, 4000f) }, Position = Vector3.Down });
    parent.AddChild(floor);
    var vehicle = Vehicle.Create(Garage.Helicopter.Build());
    vehicle.Position = Vector3.Up * 0.05f;
    parent.AddChild(vehicle);
    return vehicle;
  }

  private static async Task InWorld() {
    var vehicle = Spawn(_tests);
    await _tests.Ticks(180);
    Check(vehicle.IsResting, "does not rest with nobody in it");
    vehicle.Crew.TrySit(1, 0);
    await _tests.Ticks(8 * 60);
    Check(!vehicle.IsResting && vehicle.Sim.RotorShare > 0.99f, $"rotor at {vehicle.Sim.RotorShare}");
    Check(vehicle.GlobalPosition.Length() < 0.2f, $"already at {vehicle.GlobalPosition}");
    vehicle.Input = _up;
    await _tests.Ticks(5 * 60);
    vehicle.Input = _ahead;
    await _tests.Ticks(8 * 60);
    Check(vehicle.Speed > 15f && vehicle.GlobalPosition.Y > 20f, $"{vehicle.Speed} m/s at {vehicle.GlobalPosition.Y} m");
    vehicle.Input = _hover;
    await _tests.Ticks(15 * 60);
    vehicle.Input = _down;
    await _tests.Ticks(20 * 60);
    Check(MathF.Abs(vehicle.GlobalPosition.Y) < 0.1f && vehicle.GlobalBasis.Y.Y > 0.999f, $"stands at {vehicle.GlobalPosition.Y} m, up is {vehicle.GlobalBasis.Y}");
    vehicle.Crew.Leave(1);
    await _tests.Ticks(20 * 60);
    Check(vehicle.IsResting && vehicle.Sim.RotorShare == 0f, $"rotor at {vehicle.Sim.RotorShare}, resting: {vehicle.IsResting}");
  }

  private static Node World() {
    var world = new SubViewport { OwnWorld3D = true, Size = new Vector2I(2, 2) };
    _tests.AddChild(world);
    return world;
  }

  private static async Task GoesOn() {
    var first = Spawn(World());
    first.Crew.TrySit(1, 0);
    await _tests.Ticks(8 * 60);
    first.Input = _up;
    await _tests.Ticks(4 * 60);
    first.Input = _ahead with { Side = 0.5f };
    await _tests.Ticks(4 * 60);
    var second = Spawn(World());
    second.Restore(VehicleSnapshot.FromBytes(first.Capture().ToBytes()));
    await _tests.Ticks(5 * 60);
    var off = first.GlobalPosition.DistanceTo(second.GlobalPosition);
    Check(off < 0.5f && second.GlobalPosition.Y > 10f, $"{off} m apart after 5 s, at {second.GlobalPosition}");
  }

  private static async Task Rockets() {
    var vehicle = Vehicle.Create(VehicleConfig.Load("res://demo/vehicles/ah-64.json").Build());
    World().AddChild(vehicle);
    vehicle.GravityScale = 0f;
    vehicle.Crew.TrySit(1, 0);
    await _tests.Ticks(2);
    var sides = new System.Collections.Generic.List<float>();
    vehicle.Fired += (_, muzzle) => {
      var local = vehicle.GlobalTransform.AffineInverse() * muzzle;
      Check(local.Basis.IsEqualApprox(Basis.Identity), "not along the nose");
      sides.Add(MathF.Round(local.Origin.X, 2));
    };
    var before = vehicle.LinearVelocity;
    for (var i = 0; i < 3; i++) {
      vehicle.Turrets[1].Reload = 0f;
      // Wherever the pilot looks.
      vehicle.Operate(1, new GunInput(Vector3.Right, Fire: true));
    }
    Check(sides.SequenceEqual([2.25f, -2.25f, 2.25f]), string.Join(' ', sides));
    Check(vehicle.LinearVelocity.IsEqualApprox(before), $"pushed by {vehicle.LinearVelocity - before}");
    await _tests.Ticks(2);
    Check(vehicle.Turrets[1].Yaw == 0f, "it turned");
  }

  private static void OldState() {
    var state = new VehicleSnapshot(Transform3D.Identity, Vector3.Right, Vector3.Zero, new VehicleInput(1f, 0.5f), new DriveState { Gear = 2, Steer = 0.25f },
      [new WheelState { Speed = 7f }], [], [], [], [5L]);
    var bytes = state.ToBytes().ToList();
    // Behind the head of 5 bytes, 18 numbers of the body and 13 bytes of input; then behind 17 bytes of drive.
    bytes.RemoveRange(5 + 72 + 13 + 8 + 17, 16);
    bytes.RemoveRange(5 + 72 + 13, 8);
    bytes[0] = 2;
    var back = VehicleSnapshot.FromBytes([.. bytes]);
    Check(back.Input == state.Input && back.Drive.Gear == 2 && back.Drive.Steer == 0.25f && back.Wheels[0].Speed == 7f && back.Seats[0] == 5L, $"{back.Input}, {back.Drive.Steer}");
  }

  /// <summary>The server is 6 ticks away and gets a push that the pilot knows nothing of.</summary>
  private static async Task Predicted() {
    var (server, client) = (Spawn(World()), Spawn(World()));
    foreach (var vehicle in new[] { server, client }) { vehicle.Crew.TrySit(1, 0); }
    var prediction = new Prediction(client);
    var pose = new VehiclePose(server.Spec);
    var sent = new System.Collections.Generic.Queue<VehicleInput>();
    var answers = new System.Collections.Generic.Queue<(uint, byte[])>();
    var worst = 0f;
    for (var tick = 1u; tick < 40u * 60u; tick++) {
      var time = tick / 60f;
      var input = (time < 9f ? _hover : time < 14f ? _up : time < 20f ? _ahead with { Side = 0.6f } : time < 30f ? new VehicleInput(0.5f, -1f, Side: -0.4f) : new VehicleInput(MathF.Sin(time * 2f) * 0.6f, MathF.Sin(time), Climb: 0.3f, Side: MathF.Cos(time * 2f) * 0.6f, Free: true)).Rounded();
      client.Input = input;
      sent.Enqueue(input);
      if (sent.Count > 6) { server.Input = sent.Dequeue(); }
      if (tick == 25 * 60) { server.ApplyCentralImpulse(new Vector3(20000f, 5000f, 0f)); }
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
      if (time > 12f && tick % 60 == 0 && time is < 25f or > 28f) { worst = MathF.Max(worst, prediction.Error); }
    }
    GD.Print($"      off by at most {worst:0.000} m");
    Check(worst < 0.25f, $"off by {worst} m");
  }
}

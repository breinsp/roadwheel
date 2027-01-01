namespace Roadwheel.Test;

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

public static class DamageTests {
  private static Tests _tests = null!;
  private static readonly VehicleInput _go = new(1f, 0f);

  public static void Register(Tests tests) {
    _tests = tests;
    tests.Add("damage", "Damage fits into eight bytes", Bits);
    tests.Add("damage", "A hit finds the part behind it", Finds);
    tests.Add("damage", "Without its engine it only rolls", NoEngine);
    foreach (var side in new[] { 0, 1 }) {
      tests.Add("damage", $"With track {side} off it turns about that side and gets nowhere", () => OneTrack(side));
    }
    tests.Add("damage", "On bare rims it sinks, and still drives, but slower", BareRims);
    foreach (var blueprint in Garage.All) {
      tests.Add("damage", $"{blueprint.Name}: a wreck stands still and is mended as new", () => WreckAndBack(blueprint));
    }
    tests.Add("damage", "A stuck turret does not turn, a broken gun does not fire", GunAndTurret);
    tests.Add("damage", "A turret that was blown off lies in one place, also for who comes later", TurretOff);
    tests.Add("damage", "Twenty wrecks cost one", ManyWrecks);
    tests.Add("damage", "Damage is part of the whole state", InState);
  }

  private static Vehicle Spawn(VehicleSpec spec, Vector3 at) {
    var vehicle = Vehicle.Create(spec);
    vehicle.Position = at + (Vector3.Up * 0.3f);
    _tests.AddChild(vehicle);
    return vehicle;
  }

  private static void Floor() {
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2000f, 2f, 2000f) }, Position = Vector3.Down });
    _tests.AddChild(floor);
  }

  private static void Bits() {
    var random = new Random(3);
    for (var i = 0; i < 500; i++) {
      var damage = new VehicleDamage {
        Wear = random.Next(256) / 255f, Wheels = (uint)random.NextInt64(1L << 32), Tracks = (byte)random.Next(16), Turrets = (byte)random.Next(16),
        Guns = (byte)random.Next(16), Lost = (byte)random.Next(16), Engine = random.Next(2) == 1, Wreck = random.Next(2) == 1,
        Rotor = random.Next(2) == 1, TailRotor = random.Next(2) == 1,
      };
      Check(VehicleDamage.FromBits(damage.ToBits()) == damage, $"{damage} came back as {VehicleDamage.FromBits(damage.ToBits())}");
    }
    Check(VehicleDamage.None.ToBits() == 0, "nothing broken is not 0");
  }

  private static void Finds() {
    var tank = VehicleConfig.Load("res://demo/vehicles/m1a1.json").Build();
    Is(tank, new(-1.8f, 0.5f, 0.3f), VehiclePart.Track, Array.FindIndex([.. tank.Tracks], t => t.X < 0f));
    Is(tank, new(1.8f, 0.4f, 0.3f), VehiclePart.Track, Array.FindIndex([.. tank.Tracks], t => t.X > 0f));
    Is(tank, new(0.4f, 1.2f, 3.9f), VehiclePart.Engine, 0);
    Is(tank, new(-0.4f, 1.1f, -3.4f), VehiclePart.Hull, 0);
    Is(tank, new(1.5f, 2.1f, 0f), VehiclePart.Turret, 0);
    Is(tank, new(0f, 1.9f, -4.5f), VehiclePart.Gun, 0);
    // Turned to the left, its gun is there.
    Check(VehicleDamage.PartAt(tank, new(-4f, 1.9f, -0.15f), MathF.PI / 2f).Part == VehiclePart.Gun, "the gun did not turn along");
    var carrier = VehicleConfig.Load("res://demo/vehicles/lav-25.json").Build();
    var front = Array.FindIndex([.. carrier.Wheels], w => w.Mount.X < 0f && w.Mount.Z < -1.5f);
    Is(carrier, new(-1.25f, 0.5f, -2.02f), VehiclePart.Wheel, front);

    static void Is(VehicleSpec spec, Vector3 at, VehiclePart part, int index) {
      var found = VehicleDamage.PartAt(spec, at);
      Check(found == (part, index), $"{spec.Name} at {at}: {found}, not {part} {index}");
    }
  }

  private static void NoEngine() {
    foreach (var blueprint in Garage.All) {
      var bench = new Bench(blueprint.Build());
      bench.Run(1f, VehicleInput.Parked);
      bench.Sim.Damage = VehicleDamage.None.With(VehiclePart.Engine);
      bench.Run(5f, _go);
      Check(bench.Speed < 0.3f, $"{blueprint.Name} drives at {bench.Speed} m/s without an engine");
      Check(bench.Sim.EngineRpm < 1f, $"{blueprint.Name}: the engine still turns at {bench.Sim.EngineRpm}");
      bench.Sim.Damage = default;
      bench.Run(8f, _go);
      Check(bench.Speed > 4f, $"{blueprint.Name} does not start again, {bench.Speed} m/s");
    }
  }

  private static void OneTrack(int side) {
    var spec = Garage.Tank.Build();
    var bench = new Bench(spec);
    bench.Run(1f, VehicleInput.Parked);
    bench.Sim.Damage = VehicleDamage.None.With(VehiclePart.Track, side);
    var from = bench.Body.Center;
    var turn = 0f;
    for (var i = 0; i < 60; i++) {
      var before = bench.Body.Rotation.Z;
      bench.Run(0.1f, _go);
      turn += bench.Body.Rotation.Z.SignedAngleTo(before, Vector3.Up);
    }
    Check(MathF.Abs(turn) > 0.8f && MathF.Sign(turn) == MathF.Sign(spec.Tracks[side].X), $"turned {turn} rad");
    Check(from.DistanceTo(bench.Body.Center) < 8f, $"gets {from.DistanceTo(bench.Body.Center)} m away");
    // Nor by steering against it.
    foreach (var steer in new[] { 0.3f, 0.6f, 1f }) {
      from = bench.Body.Center;
      bench.Run(6f, _go with { Steer = -steer * MathF.Sign(turn) });
      Check(from.DistanceTo(bench.Body.Center) < 8f, $"gets {from.DistanceTo(bench.Body.Center)} m away, steered by {steer}");
    }
    Check(bench.Body.Rotation.Y.Y > 0.98f, "tips over");
    bench.Sim.Damage = bench.Sim.Damage.With(VehiclePart.Track, 1 - side);
    bench.Run(8f, _go);
    Check(MathF.Abs(bench.Speed) < 0.5f && float.IsFinite(bench.Body.Center.X), $"without tracks at {bench.Speed} m/s");
  }

  private static void BareRims() {
    var spec = Garage.Pickup.Build();
    var (whole, bare) = (new Bench(spec), new Bench(spec));
    for (var i = 0; i < spec.Wheels.Count; i++) { bare.Sim.Damage = bare.Sim.Damage.With(VehiclePart.Wheel, i); }
    whole.Run(3f, VehicleInput.Parked);
    bare.Run(3f, VehicleInput.Parked);
    var sunk = whole.Body.Center.Y - bare.Body.Center.Y;
    Check(MathF.Abs(sunk - (spec.Wheels[0].Radius * 0.28f)) < 0.03f, $"sinks {sunk} m");
    whole.Run(8f, _go);
    bare.Run(8f, _go);
    Check(bare.Speed > 3f && bare.Speed < whole.Speed * 0.9f, $"{bare.Speed} m/s on rims, {whole.Speed} on tires");
  }

  private static async Task WreckAndBack(Blueprint blueprint) {
    Floor();
    var spec = blueprint.Build();
    var vehicle = Spawn(spec, Vector3.Zero);
    await _tests.Ticks(60);
    var looks = Look();
    vehicle.Input = _go;
    vehicle.Break(vehicle.Damage.Wrecked(spec, turretsOff: true));
    await _tests.Ticks(240);
    Check(vehicle.LinearVelocity.Length() < 0.1f, $"a wreck at {vehicle.LinearVelocity.Length()} m/s");
    Check(!looks.SequenceEqual(Look()), "looks as before");
    Check(vehicle.Turrets.Length == 0 || !vehicle.TryFire(0), "a wreck fires");
    vehicle.Break(VehicleDamage.None);
    Check(looks.SequenceEqual(Look()), "does not look as before");
    await _tests.Ticks(2);
    Check(vehicle.Model!.GetNode<Wreckage>("Wreckage").GetChildCount() == 0, "its parts still lie around");
    await _tests.Ticks(240);
    Check(vehicle.Speed > 2f, $"mended, it drives at {vehicle.Speed} m/s");

    // The meshes one sees; what came off is not among them.
    Rid[] Look() => [.. vehicle.Model!.FindChildren("*", nameof(MeshInstance3D), owned: false).OfType<MeshInstance3D>()
      .Where(m => m.IsVisibleInTree() && !m.GetPath().ToString().Contains("Wreckage")).Select(m => m.Mesh.GetRid())];
  }

  private static async Task GunAndTurret() {
    Floor();
    var tank = Spawn(Garage.Tank.Build(), Vector3.Zero);
    await _tests.Ticks(30);
    tank.Break(VehicleDamage.None.With(VehiclePart.Turret));
    tank.Aims[0] = Vector3.Right;
    await _tests.Ticks(60);
    Check(tank.Turrets[0].Yaw == 0f && tank.TryFire(0), "a stuck turret turned, or did not fire");
    tank.Break(VehicleDamage.None.With(VehiclePart.Gun));
    await _tests.Ticks(600);
    Check(MathF.Abs(tank.Turrets[0].Yaw) > 0.3f && !tank.TryFire(0), "a turret with a broken gun did not turn, or it fired");
  }

  private static async Task TurretOff() {
    Floor();
    var spec = Garage.Tank.Build();
    var seen = Spawn(spec, Vector3.Zero);
    var later = Spawn(spec, Vector3.Right * 60f);
    await _tests.Ticks(90);
    var damage = VehicleDamage.None.Wrecked(spec, turretsOff: true);
    seen.Break(damage);
    await _tests.Ticks(400);
    later.Break(damage, sudden: false);
    await _tests.Ticks(3);
    var (first, second) = (Turret(seen), Turret(later));
    Check(first.DistanceTo(second) < 0.5f, $"at {first} for one and {second} for the other");
    seen.Place(new Transform3D(Basis.Identity, new Vector3(-80f, 0.3f, 0f)));
    await _tests.Ticks(3);
    Check(Turret(seen).DistanceTo(first) < 0.6f, $"moved away, it is at {Turret(seen)} and not at {first}");
    Check(new Vector2(first.X, first.Z).Length() > spec.Size.X * 0.5f && first.Y is > 0f and < 1.5f, $"it lies at {first}");

    static Vector3 Turret(Vehicle vehicle) =>
      vehicle.ToLocal(vehicle.Model!.GetNode("Wreckage").GetChildren().OfType<Node3D>().First(n => n.GetChildCount() > 0).GlobalPosition);
  }

  private static async Task ManyWrecks() {
    Floor();
    foreach (var file in new[] { "m1a1", "lav-25" }) {
      var spec = VehicleConfig.Load($"res://demo/vehicles/{file}.json").Build();
      var fleet = Enumerable.Range(0, 20).Select(i => Spawn(spec, new Vector3(i * 12f, 0f, file == "m1a1" ? 0f : 40f))).ToArray();
      await _tests.Ticks(5);
      var clock = System.Diagnostics.Stopwatch.StartNew();
      fleet[0].Break(VehicleDamage.None with { Wear = 0.5f });
      var worn = clock.Elapsed.TotalMilliseconds;
      clock.Restart();
      fleet[0].Break(VehicleDamage.None.Wrecked(spec, turretsOff: true));
      var first = clock.Elapsed.TotalMilliseconds;
      clock.Restart();
      foreach (var vehicle in fleet[1..]) { vehicle.Break(VehicleDamage.None.Wrecked(spec, turretsOff: true)); }
      GD.Print($"      {spec.Name}: {worn:0.0} ms worn, {first:0.0} ms burnt, then {clock.Elapsed.TotalMilliseconds / 19:0.0} ms each");
      await _tests.Ticks(3);
    }
  }

  private static async Task InState() {
    Floor();
    var spec = Garage.Tank.Build();
    var first = Spawn(spec, Vector3.Zero);
    first.Break((VehicleDamage.None with { Wear = 0.6f }).With(VehiclePart.Track, 1));
    await _tests.Ticks(10);
    var second = Vehicle.Create(spec);
    second.Restore(VehicleSnapshot.FromBytes(first.Capture().ToBytes()));
    second.Position += Vector3.Right * 20f;
    _tests.AddChild(second);
    await _tests.Ticks(2);
    Check(second.Damage.ToBits() == first.Damage.ToBits() && second.Damage.Has(VehiclePart.Track, 1), $"{second.Damage}");
  }
}

namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using static Tests;

public static class PartTests {
  public static void Register(Tests tests) {
    tests.Add("parts", "Crew: seats fill, change and empty", Seats);
    tests.Add("parts", "Crew: two people never share a seat", NoSharing);
    tests.Add("parts", "Every preset has a driver, and seats for its passengers", Presets);
    tests.Add("parts", "Turret turns the short way at its rate, within its limits", TurretTurns);
    tests.Add("parts", "Launchers that do not turn: aimed by the pilot, or by the gunner's other trigger", Launchers);
    tests.Add("parts", "Several weapons beside a gun, each fired on its own", ThreeWeapons);
    tests.Add("parts", "Belt goes round all wheels and is even", Belt);
    tests.Add("parts", "Road is even, smooth and goes through its points", Path);
    tests.Add("parts", "Road leans into its bends", Bank);
    tests.Add("parts", "A place on a road is found again", Project);
    tests.Add("parts", "Terrain is level with the road and untouched far away", Bed);
  }

  private static void Seats() {
    var crew = new Crew(Garage.Tank.Build().Seats);
    var log = new List<(long, int, int)>();
    crew.Changed += (who, from, to) => log.Add((who, from, to));
    Check(crew.TryEnter(7) && crew.Driver == 7, "the first one drives");
    Check(crew.TryNext(7) && crew.SeatOf(7) == 1 && crew.Driver == Crew.Nobody, "then moves to the gun");
    Check(crew.TryNext(7, -1) && crew.SeatOf(7) == 0, "and back");
    Check(!crew.TryEnter(7), "nobody enters twice");
    Check(crew.Leave(7) && crew.SeatOf(7) == -1 && !crew.Leave(7), "leaves once");
    Check(log.SequenceEqual([(7, -1, 0), (7, 0, 1), (7, 1, 0), (7, 0, -1)]), string.Join(' ', log));
  }

  private static void NoSharing() {
    var crew = new Crew(Garage.Tank.Build().Seats);
    for (var who = 1L; who <= crew.Count; who++) {
      Check(crew.TryEnter(who), $"{who} finds a seat");
    }
    Check(!crew.TryEnter(99) && !crew.TrySit(1, 1) && !crew.TryNext(1), "a full vehicle takes nobody");
    Check(crew.SeatOf(1) == 0 && crew.SeatOf(2) == 1, "and nobody was moved");
    crew.Leave(2);
    Check(crew.TryNext(1) && crew.SeatOf(1) == 1, "the free seat is found past the taken ones");
  }

  private static void Presets() {
    foreach (var blueprint in Garage.All) {
      var spec = blueprint.Build();
      Check(spec.Seats[0].Role == SeatRole.Driver, $"{spec.Name}: first seat is {spec.Seats[0].Name}");
      Check(spec.Seats.Count(s => s.Role == SeatRole.Passenger) == blueprint.Passengers, $"{spec.Name} has {spec.Seats.Count} seats");
      Check(spec.Turrets.Count == (blueprint.GunCaliber > 0f ? 1 : 0), $"{spec.Name} turrets");
      Check(spec.Seats.Count(s => s.Aims) == spec.Turrets.Count, $"{spec.Name} gunners");
    }
  }

  private static void TurretTurns() {
    var spec = Garage.Tank.Build().Turrets[0];
    var turret = new TurretSim(spec) { Yaw = Mathf.DegToRad(170f) };
    var target = new Vector3(-MathF.Sin(Mathf.DegToRad(-170f)), 0.9f, -MathF.Cos(Mathf.DegToRad(-170f)));
    turret.Step(target, 0.1f);
    Check(MathF.Abs(turret.Yaw - Mathf.DegToRad(170f) - (spec.YawRate * 0.1f)) < 1e-4f, $"yaw {Mathf.RadToDeg(turret.Yaw)}°");
    for (var i = 0; i < 600; i++) { turret.Step(target, 1f / 60f); }
    Check(MathF.Abs(Mathf.Wrap(turret.Yaw - Mathf.DegToRad(-170f), -MathF.PI, MathF.PI)) < 1e-3f, $"ends at {Mathf.RadToDeg(turret.Yaw)}°");
    Check(MathF.Abs(turret.Pitch - spec.MaxPitch) < 1e-4f, $"pitch {Mathf.RadToDeg(turret.Pitch)}°");
    Check(turret.TryFire() && !turret.TryFire(), "fires once per reload");
  }

  private static void Launchers() {
    var spec = VehicleConfig.Load("res://demo/vehicles/ah-64.json").Build();
    Check(spec.Turrets.Select(t => t.Fixed).SequenceEqual([false, true, true]), "only the gun under the nose turns");
    var vehicle = Vehicle.Create(spec);
    try {
      vehicle.Crew.TrySit(1, 0);
      vehicle.Crew.TrySit(2, 1);
      Check(vehicle.GunnerOf(0) == 2 && vehicle.GunnerOf(1) == 1 && vehicle.GunnerOf(2) == 2, "who fires what");
      Check(vehicle.BesideGun(0) == 2 && vehicle.BesideGun(1) == -1, "what the other trigger is for");
      vehicle.Turrets[0].Yaw = 1f;
      Check(vehicle.SeatTransform(1).IsEqualApprox(new Transform3D(Basis.Identity, spec.Seats[1].Eye)), "the gunner turns with the gun");
      Check(VehicleDamage.PartAt(spec, new(2.2f, 1f, -2.4f)) == (VehiclePart.Gun, 1) && VehicleDamage.PartAt(spec, new(-2.2f, 1f, -2.4f)) == (VehiclePart.Gun, 1), "a hit on the rockets");
      Check(VehicleDamage.PartAt(spec, new(1.4f, 1f, -2.3f)) == (VehiclePart.Gun, 2), "a hit on the missiles");
      Check(VehicleDamage.PartAt(spec, new(0.5f, 1.4f, -4.7f)).Part == VehiclePart.Hull, "a hit above the gun");
    }
    finally { vehicle.Free(); }
    try {
      (Garage.Pickup with { Guns = [new GunPlacement { SecondOf = 3 }] }).Build();
      Check(false, "it is the second of nothing");
    }
    catch (ArgumentException) { }
  }

  private static void ThreeWeapons() {
    var spec = VehicleConfig.Load("res://demo/vehicles/a-10.json").Build();
    var vehicle = Vehicle.Create(spec);
    try {
      vehicle.Crew.TrySit(1, 0);
      Check(vehicle.BesideGun(0) == 1 && vehicle.BesideGun(0, 1) == 2 && vehicle.BesideGun(0, 2) == -1, "what hangs under the wings");
      var fired = new List<int>();
      vehicle.Fired += (turret, _) => fired.Add(turret);
      vehicle.Operate(0, new GunInput(Vector3.Forward, Second: true, Other: 1).Rounded());
      vehicle.Operate(0, new GunInput(null, Second: true, Other: 0).Rounded());
      vehicle.Operate(0, new GunInput(null, Second: true, Other: 5).Rounded());
      Check(fired.SequenceEqual([2, 1]), $"fired {string.Join(", ", fired)}");
      Check(new GunInput(null, Other: 99).Rounded().Other == GunInput.MostOthers, "more than there can be");
    }
    finally { vehicle.Free(); }
  }

  private static void Belt() {
    var belt = new TrackBelt(4);
    belt.SetCircle(0, -2f, 0.6f, 0.3f);
    belt.SetCircle(1, -1f, 0.3f, 0.3f);
    belt.SetCircle(2, 1f, 0.4f, 0.3f);
    belt.SetCircle(3, 2f, 0.6f, 0.3f);
    belt.Lay();
    Check(belt.Length > 8f && belt.Length < 11f, $"{belt.Length} m long");
    var places = new Vector2[60];
    var directions = new Vector2[60];
    belt.Links(0.3f, places, directions);
    Check(MathF.Abs(places.Max(p => p.Y) - 0.9f) < 0.02f && MathF.Abs(places.Min(p => p.Y)) < 0.02f, "top or bottom is off");
    Check(places.Max(p => p.X) > 2.25f && places.Min(p => p.X) < -2.25f, "does not reach the ends");
    for (var i = 0; i < 60; i++) {
      var gap = places[i].DistanceTo(places[(i + 1) % 60]) / (belt.Length / 60f);
      Check(gap is > 0.9f and < 1.01f, $"gap {gap} after link {i}");
    }
  }

  private static readonly Vector3[] _ring = [new(0, 0, -60), new(50, 2, -40), new(60, 5, 20), new(10, 3, 50), new(-50, 0, 30), new(-45, 1, -30)];

  private static void Path() {
    var road = new RoadPath(_ring, closed: true);
    for (var i = 0; i < road.Points.Count; i++) {
      var (a, b) = (road.Points[i], road.Points[(i + 1) % road.Points.Count]);
      var gap = a.Position.DistanceTo(b.Position);
      Check(MathF.Abs(gap - RoadPath.Step) < 0.1f, $"step {i} is {gap} m");
      Check(a.Ahead.Dot(b.Ahead) > 0.98f, $"kink at {i}");
    }
    foreach (var point in _ring) {
      Check(road.Points.Min(p => p.Position.DistanceTo(point)) < 1.1f, $"misses {point}");
    }
  }

  private static void Bank() {
    // Clockwise seen from above (from -Z to +X): right-hand bends.
    var road = new RoadPath(_ring, closed: true);
    var point = road.Points.MaxBy(p => MathF.Abs(p.Curvature));
    Check(point.Curvature > 0f && point.Bank > 0f, $"curvature {point.Curvature}, bank {point.Bank}");
    Check(point.Right.Y < 0f, $"the inside of the bend is not lower: {point.Right}");
  }

  private static void Project() {
    var road = new RoadPath(_ring, closed: true);
    float? near = null;
    for (var at = 0f; at < road.Length * 1.5f; at += 5f) {
      var point = road.Sample(at);
      near = road.Project(point.Position + (point.Right * 2f), near);
      var off = Mathf.Wrap(near.Value - at, -road.Length / 2f, road.Length / 2f);
      Check(MathF.Abs(off) < 1.2f, $"{at} m was found at {near} m");
    }
  }

  private static void Bed() {
    var road = new RoadPath(_ring, closed: true);
    var bed = new RoadBed(below: 0.2f);
    bed.Add(road, RoadStyle.Asphalt);
    foreach (var point in road.Points) {
      foreach (var side in new[] { -3f, 0f, 3f }) {
        var place = point.Position + (point.Right * side);
        var gap = place.Y - bed.Height(place.X, place.Z, 30f);
        Check(gap is > 0.05f and < 0.4f, $"terrain is {gap} m under the road at {place}");
      }
    }
    Check(bed.Height(400f, 400f, 30f) == 30f && bed.Height(0f, 0f, 30f) == 30f, "far away is changed");
  }
}

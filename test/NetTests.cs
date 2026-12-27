namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>What a networked game builds on. Two physics worlds and a bad line between them; no sockets.</summary>
public static class NetTests {
  private static Tests _tests = null!;

  public static void Register(Tests tests) {
    _tests = tests;
    tests.Add("net", "Inputs survive the wire, and nonsense is harmless", Inputs);
    tests.Add("net", "A pose survives the wire", Poses);
    tests.Add("net", "A damaged pose is refused", BadPoses);
    tests.Add("net", "Late, lost and swapped poses still play evenly", Timeline);
    tests.Add("net", "A timeline waits, catches up and does not smear a jump", Gaps);
    tests.Add("net", "A shown vehicle that stands is left alone until something happens", Settled);
    tests.Add("net", "The game allows or refuses seats", Seats);
    tests.Add("net", "Seats decided elsewhere are taken over", SeatsApplied);
    foreach (var blueprint in new[] { Garage.Tank, Garage.Pickup }) {
      tests.Add("net", $"{blueprint.Name}: another one goes on from the same bytes", () => GoesOn(blueprint));
      tests.Add("net", $"{blueprint.Name}: one that is only shown follows over a bad line", () => Shown(blueprint, true));
      tests.Add("net", $"{blueprint.Name}: the driver runs ahead and is put right", () => Predicted(blueprint));
      tests.Add("net", $"{blueprint.Name}: the driver slides to where it really is", () => Eased(blueprint));
      tests.Add("net", $"{blueprint.Name}: uphill the driver ends in the gear it really is in", () => PredictedUphill(blueprint));
    }
    tests.Add("net", "Shown without physics interpolation too", () => Shown(Garage.Truck, false));
    tests.Add("net", "A shown vehicle can be taken over at speed", TakenOver);
    tests.Add("net", "The game allows or refuses shots", Shots);
    tests.Add("net", "Second guns point and fire on their own", SecondGuns);
    tests.Add("net", "Several weapons beside a gun fire on their own", ThreeWeapons);
    tests.Add("net", "Two people change places", Swaps);
    tests.Add("net", "Poses and playing them make no garbage", Garbage);
  }

  /// <summary>A world of its own, with a floor.</summary>
  /// <param name="slope">How much it rises to the north, over the run.</param>
  private static Node World(float slope = 0f) {
    var world = new SubViewport { OwnWorld3D = true, Size = new Vector2I(2, 2) };
    var floor = new StaticBody3D();
    floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(2000f, 2f, 2000f) }, Position = Vector3.Down });
    floor.Rotation = new Vector3(MathF.Atan(slope), 0f, 0f);
    world.AddChild(floor);
    _tests.AddChild(world);
    return world;
  }

  private static Vehicle Spawn(Node world, VehicleSpec spec, float x = 0f) {
    var vehicle = Vehicle.Create(spec);
    vehicle.Position = new Vector3(x, 0.05f, 0f);
    world.AddChild(vehicle);
    return vehicle;
  }

  /// <summary>Loses a tenth and delays the rest by 5 to 8 ticks, so some arrive in the wrong order.</summary>
  private sealed class Line(int seed) {
    private readonly Random _random = new(seed);
    private readonly List<(int At, uint Tick, byte[] Bytes)> _under = [];

    public void Send(int now, uint tick, byte[] bytes) {
      if (_random.NextDouble() > 0.1) { _under.Add((now + _random.Next(5, 9), tick, bytes)); }
    }

    public List<(uint Tick, byte[] Bytes)> Receive(int now) {
      var here = _under.Where(p => p.At <= now).Select(p => (p.Tick, p.Bytes)).ToList();
      _under.RemoveAll(p => p.At <= now);
      return here;
    }
  }

  private static byte[] Bytes(VehiclePose pose) {
    var bytes = new byte[pose.ByteSize];
    pose.Write(bytes);
    return bytes;
  }

  private static void Inputs() {
    var input = new VehicleInput(0.5f, -1f, 0.25f, true);
    var back = input.Rounded();
    Check(MathF.Abs(back.Drive - 0.5f) < 0.005f && back.Steer == -1f && MathF.Abs(back.Brake - 0.25f) < 0.003f && back.Handbrake, $"{back}");
    Check(back.Rounded() == back && VehicleInput.Parked.Rounded() == VehicleInput.Parked, "changes each time");
    Check(new VehicleInput(0f, 0f, Free: true).Rounded() == new VehicleInput(0f, 0f, Free: true), "forgets who holds it");
    Check(new VehicleInput(float.NaN, float.PositiveInfinity, float.NaN).Rounded() == default, "lets nonsense through");
    Check(VehicleInput.Read([0x80, 0x7f, 0xff, 0xff, 0x80, 0x7f]) is { Drive: -1f, Steer: 1f, Brake: 1f, Climb: -1f, Side: 1f }, "leaves its limits");

    var random = new Random(4);
    for (var i = 0; i < 500; i++) {
      var aim = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f);
      var gun = new GunInput(aim * 300f, i % 2 == 0).Rounded();
      Check(gun.Aim!.Value.AngleTo(aim) < 0.001f && gun.Fire == (i % 2 == 0), $"{aim} became {gun}");
    }
    Check(new GunInput(null, true).Rounded() == new GunInput(null, true) && new GunInput(new Vector3(0f, float.NaN, 0f)).Rounded().Aim is null, "aims at nothing");
  }

  private static VehiclePose Any(VehicleSpec spec, Random random) {
    float Some(float most) => ((random.NextSingle() * 2f) - 1f) * most;
    var pose = new VehiclePose(spec) {
      Position = new Vector3(Some(9000f), Some(300f), Some(9000f)),
      Rotation = new Quaternion(Some(1f), Some(1f), Some(1f), Some(1f)).Normalized(),
      Velocity = new Vector3(Some(40f), Some(40f), Some(40f)), Spin = new Vector3(Some(6f), Some(6f), Some(6f)),
      Steer = Some(1f), EngineSpeed = random.NextSingle() * 700f, Gear = random.Next(-1, 7), Load = random.NextSingle(),
      Surfaces = new ControlSurfaces(Some(1f), Some(1f), Some(1f), random.NextSingle(), random.NextSingle()),
    };
    for (var i = 0; i < pose.Hubs.Length; i++) { pose.Hubs[i] = random.NextSingle() * spec.Wheels[i].Travel; }
    for (var i = 0; i < pose.Speeds.Length; i++) { pose.Speeds[i] = Some(120f); }
    for (var i = 0; i < pose.Turrets.Length; i++) { pose.Turrets[i] = new Vector2(Some(3.1f), Some(0.3f)); }
    return pose;
  }

  private static void Poses() {
    var random = new Random(1);
    foreach (var blueprint in Garage.All.Append(Garage.Helicopter).Append(Garage.Plane)) {
      var spec = blueprint.Build();
      var back = new VehiclePose(spec);
      for (var i = 0; i < 300; i++) {
        var pose = Any(spec, random);
        Check(back.TryRead(Bytes(pose)), "is refused");
        Check(back.Position == pose.Position && back.Gear == pose.Gear, "is somewhere else");
        Check(MathF.Abs(back.Load - pose.Load) < 0.003f, "works harder or less");
        Check(back.TurnedFrom(pose) < 0.0003f, $"turned by {back.TurnedFrom(pose)}");
        Check(back.Velocity.DistanceTo(pose.Velocity) < 0.03f && back.Spin.DistanceTo(pose.Spin) < 0.004f, $"{pose.Velocity} became {back.Velocity}");
        Check(pose.Hubs.Zip(back.Hubs).All(h => MathF.Abs(h.First - h.Second) < 0.002f), "hubs are off");
        Check(pose.Speeds.Zip(back.Speeds).All(h => MathF.Abs(h.First - h.Second) < 0.05f), "wheels are off");
        var (sent, got) = (pose.Surfaces, back.Surfaces);
        Check(spec.Wings is null || (MathF.Abs(sent.Roll - got.Roll) + MathF.Abs(sent.Pitch - got.Pitch) + MathF.Abs(sent.Yaw - got.Yaw) + MathF.Abs(sent.Flaps - got.Flaps) + MathF.Abs(sent.Brake - got.Brake)) < 0.025f, $"{sent} became {got}");
        Check(pose.Turrets.Zip(back.Turrets).All(h => h.First.DistanceTo(h.Second) < 0.001f), "turrets are off");
      }
      Check(back.ByteSize < 70, $"{spec.Name} takes {back.ByteSize} bytes");
      GD.Print($"      {spec.Name}: pose {back.ByteSize} bytes");
    }
  }

  private static void BadPoses() {
    var spec = Garage.Tank.Build();
    var pose = Any(spec, new Random(2));
    var before = Bytes(pose);
    Check(!pose.TryRead(before.AsSpan(0, before.Length - 1)), "takes one that is cut off");
    var random = new Random(3);
    var bytes = new byte[pose.ByteSize];
    for (var i = 0; i < 20000; i++) {
      random.NextBytes(bytes);
      if (!pose.TryRead(bytes)) { continue; }
      Check(pose.Position.IsFinite() && pose.Rotation.IsNormalized() && pose.Velocity.IsFinite() && pose.Speeds.All(float.IsFinite), "takes nonsense");
    }
    BitConverter.TryWriteBytes(before, float.NaN);
    Check(!pose.TryRead(before), "takes a place that is no number");
  }

  private static void Timeline() {
    // A circle at 15 m/s, 20 poses a second.
    var spec = Garage.Pickup.Build();
    static Vector3 At(double tick) => new Vector3(MathF.Cos((float)tick / 200f), 0f, MathF.Sin((float)tick / 200f)) * 50f;
    var line = new Line(5);
    var timeline = new PoseTimeline(spec) { Delay = 12d };
    var (pose, shown) = (new VehiclePose(spec), new VehiclePose(spec));
    var (worst, jerk, before, move, played) = (0f, 0f, Vector3.Zero, Vector3.Zero, 0);
    for (var now = 0; now < 3000; now++) {
      if (now % 3 == 0) {
        pose.Position = At(now);
        pose.Velocity = (At(now + 0.5) - At(now - 0.5)) * 60f;
        line.Send(now, (uint)now + (uint.MaxValue - 1000), Bytes(pose));
      }
      foreach (var (tick, bytes) in line.Receive(now)) { timeline.Push(tick, bytes); }
      if (!timeline.Advance(1d / 60d, shown)) { continue; }
      if (++played > 60) {
        // Away from the circle, wherever on it that is.
        worst = MathF.Max(worst, MathF.Abs(shown.Position.Length() - 50f));
        jerk = MathF.Max(jerk, (shown.Position - before).DistanceTo(move));
      }
      (move, before) = (shown.Position - before, shown.Position);
    }
    Check(worst < 0.05f, $"{worst} m off the circle");
    Check(jerk < 0.04f, $"jerks by {jerk} m, moving 0.25 m a frame");
  }

  private static void Gaps() {
    var spec = Garage.Pickup.Build();
    var timeline = new PoseTimeline(spec);
    var (pose, shown) = (new VehiclePose(spec) { Velocity = new Vector3(6f, 0f, 0f) }, new VehiclePose(spec));
    Check(!timeline.Advance(0.1, shown), "shows something out of nothing");
    for (var t = 0u; t < 20; t++) {
      pose.Position = new Vector3(t * 0.1f, 0f, 0f);
      timeline.Push(t, pose);
      timeline.Advance(1d / 60d, shown);
    }
    Check(!timeline.Push(19, pose) && !timeline.Push(3, pose), "takes an old one");
    for (var i = 0; i < 120; i++) { timeline.Advance(1d / 60d, shown); }
    Check(MathF.Abs(shown.Position.X - 2.7f) < 0.02f, $"coasts to {shown.Position.X}");
    // Far away, two seconds later.
    pose.Position = new Vector3(500f, 0f, 0f);
    timeline.Push(140, pose);
    for (var i = 0; i < 30; i++) {
      timeline.Advance(1d / 60d, shown);
      Check(shown.Position.X is < 3f or > 499f, $"is on the way at {shown.Position.X}");
    }
    Check(shown.Position.X > 499f, "never arrives");
  }

  private static void Settled() {
    var vehicle = Spawn(World(), Garage.Tank.Build());
    vehicle.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
    vehicle.DisplayOnly = true;
    var (effects, sound) = (vehicle.Model!.Effects!, vehicle.Sound!);
    var (pose, now) = (new VehiclePose(vehicle.Spec), 100u);
    void Pass(float seconds) {
      for (var i = 0; i < seconds * 60f; i++) {
        vehicle.Timeline.Push(now++, pose);
        vehicle._Process(1d / 60d);
      }
      effects._Process(0.02);
      sound._Process(0.02);
    }
    void Rests(string after) {
      Pass(5f);
      Check(vehicle.IsSettled && !effects.IsProcessing() && !sound.IsProcessing(), $"does not come to rest {after}");
    }
    Pass(1f);
    Check(!vehicle.IsSettled, "rests at once");
    Rests("at first");
    pose.Position = new Vector3(0f, 0f, 0.02f);
    Pass(1f);
    Check(MathF.Abs(vehicle.GlobalPosition.Z - 0.02f) < 0.001f, "does not move a little");
    Rests("after it moved");
    pose.Turrets[0] = new Vector2(0.5f, 0f);
    Pass(1f);
    Check(MathF.Abs(vehicle.Turrets[0].Yaw - 0.5f) < 0.01f, "does not turn its turret");
    Rests("after its turret turned");
    vehicle.GlobalPosition = new Vector3(40f, 0f, 0f);
    Pass(0.1f);
    Check(vehicle.GlobalPosition.X < 0.01f, "stays where somebody else moved it");
    Rests("after it was moved");
    vehicle.Crew.TrySit(7, 0);
    Pass(0.1f);
    Check(effects.IsProcessing() && sound.IsProcessing(), "is silent when its engine starts");
    vehicle.Crew.Leave(7);
    Rests("after its engine ran");
    vehicle.Fire(0);
    Check(effects.IsProcessing(), "fires without smoke");
    pose.Speeds[0] = 3f;
    Pass(5f);
    Check(!vehicle.IsSettled, "rests while its tracks run");
  }

  private static void Seats() {
    var crew = new Crew(Garage.Tank.Build().Seats);
    var asked = new List<(long, int, int)>();
    crew.Allow = (who, from, to) => { asked.Add((who, from, to)); return who != 13 && to != 1; };
    Check(!crew.TryEnter(13) && crew.SeatOf(13) < 0, "the wrong one gets in");
    Check(crew.TryEnter(7) && !crew.TrySit(7, 1) && crew.SeatOf(7) == 0, "moves to a forbidden seat");
    Check(crew.TryNext(7) && crew.SeatOf(7) == 2, "the next seat is the next allowed one");
    Check(asked[0] == (13, -1, 0) && asked[1] == (7, -1, 0) && asked[2] == (7, 0, 1), string.Join(' ', asked));
    crew.Allow = (_, _, _) => false;
    Check(!crew.Leave(7) && crew.Remove(7) && crew.SeatOf(7) < 0, "stays after being removed");
  }

  private static void SeatsApplied() {
    var crew = new Crew(Garage.Tank.Build().Seats) { Allow = (_, _, _) => false };
    var log = new List<(long, int, int)>();
    crew.Changed += (who, from, to) => log.Add((who, from, to));
    var seats = new long[crew.Count];
    (seats[0], seats[1]) = (5, 6);
    crew.Apply(seats);
    crew.Apply(seats);
    // Six leaves, five takes the gun, seven the wheel.
    (seats[0], seats[1]) = (7, 5);
    crew.Apply(seats);
    Check(log.SequenceEqual([(5, -1, 0), (6, -1, 1), (6, 1, -1), (7, -1, 0), (5, 0, 1)]), string.Join(' ', log));
    Check(crew.Driver == 7 && crew.Capture().SequenceEqual(seats), "others sit there");
  }

  private static async Task GoesOn(Blueprint blueprint) {
    var spec = blueprint.Build();
    var first = Spawn(World(), spec);
    first.Crew.TryEnter(42);
    first.Input = new VehicleInput(1f, 0.3f);
    if (spec.Turrets.Count > 0) { first.Aims[0] = Vector3.Right; }
    await _tests.Ticks(150);
    var bytes = first.Capture().ToBytes();
    GD.Print($"      {spec.Name}: whole state {bytes.Length} bytes");
    // Somebody joins, and has never seen this vehicle.
    var second = Vehicle.Create(spec);
    second.Restore(VehicleSnapshot.FromBytes(bytes));
    World().AddChild(second);
    await _tests.Ticks(1);
    // One was a tick ahead, or both are even; either way they stay as close.
    var gap = second.GlobalPosition.DistanceTo(first.GlobalPosition);
    await _tests.Ticks(120);
    Check(second.Crew.Driver == 42 && second.Input == first.Input, "the driver is gone");
    Check(gap < 0.2f && second.GlobalPosition.DistanceTo(first.GlobalPosition) < gap + 0.1f, $"{gap} m apart, then {second.GlobalPosition.DistanceTo(first.GlobalPosition)}");
    Check(second.Speed > 3f && spec.Turrets.Count == 0 || MathF.Abs(second.Turrets[0].Yaw) > 0.5f, "stands, or its turret does");
    foreach (var broken in new[] { bytes[..^3], bytes.Select(b => (byte)255).ToArray(), [] }) {
      try { VehicleSnapshot.FromBytes(broken); }
      catch (FormatException) { continue; }
      Check(false, "takes a broken state");
    }
  }

  private static async Task Shown(Blueprint blueprint, bool interpolated) {
    var spec = blueprint.Build();
    var real = Spawn(World(), spec);
    var shown = Spawn(World(), spec);
    shown.PhysicsInterpolationMode = interpolated ? Node.PhysicsInterpolationModeEnum.Inherit : Node.PhysicsInterpolationModeEnum.Off;
    shown.DisplayOnly = true;
    shown.Timeline.Delay = 6d;
    // Nothing that is set here may move it.
    shown.Input = new VehicleInput(-1f, -1f);
    var line = new Line(9);
    var pose = new VehiclePose(spec);
    var past = new List<Transform3D>();
    var (worst, jerk, wheels, before, move) = (0f, 0f, 0f, Vector3.Zero, Vector3.Zero);
    for (var now = 0; now < 660; now++) {
      real.Input = now < 330 ? new VehicleInput(1f, MathF.Sin(now / 40f) * 0.6f) : VehicleInput.Parked;
      real.ReadPose(pose);
      past.Add(real.GlobalTransform);
      line.Send(now, (uint)now, Bytes(pose));
      foreach (var (tick, bytes) in line.Receive(now)) { shown.Timeline.Push(tick, bytes); }
      await _tests.Ticks(1);
      var at = shown.GlobalPosition;
      if (now > 60) {
        // It shows the past, about 5 to 14 ticks ago.
        worst = MathF.Max(worst, Enumerable.Range(now - 20, 20).Min(i => Geometry3D.GetClosestPointToSegment(at, past[i].Origin, past[i + 1].Origin).DistanceTo(at)));
        jerk = MathF.Max(jerk, (at - before).DistanceTo(move));
        wheels = MathF.Max(wheels, MathF.Abs(shown.Sim.Wheels[0].Speed));
      }
      (move, before) = (at - before, at);
    }
    Check(worst < 0.15f, $"{worst} m beside the way it took");
    Check(jerk < 0.06f, $"jerks by {jerk} m");
    Check(wheels > 5f, "its wheels do not turn");
    Check(shown.GlobalPosition.DistanceTo(real.GlobalPosition) < 0.02f && real.GlobalPosition.Length() > 20f, $"ends {shown.GlobalPosition.DistanceTo(real.GlobalPosition)} m off");
  }

  /// <summary>On a hill the gear depends on what was before, so one shift that only one of them makes must not last.</summary>
  private static async Task PredictedUphill(Blueprint blueprint) {
    var spec = blueprint.Build();
    var (server, client) = (Spawn(World(0.35f), spec), Spawn(World(0.35f), spec));
    var down = new Line(23);
    var prediction = new Prediction(client);
    var sent = new List<VehicleInput>();
    var pose = new VehiclePose(spec);
    const int away = 6;
    var (apart, late, seen) = (0, 0f, new HashSet<string>());
    for (var now = 0; now < 1200; now++) {
      foreach (var (tick, bytes) in down.Receive(now)) {
        if (prediction.Correct(tick, bytes) && now > 600) { late = MathF.Max(late, prediction.Error); }
      }
      var input = new VehicleInput(1f, 0f).Rounded();
      sent.Add(input);
      client.Input = input;
      server.Input = now < away ? VehicleInput.Parked : sent[now - away];
      if (now is 300 or 500 && server.Sim.Drive.Gear > 1) { server.Sim.Drive.Gear--; }
      await _tests.Ticks(1);
      prediction.Record((uint)now);
      if (now >= away) {
        server.ReadPose(pose);
        down.Send(now, (uint)(now - away), Bytes(pose));
      }
      if (now > 600 && server.Sim.Drive.Gear != client.Sim.Drive.Gear) { apart++; }
      if (now > 290 && now % 60 == 0) { seen.Add($"{now}:{server.Sim.Drive.Gear}/{client.Sim.Drive.Gear}"); }
    }
    GD.Print($"      {spec.Name}: uphill apart for {apart} ticks, corrected by up to {late * 100f:0.0} cm, gears {string.Join(" ", seen)}");
    Check(server.Speed > 1f, "did not get up");
    Check(apart < 60, $"in another gear than it really is for {apart} ticks");
    Check(late < 0.1f, $"still corrected by {late} m");
  }

  /// <summary>The server has it a little further back than the driver thinks: it slides there, and stays there.</summary>
  private static async Task Eased(Blueprint blueprint) {
    var spec = blueprint.Build();
    var (server, client) = (Spawn(World(), spec), Spawn(World(), spec));
    var down = new Line(24);
    var prediction = new Prediction(client) { Eases = 0.12f };
    var sent = new List<VehicleInput>();
    var pose = new VehiclePose(spec);
    const int away = 6;
    var (largest, last) = (0f, client.GlobalPosition);
    for (var now = 0; now < 420; now++) {
      foreach (var (tick, bytes) in down.Receive(now)) { prediction.Correct(tick, bytes); }
      var input = new VehicleInput(1f, 0.1f).Rounded();
      sent.Add(input);
      client.Input = input;
      server.Input = now < away ? VehicleInput.Parked : sent[now - away];
      if (now == 200) { server.GlobalPosition += server.GlobalBasis.Z; }
      await _tests.Ticks(1);
      prediction.Record((uint)now);
      if (now >= away && now % 2 == 0) {
        server.ReadPose(pose);
        down.Send(now, (uint)(now - away), Bytes(pose));
      }
      var at = client.GlobalPosition;
      if (now >= 200) { largest = MathF.Max(largest, (at - last - (client.Velocity / 60f)).Length()); }
      last = at;
    }
    GD.Print($"      {spec.Name}: a meter off, put right by {largest * 100f:0.0} cm at most, {prediction.Error * 100f:0.0} cm left");
    Check(largest is > 0.05f and < 0.25f, $"jumps by {largest} m");
    Check(prediction.Error < 0.05f, $"still {prediction.Error} m off");
  }

  private static async Task Predicted(Blueprint blueprint) {
    var spec = blueprint.Build();
    var server = Spawn(World(), spec);
    var client = Spawn(World(), spec);
    var (up, down) = (new Line(21), new Line(22));
    var prediction = new Prediction(client);
    var starved = 0;
    var waiting = new SortedDictionary<uint, VehicleInput>();
    var (acknowledged, most, late) = (0u, 0f, 0f);
    for (var now = 1; now <= 900; now++) {
      // The client drives at once, remembers where it was, and sends its last inputs, so a lost packet does not matter.
      foreach (var (tick, bytes) in down.Receive(now)) {
        if (!prediction.Correct(tick, bytes)) { continue; }
        most = MathF.Max(most, prediction.Error);
        if (now > 400) { late = MathF.Max(late, prediction.Error); }
      }
      var input = (now < 700 ? new VehicleInput(client.Speed < 9f ? 1f : 0f, MathF.Sin(now / 35f) * 0.7f) : VehicleInput.Parked).Rounded();
      client.Input = input;
      var run = new byte[VehicleInput.ByteSize * 12];
      for (var i = 0; i < 12; i++) { (i == 0 ? input : _sent.GetValueOrDefault((uint)Math.Max(0, now - i), VehicleInput.Parked)).Write(run.AsSpan(i * VehicleInput.ByteSize)); }
      _sent[(uint)now] = input;
      up.Send(now, (uint)now, run);

      // The server does what it has inputs for.
      foreach (var (tick, bytes) in up.Receive(now)) {
        for (var i = 0u; i < 12 && i < tick; i++) {
          if (tick - i > acknowledged) { waiting[tick - i] = VehicleInput.Read(bytes.AsSpan((int)i * VehicleInput.ByteSize)); }
        }
      }
      if (waiting.Count > (acknowledged == 0 ? 3 : 0)) {
        (acknowledged, server.Input) = (waiting.Keys.First(), waiting.Values.First());
        waiting.Remove(acknowledged);
      }
      else if (acknowledged > 0) { starved++; }
      // Something hits it that the client knows nothing about.
      if (now == 250) { server.ApplyCentralImpulse(new Vector3(spec.Mass * 2.5f, 0f, 0f)); }

      await _tests.Ticks(1);
      prediction.Record((uint)now);
      if (acknowledged > 0) {
        var pose = new VehiclePose(spec);
        server.ReadPose(pose);
        down.Send(now, acknowledged, Bytes(pose));
      }
    }
    _sent.Clear();
    GD.Print($"      {spec.Name}: worst correction {most * 100f:0.0} cm, {late * 100f:0.0} cm undisturbed, starved {starved}×");
    Check(server.GlobalPosition.Length() > 20f, "did not drive");
    Check(most is > 0.05f and < 1.5f, $"the worst correction was {most} m");
    Check(late < 0.25f, $"still corrected by {late} m long after the push");
    Check(client.GlobalPosition.DistanceTo(server.GlobalPosition) < 0.03f, $"ends {client.GlobalPosition.DistanceTo(server.GlobalPosition)} m off");
    await _tests.Ticks(120);
    Check(client.IsResting && server.IsResting, "does not come to rest");
  }

  private static readonly Dictionary<uint, VehicleInput> _sent = [];

  private static async Task TakenOver() {
    var spec = Garage.Pickup.Build();
    var real = Spawn(World(), spec);
    var shown = Spawn(World(), spec);
    shown.DisplayOnly = true;
    var pose = new VehiclePose(spec);
    real.Input = new VehicleInput(1f, 0f);
    for (var now = 0u; now < 240; now++) {
      real.ReadPose(pose);
      shown.Timeline.Push(now, pose);
      await _tests.Ticks(1);
    }
    var (speed, at) = (shown.Speed, shown.GlobalPosition);
    Check(speed > 8f && MathF.Abs(speed - real.Speed) < 1f, $"{speed} m/s, not {real.Speed}");
    shown.DisplayOnly = false;
    shown.Input = new VehicleInput(1f, 0f);
    await _tests.Ticks(30);
    var went = shown.GlobalPosition.DistanceTo(at);
    Check(shown.Speed > speed - 0.5f && MathF.Abs(went - (speed * 0.5f)) < 1f, $"went {went} m in half a second, now {shown.Speed} m/s");
    Check(MathF.Abs(shown.GlobalPosition.Y) < 0.1f, $"jumps to {shown.GlobalPosition.Y}");
  }

  private static async Task Shots() {
    var spec = Garage.Tank.Build();
    var tank = Spawn(World(), spec);
    var shown = Spawn(World(), spec);
    shown.DisplayOnly = true;
    await _tests.Ticks(120);
    var gunner = 0L;
    var (fired, seen) = (0, 0);
    tank.Fired += (_, _) => fired++;
    shown.Fired += (_, _) => seen++;
    tank.Crew.TrySit(9, 1);
    tank.AllowFire = (_, who) => { gunner = who; return false; };
    Check(!tank.TryFire(0) && fired == 0 && gunner == 9 && tank.Turrets[0].Reload == 0f, "fires all the same");
    tank.AllowFire = null;
    Check(tank.Operate(0, new GunInput(Vector3.Right, true)) && fired == 1 && !tank.Operate(0, new GunInput(null, true)), "does not fire once");
    Check(!shown.TryFire(0) && seen == 0, "one that is shown fires by itself");
    shown.Fire(0);
    Check(seen == 1 && shown.Turrets[0].Reload > 1f, "a shot from elsewhere is not seen");
    await _tests.Ticks(30);
    Check(shown.Turrets[0].Reload < spec.Turrets[0].ReloadTime - 0.3f, "never reloads");
  }

  private static async Task SecondGuns() {
    var spec = VehicleConfig.Load("res://demo/vehicles/m1a1.json").Build();
    var tank = Spawn(World(), spec);
    await _tests.Ticks(120);
    var fired = new List<int>();
    var gunners = new List<long>();
    tank.Fired += (turret, _) => fired.Add(turret);
    for (var seat = 0; seat < 4; seat++) { tank.Crew.TrySit(20 + seat, seat); }
    tank.AllowFire = (_, who) => { gunners.Add(who); return true; };
    Check(tank.BesideGun(0) == 1 && tank.BesideGun(2) == -1, "the wrong gun is beside the cannon");
    for (var i = 0; i < 300; i++) {
      tank.Operate(0, new GunInput(Vector3.Right));
      tank.Operate(2, new GunInput(Vector3.Forward));
      tank.Operate(3, new GunInput(new Vector3(-1f, 0.3f, 0f)));
      await _tests.Ticks(1);
    }
    Points(0, Vector3.Right);
    Points(1, Vector3.Right);
    Points(2, Vector3.Forward);
    var beside = tank.GlobalTransform.AffineInverse() * tank.MuzzleTransform(1).Origin;
    Check(beside.X > 1.5f && beside.Y > 1.5f && beside.Z > 0f, $"the muzzle beside the cannon is at {beside}");
    // Its hatch lets it turn 110 degrees from where the turret points, and backward is further.
    Check(MathF.Abs(tank.Turrets[3].Yaw) < Mathf.DegToRad(110.5f), $"the loader turned {tank.Turrets[3].Yaw} rad");
    Check(tank.Operate(0, new GunInput(Vector3.Right, Second: true)) && fired.SequenceEqual([1]), "the second trigger does not fire the gun beside it");
    Check(tank.Turrets[0].Reload == 0f && tank.Operate(0, new GunInput(Vector3.Right, true)) && fired.SequenceEqual([1, 0]), "the cannon waits for the other one");
    Check(tank.Operate(2, new GunInput(Vector3.Forward, true)) && tank.Operate(3, new GunInput(null, true, true)), "those on top do not fire");
    Check(gunners.SequenceEqual([21L, 21, 22, 23]), $"fired by {string.Join(", ", gunners)}");
    tank.Break(VehicleDamage.None.With(VehiclePart.Gun));
    await _tests.Ticks(30);
    Check(!tank.TryFire(0) && tank.TryFire(1), "a broken cannon also stops the gun beside it, or fires");
    tank.Break(VehicleDamage.None with { Lost = 1 });
    await _tests.Ticks(30);
    Check(!tank.TryFire(1) && !tank.TryFire(2) && !tank.TryFire(3), "a gun fires without the turret it was on");

    void Points(int turret, Vector3 way) {
      var off = Mathf.RadToDeg((-tank.MuzzleTransform(turret).Basis.Z).AngleTo(way));
      Check(off < 1f, $"gun {turret} is {off} degrees off");
    }
  }

  private static async Task ThreeWeapons() {
    var plane = Spawn(World(), VehicleConfig.Load("res://demo/vehicles/a-10.json").Build());
    await _tests.Ticks(2);
    plane.Crew.TrySit(1, 0);
    Check(plane.BesideGun(0) == 1 && plane.BesideGun(0, 1) == 2 && plane.BesideGun(0, 2) == -1, "what hangs under the wings");
    var fired = new List<int>();
    plane.Fired += (turret, _) => fired.Add(turret);
    plane.Operate(0, new GunInput(Vector3.Forward, Second: true, Other: 1).Rounded());
    plane.Operate(0, new GunInput(null, Second: true, Other: 0).Rounded());
    plane.Operate(0, new GunInput(null, Second: true, Other: 5).Rounded());
    Check(fired.SequenceEqual([2, 1]), $"fired {string.Join(", ", fired)}");
    Check(new GunInput(null, Other: 99).Rounded().Other == GunInput.MostOthers, "more than there can be");
  }

  private static Task Swaps() {
    var crew = new Crew([.. Garage.Truck.Build().Seats.Take(3)]);
    crew.TrySit(5, 0);
    crew.TrySit(-7, 1);
    var log = new List<(long, int, int)>();
    crew.Changed += (who, from, to) => log.Add((who, from, to));
    crew.Allow = (who, _, _) => who != -7;
    Check(!crew.TrySwap(5, 1) && crew[0] == 5 && crew[1] == -7 && log.Count == 0, "swapped with someone who may not");
    crew.Allow = null;
    Check(crew.TrySwap(5, 1) && crew[0] == -7 && crew[1] == 5, "did not swap");
    Check(log.SequenceEqual([(5L, 0, 1), (-7L, 1, 0)]), $"changes: {string.Join(", ", log)}");
    Check(crew.TrySwap(5, 2) && crew[2] == 5 && crew[1] == Crew.Nobody, "did not take a free one");
    Check(!crew.TrySwap(9, 0) && !crew.TrySwap(5, 2) && !crew.TrySwap(5, 3), "swapped without a seat, with oneself or with no seat");
    return Task.CompletedTask;
  }

  private static async Task Garbage() {
    var spec = Garage.Tank.Build();
    var shown = Spawn(World(), spec);
    shown.DisplayOnly = true;
    var pose = new VehiclePose(spec);
    var bytes = new byte[pose.ByteSize];
    await _tests.Ticks(5);
    long before = 0;
    for (var i = 0u; i < 1200; i++) {
      if (i == 200) { before = GC.GetAllocatedBytesForCurrentThread(); }
      shown.ReadPose(pose);
      pose.Write(bytes);
      shown.Timeline.Push(i, bytes);
      shown._PhysicsProcess(1d / 60d);
    }
    var each = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000f;
    Check(each < 1f, $"{each} bytes a tick");
  }
}

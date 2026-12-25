namespace Roadwheel.Demo;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

/// <summary>
/// The playground. <c>-- --view=yard --shot=res://artifacts/yard.png</c> takes a picture and quits.
/// </summary>
public partial class Demo : Node3D {
  private readonly List<(Vehicle Vehicle, RoadDriver Driver)> _traffic = [];
  private readonly List<Vehicle> _parked = [];
  private readonly List<Vehicle> _generated = [];
  private readonly List<Vehicle> _configured = [];
  private Landscape _land = null!;
  private Rider _rider = null!;
  private Label _status = null!, _help = null!, _cross = null!;
  private ulong _seed = 1;
  private string _message = "";

  public override void _Ready() {
    AddSky();
    AddChild(_land = new Landscape());
    BuildYard();
    for (var i = 0; i < Garage.All.Count; i++) {
      _parked.Add(Park(Garage.All[i], new Vector3(-22f + (i * 8.5f), 0.4f, -6f), 0f));
    }
    Generate();
    LoadConfigs();
    foreach (var (blueprint, at, cruise) in new[] { (Garage.Van, 40f, 17f), (Garage.Truck, 330f, 14f), (Garage.Buggy, 620f, 22f), (Garage.Tank, 900f, 11f), (Garage.Carrier, 1150f, 15f) }) {
      SendAlong(blueprint, at, cruise);
    }
    _rider = new Rider { Position = new Vector3(-6f, 0.1f, 8f) };
    AddChild(_rider);
    AddHud();

    var args = OS.GetCmdlineUserArgs();
    var shot = args.FirstOrDefault(a => a.StartsWith("--shot="));
    if (shot is not null) {
      var view = args.FirstOrDefault(a => a.StartsWith("--view="))?["--view=".Length..] ?? "yard";
      TakeShot(view, shot["--shot=".Length..]);
    }
    else if (DisplayServer.GetName() != "headless") {
      Input.MouseMode = Input.MouseModeEnum.Captured;
    }
  }

  private void AddSky() {
    var sky = new ProceduralSkyMaterial {
      SkyTopColor = new Color(0.25f, 0.43f, 0.68f), SkyHorizonColor = new Color(0.72f, 0.78f, 0.82f),
      GroundHorizonColor = new Color(0.72f, 0.78f, 0.82f), GroundBottomColor = new Color(0.6f, 0.66f, 0.68f),
    };
    AddChild(new WorldEnvironment {
      Environment = new Godot.Environment {
        BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky },
        TonemapMode = Godot.Environment.ToneMapper.Agx, TonemapExposure = 1.25f, SsaoEnabled = true, SsaoRadius = 1.5f,
        FogEnabled = true, FogDensity = 0.0009f, FogLightColor = new Color(0.72f, 0.78f, 0.82f), FogSkyAffect = 0f,
      },
    });
    AddChild(new DirectionalLight3D {
      RotationDegrees = new Vector3(-38f, -52f, 0f), LightEnergy = 1.5f, LightColor = new Color(1f, 0.95f, 0.86f),
      ShadowEnabled = true, DirectionalShadowMaxDistance = 160f,
    });
  }

  private Vehicle Park(Blueprint blueprint, Vector3 at, float yaw) {
    var vehicle = Vehicle.Create(blueprint.Build());
    vehicle.Transform = new Transform3D(new Basis(Vector3.Up, yaw), at);
    vehicle.Fired += (turret, muzzle) => {
      var caliber = vehicle.Spec.Turrets[turret].BarrelRadius;
      AddChild(Shell.Create(muzzle, vehicle, caliber));
    };
    AddChild(vehicle);
    return vehicle;
  }

  private void SendAlong(Blueprint blueprint, float at, float cruise) {
    var path = _land.Circuit.Path;
    var place = path.Sample(at);
    var vehicle = Park(blueprint, Vector3.Zero, 0f);
    vehicle.Place(new Transform3D(Basis.LookingAt(place.Ahead, Vector3.Up), place.Position + (place.Right * 1.7f) + (Vector3.Up * 0.5f)));
    // The AI takes the driver's seat, so a player cannot.
    vehicle.Crew.TrySit(-1 - _traffic.Count, 0);
    _traffic.Add((vehicle, new RoadDriver(path) { Cruise = cruise, Lane = 1.7f }));
  }

  /// <summary>A row of vehicles nobody has seen before.</summary>
  private void Generate() {
    foreach (var old in _generated.Where(v => v != _rider?.Vehicle)) {
      _parked.Remove(old);
      old.QueueFree();
    }
    _generated.RemoveAll(v => v != _rider?.Vehicle);
    for (var i = 0; i < 6; i++) {
      var style = (BodyStyle)i;
      var vehicle = Park(Garage.Random(_seed * 100UL + (ulong)i, style), new Vector3(-22f + (i * 8.5f), 0.5f, 24f), MathF.PI);
      _generated.Add(vehicle);
      _parked.Add(vehicle);
    }
    _seed++;
  }

  /// <summary>One vehicle for each file in demo/vehicles. L reads them again, to try a change at once.</summary>
  private void LoadConfigs() {
    foreach (var old in _configured.Where(v => v != _rider?.Vehicle)) {
      // Out of the world at once, or the new ones would be parked inside the old ones.
      RemoveChild(old);
      old.QueueFree();
    }
    _configured.RemoveAll(v => v != _rider?.Vehicle);
    var winged = 0;
    var (row, rotors) = (0, 0);
    var files = DirAccess.GetFilesAt("res://demo/vehicles").Where(f => f.EndsWith(".json")).Order().ToArray();
    _message = "";
    for (var i = 0; i < files.Length; i++) {
      try {
        var blueprint = VehicleConfig.Load($"res://demo/vehicles/{files[i]}");
        var place = blueprint.Style == BodyStyle.Plane
          ? Landscape.Strip + new Vector3(0f, 0.3f, winged++ * -40f)
          : blueprint.Style == BodyStyle.Helicopter ? new Vector3(14f + (rotors++ * 22f), 0.5f, -48f) : new Vector3(-22f + (row++ * 6.5f), 0.5f, -26f);
        // Somebody sits in the old one.
        if (_configured.Exists(v => v == _rider?.Vehicle && v.GlobalPosition.DistanceTo(place) < 5f)) { continue; }
        _configured.Add(Park(blueprint, place, 0f));
      }
      catch (FormatException e) {
        _message += e.Message + "\n";
        GD.PushWarning(e.Message);
      }
    }
  }

  private void BuildYard() {
    // Things to drive over, east of the vehicles.
    Block(new Vector3(42f, 0f, 0f), new Vector3(4f, 0.28f, 14f), new Color(0.6f, 0.6f, 0.57f));
    for (var i = 0; i < 9; i++) {
      Block(new Vector3(33f, 0f, -8f + (i * 1.6f)), new Vector3(5f, 0.22f, 0.5f), new Color(0.55f, 0.42f, 0.2f));
    }
    var ramp = Block(new Vector3(-38f, 0.7f, -4f), new Vector3(6f, 0.4f, 12f), new Color(0.5f, 0.5f, 0.52f));
    ramp.Rotation = new Vector3(0.22f, 0f, 0f);
    foreach (var (surface, z, color) in new[] { (Surface.Ice, 36f, new Color(0.7f, 0.82f, 0.9f)), (Surface.Mud, 45f, new Color(0.22f, 0.16f, 0.1f)) }) {
      surface.ApplyTo(Block(new Vector3(28f, 0f, z), new Vector3(24f, 0.06f, 7f), color));
    }
    for (var i = 0; i < 10; i++) {
      var size = i < 4 ? 1.1f : i < 7 ? 1f : 0.9f;
      var crate = new RigidBody3D { Mass = 90f, Position = new Vector3(-38f + ((i % 4) * 1.3f), 0.6f + (i / 4 * 1.15f), 18f) };
      var kit = new MeshKit();
      kit.Box(Vector3.Zero, Vector3.One * size, new Color(0.55f, 0.4f, 0.22f));
      crate.AddChild(new MeshInstance3D { Mesh = kit.Build(0.9f) });
      crate.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * size } });
      AddChild(crate);
    }
  }

  private StaticBody3D Block(Vector3 at, Vector3 size, Color color) {
    var block = new StaticBody3D { Position = at };
    var kit = new MeshKit();
    kit.Box(Vector3.Zero, size, color);
    block.AddChild(new MeshInstance3D { Mesh = kit.Build(0.85f) });
    block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
    AddChild(block);
    return block;
  }

  private void AddHud() {
    var layer = new CanvasLayer();
    AddChild(layer);
    _status = Text(Control.LayoutPreset.BottomLeft, 22);
    _help = Text(Control.LayoutPreset.TopLeft, 17);
    _cross = Text(Control.LayoutPreset.Center, 30);
    _cross.Text = "+";
    _cross.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
    layer.AddChild(_cross);
    layer.AddChild(_status);
    layer.AddChild(_help);

    static Label Text(Control.LayoutPreset corner, int size) {
      var label = new Label();
      label.AddThemeFontSizeOverride("font_size", size);
      label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.7f));
      label.AddThemeConstantOverride("outline_size", 6);
      label.SetAnchorsAndOffsetsPreset(corner, Control.LayoutPresetMode.Minsize, 24);
      label.GrowVertical = corner == Control.LayoutPreset.BottomLeft ? Control.GrowDirection.Begin : Control.GrowDirection.End;
      return label;
    }
  }

  public override void _PhysicsProcess(double delta) {
    foreach (var (vehicle, driver) in _traffic) {
      vehicle.Input = driver.Drive(vehicle);
    }
  }

  public override void _Process(double delta) {
    _cross.Visible = _rider.Vehicle is { } armed && armed.Spec.Seats[_rider.Seat].Aims;
    if (_rider.Vehicle is not { } vehicle) {
      _status.Text = _rider.Nearest() is { } near ? $"E: get into the {near.Spec.Name}" : "";
      _help.Text = "WASD walk, Shift run, Space jump, N new vehicles in the back row, L reload demo/vehicles, P to the runway and back, Esc mouse\n" + _message;
      return;
    }
    var sim = vehicle.Sim;
    var gear = vehicle.Spec.Gearbox.NameOf(sim.Drive.Gear);
    var how = vehicle.Spec.Wings is not null ? $"{vehicle.GlobalPosition.Y:0} m   {vehicle.Velocity.Y:+0;-0;0} m/s   lever {sim.Drive.Throttle * 100f:0} %" + (sim.WheelsOut ? "   wheels out" : "")
      : vehicle.Spec.Rotor is null ? $"gear {gear}   {sim.EngineRpm:0} rpm" : $"{MathF.Max(0f, sim.Height):0} m up   {vehicle.Velocity.Y:+0;-0;0} m/s   rotor {sim.RotorShare * 100f:0} %   auto-hover {(_rider.AutoHover ? "on" : "off")}";
    var text = new StringBuilder($"{vehicle.Spec.Name}\n{MathF.Abs(vehicle.Speed) * 3.6f:0} km/h   {how}\n");
    for (var i = 0; i < Math.Min(9, vehicle.Spec.Seats.Count); i++) {
      text.Append(i == _rider.Seat ? $"[{i + 1} {vehicle.Spec.Seats[i].Name}]  " : $"{i + 1} {vehicle.Spec.Seats[i].Name}  ");
    }
    _status.Text = text.ToString();
    _help.Text = vehicle.Spec.Wings is not null && _rider.Seat == 0
      ? "W and S pitch, A and D roll, Q and E turn, Space and Ctrl throttle, Ctrl at zero brakes, G wheels, hold Alt to fly to where you look\nTo take off: Space, then S at 220 km/h. V view, E get out on the ground"
      : vehicle.Spec.Seats[_rider.Seat].Aims
      ? "Mouse aim, left button fire, F next seat, 1-9 seat, V view, E get out"
      : vehicle.Spec.Rotor is not null && _rider.Seat == 0 ? "W and S pitch, A and D roll, Q and E turn, Space up, Ctrl down, H auto-hover, F next seat, 1-9 seat, V view, E get out on the ground"
      : "WASD drive, Space handbrake, F next seat, 1-9 seat, V view, B lights, R put back on its wheels, E get out";
  }

  public override void _UnhandledKeyInput(InputEvent @event) {
    if (@event is not InputEventKey { Pressed: true, Echo: false } key) { return; }
    if (key.PhysicalKeycode == Key.N) { Generate(); }
    if (key.PhysicalKeycode == Key.L) { LoadConfigs(); }
    if (key.PhysicalKeycode == Key.B && _rider is { Seat: 0, Vehicle: { } driven }) { driven.Lights = !driven.Lights; }
    if (key.PhysicalKeycode == Key.P && _rider.Vehicle is null) {
      _rider.GlobalPosition = _rider.GlobalPosition.X > 300f ? new Vector3(-6f, 0.1f, 8f) : Landscape.Strip + new Vector3(-4f, 0.2f, -3f);
    }
    if (key.PhysicalKeycode == Key.Escape) {
      Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }
  }

  /// <summary>Another one beside it that only follows its poses, late and without every fifth.</summary>
  private async void AddShown(Vehicle vehicle, Vector3 beside) {
    var shown = Vehicle.Create(vehicle.Spec);
    AddChild(shown);
    shown.DisplayOnly = true;
    var pose = new VehiclePose(vehicle.Spec);
    for (var tick = 0u; IsInstanceValid(shown); tick++) {
      vehicle.ReadPose(pose);
      pose.Position += beside;
      if (tick % 5 != 0) { shown.Timeline.Push(tick, pose); }
      await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
  }

  private static string Option(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name))?[name.Length..] ?? "";

  private async void TakeShot(string view, string file) {
    var camera = new Camera3D { Fov = 50f, Far = 3000f, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
    AddChild(camera);
    _help.Visible = view is "gunner" or "driver";
    var tank = _parked[5];
    var ticks = 150;
    Action? look = null;
    switch (view) {
      case "yard": look = () => Aim(new Vector3(-27f, 4.6f, -21f), new Vector3(-7f, 0.9f, -6f)); break;
      case "generated": look = () => Aim(new Vector3(-27f, 4.6f, 39f), new Vector3(-7f, 0.9f, 24f)); break;
      case "configs": LoadConfigs(); look = () => Aim(new Vector3(-13f, 5f, -47f), new Vector3(-5.5f, 0.6f, -26f)); break;
      case "model":
        // One file from any side: --model=lav-25 --from=-6,2,-7, in the space of the vehicle.
        var model = Park(VehicleConfig.Load($"res://demo/vehicles/{Option("--model=")}.json"), new Vector3(60f, 0.3f, 0f), 0f);
        var from = Option("--from=").Split(',').Select(n => n.ToFloat()).ToArray();
        // --beside=m1a1 for another one to its right, to compare them, or --beside=a-10,18 for so many meters away.
        if (Option("--beside=").Split(',') is [{ Length: > 0 } other, .. var away]) {
          Park(VehicleConfig.Load($"res://demo/vehicles/{other}.json"), new Vector3(60f + (away.Length > 0 ? away[0].ToFloat() : 5f), 0.3f, 0f), 0f);
        }
        // One direction for each turret: --aim=1,0,0/0,0,-1
        var aims = Option("--aim=").Split('/', System.StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < aims.Length && i < model.Aims.Length; i++) {
          if (aims[i].Split(',') is { Length: 3 } aim) { model.Aims[i] = new Vector3(aim[0].ToFloat(), aim[1].ToFloat(), aim[2].ToFloat()); }
        }
        // --broken=0.6 for wear, "wreck" or "off", then e.g. ,track0 ,wheel2 ,engine; --ticks=90 for how long ago.
        if (Option("--broken=") is { Length: > 0 } broken) {
          for (var i = 0; i < 90; i++) { await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
          var damage = VehicleDamage.None;
          foreach (var word in broken.Split(',')) {
            damage = word switch {
              "wreck" => damage.Wrecked(model.Spec),
              "off" => damage.Wrecked(model.Spec, turretsOff: true),
              "engine" => damage.With(VehiclePart.Engine),
              _ when word.StartsWith("track") => damage.With(VehiclePart.Track, word[5..].ToInt()),
              _ when word.StartsWith("wheel") => damage.With(VehiclePart.Wheel, word[5..].ToInt()),
              _ => damage with { Wear = word.ToFloat() },
            };
          }
          model.Break(damage);
        }
        if (Option("--ticks=") is { Length: > 0 } wait) { ticks = wait.ToInt(); }
        // --stick=1,0,-1 for one with wings that stands there: roll, pull, turn; its brakes are out.
        if (Option("--stick=").Split(',') is { Length: 3 } stick) {
          model.Crew.TrySit(-52, 0);
          model.Input = new VehicleInput(-1f, stick[2].ToFloat(), Climb: stick[1].ToFloat(), Side: stick[0].ToFloat());
        }
        // --fly=20 for how many meters up it goes first.
        if (Option("--fly=") is { Length: > 0 } fly) {
          model.Crew.TrySit(-52, 0);
          if (model.Spec.Wings is not null) {
            model.Place(new Transform3D(Basis.Identity, Landscape.Strip + (Vector3.Up * fly.ToFloat())));
            model.LinearVelocity = Vector3.Forward * 130f;
            model.Sim.Drive.Throttle = 1f;
            model.Input = new VehicleInput(1f, 0f, Climb: 0.35f, Side: Option("--side=") is { Length: > 0 } lean ? lean.ToFloat() : 0f);
            look = () => Follow(model, new Vector3(from[0], from[1], from[2]));
            break;
          }
          model.Input = new VehicleInput(0f, 0f, Climb: 1f);
          while (model.GlobalPosition.Y < fly.ToFloat()) { await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
          model.Input = new VehicleInput(Option("--ahead=") is { Length: > 0 } ahead ? ahead.ToFloat() : 1f, 0f, Side: Option("--side=") is { Length: > 0 } side ? side.ToFloat() : 0f);
          if (Option("--ground=") == "dirt") { model.SurfaceAt = _ => Surface.Dirt; }
        }
        look = () => Follow(model, new Vector3(from[0], from[1], from[2]));
        break;
      case "half-track":
        var half = _configured.First(v => v.Spec.Name == "Half-track");
        half.Place(new Transform3D(Basis.Identity, new Vector3(33f, 0.3f, 13f)));
        half.Input = new VehicleInput(0.5f, 0f);
        ticks = 190;
        look = () => Follow(half, new Vector3(-6f, 1.7f, -4.5f));
        break;
      case "dust":
        var carrier = _parked[4];
        carrier.Crew.TrySit(-50, 0);
        carrier.Place(new Transform3D(new Basis(Vector3.Up, 0.6f), new Vector3(20f, 0.4f, 60f)));
        carrier.SurfaceAt = _ => Surface.Dirt;
        carrier.Input = new VehicleInput(1f, 0f);
        ticks = 260;
        look = () => Follow(carrier, new Vector3(-9f, 3.2f, 15f));
        break;
      case "exhaust":
        tank.Crew.TrySit(-51, 0);
        tank.Input = new VehicleInput(1f, 0f);
        ticks = 55;
        look = () => Follow(tank, new Vector3(-6f, 3f, 11f));
        break;
      case "burning":
        tank.Model!.Effects!.Damage = 1f;
        tank.Model.Effects.Fire = 1f;
        _parked[3].Model!.Effects!.Damage = 0.4f;
        ticks = 300;
        look = () => Aim(tank.Position + new Vector3(-9f, 4f, 13f), tank.Position + new Vector3(-2f, 2.4f, 0f));
        break;
      case "shot":
        look = () => Aim(tank.Position + new Vector3(-9f, 3f, -9f), tank.Position + new Vector3(0f, 1.6f, -4f));
        break;
      case "road":
        ticks = 420;
        look = () => Follow(_traffic[2].Vehicle, new Vector3(-3.6f, 1.9f, -7.5f));
        break;
      case "traffic":
        ticks = 300;
        look = () => Follow(_traffic[1].Vehicle, new Vector3(-6f, 2.4f, -10f));
        break;
      case "tank":
        // Over the washboard, so that the road wheels move.
        tank.Place(new Transform3D(new Basis(Vector3.Up, 0f), new Vector3(33f, 0.3f, 13f)));
        tank.Aims[0] = new Vector3(-0.7f, 0.12f, -0.7f);
        tank.Input = new VehicleInput(0.55f, 0f);
        ticks = 215;
        look = () => Follow(tank, new Vector3(-6.5f, 1.5f, -5f));
        break;
      case "shown":
        tank.Place(new Transform3D(new Basis(Vector3.Up, 0f), new Vector3(33f, 0.3f, 13f)));
        tank.Aims[0] = new Vector3(-0.7f, 0.12f, -0.7f);
        tank.Input = new VehicleInput(0.55f, 0f);
        AddShown(tank, new Vector3(-5f, 0f, 0f));
        ticks = 215;
        look = () => Follow(tank, new Vector3(-12f, 3f, -6f));
        break;
      case "gunner":
      case "driver":
        _rider.Enter(tank, view == "gunner" ? 1 : 0);
        _rider.Look(view == "gunner" ? 0.5f : 0f, 0f);
        ticks = 240;
        break;
      default: GD.PushError($"No view {view}"); break;
    }
    for (var i = 0; i < ticks; i++) {
      await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
      if (look is not null) { camera.Current = true; look(); }
      if (view == "shot" && i == ticks - 8) { tank.Fire(0); }
    }
    foreach (var _ in new int[3]) { await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
    var image = GetViewport().GetTexture().GetImage();
    DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(file.GetBaseDir()));
    GD.Print($"{file}: {image.SavePng(file)}");
    GetTree().Quit();

    void Aim(Vector3 from, Vector3 to) => camera.LookAtFromPosition(from, to);

    void Follow(Vehicle vehicle, Vector3 offset) {
      var frame = vehicle.GetGlobalTransformInterpolated();
      camera.LookAtFromPosition(frame * offset, frame * new Vector3(0f, vehicle.Spec.Size.Y * 0.45f, 0f));
    }
  }
}

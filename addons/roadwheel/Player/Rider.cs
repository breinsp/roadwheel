#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// A player on foot who can get into any <see cref="Vehicle"/>: walks, drives, changes seats, aims
/// and fires, with a camera for all of it. For a quick start and as an example; it decides
/// everything locally. In a networked game send its wishes to the server and call
/// <see cref="Crew"/> and <see cref="Vehicle.Input"/> there.
/// </summary>
public partial class Rider : CharacterBody3D {
  private static readonly StringName _forward = "roadwheel_forward";
  private static readonly StringName _back = "roadwheel_back";
  private static readonly StringName _left = "roadwheel_left";
  private static readonly StringName _right = "roadwheel_right";
  private static readonly StringName _jump = "roadwheel_jump";
  private static readonly StringName _run = "roadwheel_run";
  private static readonly StringName _use = "roadwheel_use";
  private static readonly StringName _down = "roadwheel_down";
  private static readonly StringName _turnLeft = "roadwheel_turn_left";
  private static readonly StringName _hover = "roadwheel_auto_hover";
  private static readonly StringName _point = "roadwheel_point";
  private static readonly StringName _seat = "roadwheel_next_seat";
  private static readonly StringName _view = "roadwheel_view";
  private static readonly StringName _fire = "roadwheel_fire";
  private static readonly StringName _second = "roadwheel_fire_second";
  private static readonly StringName _third = "roadwheel_fire_third";
  private static readonly StringName _righten = "roadwheel_righten", _gear = "roadwheel_gear";

  private const float EyeHeight = 1.65f;

  private CollisionShape3D _shape = null!;
  private MeshInstance3D _figure = null!;
  private float _yaw, _pitch;
  private bool _inside;

  /// <summary>Who this is in a <see cref="Crew"/>.</summary>
  public long Id { get; set; } = 1;
  public float WalkSpeed { get; set; } = 4.5f;
  public float RunSpeed { get; set; } = 7.5f;
  /// <summary>How far one can reach a vehicle, m from its hull.</summary>
  public float Reach { get; set; } = 2.2f;
  public float MouseSensitivity { get; set; } = 0.0025f;
  /// <summary>False for a figure that nobody controls.</summary>
  public bool Active { get; set; } = true;

  public Camera3D Camera { get; private set; } = null!;
  public Vehicle? Vehicle { get; private set; }
  public int Seat => Vehicle?.Crew.SeatOf(Id) ?? -1;
  /// <summary>The camera is at the seat, not behind the vehicle.</summary>
  public bool FromInside => _inside;
  /// <summary>A helicopter comes level, stops and holds its height by itself. Without, it stays as it leans.</summary>
  public bool AutoHover { get; set; }
  /// <summary>Where this pilot has put the lever for the wheels of what has wings.</summary>
  public WheelLever Wheels { get; set; }

  public override void _Ready() {
    AddActions();
    FloorSnapLength = 0.3f;
    _shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }, Position = Vector3.Up * 0.9f };
    AddChild(_shape);
    var kit = new MeshKit();
    var cloth = new Color(0.27f, 0.32f, 0.42f);
    kit.Part(new PartSpec(new Vector3(0f, 1.15f, 0f), new Vector3(0.46f, 0.62f, 0.26f), cloth) { Top = new Vector2(1.1f, 1f) });
    kit.Box(new Vector3(0f, 1.63f, 0f), new Vector3(0.22f, 0.26f, 0.24f), new Color(0.75f, 0.57f, 0.45f));
    kit.Box(new Vector3(-0.13f, 0.42f, 0f), new Vector3(0.18f, 0.84f, 0.2f), cloth.Darkened(0.4f));
    kit.Box(new Vector3(0.13f, 0.42f, 0f), new Vector3(0.18f, 0.84f, 0.2f), cloth.Darkened(0.4f));
    _figure = new MeshInstance3D { Mesh = kit.Build(0.9f) };
    AddChild(_figure);
    Camera = new Camera3D { TopLevel = true, Fov = 72f, Near = 0.08f, Far = 4000f, Current = Active, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
    AddChild(Camera);
    _yaw = Rotation.Y;
  }

  /// <summary>Adds the default keys, unless the project has actions of these names already.</summary>
  private static void AddActions() {
    Add(_forward, Key.W, JoyButton.Invalid, JoyAxis.TriggerRight, 1f);
    Add(_back, Key.S, JoyButton.Invalid, JoyAxis.TriggerLeft, 1f);
    Add(_left, Key.A, JoyButton.Invalid, JoyAxis.LeftX, -1f);
    Add(_right, Key.D, JoyButton.Invalid, JoyAxis.LeftX, 1f);
    Add(_jump, Key.Space, JoyButton.A);
    Add(_run, Key.Shift, JoyButton.LeftStick);
    Add(_use, Key.E, JoyButton.X);
    Add(_down, Key.Ctrl, JoyButton.B);
    Add(_turnLeft, Key.Q, JoyButton.Invalid);
    Add(_hover, Key.H, JoyButton.DpadDown);
    Add(_point, Key.Alt, JoyButton.LeftShoulder);
    Add(_seat, Key.F, JoyButton.Y);
    Add(_view, Key.V, JoyButton.RightStick);
    Add(_righten, Key.R, JoyButton.DpadUp);
    Add(_gear, Key.G, JoyButton.DpadLeft);
    if (!InputMap.HasAction(_third)) {
      InputMap.AddAction(_third);
      InputMap.ActionAddEvent(_third, new InputEventMouseButton { ButtonIndex = MouseButton.Middle });
    }
    if (!InputMap.HasAction(_second)) {
      InputMap.AddAction(_second);
      InputMap.ActionAddEvent(_second, new InputEventMouseButton { ButtonIndex = MouseButton.Right });
      InputMap.ActionAddEvent(_second, new InputEventJoypadButton { ButtonIndex = JoyButton.LeftShoulder });
    }
    if (!InputMap.HasAction(_fire)) {
      InputMap.AddAction(_fire);
      InputMap.ActionAddEvent(_fire, new InputEventMouseButton { ButtonIndex = MouseButton.Left });
      InputMap.ActionAddEvent(_fire, new InputEventJoypadButton { ButtonIndex = JoyButton.RightShoulder });
    }

    static void Add(StringName name, Key key, JoyButton button, JoyAxis axis = JoyAxis.Invalid, float way = 0f) {
      if (InputMap.HasAction(name)) { return; }
      InputMap.AddAction(name, 0.15f);
      InputMap.ActionAddEvent(name, new InputEventKey { PhysicalKeycode = key });
      if (button != JoyButton.Invalid) { InputMap.ActionAddEvent(name, new InputEventJoypadButton { ButtonIndex = button }); }
      if (axis != JoyAxis.Invalid) { InputMap.ActionAddEvent(name, new InputEventJoypadMotion { Axis = axis, AxisValue = way }); }
    }
  }

  public override void _UnhandledInput(InputEvent @event) {
    if (!Active) { return; }
    if (@event is InputEventMouseMotion motion && Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Captured) {
      Look(-motion.Relative.X * MouseSensitivity, -motion.Relative.Y * MouseSensitivity);
    }
    else if (@event.IsActionPressed(_use) && !Flies) { Use(); }
    else if (Vehicle is null) { return; }
    else if (@event.IsActionPressed(_hover)) { AutoHover = !AutoHover; }
    else if (@event.IsActionPressed(_gear) && !Vehicle.Sim.Stands()) { Wheels = Vehicle.Sim.WheelsOut ? WheelLever.In : WheelLever.Out; }
    else if (@event.IsActionPressed(_seat)) { NextSeat(); }
    else if (@event.IsActionPressed(_view)) { _inside = !_inside; }
    else if (@event.IsActionPressed(_righten)) { Vehicle.Righten(); }
    else if (@event is InputEventKey { Pressed: true, Echo: false } key
      && key.PhysicalKeycode >= Key.Key1 && key.PhysicalKeycode <= Key.Key9) {
      TakeSeat((int)(key.PhysicalKeycode - Key.Key1));
    }
  }

  /// <summary>Turns the view, radians.</summary>
  public void Look(float yaw, float pitch) {
    _yaw = Mathf.Wrap(_yaw + yaw, -MathF.PI, MathF.PI);
    _pitch = Math.Clamp(_pitch + pitch, -1.4f, 1.4f);
  }

  /// <summary>Gets out, or into the nearest vehicle within reach.</summary>
  public bool Use() => Vehicle is null ? Nearest() is { } vehicle && Enter(vehicle) : Leave();

  /// <summary>The nearest vehicle within reach with a free seat.</summary>
  public Vehicle? Nearest() {
    using var query = new PhysicsShapeQueryParameters3D {
      Shape = new SphereShape3D { Radius = Reach }, Transform = new Transform3D(Basis.Identity, GlobalPosition + (Vector3.Up * 0.9f)),
      Exclude = [GetRid()],
    };
    Vehicle? best = null;
    var least = float.MaxValue;
    foreach (var hit in GetWorld3D().DirectSpaceState.IntersectShape(query, 64)) {
      if (hit["collider"].AsGodotObject() is not Vehicle vehicle || vehicle.Crew.FirstFree() < 0) { continue; }
      var distance = vehicle.GlobalPosition.DistanceSquaredTo(GlobalPosition);
      if (distance < least) { (least, best) = (distance, vehicle); }
    }
    return best;
  }

  /// <summary>Gets into a seat, or into the first free one.</summary>
  public bool Enter(Vehicle vehicle, int seat = -1) {
    if (Vehicle is not null || !(seat < 0 ? vehicle.Crew.TryEnter(Id) : vehicle.Crew.TrySit(Id, seat))) { return false; }
    Vehicle = vehicle;
    Wheels = WheelLever.Itself;
    _shape.Disabled = true;
    _figure.Visible = false;
    Velocity = Vector3.Zero;
    LookAhead();
    _inside = SeatSpec is { Role: SeatRole.Gunner or SeatRole.Commander };
    return true;
  }

  public bool TakeSeat(int seat) => Vehicle is not null && Vehicle.Crew.TrySit(Id, seat) && Settle();

  public bool NextSeat() => Vehicle is not null && Vehicle.Crew.TryNext(Id) && Settle();

  private bool Settle() {
    LookAhead();
    _inside = SeatSpec is { Role: SeatRole.Gunner or SeatRole.Commander };
    return true;
  }

  private SeatSpec? SeatSpec => Seat >= 0 ? Vehicle!.Spec.Seats[Seat] : null;

  private void LookAhead() {
    var ahead = SeatSpec is { Turret: >= 0 } seat ? -Vehicle!.MuzzleTransform(seat.Turret).Basis.Z : Vehicle!.Forward;
    _yaw = MathF.Atan2(-ahead.X, -ahead.Z);
    _pitch = _inside || Vehicle!.Spec.Wings is not null ? 0f : -0.12f;
  }

  /// <summary>Gets out beside the door, or wherever there is room. False if there is none.</summary>
  public bool Leave() {
    if (Vehicle is not { } vehicle || SeatSpec is not { } seat) { return false; }
    var size = vehicle.Spec.Size;
    Vector3[] places = [
      seat.Door, seat.Door with { X = -seat.Door.X },
      new Vector3(0f, 0.3f, (size.Z / 2f) + 1f), new Vector3(0f, 0.3f, (-size.Z / 2f) - 1f), new Vector3(0f, size.Y + 0.3f, 0f),
    ];
    foreach (var place in places) {
      if (!Free(vehicle, vehicle.GlobalTransform * place, out var stand)) { continue; }
      if (!vehicle.Crew.Leave(Id)) { return false; }
      Vehicle = null;
      _shape.Disabled = false;
      _figure.Visible = true;
      _inside = false;
      GlobalPosition = stand;
      Velocity = vehicle.Velocity;
      ResetPhysicsInterpolation();
      return true;
    }
    return false;
  }

  private bool Free(Vehicle vehicle, Vector3 place, out Vector3 stand) {
    var space = GetWorld3D().DirectSpaceState;
    stand = place;
    // Not through a wall, and down to the ground.
    var middle = vehicle.GlobalTransform * vehicle.Spec.CenterOfMass;
    using var wall = PhysicsRayQueryParameters3D.Create(middle, place + (Vector3.Up * 0.9f), exclude: [GetRid(), vehicle.GetRid()]);
    if (space.IntersectRay(wall).Count > 0) { return false; }
    using var down = PhysicsRayQueryParameters3D.Create(place + (Vector3.Up * 1.2f), place + (Vector3.Down * 1.5f), exclude: [GetRid()]);
    var ground = space.IntersectRay(down);
    if (ground.Count > 0) { stand = ground["position"].AsVector3() + (Vector3.Up * 0.05f); }
    using var room = new PhysicsShapeQueryParameters3D {
      Shape = new CapsuleShape3D { Radius = 0.33f, Height = 1.5f }, Transform = new Transform3D(Basis.Identity, stand + (Vector3.Up * 1.1f)), Exclude = [GetRid()],
    };
    return space.IntersectShape(room, 1).Count == 0;
  }

  public override void _PhysicsProcess(double delta) {
    if (Vehicle is { } vehicle) {
      if (!IsInstanceValid(vehicle)) {
        Vehicle = null;
        _shape.Disabled = false;
        _figure.Visible = true;
        return;
      }
      GlobalPosition = vehicle.GlobalPosition;
      if (Active) { Operate(vehicle); }
      return;
    }

    var dt = (float)delta;
    var velocity = Velocity;
    velocity.Y = IsOnFloor() ? 0f : velocity.Y + (GetGravity().Y * dt);
    var wish = Vector3.Zero;
    if (Active) {
      var stick = Godot.Input.GetVector(_left, _right, _forward, _back);
      wish = new Basis(Vector3.Up, _yaw) * new Vector3(stick.X, 0f, stick.Y) * (Godot.Input.IsActionPressed(_run) ? RunSpeed : WalkSpeed);
      if (IsOnFloor() && Godot.Input.IsActionJustPressed(_jump)) { velocity.Y = 4.5f; }
      Rotation = new Vector3(0f, _yaw, 0f);
    }
    var grip = IsOnFloor() ? 40f : 6f;
    velocity.X = Mathf.MoveToward(velocity.X, wish.X, grip * dt);
    velocity.Z = Mathf.MoveToward(velocity.Z, wish.Z, grip * dt);
    Velocity = velocity;
    MoveAndSlide();
  }

  /// <summary>In the air, with the stick in hand: some keys then mean something else.</summary>
  private bool Flies => Vehicle is { Spec.Flies: true } vehicle && SeatSpec is { Role: SeatRole.Driver } && vehicle.Sim.Height > 1f;

  /// <summary>
  /// W and S pitch, A and D roll, Q and E turn. Space and Ctrl are up and down for a rotor, and the lever of an engine
  /// for wings, which also fly to where the view points as long as Alt is held.
  /// </summary>
  private void Fly(Vehicle vehicle) {
    var pitch = Godot.Input.GetActionStrength(_forward) - Godot.Input.GetActionStrength(_back);
    var side = Godot.Input.GetActionStrength(_right) - Godot.Input.GetActionStrength(_left);
    var turn = (Flies ? Godot.Input.GetActionStrength(_use) : 0f) - Godot.Input.GetActionStrength(_turnLeft);
    var lift = Godot.Input.GetActionStrength(_jump) - Godot.Input.GetActionStrength(_down);
    if (vehicle.Spec.Wings is null) { vehicle.Input = new VehicleInput(pitch, turn, Climb: lift, Side: side, Free: !AutoHover); }
    else if (Flies && Godot.Input.IsActionPressed(_point)) {
      vehicle.Input = vehicle.Toward(new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, _pitch) * Vector3.Forward, lift);
    }
    else { vehicle.Input = new VehicleInput(lift, turn, Climb: -pitch, Side: side, Free: true); }
    vehicle.Input = vehicle.Input with { Wheels = Wheels };
  }

  private void Operate(Vehicle vehicle) {
    if (SeatSpec is not { } seat) { return; }
    if (seat.Role == SeatRole.Driver && vehicle.Spec.Flies) { Fly(vehicle); }
    else if (seat.Role == SeatRole.Driver) {
      vehicle.Input = new VehicleInput(
        Godot.Input.GetActionStrength(_forward) - Godot.Input.GetActionStrength(_back),
        Godot.Input.GetActionStrength(_right) - Godot.Input.GetActionStrength(_left),
        0f, Godot.Input.IsActionPressed(_jump));
    }
    if (!seat.Aims) { return; }
    // Aim where the middle of the view hits, not in parallel to it.
    var eye = Camera.GlobalPosition;
    var ahead = -Camera.GlobalBasis.Z;
    using var query = PhysicsRayQueryParameters3D.Create(eye + (ahead * 2f), eye + (ahead * 2000f), exclude: [vehicle.GetRid(), GetRid()]);
    var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
    var target = hit.Count > 0 ? hit["position"].AsVector3() : eye + (ahead * 2000f);
    var third = Godot.Input.IsActionPressed(_third);
    vehicle.Operate(seat.Turret, new GunInput(
      target - vehicle.GunTransform(seat.Turret).Origin, Godot.Input.IsActionPressed(_fire), third || Godot.Input.IsActionPressed(_second), third ? 1 : 0));
  }

  public override void _Process(double delta) {
    if (!Active) { return; }
    var dt = (float)delta;
    var stick = new Vector2(Godot.Input.GetJoyAxis(0, JoyAxis.RightX), Godot.Input.GetJoyAxis(0, JoyAxis.RightY));
    if (stick.Length() > 0.15f) { Look(-stick.X * 2.6f * dt, -stick.Y * 1.8f * dt); }

    var view = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, _pitch);
    if (Vehicle is not { } vehicle || !IsInstanceValid(vehicle)) {
      Camera.GlobalTransform = new Transform3D(view, GetGlobalTransformInterpolated().Origin + (Vector3.Up * EyeHeight));
      _figure.Visible = false;
      return;
    }
    var seat = SeatSpec!;
    if (_inside) {
      Camera.GlobalTransform = new Transform3D(view, vehicle.SeatTransform(Seat).Origin);
      return;
    }
    // Swings back behind the vehicle by itself while driving.
    if (seat.Role == SeatRole.Driver && !Godot.Input.IsActionPressed(_point) && MathF.Abs(vehicle.Speed) > 3f && Godot.Input.GetLastMouseVelocity().LengthSquared() < 1f) {
      var ahead = vehicle.Velocity * MathF.Sign(vehicle.Speed);
      var behind = MathF.Atan2(-ahead.X, -ahead.Z);
      _yaw = Mathf.LerpAngle(_yaw, behind, 1f - MathF.Exp(-1.6f * dt));
    }
    var size = vehicle.Spec.Size;
    var focus = vehicle.GetGlobalTransformInterpolated().Origin + (Vector3.Up * (size.Y + 0.5f));
    var back = focus + (view.Z * (size.Z + 2.5f));
    using var query = PhysicsRayQueryParameters3D.Create(focus, back, exclude: [vehicle.GetRid(), GetRid()]);
    var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
    if (hit.Count > 0) { back = hit["position"].AsVector3() + (hit["normal"].AsVector3() * 0.25f); }
    Camera.GlobalTransform = new Transform3D(view, back);
  }

  public override void _ExitTree() => Vehicle?.Crew.Remove(Id);
}

#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// Exhaust, what the wheels throw up, tire smoke and the smoke of guns, all as solid, flat-shaded
/// puffs in one mesh a vehicle: one draw call, and nothing at all while there is none. Works for vehicles that are only
/// shown as well.
/// </summary>
public partial class VehicleEffects : Node3D {
  private const int Most = 200;
  private const int Floats = 20;
  private const float DustPerSecond = 30f;
  /// <summary>Until the flames of a wreck are out, s. It smokes for longer.</summary>
  private const float BurnsFor = 90f;

  /// <summary>Which way smoke and dust drift, m/s. The same for all vehicles.</summary>
  public static Vector3 Wind { get; set; } = new(0.6f, 0f, 0.3f);

  /// <summary>Beyond this distance from the camera a vehicle makes no new puffs, m.</summary>
  public static float SeenFrom { get; set; } = 350f;

  private static ShaderMaterial? _material;
  private static ArrayMesh? _ball;

  private struct Puff {
    public Vector3 At, Velocity;
    // It changes from one color to the other over its life.
    public Color Color, Later;
    public float Age, Life, From, To, Rise, Drag, Glow, Roll, Turn, Seed;
    // Glows, but is no flame.
    public bool Round;
  }

  private readonly Puff[] _puffs = new Puff[Most];
  private readonly float[] _buffer = new float[Most * Floats];
  private readonly Random _random = new(5);
  private Vehicle _vehicle = null!;
  private MultiMesh _mesh = null!;
  private float _exhaust, _dust, _wash, _smoke, _fire, _load, _big = 1f;
  private Vector3 _engine;
  private (Surface Surface, Vector3 Point, float Height)? _below;
  private float _looked;

  /// <summary>Puffs in the air now.</summary>
  public int Count { get; private set; }

  private float _damage, _flames;

  /// <summary>
  /// Smoke from the engine: 0 is none, 1 a thick black column. <see cref="Vehicle.Break"/> sets it and
  /// <see cref="Fire"/>; a wreck burns down by itself.
  /// </summary>
  public float Damage {
    get => _damage;
    set {
      _damage = value;
      if (value > 0f && !IsProcessing()) { SetProcess(true); }
    }
  }

  /// <summary>Flames from the engine, 0 to 1.</summary>
  public float Fire {
    get => _flames;
    set {
      _flames = value;
      if (value > 0f && !IsProcessing()) { SetProcess(true); }
    }
  }

  public static VehicleEffects Create(Vehicle vehicle) {
    var spec = vehicle.Spec;
    var effects = new VehicleEffects {
      Name = "Effects", TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
      _vehicle = vehicle,
      _big = Math.Clamp(MathF.Pow(spec.Mass / 10000f, 0.25f), 0.55f, 1.5f),
      _engine = spec.EngineAt,
      _mesh = new MultiMesh {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
        Mesh = _ball ??= Ball(), InstanceCount = Most, VisibleInstanceCount = 0,
      },
    };
    _material ??= new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
    effects.AddChild(new MultiMeshInstance3D {
      Name = "Puffs", Multimesh = effects._mesh, MaterialOverride = _material, Visible = false,
      CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -60f, Vector3.One * 120f),
    });
    return effects;
  }

  public override void _EnterTree() => _vehicle.Fired += OnFired;

  public override void _ExitTree() => _vehicle.Fired -= OnFired;

  public override void _Process(double delta) {
    // Parked, as most are: nothing smokes, and nothing is left of what did.
    if (Count == 0 && Damage <= 0f && Fire <= 0f && _vehicle.IsSettled && !_vehicle.Damage.Wreck && _vehicle.Sim.Drive.RotorSpeed <= 0.02f && !_vehicle.EngineRuns) {
      _load = 0f;
      // Whatever makes smoke again switches this on again.
      if (_vehicle.DisplayOnly) { SetProcess(false); }
      return;
    }
    if (GetViewport().GetCamera3D() is not { } camera) { return; }
    var dt = MathF.Min(0.1f, (float)delta);
    var at = _vehicle.GetGlobalTransformInterpolated();
    if (_vehicle.IsVisibleInTree() && camera.GlobalPosition.DistanceSquaredTo(at.Origin) < SeenFrom * SeenFrom) {
      Exhaust(at, dt);
      Dust(at, dt);
      Wash(dt);
      Burn(at, dt);
    }
    var drawn = GetChild<MultiMeshInstance3D>(0);
    if (Count == 0) {
      if (drawn.Visible) { drawn.Visible = false; }
      return;
    }
    Move(dt);
    GlobalPosition = at.Origin;
    Draw(at.Origin);
    drawn.Visible = Count > 0;
  }

  private void Exhaust(in Transform3D at, float dt) {
    var spec = _vehicle.Spec;
    // The turbines of what flies burn clean.
    if (spec.Exhausts.Count == 0 || !_vehicle.EngineRuns || spec.Flies) {
      _load = 0f;
      return;
    }
    var before = _load;
    _load = Mathf.Lerp(_load, _vehicle.Sim.Load, 1f - MathF.Exp(-dt * 7f));
    // A heavy diesel smokes most just when the pedal goes down.
    var kick = Math.Clamp((_load - before) / MathF.Max(dt, 1e-3f) * 0.35f, 0f, 1f);
    var dirt = Math.Clamp(((_load * 0.45f) + kick) * _big, 0f, 1f);
    var speed = _vehicle.Velocity;
    _exhaust += dt * (6f + (24f * MathF.Max(_load, kick)));
    for (; _exhaust >= 1f; _exhaust -= 1f) {
      var (place, way, radius) = spec.Exhausts[_random.Next(spec.Exhausts.Count)];
      var gray = Mathf.Lerp(0.62f, 0.2f, dirt) * (0.9f + (0.2f * Next()));
      Add(new Puff {
        At = (at * place) - (speed * (dt * Next())),
        Velocity = (speed * 0.55f) + (at.Basis * way * (1.5f + (4f * _load))) + (Scatter() * 0.2f),
        Color = Gray(gray), Later = Gray(Mathf.Lerp(gray, 0.7f, 0.5f)),
        Life = Mathf.Lerp(0.6f, 1.6f, dirt) * (0.8f + (0.4f * Next())),
        From = radius * 0.7f, To = radius * Mathf.Lerp(1.5f, 3.2f, dirt) * (0.6f + (0.8f * Next())), Rise = 1.1f, Drag = 2.2f,
      });
    }
  }

  private void Dust(in Transform3D at, float dt) {
    var (sim, wheels) = (_vehicle.Sim, _vehicle.Spec.Wheels);
    var speed = _vehicle.Velocity;
    // Whoever turns on the spot throws up as much as whoever drives.
    var fastest = speed.Length();
    foreach (var belt in sim.TrackSpeeds) { fastest = MathF.Max(fastest, MathF.Abs(belt) * _vehicle.Spec.Tracks[0].SprocketRadius); }
    if (!_vehicle.Spec.IsTracked) {
      for (var i = 0; i < wheels.Count; i++) { fastest = MathF.Max(fastest, MathF.Abs(sim.Wheels[i].Speed) * wheels[i].Radius * 0.7f); }
    }
    if (fastest < 1.5f) { return; }

    _dust += dt * DustPerSecond * MathF.Min(1f, fastest / 14f);
    for (; _dust >= 1f; _dust -= 1f) {
      var index = _random.Next(wheels.Count);
      if (_vehicle.GroundUnder(index) is not { } ground) { continue; }
      var wheel = wheels[index];
      var forward = -at.Basis.Z;
      var turning = wheel.Track >= 0 ? sim.TrackSpeeds[wheel.Track] * _vehicle.Spec.Tracks[wheel.Track].SprocketRadius : sim.Wheels[index].Speed * wheel.Radius;
      var along = speed.Dot(forward);
      var slip = MathF.Max(MathF.Abs(turning - along), MathF.Abs(speed.Dot(at.Basis.X)));
      var spray = ground.Surface.Spray;
      var pace = MathF.Max(MathF.Abs(turning), MathF.Abs(along));
      if (spray.Amount <= 0f) {
        // Rubber on a hard road.
        if (wheel.Track >= 0 || slip < 4.5f) { continue; }
        spray = new Spray(new Color(0.86f, 0.86f, 0.88f), MathF.Min(1f, slip / 14f), 0f);
      }
      else if (Next() > spray.Amount) { continue; }
      var strong = Math.Clamp((pace + (slip * 1.5f)) / 16f, 0f, 1f);
      // Drops are small and many, clouds of dust large and few.
      var size = wheel.Width * Mathf.Lerp(0.4f + (0.5f * strong), 0.2f, spray.Weight) * (0.55f + (0.9f * Next()));
      var puff = new Puff {
        At = ground.Point + (Scatter() * new Vector3(0.7f, 0.2f, 0.7f) * wheel.Width) + (Vector3.Up * (size * 0.3f)) - (speed * (dt * Next())),
        // Dust hangs, drops fly off the back of the wheel.
        Velocity = (speed * 0.25f) - (forward * (turning * Mathf.Lerp(0.05f, 0.25f, spray.Weight)))
          + (Vector3.Up * ((0.5f + strong) * Mathf.Lerp(0.8f, 3.2f, spray.Weight))) + (Scatter() * (0.4f + strong)),
        Color = spray.Color * (0.92f + (0.16f * Next())), Later = spray.Color.Lightened(0.22f * (1f - spray.Weight)),
        Life = Mathf.Lerp(1.9f, 0.7f, spray.Weight) * (0.5f + (0.5f * strong)) * (0.7f + (0.6f * Next())),
        From = size * 0.5f, To = size * Mathf.Lerp(2f, 1f, spray.Weight),
        Rise = Mathf.Lerp(0.15f, -7f, spray.Weight), Drag = Mathf.Lerp(1.6f, 0.5f, spray.Weight),
      };
      Add(puff);
      // A cloud is a large ball with smaller ones at its sides; drops fly alone.
      for (var i = 0; i < 2 && spray.Weight < 0.5f; i++) {
        var small = 0.45f + (0.3f * Next());
        Add(puff with {
          At = puff.At + (Scatter() * new Vector3(1f, 0.4f, 1f) * size), Velocity = puff.Velocity + (Scatter() * (size * 0.9f)),
          From = puff.From * small, To = puff.To * small, Life = puff.Life * (0.8f + (0.3f * Next())),
        });
      }
    }
  }

  /// <summary>What the air of a rotor throws up around it, close to the ground.</summary>
  private void Wash(float dt) {
    if (_vehicle.Spec.Rotor is not { } rotor || _vehicle.Sim.RotorShare < 0.5f) { return; }
    _looked -= dt;
    if (_looked <= 0f) { (_looked, _below) = (0.1f, _vehicle.GroundBelow()); }
    if (_below is not { } ground || ground.Surface.Spray is not { Amount: > 0f } spray) { return; }
    var reach = rotor.Radius * 2f;
    var near = Math.Clamp(1f - (ground.Height / reach), 0f, 1f);
    // Also while it stands and its blades push nothing, there is some wind under it.
    var strong = near * Math.Clamp(0.25f + _vehicle.Sim.Load, 0f, 1f) * MathF.Min(1f, spray.Amount);
    _wash += dt * 120f * strong;
    for (; _wash >= 1f; _wash -= 1f) {
      var (sin, cos) = MathF.SinCos(Next() * MathF.Tau);
      var way = new Vector3(cos, 0f, sin);
      var size = Mathf.Lerp(0.35f, 0.85f, Next()) * _big;
      Add(new Puff {
        At = ground.Point + (way * (rotor.Radius * (0.55f + (0.5f * Next())))) + (Vector3.Up * (size * 0.3f)),
        Velocity = (way * (9f * (0.4f + strong))) + (Vector3.Up * (0.4f + (1.4f * Next()))),
        Color = spray.Color * (0.92f + (0.16f * Next())), Later = spray.Color.Lightened(0.22f * (1f - spray.Weight)),
        Life = Mathf.Lerp(1.7f, 0.7f, spray.Weight) * (0.7f + (0.6f * Next())),
        From = size * 0.35f, To = size * Mathf.Lerp(1.5f, 0.5f, spray.Weight), Rise = Mathf.Lerp(0.5f, -4f, spray.Weight), Drag = 1.1f,
      });
    }
  }

  /// <summary>One great ball of fire and smoke, from the middle of the vehicle.</summary>
  public void Explode() {
    var at = _vehicle.GlobalTransform * _vehicle.Spec.CenterOfMass;
    for (var i = 0; i < 90; i++) {
      var way = (Scatter() * new Vector3(1f, 0.6f, 1f)) + (Vector3.Up * 0.5f);
      var hot = i < 45;
      Add(new Puff {
        At = at + (way * _big), Velocity = way * ((hot ? 9f : 6f) * (0.5f + Next())),
        Color = hot ? new Color(1f, 0.7f, 0.2f) : Gray(0.1f + (0.12f * Next())), Later = hot ? new Color(0.5f, 0.06f, 0.01f) : Gray(0.3f),
        Life = hot ? 0.35f + (0.5f * Next()) : 1.6f + (2f * Next()), Glow = hot ? 1.6f : 0f, Round = true,
        From = (hot ? 0.8f : 0.5f) * _big, To = (hot ? 1.1f : 1.7f) * _big * (0.6f + (0.7f * Next())), Rise = 1.6f, Drag = 2.6f,
      });
    }
  }

  private void Burn(in Transform3D at, float dt) {
    if (_vehicle.Damage.Wreck) {
      Fire = MathF.Max(0f, Fire - (dt / BurnsFor));
      Damage = MathF.Max(0.25f, Damage - (dt / (BurnsFor * 2f)));
    }
    if (Damage > 0f) {
      _smoke += dt * Mathf.Lerp(5f, 15f, Damage);
      for (; _smoke >= 1f; _smoke -= 1f) {
        var gray = Mathf.Lerp(0.55f, 0.16f, Damage) * (0.8f + (0.4f * Next()));
        Add(new Puff {
          At = (at * _engine) + (Scatter() * (0.45f * _big)), Velocity = (_vehicle.Velocity * 0.4f) + (Vector3.Up * 1.8f) + (Scatter() * 0.6f),
          Color = Gray(gray), Later = Gray(gray + 0.16f), Life = Mathf.Lerp(1.8f, 4.5f, Damage) * (0.7f + (0.6f * Next())),
          From = 0.2f * _big, To = Mathf.Lerp(0.5f, 1.05f, Damage) * _big * (0.5f + Next()), Rise = 1.6f, Drag = 0.7f,
        });
      }
    }
    if (Fire > 0f) {
      _fire += dt * 26f * Fire;
      for (; _fire >= 1f; _fire -= 1f) {
        Add(new Puff {
          At = (at * _engine) + (Scatter() * new Vector3(0.8f, 0.1f, 0.8f) * _big), Velocity = (_vehicle.Velocity * 0.5f) + (Vector3.Up * 1.6f) + (Scatter() * 0.4f),
          Color = new Color(1f, 0.5f, 0.05f), Later = new Color(0.75f, 0.08f, 0.01f), Life = 0.45f + (0.45f * Next()), Glow = 0.7f,
          From = 0.36f * _big, To = 0.22f * _big, Rise = 3.2f, Drag = 1f,
        });
      }
    }
  }

  private void OnFired(int turret, Transform3D muzzle) {
    SetProcess(true);
    if (!IsInsideTree() || GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceSquaredTo(muzzle.Origin) > SeenFrom * SeenFrom) { return; }
    var radius = _vehicle.Spec.Turrets[turret].BarrelRadius;
    var way = -muzzle.Basis.Z;
    var many = radius > 0.05f ? 26 : 3;
    for (var i = 0; i < many; i++) {
      var far = i / (float)many;
      Add(new Puff {
        At = muzzle.Origin + (way * (radius * 6f * far)),
        Velocity = (_vehicle.Velocity * 0.5f) + (way * (radius * 190f * far)) + (Scatter() * (radius * 22f)),
        Color = Gray(0.62f + (0.14f * Next())), Later = Gray(0.8f), Life = MathF.Min(2.6f, 0.4f + (radius * 16f)) * (0.6f + (0.6f * Next())),
        From = radius * 2f, To = radius * (2.5f + (4.5f * Next())), Rise = 0.5f, Drag = 4.5f,
      });
      if (i % 4 == 0) {
        Add(new Puff {
          At = muzzle.Origin + (way * (radius * (3f + (14f * far)))), Velocity = _vehicle.Velocity + (way * (radius * 60f)),
          Color = new Color(1f, 0.86f, 0.45f), Later = new Color(1f, 0.45f, 0.1f), Life = 0.05f + (0.04f * Next()), Glow = 3f, From = radius * 5f, To = radius * 3f,
        });
      }
    }
  }

  private void Add(in Puff puff) {
    // Full: what is oldest for its life goes.
    var place = Count;
    if (Count == Most) {
      place = 0;
      for (var i = 1; i < Most; i++) {
        if (_puffs[i].Age * _puffs[place].Life > _puffs[place].Age * _puffs[i].Life) { place = i; }
      }
    }
    else { Count++; }
    _puffs[place] = puff with { Color = puff.Color.SrgbToLinear(), Later = puff.Later.SrgbToLinear(), Roll = Next() * MathF.Tau, Turn = (Next() - 0.5f) * 1.2f, Seed = Next() };
  }

  private void Move(float dt) {
    for (var i = Count - 1; i >= 0; i--) {
      ref var puff = ref _puffs[i];
      puff.Age += dt;
      if (puff.Age >= puff.Life) {
        puff = _puffs[--Count];
        continue;
      }
      var slowed = 1f - MathF.Exp(-puff.Drag * dt);
      puff.Velocity += ((Wind - puff.Velocity) * slowed) + (Vector3.Up * (puff.Rise * dt));
      puff.At += puff.Velocity * dt;
      puff.Roll += puff.Turn * dt;
    }
  }

  private void Draw(Vector3 origin) {
    for (var i = 0; i < Count; i++) {
      ref var puff = ref _puffs[i];
      var age = puff.Age / puff.Life;
      // Quickly out, then it shrinks away: nothing is ever half there.
      var gone = Math.Clamp((age - 0.55f) / 0.45f, 0f, 1f);
      var size = Mathf.Lerp(puff.From, puff.To, 1f - ((1f - age) * (1f - age))) * (1f - (gone * gone));
      var at = puff.At - origin;
      var color = puff.Color.Lerp(puff.Later, age);
      var (sin, cos) = MathF.SinCos(puff.Roll);
      var row = _buffer.AsSpan(i * Floats, Floats);
      row.Clear();
      (row[0], row[2], row[5], row[8], row[10]) = (cos * size, sin * size, size, -sin * size, cos * size);
      (row[3], row[7], row[11]) = (at.X, at.Y, at.Z);
      (row[12], row[13], row[14], row[15]) = (color.R, color.G, color.B, 1f);
      (row[16], row[17], row[18]) = (puff.Glow, puff.Seed, puff.Round ? 1f : 0f);
    }
    RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
    _mesh.VisibleInstanceCount = Count;
  }

  private static Color Gray(float value) => new(value, value, value * 1.02f);

  private float Next() => _random.NextSingle();

  private Vector3 Scatter() => new((Next() * 2f) - 1f, (Next() * 2f) - 1f, (Next() * 2f) - 1f);

  /// <summary>An icosahedron with every face cut into four: 80 faces.</summary>
  private static ArrayMesh Ball() {
    var g = (1f + MathF.Sqrt(5f)) / 2f;
    Vector3[] p = [
      new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g),
      new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1),
    ];
    int[] faces = [
      0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
      3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    ];
    var kit = new MeshKit();
    for (var i = 0; i < faces.Length; i += 3) {
      var (a, b, c) = (p[faces[i]].Normalized(), p[faces[i + 1]].Normalized(), p[faces[i + 2]].Normalized());
      var (ab, bc, ca) = ((a + b).Normalized(), (b + c).Normalized(), (c + a).Normalized());
      kit.Triangle(a, ab, ca, Vector3.Zero, Colors.White);
      kit.Triangle(ab, b, bc, Vector3.Zero, Colors.White);
      kit.Triangle(ca, bc, c, Vector3.Zero, Colors.White);
      kit.Triangle(ab, bc, ca, Vector3.Zero, Colors.White);
    }
    return kit.Build(1f);
  }

  private const string ShaderCode = """
    shader_type spatial;
    render_mode specular_disabled;

    // A ball, not quite round, with flat faces. INSTANCE_CUSTOM: glow, seed, round.

    varying flat float glow;

    void vertex() {
      vec3 middle = MODEL_MATRIX[3].xyz;
      float size = length(MODEL_MATRIX[0].xyz);
      float seed = INSTANCE_CUSTOM.y * 40.0;
      // The same for all faces that share a corner, so that it stays closed.
      vec3 wave = sin(VERTEX * vec3(2.6, 2.3, 2.8) + seed * vec3(1.0, 1.7, 2.3));
      VERTEX *= 1.0 + 0.07 * (wave.x + wave.y + wave.z);
      if (INSTANCE_CUSTOM.x > 0.0 && INSTANCE_CUSTOM.z < 0.5) {
        // Flames are tall and end in a point.
        float up = clamp(VERTEX.y * 0.5 + 0.5, 0.0, 1.0);
        VERTEX = VERTEX * vec3(1.0 - 0.75 * up, 1.9, 1.0 - 0.75 * up);
      }
      // Out of the way of a camera that would end up inside.
      VERTEX *= smoothstep(size, size + 1.5, distance(middle, CAMERA_POSITION_WORLD));
      glow = INSTANCE_CUSTOM.x;
    }

    void fragment() {
      vec3 face = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
      NORMAL = dot(face, VERTEX) > 0.0 ? -face : face;
      ALBEDO = COLOR.rgb;
      EMISSION = COLOR.rgb * glow;
      // A flame is its own light.
      ALBEDO *= glow > 0.0 ? 0.25 : 1.0;
      ROUGHNESS = 1.0;
    }

    void light() {
      // Light goes into smoke and comes out all over: the faces differ only a little.
      DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * (0.72 + 0.28 * dot(NORMAL, LIGHT)) / PI;
    }
    """;
}

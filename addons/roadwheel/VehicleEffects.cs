#nullable enable
namespace Roadwheel;

using System;
using Godot;

/// <summary>
/// Exhaust, what the wheels throw up, tire smoke and the smoke of guns, all as puffs in one mesh a
/// vehicle: one draw call, and nothing at all while there is none. Works for vehicles that are only
/// shown as well. <see cref="Damage"/> and <see cref="Fire"/> are for you to set.
/// </summary>
public partial class VehicleEffects : Node3D {
  private const int Most = 240;
  private const int Floats = 20;
  private const float DustPerSecond = 60f;

  /// <summary>Which way smoke and dust drift, m/s. The same for all vehicles.</summary>
  public static Vector3 Wind { get; set; } = new(0.6f, 0f, 0.3f);

  /// <summary>Beyond this distance from the camera a vehicle makes no new puffs, m.</summary>
  public static float SeenFrom { get; set; } = 350f;

  private static ShaderMaterial? _material;
  private static QuadMesh? _quad;

  private struct Puff {
    public Vector3 At, Velocity;
    public Color Color;
    public float Age, Life, From, To, Rise, Drag, Glow, Roll, Turn, Seed;
  }

  private readonly Puff[] _puffs = new Puff[Most];
  private readonly float[] _buffer = new float[Most * Floats];
  private readonly float[] _depth = new float[Most];
  private readonly int[] _order = new int[Most];
  private readonly Random _random = new(5);
  private Vehicle _vehicle = null!;
  private MultiMesh _mesh = null!;
  private float _exhaust, _dust, _smoke, _fire, _load, _big = 1f;
  private Vector3 _engine;

  /// <summary>Puffs in the air now.</summary>
  public int Count { get; private set; }

  /// <summary>Smoke from the engine: 0 is none, 1 a thick black column.</summary>
  public float Damage { get; set; }

  /// <summary>Flames from the engine, 0 to 1.</summary>
  public float Fire { get; set; }

  /// <summary>Whether the engine runs, and smokes. By default while somebody is at the wheel.</summary>
  public Func<bool>? Running { get; set; }

  public static VehicleEffects Create(Vehicle vehicle) {
    var spec = vehicle.Spec;
    var effects = new VehicleEffects {
      Name = "Effects", TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
      _vehicle = vehicle,
      _big = Math.Clamp(MathF.Pow(spec.Mass / 10000f, 0.25f), 0.55f, 1.5f),
      _engine = spec.EngineAt,
      _mesh = new MultiMesh {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
        Mesh = _quad ??= new QuadMesh { Size = Vector2.One * 2f }, InstanceCount = Most, VisibleInstanceCount = 0,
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
    if (GetViewport().GetCamera3D() is not { } camera) { return; }
    var dt = MathF.Min(0.1f, (float)delta);
    var at = _vehicle.GetGlobalTransformInterpolated();
    if (_vehicle.IsVisibleInTree() && camera.GlobalPosition.DistanceSquaredTo(at.Origin) < SeenFrom * SeenFrom) {
      Exhaust(at, dt);
      Dust(at, dt);
      Burn(at, dt);
    }
    var drawn = GetChild<MultiMeshInstance3D>(0);
    if (Count == 0) {
      if (drawn.Visible) { drawn.Visible = false; }
      return;
    }
    Move(dt);
    GlobalPosition = at.Origin;
    Draw(at.Origin, -camera.GlobalBasis.Z);
    drawn.Visible = Count > 0;
  }

  private void Exhaust(in Transform3D at, float dt) {
    var spec = _vehicle.Spec;
    if (spec.Exhausts.Count == 0 || !(Running?.Invoke() ?? _vehicle.Crew.Driver != Crew.Nobody)) {
      _load = 0f;
      return;
    }
    var before = _load;
    _load = Mathf.Lerp(_load, _vehicle.Sim.Load, 1f - MathF.Exp(-dt * 7f));
    // A heavy diesel smokes most just when the pedal goes down.
    var kick = Math.Clamp((_load - before) / MathF.Max(dt, 1e-3f) * 0.35f, 0f, 1f);
    var dirt = Math.Clamp(((_load * 0.45f) + kick) * _big, 0f, 1f);
    var speed = _vehicle.Velocity;
    _exhaust += dt * (8f + (34f * MathF.Max(_load, kick)));
    for (; _exhaust >= 1f; _exhaust -= 1f) {
      var (place, way, radius) = spec.Exhausts[_random.Next(spec.Exhausts.Count)];
      var gray = Mathf.Lerp(0.42f, 0.16f, dirt) * (0.8f + (0.4f * Next()));
      Add(new Puff {
        At = (at * place) - (speed * (dt * Next())),
        Velocity = (speed * 0.55f) + (at.Basis * way * (1.5f + (4f * _load))) + (Scatter() * 0.25f),
        Color = new Color(gray, gray, gray * 1.03f, Mathf.Lerp(0.09f, 0.4f, dirt)),
        Life = Mathf.Lerp(0.7f, 1.9f, dirt) * (0.7f + (0.6f * Next())),
        From = radius * 1.3f, To = radius * Mathf.Lerp(5f, 11f, dirt), Rise = 0.9f, Drag = 2.2f,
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
        spray = new Spray(new Color(0.82f, 0.82f, 0.84f), MathF.Min(1f, slip / 14f), 0f);
      }
      else if (Next() > spray.Amount) { continue; }
      var strong = Math.Clamp((pace + (slip * 1.5f)) / 16f, 0f, 1f);
      var size = wheel.Width * (1f + strong);
      Add(new Puff {
        At = ground.Point + (Scatter() * (wheel.Width * 0.5f)) + (Vector3.Up * (size * 0.4f)) - (speed * (dt * Next())),
        // Dust hangs, drops fly off the back of the wheel.
        Velocity = (speed * 0.25f) - (forward * (turning * Mathf.Lerp(0.05f, 0.25f, spray.Weight)))
          + (Vector3.Up * ((0.4f + strong) * Mathf.Lerp(0.8f, 3.2f, spray.Weight))) + (Scatter() * (0.4f + strong)),
        Color = spray.Color with { A = spray.Color.A * Mathf.Lerp(0.18f, 0.6f, strong) * MathF.Min(1f, 0.5f + spray.Amount) },
        Life = Mathf.Lerp(2.6f, 0.8f, spray.Weight) * (0.5f + (0.5f * strong)) * (0.7f + (0.6f * Next())),
        From = size, To = size * Mathf.Lerp(6f, 2f, spray.Weight),
        Rise = Mathf.Lerp(0.15f, -7f, spray.Weight), Drag = Mathf.Lerp(1.6f, 0.5f, spray.Weight),
      });
    }
  }

  private void Burn(in Transform3D at, float dt) {
    if (Damage > 0f) {
      _smoke += dt * Mathf.Lerp(5f, 17f, Damage);
      for (; _smoke >= 1f; _smoke -= 1f) {
        var gray = Mathf.Lerp(0.45f, 0.13f, Damage) * (0.4f + (1.3f * Next()));
        Add(new Puff {
          At = (at * _engine) + (Scatter() * (0.3f * _big)), Velocity = (_vehicle.Velocity * 0.4f) + (Vector3.Up * 1.6f) + (Scatter() * 0.4f),
          Color = new Color(gray, gray, gray, Mathf.Lerp(0.3f, 0.5f, Damage)), Life = Mathf.Lerp(1.8f, 5f, Damage) * (0.7f + (0.6f * Next())),
          From = 0.35f * _big, To = Mathf.Lerp(1.3f, 3.6f, Damage) * _big, Rise = 1.5f, Drag = 0.7f,
        });
      }
    }
    if (Fire > 0f) {
      _fire += dt * 24f * Fire;
      for (; _fire >= 1f; _fire -= 1f) {
        Add(new Puff {
          At = (at * _engine) + (Scatter() * (0.65f * _big)), Velocity = (_vehicle.Velocity * 0.5f) + (Vector3.Up * 1.8f) + (Scatter() * 0.5f),
          Color = new Color(1f, 0.32f + (0.3f * Next()), 0.06f, 0.8f), Life = 0.35f + (0.45f * Next()), Glow = 3.5f,
          From = 0.5f * _big, To = 0.12f * _big, Rise = 3f, Drag = 1f,
        });
      }
    }
  }

  private void OnFired(int turret, Transform3D muzzle) {
    if (!IsInsideTree() || GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceSquaredTo(muzzle.Origin) > SeenFrom * SeenFrom) { return; }
    var radius = _vehicle.Spec.Turrets[turret].BarrelRadius;
    var way = -muzzle.Basis.Z;
    var many = radius > 0.05f ? 22 : 3;
    for (var i = 0; i < many; i++) {
      var far = i / (float)many;
      Add(new Puff {
        At = muzzle.Origin + (way * (radius * 6f * far)),
        Velocity = (_vehicle.Velocity * 0.5f) + (way * (radius * 190f * far)) + (Scatter() * (radius * 22f)),
        Color = new Color(0.72f, 0.69f, 0.63f, 0.5f), Life = MathF.Min(2.6f, 0.4f + (radius * 16f)) * (0.6f + (0.6f * Next())),
        From = radius * 3f, To = radius * 14f, Rise = 0.5f, Drag = 4.5f,
      });
      if (i % 4 == 0) {
        Add(new Puff {
          At = muzzle.Origin + (way * (radius * (3f + (14f * far)))), Velocity = _vehicle.Velocity + (way * (radius * 60f)),
          Color = new Color(1f, 0.72f, 0.32f, 0.9f), Life = 0.05f + (0.04f * Next()), Glow = 6f, From = radius * 7f, To = radius * 3f,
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
    _puffs[place] = puff with { Color = puff.Color.SrgbToLinear(), Roll = Next() * MathF.Tau, Turn = (Next() - 0.5f) * 1.2f, Seed = Next() };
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

  private void Draw(Vector3 origin, Vector3 ahead) {
    for (var i = 0; i < Count; i++) { (_order[i], _depth[i]) = (i, -ahead.Dot(_puffs[i].At - origin)); }
    // The far ones first.
    Array.Sort(_depth, _order, 0, Count);
    for (var i = 0; i < Count; i++) {
      ref var puff = ref _puffs[_order[i]];
      var age = puff.Age / puff.Life;
      var size = Mathf.Lerp(puff.From, puff.To, 1f - ((1f - age) * (1f - age)));
      var at = puff.At - origin;
      var color = puff.Color;
      var row = _buffer.AsSpan(i * Floats, Floats);
      row.Clear();
      (row[0], row[5], row[10]) = (size, size, size);
      (row[3], row[7], row[11]) = (at.X, at.Y, at.Z);
      (row[12], row[13], row[14]) = (color.R, color.G, color.B);
      row[15] = color.A * MathF.Min(1f, age * 12f) * (1f - (age * age));
      (row[16], row[17], row[18]) = (puff.Glow, puff.Roll, puff.Seed);
    }
    RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
    _mesh.VisibleInstanceCount = Count;
  }

  private float Next() => _random.NextSingle();

  private Vector3 Scatter() => new((Next() * 2f) - 1f, (Next() * 2f) - 1f, (Next() * 2f) - 1f);

  private const string ShaderCode = """
    shader_type spatial;
    render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert_wrap, specular_disabled, shadows_disabled;

    // A soft ball that always faces the camera, lit like a real one. INSTANCE_CUSTOM: glow, roll, seed.

    uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;

    varying vec2 at;
    varying flat vec2 about; // glow, seed

    void vertex() {
      float size = length(MODEL_MATRIX[0].xyz);
      float c = cos(INSTANCE_CUSTOM.y);
      float s = sin(INSTANCE_CUSTOM.y);
      at = VERTEX.xy;
      about = INSTANCE_CUSTOM.xz;
      VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0)).xyz + vec3(at * size, 0.0);
      at = mat2(vec2(c, s), vec2(-s, c)) * at;
      NORMAL = vec3(0.0, 0.0, 1.0);
      MODELVIEW_MATRIX = mat4(1.0);
    }

    void fragment() {
      float turn = atan(at.y, at.x);
      float edge = 1.0 + 0.10 * sin(turn * 3.0 + about.y * 6.3) + 0.07 * sin(turn * 5.0 + about.y * 17.0);
      float r = length(UV * 2.0 - 1.0) / (0.83 * edge);
      if (r >= 1.0) {
        discard;
      }
      vec2 side = (UV * 2.0 - 1.0) * vec2(1.0, -1.0);
      NORMAL = normalize(vec3(side, 0.35 + sqrt(1.0 - r * r)));

      // It fades out where it meets something, instead of being cut off.
      float z = texture(depth, SCREEN_UV).r;
      #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
      vec4 behind = INV_PROJECTION_MATRIX * vec4(vec3(SCREEN_UV, z) * 2.0 - 1.0, 1.0);
      #else
      vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, z, 1.0);
      #endif
      float gap = VERTEX.z - behind.z / behind.w;

      ALBEDO = COLOR.rgb;
      EMISSION = COLOR.rgb * about.x;
      ROUGHNESS = 1.0;
      ALPHA = COLOR.a * smoothstep(1.0, 0.25, r) * clamp(gap * 2.5, 0.0, 1.0) * clamp((-VERTEX.z - 0.4) * 0.7, 0.0, 1.0);
    }
    """;
}

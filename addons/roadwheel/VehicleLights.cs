#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;

/// <summary>What a part shines with while <see cref="Vehicle.Lights"/> are on.</summary>
public enum Lamp { None, Head, Tail }

/// <summary>
/// The lights of a vehicle: its lamps glow and can be seen from afar, and two beams light what is ahead. A lamp
/// that has come off gives no light, and neither does a wreck.
/// </summary>
public partial class VehicleLights : Node3D {
  private const float Reach = 75f;              // m
  private const float HalfAngle = 28f;          // degrees
  private const float Dips = 9f;                // degrees below straight ahead: they light the road and not the treetops
  private const float Parts = 5f;               // degrees to either side
  private const float Energy = 45f;
  private static readonly Color _white = new(1f, 0.95f, 0.84f);
  private static readonly Color _red = new(1f, 0.06f, 0.03f);

  // Vehicles with the same parts share these, one for each step of wear.
  private static readonly ConditionalWeakTable<IReadOnlyList<PartSpec>, Dictionary<int, Lit>> _lit = [];
  private static ShaderMaterial? _lampMaterial, _glareMaterial;
  private static float _visibility = 20000f;

  private readonly SpotLight3D[] _beams = new SpotLight3D[2];
  private readonly bool[] _has = new bool[2];
  private MeshInstance3D _lamps = null!;
  private bool _on, _throws = true;

  /// <summary>What still shines at a step of wear, and where the beam of each side begins; null without one.</summary>
  private sealed record Lit(ArrayMesh Mesh, Vector3?[] Beams);

  /// <summary>How far one can see through the air, m: the glare of a lamp fades with it.</summary>
  public static float Visibility {
    get => _visibility;
    set {
      _visibility = MathF.Max(1f, value);
      _glareMaterial?.SetShaderParameter("visibility", _visibility);
    }
  }

  /// <summary>
  /// Whether its beams light up what is ahead. They cost the graphics card something, so with many vehicles about,
  /// leave them to those near the camera. The lamps glow all the same.
  /// </summary>
  public bool Beams {
    get => _throws;
    set {
      if (value == _throws) { return; }
      _throws = value;
      Refresh();
    }
  }

  /// <summary>Whether its beams are lit right now.</summary>
  public bool Shines => _on && _throws && (_has[0] || _has[1]);

  internal static bool Has(VehicleSpec spec) => spec.Parts.Any(part => part.Lamp is not Lamp.None);

  internal static VehicleLights Create(VehicleSpec spec) {
    var lights = new VehicleLights { Name = "Lights" };
    lights.AddChild(lights._lamps = new MeshInstance3D {
      Name = "Lamps", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
      // From far away the glare is larger than the vehicle.
      ExtraCullMargin = 8f,
    });
    for (var side = 0; side < 2; side++) {
      lights.AddChild(lights._beams[side] = new SpotLight3D {
        Name = $"Beam{side}", LightColor = _white, LightEnergy = Energy, LightSpecular = 0.3f, SpotRange = Reach, SpotAngle = HalfAngle,
        SpotAttenuation = 0.8f, SpotAngleAttenuation = 0.4f, ShadowEnabled = false, RotationDegrees = new Vector3(-Dips, side == 0 ? Parts : -Parts, 0f), Visible = false,
      });
    }
    lights.Show(spec, 0, wreck: false, on: false);
    return lights;
  }

  internal void Show(VehicleSpec spec, int step, bool wreck, bool on) {
    _on = on && !wreck;
    if (!wreck) {
      var steps = _lit.GetOrCreateValue(spec.Parts);
      if (!steps.TryGetValue(step, out var lit)) { steps[step] = lit = WorkOut(spec.Parts, step); }
      _lamps.Mesh = lit.Mesh;
      for (var side = 0; side < 2; side++) {
        _has[side] = lit.Beams[side] is not null;
        _beams[side].Position = lit.Beams[side] ?? Vector3.Zero;
      }
    }
    Refresh();
  }

  private void Refresh() {
    Visible = _on;
    for (var side = 0; side < 2; side++) { _beams[side].Visible = _on && _throws && _has[side]; }
  }

  private static Lit WorkOut(IReadOnlyList<PartSpec> parts, int step) {
    var lamps = new MeshKit();
    var beams = new Vector3?[2];
    var glares = new List<(Vector3 At, Color Color, float Way, float Size)>();
    var (sums, counts) = (new Vector3[2], new int[2]);
    for (var i = 0; i < parts.Count; i++) {
      var part = parts[i];
      if (part.Lamp is Lamp.None || VehicleModel.IsGone(part, i, step)) { continue; }
      var ahead = part.Lamp is Lamp.Head;
      var color = ahead ? _white : _red;
      // A little larger than the lamp itself, so that it covers it.
      lamps.Part(part with { Size = (part.Size * 1.04f) + (Vector3.One * 0.008f), Color = color });
      glares.Add((part.Center, color, ahead ? -1f : 1f, ahead ? 1f : 0.45f));
      if (!ahead) { continue; }
      var side = part.Center.X < 0f ? 0 : 1;
      sums[side] += part.Center;
      counts[side]++;
    }
    for (var side = 0; side < 2; side++) {
      // In front of the glass, or the vehicle would light itself.
      if (counts[side] > 0) { beams[side] = (sums[side] / counts[side]) + (Vector3.Forward * 0.15f); }
    }
    var mesh = lamps.Build(0.2f);
    if (glares.Count > 0) {
      mesh.SurfaceSetMaterial(0, _lampMaterial ??= new ShaderMaterial { Shader = new Shader { Code = LampCode } });
      AddGlares(mesh, glares);
    }
    return new Lit(mesh, beams);
  }

  /// <summary>A square for each, all four corners in the middle: the shader pulls them apart.</summary>
  private static void AddGlares(ArrayMesh mesh, List<(Vector3 At, Color Color, float Way, float Size)> glares) {
    var count = glares.Count * 6;
    var (points, normals, colors, corners) = (new Vector3[count], new Vector3[count], new Color[count], new Vector2[count]);
    ReadOnlySpan<Vector2> square = [new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, -1f), new(1f, 1f), new(-1f, 1f)];
    for (var i = 0; i < count; i++) {
      var (at, color, way, size) = glares[i / 6];
      (points[i], normals[i], colors[i], corners[i]) = (at, new Vector3(0f, 0f, way), color with { A = size }, square[i % 6]);
    }
    using var arrays = new Godot.Collections.Array();
    arrays.Resize((int)Mesh.ArrayType.Max);
    arrays[(int)Mesh.ArrayType.Vertex] = points;
    arrays[(int)Mesh.ArrayType.Normal] = normals;
    arrays[(int)Mesh.ArrayType.Color] = colors;
    arrays[(int)Mesh.ArrayType.TexUV] = corners;
    mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    if (_glareMaterial is null) {
      _glareMaterial = new ShaderMaterial { Shader = new Shader { Code = GlareCode } };
      _glareMaterial.SetShaderParameter("visibility", _visibility);
    }
    mesh.SurfaceSetMaterial(1, _glareMaterial);
  }

  private const string LampCode = """
    shader_type spatial;
    render_mode unshaded, shadows_disabled;

    void fragment() {
      ALBEDO = COLOR.rgb * 4.0;
    }
    """;

  private const string GlareCode = """
    shader_type spatial;
    render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled, skip_vertex_transform;

    // The glare around a lamp, for whoever looks into it. It shrinks with distance only down to a few pixels, so
    // that the lights of a vehicle are seen long after its shape is lost. COLOR.a: how strong.

    uniform float visibility = 20000.0;
    varying float strength;

    void vertex() {
      vec3 at = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
      vec3 way = normalize(mat3(MODELVIEW_MATRIX) * NORMAL);
      float away = length(at);
      float into = max(dot(way, -at / away), 0.0);
      float pixel = 2.0 * away / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
      float size = max(0.42, pixel * 5.0) * mix(0.6, 1.0, COLOR.a);
      // Faint from close by, where it would only be in the way.
      strength = COLOR.a * (0.12 * smoothstep(0.0, 0.3, into) + pow(into, 6.0)) * mix(0.35, 1.0, smoothstep(3.0, 40.0, away));
      strength *= exp(-3.0 * away / visibility);
      at += vec3(UV * size, 0.0);
      // Out of the lamp, towards the camera.
      at *= 1.0 - min(0.5, 0.35 / away);
      VERTEX = at;
      NORMAL = vec3(0.0, 0.0, 1.0);
    }

    void fragment() {
      float r = length(UV);
      float glow = max(1.0 - r, 0.0);
      ALBEDO = COLOR.rgb * strength * (glow * glow * 0.9 + smoothstep(0.35, 0.0, r) * 2.5);
    }
    """;
}

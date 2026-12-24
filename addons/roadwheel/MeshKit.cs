#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>Collects flat-shaded, vertex-colored faces into one mesh.</summary>
public sealed class MeshKit {
  private readonly List<Vector3> _points = [];
  private readonly List<Vector3> _normals = [];
  private readonly List<Color> _colors = [];

  public bool IsEmpty => _points.Count == 0;

  /// <summary>For one that is kept for later: no more memory than it needs.</summary>
  internal void Trim() {
    _points.TrimExcess();
    _normals.TrimExcess();
    _colors.TrimExcess();
  }

  public static StandardMaterial3D Material(float roughness, float metallic = 0f) => new() {
    VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = roughness, Metallic = metallic,
  };

  /// <summary>Glass: as see-through as its color says.</summary>
  private static StandardMaterial3D Clear(float roughness) {
    var glass = Material(roughness);
    glass.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
    return glass;
  }

  /// <summary>A triangle that faces away from <paramref name="inside"/>.</summary>
  public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Color color) {
    var normal = (b - a).Cross(c - a);
    if (normal.LengthSquared() < 1e-12f) { return; }
    normal = normal.Normalized();
    if (normal.Dot(((a + b + c) / 3f) - inside) < 0f) {
      normal = -normal;
      (b, c) = (c, b);
    }
    // Godot's front faces go clockwise.
    _points.Add(a); _points.Add(c); _points.Add(b);
    for (var i = 0; i < 3; i++) {
      _normals.Add(normal);
      _colors.Add(color);
    }
  }

  public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Color color) {
    Triangle(a, b, c, inside, color);
    Triangle(a, c, d, inside, color);
  }

  /// <summary>The corners of a part: those of its bottom, then those of its top, both going round.</summary>
  public static Vector3[] Corners(PartSpec part) {
    var corners = part.Round < 3 && part.Outline is null ? BoxCorners(part) : PrismCorners(part);
    if (part.Turn != Vector3.Zero) {
      var turn = Basis.FromEuler(part.Turn * (MathF.PI / 180f));
      for (var i = 0; i < corners.Length; i++) { corners[i] = part.Center + (turn * (corners[i] - part.Center)); }
    }
    return corners;
  }

  private static Vector3[] PrismCorners(PartSpec part) {
    var count = part.Outline?.Count ?? part.Round;
    var corners = new Vector3[count * 2];
    for (var i = 0; i < count; i++) {
      var (sin, cos) = MathF.SinCos(MathF.Tau * (i + 0.5f) / count);
      var at = part.Outline?[i] ?? new Vector2(cos * part.Size.X, sin * part.Size.Z) / 2f;
      corners[i] = part.Center + new Vector3(at.X, part.Size.Y / -2f, at.Y);
      corners[count + i] = part.Center + new Vector3(at.X * part.Top.X, part.Size.Y / 2f, (at.Y * part.Top.Y) + part.Lean);
    }
    return corners;
  }

  private static Vector3[] BoxCorners(PartSpec part) {
    var half = part.Size / 2f;
    var x = half.X * part.Top.X;
    var z = half.Z * part.Top.Y;
    var c = part.Center;
    return [
      c + new Vector3(-half.X, -half.Y, -half.Z), c + new Vector3(half.X, -half.Y, -half.Z),
      c + new Vector3(half.X, -half.Y, half.Z), c + new Vector3(-half.X, -half.Y, half.Z),
      c + new Vector3(-x, half.Y, part.Lean - z), c + new Vector3(x, half.Y, part.Lean - z),
      c + new Vector3(x, half.Y, part.Lean + z), c + new Vector3(-x, half.Y, part.Lean + z),
    ];
  }

  public void Part(PartSpec part) => Prism(Corners(part), part.Color);

  public void Box(Vector3 center, Vector3 size, Color color) => Part(new PartSpec(center, size, color));

  /// <summary>A convex body between two ends with as many corners each: first all of one, then all of the other.</summary>
  public void Prism(Vector3[] p, Color color) {
    var inside = Vector3.Zero;
    foreach (var point in p) {
      inside += point / p.Length;
    }
    var n = p.Length / 2;
    for (var i = 1; i + 1 < n; i++) {
      Triangle(p[0], p[i], p[i + 1], inside, color);
      Triangle(p[n], p[n + i], p[n + i + 1], inside, color);
    }
    for (var i = 0; i < n; i++) {
      var j = (i + 1) % n;
      Quad(p[i], p[j], p[n + j], p[n + i], inside, color);
    }
  }

  /// <summary>Turns a profile of (x, radius) points around the x axis.</summary>
  public void Lathe(ReadOnlySpan<Vector2> profile, int sides, Color color) {
    for (var i = 0; i + 1 < profile.Length; i++) {
      var (p, q) = (profile[i], profile[i + 1]);
      // The side the profile bulges to is out: walked with x rising, that is away from the axis.
      for (var s = 0; s < sides; s++) {
        var (a, b) = (Ring(s, sides), Ring(s + 1, sides));
        var middle = (a + b) / 2f;
        var along = new Vector2(q.X - p.X, q.Y - p.Y).Normalized();
        var outward = new Vector3(-along.Y, 0f, 0f) + (middle * along.X);
        var face = new[] {
          (a * p.Y) + (Vector3.Right * p.X), (b * p.Y) + (Vector3.Right * p.X),
          (b * q.Y) + (Vector3.Right * q.X), (a * q.Y) + (Vector3.Right * q.X),
        };
        var center = (face[0] + face[1] + face[2] + face[3]) / 4f;
        Quad(face[0], face[1], face[2], face[3], center - outward, color);
      }
    }
  }

  private static Vector3 Ring(int step, int sides) {
    var angle = MathF.Tau * step / sides;
    return new Vector3(0f, MathF.Cos(angle), MathF.Sin(angle));
  }

  /// <summary>Size of a wheel without its tire, relative to one with it.</summary>
  internal const float BareRadius = 0.72f;

  /// <summary>A rim with what is left of its tire.</summary>
  public static ArrayMesh BareWheel(float radius, float width, Color? rims = null, bool burnt = false, int sides = 14) {
    var kit = new MeshKit();
    var rubber = new Color(0.07f, 0.07f, 0.07f);
    var metal = (rims ?? new Color(0.46f, 0.46f, 0.44f)).Darkened(burnt ? 0.6f : 0.2f);
    var (w, rim) = (width / 2f, radius * BareRadius);
    kit.Lathe([new(-w * 0.75f, 0f), new(-w * 0.8f, rim), new(-w * 0.6f, rim), new(-w * 0.5f, rim * 0.86f), new(w * 0.5f, rim * 0.86f), new(w * 0.6f, rim), new(w * 0.8f, rim)], sides, metal.Darkened(0.3f));
    kit.Lathe([new(w * 0.8f, rim), new(w * 0.45f, rim * 0.75f), new(w * 0.55f, rim * 0.3f), new(w * 0.7f, 0f)], sides, metal);
    if (!burnt) {
      for (var i = 0; i < 5; i++) {
        var turn = new Basis(Vector3.Right, MathF.Tau * ((i / 5f) + (0.06f * (i % 3))));
        kit.Turned(turn, new Vector3(w * (i % 2 == 0 ? 0.25f : -0.2f), radius * 0.72f, 0f), new Vector3(w * (0.8f + (0.2f * (i % 3))), radius * 0.1f, radius * 0.42f), rubber);
      }
    }
    else { kit.Weather(1f, true); }
    return kit.Build(0.9f);
  }

  /// <summary>Dents it and blackens it with soot, or burns it all over. The same for the same places every time.</summary>
  internal void Weather(float wear, bool burnt) {
    if (wear <= 0f && !burnt) { return; }
    var (points, colors) = (_points.ToArray(), _colors.ToArray());
    _points.Clear();
    _normals.Clear();
    _colors.Clear();
    for (var i = 0; i < points.Length; i += 3) { Split(points[i], points[i + 1], points[i + 2], colors[i]); }

    // Large faces need corners inside, for spots and dents. Both sides of an edge halve it alike.
    void Split(Vector3 a, Vector3 b, Vector3 c, Color color) {
      var (ab, bc, ca) = (a.DistanceSquaredTo(b), b.DistanceSquaredTo(c), c.DistanceSquaredTo(a));
      if (MathF.Max(ab, MathF.Max(bc, ca)) > 0.45f * 0.45f) {
        if (ab >= bc && ab >= ca) { Split(a, (a + b) / 2f, c, color); Split((a + b) / 2f, b, c, color); }
        else if (bc >= ca) { Split(a, b, (b + c) / 2f, color); Split(a, (b + c) / 2f, c, color); }
        else { Split(a, b, (c + a) / 2f, color); Split((c + a) / 2f, b, c, color); }
        return;
      }
      var middle = (a + b + c) / 3f;
      (a, b, c) = (Dented(a), Dented(b), Dented(c));
      var normal = (c - a).Cross(b - a);
      if (normal.LengthSquared() < 1e-14f) { return; }
      var worn = Worn(middle, color);
      foreach (var point in new[] { a, b, c }) {
        _points.Add(point);
        _normals.Add(normal.Normalized());
        _colors.Add(worn);
      }
    }

    Vector3 Dented(Vector3 p) => p + (new Vector3(Noise(p, 3.1f), Noise(p + (Vector3.One * 7f), 2.7f), Noise(p - (Vector3.One * 5f), 3.3f)) * (burnt ? 0.055f : 0.035f * wear));

    Color Worn(Vector3 p, Color color) {
      var (large, small) = (Noise(p, 1.7f), Noise(p, 5.3f));
      if (burnt) {
        var rust = Math.Clamp((large * 0.9f) + (small * 0.5f), 0f, 1f);
        var ash = Math.Clamp((Noise(p + (Vector3.One * 4.4f), 2.3f) * 1.6f) - 0.85f, 0f, 1f);
        return color.Lerp(new Color(0.075f, 0.07f, 0.065f), 0.9f).Lerp(new Color(0.27f, 0.15f, 0.09f), rust * 0.8f).Lerp(new Color(0.36f, 0.34f, 0.32f), ash);
      }
      var soot = Math.Clamp((((large + (small * 0.6f)) * 0.8f) - 0.75f + (wear * 1.25f)) * 1.6f, 0f, 1f);
      return color.Lerp(new Color(0.06f, 0.058f, 0.055f), soot * 0.85f);
    }

    static float Noise(Vector3 p, float f) =>
      ((MathF.Sin((p.X * f) + (p.Y * f * 0.7f) + 1.3f) * MathF.Sin((p.Z * f) + 0.4f)) + MathF.Sin((p.Y * f * 1.3f) - (p.Z * f * 0.6f) + (p.X * f * 0.5f))) / 1.6f;
  }

  /// <summary>Tire, rim and tread. The outside of the wheel is at +x.</summary>
  public static ArrayMesh Wheel(float radius, float width, bool tread, Color? rims = null, int sides = 18) {
    var kit = new MeshKit();
    var rubber = new Color(0.09f, 0.09f, 0.095f);
    var metal = rims ?? new Color(0.46f, 0.46f, 0.44f);
    var w = width / 2f;
    var rim = radius * 0.6f;
    var body = tread ? radius * 0.955f : radius;
    kit.Lathe([new(-w * 0.8f, rim), new(-w, body * 0.86f), new(-w * 0.8f, body), new(w * 0.8f, body), new(w, body * 0.86f), new(w * 0.8f, rim)], sides, rubber);
    kit.Lathe([new(-w * 0.7f, 0f), new(-w * 0.8f, rim)], sides, metal.Darkened(0.4f));
    kit.Lathe([new(w * 0.8f, rim), new(w * 0.45f, rim * 0.85f), new(w * 0.55f, rim * 0.3f), new(w * 0.75f, rim * 0.28f), new(w * 0.75f, 0f)], sides, metal);
    // Holes in the rim, so that one sees it turn.
    for (var i = 0; i < 6; i++) {
      var turn = new Basis(Vector3.Right, MathF.Tau * i / 6f);
      kit.Turned(turn, new Vector3(w * 0.5f, rim * 0.58f, 0f), new Vector3(w * 0.14f, rim * 0.24f, rim * 0.26f), rubber);
    }
    if (tread) {
      var blocks = Math.Clamp((int)(radius * 48f), 14, 30);
      for (var i = 0; i < blocks; i++) {
        var turn = new Basis(Vector3.Right, MathF.Tau * i / blocks);
        kit.Turned(turn, new Vector3((i % 2 == 0 ? 1f : -1f) * w * 0.42f, radius * 0.965f, 0f), new Vector3(w * 0.95f, radius * 0.07f, radius * 0.13f), rubber.Lightened(0.03f));
      }
    }
    return kit.Build(0.9f);
  }

  private void Turned(Basis turn, Vector3 center, Vector3 size, Color color) {
    var corners = Corners(new PartSpec(center, size, color));
    for (var i = 0; i < corners.Length; i++) {
      corners[i] = turn * corners[i];
    }
    Prism(corners, color);
  }

  public ArrayMesh Build(float roughness, ArrayMesh? into = null, bool clear = false) {
    var mesh = into ?? new ArrayMesh();
    if (IsEmpty) { return mesh; }
    using var arrays = new Godot.Collections.Array();
    arrays.Resize((int)Mesh.ArrayType.Max);
    arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
    arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
    arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
    mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, clear ? Clear(roughness) : Material(roughness));
    return mesh;
  }
}

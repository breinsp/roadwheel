#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>What wheels throw up from a surface.</summary>
/// <param name="Color">Of the dust or the drops.</param>
/// <param name="Amount">0 is none, 1 a thick cloud.</param>
/// <param name="Weight">0 hangs in the air like dust, 1 falls like water.</param>
public readonly record struct Spray(Color Color, float Amount, float Weight);

/// <summary>What a tire finds under itself.</summary>
/// <param name="Name">The name a collider carries in its <see cref="Surface.MetaKey"/> metadata.</param>
/// <param name="Grip">Peak friction coefficient, multiplied by the tire's own grip.</param>
/// <param name="Slide">What is left of the grip once the tire slides fast, 0 to 1.</param>
/// <param name="Rolling">Rolling resistance coefficient: 0.01 on asphalt, 0.1 and more in mud.</param>
/// <param name="Softness">How much later the tire reaches its peak than on asphalt (1).</param>
/// <param name="Bite">How much more a coarse tread or a track grips than a smooth tire, as a share of the grip.</param>
public sealed record Surface(string Name, float Grip, float Slide, float Rolling, float Softness = 1f, float Bite = 0f) {
  /// <summary>What wheels throw up from it; none by default.</summary>
  public Spray Spray { get; init; }

  /// <summary>Set this metadata on a physics body to say what it is made of.</summary>
  public static readonly StringName MetaKey = "roadwheel_surface";

  public static readonly Surface Asphalt = new("asphalt", 1f, 0.78f, 0.012f, Bite: -0.06f);
  public static readonly Surface WetAsphalt = new("wet_asphalt", 0.7f, 0.65f, 0.014f, Bite: -0.06f) { Spray = new(new Color(0.78f, 0.82f, 0.86f, 0.7f), 0.7f, 0.75f) };
  public static readonly Surface Gravel = new("gravel", 0.68f, 0.85f, 0.03f, 1.8f, 0.2f) { Spray = new(new Color(0.62f, 0.58f, 0.5f), 0.7f, 0.1f) };
  public static readonly Surface Dirt = new("dirt", 0.72f, 0.82f, 0.035f, 1.6f, 0.25f) { Spray = new(new Color(0.55f, 0.44f, 0.31f), 0.9f, 0.05f) };
  public static readonly Surface Grass = new("grass", 0.6f, 0.75f, 0.05f, 1.5f, 0.35f) { Spray = new(new Color(0.46f, 0.42f, 0.28f), 0.3f, 0.25f) };
  public static readonly Surface Mud = new("mud", 0.42f, 0.85f, 0.12f, 2.2f, 0.5f) { Spray = new(new Color(0.27f, 0.2f, 0.13f), 0.8f, 1f) };
  public static readonly Surface Sand = new("sand", 0.5f, 0.9f, 0.14f, 2.2f, 0.25f) { Spray = new(new Color(0.8f, 0.7f, 0.5f), 1f, 0.2f) };
  public static readonly Surface Snow = new("snow", 0.32f, 0.8f, 0.04f, 1.6f, 0.4f) { Spray = new(new Color(0.94f, 0.96f, 1f), 0.9f, 0.35f) };
  public static readonly Surface Ice = new("ice", 0.12f, 0.6f, 0.01f);

  private static readonly Dictionary<string, Surface> _byName = new(StringComparer.Ordinal);

  static Surface() {
    foreach (var surface in new[] { Asphalt, WetAsphalt, Gravel, Dirt, Grass, Mud, Sand, Snow, Ice }) {
      Register(surface);
    }
  }

  /// <summary>Peak friction for a tread from 0, a road tire, to 1, a coarse one or a track.</summary>
  public float GripFor(float tread) => Grip * (1f + (Bite * tread));

  /// <summary>Adds a surface of your own, or replaces one of the built-in ones by name.</summary>
  public static void Register(Surface surface) => _byName[surface.Name] = surface;

  public static Surface Find(string name) => _byName.TryGetValue(name, out var found) ? found : Asphalt;

  /// <summary>Marks a body as made of this surface.</summary>
  public void ApplyTo(GodotObject body) => body.SetMeta(MetaKey, Name);

  /// <summary>The surface a body was marked with, asphalt if none.</summary>
  public static Surface Of(GodotObject? body) =>
    body is not null && body.HasMeta(MetaKey) ? Find(body.GetMeta(MetaKey).AsString()) : Asphalt;
}

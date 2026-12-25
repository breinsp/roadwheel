#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using Godot;

/// <summary>Blueprints to start from, and new ones from a seed.</summary>
public static class Garage {
  private const float Kmh = 1f / 3.6f;

  public static readonly Blueprint Buggy = new() {
    Name = "Buggy", Style = BodyStyle.Buggy, Length = 3.4f, Width = 1.95f, Height = 1.65f, Clearance = 0.36f,
    Mass = 750f, PowerKw = 95f, TopSpeed = 150f * Kmh, RedlineRpm = 7000f, Gears = 5,
    WheelRadius = 0.39f, WheelWidth = 0.3f, Sag = 0.15f, Travel = 0.38f, Tread = 0.7f, DiffLock = 0.6f, TractionControl = false, Paint = new Color(0.85f, 0.45f, 0.1f),
  };

  public static readonly Blueprint Pickup = new() {
    Name = "Pickup", Style = BodyStyle.Pickup, Length = 5.2f, Width = 1.95f, Height = 1.85f, Clearance = 0.36f,
    Mass = 2000f, PowerKw = 150f, TopSpeed = 165f * Kmh, RedlineRpm = 5200f, Gears = 6, Drive = DriveLayout.All,
    WheelRadius = 0.41f, WheelWidth = 0.27f, Sag = 0.13f, Travel = 0.3f, Tread = 0.6f, Passengers = 5, Paint = new Color(0.6f, 0.16f, 0.13f),
  };

  public static readonly Blueprint Van = new() {
    Name = "Van", Style = BodyStyle.Van, Length = 5f, Width = 1.95f, Height = 2.1f, Clearance = 0.26f,
    Mass = 1900f, PowerKw = 100f, TopSpeed = 150f * Kmh, RedlineRpm = 4800f, Drive = DriveLayout.Front,
    WheelRadius = 0.35f, WheelWidth = 0.23f, Sag = 0.1f, Travel = 0.22f, Tread = 0f, Passengers = 7, Paint = new Color(0.72f, 0.74f, 0.72f),
  };

  public static readonly Blueprint Truck = new() {
    Name = "Truck 6×6", Style = BodyStyle.Truck, Length = 7.6f, Width = 2.5f, Height = 3f, Clearance = 0.45f,
    Mass = 11000f, PowerKw = 240f, TopSpeed = 90f * Kmh, RedlineRpm = 2600f, Gears = 8, Axles = 3, Drive = DriveLayout.All,
    WheelRadius = 0.55f, WheelWidth = 0.38f, Sag = 0.13f, Travel = 0.32f, Tread = 1f, DiffLock = 0.5f, Grip = 0.85f, Passengers = 11,
    Paint = new Color(0.33f, 0.37f, 0.24f),
  };

  public static readonly Blueprint Carrier = new() {
    Name = "Carrier 8×8", Style = BodyStyle.Armored, Length = 7.4f, Width = 2.85f, Height = 2.9f, Clearance = 0.45f,
    Mass = 17000f, PowerKw = 330f, TopSpeed = 100f * Kmh, RedlineRpm = 2500f, Gears = 7, Axles = 4, SteeredAxles = 2, Drive = DriveLayout.All,
    WheelRadius = 0.56f, WheelWidth = 0.38f, Sag = 0.16f, Travel = 0.4f, Tread = 1f, DiffLock = 0.5f, Grip = 0.9f, GunCaliber = 30f, Passengers = 8,
    Paint = new Color(0.42f, 0.42f, 0.33f),
  };

  public static readonly Blueprint Tank = new() {
    Name = "Tank", Style = BodyStyle.Tank, Length = 7f, Width = 3.5f, Height = 2.5f, Clearance = 0.46f,
    Mass = 48000f, PowerKw = 900f, TopSpeed = 65f * Kmh, RedlineRpm = 2600f, Gears = 6, Axles = 6,
    WheelRadius = 0.36f, WheelWidth = 0.58f, Sag = 0.14f, Travel = 0.42f, Damping = 0.45f, GunCaliber = 120f, Passengers = 0,
    Paint = new Color(0.38f, 0.4f, 0.28f),
  };

  public static readonly Blueprint Helicopter = new() {
    Name = "Helicopter", Style = BodyStyle.Helicopter, Length = 15.4f, Width = 2.6f, Height = 3.5f, Clearance = 0.5f,
    Mass = 8000f, PowerKw = 2800f, TopSpeed = 280f * Kmh, RedlineRpm = 20000f, BalanceZ = -1.7f,
    WheelRadius = 0.33f, WheelWidth = 0.25f, Sag = 0.12f, Travel = 0.35f, Damping = 0.7f, Passengers = 11, Paint = new Color(0.27f, 0.3f, 0.21f),
  };

  public static readonly Blueprint Plane = new() {
    Name = "Plane", Style = BodyStyle.Plane, Length = 13f, Width = 11f, Height = 3.6f, Clearance = 0.9f,
    Mass = 7000f, PowerKw = 4000f, TopSpeed = 800f * Kmh, RedlineRpm = 15000f,
    WheelRadius = 0.33f, WheelWidth = 0.22f, Sag = 0.12f, Travel = 0.3f, Damping = 0.7f, Passengers = 0, Paint = new Color(0.45f, 0.48f, 0.5f),
  };

  /// <summary>Everything that drives. What flies is on its own: see <see cref="Helicopter"/> and <see cref="Plane"/>.</summary>
  public static readonly IReadOnlyList<Blueprint> All = [Buggy, Pickup, Van, Truck, Carrier, Tank];

  /// <summary>What a style starts from.</summary>
  public static Blueprint Preset(BodyStyle style) {
    foreach (var candidate in All) {
      if (candidate.Style == style) { return candidate; }
    }
    return style == BodyStyle.Plane ? Plane : Helicopter;
  }

  /// <summary>
  /// A new vehicle from a seed: a preset with its proportions, weight, power and wheels changed
  /// together, so that a longer one is also heavier. The same seed gives the same vehicle.
  /// </summary>
  public static Blueprint Random(ulong seed, BodyStyle? style = null) {
    var rng = new Dice(seed);
    var preset = All[rng.Below(All.Count)];
    if (style is { } wanted) {
      preset = Preset(wanted);
    }
    var length = rng.Between(0.86f, 1.2f);
    var width = rng.Between(0.93f, 1.08f);
    var height = rng.Between(0.94f, 1.1f);
    var wheel = rng.Between(0.92f, 1.14f);
    var bulk = length * width * height;
    var axles = preset.Axles;
    if (preset.Style is BodyStyle.Truck or BodyStyle.Armored) {
      axles = Math.Clamp((int)MathF.Round((preset.Length * length) / (preset.WheelRadius * wheel * 3.6f)), 2, 5);
    }
    else if (preset.Style == BodyStyle.Tank) {
      axles = Math.Clamp((int)(preset.Length * length * 0.68f / (preset.WheelRadius * wheel * 2.12f)) + 1, 4, 8);
    }
    var hue = preset.Paint.H + rng.Between(-0.5f, 0.5f);
    var military = preset.Style is BodyStyle.Truck or BodyStyle.Armored or BodyStyle.Tank or BodyStyle.Helicopter or BodyStyle.Plane;
    return preset with {
      Name = $"{preset.Style} {seed}",
      Length = preset.Length * length,
      Width = preset.Width * width,
      Height = MathF.Max(preset.Height * height, preset.Height + (preset.WheelRadius * 2f * (wheel - 1f))),
      Clearance = preset.Clearance * wheel,
      WheelRadius = preset.WheelRadius * wheel,
      WheelWidth = preset.WheelWidth * rng.Between(0.88f, 1.15f),
      Axles = axles,
      SteeredAxles = axles >= 4 && !preset.IsTracked ? 2 : 1,
      Mass = preset.Mass * bulk,
      PowerKw = preset.PowerKw * bulk * rng.Between(0.8f, 1.3f),
      Sag = preset.Sag * rng.Between(0.85f, 1.15f),
      BalanceZ = preset.BalanceZ * length,
      Drive = preset.IsTracked || military ? preset.Drive : (DriveLayout)rng.Below(3),
      Paint = military
        ? Color.FromHsv(rng.Between(0.1f, 0.3f), rng.Between(0.15f, 0.4f), rng.Between(0.28f, 0.55f))
        : Color.FromHsv(Mathf.PosMod(hue, 1f), rng.Between(0.3f, 0.85f), rng.Between(0.35f, 0.85f)),
    };
  }

  /// <summary>SplitMix64: small, and the same on every machine and runtime.</summary>
  private struct Dice(ulong seed) {
    private ulong _state = seed;

    private float Next() {
      _state += 0x9E3779B97F4A7C15UL;
      var z = _state;
      z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
      z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
      return ((z ^ (z >> 31)) >> 40) / (float)(1 << 24);
    }

    public float Between(float low, float high) => low + ((high - low) * Next());
    public int Below(int count) => Math.Min(count - 1, (int)(Next() * count));
  }
}

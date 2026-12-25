#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Hull, seats and turret for a blueprint, all from its dimensions.</summary>
internal sealed class Bodywork {
  private static readonly Color _glass = new(0.09f, 0.12f, 0.15f);
  private static readonly Color _dark = new(0.13f, 0.13f, 0.14f);
  private static readonly Color _lamp = new(0.95f, 0.92f, 0.78f);
  private static readonly Color _tail = new(0.6f, 0.06f, 0.05f);

  public List<PartSpec> Parts { get; } = [];
  public List<SeatSpec> Seats { get; } = [];
  public List<TurretSpec> Turrets { get; } = [];
  public List<ExhaustSpec> Exhausts { get; } = [];
  public Vector3 EngineAt { get; private set; }

  private readonly Blueprint _b;
  private readonly float _l, _w, _h, _c;
  private readonly List<WheelPlacement> _wheels;
  private readonly float[] _axles;
  private readonly float _radius, _inner;

  private Bodywork(Blueprint blueprint, List<WheelPlacement> wheels) {
    _b = blueprint;
    _wheels = wheels;
    _axles = [.. wheels.Select(w => w.Z).Distinct()];
    _radius = wheels.Max(w => w.Radius!.Value);
    // What is left between the wheels.
    _inner = MathF.Max(0.3f, wheels.Where(w => w.X != 0f).Min(w => (2f * MathF.Abs(w.X)) - w.Width!.Value) - 0.12f);
    _l = blueprint.Length;
    _w = blueprint.Width;
    _h = blueprint.Height;
    _c = blueprint.Clearance;
  }

  public static Bodywork Of(Blueprint blueprint, List<WheelPlacement> wheels) {
    var body = new Bodywork(blueprint, wheels);
    switch (blueprint.Style) {
      case BodyStyle.Buggy: body.Buggy(); break;
      case BodyStyle.Pickup: body.Car(bed: true); break;
      case BodyStyle.Van: body.Car(bed: false); break;
      case BodyStyle.Truck: body.Truck(); break;
      case BodyStyle.Armored: body.Armored(); break;
      case BodyStyle.Tank: body.Tank(); break;
      case BodyStyle.Helicopter: body.Helicopter(); break;
      case BodyStyle.Plane: body.Plane(); break;
      default: throw new ArgumentOutOfRangeException(nameof(blueprint), blueprint.Style, "Unknown style");
    }
    if (blueprint.GunCaliber > 0f && body.Turrets.Count == 0) {
      // On the back of a truck, or on top of anything else.
      var at = blueprint.Style == BodyStyle.Pickup ? new Vector3(0f, body._waist + 0.35f, body._l * 0.3f) : new Vector3(0f, body._h, 0f);
      body.Turret(at.Y, at.Z, MathF.Min(0.9f, body._w * 0.45f), 0.8f, commander: false);
    }
    // Blocks without room, where a wheel is at the very end of the hull.
    body.Parts.RemoveAll(p => p.Size.X < 0.01f || p.Size.Y < 0.01f || p.Size.Z < 0.01f);
    return body;
  }

  /// <summary>A block given by its lower edge, with z from the front (0) to the back (1).</summary>
  private PartSpec Block(float from, float to, float bottom, float top, float width, Color color,
    float topX = 1f, float topZ = 1f, float lean = 0f, bool solid = true) => new(
      new Vector3(0f, (bottom + top) / 2f, (((from + to) / 2f) - 0.5f) * _l),
      new Vector3(width, top - bottom, (to - from) * _l), color) {
      Top = new Vector2(topX, topZ), Lean = lean, Solid = solid,
    };

  private float _waist;
  private float InnerWidth => _inner;
  private float WheelTop => _radius * 2f;

  private void Lamps(float front, float back, float y, float width) {
    var size = _h * 0.07f;
    for (var side = -1; side <= 1; side += 2) {
      Parts.Add(new PartSpec(new Vector3(side * width * 0.38f, y, front), new Vector3(size * 2f, size, 0.06f), _lamp) { Roughness = 0.2f, Loose = true, Lamp = Lamp.Head });
      Parts.Add(new PartSpec(new Vector3(side * width * 0.42f, y, back), new Vector3(size * 1.2f, size, 0.06f), _tail) { Roughness = 0.3f, Loose = true, Lamp = Lamp.Tail });
    }
  }

  /// <summary>A pipe that ends at a place, coming from the other side of where it blows.</summary>
  private void Exhaust(Vector3 end, Vector3 way, float radius, float length) {
    Exhausts.Add(new ExhaustSpec(end, way.Normalized(), radius));
    var size = new Vector3(radius * 2f, radius * 2f, radius * 2f);
    var axis = way.Abs().MaxAxisIndex();
    size[(int)axis] = length;
    var middle = end;
    middle[(int)axis] -= MathF.Sign(way[(int)axis]) * length / 2f;
    Parts.Add(new PartSpec(middle, size, _dark.Lightened(0.05f)));
  }

  private void Fenders(float bottom) {
    // Over each wheel, high enough for its whole travel.
    foreach (var wheel in _wheels.Where(w => !w.Track)) {
      Parts.Add(new PartSpec(
        new Vector3(wheel.X, bottom + 0.04f, wheel.Z),
        new Vector3(wheel.Width!.Value * 1.1f, 0.08f, wheel.Radius!.Value * 2.35f), _b.Paint) { Top = new Vector2(1f, 0.8f) });
    }
  }

  private void SeatRow(int count, SeatRole firstRole, float eyeY, float z, float spread, string name) {
    for (var i = 0; i < count; i++) {
      var x = count == 1 ? 0f : Mathf.Lerp(-spread, spread, i / (count - 1f));
      var role = i == 0 ? firstRole : SeatRole.Passenger;
      Seats.Add(new SeatSpec {
        Name = role == SeatRole.Driver ? "Driver" : count == 1 ? name : $"{name} {i + 1}",
        Role = role,
        Eye = new Vector3(x, eyeY, z),
        Door = new Vector3(x < 0.01f ? -(_w / 2f) - 0.8f : (_w / 2f) + 0.8f, _c, z),
      });
    }
  }

  private void Passengers(int taken, float eyeY, float from, float to, float spread) {
    // Two abreast, front to back.
    var rows = Math.Max(1, (_b.Passengers - taken + 1) / 2);
    for (var i = taken; i < _b.Passengers; i++) {
      var side = i % 2 == 0 ? -1f : 1f;
      var row = (i - taken) / 2;
      Seats.Add(new SeatSpec {
        Name = $"Passenger {i + 1}",
        Role = SeatRole.Passenger,
        Eye = new Vector3(side * spread, eyeY, Mathf.Lerp(from, to, (row + 0.5f) / rows)),
        Door = new Vector3(side * _w * 0.2f, _c, (_l / 2f) + 0.9f),
      });
    }
  }

  private void Buggy() {
    var floor = _c;
    var deck = WheelTop + 0.02f;
    Parts.Add(Block(0.14f, 0.92f, floor, floor + 0.16f, InnerWidth, _dark));
    Parts.Add(Block(0.05f, 0.36f, floor + 0.1f, deck, InnerWidth * 0.8f, _b.Paint, 0.75f, 0.7f, _l * 0.04f));
    Parts.Add(Block(0.66f, 0.95f, floor + 0.1f, deck + 0.12f, InnerWidth * 0.8f, _dark, 0.8f, 0.75f));
    Parts.Add(Block(0.36f, 0.66f, floor + 0.12f, deck - 0.12f, InnerWidth, _b.Paint));
    for (var side = -1; side <= 1; side += 2) {
      var seat = side * InnerWidth * 0.24f;
      Parts.Add(new PartSpec(new Vector3(seat, deck - 0.02f, 0.06f * _l), new Vector3(0.46f, 0.18f, 0.5f), _dark));
      Parts.Add(new PartSpec(new Vector3(seat, deck + 0.3f, 0.13f * _l), new Vector3(0.44f, 0.6f, 0.12f), _dark) { Lean = 0.12f });
    }
    // Roll cage.
    var bar = 0.06f;
    for (var side = -1; side <= 1; side += 2) {
      var x = side * InnerWidth * 0.46f;
      foreach (var at in new[] { 0.36f, 0.66f }) {
        Parts.Add(new PartSpec(new Vector3(x, (deck + _h) / 2f, (at - 0.5f) * _l), new Vector3(bar, _h - deck + 0.2f, bar), _dark));
      }
      Parts.Add(new PartSpec(new Vector3(x, _h, 0.01f * _l), new Vector3(bar, bar, 0.31f * _l), _dark));
    }
    foreach (var at in new[] { 0.36f, 0.66f }) {
      Parts.Add(new PartSpec(new Vector3(0f, _h, (at - 0.5f) * _l), new Vector3(InnerWidth * 0.95f, bar, bar), _dark));
    }
    // A roof one can land on.
    Parts.Add(Block(0.38f, 0.64f, _h - 0.02f, _h + 0.02f, InnerWidth * 0.85f, _b.Paint));
    Exhaust(new Vector3(InnerWidth * 0.22f, floor + 0.22f, _l * 0.5f), Vector3.Back, 0.035f, 0.35f);
    EngineAt = new Vector3(0f, deck, _l * 0.3f);
    Lamps((-_l * 0.45f) - 0.02f, (_l * 0.45f) + 0.02f, deck - 0.12f, InnerWidth * 0.8f);
    SeatRow(Math.Min(2, 1 + _b.Passengers), SeatRole.Driver, _h - 0.22f, 0.04f * _l, InnerWidth * 0.24f, "Passenger");
  }

  private void Car(bool bed) {
    var waist = MathF.Max(WheelTop + (_b.Travel * 0.6f), _c + ((_h - _c) * 0.52f));
    _waist = waist;
    var sill = _c;
    Parts.Add(Block(0.01f, 0.99f, sill, waist - 0.18f, InnerWidth, _dark));
    // Between and above the wheels.
    Parts.Add(Block(0f, 1f, waist - 0.18f, waist, _w, _b.Paint, 0.96f, 0.985f));
    var axles = _axles;
    for (var i = 0; i + 1 < axles.Length; i++) {
      var from = ((axles[i] + (_radius * 1.3f)) / _l) + 0.5f;
      var to = ((axles[i + 1] - (_radius * 1.3f)) / _l) + 0.5f;
      Parts.Add(Block(from, to, sill, waist - 0.17f, _w * 0.97f, _b.Paint));
    }
    // Nose and tail, short enough for the wheels to turn, with bumpers.
    var nose = ((axles[0] - (_radius * 1.18f)) / _l) + 0.5f;
    var tail = ((axles[^1] + (_radius * 1.18f)) / _l) + 0.5f;
    Parts.Add(Block(0.005f, nose, sill + 0.2f, waist - 0.17f, _w * 0.95f, _b.Paint));
    Parts.Add(Block(tail, 0.995f, sill + 0.2f, waist - 0.17f, _w * 0.95f, _b.Paint));
    Parts.Add(Block(-0.012f, nose, sill + 0.04f, sill + 0.22f, _w * 0.97f, _dark));
    Parts.Add(Block(tail, 1.012f, sill + 0.04f, sill + 0.22f, _w * 0.97f, _dark));
    var cabFrom = bed ? 0.27f : 0.16f;
    var cabTo = bed ? 0.62f : 0.985f;
    Parts.Add(Block(cabFrom, cabTo, waist, _h - 0.05f, _w * 0.9f, _glass, 0.84f, bed ? 0.66f : 0.82f, bed ? 0.03f * _l : 0.06f * _l) with { Roughness = 0.15f });
    var roofLength = (cabTo - cabFrom) * (bed ? 0.68f : 0.83f);
    var middle = ((cabFrom + cabTo) / 2f) + (bed ? 0.03f : 0.06f);
    Parts.Add(Block(middle - (roofLength / 2f), middle + (roofLength / 2f), _h - 0.05f, _h, _w * 0.78f, _b.Paint));
    if (bed) {
      for (var side = -1; side <= 1; side += 2) {
        Parts.Add(new PartSpec(new Vector3(side * _w * 0.45f, waist + 0.17f, 0.31f * _l), new Vector3(0.07f, 0.34f, 0.36f * _l), _b.Paint) { Solid = true });
      }
      Parts.Add(Block(0.975f, 0.99f, waist, waist + 0.34f, _w * 0.92f, _b.Paint));
    }
    Lamps((-_l * 0.5f) - 0.01f, (_l * 0.5f) + 0.01f, waist - 0.09f, _w);
    Exhaust(new Vector3(_w * 0.3f, sill - 0.02f, (_l * 0.5f) + 0.05f), Vector3.Back, 0.04f, 0.6f);
    EngineAt = new Vector3(0f, waist, _l * -0.38f);
    var eye = waist + ((_h - waist) * 0.62f);
    var cabin = (((cabFrom + cabTo) / 2f) - 0.5f) * _l;
    SeatRow(Math.Min(2, 1 + _b.Passengers), SeatRole.Driver, eye, bed ? cabin : -0.12f * _l, _w * 0.2f, "Passenger");
    Passengers(1, bed ? waist + 0.8f : eye, bed ? 0.16f * _l : 0.02f * _l, bed ? 0.45f * _l : 0.4f * _l, _w * 0.24f);
  }

  private void Truck() {
    var frame = WheelTop + (_b.Travel * 0.5f);
    var cab = 0.27f;
    Parts.Add(Block(0.02f, 0.98f, _c + 0.12f, frame, InnerWidth * 0.75f, _dark));
    Parts.Add(Block(0f, cab, frame - 0.12f, frame + ((_h - frame) * 0.42f), _w * 0.96f, _b.Paint));
    Parts.Add(Block(0.012f, cab, frame + ((_h - frame) * 0.42f), _h * 0.93f, _w * 0.94f, _glass, 0.92f, 0.88f, 0.012f * _l) with { Roughness = 0.15f });
    Parts.Add(Block(0.04f, cab, _h * 0.93f, _h * 0.955f, _w * 0.87f, _b.Paint));
    Parts.Add(Block(cab + 0.02f, 1f, frame, frame + 0.12f, _w, _dark));
    // Canvas over the bed.
    var canvas = _b.Paint.Darkened(0.25f);
    Parts.Add(Block(cab + 0.02f, 1f, frame + 0.12f, _h * 0.86f, _w * 0.98f, canvas));
    Parts.Add(Block(cab + 0.02f, 1f, _h * 0.86f, _h, _w * 0.98f, canvas, 0.7f, 1f));
    // Up behind the cab.
    Exhaust(new Vector3(_w * 0.44f, _h * 1.02f, (cab + 0.01f - 0.5f) * _l), Vector3.Up, 0.06f, _h - frame);
    EngineAt = new Vector3(0f, frame + 0.4f, _l * -0.4f);
    Fenders(frame - 0.06f);
    Lamps((-_l * 0.5f) - 0.01f, (_l * 0.5f) + 0.01f, frame + 0.05f, _w);
    SeatRow(2, SeatRole.Driver, _h * 0.84f, -0.37f * _l, _w * 0.26f, "Passenger");
    Passengers(1, frame + 1.1f, (cab - 0.44f) * _l, 0.48f * _l, _w * 0.32f);
  }

  private void Helicopter() {
    var paint = _b.Paint;
    var floor = _c;
    var roof = _h * 0.8f;
    var waist = Mathf.Lerp(floor, roof, 0.45f);
    // Nose, a cockpit of glass, the cabin, and a long thin tail.
    Parts.Add(Block(0f, 0.12f, floor, waist, _w * 0.8f, paint, 0.92f, 0.75f, _l * 0.012f));
    Parts.Add(Block(0.05f, 0.2f, waist, roof, _w * 0.88f, _glass, 0.8f, 0.6f, _l * 0.03f) with { Roughness = 0.15f });
    Parts.Add(Block(0.12f, 0.54f, floor, waist, _w, paint));
    Parts.Add(Block(0.18f, 0.54f, waist, roof, _w, paint, 0.86f, 0.98f));
    Parts.Add(Block(0.24f, 0.36f, waist + 0.08f, roof - 0.18f, _w * 0.985f, _glass, 0.93f, 1f, solid: false) with { Roughness = 0.15f });
    Parts.Add(Block(0.26f, 0.52f, roof, _h * 0.93f, _w * 0.62f, paint.Darkened(0.1f), 0.8f, 0.8f));
    Parts.Add(Block(0.54f, 0.95f, Mathf.Lerp(floor, roof, 0.38f), roof * 0.94f, _w * 0.3f, paint, 0.8f));
    Parts.Add(Block(0.92f, 0.99f, waist, _h, _w * 0.1f, paint, 1f, 0.6f, _l * 0.02f));
    Parts.Add(Block(0.91f, 0.98f, waist + 0.1f, waist + 0.2f, _w * 1.2f, paint));
    foreach (var side in new[] { -1f, 1f }) { Exhaust(new Vector3(side * _w * 0.34f, _h * 0.87f, 0.06f * _l), new Vector3(side * 0.3f, 0f, 1f), 0.16f, 0.7f); }
    EngineAt = new Vector3(0f, _h * 0.87f, -0.08f * _l);
    var eye = roof - 0.3f;
    var cockpit = -0.36f * _l;
    for (var side = -1; side <= 1; side += 2) {
      Seats.Add(new SeatSpec {
        Name = side < 0 ? "Pilot" : "Copilot", Role = side < 0 ? SeatRole.Driver : SeatRole.Passenger,
        Eye = new Vector3(side * _w * 0.22f, eye, cockpit), Door = new Vector3(side * ((_w / 2f) + 0.8f), floor, cockpit),
      });
    }
    var rows = (_b.Passengers + 1) / 2;
    for (var i = 0; i < _b.Passengers; i++) {
      var side = i % 2 == 0 ? -1f : 1f;
      Seats.Add(new SeatSpec {
        Name = $"Passenger {i + 1}", Role = SeatRole.Passenger, Facing = side < 0f ? -90f : 90f,
        Eye = new Vector3(side * _w * 0.3f, eye - 0.15f, Mathf.Lerp(-0.27f, 0.02f, (i / 2) / MathF.Max(1f, rows - 1)) * _l),
        Door = new Vector3(side * ((_w / 2f) + 0.9f), floor, Mathf.Lerp(-0.2f, 0f, (i / 2) / MathF.Max(1f, rows - 1)) * _l),
      });
    }
  }

  private void Plane() {
    var paint = _b.Paint;
    var (floor, roof) = (_c, _h * 0.62f);
    var body = roof - floor;
    var round = _l * 0.11f;
    Parts.Add(Block(0f, 0.16f, floor + (body * 0.1f), roof - (body * 0.25f), round, paint, 0.7f, 0.8f, _l * 0.015f));
    Parts.Add(Block(0.16f, 0.72f, floor, roof, round * 1.25f, paint, 0.8f));
    Parts.Add(Block(0.72f, 0.97f, floor + (body * 0.3f), roof - (body * 0.05f), round * 0.9f, paint, 0.8f));
    Parts.Add(Block(0.17f, 0.31f, roof - 0.05f, roof + (_h * 0.18f), round * 0.8f, _glass, 0.6f, 0.55f, _l * 0.01f, solid: false) with { Roughness = 0.15f });
    // Wings that taper, a fin, and small wings at the tail.
    var (root, tip) = (_l * 0.2f, _l * 0.09f);
    PartSpec Flat(float y, float z, float half, float front, float back) => new(new Vector3(0f, y, z), new Vector3(1f, 0.14f, 1f), paint) {
      Outline = [new(0f, -front / 2f), new(half, (front / 2f) - back), new(half, front / 2f), new(0f, front / 2f)], Solid = true, Mirror = true,
    };
    var (wing, tail) = (Mathf.Lerp(floor, roof, 0.35f), Mathf.Lerp(floor, roof, 0.7f));
    Parts.Add(Flat(wing, _l * 0.02f, _w / 2f, root, tip));
    Parts.Add(Flat(tail, _l * 0.43f, _w * 0.22f, _l * 0.11f, _l * 0.06f));
    Parts.Add(Block(0.86f, 0.99f, roof - (body * 0.1f), _h, 0.14f, paint, 1f, 0.5f, _l * 0.025f));
    // What moves is behind them: flaps, ailerons, elevators and a rudder.
    PartSpec Moving(float from, float to, float y, float z, float depth, SurfaceSpec moves) =>
      new(new Vector3((from + to) / 2f, y, z + (depth / 2f)), new Vector3(to - from, 0.09f, depth), paint) { Shade = 0.9f, Mirror = true, Moves = moves };
    var (behind, last) = ((_l * 0.02f) + (root / 2f), (_l * 0.43f) + (_l * 0.055f));
    Parts.Add(Moving(round * 0.7f, _w * 0.27f, wing, behind, _l * 0.035f, new SurfaceSpec { Flaps = 30f }));
    Parts.Add(Moving(_w * 0.28f, _w * 0.49f, wing, behind, _l * 0.03f, new SurfaceSpec { Roll = 22f }));
    Parts.Add(Moving(round * 0.5f, _w * 0.21f, tail, last, _l * 0.025f, new SurfaceSpec { Pitch = 22f }));
    var fin = _h - roof;
    Parts.Add(new PartSpec(new Vector3(0f, roof + (fin * 0.45f), _l * 0.505f), new Vector3(0.09f, fin * 0.7f, _l * 0.03f), paint) { Shade = 0.9f, Moves = new SurfaceSpec { Yaw = 25f } });
    Parts.Add(Block(0.965f, 1f, floor + (body * 0.35f), roof - (body * 0.1f), round * 0.7f, new Color(0.12f, 0.12f, 0.13f), 0.9f, 1f, solid: false));
    Exhaust(new Vector3(0f, Mathf.Lerp(floor, roof, 0.6f), _l * 0.5f), Vector3.Back, round * 0.3f, 0.4f);
    EngineAt = new Vector3(0f, Mathf.Lerp(floor, roof, 0.6f), _l * 0.25f);
    foreach (var wheel in _wheels) {
      var top = Mathf.Lerp(floor, roof, 0.4f);
      var hub = wheel.Radius!.Value;
      Parts.Add(new PartSpec(new Vector3(wheel.X * 0.93f, (hub + top) / 2f, wheel.Z), new Vector3(0.1f, top - hub, 0.1f), new Color(0.5f, 0.5f, 0.5f)) { Gear = true });
    }
    Seats.Add(new SeatSpec {
      Name = "Pilot", Role = SeatRole.Driver, Eye = new Vector3(0f, roof + (_h * 0.09f), -0.26f * _l), Door = new Vector3(-(round * 0.7f) - 0.8f, floor * 0.5f, -0.26f * _l),
    });
  }

  private void Armored() {
    var waist = WheelTop + (_b.Travel * 0.55f);
    var roof = _b.GunCaliber > 0f ? _h * 0.76f : _h;
    // A boat below, sloped sides above.
    Parts.Add(Block(0.06f, 0.97f, _c, waist, InnerWidth, _b.Paint.Darkened(0.2f)));
    Parts.Add(Block(0f, 1f, waist, waist + 0.16f, _w, _b.Paint, 0.99f, 0.99f));
    Parts.Add(Block(0f, 1f, waist + 0.16f, roof, _w * 0.99f, _b.Paint, 0.72f, 0.72f, _l * 0.08f));
    Parts.Add(Block(0.17f, 0.25f, roof - 0.02f, roof + 0.09f, _w * 0.42f, _glass, 0.9f, 0.6f, 0.02f, solid: false));
    // Low on the right, where the side begins to slope.
    Exhaust(new Vector3((_w * 0.5f) + 0.06f, waist + 0.3f, -0.05f * _l), Vector3.Back, 0.07f, _l * 0.22f);
    EngineAt = new Vector3(_w * 0.2f, roof, -0.2f * _l);
    Lamps((-_l * 0.5f) - 0.01f, (_l * 0.5f) + 0.01f, waist + 0.08f, _w);
    Seats.Add(new SeatSpec {
      Name = "Driver", Role = SeatRole.Driver, Pose = SeatPose.Inside, Eye = new Vector3(0f, roof + 0.16f, -0.3f * _l), Door = new Vector3(-(_w / 2f) - 0.8f, _c, -0.3f * _l),
    });
    if (_b.GunCaliber > 0f) { Turret(roof, 0.02f * _l, _w * 0.52f, _l * 0.24f, commander: true); }
    Passengers(0, roof - 0.35f, 0.12f * _l, 0.45f * _l, _w * 0.26f);
  }

  private void Tank() {
    var belly = _c;
    var sponson = Clear(_c + ((_h - _c) * 0.44f));
    var roof = _c + ((_h - _c) * 0.62f);
    var hull = _b.Paint;
    Parts.Add(Block(0.06f, 0.96f, belly, sponson, InnerWidth, hull.Darkened(0.2f), 1f, 1f));
    // Glacis: the front of the upper hull slopes back.
    Parts.Add(Block(0.02f, 0.99f, sponson, roof, _w * 0.98f, hull, 0.86f, 0.8f, _l * 0.075f));
    for (var side = -1; side <= 1; side += 2) {
      Parts.Add(new PartSpec(new Vector3(side * ((_w / 2f) - 0.02f), sponson - 0.12f, 0f), new Vector3(0.04f, 0.3f, _l * 0.86f), hull.Darkened(0.08f)));
    }
    // Engine deck.
    Parts.Add(Block(0.72f, 0.95f, roof - 0.01f, roof + 0.05f, _w * 0.6f, _dark, 0.95f, 0.95f, 0f, solid: false));
    for (var side = -1; side <= 1; side += 2) { Exhaust(new Vector3(side * _w * 0.22f, (sponson + roof) / 2f, (_l * 0.49f) + 0.08f), Vector3.Back, 0.1f, 0.3f); }
    EngineAt = new Vector3(0f, roof, _l * 0.33f);
    Lamps(-_l * 0.475f, _l * 0.495f, sponson + 0.1f, _w * 0.9f);
    Seats.Add(new SeatSpec {
      Name = "Driver", Role = SeatRole.Driver, Pose = SeatPose.Inside, Eye = new Vector3(0f, roof + 0.14f, -0.27f * _l), Door = new Vector3(-(_w / 2f) - 0.9f, _c, -0.2f * _l),
    });
    if (_b.GunCaliber > 0f) { Turret(roof, -0.03f * _l, _w * 0.66f, _l * 0.42f, commander: true); }
    Passengers(0, roof + 0.7f, 0.3f * _l, 0.45f * _l, _w * 0.25f);

    float Clear(float wanted) => MathF.Max(wanted, (_radius * 2f) + 0.12f);
  }

  private void Turret(float roof, float z, float width, float length, bool commander) {
    var index = Turrets.Count;
    var pivot = _b.TurretAt ?? new Vector3(0f, roof, z);
    var height = MathF.Max(0.3f, _h - roof - 0.06f);
    var caliber = _b.GunCaliber / 1000f;
    var barrel = Math.Clamp(caliber * 46f, 1.6f, _l * 0.78f);
    var paint = _b.Paint.Lightened(0.03f);
    var parts = new List<PartSpec> {
      new(new Vector3(0f, 0.04f, 0f), new Vector3(width * 0.9f, 0.08f, width * 0.9f), _dark),
      new(new Vector3(0f, 0.06f + (height / 2f), length * 0.06f), new Vector3(width, height, length), paint) {
        Top = new Vector2(0.72f, 0.7f), Lean = length * 0.05f, Solid = true,
      },
      new(new Vector3(-width * 0.18f, height + 0.12f, length * 0.12f), new Vector3(0.62f, 0.14f, 0.62f) * MathF.Min(1f, width / 1.6f), paint.Darkened(0.12f)) {
        Top = new Vector2(0.85f, 0.85f),
      },
      new(new Vector3(width * 0.2f, height + 0.1f, -length * 0.1f), new Vector3(0.24f, 0.18f, 0.3f), _glass),
    };
    var own = _b.Turret ?? new TurretPlacement();
    var made = new TurretSpec {
      Pivot = pivot,
      Trunnion = new Vector3(0f, 0.06f + (height * 0.48f), -length * 0.36f),
      BarrelLength = barrel + (length * 0.1f),
      BarrelRadius = MathF.Max(0.035f, caliber * 0.85f),
      YawRate = Mathf.DegToRad(caliber > 0.07f ? 36f : 60f),
      PitchRate = Mathf.DegToRad(caliber > 0.07f ? 18f : 45f),
      MaxPitch = Mathf.DegToRad(caliber > 0.07f ? 20f : 55f),
      Recoil = Blueprint.Recoil(caliber),
      ReloadTime = own.Reload ?? (caliber > 0.07f ? 5f : 0.35f),
      Parts = own.Parts ?? parts,
      GunParts = own.GunParts ?? [],
    };
    Turrets.Add(made with {
      Trunnion = own.Gun ?? made.Trunnion,
      BarrelLength = own.BarrelLength ?? made.BarrelLength,
      BarrelRadius = own.BarrelRadius ?? made.BarrelRadius,
      YawRate = own.Rate is { } rate ? Mathf.DegToRad(rate.X) : made.YawRate,
      PitchRate = own.Rate is { } r ? Mathf.DegToRad(r.Y) : made.PitchRate,
      MinPitch = own.Pitch is { } low ? Mathf.DegToRad(low.X) : made.MinPitch,
      MaxPitch = own.Pitch is { } high ? Mathf.DegToRad(high.Y) : made.MaxPitch,
    });
    var door = new Vector3((_w / 2f) + 0.9f, _c, pivot.Z);
    Seats.Add(new SeatSpec {
      Name = "Gunner", Role = SeatRole.Gunner, Turret = index, Aims = true, Pose = commander ? SeatPose.Inside : SeatPose.Standing,
      Eye = new Vector3(width * 0.2f, height + 0.32f, -length * 0.2f), Door = door,
    });
    if (commander) {
      Seats.Add(new SeatSpec {
        Name = "Commander", Role = SeatRole.Commander, Turret = index, Pose = SeatPose.Inside,
        Eye = new Vector3(-width * 0.18f, height + 0.62f, length * 0.12f), Door = door with { X = -door.X },
      });
    }
  }
}

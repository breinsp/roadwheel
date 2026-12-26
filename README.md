<div align="center">

# Roadwheel

**Procedural vehicles for Godot: wheels, tracks, tires, seats and the roads under them.**

[Quick start](#quick-start) · [What it does](#what-it-does) · [How it works](docs/how-it-works.md)

<img src="docs/images/tank.png" alt="A low-poly tank driving over wooden beams; every road wheel sits at its own height and the track bends around them" width="900">

</div>

Say how long, heavy and powerful a vehicle is, and Roadwheel works out the rest: springs, dampers,
gears, brakes, hull, wheels, tracks, seats and turret. Then you can drive it. There are no model files
and no textures; everything is built from numbers, or from a seed.

It is a C# addon for Godot 4.7 without dependencies, and free to use for anything.

> [!NOTE]
> **This repository was built by Claude**, Anthropic's AI model, under the direction of
> [breinsp](https://github.com/breinsp). That covers the code, the tests and the documentation.
> Expect mistakes, and check anything you want to rely on.

## Try it

You need the .NET build of [Godot 4.7](https://godotengine.org/download) and the .NET 8 SDK.

```
git clone https://github.com/breinsp/roadwheel
cd roadwheel
dotnet build
godot --path .
```

You stand in a yard with six vehicles, six more from a seed, five from files, things to drive over, and a road
through the hills that others drive on.

| | |
|---|---|
| **On foot** | WASD, Shift to run, **E** to get in, **N** for new vehicles, **L** to read `demo/vehicles` again |
| **Driving** | WASD, Space for the handbrake, **V** changes the view, **B** switches the lights, **R** puts you back on your wheels |
| **Flying** | W and S pitch, A and D roll, Q and E turn. Space and Ctrl take a helicopter up and down, and **H** switches its auto-hover: on, it comes level and stops by itself; off, it stays as it leans. **P** takes you to the runway and back: there Space and Ctrl are the throttle, S pulls to take off, and with Alt held it flies to where you look. The wheels go in and out by themselves until **G** does it by hand |
| **Seats** | **F** for the next one, **1** to **9** for a certain one, **E** to get out |
| **Gun** | Aim with the mouse, fire with the left button |

A gamepad works too, except for choosing a seat by number.

## What it does

<img src="docs/images/generated.png" alt="A row of vehicles made from seeds: a buggy, a pickup, a van, a truck with four axles, a wheeled carrier and a tank" width="900">

- **Vehicles from a few numbers.** Buggy, pickup, van, 6×6 truck, 8×8 carrier and tank to start from.
  Change one, write your own, or take one from a seed.
- **Vehicles from a file**, with the place of every wheel: three wheels, ten, rear steering, half-tracks.
- **Wheels** with suspension, anti-roll bars, Ackermann steering, front, rear or all-wheel drive, locking
  differentials, traction control and anti-lock brakes. Steering asks for no more than the ground can give.
- **Tracks** that bend around every road wheel, steer by speed difference, and turn on the spot.
- **Friction** for asphalt, gravel, dirt, grass, mud, sand, snow, ice and what you add. Tires hold on a
  slope without creeping, and slide when asked for too much. Coarse treads hold better on soft ground.
- **Engine and gearbox**: torque curve, clutch, automatic gears, engine braking.
- **Exhaust, dust and smoke** by engine load, ground, speed and slip, in one draw call a vehicle.
- **Sound** worked out while it plays: cylinders that fire in turn, the length of the exhaust pipe, diesel knock,
  turbo or gas turbine, tires, and tracks that clatter link by link and growl from afar. No recordings.
- **Damage**: soot, dents, parts that fall off, thrown tracks, bare rims, a dead engine, and burnt wrecks without their turret.
  All of it is eight bytes to send.
- **Lights** that glow, are seen from afar and light the road; a lamp that was knocked off stays dark.
- **Seats** for driver, gunner, commander and passengers. Change them while driving; nobody gets out
  into a wall.
- **Turrets** that turn at their own rate, with recoil that rocks the vehicle, a machine gun beside the cannon, and more guns on top of them.
- **Roads** along a curve, banked in their bends, with markings and collision, and a helper that cuts
  your terrain to fit.
- **A player** who walks, drives and shoots, and **a driver** that follows a road by itself.

<img src="docs/images/traffic.png" alt="A 6×6 truck driving itself through a bend of a banked road between hills" width="900">

<img src="docs/images/dust.png" alt="An eight-wheeled carrier pulls away and leaves a trail of dust" width="900">

## Quick start

Copy `addons/roadwheel` into a Godot C# project. There is no plugin to enable. In a scene with a floor
and a light:

```csharp
using Godot;
using Roadwheel;

public partial class Main : Node3D {
  private Vehicle _truck = null!;

  public override void _Ready() {
    _truck = Vehicle.Create(Garage.Truck.Build());
    _truck.Position = new Vector3(0, 1, 0);
    AddChild(_truck);

    // Someone to drive it, with keys and a camera.
    AddChild(new Rider { Position = new Vector3(-3, 0, 0) });
  }
}
```

Without the `Rider`, whoever drives sets one thing: `_truck.Input = new VehicleInput(Drive: 1f, Steer: -0.2f);`

**Your own vehicle**

```csharp
var blueprint = Garage.Pickup with {
  Name = "Farm truck", Length = 5.6f, Mass = 2600f, PowerKw = 90f, Sag = 0.16f, Paint = Colors.DarkGreen,
};
var fromSeed = Garage.Random(seed: 42, BodyStyle.Tank);
```

**A vehicle as a file**

You say what kind of vehicle it is and where each wheel goes; springs, brakes, gears and hull follow
from that. This is a half-track:

```json
{
  "style": "truck",
  "name": "Half-track",
  "length": 6.4, "mass": 8500, "powerKw": 150,
  "wheels": [
    { "x": 1.02, "z": -2.3, "radius": 0.48, "width": 0.3, "steer": true },
    { "x": 0.98, "z": 0.3, "radius": 0.3, "width": 0.4, "track": true },
    { "x": 0.98, "z": 0.95, "radius": 0.3, "width": 0.4, "track": true },
    { "x": 0.98, "z": 1.6, "radius": 0.3, "width": 0.4, "track": true },
    { "x": 0.98, "z": 2.25, "radius": 0.3, "width": 0.4, "track": true }
  ]
}
```

```csharp
var halfTrack = VehicleConfig.Load("res://vehicles/half-track.json").Build();
```

<img src="docs/images/configs.png" alt="Five vehicles made from files: a trike, a loader with big front wheels, a half-track, a pickup with six wheels and a gun, and a flatbed truck" width="900">

<img src="docs/images/m1a1.png" alt="An M1A1 Abrams, made of a hundred or so parts in a file" width="445"> <img src="docs/images/lav-25.png" alt="A LAV-25" width="445">

<img src="docs/images/t-72b.png" alt="A T-72B" width="445"> <img src="docs/images/btr-80a.png" alt="A BTR-80A" width="445">

<img src="docs/images/m1126.png" alt="An M1126 Stryker with a machine gun that is aimed from inside" width="445"> <img src="docs/images/brdm-2.png" alt="A BRDM-2 with its small wheels between the large ones" width="445">

<img src="docs/images/m2-bradley.png" alt="An M2 Bradley with missiles beside its turret" width="445"> <img src="docs/images/bmp-2.png" alt="A BMP-2 with a missile on its turret" width="445">

<img src="docs/images/m109a6.png" alt="An M109A6 Paladin with its howitzer raised" width="445"> <img src="docs/images/2s3.png" alt="A 2S3 Akatsiya with its howitzer raised" width="445">

<img src="docs/images/mi-8.png" alt="A Mi-8 with its five blades and round windows" width="445"> <img src="docs/images/mi-24.png" alt="A Mi-24 with its two glass bubbles, stub wings, rockets and missiles" width="445">

<img src="docs/images/mh-6.png" alt="An MH-6 Little Bird on its skids, with a bench on each side" width="445"> <img src="docs/images/ka-60.png" alt="A Ka-60 with its tail rotor inside the fin" width="445">

<img src="docs/images/su-25.png" alt="A Su-25 with its flaps, rudder, elevators and air brakes out" width="445"> <img src="docs/images/su-25-a-10.png" alt="A Su-25 beside an A-10" width="445">

<img src="docs/images/f-16.png" alt="An F-16 with missiles on its wing tips" width="445"> <img src="docs/images/mig-29.png" alt="A MiG-29 with its two fins and an intake on either side" width="445">

<img src="docs/images/cars.png" alt="A pickup, a desert buggy, a Humvee with a machine gun and an M925 truck, with windows one can see through" width="900">

<img src="docs/images/damage.png" alt="The Abrams with a thrown track, soot and plates on the ground, and burnt out with its turret beside it" width="900">

[All settings](docs/config.md), and the files of all of these in [demo/vehicles](demo/vehicles).

**Your own surface**

```csharp
Surface.Mud.ApplyTo(field);                      // any physics body
vehicle.SurfaceAt = point => map.IsWet(point) ? Surface.WetAsphalt : null; // or by place
```

**A road, and something that drives on it**

```csharp
var path = new RoadPath([new(0, 0, 0), new(60, 2, -40), new(140, 0, -30)]);
AddChild(Road.Create(path, RoadStyle.Asphalt));

var bed = new RoadBed();                         // then use bed.Height(x, z, natural)
bed.Add(path, RoadStyle.Asphalt);                // for every point of your terrain

var driver = new RoadDriver(path) { Cruise = 16f, Lane = 1.7f };
vehicle.Input = driver.Drive(vehicle);           // every physics tick
```

## Multiplayer

Roadwheel sends nothing by itself, but everything a server that decides needs is there. More in
[docs/multiplayer.md](docs/multiplayer.md).

- **Input** is small: 6 bytes a tick for a driver (`VehicleInput`), 5 for a gunner (`GunInput`).
- **Seats and shots** are asked for: `Crew.Allow` and `Vehicle.AllowFire` can refuse.
- **Other players** see a vehicle with `DisplayOnly`. It is not simulated, but follows poses of about 50
  bytes and smooths over late and lost ones.
- **The driver** does not wait for the server: `Prediction` puts the vehicle right without a jerk.
- **Someone who joins** gets the whole state, a few hundred bytes: `Vehicle.Capture()` and `Restore()`.
- **A server** needs no meshes: `Vehicle.Create(spec, visuals: false)`.

## Figures

From the tests (`tools/test.sh figures`), on dry asphalt:

| | 0–50 km/h | Top speed | 50–0 km/h | Turning circle |
|---|---|---|---|---|
| Buggy | 3.1 s | 153 km/h | 14.8 m | 6.9 m |
| Pickup | 3.1 s | 173 km/h | 11.0 m | 11.0 m |
| Van | 4.6 s | 151 km/h | 10.8 m | 10.6 m |
| Truck 6×6 | 8.8 s | 95 km/h | 12.7 m | 15.8 m |
| Carrier 8×8 | 9.3 s | 105 km/h | 12.7 m | 15.2 m |
| Tank | 10.2 s | 69 km/h | 11.2 m | on the spot |

Sixty driving vehicles, ten of them tanks, take about 2.2 ms of a tick on a flat floor in an optimized
build, plus 0.9 ms in the physics engine, on a desktop PC and without visuals. Parked ones fall asleep
and cost next to nothing. Driving makes almost no garbage.

## How real is it?

The forces are worked out from real quantities: masses, spring rates, torque, friction coefficients.
The presets are guesses at typical vehicles, and none was compared with a measured one. What is
simplified:

- A wheel touches the ground at one point, found with up to three rays, so it has no width.
- Tires do not heat up, wear or lose pressure, and ground does not deform.
- Tracks have grip only under their road wheels, and are never thrown.
- The gearbox and differentials are simple, and there is no manual shifting.
- Suspension moves straight up and down.

**Not there yet:** aircraft, trailers, damage, crossings between roads, and vehicles you can
edit in the inspector.

## Tests

`tools/test.sh` builds and runs all of them in a few seconds. They cover each preset on flat ground
and slopes, 200 generated vehicles, the example files, laps on a road, seats, getting in and out, and two machines
with a bad line between them.

## License

[0BSD](LICENSE): do what you want with it, without having to name anybody.

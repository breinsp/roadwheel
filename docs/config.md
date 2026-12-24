# Vehicles as files

A file is JSON; comments and a comma after the last entry are fine. Only `style` is required. Whatever
is left out comes from the preset of that style.

```json
{
  "style": "buggy",
  "name": "Trike",
  "mass": 480, "powerKw": 40, "topSpeed": 28,
  "wheels": [
    { "x": 0, "z": -1.55, "radius": 0.33, "steer": true },
    { "x": 0.85, "z": 0.95, "radius": 0.42, "drive": true }
  ]
}
```

```csharp
Blueprint trike = VehicleConfig.Load("res://vehicles/trike.json");
AddChild(Vehicle.Create(trike.Build()));
```

`Load` checks the vehicle too. A misspelled name, a car without a driven wheel or a wheel that would
carry nothing is a `FormatException` that says so. `VehicleConfig.Parse` takes text instead of a path,
and `VehicleConfig.Write` turns any blueprint, for example one from a seed, into a file to start from.

To try things, start the demo, change a file in `demo/vehicles` or add one, and press **L**.

## Directions

Meters, from the middle of the vehicle on the ground: `x` to the right, `y` up, `z` to the back. The
front is negative `z`.

## Wheels

Without `wheels`, `axles` wheels a side are spread over the length. With it, every wheel is where the
list says, and `axles`, `steeredAxles` and the vehicle's own `drive` do nothing.

| | | Default |
|---|---|---|
| `x`, `z` | middle of the wheel | 0 |
| `mirror` | put it on the other side too; no effect at `x` 0 | true |
| `radius`, `width` | m | `wheelRadius`, `wheelWidth` |
| `steer` | turns with the steering; wheels at the back turn the other way | false |
| `drive` | driven by the engine | false |
| `track` | runs in the track of its side, which is driven | false |
| `brake` | | true |
| `handbrake` | | true, unless it steers |
| `sag` | how far the weight presses its spring in, m; more is softer | `sag` |
| `travel` | how far it can move up and down, m; more than `sag` | `travel` |

- It takes three wheels that are not in one line, and one that drives. Without a track, one must steer.
- A track needs two wheels on each side. With tracks and no steered wheel, it steers like a tank.
- Springs are chosen for the weight on each wheel, so it stands level however uneven the wheels are.
- Steering at speed and brakes are held back on narrow, short or high vehicles, and on three wheels,
  which would fall over otherwise. That is no guarantee: a light one with a strong engine can still spin
  and roll at full throttle in a bend. Less `powerKw`, `height` or `grip`, or `tractionControl`, helps.

## The vehicle

| | |
|---|---|
| `style` | `buggy`, `pickup`, `van`, `truck`, `armored` or `tank` |
| `name` | |
| `length`, `width`, `height`, `clearance` | the hull, m; `clearance` is the gap below it |
| `mass` | kg |
| `powerKw`, `redlineRpm`, `gears` | engine and gearbox |
| `engine`, `cylinders`, `turbo` | how it sounds: `petrol`, `diesel` or `turbine`; by default by `redlineRpm` and `powerKw` |
| `topSpeed` | what the highest gear is made for, m/s |
| `axles`, `steeredAxles`, `drive` | without `wheels`; `drive` is `front`, `rear` or `all` |
| `wheelRadius`, `wheelWidth`, `sag`, `travel` | for wheels that do not say otherwise |
| `balanceZ` | where the weight is, along `z`; by default in the middle of the wheels |
| `damping` | 0 keeps bouncing, 1 does not bounce at all |
| `grip` | 1 is a normal tire |
| `tread` | 0 is a road tire, 1 a coarse one: a little less on asphalt, much more on grass and mud |
| `diffLock`, `tractionControl` | 0 to 1; true or false |
| `antiLock` | lets go of a brake before its wheels lock, so that it still steers; true or false |
| `coastBrake` | share of the brakes that is on while no pedal is pressed, 0 to 1 |
| `steerAssist` | how firmly the steering corrects pushing straight on and sliding out, 0 to 3; 0 is none |
| `maxSteerDegrees` | |
| `passengers` | seats besides the crew |
| `gunCaliber` | mm; 0 is no turret |
| `turretAt` | `[x, y, z]`, if not where the style puts it |
| `paint` | `"#4a5d23"` |
| `exhausts` | pipes, if not those of the style: `[{ "place": [x, y, z], "direction": [0, 0, 1], "radius": 0.05 }]`; `[]` is none |
| `engineAt` | `[x, y, z]`, where it smokes when damaged |

## A hull and seats of your own

`parts` replaces the hull of the style with blocks, and `seats` its seats. See
[flatbed.json](../demo/vehicles/flatbed.json).

| Part | |
|---|---|
| `center`, `size` | `[x, y, z]`, m |
| `color`, `roughness` | |
| `top` | `[x, z]`, size of the upper side relative to the lower one |
| `lean` | how far the upper side is moved back, m |
| `solid` | collides |

| Seat | |
|---|---|
| `name` | |
| `role` | `driver`, `gunner`, `commander` or `passenger` |
| `eye` | where the camera is |
| `door` | where one gets in and out |
| `turret`, `aims` | 0 for a seat in the turret, true for the one that aims it |

`eye` is relative to the turret's `turretAt` for a seat in the turret.

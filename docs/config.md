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
| `skid` | not a wheel but a spot of a skid that rests on the ground there. It never turns and is not drawn: `parts` show the skid | false |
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
| `style` | `buggy`, `pickup`, `van`, `truck`, `armored`, `tank`, `helicopter` or `plane` |
| `name` | |
| `length`, `width`, `height`, `clearance` | the hull, m; `clearance` is the gap below it |
| `mass` | kg |
| `powerKw`, `redlineRpm`, `gears` | engine and gearbox |
| `engine`, `cylinders`, `turbo` | how it sounds: `petrol`, `diesel` or `turbine`, and for fighters `turbofan` (one large engine) or `twinTurbofan`; by default by `redlineRpm` and `powerKw` |
| `growl` | 0 to 1, a deeper and rougher engine: it fires in uneven pairs |
| `topSpeed` | what the highest gear is made for, m/s |
| `climbs` | the slope it can climb, on grass: 0.6 rises 6 m over 10 m; if `gears` are too high for that it gets a low one more, for hills only; 0.6 by default where every wheel or belt drives |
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
| `rims` | color of the wheels inside the tires |
| `track` | where the ends of the tracks are: `{ "idler": [z, y], "sprocket": [z, y], "radius": 0.36 }` |
| `passengers` | seats besides the crew |
| `gunCaliber` | mm; 0 is no turret |
| `turretAt` | `[x, y, z]`, if not where the style puts it |
| `paint` | `"#4a5d23"` |
| `exhausts` | pipes, if not those of the style: `[{ "place": [x, y, z], "direction": [0, 0, 1], "radius": 0.05 }]`; `[]` is none |
| `engineAt` | `[x, y, z]`, where it smokes when damaged |

## A rotor

With the style `helicopter` a vehicle flies. No wheel of it has to drive or steer. How much it can lift
follows from `powerKw` and the size of the rotor, and `topSpeed` is what it reaches leaning forward as far
as it does. `rotor` changes what does not fit:

```
"rotor": { "hub": [0, 3.76, -2.35], "radius": 8.18, "blades": 4, "tailHub": [0.36, 3.45, 7.5], "tailRadius": 1.68 }
```

| | | Default |
|---|---|---|
| `hub` | where the blades meet, `[x, y, z]` | above the cabin |
| `radius`, `chord` | length and width of a blade, m | from `length` |
| `blades`, `tailBlades` | | 4 |
| `tailHub`, `tailRadius` | the small rotor; a radius of 0 is none | at the end |
| `tailAngle` | degrees between the two blades of a pair, if the pairs at the tail cross like scissors, as on an AH-64 | even |
| `gears` | what notes its gears make at full speed, Hz, up to four, the deepest first | from its size |
| `tilt`, `bank` | how far it leans to speed up, and into a bend at speed, degrees | 20, 38 |
| `climbRate`, `sinkRate` | m/s | 9, 8 |
| `turnRate` | on the spot, degrees per second | 50 |
| `pitchRate`, `rollRate` | how fast it leans while the pilot holds it himself, degrees per second | 32, 48 |

The weight should be just below the rotor: set `balanceZ`.

## Wings

With the style `plane` it needs a runway, and flies. No wheel of it drives. `powerKw` is only for its sound; how
fast it is follows from `topSpeed`, and how fast it gets there from its thrust. `wings` changes what does not fit:

```
"wings": { "area": 47, "span": 17.53, "thrust": 80.6, "spool": 4, "maxLoad": 6, "rollRate": 110, "pitchRate": 40 }
```

| | |
|---|---|
| `area`, `span` | m² and m |
| `thrust` | of all engines together, kN |
| `burner` | true for a flame behind it at full power |
| `spool` | seconds from idling to full power |
| `maxLoad` | how hard it can pull, as a multiple of its weight |
| `rollRate`, `pitchRate` | degrees per second |
| `stall` | how steeply the air may meet the wings, degrees |

The weight should be just ahead of the main wheels: set `balanceZ`. See [a-10.json](../demo/vehicles/a-10.json),
[su-25.json](../demo/vehicles/su-25.json), and [f-16.json](../demo/vehicles/f-16.json) and [mig-29.json](../demo/vehicles/mig-29.json) for fighters.

## A hull and seats of your own

`parts` replaces the hull of the style, `details` adds to it, and `seats` replaces its seats. See
[flatbed.json](../demo/vehicles/flatbed.json) for a simple one, and [m1a1.json](../demo/vehicles/m1a1.json),
[t-72b.json](../demo/vehicles/t-72b.json), [lav-25.json](../demo/vehicles/lav-25.json), [btr-80a.json](../demo/vehicles/btr-80a.json), [m1126.json](../demo/vehicles/m1126.json), [mh-6.json](../demo/vehicles/mh-6.json), [ka-60.json](../demo/vehicles/ka-60.json) and [brdm-2.json](../demo/vehicles/brdm-2.json) for real vehicles with everything on them,
[m109a6.json](../demo/vehicles/m109a6.json) and [2s3.json](../demo/vehicles/2s3.json) for howitzers that aim at the sky, and
[humvee.json](../demo/vehicles/humvee.json) or [uaz-469.json](../demo/vehicles/uaz-469.json) for a hollow cab with an inside.

| Part | |
|---|---|
| `center`, `size` | `[x, y, z]`, m |
| `color`, `roughness` | `"paint"`, or no color, is the paint of the vehicle; below 0.3 it shines like glass. `"#10181e60"`, with two more digits, is a window one can see through |
| `shade` | darker below 1, lighter above |
| `round` | sides of a cylinder that stands upright, instead of a block |
| `outline` | its shape from above, as `[x, z]` from the center; convex. Of `size`, only the height counts |
| `turn` | degrees around x, y and z, z first |
| `mirror` | the same on the other side |
| `repeat`, `step` | how many in a row, and `[x, y, z]` from one to the next |
| `top` | `[x, z]`, size of the upper side relative to the lower one |
| `lean` | how far the upper side is moved back, m |
| `solid` | collides |
| `hidden` | is not drawn; with `solid`, what a cab of thin walls collides with |
| `loose` | comes off when the vehicle is damaged |
| `lamp` | `"head"` or `"tail"`: shines while the lights are on. Of the hull only, not of a turret |
| `gear` | goes in with the wheels, on something with wings |
| `moves` | moves with the controls, on something with wings: [see below](#rudders-ailerons-and-flaps) |

### Rudders, ailerons and flaps

`"moves": { "roll": 20 }` makes a part turn about its front edge, by up to so many degrees: `roll` for an aileron,
`pitch` for an elevator, `yaw` for a rudder, `flaps` for what comes out when it is slow, and `brake` for an air brake.
The rear edge goes the way that has the effect, and a mirrored part the other way where that is right. A part can do
several of these. A negative number turns it around: two halves of an aileron with `"brake": 45` and `"brake": -45` open
like a mouth. They are there to be seen; how it flies follows from `wings`.

With `"turn": [0, 0, 90]` an `outline` becomes a side view: its first number is up, its second back, and
`size` y is the width. With `"turn": [90, 0, 0]` a `round` part points along the vehicle.

| Seat | |
|---|---|
| `name` | |
| `role` | `driver`, `gunner`, `commander` or `passenger` |
| `eye` | where the camera is |
| `door` | where one gets in and out |
| `turret`, `aims` | 0 for a seat in the turret, true for the one that aims it. For another gun, its number: see [below](#more-guns) |
| `pose` | `sitting`, `standing` or `inside`, which is out of sight |
| `facing` | degrees to the left of ahead: 90 for a bench on the right, 180 for backwards |
| `outside` | true for a bench or a step outside of the hull, with nothing in front of whoever sits there |
| `floor` | m that the feet are below the eyes, 1.05 if not given |
| `hands` | the middle of the wheel, or of the grips of a gun |
| `onHull` | true for one who aims a gun from the hull, and does not turn with it. `eye` and `hands` are then from the vehicle |

`eye` and `hands` are relative to the turret's `turretAt` for a seat in the turret, or to the `place` of another gun. The last five are for a game that
shows who sits there; the addon draws nobody.

## A turret of your own

`turret` changes the one that `gunCaliber` makes. Everything in it is optional.

| | |
|---|---|
| `parts` | instead of its own, from `turretAt` |
| `gun` | where the gun tilts, from `turretAt` |
| `gunParts` | what tilts with it, from `gun`, instead of a plain barrel |
| `barrelLength`, `barrelRadius` | from `gun` to the muzzle, m; the shot and its smoke come from there |
| `reload` | seconds between shots |
| `rate` | `[side, up]`, degrees per second |
| `pitch` | `[lowest, highest]`, degrees |

## More guns

`guns` is a list of guns besides the one of the turret, for example `[{ "coaxial": true, "caliber": 7.62, "place": [0.3, 0, -0.8] }]`.
They have the numbers 1, 2 and so on, or start at 0 on a vehicle without a turret. A vehicle can have four guns in all.

| | |
|---|---|
| `caliber` | mm; how hard it kicks, and what is not given below, follows from it |
| `coaxial` | beside the main gun, and points where that points. Whoever aims that one has a second trigger for it |
| `onHull` | on the hull, although there is a turret |
| `secondOf` | the number of another gun: whoever aims that one has a second trigger for this one, wherever it is. There can be several of them; `GunInput.Other` says which. One that can turn by itself, like the missiles of [m2-bradley.json](../demo/vehicles/m2-bradley.json) and [bmp-2.json](../demo/vehicles/bmp-2.json), goes where they aim |
| `apart` | there are two of them, this far apart (m), that fire in turn |
| `recoil` | push of a shot, N·s: 0 for rockets |
| `place` | where it turns, from `turretAt`, or from the vehicle for one on the hull. For a coaxial one its muzzle, from where the main gun tilts |
| `gun` | where it tilts, from `place` |
| `barrelLength` | from there to the muzzle, m |
| `reload` | seconds between shots |
| `rate`, `pitch` | `[to the side, up]` in degrees per second; `[lowest, highest]` in degrees |
| `arc` | how far it turns to either side, degrees; 180 is all the way round. 0, with twice the same `pitch`, is fixed: whoever steers aims it |
| `parts`, `gunParts` | what turns, and what tilts with it |

A seat with its number as `turret` and `"aims": true` aims it. [m1a1.json](../demo/vehicles/m1a1.json) has one beside the cannon, one for the
commander and one for the loader. [ah-64.json](../demo/vehicles/ah-64.json) has one under the nose, rockets for the pilot and missiles for the
gunner's second trigger.

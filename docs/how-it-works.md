# How it works

```
Blueprint ──Build()──▶ VehicleSpec ──▶ Vehicle (RigidBody3D)
a few numbers          all numbers       ├─ VehicleSim    forces, no nodes
                                         ├─ Crew          who sits where
                                         ├─ TurretSim     where the guns point
                                         └─ VehicleModel  what one sees
```

## A tick

1. `Vehicle` casts the rays of each wheel and writes what they hit into `VehicleSim.Contacts`.
2. `VehicleSim.Step` cuts the tick into eight steps. In each it works out engine, tires and springs,
   and moves its own copy of the body's velocity.
3. The sum of all forces goes to the rigid body as one impulse. The physics engine does the rest:
   gravity, collisions, moving the body.

The steps are what keeps it stable. A tire is stiff and a wheel is light; at 60 ticks a second the two
would shake each other apart. The wheel's speed is also solved implicitly, with the tire's push at the
end of the step instead of the one at its start.

`VehicleSim` knows no nodes. The tests run it on an endless plane, far faster than real time.

## Edges

A ray sees a curb all at once: from one tick to the next the ground is 12 cm higher. A round wheel would
climb it. So each wheel knows what compression to expect if the ground goes on as before, and whatever
the rays find beyond that is taken off again and fades over about the wheel's radius of travel. The
hull's own movement is not delayed, because springs that react late make a vehicle bounce. For a
moment the wheel dips into the edge. A wheel that loses the ground drops at a limited speed.

## Tires

The patch of rubber on the ground bends. That bend is the state of the tire, `BendLong` and `BendSide`:

- It grows with the speed at which the tire moves over the ground.
- It relaxes as the wheel rolls and new rubber arrives, over the *relaxation length*.
- The force follows the bend: steep at first, flat at the peak.
- At the peak the patch lets go and slides, with less grip the faster it slides.

While rolling, this gives the well-known curve of force over slip. Standing still, nothing relaxes and
the tire is a spring, so a parked vehicle stays where it is. Braking and steering share one bend and
one limit, so a locked wheel does not steer.

## Steering

Full steering is not an angle but a circle: the tightest one that the ground under the wheels allows at this
speed. Wheels turned further than that would only slide. `SteerAssist` then compares how fast the vehicle turns
with how fast it should. If it pushes straight on, the wheels turn further, but never past the angle at which
their tires grip best; if its back comes around, they turn against it. Tracks do the same with their speeds.

## Tracks

A track is one turning thing with many contacts. Its road wheels are springs and tires like any others,
but share the belt's speed. The steering gear takes torque from one belt and gives it to the other
until their speeds differ as much as the turn needs. Turning then has to drag the road wheels sideways,
which is why a tank slows down in a tight turn.

The visible belt is laid around the wheels every tick: an outer tangent from each to the next, an arc
around it where the belt bends inward.

## Flying

A rotor pushes along the up axis of its vehicle and does nothing else. To go forward a helicopter has to
lean forward, and to stop it has to lean back. The push goes with the square of the rotor's speed, which
takes some seconds to build up, and is a quarter stronger just above the ground.

A stabilizer does what makes real ones hard to fly. From `Climb`, `Drive`, `Side` and `Steer` it works out
how fast to rise and where the top of the rotor should point, and turns the body there. Left alone it stops
and holds its height. At speed, `Side` and `Steer` both fly a bend: it leans as much as it turns, so it does
not slide sideways. The last meters down are slower by themselves, for which it looks at the ground below.

With `VehicleInput.Free` the pilot holds it himself. `Drive`, `Side` and `Steer` then say how fast it pitches, rolls and
turns, and when he lets go it stays as it leans. A slight lean costs no height, a steep one does. What air comes
through the rotor from below carries it better and what comes from above worse, which ends a climb or a fall and, at
speed, makes it fly to where its nose points: pulled up it climbs and slows down, pushed down it dives. Its tail turns it
into the wind, so leaning is enough for a bend. Leaning further than 55 degrees it answers less and less, so nobody turns
it over. An auto-hover is only this one switch: without `Free`, the stabilizer brings it level and to a stop.

Without an engine the air from below turns the rotor, enough to come down at about 8 m/s. Without anybody in
the pilot's seat the engine is off, so a helicopter that is left in the air comes down that way too.

Wings lift with the square of the speed and with how steeply the air meets them, up to an angle at which they
stall. Lift costs drag, so a tight bend costs speed. `Drive` moves a throttle lever that stays where it is put; at
zero, more of the same brakes. `Climb` pulls, no harder than the wings and the pilot bear, `Side` rolls, and with
hands off the wings come level, unless `Free` is set. The flaps set themselves, so that level flight needs no pulling, on its back neither, and the wheels go
in and out by themselves. `VehicleSim.Toward` works out the controls that bring the nose to a direction, which is
how a mouse or a computer flies one.

`VehiclePart.TailRotor` and `VehiclePart.Rotor` can break. Without the small one it turns against its main rotor,
fast on the spot and little at speed. A broken main rotor carries a bit less than the weight.

## Blueprints

`Blueprint.Build` turns wishes into parts:

| From | comes |
|---|---|
| weight per wheel and `Sag` | spring stiffness |
| stiffness, weight and `Damping` | dampers |
| `TopSpeed` and `RedlineRpm` | the highest gear; the others are spread below it |
| weight, power and `Climbs` | a low gear for hills, if the others are too high for that slope |
| `PowerKw` | torque curve, engine inertia, clutch |
| grip and load | brakes that can just lock the wheels |
| length, wheels and `Axles` | where the axles go, and the hull around them |

`Garage.Random` changes the proportions of a preset together, so that a longer truck is heavier, has
more power and gets another axle once there is room.

## Conventions

Meters, kilograms, seconds, newtons and radians. Forward is -Z and right is +X. A vehicle's origin is
on the ground below its middle when it is at rest. Steering and curvature are positive to the right.

## Lights

`vehicle.Lights = true` switches them on. The lamps glow, their glare is seen from afar, and two beams light what is ahead.
The hulls of the styles have lamps; in a file, `"lamp"` makes a part one. `HasLights` says whether there are any. A lamp that
has come off stays dark, and so does a wreck.

- Like the damage, the lights are not part of a pose: tell the other players when they change.
- The beams cost the graphics card something. With many vehicles about, set `vehicle.Model.Lights.Beams` to false for those far away.
- `VehicleLights.Visibility` is how far one can see through the air, in meters. In fog, the glare fades with it.

## Damage

`VehicleDamage` says what is broken: how worn the vehicle is, tires, tracks, turrets, guns, the engine, and whether it is a
wreck. It is a small value; `ToBits` puts it into eight bytes. `vehicle.Break(damage)` makes it so, for a vehicle that is
simulated and for one that is only shown.

- What a hit breaks is up to you. `VehicleDamage.PartAt` says what is behind the place that was hit:

```csharp
var (part, index) = VehicleDamage.PartAt(vehicle.Spec, vehicle.ToLocal(hit), vehicle.Turrets[0].Yaw);
vehicle.Break((vehicle.Damage with { Wear = 0.5f }).With(part, index));
vehicle.Break(vehicle.Damage.Wrecked(vehicle.Spec, turretsOff: true));
```

- **Wear** shows in six steps: soot, dents, and loose parts (`"loose"` in a file) that fall off. Always the same ones, so all
  players see the same vehicle. Another thread works out these shapes when the first vehicle of a kind is made, so a hit does not
  stop the picture. Until a shape is used it waits in memory.
- **Without its engine** it only rolls. **A track that came off** pulls no more, and the wheels it ran on dig in. So the
  vehicle turns about that side and gets nowhere, whichever way it is steered. **Without a tire** a wheel sinks onto its rim
  and hardly grips.
- **A wreck** explodes, burns for a while and is charred, with its barrel down. A turret that is blown off lands in about the same
  place for everybody, and lies there already for someone who joins later (`Break(damage, sudden: false)`).
- `Break(VehicleDamage.None)` mends everything.

What lies around is only to look at: nothing collides with it. `Wreckage.GroundMask` says what it falls on. Vehicles made from
the same spec share their worn and burnt meshes, which a thread works out ahead once the first of them is in a world.

## Exhaust, dust and smoke

`vehicle.Model.Effects` keeps up to 200 puffs and draws them as one mesh, solid balls with flat faces that take the light
of the scene. Without puffs nothing is drawn, and far from the camera none are made (`VehicleEffects.SeenFrom`).

- **Exhaust** comes out of the pipes in the spec while somebody is at the wheel, more and darker with the engine's load. Set
  `vehicle.Running` if your engines start by other rules.
- **Dust and drops** are up to the ground: every `Surface` has a `Spray` with a color, an amount, and a weight from dust that hangs to
  water that falls. For rain, return surfaces with another one from `SurfaceAt`: `Surface.Dirt with { Spray = ... }`.
- **Damage** and **Fire**, from 0 to 1, follow the vehicle's damage. You can set them yourself after that.
- `VehicleEffects.Wind` is where it all drifts.

`Vehicle.Create(spec, effects: false)` makes a vehicle without any. A vehicle that is only shown has them too; the load of its
engine is part of its pose.

## Sound

`VehicleVoice` makes the sound, sample by sample, from the speed of the crankshaft, the load, the speed over the ground and what the
ground is. Each cylinder that fires pushes a pulse into its exhaust pipe. The pulse runs to the open end and is thrown back upside
down, so a long pipe sounds deeper than a short one. No two cylinders are equally strong, and they burn less evenly when the pedal is
up. Diesels knock, turbos follow the load with a delay, and a turbine whines and roars instead of firing.

Half of what one hears of an engine is not its beat. Gas tears as it rushes out, valves and gears strike the block, which rings at
six frequencies, and the fan and the intake hiss. No two strokes are alike in time or strength. How much of each there is was set by
measuring recordings of trucks, a car and a tank with a gas turbine: the share of each third of an octave, how sharp the peaks are,
and how much one turn of the camshaft resembles the next.

What runs on tracks has a sound of its own on top (`TrackVoice`). Each link of both belts falls on the ground as a soft burst of noise, some hundredths of a
second long. In recordings of an Abrams and of older tanks these bursts come evenly and are about as loud as each other. At a crawl one can count them, and
at speed they are a quick beat. A few that are louder than the rest rattle, and anything in them that rings or squeals sounds wrong, above all under the brakes. So the noise is coloured by
eight wide bands, none of which is a note. The final drives hum, and below that the ground rumbles in time with the links and the engine growls. That is what carries: the heavier it is, the
farther it is heard: 2.2 km for the lightest, 4 km for a battle tank. Inside, the engine is behind a wall and the links beat below the feet.

A rotor gives a short blow as each blade passes, no two alike, in a rush of air that never dies away between them, much as in recordings. It slaps when it comes down through its own wake or
flies a tight bend. The small one hums. The blades hit harder the more they carry and the faster it flies. Pulled up hard, they slow down for a
second until the turbines have caught up, and all that turns with them gets lower. A small helicopter has smaller, faster gears
and is heard at 4 km instead of 6, and a fan in the tail hums high. `RotorVoice` makes all of this.

In its cockpit a helicopter sounds different, not only muffled: the beat comes through the frame, deep, gears and turbines sing overhead, and the
air rushes along the glass the faster it flies. What is loose rattles as it leaves its own wash, brakes hard or comes down steeply. How strongly all of
it beats, and how much there is of each octave, follows a recording made in one.

A jet roars deep, more than in proportion to its power, and crackles at full power.

A fighter (`TurbofanVoice`, by `"engine": "turbofan"` or `"twinTurbofan"`) is sharper: the fan howls ahead of it and buzzes at full power, as the tips of its
blades are faster than sound, and the gas behind it tears and crackles. Its burner lights with a thud and is so deep that the air leaves
it alone: one hears it at 14 km. Two engines never turn at quite the same speed, so they swell and fade against each other.

In its cockpit (`JetCabin`) the roar stays behind and only growls through the frame. The turbines sing over it, two of them, never quite in tune, and
the air rushes along the canopy, more than anything else once it is fast. In a hard turn, near a stall or behind its air brakes, the air leaves the wings in lumps,
a dozen a second, that shake the frame and rattle what is screwed to it. No recording was at hand to measure this one against.

A sound takes its time to arrive, 343 m each second (`SoundPath`). It is kept for as long as it is on its way, and comes from where the
vehicle was when it made it. Since the way gets shorter and then longer, the pitch falls as it goes by. The air swallows the high tones
first, so a jet 8 km away is a rumble. Its fan sings ahead of it and its gas roars behind it, so it is loudest after it has passed. Wind
makes it swell and fade the farther away it is, and the ground throws it back a moment later, which sounds like a sweep through a pipe.
Whoever sits in it, or follows it closely, hears it as it is made. Fighters can be heard at 14 km, other jets at 10 km, helicopters at 6 km and others at 400 m.

Tracks are a layer of their own over the engine: links that fall evenly, wheels that rumble over the joints, and steel that scrapes in a bend.
To turn, a tracked vehicle speeds up its engine, on the spot with the clutch open.

The sound is made 0.12 s ahead, by one thread for all vehicles, which goes on while the picture stands still: for up to 1.5 s it takes each
vehicle to go on as it did. On a computer that is too slow for that it is made up to 0.35 s ahead for a while (`VehicleSound.Gaps` counts).

`vehicle.Sound` plays it. It is an `AudioStreamPlayer3D`, so bus and volume are set there; `Reach` is how far it can be heard
and `Falls` how quickly it gets quieter. `Muffled` is for a listener in a closed cab, or in the cockpit of what flies. The loudest 12 vehicles can be heard (`VehicleSound.Most`), and their sound is made on other threads.

`engine`, `cylinders` and `turbo` in a vehicle's file change it. `tools/test.sh listen` drives each preset for 24 seconds and writes
what that sounds like to `artifacts/voices`, and lets a jet and a helicopter fly by.

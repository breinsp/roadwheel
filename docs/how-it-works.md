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

## Blueprints

`Blueprint.Build` turns wishes into parts:

| From | comes |
|---|---|
| weight per wheel and `Sag` | spring stiffness |
| stiffness, weight and `Damping` | dampers |
| `TopSpeed` and `RedlineRpm` | the highest gear; the others are spread below it |
| `PowerKw` | torque curve, engine inertia, clutch |
| grip and load | brakes that can just lock the wheels |
| length, wheels and `Axles` | where the axles go, and the hull around them |

`Garage.Random` changes the proportions of a preset together, so that a longer truck is heavier, has
more power and gets another axle once there is room.

## Conventions

Meters, kilograms, seconds, newtons and radians. Forward is -Z and right is +X. A vehicle's origin is
on the ground below its middle when it is at rest. Steering and curvature are positive to the right.

## Exhaust, dust and smoke

`vehicle.Model.Effects` keeps up to 240 puffs and draws them as one mesh, soft balls that face the camera and take the light
of the scene. Without puffs nothing is drawn, and far from the camera none are made (`VehicleEffects.SeenFrom`).

- **Exhaust** comes out of the pipes in the spec while somebody is at the wheel, more and darker with the engine's load. Set
  `vehicle.Running` if your engines start by other rules.
- **Dust and drops** are up to the ground: every `Surface` has a `Spray` with a color, an amount, and a weight from dust that hangs to
  water that falls. For rain, return surfaces with another one from `SurfaceAt`: `Surface.Dirt with { Spray = ... }`.
- **Damage** and **Fire** are yours to set, from 0 to 1.
- `VehicleEffects.Wind` is where it all drifts.

`Vehicle.Create(spec, effects: false)` makes a vehicle without any. A vehicle that is only shown has them too; the load of its
engine is part of its pose.

## Sound

`VehicleVoice` makes the sound, sample by sample, from the speed of the crankshaft, the load, the speed over the ground and what the
ground is. Each cylinder that fires pushes a pulse into its exhaust pipe. The pulse runs to the open end and is thrown back upside
down, so a long pipe sounds deeper than a short one. No two cylinders are equally strong, and they burn less evenly when the pedal is
up. Diesels knock, turbos follow the load with a delay, and a turbine whines and roars instead of firing.

`vehicle.Sound` plays it. It is an `AudioStreamPlayer3D`, so bus, volume and distance are set there. `Muffled` is for a listener in a
closed cab. The nearest 12 vehicles can be heard (`VehicleSound.Most`), and their sound is made on other threads.

`engine`, `cylinders` and `turbo` in a vehicle's file change it. `tools/test.sh listen` drives each preset for 24 seconds and writes
what that sounds like to `artifacts/voices`.

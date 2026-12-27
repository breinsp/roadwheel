# Multiplayer

Roadwheel has no networking code: how bytes travel is up to the game. It has what goes into them, and
what to do with them. All of it is made for one machine that decides, called the server here, and a
fixed physics tick.

## Who runs what

| Machine | The vehicle there |
|---|---|
| Server | simulates, with the inputs of the players |
| The driver's | simulates too, with its own input at once, and is put right by a `Prediction` |
| Everybody else's | `DisplayOnly = true`, follows the server's poses |

`DisplayOnly` can change at any time. A vehicle that is taken over at speed keeps its speed.

## Inputs

```csharp
var input = new VehicleInput(drive, steer).Rounded();   // as the server will read it
vehicle.Input = input;
input.Write(packet);                                    // VehicleInput.ByteSize bytes
```

Number the inputs, and send the last ten or so each time: then a lost packet does not matter. `Read`
never gives values outside the limits, whatever the bytes are.

A gunner has a `GunInput`: a direction in the world, the trigger, and a second one for the gun beside it. `vehicle.Operate(turret, input)`
applies it. The server has to check that the sender sits in that seat.

## Poses

A `VehiclePose` is what one sees: place, speed, steering, wheels, tracks, turrets, engine. It takes 46 to
63 bytes for the presets. The server reads one each tick, or every few ticks, and sends it with the
number of the tick:

```csharp
vehicle.ReadPose(pose);
pose.Write(packet);                                     // pose.ByteSize bytes
```

Everybody else hands it on, and that is all:

```csharp
vehicle.Timeline.Push(tick, packet);
```

The `Timeline` plays them a little late, so that there is nearly always one on either side. `Delay` says
how much, in ticks: 3 by default, more for a worse connection or fewer poses. If none come it goes on
straight for `Coast` ticks and then waits. Old, doubled and damaged poses are dropped.

A vehicle that is only shown pushes others aside, but nothing pushes it.

## The driver

```csharp
var prediction = new Prediction(vehicle);

// Each tick, after the physics step that used input number n:
prediction.Record(n);

// When the server says where the vehicle was after it had used input number n:
prediction.Correct(n, packet);
```

A character can be put back to where the server had it and simulated again for the inputs since. A rigid
body cannot, short of simulating the whole world again. So the vehicle is moved, now, by as much as it
was off then. A wrong place or heading stays wrong until it is put right, but tires end a wrong slide or
spin within a few ticks; both are taken into account.

With 10 % of the packets lost and 170 to 270 ms there and back, the tests see corrections of up to 2 cm
in normal driving, and 15 cm after a push the driver's machine knew nothing about. `prediction.Error` has
the last one. The body moves at once. To hide larger ones, have each answer put right only a share of it:
`new Prediction(vehicle) { Eases = 0.12f }` turns a jump of a meter into a slide of about half a second. How fast the
vehicle goes is still put right at once, and so is a place too far away to have slipped there.

Turrets that nobody aims on this machine follow the server's.

## Seats and shots

```csharp
vehicle.Crew.Allow = (who, from, to) => SameSide(who) && (from >= 0 || IsNear(who));   // -1 is outside
vehicle.AllowFire = (turret, gunner) => ammunition > 0;
```

Both are asked on the server, before anything happens. On the other machines they can send the question
to the server and return `false`. The answer comes back as facts, which nobody is asked about:

```csharp
vehicle.Crew.Apply(seats);      // from Crew.Capture() on the server; raises Changed for what is new
vehicle.Fire(turret);           // raises Fired, rocks the vehicle if it is simulated here
```

`Crew.Remove` takes out someone who died or lost the connection, without asking.

## The whole state

`vehicle.Capture().ToBytes()` has everything, down to the bend of each tire: 311 bytes for the pickup, 584
for the tank. `vehicle.Restore(VehicleSnapshot.FromBytes(bytes))` goes on from there. Use it for players
who join, and for saved games. It does not say what kind of vehicle it is; send that along. Damaged
bytes raise a `FormatException`, the state of another vehicle an `ArgumentException`.

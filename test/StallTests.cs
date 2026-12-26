namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using static Tests;

/// <summary>Whether engines go on while the picture stands still. In real time: the sound card does not wait.</summary>
public static class StallTests {
  public static void Register(Tests tests) =>
    tests.Add("stalls", "No engine falls silent while the picture stands still", () => GoesOn(tests));

  private static async Task GoesOn(Tests tests) {
    var ear = new Camera3D { Position = new Vector3(0f, 2f, 0f) };
    tests.AddChild(ear);
    ear.MakeCurrent();
    var vehicles = new List<Vehicle>();
    foreach (var blueprint in new[] { Garage.Pickup, Garage.Tank, Garage.Helicopter, Garage.Plane }) {
      var vehicle = Vehicle.Create(blueprint.Build());
      tests.AddChild(vehicle);
      vehicle.Freeze = true;
      vehicle.Position = new Vector3(15f * vehicles.Count, 0f, -12f);
      vehicle.Crew.TrySit(1, 0);
      vehicles.Add(vehicle);
    }
    await Frames(120, 16);
    var before = vehicles.ConvertAll(Skips);
    var wrong = new List<string>();
    foreach (var stall in new[] { 16, 60, 100, 150, 300, 700 }) {
      for (var i = 0; i < 4; i++) {
        await Frames(1, stall);
        await Frames(15, 16);
      }
      var now = vehicles.ConvertAll(Skips);
      var gaps = string.Join(", ", vehicles.Select((vehicle, i) => $"{vehicle.Spec.Name} {now[i] - before[i]}"));
      GD.Print($"      frames of {stall} ms now and then: gaps {gaps}");
      if (!now.SequenceEqual(before)) { wrong.Add($"{stall} ms: {gaps}"); }
      before = now;
    }
    Check(vehicles.All(vehicle => vehicle.Sound!.Playing), "not all of them are heard");
    Check(wrong.Count == 0, string.Join("; ", wrong));

    async Task Frames(int count, int milliseconds) {
      for (var i = 0; i < count; i++) {
        Thread.Sleep(milliseconds);
        await tests.ToSignal(tests.GetTree(), SceneTree.SignalName.ProcessFrame);
      }
    }
  }

  private static int Skips(Vehicle vehicle) => (vehicle.Sound!.GetStreamPlayback() as AudioStreamGeneratorPlayback)?.GetSkips() ?? 0;
}

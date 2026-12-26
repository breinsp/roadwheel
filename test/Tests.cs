namespace Roadwheel.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Runs the tests and quits with the number of failures.
/// <c>godot --headless --fixed-fps 60 --path . res://test/Tests.tscn -- --suite=sim</c>
/// </summary>
public partial class Tests : Node3D {
  private readonly List<(string Suite, string Name, Func<Task> Run)> _tests = [];

  public void Add(string suite, string name, Action run) => _tests.Add((suite, name, () => { run(); return Task.CompletedTask; }));
  public void Add(string suite, string name, Func<Task> run) => _tests.Add((suite, name, run));

  public static void Check(bool ok, string what) {
    if (!ok) { throw new InvalidOperationException(what); }
  }

  /// <summary>Waits for physics ticks.</summary>
  public async Task Ticks(int count) {
    for (var i = 0; i < count; i++) {
      await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
  }

  public override async void _Ready() {
    var wanted = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--suite="))?["--suite=".Length..];
    SimTests.Register(this);
    FlightTests.Register(this);
    WingTests.Register(this);
    PartTests.Register(this);
    ConfigTests.Register(this);
    DamageTests.Register(this);
    NetTests.Register(this);
    VoiceTests.Register(this);
    PathTests.Register(this);
    StallTests.Register(this);
    WorldTests.Register(this);
    Figures.Register(this);
    await Ticks(2);
    int failed = 0, ran = 0;
    foreach (var (suite, name, run) in _tests) {
      if (wanted is null ? suite is "figures" or "feel" : wanted != suite) { continue; }
      ran++;
      try {
        await run();
        GD.Print($"ok    {suite}: {name}");
      }
      catch (Exception e) {
        failed++;
        GD.Print($"FAIL  {suite}: {name}\n      {(e is InvalidOperationException ? e.Message : e)}");
      }
      foreach (var child in GetChildren()) {
        child.QueueFree();
      }
      await Ticks(2);
    }
    GD.Print($"{ran - failed} of {ran} passed");
    // No test at all is no success either.
    GetTree().Quit(ran == 0 ? 1 : Math.Min(failed, 100));
  }
}

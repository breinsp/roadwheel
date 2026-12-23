namespace Roadwheel.Demo;

using Godot;

/// <summary>A ball of smoke that grows and fades.</summary>
public partial class Puff : MeshInstance3D {
  private float _age, _size;
  private StandardMaterial3D _smoke = null!;

  public static Puff Create(Vector3 at, float size, Color color) {
    var smoke = new StandardMaterial3D { AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1f };
    return new Puff {
      _size = size, _smoke = smoke, Position = at, Scale = Vector3.One * 0.1f,
      Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 5, Material = smoke },
      PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off,
    };
  }

  public override void _Process(double delta) {
    _age += (float)delta * 1.6f;
    if (_age >= 1f) {
      QueueFree();
      return;
    }
    Scale = Vector3.One * _size * (0.4f + (1.6f * Mathf.Sqrt(_age)));
    _smoke.AlbedoColor = _smoke.AlbedoColor with { A = 0.85f * (1f - _age) };
  }
}

namespace Roadwheel.Demo;

using Godot;

/// <summary>A round in flight. It pushes what it hits and leaves a puff.</summary>
public partial class Shell : MeshInstance3D {
  private Vector3 _velocity;
  private float _momentum;
  private float _life = 5f;
  private Rid _shooter;

  public static Shell Create(Transform3D muzzle, Vehicle shooter, float caliber) {
    var glow = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.8f, 0.45f) };
    return new Shell {
      Mesh = new BoxMesh { Size = new Vector3(caliber, caliber, 2.5f), Material = glow },
      Transform = muzzle, TopLevel = true, _shooter = shooter.GetRid(),
      _velocity = (-muzzle.Basis.Z * 320f) + shooter.LinearVelocity, _momentum = shooter.Spec.Turrets[0].Recoil,
    };
  }

  public override void _PhysicsProcess(double delta) {
    var dt = (float)delta;
    _life -= dt;
    _velocity += Vector3.Down * 9.8f * dt;
    var next = GlobalPosition + (_velocity * dt);
    using var query = PhysicsRayQueryParameters3D.Create(GlobalPosition, next, exclude: [_shooter]);
    var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
    if (hit.Count > 0) {
      var at = hit["position"].AsVector3();
      if (hit["collider"].AsGodotObject() is RigidBody3D body) {
        body.ApplyImpulse(_velocity.Normalized() * _momentum, at - body.GlobalPosition);
      }
      GetParent().AddChild(Puff.Create(at, 0.4f + (_momentum / 9000f), new Color(0.45f, 0.4f, 0.33f)));
    }
    if (hit.Count > 0 || _life <= 0f) {
      QueueFree();
      return;
    }
    GlobalPosition = next;
  }
}

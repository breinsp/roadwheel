#nullable enable
namespace Roadwheel;

/// <summary>
/// Everything a driver can do in one physics tick. Players, AI and the network all drive a vehicle
/// through this and nothing else.
/// </summary>
/// <param name="Drive">1 forward, -1 backward. Against the direction of travel it brakes first.</param>
/// <param name="Steer">1 right, -1 left.</param>
/// <param name="Brake">0 to 1, on every wheel.</param>
/// <param name="Handbrake">Locks the wheels that have one.</param>
public readonly record struct VehicleInput(float Drive, float Steer, float Brake = 0f, bool Handbrake = false) {
  public static readonly VehicleInput Parked = new(0f, 0f, 0f, true);

  public bool IsIdle => Drive == 0f && Steer == 0f;
}

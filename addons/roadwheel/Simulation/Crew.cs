#nullable enable
namespace Roadwheel;

using System;
using System.Collections.Generic;

/// <summary>
/// Who sits where. Occupants are plain ids (a peer id, an entity id), never 0, so that a server can
/// hold this and send it as it is.
/// </summary>
public sealed class Crew {
  public const long Nobody = 0;

  private readonly IReadOnlyList<SeatSpec> _seats;
  private readonly long[] _occupants;

  public Crew(IReadOnlyList<SeatSpec> seats) {
    _seats = seats;
    _occupants = new long[seats.Count];
  }

  /// <summary>Raised after someone got in, moved or got out: occupant, seat before, seat after; -1 is outside.</summary>
  public event Action<long, int, int>? Changed;

  public int Count => _occupants.Length;
  public long this[int seat] => _occupants[seat];
  public long Driver => Of(SeatRole.Driver);

  public int SeatOf(long occupant) => occupant == Nobody ? -1 : Array.IndexOf(_occupants, occupant);

  public long Of(SeatRole role) {
    for (var i = 0; i < _seats.Count; i++) {
      if (_seats[i].Role == role && _occupants[i] != Nobody) { return _occupants[i]; }
    }
    return Nobody;
  }

  /// <summary>The first free seat, in the order of the list, or -1.</summary>
  public int FirstFree() => Array.IndexOf(_occupants, Nobody);

  /// <summary>Gets someone in, or moves them if they are in already. A seat that is taken stays taken.</summary>
  public bool TrySit(long occupant, int seat) {
    if (occupant == Nobody || seat < 0 || seat >= Count || _occupants[seat] != Nobody) { return false; }
    var before = SeatOf(occupant);
    if (before >= 0) { _occupants[before] = Nobody; }
    _occupants[seat] = occupant;
    Changed?.Invoke(occupant, before, seat);
    return true;
  }

  /// <summary>Gets someone into the first free seat.</summary>
  public bool TryEnter(long occupant) => SeatOf(occupant) < 0 && TrySit(occupant, FirstFree());

  /// <summary>Moves someone to the next free seat, going round.</summary>
  public bool TryNext(long occupant, int direction = 1) {
    var from = SeatOf(occupant);
    if (from < 0) { return false; }
    for (var step = 1; step < Count; step++) {
      var seat = (((from + (step * direction)) % Count) + Count) % Count;
      if (TrySit(occupant, seat)) { return true; }
    }
    return false;
  }

  public bool Leave(long occupant) {
    var seat = SeatOf(occupant);
    if (seat < 0) { return false; }
    _occupants[seat] = Nobody;
    Changed?.Invoke(occupant, seat, -1);
    return true;
  }
}

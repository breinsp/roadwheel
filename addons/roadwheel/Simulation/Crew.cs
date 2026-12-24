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

  /// <summary>
  /// Has the last word on every change: occupant, seat before, seat after; -1 is outside. For locked
  /// doors, sides, reach, and whatever else the game knows. Null allows everything.
  /// </summary>
  public Func<long, int, int, bool>? Allow { get; set; }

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
    if (Allow?.Invoke(occupant, before, seat) == false) { return false; }
    if (before >= 0) { _occupants[before] = Nobody; }
    _occupants[seat] = occupant;
    Changed?.Invoke(occupant, before, seat);
    return true;
  }

  /// <summary>
  /// Someone who is in takes a seat in which somebody else is, who gets theirs. A free one they just take.
  /// <see cref="Allow"/> is asked about both.
  /// </summary>
  public bool TrySwap(long occupant, int seat) {
    var before = SeatOf(occupant);
    if (before < 0 || seat < 0 || seat >= Count || seat == before) { return false; }
    var other = _occupants[seat];
    if (other == Nobody) { return TrySit(occupant, seat); }
    if (Allow?.Invoke(occupant, before, seat) == false || Allow?.Invoke(other, seat, before) == false) { return false; }
    (_occupants[before], _occupants[seat]) = (other, occupant);
    Changed?.Invoke(occupant, before, seat);
    Changed?.Invoke(other, seat, before);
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
    return seat >= 0 && Allow?.Invoke(occupant, seat, -1) != false && Remove(occupant);
  }

  /// <summary>Takes someone out without asking <see cref="Allow"/>: they died, or lost the connection.</summary>
  public bool Remove(long occupant) {
    var seat = SeatOf(occupant);
    if (seat < 0) { return false; }
    _occupants[seat] = Nobody;
    Changed?.Invoke(occupant, seat, -1);
    return true;
  }

  /// <summary>Who is in each seat, to send or save.</summary>
  public long[] Capture() => (long[])_occupants.Clone();

  /// <summary>
  /// Takes over who sits where, as somebody else decided it: <see cref="Allow"/> is not asked.
  /// <see cref="Changed"/> is raised for everyone whose seat is another one now.
  /// </summary>
  public void Apply(ReadOnlySpan<long> occupants) {
    if (occupants.Length != Count) { throw new ArgumentException($"{occupants.Length} seats for a vehicle with {Count}."); }
    if (occupants.SequenceEqual(_occupants)) { return; }
    var before = Capture();
    occupants.CopyTo(_occupants);
    for (var seat = 0; seat < Count; seat++) {
      if (before[seat] != Nobody && SeatOf(before[seat]) < 0) { Changed?.Invoke(before[seat], seat, -1); }
    }
    for (var seat = 0; seat < Count; seat++) {
      if (_occupants[seat] != Nobody && _occupants[seat] != before[seat]) {
        Changed?.Invoke(_occupants[seat], Array.IndexOf(before, _occupants[seat]), seat);
      }
    }
  }
}

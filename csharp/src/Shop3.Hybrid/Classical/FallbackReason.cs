namespace Shop3.Hybrid.Classical;

/// <summary>
/// Why the classical solver gave up and left the goal to the depth-first path. <see cref="Ambiguous"/>: the solver ran
/// out of plans after skipping an ambiguous successor (two ground actions with the same head but different effects),
/// so running out proves nothing.
/// </summary>
internal enum FallbackReason { None, OperatorNotGroundable, GoalNotGroundable, TooLarge, Ambiguous }

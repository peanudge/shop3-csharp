namespace Shop3.Hybrid.Classical;

/// <summary>
/// Why the classical solver gave up and left the goal to the depth-first path. No longer produced: the classical path
/// throws instead (spec 2026-12-11 §4.4). Task 5 deletes it with <c>GoalTaskReducer.Fallbacks</c>.
/// </summary>
internal enum FallbackReason { None, OperatorNotGroundable, GoalNotGroundable, TooLarge }

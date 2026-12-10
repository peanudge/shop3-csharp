namespace Shop3.Hybrid.Classical;

/// <summary>Why the classical solver gave up and left the goal to the depth-first path.</summary>
internal enum FallbackReason { None, OperatorNotGroundable, GoalNotGroundable, TooLarge }

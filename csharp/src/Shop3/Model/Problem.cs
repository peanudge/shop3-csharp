namespace Shop3.Model;

/// <summary>A planning problem. <c>DomainName</c> is empty when the problem names no domain.</summary>
public sealed record Problem(string Name, string DomainName, IReadOnlyList<object> State, object Tasks);

public sealed record ProblemSet(string Name, IReadOnlyList<string> ProblemNames);

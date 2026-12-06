namespace Shop3;

/// <summary>
/// Base of every error the library raises about a domain, a problem or a search: reading
/// (<see cref="Syntax.ReaderException"/>), loading (<see cref="Parsing.DomainParseException"/>,
/// <see cref="Evaluation.UnsupportedLispException"/>), evaluating Lisp (<see cref="Evaluation.ShopEvaluationException"/>),
/// proving (<see cref="Proving.TheoremProverException"/>) and planning (<see cref="Planning.ShopPlanningException"/>).
/// API misuse keeps the standard .NET exceptions (<see cref="ArgumentException"/>, <see cref="KeyNotFoundException"/>
/// for an unknown domain or problem name, <see cref="InvalidOperationException"/>), and cancellation throws
/// <see cref="OperationCanceledException"/>.
/// </summary>
public abstract class Shop3Exception(string message, Exception? inner = null) : Exception(message, inner);

namespace Shop3.Evaluation;

/// <summary>Raised when a domain embeds Lisp outside the supported subset (detected at load time).</summary>
public sealed class UnsupportedLispException(string message, string? file, int line) : Shop3Exception(message)
{
    public string? File { get; } = file;
    public int Line { get; } = line;
}

/// <summary>Raised when evaluating a Lisp expression fails (the analogue of a Lisp ERROR).</summary>
public sealed class ShopEvaluationException(string message, Exception? inner) : Shop3Exception(message, inner)
{
    public ShopEvaluationException(string message) : this(message, null) { }
}

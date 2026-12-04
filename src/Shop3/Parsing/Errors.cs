namespace Shop3.Parsing;

/// <summary>Raised when a defdomain/defproblem form is malformed (the analogue of an ERROR while loading it).</summary>
public sealed class DomainParseException(string message, string? file, int line) : Shop3Exception(message)
{
    public string? File { get; } = file;
    public int Line { get; } = line;
}

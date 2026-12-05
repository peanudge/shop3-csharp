namespace Shop3.Json;

/// <summary>
/// One error or warning about a JSON domain or problem document. <see cref="Path"/> is the JSON location of the culprit
/// in the form <c>methods[1].branches[0].pre[1]</c> (the document root is the empty string); for a JSON syntax error it
/// is the empty string and <see cref="Message"/> gives the line and column.
/// </summary>
public sealed record JsonDiagnostic(string Path, string Message)
{
    /// <summary><c>path: message</c>, or just the message at the document root.</summary>
    public override string ToString() => Path.Length == 0 ? Message : $"{Path}: {Message}";
}

/// <summary>
/// A JSON document was rejected: malformed JSON text, or a violation of the JSON Schema or the cross-check (spec §5).
/// <see cref="Errors"/> holds every error found, not just the first; the message has one line per error.
/// </summary>
public sealed class JsonFormatException : Shop3Exception
{
    /// <summary>Creates the exception from the errors (at least one).</summary>
    public JsonFormatException(IReadOnlyList<JsonDiagnostic> errors)
        : base(FormatMessage(errors)) => Errors = errors;

    /// <summary>Every error found, in document order.</summary>
    public IReadOnlyList<JsonDiagnostic> Errors { get; }

    static string FormatMessage(IReadOnlyList<JsonDiagnostic> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0) throw new ArgumentException("a JsonFormatException needs at least one error", nameof(errors));
        return string.Join(Environment.NewLine, errors.Select(e => e.ToString()));
    }
}

/// <summary>The outcome of <see cref="ShopJson.Validate"/>: the document is valid when there are no errors; warnings never reject it.</summary>
public sealed record JsonValidationResult(IReadOnlyList<JsonDiagnostic> Errors, IReadOnlyList<JsonDiagnostic> Warnings)
{
    /// <summary>True when <see cref="Errors"/> is empty.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>
    /// The parsed domain of a valid domain document, else <c>null</c> (always for a problem document). It was parsed
    /// with placeholders for declared <c>functions</c> missing from the registry given to <see cref="ShopJson.Validate"/>;
    /// use it for checks (e.g. a problem's tasks), and <see cref="ShopJson.ReadDomain"/> to load a domain for planning.
    /// </summary>
    public Model.Domain? Domain { get; init; }
}

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Shop3.Syntax;

public sealed class ReaderException(string message, string? file, int line, int column)
    : Shop3Exception($"{file ?? "<string>"}:{line}:{column}: {message}")
{
    public string? File { get; } = file;
    public int Line { get; } = line;
    public int Column { get; } = column;
}

/// <summary>Source positions of forms produced by <see cref="SExprReader"/> (the first cons of every list).</summary>
public static class SourcePositions
{
    sealed record Pos(string? File, int Line);

    static readonly ConditionalWeakTable<object, Pos> Table = new();

    internal static void Record(object form, string? file, int line) => Table.AddOrUpdate(form, new Pos(file, line));

    public static bool TryGet(object form, out (string? File, int Line) position)
    {
        if (Table.TryGetValue(form, out var p))
        {
            position = (p.File, p.Line);
            return true;
        }
        position = default;
        return false;
    }
}

/// <summary>Reader for the subset of Common Lisp syntax used by SHOP3 domain files.</summary>
public static class SExprReader
{
    public static IReadOnlyList<object> ReadAll(string text, string? fileName = null)
    {
        var r = new Reader(text, fileName);
        var forms = new List<object>();
        while (true)
        {
            r.SkipTrivia();
            if (r.AtEnd) return forms;
            forms.Add(r.ReadForm());
        }
    }

    public static object ReadOne(string text)
    {
        var r = new Reader(text, null);
        r.SkipTrivia();
        if (r.AtEnd) throw r.Error("unexpected end of file");
        return r.ReadForm();
    }

    static readonly Regex IntegerRx = new(@"^[+-]?\d+\.?$", RegexOptions.Compiled);
    static readonly Regex RatioRx = new(@"^([+-]?\d+)/(\d+)$", RegexOptions.Compiled);
    static readonly Regex FloatRx = new(
        @"^[+-]?(?:(?:\d*\.\d+|\d+\.\d*)(?:[esfdlESFDL][+-]?\d+)?|\d+[esfdlESFDL][+-]?\d+)$", RegexOptions.Compiled);

    sealed class Reader(string text, string? file)
    {
        int pos, line = 1, col = 1;

        public bool AtEnd => pos >= text.Length;
        char Peek => text[pos];
        bool PeekIs(int offset, char c) => pos + offset < text.Length && text[pos + offset] == c;

        public ReaderException Error(string msg) => new(msg, file, line, col);

        char Next()
        {
            char c = text[pos++];
            if (c == '\n') { line++; col = 1; } else col++;
            return c;
        }

        public void SkipTrivia()
        {
            while (!AtEnd)
            {
                char c = Peek;
                if (char.IsWhiteSpace(c)) Next();
                else if (c == ';') { while (!AtEnd && Peek != '\n') Next(); }
                else if (c == '#' && PeekIs(1, '|')) SkipBlockComment();
                else return;
            }
        }

        void SkipBlockComment()
        {
            var err = Error("unterminated #| comment");
            Next(); Next();
            int depth = 1;
            while (depth > 0)
            {
                if (AtEnd) throw err;
                if (Peek == '|' && PeekIs(1, '#')) { Next(); Next(); depth--; }
                else if (Peek == '#' && PeekIs(1, '|')) { Next(); Next(); depth++; }
                else Next();
            }
        }

        public object ReadForm()
        {
            SkipTrivia();
            if (AtEnd) throw Error("unexpected end of file");
            int startLine = line;
            char c = Peek;
            switch (c)
            {
                case '(':
                    Next();
                    return ReadList(startLine);
                case ')':
                    throw Error("unmatched close parenthesis");
                case '\'': Next(); return Wrap("QUOTE", startLine);
                case '`': Next(); return Wrap("BACKQUOTE", startLine);
                case ',':
                    Next();
                    if (!AtEnd && Peek == '@') { Next(); return Wrap("UNQUOTE-SPLICING", startLine); }
                    return Wrap("UNQUOTE", startLine);
                case '"': Next(); return ReadString();
                case '#': return ReadDispatch(startLine);
                default: return ReadAtom();
            }
        }

        object Wrap(string name, int startLine)
        {
            var form = new Cons(Symbol.Intern(name), new Cons(ReadForm(), Symbol.Nil));
            SourcePositions.Record(form, file, startLine);
            return form;
        }

        object ReadDispatch(int startLine)
        {
            if (PeekIs(1, '.')) throw Error("read-time evaluation (#.) is not supported");
            if (PeekIs(1, '\''))
            {
                Next(); Next();
                return Wrap("FUNCTION", startLine);
            }
            throw Error($"unsupported dispatch macro #{(pos + 1 < text.Length ? text[pos + 1].ToString() : "")}");
        }

        object ReadList(int startLine)
        {
            var openErr = Error("end of file inside list");
            var items = new List<object>();
            object tail = Symbol.Nil;
            while (true)
            {
                SkipTrivia();
                if (AtEnd) throw openErr;
                if (Peek == ')') { Next(); break; }
                if (Peek == '.' && IsDelimiterAt(1) && items.Count > 0)
                {
                    Next();
                    tail = ReadForm();
                    SkipTrivia();
                    if (AtEnd) throw openErr;
                    if (Peek != ')') throw Error("more than one object after dot in list");
                    Next();
                    break;
                }
                items.Add(ReadForm());
            }
            if (items.Count == 0) return Symbol.Nil;
            object result = tail;
            for (int i = items.Count - 1; i >= 0; i--) result = new Cons(items[i], result);
            SourcePositions.Record(result, file, startLine);
            return result;
        }

        bool IsDelimiterAt(int offset) =>
            pos + offset >= text.Length || IsDelimiter(text[pos + offset]);

        static bool IsDelimiter(char c) => char.IsWhiteSpace(c) || c is '(' or ')' or '"' or '\'' or ';' or '`' or ',';

        object ReadString()
        {
            var err = Error("end of file inside string");
            var sb = new StringBuilder();
            while (true)
            {
                if (AtEnd) throw err;
                char c = Next();
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (AtEnd) throw err;
                    c = Next();
                }
                sb.Append(c);
            }
        }

        object ReadAtom()
        {
            var raw = new StringBuilder();    // upper-cased unless escaped
            bool escaped = false;
            int lastColon = -1;
            bool leadingColon = false;
            int leadingColons = 0;    // unescaped ':' before any other character
            while (!AtEnd && !IsDelimiter(Peek))
            {
                char c = Next();
                if (c == '|')
                {
                    escaped = true;
                    while (true)
                    {
                        if (AtEnd) throw Error("end of file inside |...| symbol");
                        c = Next();
                        if (c == '|') break;
                        if (c == '\\' && !AtEnd) c = Next();
                        raw.Append(c);
                    }
                }
                else if (c == '\\')
                {
                    escaped = true;
                    if (AtEnd) throw Error("end of file after backslash");
                    raw.Append(Next());
                }
                else
                {
                    if (c == ':')
                    {
                        if (raw.Length == 0) leadingColon = true;
                        if (raw.Length == leadingColons) leadingColons++;
                        lastColon = raw.Length;
                    }
                    raw.Append(char.ToUpperInvariant(c));
                }
            }

            string token = raw.ToString();
            if (!escaped)
            {
                var num = TryNumber(token);
                if (num != null) return num;
            }
            if (leadingColon && !escaped) return Symbol.Keyword(token.TrimStart(':'));
            // :|abc| is the keyword named "abc", as in SBCL: the escape covers the name, not the leading colon.
            if (leadingColon) return Symbol.Keyword(token[leadingColons..]);
            if (lastColon >= 0 && !escaped) token = token[(lastColon + 1)..];
            return Symbol.Intern(token);
        }

        object? TryNumber(string t)
        {
            if (IntegerRx.IsMatch(t)) return Norm(BigInteger.Parse(t.TrimEnd('.'), CultureInfo.InvariantCulture));
            var m = RatioRx.Match(t);
            if (m.Success)
            {
                var den = BigInteger.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (den.IsZero) throw Error("division by zero in ratio " + t);
                var ratio = new Ratio(BigInteger.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), den);
                return ratio.Denominator.IsOne ? Norm(ratio.Numerator) : ratio;
            }
            if (FloatRx.IsMatch(t))
            {
                int e = t.IndexOfAny(['E', 'S', 'F', 'D', 'L']);
                bool isDouble = e >= 0 && t[e] is 'D' or 'L';
                string norm = e >= 0 ? t[..e] + "E" + t[(e + 1)..] : t;
                if (isDouble) return double.Parse(norm, NumberStyles.Float, CultureInfo.InvariantCulture);
                float f = float.Parse(norm, NumberStyles.Float, CultureInfo.InvariantCulture);
                if (float.IsInfinity(f)) throw Error("floating-point overflow reading " + t);
                return f;
            }
            return null;
        }

        static object Norm(BigInteger b) => b >= long.MinValue && b <= long.MaxValue ? (object)(long)b : b;
    }
}

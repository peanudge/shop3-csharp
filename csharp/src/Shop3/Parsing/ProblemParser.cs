using Shop3.Model;
using Shop3.Syntax;

namespace Shop3.Parsing;

/// <summary>Parses <c>defproblem</c>, <c>make-problem</c> and <c>def-problem-set</c> forms (input.lisp :128-171, :654-668).</summary>
internal static class ProblemParser
{
    public static Problem Parse(object form)
    {
        if (form is not Cons { Car: Symbol { IsKeyword: false } head } c || !Lisp.IsList(form))
            throw DomainParser.Fail(form, "expected a defproblem or make-problem form");
        var parts = Lisp.Iterate(c.Cdr).Select(Unquote).ToList();
        List<object> args;
        switch (head.Name)
        {
            case "DEFPROBLEM":
                // (assert (or (= (length args) 2) (= (length args) 3)))
                if (parts.Count is not (3 or 4)) throw DomainParser.Fail(form, "defproblem takes a name followed by 2 or 3 arguments");
                args = parts;
                break;
            case "MAKE-PROBLEM":
                if (parts.Count < 3) throw DomainParser.Fail(form, "make-problem takes a name, a state and tasks");
                args = parts;
                break;
            default:
                throw DomainParser.Fail(form, $"expected a defproblem or make-problem form, got {head.Name}");
        }

        object nameEtc = args[0], state = args[1], tasks = args[2];
        object domainName = Symbol.Nil;
        // (let ((extra (unless (keywordp (first extras)) (pop extras)))) ...)
        if (args.Count > 3 && args[3] is not Symbol { IsKeyword: true } && !Lisp.IsNil(args[3]))
        {
            domainName = state;
            state = tasks;
            tasks = args[3];
        }

        Symbol name;
        if (nameEtc is Cons nc && nc.Car is Symbol n)
        {
            name = n;
            var opts = Lisp.Iterate(nc.Cdr).ToList();
            for (int i = 0; i + 1 < opts.Count; i += 2)
                if (opts[i] is Symbol { IsKeyword: true, Name: "DOMAIN" } && !Lisp.IsNil(opts[i + 1])) { domainName = opts[i + 1]; break; }
        }
        else if (nameEtc is Symbol ns) name = ns;
        else throw DomainParser.Fail(form, "the problem name must be a symbol");

        if (!Lisp.IsList(state)) throw DomainParser.Fail(form, "the problem state must be a list");
        object normalized;
        try { normalized = TaskNet.Normalize(tasks); }
        catch (DomainParseException e) { throw DomainParser.Fail(form, e.Message); }
        string domain = domainName is Symbol { } ds && !Lisp.IsNil(ds) ? ds.Name : "";
        return new Problem(name.Name, domain, Lisp.Iterate(state).ToList(), normalized);
    }

    public static ProblemSet ParseSet(object form)
    {
        if (form is not Cons { Car: Symbol { IsKeyword: false, Name: "DEF-PROBLEM-SET" or "MAKE-PROBLEM-SET" } } c || !Lisp.IsList(form))
            throw DomainParser.Fail(form, "expected a def-problem-set form");
        var parts = Lisp.Iterate(c.Cdr).Select(Unquote).ToList();
        if (parts.Count != 2 || parts[0] is not Symbol name || !Lisp.IsList(parts[1]))
            throw DomainParser.Fail(form, "def-problem-set takes a name and a list of problem names");
        var names = new List<string>();
        foreach (var p in Lisp.Iterate(parts[1]))
            names.Add(p is Symbol ps ? ps.Name : throw DomainParser.Fail(form, "problem names must be symbols"));
        return new ProblemSet(name.Name, names);
    }

    static object Unquote(object x) =>
        x is Cons { Car: Symbol { IsKeyword: false, Name: "QUOTE" }, Cdr: Cons { Car: var inner } } ? inner : x;
}

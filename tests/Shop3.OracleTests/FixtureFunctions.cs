using Shop3.Evaluation;
using Shop3.Syntax;

namespace Shop3.OracleTests;

/// <summary>C# counterparts of Lisp helper functions a fixture's domain calls, registered per fixture name.</summary>
static class FixtureFunctions
{
    public static void RegisterFor(string fixtureName, FunctionRegistry functions)
    {
        switch (fixtureName)
        {
            case "basic":
            case "delivery":
            case "optimize":
            case "ordering":
            case "unbound":
                break; // these fixtures call no Lisp functions
            case "sort":
                // (defun test-compare (x1 x2) ...) in sort.lisp (shop3/examples/toy/sort-example.lisp); the domain names
                // it in a :sort-by, so it must exist at load time even though the problems used (p2-reverse, p3) never call it.
                functions.Register("test-compare", (Func<object, object, bool>)TestCompare);
                break;
            default:
                throw new ArgumentException($"no FixtureFunctions registration for fixture '{fixtureName}'");
        }
    }

    static bool TestCompare(object x1, object x2)
    {
        var (c1, c2) = ((Cons)x1, (Cons)x2); // (qual . val)
        bool greater = Numbers.Compare(c1.Cdr, c2.Cdr) > 0;
        if (c1.Car is Symbol { Name: "PREFERRED" }) return c2.Car is Symbol { Name: "UNPREFERRED" } || greater;
        return c2.Car is not Symbol { Name: "PREFERRED" } && greater;
    }
}

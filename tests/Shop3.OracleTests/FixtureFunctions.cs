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
            case "effects":
            case "protection-test":
            case "user-inop":
            case "nil-effects":
            case "axiom-else-bug": // its (eval error ...) branches are never reached by the problems used
            case "umt-domain":
            case "test-plan-tree":
            case "tree-binding-problems":
            case "tree-quirks":
                break; // these fixtures call no Lisp functions
            case "apply-operator-bug":
                // (defun pprint-t (x) (pprint x) t): the printing is irrelevant to the plan.
                functions.Register("pprint-t", (Func<object, bool>)(_ => true));
                // SHOP3's VARIABLEP (unification/unify.lisp): a symbol whose name starts with ?.
                functions.Register("variablep", (Func<object, bool>)(x => x is Symbol { IsVariable: true }));
                break;
            case "test-assign-star":
                // SHOP3's PRINT-CURRENT-STATE (io/output.lisp:149) prints the state and returns T.
                functions.Register("print-current-state", (Func<bool>)(() => true));
                break;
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

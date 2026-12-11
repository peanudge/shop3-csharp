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
            case "umt2":
            case "sort-by" or "misc" or "arity" or "io-include":
            case "blocks":
            case "depots":
            case "logistic-15" or "logistic-20" or "logistic-25" or "logistic-30" or "logistic-35"
                or "logistic-40" or "logistic-45" or "logistic-50" or "logistic-55" or "logistic-60":
            case "test-plan-tree":
            case "tree-binding-problems":
            case "tree-quirks":
            case "connectives":
            case "typed-delivery":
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
                // (defun test-compare (x1 x2) ...) in sort.lisp (shop3/examples/toy/sort-example.lisp): the :sort-by
                // comparator of methods D and D-FIXED. p5 (D-FIXED) calls it; p4 (D) errors in SBCL before sorting
                // (unbound variable PREFERRED; pinned by PlannerTests.SortP4_UnquotedSymbolInAssign_Throws).
                functions.Register("test-compare", (Func<object, object, bool>)TestCompare);
                break;
            case "lab-robot":
                // (defun can-reach (robot position) ...) in scenarios/lab-robot.lisp; the C# builder domain uses the
                // same rule as a lambda (tests/Shop3.Scenarios/Domains/LabRobotDomain.cs, CanReach).
                functions.Register("can-reach", (Func<Symbol, Symbol, bool>)LabCanReach);
                break;
            default:
                throw new ArgumentException($"no FixtureFunctions registration for fixture '{fixtureName}'");
        }
    }

    /// <summary>
    /// R1 serves racks 1-10, R2 racks 7-16; positions are P-&lt;rack&gt;-&lt;row&gt;-&lt;col&gt;-&lt;level&gt;-&lt;slot&gt;. Only
    /// such positions and HOME occur; anything without a rack number is unreachable, as in the Lisp defun and
    /// LabRobotDomain.CanReach.
    /// </summary>
    static bool LabCanReach(Symbol robot, Symbol position)
    {
        var parts = position.Name.Split('-');
        if (parts.Length < 2 || parts[0] != "P" || !int.TryParse(parts[1], out var rack)) return false;
        return robot.Name switch
        {
            "R1" => rack is >= 1 and <= 10,
            "R2" => rack is >= 7 and <= 16,
            _ => false,
        };
    }

    static bool TestCompare(object x1, object x2)
    {
        var (c1, c2) = ((Cons)x1, (Cons)x2); // (qual . val)
        bool greater = Numbers.Compare(c1.Cdr, c2.Cdr) > 0;
        if (c1.Car is Symbol { Name: "PREFERRED" }) return c2.Car is Symbol { Name: "UNPREFERRED" } || greater;
        return c2.Car is not Symbol { Name: "PREFERRED" } && greater;
    }
}

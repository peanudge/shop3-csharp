using Shop3.Hybrid.Classical;
using Shop3.Syntax;

namespace Shop3.Hybrid.Tests.Classical;

public class JoinOrderTests
{
    const string Domain = """
        (defdomain d
          ((:action a
             :parameters (?x ?y)
             :precondition (and (t ?x) (rel ?x ?y) (dyn ?x) (u ?y) (dyn2 ?y))
             :effect (and (dyn ?y) (not (dyn2 ?y))))))
        """;

    static List<object> Positives(string atoms) => Lisp.Iterate(SExprReader.ReadOne("(" + atoms + ")")).ToList();

    static string Show(IReadOnlyList<object> atoms) => string.Join(" ", atoms.Select(a => SExprPrinter.Prin1(a)));

    [Fact]
    public void Order_DynamicThenRelationsThenUnaryStatics_Stable()
    {
        var statics = GrounderTests.Load(Domain).Statics;
        Assert.Equal("(DYN ?X) (DYN2 ?Y) (REL ?X ?Y) (T ?X) (U ?Y)",
            Show(JoinOrder.Order(Positives("(T ?X) (REL ?X ?Y) (DYN ?X) (U ?Y) (DYN2 ?Y)"), statics)));
    }
}

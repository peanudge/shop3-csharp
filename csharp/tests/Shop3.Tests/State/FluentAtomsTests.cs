using Shop3.Model;
using Shop3.State;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.State;

/// <summary>
/// Which atoms can planning change, and can a caller copy only those after each step (ADR-041)?
/// </summary>
public class FluentAtomsTests
{
    const string Moves = """
        (defdomain moves
          ((:operator (!move ?r ?from ?to)
             ((robot ?r) (at ?r ?from) (connected ?from ?to))
             ((at ?r ?from))
             ((at ?r ?to)))
           (:operator (!paint-all ?c)
             ()
             ()
             ((forall (?x) ((robot ?x)) ((color ?x ?c)))))
           (:operator (!guard ?r)
             ()
             ()
             ((:protection (robot ?r))))))
        """;

    static Domain Load(string text, string name)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        return lib.GetDomain(name);
    }

    static MixedState State(string atoms) => new([.. Lisp.Iterate(R(atoms))]);

    const string Start = "((robot r1) (at r1 a) (connected a b) (connected b c) (color r1 red))";

    [Fact]
    public void Fluents_AreWhatOperatorsDeleteOrAdd_ForallIncluded_ProtectionsNot()
    {
        var f = FluentPredicates.Of(Load(Moves, "moves"));

        Assert.False(f.All);
        Assert.True(f.Contains(Symbol.Intern("AT")));
        Assert.True(f.Contains(Symbol.Intern("COLOR"))); // added inside a FORALL
        Assert.False(f.Contains(Symbol.Intern("ROBOT"))); // only protected
        Assert.False(f.Contains(Symbol.Intern("CONNECTED")));
    }

    [Fact]
    public void VariableEffect_MakesEveryPredicateFluent()
    {
        var f = FluentPredicates.Of(Load("(defdomain d ((:operator (!!assert ?g) () () ?g)))", "d"));

        Assert.True(f.All);
        Assert.True(f.Contains(Symbol.Intern("CONNECTED")));
    }

    [Fact]
    public void FluentAndStaticAtoms_SplitAtoms_InItsOrder()
    {
        var f = FluentPredicates.Of(Load(Moves, "moves"));
        var state = State(Start);
        var all = state.Atoms().Select(P).ToList();

        var fluent = state.FluentAtoms(f).Select(P).ToList();
        var fixedAtoms = state.StaticAtoms(f).Select(P).ToList();

        Assert.Equal(["(COLOR R1 RED)", "(AT R1 A)"], fluent);
        Assert.Equal(["(CONNECTED B C)", "(CONNECTED A B)", "(ROBOT R1)"], fixedAtoms);
        Assert.Equal(all.Where(fluent.Contains), fluent);
        Assert.Equal(all.Where(fixedAtoms.Contains), fixedAtoms);
        Assert.Equal(all.Order(), fluent.Concat(fixedAtoms).Order());
    }

    [Fact]
    public void FluentCopy_UnchangedWhenTheStateChanges()
    {
        var f = FluentPredicates.Of(Load(Moves, "moves"));
        var state = State(Start);
        var copy = state.FluentAtoms(f);
        int tag = state.Tag();

        state.Delete(R("(at r1 a)"));
        state.Add(R("(at r1 b)"));
        Assert.Equal(["(COLOR R1 RED)", "(AT R1 A)"], copy.Select(P));
        Assert.Equal(["(COLOR R1 RED)", "(AT R1 B)"], state.FluentAtoms(f).Select(P));

        state.RetractTo(tag);
        Assert.Equal(["(COLOR R1 RED)", "(AT R1 A)"], state.FluentAtoms(f).Select(P));
    }
}

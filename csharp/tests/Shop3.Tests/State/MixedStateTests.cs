using Shop3.Syntax;
using Shop3.State;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.State;

// Expected orders were observed from the Lisp original (mixed-state, SBCL); see task-8 report.
public class MixedStateTests
{
    static MixedState Make(params string[] atoms) => new(atoms.Select(R));
    static string[] C(MixedState s, string goal) => s.Candidates(R(goal)).Select(P).ToArray();
    static string[] A(MixedState s) => s.Atoms().Select(P).ToArray();

    [Fact] public void Candidates_ReverseInsertionOrder()
    {
        var s = Make("(at a 1)", "(at b 2)", "(at c 3)");
        Assert.Equal(new[] { "(AT C 3)", "(AT B 2)", "(AT A 1)" }, C(s, "(at ?x ?y)"));
        Assert.Equal(new[] { "(AT C 3)", "(AT B 2)", "(AT A 1)" }, A(s));
    }

    [Fact] public void UndoDelete_ReinsertsAtFront()
    {
        var s = Make("(at a 1)", "(at b 2)");
        var tag = s.Tag(); s.Delete(R("(at a 1)"));
        Assert.Equal(new[] { "(AT B 2)" }, C(s, "(at ?x ?y)"));
        s.RetractTo(tag);
        Assert.Equal(new[] { "(AT A 1)", "(AT B 2)" }, C(s, "(at ?x ?y)"));
    }

    [Fact] public void Add_Existing_NoReorder()
    {
        var s = Make("(at a 1)", "(at b 2)", "(at c 3)");
        s.Add(R("(at a 1)"));
        Assert.Equal(new[] { "(AT C 3)", "(AT B 2)", "(AT A 1)" }, C(s, "(at ?x ?y)"));
    }

    // Changed by ADR-038 (argument index): a goal with a bound argument gets the atoms with that argument, in
    // bucket order; a goal with none gets the whole bucket. The Lisp original returns the whole bucket for any goal
    // with a variable.
    [Fact] public void GroundGoal_HitAndMiss_PartialVarReturnsAll()
    {
        var s = Make("(at a 1)", "(at b 2)", "(at c 3)", "(at b 4)");
        Assert.Equal(new[] { "(AT B 2)" }, C(s, "(at b 2)"));
        Assert.Empty(C(s, "(at b 9)"));
        Assert.Equal(new[] { "(AT B 4)", "(AT B 2)" }, C(s, "(at b ?y)"));
        Assert.Equal(new[] { "(AT C 3)" }, C(s, "(at ?x 3)"));
        Assert.Empty(C(s, "(at ?x 9)"));
        Assert.Equal(new[] { "(AT B 4)", "(AT C 3)", "(AT B 2)", "(AT A 1)" }, C(s, "(at ?x ?y)"));
        Assert.True(s.Contains(R("(at b 2)")));
        Assert.False(s.Contains(R("(at b 9)")));
    }

    [Fact] public void AddDeleteRetract_Mix()
    {
        var s = Make("(p a)", "(p b)", "(p c)");
        var tag = s.Tag();
        s.Delete(R("(p b)")); s.Add(R("(p d)"));
        Assert.Equal(new[] { "(P D)", "(P C)", "(P A)" }, C(s, "(p ?x)"));
        s.RetractTo(tag);
        Assert.Equal(new[] { "(P B)", "(P C)", "(P A)" }, C(s, "(p ?x)"));
    }

    [Fact] public void MultipleDeletesUndoneInReverse()
    {
        var s = Make("(p a)", "(p b)", "(p c)", "(p d)");
        var tag = s.Tag();
        s.Delete(R("(p b)")); s.Delete(R("(p c)")); s.Add(R("(p e)")); s.Delete(R("(p d)"));
        s.RetractTo(tag);
        Assert.Equal(new[] { "(P B)", "(P C)", "(P D)", "(P A)" }, C(s, "(p ?x)"));
    }

    [Fact] public void NestedTags_RetractInnerThenOuter()
    {
        var s = Make("(p a)", "(p b)");
        var t1 = s.Tag();
        s.Delete(R("(p a)"));
        var t2 = s.Tag();
        s.Add(R("(p z)")); s.Delete(R("(p b)"));
        s.RetractTo(t2);
        Assert.Equal(new[] { "(P B)" }, C(s, "(p ?x)"));
        s.RetractTo(t1);
        Assert.Equal(new[] { "(P A)", "(P B)" }, C(s, "(p ?x)"));
    }

    [Fact] public void Atoms_LaterPredicatesFirst_EmptiedPredicateKeepsPosition()
    {
        var s = Make("(p a)", "(q 1)", "(p b)", "(r x y)", "(q 2)", "(s)");
        Assert.Equal(new[] { "(S)", "(R X Y)", "(Q 2)", "(Q 1)", "(P B)", "(P A)" }, A(s));
        s.Delete(R("(q 1)")); s.Delete(R("(q 2)")); s.Add(R("(q 3)"));
        Assert.Equal(new[] { "(S)", "(R X Y)", "(Q 3)", "(P B)", "(P A)" }, A(s));

        var s2 = Make("(p a)", "(q 1)");
        s2.Delete(R("(p a)")); s2.Add(R("(r 1)")); s2.Add(R("(p b)"));
        Assert.Equal(new[] { "(R 1)", "(Q 1)", "(P B)" }, A(s2));
    }

    [Fact] public void EqualSemantics_StringsCaseSensitive_NestedStructural()
    {
        var s = Make("(p \"Ab\")", "(p 1)", "(p (f a))");
        Assert.Equal(new[] { "(P Ab)" }, C(s, "(p \"Ab\")"));
        Assert.Empty(C(s, "(p \"ab\")"));
        Assert.Equal(new[] { "(P (F A))", "(P 1)", "(P Ab)" }, C(s, "(p (f a))")); // compound arg counts as non-simple
        Assert.Empty(C(s, "(p 1.0)"));
        Assert.Equal(new[] { "(P (F A))", "(P 1)", "(P Ab)" }, C(s, "(p ?x)"));
    }

    // SBCL-confirmed (report, Fix round 1): insert-atom is pushnew :test equalp.
    [Fact] public void EqualpDuplicate_NotStored_ButNotContainedEither()
    {
        var s = Make("(p \"Ab\")", "(p 1)", "(p (f a))");
        s.Add(R("(p \"ab\")")); s.Add(R("(p 1.0)")); s.Add(R("(p 2/2)")); s.Add(R("(p (F A))"));
        Assert.Equal(new[] { "(P (F A))", "(P 1)", "(P Ab)" }, C(s, "(p ?x)"));
        Assert.False(s.Contains(R("(p \"ab\")")));
    }

    [Fact] public void Constructor_DedupesEqualp()
    {
        var s = Make("(q \"Ab\")", "(q \"ab\")", "(q 1)", "(q 1.0d0)");
        Assert.Equal(new[] { "(Q 1)", "(Q Ab)" }, C(s, "(q ?x)"));
    }

    [Fact] public void UndoOfDroppedEqualpAdd_RemovesNothing()
    {
        var s = Make("(p \"Ab\")", "(p 1)");
        var tag = s.Tag();
        s.Add(R("(p \"ab\")")); s.Add(R("(p 1.0)"));
        Assert.Equal(new[] { "(P 1)", "(P Ab)" }, C(s, "(p ?x)"));
        s.RetractTo(tag);
        Assert.Equal(new[] { "(P 1)", "(P Ab)" }, C(s, "(p ?x)"));
    }

    [Fact] public void EqualpVariantAfterDeleteOfOriginal_ThenUndo()
    {
        var s = Make("(p \"Ab\")");
        var tag = s.Tag();
        s.Add(R("(p \"ab\")")); s.Delete(R("(p \"Ab\")")); s.Add(R("(p \"ab\")"));
        Assert.Equal(new[] { "(P ab)" }, C(s, "(p ?x)"));
        s.RetractTo(tag);
        Assert.Equal(new[] { "(P Ab)" }, C(s, "(p ?x)"));
    }

    [Fact] public void DeleteOfEqualpVariant_IsNoOp()
    {
        var s = Make("(p \"Ab\")");
        s.Delete(R("(p \"ab\")"));
        Assert.Equal(new[] { "(P Ab)" }, C(s, "(p ?x)"));
    }

    [Fact] public void Candidates_SafeAgainstMutationDuringEnumeration()
    {
        var s = Make("(p a)", "(p b)", "(p c)");
        var seen = new List<string>();
        foreach (var c in s.Candidates(R("(p ?x)")))
        {
            seen.Add(P(c));
            s.Delete(c); s.Add(R("(p new" + seen.Count + ")"));
        }
        Assert.Equal(new[] { "(P C)", "(P B)", "(P A)" }, seen);
        Assert.Equal(new[] { "(P NEW3)", "(P NEW2)", "(P NEW1)" }, C(s, "(p ?x)"));
    }

    [Fact] public void LargeState_GroundMembershipIsFast()
    {
        var s = new MixedState(Enumerable.Range(0, 16384).Select(i => R($"(at box{i} loc{i % 7})")));
        for (int i = 0; i < 16384; i++) Assert.True(s.Contains(R($"(at box{i} loc{i % 7})")));
        Assert.Single(s.Candidates(R("(at box100 loc2)")));
        Assert.Equal(16384, s.Atoms().Count);
    }

    // SBCL (common/state-utils.lisp:244): add-atom-to-state NIL, then state-atoms => ((NIL)); deleting (NIL) => NIL.
    [Fact] public void NilAtom_IsStoredAsNilPredicateWithNoArguments()
    {
        var s = Make();
        int tag = s.Tag();
        s.Add(Symbol.Nil);
        Assert.Equal(new[] { "(NIL)" }, A(s));
        Assert.True(s.Contains(R("(nil)")) && s.Contains(Symbol.Nil));
        Assert.Equal(new[] { "NIL" }, s.Candidates(Symbol.Nil).Select(P).ToArray());
        s.Delete(R("(nil)"));
        Assert.Empty(A(s));
        s.Add(R("(nil)"));
        s.Delete(Symbol.Nil);
        Assert.Empty(A(s));
        s.Add(Symbol.Nil);
        s.RetractTo(tag); // undo removes it
        Assert.Empty(A(s));
        Assert.Empty(s.Candidates(Symbol.Nil));
        int before = s.Tag();
        s.Delete(Symbol.Nil); // absent: no-op, nothing journaled
        Assert.Equal(before, s.Tag());
        Assert.Equal(new[] { "(NIL)" }, A(new MixedState([Symbol.Nil])));
    }

    // ADR-038 (argument index): these three pin the index.
    [Fact] public void Index_AfterRetract_IsBucketFiltered()
    {
        var s = Make("(at a 1)", "(at b 2)", "(at c 1)", "(at d 3)");
        var before = C(s, "(at ?x 1)");
        var tag = s.Tag();
        s.Delete(R("(at a 1)")); s.Add(R("(at e 1)")); s.Delete(R("(at c 1)")); s.Add(R("(at f 2)"));
        Assert.Equal(new[] { "(AT E 1)" }, C(s, "(at ?x 1)"));
        Assert.Equal(new[] { "(AT F 2)", "(AT B 2)" }, C(s, "(at ?x 2)"));
        s.RetractTo(tag);
        var all = C(s, "(at ?x ?y)");
        Assert.Equal(all.Where(a => a.EndsWith(" 1)")).ToArray(), C(s, "(at ?x 1)"));
        Assert.Equal(all.Where(a => a.EndsWith(" 2)")).ToArray(), C(s, "(at ?x 2)"));
        Assert.Equal(all.Where(a => a.StartsWith("(AT C ")).ToArray(), C(s, "(at c ?y)"));
        Assert.Equal(new[] { "(AT A 1)", "(AT C 1)" }, C(s, "(at ?x 1)")); // undone deletes come back at the front
        Assert.Equal(before.OrderBy(a => a), C(s, "(at ?x 1)").OrderBy(a => a));
        Assert.Empty(C(s, "(at e ?y)"));
        Assert.Empty(C(s, "(at ?x 4)"));
    }

    [Fact] public void Index_NonGroundAtom_ScansWholePredicateUntilRemoved()
    {
        var s = Make("(at a 1)", "(at b 2)");
        s.Add(R("(at ?x 3)"));
        Assert.Equal(new[] { "(AT ?X 3)", "(AT B 2)", "(AT A 1)" }, C(s, "(at b ?y)"));
        Assert.Equal(new[] { "(AT ?X 3)", "(AT B 2)", "(AT A 1)" }, C(s, "(at ?z 9)"));
        s.Delete(R("(at ?x 3)"));
        Assert.Equal(new[] { "(AT B 2)" }, C(s, "(at b ?y)"));
        Assert.Empty(C(s, "(at ?z 9)"));

        s.Add(R("(at c . ?rest)")); // a variable tail can match any further arguments
        Assert.Equal(new[] { "(AT C . ?REST)", "(AT B 2)", "(AT A 1)" }, C(s, "(at ?x 2)"));
        s.Delete(R("(at c . ?rest)"));
        Assert.Equal(new[] { "(AT B 2)" }, C(s, "(at ?x 2)"));
    }

    [Fact] public void Index_SnapshotUnchangedWhenIndexListChanges()
    {
        var s = Make("(at a 1)", "(at b 2)", "(at c 1)");
        var snapshot = s.Candidates(R("(at ?x 1)"));
        s.Add(R("(at d 1)"));
        s.Delete(R("(at a 1)"));
        Assert.Equal(new[] { "(AT C 1)", "(AT A 1)" }, snapshot.Select(P).ToArray());
        Assert.Equal(new[] { "(AT D 1)", "(AT C 1)" }, C(s, "(at ?x 1)"));
        var again = s.Candidates(R("(at ?x 1)"));
        s.RetractTo(0);
        Assert.Equal(new[] { "(AT D 1)", "(AT C 1)" }, again.Select(P).ToArray());
        Assert.Equal(new[] { "(AT A 1)", "(AT C 1)" }, C(s, "(at ?x 1)"));
    }
}

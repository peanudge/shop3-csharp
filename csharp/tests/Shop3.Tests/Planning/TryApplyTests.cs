using Shop3.Evaluation;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Proving;
using Shop3.State;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Planning;

/// <summary>
/// Why could an operator not be applied (ADR-040)? <see cref="OperatorApplication.TryApply"/> names the cause; on
/// success it does what <see cref="OperatorApplication.Apply"/> does.
/// </summary>
public class TryApplyTests
{
    const string Moves = """
        (defdomain moves
          ((:operator (!move ?r ?from ?to)
             ((robot ?r) (at ?r ?from) (connected ?from ?to) (free ?to))
             ((at ?r ?from) (free ?to))
             ((at ?r ?to) (free ?from)))
           (:operator (!charge ?r)
             (and (robot ?r) (or (docked ?r) (cable ?r)))
             ()
             ((charged ?r)))
           (:operator (!beep ?r)
             (robot ?r)
             ()
             ())
           (:operator (!park ?r home)
             ((robot ?r))
             ()
             ((parked ?r)))))
        """;

    sealed record Setup(Domain Domain, TheoremProver Prover);

    static Setup Load(string text, string name)
    {
        var lib = new Shop3Library();
        lib.LoadText(text);
        var domain = lib.GetDomain(name);
        return new Setup(domain, new TheoremProver(domain, new Evaluator(lib.Functions)));
    }

    static MixedState State(string atoms) => new([.. Lisp.Iterate(R(atoms))]);

    static OperatorDef Op(Setup s, string name) => s.Domain.Operators[Symbol.Intern(name.ToUpperInvariant())];

    static (AppliedOperator? Applied, ApplyFailure? Failure) Try(Setup s, MixedState state, string task, string op,
        ProtectionList? protections = null)
    {
        var applied = OperatorApplication.TryApply(s.Prover, state, R(task), Op(s, op), null,
            protections ?? ProtectionList.Empty, out var failure);
        return (applied, failure);
    }

    const string Start = "((robot r1) (at r1 a) (connected a b) (connected b c) (free b))";

    [Fact]
    public void Success_SameAsApply_NoFailure()
    {
        var s = Load(Moves, "moves");
        var viaTry = State(Start);
        var viaApply = State(Start);

        var (applied, failure) = Try(s, viaTry, "(!move r1 a b)", "!move");
        var expected = OperatorApplication.Apply(s.Prover, viaApply, R("(!move r1 a b)"), Op(s, "!move"), null, ProtectionList.Empty);

        Assert.Null(failure);
        Assert.Equal(P(expected!.Action), P(applied!.Action));
        Assert.Equal(viaApply.Atoms().Select(P), viaTry.Atoms().Select(P));
    }

    [Fact]
    public void HeadMismatch_NamesTheHeadAndTheTask()
    {
        var s = Load(Moves, "moves");
        var state = State(Start);
        var before = state.Atoms().Select(P).ToList();

        // Same arity, but the head's constant HOME does not unify with GARAGE. (A different arity is an error, thrown.)
        var (applied, failure) = Try(s, state, "(!park r1 garage)", "!park");

        Assert.Null(applied);
        var mismatch = Assert.IsType<ApplyFailure.HeadMismatch>(failure);
        Assert.Equal("(!PARK ?R HOME)", P(mismatch.Head));
        Assert.Equal("(!PARK R1 GARAGE)", P(mismatch.Task));
        Assert.Equal(before, state.Atoms().Select(P));
    }

    [Fact]
    public void PreconditionFailed_NamesTheFirstFailingLiteral_WithTheHeadsBindings()
    {
        var s = Load(Moves, "moves");
        var state = State(Start);

        // r1 is at a, so (at r1 b) fails first; (free c) would fail too, but later.
        var (applied, failure) = Try(s, state, "(!move r1 b c)", "!move");

        Assert.Null(applied);
        var pre = Assert.IsType<ApplyFailure.PreconditionFailed>(failure);
        Assert.Equal("(AT R1 B)", P(pre.Literal));
        Assert.Equal("((ROBOT R1) (AT R1 B) (CONNECTED B C) (FREE C))", P(pre.Precondition));
    }

    [Fact]
    public void PreconditionFailed_SharedVariable_TheLiteralWhereThePrefixFails()
    {
        // Each literal of (!move r1 ?from c) holds alone, but no ?from with (at r1 ?from) is connected to c.
        var s = Load(Moves, "moves");
        var state = State("((robot r1) (at r1 a) (connected b c) (free c))");

        var (_, failure) = Try(s, state, "(!move r1 ?from c)", "!move");

        var pre = Assert.IsType<ApplyFailure.PreconditionFailed>(failure);
        Assert.Matches(@"^\(CONNECTED \?FROM\S* C\)$", P(pre.Literal));
    }

    [Fact]
    public void PreconditionFailed_ExplicitAnd_AndANonConjunction()
    {
        var s = Load(Moves, "moves");

        var (_, andFailure) = Try(s, State("((robot r1))"), "(!charge r1)", "!charge");
        Assert.Equal("(OR (DOCKED R1) (CABLE R1))", P(Assert.IsType<ApplyFailure.PreconditionFailed>(andFailure).Literal));

        var (_, single) = Try(s, State("()"), "(!beep r1)", "!beep");
        Assert.Equal("(ROBOT R1)", P(Assert.IsType<ApplyFailure.PreconditionFailed>(single).Literal));
    }

    [Fact]
    public void ProtectionViolated_NamesTheProtection_AndTheStateIsUnchanged()
    {
        var s = Load(File.ReadAllText(Repo("tests/fixtures/examples/protection-test.lisp")), "protection-test-domain");
        var state = State("((prop))");
        var protections = OperatorApplication.Apply(s.Prover, state, R("(!add-protect)"), Op(s, "!add-protect"), null,
            ProtectionList.Empty)!.Protections;
        var before = state.Atoms().Select(P).ToList();

        var (applied, failure) = Try(s, state, "(!negative-op)", "!negative-op", protections);

        Assert.Null(applied);
        Assert.Equal("(PROP)", P(Assert.IsType<ApplyFailure.ProtectionViolated>(failure).Protection));
        Assert.Equal(before, state.Atoms().Select(P));
    }

    [Fact]
    public void Apply_StillReturnsNullWithoutACause()
    {
        // The existing entry point is unchanged: same nulls, no diagnosis.
        var s = Load(Moves, "moves");
        Assert.Null(OperatorApplication.Apply(s.Prover, State(Start), R("(!move r1 b c)"), Op(s, "!move"), null, ProtectionList.Empty));
    }
}

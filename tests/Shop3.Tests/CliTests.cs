using Shop3.Cli;

namespace Shop3.Tests;

public class CliTests
{
    static (int Code, string Out, string Err) Run(params string[] args)
    {
        var o = new StringWriter(); var e = new StringWriter();
        var code = Program.Run(args, o, e);
        return (code, o.ToString().ReplaceLineEndings("\n"), e.ToString().ReplaceLineEndings("\n"));
    }

    [Fact] public void Plan_Delivery_PrintsPlanShFormat()
    {
        var (code, o, _) = Run("plan", TestPaths.Repo("docs/getting-started/delivery.lisp"));
        var sep = new string('=', 70);
        var expected = string.Join("\n", sep,
            "  1: (!MOVE R1 HALL OFFICE): 1.00", "  2: (!PICK-UP R1 LETTER OFFICE): 1.00", "  3: (!MOVE R1 OFFICE HALL): 1.00",
            "  4: (!MOVE R1 HALL LAB): 1.00", "  5: (!DROP R1 LETTER LAB): 1.00", "  6: (!MOVE R1 LAB HALL): 1.00",
            "  7: (!MOVE R1 HALL KITCHEN): 1.00", "  8: (!PICK-UP R1 PARCEL KITCHEN): 1.00", "  9: (!MOVE R1 KITCHEN HALL): 1.00",
            " 10: (!MOVE R1 HALL OFFICE): 1.00", " 11: (!DROP R1 PARCEL OFFICE): 1.00", sep) + "\n";
        Assert.Equal(0, code);
        Assert.Equal(expected, o);
    }

    [Fact] public void Plan_NoPlan_Exit1()
    {
        var f = Path.Combine(Path.GetTempPath(), $"noplan-{Guid.NewGuid():N}.lisp");
        File.WriteAllText(f, "(defdomain d ((:operator (!a) ((never)) () ()) (:method (m) () ((!a)))))\n(defproblem p d () ((m)))");
        try
        {
            var (code, o, e) = Run("plan", f);
            Assert.Equal(1, code); Assert.Equal("", o); Assert.Equal("plan: no plan for P\n", e);
        }
        finally { File.Delete(f); }
    }

    [Fact] public void Plan_MissingFile_Exit1()
    {
        var (code, _, e) = Run("plan", "/nonexistent/x.lisp");
        Assert.Equal(1, code); Assert.StartsWith("plan: no such file", e);
    }

    [Fact] public void Plan_Tree_PrintsTreeAfterPlan()
    {
        var (code, o, e) = Run("plan", "--tree", TestPaths.Repo("docs/getting-started/delivery.lisp"));
        Assert.Equal(0, code); Assert.Equal("", e);
        var sep = new string('=', 70);
        var afterPlan = o[(o.LastIndexOf(sep, StringComparison.Ordinal) + sep.Length)..];
        // plan.sh pretty-prints the same form over several lines; the port prints it on one line.
        Assert.StartsWith("\n\n(((DELIVER-ALL) NEXT (((DELIVER LETTER LAB) #:METH-DELIVER", afterPlan);
        Assert.EndsWith(" ((DELIVER-ALL) NIL NIL))))))\n", afterPlan);
        Assert.Single(afterPlan.Trim('\n').Split('\n'));
    }

    static string Json(string name) => TestPaths.Repo("tests/fixtures/json/" + name);

    [Fact] public void Plan_Json_SameOutputAsLisp()
    {
        var lisp = Run("plan", TestPaths.Repo("docs/getting-started/delivery.lisp"));
        var json = Run("plan", Json("delivery.domain.json"), Json("delivery.morning-mail.problem.json"));
        Assert.Equal(0, json.Code); Assert.Equal("", json.Err);
        Assert.Equal(lisp.Out, json.Out);
    }

    [Fact] public void Plan_MixedLispDomainJsonProblem()
    {
        var f = Path.Combine(Path.GetTempPath(), $"mixed-{Guid.NewGuid():N}.lisp");
        File.WriteAllText(f, File.ReadAllText(TestPaths.Repo("docs/getting-started/delivery.lisp")).Split("(defproblem")[0]);
        try
        {
            var lisp = Run("plan", TestPaths.Repo("docs/getting-started/delivery.lisp"));
            var json = Run("plan", f, Json("delivery.morning-mail.problem.json"));
            Assert.Equal(0, json.Code); Assert.Equal(lisp.Out, json.Out);
        }
        finally { File.Delete(f); }
    }

    [Fact] public void ToLisp_PrintsDefdomain()
    {
        var (code, o, e) = Run("to-lisp", Json("delivery.domain.json"), Json("delivery.morning-mail.problem.json"));
        Assert.Equal(0, code); Assert.Equal("", e);
        var lines = o.TrimEnd('\n').Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("(DEFDOMAIN ", lines[0]);
        Assert.StartsWith("(DEFPROBLEM ", lines[1]);
    }

    [Fact] public void ToLisp_BadDocument_Exit1()
    {
        var f = Path.Combine(Path.GetTempPath(), $"bad-{Guid.NewGuid():N}.json");
        File.WriteAllText(f, "{\"domain\": 3}");
        try
        {
            var (code, o, e) = Run("to-lisp", f);
            Assert.Equal(1, code); Assert.Equal("", o); Assert.StartsWith("to-lisp: ", e);
        }
        finally { File.Delete(f); }
    }

    [Fact] public void Validate_ReportsPathAndExit1()
    {
        var f = Path.Combine(Path.GetTempPath(), $"bad-{Guid.NewGuid():N}.json");
        File.WriteAllText(f, "{\"domain\": 3}");
        try
        {
            var (code, o, _) = Run("validate", f);
            Assert.Equal(1, code);
            Assert.StartsWith($"{f}: error: ", o);
            Assert.DoesNotContain(": ok", o);
        }
        finally { File.Delete(f); }
    }

    [Fact] public void Validate_OkExit0()
    {
        var f = Json("delivery.domain.json");
        var (code, o, _) = Run("validate", f, Json("delivery.morning-mail.problem.json"));
        Assert.Equal(0, code);
        Assert.Equal($"{f}: ok\n{Json("delivery.morning-mail.problem.json")}: ok\n", o);
    }

    [Fact] public void Usage_DescribesAllCommands()
    {
        var (_, o, _) = Run("--help");
        Assert.Contains("shop3 plan", o); Assert.Contains("shop3 to-lisp", o); Assert.Contains("shop3 validate", o);
    }
}

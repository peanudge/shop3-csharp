using System.Text.Json.Nodes;
using Shop3.Cli;
using Shop3.Planning;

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
        var (code, o, _) = Run("plan", TestPaths.Repo("../docs/getting-started/delivery.lisp"));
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
        var (code, o, e) = Run("plan", "--tree", TestPaths.Repo("../docs/getting-started/delivery.lisp"));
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
        var lisp = Run("plan", TestPaths.Repo("../docs/getting-started/delivery.lisp"));
        var json = Run("plan", Json("delivery.domain.json"), Json("delivery.morning-mail.problem.json"));
        Assert.Equal(0, json.Code); Assert.Equal("", json.Err);
        Assert.Equal(lisp.Out, json.Out);
    }

    [Fact] public void Plan_MixedLispDomainJsonProblem()
    {
        var f = Path.Combine(Path.GetTempPath(), $"mixed-{Guid.NewGuid():N}.lisp");
        File.WriteAllText(f, File.ReadAllText(TestPaths.Repo("../docs/getting-started/delivery.lisp")).Split("(defproblem")[0]);
        try
        {
            var lisp = Run("plan", TestPaths.Repo("../docs/getting-started/delivery.lisp"));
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

    [Fact] public void Validate_DomainDeclaringFunctions_DoesNotCrash()
    {
        var f = Temp("""{"domain":"fd","functions":["door-open"],"operators":[{"task":["!x",{"var":"a"}],"pre":[{"call":"door-open","args":[{"var":"a"}]}]}]}""", "fd");
        try
        {
            var (code, o, _) = Run("validate", f);
            Assert.Equal(0, code);
            Assert.Equal($"{f}: ok\n", o);
        }
        finally { File.Delete(f); }
    }

    [Fact] public void Usage_DescribesAllCommands()
    {
        var (_, o, _) = Run("--help");
        Assert.Contains("shop3 plan", o); Assert.Contains("shop3 to-lisp", o); Assert.Contains("shop3 validate", o);
    }

    const string WarnDomain = """{"domain":"w","operators":[{"task":["!a",{"const":"x"}],"add":[["f"]]}],"methods":[{"task":["m"],"branches":[{"subtasks":[["!a",{"const":"x"}]]}]}]}""";

    static string Temp(string text, string name)
    {
        var f = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-{name}.json");
        File.WriteAllText(f, text);
        return f;
    }

    [Fact] public void Plan_JsonDomainWarning_PrintedToStderr()
    {
        var d = Temp(WarnDomain, "d"); var p = Temp("""{"problem":"p","domain":"w","facts":[],"tasks":[["m"]]}""", "p");
        try
        {
            var (code, o, e) = Run("plan", d, p);
            Assert.Equal(0, code);
            Assert.Contains($"plan: warning: {d}: ", e);
            Assert.Contains("is a constant", e);
        }
        finally { File.Delete(d); File.Delete(p); }
    }

    [Fact] public void Validate_PrintsWarningLine()
    {
        var d = Temp(WarnDomain, "d");
        try
        {
            var (code, o, _) = Run("validate", d);
            Assert.Equal(0, code);
            Assert.Contains($"{d}: warning: ", o);
            Assert.EndsWith($"{d}: ok\n", o);
        }
        finally { File.Delete(d); }
    }

    [Fact] public void Validate_ProblemCheckedAgainstDomainInInvocation()
    {
        var d = Json("delivery.domain.json");
        var p = Temp("""{"problem":"p","domain":"delivery","facts":[],"tasks":[["no-such-task"]]}""", "p");
        try
        {
            var (code, o, _) = Run("validate", d, p);
            Assert.Equal(1, code);
            Assert.Contains($"{p}: error: ", o);
            Assert.Contains("no-such-task", o);
            // Without a domain document the task check is skipped.
            Assert.Equal(0, Run("validate", p).Code);
        }
        finally { File.Delete(p); }
    }

    [Fact] public void Validate_ProblemWithoutDomainKey_UsesLastValidDomain()
    {
        var d = Json("delivery.domain.json");
        var p = Temp("""{"problem":"p","facts":[],"tasks":[["no-such-task"]]}""", "p");
        try { Assert.Equal(1, Run("validate", d, p).Code); }
        finally { File.Delete(p); }
    }

    [Fact] public void Validate_InvalidDomain_SkipsTaskCheckForProblems()
    {
        var bad = Temp("""{"domain":"delivery","operators":3}""", "d");
        var p = Temp("""{"problem":"p","domain":"delivery","facts":[],"tasks":[["no-such-task"]]}""", "p");
        try
        {
            var (code, o, _) = Run("validate", bad, p);
            Assert.Equal(1, code);
            Assert.Contains($"{p}: ok", o);
        }
        finally { File.Delete(bad); File.Delete(p); }
    }

    [Fact] public void ValidateAndToLisp_MissingFile_Exit1()
    {
        var (c1, _, e1) = Run("validate", "/nonexistent/x.json");
        Assert.Equal(1, c1); Assert.StartsWith("validate: no such file", e1);
        var (c2, _, e2) = Run("to-lisp", "/nonexistent/x.json");
        Assert.Equal(1, c2); Assert.StartsWith("to-lisp: no such file", e2);
    }

    const string LetDomain = """{"domain":"d1","operators":[{"task":["!a",{"var":"x"}],"pre":[["p",{"var":"x"}]]}],"methods":[{"task":["m"],"branches":[{"pre":[["p",{"var":"y"}],{"eval":{"lisp":"(let ((a 1)) a)"}}],"subtasks":[["!a",{"var":"y"}]]}]}]}""";

    [Fact] public void Validate_ParserStageError_Exit1()
    {
        var d = Temp(LetDomain, "d");
        try
        {
            var (code, o, _) = Run("validate", d);
            Assert.Equal(1, code);
            Assert.StartsWith($"{d}: error: methods[0]: ", o);
            Assert.DoesNotContain(": ok", o);
        }
        finally { File.Delete(d); }
    }

    [Fact] public void Plan_JsonParserStageError_NamesFile()
    {
        var d = Temp(LetDomain, "d");
        try
        {
            var (code, _, e) = Run("plan", d);
            Assert.Equal(1, code);
            Assert.StartsWith($"plan: {d}: methods[0]: ", e);
        }
        finally { File.Delete(d); }
    }

    [Fact] public void Validate_FunctionDomainProblem_TaskChecked()
    {
        var d = Temp("""{"domain":"fd","functions":["door-open"],"operators":[{"task":["!x",{"var":"a"}],"pre":[{"call":"door-open","args":[{"var":"a"}]}]}]}""", "fd");
        var p = Temp("""{"problem":"p","domain":"fd","tasks":[["no-such-task"]]}""", "p");
        try
        {
            var (code, o, _) = Run("validate", d, p);
            Assert.Equal(1, code);
            Assert.Contains($"{d}: ok\n", o);
            Assert.Contains($"{p}: error: tasks[0]: ", o);
        }
        finally { File.Delete(d); File.Delete(p); }
    }

    [Fact] public void Validate_ProblemNamingMissingDomain_Warns()
    {
        var p = Temp("""{"problem":"p","domain":"elsewhere","tasks":[["t"]]}""", "p");
        try
        {
            var (code, o, _) = Run("validate", p);
            Assert.Equal(0, code);
            Assert.Equal($"{p}: warning: domain: domain 'elsewhere' was not given; task checks skipped\n{p}: ok\n", o);
        }
        finally { File.Delete(p); }
    }

    [Fact] public void ToLisp_PrintsWarningsToStderr()
    {
        var d = Temp(WarnDomain, "d");
        try
        {
            var (code, o, e) = Run("to-lisp", d);
            Assert.Equal(0, code);
            Assert.StartsWith("(DEFDOMAIN ", o);
            Assert.Contains($"to-lisp: warning: {d}: operators[0].task[1]: ", e);
        }
        finally { File.Delete(d); }
    }

    // ---- plan --json (ADR-009) ----

    static string Delivery => TestPaths.Repo("../docs/getting-started/delivery.lisp");

    [Fact] public void PlanJson_Delivery_PrintsJsonDocument()
    {
        var (code, o, e) = Run("plan", "--json", Delivery);
        Assert.Equal(0, code);
        Assert.Equal("", e);
        var doc = JsonNode.Parse(o)!;
        Assert.Equal("morning-mail", (string?)doc["problem"]);
        var steps = Assert.Single(doc["plans"]!.AsArray())!["steps"]!.AsArray();
        Assert.Equal(11, steps.Count);
        Assert.Equal("""["!move","r1","hall","office"]""", steps[0]!["action"]!.ToJsonString());
        Assert.DoesNotContain("=====", o);
    }

    [Fact] public void PlanJson_StepsAreTheTextPlan()
    {
        var text = Run("plan", Delivery).Out.Split('\n').Where(l => l.Contains(": (")).Select(l => l.Split(": ")[1]).ToList();
        var steps = JsonNode.Parse(Run("plan", "--json", Delivery).Out)!["plans"]![0]!["steps"]!.AsArray();
        Assert.Equal(text, steps.Select(s => Shop3.Syntax.SExprPrinter.Print(Shop3.Json.JsonToSexpr.Term(s!["action"]!))).ToList());
    }

    [Fact] public void PlanJson_WhichAll_EveryPlan()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Delivery);
        int expected = lib.FindPlans(lib.LastProblem!, new PlanOptions { Which = Which.All }).Plans.Count;
        Assert.True(expected > 1);
        var doc = JsonNode.Parse(Run("plan", "--json", "--which", "all", Delivery).Out)!;
        Assert.Equal(expected, doc["plans"]!.AsArray().Count);
    }

    [Fact] public void PlanJson_Tree()
    {
        var (code, o, _) = Run("plan", "--json", "--tree", Delivery);
        Assert.Equal(0, code);
        var root = JsonNode.Parse(o)!["plans"]![0]!["tree"]![0]!;
        Assert.Equal("""["deliver-all"]""", root["task"]!.ToJsonString());
    }

    [Fact] public void PlanJson_JsonInput()
    {
        var (code, o, _) = Run("plan", "--json", Json("delivery.domain.json"), Json("delivery.morning-mail.problem.json"));
        Assert.Equal(0, code);
        Assert.Equal(11, JsonNode.Parse(o)!["plans"]![0]!["steps"]!.AsArray().Count);
    }

    [Fact] public void PlanJson_NoPlan_EmptyPlansAndExit1()
    {
        var f = Path.GetTempFileName() + ".lisp";
        File.WriteAllText(f, File.ReadAllText(Delivery).Replace("(destination letter lab)", "(destination letter roof)"));
        try
        {
            var (code, o, e) = Run("plan", "--json", f);
            Assert.Equal(1, code);
            Assert.Empty(JsonNode.Parse(o)!["plans"]!.AsArray());
            Assert.Contains("no plan for MORNING-MAIL", e);
        }
        finally { File.Delete(f); }
    }
}

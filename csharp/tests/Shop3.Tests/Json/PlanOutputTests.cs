using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Shop3.Json;
using Shop3.Model;
using Shop3.Planning;
using Shop3.Syntax;
using static Shop3.Tests.TestPaths;

namespace Shop3.Tests.Json;

/// <summary>ShopJson.WritePlans: plan results as JSON (spec 2026-12-05-json-plan-output-design.md, ADR-009).</summary>
public class PlanOutputTests
{
    static (Shop3Library Lib, Problem Problem) Delivery()
    {
        var lib = new Shop3Library();
        lib.LoadFile(Repo("../docs/getting-started/delivery.lisp"));
        return (lib, lib.LastProblem!);
    }

    static JsonNode Write(PlanOptions? options = null)
    {
        var (lib, problem) = Delivery();
        return JsonNode.Parse(ShopJson.WritePlans(lib.FindPlans(problem, options), problem))!;
    }

    static string Compact(JsonNode? n) => n!.ToJsonString();

    // ---- document shape ----

    [Fact] public void Delivery_DocumentShape()
    {
        var doc = Write();
        Assert.Equal("morning-mail", (string?)doc["problem"]);
        Assert.Equal("delivery", (string?)doc["domain"]);
        Assert.False((bool)doc["timedOut"]!);
        var plan = Assert.Single(doc["plans"]!.AsArray())!;
        Assert.Equal("11.0", Compact(plan["cost"]));
        var steps = plan["steps"]!.AsArray();
        Assert.Equal(11, steps.Count);
        Assert.Equal("""["!move","r1","hall","office"]""", Compact(steps[0]!["action"]));
        Assert.Equal("""["!pick-up","r1","letter","office"]""", Compact(steps[1]!["action"]));
        Assert.Equal("1.0", Compact(steps[0]!["cost"]));
        Assert.Null(plan["tree"]);
        Assert.Null(plan["finalState"]);
        var stats = doc["stats"]!;
        Assert.True((int)stats["expansions"]! > 0);
        Assert.True((int)stats["inferences"]! > 0);
        Assert.Equal(JsonValueKind.Number, stats["elapsedMs"]!.GetValueKind());
        Assert.DoesNotContain(".", Compact(stats["elapsedMs"]));
    }

    [Fact] public void Delivery_StepsMatchPlanText()
    {
        var (lib, problem) = Delivery();
        var result = lib.FindPlans(problem, new PlanOptions { Which = Which.All });
        var doc = JsonNode.Parse(ShopJson.WritePlans(result, problem))!;
        var plans = doc["plans"]!.AsArray();
        Assert.Equal(result.Plans.Count, plans.Count);
        for (int p = 0; p < plans.Count; p++)
        {
            var steps = plans[p]!["steps"]!.AsArray();
            Assert.Equal(result.Plans[p].Steps.Count, steps.Count);
            for (int i = 0; i < steps.Count; i++)
                Assert.Equal(SExprPrinter.Prin1(result.Plans[p].Steps[i].Action), SExprPrinter.Prin1(JsonToSexpr.Term(steps[i]!["action"]!)));
        }
    }

    [Fact] public void WithoutProblem_OmitsNames()
    {
        var (lib, problem) = Delivery();
        var doc = JsonNode.Parse(ShopJson.WritePlans(lib.FindPlans(problem)))!;
        Assert.Null(doc["problem"]);
        Assert.Null(doc["domain"]);
        Assert.Single(doc["plans"]!.AsArray());
    }

    [Fact] public void NoPlan_EmptyPlans()
    {
        var lib = new Shop3Library();
        lib.LoadText(File.ReadAllText(Repo("../docs/getting-started/delivery.lisp")).Replace("(destination letter lab)", "(destination letter roof)"));
        var doc = JsonNode.Parse(ShopJson.WritePlans(lib.FindPlans(lib.LastProblem!), lib.LastProblem))!;
        Assert.Empty(doc["plans"]!.AsArray());
    }

    [Fact] public void Indented_ByDefault_CompactOnRequest()
    {
        var (lib, problem) = Delivery();
        var r = lib.FindPlans(problem);
        Assert.Contains("\n", ShopJson.WritePlans(r, problem));
        Assert.DoesNotContain("\n", ShopJson.WritePlans(r, problem, indented: false));
    }

    // ---- plan tree and final state ----

    [Fact] public void Tree_ComplexAndPrimitiveNodes()
    {
        var plan = Write(new PlanOptions { PlanTree = true })["plans"]![0]!;
        var root = Assert.Single(plan["tree"]!.AsArray())!;
        Assert.Equal("""["deliver-all"]""", Compact(root["task"]));
        Assert.Equal("next", (string?)root["method"]);
        var deliver = root["children"]![0]!;
        Assert.Equal("""["deliver","letter","lab"]""", Compact(deliver["task"]));
        Assert.True(deliver.AsObject().ContainsKey("method"));
        Assert.Null(deliver["method"]);   // an unnamed branch: SHOP3's generated label is not written
        var goTo = deliver["children"]![0]!;
        Assert.Equal("one-step", (string?)goTo["method"]);
        var move = Assert.Single(goTo["children"]!.AsArray())!;
        Assert.Equal("""{"step":0,"action":["!move","r1","hall","office"],"cost":1.0}""", Compact(move));
    }

    [Fact] public void Tree_StepIndexesPointIntoSteps()
    {
        var plan = Write(new PlanOptions { PlanTree = true })["plans"]![0]!;
        var steps = plan["steps"]!.AsArray();
        var seen = new List<int>();
        void Walk(JsonNode n)
        {
            if (n["step"] is { } s)
            {
                seen.Add((int)s);
                Assert.Equal(Compact(steps[(int)s]!["action"]), Compact(n["action"]));
            }
            else foreach (var c in n["children"]!.AsArray()) Walk(c!);
        }
        foreach (var r in plan["tree"]!.AsArray()) Walk(r!);
        Assert.Equal(Enumerable.Range(0, steps.Count), seen);
    }

    [Fact] public void FinalState_WhenCollected()
    {
        var plan = Write(new PlanOptions { CollectState = true })["plans"]![0]!;
        var facts = plan["finalState"]!.AsArray().Select(Compact).ToList();
        Assert.Contains("""["at","r1","office"]""", facts);
        Assert.Contains("""["at","parcel","office"]""", facts);
        Assert.Null(plan["tree"]);
    }

    // ---- schema ----

    [Theory, InlineData(false), InlineData(true)]
    public void Output_ValidatesAgainstPlanSchema(bool full)
    {
        var options = full ? new PlanOptions { Which = Which.All, PlanTree = true, CollectState = true } : null;
        var (lib, problem) = Delivery();
        var doc = JsonDocument.Parse(ShopJson.WritePlans(lib.FindPlans(problem, options), problem)).RootElement;
        var schema = JsonSchema.FromText(ShopJson.PlanSchema);
        var result = schema.Evaluate(doc, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(result.IsValid, string.Join("\n", (result.Details ?? []).Where(d => d.Errors is not null).SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}"))));
    }

    [Fact] public void PlanSchema_RejectsWrongShape()
    {
        var schema = JsonSchema.FromText(ShopJson.PlanSchema);
        Assert.False(schema.Evaluate(JsonDocument.Parse("""{"plans": [{"steps": []}], "timedOut": false}""").RootElement).IsValid);
        Assert.False(schema.Evaluate(JsonDocument.Parse("""{"plans": [], "timedOut": false, "stats": {"expansions": 1, "inferences": 1, "elapsedMs": 0}, "extra": 1}""").RootElement).IsValid);
    }

    // ---- value notation ----

    public static TheoryData<string, object> Values => new()
    {
        { "\"hall\"", Symbol.Intern("HALL") },
        { "\"!move\"", Symbol.Intern("!MOVE") },
        { "\":k\"", Symbol.Keyword("K") },
        { "\"t\"", Symbol.T },
        { "[]", Symbol.Nil },
        { """{"var":"x"}""", Symbol.Intern("?X") },
        { """{"str":"Hi \"there\""}""", "Hi \"there\"" },
        { """{"str":"배달 완료"}""", "배달 완료" },
        { "3", 3L },
        { "-7", -7L },
        { "1.5", 1.5f },
        { "2.0", 2f },
        { "1E+20", 1e20f },
        { """["a",["b",1]]""", TestPaths.R("(a (b 1))") },
        { """{"lisp":"1.5d0"}""", 1.5d },
        { """{"lisp":"1/2"}""", new Ratio(1, 2) },
        { """{"lisp":"(A . B)"}""", TestPaths.R("(a . b)") },
        { """{"lisp":"123456789012345678901234567890"}""", BigInteger.Parse("123456789012345678901234567890") },
    };

    [Theory, MemberData(nameof(Values))]
    public void Value_Notation(string expected, object value) => Assert.Equal(expected, ShopJson.WriteValue(value));

    [Fact] public void Value_SymbolThatDoesNotReadBackFromLowerCase_UsesLispEscape()
    {
        Assert.StartsWith("{\"lisp\":", ShopJson.WriteValue(Symbol.Intern("123")));      // lower case reads as a number
        Assert.StartsWith("{\"lisp\":", ShopJson.WriteValue(Symbol.Intern("Mixed")));    // has lower-case letters
        Assert.StartsWith("{\"lisp\":", ShopJson.WriteValue(Symbol.Intern("A B")));      // has a space
        Assert.StartsWith("{\"lisp\":", ShopJson.WriteValue(Symbol.Intern("ZONE:1")));   // ':' inside a name
    }

    [Theory]
    [InlineData("(at r1 hall)")]
    [InlineData("(p :k 3 1.5 \"s\" (nested list) nil)")]
    [InlineData("(q -2 0.25 big-name-with-dashes !x)")]
    public void Value_ReadsBackAsTheSameLispValue(string lisp)
    {
        var value = TestPaths.R(lisp);
        var back = JsonToSexpr.Term(JsonNode.Parse(ShopJson.WriteValue(value))!);
        Assert.Equal(SExprPrinter.Prin1(value), SExprPrinter.Prin1(back));
    }
}

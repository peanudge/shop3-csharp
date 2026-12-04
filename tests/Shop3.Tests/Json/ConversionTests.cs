using System.Text.Json.Nodes;
using Shop3.Json;
using Shop3.Syntax;

namespace Shop3.Tests.Json;

/// <summary>
/// JSON → SHOP3 S-expression conversion (spec §4): every construct converts to the structure the reader produces for
/// the equivalent .lisp text, and <see cref="ShopJson.ToLisp"/> prints text that reads back to that structure.
/// </summary>
public class ConversionTests
{
    static JsonNode J(string json) => JsonNode.Parse(json)!;

    static void Same(string expectedLisp, object actual)
    {
        var expected = SExprReader.ReadOne(expectedLisp);
        Assert.True(Lisp.Equal(expected, actual),
            $"expected {SExprPrinter.Prin1(expected)}\n  actual {SExprPrinter.Prin1(actual)}");
    }

    // ---- §4.1 terms ----

    [Fact] public void Term_Var() => Same("?robot", JsonToSexpr.Term(J("""{"var": "robot"}""")));
    [Fact] public void Term_Anon() => Same("?_", JsonToSexpr.Term(J("""{"var": "_"}""")));
    [Fact] public void Term_Const() => Same("hall", JsonToSexpr.Term(J("""{"const": "hall"}""")));
    [Fact] public void Term_Keyword() => Same(":k", JsonToSexpr.Term(J("""{"const": ":k"}""")));
    [Fact] public void Term_T_And_Nil()
    {
        Assert.Same(Symbol.T, JsonToSexpr.Term(J("""{"const": "t"}""")));
        Assert.Same(Symbol.Nil, JsonToSexpr.Term(J("""{"const": "nil"}""")));
    }

    [Fact] public void Term_Int()
    {
        var x = JsonToSexpr.Term(J("3"));
        Assert.IsType<long>(x);
        Same("3", x);
    }

    [Fact] public void Term_Decimal_IsSingleFloat()
    {
        var x = JsonToSexpr.Term(J("1.5"));
        Assert.Equal(1.5f, Assert.IsType<float>(x));
        Same("1.5", x);
    }

    [Fact] public void Term_DecimalExponent_IsSingleFloat() => Assert.Equal(1000f, Assert.IsType<float>(JsonToSexpr.Term(J("1e3"))));

    [Fact] public void Term_DecimalWithZeroFraction_IsFloat() => Assert.Equal(2f, Assert.IsType<float>(JsonToSexpr.Term(J("2.0"))));

    [Fact] public void Term_DecimalOutOfSingleRange_Throws()
    {
        var e = Assert.Throws<JsonFormatException>(() =>
            JsonToSexpr.Domain(J("""{"domain": "d", "operators": [{"task": ["!a", 1.5e40]}]}""")));
        Assert.Equal("operators[0].task[1]", Assert.Single(e.Errors).Path);
    }

    [Fact] public void Term_Str()
    {
        var x = JsonToSexpr.Term(J("""{"str": "Hi"}"""));
        Assert.Equal("Hi", Assert.IsType<string>(x));
    }

    [Fact] public void Term_List() => Same("(a ?x 1 (b))", JsonToSexpr.Term(J("""[{"const": "a"}, {"var": "x"}, 1, [{"const": "b"}]]""")));
    [Fact] public void Term_EmptyList() => Assert.Same(Symbol.Nil, JsonToSexpr.Term(J("[]")));

    // ---- §4.3 conditions ----

    [Fact] public void Cond_Atom() => Same("(at ?r hall)", JsonToSexpr.Cond(J("""["at", {"var": "r"}, {"const": "hall"}]""")));
    [Fact] public void Cond_And() => Same("(and (a) (b))", JsonToSexpr.Cond(J("""{"and": [["a"], ["b"]]}""")));
    [Fact] public void Cond_Or() => Same("(or (a) (b))", JsonToSexpr.Cond(J("""{"or": [["a"], ["b"]]}""")));
    [Fact] public void Cond_Not() => Same("(not (a ?x))", JsonToSexpr.Cond(J("""{"not": ["a", {"var": "x"}]}""")));
    [Fact] public void Cond_Imply() => Same("(imply (a) (b))", JsonToSexpr.Cond(J("""{"imply": [["a"], ["b"]]}""")));

    [Fact] public void Cond_Forall() => Same("(forall (?x) ((p ?x)) ((q ?x)))", JsonToSexpr.Cond(J("""
        {"forall": {"vars": [{"var": "x"}], "bounds": [["p", {"var": "x"}]], "cond": [["q", {"var": "x"}]]}}
        """)));

    [Fact] public void Cond_Exists() => Same("(exists (?x ?y) ((p ?x ?y)) nil)", JsonToSexpr.Cond(J("""
        {"exists": {"vars": [{"var": "x"}, {"var": "y"}], "bounds": [["p", {"var": "x"}, {"var": "y"}]], "cond": []}}
        """)));

    [Fact] public void Cond_SetOf() => Same("(setof ?x (p ?x) ?xs)", JsonToSexpr.Cond(J("""
        {"setOf": {"term": {"var": "x"}, "cond": ["p", {"var": "x"}], "result": {"var": "xs"}}}
        """)));

    [Fact] public void Cond_BagOf() => Same("(bagof (?x ?y) (and (p ?x) (q ?y)) ?xs)", JsonToSexpr.Cond(J("""
        {"bagOf": {"term": [{"var": "x"}, {"var": "y"}], "cond": {"and": [["p", {"var": "x"}], ["q", {"var": "y"}]]}, "result": {"var": "xs"}}}
        """)));

    // Spec §4.5: a variable argument of a call is passed as data, so it is quoted (also for Lisp built-ins).
    [Fact] public void Cond_Assign() => Same("(assign ?v (+ '?a 1))", JsonToSexpr.Cond(J("""
        {"assign": {"var": {"var": "v"}, "value": {"call": "+", "args": [{"var": "a"}, 1]}}}
        """)));

    // assign evaluates its value (theorem-prover.lisp:591), so a value is data: quoted unless a number/string/keyword.
    [Fact] public void Cond_Assign_ConstValue_IsQuoted() => Same("(assign ?v 'hall)", JsonToSexpr.Cond(J("""
        {"assign": {"var": {"var": "v"}, "value": {"const": "hall"}}}
        """)));

    [Fact] public void Cond_Assign_VarAndListValues_AreQuoted()
    {
        Same("(assign ?v '?w)", JsonToSexpr.Cond(J("""{"assign": {"var": {"var": "v"}, "value": {"var": "w"}}}""")));
        Same("(assign* ?v '(a b))", JsonToSexpr.Cond(J("""{"assignEach": {"var": {"var": "v"}, "value": [{"const": "a"}, {"const": "b"}]}}""")));
    }

    [Fact] public void Cond_Assign_NumberStringKeyword_AsIs()
    {
        Same("(assign ?v 2)", JsonToSexpr.Cond(J("""{"assign": {"var": {"var": "v"}, "value": 2}}""")));
        Same("(assign ?v \"s\")", JsonToSexpr.Cond(J("""{"assign": {"var": {"var": "v"}, "value": {"str": "s"}}}""")));
        Same("(assign ?v :k)", JsonToSexpr.Cond(J("""{"assign": {"var": {"var": "v"}, "value": {"const": ":k"}}}""")));
    }

    [Fact] public void Cond_AssignEach() => Same("(assign* ?v (list 1 2))", JsonToSexpr.Cond(J("""
        {"assignEach": {"var": {"var": "v"}, "value": {"call": "list", "args": [1, 2]}}}
        """)));

    [Fact] public void Cond_Call_QuotesDataArgs() => Same("(call door-open '?r 3 \"s\" :k)", JsonToSexpr.Cond(J("""
        {"call": "door-open", "args": [{"var": "r"}, 3, {"str": "s"}, {"const": ":k"}]}
        """)));

    [Fact] public void Cond_Call_QuotesConstsAndLists_EvaluatesCallsAndLisp() =>
        Same("(call f 'hall '(a ?x) 'nil 't 1.5 (g 'b) (h 1))", JsonToSexpr.Cond(J("""
        {"call": "f", "args": [{"const": "hall"}, [{"const": "a"}, {"var": "x"}], [], {"const": "t"}, 1.5,
                               {"call": "g", "args": [{"const": "b"}]}, {"lisp": "(h 1)"}]}
        """)));

    [Fact] public void Cond_Eval_Nested() => Same("(eval (not (eq '?x '?y)))", JsonToSexpr.Cond(J("""
        {"eval": {"call": "not", "args": [{"call": "eq", "args": [{"var": "x"}, {"var": "y"}]}]}}
        """)));

    // §4.5 "{"eval": expr} follows the same rule: a value is that value" — a symbol is data, not a Lisp variable.
    [Fact] public void Cond_Eval_Value_IsQuoted() => Same("(eval '?x)", JsonToSexpr.Cond(J("""{"eval": {"var": "x"}}""")));

    // enforce passes its error arguments to ERROR unevaluated, so they are written as they are.
    [Fact] public void Cond_Enforce() => Same("(enforce (p ?x) \"no p for ~a\" ?x)", JsonToSexpr.Cond(J("""
        {"enforce": {"cond": ["p", {"var": "x"}], "error": [{"str": "no p for ~a"}, {"var": "x"}]}}
        """)));

    [Fact] public void Cond_Lisp() => Same("(p ?x (q))", JsonToSexpr.Cond(J("""{"lisp": "(p ?x (q))"}""")));

    [Fact] public void Cond_Lisp_UnreadableText_ThrowsWithPath()
    {
        var e = Assert.Throws<JsonFormatException>(() => JsonToSexpr.Domain(J("""
            {"domain": "d", "operators": [{"task": ["!a"], "pre": [{"lisp": "(p ?x"}]}]}
            """)));
        Assert.Equal("operators[0].pre[0].lisp", Assert.Single(e.Errors).Path);
    }

    [Fact] public void Cond_Lisp_TwoForms_Throws() =>
        Assert.Throws<JsonFormatException>(() => JsonToSexpr.Cond(J("""{"lisp": "(p) (q)"}""")));

    // ---- condition lists and query objects (pre, body) ----

    [Fact] public void CondList_Plain() => Same("((a) (not (b)))", JsonToSexpr.CondList(J("""[["a"], {"not": ["b"]}]""")));
    [Fact] public void CondList_Empty_IsNil() => Assert.Same(Symbol.Nil, JsonToSexpr.CondList(J("[]")));
    [Fact] public void Pre_First() => Same("(:first (p ?x) (q ?x))", JsonToSexpr.CondList(J("""{"first": [["p", {"var": "x"}], ["q", {"var": "x"}]]}""")));
    [Fact] public void Pre_SortBy_Asc() => Same("(:sort-by '?d ((p ?d)))", JsonToSexpr.CondList(J("""{"sortBy": {"key": {"var": "d"}, "cond": [["p", {"var": "d"}]]}}""")));
    [Fact] public void Pre_SortBy_AscExplicit() => Same("(:sort-by '?d ((p ?d)))", JsonToSexpr.CondList(J("""{"sortBy": {"key": {"var": "d"}, "order": "asc", "cond": [["p", {"var": "d"}]]}}""")));
    [Fact] public void Pre_SortBy_Desc() => Same("(:sort-by '?d #'> ((p ?d)))", JsonToSexpr.CondList(J("""{"sortBy": {"key": {"var": "d"}, "order": "desc", "cond": [["p", {"var": "d"}]]}}""")));
    [Fact] public void Pre_SortBy_Comparator() => Same("(:sort-by (dist '?d) #'closer ((p ?d)))", JsonToSexpr.CondList(J("""
        {"sortBy": {"key": {"call": "dist", "args": [{"var": "d"}]}, "comparator": "closer", "cond": [["p", {"var": "d"}]]}}
        """)));
    [Fact] public void Pre_Random() => Same("(:random (p ?x))", JsonToSexpr.CondList(J("""{"random": [["p", {"var": "x"}]]}""")));
    [Fact] public void Pre_Random_Several_IsAnd() => Same("(:random (and (p ?x) (q ?x)))", JsonToSexpr.CondList(J("""{"random": [["p", {"var": "x"}], ["q", {"var": "x"}]]}""")));
    [Fact] public void Pre_External() => Same("(:external (p ?x))", JsonToSexpr.CondList(J("""{"external": [["p", {"var": "x"}]]}""")));

    // ---- §4.4 effects ----

    [Fact] public void Effects_ProtectForallList() => Same("((a) (:protection (p ?x)) (forall (?y) ((q ?y)) ((r ?y))))", JsonToSexpr.Effects(J("""
        [["a"], {"protect": ["p", {"var": "x"}]},
         {"forall": {"vars": [{"var": "y"}], "bounds": [["q", {"var": "y"}]], "effects": [["r", {"var": "y"}]]}}]
        """)));

    [Fact] public void Effects_Lisp() => Same("((a) (b ?x))", JsonToSexpr.Effects(J("""[["a"], {"lisp": "(b ?x)"}]""")));
    [Fact] public void Effects_WholeListVar() => Same("?g", JsonToSexpr.Effects(J("""{"var": "g"}""")));
    [Fact] public void Effects_Empty_IsNil() => Assert.Same(Symbol.Nil, JsonToSexpr.Effects(J("[]")));

    // ---- §4.5 expressions ----

    [Fact] public void Expr_Call() => Same("(+ '?a 1)", JsonToSexpr.Expr(J("""{"call": "+", "args": [{"var": "a"}, 1]}""")));
    // The :sort-by key is evaluated per answer (theorem-prover.lisp:181), the cost per operator application
    // (task-reductions.lisp:155-157): a top-level value is data like a call argument.
    [Fact] public void Expr_Value_IsQuoted()
    {
        Same("'?a", JsonToSexpr.Expr(J("""{"var": "a"}""")));
        Same("'hall", JsonToSexpr.Expr(J("""{"const": "hall"}""")));
        Same("'(1 ?a)", JsonToSexpr.Expr(J("""[1, {"var": "a"}]""")));
    }

    [Fact] public void Expr_NumberStringKeyword_AsIs()
    {
        Assert.Equal(2.5f, JsonToSexpr.Expr(J("2.5")));
        Assert.Equal("s", JsonToSexpr.Expr(J("""{"str": "s"}""")));
        Same(":k", JsonToSexpr.Expr(J("""{"const": ":k"}""")));
    }

    [Fact] public void Operator_CostVar_IsQuoted() => Same("(defdomain (d) ((:operator (!a ?c) nil nil nil '?c)))", JsonToSexpr.Domain(J("""
        {"domain": "d", "operators": [{"task": ["!a", {"var": "c"}], "cost": {"var": "c"}}]}
        """)));
    [Fact] public void Expr_Lisp() => Same("(if ?a 1 2)", JsonToSexpr.Expr(J("""{"lisp": "(if ?a 1 2)"}""")));
    [Fact] public void Expr_Lisp_DoubleFloat() => Assert.Equal(1.5d, Assert.IsType<double>(JsonToSexpr.Expr(J("""{"lisp": "1.5d0"}"""))));

    // ---- §4.2/§4.6 tasks and task networks ----

    [Fact] public void TaskArg_Call() => Same("((!f (call g '?x) ?y))", JsonToSexpr.Net(J("""
        [["!f", {"call": "g", "args": [{"var": "x"}]}, {"var": "y"}]]
        """)));

    [Fact] public void Net_Plain() => Same("((a ?x) (!b))", JsonToSexpr.Net(J("""[["a", {"var": "x"}], ["!b"]]""")));
    [Fact] public void Net_Empty_IsNil() => Assert.Same(Symbol.Nil, JsonToSexpr.Net(J("[]")));
    [Fact] public void Net_Ordered_Single_IsWholeNet() => Same("(:ordered (a) (b))", JsonToSexpr.Net(J("""[{"ordered": [["a"], ["b"]]}]""")));
    [Fact] public void Net_Unordered() => Same("((:unordered (a) (:ordered (b) (c))) (d))", JsonToSexpr.Net(J("""
        [{"unordered": [["a"], {"ordered": [["b"], ["c"]]}]}, ["d"]]
        """)));
    [Fact] public void Net_Unordered_Single_IsWholeNet() => Same("(:unordered (a) (b))", JsonToSexpr.Net(J("""[{"unordered": [["a"], ["b"]]}]""")));
    [Fact] public void Net_Immediate() => Same("((:immediate !a ?x) (b))", JsonToSexpr.Net(J("""[{"immediate": ["!a", {"var": "x"}]}, ["b"]]""")));
    [Fact] public void Subtasks_Lisp() => Same("`(,@?tasks)", JsonToSexpr.Net(J("""{"lisp": "`(,@?tasks)"}""")));

    // ---- §4.7 domain documents ----

    const string DeliveryExpected = """
        (defdomain (delivery)
          ((:operator (!move ?robot ?from ?to)
                      ((at ?robot ?from) (connected ?from ?to))
                      ((at ?robot ?from))
                      ((at ?robot ?to))
                      1.0)
           (:operator (!pick-up ?robot ?pkg ?room)
                      ((at ?robot ?room) (at ?pkg ?room) (hand-empty ?robot))
                      ((at ?pkg ?room) (hand-empty ?robot))
                      ((holding ?robot ?pkg))
                      1.0)
           (:operator (!drop ?robot ?pkg ?room)
                      ((at ?robot ?room) (holding ?robot ?pkg))
                      ((holding ?robot ?pkg))
                      ((at ?pkg ?room) (hand-empty ?robot))
                      1.0)
           (:method (go-to ?robot ?to)
                    already-there
                    ((at ?robot ?to))
                    ()
                    one-step
                    ((at ?robot ?from) (connected ?from ?to))
                    ((!move ?robot ?from ?to))
                    via-hall
                    ((at ?robot ?from) (connected ?from hall) (connected hall ?to))
                    ((!move ?robot ?from hall) (!move ?robot hall ?to)))
           (:method (deliver ?pkg ?to)
                    ((at ?pkg ?from) (robot ?robot))
                    ((go-to ?robot ?from)
                     (!pick-up ?robot ?pkg ?from)
                     (go-to ?robot ?to)
                     (!drop ?robot ?pkg ?to)))
           (:method (deliver-all)
                    next
                    ((destination ?pkg ?to) (not (at ?pkg ?to)))
                    ((deliver ?pkg ?to) (deliver-all))
                    done
                    ()
                    ())))
        """;

    [Fact] public void Domain_Delivery_MatchesLisp() => Same(DeliveryExpected, JsonToSexpr.Domain(J(SchemaTests.DeliveryDomain)));

    [Fact] public void Operator_DefaultCost_Is6Element()
    {
        var form = JsonToSexpr.Domain(J("""{"domain": "d", "operators": [{"task": ["!a"]}]}"""));
        Same("(defdomain (d) ((:operator (!a) nil nil nil 1.0)))", form);
        var op = Lisp.Iterate(Lisp.Iterate(form).ElementAt(2)).Single();
        Assert.Equal(6, Lisp.Iterate(op).Count());
        Assert.IsType<float>(Lisp.Iterate(op).Last());
    }

    [Fact] public void Operator_AllParts() => Same("(defdomain (d) ((:operator (!a ?x) (:first (p ?x)) ?g ((q ?x)) (+ '?x 2))))", JsonToSexpr.Domain(J("""
        {"domain": "d", "operators": [{"task": ["!a", {"var": "x"}], "pre": {"first": [["p", {"var": "x"}]]},
          "delete": {"var": "g"}, "add": [["q", {"var": "x"}]], "cost": {"call": "+", "args": [{"var": "x"}, 2]}}]}
        """)));

    [Fact] public void Domain_Options_InKeyOrder() => Same("(defdomain (d :unique-method-names t :other 3) nil)", JsonToSexpr.Domain(J("""
        {"domain": "d", "options": {":unique-method-names": {"const": "t"}, ":other": 3}}
        """)));

    [Fact] public void Domain_ItemsOrdered_OperatorsMethodsAxioms() => Same("""
        (defdomain (d)
          ((:operator (!o) nil nil nil 1.0)
           (:method m-id (m ?x) b1 ((p ?x)) ((!o)) nil (:ordered (!o) (!o)))
           (:- (near ?a ?b) direct ((adj ?a ?b)) nil)))
        """, JsonToSexpr.Domain(J("""
        {"domain": "d",
         "axioms": [{"head": ["near", {"var": "a"}, {"var": "b"}],
                     "branches": [{"name": "direct", "body": [["adj", {"var": "a"}, {"var": "b"}]]}, {}]}],
         "methods": [{"id": "m-id", "task": ["m", {"var": "x"}],
                      "branches": [{"name": "b1", "pre": [["p", {"var": "x"}]], "subtasks": [["!o"]]},
                                   {"subtasks": [{"ordered": [["!o"], ["!o"]]}]}]}],
         "operators": [{"task": ["!o"]}]}
        """)));

    [Fact] public void Method_SubtasksLisp_ReplacesNet() => Same("(defdomain (d) ((:method (m ?ts) nil `(,@?ts))))", JsonToSexpr.Domain(J("""
        {"domain": "d", "methods": [{"task": ["m", {"var": "ts"}], "branches": [{"subtasks": {"lisp": "`(,@?ts)"}}]}]}
        """)));

    // ---- §4.8 problem documents ----

    [Fact] public void Problem_Delivery() => Same("""
        (defproblem morning-mail delivery
          ((robot r1) (at r1 hall) (hand-empty r1)
           (connected hall office) (connected office hall)
           (connected hall lab) (connected lab hall)
           (connected hall kitchen) (connected kitchen hall)
           (at letter office) (destination letter lab)
           (at parcel kitchen) (destination parcel office))
          ((deliver-all)))
        """, JsonToSexpr.Problem(J(SchemaTests.DeliveryProblem)));

    [Fact] public void Problem_DomainOmitted() => Same("(defproblem p ((at r1 hall 3 \"s\" (a b))) ((go r1)))", JsonToSexpr.Problem(J("""
        {"problem": "p", "facts": [["at", "r1", {"const": "hall"}, 3, {"str": "s"}, ["a", "b"]]], "tasks": [["go", "r1"]]}
        """)));

    [Fact] public void Problem_Empty() => Same("(defproblem p nil nil)", JsonToSexpr.Problem(J("""{"problem": "p"}""")));

    [Fact] public void Problem_SingleUnordered_IsWholeNet() => Same("(defproblem p d nil (:unordered (a) (b)))", JsonToSexpr.Problem(J("""
        {"problem": "p", "domain": "d", "tasks": [{"unordered": [["a"], ["b"]]}]}
        """)));

    [Fact] public void Problem_DomainWithoutTasks_UsesDomainOption()
    {
        var form = JsonToSexpr.Problem(J("""{"problem": "p", "domain": "d", "facts": [["a"]]}"""));
        Same("(defproblem (p :domain d) ((a)) nil)", form);
        var problem = Shop3.Parsing.ProblemParser.Parse(form);
        Assert.Equal("D", problem.DomainName);
        Assert.Equal("P", problem.Name);
        Assert.True(Lisp.Equal(Shop3.Parsing.TaskNet.Normalize(Symbol.Nil), problem.Tasks), SExprPrinter.Prin1(problem.Tasks)); // empty net
        Assert.Single(problem.State);
    }

    [Fact] public void Problem_DomainWithEmptyTasks_UsesDomainOption() =>
        Same("(defproblem (p :domain d) nil nil)", JsonToSexpr.Problem(J("""{"problem": "p", "domain": "d", "tasks": []}""")));

    // ---- names the reader would reject (unvalidated input) ----

    [Fact] public void Name_Rejected_ThrowsWithPath()
    {
        var e = Assert.Throws<JsonFormatException>(() =>
            JsonToSexpr.Domain(J("""{"domain": "d", "operators": [{"task": ["!a", {"const": "?x"}]}]}""")));
        Assert.Equal("operators[0].task[1].const", Assert.Single(e.Errors).Path);
    }

    [Fact] public void OptionKey_Rejected_ThrowsWithPath()
    {
        var e = Assert.Throws<JsonFormatException>(() => JsonToSexpr.Domain(J("""{"domain": "d", "options": {"a b": 1}}""")));
        Assert.Equal("options.a b", Assert.Single(e.Errors).Path);
    }

    // ---- ToLisp ----

    [Fact] public void ToLisp_RoundTripsThroughReader()
    {
        var text = ShopJson.ToLisp(SchemaTests.DeliveryDomain);
        Same(SExprPrinter.Prin1(JsonToSexpr.Domain(J(SchemaTests.DeliveryDomain))), SExprReader.ReadOne(text));
        Assert.True(Lisp.Equal(JsonToSexpr.Domain(J(SchemaTests.DeliveryDomain)), SExprReader.ReadOne(text)));
    }

    [Fact] public void ToLisp_RoundTrips_EveryConstruct()
    {
        const string json = """
            {"domain": "d", "options": {":unique-method-names": {"const": "t"}}, "functions": ["f", "g"],
             "operators": [{"task": ["!o", {"var": "x"}], "pre": {"sortBy": {"key": {"var": "x"}, "order": "desc", "cond": [["p", {"var": "x"}]]}},
                            "delete": [{"protect": ["p", {"var": "x"}]}], "add": [["q", {"var": "x"}, {"str": "Hi \"there\""}, 1.5, {"const": ":k"}]],
                            "cost": {"call": "+", "args": [{"var": "x"}, 0.25]}}],
             "methods": [{"task": ["m", {"var": "x"}],
                          "branches": [{"pre": [{"call": "f", "args": [{"var": "x"}, [{"const": "a"}]]}, {"eval": {"var": "x"}}],
                                        "subtasks": [["!o", {"call": "g", "args": [{"var": "x"}]}]]}]}]}
            """;
        var text = ShopJson.ToLisp(json);
        Assert.True(Lisp.Equal(JsonToSexpr.Domain(J(json)), SExprReader.ReadOne(text)), text);
        Assert.Contains("\"Hi \\\"there\\\"\"", text);
        Assert.Contains(":UNIQUE-METHOD-NAMES", text);
    }

    [Fact] public void ToLisp_Problem()
    {
        var text = ShopJson.ToLisp(SchemaTests.DeliveryProblem);
        Assert.StartsWith("(DEFPROBLEM MORNING-MAIL DELIVERY ", text);
        Assert.True(Lisp.Equal(JsonToSexpr.Problem(J(SchemaTests.DeliveryProblem)), SExprReader.ReadOne(text)));
    }

    [Fact] public void ToLisp_InvalidDocument_Throws()
    {
        var e = Assert.Throws<JsonFormatException>(() => ShopJson.ToLisp("""{"domain": "d", "operators": [{"task": ["!a", "r"]}]}"""));
        Assert.Contains(e.Errors, d => d.Path == "operators[0].task[1]");
    }

    [Fact] public void ToLisp_MalformedJson_Throws() => Assert.Throws<JsonFormatException>(() => ShopJson.ToLisp("{\"domain\": "));
}

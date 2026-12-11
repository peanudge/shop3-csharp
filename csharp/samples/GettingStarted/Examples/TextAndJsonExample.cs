using Shop3;
using Shop3.Json;

namespace GettingStarted.Examples;

// 09. SHOP3 텍스트와 JSON: 불러오기, 검사하기, 결과를 JSON으로 쓰기
//
// 묻는 질문: "domain을 C# 코드가 아니라 파일이나 다른 프로그램이 만든 문서로 받으려면? 잘못된 문서는 언제, 어떻게 알려 주나?"
// 써 볼 기능: Shop3Library.LoadText(.lisp 텍스트), Functions.Register + (call ...), ShopJson.ReadDomain / ReadProblem,
//             ShopJson.Validate, JsonFormatException, ShopJson.WritePlans, ShopJson.ToLisp
// 자세한 설명: docs/getting-started.md 3장(.lisp), 7장(텍스트에서 C# 함수), "JSON으로 정의하기", docs/json-format.md
//
// 확인해 볼 것
// - SHOP3 텍스트: defdomain + defproblem을 LoadText로 읽고, 이름("visit-office")으로 푼다. Lisp 원본에 그대로 줄 수 있는
//   문법이라 ../scripts/lisp/plan.sh로 정답을 얻어 비교하기 좋다(ADR-001).
//   (call door-open '?r)는 C#에서 등록한 함수 door-open을 부른다. 기호 인자는 '?r처럼 따옴표를 붙인다.
//   결과: !ENTER OFFICE, !WAIT. lab은 문이 닫혀 있어 visit lab이 두 번째 분기(!wait)로 간다.
// - JSON: delivery.domain.json과 morning-mail.problem.json(빌드 출력 폴더로 복사된다)을 읽어 푼다.
//   02번 C# 빌더 domain과 같은 11단계 plan이 나온다. 세 가지 입력(빌더, 텍스트, JSON)은 모두 같은 domain 데이터가 된다.
// - WritePlans: 결과를 JSON으로 쓴다. 값 표기는 입력 JSON과 같다(ADR-009).
// - ToLisp: JSON domain을 .lisp 텍스트로 바꾼다. Lisp 원본으로 돌려 비교할 때 쓴다.
// - Validate: 예외 없이 오류와 경고를 모두 돌려준다. 아래 BrokenDomain에는 실수가 셋 있다.
//   (1) 정의되지 않은 task !mvoe (2) !move의 인자 개수가 틀림 (3) 변수 to가 한 번만 나옴(경고: 오타일 가능성).
//   .lisp 입력이었다면 (1), (2)는 오류 없이 "계획 없음"으로만 나타난다. JSON은 읽을 때 오류로 거부하고 JSON 경로를 알려 준다.
// - ReadDomain은 같은 문서에 JsonFormatException을 던진다. e.Errors에 모든 오류가 들어 있다.
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 9
public static class TextAndJsonExample
{
    /// <summary>A small domain in SHOP3 text, as a .lisp file would hold it (getting-started.md 7장).</summary>
    public const string DoorsLisp = """
        (defdomain doors
          ((:operator (!enter ?r) ((call door-open '?r)) () ((in ?r)))
           (:operator (!wait) () () ())
           (:method (visit ?r)
             ((call door-open '?r)) ((!enter ?r))
             () ((!wait)))))
        (defproblem visit-office doors () ((visit office) (visit lab)))
        """;

    /// <summary>A JSON domain with two errors and a warning.</summary>
    public const string BrokenDomain = """
        {
          "domain": "broken",
          "operators": [
            { "task": ["!move", {"var": "from"}, {"var": "to"}],
              "pre": [["at", {"var": "from"}]],
              "delete": [["at", {"var": "from"}]],
              "add": [] }
          ],
          "methods": [
            { "task": ["go", {"var": "from"}, {"var": "to"}],
              "branches": [
                { "pre": [],
                  "subtasks": [["!move", {"var": "from"}], ["!mvoe", {"var": "from"}, {"var": "from"}]] }
              ] }
          ]
        }
        """;

    public static void Run()
    {
        Show.Heading("09. SHOP3 text and JSON: loading, validating, writing plans");

        // ---- SHOP3 text, with a C# function called from it ----
        var text = new Shop3Library();
        text.Functions.Register("door-open", (Func<string, bool>)(room => room != "LAB"));   // register before loading
        text.LoadText(DoorsLisp);
        Show.Plans("SHOP3 text: visit-office", text.FindPlans("visit-office"));

        // ---- JSON domain and problem ----
        string folder = AppContext.BaseDirectory;
        string domainJson = File.ReadAllText(Path.Combine(folder, "delivery.domain.json"));
        string problemJson = File.ReadAllText(Path.Combine(folder, "morning-mail.problem.json"));

        var lib = new Shop3Library();
        var warnings = new List<JsonDiagnostic>();
        var domain = ShopJson.ReadDomain(domainJson, lib.Functions, warnings);
        lib.AddDomain(domain);
        var problem = ShopJson.ReadProblem(problemJson, domain, warnings);
        Console.WriteLine($"== JSON: read with {warnings.Count} warning(s)");
        var result = lib.FindPlans(problem);
        Show.Plans("JSON: morning-mail", result);

        // ---- the result as JSON, and the domain as SHOP3 text ----
        Console.WriteLine("== WritePlans (first 12 lines)");
        foreach (var line in ShopJson.WritePlans(result, problem).Split('\n').Take(12)) Console.WriteLine($"   {line}");
        Console.WriteLine("   ...");
        Console.WriteLine();
        Console.WriteLine("== ToLisp (first 300 characters)");
        Console.WriteLine($"   {ShopJson.ToLisp(domainJson)[..300]} ...");
        Console.WriteLine();

        // ---- a broken document: Validate reports everything, ReadDomain throws ----
        var check = ShopJson.Validate(BrokenDomain, lib.Functions);
        Console.WriteLine($"== Validate(BrokenDomain): IsValid = {check.IsValid}");
        foreach (var e in check.Errors) Console.WriteLine($"   error   {e}");
        foreach (var w in check.Warnings) Console.WriteLine($"   warning {w}");
        try
        {
            ShopJson.ReadDomain(BrokenDomain, lib.Functions);
        }
        catch (JsonFormatException e)
        {
            Console.WriteLine($"   ReadDomain threw {e.GetType().Name} with {e.Errors.Count} error(s)");
        }
        Console.WriteLine();
    }
}

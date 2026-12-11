using Shop3;
using Shop3.Building;
using Shop3.Model;
using static Shop3.Building.Dsl;

namespace GettingStarted.Examples;

// 07. 분주(liquid handling): domain 안에 C# 코드 넣기
//
// 묻는 질문: "조건이나 계산을 Lisp 식 대신 C# 코드로 쓰려면? 장비 상태처럼 C# 쪽에 있는 정보를 조건에 쓰려면?"
// 써 볼 기능: Test(C# 조건), Fn(C# 계산), DomainBuilder.Function + Invoke(이름 붙인 C# 함수),
//             Computed(task 인자를 계산해서 넘기기), Call(">", ...)(Lisp 내장 비교)
// 자세한 설명: docs/getting-started.md 7장 "C# 코드 끼워 넣기"
//
// 세계
// - 피펫이 reservoir의 액체를 well a1, b1로 옮긴다. 한 번에(stroke) 최대 200 uL를 옮긴다.
// - 용기의 부피는 사실이다: (volume reservoir 500). 옮길 때마다 옛 사실을 지우고 새 사실을 더한다.
// - 용기는 deck 위치에 놓여 있다: (on-deck a1 deck2). 어느 deck이 오프라인인지는 C#의 장비 상태(OfflineDecks)가 안다.
//
// C# 코드가 들어간 곳
// - Test(DeckOnline, deck): 장비 상태 조회. 람다에 들어오는 기호는 대문자 문자열이다("DECK3").
// - Fn((long have, long take) => have - take, ...): 옮긴 뒤의 부피를 C#으로 계산한다. Lisp 정수는 long으로 들어온다.
// - .Function("stroke-seconds", ...) + Invoke("stroke-seconds", vol): 이름 붙인 C# 함수를 cost 식에서 부른다.
//   cost는 초 단위 작업 시간이다: 2초 + 100 uL당 1초.
// - Computed(Sub(vol, MaxStroke)): "남은 양"을 계산해 다음 transfer task의 인자로 넘긴다. Computed(Sub(times, 1))로
//   mix를 정해진 횟수만큼 반복한다(카운터를 줄여 가는 재귀).
//
// 확인해 볼 것
// - Prepare(): 450 uL를 a1로 옮기고 3번 섞는다. transfer가 200 + 200 + 50으로 나뉜다(too-much 분기 두 번).
//   9단계, cost 24. !aspirate와 !dispense는 200 uL에 4초, 50 uL에 2.5초다(stroke-seconds). 섞기 3번은 3초.
//   plan의 !ASPIRATE RESERVOIR 200 500 300은 "200 uL를 뽑아 500에서 300이 되었다"는 뜻이다.
// - ToOfflineDeck(): b1은 오프라인 deck3에 있다. Test가 거짓이라 "no plan"이다.
// - 바꿔 보기: OfflineDecks에서 "DECK3"을 빼면 ToOfflineDeck()도 풀린다. domain을 다시 만들 필요가 없다.
//   람다가 부를 때마다 OfflineDecks를 읽기 때문이다. 단, 계획을 찾는 도중에 바뀌면 안 된다. 계획은 한 시점의 상태로 찾는다.
// - 바꿔 보기: Prepare()의 450을 600으로 바꾸면 reservoir(500)가 모자라 "no plan"이다(one-stroke의 Test가 거짓).
//
// Program.cs에서 실행: dotnet run --project samples/GettingStarted -- 7
public static class LiquidHandlingExample
{
    public const int MaxStroke = 200;

    /// <summary>Decks that are offline right now (as an instrument service would report them).</summary>
    public static readonly HashSet<string> OfflineDecks = new(StringComparer.OrdinalIgnoreCase) { "deck3" };

    static bool DeckOnline(string deck) => !OfflineDecks.Contains(deck);

    public static Domain BuildDomain()
    {
        var src = Var("src");
        var dst = Var("dst");
        var vol = Var("vol");
        var have = Var("have");
        var left = Var("left");
        var srcDeck = Var("src-deck");
        var dstDeck = Var("dst-deck");
        var well = Var("well");
        var times = Var("times");

        return new DomainBuilder("liquid-handling")
            .Function("stroke-seconds", (Func<long, double>)(uL => 2 + uL / 100.0))
            .Operator(
                head: Task("!aspirate", src, vol, have, left),
                pre: Fact("volume", src, have),
                delete: [Fact("volume", src, have)],
                add: [Fact("volume", src, left)],
                cost: Invoke("stroke-seconds", vol))
            .Operator(
                head: Task("!dispense", dst, vol, have, left),
                pre: Fact("volume", dst, have),
                delete: [Fact("volume", dst, have)],
                add: [Fact("volume", dst, left)],
                cost: Invoke("stroke-seconds", vol))
            .Operator(
                head: Task("!mix", well),
                cost: 1)
            .Method(
                head: Task("transfer", src, dst, vol),
                Branch("too-much",
                    Call(">", vol, MaxStroke),
                    Task("transfer", src, dst, MaxStroke),
                    Task("transfer", src, dst, Computed(Sub(vol, MaxStroke)))),
                Branch("one-stroke",
                    And(Fact("on-deck", src, srcDeck), Test(DeckOnline, srcDeck),
                        Fact("on-deck", dst, dstDeck), Test(DeckOnline, dstDeck),
                        Fact("volume", src, have),
                        Test((long h, long v) => h >= v, have, vol),
                        Assign(left, Fn((long h, long v) => h - v, have, vol))),
                    Task("!aspirate", src, vol, have, left),
                    Task("put", dst, vol)))
            .Method(
                head: Task("put", dst, vol),
                precondition: And(Fact("volume", dst, have), Assign(left, Add(have, vol))),
                subtasks: Task("!dispense", dst, vol, have, left))
            .Method(
                head: Task("mix", well, times),
                Branch("done", Call("<=", times, 0)),
                Branch("again", Task("!mix", well), Task("mix", well, Computed(Sub(times, 1)))))
            .Build();
    }

    /// <summary>450 uL from the reservoir to a1, then mix a1 three times.</summary>
    public static Problem Prepare() =>
        new ProblemBuilder("prepare", "liquid-handling")
            .Facts(DeckFacts())
            .Tasks(Task("transfer", "reservoir", "a1", 450), Task("mix", "a1", 3))
            .Build();

    /// <summary>100 uL to b1, whose deck is offline.</summary>
    public static Problem ToOfflineDeck() =>
        new ProblemBuilder("to-offline-deck", "liquid-handling")
            .Facts(DeckFacts())
            .Tasks(Task("transfer", "reservoir", "b1", 100))
            .Build();

    static Atom[] DeckFacts() =>
    [
        Fact("on-deck", "reservoir", "deck1"), Fact("volume", "reservoir", 500),
        Fact("on-deck", "a1", "deck2"), Fact("volume", "a1", 0),
        Fact("on-deck", "b1", "deck3"), Fact("volume", "b1", 0),
    ];

    public static void Run()
    {
        Show.Heading("07. liquid handling: C# code in the domain");

        var lib = new Shop3Library();
        lib.AddDomain(BuildDomain());

        Show.Plans("prepare a1", lib.FindPlans(Prepare()));
        Show.Plans($"to b1 (offline: {string.Join(", ", OfflineDecks)})", lib.FindPlans(ToOfflineDeck()));
    }
}

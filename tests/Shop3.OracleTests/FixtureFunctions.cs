using Shop3.Evaluation;

namespace Shop3.OracleTests;

/// <summary>C# counterparts of Lisp helper functions a fixture's domain calls, registered per fixture name.</summary>
static class FixtureFunctions
{
    public static void RegisterFor(string fixtureName, FunctionRegistry functions)
    {
        switch (fixtureName)
        {
            case "basic":
            case "delivery":
                break; // these fixtures call no Lisp functions
            default:
                throw new ArgumentException($"no FixtureFunctions registration for fixture '{fixtureName}'");
        }
    }
}

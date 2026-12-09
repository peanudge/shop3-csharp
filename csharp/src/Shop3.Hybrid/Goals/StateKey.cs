using Shop3.State;
using Shop3.Syntax;

namespace Shop3.Hybrid.Goals;

/// <summary>
/// A state's identity for the cycle check: its atoms printed with <c>Prin1</c>, sorted ordinally, joined by newlines.
/// Two states with the same atoms have the same key, whatever order the atoms were added in.
/// </summary>
internal static class StateKey
{
    public static string Of(MixedState state)
    {
        var atoms = state.Atoms().Select(a => SExprPrinter.Prin1(a)).ToArray();
        Array.Sort(atoms, StringComparer.Ordinal);
        return string.Join("\n", atoms);
    }
}

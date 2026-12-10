using Shop3.Syntax;

namespace Shop3.Hybrid.Classical;

/// <summary>Which number stands for this ground atom? Gives each dynamic atom a dense id, in order of first sight.</summary>
internal sealed class AtomTable
{
    readonly Dictionary<object, int> ids = new(LispEqualComparer.Instance);
    readonly List<object> atoms = [];

    public int Count => atoms.Count;

    public int GetOrAdd(object groundAtom)
    {
        if (ids.TryGetValue(groundAtom, out var id)) return id;
        id = atoms.Count;
        ids.Add(groundAtom, id);
        atoms.Add(groundAtom);
        return id;
    }

    public bool TryGet(object groundAtom, out int id) => ids.TryGetValue(groundAtom, out id);

    public object Atom(int id) => atoms[id];
}

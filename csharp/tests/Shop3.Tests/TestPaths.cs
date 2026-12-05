using Shop3.Syntax;

namespace Shop3.Tests;

static class TestPaths
{
    public static string Repo(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Shop3.slnx"))) dir = dir.Parent;
        if (dir == null) throw new InvalidOperationException("Shop3.slnx not found above " + AppContext.BaseDirectory);
        return Path.Combine(dir.FullName, relative);
    }

    public static object R(string text) => SExprReader.ReadOne(text);
    public static string P(object x) => SExprPrinter.Print(x);
}

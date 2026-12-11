namespace ClinicTests;

public static class T
{
    public static int Passed, Failed;
    public static readonly List<string> Lines = new();
    public static void Check(string name, bool ok, string? detail = null)
    {
        if (ok) Passed++; else Failed++;
        var line = (ok ? "PASS  " : "FAIL  ") + name + (!ok && detail != null ? "  -> " + detail : "");
        Lines.Add(line); Console.WriteLine(line);
    }
    public static void Eq<TV>(string name, TV expected, TV actual) =>
        Check(name, EqualityComparer<TV>.Default.Equals(expected, actual), $"expected {expected}, got {actual}");
    public static void Section(string s) { Lines.Add(""); Lines.Add("== " + s); Console.WriteLine("\n== " + s); }
}

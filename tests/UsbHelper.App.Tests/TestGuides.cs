namespace UsbHelper.App.Tests;

/// <summary>
/// A test's own philosophy files (#396): every v4 guide file is named <c>&lt;id&gt;-&lt;YYYY-MM-DD&gt;.yaml</c> and signed off on
/// that date, so a test's guide is too.
/// </summary>
internal static class TestGuides
{
    public const string Date = "2026-01-01";

    /// <summary>The file name of a test guide with <paramref name="id"/>.</summary>
    public static string File(string id) => $"guides/{id}-{Date}.yaml";

    /// <summary><paramref name="text"/> signed off on <see cref="Date"/>, at the end so no line moves; unchanged when it has a sign-off.</summary>
    public static string Signed(string text) =>
        text.Contains("signed off:", StringComparison.Ordinal) ? text : $"{text.TrimEnd('\n')}\nsigned off: {{ by: Test, date: {Date} }}\n";

    /// <summary>Puts <paramref name="text"/> in place of every version of the guide <paramref name="id"/> in <paramref name="files"/>.</summary>
    public static void Replace(IDictionary<string, string> files, string id, string text)
    {
        foreach (var version in files.Keys.Where(file => System.Text.RegularExpressions.Regex.IsMatch(file, $@"^guides/{id}(-\d{{4}}-\d{{2}}-\d{{2}})?\.yaml$")).ToList())
        {
            files.Remove(version);
        }
        files[File(id)] = Signed(text);
    }
}

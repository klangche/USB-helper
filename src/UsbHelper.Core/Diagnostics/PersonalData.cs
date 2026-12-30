using System.Text.RegularExpressions;

namespace UsbHelper.Core.Diagnostics;

/// <summary>Takes personal data out of texts that are made to be sent: the log in a file, and the names of devices.</summary>
public static partial class PersonalData
{
    private const string LeftOut = "(left out)";

    /// <summary>
    /// The log without company, licence email and room. Also the earlier values of a run: every value a company or licence
    /// line ever had is taken out wherever it stands, and so is every <paramref name="known"/> value and email address.
    /// </summary>
    public static string Log(string text, IEnumerable<string?> known)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        text = home.Length > 1 ? text.Replace(home, "~", StringComparison.OrdinalIgnoreCase) : text;
        var values = ValueLine().Matches(text).Select(match => match.Groups[2].Value.Trim()).Where(value => value != "none")
            .Concat(known.Select(value => value?.Trim() ?? "")).ToList();
        text = ValueLine().Replace(text, match => match.Groups[2].Value.Trim() == "none" ? match.Value : match.Groups[1].Value + LeftOut);
        // Longest first; a value of one or two letters is only taken out of its own line, or it would cut words apart.
        foreach (var value in values.Where(value => value.Length > 2).Distinct().OrderByDescending(value => value.Length))
        {
            text = text.Replace(value, LeftOut, StringComparison.OrdinalIgnoreCase);
        }
        return Email().Replace(text, LeftOut);
    }

    /// <summary>
    /// A device name without the person in "Anna's Headset". An Apple phone's name is left for <see cref="AppleNames"/>,
    /// which keeps two phones apart. A name the owner made up entirely cannot be told apart from a product name.
    /// </summary>
    public static string DeviceName(string name) => Apple().IsMatch(name) ? name : Possessive().Replace(name, "");

    /// <summary>
    /// Takes the person out of Apple devices' names wherever they stand: "Anna – iPhone-kamera" gives "iPhone-kamera". A
    /// second person's phone becomes "iPhone 2", by <paramref name="people"/>, so one file keeps one number for one phone.
    /// </summary>
    public static string AppleNames(string text, IDictionary<string, int> people) => Person().Replace(text, match =>
    {
        var person = (match.Groups["person"].Value + match.Groups["other"].Value).ToUpperInvariant();
        var key = $"{match.Groups["device"].Value}|{person}".ToUpperInvariant();
        if (!people.TryGetValue(key, out var number))
        {
            var device = match.Groups["device"].Value.ToUpperInvariant() + "|";
            people[key] = number = people.Keys.Count(each => each.StartsWith(device, StringComparison.Ordinal)) + 1;
        }
        return number == 1 ? match.Groups["device"].Value : $"{match.Groups["device"].Value} {number}";
    });

    [GeneratedRegex(@"^(.*?(?:Company: |Licensed to: |Setting changed: Company name, ))([^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex ValueLine();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex Email();

    // "Anna's iPhone", "James' iPad", "Anna Berg – iPad", "iPhone de Anna", and other things a person puts their name on.
    // Only an en dash divides a name from a device: "Hub - iPhone" names nobody. A model such as iPhone19,2 has no person
    // and stays. A name written without an apostrophe ("Annas iPhone") cannot be told from a word.
    [GeneratedRegex(@"(?:\p{Lu}[\p{L}-]+ ){0,2}(?:(?<person>[\p{L}\p{N}-]+)(?:(?:['’]|\\u0027|\\u2019)s|(?<=s)(?:['’]|\\u0027|\\u2019)|\s+–)\s+)(?<device>iPhone|iPad|AirPods|Apple Watch|Headset|Headphones|Buds)|(?<device>iPhone|iPad|AirPods|Apple Watch) (?:de|von|van) (?<other>\p{Lu}[\p{L}-]+)")]
    private static partial Regex Person();

    [GeneratedRegex(@"iPhone|iPad|AirPods|Apple Watch")]
    private static partial Regex Apple();

    [GeneratedRegex(@"(?:\p{Lu}[\p{L}-]+ )*[\p{L}\p{N}-]+(?:(?:['’]|\\u0027|\\u2019)s|s(?:['’]|\\u0027|\\u2019))\s+")]
    private static partial Regex Possessive();
}

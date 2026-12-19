namespace UsbHelper.App.ViewModels;

/// <summary>
/// The GitHub issue forms that take a computer profile or a philosophy (#486, #487), with their fields filled in from
/// the app. The file itself goes on the clipboard, not in the link: links have a length limit, so the form asks for a paste.
/// </summary>
public static class Submissions
{
    private const string NewIssue = "https://github.com/klangche/USB-helper/issues/new";

    /// <summary>.github/ISSUE_TEMPLATE/computer.yml, with its title, model, platform and version fields filled in.</summary>
    public static Uri Computer(string model, string? platform, string version) => Form("computer.yml", $"Computer: {model}",
        ("model", model), ("platform", platform), ("version", version));

    /// <summary>.github/ISSUE_TEMPLATE/philosophy.yml, with its title, name, from and version fields filled in.</summary>
    public static Uri Philosophy(string name, string? from, string version) => Form("philosophy.yml", $"Philosophy: {name}",
        ("name", name), ("from", from), ("version", version));

    /// <summary>.github/ISSUE_TEMPLATE/report.yml, with its title, type, model, platform and version fields filled in.</summary>
    public static Uri Report(ReportKind kind, string title, string? model, string? platform, string version, string? proof = null) =>
        Form("report.yml", $"{ReportOptions.Label(kind)}: {title}".Trim(), ("type", ReportOptions.Slug(kind)), ("model", model), ("platform", platform), ("version", version), ("proof", proof));

    private static Uri Form(string template, string title, params (string Field, string? Value)[] fields)
    {
        var query = new List<string> { $"template={template}", $"title={Uri.EscapeDataString(title.Trim())}" };
        query.AddRange(fields.Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .Select(field => $"{field.Field}={Uri.EscapeDataString(field.Value!.Trim())}"));
        return new Uri($"{NewIssue}?{string.Join('&', query)}");
    }
}

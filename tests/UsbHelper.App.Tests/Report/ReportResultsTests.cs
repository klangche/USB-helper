using UsbHelper.App.Report;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Report;

// #231: the report's Results section says stable for everything except the problems, grouped over the checked profiles.
public class ReportResultsTests
{
    private static ReportProfile Profile(string label, ConnectionStatus overall, params ReportCheck[] checks) => new(label, StatusLabels.Of(overall), checks);

    [Fact]
    public void Profiles_failing_the_same_check_with_the_same_limit_share_one_row()
    {
        var limitations = ReportResults.Limitations(
        [
            Profile("Dell Latitude 7450", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 3, 4, ConnectionStatus.Purple)),
            Profile("HP EliteBook 840", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 3, 4, ConnectionStatus.Purple)),
        ]);

        var row = Assert.Single(limitations);
        Assert.Equal<(string, long?, int?, ConnectionStatus)>(("Deepest tier", 3, 4, ConnectionStatus.Purple), (row.Check, row.Limit, row.Measured, row.Status));
        Assert.Equal(["Dell Latitude 7450", "HP EliteBook 840"], row.Profiles);
    }

    [Fact]
    public void Different_limits_give_separate_rows()
    {
        var limitations = ReportResults.Limitations(
        [
            Profile("Dell Latitude 7450", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 3, 4, ConnectionStatus.Purple)),
            Profile("HP EliteBook 840", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 2, 4, ConnectionStatus.Purple)),
        ]);

        Assert.Equal([3L, 2L], limitations.Select(row => row.Limit ?? 0));
    }

    [Fact]
    public void Rows_are_ordered_worst_first_and_stable_checks_are_left_out()
    {
        var limitations = ReportResults.Limitations(
        [
            Profile("Windows on Intel", ConnectionStatus.Red,
                new ReportCheck("External hubs", 4, 2, ConnectionStatus.Green),
                new ReportCheck("External displays", 2, 3, ConnectionStatus.Orange),
                new ReportCheck("Deepest tier", 5, 6, ConnectionStatus.Purple),
                new ReportCheck("Disconnected devices", null, 1, ConnectionStatus.Red)),
        ]);

        Assert.Equal(["Disconnected devices", "Deepest tier", "External displays"], limitations.Select(row => row.Check));
    }

    [Fact]
    public void Limits_not_in_the_database_are_no_problem_rows_but_unknowns_grouped_by_check()
    {
        IReadOnlyList<ReportProfile> profiles =
        [
            Profile("Windows on Intel", ConnectionStatus.Green, new ReportCheck("External hubs", null, 2, ConnectionStatus.Grey), new ReportCheck("Deepest tier", null, 3, ConnectionStatus.Grey)),
            Profile("macOS on Apple silicon", ConnectionStatus.Green, new ReportCheck("External hubs", null, 2, ConnectionStatus.Grey)),
        ];

        Assert.Empty(ReportResults.Limitations(profiles));
        var unknowns = ReportResults.Unknowns(profiles);
        Assert.Equal(["External hubs", "Deepest tier"], unknowns.Select(unknown => unknown.Check));
        Assert.All(unknowns, unknown => Assert.False(unknown.InDatabase));
        Assert.Equal(["Windows on Intel", "macOS on Apple silicon"], unknowns[0].Profiles);
    }

    // A hub that could not be read leaves the hub count open; an unknown display count cannot be judged by a known maximum.
    [Fact]
    public void Known_limits_that_could_not_be_counted_are_no_problem_rows_but_unknowns()
    {
        IReadOnlyList<ReportProfile> profiles =
        [
            Profile("Dell Latitude 7450", ConnectionStatus.Grey, new ReportCheck("External hubs", 5, 2, ConnectionStatus.Grey),
                new ReportCheck("External displays", 2, null, ConnectionStatus.Grey)),
            Profile("HP EliteBook 840 G10", ConnectionStatus.Grey, new ReportCheck("External hubs", 4, 2, ConnectionStatus.Grey)),
        ];

        Assert.Empty(ReportResults.Limitations(profiles));
        var unknowns = ReportResults.Unknowns(profiles);
        Assert.Equal(["External hubs", "External displays"], unknowns.Select(unknown => unknown.Check));
        Assert.All(unknowns, unknown => Assert.True(unknown.InDatabase));
        Assert.Equal(["Dell Latitude 7450", "HP EliteBook 840 G10"], unknowns[0].Profiles);
    }

    [Fact]
    public void Findings_are_pointed_to_only_for_a_profile_not_stable_without_a_row_or_unknown()
    {
        var limited = Profile("Dell Latitude 7450", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 3, 4, ConnectionStatus.Purple));
        var unknown = Profile("Windows on Intel", ConnectionStatus.Grey, new ReportCheck("External hubs", 5, 2, ConnectionStatus.Grey));
        var stable = Profile("macOS on Apple silicon", ConnectionStatus.Green, new ReportCheck("Deepest tier", 7, 3, ConnectionStatus.Green));
        var reconnected = Profile("HP EliteBook 840 G10", ConnectionStatus.Purple, new ReportCheck("Deepest tier", 7, 3, ConnectionStatus.Green));

        Assert.False(ReportResults.SeeFindings([limited, unknown, stable]));
        Assert.True(ReportResults.SeeFindings([limited, stable, reconnected]));
        // An unknown check does not explain an unstable result.
        Assert.True(ReportResults.SeeFindings([unknown with { Overall = StatusLabel.ExceedsLimit }]));
    }
}

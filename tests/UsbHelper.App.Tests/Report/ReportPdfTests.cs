using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UsbHelper.App.Report;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Report;

// #231: the PDF setup report. Text is real text in an embedded font, so it can be extracted, selected and copied.
public class ReportPdfTests
{
    private static byte[] Pdf(ReportModel model)
    {
        using var output = new MemoryStream();
        ReportPdf.Write(output, model);
        return output.ToArray();
    }

    private static List<string> PageTexts(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        // The extractor ends lines with Environment.NewLine ("\r\n" on Windows); the expected texts use "\n".
        return [.. document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page).ReplaceLineEndings("\n"))];
    }

    [Fact]
    public void The_text_holds_the_header_summary_tree_and_page_numbers()
    {
        var pages = PageTexts(Pdf(ReportSamples.Full(null)));
        var all = string.Join("\n", pages);

        Assert.Contains(ReportSamples.Company, all);
        Assert.Contains(ReportSamples.Room, all);
        Assert.Contains("Latitude 7450", all);
        Assert.Contains("Above recommendation", all);
        Assert.Contains(ReportSamples.Device, all);
        Assert.Contains($"Page 1 of {pages.Count}", pages[0]);
    }

    // #298: the hub figure is the sum of the buses, the note below it the hubs on USB 2, USB 3 and USB 4.
    [Fact]
    public void The_hub_figure_shows_the_hubs_per_bus()
    {
        var all = string.Join("\n", PageTexts(Pdf(ReportSamples.Full(null))));

        Assert.Contains("(3+1): USB 2, USB 3", all);
        Assert.Contains("Hubs: 4 (3+1), devices: 7, deepest tier: 4", all);
    }

    // #307: the figures name the connected USB devices next to the hubs.
    [Fact]
    public void The_figures_show_the_device_count()
    {
        var all = string.Join("\n", PageTexts(Pdf(ReportSamples.Full(null))));

        Assert.Contains("USB devices\n7", all);
    }

    // The Results section: from its heading to the next one.
    private static string Results(ReportModel model)
    {
        var all = string.Join("\n", PageTexts(Pdf(model)));
        var start = all.IndexOf("\nResults\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No Results heading in:\n{all}");
        var end = all.IndexOf("\nDisplays\n", start, StringComparison.Ordinal);
        Assert.True(end >= 0, $"No Displays heading after Results in:\n{all}");
        return all[start..end];
    }

    [Fact]
    public void The_results_list_every_checked_profile_and_group_shared_limitations()
    {
        var results = Results(ReportSamples.Full(null));

        Assert.All(ReportSamples.Profiles().Select(profile => profile.Label), label => Assert.Contains(label, results));
        Assert.Contains("\nmacOS on Apple silicon Within limits\n", results);
        Assert.Contains("\nLimitations\n", results);
        // One row for the limitation both computers share, before the less severe one.
        Assert.Contains("\nDeepest tier 4 3 Exceeds limit Dell Latitude 7450\nHP EliteBook 840 G10\n", results);
        Assert.Single(results.Split('\n'), line => line.StartsWith("Deepest tier", StringComparison.Ordinal));
        Assert.DoesNotContain("Within limits for all checked profiles", results);
    }

    [Fact]
    public void Limits_not_in_the_database_are_only_in_the_grey_note()
    {
        var results = Results(ReportSamples.Full(null));

        Assert.Contains("Not in the database: External hubs (Windows on Intel, macOS on Apple silicon)", results);
        Assert.DoesNotContain(results.Split('\n'), line => line.StartsWith("External hubs", StringComparison.Ordinal));
    }

    [Fact]
    public void When_every_profile_is_stable_the_results_say_so_without_a_table()
    {
        var results = Results(ReportSamples.AllStable(null));

        Assert.Contains("Within limits for all checked profiles", results);
        Assert.DoesNotContain("Limitations", results);
        Assert.DoesNotContain("Not in the database", results);
    }

    [Fact]
    public void When_every_profile_is_stable_the_note_still_names_the_unknown_limits()
    {
        var model = ReportSamples.AllStable(null);
        var profiles = model.Profiles.ToList();
        profiles[2] = profiles[2] with { Checks = [.. profiles[2].Checks.Skip(1).Prepend(new ReportCheck("External hubs", null, 2, ConnectionStatus.Grey))] };

        var results = Results(model with { Profiles = profiles });

        Assert.Contains("Within limits for all checked profiles", results);
        Assert.Contains("Not in the database: External hubs (Windows on Intel)", results);
    }

    [Fact]
    public void Known_limits_that_could_not_be_counted_are_only_in_the_grey_note()
    {
        var model = ReportSamples.Full(null);
        var profiles = model.Profiles.ToList();
        profiles[0] = profiles[0] with { Checks = [.. profiles[0].Checks.Take(2), new ReportCheck("External displays", 2, null, ConnectionStatus.Grey)] };

        var results = Results(model with { Profiles = profiles });

        Assert.Contains("Could not be counted: External displays (Dell Latitude 7450)", results);
        Assert.DoesNotContain(results.Split('\n'), line => line.StartsWith("External displays", StringComparison.Ordinal));
    }

    [Fact]
    public void A_profile_not_stable_without_a_limitation_points_to_the_findings()
    {
        var model = ReportSamples.Full(null);
        var profiles = model.Profiles.ToList();
        profiles[3] = profiles[3] with { Overall = StatusLabel.ExceedsLimit };

        Assert.Contains("See Findings for the reasons.", Results(model with { Profiles = profiles }));
        Assert.DoesNotContain("See Findings", Results(model));
        Assert.DoesNotContain("See Findings", Results(ReportSamples.AllStable(null)));
    }

    [Fact]
    public void Without_a_checked_profile_the_results_say_so()
    {
        var results = Results(ReportSamples.Full(null) with
        {
            Overall = StatusLabel.NotEnoughEvidence,
            Profiles = [new ReportProfile("No profile checked", StatusLabel.NotEnoughEvidence, [])],
        });

        Assert.Contains("\nNo profile checked Not enough evidence", results);
        Assert.DoesNotContain("Within limits", results);
        Assert.DoesNotContain("Limitations", results);
    }

    // Reports rendered at the same time, as the zip export and other tests do, each keep their whole text: the shared
    // fonts must not mix up the glyph to text mapping of another document (CI on Windows saw NUL characters).
    [Fact]
    public void Reports_rendered_in_parallel_keep_their_text()
    {
        ReportModel[] models =
        [
            ReportSamples.NoRoom(null) with { CompanyName = null, LicensedTo = ReportSamples.Email },
            ReportSamples.Full(null),
            ReportSamples.AllStable(null) with { LicensedTo = ReportSamples.Email },
        ];
        var expected = models.Select(model => string.Join("\n", PageTexts(Pdf(model)))).ToList();

        var texts = new string[96];
        Parallel.For(0, texts.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 },
            i => texts[i] = string.Join("\n", PageTexts(Pdf(models[i % models.Length]))));

        for (var i = 0; i < texts.Length; i++)
        {
            Assert.DoesNotContain('\0', texts[i]);
            Assert.Equal(expected[i % models.Length], texts[i]);
        }
    }

    // #232: the licensed email under the date line and in the footer; nothing while locked.
    [Fact]
    public void The_licensed_email_is_in_the_header_and_on_every_page_when_set()
    {
        var pages = PageTexts(Pdf(ReportSamples.Full(null) with { LicensedTo = ReportSamples.Email }));

        Assert.Contains($"14:05 · USB-helper 0.9.0-beta.3\nLicensed to {ReportSamples.Email}\n", pages[0]);
        Assert.All(pages, page => Assert.Contains($"Licensed to {ReportSamples.Email}", page));
        Assert.Equal(pages.Count + 1, string.Join("\n", pages).Split("Licensed to").Length - 1);
    }

    [Fact]
    public void Without_a_licensed_email_the_report_names_none()
    {
        Assert.DoesNotContain("Licensed to", string.Join("\n", PageTexts(Pdf(ReportSamples.Full(null)))));
    }

    // #390: with a logo, the name is not in the header but is in the footer; the metadata keeps it.
    [Fact]
    public void With_a_logo_the_company_name_is_not_in_the_header_but_is_in_the_footer()
    {
        var pdf = Pdf(ReportSamples.Full(ReportSamples.WriteLogo()));
        var pages = PageTexts(pdf);

        // Owner 2026-11-24: the logo in the header, the name as text at the end of each page.
        Assert.False(pages[0].StartsWith($"{ReportSamples.Company}\n", StringComparison.Ordinal));
        Assert.All(pages, page => Assert.Contains($"{ReportSamples.Company} - {ReportSamples.Room}", page));
        using var document = PdfDocument.Open(pdf);
        Assert.Equal(ReportSamples.Company, document.Information.Author);
    }

    [Fact]
    public void Without_a_logo_the_company_name_is_in_the_header_and_the_footer()
    {
        var pdf = Pdf(ReportSamples.Full(null));
        var pages = PageTexts(pdf);

        // In the top right corner (owner 2026-12-10): drawn first, on the right half of the page.
        Assert.StartsWith(ReportSamples.Company, pages[0]);
        using var document = PdfDocument.Open(pdf);
        var page = document.GetPage(1);
        Assert.True(page.Letters[0].Location.X > page.Width / 2);
        Assert.All(pages, page => Assert.Contains($"{ReportSamples.Company} - {ReportSamples.Room}", page));
    }

    // The logo box is 54 x 18 mm; a logo is drawn as large as fits, never stretched.
    [Theory]
    [InlineData(1536, 54, 18)]
    [InlineData(512, 18, 18)]
    public void The_logo_fits_a_3_to_1_box(int width, double expectedWidthMm, double expectedHeightMm)
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(ReportSamples.WritePngLogo(width))));

        var bounds = Assert.Single(document.GetPage(1).GetImages()).BoundingBox;
        Assert.Equal(expectedWidthMm, bounds.Width / 72 * 25.4, 1);
        Assert.Equal(expectedHeightMm, bounds.Height / 72 * 25.4, 1);
    }

    // Owner 2026-12-31: nothing is written about a room that was not entered.
    [Fact]
    public void Without_a_room_name_the_header_has_no_room_line()
    {
        var all = string.Join("\n", PageTexts(Pdf(ReportSamples.NoRoom(null))));

        Assert.DoesNotContain("Room:", all);
    }

    // Owner 2026-12-31: a findings group with nothing in it is not listed, and with no findings there is no section.
    [Fact]
    public void Empty_findings_groups_are_left_out()
    {
        var model = ReportSamples.Full(null);
        var one = string.Join("\n", PageTexts(Pdf(model with { Findings = [new ReportFinding(FactKind.DetectedFact, null, "Device", "Seen.")] })));
        var none = string.Join("\n", PageTexts(Pdf(model with { Findings = [] })));

        Assert.Contains("Detected facts", one);
        Assert.DoesNotContain("Unknowns", one);
        Assert.DoesNotContain("None", one);
        Assert.DoesNotContain("\nFindings\n", none);
    }

    [Fact]
    public void Without_logo_and_company_the_header_text_starts_at_the_left_margin()
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.NoBranding()));
        var title = document.GetPage(1).GetWords().First(word => word.Text == "USB");

        Assert.Equal(18 / 25.4 * 72, title.BoundingBox.Left, 0);
    }

    // #247: no sign-off block and no notes lines; the last section ends the document. The title says "report".
    [Fact]
    public void The_report_has_no_sign_off_block()
    {
        foreach (var model in new[] { ReportSamples.Full(null), ReportSamples.LongTree(null), ReportSamples.AllStable(null) })
        {
            var all = string.Join("\n", PageTexts(Pdf(model)));

            Assert.DoesNotContain("sign-off", all, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("USB Tree Report\n", all);
            Assert.DoesNotContain("Installed / checked by", all);
            Assert.DoesNotContain("Accepted by", all);
            Assert.DoesNotContain("Signature", all);
            Assert.DoesNotContain("Notes", all);
        }
    }

    // #247: header, Summary, USB tree, Results, Displays, Findings.
    [Fact]
    public void The_tree_comes_right_after_the_summary()
    {
        var all = string.Join("\n", PageTexts(Pdf(ReportSamples.Full(null))));
        var at = 0;
        foreach (var heading in new[] { "\nSummary\n", "\nUSB tree\n", "\nResults\n", "\nDisplays\n", "\nFindings\n" })
        {
            at = all.IndexOf(heading, at, StringComparison.Ordinal);
            Assert.True(at >= 0, $"No {heading.Trim()} after the sections before it in:\n{all}");
        }
        Assert.True(all.IndexOf("\nUSB tree\n", StringComparison.Ordinal) < all.IndexOf("\nResults\n", StringComparison.Ordinal));
    }

    // Owner 2026-12-30: the results follow the tree with no forced new page. Owner 2026-12-21: no overview page.
    [Fact]
    public void The_results_follow_the_tree_and_there_is_no_overview_page()
    {
        var pages = PageTexts(Pdf(ReportSamples.Full(null)));

        Assert.Contains("\nSummary\n", pages[0]);
        Assert.Contains("\nUSB tree\n", pages[0]);
        Assert.Contains("\nResults\n", pages[0]);
        Assert.All(pages, page => Assert.DoesNotContain("Visual overview\n", page));
    }

    // With a logo, "USB Tree Report" is at the left margin and the logo against the right one.
    [Fact]
    public void The_title_is_left_and_the_logo_right()
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(ReportSamples.WritePngLogo(512))));
        var page = document.GetPage(1);

        Assert.Equal(18 / 25.4 * 72, page.GetWords().First(word => word.Text == "USB").BoundingBox.Left, 0);
        Assert.Equal(page.Width - 18 / 25.4 * 72, Assert.Single(page.GetImages()).BoundingBox.Right, 0);
    }

    // #247: the database fields and files the findings name are written for people: the check name and "Hardware database".
    [Theory]
    [InlineData("verified")]
    [InlineData("unverified")]
    public void The_findings_name_no_database_file_or_field(string status)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: status, platformLimits: "max_hubs: 6",
            computerFile: "Dell XPS (1)", platformFile: "win (1)");
        var viewModel = new MainViewModel(database, [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), () => [new DisplayMonitor("DELL", "DELL U2723QE", MonitorOutput.Hdmi)]);
        viewModel.IncludeThisComputer = true; // Off at every start.
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", Device("KEYBOARD")))])]);
        viewModel.Computers.Single().IsChecked = true;
        var model = viewModel.Report(new DateTime(2026, 11, 13, 9, 30, 0), null, null, "0.9.0");
        // The sources are there to hide, from the computer and the platform profile.
        Assert.Contains(model.Findings, finding => finding.Message.Contains("(computers/Dell XPS (1).yaml)", StringComparison.Ordinal));
        Assert.Contains(model.Findings, finding => finding.Message.Contains("(USB-Helper: limits.buses.usb2.hubs.max 5 in guides/usb-helper.yaml)", StringComparison.Ordinal));
        Assert.Contains("computers/Dell XPS (1).yaml", model.DatabaseFiles);
        Assert.Contains("platforms/win (1).yaml", model.DatabaseFiles);
        Assert.Contains("guides/usb-helper.yaml", model.DatabaseFiles);

        foreach (var all in new[] { model, ReportSamples.Full(null) }.Select(item => string.Join("\n", PageTexts(Pdf(item)))))
        {
            Assert.DoesNotContain(".yaml", all, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(".yml", all, StringComparison.OrdinalIgnoreCase);
            // #538: the fixture's platform is named after its file, "win (1)"; the OS line shows that name, not a file.
            Assert.DoesNotContain("(1)", all.Replace("OS and chip: win (1) Computer", "", StringComparison.Ordinal));
            Assert.DoesNotContain("database/", all);
            Assert.DoesNotContain("computers/", all);
            Assert.DoesNotMatch(@"limits\.[a-z]", all); // A field name; "within limits." is a word (#543).
            Assert.DoesNotContain("displays.", all);
            Assert.Contains("Hardware database", all);
        }
    }

    // The point size of the tree's device names; one size for the whole tree.
    private static double TreeTextSize(ReportModel model)
    {
        using var document = PdfDocument.Open(Pdf(model));
        var sizes = document.GetPages().SelectMany(page => page.GetWords().Zip(page.GetWords().Skip(1))
            .Where(pair => pair.First.Text == "Test" && pair.Second.Text == "device")
            .Select(pair => Math.Round(pair.Second.Letters[0].PointSize, 2))).Distinct().ToList();
        return Assert.Single(sizes);
    }

    // Owner 2026-12-30: less gaps. The tree starts under the summary and carries on over the page, at full size.
    [Fact]
    public void A_tree_longer_than_the_rest_of_the_page_starts_under_the_summary()
    {
        var model = ReportSamples.Sized(40);
        var pages = PageTexts(Pdf(model));
        var all = string.Join("\n", pages);

        Assert.Contains("\nUSB tree\n", pages[0]);
        Assert.Contains("Test device 1 ", pages[0]);
        Assert.StartsWith("USB tree (continued)\n", pages[1]);
        Assert.All(Enumerable.Range(1, 40), d => Assert.Contains($"\nTest device {d} Within limits\n", all));
        Assert.Equal(8.5, TreeTextSize(model), 1);
    }

    // A tree a little longer than the rest of the page is written a little smaller, never below 85%, and stays whole.
    [Fact]
    public void A_tree_a_little_longer_than_the_rest_of_the_page_is_scaled_to_fit_it()
    {
        var model = Enumerable.Range(20, 30).Select(ReportSamples.Sized).First(model => TreeTextSize(model) < 8.49);
        var pages = PageTexts(Pdf(model));

        Assert.DoesNotContain("USB tree (continued)", string.Join("\n", pages));
        Assert.All(model.Tree.Where(row => row.Status != null), row => Assert.Contains($"\n{row.Text} Within limits\n", pages[0]));
        Assert.InRange(TreeTextSize(model) / 8.5, 0.85, 0.999);
    }

    // Owner 2026-12-30: no clipping. A long name in the Tiers section wraps instead of being cut.
    [Fact]
    public void The_tiers_section_wraps_a_long_name()
    {
        const string name = "USB3.2 Hub + USB2.0 Hub (1DA0:901A, USB 2 + USB 3, 5 Gbps) behind a very long active cable";
        var model = ReportSamples.Full(null);
        var tree = model.Tree.Select(row => row.Text == "Jabra Speak2 75"
            ? row with { Text = name, Tier = "Tier 4, 2 hubs in front", BarTier = 4 }
            : row).ToList();
        var all = string.Join(" ", string.Join("\n", PageTexts(Pdf(model with { Tree = tree }))).Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains("active cable", all[all.IndexOf("Tiers 1 2", StringComparison.Ordinal)..]);
        Assert.DoesNotContain("…", all);
    }

    // #247: a finding's long profile list and an over-long word wrap within the right margin, and nothing is lost.
    [Fact]
    public void Long_findings_stay_within_the_margin()
    {
        var profiles = Enumerable.Range(1, 5).Select(i => $"Very long computer profile name number {i} (Generation 12, Intel vPro)").ToList();
        var word = string.Concat(Enumerable.Repeat("Unbreakable", 19))[..200];
        var findings = profiles.Select(profile => new ReportFinding(FactKind.PredictedRisk, profile, "Crestron TSW-1070 touch panel", "Tier depth 4 exceeds limits.max_tiers 3."))
            .Append(new ReportFinding(FactKind.DetectedFact, null, "Device", $"Problem code {word} reported."))
            .Append(new ReportFinding(FactKind.Unknown, profiles[0], word, "Unknown."))
            .ToList();

        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(null) with { Findings = findings }));
        var right = 595.28 - 18 / 25.4 * 72;
        Assert.All(document.GetPages().SelectMany(page => page.Letters), letter => Assert.True(letter.BoundingBox.Right <= right + 0.5,
            $"\"{letter.Value}\" ends at {letter.BoundingBox.Right:0.0}, right of the margin at {right:0.0}"));
        var all = string.Concat(document.GetPages().SelectMany(page => page.Letters).Select(letter => letter.Value)).Replace(" ", "");
        Assert.All(profiles, profile => Assert.Contains(profile.Replace(" ", ""), all));
        Assert.Equal(2, all.Split(word).Length - 1);
    }

    // A heading kept with more than a page holds is kept with a page's worth: at the top of a page it never adds an
    // empty page.
    [Fact]
    public void A_heading_kept_with_more_than_a_page_adds_no_empty_page()
    {
        var layout = new ReportLayout();

        ReportPdf.Heading(layout, "Results", 5000);

        Assert.Single(Assert.Single(layout.Pages));
    }

    // A profiles table taller than a page flows on from its heading: no page is left without content.
    [Fact]
    public void A_results_table_taller_than_a_page_leaves_no_page_empty()
    {
        var profiles = Enumerable.Range(1, 45).Select(i => new ReportProfile($"Profile {i}", StatusLabel.WithinLimits, [])).ToList();

        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(null) with { Overall = StatusLabel.WithinLimits, Profiles = profiles }));

        // Above the footer, every page has text.
        Assert.All(document.GetPages(), page => Assert.Contains(page.Letters, letter => letter.Location.Y > 80));
        Assert.Contains(document.GetPages(), page => ContentOrderTextExtractor.GetText(page).Contains("Profile 45"));
    }

    // A row shows the kind's icons (drawn, so no text) and the tier as the window does, and its limit markings whole under it, never cut.
    [Fact]
    public void A_tree_row_shows_kind_and_tier_and_its_limits_uncut()
    {
        var all = string.Join(" ", string.Join("\n", PageTexts(Pdf(ReportSamples.Full(null)))).Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains("Tier 4, 2 hubs in front", all);
        Assert.Contains(ReportSamples.JabraLimit, all);
        Assert.Contains("USB-Helper: tiers max 7 tiers · 3 more fit behind", all);
        Assert.DoesNotContain("…", all);
    }

    // Owner 2026-12-11: a name too long for its row wraps onto the next line instead of being cut, and the status word
    // keeps its own column, so "Above recommendation" never runs into the tier.
    [Fact]
    public void A_long_name_wraps_and_the_status_word_stays_clear_of_the_tier()
    {
        const string name = "Poly Voyager Focus 2 Series (047F:0162, USB 2, 12 Mbps) on a long cable";
        var model = ReportSamples.Full(null);
        var jabra = model.Tree.First(row => row.Text == "Jabra Speak2 75");
        var tree = model.Tree.Select(row => row == jabra
            ? row with { Text = name, Status = StatusLabel.AboveRecommendation, Tier = "Tier 5, 3 hubs in front" }
            : row).ToList();
        using var document = PdfDocument.Open(Pdf(model with { Tree = tree }));
        var page = document.GetPage(1);
        var all = string.Join(" ", ContentOrderTextExtractor.GetText(page).Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));

        Assert.Contains(name, all);
        Assert.DoesNotContain("…", all);
        var words = page.GetWords().ToList();
        var line = words.Single(word => word.Text == "5,").BoundingBox.Bottom;
        var front = words.Single(word => word.Text == "front" && Math.Abs(word.BoundingBox.Bottom - line) < 1).BoundingBox;
        var above = words.Single(word => word.Text == "Above" && Math.Abs(word.BoundingBox.Bottom - line) < 1).BoundingBox;
        Assert.True(front.Right + 6 < above.Left, $"{front.Right} {above.Left}");
    }

    // #247: only a tree that does not fit at 70% continues, at 70%, and a row is never split.
    [Fact]
    public void A_very_long_tree_continues_at_70_percent_without_splitting_a_row()
    {
        var model = ReportSamples.LongTree(null);
        var pages = PageTexts(Pdf(model));
        var lines = string.Join("\n", pages).Split('\n');

        Assert.Contains(pages, page => page.Contains("USB tree (continued)"));
        foreach (var name in model.Tree.Where(row => row.Status != null).Select(row => row.Text))
        {
            var line = Assert.Single(lines, line => line.StartsWith(name + " ", StringComparison.Ordinal));
            Assert.Matches(" (Within limits|Above recommendation)$", line);
        }
        Assert.Equal(0.7, TreeTextSize(model) / 8.5, 2);
    }

    [Fact]
    public void Pages_are_A4()
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(null)));

        Assert.All(document.GetPages(), page =>
        {
            Assert.Equal(595, page.Width, 0);
            Assert.Equal(842, page.Height, 0);
        });
    }

    [Fact]
    public void The_metadata_names_the_room_and_the_company()
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.Full(null)));

        Assert.Equal($"USB Tree Report - {ReportSamples.Room}", document.Information.Title);
        Assert.Equal(ReportSamples.Company, document.Information.Author);
        Assert.Equal("USB-helper 0.9.0-beta.3", document.Information.Creator);
    }

    [Fact]
    public void Without_a_room_the_title_names_the_computer()
    {
        using var document = PdfDocument.Open(Pdf(ReportSamples.NoRoom(null)));

        Assert.Equal("USB Tree Report - Dell Inc. Latitude 7450", document.Information.Title);
    }

    [Theory]
    [InlineData("missing.svg", null)]
    [InlineData("corrupt.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect")]
    [InlineData("empty.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"0\" height=\"0\"/>")]
    [InlineData("corrupt.png", "not a png")]
    [InlineData("missing.png", null)]
    public void A_logo_that_cannot_be_read_gives_a_report_without_logo(string name, string? content)
    {
        var path = ReportSamples.WriteFile(name, content ?? "");
        if (content == null)
        {
            File.Delete(path);
        }

        var pages = PageTexts(Pdf(ReportSamples.Full(path)));

        Assert.Contains(ReportSamples.Company, pages[0]);
    }

    // A section or findings group heading never ends a page, whatever the tree's length.
    [Fact]
    public void Headings_stay_with_what_follows_them()
    {
        string[] groups = ["Detected facts", "Verified database facts", "Predicted risks", "Unknowns"];
        for (var devices = 1; devices <= 120; devices++)
        {
            using var document = PdfDocument.Open(Pdf(ReportSamples.Sized(devices)));
            foreach (var page in document.GetPages())
            {
                // The lowest line above the footer.
                var letters = page.Letters.Where(letter => letter.Location.Y > 45).ToList();
                var lowest = letters.Min(letter => letter.Location.Y);
                var last = letters.Where(letter => Math.Abs(letter.Location.Y - lowest) < 1).ToList();
                var text = string.Concat(last.OrderBy(letter => letter.Location.X).Select(letter => letter.Value));
                Assert.False(last.All(letter => letter.PointSize > 10.5 && letter.PointSize < 11.5), $"{devices} devices: heading \"{text}\" ends page {page.Number}");
                Assert.DoesNotContain(text, groups);
            }
        }
    }

    // The sample PDFs for the owner's review of the look; CI uploads them as an artifact.
    [Fact]
    public void Writes_the_sample_reports()
    {
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "report-samples")).FullName;
        var logo = ReportSamples.WriteCroppedLogo();
        foreach (var (name, model) in new[]
        {
            ("full", ReportSamples.Full(logo)),
            ("no-room", ReportSamples.NoRoom(logo)),
            ("no-branding", ReportSamples.NoBranding()),
            ("long-tree", ReportSamples.LongTree(logo)),
            ("scaled-tree", ReportSamples.Sized(60) with { LogoPath = logo }),
            ("png-logo", ReportSamples.Full(ReportSamples.WritePngLogo(1536))),
            ("all-stable", ReportSamples.AllStable(logo)),
            ("company-no-logo", ReportSamples.Full(null)),
            ("licensed", ReportSamples.Full(logo) with { LicensedTo = ReportSamples.Email }),
        })
        {
            File.WriteAllBytes(Path.Combine(folder, $"{name}.pdf"), Pdf(model));
        }

        Assert.Equal(9, Directory.GetFiles(folder, "*.pdf").Length);
    }

    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    [Fact]
    public void Without_this_computer_the_report_names_only_what_is_compared()
    {
        var viewModel = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p", MachineName: "ASSET-0042"), () => []);
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Device("MOUSE"))])]);

        var model = viewModel.Report(new DateTime(2026, 11, 13, 9, 30, 0), null, null, "0.9.0");

        Assert.False(model.ThisComputerCompared);
        Assert.Null(model.ComputerName);
        Assert.Empty(model.ComputerDetails);
        Assert.Equal(viewModel.Roots[0].RowText, model.Tree[0].Text);
        Assert.StartsWith(model.Tree[0].Text, TreeText.Render(viewModel.Roots[0]), StringComparison.Ordinal);
        Assert.DoesNotContain("Latitude", TreeText.Render(viewModel.Roots[0]), StringComparison.Ordinal);
        using var pdf = new MemoryStream();
        ReportPdf.Write(pdf, model);
        Assert.True(pdf.Length > 0);
    }

    [Fact]
    public void The_model_is_built_from_the_current_setup()
    {
        var root = Hub("ROOT", Hub("DOCK", Device("KEYBOARD")), Device("MOUSE"));
        root = root with { Children = [root.Children[0] with { UsbC = true, UserConnectable = true }, root.Children[1] with { UserConnectable = true }] };
        var viewModel = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p", MachineName: "ASSET-0042"),
            () => [new DisplayMonitor("DELL", "DELL U2723QE", MonitorOutput.Hdmi)]);
        viewModel.IncludeThisComputer = true; // Off at every start.
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);
        viewModel.Computers.Single().IsChecked = true;
        viewModel.RoomName = "  Room 1  ";

        var model = viewModel.Report(new DateTime(2026, 11, 13, 9, 30, 0), ReportSamples.Company, null, "0.9.0");

        Assert.Equal("Room 1", model.RoomName);
        Assert.Equal("ASSET-0042", model.Computer.MachineName); // #538: exported at the owner's request.
        Assert.Equal("Machine name: ASSET-0042", model.ComputerDetails[0]);
        Assert.Contains(model.ComputerDetails, line => line.StartsWith("OS and chip: ", StringComparison.Ordinal));
        Assert.Contains($"Profile: {viewModel.Computers.Single().Profile.Id}", model.ComputerDetails);
        Assert.Equal("Dell Inc. Latitude 7450", model.ComputerName);
        Assert.Equal(viewModel.HostName, model.Tree[0].Text);
        Assert.Equal(1, model.Counts.Hubs);
        Assert.Equal(2, model.Counts.Devices); // The keyboard and the mouse; the dock is a hub (#307).
        Assert.Equal(3, model.Profiles.Count); // The detected platform's profile is checked at start; then this computer, measured (#368).
        Assert.All(model.Profiles, profile => Assert.Equal(["External hubs", "Deepest tier", "External displays"],
            profile.Checks.Take(3).Select(check => check.Name)));
        Assert.Equal(new ReportDisplay("DELL U2723QE", "HDMI", null), Assert.Single(model.Displays!));
        Assert.Contains(model.Tree, row => row.Text == "KEYBOARD" && row.Level == 4 && row.Status != null); // #370: host > port > hub > port > keyboard.
        Assert.Contains(model.Tree, row => row.Text == "Port 1" && row.PortType == "USB-C");
        Assert.Equal(TreeText.Render(viewModel.Roots[0]).Split(Environment.NewLine).Length, model.Tree.Count);
    }

    private static DiagnosticReport Evaluated(int tiers, long maxTiers, int missing = 0)
    {
        static LimitCheck Limit(string field, int actual, long limit) =>
            new(field, actual, limit, true, null, actual > limit ? LimitState.Exceeded : LimitState.Within);
        var device = new MissingDevice(Device("SPEAKER"), "ROOT|port1", "Port 1", []);
        return new DiagnosticReport(ConnectionStatus.Green, new Dictionary<string, ConnectionStatus>(), Limit("limits.max_hubs", 1, 5),
            Limit("limits.max_tiers", tiers, maxTiers),
            new DisplayCheck(1, 2, true, null, LimitState.Within, []), [.. Enumerable.Repeat(device, missing)], []);
    }

    [Fact]
    public void The_report_checks_are_the_apps_judgement()
    {
        Assert.Equal(
        [
            new ReportCheck("External hubs", 5, 1, ConnectionStatus.Green),
            new ReportCheck("Deepest tier", 7, 3, ConnectionStatus.Green),
            new ReportCheck("External displays", 2, 1, ConnectionStatus.Green),
        ], MainViewModel.ReportChecks(Evaluated(tiers: 3, maxTiers: 7)));

        Assert.Contains(new ReportCheck("Deepest tier", 2, 3, ConnectionStatus.Purple), MainViewModel.ReportChecks(Evaluated(tiers: 3, maxTiers: 2)));

        Assert.Equal(new ReportCheck("Disconnected devices", null, 1, ConnectionStatus.Red),
            MainViewModel.ReportChecks(Evaluated(tiers: 3, maxTiers: 7, missing: 1))[^1]);
    }

    // #310: the report lists what the guide counts: a guide that counts only the chain shows hubs in a chain, not hubs or tiers.
    [Fact]
    public void The_report_checks_are_what_the_guide_counts()
    {
        var report = Evaluated(tiers: 3, maxTiers: 7) with
        {
            Chain = new LimitCheck("limits.max_chain", 6, 5, true, null, LimitState.Exceeded),
            Counted = ["chain"],
        };

        Assert.Equal(
        [
            new ReportCheck("Hubs in a chain", 5, 6, ConnectionStatus.Purple),
            new ReportCheck("External displays", 2, 1, ConnectionStatus.Green),
        ], MainViewModel.ReportChecks(report));
    }
}

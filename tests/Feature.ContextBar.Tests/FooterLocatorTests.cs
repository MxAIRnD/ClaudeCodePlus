using System.Collections.Generic;
using System.Drawing;
using Xunit;

namespace Feature.ContextBar.Tests;

/// <summary>
/// Black-box behavior of <see cref="FooterLocator"/> over in-memory element snapshots: the slot,
/// the shown session's id from the page URL, the app version, and the diagnostics reports.
/// </summary>
public sealed class FooterLocatorTests
{
    // A running session's prompt footer as UI Automation reported it (physical px, app build
    // 2.37337.1, 2026-10-15), names only, no session content. The sidebar's own footer buttons
    // sit on the same row at the far left.
    private static readonly Rectangle ModeChip = new(770, 1493, 219, 40);
    private static readonly Rectangle ModelChip = new(1773, 1493, 104, 40);
    private static readonly Rectangle EffortChip = new(1883, 1493, 64, 40);
    private static readonly Rectangle UsageChip = new(1954, 1493, 40, 40);
    private static readonly Rectangle SendFeedback = new(633, 1492, 40, 40);
    private static readonly Rectangle UserMenu = new(13, 1489, 217, 46);
    private static readonly Rectangle Page = new(0, 0, 2561, 1548);

    // The two page documents of the window on the same build: the shell page (no name, a file
    // URL naming the packaged app's version) and the session page (the title, the session URL).
    private const string SessionId = "local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";
    private const string SessionUrl = "https://claude.ai/epitaxy/" + SessionId;
    private const string ShellUrl = "file:///C:/Program%20Files/WindowsApps/Claude_2.37337.1.0_x64__pzs8sxrjxfjjc/app/resources/app.asar/.vite/renderer/main_window/index.html";

    private static FooterElement Button(string name, Rectangle bounds, bool isOffscreen = false) =>
        new(name, FooterElementKind.Button, bounds, isOffscreen);

    private static FooterElement Other(string name, Rectangle bounds) => new(name, FooterElementKind.Other, bounds, false);

    private static FooterElement Document(string name, string url) => new(name, FooterElementKind.Document, Page, false, url);

    private static FooterElement ShellDocument() => Document(string.Empty, ShellUrl);

    private static FooterElement SessionDocument(string url = SessionUrl) => Document("Card channel line and now-playing icon - Claude Code", url);

    private static List<FooterElement> RunningSession(Rectangle? model = null) => new()
    {
        Button("Idle Claude project selection button", new Rectangle(13, 1471, 659, 43)),
        Button("Maks Max", UserMenu),
        Button("Send feedback", SendFeedback),
        Button("Add", new Rectangle(745, 1413, 46, 47)),
        Button("Bypass permissions", ModeChip),
        Button("Model: Fable 5.1", model ?? ModelChip),
        Button("Effort: Max", EffortChip),
        Button("Usage: 57% of session limit, Resets in 2 hr 22 min", UsageChip),
    };

    private static List<FooterElement> ShownSession()
    {
        List<FooterElement> elements = RunningSession();
        elements.Add(Other("Claude", Page));
        elements.Add(ShellDocument());
        elements.Add(SessionDocument());
        return elements;
    }

    [Fact]
    public void Running_session_slot_runs_from_half_a_height_after_the_mode_chip_to_five_heights_before_the_model_chip()
    {
        Rectangle? slot = FooterLocator.FindSlot(RunningSession());

        Assert.Equal(new Rectangle(989 + 20, 1493, 1773 - 200 - (989 + 20), 40), slot);
    }

    // --- the footer's own row (app build 6.28899.6, 2026-11-25) ---

    // The window as UI Automation reported it on that build (physical px): the mode chip now
    // follows the model chip, so no chip of the row stands before the model chip. The probe adds
    // the row itself (the model chip's parent group) and marks the row's own buttons. The
    // sidebar's user menu sits at the same height, outside the row.
    private static readonly Rectangle Row6 = new(693, 1469, 1862, 79);
    private static readonly Rectangle ModelChip6 = new(2073, 1495, 179, 40);

    private static FooterElement Chip(string name, Rectangle bounds) => new(name, FooterElementKind.Button, bounds, false, InFooterRow: true);

    private static FooterElement Row(Rectangle bounds) => new(string.Empty, FooterElementKind.FooterRow, bounds, false);

    private static List<FooterElement> RunningSession6() => new()
    {
        Button("Maks Ultra", new Rectangle(13, 1489, 660, 46)),
        Button("Add", new Rectangle(719, 1423, 47, 47)),
        Chip("Model: Fable 5.2 Extra", ModelChip6),
        Chip("Bypass permissions", new Rectangle(2257, 1495, 221, 40)),
        Chip("Usage: Weekly · Fable: 44%, Resets Thu", new Rectangle(2485, 1495, 41, 40)),
        Row(Row6),
    };

    [Fact]
    public void With_the_footers_row_the_slot_runs_from_the_rows_left_edge_to_the_dictation_room()
    {
        int firstMark = 2073 - 198; // measured on a screenshot of that build: 16 marks over 176 px, 22 px before the chip

        Rectangle? slot = FooterLocator.FindSlot(RunningSession6());

        Assert.Equal(new Rectangle(693, 1495, 2073 - 200 - 693, 40), slot);
        Assert.True(slot!.Value.Right <= firstMark);
    }

    [Fact]
    public void With_the_footers_row_buttons_that_are_not_the_rows_own_do_not_move_the_slot()
    {
        Rectangle expected = new(693, 1495, 2073 - 200 - 693, 40);
        // 2026-11-25 09:43: a code block's "Copy code" button of the transcript, scrolled behind the footer
        List<FooterElement> copyCode = RunningSession6();
        copyCode.Add(Button("Copy code", new Rectangle(1870, 1480, 47, 47)));
        // 2026-11-23 08:50: no sidebar button at that height at all
        List<FooterElement> noSidebar = RunningSession6();
        noSidebar.RemoveAll(e => e.Name == "Maks Ultra");
        // a wider sidebar button, reaching further right, is still not the row's
        List<FooterElement> wideSidebar = RunningSession6();
        wideSidebar[0] = Button("Maks Ultra", new Rectangle(13, 1489, 900, 46));

        Assert.Equal(expected, FooterLocator.FindSlot(copyCode));
        Assert.Equal(expected, FooterLocator.FindSlot(noSidebar));
        Assert.Equal(expected, FooterLocator.FindSlot(wideSidebar));
    }

    [Fact]
    public void With_the_footers_row_its_own_chip_before_the_model_chip_is_the_anchor()
    {
        // a chip of another footer (a second pane's row at the same height) is not this row's
        List<FooterElement> otherPane = RunningSession6();
        otherPane.Add(Chip("Usage: other pane", new Rectangle(600, 1495, 41, 40)));
        List<FooterElement> ownChip = RunningSession6();
        ownChip.Add(Chip("Usage: other pane", new Rectangle(600, 1495, 41, 40)));
        ownChip.Add(Chip("Plan mode", new Rectangle(706, 1495, 150, 40)));

        Assert.Equal(new Rectangle(693, 1495, 2073 - 200 - 693, 40), FooterLocator.FindSlot(otherPane));
        Assert.Equal(new Rectangle(856 + 20, 1495, 2073 - 200 - (856 + 20), 40), FooterLocator.FindSlot(ownChip));
    }

    [Fact]
    public void The_smallest_row_around_the_model_chip_counts_and_a_group_too_tall_for_a_row_does_not()
    {
        List<FooterElement> nested = RunningSession6();
        nested.Add(Row(new Rectangle(686, 1460, 1875, 88))); // a wider group around the same chips
        nested.Add(Row(new Rectangle(100, 900, 500, 79))); // a row elsewhere, not around the chip
        List<FooterElement> pane = RunningSession6();
        pane.RemoveAll(e => e.Kind == FooterElementKind.FooterRow);
        pane.Add(Row(new Rectangle(699, 71, 1862, 1464))); // the chat panel: the chip's parent is no row
        pane.Add(Button("Copy code", new Rectangle(1870, 1480, 47, 47)));

        Assert.Equal(new Rectangle(693, 1495, 2073 - 200 - 693, 40), FooterLocator.FindSlot(nested));
        // without a row every button at that height anchors again: 1917 + 20 .. 2073 - 200 leaves no room
        Assert.Null(FooterLocator.FindSlot(pane));
    }

    [Fact]
    public void With_the_footers_row_the_new_session_composer_is_still_left_alone()
    {
        List<FooterElement> elements = RunningSession6();
        elements[3] = Chip("Permissions: Bypass permissions", new Rectangle(2257, 1495, 221, 40));

        Assert.Null(FooterLocator.FindSlot(elements));
    }

    // --- the footer with the environment chip (app build 19.28495.1, 2026-12-17) ---

    // The window as UI Automation reported it on that build (physical px): the folder,
    // environment and branch chips start the row, the model chip, the permission mode and the
    // usage chip follow later; the one-line prompt box's "Add" button sits on the row above.
    private static readonly Rectangle Row19 = new(613, 1469, 1283, 79);
    private static readonly Rectangle ModelChip19 = new(1376, 1495, 185, 40);

    private static List<FooterElement> RunningSession19(Rectangle environment, Rectangle branch) => new()
    {
        Button("User menu", new Rectangle(13, 1489, 389, 46)),
        Button("Add", new Rectangle(639, 1423, 47, 47)),
        Chip("Folder: Sample", new Rectangle(642, 1495, environment.Left - 5 - 642, 40)),
        Chip("Environment: Local", environment),
        Chip("Branch: main", branch),
        Chip("Model: Fable 5.2 Extra", ModelChip19),
        Chip("Switch to Auto", new Rectangle(1784, 1498, 33, 34)),
        Chip("Context 174K / 1M (17%)", new Rectangle(1820, 1495, 53, 40)),
        Row(Row19),
        ShellDocument(),
        SessionDocument(),
    };

    private static List<FooterElement> RunningSession19() =>
        RunningSession19(new Rectangle(872, 1495, 110, 40), new Rectangle(988, 1495, 104, 40));

    [Fact]
    public void With_the_environment_chip_the_slot_keeps_a_quarter_height_free_after_the_branch_and_before_the_model_chip()
    {
        Assert.Equal(new Rectangle(1092 + 10, 1495, 1376 - 10 - (1092 + 10), 40), FooterLocator.FindSlot(RunningSession19()));
    }

    [Fact]
    public void With_the_environment_chip_a_longer_branch_leaves_a_shorter_slot()
    {
        // measured in another session: the branch chip 958..1202
        List<FooterElement> elements = RunningSession19(new Rectangle(843, 1495, 110, 40), new Rectangle(958, 1495, 244, 40));

        Assert.Equal(new Rectangle(1212, 1495, 154, 40), FooterLocator.FindSlot(elements));
    }

    [Fact]
    public void With_the_environment_chip_a_branch_ending_too_late_leaves_no_slot()
    {
        Rectangle environment = new(843, 1495, 110, 40);
        // the branch chip ends at 1238: 1248 .. 1366 = 118 px < 120
        List<FooterElement> tooLate = RunningSession19(environment, new Rectangle(958, 1495, 280, 40));
        // two pixels earlier it is wide enough: 1246 .. 1366 = 120 px
        List<FooterElement> justInTime = RunningSession19(environment, new Rectangle(958, 1495, 278, 40));

        Assert.Null(FooterLocator.FindSlot(tooLate));
        Assert.Equal(new Rectangle(1246, 1495, 120, 40), FooterLocator.FindSlot(justInTime));
    }

    [Theory]
    [InlineData("Permissions: Bypass permissions")]
    [InlineData("Environment: Local")]
    [InlineData("Runs on: Local")]
    public void The_new_session_composers_chip_names_count_only_while_no_session_is_shown(string name)
    {
        List<FooterElement> noSession = RunningSession6();
        noSession[3] = Chip(name, new Rectangle(2257, 1495, 221, 40));
        var shown = new List<FooterElement>(noSession) { ShellDocument(), SessionDocument() };

        Assert.Null(FooterLocator.FindSlot(noSession));
        Assert.Equal(new Rectangle(693, 1495, 2073 - 200 - 693, 40), FooterLocator.FindSlot(shown));
    }

    [Fact]
    public void The_sidebar_buttons_on_the_same_row_are_not_the_anchor()
    {
        List<FooterElement> elements = RunningSession();
        elements.RemoveAll(e => e.Name == "Bypass permissions");
        // without the mode chip the nearest button before the model chip is the sidebar's
        Rectangle? slot = FooterLocator.FindSlot(elements);

        Assert.NotNull(slot);
        Assert.Equal(SendFeedback.Right + 20, slot!.Value.Left);
    }

    [Fact]
    public void Other_modes_anchor_the_same_way()
    {
        List<FooterElement> elements = RunningSession();
        elements[4] = Button("Plan mode", new Rectangle(770, 1493, 150, 40));

        Assert.Equal(new Rectangle(920 + 20, 1493, 1773 - 200 - 940, 40), FooterLocator.FindSlot(elements));
    }

    [Fact]
    public void New_session_composer_is_left_alone()
    {
        var composer = new List<FooterElement>
        {
            Button("Environment: AI", new Rectangle(1012, 1493, 75, 40)),
            Button("Permissions: Bypass permissions", new Rectangle(1092, 1493, 219, 40)),
            Button("Model: Fable 5.1", new Rectangle(2005, 1493, 103, 40)),
            Button("Effort: Extra", new Rectangle(2114, 1493, 74, 40)),
        };

        Assert.Null(FooterLocator.FindSlot(composer));
    }

    [Fact]
    public void No_model_chip_means_no_slot()
    {
        List<FooterElement> elements = RunningSession();
        elements.RemoveAll(e => e.Name.StartsWith("Model:", System.StringComparison.Ordinal));

        Assert.Null(FooterLocator.FindSlot(elements));
    }

    [Fact]
    public void An_offscreen_or_empty_model_chip_does_not_count()
    {
        List<FooterElement> offscreen = RunningSession();
        offscreen[5] = Button("Model: Fable 5.1", ModelChip, isOffscreen: true);
        List<FooterElement> empty = RunningSession(Rectangle.Empty);

        Assert.Null(FooterLocator.FindSlot(offscreen));
        Assert.Null(FooterLocator.FindSlot(empty));
    }

    [Fact]
    public void A_slot_narrower_than_three_chip_heights_is_null()
    {
        // the model chip close after the mode chip: 989 + 20 .. 1328 - 200 = 119 px < 120
        Rectangle? slot = FooterLocator.FindSlot(RunningSession(new Rectangle(1328, 1493, 104, 40)));
        // one pixel further it is wide enough: 989 + 20 .. 1329 - 200 = 120 px
        Rectangle? widest = FooterLocator.FindSlot(RunningSession(new Rectangle(1329, 1493, 104, 40)));

        Assert.Null(slot);
        Assert.Equal(new Rectangle(1009, 1493, 120, 40), widest);
    }

    [Fact]
    public void Only_buttons_on_the_model_chips_row_anchor_and_the_lowest_model_chip_wins()
    {
        List<FooterElement> elements = RunningSession();
        elements.Add(Other("Bypass permissions", new Rectangle(1500, 1493, 100, 40))); // not a button
        elements.Add(Button("Something above", new Rectangle(1500, 1400, 100, 40))); // another row
        elements.Add(Button("Model: Other", new Rectangle(1700, 900, 104, 40))); // higher up: not the footer

        Assert.Equal(new Rectangle(1009, 1493, 564, 40), FooterLocator.FindSlot(elements));
    }

    // --- the shown session ---

    [Fact]
    public void The_shown_session_id_is_the_local_id_of_the_session_documents_URL()
    {
        Assert.Equal(SessionId, FooterLocator.ShownSessionId(ShownSession()));
        // the documents' order does not matter, nor the page title
        Assert.Equal(SessionId, FooterLocator.ShownSessionId(new[] { Document("Settings - Claude", SessionUrl), ShellDocument() }));
    }

    [Fact]
    public void Only_a_session_page_URL_on_a_document_gives_an_id()
    {
        var shellOnly = new List<FooterElement>(RunningSession()) { ShellDocument() };
        var noDocument = new List<FooterElement>(RunningSession()) { Other("Claude", Page) };
        var newSession = new List<FooterElement> { ShellDocument(), Document("Claude Code", "https://claude.ai/epitaxy/new") };
        var otherRoutes = new List<FooterElement>
        {
            Document("Claude Code", "https://claude.ai/code/" + SessionId),
            Document("Claude Code", "claude://claude.ai/epitaxy/" + SessionId),
            Document("Claude Code", SessionUrl + "/settings"),
            Document("Claude Code", "https://claude.ai/epitaxy/local_8804b5b6"),
            Document("Claude Code", "https://claude.ai/epitaxy/LOCAL_8804B5B6-7C1D-4E2F-9A3B-0C1D2E3F4A5B"),
        };
        var notADocument = new List<FooterElement> { new("Title - Claude Code", FooterElementKind.Button, Page, false, SessionUrl) };

        Assert.Null(FooterLocator.ShownSessionId(shellOnly));
        Assert.Null(FooterLocator.ShownSessionId(noDocument));
        Assert.Null(FooterLocator.ShownSessionId(newSession));
        Assert.Null(FooterLocator.ShownSessionId(otherRoutes));
        Assert.Null(FooterLocator.ShownSessionId(notADocument));
        Assert.Null(FooterLocator.ShownSessionId(new List<FooterElement>()));
    }

    [Fact]
    public void The_app_version_is_read_from_the_shell_documents_file_URL()
    {
        Assert.Equal("2.37337.1.0", FooterLocator.AppVersion(ShownSession()));
        Assert.Null(FooterLocator.AppVersion(new[] { SessionDocument() }));
        Assert.Null(FooterLocator.AppVersion(new[] { Document(string.Empty, "file:///C:/Users/x/AppData/Local/Programs/claude/resources/app.asar/index.html") }));
        Assert.Null(FooterLocator.AppVersion(RunningSession()));
    }

    // --- the diagnostics reports ---

    [Fact]
    public void A_session_shown_without_a_footer_slot_is_reported_with_the_model_chips_row()
    {
        List<FooterElement> elements = ShownSession();
        elements[4] = Button("Permissions: Bypass permissions", ModeChip); // a renamed mode chip: with a session shown just a chip
        elements[5] = Button("Model: Fable 5.1", new Rectangle(1328, 1493, 104, 40)); // close after it: 989 + 20 .. 1328 - 200 leaves no room

        string? report = FooterLocator.Report(elements, FooterLocator.FindSlot(elements), FooterLocator.ShownSessionId(elements), false);

        Assert.NotNull(report);
        Assert.StartsWith("app 2.37337.1.0: a session is shown but no footer slot was found; buttons on the model chip's row: ", report);
        Assert.Contains("'Permissions: Bypass permissions' 770,1493 219x40 | 'Model: Fable 5.1' 1328,1493 104x40 | 'Effort: Max' 1883,1493 64x40", report);
        Assert.Contains("'Usage: 57% of session limit, Resets in 2…' 1954,1493 40x40", report); // names cut to 40 characters
        Assert.DoesNotContain("Something above", report);
        Assert.DoesNotContain(SessionId, report);
    }

    [Fact]
    public void A_session_shown_without_any_model_chip_is_reported_with_the_lowest_row()
    {
        List<FooterElement> elements = ShownSession();
        elements.RemoveAll(e => e.Name.StartsWith("Model:", System.StringComparison.Ordinal));
        elements.Add(Button("Something above", new Rectangle(1500, 1400, 100, 40)));

        string? report = FooterLocator.Report(elements, null, SessionId, false);

        Assert.NotNull(report);
        Assert.Contains("'Bypass permissions' 770,1493 219x40 | 'Effort: Max' 1883,1493 64x40", report);
        Assert.DoesNotContain("Something above", report);
    }

    [Fact]
    public void A_footer_slot_without_a_session_URL_is_reported_with_the_documents()
    {
        var elements = new List<FooterElement>(RunningSession()) { ShellDocument(), Document("Claude Code", "https://claude.ai/epitaxy/new") };

        string? report = FooterLocator.Report(elements, FooterLocator.FindSlot(elements), null, false);

        Assert.NotNull(report);
        Assert.StartsWith("app 2.37337.1.0: a footer slot but no session page URL; documents: [name 0 chars, url file:///C:/Program%20Files/WindowsApps/Claude_2.37337.1.0_x64__pzs8sxrjxfjjc/app/resources/app.asar/.vite/renderer/main_…] [name 11 chars, url https://claude.ai/epitaxy/new]", report);
    }

    [Fact]
    public void A_shown_session_without_a_figures_file_is_reported_with_its_id_cut_short()
    {
        List<FooterElement> elements = ShownSession();

        string? report = FooterLocator.Report(elements, FooterLocator.FindSlot(elements), SessionId, false);

        Assert.Equal("app 2.37337.1.0: no figures file for the shown session local_8804b5b6… (the context-bar mod is not publishing for it)", report);
    }

    [Fact]
    public void Nothing_is_reported_when_the_line_can_be_drawn_or_Claude_is_not_in_front_or_no_session_and_no_footer_show()
    {
        List<FooterElement> shown = ShownSession();
        Rectangle? slot = FooterLocator.FindSlot(shown);
        var settings = new List<FooterElement> { ShellDocument(), Document("Settings - Claude", "https://claude.ai/settings") };
        List<FooterElement> unknownBuild = ShownSession();
        unknownBuild.RemoveAll(e => e.Name.Length == 0 && e.Kind == FooterElementKind.Document);

        Assert.Null(FooterLocator.Report(new List<FooterElement>(), null, null, false));
        Assert.Null(FooterLocator.Report(shown, slot, SessionId, true));
        Assert.Null(FooterLocator.Report(settings, null, null, false));
        Assert.StartsWith("app unknown: ", FooterLocator.Report(unknownBuild, slot, SessionId, false));
    }

    [Fact]
    public void Null_elements_throw()
    {
        Assert.Throws<System.ArgumentNullException>(() => FooterLocator.FindSlot(null!));
        Assert.Throws<System.ArgumentNullException>(() => FooterLocator.ShownSessionId(null!));
        Assert.Throws<System.ArgumentNullException>(() => FooterLocator.AppVersion(null!));
        Assert.Throws<System.ArgumentNullException>(() => FooterLocator.Report(null!, null, null, false));
    }
}

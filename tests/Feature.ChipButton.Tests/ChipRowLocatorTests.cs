using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Xunit;

namespace Feature.ChipButton.Tests;

/// <summary>
/// Black-box behavior of <see cref="ChipRowLocator.FindAnchor"/>,
/// <see cref="ChipRowLocator.ButtonBounds"/> and <see cref="ChipRowLocator.Collides"/> over
/// in-memory element snapshots.
/// </summary>
public sealed class ChipRowLocatorTests
{
    // The new-session chip row as UI Automation reported it (physical px), names only, no
    // session content. The ComboBox (branch) maps to Other.
    private static readonly Rectangle AddFolder = new(1313, 1340, 52, 45);
    private static readonly Rectangle Box = new(1170, 1351, 23, 23);
    private static readonly Rectangle Label = new(1198, 1345, 94, 33);

    // The newer layout's composer bottom row (app build 2.37337.1), same capture rules. The
    // environment and permissions chips joined are the anchor; the button goes right after.
    private static readonly Rectangle EnvironmentChip = new(1012, 1493, 75, 40);
    private static readonly Rectangle PermissionsChip = new(1092, 1493, 219, 40);
    private static readonly Rectangle EnvironmentRow = new(1012, 1493, 299, 40);
    private static readonly Rectangle NewButton = new(1321, 1493, 140, 40);

    // The current layout (app build 19.28495.1, 2026-12-17), same capture rules. The composer
    // stands in the middle of the page; the prompt box's "Add" button is the anchor, and the
    // "Runs on" chip sits on the row below it.
    private static readonly Rectangle PromptBox = new(1005, 796, 1035, 104);
    private static readonly Rectangle AddButton = new(992, 908, 47, 46);
    private static readonly Rectangle RunsOnChip = new(1244, 980, 157, 46);
    private static readonly Rectangle CurrentModelChip = new(1524, 980, 233, 46);

    private static ChipElement Button(string name, Rectangle bounds) => new(name, ChipElementKind.Button, bounds, false);

    private static ChipElement Edit(string name, Rectangle bounds) => new(name, ChipElementKind.Edit, bounds, false);

    private static ChipElement CheckBox(string name, Rectangle bounds) => new(name, ChipElementKind.CheckBox, bounds, false);

    private static ChipElement Text(string name, Rectangle bounds) => new(name, ChipElementKind.Text, bounds, false);

    private static ChipElement Other(string name, Rectangle bounds) => new(name, ChipElementKind.Other, bounds, false);

    private static List<ChipElement> RowWithoutAddFolder() => new()
    {
        Button("Local", new Rectangle(674, 1340, 118, 45)),
        Button("SampleProject", new Rectangle(802, 1340, 232, 45)),
        Other("main", new Rectangle(1044, 1340, 116, 45)),
        CheckBox("worktree", Box),
        Text("worktree", Label),
        Text("Work in an isolated copy of the repository", new Rectangle(1168, 1362, 444, 33)),
    };

    private static List<ChipElement> NewSessionRow()
    {
        List<ChipElement> row = RowWithoutAddFolder();
        row.Add(Button("Add another folder", AddFolder));
        return row;
    }

    // The new-session screen of the newer layout: the composer's attach button on the row above,
    // the start card's buttons, and the composer's bottom row.
    private static List<ChipElement> NewSessionComposer(Rectangle model) => new()
    {
        Button("Add", new Rectangle(1009, 1417, 46, 47)),
        Button("SampleProject", new Rectangle(1368, 605, 511, 54)),
        Button("Choose environment", new Rectangle(1368, 727, 511, 54)),
        Button("Environment: AI", EnvironmentChip),
        Button("Permissions: Bypass permissions", PermissionsChip),
        Button("Model: Fable 5.1", model),
        Button("Effort: Extra", new Rectangle(2114, 1493, 74, 40)),
        Button("Usage: Weekly", new Rectangle(2196, 1493, 40, 40)),
    };

    private static List<ChipElement> NewSessionComposer() => NewSessionComposer(new Rectangle(2005, 1493, 103, 40));

    // The new-session screen of the current layout (URL without a session id): the prompt box,
    // its button row, the chip row below, the sidebar's lowest row further down.
    private static List<ChipElement> CurrentNewSession() => new()
    {
        Edit("Prompt", PromptBox),
        Button("Add", AddButton),
        Button("Talk to Claude", new Rectangle(1843, 908, 46, 46)),
        Button("Stop dictation", new Rectangle(1901, 908, 47, 46)),
        Button("Dictation settings", new Rectangle(1950, 908, 24, 46)),
        Button("Send", new Rectangle(1993, 908, 47, 46)),
        Button("Folder: Sample", new Rectangle(991, 980, 248, 46)),
        Button("Runs on: Local", RunsOnChip),
        Button("Model: Fable 5.2 Extra", CurrentModelChip),
        Button("Switch to Auto", new Rectangle(1998, 986, 33, 34)),
        Button("User menu", new Rectangle(13, 1489, 389, 46)),
        Document(string.Empty, CurrentShellUrl),
        Document("Claude Code", "https://claude.ai/epitaxy"),
    };

    // A running session of the current layout: the one-line prompt box with its "Add" button,
    // the footer's chips (an "Environment" chip among them), the session page's URL.
    private static List<ChipElement> CurrentRunningSession() => new()
    {
        Button("Add", new Rectangle(639, 1423, 47, 47)),
        Edit("Prompt", new Rectangle(698, 1429, 1172, 35)),
        Button("Folder: Sample", new Rectangle(642, 1495, 225, 40)),
        Button("Environment: Local", new Rectangle(872, 1495, 110, 40)),
        Button("Branch: main", new Rectangle(988, 1495, 104, 40)),
        Button("Model: Fable 5.2 Extra", new Rectangle(1376, 1495, 185, 40)),
        Button("Switch to Auto", new Rectangle(1784, 1498, 33, 34)),
        Button("Context 174K / 1M (17%)", new Rectangle(1820, 1495, 53, 40)),
        Button("User menu", new Rectangle(13, 1489, 389, 46)),
        Document(string.Empty, CurrentShellUrl),
        Document("Some title - Claude Code", SessionUrl),
    };

    // The current new-session screen with the prompt box's "Add" button replaced.
    private static List<ChipElement> CurrentNewSessionWithAdd(ChipElement? add)
    {
        List<ChipElement> elements = CurrentNewSession();
        elements.RemoveAll(e => e.Name == "Add");
        if (add is ChipElement replacement)
        {
            elements.Add(replacement);
        }

        return elements;
    }

    private static List<ChipElement> WithEnvironmentChip(params ChipElement[] others)
    {
        List<ChipElement> elements = new() { Button("Environment: AI", EnvironmentChip) };
        elements.AddRange(others);
        return elements;
    }

    // --- contract constants ---

    [Fact]
    public void Names_are_the_apps_accessible_names()
    {
        Assert.Equal("Add another folder", ChipRowLocator.AddFolderName);
        Assert.Equal("worktree", ChipRowLocator.WorktreeName);
    }

    [Fact]
    public void Environment_chip_prefix_is_the_start_of_the_apps_accessible_name()
    {
        Assert.Equal("Environment: ", ChipRowLocator.EnvironmentChipPrefix);
    }

    [Fact]
    public void Runs_on_chip_prefix_and_add_name_are_the_apps_accessible_names()
    {
        Assert.Equal("Runs on: ", ChipRowLocator.RunsOnChipPrefix);
        Assert.Equal("Add", ChipRowLocator.AddName);
    }

    // --- FindAnchor: argument and empty ---

    [Fact]
    public void FindAnchor_null_throws_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ChipRowLocator.FindAnchor(null!));
    }

    [Fact]
    public void FindAnchor_empty_list_is_null()
    {
        Assert.Null(ChipRowLocator.FindAnchor(Array.Empty<ChipElement>()));
    }

    [Fact]
    public void FindAnchor_running_session_without_the_row_is_null()
    {
        // A running session shows the folder pills but neither "Add another folder" nor "worktree".
        List<ChipElement> elements = new()
        {
            Button("Local", new Rectangle(674, 1340, 118, 45)),
            Button("SampleProject", new Rectangle(802, 1340, 232, 45)),
            Other("main", new Rectangle(1044, 1340, 116, 45)),
            Text("Some made-up reply text", new Rectangle(700, 600, 900, 33)),
        };

        Assert.Null(ChipRowLocator.FindAnchor(elements));
    }

    // --- FindAnchor: "Add another folder" ---

    [Fact]
    public void FindAnchor_new_session_row_is_the_add_folder_button()
    {
        Assert.Equal(new Rectangle(1313, 1340, 52, 45), ChipRowLocator.FindAnchor(NewSessionRow()));
    }

    [Fact]
    public void FindAnchor_add_folder_alone_is_its_bounds()
    {
        Assert.Equal(AddFolder, ChipRowLocator.FindAnchor(new[] { Button("Add another folder", AddFolder) }));
    }

    [Fact]
    public void FindAnchor_add_folder_wins_over_the_worktree_box_in_any_order()
    {
        List<ChipElement> row = NewSessionRow();
        row.Reverse();

        Assert.Equal(AddFolder, ChipRowLocator.FindAnchor(row));
    }

    [Fact]
    public void FindAnchor_several_add_folder_buttons_gives_the_lowest()
    {
        Rectangle upper = new(1313, 400, 52, 45);
        Rectangle lowest = new(900, 1700, 52, 45);
        Rectangle middle = new(1313, 1340, 52, 45);

        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            Button("Add another folder", upper),
            Button("Add another folder", lowest),
            Button("Add another folder", middle),
        });

        Assert.Equal(lowest, anchor);
    }

    [Fact]
    public void FindAnchor_lowest_add_folder_does_not_depend_on_order()
    {
        Rectangle upper = new(1313, 400, 52, 45);
        Rectangle lowest = new(1313, 1340, 52, 45);

        Assert.Equal(lowest, ChipRowLocator.FindAnchor(new[] { Button("Add another folder", lowest), Button("Add another folder", upper) }));
        Assert.Equal(lowest, ChipRowLocator.FindAnchor(new[] { Button("Add another folder", upper), Button("Add another folder", lowest) }));
    }

    [Theory]
    [InlineData("add another folder")]
    [InlineData("ADD ANOTHER FOLDER")]
    [InlineData("Add Another Folder")]
    public void FindAnchor_add_folder_name_ignores_case(string name)
    {
        Assert.Equal(AddFolder, ChipRowLocator.FindAnchor(new[] { Button(name, AddFolder) }));
    }

    [Theory]
    [InlineData("Add another folder ")]
    [InlineData(" Add another folder")]
    [InlineData("Add another folders")]
    [InlineData("Add another")]
    [InlineData("Add folder")]
    [InlineData("")]
    public void FindAnchor_add_folder_name_must_match_exactly(string name)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { Button(name, AddFolder) }));
    }

    [Theory]
    [InlineData(ChipElementKind.Text)]
    [InlineData(ChipElementKind.CheckBox)]
    [InlineData(ChipElementKind.Other)]
    public void FindAnchor_add_folder_name_on_a_non_button_is_ignored(ChipElementKind kind)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { new ChipElement("Add another folder", kind, AddFolder, false) }));
    }

    [Fact]
    public void FindAnchor_offscreen_add_folder_is_ignored()
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { new ChipElement("Add another folder", ChipElementKind.Button, AddFolder, true) }));
    }

    [Fact]
    public void FindAnchor_offscreen_lower_add_folder_does_not_win()
    {
        Rectangle hiddenLower = new(1313, 1900, 52, 45);

        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            Button("Add another folder", AddFolder),
            new ChipElement("Add another folder", ChipElementKind.Button, hiddenLower, true),
        });

        Assert.Equal(AddFolder, anchor);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1313, 1340, 0, 45)]
    [InlineData(1313, 1340, 52, 0)]
    public void FindAnchor_add_folder_with_empty_bounds_is_ignored(int x, int y, int width, int height)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { Button("Add another folder", new Rectangle(x, y, width, height)) }));
    }

    [Fact]
    public void FindAnchor_undrawn_add_folder_falls_back_to_the_worktree_box()
    {
        List<ChipElement> row = RowWithoutAddFolder();
        row.Add(new ChipElement("Add another folder", ChipElementKind.Button, AddFolder, true));
        row.Add(Button("Add another folder", Rectangle.Empty));

        Assert.Equal(Rectangle.Union(Box, Label), ChipRowLocator.FindAnchor(row));
    }

    // --- FindAnchor: worktree fallback ---

    [Fact]
    public void FindAnchor_without_add_folder_joins_the_box_and_its_label()
    {
        // Box 1170..1193 x 1351..1374 joined with label 1198..1292 x 1345..1378.
        Assert.Equal(new Rectangle(1170, 1345, 122, 33), ChipRowLocator.FindAnchor(RowWithoutAddFolder()));
    }

    [Fact]
    public void FindAnchor_join_does_not_depend_on_order()
    {
        List<ChipElement> row = RowWithoutAddFolder();
        row.Reverse();

        Assert.Equal(new Rectangle(1170, 1345, 122, 33), ChipRowLocator.FindAnchor(row));
    }

    [Fact]
    public void FindAnchor_box_without_a_label_is_the_box()
    {
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box) }));
    }

    [Theory]
    [InlineData("WORKTREE", "Worktree")]
    [InlineData("Worktree", "WorkTree")]
    public void FindAnchor_worktree_names_ignore_case(string boxName, string labelName)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[] { CheckBox(boxName, Box), Text(labelName, Label) });

        Assert.Equal(Rectangle.Union(Box, Label), anchor);
    }

    [Theory]
    [InlineData("worktree ")]
    [InlineData("worktrees")]
    [InlineData("work tree")]
    [InlineData("Work in an isolated copy of the repository")]
    public void FindAnchor_box_name_must_match_exactly(string name)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { CheckBox(name, Box), Text("worktree", Label) }));
    }

    [Theory]
    [InlineData("worktree ")]
    [InlineData("worktrees")]
    [InlineData("Work in an isolated copy of the repository")]
    public void FindAnchor_label_name_must_match_exactly(string name)
    {
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text(name, Label) }));
    }

    [Theory]
    [InlineData(ChipElementKind.Button)]
    [InlineData(ChipElementKind.Text)]
    [InlineData(ChipElementKind.Other)]
    public void FindAnchor_worktree_name_on_a_non_checkbox_is_not_a_box(ChipElementKind kind)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { new ChipElement("worktree", kind, Box, false) }));
    }

    [Theory]
    [InlineData(ChipElementKind.Button)]
    [InlineData(ChipElementKind.Other)]
    public void FindAnchor_worktree_name_on_a_non_text_is_not_a_label(ChipElementKind kind)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            CheckBox("worktree", Box),
            new ChipElement("worktree", kind, Label, false),
        });

        Assert.Equal(Box, anchor);
    }

    [Fact]
    public void FindAnchor_label_alone_is_null()
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { Text("worktree", Label) }));
    }

    [Fact]
    public void FindAnchor_label_on_another_row_is_not_joined()
    {
        Rectangle below = new(1198, 1500, 94, 33);
        Rectangle above = new(1198, 1200, 94, 33);

        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", below) }));
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", above) }));
    }

    [Fact]
    public void FindAnchor_label_centre_one_box_height_away_is_another_row()
    {
        // Box centre 1362.5, height 23: a label centred at 1385.5 (top 1369) is exactly 23 away.
        Rectangle atLimitBelow = new(1198, 1369, 94, 33);
        Rectangle atLimitAbove = new(1198, 1323, 94, 33);

        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", atLimitBelow) }));
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", atLimitAbove) }));
    }

    [Fact]
    public void FindAnchor_label_centre_closer_than_the_box_height_is_the_same_row()
    {
        // 22 px away from the box centre, both directions.
        Rectangle justBelow = new(1198, 1368, 94, 33);
        Rectangle justAbove = new(1198, 1324, 94, 33);

        Assert.Equal(Rectangle.Union(Box, justBelow), ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", justBelow) }));
        Assert.Equal(Rectangle.Union(Box, justAbove), ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", justAbove) }));
    }

    [Fact]
    public void FindAnchor_label_left_of_the_box_is_not_joined()
    {
        Rectangle leftLabel = new(1060, 1345, 94, 33);

        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", leftLabel) }));
    }

    [Fact]
    public void FindAnchor_offscreen_label_is_not_joined()
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            CheckBox("worktree", Box),
            new ChipElement("worktree", ChipElementKind.Text, Label, true),
        });

        Assert.Equal(Box, anchor);
    }

    [Fact]
    public void FindAnchor_label_with_empty_bounds_is_not_joined()
    {
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", Rectangle.Empty) }));
        Assert.Equal(Box, ChipRowLocator.FindAnchor(new[] { CheckBox("worktree", Box), Text("worktree", new Rectangle(1198, 1345, 0, 33)) }));
    }

    [Fact]
    public void FindAnchor_offscreen_box_is_ignored()
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            new ChipElement("worktree", ChipElementKind.CheckBox, Box, true),
            Text("worktree", Label),
        });

        Assert.Null(anchor);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1170, 1351, 0, 23)]
    [InlineData(1170, 1351, 23, 0)]
    public void FindAnchor_box_with_empty_bounds_is_ignored(int x, int y, int width, int height)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            CheckBox("worktree", new Rectangle(x, y, width, height)),
            Text("worktree", Label),
        });

        Assert.Null(anchor);
    }

    [Fact]
    public void FindAnchor_other_elements_never_join_the_box()
    {
        List<ChipElement> row = RowWithoutAddFolder().Where(e => e.Kind != ChipElementKind.Text || e.Name != "worktree").ToList();

        Assert.Equal(Box, ChipRowLocator.FindAnchor(row));
    }

    [Fact]
    public void FindAnchor_does_not_change_the_input()
    {
        List<ChipElement> row = NewSessionRow();
        ChipElement[] before = row.ToArray();

        ChipRowLocator.FindAnchor(row);

        Assert.Equal(before, row);
    }

    // --- FindAnchor: environment chip ---

    [Fact]
    public void FindAnchor_new_session_composer_is_the_environment_and_permissions_chips()
    {
        Assert.Equal(new Rectangle(1012, 1493, 299, 40), ChipRowLocator.FindAnchor(NewSessionComposer()));
    }

    [Fact]
    public void FindAnchor_new_session_composer_does_not_depend_on_order()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements.Reverse();

        Assert.Equal(EnvironmentRow, ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_running_session_with_the_environment_panel_is_null()
    {
        // A running session names its side-panel heading "Environment" (no colon) and has no
        // environment chip in the composer.
        List<ChipElement> elements = new()
        {
            Button("Environment", new Rectangle(1622, 185, 430, 44)),
            Button("Model: Opus 5.5", new Rectangle(1304, 1493, 108, 40)),
            Button("Effort: Extra", new Rectangle(1418, 1493, 74, 40)),
            Button("Usage: Weekly", new Rectangle(1500, 1493, 40, 40)),
        };

        Assert.Null(ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_environment_chip_alone_is_its_bounds()
    {
        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(WithEnvironmentChip()));
    }

    [Theory]
    [InlineData("environment: ai")]
    [InlineData("ENVIRONMENT: AI")]
    [InlineData("eNvIrOnMeNt: AI")]
    public void FindAnchor_environment_prefix_ignores_case(string name)
    {
        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(new[] { Button(name, EnvironmentChip) }));
    }

    [Fact]
    public void FindAnchor_environment_prefix_with_an_empty_environment_name_matches()
    {
        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(new[] { Button("Environment: ", EnvironmentChip) }));
    }

    [Theory]
    [InlineData("Environment:AI")]
    [InlineData("Environment:")]
    [InlineData("Environment")]
    [InlineData("Environment AI")]
    [InlineData(" Environment: AI")]
    [InlineData("Env: AI")]
    [InlineData("Choose environment")]
    [InlineData("")]
    public void FindAnchor_environment_name_must_start_with_the_full_prefix(string name)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { Button(name, EnvironmentChip) }));
    }

    [Theory]
    [InlineData(ChipElementKind.Text)]
    [InlineData(ChipElementKind.CheckBox)]
    [InlineData(ChipElementKind.Other)]
    public void FindAnchor_environment_name_on_a_non_button_is_ignored(ChipElementKind kind)
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { new ChipElement("Environment: AI", kind, EnvironmentChip, false) }));
    }

    [Fact]
    public void FindAnchor_offscreen_environment_chip_is_ignored()
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            new ChipElement("Environment: AI", ChipElementKind.Button, EnvironmentChip, true),
            Button("Permissions: Bypass permissions", PermissionsChip),
        });

        Assert.Null(anchor);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1012, 1493, 0, 40)]
    [InlineData(1012, 1493, 75, 0)]
    public void FindAnchor_environment_chip_with_empty_bounds_is_ignored(int x, int y, int width, int height)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            Button("Environment: AI", new Rectangle(x, y, width, height)),
            Button("Permissions: Bypass permissions", PermissionsChip),
        });

        Assert.Null(anchor);
    }

    [Fact]
    public void FindAnchor_several_environment_chips_gives_the_lowest_in_any_order()
    {
        Rectangle upper = new(1012, 400, 75, 40);
        Rectangle middle = new(1012, 900, 75, 40);
        ChipElement[] chips =
        {
            Button("Environment: A", upper),
            Button("Environment: B", EnvironmentChip),
            Button("Environment: C", middle),
        };

        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(chips));
        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(new[] { chips[2], chips[1], chips[0] }));
        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(new[] { chips[1], chips[0], chips[2] }));
    }

    [Fact]
    public void FindAnchor_offscreen_lower_environment_chip_does_not_win()
    {
        Rectangle hiddenLower = new(1012, 1900, 75, 40);

        Rectangle? anchor = ChipRowLocator.FindAnchor(new[]
        {
            Button("Environment: AI", EnvironmentChip),
            new ChipElement("Environment: AI", ChipElementKind.Button, hiddenLower, true),
        });

        Assert.Equal(EnvironmentChip, anchor);
    }

    [Fact]
    public void FindAnchor_does_not_change_the_input_in_the_newer_layout()
    {
        List<ChipElement> elements = NewSessionComposer();
        ChipElement[] before = elements.ToArray();

        ChipRowLocator.FindAnchor(elements);

        Assert.Equal(before, elements);
    }

    // --- FindAnchor: environment row join ---

    [Fact]
    public void FindAnchor_neighbour_one_chip_height_after_the_row_is_joined()
    {
        // Chip ends at 1087, height 40: a neighbour starting at 1127 is exactly 40 later.
        Rectangle neighbour = new(1127, 1493, 50, 40);

        Assert.Equal(new Rectangle(1012, 1493, 165, 40), ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Next", neighbour))));
    }

    [Fact]
    public void FindAnchor_neighbour_one_pixel_further_is_not_joined()
    {
        Rectangle neighbour = new(1128, 1493, 50, 40);

        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Next", neighbour))));
    }

    [Fact]
    public void FindAnchor_neighbour_touching_the_row_is_joined()
    {
        Rectangle neighbour = new(1087, 1493, 50, 40);

        Assert.Equal(new Rectangle(1012, 1493, 125, 40), ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Next", neighbour))));
    }

    [Fact]
    public void FindAnchor_chain_of_chips_each_within_the_limit_joins_all()
    {
        // Each starts 40 after the previous one ends; the last is 130 after the chip itself.
        Rectangle second = new(1127, 1493, 50, 40);
        Rectangle third = new(1217, 1493, 50, 40);

        Rectangle? anchor = ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Second", second), Button("Third", third)));

        Assert.Equal(new Rectangle(1012, 1493, 255, 40), anchor);
    }

    [Fact]
    public void FindAnchor_environment_join_does_not_depend_on_order()
    {
        ChipElement chip = Button("Environment: AI", EnvironmentChip);
        ChipElement second = Button("Second", new Rectangle(1127, 1493, 50, 40));
        ChipElement third = Button("Third", new Rectangle(1217, 1493, 50, 40));
        Rectangle expected = new(1012, 1493, 255, 40);

        Assert.Equal(expected, ChipRowLocator.FindAnchor(new[] { third, second, chip }));
        Assert.Equal(expected, ChipRowLocator.FindAnchor(new[] { second, chip, third }));
        Assert.Equal(expected, ChipRowLocator.FindAnchor(new[] { third, chip, second }));
    }

    [Theory]
    [InlineData(1533)]
    [InlineData(1453)]
    [InlineData(1600)]
    [InlineData(1400)]
    public void FindAnchor_neighbour_on_another_row_is_not_joined(int top)
    {
        // Chip centre 1513, height 40: a neighbour centred at 1553 (top 1533) is exactly 40 away.
        Rectangle neighbour = new(1092, top, 219, 40);

        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Next", neighbour))));
    }

    [Theory]
    [InlineData(1532)]
    [InlineData(1454)]
    public void FindAnchor_neighbour_centre_closer_than_the_chip_height_is_the_same_row(int top)
    {
        // 39 px away from the chip centre, both directions.
        Rectangle neighbour = new(1092, top, 219, 40);

        Assert.Equal(Rectangle.Union(EnvironmentChip, neighbour), ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Next", neighbour))));
    }

    [Fact]
    public void FindAnchor_button_left_of_the_chip_is_not_joined()
    {
        Rectangle leftButton = new(950, 1493, 50, 40);

        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Before", leftButton))));
    }

    [Theory]
    [InlineData(1080)]
    [InlineData(1012)]
    [InlineData(1050)]
    public void FindAnchor_button_starting_inside_the_chip_is_not_joined(int left)
    {
        Rectangle overlapping = new(left, 1493, 100, 40);

        Assert.Equal(EnvironmentChip, ChipRowLocator.FindAnchor(WithEnvironmentChip(Button("Overlapping", overlapping))));
    }

    [Fact]
    public void FindAnchor_button_starting_inside_the_joined_row_is_not_joined()
    {
        // Starts inside the permissions chip (1092..1311) once that one is joined.
        Rectangle overlapping = new(1300, 1493, 50, 40);

        Rectangle? anchor = ChipRowLocator.FindAnchor(WithEnvironmentChip(
            Button("Permissions: Bypass permissions", PermissionsChip),
            Button("Overlapping", overlapping)));

        Assert.Equal(EnvironmentRow, anchor);
    }

    [Fact]
    public void FindAnchor_offscreen_neighbour_is_not_joined()
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(WithEnvironmentChip(
            new ChipElement("Permissions: Bypass permissions", ChipElementKind.Button, PermissionsChip, true)));

        Assert.Equal(EnvironmentChip, anchor);
    }

    [Theory]
    [InlineData(1092, 1493, 0, 40)]
    [InlineData(1092, 1493, 219, 0)]
    public void FindAnchor_neighbour_with_empty_bounds_is_not_joined(int x, int y, int width, int height)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(WithEnvironmentChip(
            Button("Permissions: Bypass permissions", new Rectangle(x, y, width, height))));

        Assert.Equal(EnvironmentChip, anchor);
    }

    [Theory]
    [InlineData(ChipElementKind.Text)]
    [InlineData(ChipElementKind.CheckBox)]
    [InlineData(ChipElementKind.Other)]
    public void FindAnchor_non_button_neighbour_is_not_joined(ChipElementKind kind)
    {
        Rectangle? anchor = ChipRowLocator.FindAnchor(WithEnvironmentChip(
            new ChipElement("Permissions: Bypass permissions", kind, PermissionsChip, false)));

        Assert.Equal(EnvironmentChip, anchor);
    }

    // --- FindAnchor: precedence over the environment chip ---

    [Fact]
    public void FindAnchor_add_folder_wins_over_the_environment_row()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements.Add(Button("Add another folder", AddFolder));

        Assert.Equal(AddFolder, ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_worktree_box_wins_over_the_environment_row_in_any_order()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements.Add(CheckBox("worktree", Box));
        elements.Add(Text("worktree", Label));

        Assert.Equal(Rectangle.Union(Box, Label), ChipRowLocator.FindAnchor(elements));
        elements.Reverse();
        Assert.Equal(Rectangle.Union(Box, Label), ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_undrawn_add_folder_falls_back_to_the_environment_row()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements.Add(new ChipElement("Add another folder", ChipElementKind.Button, AddFolder, true));
        elements.Add(Button("Add another folder", Rectangle.Empty));

        Assert.Equal(EnvironmentRow, ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_undrawn_worktree_box_falls_back_to_the_environment_row()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements.Add(new ChipElement("worktree", ChipElementKind.CheckBox, Box, true));
        elements.Add(CheckBox("worktree", Rectangle.Empty));
        elements.Add(Text("worktree", Label));

        Assert.Equal(EnvironmentRow, ChipRowLocator.FindAnchor(elements));
    }

    // --- FindAnchor: the current layout (app build 19.28495.1) ---

    [Fact]
    public void FindAnchor_current_new_session_screen_is_the_add_button()
    {
        Assert.Equal(new Rectangle(992, 908, 47, 46), ChipRowLocator.FindAnchor(CurrentNewSession()));
    }

    [Fact]
    public void FindAnchor_current_new_session_screen_does_not_depend_on_order()
    {
        List<ChipElement> elements = CurrentNewSession();
        elements.Reverse();

        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_current_running_session_is_null()
    {
        // The footer's "Environment: Local" chip put the button into a running session before.
        List<ChipElement> elements = CurrentRunningSession();

        Assert.Null(ChipRowLocator.FindAnchor(elements));
        Assert.Null(ChipRowLocator.Report(elements, ChipRowLocator.FindAnchor(elements)));
    }

    [Fact]
    public void FindAnchor_current_running_session_with_every_older_anchor_is_still_null()
    {
        List<ChipElement> elements = CurrentRunningSession();
        elements.Add(Button("Add another folder", AddFolder));
        elements.Add(CheckBox("worktree", Box));
        elements.Add(Text("worktree", Label));
        elements.Add(Button("Runs on: Local", RunsOnChip));

        Assert.Null(ChipRowLocator.FindAnchor(elements));
        Assert.Null(ChipRowLocator.Report(elements, ChipRowLocator.FindAnchor(elements)));
    }

    [Theory]
    [InlineData("runs on: local")]
    [InlineData("RUNS ON: LOCAL")]
    [InlineData("Runs on: ")]
    public void FindAnchor_runs_on_prefix_ignores_case_and_the_environments_name(string name)
    {
        List<ChipElement> elements = CurrentNewSession();
        elements[7] = Button(name, RunsOnChip);

        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(elements));
    }

    [Theory]
    [InlineData("Runs on:Local")]
    [InlineData("Runs on")]
    [InlineData("Runs: Local")]
    [InlineData(" Runs on: Local")]
    public void FindAnchor_runs_on_name_must_start_with_the_full_prefix(string name)
    {
        List<ChipElement> elements = CurrentNewSession();
        elements[7] = Button(name, RunsOnChip);

        Assert.Null(ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_add_button_without_a_runs_on_chip_is_not_an_anchor()
    {
        Assert.Null(ChipRowLocator.FindAnchor(new[] { Button("Add", AddButton), Edit("Prompt", PromptBox) }));
    }

    [Fact]
    public void FindAnchor_older_anchors_win_over_the_add_button()
    {
        List<ChipElement> withAddFolder = CurrentNewSession();
        withAddFolder.Add(Button("Add another folder", AddFolder));
        List<ChipElement> withBox = CurrentNewSession();
        withBox.Add(CheckBox("worktree", Box));
        withBox.Add(Text("worktree", Label));

        Assert.Equal(AddFolder, ChipRowLocator.FindAnchor(withAddFolder));
        Assert.Equal(Rectangle.Union(Box, Label), ChipRowLocator.FindAnchor(withBox));
    }

    [Fact]
    public void FindAnchor_runs_on_chip_wins_over_the_environment_chip()
    {
        List<ChipElement> elements = CurrentNewSession();
        elements.Add(Button("Environment: AI", EnvironmentChip));

        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(elements));
    }

    // --- FindAnchor: the "Add" button over the "Runs on" chip ---

    public static TheoryData<ChipElement?> UnusableAddButtons => new()
    {
        null, // none
        new ChipElement("Add", ChipElementKind.Button, AddButton, true), // off screen
        Button("Add", new Rectangle(992, 908, 0, 46)), // empty bounds
        Text("Add", AddButton), // not a button
        Edit("Add", AddButton),
        CheckBox("Add", AddButton),
        Other("Add", AddButton),
        Button("Add files", AddButton), // another name
        Button("Add", new Rectangle(992, 1040, 47, 46)), // below the chip
        Button("Add", new Rectangle(992, 935, 47, 46)), // ends one pixel below the chip's top
        Button("Add", new Rectangle(992, 841, 47, 46)), // starts 139 px above the chip, over three chip heights
        Button("Add", new Rectangle(1245, 908, 47, 46)), // starts right of the chip's left edge
    };

    [Theory]
    [MemberData(nameof(UnusableAddButtons))]
    public void FindAnchor_runs_on_chip_without_a_usable_add_button_is_the_chip_and_its_row(ChipElement? add)
    {
        // The model chip starts 123 px after the chip ends, more than a chip height: not joined.
        Assert.Equal(RunsOnChip, ChipRowLocator.FindAnchor(CurrentNewSessionWithAdd(add)));
    }

    [Fact]
    public void FindAnchor_runs_on_chip_without_an_add_button_joins_its_row_neighbours()
    {
        // Chip ends at 1401, height 46: a neighbour starting at 1447 is exactly 46 later; the
        // model chip starts 57 after the neighbour ends and stays out.
        Rectangle neighbour = new(1447, 980, 20, 46);
        List<ChipElement> elements = CurrentNewSessionWithAdd(null);
        elements.Add(Button("Permissions: Ask", neighbour));

        Assert.Equal(new Rectangle(1244, 980, 223, 46), ChipRowLocator.FindAnchor(elements));
    }

    [Theory]
    [InlineData(992, 842)] // starts exactly three chip heights (138 px) above the chip
    [InlineData(992, 934)] // ends exactly at the chip's top
    [InlineData(1244, 908)] // starts at the chip's left edge
    public void FindAnchor_add_button_at_the_limits_is_the_anchor(int x, int y)
    {
        Rectangle add = new(x, y, 47, 46);

        Assert.Equal(add, ChipRowLocator.FindAnchor(CurrentNewSessionWithAdd(Button("Add", add))));
    }

    [Fact]
    public void FindAnchor_lowest_usable_add_button_wins_in_any_order()
    {
        Rectangle upper = new(992, 860, 47, 46);
        Rectangle tooLow = new(992, 1100, 47, 46);
        List<ChipElement> elements = CurrentNewSessionWithAdd(Button("Add", upper));
        elements.Add(Button("Add", AddButton));
        elements.Add(Button("Add", tooLow));

        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(elements));
        elements.Reverse();
        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(elements));
    }

    [Fact]
    public void FindAnchor_add_name_ignores_case_and_must_match_exactly()
    {
        Assert.Equal(AddButton, ChipRowLocator.FindAnchor(CurrentNewSessionWithAdd(Button("ADD", AddButton))));
        Assert.Equal(RunsOnChip, ChipRowLocator.FindAnchor(CurrentNewSessionWithAdd(Button("Add ", AddButton))));
    }

    // --- ButtonBounds ---

    [Fact]
    public void ButtonBounds_for_the_real_anchor()
    {
        Assert.Equal(new Rectangle(1376, 1340, 145, 45), ChipRowLocator.ButtonBounds(AddFolder, 100));
    }

    [Fact]
    public void ButtonBounds_for_the_environment_row()
    {
        Assert.Equal(new Rectangle(1321, 1493, 140, 40), ChipRowLocator.ButtonBounds(EnvironmentRow, 100));
    }

    [Fact]
    public void ButtonBounds_for_the_add_button()
    {
        // Add ends at 1039, height 46: an 11 px gap.
        Assert.Equal(new Rectangle(1050, 908, 146, 46), ChipRowLocator.ButtonBounds(AddButton, 100));
    }

    [Theory]
    [InlineData(0, 0, 10, 40, 50, 20, 0, 90, 40)]
    [InlineData(100, 200, 30, 20, 0, 135, 200, 20, 20)]
    [InlineData(-50, -10, 20, 8, 7, -28, -10, 15, 8)]
    [InlineData(1170, 1345, 122, 33, 80, 1300, 1345, 113, 33)]
    public void ButtonBounds_follows_the_gap_top_height_and_padding(
        int x, int y, int width, int height, int textWidth,
        int expectedX, int expectedY, int expectedWidth, int expectedHeight)
    {
        Rectangle anchor = new(x, y, width, height);

        Assert.Equal(new Rectangle(expectedX, expectedY, expectedWidth, expectedHeight), ChipRowLocator.ButtonBounds(anchor, textWidth));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(2000)]
    public void ButtonBounds_matches_the_formula(int textWidth)
    {
        Rectangle bounds = ChipRowLocator.ButtonBounds(AddFolder, textWidth);

        Assert.Equal(AddFolder.Right + (AddFolder.Height / 4), bounds.X);
        Assert.Equal(AddFolder.Top, bounds.Y);
        Assert.Equal(textWidth + AddFolder.Height, bounds.Width);
        Assert.Equal(AddFolder.Height, bounds.Height);
    }

    [Fact]
    public void ButtonBounds_zero_text_width_is_the_padding_only()
    {
        Assert.Equal(new Rectangle(1376, 1340, 45, 45), ChipRowLocator.ButtonBounds(AddFolder, 0));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-100)]
    [InlineData(int.MinValue)]
    public void ButtonBounds_negative_text_width_throws_ArgumentOutOfRangeException(int textWidth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChipRowLocator.ButtonBounds(AddFolder, textWidth));
    }

    // --- Collides ---

    [Fact]
    public void Collides_null_throws_ArgumentNullException()
    {
        ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => ChipRowLocator.Collides(NewButton, EnvironmentRow, null!));

        Assert.Equal("elements", ex.ParamName);
    }

    [Fact]
    public void Collides_empty_list_is_false()
    {
        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, Array.Empty<ChipElement>()));
    }

    [Fact]
    public void Collides_new_session_composer_is_false()
    {
        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, NewSessionComposer()));
    }

    [Fact]
    public void Collides_placement_found_in_the_new_session_composer_is_free()
    {
        List<ChipElement> elements = NewSessionComposer();
        Rectangle anchor = ChipRowLocator.FindAnchor(elements)!.Value;

        Assert.False(ChipRowLocator.Collides(ChipRowLocator.ButtonBounds(anchor, 100), anchor, elements));
    }

    [Fact]
    public void Collides_narrow_window_with_the_model_chip_under_the_button_is_true()
    {
        List<ChipElement> elements = NewSessionComposer(new Rectangle(1400, 1493, 103, 40));

        Assert.True(ChipRowLocator.Collides(NewButton, EnvironmentRow, elements));
    }

    [Fact]
    public void Collides_button_touching_the_right_edge_is_false()
    {
        // NewButton ends at 1461.
        Rectangle touching = new(1461, 1493, 50, 40);

        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { Button("Model: Fable 5.1", touching) }));
    }

    [Fact]
    public void Collides_button_one_pixel_inside_the_right_edge_is_true()
    {
        Rectangle overlapping = new(1460, 1493, 50, 40);

        Assert.True(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { Button("Model: Fable 5.1", overlapping) }));
    }

    [Fact]
    public void Collides_container_overlapping_the_anchor_too_is_false()
    {
        // A button around the whole bottom row covers the anchor as well.
        Rectangle container = new(996, 1486, 1256, 44);

        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { Button("Composer", container) }));
    }

    [Fact]
    public void Collides_anchor_chips_are_never_in_the_way()
    {
        // Bounds that reach back over the permissions chip.
        Rectangle overPermissions = new(1300, 1493, 140, 40);
        ChipElement[] elements =
        {
            Button("Environment: AI", EnvironmentChip),
            Button("Permissions: Bypass permissions", PermissionsChip),
        };

        Assert.False(ChipRowLocator.Collides(overPermissions, EnvironmentRow, elements));
    }

    [Fact]
    public void Collides_offscreen_button_is_false()
    {
        ChipElement hidden = new("Model: Fable 5.1", ChipElementKind.Button, new Rectangle(1400, 1493, 103, 40), true);

        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { hidden }));
    }

    [Theory]
    [InlineData(1330, 1493, 0, 40)]
    [InlineData(1330, 1500, 50, 0)]
    public void Collides_button_with_empty_bounds_is_false(int x, int y, int width, int height)
    {
        Rectangle empty = new(x, y, width, height);

        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { Button("Model: Fable 5.1", empty) }));
    }

    [Theory]
    [InlineData(ChipElementKind.Text)]
    [InlineData(ChipElementKind.CheckBox)]
    [InlineData(ChipElementKind.Other)]
    public void Collides_non_button_is_false(ChipElementKind kind)
    {
        ChipElement element = new("Model: Fable 5.1", kind, new Rectangle(1400, 1493, 103, 40), false);

        Assert.False(ChipRowLocator.Collides(NewButton, EnvironmentRow, new[] { element }));
    }

    [Fact]
    public void Collides_placement_found_in_the_current_new_session_screen_is_free()
    {
        List<ChipElement> elements = CurrentNewSession();
        Rectangle anchor = ChipRowLocator.FindAnchor(elements)!.Value;

        Assert.Equal(AddButton, anchor);
        Assert.False(ChipRowLocator.Collides(ChipRowLocator.ButtonBounds(anchor, 100), anchor, elements));
    }

    [Fact]
    public void Collides_one_line_prompt_box_on_the_buttons_row_is_true()
    {
        // The "Add" button of a one-line prompt box, its text on the same row right after it.
        Rectangle add = new(639, 1423, 47, 47);
        Rectangle bounds = ChipRowLocator.ButtonBounds(add, 100);

        Assert.True(ChipRowLocator.Collides(bounds, add, new[] { Button("Add", add), Edit("Prompt", new Rectangle(698, 1429, 1172, 35)) }));
    }

    [Fact]
    public void Collides_prompt_box_only_above_the_buttons_row_is_false()
    {
        // The prompt box ends at 900, the button starts at 908.
        Rectangle bounds = ChipRowLocator.ButtonBounds(AddButton, 100);

        Assert.False(ChipRowLocator.Collides(bounds, AddButton, new[] { Button("Add", AddButton), Edit("Prompt", PromptBox) }));
    }

    [Fact]
    public void Collides_offscreen_edit_is_false()
    {
        Rectangle add = new(639, 1423, 47, 47);
        ChipElement hidden = new("Prompt", ChipElementKind.Edit, new Rectangle(698, 1429, 1172, 35), true);

        Assert.False(ChipRowLocator.Collides(ChipRowLocator.ButtonBounds(add, 100), add, new[] { hidden }));
    }

    // --- AppVersion and Report: the diagnostics ---

    private const string SessionUrl = "https://claude.ai/epitaxy/local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";
    private const string ShellUrl = "file:///C:/Program%20Files/WindowsApps/Claude_2.37337.1.0_x64__pzs8sxrjxfjjc/app/resources/app.asar/.vite/renderer/main_window/index.html";
    private const string CurrentShellUrl = "file:///C:/Program%20Files/WindowsApps/Claude_19.28495.1.0_x64__pzs8sxrjxfjjc/app/resources/app.asar/.vite/renderer/main_window/index.html";

    private static ChipElement Document(string name, string url) => new(name, ChipElementKind.Document, new Rectangle(0, 0, 2561, 1548), false, url);

    // The newer layout's new-session screen with the environment chip renamed by an app update:
    // no anchor, the composer there, the page documents as the probe reports them.
    private static List<ChipElement> RenamedComposer()
    {
        List<ChipElement> elements = NewSessionComposer();
        elements[3] = Button("Env: AI", EnvironmentChip);
        elements.Add(Document(string.Empty, ShellUrl));
        elements.Add(Document("Claude Code", "https://claude.ai/epitaxy/new"));
        return elements;
    }

    [Fact]
    public void AppVersion_is_read_from_the_shell_documents_file_URL()
    {
        Assert.Equal("2.37337.1.0", ChipRowLocator.AppVersion(RenamedComposer()));
        Assert.Null(ChipRowLocator.AppVersion(NewSessionComposer()));
        Assert.Null(ChipRowLocator.AppVersion(new[] { Document(string.Empty, "file:///C:/Users/x/AppData/Local/Programs/claude/resources/app.asar/index.html") }));
    }

    [Fact]
    public void Report_on_a_composer_without_an_anchor_lists_the_documents_and_the_model_chips_row()
    {
        List<ChipElement> elements = RenamedComposer();

        string? report = ChipRowLocator.Report(elements, ChipRowLocator.FindAnchor(elements));

        Assert.Equal(
            "app 2.37337.1.0: a composer but no chip-row anchor; documents: [name 0 chars, url file:///C:/Program%20Files/WindowsApps/Claude_2.37337.1.0_x64__pzs8sxrjxfjjc/app/resources/app.asar/.vite/renderer/main_…] [name 11 chars, url https://claude.ai/epitaxy/new]; buttons on the model chip's row: "
            + "'Env: AI' 1012,1493 75x40 | 'Permissions: Bypass permissions' 1092,1493 219x40 | 'Model: Fable 5.1' 2005,1493 103x40 | 'Effort: Extra' 2114,1493 74x40 | 'Usage: Weekly' 2196,1493 40x40",
            report);
    }

    [Fact]
    public void Report_lists_the_model_chips_row_and_not_the_sidebars_lower_row()
    {
        // The current layout with the "Runs on" chip renamed by an app update: the composer stands
        // in the middle of the page, the sidebar's user menu is the window's lowest row.
        List<ChipElement> elements = CurrentNewSession();
        elements[7] = Button("Location: Local", RunsOnChip);

        string? report = ChipRowLocator.Report(elements, ChipRowLocator.FindAnchor(elements));

        Assert.NotNull(report);
        Assert.StartsWith("app 19.28495.1.0: a composer but no chip-row anchor; documents: ", report);
        Assert.EndsWith(
            "; buttons on the model chip's row: 'Folder: Sample' 991,980 248x46 | 'Location: Local' 1244,980 157x46 | 'Model: Fable 5.2 Extra' 1524,980 233x46 | 'Switch to Auto' 1998,986 33x34",
            report);
        Assert.DoesNotContain("User menu", report);
    }

    [Fact]
    public void Report_cuts_names_to_forty_characters_and_session_ids_to_eight_hex_digits()
    {
        List<ChipElement> elements = RenamedComposer();
        elements[7] = Button("Usage: 57% of session limit, Resets in 2 hr 22 min", new Rectangle(2196, 1493, 40, 40));
        elements[elements.Count - 1] = Document("Claude Code", "https://claude.ai/epitaxy/new?from=local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b");

        string? report = ChipRowLocator.Report(elements, null);

        Assert.NotNull(report);
        Assert.Contains("'Usage: 57% of session limit, Resets in 2…' 2196,1493 40x40", report);
        Assert.Contains("url https://claude.ai/epitaxy/new?from=local_8804b5b6…]", report);
    }

    [Fact]
    public void Report_is_null_with_an_anchor_a_shown_session_no_composer_or_Claude_not_in_front()
    {
        List<ChipElement> composer = NewSessionComposer();
        List<ChipElement> session = RenamedComposer();
        session[session.Count - 1] = Document("Some title - Claude Code", SessionUrl);
        var settings = new List<ChipElement> { Document(string.Empty, ShellUrl), Document("Settings - Claude", "https://claude.ai/settings"), Button("Save", new Rectangle(100, 100, 80, 40)) };
        List<ChipElement> undrawnModelChip = RenamedComposer();
        undrawnModelChip[5] = new ChipElement("Model: Fable 5.1", ChipElementKind.Button, new Rectangle(2005, 1493, 103, 40), true);

        Assert.Null(ChipRowLocator.Report(composer, ChipRowLocator.FindAnchor(composer)));
        Assert.Null(ChipRowLocator.Report(session, null));
        Assert.Null(ChipRowLocator.Report(settings, null));
        Assert.Null(ChipRowLocator.Report(undrawnModelChip, null));
        Assert.Null(ChipRowLocator.Report(Array.Empty<ChipElement>(), null));
    }

    [Fact]
    public void Report_and_AppVersion_null_throw_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ChipRowLocator.Report(null!, null));
        Assert.Throws<ArgumentNullException>(() => ChipRowLocator.AppVersion(null!));
    }
}

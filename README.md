# Claude Code Plus

An **"All projects"** button, a **context-usage line** and a **subagents window** for the Claude
desktop app on Windows.

The Code tab's new-session folder menu lists only the **8 most recent** folders. That limit is
built into the app, with no setting to change it. Claude Code Plus adds a small button to the
new-session screen, next to the prompt box's "+" button. A click opens a searchable list of
**every** project folder you have used with Claude, most recent first. Pick one (Enter or
double-click) and it opens as a new Code session in that folder, through the app's own
`claude://code/new?folder=` link.

![The "All projects" button after the new-session chips "This computer" and "ClaudeCodePlus"](docs/all-projects-button.png)

![The project list it opens: "Claude Code Plus — 63 projects", most recent first, with each project's last use, path and source](docs/project-list.png)

- **Read-only.** It reads Claude's local session data (the desktop session store and
  `~\.claude\projects`), and Codex's for the subagents window, and never writes to either. It never
  changes, patches or injects into the app; the one thing it sets there is the width of the app's
  window, and only while the subagents window is docked to it.
- **Quick list.** A session record is read only as far as its folder and time, and what it
  yielded stays in memory while the button runs: a press reads again only the records whose
  size or write time changed. One scan runs when the button starts, so the first press is quick
  too. Nothing is written to disk for this.
- **How the button finds its place.** Windows UI Automation reads the foreground Claude window.
  The new-session screen is the one with a "Runs on: …" chip under the prompt box; the button
  sits inside the box, after its "Add" ("+") button, where there is room whatever the folder and
  the branch are called. In the two older layouts it sits after the composer's environment and
  permissions chips ("Environment: …", "Permissions: …"), or after the chip named "Add another
  folder". A running session, told by the page's URL, never gets the button. It hides rather
  than cover one of the app's buttons or the prompt's text, and never takes the focus.
- **Exit.** Right-click the button and choose "Exit" to remove it until the next sign-in.

## The context line
![The context line in a session's prompt footer: "46%  457K / 1M", the gradient line with its knob, then the model chip](docs/context-line.png)

A running session's prompt footer (the row under the prompt box: folder, environment and branch,
then "Fable 5.2 Extra  Bypass permissions …") gets a thin gradient line in its free room, from
the branch chip to the model chip: the used part of the context window, sky blue at the window's
start through green, lime, gold and orange to red at its end (so the color at the line's tip
reads the level), the rest of the window as the same gradient faintly, a white knob at the tip, a faint tick where
auto-compaction runs, and the percentage and the counts ("37%  370K / 1M") before it. It takes
no height of its own. The room depends on the folder's and the branch's names: with less of it
the line gets shorter, then only the figures show, and with a long branch name nothing does. On
the older builds without the environment chip the line ends five chip heights before the model
chip, where the app draws its level marks while it listens to dictation. The schemes and track
variants are `BarStyle` presets; the one drawn is `BarStyle.Default`.

Two parts make it:

- **The mod** (`mods/context-bar`, a Claude Code plugin) runs inside each session and writes
  the engine's own context figures, after every model response, to
  `~\.claude\context-bar\<session>.json`: the file is named by the desktop app's id of the
  session (`local_<uuid>`, from `CLAUDE_CODE_HOST_SESSION_ID`; the engine's own session id in a
  session the desktop did not start), and carries both ids. `/clear`, `/resume` and `/branch`
  move the engine to a new session id; the mod follows (the file keeps its name) and reads its
  saved placement and visibility again, which those commands reset. It draws nothing in the
  app unless asked (`/ctxbar footer` or `/ctxbar top` draw a fallback there; `/ctxbar overlay`
  is the default; `/ctxbar off` hides the line, in the app and in the overlay; `/ctxbar` prints
  the figures, the session's ids and the file it writes).
- **The overlay** (`src/Feature.ContextBar`, part of `ClaudeCodePlus.exe --button`) finds the
  footer's row and its chips through UI Automation (the row is the model chip's parent group, so
  a sidebar button or a transcript button that only sits at the same height does not move the
  line), tells which session the app shows from the page's URL
  (the session page's UI Automation document has the value
  `https://claude.ai/epitaxy/local_<uuid>`: the same id the mod names its file by), reads that
  session's figures file and draws the line in a click-through, always-on-top layered window.
  No page title, no session store, and never another session's figures. Read-only towards the
  app, like the button.

What the line shows for the session in front:

- **Nothing** while that session has no figures file: it is starting (the mod publishes after
  its first reading), the mod does not run in it (see below), or the page is not a local
  session's.
- **"— — / 1M"** once the mod has published and the session has no reading yet: a fresh
  session before its first response, or one just compacted.
- **The figures** after that.

Install the mod once for every session, from a terminal (not from a Claude Code session inside
the desktop app, where `/plugin` is not available):

```
claude plugin marketplace add C:\Projects\ClaudeCodePlus
claude plugin install context-bar@claude-code-plus
```

A session that has the mod loaded publishes its figures; one without it shows no line.

**Line missing in a session.** Type `/ctxbar` in that session. "Unknown command" means the mod
is not loaded there: the session started before the mod was installed or enabled (a running
session keeps the plugin set it loaded at start; on app build 2.37337.1 the desktop reloaded
the plugins of its idle sessions by itself when the mod was updated, 2026-10-15, but not of the
busy ones). Type `/reload-plugins` in the session's own prompt box, which loads it without a
restart (refused when typed over Remote Control), or start a new session. When `/ctxbar` answers, its second line names the file the mod writes; the
overlay reads `~\.claude\context-bar\<local_ id>.json` for the session in front and notes a
missing one in the diagnostics file.

**Diagnostics.** When a Claude window is in front and the button or the line cannot find its
place (a composer without the chip-row anchor, a session without a footer slot, a footer
without a session URL on the page, a shown session without a figures file), one line per
change, once the state has held for about five seconds, goes to
`%LOCALAPPDATA%\ClaudeCodePlus\diagnostics.log`: the app version, the page documents' URLs
(session ids cut short) and the names and bounds of the buttons on the row in question.
`tools\Capture-Documents.cmd`, started with `explorer.exe`, is a read-only 25-second capture of
the same page documents and of the newest session record, for a bug report (it prints no
titles, and ids cut short).

## The subagents window
A small always-on-top window that lists the subagents of **every** session in one column,
running and finished, with their full titles, and the runs of Codex among them. The app's own
Background tasks pane shows one session at a time and cuts long names.

```
Subagents: 3 running, 4 finished
--------------------------------------------------
Review of the delegate skill for Neon
  ● Recheck install script
    GPT-6.3 Astra · max · 28m 45s · 265K tokens
    Command completed: powershell.exe
  ● Code review of the launcher and the transport layer      [Stop]
    Opus 5.6 · high · 4m 12s · 84K tokens · about $0.42
    Reading launcher.ts
  ● Test suite run                                           [Stop]
    Opus 5.6 · medium · 1m 05s · 31K tokens
  ▸ 3 finished (1 failed)
NVIDIA App and SSD wear
  ▾ 1 finished
  ✓ Driver history check
    finished 31 Dec 14:32 · Opus 5.6 · high · 6m 40s · 120K tokens · about $0.61
    The fault is fixed in 621.47
```

Two parts make it, as for the context line:

- **The mod** (`mods/subagents-feed`, a Claude Code plugin) runs inside each session and draws
  nothing. Every two seconds it reads the engine's own list of the session's agents, keeps what
  it saw (the engine forgets a finished agent after a while) and writes it to
  `~\.claude\subagents-feed\<session>.json`, named like the context-bar file by the desktop
  app's id of the session (`local_<uuid>`), so `/clear`, `/resume` and `/branch` keep the list.
  A workflow script's agents are in no list; the mod follows them by their events. It writes at
  once when an agent appears or ends, at most every five seconds for moving figures, and at
  least every fifteen seconds while an agent runs. A session that never ran a subagent writes
  no file. `/subagents-feed` prints the counts and the file.
- **The window** (`src/Feature.Subagents`, part of `ClaudeCodePlus.exe --button`) reads those
  files every second and draws them: sessions with a running agent first; under each session
  the running agents, then one line for the finished ones, which opens to show them, the latest
  on top. An agent takes two or three lines: the title, wrapped and never cut; then model,
  effort, time, tokens and the engine's cost estimate (list prices, not a bill), after the date
  and time of its end once it ended; then what it is doing, or the first line of its answer. The
  session's name is its title in the app, read from the desktop session store.

**Runs of Codex.** A task handed to Codex with the Codex plugin (`/codex:delegate`) is a plain shell
command to the engine, so the mod does not see it. The window reads the files such a run leaves
(`src/Feature.CodexRuns`) and shows it under the session that started it, also when that session
never ran a subagent. Nothing has to be installed for it. In a project where Codex did nothing for a
day, a new run may show up to five seconds late. All of it is read-only:

- The plugin's own records, `~\.claude\plugins\data\codex-openai-codex\state\<project>\state.json`,
  tell which runs there are, in which session, and how they ended; each run's log tells what it did
  last. A record says "running" for ever when its process was killed, so the process is looked at
  too: without it the run is shown as stopped at its last sign of life. Where the plugin's
  session-end hook is on, it removes the records of a closed session, and its runs leave the window.
- Title, model and effort are in no record of the plugin. They come from a log of launches,
  `~\.claude\logs\codex-companion-audit.jsonl`, one JSON line per launch with its time, folder and
  command line, which a wrapper around the plugin's script has to write (the plugin does not). The
  title is the name of the prompt file. A run without such a line is called "Codex Task", with
  "Codex" in the model's place.
- The tokens are those of its latest request, from Codex's own file of the conversation under
  `~\.codex\sessions`. Codex packs these files after a week or so; a packed one is not read, and
  then the row has no tokens.

What the window does:

- **A click on a session's name** opens that session in the app, through the app's own link
  `claude://claude.ai/epitaxy/local_<uuid>`.
- **Finished agents are folded** behind a line with a triangle and their count, "▸ 3 finished".
  A click anywhere on the line opens it, another folds it again. An agent that finishes goes
  there by itself. With a failed agent among them the line is red and says so: "3 finished
  (1 failed)", three in all. What you opened stays open until you fold it or the program starts
  anew.
- **The end** of a finished agent is told with its date and time, today's too: "finished 31 Dec
  14:32", or "failed …", "stopped …". It is this computer's local time, on the 24-hour or
  12-hour clock set in Windows.
- **Stop**, pressed twice ("Stop", then "Sure?"), leaves an empty file
  `~\.claude\subagents-feed\stop\<session>\<agent id>`; the session's mod finds it within two
  seconds, stops that agent through the engine's TaskStop and removes the file. A workflow's
  agents and the runs of Codex have no Stop.
- **Amber** marks an agent that wants a look: it waits (for a permission or an answer), its
  figures have not moved for three minutes ("quiet 4m 12s"; ten minutes for a run of Codex, which
  often thinks for longer than three without a word), or its session's file has not been
  written for a minute while it ran ("session not responding": the session is gone or hangs).
- **The title bar** is the summary ("Subagents: 2 running, 5 finished"); a double-click on it
  collapses the window to that line and expands it again. Drag it to move the window, drag an
  edge to resize it.
- **Right-click** for "Clear finished" (hides the agents that have ended by then; the mod's
  files stay as they are), "Collapse" and "Hide until the next subagent starts" (the close
  button does this one too), for the window's mode: "Float", "Dock right", "Dock left",
  "Dock to Claude", "Dock to Claude, left side", and for "Font size": "Small" (the system's own
  size), "Medium", "Large", "Extra large". The mode and the size in force are marked.
- A finished agent is shown for 24 hours. With nothing to show the window hides itself. Its
  place, size, state, mode and font size are kept in
  `%LOCALAPPDATA%\ClaudeCodePlus\subagents-window.json`.

**As a sidebar.** "Dock right" or "Dock left" makes the window a strip at that edge of the
monitor it is on, from the top of the screen to the taskbar. The strip's space is its own, as the
taskbar's is: other windows maximize beside it, not under it. Everything above works the same in
it. What differs:

- **The top line** is the summary, in place of the title bar.
- **The width** is changed by dragging the strip's inner edge, from 220 pixels (at 100% scale) to
  half the monitor. The other windows make room when the edge is let go. The first strip is as
  wide as the window was; after that the strip's own width is kept.
- **It stays.** Other windows never jump because agents come and go: with nothing to show the
  strip says "No subagents" and keeps its place. So the menu has no "Collapse" and no "Hide"
  while docked, there is no close button, and Alt+F4 does nothing. "Float" is the way out: it
  brings the window back to the place and size it had, and it hides again when it is empty.
- **A full-screen program** on the same monitor covers the strip until it closes.
- **The space comes back** at once on "Float" and on the button's "Exit". When the process is
  killed (the installer does that) or crashes, Windows gives it back by itself, in under a second
  in every try on build 26300, 2026-12-31. The strip follows a change of the taskbar, the
  resolution or the scale, and takes its place again when Explorer restarts. With its monitor
  gone it moves to the nearest one left.

**Docked to Claude.** "Dock to Claude" puts the same strip at the right side of the Claude app's
main window, "Dock to Claude, left side" at its left. It looks like a part of the app and moves
with it: when Claude's window is moved, resized, maximized, minimized or restored, the strip goes
along. No space of the screen is reserved, and a program that covers Claude covers the strip too.
What differs from the strip at the screen's edge:

- **Room.** With room beside Claude's window nothing changes there. Without it Claude's window
  gives up the width that is missing, a maximized one too (it stays maximized). Nothing of Claude
  is ever hidden under the strip. While you drag Claude's window its size is left alone; it is
  fitted when you let go.
- **The width comes back** on "Float", on another mode and on the button's "Exit", exactly as it
  was, also when Claude is maximized or minimized at that moment. A window you moved meanwhile
  gets its width back at the new place; one you resized yourself keeps your size. When the
  button's process is killed, Claude's window stays narrow until the button runs again: the width
  is kept in the settings file, and "Float" then gives it back.
- **Edges.** The strip's outer edge changes its width. The grey seam between the two has two
  parts: next to Claude it resizes Claude's window, next to the strip it changes the strip's
  width. With Claude maximized the whole seam belongs to the strip.
- **Which window.** The app's main window, told by its title ("Claude" or "<session> — Claude"),
  not a session opened in a window of its own. Of several main windows it is the one used last
  when the strip was docked, and it stays with that one.
- **Without Claude** there is no strip: it is hidden while Claude's window is minimized, closed,
  full-screen or on another virtual desktop, and comes back by itself, after a restart of the app
  within a second or so. The menu is on the strip, so bring Claude's window back first to change
  the mode.
- **The limits.** Claude's window is not made narrower than 640 pixels (at 100% scale). With less
  room than that, or with Claude's window partly outside the screen, the strip leaves the screen
  with it.

Docked either way, the strip is a window of its own (at the screen's edge a Windows "app bar"),
not a pane inside the Claude app: a pane there belongs to one session and closes when another is
opened. Nothing is loaded into the app, and none of its files are changed; of its window only the
place and size are read, and the width is set.

Install the mod like the other one, from a terminal:

```
claude plugin marketplace update claude-code-plus
claude plugin install subagents-feed@claude-code-plus
```

A session that started before the install publishes nothing until `/reload-plugins` is typed in
its own prompt box; `/subagents-feed` answering there means the mod is loaded.

## Requirements
Windows 10/11, the Claude desktop app, and any .NET SDK from 8 up to build: `global.json`
accepts 8.0.100 or newer and takes the newest SDK installed, and the language is pinned to C# 12
so every SDK compiles the same code. The published app runs on the .NET Desktop Runtime 8 or any
newer one: it targets .NET 8 and rolls forward to 9 or 10 when 8 is absent (`RollForward` in
`src\Directory.Build.props`).

## Build and test
```
dotnet build ClaudeCodePlus.slnx
dotnet test ClaudeCodePlus.slnx
```

`ClaudeCodePlus.sln` is the same solution in the classic format, for an SDK older than 9.0.200
(which cannot read `.slnx`): `dotnet build ClaudeCodePlus.sln`. Name the file in every `dotnet`
command, since both sit in the root. The installer publishes the project file directly and works
with either SDK.

The mods' tests run against the engine itself:

```
claude plugin validate mods\context-bar
claude plugin test mods\context-bar
claude plugin validate mods\subagents-feed
claude plugin test mods\subagents-feed
```

## Install
Start the installer from Run (Win+R) or File Explorer:

```
explorer.exe "<repo>\tools\Install-Button.cmd"
```

It publishes into `publish\`, creates the Startup shortcut "Claude Code Plus button"
(`ClaudeCodePlus.exe --button`) and starts the button. The result is written to
`tools\_install.log`. Check it with `tools\Verify-Button.cmd`, which writes `tools\_verify.log`.
Rerun the installer after every change: it stops the running button, moves the previous
`publish\` folder to the Recycle Bin, publishes afresh and starts the button again. The fresh
folder matters: a publish over an older one can keep stale package DLLs (seen when the target
moved from .NET 10 to .NET 8, when the button then crashed at start), so a publish done by hand
should go into an empty folder too.

Don't run the installer from a Claude Code terminal inside the desktop app. The packaged app
redirects `%APPDATA%` writes into a private store, so the shortcut would not really be created.

`ClaudeCodePlus.exe` without `--button` opens the project list directly.

## Layout
| Project | Role |
|---|---|
| `src/Feature.ChipButton` | the button: placement by UI Automation, the always-on-top window, its diagnostics |
| `src/Feature.ContextBar` | the context line: footer placement and the shown session's id by UI Automation, the figures file, the layered window, its diagnostics |
| `mods/context-bar` | the Claude Code mod that publishes each session's context figures |
| `src/Feature.CodexRuns` | the runs of Codex started from Claude Code, read from the Codex plugin's records, the launch log and Codex's own files |
| `src/Feature.Subagents` | the subagents window: the feed files, the Codex runs among them, the sessions' titles, the column and its always-on-top window, floating or docked to a screen edge or to Claude's window, the stop requests |
| `mods/subagents-feed` | the Claude Code mod that publishes each session's subagents and serves the stop requests |
| `src/Feature.Picker` | the list window: search, Up/Down, Enter / double-click opens |
| `src/Feature.Catalog` | reads the project folders from Claude's local data, merged and ranked |
| `src/Feature.DeepLink` | builds the `claude://code/new?folder=` link and opens it |
| `src/Core.Infrastructure` | composition (DI) and the two run modes |
| `src/App.Host` | the exe (`ClaudeCodePlus.exe`) |
| `tests/*` | xUnit suites per module, cross-module flows, dependency rules |
| `tools/` | the installer, its check, and the read-only page-document capture |
| `docs/` | the README's screenshots |

## Caveat
The button depends on the app's accessible names: "Runs on: …" and "Add" (checked on Claude
desktop 19.28495.1, 2026-12-17) and, for the older layouts, "Environment: …" (2.37337.1,
2026-10-14), "Add another folder" and "worktree" (2.26454.2). The app's page is not tied to its
installed version: between 2026-12-14 and 2026-12-16 the footer's chips changed while the version
stayed 19.9903.1. If an app update renames them, the button stops appearing until
`ChipRowLocator`'s constants are updated; the diagnostics file then says what the app showed
instead. The context line depends on the footer's "Model: …" chip and on the session page's
URL route `https://claude.ai/epitaxy/local_<uuid>` (both checked on 2.37337.1, 2026-10-15) the
same way, see `FooterLocator`. The room the line leaves for the app's dictation level marks is a
measured size, not one read from the app (16 marks, 198 px from the first mark to the model chip
at a 40 px chip height, on 6.28899.6, 2026-11-25): `FooterLocator.DictationRoomInHeights`. If an
app update moves or widens the marks, that constant is the one to change. The line's left edge
is the left edge of the model chip's parent group in UI Automation's control view (the footer's
row on 6.28899.6, 2026-11-25); if a later build wraps the chip in something taller than a row,
the line falls back to the nearest button at the chip's height, as it did before.

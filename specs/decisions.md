# Decision Log

Decisions are recorded here when an open question from the plan is resolved. Each entry captures the decision, rationale, and date.

---

## Resolved

### DEC-001: Line-ending policy

**Decision**: Adopt AvaloniaEdit's per-line preservation as-is.

**Rationale**: `TextDocument` keeps each line's terminator verbatim on load and round-trips it on save — no normalization to `\n`. Mixed-ending files survive a load/save round trip byte-identical except where the user explicitly edited a line.

**Date**: 2026-05-09

---

### DEC-002: First post-alpha highlighter format

**Decision**: TextMate (track textmate-grammars), not xshd.

**Rationale**: xshd lands earlier as the tokenizer model in syntax-highlighting because the lift is cheap; the consumer-facing grammar story is TextMate. Track textmate-grammars ships in the release after alpha.

**Date**: 2026-05-09

---

### DEC-004: Line-number gutter implementation

**Decision**: Line numbers render via `Gutter : View` hosted in `Padding.GetOrCreateView().Add(...)`, **not** `LineNumberMargin : IBackgroundRenderer` as proposed by drawing-overhaul FR-006.

**Rationale**: `IBackgroundRenderer.Draw(view, line, row, viewport)` paints inside the editor's content viewport - its `viewport` argument doesn't reach into `Padding`, which is where the gutter lives. The original `OnDrawComplete`-driven implementation overdrew popovers/menus exactly because it bypassed the View hierarchy; an `IBackgroundRenderer` would repeat that mistake. Hosting `Gutter` as a Padding SubView puts the gutter inside the View tree, so popovers clip it correctly and the layout system handles its frame. `IBackgroundRenderer` remains the right vehicle for selection highlight, current-line highlight, and search-hit highlight - all of which paint inside the viewport.

**Date**: 2026-05-11

---

### DEC-009: Streaming file I/O placement (resolves former OPEN-003)

**Decision**: Streaming `LoadAsync (Stream)` / `SaveAsync (Stream)` lives on `TextDocument`, with `Editor`
delegating to the document layer for control-level convenience.

**Rationale**: The rope-backed document is the streaming seam: it can append decoded chunks without
materializing the whole file as one `string`, preserve detected encoding/BOM metadata, and write snapshots
back out in chunks. `Editor` still exposes `LoadAsync` / `SaveAsync` so control consumers and `ted` do not
need to know the document construction details.

**Date**: 2026-05-17

---

### DEC-003: Tab handling architecture

**Decision**: Tab handling (tab-handling) requires the visual-line pipeline (rendering-pipeline). The codex branch implemented both together. `TabElement` renders tabs through the pipeline, not via inline char-by-char expansion.

**Rationale**: Issue #37 specified this dependency. The experiment confirmed that implementing tabs without the pipeline creates the same welded-shortcut technical debt pattern described in §4 of the original plan (lessons learned). The codex branch delivered both rendering-pipeline and tab-handling together, proving the pipeline-first approach works.

**Date**: 2026-05-10

---

### DEC-005: No-selection behavior for Cut/Copy (FR-005)

**Decision**: When there is no selection, Cut and Copy are **no-ops** (do nothing).

**Rationale**: VS Code's most-common preset (the default) copies/cuts the current line when there is no selection, but this is a power-user feature that surprises newcomers and makes accidental clipboard overwrites common. Matching the "no-op on empty selection" behavior is safer, simpler to implement, and avoids the implicit "current line" semantic that would require additional UI feedback. This can be revisited later as an opt-in `ClipboardLineMode` property if demand arises.

**Date**: 2026-05-13

---

### DEC-008: Single-line / embeddable-input mode (resolves former OPEN-006)

**Decision**: **Yes** — `Editor` adds a `Multiline` property (default `true`) that enables a single-line / fixed-height input mode. When `false`, newlines are suppressed (Enter is a no-op), vertical navigation is constrained, WordWrap is forced off, and multi-caret is disabled. Follow-up properties `EnterKeyAddsLine` and `TabKeyAddsTab` (Enter raises `Accepting`, Tab traverses focus) are tracked separately in [#147](https://github.com/tui-cs/Editor/issues/147) and not yet implemented. Defaults preserve today's multi-line behavior exactly.

**Rationale**: The earlier "tension" rested on the CLAUDE.md non-goal *"`Editor` ships beside `TextView`, not as a replacement."* Maintainer direction (2026-05-17): `Editor` **will** functionally replace `TextView` — just **not** in a source/API- or UI-compatible way. For *feature* purposes that dissolves the tension: a code-aware single-/few-line input (highlighted expression field, REPL line) is a capability `TextView` serves and `Editor` must therefore serve. The behavior is mostly binding-shaped (Enter/Tab semantics + an `Accepting` event + a height/scroll constraint), so the cost is low and the defaults are non-breaking.

**Affected features**: see [`textview-parity-gap/spec.md`](textview-parity-gap/spec.md) Gap 3 (#147). Note: this "functionally replaces `TextView`" framing also reclassifies `IDesignable` (#151) from non-goal to a tracked gap and keeps single-line Enter/Tab as a real feature (not mere rebinding).

**Date**: 2026-05-17

---

### DEC-009: Completion item shape & provider interface

**Decision**: Use a fresh LSP-flavored `IEditorCompletionProvider` interface and `CompletionItem` type (`Terminal.Gui.Editor.Completion` namespace), **not** Terminal.Gui's existing `IAutocomplete` / `PopupAutocomplete`.

**Rationale**: TG's `IAutocomplete` is tightly coupled to `TextView` (it assumes its own `PopupAutocomplete` rendering, owns selection state, and embeds key-handling that conflicts with `Editor`'s command architecture). A clean provider interface — `GetCompletions(document, caretOffset, prefix)` + `ShouldTrigger(key)` — keeps the completion *data* separate from the *UI*. `CompletionItem` follows a minimal LSP-flavored shape (Label, InsertText) rather than reusing `IAutocomplete`'s string list, which simplifies future LSP integration; richer fields (e.g. detail/documentation) are added when the popup actually renders them, not before. The popup uses a `Popover<ListView, CompletionItem?>` positioned at the caret. Accept applies inside a single `RunUpdate` scope so the entire replacement is one undo step.

**Date**: 2026-05-17

---

### DEC-010: Versioning decoupled from Terminal.Gui; TG pin automated

**Decision**: Editor's package version is **independent** of Terminal.Gui's version stream and is computed from git tags by GitVersion 6 (same `GitVersion.yml` GitFlow model TG itself uses): `v*` tags on `main` are stable releases; `develop` builds are `<latest-tag+patch>-develop.<commits>`. No version is stored in the repo. Which TG a build supports is expressed **only** by `$(TerminalGuiVersion)` in `Directory.Build.props` — the NuGet dependency floor — never by mirroring TG's version number. That pin is auto-bumped to the latest **stable** (non-pre-release) Terminal.Gui by `.github/workflows/bump-terminal-gui.yml` (validates with full build + test suites; green → direct commit to develop, red → PR from `bump/terminal-gui-<version>`). TG develop pre-releases are ignored by the automatic path; a human can still pin one via `channel=prerelease` or `-p:TerminalGuiVersion=<x>`. A stable Editor release requires a stable pin (gated in `prepare-release.yml`; NuGet rejects stable→prerelease dependencies, NU5104). For the inner dev loop, `-p:UseLocalTerminalGui=true` swaps the PackageReference for a ProjectReference into the sibling `../Terminal.Gui` enlistment (blocked in CI and for pack; see `Directory.Build.targets`).

**Rationale**: The original "track TG's stream" rule conflated package identity with dependency compatibility and was hand-maintained, and it broke in practice: Editor shipped stables 2.4.1→2.5.2 via `version_override` while the props base stayed `2.4.1-develop`, so develop pre-releases (`2.4.1-develop.N`) sorted *below* the published 2.5.2 stable, and "Editor 2.5.x" implied a TG 2.5 that doesn't exist (TG stable was 2.4.5). NuGet immutability forecloses re-coupling (Editor can never rewind behind TG's stream). Tag-derived versions cannot go stale, need no back-merge bookkeeping, and match the machinery TG already operates. Auto-bump originally tracked TG develop pre-releases as a continuous canary (the first dry run caught TG's checked-menu glyph `☒`→`☑`); that was reversed because every TG `develop` push published a `*-develop.N` package and dispatched Editor, which then pinned the pre-release instead of the latest stable (e.g. PR #283: `2.4.18-develop.32`). Canarying a TG develop build remains a manual `channel=prerelease` action.

The TG→Editor reverse dependency stays rational because it is **package-acyclic**: only TG's non-packaged assets consume Editor (`Examples/UICatalog` and `Tests/NativeAotSmoke` via a CPM pin in `Directory.Packages.props`, `docfx/EditorRef` via a floating `*`); the Terminal.Gui package itself never depends on Editor. Both directions resolve through *published* NuGet versions, so there is no build-graph cycle. Caution for any future TG-side auto-bump of its Editor pin: such commits must not trigger TG's publish workflow, or the two repos' bump-publish automations would ping-pong indefinitely.

**Date**: 2026-06-11 (amended 2026-08-22: auto-bump tracks latest stable TG, not develop pre-releases)

---

## Open

### OPEN-001: Independent `Terminal.Gui.Editor` NuGet from day one

**Question**: Distribute `Terminal.Gui.Editor` as an independent NuGet package from day one, or hold until a second consumer materializes?

**Affected features**: All — packaging decision.

---

### OPEN-002: Completion item shape → DEC-009

Resolved — see DEC-009.

---

### OPEN-004: Read-only ranges

**Question**: Lift `TextSegmentReadOnlySectionProvider`, or YAGNI?

**Affected features**: read-only (ReadOnly) — per-segment ranges are out of scope for read-only pending this decision.

---

### OPEN-005: `HighlightingColor` attribute mapping

**Question**: `HighlightingColor` carries Bold/Italic/Underline. Confirmed mapping target is `Terminal.Gui.TextStyle`. Verify all xshd attributes are representable; if not, document drops.

**Affected features**: syntax-highlighting, syntax-colorizer.

**Note (2026-05-17)**: effectively settled by syntax-theme Phase 2 (PR #134) — xshd colors now route through TG `Scheme` code-token `VisualRole`s and `HighlightingColor.Style` continues to carry `TextStyle` flags. Confirm no xshd attribute is silently dropped, then move to Resolved.

---

### DEC-005: Word-wrap continuation-line indent policy

**Decision**: Continuation lines render flush at column 0 for v1 (no leading indent).

**Rationale**: Matches VS Code's default behavior with `editor.wrappingIndent: "none"`. Simplifies implementation — no need to compute or track the original line's indentation level for each wrap segment. Revisit in a future version if users need indented continuation lines.

**Date**: 2026-05-13

---

### DEC-006: Vertical multi-caret keybindings (VS Code keyboard parity; `Alt`+drag mouse modifier)

**Decision**: Add-caret-above/below use the VS Code keyboard chords `Ctrl+Alt+CursorUp` / `Ctrl+Alt+CursorDown`, shipped as a `[ConfigurationProperty]` `PlatformKeyBinding` entry in `Editor.DefaultKeyBindings` with **no** editor-specific fallback chord (a terminal/WM that grabs the chord is handled by user override via `View.ViewKeyBindings`). The two commands are registered via `AddCommand` against the real `Command.InsertCaretAbove` / `Command.InsertCaretBelow` enum members and bound through the same configurable path — not an inline `if` in `OnKeyDownNotHandled`. (Those members were added upstream by [tui-cs/Terminal.Gui#5318](https://github.com/tui-cs/Terminal.Gui/issues/5318) / PR [#5319](https://github.com/tui-cs/Terminal.Gui/pull/5319) and are consumed by pinning `$(TerminalGuiVersion)` to `2.1.1-develop.98`.)

**macOS**: the same chord, pressed as `Ctrl+Option+Up/Down`, confirmed by hand in iTerm2 and Rio on 2026-12-29. Rio also needs the fix in [tui-cs/Terminal.Gui#5914](https://github.com/tui-cs/Terminal.Gui/pull/5914). Terminal.app was not tested. It does not conflict with the macOS `Option` key translation in [tui-cs/Terminal.Gui#5918](https://github.com/tui-cs/Terminal.Gui/pull/5918), which leaves every key with `Ctrl` alone.

The column-of-carets mouse gesture uses **`Alt` + LeftButton drag**, **not** VS Code's `Shift+Alt`. Windows Terminal — and the xterm family it emulates — reserves `Shift`+drag as the user's *forced* text-selection override while an application has mouse mode enabled, and `Alt` turns that into a *block/rectangular* selection ([MS docs](https://learn.microsoft.com/en-us/windows/terminal/customize-settings/interaction); cf. microsoft/terminal#9608). So `Shift+Alt`+drag is swallowed by the terminal's own rectangular-select and never reaches the editor; `Alt`+drag is forwarded. The mouse modifier is currently **not** user-configurable (unlike the keybindings) — that gap, and restoring optional `Shift+Alt` parity, is tracked upstream by [tui-cs/Terminal.Gui#4888](https://github.com/tui-cs/Terminal.Gui/issues/4888) (*"Extend the configurable `KeyBindings` to `MouseBindings` (and combos)"*), to be prioritized.

**Rationale**: Keyboard parity preserves muscle memory and is fully user-overridable via the TG-standard `[ConfigurationProperty]` + `PlatformKeyBinding` mechanism. For the *mouse* modifier, terminal reality wins over GUI-editor parity: a TUI lives inside a terminal emulator, so a gesture the terminal eats is simply unusable — and unlike a key, the mouse modifier has no config override yet. `Alt`+drag is terminal-safe today; full configurable parity follows once TG#4888 lands. **Command-enum debt — RESOLVED 2026-05-17:** the two commands were *temporarily* registered as `(Command) 1001/1002` casts (a sanctioned short-term workaround per Constitution "This Is TG", filed as the great TG issue [tui-cs/Terminal.Gui#5318](https://github.com/tui-cs/Terminal.Gui/issues/5318)). That issue shipped the real `Command.InsertCaretAbove` / `Command.InsertCaretBelow` members (TG PR [#5319](https://github.com/tui-cs/Terminal.Gui/pull/5319), in `Terminal.Gui 2.1.1-develop.98`); `$(TerminalGuiVersion)` is now pinned to `2.1.1-develop.98`, the magic-int casts and the workaround block in `Editor.Commands.cs` are deleted, and the bindings use the real members. The broader "should *any* view be able to contribute commands without casting ints" design question is parked (deliberately, as a possibly-YAGNI hypothetical) in [tui-cs/Terminal.Gui#5320](https://github.com/tui-cs/Terminal.Gui/issues/5320).

**Date**: 2026-05-16 (mouse-modifier amendment same day, after Windows Terminal validation; Command-enum debt resolved 2026-05-17 — TG#5318/#5319 shipped, pinned `2.1.1-develop.98`)

---

### DEC-007: `ClearAdditionalCarets` stays `public`

**Decision**: `Editor.ClearAdditionalCarets ()` remains `public` (resolves spec Open Decision "ClearAdditionalCarets visibility").

**Rationale**: It is already shipped multi-caret API documented in `specs/public-api.md`, and `Editor` itself is a `src/` consumer (Esc handler, plain-click handler, the `Alt` column-drag reset). R9 requires a `src/`/`examples/` consumer (tests don't count) — that bar is met, so demoting to `internal` would be a gratuitous breaking change to documented surface.

**Date**: 2026-05-16

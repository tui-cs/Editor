// Claude - claude-opus-4-7

using System.Drawing;
using Terminal.Gui.Drivers;
using Terminal.Gui.Editor.IntegrationTests.Testing;
using Terminal.Gui.Input;
using Terminal.Gui.Testing;
using Xunit;

namespace Terminal.Gui.Editor.IntegrationTests;

/// <summary>
///     End-to-end tests that boot an <see cref="EditorTestHost" /> on the ANSI driver and exercise
///     the <see cref="Editor" /> via synthetic keyboard input. Asserts on <c>Driver.Contents</c>
///     and the document state.
/// </summary>
public class EditorTests
{
    private static readonly InputInjectionOptions Direct = new () { Mode = InputInjectionMode.Direct };

    [Fact]
    public async Task Renders_InitialDocumentText ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("Hello world"));

        DriverAssert.ContentsContains (fx.Driver, "Hello world");
    }

    [Fact]
    public async Task Typing_ASCII_Inserts_Characters ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ());
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectKey (Key.H, Direct);
        fx.Injector.InjectKey (Key.I, Direct);

        // Bare letter keys produce lowercase; Shift would uppercase.
        Assert.Equal ("hi", fx.Top.Editor.Document?.Text);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task CursorLeft_Right_MovesCaret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 3;

        fx.Injector.InjectKey (Key.CursorLeft, Direct);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.CursorLeft, Direct);
        fx.Injector.InjectKey (Key.CursorLeft, Direct);
        Assert.Equal (0, fx.Top.Editor.CaretOffset);

        // Past start should clamp.
        fx.Injector.InjectKey (Key.CursorLeft, Direct);
        Assert.Equal (0, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.CursorRight, Direct);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task CursorUp_Down_PreservesVirtualColumn_AcrossShortLines ()
    {
        await using AppFixture<EditorTestHost> fx = new (() =>
            new EditorTestHost ("longer line\nshort\nanother long line"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 8; // column 8 of "longer line"

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        // "short" only has 5 chars — caret snaps to its end.
        var afterFirstDown = fx.Top.Editor.CaretOffset;
        Assert.Equal ("longer line\nshort".Length, afterFirstDown);

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        // On the long line below, the sticky column 8 should be restored.
        var afterSecondDown = fx.Top.Editor.CaretOffset;
        var line3Start = "longer line\nshort\n".Length;
        Assert.Equal (line3Start + 8, afterSecondDown);
    }

    [Fact]
    public async Task CursorUp_Down_PreservesVirtualColumn_Across_Tab_Line ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcde\n\t\nabcde"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 3;

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        var afterFirstDown = fx.Top.Editor.CaretOffset;
        Assert.Equal ("abcde\n\t".Length, afterFirstDown);

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        var afterSecondDown = fx.Top.Editor.CaretOffset;
        var line3Start = "abcde\n\t\n".Length;
        Assert.Equal (line3Start + 3, afterSecondDown);
    }

    [Theory]
    [InlineData (1, 1)]
    [InlineData (2, 1)]
    [InlineData (3, 3)]
    public async Task CursorUpAndDown_TargetSameWideGraphemeFromEitherCell (int column, int targetOffset)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("0123\n0😀3\n0123"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = column;

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        Assert.Equal (5 + targetOffset, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.CursorDown, Direct);

        Assert.Equal (10 + column, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.CursorUp, Direct);

        Assert.Equal (5 + targetOffset, fx.Top.Editor.CaretOffset);
    }

    [Theory]
    [InlineData (false)]
    [InlineData (true)]
    public async Task ShiftDown_AtWideGraphemeMidpoint_SelectsWholeGrapheme (bool wordWrap)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("0123\n0😀3"));
        fx.Top.Editor.WordWrap = wordWrap;
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 2;

        fx.Injector.InjectKey (Key.CursorDown.WithShift, Direct);

        Assert.Equal ("23\n0😀", fx.Top.Editor.SelectedText);
    }

    [Theory]
    [InlineData (false)]
    [InlineData (true)]
    public async Task CursorDown_PastEndOfWrappedRows_MovesOneRowAtATime (bool extend)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcdefgh\n漢字漢字漢字漢字漢字"), 7, 8);
        Editor editor = fx.Top.Editor;
        editor.WordWrap = true;
        editor.SetFocus ();
        editor.CaretOffset = 6;

        // Rows: "abcdefg", "h", then three wide graphemes (six cells) per row.
        int[] expectedOffsets = [8, 12, 15, 18, 19];

        for (var i = 0; i < expectedOffsets.Length; i++)
        {
            fx.Injector.InjectKey (extend ? Key.CursorDown.WithShift : Key.CursorDown, Direct);
            fx.Render ();

            Assert.Equal (expectedOffsets[i], editor.CaretOffset);
            Assert.Equal (i + 1, editor.Cursor.Position!.Value.Y);
        }

        fx.Injector.InjectKey (extend ? Key.CursorUp.WithShift : Key.CursorUp, Direct);
        fx.Render ();
        Assert.Equal (18, editor.CaretOffset);
        Assert.Equal (4, editor.Cursor.Position!.Value.Y);
    }

    [Fact]
    public async Task ShiftDown_AtLastWideGraphemeOfWrappedRow_MovesOneRowAtATime ()
    {
        const string text = "abcdefgh\n漢字漢字漢字漢字漢字漢字漢字漢字漢字漢字";
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (text), 7, 6);
        fx.Top.Editor.WordWrap = true;
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 5;

        int[] expectedOffsets = [8, 11, 14, 17, 20];

        foreach (var expectedOffset in expectedOffsets)
        {
            fx.Injector.InjectKey (Key.CursorDown.WithShift, Direct);

            Assert.Equal (expectedOffset, fx.Top.Editor.CaretOffset);
            Assert.Equal (text[5..expectedOffset], fx.Top.Editor.SelectedText);
        }
    }

    [Fact]
    public async Task CursorDown_PreservesVirtualColumn_AcrossThreeIntermediateShortLines ()
    {
        // Regression guard for MoveCaretVertically's sticky-column path: the virtual column
        // must survive THREE consecutive snaps (short, empty, short) before snapping back on
        // the long line at the bottom.
        const string LongTop = "0123456789ABCDEF"; // 16 chars
        const string Short1 = "abc";
        const string Empty = "";
        const string Short2 = "xy";
        const string LongBottom = "0123456789ABCDEF";

        var text = string.Join ("\n", LongTop, Short1, Empty, Short2, LongBottom);

        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (text));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 12; // column 12 on the top long line

        fx.Injector.InjectKey (Key.CursorDown, Direct);
        var afterDown1 = fx.Top.Editor.CaretOffset;
        Assert.Equal ((LongTop + "\n" + Short1).Length, afterDown1); // snaps to end of "abc"

        fx.Injector.InjectKey (Key.CursorDown, Direct);
        var afterDown2 = fx.Top.Editor.CaretOffset;
        Assert.Equal ((LongTop + "\n" + Short1 + "\n").Length, afterDown2); // empty line, col 0

        fx.Injector.InjectKey (Key.CursorDown, Direct);
        var afterDown3 = fx.Top.Editor.CaretOffset;
        Assert.Equal ((LongTop + "\n" + Short1 + "\n" + Empty + "\n" + Short2).Length, afterDown3); // end of "xy"

        fx.Injector.InjectKey (Key.CursorDown, Direct);
        var afterDown4 = fx.Top.Editor.CaretOffset;
        var longBottomStart = (LongTop + "\n" + Short1 + "\n" + Empty + "\n" + Short2 + "\n").Length;
        Assert.Equal (longBottomStart + 12, afterDown4); // sticky col 12 restored on the long line
    }

    [Fact]
    public async Task Typing_NUL_Does_Not_Insert ()
    {
        // Regression guard: U+0000 must be filtered out of OnKeyDownNotHandled — Rune.IsControl
        // covers it, so the explicit `rune != default` guard in Editor.Keyboard.cs is redundant.
        // This test locks in the behavior so removing the redundant check can't silently start
        // inserting NUL into the document.
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 3;

        // Construct a Key whose AsRune is U+0000 (the default Rune). Inject through the
        // editor's normal key path; the document must remain unchanged.
        Key nul = new ((char)0);
        fx.Top.Editor.NewKeyDownEvent (nul);

        Assert.Equal ("abc", fx.Top.Editor.Document?.Text);
        Assert.Equal (3, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Home_End_Move_WithinLine ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("first\nsecond"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = "first\n".Length + 2; // line 2, col 2

        fx.Injector.InjectKey (Key.Home, Direct);
        Assert.Equal ("first\n".Length, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.End, Direct);
        Assert.Equal ("first\nsecond".Length, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Backspace_Removes_CharBefore_Caret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 3;

        fx.Injector.InjectKey (Key.Backspace, Direct);

        Assert.Equal ("ab", fx.Top.Editor.Document?.Text);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Delete_Removes_CharAt_Caret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.Delete, Direct);

        Assert.Equal ("ac", fx.Top.Editor.Document?.Text);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Enter_Inserts_Newline ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("ab"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.Enter, Direct);

        Assert.Equal ("a\nb", fx.Top.Editor.Document?.Text);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);
        Assert.Equal (2, fx.Top.Editor.Document?.LineCount);
    }

    [Fact]
    public async Task CtrlZ_Undoes_LastEdit ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.Document?.Insert (3, "DEF");

        Assert.Equal ("abcDEF", fx.Top.Editor.Document?.Text);

        fx.Injector.InjectKey (Key.Z.WithCtrl, Direct);

        Assert.Equal ("abc", fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task CtrlY_Redoes_LastUndo ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.Document?.Insert (3, "DEF");
        fx.Injector.InjectKey (Key.Z.WithCtrl, Direct);

        Assert.Equal ("abc", fx.Top.Editor.Document?.Text);

        fx.Injector.InjectKey (Key.Y.WithCtrl, Direct);

        Assert.Equal ("abcDEF", fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task MultiLine_Document_Renders_AllLines ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta\ngamma"));
        fx.Render ();

        DriverAssert.ContentsContains (fx.Driver, "alpha");
        DriverAssert.ContentsContains (fx.Driver, "beta");
        DriverAssert.ContentsContains (fx.Driver, "gamma");
    }

    [Fact]
    public async Task LongDocument_Scrolls_To_Keep_Caret_Visible ()
    {
        // 50 lines, viewport is 24 rows. Moving caret to line 40 should scroll.
        var lines = new string[50];
        for (var i = 0; i < 50; i++)
        {
            lines[i] = $"line-{i:00}";
        }

        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (string.Join ("\n", lines)));
        fx.Top.Editor.SetFocus ();

        // Place caret on line index 40 (0-based).
        var offset = 0;
        for (var i = 0; i < 40; i++)
        {
            offset += lines[i].Length + 1;
        }

        fx.Top.Editor.CaretOffset = offset;
        fx.Render ();

        DriverAssert.ContentsContains (fx.Driver, "line-40");
        DriverAssert.ContentsDoesNotContain (fx.Driver, "line-00"); // scrolled out
    }

    [Fact]
    public async Task MouseWheel_Scrolls_LongDocument ()
    {
        var lines = new string[50];
        for (var i = 0; i < 50; i++)
        {
            lines[i] = $"line-{i:00}";
        }

        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (string.Join ("\n", lines)),
            height: 6);
        fx.Render ();
        DriverAssert.ContentsContains (fx.Driver, "line-00");

        fx.Injector.InjectMouse (new Mouse { ScreenPosition = new Point (1, 1), Flags = MouseFlags.WheeledDown },
            Direct);
        fx.Render ();

        Assert.True (fx.Top.Editor.Viewport.Y > 0);
        DriverAssert.ContentsDoesNotContain (fx.Driver, "line-00");

        fx.Injector.InjectMouse (new Mouse { ScreenPosition = new Point (1, 1), Flags = MouseFlags.WheeledUp }, Direct);
        fx.Render ();

        Assert.Equal (0, fx.Top.Editor.Viewport.Y);
        DriverAssert.ContentsContains (fx.Driver, "line-00");
    }

    // ---------------------------------------------------------------------------------------------
    // Vertical multi-caret (specs/vertical-multi-caret/spec.md). Ported from the PR #125 test set,
    // re-keyed to the VS Code chords: Ctrl+Alt+Up/Down for add-caret-above/below. These are the
    // executable contract; they fail on a tip-of-develop baseline and pass after the implementation.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task CtrlAltDown_Adds_Vertically_Aligned_Carets ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("longer line\nshrt\nanother line"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 8;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);

        Assert.Equal (8, fx.Top.Editor.CaretOffset);
        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (2, fx.Top.Editor.AdditionalCaretOffsets.Count);
        Assert.Contains (16, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.Contains (25, fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task CtrlAltUp_Adds_Caret_On_Line_Above ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 11;

        fx.Injector.InjectKey (Key.CursorUp.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorUp.WithCtrl.WithAlt, Direct);

        // A third Ctrl+Alt+Up is past line 1 — a no-op, not a throw and not an extra caret.
        fx.Injector.InjectKey (Key.CursorUp.WithCtrl.WithAlt, Direct);

        Assert.Equal (11, fx.Top.Editor.CaretOffset);
        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (2, fx.Top.Editor.AdditionalCaretOffsets.Count);
        Assert.Contains (6, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.Contains (1, fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task CtrlAltDown_Preserves_Exact_Column_On_Next_Long_Line_After_Short_Line ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcde\nx\nabcde"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 4;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);

        Assert.Contains ("abcde\nx\nabcd".Length, fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task CtrlAltDown_Preserves_Column_With_Tabs ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a\tbcde\na\tbcde\na\tbcde"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 3;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);

        Assert.Contains ("a\tbcde\n".Length + 3, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.Contains ("a\tbcde\na\tbcde\n".Length + 3, fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task CtrlShiftAlt_ColumnSelect_Extends_Right_And_Down_Then_Replaces_Column ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorRight.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorRight.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("axd\naxd\naxd", fx.Top.Editor.Document!.Text);
    }

    // Regression: typing over a keyboard column selection ends the gesture. The next
    // Ctrl+Shift+Alt+Arrow must re-capture from the caret's new position, not resume from
    // the stale pre-edit anchor offset/column/row-delta. Pre-fix this produced
    // "ay\nay\nabcd" (stale 2-row column rebuilt on the edited document).
    [Fact]
    public async Task CtrlShiftAlt_ColumnSelect_After_Type_Restarts_From_Caret_Not_Stale_Anchor ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorRight.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorRight.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("axd\naxd\nabcd", fx.Top.Editor.Document!.Text);

        // Second gesture: a single Right must select only "d" on the caret's current row.
        fx.Injector.InjectKey (Key.CursorRight.WithCtrl.WithShift.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Y, Direct);

        Assert.Equal ("axy\naxd\nabcd", fx.Top.Editor.Document!.Text);
    }

    [Fact]
    public async Task PlainRight_MovesOnlyPrimaryCaret_AndMergesOnContact ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 0;
        fx.Top.Editor.ToggleCaretAt (2);

        fx.Injector.InjectKey (Key.CursorRight, Direct);

        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.Equal (2, Assert.Single (fx.Top.Editor.AdditionalCaretOffsets));

        fx.Injector.InjectKey (Key.CursorRight, Direct);

        Assert.Equal (2, fx.Top.Editor.CaretOffset);
        Assert.Empty (fx.Top.Editor.AdditionalCaretOffsets);

        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("abxcd", fx.Top.Editor.Document!.Text);
    }

    [Fact]
    public async Task Esc_Dismisses_MultiCaret_And_Down_Can_Move_Past_Previous_Block ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Esc, Direct);

        Assert.False (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);

        Assert.Equal ("abcd\nabcd\nabcd\n".Length + 1, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Esc_After_Moving_Within_MultiCaret_Allows_Moving_Below_Last_Former_Multi ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Injector.InjectKey (Key.Esc, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);

        Assert.Equal ("abcd\nabcd\nabcd\n".Length + 1, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task Vertical_MultiCaret_Does_Not_Duplicate_When_Primary_Moves_Onto_Additional ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("aa\naa\naa"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("aa\naxa\naxa", fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task Tab_Inserts_At_All_Carets ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("ab\nab\nab"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Tab, Direct);

        Assert.Equal ("a\tb\na\tb\na\tb", fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task Tab_Twice_Inserts_Consistently_At_All_Vertical_Carets_With_Spaces ()
    {
        await using AppFixture<EditorTestHost> fx =
            new (() => new EditorTestHost ("using Ted;\nusing Terminal.Gui.App;\nusing Terminal.Gui.Configuration;"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.ConvertTabsToSpaces = true;
        fx.Top.Editor.CaretOffset = "using".Length;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Tab, Direct);

        Assert.Equal (
            "using    Ted;\nusing    Terminal.Gui.App;\nusing    Terminal.Gui.Configuration;",
            fx.Top.Editor.Document?.Text);

        fx.Injector.InjectKey (Key.Tab, Direct);

        Assert.Equal (
            "using        Ted;\nusing        Terminal.Gui.App;\nusing        Terminal.Gui.Configuration;",
            fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task ShiftTab_Unindents_At_All_Carets_In_One_Undo_Step ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("\tab\n\tab\n\tab"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Tab.WithShift, Direct);

        Assert.Equal ("ab\nab\nab", fx.Top.Editor.Document?.Text);

        // One RunUpdate scope ⇒ a single Ctrl+Z restores the indentation on every line.
        fx.Injector.InjectKey (Key.Z.WithCtrl, Direct);

        Assert.Equal ("\tab\n\tab\n\tab", fx.Top.Editor.Document?.Text);
    }

    [Fact]
    public async Task CtrlAltDown_Then_CtrlAltUp_Collapses_Last_Down_Selection ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a\nb\nc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 0;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorUp.WithCtrl.WithAlt, Direct);

        Assert.False (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (0, fx.Top.Editor.CaretOffset);
        Assert.Empty (fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task CtrlAltUp_Then_CtrlAltDown_Collapses_Last_Up_Selection ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a\nb\nc"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 2;

        fx.Injector.InjectKey (Key.CursorUp.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);

        Assert.False (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);
        Assert.Empty (fx.Top.Editor.AdditionalCaretOffsets);
    }

    [Fact]
    public async Task Primary_Caret_Is_Visible_After_Exiting_MultiCaret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.Esc, Direct);
        fx.Render ();

        Assert.False (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);

        // The primary caret is the terminal cursor. After dismissing the block it must still be
        // drawn (visible, not the hidden default cursor) and positioned on the primary offset.
        Assert.True (fx.Top.Editor.Cursor.IsVisible);
        Assert.Equal (CursorStyle.Default, fx.Top.Editor.Cursor.Style);
    }
}

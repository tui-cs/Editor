// Claude - claude-opus-4-7

using System.Drawing;
using Terminal.Gui.Drawing;
using Terminal.Gui.Editor.IntegrationTests.Testing;
using Terminal.Gui.Input;
using Terminal.Gui.Testing;
using Terminal.Gui.Text;
using Xunit;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Terminal.Gui.Editor.IntegrationTests;

/// <summary>
///     Mouse-driven caret placement and selection. Click moves the caret; click+drag selects a range;
///     Shift+click extends the existing selection (or starts one anchored at the prior caret).
/// </summary>
public class EditorMouseTests
{
    private static readonly InputInjectionOptions Direct = new () { Mode = InputInjectionMode.Direct };
    private static readonly DateTime BaseTime = new (2025, 1, 1, 12, 0, 0);

    [Fact]
    public async Task LeftClick_Places_Caret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 0;

        InjectClick (fx, new Point (5, 0));

        Assert.Equal (5, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Theory]
    [InlineData ("😀👩‍💻", 3, 2)]
    [InlineData ("a👩‍💻", 2, 1)]
    public async Task LeftClick_OnSecondCellOfWideGrapheme_PlacesCaretBeforeGrapheme (
        string text,
        int column,
        int expectedOffset)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (text));

        InjectClick (fx, new Point (column, 0));

        Assert.Equal (expectedOffset, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Theory]
    [InlineData ("😀")]
    [InlineData ("👩‍💻")]
    public async Task StationaryHold_OnSecondCellOfWideGrapheme_DoesNotMoveOrSelect (string grapheme)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ($"a{grapheme}"));
        Point position = new (2, 0);

        InjectPress (fx, position);
        InjectDrag (fx, position, 20);

        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Theory]
    [InlineData ("😀")]
    [InlineData ("👩‍💻")]
    public async Task DragBetweenCellsOfWideGrapheme_SelectsWholeGrapheme (string grapheme)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ($"a{grapheme}"));

        InjectPress (fx, new Point (2, 0));
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        InjectDrag (fx, new Point (1, 0), 20);
        Assert.Equal (grapheme, fx.Top.Editor.SelectedText);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        InjectDrag (fx, new Point (2, 0), 40);
        Assert.False (fx.Top.Editor.HasSelection);

        InjectRelease (fx, new Point (2, 0), 60);
        InjectPress (fx, new Point (1, 0), 80);
        InjectDrag (fx, new Point (2, 0), 100);
        Assert.Equal (grapheme, fx.Top.Editor.SelectedText);
        Assert.Equal (1 + grapheme.Length, fx.Top.Editor.CaretOffset);
        InjectDrag (fx, new Point (1, 0), 120);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Theory]
    [InlineData ("👩‍💻")]
    [InlineData ("😀")]
    public async Task LeftDrag_FromSecondCellInNarrowViewport_SelectsWholeGrapheme (string grapheme)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ($"a{grapheme}b"), 3, 3);

        InjectPress (fx, new Point (2, 0));
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.Equal (0, fx.Top.Editor.Viewport.X);

        InjectDrag (fx, new Point (1, 0), 20);
        Assert.Equal (grapheme, fx.Top.Editor.SelectedText);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);

        InjectDrag (fx, new Point (0, 0), 40);
        Assert.Equal ($"a{grapheme}", fx.Top.Editor.SelectedText);
        Assert.Equal (0, fx.Top.Editor.CaretOffset);
    }

    [Theory]
    [InlineData ("x", 1, 2)]
    [InlineData ("😀", 1, 2)]
    [InlineData ("😀", 1, 3)]
    [InlineData ("👩‍💻", 1, 2)]
    [InlineData ("👩‍💻", 1, 3)]
    public async Task ReadOnly_LeftButtonDrag_SelectsAtGraphemeBoundaries (
        string grapheme,
        int pressColumn,
        int endColumn)
    {
        var text = $"a{grapheme}b";
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (text));
        fx.Top.Editor.ReadOnly = true;
        Point press = new (pressColumn, 0);

        InjectPress (fx, press);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);

        InjectDrag (fx, new Point (0, 0), 20);
        Assert.Equal ("a", fx.Top.Editor.SelectedText);

        InjectDrag (fx, press, 40);
        Assert.False (fx.Top.Editor.HasSelection);

        Point end = new (endColumn, 0);
        InjectDrag (fx, end, 60);
        InjectRelease (fx, end, 80);

        Assert.Equal (grapheme, fx.Top.Editor.SelectedText);
        Assert.Equal (1 + grapheme.Length, fx.Top.Editor.CaretOffset);

        Point lineEnd = new (2 + grapheme.GetColumns (), 0);
        InjectPress (fx, lineEnd, 100);
        Assert.Equal (text.Length, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);

        InjectDrag (fx, press, 120);
        InjectRelease (fx, press, 140);

        Assert.Equal ($"{grapheme}b", fx.Top.Editor.SelectedText);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.Equal (text, fx.Top.Editor.Document!.Text);
    }

    [Theory]
    [InlineData (2, 0, 2, 1, "b\nc😀")]
    [InlineData (2, 1, 2, 0, "b\nc😀")]
    [InlineData (2, 0, 3, 1, "b\nc😀")]
    [InlineData (2, 1, 1, 0, "👩‍💻b\nc😀")]
    [InlineData (1, 0, 1, 1, "👩‍💻b\nc")]
    public async Task MultilineDrag_FromWideGrapheme_UsesRowMovementAndDestinationWidths (
        int pressColumn,
        int pressRow,
        int destinationColumn,
        int destinationRow,
        string expectedSelection)
    {
        const string text = "a👩‍💻b\nc😀d";
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost (text), 10, 3);
        Point press = new (pressColumn, pressRow);

        InjectPress (fx, press);
        InjectDrag (fx, press, 20);
        Assert.False (fx.Top.Editor.HasSelection);

        InjectDrag (fx, new Point (destinationColumn, destinationRow), 40);
        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (expectedSelection, fx.Top.Editor.SelectedText);

        InjectDrag (fx, press, 60);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Fact]
    public async Task MultilineDrag_AcrossWideGraphemes_RendersWholeGraphemesSelected ()
    {
        await using AppFixture<EditorTestHost> fx = new (
            () => new EditorTestHost ("a👩‍💻b\nc😀d"),
            8,
            3);

        InjectPress (fx, new Point (2, 0));
        InjectDrag (fx, new Point (2, 1), 20);

        Assert.Equal ("b\nc😀", fx.Top.Editor.SelectedText);
        fx.Render ();
        AnsiSnapshot.Verify (fx.Driver, nameof (MultilineDrag_AcrossWideGraphemes_RendersWholeGraphemesSelected));
    }

    [Fact]
    public async Task Drag_FromSecondCellPastWideGrapheme_SelectsNothingAndRaisesNoEvent ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a😀b"));
        var changes = 0;
        fx.Top.Editor.SelectionChanged += (_, _) => changes++;

        InjectPress (fx, new Point (2, 0));
        InjectDrag (fx, new Point (3, 0), 20);

        Assert.False (fx.Top.Editor.HasSelection);
        Assert.Equal (3, fx.Top.Editor.CaretOffset);
        Assert.Equal (0, changes);

        InjectDrag (fx, new Point (4, 0), 40);
        Assert.Equal ("b", fx.Top.Editor.SelectedText);
        Assert.Equal (1, changes);
    }

    [Fact]
    public async Task ShiftDrag_KeepsExistingAnchor ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a😀bc"));
        fx.Top.Editor.CaretOffset = 0;

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (3, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Shift,
                Timestamp = BaseTime
            },
            Direct);
        Assert.Equal ("a😀", fx.Top.Editor.SelectedText);

        InjectDrag (fx, new Point (4, 0), 20);
        Assert.Equal ("a😀b", fx.Top.Editor.SelectedText);
        InjectDrag (fx, new Point (2, 0), 40);
        Assert.Equal ("a😀", fx.Top.Editor.SelectedText);
        InjectDrag (fx, new Point (1, 0), 60);
        Assert.Equal ("a", fx.Top.Editor.SelectedText);
    }

    [Theory]
    [InlineData (6, 5)] // The row is full, so the caret stays on its last cell.
    [InlineData (7, 6)]
    public async Task Drag_ToLastWideGraphemeOfWrappedRow_KeepsCaretOnThatRow (int width, int expectedColumn)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("漢字漢字漢字漢字"), width, 4);
        Editor editor = fx.Top.Editor;
        editor.WordWrap = true;
        editor.SetFocus ();
        fx.Render ();

        InjectPress (fx, new Point (4, 0));
        InjectDrag (fx, new Point (5, 0), 20);
        fx.Render ();

        Assert.Equal ("漢", editor.SelectedText);
        Assert.Equal (3, editor.CaretOffset);
        Assert.Equal (editor.ViewportToScreen (new Point (expectedColumn, 0)), editor.Cursor.Position);

        // Moving down starts from the row the caret is shown on.
        fx.Injector.InjectKey (Key.CursorDown, Direct);
        fx.Render ();
        Assert.Equal (1, editor.Cursor.Position!.Value.Y);

        // Setting the same offset explicitly shows the caret at the start of the next row.
        editor.CaretOffset = 3;
        fx.Render ();
        Assert.Equal (editor.ViewportToScreen (new Point (0, 1)), editor.Cursor.Position);
    }

    [Fact]
    public async Task LeftClick_WithWordWrap_AccountsForTabAfterWideGrapheme ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("😀\tbc"));
        fx.Top.Editor.WordWrap = true;
        fx.Top.Editor.IndentationSize = 4;
        fx.Top.Editor.SetFocus ();

        // The emoji occupies columns 0–1 and the tab expands across columns 2–3.
        InjectClick (fx, new Point (4, 0));

        Assert.Equal ("😀\t".Length, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftClick_Past_LineEnd_Snaps_To_LineEnd ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abc"));
        fx.Top.Editor.SetFocus ();

        InjectClick (fx, new Point (50, 0));

        Assert.Equal (3, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftClick_Below_LastLine_Snaps_To_LastLine ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta"));
        fx.Top.Editor.SetFocus ();

        // Row 5 is below "beta" (line index 1) but still inside the 24-row viewport. Mouse events
        // outside the view's frame don't get routed to it, so we stay within bounds.
        InjectClick (fx, new Point (2, 5));

        // Last line is "beta" starting at offset 6; col 2 within it → offset 8.
        Assert.Equal (8, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftClick_Clears_Existing_Selection ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.SelectAll ();

        InjectClick (fx, new Point (2, 0));

        Assert.False (fx.Top.Editor.HasSelection);
        Assert.Equal (2, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftDrag_Creates_Selection_From_Press_Point ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();

        // Press at col 2.
        fx.Injector.InjectMouse (
            new Mouse { ScreenPosition = new Point (2, 0), Flags = MouseFlags.LeftButtonPressed, Timestamp = BaseTime },
            Direct);

        // Drag to col 7 (LeftButtonPressed | PositionReport).
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (7, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (50)
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (2, fx.Top.Editor.SelectionStart);
        Assert.Equal (7, fx.Top.Editor.SelectionEnd);
        Assert.Equal (7, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftDrag_Backwards_Selects_From_End_To_Start ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse { ScreenPosition = new Point (8, 0), Flags = MouseFlags.LeftButtonPressed, Timestamp = BaseTime },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (3, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (50)
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (3, fx.Top.Editor.SelectionStart);
        Assert.Equal (8, fx.Top.Editor.SelectionEnd);
        Assert.Equal (3, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task ShiftClick_Extends_Selection_From_Caret ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 2;

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (8, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Shift,
                Timestamp = BaseTime
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (2, fx.Top.Editor.SelectionStart);
        Assert.Equal (8, fx.Top.Editor.SelectionEnd);
    }

    [Fact]
    public async Task LeftClick_Across_Lines_Picks_Correct_Offset ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta\ngamma"));
        fx.Top.Editor.SetFocus ();

        // Click on line 1 (0-indexed), col 2 — within "beta".
        InjectClick (fx, new Point (2, 1));

        // "alpha\n".Length + 2 = 6 + 2 = 8
        Assert.Equal (8, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task LeftClick_Inside_TabExpansion_Snaps_To_Nearest_Tab_Edge ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("a\tb"));
        fx.Top.Editor.SetFocus ();

        InjectClick (fx, new Point (2, 0));

        Assert.Equal (1, fx.Top.Editor.CaretOffset);

        InjectClick (fx, new Point (3, 0));

        Assert.Equal (2, fx.Top.Editor.CaretOffset);
    }

    [Fact]
    public async Task ShiftClick_At_Current_Caret_Does_Not_Fire_SelectionChanged ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 5;
        var fires = 0;
        fx.Top.Editor.SelectionChanged += (_, _) => fires++;

        // Shift+click at the same column as the existing caret — neither caret nor selection
        // range actually changes, so SelectionChanged must not fire.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (5, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Shift,
                Timestamp = BaseTime
            },
            Direct);

        Assert.Equal (0, fires);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Theory]
    [InlineData (1)]
    [InlineData (2)]
    public async Task DoubleClick_OnWideGrapheme_SelectsWholeGrapheme (int column)
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("0😀3"));
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (column, 0),
                Flags = MouseFlags.LeftButtonDoubleClicked,
                Timestamp = BaseTime
            },
            Direct);

        Assert.Equal ("😀", fx.Top.Editor.SelectedText);
    }

    [Fact]
    public async Task DoubleClick_Selects_Word_Under_Cursor ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("hello world"));
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 0), Flags = MouseFlags.LeftButtonDoubleClicked, Timestamp = BaseTime
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (0, fx.Top.Editor.SelectionStart);
        Assert.Equal (5, fx.Top.Editor.SelectionEnd);
        Assert.Equal ("hello", fx.Top.Editor.SelectedText);
    }

    [Fact]
    public async Task TripleClick_Selects_Line_Under_Cursor ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta"));
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (2, 0), Flags = MouseFlags.LeftButtonTripleClicked, Timestamp = BaseTime
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (0, fx.Top.Editor.SelectionStart);
        Assert.Equal (6, fx.Top.Editor.SelectionEnd);
        Assert.Equal ("alpha\n", fx.Top.Editor.SelectedText);
    }

    [Fact]
    public async Task GutterClick_Selects_Associated_Line ()
    {
        await using AppFixture<EditorTestHost> fx = new (() =>
        {
            EditorTestHost host = new ("alpha\nbeta\ngamma");
            host.Editor.GutterOptions = GutterOptions.LineNumbers;

            return host;
        });

        fx.Top.Editor.SetFocus ();
        InjectClick (fx, new Point (0, 1));

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (6, fx.Top.Editor.SelectionStart);
        Assert.Equal (11, fx.Top.Editor.SelectionEnd);
        Assert.Equal ("beta\n", fx.Top.Editor.SelectedText);
    }

    [Fact]
    public async Task GutterDrag_Selects_Line_Range ()
    {
        await using AppFixture<EditorTestHost> fx = new (() =>
        {
            EditorTestHost host = new ("alpha\nbeta\ngamma");
            host.Editor.GutterOptions = GutterOptions.LineNumbers;

            return host;
        });

        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse { ScreenPosition = new Point (0, 0), Flags = MouseFlags.LeftButtonPressed, Timestamp = BaseTime },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (0, 2),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (50)
            },
            Direct);

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (0, fx.Top.Editor.SelectionStart);
        Assert.Equal (16, fx.Top.Editor.SelectionEnd);
        Assert.Equal ("alpha\nbeta\ngamma", fx.Top.Editor.SelectedText);
    }

    [Fact]
    public async Task CtrlClick_Above_Primary_Adds_Additional_Caret ()
    {
        // Bug: Ctrl+Click above the primary caret failed to add an additional caret because
        // the drag handler (LeftButtonPressed | PositionReport) fired after the press and called
        // ExtendCaretTo, which moved the primary caret instead of preserving the new additional caret.
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta\ngamma"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 12; // start of "gamma"

        // Ctrl+Click on line 0, col 2 (within "alpha") — above the primary caret.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (2, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Ctrl,
                Timestamp = BaseTime
            },
            Direct);

        // Simulate a PositionReport (micro-drag) at the same position — common during clicks.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (2, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (20)
            },
            Direct);

        // The additional caret should exist and the primary should NOT have moved.
        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (12, fx.Top.Editor.CaretOffset);
        Assert.Contains (2, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Fact]
    public async Task CtrlClick_Below_Primary_Preserves_Primary_Position ()
    {
        // Even clicking below should preserve the primary caret position — the drag handler
        // was moving the primary on every Ctrl+Click.
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("alpha\nbeta\ngamma"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 0; // start of "alpha"

        // Ctrl+Click on line 2, col 1 (within "gamma") — below the primary caret.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 2),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Ctrl,
                Timestamp = BaseTime
            },
            Direct);

        // Simulate the drag/position-report that comes with click jitter.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 2),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (20)
            },
            Direct);

        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (0, fx.Top.Editor.CaretOffset);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Fact]
    public async Task CtrlClick_First_Slash_Only_Highlights_One_Cell ()
    {
        // Verify that Ctrl+clicking the first '/' of "//" only applies the caret attribute to
        // that one cell, not to adjacent characters. (The visual "bleed" some users see is a
        // font-ligature artifact in the terminal — see README FAQ — not a Cell buffer bug.)
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("// comment"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 5; // primary on 'o'

        // Ctrl+Click on col 0 (first '/').
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (0, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Ctrl,
                Timestamp = BaseTime
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (0, 0),
                Flags = MouseFlags.LeftButtonReleased,
                Timestamp = BaseTime.AddMilliseconds (50)
            },
            Direct);

        fx.Render ();

        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Contains (0, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.Equal (5, fx.Top.Editor.CaretOffset); // primary didn't move

        Attribute normal = fx.Top.Editor.GetAttributeForRole (VisualRole.Normal);
        Attribute caretAttr = new (normal.Foreground, normal.Background, TextStyle.Blink | TextStyle.Reverse);

        // Cell 0 (first '/') should have the caret attribute.
        Cell cell0 = fx.Driver.Contents![0, 0];
        Assert.Equal ("/", cell0.Grapheme);
        Assert.Equal (caretAttr, cell0.Attribute);

        // Cell 1 (second '/') must NOT have the caret attribute.
        Cell cell1 = fx.Driver.Contents![0, 1];
        Assert.Equal ("/", cell1.Grapheme);
        Assert.NotEqual (caretAttr, cell1.Attribute);
    }

    [Fact]
    public async Task CtrlClick_First_Slash_Of_TripleSlash_Only_Highlights_One_Cell ()
    {
        // Same as above but for "///".
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("/// summary"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 5; // primary elsewhere

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (0, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Ctrl,
                Timestamp = BaseTime
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (0, 0),
                Flags = MouseFlags.LeftButtonReleased,
                Timestamp = BaseTime.AddMilliseconds (50)
            },
            Direct);

        fx.Render ();

        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Contains (0, fx.Top.Editor.AdditionalCaretOffsets);

        Attribute normal = fx.Top.Editor.GetAttributeForRole (VisualRole.Normal);
        Attribute caretAttr = new (normal.Foreground, normal.Background, TextStyle.Blink | TextStyle.Reverse);

        Cell cell0 = fx.Driver.Contents![0, 0];
        Assert.Equal ("/", cell0.Grapheme);
        Assert.Equal (caretAttr, cell0.Attribute);

        Cell cell1 = fx.Driver.Contents![0, 1];
        Assert.Equal ("/", cell1.Grapheme);
        Assert.NotEqual (caretAttr, cell1.Attribute);

        Cell cell2 = fx.Driver.Contents![0, 2];
        Assert.Equal ("/", cell2.Grapheme);
        Assert.NotEqual (caretAttr, cell2.Attribute);
    }

    // ---------------------------------------------------------------------------------------------
    // Vertical multi-caret mouse gestures (specs/vertical-multi-caret/spec.md). Ported from PR #125.
    // Alt + LeftButton drag builds a column of carets — Alt, not VS Code's Shift+Alt, because
    // Windows Terminal reserves Shift+drag for its own forced/block text selection while an app
    // has mouse mode on (DEC-006; configurable Shift+Alt parity tracked by tui-cs/Terminal.Gui#4888).
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task AltDrag_Adds_Vertically_Aligned_Carets ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 0),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Alt,
                Timestamp = BaseTime
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 2),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport | MouseFlags.Alt,
                Timestamp = BaseTime.AddMilliseconds (20)
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (1, 2),
                Flags = MouseFlags.LeftButtonReleased,
                Timestamp = BaseTime.AddMilliseconds (40)
            },
            Direct);

        Assert.Equal (1, fx.Top.Editor.CaretOffset);
        Assert.True (fx.Top.Editor.HasMultipleCarets);
        Assert.Equal (2, fx.Top.Editor.AdditionalCaretOffsets.Count);
        Assert.Contains (6, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.Contains (11, fx.Top.Editor.AdditionalCaretOffsets);
        Assert.False (fx.Top.Editor.HasSelection);
    }

    [Fact]
    public async Task AltDrag_With_Horizontal_Extent_Replaces_Column_On_Type ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();

        InjectAltDrag (fx, new Point (1, 0), new Point (3, 2));

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.True (fx.Top.Editor.HasMultipleCarets);

        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("axd\naxd\naxd", fx.Top.Editor.Document!.Text);
    }

    [Fact]
    public async Task AltDrag_Reversed_Column_Replaces_Leftward_Range_On_Type ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();

        InjectAltDrag (fx, new Point (3, 0), new Point (1, 2));

        Assert.True (fx.Top.Editor.HasSelection);
        Assert.Equal (1, fx.Top.Editor.CaretOffset);

        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("axd\naxd\naxd", fx.Top.Editor.Document!.Text);
    }

    [Fact]
    public async Task AltDrag_Column_Selection_Clamps_Short_Lines_Without_Padding ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\na\nabcd"));
        fx.Top.Editor.SetFocus ();

        InjectAltDrag (fx, new Point (1, 0), new Point (4, 2));
        fx.Injector.InjectKey (Key.X, Direct);

        Assert.Equal ("ax\nax\nax", fx.Top.Editor.Document!.Text);
    }

    [Fact]
    public async Task CtrlClick_After_VerticalCarets_Uses_Click_Position_When_PositionReport_Arrives_First ()
    {
        await using AppFixture<EditorTestHost> fx = new (() => new EditorTestHost ("abcd\nabcd\nabcd\nabcd"));
        fx.Top.Editor.SetFocus ();
        fx.Top.Editor.CaretOffset = 1;

        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        fx.Injector.InjectKey (Key.CursorDown.WithCtrl.WithAlt, Direct);
        Assert.True (fx.Top.Editor.HasMultipleCarets);

        var primaryBefore = fx.Top.Editor.CaretOffset;

        // Some terminals emit PositionReport before the plain LeftButtonPressed during a Ctrl+Click.
        // The pre-press report must not hijack the primary caret.
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (3, 3),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport | MouseFlags.Ctrl,
                Timestamp = BaseTime
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = new Point (3, 3),
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Ctrl,
                Timestamp = BaseTime.AddMilliseconds (20)
            },
            Direct);

        Assert.Equal (primaryBefore, fx.Top.Editor.CaretOffset);
        Assert.Contains ("abcd\nabcd\nabcd\nabc".Length, fx.Top.Editor.AdditionalCaretOffsets);
    }

    private static void InjectClick (AppFixture<EditorTestHost> fx, Point pos)
    {
        fx.Injector.InjectMouse (
            new Mouse { ScreenPosition = pos, Flags = MouseFlags.LeftButtonPressed, Timestamp = BaseTime },
            Direct);
    }

    private static void InjectPress (AppFixture<EditorTestHost> fx, Point pos, int milliseconds = 0)
    {
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = pos,
                Flags = MouseFlags.LeftButtonPressed,
                Timestamp = BaseTime.AddMilliseconds (milliseconds)
            },
            Direct);
    }

    private static void InjectDrag (AppFixture<EditorTestHost> fx, Point pos, int milliseconds)
    {
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = pos,
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport,
                Timestamp = BaseTime.AddMilliseconds (milliseconds)
            },
            Direct);
    }

    private static void InjectRelease (AppFixture<EditorTestHost> fx, Point pos, int milliseconds)
    {
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = pos,
                Flags = MouseFlags.LeftButtonReleased,
                Timestamp = BaseTime.AddMilliseconds (milliseconds)
            },
            Direct);
    }

    private static void InjectAltDrag (AppFixture<EditorTestHost> fx, Point press, Point drag)
    {
        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = press,
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.Alt,
                Timestamp = BaseTime
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = drag,
                Flags = MouseFlags.LeftButtonPressed | MouseFlags.PositionReport | MouseFlags.Alt,
                Timestamp = BaseTime.AddMilliseconds (20)
            },
            Direct);

        fx.Injector.InjectMouse (
            new Mouse
            {
                ScreenPosition = drag,
                Flags = MouseFlags.LeftButtonReleased,
                Timestamp = BaseTime.AddMilliseconds (40)
            },
            Direct);
    }
}

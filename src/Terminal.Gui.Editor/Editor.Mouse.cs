using System.Drawing;
using Terminal.Gui.Drawing;
using Terminal.Gui.Editor.Document;
using Terminal.Gui.Editor.Rendering;
using Terminal.Gui.Input;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Terminal.Gui.Editor;

public partial class Editor
{
    private Point _columnDragAnchor;

    private DragMode _dragMode;
    private Point _mousePressPosition;

    // Null when the press extended an existing selection (Shift), whose anchor must be kept.
    private int? _mouseDragAnchorOffset;
    private bool _mouseDragStarted;
    private bool _mousePressActive;

    /// <inheritdoc />
    protected override bool OnMouseEvent (Mouse mouse)
    {
        // Completion popup click takes priority — when the popup is visible and the
        // user clicks in its area, accept the clicked item.
        if (HandleCompletionMouse (mouse))
        {
            return true;
        }

        if (_document is null)
        {
            return false;
        }

        if (mouse.Position is not { } pos)
        {
            return false;
        }

        // Right-click → show built-in context menu at the click position.
        // When ContextMenu is null the click is left unhandled so it can bubble.
        if (mouse.Flags.HasFlag (MouseFlags.RightButtonClicked))
        {
            if (ContextMenu is null)
            {
                return false;
            }

            ShowContextMenu (mouse.ScreenPosition);

            return true;
        }

        var shift = mouse.Flags.HasFlag (MouseFlags.Shift);

        if (mouse.Flags.HasFlag (MouseFlags.LeftButtonTripleClicked))
        {
            SelectLineAtOffset (MousePositionToOffset (pos));

            return true;
        }

        if (mouse.Flags.HasFlag (MouseFlags.LeftButtonDoubleClicked))
        {
            SelectWordAtOffset (MousePositionToOffset (pos));

            return true;
        }

        // Drag: left button held while position changes. Tested before the plain-press check
        // because PositionReport+LeftButtonPressed also satisfies it.
        if (mouse.Flags.FastHasFlags (MouseFlags.LeftButtonPressed | MouseFlags.PositionReport))
        {
            // A Ctrl-modified drag is never a primary move — it's part of a Ctrl+Click gesture.
            // Some terminals emit PositionReport+Ctrl before the matching LeftButtonPressed+Ctrl;
            // swallowing it here keeps the pre-press report from hijacking the primary caret.
            if (mouse.Flags.HasFlag (MouseFlags.Ctrl))
            {
                return true;
            }

            switch (_dragMode)
            {
                case DragMode.ColumnCarets:
                    SetVerticalCaretsFromViewRows (_columnDragAnchor.Y, pos.Y, _columnDragAnchor.X, pos.X);

                    return true;

                case DragMode.AddCaret:
                    return true;

                case DragMode.Select:
                default:
                    if (!_mousePressActive || (!_mouseDragStarted && pos == _mousePressPosition))
                    {
                        return true;
                    }

                    ExtendMouseDrag (pos);

                    return true;
            }
        }

        // Press: focus, then classify the gesture by modifier.
        if (mouse.Flags.HasFlag (MouseFlags.LeftButtonPressed))
        {
            if (CanFocus && !HasFocus)
            {
                SetFocus ();
            }

            var ctrl = mouse.Flags.HasFlag (MouseFlags.Ctrl);
            var alt = mouse.Flags.HasFlag (MouseFlags.Alt);
            _mousePressPosition = pos;
            _mouseDragAnchorOffset = null;
            _mouseDragStarted = false;
            _mousePressActive = true;

            // Alt (not VS Code's Shift+Alt): Windows Terminal eats Shift+drag for its own
            // forced/block selection while the app has mouse mode on, so Shift+Alt+drag never
            // reaches the editor there. Alt+drag is forwarded. See DEC-006 / TG#4888.
            if (alt)
            {
                _dragMode = DragMode.ColumnCarets;
                _columnDragAnchor = pos;
                SetVerticalCaretsFromViewRows (pos.Y, pos.Y, pos.X, pos.X);
            }
            else if (ctrl)
            {
                _dragMode = DragMode.AddCaret;
                ToggleCaretAt (MousePositionToOffset (pos));
            }
            else if (shift)
            {
                _dragMode = DragMode.Select;
                ExtendCaretTo (MousePositionToOffset (pos));
            }
            else
            {
                _dragMode = DragMode.Select;

                // Resolve the drag anchor now: placing the caret below can scroll the viewport.
                _mouseDragAnchorOffset = MousePositionToOffset (pos, true);
                ClearAdditionalCarets ();
                ClearSelection ();
                CaretOffset = MousePositionToOffset (pos);
            }

            // Grab the mouse so subsequent drag/release events route here even if the cursor leaves
            // this view's bounds — TG's default routing only delivers events to the view under the
            // pointer, which would break the drag gesture mid-stroke.
            App?.Mouse.GrabMouse (this);

            return true;
        }

        // Release: end the drag-grab so other views start receiving events again.
        if (!mouse.Flags.HasFlag (MouseFlags.LeftButtonReleased))
        {
            return false;
        }

        _dragMode = DragMode.Select;
        _mousePressActive = false;
        _mouseDragAnchorOffset = null;
        _mouseDragStarted = false;
        App?.Mouse.UngrabMouse ();

        return true;
    }

    /// <summary>
    ///     Extends the selection to <paramref name="pos" /> using the same rule as Terminal.Gui's
    ///     <c>TextField</c>: unlike a click, both ends of a drag resolve the second cell of a wide
    ///     grapheme to its trailing edge, so moving between its two cells selects it.
    /// </summary>
    private void ExtendMouseDrag (Point pos)
    {
        var hadSelection = HasSelection;
        (int start, int end) before = SelectionTuple ();
        var offset = MousePositionToOffset (pos, true);

        if (!_mouseDragStarted && _mouseDragAnchorOffset is { } anchorOffset)
        {
            _selectionAnchor = CreateSelectionAnchor (Math.Min (anchorOffset, _document!.TextLength));
        }

        _mouseDragStarted = true;
        EnsureSelectionAnchor ();
        SetCaretOffset (offset, true, IsPastWrappedRow (pos, offset));
        RefreshSelectionAnchorMovement ();

        // The first report can move the caret onto the anchor without selecting anything.
        if (hadSelection || HasSelection)
        {
            RaiseSelectionChangedIfMoved (before);
        }

        SetNeedsDraw ();
    }

    /// <summary>
    ///     Whether <paramref name="offset" />, resolved from <paramref name="viewPos" />, is the end of a
    ///     wrapped row and therefore also the start of the row below the pointer.
    /// </summary>
    private bool IsPastWrappedRow (Point viewPos, int offset)
    {
        if (!WordWrap)
        {
            return false;
        }

        var row = Math.Clamp (Viewport.Y + viewPos.Y, 0, Math.Max (0, GetWrapMap ().Count - 1));

        return GetWrapRowForOffset (offset) > row;
    }

    /// <summary>
    ///     Converts a viewport-relative <see cref="Point" /> into a clamped document offset. Mouse events
    ///     past the end of a line snap to that line's end; clicks below the last line snap to the last line.
    ///     The second cell of a wide grapheme resolves to its leading edge unless
    ///     <paramref name="preferTrailingAtMidpoint" /> is <see langword="true" />.
    /// </summary>
    private int MousePositionToOffset (Point viewPos, bool preferTrailingAtMidpoint = false)
    {
        if (_document is null || _document.LineCount == 0)
        {
            return 0;
        }

        var col = Math.Max (0, Viewport.X + viewPos.X);

        if (WordWrap)
        {
            return MousePositionToOffsetWrapped (viewPos, col, preferTrailingAtMidpoint);
        }

        if (!Multiline)
        {
            return MousePositionToOffsetFlat (col, preferTrailingAtMidpoint);
        }

        // Map viewport row to document line via visible-line list (respects folding).
        List<int> visibleLines = GetVisibleLineNumbers ();
        var visibleIndex = Math.Clamp (Viewport.Y + viewPos.Y, 0, visibleLines.Count - 1);
        var lineNumber = visibleLines[visibleIndex];
        DocumentLine line = _document.GetLineByNumber (lineNumber);
        var colInLine = GetOrBuildDefaultVisualLine (line).GetRelativeOffset (col, preferTrailingAtMidpoint);

        return line.Offset + colInLine;
    }

    /// <summary>
    ///     Single-line flat mode: resolves a flat visual column to a document offset by walking
    ///     visible lines and their newline glyphs. Ensures clicks on the ⏎ glyph snap to the
    ///     start of the delimiter (end of line text).
    /// </summary>
    private int MousePositionToOffsetFlat (int flatCol, bool preferTrailingAtMidpoint)
    {
        List<int> visibleLines = GetVisibleLineNumbers ();
        var accumulatedCol = 0;

        for (var idx = 0; idx < visibleLines.Count; idx++)
        {
            DocumentLine line = _document!.GetLineByNumber (visibleLines[idx]);
            CellVisualLine lineVisual = GetOrBuildDefaultVisualLine (line);
            var lineVisualEnd = accumulatedCol + lineVisual.VisualLength;

            if (flatCol < lineVisualEnd || idx == visibleLines.Count - 1)
            {
                // The click is within this line's visual span (or this is the last line).
                var colInLine = lineVisual.GetRelativeOffset (flatCol - accumulatedCol, preferTrailingAtMidpoint);

                return line.Offset + colInLine;
            }

            // Check if the click is on the newline glyph (1 cell after the line's visual end).
            if (flatCol < lineVisualEnd + 1)
            {
                // Snap to end of line text (before the delimiter) — the caret sits before the ⏎.
                return line.Offset + line.Length;
            }

            accumulatedCol = lineVisualEnd + 1; // line visual length + 1 for the ⏎ glyph
        }

        return _document!.TextLength;
    }

    /// <summary>
    ///     Word-wrap-aware variant of <see cref="MousePositionToOffset" />. Uses the wrap map to
    ///     resolve the visual row to a specific segment within a document line, then computes the
    ///     offset within that segment.
    /// </summary>
    private int MousePositionToOffsetWrapped (Point viewPos, int col, bool preferTrailingAtMidpoint)
    {
        List<WrapMapEntry> map = GetWrapMap ();

        if (map.Count == 0)
        {
            return 0;
        }

        var visibleIndex = Math.Clamp (Viewport.Y + viewPos.Y, 0, map.Count - 1);
        WrapMapEntry entry = map[visibleIndex];
        DocumentLine line = _document!.GetLineByNumber (entry.LineNumber);
        var text = _document.GetText (line);
        IReadOnlyList<WrapSegment> segments =
            WordWrapStrategy.ComputeSegments (text, GetWrapColumn (), IndentationSize);
        WrapSegment seg = segments[entry.SegmentIndex];
        var segText = text.Substring (seg.StartOffset, seg.Length);

        // Build a visual line for just this segment so GetRelativeOffset works on segment-local columns.
        // GetRelativeOffset returns an offset relative to DocumentLine.Offset (already includes
        // seg.StartOffset), and falls back to DocumentLine.Length for past-end clicks — clamp to
        // the segment boundary instead.
        CellVisualLine visualLine = BuildVisualLineForSegment (line, seg.StartOffset, segText);
        var offsetInLine = Math.Min (
            visualLine.GetRelativeOffset (col, preferTrailingAtMidpoint),
            seg.StartOffset + seg.Length);

        return line.Offset + offsetInLine;
    }

    // Shared geometry for drawing and hit-testing wrapped segments.
    private CellVisualLine BuildVisualLineForSegment (
        DocumentLine documentLine,
        int segmentStartOffset,
        string segmentText,
        Attribute attribute = default)
    {
        CellVisualLine visualLine = new (documentLine);
        var documentOffset = documentLine.Offset + segmentStartOffset;
        var visualColumn = 0;

        foreach (var grapheme in GraphemeHelper.GetGraphemes (segmentText))
        {
            if (grapheme == "\t")
            {
                var width = VisualLineBuilder.GetTabExpansionWidth (visualColumn, IndentationSize);
                visualLine.AddElement (new TabElement (documentOffset, visualColumn, width, ShowTabs, attribute));
                visualColumn += width;
            }
            else
            {
                TextRunElement element = new (documentOffset, grapheme.Length, visualColumn, grapheme, attribute);
                visualLine.AddElement (element);
                visualColumn += element.VisualLength;
            }

            documentOffset += grapheme.Length;
        }

        return visualLine;
    }

    /// <summary>
    ///     Which gesture the in-progress left-button drag belongs to. One state instead of a set
    ///     of fighting "suppress…UntilRelease" booleans: the press classifies the gesture, every
    ///     subsequent drag/release event dispatches on it. Reset to <see cref="DragMode.Select" />
    ///     (the neutral default) on release.
    /// </summary>
    private enum DragMode
    {
        /// <summary>Plain or Shift drag: extend the primary selection to the drag point.</summary>
        Select,

        /// <summary>Ctrl+Click add-caret: swallow drag events so they don't move the primary.</summary>
        AddCaret,

        /// <summary>
        ///     Alt drag: build a vertical column of carets from press row to drag row. Alt (not
        ///     VS Code's Shift+Alt) because Windows Terminal reserves Shift+drag for its own
        ///     forced/block text selection while an app has mouse mode on — see
        ///     specs/decisions.md DEC-006 and tui-cs/Terminal.Gui#4888.
        /// </summary>
        ColumnCarets
    }
}

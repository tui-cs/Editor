// Claude - claude-opus-5-6

using Terminal.Gui.Editor.Document;
using Terminal.Gui.Editor.IntegrationTests.Testing;
using Terminal.Gui.Input;
using Terminal.Gui.Testing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace Terminal.Gui.Editor.IntegrationTests;

/// <summary>Tests for <see cref="Editor.TabKeyAddsTab" /> (issue #299).</summary>
public class EditorTabKeyAddsTabTests
{
    private const string TwoIndentedLines = "\tone\n\ttwo";

    private static readonly InputInjectionOptions Direct = new () { Mode = InputInjectionMode.Direct };

    [Fact]
    public async Task Default_Is_True_And_Tab_Keys_Edit ()
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost ("abc"));
        Editor editor = fx.Top.Editor;
        editor.SetFocus ();

        Assert.True (editor.TabKeyAddsTab);

        fx.Injector.InjectKey (Key.Tab, Direct);
        Assert.Equal ("\tabc", editor.Document!.Text);

        fx.Injector.InjectKey (Key.Tab.WithShift, Direct);
        Assert.Equal ("abc", editor.Document.Text);
        Assert.True (editor.HasFocus);
    }

    [Theory]
    [InlineData (true, false)]
    [InlineData (true, true)]
    [InlineData (false, false)]
    [InlineData (false, true)]
    public async Task False_Tab_Keys_Move_Focus (bool multiline, bool readOnly)
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost (TwoIndentedLines));
        Editor editor = fx.Top.Editor;
        editor.Multiline = multiline;
        editor.ReadOnly = readOnly;
        editor.TabKeyAddsTab = false;

        editor.SetFocus ();
        fx.Injector.InjectKey (Key.Tab, Direct);
        Assert.True (fx.Top.Next.HasFocus);

        editor.SetFocus ();
        fx.Injector.InjectKey (Key.Tab.WithShift, Direct);
        Assert.True (fx.Top.Previous.HasFocus);

        Assert.Equal (TwoIndentedLines, editor.Document!.Text);
    }

    [Fact]
    public async Task False_Selection_Is_Not_Edited ()
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost (TwoIndentedLines));
        Editor editor = fx.Top.Editor;
        editor.TabKeyAddsTab = false;
        editor.SetFocus ();
        editor.SelectAll ();

        fx.Injector.InjectKey (Key.Tab, Direct);

        Assert.True (fx.Top.Next.HasFocus);
        Assert.Equal (TwoIndentedLines, editor.Document!.Text);
    }

    [Fact]
    public async Task False_Multiple_Carets_Are_Not_Edited ()
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost (TwoIndentedLines));
        Editor editor = fx.Top.Editor;
        editor.TabKeyAddsTab = false;
        editor.SetFocus ();
        editor.CaretOffset = 1;
        editor.ToggleCaretAt (6);
        Assert.True (editor.HasMultipleCarets);

        fx.Injector.InjectKey (Key.Tab.WithShift, Direct);

        Assert.True (fx.Top.Previous.HasFocus);
        Assert.Equal (TwoIndentedLines, editor.Document!.Text);
    }

    [Fact]
    public async Task False_Commands_Still_Edit_When_Invoked_Or_Bound_To_Other_Keys ()
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost ("abc"));
        Editor editor = fx.Top.Editor;
        editor.TabKeyAddsTab = false;
        editor.KeyBindings.Add (Key.F8, Command.InsertTab);
        editor.SetFocus ();

        fx.Injector.InjectKey (Key.F8, Direct);
        Assert.Equal ("\tabc", editor.Document!.Text);

        editor.InvokeCommand (Command.Unindent);
        Assert.Equal ("abc", editor.Document.Text);
    }

    [Fact]
    public async Task Setting_Back_To_True_Restores_Editing ()
    {
        await using AppFixture<FocusHost> fx = new (() => new FocusHost ("abc"));
        Editor editor = fx.Top.Editor;
        editor.TabKeyAddsTab = false;
        editor.TabKeyAddsTab = true;
        editor.SetFocus ();

        fx.Injector.InjectKey (Key.Tab, Direct);

        Assert.Equal ("\tabc", editor.Document!.Text);
        Assert.True (editor.HasFocus);
    }

    private sealed class FocusHost : Window
    {
        public FocusHost (string text)
        {
            Previous = new TextField { Width = 10 };
            Editor = new Editor { Document = new TextDocument (text), Y = 1, Width = Dim.Fill (), Height = 3 };
            Next = new TextField { Y = 5, Width = 10 };
            Add (Previous, Editor, Next);
        }

        public Editor Editor { get; }
        public TextField Next { get; }
        public TextField Previous { get; }
    }
}

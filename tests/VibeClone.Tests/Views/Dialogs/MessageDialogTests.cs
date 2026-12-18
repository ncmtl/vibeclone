using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Views.Dialogs;

namespace VibeClone.Tests.Views.Dialogs;

// Headless UI tests: the dialog is opened on top of a real (headless) owner window, then answered
// with its buttons, the keyboard or by closing it.
public class MessageDialogTests
{
    private readonly Window _owner;

    public MessageDialogTests()
    {
        _owner = new Window { Width = 800, Height = 600 };
        _owner.Show();
    }

    /// <summary>Opens the dialog and returns it with the pending answer.</summary>
    private (MessageDialog Dialog, Task<bool> Answer) Open(string primaryText = "OK", string? secondaryText = null)
    {
        var answer = MessageDialog.ShowAsync(_owner, "Titre du message", "Texte du message", primaryText, secondaryText);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.IsType<MessageDialog>(Assert.Single(_owner.OwnedWindows));
        return (dialog, answer);
    }

    /// <summary>Lets the dialog close and returns its answer.</summary>
    private static bool AnswerOf(Task<bool> answer)
    {
        Dispatcher.UIThread.RunJobs();
        Assert.True(answer.IsCompleted, "The dialog is still open.");
        return answer.Result;
    }

    private static T Control<T>(Window dialog, string name) where T : Control => dialog.FindControl<T>(name)!;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // ------------------------------------------------------------------ Content

    [AvaloniaFact]
    public void ShowsHeadingMessageAndButtonTexts()
    {
        var (dialog, _) = Open("Quitter sans enregistrer", "Annuler");

        Assert.Equal("Titre du message", Control<TextBlock>(dialog, "lblHeading").Text);
        Assert.Equal("Texte du message", Control<SelectableTextBlock>(dialog, "lblMessage").Text);
        Assert.Equal("Quitter sans enregistrer", Control<Button>(dialog, "btnPrimary").Content);
        Assert.Equal("Annuler", Control<Button>(dialog, "btnSecondary").Content);
        Assert.True(Control<Button>(dialog, "btnSecondary").IsVisible);
        Assert.True(dialog.IsVisible);
    }

    [AvaloniaFact]
    public void NoSecondaryText_SecondaryButtonHidden()
    {
        var (dialog, _) = Open();

        Assert.Equal("OK", Control<Button>(dialog, "btnPrimary").Content);
        Assert.False(Control<Button>(dialog, "btnSecondary").IsVisible);
    }

    // ------------------------------------------------------------------ Answers

    [AvaloniaFact]
    public void PrimaryButton_True()
    {
        var (dialog, answer) = Open("Oui", "Non");

        Click(Control<Button>(dialog, "btnPrimary"));

        Assert.True(AnswerOf(answer));
        Assert.Empty(_owner.OwnedWindows);
    }

    [AvaloniaFact]
    public void SecondaryButton_False()
    {
        var (dialog, answer) = Open("Oui", "Non");

        Click(Control<Button>(dialog, "btnSecondary"));

        Assert.False(AnswerOf(answer));
    }

    [AvaloniaFact]
    public void Enter_True()
    {
        var (dialog, answer) = Open("Oui", "Non");

        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        Assert.True(AnswerOf(answer));
    }

    [AvaloniaFact]
    public void Escape_False()
    {
        var (dialog, answer) = Open("Oui", "Non");

        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.False(AnswerOf(answer));
    }

    [AvaloniaFact]
    public void Escape_WithoutSecondaryButton_False()
    {
        var (dialog, answer) = Open();

        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.False(AnswerOf(answer));
    }

    [AvaloniaFact]
    public void WindowClosed_False()
    {
        var (dialog, answer) = Open("Oui", "Non");

        dialog.Close();

        Assert.False(AnswerOf(answer));
    }
}

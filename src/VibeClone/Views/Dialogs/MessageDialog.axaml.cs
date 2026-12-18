using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace VibeClone.Views.Dialogs;

/// <summary>Modal message box with a primary button and, optionally, a secondary button.</summary>
public partial class MessageDialog : Window
{
    public MessageDialog()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Shows the message on top of <paramref name="owner"/>.
    /// Returns true if the user clicked the primary button, false otherwise (secondary button, Escape, close).
    /// </summary>
    public static async Task<bool> ShowAsync(Window owner, string heading, string message,
        string primaryText = "OK", string? secondaryText = null)
    {
        var dialog = new MessageDialog();
        dialog.lblHeading.Text = heading;
        dialog.lblMessage.Text = message;
        dialog.btnPrimary.Content = primaryText;
        dialog.btnSecondary.Content = secondaryText;
        dialog.btnSecondary.IsVisible = secondaryText is not null;
        return await dialog.ShowDialog<bool>(owner);
    }

    // Escape answers false even without a secondary button (IsCancel would not work on a hidden button).
    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close(false);
    }

    private void btnPrimary_Click(object? sender, RoutedEventArgs e) => Close(true);

    private void btnSecondary_Click(object? sender, RoutedEventArgs e) => Close(false);
}

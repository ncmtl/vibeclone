using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using VibeClone.Localization;
using VibeClone.Services.Settings;
using VibeClone.Views.Dialogs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Views;

// Shell: only the window (size, title, Mica, title bar). The content lives in MainView.
public partial class MainWindow : Window
{
    // Minimize, maximize, close (see TitleBarDecorations in the .axaml)
    private const int CaptionButtonCount = 3;

    // The user agreed to quit even though saving failed.
    private bool _closeWithoutSaving;

    // Closing while jobs run: the question is asked (or the runs are ending), then the user agreed to stop them.
    private bool _stoppingRuns;
    private bool _runsStopped;

    // Position, size and mode of the window, saved on close to reopen it the same way (see MainWindowPlacement).
    private readonly MainWindowPlacement _placement;

    public MainWindow()
    {
        InitializeComponent();
        UpdateCaptionInset();
        _placement = RestorePlacement();
        PositionChanged += (_, _) => TrackPlacement();
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        TrackPlacement();
        await ctlMain.OnWindowOpenedAsync();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (ctlMain.HasRuns && !_runsStopped)
        {
            if (e.CloseReason == WindowCloseReason.OSShutdown)
            {
                ctlMain.StopRuns(); // no time to ask
            }
            else
            {
                e.Cancel = true;
                await StopRunsThenCloseAsync();
                return;
            }
        }

        if (_closeWithoutSaving || ctlMain.TrySaveAll(out var error))
        {
            ctlMain.CancelPreviews(); // rclone would go on alone
            ctlMain.SaveWindowPlacement(_placement.Capture());
            // An update downloaded in the background is installed once VibeClone has quit
            ctlMain.InstallUpdateOnExit();
            return;
        }

        // Saving failed: keep the window open and ask what to do.
        e.Cancel = true;
        _runsStopped = false; // the window may stay open: ask again about later runs
        var (heading, message) = StorageMessages.JobsNotSavedOnClose(error);
        var quit = await MessageDialog.ShowAsync(this, heading, message, Strings.Window_QuitWithoutSaving, Strings.Common_Cancel);
        if (!quit) return;
        _closeWithoutSaving = true;
        Close();
    }

    private async Task StopRunsThenCloseAsync()
    {
        if (_stoppingRuns) return;
        _stoppingRuns = true;
        try
        {
            _runsStopped = await ctlMain.ConfirmStopRunsAsync();
        }
        finally
        {
            _stoppingRuns = false;
        }
        if (_runsStopped) Close();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExtendedIntoWindowDecorationsProperty)
            UpdateCaptionInset();
        else if (change.Property == ClientSizeProperty || change.Property == WindowStateProperty)
            TrackPlacement();
    }

    /// <summary>
    /// Opens the window as it was at the last close (size, position if still on a screen, maximized or full screen);
    /// the size and place of the .axaml (centered) the first time.
    /// </summary>
    private MainWindowPlacement RestorePlacement()
    {
        if (ctlMain.SavedWindowPlacement is not { } saved) return new MainWindowPlacement(Position, new Size(Width, Height));

        // The primary screen first: the window is centered on it when its saved place is on no screen
        var screens = Screens.All.OrderByDescending(s => s.IsPrimary).Select(s => new ScreenArea(s.WorkingArea, s.Scaling)).ToList();
        var (position, size) = MainWindowPlacement.Fit(saved, screens, new Size(MinWidth, MinHeight));
        Width = size.Width;
        Height = size.Height;
        if (position is { } p)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = p;
        }
        WindowState = saved.Mode switch
        {
            WindowMode.Maximized => WindowState.Maximized,
            WindowMode.FullScreen => WindowState.FullScreen,
            _ => WindowState.Normal,
        };
        return new MainWindowPlacement(position ?? Position, size);
    }

    /// <summary>
    /// Records the window's state, position and size a moment later, once the window is done changing: when it is
    /// maximized, its position and size change before its state does, they must not be taken for the normal ones.
    /// Called before the constructor ends too (property changes of InitializeComponent): nothing to track yet.
    /// </summary>
    private void TrackPlacement()
    {
        if (_placement is null) return;
        Dispatcher.UIThread.Post(() => _placement.Track(WindowState, Position, ClientSize), DispatcherPriority.Background);
    }

    // The content extends into the title bar: the details header must leave room for the system buttons.
    private void UpdateCaptionInset()
    {
        if (ctlMain is null) return;
        var buttonWidth = this.TryFindResource("CaptionButtonWidth", out var value) && value is double w ? w : 46;
        ctlMain.SetCaptionInset(IsExtendedIntoWindowDecorations ? CaptionButtonCount * buttonWidth : 0);
    }
}

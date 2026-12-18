using System;
using System.Reactive;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace VibeClone.Views.Main;

/// <summary>Empty state of the right panel: no job selected.</summary>
public partial class NoJobView : UserControl
{
    private readonly Subject<Unit> _newJobRequested = new();

    /// <summary>The user clicked "Create a job".</summary>
    public IObservable<Unit> NewJobRequested => _newJobRequested;

    public NoJobView()
    {
        InitializeComponent();
    }

    private void btnCreateJob_Click(object? sender, RoutedEventArgs e) => _newJobRequested.OnNext(Unit.Default);
}

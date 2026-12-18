using System.Collections.Generic;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// Actions asked for with a row's buttons: the files concerned (the file itself, or the changed files of a folder),
/// and the button clicked; null direction: put back their default actions (right-click menu).
/// </summary>
public sealed record CompareActionRequest(IReadOnlyList<CompareEntry> Files, ActionDirection? Direction);

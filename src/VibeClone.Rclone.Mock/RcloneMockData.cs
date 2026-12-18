using System;
using System.Collections.Generic;
using System.Linq;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Mock;

/// <summary>
/// Comparison returned by the simulated rclone (<see cref="RcloneMock"/>): a small hand-written set of files covering
/// every state, plus a generated "Photos" folder of about a thousand files to try the virtualized list. Dates are
/// relative to the given time, so "il y a 2 j" stays true.
/// </summary>
public static class RcloneMockData
{
    /// <summary>Folders and files per folder of the generated "Photos" folder: 10 × 110 = 1 100 files (1 111 rows with the folders).</summary>
    public const int PhotoFolders = 10;
    public const int PhotosPerFolder = 110;

    /// <summary>Comparison of the preview: the small set, empty folders and the generated photos.</summary>
    public static List<CompareItem> ForPreview(DateTime now) =>
        [.. Small(now), .. EmptyFolders(), .. Videos(now), .. Photos(now, PhotoFolders, PhotosPerFolder)];

    /// <summary>Folders without any file, as rclone lists them: one in the source only, one in the destination only, one on both sides.</summary>
    public static List<CompareItem> EmptyFolders() =>
    [
        CompareItem.Folder("Projets/Nouveau projet", onLeft: true, onRight: false),
        CompareItem.Folder("Archives 2020", onLeft: false, onRight: true),
        CompareItem.Folder("Factures/À classer", onLeft: true, onRight: true),
    ];

    /// <summary>
    /// Large videos, new in the source: their copy takes a few seconds of a simulated run, long enough to show the
    /// progress bar of a slow transfer on their row.
    /// </summary>
    public static List<CompareItem> Videos(DateTime now) =>
    [
        File(now, "Vidéos/vacances-2026.mp4", CompareState.LeftOnly, 1_400_000_000, 3),
        File(now, "Vidéos/anniversaire.mov", CompareState.LeftOnly, 650_000_000, 10),
    ];

    /// <summary>Hand-written files, one example of every state (the grid's tests rely on it).</summary>
    public static List<CompareItem> Small(DateTime now) =>
    [
        File(now, "Factures/2025/facture-2025-01.pdf", CompareState.Equal, 240_000, 330),
        File(now, "Factures/2025/facture-2025-02.pdf", CompareState.Equal, 236_000, 300),
        File(now, "Factures/2025/facture-2025-03.pdf", CompareState.Equal, 251_000, 270),
        File(now, "Factures/2026/facture-octobre.pdf", CompareState.Equal, 247_000, 50),
        File(now, "Factures/2026/facture-novembre.pdf", CompareState.LeftOnly, 248_000, 6),
        File(now, "Factures/2026/facture-decembre.pdf", CompareState.LeftOnly, 251_000, 1),
        File(now, "Projets/VibeClone/maquette.png", CompareState.LeftOnly, 1_240_000, 0.1),
        File(now, "Projets/VibeClone/notes.md", CompareState.LeftNewer, 14_200, 0.3),
        File(now, "Projets/VibeClone/README.md", CompareState.Equal, 3_100, 20),
        File(now, "Projets/ancien-projet.zip", CompareState.RightOnly, 48_500_000, 400),
        File(now, "Notes/réunions.md", CompareState.RightNewer, 12_400, 2),
        File(now, "Notes/todo.txt", CompareState.Conflict, 2_300, 0.5),
        File(now, "Notes/idées.md", CompareState.Equal, 5_600, 40),
        File(now, "Ancien/brouillon-v1.docx", CompareState.RightOnly, 45_000, 600),
        File(now, "Ancien/brouillon-v2.docx", CompareState.RightOnly, 52_000, 580),
        File(now, "Budget 2026.xlsx", CompareState.LeftNewer, 86_000, 1),
        File(now, "CV.pdf", CompareState.Equal, 180_000, 90),
        File(now, "Photo identité.jpg", CompareState.Equal, 2_400_000, 200),
    ];

    /// <summary>
    /// "Photos" folder with one subfolder per year ("Vacances 2016", …, the last one this year), each holding
    /// IMG_0001.jpg and on, 2 to 6 MB. States follow a fixed pattern so the result is the same on every run: one photo
    /// in ten equal (hidden by default), the others mostly new in the source, some edited, some only in the
    /// destination, one conflict per folder.
    /// </summary>
    public static IEnumerable<CompareItem> Photos(DateTime now, int folders, int photosPerFolder) =>
        Enumerable.Range(now.Year - folders + 1, folders).SelectMany(year =>
            Enumerable.Range(1, photosPerFolder).Select(i =>
            {
                var state = i == photosPerFolder / 2 ? CompareState.Conflict : (i % 10) switch
                {
                    0 => CompareState.Equal,
                    6 or 7 => CompareState.LeftNewer,
                    8 => CompareState.RightOnly,
                    9 => CompareState.RightNewer,
                    _ => CompareState.LeftOnly,
                };
                var size = 2_000_000 + i * 37_123L % 4_000_000;
                return File(now, $"Photos/Vacances {year}/IMG_{i:0000}.jpg", state, size, (now.Year - year) * 365 + 30 + i * 0.25);
            }));

    /// <summary>A file in the given state: sizes and dates on the side(s) where it exists, the newer side being more recent.</summary>
    private static CompareItem File(DateTime now, string path, CompareState state, long size, double ageDays)
    {
        var date = now.AddDays(-ageDays);
        return state switch
        {
            CompareState.Equal => new(path, state, size, date, size, date),
            CompareState.LeftOnly => new(path, state, LeftSize: size, LeftDate: date),
            CompareState.RightOnly => new(path, state, RightSize: size, RightDate: date),
            CompareState.LeftNewer => new(path, state, size, date, size * 9 / 10, date.AddDays(-12)),
            CompareState.RightNewer => new(path, state, size * 9 / 10, date.AddDays(-5), size, date),
            _ => new(path, state, size, date, size + 2048, date.AddHours(-3)),
        };
    }
}

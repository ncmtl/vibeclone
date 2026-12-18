using System.IO;
using VibeClone.Localization;

namespace VibeClone.Services.Jobs;

/// <summary>
/// A data file was written by a newer version of VibeClone. It is left untouched: reading it partially
/// and saving would lose what this version does not understand.
/// </summary>
public class FileTooNewException(string path, int version)
    : IOException(string.Format(Strings.Storage_FileTooNew, Path.GetFileName(path), version))
{
    public string FilePath { get; } = path;
    public int Version { get; } = version;
}

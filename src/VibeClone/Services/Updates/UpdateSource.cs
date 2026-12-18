using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace VibeClone.Services.Updates;

/// <summary>
/// Where the updates are published: a GitHub or Forgejo (Gitea) repository whose releases hold the Velopack packages, or a
/// local or network folder holding them. Its address is set at build time (<c>dotnet publish -p:UpdateAddress=…</c>, see
/// tools/Publish.cs, --upload) and stored in the assembly's metadata.
/// </summary>
public static class UpdateSource
{
    /// <summary>Key of the assembly metadata holding the address.</summary>
    public const string MetadataKey = "UpdateAddress";

    /// <summary>
    /// The address in a usable form: the full path of a folder, or an http(s) URL with at least an owner and a repository,
    /// without the trailing "/" or ".git" (a clone address works too); null if <paramref name="value"/> is empty or neither.
    /// </summary>
    public static string? Normalize(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (IsFolder(text)) return Path.TrimEndingDirectorySeparator(text);

        text = text.TrimEnd('/');
        if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) text = text[..^4].TrimEnd('/');
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return null;
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return null;
        // At least an owner and a repository
        if (uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Length < 2) return null;
        return text;
    }

    /// <summary>The address is a folder (\\server\share\…, D:\…) rather than a repository.</summary>
    public static bool IsFolder(string address) => Path.IsPathFullyQualified(address);

    /// <summary>The repository is on GitHub; any other one is taken for a Forgejo (or Gitea) repository.</summary>
    public static bool IsGitHub(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>The address stored in <paramref name="assembly"/> at build time; null if none (or not valid).</summary>
    public static string? FromAssembly(Assembly assembly) =>
        Normalize(assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == MetadataKey)?.Value);
}

// Builds a VibeClone release with Velopack: installer, portable zip and update packages, optionally published on GitHub,
// on a Forgejo server or in a folder (see docs/build-and-publish.md):
//
//     dotnet run tools/Publish.cs -- [--version 1.0.0 | --bump patch|minor|major] [--upload <address>]
//
// Builds for the system it runs on: Windows, or macOS (vpk can only build Mac packages on a Mac). Each has its own Velopack
// channel (win, osx-arm64, osx-x64), hence its own packages and index: the same version can be published from both, the
// second one is added to the release of the first one.
//
// --upload: where to publish, and where the application built looks for its updates: a GitHub repository, a Forgejo or
// Gitea one (any other http(s) address), or a local or network folder. Always given, so nothing is published in the wrong
// place by mistake. Without it, nothing is published and the application built never looks for updates: to try it.
//
// 1. downloads the latest release from there (if any): it gives the last published version, from which the next
//    one is computed when --version is not given, and lets vpk build a delta package against it;
// 2. dotnet publish (Release, self-contained), with the version and the update address built in;
// 3. vpk pack: artifacts/releases/ holds the installer (Setup.exe or .pkg), the portable zip, the .nupkg packages and
//    releases.<channel>.json (read by the installed applications to find updates);
// 4. creates the release v<version> on the repository (vpk upload github or gitea), or copies these files
//    to the folder (vpk upload local).
//
// rclone is not shipped: the application finds the one installed by the user (path set in Settings, else the PATH).
// Requires vpk, the Velopack command line tool, of the same version as the Velopack package of src/VibeClone.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

const string PackId = "VibeClone";
const string Help = """
    Builds a VibeClone version for this system (Windows or macOS): installer, portable zip and update packages
    (artifacts/releases).

    dotnet run tools/Publish.cs -- [options]

      --version <version>          Version to publish: 1.2.0 or 1.3.0-beta.1 (default: computed, see --bump);
                                   to complete a version already published for the other system, give its number
      --bump patch|minor|major     Number to increase in the last published version (default: patch)
      --upload <address>           Publishes the version at this address, where the application will look for its
                                   updates: GitHub repository (https://github.com/owner/repository), Forgejo
                                   repository, or local or network folder (\\nas\share\vibeclone). Access token in
                                   the GITHUB_TOKEN or FORGEJO_TOKEN variable, not needed for a folder.
                                   Without this option: nothing is published, a trial build without updates
      --help                       Shows this help
    """;

var root = Path.GetDirectoryName((string)AppContext.GetData("EntryPointFileDirectoryPath")!)!;
var project = Path.Combine(root, "src", "VibeClone", "VibeClone.csproj");
var publishFolder = Path.Combine(root, "artifacts", "publish");
var releasesFolder = Path.Combine(root, "artifacts", "releases");

try
{
    if (args.Contains("--help"))
    {
        Console.WriteLine(Help);
        return 0;
    }
    Publish(ParseOptions(args));
    return 0;
}
catch (PublishException ex)
{
    WriteLine(ex.Message, ConsoleColor.Red);
    return 1;
}

void Publish(Options options)
{
    var platform = CurrentPlatform();
    if (options.To is null) Warn("Without --upload, nothing is published: a trial build, which never looks for updates.");
    var toFolder = options.To is not null && Path.IsPathFullyQualified(options.To);
    var toGitHub = options.To is not null && !toFolder && new Uri(options.To).Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);
    // Each server has its own token: never sent to the other one
    var tokenVariable = toGitHub ? "GITHUB_TOKEN" : "FORGEJO_TOKEN";
    var token = Environment.GetEnvironmentVariable(tokenVariable);
    if (options.To is not null && !toFolder && string.IsNullOrEmpty(token))
        throw new PublishException($"--upload needs a {(toGitHub ? "GitHub" : "Forgejo")} access token in the {tokenVariable} variable.");
    CheckVpk();
    // Now rather than after the build: a network folder that cannot be reached
    if (toFolder) CreateTargetFolder(options.To!);
    // The end of the vpk commands: where to download from and upload to
    List<string> target = toFolder ? ["local", "--path", options.To!] : [toGitHub ? "github" : "gitea", "--repoUrl", options.To ?? ""];
    if (!toFolder && !string.IsNullOrEmpty(token)) target.AddRange(["--token", token]);

    // Emptied first: what is published is the reference. Packages left by an earlier build (a test version never uploaded)
    // would otherwise count as published releases, and vpk pack refuses a version that is not higher than theirs.
    EmptyFolder(releasesFolder);
    // (a folder without an index: nothing published there yet)
    if (options.To is not null && (!toFolder || File.Exists(Path.Combine(options.To, platform.IndexName))))
    {
        // The previous release: the last published version, and the base of the delta package; none yet (first release,
        // offline): full package only
        WriteLine("\n== Downloading the previous version (for the delta update)", ConsoleColor.Cyan);
        if (Run("vpk", [platform.Directive, "download", .. target, "--channel", platform.Channel, "--outputDir", releasesFolder]) != 0)
            Warn("Previous version not downloaded: no delta package.");
    }

    var lastPublished = GetLastPublishedVersion(platform);
    var version = ChooseVersion(options, lastPublished);
    WriteLine($"\n== Version {version} (last published: {lastPublished?.ToString() ?? "none"})", ConsoleColor.Green);

    EmptyFolder(publishFolder);
    List<string> publish = ["publish", project, "-c", "Release", "-r", platform.Runtime, "--self-contained", "-o", publishFolder,
        $"-p:Version={version}"];
    if (options.To is not null) publish.Add($"-p:UpdateAddress={EscapeProperty(options.To)}");
    RunStep($"Publishing VibeClone {version}", "dotnet", publish);

    // On macOS, vpk signs and notarizes when its environment variables are set (VPK_SIGN_APP_IDENTITY,
    // VPK_SIGN_INSTALL_IDENTITY, VPK_NOTARY_PROFILE); otherwise macOS blocks the application once downloaded.
    RunStep("Velopack package", "vpk", [platform.Directive, "pack", "--channel", platform.Channel, "--packId", PackId, "--packVersion", version.ToString(),
        "--packDir", publishFolder, "--mainExe", platform.MainExe, "--packTitle", "VibeClone",
        "--icon", Path.Combine(root, platform.Icon), "--outputDir", releasesFolder, .. platform.PackOptions]);

    if (options.To is not null)
    {
        List<string> upload = [platform.Directive, "upload", .. target, "--channel", platform.Channel, "--outputDir", releasesFolder];
        // --merge: added to the release of this version when the other system has already published it
        if (!toFolder) upload.AddRange(["--merge", "--releaseName", $"VibeClone {version}", "--tag", $"v{version}", "--publish"]);
        RunStep($"Uploading version {version} to {options.To}", "vpk", upload);
    }

    WriteLine($"\nDone: {releasesFolder}", ConsoleColor.Green);
    foreach (var file in new DirectoryInfo(releasesFolder).GetFiles().OrderBy(f => f.Name))
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  {file.Name,-36} {file.Length / 1048576.0,8:F1} MB"));
}

static Platform CurrentPlatform()
{
    if (OperatingSystem.IsWindows())
        return new("[win]", "win-x64", "win", "VibeClone.exe", "src/VibeClone/Assets/vibeclone.ico", []);
    if (OperatingSystem.IsMacOS())
    {
        var runtime = RuntimeInformation.OSArchitecture == Architecture.X64 ? "osx-x64" : "osx-arm64";
        return new("[osx]", runtime, runtime, "VibeClone", "tools/vibeclone.icns",
            ["--runtime", runtime, "--bundleId", "io.github.ncmtl.vibeclone"]);
    }
    throw new PublishException("Publishing runs on Windows or macOS.");
}

// ------------------------------------------------------------------ Options

static Options ParseOptions(string[] args)
{
    ReleaseVersion? version = null;
    Bump? bump = null;
    string? to = null;
    for (var i = 0; i < args.Length; i++)
    {
        var option = args[i];
        switch (option)
        {
            case "--version":
                var text = Value();
                version = ReleaseVersion.TryParse(text)
                    ?? throw new PublishException($"Invalid version: {text} (expected: 1.2.0 or 1.3.0-beta.1).");
                break;
            case "--bump":
                bump = Value().ToLowerInvariant() switch
                {
                    "patch" => Bump.Patch,
                    "minor" => Bump.Minor,
                    "major" => Bump.Major,
                    var other => throw new PublishException($"Invalid --bump: {other} (expected: patch, minor or major)."),
                };
                break;
            case "--upload": to = NormalizeAddress(Value()); break;
            default: throw new PublishException($"Unknown option: {option}\n\n{Help}");
        }

        string Value() => ++i < args.Length && !args[i].StartsWith("--") ? args[i] : throw new PublishException($"Missing value after {option}.");
    }
    if (version is not null && bump is not null)
        throw new PublishException("--version and --bump cannot be used together: --bump computes the version from the last published one.");
    return new(version, bump ?? Bump.Patch, to);
}

// A folder (full path), or a repository without the trailing "/" or ".git" (a clone address works too).
static string NormalizeAddress(string value)
{
    var address = value.Trim();
    if (Path.IsPathFullyQualified(address)) return Path.TrimEndingDirectorySeparator(address);
    var url = address.TrimEnd('/');
    if (url.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) url = url[..^4];
    // Owner and repository; nothing more on GitHub, while Forgejo may be served under a sub-path
    return Regex.IsMatch(url, "^(https://github\\.com|https?://(?!github\\.com/)[^/?#]+(/[^/?#]+)*)/[^/?#]+/[^/?#]+$", RegexOptions.IgnoreCase)
        ? url
        : throw new PublishException($"Invalid address: {address} (expected: https://server/owner/repository or the full path of a folder).");
}

// ------------------------------------------------------------------ Version

// Highest version of the releases downloaded: those of this platform only; null if none.
ReleaseVersion? GetLastPublishedVersion(Platform platform)
{
    List<ReleaseVersion?> released = [];
    // The index, which vpk does not download from every kind of address, and the packages themselves
    var index = Path.Combine(releasesFolder, platform.IndexName);
    if (File.Exists(index))
    {
        using var json = JsonDocument.Parse(File.ReadAllText(index));
        released.AddRange(json.RootElement.GetProperty("Assets").EnumerateArray()
            .Select(a => ReleaseVersion.TryParse(a.GetProperty("Version").GetString())));
    }
    released.AddRange(Directory.GetFiles(releasesFolder, $"{PackId}-*-full.nupkg")
        // (VibeClone-1.2.0-full.nupkg on Windows, VibeClone-1.2.0-osx-arm64-full.nupkg on macOS)
        .Select(f => Path.GetFileName(f)[(PackId.Length + 1)..^"-full.nupkg".Length])
        .Select(v => ReleaseVersion.TryParse(v.EndsWith($"-{platform.Channel}") ? v[..^(platform.Channel.Length + 1)] : v)));
    return released.Max();
}

// Given by hand, or the next one: after the last published, else after the highest local git tag v<version>.
ReleaseVersion ChooseVersion(Options options, ReleaseVersion? lastPublished)
{
    if (options.Version is { } version)
        return lastPublished is null || version.CompareTo(lastPublished) > 0
            ? version
            : throw new PublishException($"Version {version} is not higher than the last published one ({lastPublished}).");
    var last = lastPublished ?? ReadGitTags().Select(tag => ReleaseVersion.TryParse(tag[1..])).Max();
    return last?.Next(options.Bump) ?? throw new PublishException(
        "No published version found (neither at the publishing address nor as a v<version> git tag): give the first one with --version.");
}

string[] ReadGitTags()
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo("git", ["-C", root, "tag", "--list", "v*"]) { RedirectStandardOutput = true })!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
    catch (Win32Exception)
    {
        return []; // git is not installed
    }
}

// ------------------------------------------------------------------ Processes, folders, messages

void CheckVpk()
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo("vpk", ["--help"]) { RedirectStandardOutput = true })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
    }
    catch (Win32Exception)
    {
        var version = Regex.Match(File.ReadAllText(project), "Include=\"Velopack\" Version=\"([^\"]+)\"").Groups[1].Value;
        throw new PublishException($"vpk was not found. Install it: dotnet tool install -g vpk --version {version}");
    }
}

static void RunStep(string title, string program, IEnumerable<string> arguments)
{
    WriteLine($"\n== {title}", ConsoleColor.Cyan);
    var exitCode = Run(program, arguments);
    // Not the command line: it may hold the access token
    if (exitCode != 0) throw new PublishException($"{title}: failed (code {exitCode}).");
}

// Its output goes to this console.
static int Run(string program, IEnumerable<string> arguments)
{
    using var process = Process.Start(new ProcessStartInfo(program, arguments))!;
    process.WaitForExit();
    return process.ExitCode;
}

static void CreateTargetFolder(string path)
{
    try
    {
        Directory.CreateDirectory(path);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        throw new PublishException($"Cannot access the publishing folder: {path}\n{ex.Message}");
    }
}

// The characters MSBuild would interpret in a -p: value.
static string EscapeProperty(string value) =>
    value.Replace("%", "%25").Replace(";", "%3B").Replace(",", "%2C").Replace("$", "%24").Replace("@", "%40");

static void EmptyFolder(string path)
{
    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    Directory.CreateDirectory(path);
}

static void Warn(string message) => WriteLine($"Warning: {message}", ConsoleColor.Yellow);

static void WriteLine(string message, ConsoleColor color)
{
    Console.ForegroundColor = color;
    Console.WriteLine(message);
    Console.ResetColor();
}

enum Bump { Patch, Minor, Major }

/// <param name="Directive">What vpk builds for.</param>
/// <param name="Runtime">What dotnet builds for.</param>
/// <param name="Channel">Velopack channel: an installed application only looks for the updates of its own.</param>
/// <param name="Icon">From the root of the repository.</param>
record Platform(string Directive, string Runtime, string Channel, string MainExe, string Icon, string[] PackOptions)
{
    public string IndexName => $"releases.{Channel}.json";
}

/// <param name="Version">Chosen by hand; null: computed from the last published one.</param>
/// <param name="To">Repository or folder to publish to; null: nothing published, no updates.</param>
record Options(ReleaseVersion? Version, Bump Bump, string? To);

/// <summary>Three numbers, optionally with a pre-release suffix: 1.3.0-beta.1.</summary>
partial record ReleaseVersion(Version Numbers, string? Suffix) : IComparable<ReleaseVersion>
{
    public static ReleaseVersion? TryParse(string? text)
    {
        var match = VersionRegex().Match(text ?? "");
        return match.Success && Version.TryParse(match.Groups[1].Value, out var numbers)
            ? new(numbers, match.Groups[2].Success ? match.Groups[2].Value : null)
            : null;
    }

    /// <summary>The next version; a pre-release suffix is ignored (1.3.0-beta.1 gives 1.3.1).</summary>
    public ReleaseVersion Next(Bump bump) => new(bump switch
    {
        Bump.Major => new(Numbers.Major + 1, 0, 0),
        Bump.Minor => new(Numbers.Major, Numbers.Minor + 1, 0),
        _ => new(Numbers.Major, Numbers.Minor, Numbers.Build + 1),
    }, null);

    /// <summary>By numbers, then a release above its pre-releases, these by suffix (beta.10 above beta.9).</summary>
    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        var numbers = Numbers.CompareTo(other.Numbers);
        if (numbers != 0) return numbers;
        if (Suffix is null || other.Suffix is null) return (Suffix is null).CompareTo(other.Suffix is null);
        return string.Compare(Suffix, other.Suffix, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.CompareOptions.NumericOrdering | System.Globalization.CompareOptions.IgnoreCase);
    }

    public override string ToString() => Suffix is null ? $"{Numbers}" : $"{Numbers}-{Suffix}";

    [GeneratedRegex(@"^(\d+\.\d+\.\d+)(?:-([0-9A-Za-z.-]+))?$")]
    private static partial Regex VersionRegex();
}

/// <summary>What stops the publication; the message is shown as it is.</summary>
class PublishException(string message) : Exception(message);

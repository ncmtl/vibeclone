// Builds a portable VibeClone for Windows, in a single file: artifacts/portable/VibeClone.exe, to put and start anywhere.
//
//     dotnet run tools/BuildPortableWindowsApp.cs
//
// The file holds everything but rclone (no .NET to install) and never looks for updates: to update it, git pull, run this
// again and replace the file. Jobs and settings stay in %APPDATA%\VibeClone, shared with an installed copy.
// The releases with an installer and automatic updates are built by Publish.cs.

using System.Diagnostics;

if (args.Length > 0)
{
    Console.WriteLine("Builds VibeClone.exe, portable, in a single file (artifacts/portable). No options:\n\n    dotnet run tools/BuildPortableWindowsApp.cs");
    return args is ["--help"] ? 0 : 1;
}

var root = Path.GetDirectoryName((string)AppContext.GetData("EntryPointFileDirectoryPath")!)!;
var buildFolder = Path.Combine(root, "artifacts", "portable-build");
var exe = Path.Combine(root, "artifacts", "portable", "VibeClone.exe");

Console.WriteLine("== Building VibeClone");
using (var publish = Process.Start(new ProcessStartInfo("dotnet", ["publish",
    Path.Combine(root, "src", "VibeClone", "VibeClone.csproj"), "-c", "Release", "-r", "win-x64", "--self-contained",
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true",
    "-p:DebugType=none", "-o", buildFolder]))!)
{
    publish.WaitForExit();
    if (publish.ExitCode != 0) return Fail("The build failed.");
}

try
{
    // Only the executable and its licenses: the build also leaves the debug symbols of the native libraries (100 MB)
    var folder = Path.GetDirectoryName(exe)!;
    Directory.CreateDirectory(folder);
    File.Move(Path.Combine(buildFolder, "VibeClone.exe"), exe, overwrite: true);
    foreach (var license in new[] { "LICENSE", "THIRD-PARTY-NOTICES.txt" })
        File.Move(Path.Combine(buildFolder, license), Path.Combine(folder, license), overwrite: true);
    Directory.Delete(buildFolder, recursive: true);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    return Fail($"Cannot write {exe} (is VibeClone open?): {ex.Message}");
}

Console.WriteLine($"\nDone: {exe} ({new FileInfo(exe).Length / 1048576} MB)");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine($"\n{message}");
    return 1;
}

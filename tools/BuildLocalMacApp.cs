// Builds VibeClone.app on your own Mac, for your own use: artifacts/mac/VibeClone.app, to drag to Applications.
//
//     dotnet run tools/BuildLocalMacApp.cs
//
// The application holds everything but rclone (no .NET to install) and never looks for updates: to
// update it, git pull and run this again. It is signed for this Mac only ("ad hoc", no Apple account needed): copied to
// another Mac, macOS would block it. Releases with automatic updates (Windows) are built by Publish.cs.
//
// On Windows or Linux it builds the same folder without the signature, only to check this tool: it will not start.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

if (args.Length > 0)
{
    Console.WriteLine("Builds VibeClone.app for this Mac (artifacts/mac). No options:\n\n    dotnet run tools/BuildLocalMacApp.cs");
    return args is ["--help"] ? 0 : 1;
}

var root = Path.GetDirectoryName((string)AppContext.GetData("EntryPointFileDirectoryPath")!)!;
var app = Path.Combine(root, "artifacts", "mac", "VibeClone.app");
var contents = Path.Combine(app, "Contents");
// The processor of this Mac; Apple silicon when the tool is only being checked on another system
var runtime = OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.X64 ? "osx-x64" : "osx-arm64";

Console.WriteLine($"== Building VibeClone ({runtime})");
if (Directory.Exists(app)) Directory.Delete(app, recursive: true);
// A single file: Contents/MacOS may only hold programs (codesign refuses the .dll files there)
if (!Run("dotnet", "publish", Path.Combine(root, "src", "VibeClone", "VibeClone.csproj"), "-c", "Release", "-r", runtime,
        "--self-contained", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none", "-o", Path.Combine(contents, "MacOS")))
    return Fail("The build failed.");

Console.WriteLine("\n== Creating VibeClone.app");
Directory.CreateDirectory(Path.Combine(contents, "Resources"));
File.Copy(Path.Combine(root, "tools", "vibeclone.icns"), Path.Combine(contents, "Resources", "vibeclone.icns"));
// Contents/MacOS may only hold programs: the licenses go to Resources
foreach (var license in new[] { "LICENSE", "THIRD-PARTY-NOTICES.txt" })
    File.Move(Path.Combine(contents, "MacOS", license), Path.Combine(contents, "Resources", license));
// Local builds have no version number: the build date tells them apart (Finder, "Get Info")
var version = DateTime.Now.ToString("yyyy.M.d", System.Globalization.CultureInfo.InvariantCulture);
File.WriteAllText(Path.Combine(contents, "Info.plist"), $"""
    <?xml version="1.0" encoding="UTF-8"?>
    <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
    <plist version="1.0">
    <dict>
        <key>CFBundleName</key><string>VibeClone</string>
        <key>CFBundleDisplayName</key><string>VibeClone</string>
        <key>CFBundleIdentifier</key><string>io.github.ncmtl.vibeclone</string>
        <key>CFBundleExecutable</key><string>VibeClone</string>
        <key>CFBundleIconFile</key><string>vibeclone</string>
        <key>CFBundlePackageType</key><string>APPL</string>
        <key>CFBundleShortVersionString</key><string>{version}</string>
        <key>CFBundleVersion</key><string>{version}</string>
        <key>CFBundleDevelopmentRegion</key><string>en</string>
        <key>CFBundleLocalizations</key><array><string>en</string><string>fr</string></array>
        <key>NSHighResolutionCapable</key><true/>
    </dict>
    </plist>

    """);

if (!OperatingSystem.IsMacOS())
{
    Console.WriteLine($"\nCreated unsigned, for checking only (build it on a Mac): {app}");
    return 0;
}

Console.WriteLine("\n== Signing locally");
if (!Run("codesign", "--force", "--sign", "-", app) || !Run("codesign", "--verify", "--strict", app))
    return Fail("Signing failed.");

Console.WriteLine($"\nDone: {app}\nDrag VibeClone.app to the Applications folder.");
Run("open", "-R", app); // shows it in the Finder
return 0;

static bool Run(string program, params string[] arguments)
{
    try
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments))!;
        process.WaitForExit();
        return process.ExitCode == 0;
    }
    catch (Win32Exception ex)
    {
        Console.Error.WriteLine($"{program}: {ex.Message}");
        return false;
    }
}

static int Fail(string message)
{
    Console.Error.WriteLine($"\n{message}");
    return 1;
}

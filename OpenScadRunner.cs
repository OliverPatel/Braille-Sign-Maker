using System.Diagnostics;
using System.IO.Compression;

// Finds and runs the OpenSCAD program.
static class OpenScadRunner
{
    // Where the bundled scad and openscad folders are. Must be declared before the two fields below.
    static readonly string BaseFolder = Unpack();

    // The folder that holds the .scad files.
    public static readonly string ScadFolder = FindScadFolder();

    // Null when OpenSCAD could not be found.
    public static readonly string ExecutablePath = FindExecutable();

    // Windows: unpacks the built-in scad and openscad folders the first time each build runs.
    // Mac: uses the Resources folder inside the .app.
    // Otherwise: uses the program's own folder.
    static string Unpack()
    {
        var assembly = typeof(OpenScadRunner).Assembly;
        using var zip = assembly.GetManifestResourceStream("bundle.zip");
        if (zip == null)
        {
            string resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources"));
            return Directory.Exists(resources) ? resources : AppContext.BaseDirectory;
        }

        string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SignDesigner",
            assembly.ManifestModule.ModuleVersionId.ToString("N")
        );
        if (!Directory.Exists(folder))
        {
            string partial = folder + "-" + Guid.NewGuid().ToString("N");
            ZipFile.ExtractToDirectory(zip, partial);
            Directory.Move(partial, folder);
        }
        return folder;
    }

    // Runs OpenSCAD with the given arguments and returns its exit code and output.
    public static async Task<(int ExitCode, string Output)> RunAsync(
        IEnumerable<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo(ExecutablePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = ScadFolder,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment["OPENSCADPATH"] = ScadFolder;
        startInfo.Environment.Remove("APPDIR");
        string fontFolder = Path.Combine(ScadFolder, "fonts");
        if (Directory.Exists(fontFolder))
        {
            startInfo.Environment["OPENSCAD_FONT_PATH"] = fontFolder;
        }

        using var process = Process.Start(startInfo);
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(true);
            }
            catch { }
            throw;
        }
        return (process.ExitCode, await standardError + await standardOutput);
    }

    // Looks for a "scad" folder in the base folder, then in each parent folder, so it also
    // works when running from bin\Debug\net8.0
    static string FindScadFolder()
    {
        var folder = new DirectoryInfo(BaseFolder);
        while (folder != null)
        {
            string candidate = Path.Combine(folder.FullName, "scad");
            if (File.Exists(Path.Combine(candidate, "Sign_Maker_Multicolor.scad")))
            {
                return candidate;
            }
            folder = folder.Parent;
        }
        return Path.Combine(BaseFolder, "scad");
    }

    // Finds the OpenSCAD executable: OPENSCAD_PATH, then the bundled copy, then PATH,
    // Program Files or /Applications.
    static string FindExecutable()
    {
        string fromEnvironment = Environment.GetEnvironmentVariable("OPENSCAD_PATH");
        if (File.Exists(fromEnvironment))
        {
            return fromEnvironment;
        }
        foreach (string name in new[] { "openscad.com", "openscad.exe", "OpenSCAD.app/Contents/MacOS/OpenSCAD", "AppRun" })
        {
            string bundled = Path.Combine(BaseFolder, "openscad", name);
            if (File.Exists(bundled))
            {
                return bundled;
            }
        }

        var folders = (Environment.GetEnvironmentVariable("PATH") + "")
            .Split(Path.PathSeparator)
            .ToList();
        var programFilesFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };
        foreach (string programFiles in programFilesFolders)
        {
            if (Directory.Exists(programFiles))
            {
                folders.AddRange(Directory.GetDirectories(programFiles, "OpenSCAD*"));
            }
        }
        if (Directory.Exists("/Applications"))
        {
            folders.AddRange(
                Directory
                    .GetDirectories("/Applications", "OpenSCAD*.app")
                    .Select(app => app + "/Contents/MacOS")
            );
        }

        var fileNames = new[] { "openscad.com", "openscad.exe", "openscad", "OpenSCAD" };
        return folders
            .Where(Directory.Exists)
            .SelectMany(folder => fileNames.Select(fileName => Path.Combine(folder, fileName)))
            .FirstOrDefault(File.Exists);
    }
}

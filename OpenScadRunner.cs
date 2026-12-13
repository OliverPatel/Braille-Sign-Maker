using System.Diagnostics;

// Finds and runs the OpenSCAD program.
static class OpenScadRunner
{
    // The folder next to the app that holds the .scad files (and an optional "fonts" folder).
    public static readonly string ScadFolder = FindScadFolder();

    // Null when OpenSCAD could not be found.
    public static readonly string ExecutablePath = FindExecutable();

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

    // Looks for a "scad" folder next to the program, then in each parent folder, so it also
    // works when running from bin\Debug\net8.0 (it will find C:\Braille-Sign-Maker\scad).
    static string FindScadFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null)
        {
            string candidate = Path.Combine(folder.FullName, "scad");
            if (File.Exists(Path.Combine(candidate, "Sign_Maker_Multicolor.scad")))
            {
                return candidate;
            }
            folder = folder.Parent;
        }
        return Path.Combine(AppContext.BaseDirectory, "scad");
    }

    // Finds the OpenSCAD executable from OPENSCAD_PATH, PATH, Program Files or /Applications.
    static string FindExecutable()
    {
        string fromEnvironment = Environment.GetEnvironmentVariable("OPENSCAD_PATH");
        if (File.Exists(fromEnvironment))
        {
            return fromEnvironment;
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

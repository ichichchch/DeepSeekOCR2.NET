using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DeepSeek.OCR2;

internal static class PythonRuntimeBootstrapper
{
    // The pinned runtime requirements (torch 2.6.0, tokenizers 0.20.3) publish wheels only up to
    // cp313; interpreters outside this range fail pip resolution with "No matching distribution".
    internal const string SupportedPythonRange = "3.10-3.13";

    internal static bool IsSupportedPythonVersion(Version version) =>
        version is not null && version.Major == 3 && version.Minor >= 10 && version.Minor <= 13;

    private const string NotFoundMessage =
        "A Python interpreter in the " + SupportedPythonRange + " range was not found. " +
        "The pinned Python dependencies publish no wheels outside that range, so Python 3.14+ is skipped. " +
        "Install Python in the supported range or set DeepSeekOcr2LocalServerOptions.PythonExecutablePath. " +
        "On Windows the interpreter is downloaded automatically; on Linux/macOS install a system Python or " +
        "add the matching platform asset package (for example DeepSeek.OCR2.Assets.Python.linux-x64).";

    public static async Task<string> ResolvePythonExecutableAsync(DeepSeekOcr2LocalServerOptions options, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.PythonExecutablePath))
            return options.PythonExecutablePath;

        var bundledPython = DeepSeekOcr2BundledAssets.TryGetBundledPythonExecutable();
        if (!string.IsNullOrWhiteSpace(bundledPython))
            return bundledPython!;

        foreach (var candidate in GetSystemCandidates())
        {
            if (await CanRunAsync(candidate, cancellationToken).ConfigureAwait(false))
                return candidate;
        }

        if (!options.AutoSetupPython)
            throw new InvalidOperationException(NotFoundMessage);

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            throw new InvalidOperationException(NotFoundMessage);

        return await EnsurePortablePythonOnWindowsAsync(options, cancellationToken).ConfigureAwait(false);
    }

    private static IEnumerable<string> GetSystemCandidates()
    {
        yield return "python";
        yield return "python3";
    }

    private static async Task<bool> CanRunAsync(string pythonExe, CancellationToken cancellationToken)
    {
        try
        {
            var result = await ProcessUtil.RunPythonAsync(
                pythonExe,
                string.Empty,
                new[] { "-c", "import sys; sys.exit(0 if (sys.version_info.major == 3 and 10 <= sys.version_info.minor <= 13) else 1)" },
                outputCallback: null,
                cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string> EnsurePortablePythonOnWindowsAsync(DeepSeekOcr2LocalServerOptions options, CancellationToken cancellationToken)
    {
        var version = string.IsNullOrWhiteSpace(options.PythonRuntimeVersion) ? "3.10.11" : options.PythonRuntimeVersion.Trim();
        var runtimeDir = string.IsNullOrWhiteSpace(options.PythonRuntimeDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DeepSeek.OCR2",
                "python",
                version,
                "win-x64")
            : options.PythonRuntimeDirectory!.Trim();

        Directory.CreateDirectory(runtimeDir);

        var pythonExe = Path.Combine(runtimeDir, "python.exe");
        if (!File.Exists(pythonExe))
        {
            var zipName = $"python-{version}-embed-amd64.zip";
            var zipPath = Path.Combine(runtimeDir, zipName);
            if (!File.Exists(zipPath) || !IsValidZip(zipPath))
            {
                var url = new Uri($"https://www.python.org/ftp/python/{version}/{zipName}");
                await ProcessUtil.DownloadFileAsync(url, zipPath, options.BootstrapDownloadTimeout, cancellationToken).ConfigureAwait(false);
            }

            ExtractZipOverwrite(zipPath, runtimeDir);
        }

        PatchEmbeddedPythonPth(runtimeDir);
        await PythonPipBootstrapper.EnsurePipAsync(
            pythonExe,
            runtimeDir,
            options.BootstrapDownloadTimeout,
            options.OutputDataReceived,
            cancellationToken).ConfigureAwait(false);
        return pythonExe;
    }

    private static bool IsValidZip(string zipPath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            return archive.Entries.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static void PatchEmbeddedPythonPth(string runtimeDir)
    {
        var pthFile = Directory.GetFiles(runtimeDir, "python*._pth");
        if (pthFile.Length == 0)
            return;

        var path = pthFile[0];
        var lines = new List<string>(File.ReadAllLines(path));

        var hasSitePackages = false;
        var siteLineIndex = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Equals("Lib\\site-packages", StringComparison.OrdinalIgnoreCase))
                hasSitePackages = true;
            if (line.Equals("import site", StringComparison.Ordinal))
                siteLineIndex = i;
            if (line.Equals("#import site", StringComparison.Ordinal))
                siteLineIndex = i;
        }

        if (!hasSitePackages)
            lines.Insert(0, "Lib\\site-packages");

        if (siteLineIndex >= 0)
            lines[siteLineIndex] = "import site";
        else
            lines.Add("import site");

        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
    }

    private static void ExtractZipOverwrite(string zipPath, string targetDir)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var fullTargetDir = Path.GetFullPath(targetDir);
        if (!fullTargetDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            fullTargetDir += Path.DirectorySeparatorChar;

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.FullName))
                continue;

            var destinationPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destinationPath.StartsWith(fullTargetDir, StringComparison.OrdinalIgnoreCase))
                continue;

            if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(destinationPath);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath) ?? targetDir);
            using var entryStream = entry.Open();
            using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            entryStream.CopyTo(fileStream);
        }
    }
}

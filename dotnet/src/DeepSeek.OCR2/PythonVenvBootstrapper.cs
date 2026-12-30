using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DeepSeek.OCR2;

internal static class PythonVenvBootstrapper
{
    public static async Task<string> EnsureVenvAsync(
        string systemPythonExe,
        string venvDir,
        TimeSpan bootstrapDownloadTimeout,
        bool offlineInstall,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(systemPythonExe))
            throw new ArgumentException("Python executable path is required.", nameof(systemPythonExe));
        if (string.IsNullOrWhiteSpace(venvDir))
            throw new ArgumentException("Venv directory is required.", nameof(venvDir));

        Directory.CreateDirectory(venvDir);

        var venvPython = GetVenvPythonExe(venvDir);
        var created = false;

        if (!File.Exists(venvPython))
        {
            await CreateVenvAsync(systemPythonExe, venvDir, clear: false, outputCallback, cancellationToken).ConfigureAwait(false);
            created = true;
        }
        else if (!await MatchesInterpreterVersionAsync(systemPythonExe, venvDir, cancellationToken).ConfigureAwait(false))
        {
            // A venv left behind by a different interpreter (e.g. a Python newer than the supported
            // range) keeps installing packages for the wrong version; rebuild it from scratch.
            await CreateVenvAsync(systemPythonExe, venvDir, clear: true, outputCallback, cancellationToken).ConfigureAwait(false);
            created = true;
        }

        await PythonPipBootstrapper.EnsurePipAsync(
            venvPython,
            venvDir,
            bootstrapDownloadTimeout,
            outputCallback,
            cancellationToken).ConfigureAwait(false);

        if (created && !offlineInstall)
        {
            // The pip upgrade hits PyPI; skip it when installing from bundled
            // wheels so air-gapped machines never need the index.
            await RunCheckedAsync(
                venvPython,
                venvDir,
                new[] { "-m", "pip", "install", "--disable-pip-version-check", "--upgrade", "pip" },
                outputCallback,
                cancellationToken).ConfigureAwait(false);
        }

        return venvPython;
    }

    public static Task PipInstallAsync(
        string pythonExe,
        string workingDirectory,
        IReadOnlyList<string> arguments,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(pythonExe))
            throw new ArgumentException("Python executable path is required.", nameof(pythonExe));
        if (string.IsNullOrWhiteSpace(workingDirectory))
            throw new ArgumentException("Working directory is required.", nameof(workingDirectory));
        if (arguments is null || arguments.Count == 0)
            throw new ArgumentException("pip arguments are required.", nameof(arguments));

        var args = new List<string> { "-m", "pip", "install", "--disable-pip-version-check" };
        args.AddRange(arguments);

        return RunCheckedAsync(pythonExe, workingDirectory, args, outputCallback, cancellationToken);
    }

    private static string GetVenvPythonExe(string venvDir)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return Path.Combine(venvDir, "Scripts", "python.exe");
        return Path.Combine(venvDir, "bin", "python");
    }

    private static async Task CreateVenvAsync(
        string systemPythonExe,
        string venvDir,
        bool clear,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        // A venv with bundled pip (ensurepip) installs fully offline, which the
        // bundled-wheel route requires; --without-pip + get-pip.py is only the
        // fallback for distributions whose python lacks ensurepip.
        var args = new List<string> { "-m", "venv" };
        if (!await SupportsEnsurePipAsync(systemPythonExe, venvDir, cancellationToken).ConfigureAwait(false))
            args.Add("--without-pip");
        if (clear)
            args.Add("--clear");
        args.Add(venvDir);
        await RunCheckedAsync(systemPythonExe, venvDir, args, outputCallback, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> SupportsEnsurePipAsync(
        string pythonExe,
        string workingDir,
        CancellationToken cancellationToken)
    {
        try
        {
            var probe = await ProcessUtil.RunPythonAsync(
                pythonExe,
                workingDir,
                new[] { "-c", "import ensurepip" },
                outputCallback: null,
                cancellationToken).ConfigureAwait(false);
            return probe.ExitCode == 0;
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

    private static async Task<bool> MatchesInterpreterVersionAsync(
        string systemPythonExe,
        string venvDir,
        CancellationToken cancellationToken)
    {
        try
        {
            var venvVersion = TryReadVenvPythonVersion(venvDir);
            if (venvVersion is null)
                return false;

            var probe = await ProcessUtil.RunPythonAsync(
                systemPythonExe,
                venvDir,
                new[] { "-c", "import sys; print('{}.{}'.format(sys.version_info[0], sys.version_info[1]))" },
                outputCallback: null,
                cancellationToken).ConfigureAwait(false);
            if (probe.ExitCode != 0)
                return false;

            var line = FirstNonEmptyLine(probe.OutputTail);
            return line is not null &&
                Version.TryParse(line, out var parsed) &&
                $"{parsed.Major}.{parsed.Minor}" == venvVersion;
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

    private static string? TryReadVenvPythonVersion(string venvDir)
    {
        try
        {
            var cfgPath = Path.Combine(venvDir, "pyvenv.cfg");
            if (!File.Exists(cfgPath))
                return null;

            foreach (var rawLine in File.ReadAllLines(cfgPath))
            {
                var separator = rawLine.IndexOf('=');
                if (separator <= 0)
                    continue;
                if (!rawLine.Substring(0, separator).Trim().Equals("version", StringComparison.OrdinalIgnoreCase))
                    continue;
                return Version.TryParse(rawLine.Substring(separator + 1).Trim(), out var parsed)
                    ? $"{parsed.Major}.{parsed.Minor}"
                    : null;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? FirstNonEmptyLine(string text)
    {
        foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0)
                return trimmed;
        }
        return null;
    }

    private static async Task RunCheckedAsync(
        string pythonExe,
        string workingDirectory,
        IReadOnlyList<string> arguments,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        var result = await ProcessUtil.RunPythonAsync(
            pythonExe,
            workingDirectory,
            arguments,
            outputCallback,
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Process failed: {pythonExe}. ExitCode={result.ExitCode}. Output: {result.OutputTail}");
        }
    }
}

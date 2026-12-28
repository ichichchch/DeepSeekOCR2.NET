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
            await RunCheckedAsync(
                systemPythonExe,
                venvDir,
                new[] { "-m", "venv", "--without-pip", venvDir },
                outputCallback,
                cancellationToken).ConfigureAwait(false);
            created = true;
        }

        await PythonPipBootstrapper.EnsurePipAsync(
            venvPython,
            venvDir,
            bootstrapDownloadTimeout,
            outputCallback,
            cancellationToken).ConfigureAwait(false);

        if (created)
        {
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

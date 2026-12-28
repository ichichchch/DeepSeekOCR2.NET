using System;
using System.Threading;
using System.Threading.Tasks;

namespace DeepSeek.OCR2;

internal static class PythonPipBootstrapper
{
    public static async Task EnsurePipAsync(
        string pythonExe,
        string workingDirectory,
        TimeSpan downloadTimeout,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(pythonExe))
            throw new ArgumentException("Python executable path is required.", nameof(pythonExe));
        if (string.IsNullOrWhiteSpace(workingDirectory))
            throw new ArgumentException("Working directory is required.", nameof(workingDirectory));

        var probe = await ProcessUtil.RunPythonAsync(
            pythonExe,
            workingDirectory,
            new[] { "-m", "pip", "--version" },
            outputCallback: null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (probe.ExitCode == 0)
            return;

        var cacheDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DeepSeek.OCR2",
            "bootstrap");
        System.IO.Directory.CreateDirectory(cacheDir);

        var getPipPath = System.IO.Path.Combine(cacheDir, "get-pip.py");
        if (!System.IO.File.Exists(getPipPath))
        {
            await ProcessUtil.DownloadFileAsync(
                new Uri("https://bootstrap.pypa.io/get-pip.py"),
                getPipPath,
                downloadTimeout,
                cancellationToken).ConfigureAwait(false);
        }

        var result = await ProcessUtil.RunPythonAsync(
            pythonExe,
            workingDirectory,
            new[] { getPipPath, "--disable-pip-version-check", "--no-warn-script-location" },
            outputCallback,
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Failed to bootstrap pip. ExitCode={result.ExitCode}. Output: {result.OutputTail}");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DeepSeek.OCR2;

internal static class ProcessUtil
{
    public static ProcessStartInfo CreateRedirectedStartInfo(string fileName, string? workingDirectory = null)
    {
        return new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? "" : workingDirectory!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
    }

    public static void AddArguments(ProcessStartInfo psi, IReadOnlyList<string> arguments)
    {
        if (psi is null) throw new ArgumentNullException(nameof(psi));
        if (arguments is null) throw new ArgumentNullException(nameof(arguments));

#if NET6_0_OR_GREATER
        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);
#else
        psi.Arguments = BuildArguments(arguments);
#endif
    }

    public static void SafeInvokeCallback(PythonOutputReceivedHandler? callback, string data, bool isError)
    {
        if (callback is null) return;
        try
        {
            callback(data, isError);
        }
        catch
        {
        }
    }

    public static void TryKillTree(Process process)
    {
        try
        {
            if (process.HasExited) return;
#if NET6_0_OR_GREATER
            process.Kill(entireProcessTree: true);
#else
            process.Kill();
#endif
        }
        catch
        {
        }
    }

    public static IDisposable? AcquireBootstrapLock(CancellationToken cancellationToken)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return null;

        var semaphore = new Semaphore(initialCount: 1, maximumCount: 1, name: @"Global\DeepSeek.OCR2.Bootstrap.Lock");
        try
        {
            while (!semaphore.WaitOne(TimeSpan.FromSeconds(1)))
                cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            semaphore.Dispose();
            throw;
        }

        return new BootstrapSemaphoreScope(semaphore);
    }

    private sealed class BootstrapSemaphoreScope : IDisposable
    {
        private Semaphore? _semaphore;

        public BootstrapSemaphoreScope(Semaphore semaphore) => _semaphore = semaphore;

        public void Dispose()
        {
            var semaphore = _semaphore;
            if (semaphore is null) return;
            _semaphore = null;
            try
            {
                semaphore.Release();
            }
            catch (SemaphoreFullException)
            {
            }
            semaphore.Dispose();
        }
    }

    public static async Task WaitForExitAsync(Process process, CancellationToken cancellationToken)
    {
        if (process is null) throw new ArgumentNullException(nameof(process));

        try
        {
#if NET6_0_OR_GREATER
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
#else
            while (!process.HasExited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
#endif
        }
        catch (OperationCanceledException)
        {
            TryKillTree(process);
            throw;
        }
    }

    public static async Task<(int ExitCode, string OutputTail)> RunProcessAsync(
        ProcessStartInfo psi,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = psi };
        if (!process.Start())
            throw new InvalidOperationException($"Failed to start process: {psi.FileName}");

        var stdoutTail = new StringBuilder();
        var stderrTail = new StringBuilder();
        var sync = new object();

        Task PumpAsync(StreamReader reader, StringBuilder tail, bool isError)
        {
            return Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var line = await reader.ReadLineAsync().ConfigureAwait(false);
                        if (line is null) break;
                        lock (sync)
                        {
                            tail.AppendLine(line);
                            if (tail.Length > 32768)
                                tail.Remove(0, tail.Length - 16384);
                        }
                        SafeInvokeCallback(outputCallback, line, isError);
                    }
                }
                catch
                {
                }
            });
        }

        var stdoutPump = PumpAsync(process.StandardOutput, stdoutTail, isError: false);
        var stderrPump = PumpAsync(process.StandardError, stderrTail, isError: true);

        try
        {
            await WaitForExitAsync(process, cancellationToken).ConfigureAwait(false);
            await Task.WhenAll(stdoutPump, stderrPump).ConfigureAwait(false);
        }
        catch
        {
            TryKillTree(process);
            throw;
        }

        lock (sync)
        {
            var stderr = stderrTail.ToString();
            var stdout = stdoutTail.ToString();
            return (process.ExitCode, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
        }
    }

    public static async Task<(int ExitCode, string OutputTail)> RunPythonAsync(
        string pythonExe,
        string workingDirectory,
        IReadOnlyList<string> arguments,
        PythonOutputReceivedHandler? outputCallback,
        CancellationToken cancellationToken)
    {
        var psi = CreateRedirectedStartInfo(pythonExe, workingDirectory);
        AddArguments(psi, arguments);
        return await RunProcessAsync(psi, outputCallback, cancellationToken).ConfigureAwait(false);
    }

    public static async Task DownloadFileAsync(Uri url, string targetPath, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = targetPath + ".download." + Guid.NewGuid().ToString("N");
        try
        {
            using var http = new HttpClient();
            http.Timeout = timeout <= TimeSpan.Zero ? Timeout.InfiniteTimeSpan : timeout;
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

#if NET6_0_OR_GREATER
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
            using (var file = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await stream.CopyToAsync(file, 81920, cancellationToken).ConfigureAwait(false);
            }

            File.Copy(tmpPath, targetPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tmpPath))
                    File.Delete(tmpPath);
            }
            catch
            {
            }
        }
    }

    private static string BuildArguments(IReadOnlyList<string> arguments)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < arguments.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(QuoteArgument(arguments[i]));
        }
        return sb.ToString();
    }

    private static string QuoteArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";

        var needsQuotes = false;
        for (var i = 0; i < arg.Length; i++)
        {
            var c = arg[i];
            if (c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '"')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
            return arg;

        var sb = new StringBuilder(arg.Length + 2);
        sb.Append('"');
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
            }
            else
            {
                sb.Append('\\', backslashes);
                sb.Append(c);
            }
            backslashes = 0;
        }

        sb.Append('\\', backslashes * 2);
        sb.Append('"');
        return sb.ToString();
    }
}

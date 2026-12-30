using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DeepSeek.OCR2;

public sealed class DeepSeekOcr2LocalServer : IAsyncDisposable, IDisposable
{
    private readonly Process _process;
    private bool _disposed;

    private DeepSeekOcr2LocalServer(Uri baseUri, Process process)
    {
        BaseUri = baseUri;
        _process = process;
    }

    public Uri BaseUri { get; }

    public static async Task<DeepSeekOcr2LocalServer> StartAsync(
        DeepSeekOcr2LocalServerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new DeepSeekOcr2LocalServerOptions();

        if (options.EchoServerOutputToConsole)
            options = options with { OutputDataReceived = WrapWithConsoleEcho(options.OutputDataReceived) };

        var host = string.IsNullOrWhiteSpace(options.Host) ? "127.0.0.1" : options.Host.Trim();
        var modelName = options.ModelName;
        if (string.Equals(modelName, "deepseek-ai/DeepSeek-OCR-2", StringComparison.Ordinal))
        {
            var bundled = DeepSeekOcr2BundledAssets.TryGetBundledModelDirectory();
            if (!string.IsNullOrWhiteSpace(bundled))
                modelName = bundled!;
        }

        var workingDir = string.IsNullOrWhiteSpace(options.WorkingDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DeepSeek.OCR2",
                "server")
            : options.WorkingDirectory!.Trim();

        Directory.CreateDirectory(workingDir);
        var scriptPath = EmbeddedPythonScripts.ExtractServerScript(workingDir);

        string pythonExe;
        using (ProcessUtil.AcquireBootstrapLock(cancellationToken))
        {
            pythonExe = await PythonRuntimeBootstrapper.ResolvePythonExecutableAsync(options, cancellationToken).ConfigureAwait(false);

            if (options.EnsureVenv)
            {
                if (string.IsNullOrWhiteSpace(options.OfflineWheelDirectory))
                {
                    var bundledWheels = DeepSeekOcr2BundledAssets.TryGetBundledWheelsDirectory();
                    if (!string.IsNullOrWhiteSpace(bundledWheels))
                    {
                        // Auto-detected bundled wheels imply offline distribution: force --no-index so pip
                        // never falls back to PyPI, which fails outright on air-gapped machines.
                        options = options with
                        {
                            OfflineWheelDirectory = bundledWheels,
                            PreferOfflineWheels = true,
                        };
                    }
                }

                if (string.Equals(options.Device, "cuda", StringComparison.OrdinalIgnoreCase) &&
                    options.TorchInstallPreset == DeepSeekOcr2TorchInstallPreset.Cpu &&
                    string.IsNullOrWhiteSpace(options.OfflineWheelDirectory))
                {
                    throw new InvalidOperationException(
                        "Device is set to 'cuda' but TorchInstallPreset is 'Cpu' (and no OfflineWheelDirectory was provided). " +
                        "This will install a CPU-only torch build and the server will fail with 'Torch not compiled with CUDA enabled'. " +
                        "Fix: set TorchInstallPreset=Cuda118, or set TorchInstallPreset=None and manage a CUDA-enabled torch in your Python environment, " +
                        "or provide OfflineWheelDirectory that contains CUDA-enabled torch wheels.");
                }

                var pythonWorkingDir = Path.GetDirectoryName(pythonExe) ?? workingDir;
                var supportsVenv = await SupportsVenvAsync(pythonExe, pythonWorkingDir, cancellationToken).ConfigureAwait(false);

                var envDir = workingDir;
                if (supportsVenv)
                {
                    envDir = string.IsNullOrWhiteSpace(options.VenvDirectory)
                        ? Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "DeepSeek.OCR2",
                            "venv")
                        : options.VenvDirectory!.Trim();

                    pythonExe = await PythonVenvBootstrapper.EnsureVenvAsync(
                        systemPythonExe: pythonExe,
                        venvDir: envDir,
                        bootstrapDownloadTimeout: options.BootstrapDownloadTimeout,
                        offlineInstall: options.PreferOfflineWheels || !string.IsNullOrWhiteSpace(options.OfflineWheelDirectory),
                        outputCallback: options.OutputDataReceived,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await PythonPipBootstrapper.EnsurePipAsync(
                        pythonExe,
                        pythonWorkingDir,
                        options.BootstrapDownloadTimeout,
                        options.OutputDataReceived,
                        cancellationToken).ConfigureAwait(false);
                }

                var pythonEnvWorkingDir = Path.GetDirectoryName(pythonExe) ?? workingDir;
                var runtimeReq = EmbeddedPythonScripts.ExtractRuntimeRequirements(workingDir);
                await EnsurePythonPackagesAsync(pythonExe, pythonEnvWorkingDir, envDir, runtimeReq, options, cancellationToken).ConfigureAwait(false);
            }
        }

        for (var attempt = 0; ; attempt++)
        {
            var port = options.Port > 0 ? options.Port : GetFreeTcpPort(host);

            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            var args = new List<string>
            {
                scriptPath,
                "--host", host,
                "--port", port.ToString(),
                "--model", modelName,
                "--device", options.Device,
                "--dtype", options.DType,
                "--attn-impl", options.AttnImpl,
            };
            ProcessUtil.AddArguments(psi, args);

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var outputTail = new ProcessOutputTail();
            try
            {
                if (!process.Start())
                    throw new InvalidOperationException("Failed to start DeepSeek OCR2 python server process.");

                var outputCallback = options.OutputDataReceived;
                _ = Task.Run(() => PumpOutputAsync(process.StandardOutput, outputCallback, outputTail, isError: false));
                _ = Task.Run(() => PumpOutputAsync(process.StandardError, outputCallback, outputTail, isError: true));

                var baseUri = new UriBuilder(Uri.UriSchemeHttp, host, port).Uri;
                await WaitForReadyAsync(baseUri, options.StartupTimeout, process, outputTail, cancellationToken).ConfigureAwait(false);

                if (options.WarmupOnStart)
                {
                    await WarmupAsync(baseUri, ResolveWarmupTimeout(options), cancellationToken).ConfigureAwait(false);
                }

                return new DeepSeekOcr2LocalServer(baseUri, process);
            }
            // The port probed by GetFreeTcpPort can be grabbed before Python binds it; retry once on a fresh port.
            catch (InvalidOperationException) when (
                attempt == 0 &&
                options.Port <= 0 &&
                process.HasExited &&
                !cancellationToken.IsCancellationRequested)
            {
                ProcessUtil.TryKillTree(process);
                process.Dispose();
                continue;
            }
            catch
            {
                ProcessUtil.TryKillTree(process);
                process.Dispose();
                throw;
            }
        }
    }

    private static PythonOutputReceivedHandler WrapWithConsoleEcho(PythonOutputReceivedHandler? callback)
    {
        return (line, isError) =>
        {
            EchoLineToConsole(line, isError);
            callback?.Invoke(line, isError);
        };
    }

    private static void EchoLineToConsole(string line, bool isError)
    {
        try
        {
            if (isError)
            {
                if (!Console.IsErrorRedirected)
                    Console.Error.WriteLine(line);
            }
            else if (!Console.IsOutputRedirected)
            {
                EchoStdoutLine(line);
            }
        }
        catch
        {
        }
    }

    // Progress lines render Serilog-style: "[HH:mm:ss LVL] message" with the
    // level tag colored (OK green bold for milestones, INF cyan for phase
    // changes, DBG dim gray for the heartbeat, WRN yellow when queued) and the
    // message itself in the default console color. Built-in English progress
    // messages are localized to Chinese for display; the raw log lines (and
    // OutputDataReceived) keep English so tooling can parse them. Non-progress
    // output (pip, tqdm, model prints) passes through untagged.
    private static void EchoStdoutLine(string line)
    {
        const string LogPrefix = "[deepseek-ocr2] ";
        string message;
        string tag;
        string levelAnsi;
        ConsoleColor levelColor;

        if (line.StartsWith(LogPrefix, StringComparison.Ordinal))
        {
            message = line.Substring(LogPrefix.Length);
            if (message.Contains("ocr running", StringComparison.Ordinal))
            {
                tag = "DBG";
                levelAnsi = "90";
                levelColor = ConsoleColor.DarkGray;
            }
            else if (message.Contains("queued", StringComparison.Ordinal))
            {
                tag = "WRN";
                levelAnsi = "33";
                levelColor = ConsoleColor.Yellow;
            }
            else if (message.Contains("done in", StringComparison.Ordinal) ||
                     message.Contains("loaded in", StringComparison.Ordinal))
            {
                tag = "OK ";
                levelAnsi = "1;32";
                levelColor = ConsoleColor.Green;
            }
            else
            {
                tag = "INF";
                levelAnsi = "36";
                levelColor = ConsoleColor.Cyan;
            }
        }
        else if (line.Contains("server listening", StringComparison.Ordinal))
        {
            message = line;
            tag = "INF";
            levelAnsi = "36";
            levelColor = ConsoleColor.Cyan;
        }
        else
        {
            if (IsUpstreamDebugNoise(line))
                return;
            lock (ConsoleEchoGate)
            {
                Console.Out.WriteLine(line);
            }
            return;
        }

        var display = LocalizeProgressMessage(message);
        if (tag == "DBG")
            display = "  " + display;
        EnsureUtf8Console();

        var stamp = DateTime.Now.ToString("HH:mm:ss");
        if (UseAnsiColor())
        {
            // gray "[HH:mm:ss " + colored tag + gray "]" + reset + plain message
            lock (ConsoleEchoGate)
            {
                Console.Out.WriteLine(
                    $"\x1b[90m[{stamp} \x1b[{levelAnsi}m{tag}\x1b[90m]\x1b[0m {display}");
            }
        }
        else
        {
            lock (ConsoleEchoGate)
            {
                var previous = Console.ForegroundColor;
                try
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Out.Write($"[{stamp} ");
                    Console.ForegroundColor = levelColor;
                    Console.Out.Write(tag);
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Out.Write("]");
                    Console.ForegroundColor = previous;
                    Console.Out.WriteLine($" {display}");
                }
                finally
                {
                    Console.ForegroundColor = previous;
                }
            }
        }
    }

    // The model snapshot's remote code contains leftover upstream debug
    // print()s that fire on every inference: "=====", "BASE: <shape>",
    // "PATCHES: <shape>", "NO PATCHES". They still reach OutputDataReceived;
    // the console echo hides them to keep the progress display scannable.
    private static bool IsUpstreamDebugNoise(string line)
    {
        var text = line.Trim();
        if (text.Length == 0)
            return false;
        return text.StartsWith("====", StringComparison.Ordinal)
            || text.StartsWith("BASE:", StringComparison.Ordinal)
            || text.StartsWith("PATCHES:", StringComparison.Ordinal)
            || text.StartsWith("NO PATCHES", StringComparison.Ordinal);
    }

    private static string LocalizeProgressMessage(string message)
    {
        if (message == "ocr start")
            return "开始识别";

        if (message.StartsWith("ocr queued (", StringComparison.Ordinal))
            return "排队等待（有识别正在进行）";

        if (message.StartsWith("ocr running (", StringComparison.Ordinal) &&
            message.EndsWith("s)", StringComparison.Ordinal))
        {
            var elapsed = message.Substring(
                "ocr running (".Length, message.Length - "ocr running (".Length - 2);
            return $"识别中（{TrimSeconds(elapsed)} 秒）";
        }

        if (message.StartsWith("ocr done in ", StringComparison.Ordinal))
            return $"识别完成，用时 {TrimSeconds(message.Substring("ocr done in ".Length))} 秒";

        if (message.StartsWith("model loaded in ", StringComparison.Ordinal))
            return $"模型加载完成，用时 {TrimSeconds(message.Substring("model loaded in ".Length))} 秒";

        if (message.StartsWith("loading model ", StringComparison.Ordinal))
            return "正在加载模型 " + message.Substring("loading model ".Length);

        if (message.StartsWith("DeepSeek OCR2 server listening on ", StringComparison.Ordinal))
            return "服务器已启动，监听 " + message.Substring("DeepSeek OCR2 server listening on ".Length);

        return message;
    }

    private static string TrimSeconds(string elapsed) =>
        elapsed.EndsWith("s", StringComparison.Ordinal)
            ? elapsed.Substring(0, elapsed.Length - 1)
            : elapsed;

    private static int _utf8ConsoleState; // 0 = unknown, 1 = done, 2 = failed

    // The localized progress text needs a console encoding that can carry CJK
    // characters; on legacy code pages (e.g. cp950 lacks simplified glyphs)
    // Chinese would degrade to '?'. Called only on the attached-console path.
    private static void EnsureUtf8Console()
    {
        if (_utf8ConsoleState != 0)
            return;
        try
        {
            if (Console.OutputEncoding is null || Console.OutputEncoding.CodePage != 65001)
                Console.OutputEncoding = Encoding.UTF8;
            _utf8ConsoleState = 1;
        }
        catch
        {
            _utf8ConsoleState = 2;
        }
    }

    private static readonly object ConsoleEchoGate = new object();

    private static int _ansiColorState; // 0 = unknown, 1 = available, 2 = unavailable

    private static bool UseAnsiColor()
    {
        var state = _ansiColorState;
        if (state == 0)
        {
            // Benign race: both pumps may probe once; enabling VT is idempotent.
            state = TryEnableAnsiColor() ? 1 : 2;
            _ansiColorState = state;
        }
        return state == 1;
    }

    private static bool TryEnableAnsiColor()
    {
        try
        {
            // Non-Windows terminals speak ANSI natively.
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return true;
            var handle = GetStdHandle(-11 /* STD_OUTPUT_HANDLE */);
            if (!GetConsoleMode(handle, out var mode))
                return false;
            if ((mode & 4 /* ENABLE_VIRTUAL_TERMINAL_PROCESSING */) != 0)
                return true;
            return SetConsoleMode(handle, mode | 4);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

    private static async Task PumpOutputAsync(StreamReader reader, PythonOutputReceivedHandler? outputCallback, ProcessOutputTail outputTail, bool isError)
    {
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                    break;
                outputTail.Append(line, isError);
                ProcessUtil.SafeInvokeCallback(outputCallback, line, isError);
            }
        }
        catch
        {
        }
    }

    private static async Task EnsurePythonPackagesAsync(
        string pythonExe,
        string pythonWorkingDir,
        string stampDir,
        string runtimeReqPath,
        DeepSeekOcr2LocalServerOptions options,
        CancellationToken cancellationToken)
    {
        var basePipArgs = BuildPipCommonArgs(options);
        var extraPipArgs = options.PipInstallArguments is { Length: > 0 }
            ? options.PipInstallArguments
            : Array.Empty<string>();

        var stamp = BuildBootstrapStamp(options, basePipArgs, extraPipArgs, runtimeReqPath);
        var stampPath = Path.Combine(stampDir, ".deepseek-ocr2-bootstrap.stamp");

        if (await IsBootstrapUpToDateAsync(pythonExe, pythonWorkingDir, stampPath, stamp, options, cancellationToken).ConfigureAwait(false))
            return;

        if (options.TorchInstallPreset != DeepSeekOcr2TorchInstallPreset.None)
        {
            var torchArgs = BuildTorchInstallArgs(options);
            torchArgs.AddRange(basePipArgs);
            torchArgs.AddRange(extraPipArgs);
            await PythonVenvBootstrapper.PipInstallAsync(
                pythonExe,
                pythonWorkingDir,
                torchArgs,
                options.OutputDataReceived,
                cancellationToken).ConfigureAwait(false);
        }

        var reqArgs = new List<string> { "-r", runtimeReqPath };
        reqArgs.AddRange(basePipArgs);
        reqArgs.AddRange(extraPipArgs);
        await PythonVenvBootstrapper.PipInstallAsync(
            pythonExe,
            pythonWorkingDir,
            reqArgs,
            options.OutputDataReceived,
            cancellationToken).ConfigureAwait(false);

        try
        {
            File.WriteAllText(stampPath, stamp, Encoding.UTF8);
        }
        catch
        {
        }
    }

    private static async Task<bool> IsBootstrapUpToDateAsync(
        string pythonExe,
        string pythonWorkingDir,
        string stampPath,
        string expectedStamp,
        DeepSeekOcr2LocalServerOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(stampPath) || File.ReadAllText(stampPath, Encoding.UTF8) != expectedStamp)
                return false;

            var probeImports = options.TorchInstallPreset != DeepSeekOcr2TorchInstallPreset.None
                ? "import torch, transformers, accelerate"
                : "import transformers, accelerate";
            var probe = await ProcessUtil.RunPythonAsync(
                pythonExe,
                pythonWorkingDir,
                new[] { "-c", probeImports },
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

    private static string BuildBootstrapStamp(
        DeepSeekOcr2LocalServerOptions options,
        List<string> basePipArgs,
        string[] extraPipArgs,
        string runtimeReqPath)
    {
        var torchSpec = options.TorchInstallPreset != DeepSeekOcr2TorchInstallPreset.None
            ? string.Join(" ", BuildTorchInstallArgs(options))
            : "none";
        string reqHash;
        using (var sha = SHA256.Create())
            reqHash = Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(runtimeReqPath)));

        return string.Join(
            "\n",
            "v=2",
            $"preset={options.TorchInstallPreset}",
            $"torch={torchSpec}",
            $"pipCommon={string.Join(" ", basePipArgs)}",
            $"extra={string.Join(" ", extraPipArgs)}",
            $"reqHash={reqHash}");
    }

    private static List<string> BuildPipCommonArgs(DeepSeekOcr2LocalServerOptions options)
    {
        var args = new List<string>();

        var offlineWheelDirectory = options.OfflineWheelDirectory;
        if (!string.IsNullOrWhiteSpace(offlineWheelDirectory))
        {
            if (options.PreferOfflineWheels)
                args.Add("--no-index");
            args.Add("--find-links");
            args.Add(offlineWheelDirectory!);
        }

        return args;
    }

    private static List<string> BuildTorchInstallArgs(DeepSeekOcr2LocalServerOptions options)
    {
        var args = new List<string>
        {
            $"torch=={options.TorchVersion}",
            $"torchvision=={options.TorchVisionVersion}",
            $"torchaudio=={options.TorchAudioVersion}",
        };

        if (string.IsNullOrWhiteSpace(options.OfflineWheelDirectory))
        {
            var indexUrl = options.TorchInstallPreset switch
            {
                DeepSeekOcr2TorchInstallPreset.Cpu => "https://download.pytorch.org/whl/cpu",
                DeepSeekOcr2TorchInstallPreset.Cuda118 => "https://download.pytorch.org/whl/cu118",
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(indexUrl))
            {
                args.Add("--index-url");
                args.Add(indexUrl!);
            }
        }

        return args;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        ProcessUtil.TryKillTree(_process);
        _process.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return default;
    }

    private static int GetFreeTcpPort(string host)
    {
        var ip = IPAddress.Loopback;
        if (IPAddress.TryParse(host, out var parsed))
            ip = parsed;

        var listener = new TcpListener(ip, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitForReadyAsync(Uri baseUri, TimeSpan timeout, Process process, ProcessOutputTail outputTail, CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient { BaseAddress = EnsureTrailingSlash(baseUri) };
        httpClient.Timeout = TimeSpan.FromSeconds(2);

        var start = DateTimeOffset.UtcNow;
        while (DateTimeOffset.UtcNow - start < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (process.HasExited)
                throw new InvalidOperationException(
                    $"DeepSeek OCR2 server process exited early with code {process.ExitCode}. Recent output:{Environment.NewLine}{outputTail.GetSnapshot()}");

            try
            {
                using var response = await httpClient.GetAsync("health", cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
            }

            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException(
            $"DeepSeek OCR2 server did not become ready within the startup timeout. Recent output:{Environment.NewLine}{outputTail.GetSnapshot()}");
    }

    private static TimeSpan ResolveWarmupTimeout(DeepSeekOcr2LocalServerOptions options)
    {
        // First-run warmup is dominated by the model download, so honor both budgets;
        // either timeout set to "infinite" (<= zero) means no warmup cap.
        if (options.OcrRequestTimeout <= TimeSpan.Zero || options.BootstrapDownloadTimeout <= TimeSpan.Zero)
            return Timeout.InfiniteTimeSpan;

        return options.OcrRequestTimeout > options.BootstrapDownloadTimeout
            ? options.OcrRequestTimeout
            : options.BootstrapDownloadTimeout;
    }

    private static async Task WarmupAsync(Uri baseUri, TimeSpan requestTimeout, CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient { BaseAddress = EnsureTrailingSlash(baseUri) };
        httpClient.Timeout = requestTimeout <= TimeSpan.Zero ? Timeout.InfiniteTimeSpan : requestTimeout;

        try
        {
            using var response = await httpClient.PostAsync("warmup", new ByteArrayContent(Array.Empty<byte>()), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                throw new InvalidOperationException($"DeepSeek OCR2 model warmup failed: {(int)response.StatusCode}. Body: {body}");
            }
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("DeepSeek OCR2 model warmup timed out.", ex);
        }
    }

    private static Uri EnsureTrailingSlash(Uri uri)
    {
        var s = uri.ToString();
        return s.EndsWith("/", StringComparison.Ordinal) ? uri : new Uri(s + "/", UriKind.Absolute);
    }

    private static async Task<bool> SupportsVenvAsync(string pythonExe, string workingDirectory, CancellationToken cancellationToken)
    {
        try
        {
            var result = await ProcessUtil.RunPythonAsync(
                pythonExe,
                workingDirectory,
                new[] { "-c", "import venv" },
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

    private sealed class ProcessOutputTail
    {
        private const int MaxLines = 64;

        private readonly object _sync = new object();
        private readonly Queue<string> _lines = new Queue<string>();

        public void Append(string line, bool isError)
        {
            lock (_sync)
            {
                _lines.Enqueue((isError ? "[stderr] " : "[stdout] ") + line);
                while (_lines.Count > MaxLines)
                    _lines.Dequeue();
            }
        }

        public string GetSnapshot()
        {
            lock (_sync)
            {
                return _lines.Count == 0
                    ? "(no output captured)"
                    : string.Join(Environment.NewLine, _lines);
            }
        }
    }
}

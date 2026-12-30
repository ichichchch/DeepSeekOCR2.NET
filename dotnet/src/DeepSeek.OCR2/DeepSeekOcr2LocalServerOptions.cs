using System;

namespace DeepSeek.OCR2;

/// <summary>
/// Callback delegate for receiving Python process output (stdout/stderr).
/// </summary>
/// <param name="data">The output line from Python process.</param>
/// <param name="isError">True if from stderr, false if from stdout.</param>
public delegate void PythonOutputReceivedHandler(string data, bool isError);

public sealed record DeepSeekOcr2LocalServerOptions
{
    public string PythonExecutablePath { get; init; } = "";

    public bool AutoSetupPython { get; init; } = true;

    public string PythonRuntimeVersion { get; init; } = "3.10.11";

    public string? PythonRuntimeDirectory { get; init; }

    public bool EnsureVenv { get; init; } = true;

    public string? VenvDirectory { get; init; }

    public DeepSeekOcr2TorchInstallPreset TorchInstallPreset { get; init; } = DeepSeekOcr2TorchInstallPreset.Cpu;

    public string? OfflineWheelDirectory { get; init; }

    public bool PreferOfflineWheels { get; init; } = false;

    public string TorchVersion { get; init; } = "2.6.0";

    public string TorchVisionVersion { get; init; } = "0.21.0";

    public string TorchAudioVersion { get; init; } = "2.6.0";

    public string[] PipInstallArguments { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Bind host for the local HTTP server. The endpoint has no authentication;
    /// avoid binding to non-loopback addresses such as 0.0.0.0 unless protected by a firewall.
    /// </summary>
    public string Host { get; init; } = "127.0.0.1";

    public int Port { get; init; } = 0;

    public string ModelName { get; init; } = "deepseek-ai/DeepSeek-OCR-2";

    public string Device { get; init; } = "cpu";

    /// <summary>
    /// Weight dtype used to load the model: "float32" (default), "bfloat16",
    /// or "float16" (GPU only; on CPU it falls back to float32).
    /// On CPU, "bfloat16" halves the memory footprint but may change accuracy.
    /// </summary>
    public string DType { get; init; } = "float32";

    public string AttnImpl { get; init; } = "sdpa";

    public string? WorkingDirectory { get; init; }

    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromSeconds(120);

    public TimeSpan OcrRequestTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// When true, load the model on the Python server before StartAsync returns,
    /// so the first OCR request does not pay model download/loading latency.
    /// The warmup timeout is the larger of OcrRequestTimeout and BootstrapDownloadTimeout,
    /// since the first warmup is typically dominated by the model download.
    /// </summary>
    public bool WarmupOnStart { get; init; } = false;

    public TimeSpan BootstrapDownloadTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Callback to receive Python process output (stdout/stderr) in real-time.
    /// This includes tqdm progress bars, model loading messages, and inference logs.
    /// </summary>
    public PythonOutputReceivedHandler? OutputDataReceived { get; init; }

    /// <summary>
    /// Echo Python process output (bootstrap, model loading, inference progress)
    /// to the attached console so long operations show progress instead of a
    /// silent window. Automatically silenced while console output is redirected
    /// (pipes, CI logs). Default is true; OutputDataReceived keeps receiving
    /// every line regardless of this setting.
    /// </summary>
    public bool EchoServerOutputToConsole { get; init; } = true;
}

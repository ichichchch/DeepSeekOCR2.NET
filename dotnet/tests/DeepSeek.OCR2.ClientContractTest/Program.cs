using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepSeek.OCR2;

sealed class Program
{
    private sealed class CaptureHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post)
                throw new InvalidOperationException($"Expected POST, got {request.Method}.");

            if (request.RequestUri is null || !request.RequestUri.AbsolutePath.EndsWith("/ocr", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Expected /ocr, got {request.RequestUri}.");

            if (request.Content is null)
                throw new InvalidOperationException("Expected request content.");

            if (request.Content is not ByteArrayContent)
                throw new InvalidOperationException($"Expected ByteArrayContent, got {request.Content.GetType().FullName}.");

            var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var json = Encoding.UTF8.GetString(bytes);

            if (!json.Contains("\"image_base64\"", StringComparison.Ordinal))
                throw new InvalidOperationException("Missing image_base64 in JSON payload.");

            if (!json.Contains("\"prompt\"", StringComparison.Ordinal) || !json.Contains("Free OCR.", StringComparison.Ordinal))
                throw new InvalidOperationException("Missing prompt in JSON payload.");

            if (!json.Contains("AAEC", StringComparison.Ordinal))
                throw new InvalidOperationException("Missing expected base64 encoding for [0,1,2].");

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"text\":\"ok\",\"elapsed_ms\":1,\"output_dir\":\"x\",\"files\":[\"a\"]}",
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }

    public static async Task Main()
    {
        TestPythonVersionPolicy();
        Console.WriteLine("PASS python version policy");

        await TestClientContractAsync();
        Console.WriteLine("PASS contract");

        var pythonCommand = await ResolvePythonCommandAsync();
        if (pythonCommand is null)
        {
            Console.WriteLine("SKIP python integration tests (no python/python3 3.10+ on PATH)");
            return;
        }

        await TestFakeServerIntegrationAsync(pythonCommand);
        await TestStartupCancellationKillsProcessAsync(pythonCommand);
        Console.WriteLine("ALL PASS");
    }

    private static void TestPythonVersionPolicy()
    {
        var supported = new[]
        {
            new Version(3, 10, 11),
            new Version(3, 12, 0),
            new Version(3, 13, 1),
        };
        foreach (var version in supported)
        {
            if (!PythonRuntimeBootstrapper.IsSupportedPythonVersion(version))
                throw new InvalidOperationException($"Python {version} should be supported.");
        }

        var rejected = new[]
        {
            new Version(3, 9, 18),
            new Version(3, 14, 6), // conda base that broke bootstrap with torch==2.6.0
            new Version(4, 0, 0),
        };
        foreach (var version in rejected)
        {
            if (PythonRuntimeBootstrapper.IsSupportedPythonVersion(version))
                throw new InvalidOperationException($"Python {version} should be rejected.");
        }
    }

    private static async Task TestClientContractAsync()
    {
        using var httpClient = new HttpClient(new CaptureHandler())
        {
            BaseAddress = new Uri("http://localhost/"),
        };

        var client = new DeepSeekOcr2Client(httpClient);

        var request = new DeepSeekOcr2Request
        {
            ImageBytes = new byte[] { 0, 1, 2 },
            Prompt = "<image>\nFree OCR.",
        };

        var result = await client.RecognizeAsync(request).ConfigureAwait(false);

        if (result.Text != "ok")
            throw new InvalidOperationException($"Unexpected result: {result.Text}");
    }

    private static async Task<string?> ResolvePythonCommandAsync()
    {
        foreach (var command in new[] { "python", "python3" })
        {
            try
            {
                var psi = new ProcessStartInfo(command)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add("import sys; sys.exit(0 if sys.version_info >= (3, 10) else 1)");
                using var p = Process.Start(psi);
                if (p is null) continue;
                await p.WaitForExitAsync();
                if (p.ExitCode == 0)
                    return command;
            }
            catch
            {
                // Try the next candidate (Win32Exception when not found).
            }
        }

        return null;
    }

    private static async Task TestFakeServerIntegrationAsync(string pythonCommand)
    {
        Environment.SetEnvironmentVariable("DEEPSEEK_OCR2_FAKE", "1");
        Environment.SetEnvironmentVariable("DEEPSEEK_OCR2_FAKE_DELAY_MS", "150");

        var root = Path.Combine(Path.GetTempPath(), "deepseek-ocr2-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var receivedLines = new ConcurrentQueue<string>();
        var firstCallbackDone = 0;
        var customOutDir = Path.Combine(root, "custom-out");

        try
        {
            await using var session = await DeepSeekOcr2.CreateSessionAsync(new DeepSeekOcr2LocalServerOptions
            {
                PythonExecutablePath = pythonCommand,
                EnsureVenv = false,
                WorkingDirectory = root,
                WarmupOnStart = true,
                OutputDataReceived = (line, isErr) =>
                {
                    receivedLines.Enqueue($"{isErr}:{line}");
                    if (Interlocked.Exchange(ref firstCallbackDone, 1) == 0)
                        throw new InvalidOperationException("Simulated user callback failure");
                },
            });

            if (receivedLines.IsEmpty)
                throw new InvalidOperationException("Expected server startup output on callback.");

            var tasks = Enumerable.Range(0, 6).Select(i => session.Client.RecognizeAsync(new DeepSeekOcr2Request
            {
                ImageBytes = new byte[] { 1, 2, 3, 4 },
                Prompt = $"request-{i}",
            })).ToArray();

            var sw = Stopwatch.StartNew();
            var results = await Task.WhenAll(tasks);
            sw.Stop();

            for (var i = 0; i < results.Length; i++)
            {
                if (results[i].Text != $"<image>\nrequest-{i}")
                    throw new InvalidOperationException($"Response cross-talk or wrong text: expected '<image>\\nrequest-{i}', got '{results[i].Text}'.");
                if (results[i].OutputDirectory is not null || results[i].OutputFiles.Count != 0)
                    throw new InvalidOperationException("Temporary output directory was not cleaned up for non-persisted request.");
            }

            if (sw.ElapsedMilliseconds < 600)
                throw new InvalidOperationException($"Concurrent infer did not serialize (6x150ms finished in {sw.ElapsedMilliseconds}ms).");

            var leftoverDirs = Directory.GetDirectories(Path.GetTempPath(), "deepseek-ocr2-*");
            if (leftoverDirs.Length != 0)
            {
                // Temp dirs from before this run could exist; verify none were created during our non-persisted calls by checking timestamps.
                var freshLeftovers = leftoverDirs.Where(d => Directory.GetCreationTimeUtc(d) >= swStartGlobal).ToArray();
                if (freshLeftovers.Length != 0)
                    throw new InvalidOperationException($"Leaked temp output dirs: {string.Join(", ", freshLeftovers)}");
            }

            var persisted = await session.Client.RecognizeAsync(new DeepSeekOcr2Request
            {
                ImageBytes = new byte[] { 1, 2, 3 },
                Prompt = "persist-me",
                SaveResults = true,
            });
            if (string.IsNullOrEmpty(persisted.OutputDirectory) || !persisted.OutputFiles.Contains("result.mmd"))
                throw new InvalidOperationException("Expected saved result.mmd when SaveResults=true.");
            if (persisted.Text != "<image>\npersist-me")
                throw new InvalidOperationException($"Expected text read back from saved result.mmd, got '{persisted.Text}'.");
            if (!File.Exists(Path.Combine(persisted.OutputDirectory!, "result.mmd")))
                throw new InvalidOperationException("Saved result.mmd missing on disk.");
            Directory.Delete(persisted.OutputDirectory!, recursive: true);

            await session.Client.RecognizeAsync(new DeepSeekOcr2Request
            {
                ImageBytes = new byte[] { 1, 2, 3 },
                Prompt = "stale-seed",
                OutputDirectory = customOutDir,
                SaveResults = true,
            });
            var staleCheck = await session.Client.RecognizeAsync(new DeepSeekOcr2Request
            {
                ImageBytes = new byte[] { 1, 2, 3 },
                Prompt = "stale-check",
                OutputDirectory = customOutDir,
                SaveResults = false,
            });
            if (staleCheck.OutputFiles.Count != 0)
                throw new InvalidOperationException("Stale result.mmd reported for save_results=false request.");

            if (!receivedLines.Any(l => l.Contains("[deepseek-ocr2] ocr start", StringComparison.Ordinal)))
                throw new InvalidOperationException("Expected '[deepseek-ocr2] ocr start' progress lines from the server.");
            if (!receivedLines.Any(l => l.Contains("[deepseek-ocr2] ocr done", StringComparison.Ordinal)))
                throw new InvalidOperationException("Expected '[deepseek-ocr2] ocr done' progress lines from the server.");

            Console.WriteLine($"PASS fake server integration (6 concurrent infer serialized in {sw.ElapsedMilliseconds}ms)");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DEEPSEEK_OCR2_FAKE", null);
            Environment.SetEnvironmentVariable("DEEPSEEK_OCR2_FAKE_DELAY_MS", null);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static readonly DateTime swStartGlobal = DateTime.UtcNow;

    private static Process[] GetPythonProcesses()
    {
        var processes = new List<Process>();
        foreach (var name in new[] { "python", "python3" })
        {
            try
            {
                processes.AddRange(Process.GetProcessesByName(name));
            }
            catch
            {
            }
        }

        return processes.ToArray();
    }

    private static async Task TestStartupCancellationKillsProcessAsync(string pythonCommand)
    {
        var root = Path.Combine(Path.GetTempPath(), "deepseek-ocr2-cancel-test-" + Guid.NewGuid().ToString("N"));
        var beforePids = GetPythonProcesses().Select(p => p.Id).ToHashSet();

        try
        {
            using var cts = new CancellationTokenSource(150);
            var cancelled = false;
            try
            {
                await DeepSeekOcr2.CreateSessionAsync(new DeepSeekOcr2LocalServerOptions
                {
                    PythonExecutablePath = pythonCommand,
                    EnsureVenv = false,
                    WorkingDirectory = root,
                    StartupTimeout = TimeSpan.FromSeconds(30),
                }, cts.Token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            if (!cancelled)
                throw new InvalidOperationException("Expected startup cancellation.");

            await Task.Delay(1000);
            var leaked = GetPythonProcesses().Where(p => !beforePids.Contains(p.Id)).ToArray();
            if (leaked.Length != 0)
            {
                foreach (var p in leaked)
                {
                    try { p.Kill(true); } catch { }
                }
                throw new InvalidOperationException($"Orphan python process survived cancelled startup (PID {string.Join(",", leaked.Select(p => p.Id))}).");
            }

            Console.WriteLine("PASS startup cancellation kills python process");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}

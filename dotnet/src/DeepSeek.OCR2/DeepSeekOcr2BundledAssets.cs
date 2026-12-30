using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DeepSeek.OCR2;

internal static class DeepSeekOcr2BundledAssets
{
    private static bool ContainsAnyFile(string directory, string pattern)
    {
        try
        {
            foreach (var _ in Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories))
                return true;
        }
        catch
        {
        }

        return false;
    }

    private static string? TryGetBundledRoot()
    {
        var baseDir = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(baseDir))
            return null;

        var candidate = Path.Combine(baseDir, "DeepSeek.OCR2", "bundled");
        return Directory.Exists(candidate) ? candidate : null;
    }

    internal static string? GetCurrentRid()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "win-x64",
                Architecture.Arm64 => "win-arm64",
                _ => null,
            };
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "linux-x64",
                Architecture.Arm64 => "linux-arm64",
                _ => null,
            };
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "osx-x64",
                Architecture.Arm64 => "osx-arm64",
                _ => null,
            };
        }

        return null;
    }

    public static string? TryGetBundledModelDirectory()
    {
        var root = TryGetBundledRoot();
        if (string.IsNullOrWhiteSpace(root))
            return null;

        var candidate = Path.Combine(root, "models", "DeepSeek-OCR-2");
        if (!Directory.Exists(candidate))
            return null;

        if (ContainsAnyFile(candidate, "*.safetensors") || ContainsAnyFile(candidate, "*.bin"))
            return candidate;

        if (File.Exists(Path.Combine(candidate, "config.json")))
            return candidate;

        return null;
    }

    public static string? TryGetBundledWheelsDirectory()
    {
        var root = TryGetBundledRoot();
        if (string.IsNullOrWhiteSpace(root))
            return null;

        var rid = GetCurrentRid();
        if (rid is null)
            return null;

        var candidate = Path.Combine(root, "wheels", rid);
        if (!Directory.Exists(candidate))
            return null;

        return ContainsAnyFile(candidate, "*.whl") ? candidate : null;
    }

    public static string? TryGetBundledPythonExecutable()
    {
        var root = TryGetBundledRoot();
        if (string.IsNullOrWhiteSpace(root))
            return null;

        var rid = GetCurrentRid();
        if (rid is null)
            return null;

        var pythonRoot = Path.Combine(root, "python", rid);
        if (!Directory.Exists(pythonRoot))
            return null;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return FindWindowsPythonExecutable(pythonRoot);

        return FindUnixPythonExecutable(pythonRoot);
    }

    private static string? FindWindowsPythonExecutable(string pythonRoot)
    {
        foreach (var dir in Directory.GetDirectories(pythonRoot))
        {
            var exe = Path.Combine(dir, "python.exe");
            if (File.Exists(exe))
                return exe;
        }

        var direct = Path.Combine(pythonRoot, "python.exe");
        return File.Exists(direct) ? direct : null;
    }

    private static string? FindUnixPythonExecutable(string pythonRoot)
    {
        foreach (var dir in Directory.GetDirectories(pythonRoot))
        {
            var exe = FindPythonInUnixBin(Path.Combine(dir, "bin"));
            if (exe is not null)
                return EnsureUnixExecutable(exe);
        }

        var direct = FindPythonInUnixBin(Path.Combine(pythonRoot, "bin"));
        return direct is not null ? EnsureUnixExecutable(direct) : null;
    }

    private static string? FindPythonInUnixBin(string binDir)
    {
        if (!Directory.Exists(binDir))
            return null;

        foreach (var name in new[] { "python3", "python" })
        {
            var candidate = Path.Combine(binDir, name);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string EnsureUnixExecutable(string path)
    {
        // NuGet restore does not preserve the unix permission bits, so the
        // packaged interpreter is re-marked executable before first launch.
        // File.SetUnixFileMode exists on .NET 6+ runtimes only; netstandard2.0
        // consumers on older runtimes fall through and surface the OS error.
        try
        {
            var unixFileModeType = typeof(File).Assembly.GetType("System.IO.UnixFileMode");
            var method = unixFileModeType is null
                ? null
                : typeof(File).GetMethod("SetUnixFileMode", new[] { typeof(string), unixFileModeType });
            if (method is null || !method.IsStatic)
                return path;

            var mode = Enum.Parse(
                unixFileModeType!,
                "UserRead, UserWrite, UserExecute, GroupRead, GroupExecute, OtherRead, OtherExecute");
            method.Invoke(null, new object[] { path, mode });
        }
        catch
        {
        }

        return path;
    }
}

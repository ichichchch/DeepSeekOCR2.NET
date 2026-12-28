using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace DeepSeek.OCR2;

internal static class EmbeddedPythonScripts
{
    private const string ServerFileName = "deepseek_ocr2_http_server.py";
    private const string RuntimeRequirementsFileName = "requirements_runtime.txt";

    public static string ExtractServerScript(string targetDirectory)
    {
        return ExtractFile(targetDirectory, ServerFileName);
    }

    public static string ExtractRuntimeRequirements(string targetDirectory)
    {
        return ExtractFile(targetDirectory, RuntimeRequirementsFileName);
    }

    private static string ExtractFile(string targetDirectory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(targetDirectory))
            throw new ArgumentException("Target directory is required.", nameof(targetDirectory));
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is required.", nameof(fileName));

        Directory.CreateDirectory(targetDirectory);

        var targetPath = Path.Combine(targetDirectory, fileName);

        var assembly = typeof(EmbeddedPythonScripts).GetTypeInfo().Assembly;
        var resourceName = assembly
            .GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith($".Python.{fileName}", StringComparison.Ordinal));

        if (resourceName is null)
            throw new InvalidOperationException($"Embedded resource not found: {fileName}");

        byte[] content;
        using (var stream = assembly.GetManifestResourceStream(resourceName))
        {
            if (stream is null)
                throw new InvalidOperationException($"Failed to open embedded resource: {resourceName}");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            content = ms.ToArray();
        }

        try
        {
            if (File.Exists(targetPath) && content.SequenceEqual(File.ReadAllBytes(targetPath)))
                return targetPath;
        }
        catch (IOException)
        {
        }

        var tmpPath = Path.Combine(targetDirectory, $".{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tmpPath, content);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Copy(tmpPath, targetPath, overwrite: true);
                    break;
                }
                catch (IOException) when (attempt < 10)
                {
                    Thread.Sleep(100);
                }
            }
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

        return targetPath;
    }
}

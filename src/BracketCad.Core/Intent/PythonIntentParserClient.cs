using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using BracketCad.Core.Models;
using BracketCad.Core.Serialization;

namespace BracketCad.Core.Intent;

/// <summary>
/// Invokes the isolated Python intent parser via <see cref="ProcessStartInfo.ArgumentList"/>
/// (never shell string concatenation), enforces a timeout, and re-validates returned JSON
/// through <see cref="BracketParameterJsonLoader"/> as untrusted input.
/// </summary>
public sealed class PythonIntentParserClient : IIntentParser
{
    private readonly string _pythonExecutable;
    private readonly string _sourceDirectory;
    private readonly TimeSpan _timeout;

    public PythonIntentParserClient(
        string pythonExecutable,
        string sourceDirectory,
        TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(pythonExecutable))
        {
            throw new ArgumentException("Python executable path must not be empty.", nameof(pythonExecutable));
        }

        if (string.IsNullOrWhiteSpace(sourceDirectory))
        {
            throw new ArgumentException("Source directory path must not be empty.", nameof(sourceDirectory));
        }

        _pythonExecutable = pythonExecutable;
        _sourceDirectory = sourceDirectory;
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    public static PythonIntentParserClient CreateDefault(string repositoryRoot)
    {
        var venvPython = Path.Combine(repositoryRoot, ".venv", "Scripts", "python.exe");
        var pythonExecutable = File.Exists(venvPython) ? venvPython : "python";
        var sourceDir = Path.Combine(repositoryRoot, "src");
        return new PythonIntentParserClient(pythonExecutable, sourceDir);
    }

    public async Task<IntentParseResult> ParseAsync(
        string requestText,
        BracketPolicyOptions? options = null,
        CancellationToken cancellationToken = default,
        BracketParameters? currentParameters = null)
    {
        options ??= new BracketPolicyOptions();

        if (string.IsNullOrWhiteSpace(requestText))
        {
            return new IntentParseResult(false, null, [], [], ["Input request text is empty."]);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = _pythonExecutable,
            WorkingDirectory = _sourceDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var parserScriptPath = Path.Combine(_sourceDirectory, "BracketCad.Intent", "intent_parser.py");
        startInfo.ArgumentList.Add(parserScriptPath);
        startInfo.ArgumentList.Add("--text");
        startInfo.ArgumentList.Add(requestText);

        if (currentParameters is not null)
        {
            startInfo.ArgumentList.Add("--current-json");
            startInfo.ArgumentList.Add(JsonSerializer.Serialize(currentParameters));
        }

        if (options.DefaultWidthMm is double defaultWidth)
        {
            startInfo.ArgumentList.Add("--default-width");
            startInfo.ArgumentList.Add(defaultWidth.ToString("G", CultureInfo.InvariantCulture));
        }

        if (options.AllowDefaultBendRadiusToThickness)
        {
            startInfo.ArgumentList.Add("--default-bend-radius-to-thickness");
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new IntentParseResult(
                    false,
                    null,
                    [],
                    [],
                    [$"Failed to start Python intent parser executable '{_pythonExecutable}'."]);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return new IntentParseResult(
                false,
                null,
                [],
                [],
                [$"Python intent parser executable not found: '{_pythonExecutable}'. Create .venv and install src/BracketCad.Intent/requirements.txt."]);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        string stdout;
        string stderr;
        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            stdout = await stdoutTask.ConfigureAwait(false);
            stderr = await stderrTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Process already exited.
            }

            return new IntentParseResult(
                false,
                null,
                [],
                [],
                [$"Python intent parser timed out after {_timeout.TotalSeconds:G} seconds."]);
        }

        if (string.IsNullOrWhiteSpace(stdout))
        {
            var detail = string.IsNullOrWhiteSpace(stderr) ? "No output received." : stderr.Trim();
            return new IntentParseResult(
                false,
                null,
                [],
                [],
                [$"Python intent parser failed (exit code {process.ExitCode}): {detail}"]);
        }

        return ParseEnvelopeAndRevalidate(stdout, options);
    }

    private static IntentParseResult ParseEnvelopeAndRevalidate(string json, BracketPolicyOptions options)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return new IntentParseResult(false, null, [], [], [$"Malformed JSON from intent parser: {ex.Message}"]);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new IntentParseResult(false, null, [], [], ["Intent parser response must be a JSON object."]);
            }

            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() : null;
            var assumptions = ReadStringArray(root, "assumptions");
            var warnings = ReadStringArray(root, "warnings");
            var errors = ReadStringArray(root, "errors");

            if (!string.Equals(status, "ok", StringComparison.Ordinal))
            {
                if (errors.Count == 0)
                {
                    errors = ["Intent parser returned an error without details."];
                }
                return new IntentParseResult(false, null, assumptions, warnings, errors);
            }

            if (!root.TryGetProperty("parameters", out var parametersEl) || parametersEl.ValueKind != JsonValueKind.Object)
            {
                return new IntentParseResult(false, null, assumptions, warnings, ["Intent parser returned status 'ok' without a 'parameters' object."]);
            }

            // Treat parser output as untrusted input and re-validate strictly in C#.
            try
            {
                var loaded = BracketParameterJsonLoader.LoadFromJson(parametersEl.GetRawText(), options);
                var mergedAssumptions = assumptions.Concat(loaded.Assumptions).Distinct(StringComparer.Ordinal).ToList();
                return new IntentParseResult(true, loaded.Parameters, mergedAssumptions, warnings, []);
            }
            catch (BracketInputException ex)
            {
                return new IntentParseResult(false, null, assumptions, warnings, ex.Errors);
            }
        }
    }

    private static List<string> ReadStringArray(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is string text)
            {
                list.Add(text);
            }
        }

        return list;
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace IdentityServer.U1.Fixtures;

internal sealed class LocalProcess : IDisposable
{
    private readonly Process process;
    private readonly ConcurrentQueue<string> diagnostics = new();

    public LocalProcess(string directory, string assembly, string url, IReadOnlyDictionary<string, string> environment,
        string? argument = null)
    {
        if (!File.Exists(assembly))
        {
            throw new FileNotFoundException("Build the fixture application first.", assembly);
        }

        var options = new ProcessStartInfo
        {
            FileName = "dotnet", WorkingDirectory = directory, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        options.ArgumentList.Add(assembly);
        if (argument is not null)
        {
            options.ArgumentList.Add(argument);
        }
        options.Environment["ASPNETCORE_URLS"] = url;
        options.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        foreach (var (name, value) in environment)
        {
            options.Environment[name] = value;
        }

        process = Process.Start(options) ?? throw new InvalidOperationException("Could not start the fixture application.");
        process.OutputDataReceived += (_, eventArgs) => Capture(eventArgs.Data);
        process.ErrorDataReceived += (_, eventArgs) => Capture(eventArgs.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    public async Task<int> WaitForExitAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync(deadline.Token);
        return process.ExitCode;
    }

    public async Task WaitForReadyAsync(Uri uri, HttpStatusCode expected, string? host = null)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        if (host is not null)
        {
            client.DefaultRequestHeaders.Host = host;
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var lastResult = "No HTTP response.";
        try
        {
            while (!process.HasExited)
            {
                try
                {
                    using var response = await client.GetAsync(uri, deadline.Token);
                    if (response.StatusCode == expected)
                    {
                        return;
                    }
                    lastResult = $"Expected HTTP {(int)expected}, got {(int)response.StatusCode}.";
                }
                catch (HttpRequestException exception)
                {
                    lastResult = $"HTTP connection failed ({exception.HttpRequestError}).";
                }
                catch (OperationCanceledException) when (!deadline.IsCancellationRequested)
                {
                    lastResult = "Individual readiness probe timed out.";
                }

                await Task.Delay(TimeSpan.FromMilliseconds(150), deadline.Token);
            }
        }
        catch (OperationCanceledException)
        {
            throw Failure(lastResult);
        }

        throw Failure(lastResult);
    }

    public string Details
    {
        get
        {
            var lines = diagnostics.ToArray();
            var exceptions = lines.Where(line => line.TrimStart().StartsWith("System.", StringComparison.Ordinal) &&
                line.Contains("Exception:", StringComparison.Ordinal));
            return string.Join(Environment.NewLine, exceptions.Concat(lines.TakeLast(30)).Distinct());
        }
    }

    public void Dispose()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }

        process.Dispose();
    }

    private InvalidOperationException Failure(string lastResult) =>
        new($"Local fixture did not become ready. {lastResult} {string.Join(' ', diagnostics.TakeLast(10))}");

    private void Capture(string? message)
    {
        if (message is not null && !message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Enqueue(message);
        }
    }
}

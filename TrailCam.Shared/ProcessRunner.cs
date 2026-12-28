using System.Diagnostics;
using System.Text;

namespace TrailCam.Shared;

public sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);

public static class ProcessRunner
{
    // ArgumentList avoids shell interpretation and correctly handles spaces and quotes.
    public static async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> arguments,
        CancellationToken cancellation, TimeSpan timeout, Action<string>? stdoutLine = null)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new FileNotFoundException("Executable not found: " + executable);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        start.Environment["AV_LOG_FORCE_NOCOLOR"] = "1";
        using var process = Process.Start(start) ?? throw new IOException("Could not launch " + executable);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        void Kill()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }
        using var registration = limit.Token.Register(Kill);
        limit.CancelAfter(timeout);
        try
        {
            process.StandardInput.Close();
            async Task<string> ReadOutput()
            {
                if (stdoutLine is null) return await process.StandardOutput.ReadToEndAsync(limit.Token).ConfigureAwait(false);
                var buffer = new StringBuilder();
                while (await process.StandardOutput.ReadLineAsync(limit.Token).ConfigureAwait(false) is string line)
                {
                    buffer.AppendLine(line);
                    stdoutLine(line);
                }
                return buffer.ToString();
            }
            var stdout = ReadOutput();
            var stderr = process.StandardError.ReadToEndAsync(limit.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(limit.Token)).ConfigureAwait(false);
            limit.Token.ThrowIfCancellationRequested();
            return new(process.ExitCode, stdout.Result, stderr.Result);
        }
        catch
        {
            Kill();
            // Bounded cleanup, including when cancellation interrupted pipe reads.
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (Exception ex) when (ex is TimeoutException or InvalidOperationException) { }
            cancellation.ThrowIfCancellationRequested();
            if (limit.IsCancellationRequested) throw new TimeoutException(Path.GetFileName(executable) + " timed out.");
            throw;
        }
    }
    public static async Task<ProcessResult> CheckedAsync(string executable, IEnumerable<string> arguments,
        CancellationToken cancellation)
    {
        var r = await RunAsync(executable, arguments, cancellation, TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        if (r.ExitCode == 0) return r;
        string detail = r.Stderr.Trim();
        if (detail.Length > 2000) detail = detail[..2000];
        throw new IOException($"{Path.GetFileName(executable)} exited with code {r.ExitCode}. {detail}");
    }
}

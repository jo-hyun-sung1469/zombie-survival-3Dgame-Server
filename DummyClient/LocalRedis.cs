using System.Diagnostics;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using StackExchange.Redis;

namespace DummyClient;

internal sealed class LocalRedis(string repositoryRoot, string runId) : IAsyncDisposable
{
    private Process? process;
    private string? distribution;
    private int linuxProcessId;
    private readonly string scratchRoot = Path.GetFullPath(Path.Combine(repositoryRoot, "DummyClient", "temp-build")) + Path.DirectorySeparatorChar;
    private string DirectoryPath => Path.Combine(scratchRoot, runId + "-redis");
    public string RedisConnection { get; private set; } = string.Empty;
    public string Version { get; private set; } = "";

    public async Task StartAsync(string executable, CancellationToken ct)
    {
        var wsl = executable.StartsWith("wsl:", StringComparison.OrdinalIgnoreCase);
        if (!wsl && !File.Exists(executable)) throw new InvalidOperationException("Redis 실행 파일을 찾지 못했습니다. --redis 경로를 지정하세요.");
        Directory.CreateDirectory(DirectoryPath);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var info = new ProcessStartInfo(wsl ? "wsl.exe" : executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = wsl ? repositoryRoot : DirectoryPath,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (wsl)
        {
            var parts = executable.Split(':', 3);
            distribution = parts[1];
            var libraryPath = (Path.GetDirectoryName(Path.GetDirectoryName(parts[2])) ?? "")
                .Replace('\\', '/') + "/lib/x86_64-linux-gnu";
            foreach (var argument in new[] { "-d", distribution, "--exec", "env", "LD_LIBRARY_PATH=" + libraryPath, parts[2] })
                info.ArgumentList.Add(argument);
        }
        foreach (var argument in new[] { "--bind", "127.0.0.1", "--port", port.ToString(),
                     "--requirepass", credential, "--appendonly", "no", "--dir", wsl ? ToLinuxPath(DirectoryPath) : DirectoryPath })
            info.ArgumentList.Add(argument);
        process = Process.Start(info) ?? throw new InvalidOperationException("격리 Redis 시작 실패.");
        var startupLogs = new ConcurrentQueue<string>();
        void Capture(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            startupLogs.Enqueue(e.Data.Replace(credential, "[redacted]", StringComparison.Ordinal));
            while (startupLogs.Count > 8) startupLogs.TryDequeue(out _);
        }
        process.OutputDataReceived += Capture;
        process.ErrorDataReceived += Capture;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var settings = new Dictionary<string, string>
        {
            ["password"] = credential, ["abortConnect"] = "true", ["connectTimeout"] = "1000",
            ["connectRetry"] = "1", ["syncTimeout"] = "3000", ["allowAdmin"] = "true"
        };
        var configuration = ConfigurationOptions.Parse($"127.0.0.1:{port}," +
            string.Join(",", settings.Select(x => $"{x.Key}={x.Value}")));
        RedisConnection = configuration.ToString(includePassword: true);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        string lastFailure = "";
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (process.HasExited || DateTime.UtcNow > deadline)
                throw new InvalidOperationException("격리 Redis 준비 실패. " + lastFailure + " / " + string.Join(" / ", startupLogs));
            try
            {
                using var connection = await ConnectionMultiplexer.ConnectAsync(configuration).WaitAsync(ct);
                await connection.GetDatabase().PingAsync().WaitAsync(ct);
                var server = connection.GetServer("127.0.0.1", port);
                Version = server.Version.ToString();
                if (wsl)
                {
                    var serverInfo = await server.InfoAsync("server").WaitAsync(ct);
                    linuxProcessId = int.Parse(serverInfo.SelectMany(x => x).Single(x => x.Key == "process_id").Value);
                }
                return;
            }
            catch (RedisConnectionException ex)
            {
                lastFailure = ex.Message.Replace(credential, "[redacted]", StringComparison.Ordinal);
                await Task.Delay(500, ct);
            }
        }
    }

    public async Task StopAsync()
    {
        if (process is not null)
        {
            if (!process.HasExited && !string.IsNullOrEmpty(RedisConnection))
            {
                try
                {
                    using var connection = await ConnectionMultiplexer.ConnectAsync(RedisConnection).WaitAsync(TimeSpan.FromSeconds(5));
                    await connection.GetServer(connection.GetEndPoints().Single()).ExecuteAsync("SHUTDOWN", "NOSAVE").WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception) { }
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (TimeoutException) { }
            }
            if (!process.HasExited && distribution is not null && linuxProcessId > 0)
            {
                var stopInfo = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true };
                foreach (var argument in new[] { "-d", distribution, "--exec", "/bin/kill", "-TERM", linuxProcessId.ToString() })
                    stopInfo.ArgumentList.Add(argument);
                using var stop = Process.Start(stopInfo);
                if (stop is not null) await stop.WaitForExitAsync();
            }
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            process.Dispose();
            process = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        var target = Path.GetFullPath(DirectoryPath);
        if (!target.StartsWith(scratchRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("임시 Redis 경로 검증 실패.");
        for (var attempt = 0; Directory.Exists(target); attempt++)
        {
            try { Directory.Delete(target, recursive: true); }
            catch (IOException) when (attempt < 10) { await Task.Delay(500); }
        }
    }

    public static string ToLinuxPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.Length < 3 || full[1] != ':') throw new ArgumentException("WSL 변환에는 드라이브 경로가 필요합니다.");
        return "/mnt/" + char.ToLowerInvariant(full[0]) + "/" + full[3..].Replace('\\', '/');
    }
}

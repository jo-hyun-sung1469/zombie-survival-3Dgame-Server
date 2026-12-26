using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using MySqlConnector;

namespace DummyClient;

internal sealed class LocalMySql : IAsyncDisposable
{
    private Process? process;
    private Process? databaseWorker;
    private readonly string directory;
    private readonly string scratchRoot;
    public string DatabaseConnection { get; private set; } = string.Empty;
    public string Version { get; private set; } = "";
    public Process? Process => databaseWorker;

    public LocalMySql(string repositoryRoot, string runId)
    {
        scratchRoot = Path.GetFullPath(Path.Combine(repositoryRoot, "DummyClient", "temp-build")) + Path.DirectorySeparatorChar;
        directory = Path.GetFullPath(Path.Combine(scratchRoot, runId));
    }

    public async Task StartAsync(string executable, CancellationToken cancellationToken)
    {
        if (!File.Exists(executable))
            throw new InvalidOperationException("MySQL 실행 파일을 찾지 못했습니다. --mysql 경로를 지정하세요.");
        Directory.CreateDirectory(directory);
        using (var initialize = Start(executable, "--no-defaults", "--initialize-insecure",
                   $"--basedir={Path.GetDirectoryName(Path.GetDirectoryName(executable))}", $"--datadir={directory}"))
        {
            await initialize.WaitForExitAsync(cancellationToken);
            if (initialize.ExitCode != 0)
                throw new InvalidOperationException("격리 MySQL 초기화 실패. 임시 데이터 디렉터리의 .err 로그를 확인하세요.");
        }
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        process = Start(executable, "--no-defaults", $"--datadir={directory}",
            "--bind-address=127.0.0.1", $"--port={port}", "--mysqlx=0",
            "--max-connections=220", "--innodb-buffer-pool-size=268435456");
        var settings = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)port, UserID = "root",
            SslMode = MySqlSslMode.Disabled, AllowPublicKeyRetrieval = true,
            ConnectionTimeout = 2, Pooling = false
        };
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (process.HasExited || DateTime.UtcNow >= deadline)
                throw new InvalidOperationException("격리 MySQL이 준비되지 않았습니다.");
            try
            {
                await using var connection = new MySqlConnection(settings.ConnectionString);
                await connection.OpenAsync(cancellationToken);
                var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                await using (var credentialCommand = new MySqlCommand("ALTER USER 'root'@'localhost' IDENTIFIED BY @credential", connection))
                {
                    credentialCommand.Parameters.AddWithValue("@credential", credential);
                    await credentialCommand.ExecuteNonQueryAsync(cancellationToken);
                }
                settings["Pwd"] = credential;
                await using var create = new MySqlCommand(
                    "CREATE DATABASE dummy_load CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci", connection);
                await create.ExecuteNonQueryAsync(cancellationToken);
                await using var version = new MySqlCommand("SELECT VERSION()", connection);
                Version = (string)(await version.ExecuteScalarAsync(cancellationToken) ?? "unknown");
                await using var pidCommand = new MySqlCommand("SELECT @@pid_file", connection);
                var pidFile = Path.GetFullPath((string)(await pidCommand.ExecuteScalarAsync(cancellationToken)
                    ?? throw new InvalidOperationException("MySQL PID 파일이 없습니다.")));
                if (!pidFile.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("MySQL PID 경로가 격리 데이터 디렉터리 밖에 있습니다.");
                var workerId = int.Parse((await File.ReadAllTextAsync(pidFile, cancellationToken)).Trim());
                databaseWorker = System.Diagnostics.Process.GetProcessById(workerId);
                break;
            }
            catch (MySqlException) when (string.IsNullOrEmpty(settings.Password))
            {
                await Task.Delay(500, cancellationToken);
            }
        }
        settings.Database = "dummy_load";
        settings.Pooling = true;
        settings.MaximumPoolSize = 100;
        settings.ConnectionTimeout = 30;
        DatabaseConnection = settings.ConnectionString;
    }

    private static Process Start(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return System.Diagnostics.Process.Start(info) ?? throw new InvalidOperationException("MySQL 시작 실패.");
    }

    public async ValueTask DisposeAsync()
    {
        if (process is not null)
        {
            if (!process.HasExited)
            {
                try
                {
                    await using var connection = new MySqlConnection(DatabaseConnection);
                    await connection.OpenAsync();
                    await using var command = new MySqlCommand("SHUTDOWN", connection);
                    await command.ExecuteNonQueryAsync();
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    await process.WaitForExitAsync(deadline.Token);
                }
                catch (Exception) { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            }
            await process.WaitForExitAsync();
            process.Dispose();
        }
        MySqlConnection.ClearAllPools();
        databaseWorker?.Dispose();
        // Only this run's random scratch directory is eligible for recursive removal.
        var target = Path.GetFullPath(directory);
        if (!target.StartsWith(scratchRoot, StringComparison.OrdinalIgnoreCase) || target == scratchRoot.TrimEnd(Path.DirectorySeparatorChar))
            throw new InvalidOperationException("임시 MySQL 경로 검증 실패.");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
    }
}

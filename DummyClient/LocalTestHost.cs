using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using zombie_survival_3Dgame_Server.Auth;

namespace DummyClient;

internal sealed class TestMailbox : IEmailSender
{
    private readonly ConcurrentDictionary<string, string> codes = new();
    public Task SendRegisterVerificationCodeAsync(string email, string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        codes[email] = code;
        return Task.CompletedTask;
    }
    public string Take(string email) => codes.TryRemove(email, out var code)
        ? code : throw new InvalidOperationException("테스트 메일함에 인증 코드가 없습니다.");
}

internal sealed class ServerLog : ILoggerProvider
{
    private readonly ConcurrentDictionary<string, long> counts = new();
    public IReadOnlyDictionary<string, long> Counts => counts;
    public ILogger CreateLogger(string categoryName) => new Entry(categoryName, counts);
    public void Dispose() { }
    private sealed class Entry(string category, ConcurrentDictionary<string, long> counts) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(level))
                counts.AddOrUpdate($"{level}: {category} / {eventId.Id} / {exception?.GetType().Name ?? "없음"}", 1, (_, count) => count + 1);
        }
    }
}

internal sealed class LocalTestHost(string contentRoot, TestMailbox mailbox, ServerLog log)
    : WebApplicationFactory<AuthController>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(contentRoot);
        builder.UseEnvironment("DummyLoadTest");
        builder.ConfigureLogging(logging => logging
            .AddFilter<ConsoleLoggerProvider>((_, _) => false).AddProvider(log));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(mailbox);
            services.Configure<MvcOptions>(options => options.Conventions.Add(new DisableAuthRateLimit()));
        });
    }

    private sealed class DisableAuthRateLimit : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            foreach (var controller in application.Controllers.Where(x => x.ControllerType.AsType() == typeof(AuthController)))
                foreach (var action in controller.Actions)
                    foreach (var selector in action.Selectors)
                        selector.EndpointMetadata.Add(new DisableRateLimitingAttribute());
        }
    }
}

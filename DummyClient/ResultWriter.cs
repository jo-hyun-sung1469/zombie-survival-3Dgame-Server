using System.Runtime.InteropServices;
using System.Text;

namespace DummyClient;

internal static class ResultWriter
{
    public static async Task WriteAsync(RunResult result)
    {
        if (result.Options.Scenario == RunScenario.Rewards)
        {
            await RewardResultWriter.WriteAsync(result);
            return;
        }
        var options = result.Options;
        var text = new StringBuilder();
        text.AppendLine("# Dummy Client 실행 결과");
        text.AppendLine();
        text.AppendLine($"- 실행: {result.StartedAt:yyyy-MM-dd HH:mm:ss zzz} ~ {result.FinishedAt:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine($"- 결과: {result.Failure ?? "전체 시나리오 완료"}");
        text.AppendLine($"- 대상: Auth / Player / Gacha / Inventory, Kestrel 실제 TCP HTTP ({result.Address})");
        text.AppendLine($"- 요청한 고유 클라이언트: {options.Clients:N0}개, 본 부하 동시 실행 상한: {options.Concurrency:N0}개");
        text.AppendLine($"- 실제 관측 최대 활성 클라이언트: {result.Load.PeakClients:N0}개 / 진행 HTTP: {result.Load.PeakRequests:N0}개 (설정 상한과 구분)");
        text.AppendLine($"- 계정 준비 동시 실행 상한: {options.PreparationConcurrency}, 요청 타임아웃: {options.TimeoutSeconds}초, 자동 재시도: 없음");
        text.AppendLine($"- 환경: {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}, 논리 CPU {Environment.ProcessorCount}, {RuntimeInformation.ProcessArchitecture}");
        text.AppendLine($"- 전용 MySQL {result.DatabaseVersion}, 최대 DB 연결 220 / 연결 풀 100 / InnoDB 버퍼 256 MiB");
        text.AppendLine($"- 전용 Redis {result.RedisVersion}: readiness 검사만 수행, 기존 Redis와 분리");
        text.AppendLine("- 격리 설정: 임시 MySQL 인스턴스·DB, 무작위 계정 비밀번호·JWT 키, 인메모리 메일함, 테스트 호스트에서만 Auth 제한 해제. PlayerMutation 제한은 유지.");
        text.AppendLine("- 테스트 초기 골드 10,000, 공격력 강화 비용 150, 가챠 비용 100. 정상 최종 골드 9,750.");
        text.AppendLine();
        text.AppendLine("## 성능 부하");
        text.AppendLine();
        text.AppendLine("계정 준비와 워밍업은 본 부하에서 제외합니다. 각 가상 사용자는 요청을 순차 실행합니다. 지연시간은 클라이언트에서 HTTP 요청 전송부터 응답 본문·JSON 수신까지이며 대기 시간을 포함합니다. 타임아웃·실패 요청도 백분위에 포함합니다.");
        text.AppendLine();
        text.AppendLine("| 단계 | 시작 클라이언트 | 완료 | 실패 | 실제 최대 활성 클라이언트 | 최대 진행 HTTP | 요청 | 요청 실패 | 시간(초) | 처리량(req/s) |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var (label, metrics) in new[] { ("계정 준비", result.Preparation), ("본 부하", result.Load) })
            text.AppendLine($"| {label} | {metrics.Started:N0} | {metrics.Completed:N0} | {metrics.Failed:N0} | {metrics.PeakClients:N0} | {metrics.PeakRequests:N0} | {metrics.RequestCount:N0} | {metrics.RequestFailures:N0} | {metrics.Elapsed.TotalSeconds:F2} | {(metrics.Elapsed.TotalSeconds > 0 ? metrics.RequestCount / metrics.Elapsed.TotalSeconds : 0):F2} |");
        text.AppendLine();
        AppendOperations(text, "본 부하 API별 지연시간", result.Load);
        AppendOperations(text, "Auth 계정 준비 지연시간", result.Preparation);
        if (result.Resources is { } resources)
        {
            text.AppendLine($"- 본 부하 중 서버+클라이언트 합산 프로세스: 평균 CPU {resources.CombinedCpuPercent:F2}%, 최대 Working Set {MiB(resources.PeakCombinedWorkingSet):F2} MiB, 최대 관리 힙 {MiB(resources.PeakManagedBytes):F2} MiB");
            text.AppendLine($"- 전용 MySQL: 평균 CPU {resources.DatabaseCpuPercent:F2}%, 최대 Working Set {MiB(resources.PeakDatabaseWorkingSet):F2} MiB");
            text.AppendLine("- CPU는 논리 CPU 전체 용량을 100%로 정규화한 본 부하 구간 평균입니다. 메모리는 1초 간격 표본의 최댓값입니다.");
        }
        text.AppendLine();
        text.AppendLine("## 안정성");
        text.AppendLine();
        text.AppendLine($"- 전체 시나리오 완료율: {result.Load.Completed}/{options.Clients} ({100d * result.Load.Completed / options.Clients:F2}%)");
        text.AppendLine($"- 미시작 클라이언트: {options.Clients - result.Load.Started:N0}, 취소됨: {result.Cancelled}");
        text.AppendLine("- 시나리오: Auth.Me → Player 조회 → Inventory 조회 → Gacha 풀 조회 → 공격력 강화 → Gacha 뽑기 → Player/풀/Inventory 재조회 → 재로그인 (1명당 10요청).");
        text.AppendLine("- 검증: JWT 사용자 격리, 초기 골드, 강화 레벨·공격력 증가, 강화·뽑기 골드 차감, 보상 소유·남은 보상 수, 응답 JSON 계약.");
        foreach (var check in result.Checks) text.AppendLine("- " + check);
        if (result.DatabaseChecks.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("| MySQL 직접 조회 (워밍업 계정 제외, 음수 골드는 전용 DB 전체) | 실제 | 기대 |");
            text.AppendLine("|---|---:|---:|");
            foreach (var (label, count) in result.DatabaseChecks)
                text.AppendLine($"| {label} | {count:N0} | {(label == "음수 골드 수" ? 0 : options.Clients):N0} |");
        }
        text.AppendLine();
        text.AppendLine("## 오류");
        text.AppendLine();
        text.AppendLine("HTTP 429·5xx·네트워크 오류·타임아웃은 실패입니다. 별도 부정 요청 프로브에서 기대한 400·401은 정상 검증입니다. 한 클라이언트의 중간 요청이 실패하면 해당 흐름을 중단하며 실행되지 않은 후속 API는 요청 수에 포함하지 않습니다.");
        text.AppendLine();
        foreach (var (label, metrics) in new[] { ("계정 준비", result.Preparation), ("본 부하", result.Load), ("프로브", result.Probes) })
        {
            text.AppendLine($"- {label}: 요청 실패 {metrics.RequestFailures:N0}개");
            foreach (var (operation, metric) in metrics.Operations.OrderBy(x => x.Key))
                foreach (var (error, count) in metric.Errors.OrderByDescending(x => x.Value))
                    text.AppendLine($"  - {operation}: {error} × {count:N0}");
            foreach (var (error, count) in metrics.ScenarioErrors.OrderByDescending(x => x.Value).Take(30))
                text.AppendLine($"  - 시나리오: {error} × {count:N0}");
        }
        if (result.Failure is not null) text.AppendLine("- 실행 문제: " + result.Failure);
        text.AppendLine("- 자원 정리: " + (result.CleanupFailure ?? "테스트 호스트·전용 MySQL·Redis 종료, 해당 실행의 임시 데이터 파일 삭제 완료"));
        text.AppendLine();
        text.AppendLine("서버 로그는 범주·이벤트 ID·예외 형식별로 집계합니다. 본문·토큰·인증 코드·접속 문자열은 저장하지 않습니다.");
        text.AppendLine();
        foreach (var (label, count) in result.ServerLog.Counts.OrderByDescending(x => x.Value).Take(30))
            text.AppendLine($"- {label}: {count:N0}회");
        text.AppendLine();
        text.AppendLine("## 해석 범위와 재실행");
        text.AppendLine();
        text.AppendLine("- 서버와 부하 생성기가 같은 프로세스·PC의 CPU/메모리를 공유하므로 순수 서버 자원이나 운영 서버 최대 수용 인원으로 해석할 수 없습니다.");
        text.AppendLine($"- 이번 실행에서 관측한 동시 부하는 최대 {result.Load.PeakClients:N0}개 클라이언트입니다. 동시 실행 상한 설정만으로 {options.Concurrency:N0}개가 동시에 활성화됐다고 판단할 수 없습니다.");
        text.AppendLine("- 단일 회차의 동시 요청 테스트입니다. 장시간 soak, 외부 네트워크/TLS, 실제 SMTP 배달, Auth 원래 요청 제한, Redis 세션 기능은 부하 검증 대상이 아닙니다.");
        text.AppendLine("- 계정 준비에는 실제 인증 코드 발급·검증·회원가입·로그인과 원래 PasswordHasher를 사용합니다. 메일 전달만 테스트 메일함으로 대체합니다.");
        text.AppendLine("- 사전 복원에서 기존 전이 의존성 경고 확인: MySqlConnector 2.4.0 (NU1902), System.Security.Cryptography.Pkcs 10.0.0 (NU1902/NU1903). 이번 작업에서는 서버 패키지를 변경하지 않았습니다.");
        text.AppendLine();
        text.AppendLine("```powershell");
        text.AppendLine($"dotnet run --project DummyClient/DummyClient.csproj -c Release -- --clients {options.Clients} --concurrency {options.Concurrency} --prepare-concurrency {options.PreparationConcurrency} --timeout {options.TimeoutSeconds}");
        text.AppendLine("```");
        Directory.CreateDirectory(Path.GetDirectoryName(options.Output)!);
        var temporary = options.Output + ".tmp";
        await File.WriteAllTextAsync(temporary, text.ToString(), new UTF8Encoding(false));
        File.Move(temporary, options.Output, overwrite: true);
    }

    private static double MiB(long bytes) => bytes / 1024d / 1024;

    internal static void AppendOperations(StringBuilder text, string title, RunMetrics metrics)
    {
        text.AppendLine("### " + title);
        text.AppendLine();
        text.AppendLine("| API | 요청 | 실패 | 평균(ms) | p50 | p95 | p99 | 최대(ms) | HTTP 상태(0=응답 없음) |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---|");
        foreach (var (operation, metric) in metrics.Operations.OrderBy(x => x.Key))
        {
            var sorted = metric.Latencies.Order().ToArray();
            text.AppendLine($"| {operation} | {metric.Count:N0} | {metric.Failed:N0} | {sorted.Average():F2} | {RunMetrics.Percentile(sorted, .5):F2} | {RunMetrics.Percentile(sorted, .95):F2} | {RunMetrics.Percentile(sorted, .99):F2} | {sorted[^1]:F2} | {string.Join(", ", metric.Statuses.OrderBy(x => x.Key).Select(x => $"{x.Key}: {x.Value:N0}"))} |");
        }
        text.AppendLine();
    }
}

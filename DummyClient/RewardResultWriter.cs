using System.Text;

namespace DummyClient;

internal static class RewardResultWriter
{
    public static async Task WriteAsync(RunResult result)
    {
        var options = result.Options;
        var text = new StringBuilder();
        text.AppendLine("# 보상 기능 더미 클라이언트 검증 결과");
        text.AppendLine();
        text.AppendLine($"- 실행: {result.StartedAt:yyyy-MM-dd HH:mm:ss zzz} ~ {result.FinishedAt:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine($"- 결과: {result.Failure ?? "전체 시나리오 완료"}");
        text.AppendLine($"- 대상: Auth / GameSession / Reward / Inventory 골드 직접 검증, 실제 Kestrel HTTP ({result.Address})");
        text.AppendLine($"- 정상 흐름 계정 {options.Clients}개, 경계·장애용 추가 계정 {result.AuxiliaryAccounts}개");
        text.AppendLine($"- 정상 흐름 동시 실행 상한 {options.Concurrency}, 동시 청구 프로브 4건, 실제 정상 흐름 최대 활성 {result.Load.PeakClients}개");
        text.AppendLine($"- 전용 MySQL {result.DatabaseVersion}, 전용 Redis {result.RedisVersion}의 실제 Lua·TTL·연결 장애 사용");
        text.AppendLine("- 기본 초기 골드 10,000. 저장 데이터 부재 케이스는 기존 골드 없이 시작합니다. 전용 DB·임의 자격증명·가짜 메일함을 사용하며 Auth 제한만 테스트 호스트에서 해제합니다. PlayerMutation 제한은 유지합니다.");
        text.AppendLine("- 기능 검증 중 Cloud 전송은 끕니다. Redis 종료는 이번 실행의 테스트 프로세스에만 적용합니다.");
        text.AppendLine();
        text.AppendLine("## 성능 부하");
        text.AppendLine();
        text.AppendLine("소규모 기능 검증이며 처리 용량·운영 성능 비교 결과가 아닙니다. 정상 흐름과 의도적인 오류·Redis 중단 프로브의 지연시간을 분리합니다.");
        text.AppendLine();
        text.AppendLine("| 단계 | 완료 | 실패 | 요청 | 요청 실패 | 시간(초) |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach (var (label, metric) in new[] { ("계정 준비", result.Preparation), ("보상 정상 흐름", result.Load) })
            text.AppendLine($"| {label} | {metric.Completed} | {metric.Failed} | {metric.RequestCount} | {metric.RequestFailures} | {metric.Elapsed.TotalSeconds:F2} |");
        text.AppendLine();
        ResultWriter.AppendOperations(text, "정상 보상 흐름 API 지연시간", result.Load);
        ResultWriter.AppendOperations(text, "경계·동시성·장애 프로브 (기대 오류 응답 포함)", result.Probes);
        text.AppendLine("## 안정성");
        text.AppendLine();
        text.AppendLine($"- 정상 흐름 완료: {result.Load.Completed}/{options.Clients}, 취소됨: {result.Cancelled}");
        text.AppendLine($"- 검증 항목: {result.Verifications.Count(x => x.Passed)}/{result.Verifications.Count} 통과");
        text.AppendLine();
        text.AppendLine("| 검증 항목 | 결과 | 상세 |");
        text.AppendLine("|---|---|---|");
        foreach (var verification in result.Verifications)
            text.AppendLine($"| {verification.Name} | {(verification.Passed ? "PASS" : "FAIL")} | {verification.Detail.Replace('|', '/')} |");
        text.AppendLine();
        foreach (var check in result.Checks) text.AppendLine("- " + check);
        text.AppendLine();
        text.AppendLine("| MySQL 직접 조회 | 실제 | 기대 |");
        text.AppendLine("|---|---:|---:|");
        foreach (var (label, count) in result.DatabaseChecks)
            text.AppendLine($"| {label} | {count} | {result.DatabaseExpected[label]} |");
        text.AppendLine();
        text.AppendLine("## 오류");
        text.AppendLine();
        text.AppendLine("기대했던 400·401·404·409·503은 검증 성공입니다. 동시 청구는 200 또는 409만 허용하고, 최초 지급 응답 1건 및 DB 골드 증가 1회 여부를 확인합니다. 네트워크 오류·타임아웃·예상하지 않은 상태는 실패이며 자동 재시도하지 않습니다.");
        text.AppendLine();
        foreach (var (label, metrics) in new[] { ("계정 준비", result.Preparation), ("정상 흐름", result.Load), ("프로브", result.Probes) })
        {
            text.AppendLine($"- {label}: 요청 실패 {metrics.RequestFailures}건");
            foreach (var (operation, metric) in metrics.Operations.OrderBy(x => x.Key))
                foreach (var (error, count) in metric.Errors)
                    text.AppendLine($"  - {operation}: {error} × {count}");
            foreach (var (error, count) in metrics.ScenarioErrors)
                text.AppendLine($"  - 시나리오: {error} × {count}");
        }
        if (result.Failure is not null) text.AppendLine("- 실행 문제: " + result.Failure);
        text.AppendLine("- 자원 정리: " + (result.CleanupFailure ?? "테스트 호스트·전용 MySQL·Redis 종료와 이번 실행 임시 데이터 정리 완료"));
        text.AppendLine();
        text.AppendLine("서버 로그 집계에는 의도적으로 발생시킨 Redis 장애와 동시성 충돌이 포함됩니다. 메시지 원문·토큰·비밀번호·접속 문자열은 기록하지 않습니다.");
        text.AppendLine();
        foreach (var (label, count) in result.ServerLog.Counts.OrderByDescending(x => x.Value))
            text.AppendLine($"- {label}: {count}회");
        text.AppendLine();
        text.AppendLine("## 검증 범위와 재실행");
        text.AppendLine();
        text.AppendLine("- 세션 만료는 전용 SQL 행의 시작 시각을 과거로 배치합니다. Redis 진행 유실은 해당 테스트 세션 키만 삭제하며 실제 만료 대기 검증과는 구분합니다. TTL은 실제 Redis의 남은 시간으로 확인합니다.");
        text.AppendLine("- Redis 프로세스 종료와 SQL 확정 결과의 재청구는 실제 연결로 검사합니다. 종료한 Redis의 재시작·재연결 복구, 실제 전투 조작 판별, Unity UI·실제 SMTP는 포함하지 않습니다.");
        text.AppendLine("- 정상 API 동작은 기존 서버 서비스·SQL·Redis를 사용하며 골드 한도와 만료 조건 배치만 전용 DB에 직접 수행합니다.");
        text.AppendLine();
        text.AppendLine("```powershell");
        text.AppendLine($"dotnet run --project DummyClient/DummyClient.csproj -c Release -- --scenario rewards --clients {options.Clients} --concurrency {options.Concurrency}");
        text.AppendLine("```");
        Directory.CreateDirectory(Path.GetDirectoryName(options.Output)!);
        var temporary = options.Output + ".tmp";
        await File.WriteAllTextAsync(temporary, text.ToString(), new UTF8Encoding(false));
        File.Move(temporary, options.Output, overwrite: true);
    }
}

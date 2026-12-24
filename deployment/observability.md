# Grafana Cloud 연결

서버는 OpenTelemetry로 Grafana Cloud의 OTLP HTTPS 게이트웨이에 직접 전송합니다. 별도의 Grafana·Prometheus·Loki·Tempo 저장소를 게임 VM에 설치하지 않습니다. 기본값은 비활성이며, 사용하려면 Grafana Cloud의 연결 정보를 설정해야 합니다.

## 계정과 전송 자격증명

1. Grafana Cloud 무료 계정의 스택을 열고 **OpenTelemetry → Configure**에서 OTLP 기본 주소와 instance ID를 확인합니다. 주소는 일반적으로 `https://…grafana.net/otlp` 형식입니다. `/v1/traces` 같은 개별 경로는 붙이지 않습니다.
2. 전송용 토큰은 **metrics:write · logs:write · traces:write** 권한으로 생성합니다. Grafana 로그인 계정 ID가 아닌 **OpenTelemetry 카드에 표시된 instance ID**를 사용합니다.
3. 토큰은 Git에서 제외된 기존 `app.env`에 직접 저장합니다. 채팅·PR·스크린샷에 토큰이나 Basic 인증 헤더를 공유하지 않습니다. Linux의 `app.env`는 기존 절차대로 소유자 전용 0600 권한을 사용합니다.

```dotenv
OBSERVABILITY_ENABLED=true
GRAFANA_CLOUD_OTLP_ENDPOINT=https://your-gateway.grafana.net/otlp
GRAFANA_CLOUD_INSTANCE_ID=your-instance-id
GRAFANA_CLOUD_INGEST_TOKEN=
OBSERVABILITY_TRACE_SAMPLE_RATIO=0.1
```

`your-gateway`와 `your-instance-id`는 실제 스택 값으로 바꾸고 토큰은 파일에 직접 입력합니다. 설정이 비어 있는 상태에서 활성화하면 서버는 시작 시 설정 오류를 보고합니다. 기존 배포 절차로 새 서버 이미지를 준비한 뒤 `app.env`를 반영해 앱 컨테이너를 재생성해야 합니다. 이 저장소 작업만으로 운영 이미지나 실제 스택이 갱신되지는 않습니다.

로컬 실행은 Rider의 실행 환경변수 또는 .NET user secrets에 다음 대응 키를 설정합니다. `app.env`는 Docker Compose용이므로 `dotnet run`이 자동으로 읽지 않습니다.

| Compose 변수 | .NET 설정 키 |
|---|---|
| `OBSERVABILITY_ENABLED` | `Observability:Enabled` |
| `GRAFANA_CLOUD_OTLP_ENDPOINT` | `Observability:Endpoint` |
| `GRAFANA_CLOUD_INSTANCE_ID` | `Observability:InstanceId` |
| `GRAFANA_CLOUD_INGEST_TOKEN` | `Observability:Credential` |
| `OBSERVABILITY_TRACE_SAMPLE_RATIO` | `Observability:TraceSampleRatio` |

## 수집 범위

- API: 처리량·지연시간 히스토그램·HTTP 상태·진행 요청 수, Kestrel 연결과 요청 제한 지표.
- .NET 프로세스: 런타임 CPU 시간·작업 메모리·GC·스레드풀 관련 지표. VM 전체나 MySQL 서버 프로세스의 자원 사용량과는 구분합니다.
- MySQL 클라이언트: 원래 MySqlConnector의 연결 풀 지표와 요청에 연결된 DB 구간 추적. 풀 이름·접속 문자열·SQL 원문은 전송하지 않습니다.
- 추적: 기본 10%를 수집하며 모든 요청을 사용하는 API 지표와 별개입니다. `/health`·`/live` 추적은 제외합니다. CPU·메일 발송 같은 작업 구간은 별도 계측 전까지 HTTP 전체 소요시간에만 포함됩니다.
- 로그: Warning 이상을 수집합니다. Cloud에는 범주·수준·이벤트 ID·예외 형식과 추적 ID만 남기고 메시지 본문은 `Application event`로 통일합니다. 원문 로그는 기존 로컬 로그에서 확인합니다.

Activity의 공개 API로 제거할 수 없는 이벤트·링크가 붙은 스팬은 외부 전송에서 제외합니다. 이 때문에 예외 이벤트를 포함한 일부 DB 오류 스팬이 누락될 수 있으며, HTTP 오류 지표와 정제된 오류 로그를 함께 확인해야 합니다. 요청 본문·헤더·쿼리 문자열·사용자 식별자·SQL·예외 메시지·스택은 내보내지 않습니다.

지표는 기본 30초마다 전송하고 HTTP 전송 제한은 5초입니다. 무료 플랜 사용량은 요청 수뿐 아니라 라벨 조합·로그량·보관 정책에 영향을 받습니다. 사용자 ID·이메일·JWT를 지표 라벨로 추가하지 않습니다. 현재 단계는 .NET 앱과 MySQL 클라이언트 계측이며, OS 전체·MySQL 서버·Redis 서버의 상세 자원은 별도 수집기 연결 범위입니다.

## 대시보드와 수신 확인

`deployment/grafana/zombie-survival-overview.json`을 **Dashboards → New → Import**로 가져오고 스택의 Prometheus 데이터 소스를 선택합니다. API 처리량, p95·p99, 5xx 비율, 진행 요청, .NET 작업 메모리와 CPU 사용 코어 수를 표시합니다.

1. 서버를 실행하고 로그인·Player·Gacha·Inventory API를 호출합니다.
2. 30~60초 후 Metrics에서 `http_server_request_duration_seconds_count`를 확인합니다. 예시의 `job`은 `zombie-survival/zombie-survival-server`처럼 네임스페이스를 포함할 수 있습니다. 실제 값은 Explore에서 확인합니다.
3. Traces에서 `{ resource.service.name = "zombie-survival-server" }`로 조회합니다. 샘플링 10%이므로 적은 요청에서는 추적이 없을 수 있습니다.
4. Logs에서 `{service_name="zombie-survival-server"}`로 조회합니다. Warning 이상 이벤트가 발생해야 로그가 생깁니다.

예시 PromQL — API별 초당 요청 수:

```promql
sum by (http_route) (
  rate(http_server_request_duration_seconds_count{job=~".*zombie-survival-server"}[5m])
)
```

API별 p99, 단위 초:

```promql
histogram_quantile(0.99,
  sum by (le, http_route) (
    rate(http_server_request_duration_seconds_bucket{job=~".*zombie-survival-server"}[5m])
  )
)
```

Cloud의 히스토그램 백분위는 구간에서 추정한 서버 측 수치입니다. `DummyClientResult.md`의 클라이언트 측 실제 표본 백분위와 측정 범위·계산 방식이 다릅니다. 서버와 더미 클라이언트를 서로 다른 프로세스에서 실행해야 서버 자원 사용량을 분리해 해석할 수 있습니다. 기존 DummyClient의 내장 테스트 호스트는 같은 프로세스에서 실행됩니다.

## 로컬 전송 검증

빌드 후 다음 명령을 실행하면 임시 loopback OTLP 수신기로 실제 서버의 지표·로그·추적 경로와 정제 결과를 확인합니다. Grafana 토큰이나 Cloud 계정은 사용하지 않습니다. 전용 MySQL 실행 파일과 준비된 WSL Redis가 필요하며 `DummyClient/README.md`의 준비 절차를 따릅니다. 기존 10,000개 결과 파일은 덮어쓰지 않습니다.

```powershell
dotnet build -c Release
python deployment/scripts/test-observability.py
```

Compose YAML·환경변수 매핑·대시보드 JSON은 PyYAML이 있는 환경에서 별도로 확인할 수 있습니다. 이 검사는 Docker Compose의 실제 환경변수 렌더링·컨테이너 실행을 대신하지 않습니다.

```powershell
wsl -d Ubuntu -- python3 deployment/scripts/test-observability.py --config-only
```

실제 Grafana Cloud 전송 여부는 위의 계정 연결과 배포 후 별도로 확인해야 합니다.

참고: [Grafana OTLP 전송](https://grafana.com/docs/grafana-cloud/send-data/otlp/send-data-otlp/), [MySqlConnector 추적](https://mysqlconnector.net/diagnostics/tracing/), [무료 플랜 한도](https://grafana.com/pricing/).

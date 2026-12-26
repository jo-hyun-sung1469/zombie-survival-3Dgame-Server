# 변경사항 요약

## 2026-12-26 - PR #33 기준선 테스트 SQL 입력 복구

- 목적은 기존 DB의 마이그레이션 기준선 검증에 필요한 초기 스키마를 테스트용 MySQL에 적용하는 것입니다.
- 변경 영역은 test-migration-baseline.sh의 MySQL 실행 함수입니다. docker exec에 표준 입력을 연결해 EF가 생성한 SQL을 전달합니다.
- 검증은 Bash 구문과 git diff 공백 검사입니다. 직전 Actions에서는 웨이브·보상 검증이 통과했고, 기준선 테스트는 이력 테이블이 없어 중단됐습니다.
- 남은 사용자 결정은 Redis 컨테이너 중지 시 주소 해석을 유지할 네트워크 구성입니다.

## 2026-12-25 - PR #33 통합 테스트의 시간과 장애 전환 준비 조건 보완

- 목적은 웨이브 순서와 Redis 장애 전환을 각각 필요한 준비 조건에서 검증하는 것입니다.
- 인증 스모크는 웨이브 2의 최소 경과 시간을 채운 뒤 순서 충돌을 검사합니다. Sentinel 스모크는 정족수와 replica 발견을 확인하고 복구 실패 시 실제 역할과 Sentinel 로그를 남깁니다.
- 검증 결과는 PowerShell과 Bash 구문 검사 통과입니다. 직전 GitHub Actions에서 EF 마이그레이션 검사와 Caddy 기동을 확인했고, 새 커밋에서 전체 통합 검증을 다시 실행합니다.
- 남은 사용자 결정은 없습니다.

## 2026-12-24 - PR #33 CI/CD 실패 수정

- 목적은 PR #33에서 실패한 EF expand-first 검사와 임시 Caddy 포트 바인딩을 복구하는 것입니다.
- CI는 같은 마이그레이션에서 먼저 생성한 기본 스키마 테이블의 생성형 UNIQUE 인덱스만 허용합니다. 기존 테이블과 다른 스키마의 인덱스, 축소형 작업은 계속 차단합니다.
- Development CD와 Main CI의 임시 배포에서 Caddy는 loopback의 동적 HTTP 포트를 사용합니다. 검사 단계가 실제 할당 포트에서 liveness와 readiness 경로를 확인합니다.
- 검증은 WSL의 전체 마이그레이션 검사와 회귀 테스트, Compose v2.40.3의 임시·기본 배포 포트 렌더링입니다. 실제 컨테이너 기동과 Sentinel 전환은 GitHub Actions에서 검증합니다.
- 남은 사용자 결정은 없습니다.

## 2026-12-24 - PR #33 코드 리뷰 지적 7건 수정

- 목적은 생존 세션 보상 PR(#33) 리뷰에서 확인된 보상 조작, Redis 장애 처리, 재시도·세션 복구 문제를 고치는 것입니다.
- 변경 영역은 다음과 같습니다.
  - `SessionProgressValidator`: 처치 수·웨이브의 시간당 상한을 검사하고, 최종 보고의 생존시간 하한을 풀어 같은 DTO 재시도를 허용합니다.
  - `RedisGameSessionProgressStore`: Redis 타임아웃을 503으로 변환하고, 같은 웨이브 재전송을 멱등 처리합니다.
  - `SurvivalRewardService`: 세션당 지급 상한을 두고, 저장 데이터가 없으면 초기 데이터를 먼저 지급합니다.
  - `SurvivalGameSessionService`: 동시 시작은 기존 세션을 반환하고 고아 Redis 키를 정리합니다. 진행 기록을 잃은 활성 세션은 교체하며, 포기 API(`POST /api/game-sessions/{id}/abandon`)를 추가했습니다.
  - 설정(`MaxKillsPerSecond`, `MinSecondsPerWave`), README, 단위 테스트도 함께 수정했습니다.
- 검증으로 `dotnet test`를 실행해 230개가 모두 통과했습니다. Redis Lua 멱등 분기, Redis 타임아웃 변환, MySQL 유니크 키 경쟁은 InMemory·대체 객체로 재현할 수 없어 실제 Redis·MySQL 스모크 테스트가 필요합니다.
- 사용자 결정에 따라 상한값을 초당 처치 30, 웨이브당 최소 10초, 세션당 100,000골드로 확정했습니다. 포기한 세션은 0골드로 확정해 보상에서 제외합니다.
- 남은 작업은 실제 Redis·MySQL 스모크 테스트이며, 사용자가 나중에 진행하기로 했습니다. PR 본문은 변경하지 않습니다.

## 2026-12-24 - 기능별 커밋 정리

- 목적은 각 변경을 기능과 운영 역할별로 검토할 수 있도록 이력을 나누는 것입니다.
- 변경 영역은 더미 클라이언트 기본 구성·환경·API·시나리오·결과, Grafana 수집 및 대시보드, Codex 스킬·에이전트·훅, Redis 알림과 Linux VM 배포입니다.
- 검증 결과는 로컬 커밋 47개의 제목과 파일 범위 확인, AI 커밋 16개의 본문에 이슈 #9 단독 표기 확인, Release 빌드 성공과 자동 테스트 222개 통과입니다. 기존 패키지 경고와 더미 클라이언트 프로젝트 파일의 줄 끝 공백 1건을 확인했습니다.
- Grafana 자격증명이 있는 로컬 실행 프로필, 별도 서버 주석·공백, 문자 인코딩이 깨진 WSL 부록은 작업 트리에 유지했습니다. 운영 배포나 Grafana Cloud 실수신 점검은 이번 커밋 정리 범위에 없었습니다.
- 남은 사용자 결정은 없습니다.

## 2026-12-03 - AI 하네스 정리 (실제 코드와 다른 내용 수정·제거)

- 목적: 하네스(AGENTS.md, .codex)가 실제 소스와 어긋나거나 중복된 부분을 정리했습니다. 파일은 가능한 한 유지하고 내용만 바로잡았습니다.
- 변경 영역: AGENTS.md(도메인 상태·구조·명령·csproj 경로·스킬/에이전트 목록), .codex/codex.md와 .codex/Codex/*(실제 엔드포인트·DbSet·net10.0 반영, AGENTS.md 중복 가드레일 제거), 스킬(aspnet-api-arch 재작성, jwt-auth-flow, efcore-mysql-persistence, player-save-flow, dotnet-server-verify, test-guide, security-checklist, code-review, performance-review, commit scope-guide, csharp-game-arch의 중복 문단 제거), 에이전트(git-manager, inform-finder), hooks(도메인 목록에 GameSession·Reward 추가, 프롬프트 키워드에 단어 경계 적용, 존재하지 않는 업서트 안내 수정). 루트의 layer-patterns.md와 scope-guide.md는 존재하지 않는 클래스와 범위를 다루는 전혀 다른 내용이라 삭제했습니다.
- 검증: 훅 5개 셀프 테스트 실행, 문서 내 경로·명령을 실제 파일과 대조. C# 코드는 변경하지 않아 빌드·테스트는 수행하지 않았습니다.
- 남은 사용자 결정: .codex/hooks.json은 Codex 전용이라 Claude Code에서는 실행되지 않습니다(.claude/settings.json 연결 여부). CHANGE_SUMMARY.md가 길어(약 60KB) 오래된 항목 보관 방식, project_changes.md의 이미 구현된 Redis 요구사항 정리 여부. 커밋·push는 수행하지 않았습니다.

## 2026-11-16 - Google Cloud VM 이전 준비

- 목적: AWS를 사용할 수 없다는 사용자 요청에 따라 Compute Engine Ubuntu VM에서 기존 Compose를 유지하는 방향으로 준비했습니다. 사용자는 아직 Google Cloud 가입 전입니다.
- 변경 영역: 가입·프로젝트·VM·SSH·환경 파일·데이터 이전·DNS·기존 CI 연결을 설명하는 Google Cloud 안내, 루트·배포·PC 실행기 문서의 진입점, Main CD의 Linux VM 명칭과 오류 안내. SSH 배포 로직과 기존 Compose는 유지합니다.
- 검증: Google Cloud와 Docker 공식 문서 확인, Main CD YAML 파싱 및 15개 셸 블록의 bash 구문 검사, 문서 로컬 링크 10개와 diff 공백 검사 통과. 문구·문서 변경으로 C# 빌드·단위 테스트는 반복하지 않았습니다. 실제 Google Cloud 배포는 계정·VM 생성 전이므로 미검증입니다.
- 남은 작업: 사용자 본인의 가입·결제 계정 설정, 프로젝트·VM 정보 확정, 기존 DB 보존 필요 및 원본/백업 확보 여부 확인, 실제 서버 설정·데이터 이전·새 이미지 배포. 클라우드 리소스 생성·과금·GitHub Secret 변경·AWS 접속·커밋·push는 수행하지 않았습니다. change_planning.md는 이번 요청에서 수정하지 않았습니다.

## 2026-10-14 - EC2 Redis 구성 및 앱 환경변수 적용

- 목적: 사용자가 요청한 EC2 Redis 구성과 앱 환경변수 설정을 적용했습니다.
- 확인: SSH 재접속 성공. 운영에는 앱·MySQL·Caddy만 있으며 Redis 서비스·스크립트·앱 환경변수·Redis 라이브러리가 없습니다. app.env의 Redis 비밀번호와 Discord URL은 형식이 정상입니다. 앱 내부 /health는 HTTP 200입니다.
- 준비: 기존 운영 Compose가 Redis 추가 전 저장소 버전과 동일함을 SHA256으로 확인했습니다. Compose·Redis/Sentinel 시작 스크립트를 검증해 EC2의 `.redis-configuration-stage-20261014-1791942498905`에 업로드했습니다. 기존 Compose와 앱 이미지 ID는 `.redis-configuration-backup-20261014-1791942498905`에 보관했습니다. 두 디렉터리는 운영 배포 루트 아래에 있습니다.
- 적용: 운영 Compose와 Redis/Sentinel 시작 스크립트를 배치하고 Primary·Replica·Sentinel 3개를 기동했습니다. 기존 앱 이미지로 컨테이너를 재생성해 Sentinel 주소·서비스명·Redis 및 Sentinel 비밀번호·Discord URL을 전달했습니다. app.env는 기존 값을 유지하고 파일 권한을 0600으로 설정했습니다. SSH의 간헐적 시간 초과는 대기 후 재시도로 복구됐습니다.
- 검증: 로컬 Compose 정적 검사 통과. 환경변수 일치, Redis 5개 서비스 health·인증 PING·무인증 거부·외부 포트 미공개, Sentinel 3개 quorum, Replica 연결 및 실제 임시 키 복제·TTL, 앱 컨테이너에서 Redis와 Sentinel 3개로 인증 접속 등 36개 검증이 모두 통과했습니다. 임시 키는 삭제했습니다. 앱 내부 /health와 공개 /live 모두 HTTP 200입니다. 비밀값은 출력하지 않았습니다. 이번 작업은 구성 적용으로 C# 빌드·단위 테스트·장애 전환 시험은 반복하지 않았습니다.
- 남은 작업: 구성과 환경변수 설정은 완료했습니다. 현재 앱 이미지는 Redis 라이브러리를 포함하지 않으므로 실제 게임 세션 Redis 연동과 자동 Discord 장애 알림에는 새 서버 이미지 배포가 추가로 필요합니다. 새 앱 코드·DB 마이그레이션·커밋·push는 이번 작업에서 수행하지 않았습니다.

## 2026-10-10 - Discord 장애 알림 및 비밀번호 설정 안내

- 목적: 사용자 요청에 따라 Redis 장애 알림을 Discord 웹훅으로 전송하고 OpenSSL 비밀번호 최초 설정 절차를 설명합니다.
- 변경 영역: RedisSessionMonitor의 Discord content·멘션 비활성화 payload, app.env.example 설명, 배포 가이드의 Discord 웹훅 생성 및 OpenSSL 설정 명령.
- 검증: Discord·OpenSSL 공식 문서 확인, Release 빌드 경고·오류 0개, diff 공백 검사 통과. 실제 Discord 전송은 수신 URL이 없어 수행하지 않았습니다. 서버 실행·단위 테스트는 이번 변경에서 수행하지 않았습니다.
- 남은 사용자 결정: 없음. 운영 app.env의 비밀번호·웹훅 입력과 변경된 이미지 배포가 필요합니다. 비밀값 변경·커밋·push·배포는 수행하지 않습니다.

## 2026-10-09 - Redis 변경사항 논리 단위 커밋

- 목적: 사용자 요청에 따라 Redis 세션 검증 구현을 현재 `feature/game-reward` 브랜치에서 논리 단위로 커밋합니다.
- 변경 영역: 진행 DTO·인터페이스, DB 인덱스·시간 정밀도, Redis 저장·검증, 상태 감시·알림·정리, API·보상과 단위 테스트, 배포·CI·통합 시험, 문서의 7개 단위입니다. 모든 커밋 본문에 `#30`을 반영합니다.
- 검증: 커밋 전 Release 빌드 경고·오류 0개, 전체 단위 테스트 200개 통과, diff 공백 검사 통과. 실제 Docker 통합·Sentinel 전환은 이전에 확인한 엔진 부재로 미검증 상태입니다.
- 남은 사용자 결정: 없음. 실제 비밀값이 있는 `app.env`는 커밋에서 제외하며 push·배포는 수행하지 않습니다.

## 2026-10-08 - Redis 세션 검증 및 최종 DTO 유지

- 목적: `project_changes.md`의 Redis 요구사항을 구현하면서 클라이언트의 기존 최종 `RewardRequest` 전송 구조를 유지했습니다. `change_planning.md`는 현재 계획만 남도록 덮어썼습니다.
- 변경 영역: GameSession 진행 DTO·컨트롤러·서비스·Redis Hash/Lua 저장소, Reward 검증·MySQL 확정 및 지급, Redis 옵션·DI·503 처리·readiness·webhook 모니터, 세션 정리 작업, EF 정리 인덱스 마이그레이션, Compose·배포·CI·운영 문서·HTTP 예제·테스트.
- 구현: 웨이브 +1, 완료 웨이브 일치, 처치 비감소, 서버 경과 시간 비교를 검증합니다. SQL 종료 결과를 먼저 고정한 뒤 골드와 지급 상태를 같은 저장으로 반영하며, Redis 장애·만료 뒤에도 확정 결과를 재사용합니다. 캐시는 종료 시각 +30초에 만료하고 SQL 결과는 3일 보관합니다. SQL 저장 전 잠정 종료 결과는 Redis에서 3일 동안 고정합니다. 유실·만료 세션은 DTO로 복원하지 않습니다.
- 운영: 공식 Redis 이미지 digest를 고정한 primary/replica 및 Sentinel 3개를 구성했습니다. 배포 스크립트의 `--no-deps` 흐름 앞에 Redis 준비를 추가했습니다. 20초 지속 장애 후 webhook을 보내며 반복은 5분 간격입니다. 실제 수신 URL과 Redis 자격증명은 환경변수로 설정해야 합니다. webhook 주소가 HTTP 로그에 노출되지 않도록 클라이언트 로깅을 비활성화했습니다.
- 검증: Release 빌드가 경고·오류 없이 통과했고, 전체 단위 테스트 200개가 모두 통과했습니다. EF 모델 일치·추가 인덱스 SQL, Compose 정적 검증, 변경된 모든 셸 스크립트 및 PowerShell 구문 검사와 diff 검사도 통과했습니다. 실제 Redis Lua/MySQL 동시 지급과 Sentinel 전환은 disposable CI 스모크 테스트로 연결했습니다. 기존 인증·DB baseline 스모크에도 격리 Redis를 추가했으며 baseline 시험은 별도의 빈 테스트 DB에 최초 마이그레이션 스키마를 생성하도록 보정했습니다.
- 제한: 로컬 Docker Linux 엔진 파이프가 없어 컨테이너 통합 시험·Sentinel 전환·운영 배포는 수행하지 못했습니다. 실제 처치 수 상한·생성 수·처치 속도는 Unity 규칙 확정 뒤 추가해야 하며 Redis만으로 플레이 진위를 보장하지 못합니다. 유실된 활성 세션은 자동 복구하지 않아 3일 만료 전 다시 시작할 수 없음을 문서화했습니다.
- 남은 사용자 결정: 없음. 운영의 `REDIS_PASSWORD`와 알림 수신용 `REDIS_ALERT_WEBHOOK_URL` 설정이 필요합니다. 커밋·push·운영 DB 적용은 수행하지 않았습니다.

## 2026-10-02 - 클라이언트 종료 DTO 기반 보상 지급 전환

- 목적: 클라이언트가 직접 종료 기록을 보내도록 보상 요청을 변경하고, 같은 세션의 중복 지급 방지를 유지했습니다.
- 변경 영역: `RewardRequest`, 보상 컨트롤러·서비스·인터페이스, 세션 시작 API·모델, 관련 테스트, 루트 및 세션 README, `.http` 예제, 구현 계획.
- 반영 내용: `POST /api/game-sessions`로 세션 ID를 발급하고 `POST /api/rewards/survival`에서 `sessionId`·`survivalTime`·`clearWave`·`killZombies`를 받습니다. 최초 제출 기록·종료·지급 상태·골드를 단일 저장으로 반영하고, 재전송이나 변경된 재전송은 기존 보상 결과를 반환합니다. 이미 확정된 종료 기록은 요청값으로 덮어쓰지 않습니다. 누락·잘못된 입력·계산 오버플로는 400, 골드 한도·동시성 충돌은 409입니다.
- 검증: 빌드 경고·오류 0개, 전체 테스트 82개 통과(이번 전환에서 28개 추가), EF 모델 일치 및 공백·문서 검사 통과. 이번 DTO 전환에 따른 새 스키마 변경은 없습니다.
- 검증 한계: Docker 엔진 미실행으로 실제 MySQL 트랜잭션·동시 지급 및 API 스모크 테스트는 수행하지 못했습니다. InMemory에서 오래된 상태를 가진 두 번째 지급 요청의 동시성 충돌을 검증했습니다.
- 남은 사용자 결정: 없음. 요청한 대로 클라이언트 통계의 진위와 새 세션을 이용한 허위 제출을 보장하지 못한다는 한계를 루트 README에 기록했습니다. 실시간 전투 서버와 재현 검증은 향후 작업입니다.

## 2026-10-01 - 생존 세션 보상 컨트롤러·서비스 및 1회 지급 구현

- 목적: 사용자가 선택한 서버 내부 연동 방식으로 보상 수령 API와 세션별 1회 지급을 연결했습니다. 실시간 전투 서버는 이번 범위에 포함하지 않았습니다.
- 변경 영역: `GameSession/`, `Reward/`, `Contracts/GameSession/`, `Contracts/Reward/`, `GameDbContext`, EF 마이그레이션·스냅샷, `Program.cs`, `.http`, 테스트, 구현 계획 및 내부 연동 문서.
- 반영 내용: JWT 소유권 검증, 서버 시작·종료 시각 기반 생존시간, 내부 게임 로직의 종료 기록, 종료 결과 재변경 거부, 미완료 세션 지급 거부, 지급 상태와 골드의 단일 저장, 동시성 버전 및 중복 수령 시 기존 결과 반환을 구현했습니다. 계정당 활성 세션 유일 인덱스 및 계정 FK를 추가했습니다. 골드 합산 상한에 도달하면 세션은 미수령 상태로 남습니다.
- 검증: 빌드 경고·오류 0개, 자동 테스트 54개 통과(계산기 포함 신규 47개), EF pending-model 검사 및 `git diff --check` 통과. MySQL 마이그레이션 SQL 생성·검토 완료. DB 적용은 수행하지 않았습니다.
- 검증 한계: EF InMemory에서 버전 충돌을 확인했으며 실제 MySQL 트랜잭션 롤백·동시 지급 경쟁은 미검증입니다. Docker 엔진 미실행으로 실제 서버 실행·API 스모크 테스트도 수행하지 못했습니다.
- 남은 사용자 결정: 없음. `IServerGameSessionRecorder`는 신뢰할 수 있는 서버 게임 로직 전용이며 클라이언트 통계를 직접 전달하면 안 됩니다. 실제 전투 판정 로직 연결 전에는 플레이어가 보상을 받을 수 없습니다.

## 2026-10-01 - 게임 종료 보상 계산기 구현

- 목적: 사용자가 선택한 계산기 우선 범위로 게임 종료 골드 계산을 지급·저장 기능과 분리했습니다.
- 변경 영역: `Reward/RewardConstants.cs`, `Reward/RewardCalculator.cs`, `Reward/RewardCalculatorTests.cs`, `change_planning.md`.
- 반영 내용: 초당 3골드·웨이브당 100골드·처치당 5골드와 2,000초 상한을 상수로 관리합니다. 음수·비유한 입력은 거부하고 `double` 중간 계산 및 `checked` 정수 변환으로 오버플로를 감지합니다. 소수점은 최종 합산 후 절삭합니다.
- 검증: `dotnet build --no-restore` 경고·오류 0개, `dotnet test --no-build --no-restore` 전체 26개 통과(신규 19개). API·DB 변경이 없어 서버 실행 및 스모크 테스트는 수행하지 않았습니다. 변경 파일 공백 검사 통과. 기존 `project_changes.md` 12행의 후행 공백은 보존했습니다.
- 남은 사용자 결정: 없음. 지급 API와 서버 플레이 기록 검증은 후속 작업입니다.

하네스, 워크플로, 또는 여러 파일에 걸친 구현 변경을 한눈에 확인하기 위한 기록입니다.

## 2026-09-28 - 회원가입 비밀번호 허용 문자 축소

- 목적: 사용자 요청에 따라 비밀번호 허용 문자에서 `-`, `=`, `+`를 제외했습니다.
- 변경 영역: `Contracts/Auth/AuthInputRules.cs`, `Auth/AuthInputValidationTests.cs`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 반영 내용: 회원가입 비밀번호 정규식과 오류 안내를 수정하고, 세 기호의 거절 및 나머지 허용 문자와 기존 로그인 호환성을 검증하는 테스트 데이터를 갱신했습니다. 허용 특수문자는 `!@#$%^*?/`입니다.
- 검증: `dotnet build --configuration Release --no-restore`가 경고·오류 없이 통과했고, Auth 테스트 90개가 모두 통과했습니다. `git diff --check`도 통과했습니다. 실제 서버 기동 및 HTTP 통합 검증은 수행하지 않았습니다.
- 남은 사용자 결정: 없음.
## 2026-09-26 - Codex 터미널 마우스 입력 및 PowerShell 훅 창 표시 보정

- 목적: Rider 터미널에서 마우스 이벤트가 문자로 입력되는 현상에 대한 우회 설정을 기본값으로 저장하고, 자동 훅 실행 시 표시되는 PowerShell 창을 숨기도록 변경했습니다.
- 변경 영역: 개인 `~/.codex/config.toml`의 `[tui] alternate_screen = "never"`, `.codex/hooks.json`의 Windows 명령 6개, 이 변경 요약. 개인 설정 원본은 별도 백업했습니다.
- 반영 내용: Windows 훅 실행에 `-NonInteractive -WindowStyle Hidden`을 추가했습니다. 훅 검사 내용, 입출력 연결, 이벤트와 타임아웃, 활성화 여부, 저장된 신뢰 해시는 변경하지 않았습니다.
- 원인 확인: 프로세스 관찰에서 Codex 앱 서버가 실행한 `pre_tool_guard.ps1`·`post_tool_audit.ps1`의 바깥쪽 PowerShell에 표시된 창이 확인됐습니다. 일반 명령 실행용 PowerShell에는 표시된 창이 잡히지 않았습니다.
- 검증: 개인 설정 재조회·Codex 설정 로딩, 훅 JSON의 Windows 옵션 외 동일성, 자체 검사 3개, Windows 명령의 안전 입력 허용·위험 입력 거부 JSON 및 정상 종료, 프롬프트 훅의 변경 전후 출력 동일성, `git diff --check`를 확인했습니다. `subagent_stop_audit`·`stop_quality_gate` 자체 검사 2개는 기존 Windows PowerShell 인코딩/파싱 오류로 실패했으며, 원래 실행 옵션에서도 동일하게 실패하고 해당 스크립트가 변경되지 않았음을 확인했습니다.
- 남은 사용자 결정 및 확인: 변경된 훅 정의는 Codex `/hooks`에서 재검토·신뢰 승인이 필요합니다. Codex 재시작 후 일반 실행에서 마우스 증상이 사라지는지와 창 표시 여부를 확인해야 합니다. 바깥쪽 PowerShell 창이 먼저 생성되는 Codex 실행기 특성상 시작 순간의 짧은 점멸까지 제거됐다고 단정할 수 없습니다.

## 2026-08-26 - 공개 서버 배포 후속 보강

- 목적: 개발 검증과 운영 배포를 분리한 상태에서 DuckDNS 공개 서버를 안전하게 갱신하고, 실패한 운영 배포를 이전 상태로 복구할 수 있도록 마무리했습니다.
- 변경 영역: Development/Main CI·CD, Caddy·Compose, DuckDNS updater, 배포 트랜잭션·Migration 검사, 상태 확인 API와 운영 문서.
- 반영 내용: 개발 CI/CD는 `develop`·`release` push와 PR에서 각각 코드 검증과 일회성 배포 검증을 수행합니다. Main CD는 최신 `main` CI 이미지 digest만 고유 staging으로 전송하며, `/live` 외부 검증 실패 시 앱·프록시·백업 설정을 롤백하고 `deployment/backups`는 보존합니다.
- 검증: .NET 10 Release 빌드와 자동 테스트 7개, EF pending-model 검사, Compose 렌더링, Bash 문법, expand-first Migration 정책과 `git diff --check`를 통과했습니다. Docker가 꺼진 Windows 환경에서 건너뛴 Linux 트랜잭션·DuckDNS·Caddy 기동 검증은 GitHub Actions에서 최종 확인해야 합니다.
- 남은 사용자 결정: 공유기 TCP 80/443 포트포워딩과 Ubuntu DuckDNS 토큰·GitHub production Secret을 설정한 뒤 모바일 네트워크에서 `/live`를 확인해야 합니다.

## 2026-08-02 - 운영·개발 CI/CD 독립 분리

- 목적: 운영 배포와 개발 배포 검증의 책임을 분리하고, 각 CI와 CD를 GitHub Actions에서 독립 실행 이력으로 확인할 수 있도록 구성했습니다.
- 변경 영역: `.github/workflows/Main-CI.yml`, `.github/workflows/Main-CD.yml`, `.github/workflows/Development-CI.yml`, `.github/workflows/Development-CD.yml`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 반영 내용: `main` 전용 CI 성공 push만 운영 이미지 게시와 Linux 호스트 배포로 연결했습니다. `develop`·`release` 전용 CI가 성공하면 개발 CD가 별도 러너에서 앱·MySQL 이미지를 빌드하고 임시 Docker Compose 환경을 기동해 `/health`를 확인한 뒤 컨테이너와 볼륨을 제거하며, GHCR 게시나 원격 서버 배포는 수행하지 않습니다.
- 검증: 워크플로 트리거·이름 연결·성공 조건·검증 완료 commit SHA checkout·운영 배포 제한을 정적으로 확인하고, `git diff --check`, .NET Release 빌드·테스트, Docker Compose 설정 렌더링과 임시 배포 헬스체크를 수행합니다.
- 남은 사용자 결정: `workflow_run` 기반 Main CD와 Development CD가 실행되도록 네 워크플로를 GitHub 기본 브랜치 `main`에 반영해야 합니다.

## 2026-08-01 - CI/CD 독립 워크플로 분리

- 목적: CI와 CD를 GitHub Actions 목록에서 각각 확인할 수 있도록 분리하면서, 성공한 CI 이후에만 자동 배포되도록 구성했습니다.
- 변경 영역: `.github/workflows/CI.yml`, `.github/workflows/CD.yml`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 반영 내용: CI의 재사용 CD 호출 작업을 제거하고, CD가 `main`, `release`, `develop`의 성공한 push CI 완료를 `workflow_run`으로 감지해 별도 실행되도록 했습니다. PR·수동 실행에서 발생한 CI 완료는 배포하지 않습니다.
- 검증: `git diff --check`와 정적 검색으로 트리거·이벤트·브랜치·commit SHA 전달 조건 및 이전 재사용 워크플로 참조 제거 여부를 확인합니다.
- 남은 사용자 결정: `workflow_run` 트리거가 동작하도록 변경된 CD 워크플로를 GitHub 기본 브랜치 `main`에 반영해야 합니다.

## 2026-07-31 - Tailscale OAuth 기반 SSH 배포 연결

- 목적: 공개 SSH 포트를 열지 않고 GitHub Actions 실행기가 Tailscale을 통해 개인 Linux 배포 호스트에 접근하도록 구성했습니다.
- 변경 영역: `.github/workflows/CD.yml`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 반영 내용: 배포 파일 전송 전에 Tailscale OAuth client로 `tag:ci` 임시 노드를 생성하고, `SSH_HOST` 연결 확인이 완료된 뒤 SCP와 SSH 배포를 실행하도록 했습니다.
- 검증: 워크플로 diff와 YAML 구조를 정적으로 확인합니다. 실제 연결 검증은 Tailscale OAuth client 및 GitHub Secrets 등록 후 첫 배포에서 수행해야 합니다.
- 남은 사용자 결정: Tailscale OAuth client를 `auth_keys` 쓰기 권한과 `tag:ci`로 생성하고, GitHub에 `TS_OAUTH_CLIENT_ID`, `TS_OAUTH_SECRET`을 등록해야 합니다.
## 2026-09-08 - 요구사항 문서 기반 구현 계획 스킬 추가

- 목적: 사용자가 확인을 요청했을 때 `project_changes.md`의 실제 요구사항을 읽고, 확인한 내용에 근거해 `change_planning.md`에 구현 계획을 기록하도록 작업 흐름을 명시했습니다.
- 변경 영역: `.codex/skills/project-change-plan/SKILL.md`, 아키텍처 스킬 2종, `AGENTS.md`, `.codex/codex.md`, 변경 요약.
- 반영 내용: 확인 요청 시에만 문서를 읽도록 하고, 요구사항이 없거나 비어 있으면 개발자에게 작성을 안내하도록 했습니다. 현재 작업에서 실제 요구사항을 확인하기 전에는 계획 파일의 생성·수정·초안 기록을 금지하고, 기존 계획이나 일반 개발 요청만으로 흐름을 시작하지 않도록 연결 지침도 통일했습니다. 확인 후 계획을 작성하되 구현은 요청받은 경우에 진행합니다. 문서 별칭, 작업별 예외, 커밋 이슈 번호 규칙을 유지했으며 이번 작업의 `change_planning.md` 기록은 생략했습니다. 후속 커밋 시 본문 이슈 번호는 `#1`을 사용합니다.
- 검증: 스킬 3종의 frontmatter·미완성 항목·공백 정적 검사, 연결 링크 5건, `git diff --check`, 요구사항·계획 파일 미변경 확인을 통과했습니다. `quick_validate.py`는 Python의 `yaml` 모듈이 없어 실행하지 못했습니다. C#과 실행 설정의 변경이 없어 .NET 빌드·테스트는 생략했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-27 - 기능 단위 커밋 세분화 규칙 강화

- 목적: 기능 개발 변경사항을 한 번에 묶지 않고 DTO, 모델/엔티티, 영속성, 설정, 서비스 로직, 컨트롤러, 검증/문서 단위로 세분화해 커밋하도록 커밋 스킬과 git 전담 에이전트 지침을 강화했습니다.
- 변경 영역: `.codex/skills/commit/SKILL.md`, `.codex/agents/git-manager.toml`, `.codex/agents/_catalog/workflow/git-manager.md`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: `rg`로 세분화 기준 반영을 확인했고, 훅 종료 품질 게이트를 실행했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-26 - 훅 실행 wrapper 추가

- 목적: `.codex/hooks.json`의 인라인 PowerShell 변수 확장 및 실행 cwd 의존 문제로 훅이 실행 전에 실패하던 문제를 방지하기 위해 공통 실행 wrapper와 절대 경로 호출을 추가했습니다.
- 변경 영역: `.codex/hooks.json`, `.codex/hooks/run_hook.ps1`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: wrapper 경유 훅 실행, repo 밖 cwd 실행, 빈 payload no-op 처리, `hooks.json` 파싱, 기존 훅 self-test를 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-26 - PR #19 훅 리뷰 코멘트 반영

- 목적: PR #19에 올라온 훅 리뷰 코멘트를 반영해 경로 파싱, 날짜 파싱, 변경 요약 검증, 비밀번호 감지, 프롬프트 추출 로직을 보강했습니다.
- 변경 영역: `.codex/hooks/ZombieHookCommon.ps1`, `.codex/hooks/pre_tool_guard.ps1`, `.codex/hooks/stop_quality_gate.ps1`, `.codex/hooks/user_prompt_context.ps1`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: PowerShell 훅 self-test, JSON/TOML 파싱, 종료 품질 게이트를 실행했습니다.
- 남은 사용자 결정: GitHub 리뷰 스레드에 답변하거나 해결 표시할지는 사용자가 선택하면 됩니다.

## 2026-06-25 - 서브 에이전트 폴더 정리와 성능/범위 가드 추가

- 목적: 루트에 흩어진 서브 에이전트 초안을 공식 `.codex/agents` 구조로 정리하고, 성능 리뷰 스킬과 과도한 단독 판단/광범위 코드 변경 제한 훅을 추가했습니다.
- 변경 영역: `.codex/agents`, `.codex/skills/performance-review`, `.codex/skills/code-review/SKILL.md`, `.codex/skills/security-checklist/SKILL.md`, `.codex/hooks`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: 에이전트 TOML 파싱, 스킬 frontmatter 대체 검증, PowerShell 훅 self-test, stale 참조 검색을 실행했습니다. `quick_validate.py`는 로컬 Python의 `yaml` 모듈 누락으로 실행되지 않았습니다.
- 남은 사용자 결정: Codex에서 `/hooks`로 신규/변경 훅을 검토하고 신뢰 처리할지 결정하면 됩니다.

## 2026-06-25 - 좀비 서버 Codex 훅 추가

- 목적: 다른 프로젝트 훅을 직접 복사하지 않고, 현재 좀비 서바이벌 서버의 스킬과 규칙에 맞춘 Codex 훅을 추가했습니다.
- 변경 영역: `.codex/hooks.json`, `.codex/hooks`, `.gitignore`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: PowerShell 훅 스크립트 self-test, stdin payload 테스트, `hooks.json` 파싱, 종료 품질 게이트 실행을 확인했습니다.
- 남은 사용자 결정: Codex에서 `/hooks`로 새 프로젝트 훅을 검토하고 신뢰 처리할지 결정하면 됩니다.

## 2026-06-04 - 하네스 결정 가드레일

- 목적: 사용자 결정 지점에 가드레일을 추가하고 중요한 선택을 쉽게 검토할 수 있게 정리했습니다.
- 변경 영역: `AGENTS.md`, `.codex/codex.md`, `.codex/skills`, `.agents/skills`.
- 검증: `git diff --no-index`로 `.codex`와 `.agents` 스킬 내용 일치 여부를 확인했고, `rg`로 가드레일 문구 반영을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-04 - 하네스 문자 깨짐 정리

- 목적: 하네스 문서의 깨진 트리 문자와 상태 표기를 읽기 쉬운 ASCII/한글 표기로 정리했습니다.
- 변경 영역: `AGENTS.md`, `.codex/codex.md`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: `rg`로 깨진 문자열 패턴 잔여 여부를 확인했고, `??` 검색 결과는 정상 C# null-coalescing 예시만 남은 것을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-06 - 하네스 minor 용어 정리

- 목적: 하네스 결정 가드레일의 중요도가 낮은 항목 표현을 더 간결한 `minor`로 통일했습니다.
- 변경 영역: `AGENTS.md`, `.codex/codex.md`, `.codex/skills`, `.agents/skills`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 검증: `rg`로 이전 표현이 남아 있지 않고 `minor decisions`, `minor findings`가 반영된 것을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-08 - 회원가입 이메일 인증 전환

- 목적: 로그인 인증이 아니라 회원가입 전 이메일 인증을 완료해야 계정이 생성되도록 인증 흐름을 수정했습니다.
- 변경 영역: `Auth`, `Contracts/Auth`, `Data/GameDbContext.cs`, `Options`, `Program.cs`, `zombie_servival-3Dgame_Server.http`.
- 검증: `rg`로 로그인 이메일 인증 관련 이전 참조가 남지 않은 것을 확인했고, `dotnet build`가 통과했습니다.
- 남은 사용자 결정: 실제 SMTP 설정값과 기존 DB 스키마 반영 방식 결정이 필요합니다.

## 2026-06-11 - PR 이메일 인증 리뷰 코멘트 반영

- 목적: PR #16의 이메일 인증 리뷰 코멘트 중 로깅, null 방어, SMTP 전송 구현 개선 사항을 반영했습니다.
- 변경 영역: `Auth/DbAuthService.cs`, `Auth/SmtpEmailSender.cs`, `zombie_survival-3Dgame_Server.csproj`.
- 검증: `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: GitHub 리뷰 스레드 해결 표시 및 코멘트 답변 여부는 사용자가 선택해야 합니다.

## 2026-06-18 - 플레이어 스텟 강화 구현

- 목적: 플레이어가 골드를 사용해 전투 스텟을 선택 강화하고, 최종 스텟 조회에 강화 보너스를 반영하도록 구현했습니다.
- 변경 영역: `Player`, `Contracts/Player`, `Inventory/Models`, `Data/GameDbContext.cs`, `Options`, `Program.cs`, `zombie_servival-3Dgame_Server.http`.
- 검증: `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 기존 MySQL DB에 새 `PlayerStatUpgradeStates` 테이블을 반영하는 운영 방식 결정이 필요합니다.

## 2026-06-20 - 스텟 강화   레벨 명확화

- 목적: 플레이어 레벨과 혼동되지 않도록 스텟별 강화 레벨을 `UpgradeLevel`로 명확히 하고, 기본 1레벨에서 시작하도록 정리했습니다.
- 변경 영역: `Player`, `Contracts/Player`, `Data/GameDbContext.cs`.
- 검증: `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 기존 DB에 `Level` 컬럼이 이미 만들어졌다면 `UpgradeLevel` 컬럼으로 수동 반영하거나 개발 DB를 재생성해야 합니다.

## 2026-06-23 - 스텟 강화 저장 조회 도메인 분리

- 목적: `Inventory` 저장소가 스텟 강화 상태를 Include하지 않도록 하고, 스텟 강화 상태 조회는 `Player` 도메인의 서비스에서 직접 처리하도록 분리했습니다.
- 변경 영역: `Inventory/PlayerSaveDataStore.cs`, `Player/PlayerStatUpgradeService.cs`.
- 검증: `dotnet build --no-restore`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-24 - 하네스 코드 변경 및 커밋 규칙 강화

- 목적: 갑작스럽거나 계획되지 않은 코드 변경은 AI가 과도하게 판단하지 않고 개발자에게 세 가지 선택지를 제시한 뒤 선택을 기다리도록 하고, 커밋 시 변경사항을 논리 단위로 세분화하도록 하네스 규칙을 강화했습니다.
- 변경 영역: `AGENTS.md`, `.codex/codex.md`, `.codex/skills/commit/SKILL.md`.
- 검증: `rg`로 신규 가드레일과 커밋 분리 문구 반영을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-24 - 중복 `.agents` 스킬 경로 제거

- 목적: `.codex/skills`를 기준 스킬 경로로 유지하고, 중복 관리되던 `.agents/skills`를 제거해 스킬 수정 지점을 단일화했습니다.
- 변경 영역: `.agents/skills`.
- 검증: `rg`로 `.agents` 참조가 남아 있지 않은 것을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-06-25 - 로그인 시 플레이어 기본 데이터 보정

- 목적: 테스트 중 계정을 삭제하고 다시 만들지 않아도 로그인 성공 시 누락된 플레이어 저장 데이터와 기본 무기/스텟 값을 자동 보정하도록 했습니다.
- 변경 영역: `Auth/AuthController.cs`, `Inventory`, `Options`, `Program.cs`, `.gitignore`, `player-defaults.example.json`.
- 검증: `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 로컬 `player-defaults.local.json`의 실제 기본 골드, 기본 소유 무기, 기본 스텟 강화 레벨 값은 개발자가 원하는 테스트 값으로 조정하면 됩니다.

## 2026-06-25 - 헤드샷 데미지 배수 스텟 전환

- 목적: 플레이어 치명타 확률 스텟과 무기 치명타 배율 용어를 헤드샷 데미지 배수로 통일했습니다.
- 변경 영역: `Player`, `Firearm`, `Inventory`, `Gacha`, `WeaponUpgrade`, `Contracts`, `Data/GameDbContext.cs`, `appsettings.json`, `player-defaults.example.json`.
- 검증: `rg`로 이전 `CriticalMultiplier` 참조가 제거되고 `CriticalChance`는 legacy 보정 상수만 남은 것을 확인했으며, `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 기존 MySQL DB를 유지하려면 `FirearmDefinitions`와 `PlayerWeaponStates`의 `CriticalMultiplier` 컬럼을 `HeadshotDamageMultiplier`로 수동 변경하거나 개발 DB를 재생성해야 합니다.

## 2026-06-25 - PR #18 리뷰 코멘트 반영

- 목적: PR #18에 올라온 미해결 리뷰 코멘트 9건을 반영해 스텟 강화와 기본 데이터 보정 로직의 런타임 예외 및 데이터 유실 가능성을 줄였습니다.
- 변경 영역: `Player/PlayerStatsCalculator.cs`, `Player/PlayerController.cs`, `Player/PlayerStatUpgradeService.cs`, `Inventory/PlayerDefaultDataRepairService.cs`.
- 반영 내용:
  - 스텟 강화 비용 계산에서 `Math.Pow` 결과가 `NaN`, `Infinity`, `int.MaxValue` 이상이면 `int.MaxValue`로 제한해 오버플로우로 인한 음수 비용 가능성을 차단했습니다.
  - 스텟 조회 계산에서 중복 `StatName`이 있어도 `ToDictionary` 예외가 발생하지 않도록 루프 기반 딕셔너리 구성으로 바꾸고, 중복 중 더 높은 강화 레벨을 사용하도록 했습니다.
  - `CriticalChance`에서 `HeadshotDamageMultiplier`로 레거시 스텟명을 보정할 때 양쪽 행이 모두 있으면 기존 레거시 강화 레벨을 삭제하지 않고 더 높은 레벨을 보존하도록 했습니다.
  - 레거시 보정 및 스텟 강화 조회에서 `SingleOrDefault`를 `FirstOrDefault`로 바꿔 중복 데이터가 있어도 API가 크래시되지 않도록 했습니다.
  - 스텟 강화 API 요청 본문에 `[FromBody]`를 명시하고, 요청 본문 또는 `StatName`이 비어 있으면 `400 Bad Request`를 반환하도록 했습니다.
  - `PlayerDefaultData` 설정의 `WeaponStates` 또는 `StatUpgradeLevels`가 누락/null이어도 기본 데이터 보정 중 `NullReferenceException`이 발생하지 않도록 방어했습니다.
- 검증: `dotnet build`가 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: GitHub 리뷰 스레드에 답변/해결 표시를 할지, 그리고 이 수정사항을 별도 커밋 후 push할지는 사용자가 선택해야 합니다.

## 2026-07-18 - Docker Compose 기반 EC2 배포 및 MySQL S3 백업

- 목적: 외부 DB 없이 단일 EC2에서 앱, MySQL 8.4.10, S3 백업 서비스를 운영하고 앱 실패 시 데이터 볼륨을 유지한 채 직전 이미지로 복구하도록 배포 체계를 구성했습니다.
- 변경 영역: `Program.cs`, 프로젝트 패키지와 .NET 10 타깃, `Data/Migrations`, `Dockerfile`, `compose.yaml`, `deployment`, GitHub CI/CD, 환경 변수 예시와 배포 문서.
- 검증:
  - .NET 10 Release restore/build/test가 경고와 오류 없이 통과했습니다.
  - EF 모델과 최초 Migration 사이에 미반영 변경이 없음을 확인했습니다.
  - 앱과 백업 이미지를 linux/amd64로 빌드했고 앱이 UID 1654로 실행되며 Docker 헬스체크를 포함하는지 확인했습니다.
  - 빈 MySQL에서 Migration 1건과 총기 시드 5건이 생성되고 앱 재시작 시 중복되지 않음을 확인했습니다.
  - MySQL 컨테이너 재생성 후 검증용 사용자와 플레이어 저장 데이터가 유지됨을 확인했습니다.
  - `/health`가 정상 DB에서 200, DB 중지 시 503, 복구 후 200을 반환함을 확인했습니다.
  - 백업 이미지의 AWS CLI 2.27.49와 mysqldump 8.4.10 실행을 확인했고 앱 이미지 레이어에 JWT, DB, SMTP 비밀 설정 흔적이 없음을 확인했습니다.
- 남은 사용자 결정: S3 버킷 기본 암호화·30일 Lifecycle, EC2 IAM Role, GitHub Environment Secret을 실제 인프라에 설정해야 합니다. 기존 `EnsureCreated()` 운영 DB가 있다면 최초 배포 전 baseline 또는 빈 DB 이전 절차를 별도로 승인해야 합니다.

## 2026-07-22 - 로컬 우선 및 일반 Linux SSH 배포 전환

- 목적: 유료 AWS 리소스 없이 Windows Docker Desktop에서 먼저 운영 검증하고, 이후 개인 Linux 서버가 준비되면 동일 구성을 GitHub Actions SSH로 배포하도록 전환했습니다.
- 변경 영역: `app.env.example`, `compose.yaml`, `.github/workflows/CD.yml`, `deployment/scripts`, 배포 문서.
- 반영 내용:
  - 실제 비밀값이 들어 있던 예제 파일을 Git에서 제외되는 `app.env`로 격리하고 예제는 빈 템플릿으로 재생성했습니다.
  - 노출됐던 MySQL 앱/root 비밀번호와 JWT 키를 새 랜덤 값으로 교체하는 로컬 준비 스크립트를 추가했습니다.
  - SSH 배포 대상을 EC2 전용 Secret에서 일반 Linux용 `SSH_HOST`, `SSH_USER`, `SSH_KEY`로 변경했습니다.
  - `SSH_DEPLOY_ENABLED=true`일 때만 원격 배포하며, 그 전에는 GHCR 이미지 발행만 수행합니다.
  - S3 백업은 `BACKUP_ENABLED=true`일 때만 실행하도록 선택 기능으로 변경했습니다.
- 검증: 로컬 환경 파일의 비밀값 설정 여부만 확인하고 값 자체는 출력하지 않았으며, Compose와 CD 정적 검증을 수행했습니다.
- 남은 사용자 결정: 노출된 기존 Gmail 앱 비밀번호를 Google 계정에서 폐기하고 새 앱 비밀번호를 `app.env`에 입력해야 합니다. 개인 Linux 서버 준비 후 SSH Secret과 `SSH_DEPLOY_ENABLED` 설정이 필요합니다.

## 2026-07-22 - 커밋 이슈 번호 본문 표기 규칙 추가

- 목적: 이슈 번호가 커밋 제목에 섞이지 않도록 하고, 연관 이슈는 커밋 본문의 `Refs: #번호` 형식으로 일관되게 기록하도록 규칙을 명시했습니다.
- 변경 영역: `.codex/skills/commit/SKILL.md`.
- 검증: 커밋 제목과 본문 규칙, 커밋 명령 예시가 스킬에 반영되었는지 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-07-26 - Codex 훅 차단·경고·병렬 실행 안정화

- 목적: 위험 명령과 시크릿을 이벤트별 공식 deny 스키마로 차단하고, 경고를 Codex가 소비하는 JSON으로 전달하며, 병렬 `PostToolUse` 로그 기록 충돌이 훅 실패로 이어지지 않도록 했습니다.
- 변경 영역: `.codex/hooks/ZombieHookCommon.ps1`, `pre_tool_guard.ps1`, `post_tool_audit.ps1`, `subagent_stop_audit.ps1`, `stop_quality_gate.ps1`.
- 반영 내용:
  - `PreToolUse`는 `permissionDecision=deny`, `PermissionRequest`는 `decision.behavior=deny`를 반환하도록 이벤트별 출력을 분리했습니다.
  - 상대경로 재귀 삭제, 경로 checkout, PowerShell 축약 재귀 옵션과 추가 시크릿 필드 탐지를 보강했습니다.
  - `PostToolUse` 경고는 `systemMessage`와 `additionalContext`, `SubagentStop`·`Stop` 경고는 `systemMessage`로 한 번만 출력하도록 정리했습니다.
  - 활동 로그 쓰기에 재시도를 적용하고, 로깅·감사 예외가 훅 종료 코드 1로 전파되지 않도록 격리했습니다.
- 검증: 전체 PowerShell 구문 검사와 훅 자체 테스트를 통과했고, `PermissionRequest`, `PostToolUse`, `SubagentStop`, `Stop` 실제 형태 payload에서 종료 코드 0과 유효한 JSON 출력을 확인했습니다. 병렬 16개 `PostToolUse` 실행은 모두 성공했고, 장기 파일 잠금 상황에서도 종료 코드 0과 `systemMessage`·`additionalContext`가 반환됐습니다.
- 남은 사용자 결정: 없음.

## 2026-07-26 - 배포 PR Migration·TLS·CI/CD 안전장치 보강

- 목적: 기존 `EnsureCreated()` DB의 Migration 충돌로 인한 배포 중단, 평문 HTTP 직접 노출, CI 실패 커밋 배포와 가변 GitHub Action 태그 사용을 방지했습니다.
- 변경 영역: `.github/workflows/CI.yml`, `.github/workflows/CD.yml`, `compose.yaml`, `app.env.example`, `deployment/README.md`, `deployment/migrations`, `deployment/scripts`.
- 반영 내용:
  - 기존 테이블은 있지만 최초 Migration 이력이 없는 DB를 앱 교체 전에 감지해 배포를 중단하도록 했습니다.
  - 기존 DB의 테이블·컬럼·인덱스·외래키를 검증하고 전체 dump를 만든 뒤 최초 Migration baseline을 등록하는 명시적 명령을 추가했습니다.
  - 앱 포트를 호스트 loopback에만 바인딩하고 운영 환경 기본값을 `Production`으로 변경했으며, 외부 공개 시 TLS 역방향 프록시를 필수로 문서화했습니다.
  - CI를 통과한 `main`·`develop` push만 CD 재사용 워크플로를 호출하도록 연결했습니다.
  - CI/CD에서 사용하는 외부 GitHub Actions를 검증된 release commit SHA로 고정했습니다.
- 검증: .NET 10 Release 빌드가 경고·오류 없이 통과했고, Docker Compose 렌더링, 전체 Bash 구문 검사, 외부 Action 전체 40자리 SHA 고정 여부와 CD 직접 push 트리거 제거를 확인했습니다. 임시 MySQL 기반 Migration 차단·불일치 거부·baseline 성공 통합 테스트는 CI에 추가했으며 로컬 Docker 데몬이 실행 중이지 않아 현재 PC에서는 실행하지 못했습니다.
- 남은 사용자 결정: 기존 DB가 있다면 외부 백업 확보 후 baseline 명령을 실제 운영 환경에서 실행해야 합니다. 외부 API 공개 전 TLS 역방향 프록시와 인증서를 준비해야 합니다.

## 2026-07-28 - Stop 훅 세션 활동 요약 제거

- 목적: 정상 응답마다 표시되던 최근 도구 이벤트 수와 `dotnet build` 실행 횟수 안내를 제거해 불필요한 종료 메시지를 없앴습니다.
- 변경 영역: `.codex/hooks/stop_quality_gate.ps1`.
- 반영 내용: `Stop` 훅의 세션 활동 집계와 성공 요약 출력을 제거하고, 실제 정적 분석 경고·품질 차단·빌드 상태 안내만 유지했습니다.
- 검증: PowerShell 구문 검사와 `stop_quality_gate.ps1 -SelfTest`로 정상 동작을 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-07-28 - release 브랜치 CI/CD 통합

- 목적: `develop`의 배포 검증 구조를 유지하면서 `release` 대상 PR과 푸시에서도 CI를 실행하고, 검증을 통과한 `release` 푸시를 개발환경에 배포할 수 있도록 했습니다.
- 변경 영역: `.github/workflows/CI.yml`, `.github/workflows/CD.yml`.
- 반영 내용:
  - `release` 대상 PR과 `release` 푸시에 빌드, 테스트, Docker Compose, 배포 스크립트, Migration baseline 및 컨테이너 빌드 검증이 실행되도록 했습니다.
  - PR에서는 검증만 수행하고, 푸시에서만 재사용 CD 워크플로를 호출하는 기존 안전장치를 유지했습니다.
  - `release` 푸시 이미지는 commit SHA 태그와 `release` 채널 태그로 게시하도록 분리했습니다.
  - 원격 배포는 `SSH_DEPLOY_ENABLED=true`와 `DEVELOP_DEPLOY_ENABLED=true`일 때 개발환경으로만 실행하도록 제한했습니다.
- 검증: 워크플로 충돌 표시가 없고 `git diff --check`가 통과하는지 확인했으며, release 트리거·검증 단계·push 전용 CD 호출·release 이미지 태그·개발환경 배포 게이트를 정적 점검했습니다. .NET 10 Release 빌드는 경고와 오류 없이 통과했습니다.
- 남은 사용자 결정: 없음.

## 2026-07-28 - 커밋 본문 이슈 번호 형식 간소화

- 목적: 커밋 본문에서 `Refs:`와 `Closes:` 같은 접두사를 제거하고 이슈 번호만 기록하도록 규칙을 단순화했습니다.
- 변경 영역: `.codex/skills/commit/SKILL.md`.
- 반영 내용: 관련 이슈가 있으면 제목 다음 빈 줄에 `#번호`만 작성하고, 여러 번호는 한 줄에 하나씩 작성하도록 명시했습니다.
- 검증: 스킬 내 접두사 규칙이 제거되고 커밋 명령 예시와 동일한 `#번호` 형식으로 통일됐는지 확인했습니다.
- 남은 사용자 결정: 없음.

## 2026-07-30 - release 대비 develop 코드리뷰 지적사항 해소

- 목적: PR #24 전체 코드리뷰에서 확인한 서버 권한, 동시성, 인증 남용, 운영 설정, 배포 경쟁, 테스트 및 저장소 위생 문제를 해소했습니다.
- 변경 영역: Inventory/Auth/Gacha/Player/WeaponUpgrade, EF Migration, `Program.cs`, 테스트 프로젝트, CI/CD 및 배포 스크립트, Codex 훅·스킬·문서.
- 반영 내용:
  - 클라이언트가 골드와 무기 소유권을 덮어쓰던 저장 API를 제거하고 서버 소유 변경 경로만 유지했습니다.
  - 플레이어 및 이메일 인증 상태에 동시성 버전을 추가하고 충돌·중복 쓰기를 409로 변환했습니다.
  - 인증 및 재화 변경 요청 제한, 설정 시작 검증, SMTP 암호화와 외부 MySQL `VerifyFull` 정책을 추가했습니다.
  - 개발/운영 배포를 환경별로 직렬화하고 백업 컨테이너를 설정 상태에 맞춰 재생성하거나 제거합니다.
  - xUnit/NSubstitute 기반 테스트 프로젝트를 추가하고 IDE 캐시와 로컬 설정 파일을 Git 추적에서 제거했습니다.
- 검증: .NET 10 Release 빌드, 7개 자동 테스트, EF pending-model 검사, NuGet 취약점 검사, Compose/훅/정적 검사를 수행했습니다.
- 남은 사용자 결정: 없음.

## 2026-07-31 - 내부 MySQL 8.4 인증 호환성 보완

- 목적: TLS가 비활성화된 격리 Compose 네트워크에서 MySQL 8.4 `caching_sha2_password` 인증이 실패하는 문제를 해결했습니다.
- 변경 영역: `Program.cs`, `deployment/README.md`.
- 반영 내용: 호스트가 Compose 내부 서비스명 `mysql`이고 `SslMode=Disabled`인 경우에만 RSA 공개키 조회를 허용하고, 외부 DB 또는 TLS 연결에서는 허용하지 않도록 제한했습니다.
- 검증: .NET 포맷 검사, 경고·오류 없는 빌드, 자동 테스트 7개, Docker 앱 이미지 빌드 및 Migration baseline 통합 테스트가 모두 통과했습니다.
- 남은 사용자 결정: 없음.

## 2026-08-10 - 개발 CD PR 검증 및 운영 이미지 승격 보강

- 목적: 개발 CD가 `develop`·`release` 대상 push와 PR에서 안전하게 일회성 배포를 검증하고, 운영 CD가 CI에서 검사한 컨테이너 이미지를 재빌드 없이 그대로 게시하도록 개선했습니다.
- 변경 영역: `.github/workflows/Development-CD.yml`, `.github/workflows/Main-CI.yml`, `.github/workflows/Main-CD.yml`, `deployment/README.md`.
- 반영 내용:
  - 개발 CD를 권한 있는 `workflow_run`에서 PR 코드를 실행하던 구조 대신 읽기 전용 `push`·`pull_request` 직접 트리거로 변경했습니다.
  - Main CI의 성공한 `main` push 이미지를 Actions 아티팩트로 전달하고 Main CD가 동일 이미지를 SHA·`latest` 태그로 GHCR에 게시하도록 했습니다.
  - 개발 검증과 실제 운영 배포의 역할, 필요한 production Secret과 배포 활성화 조건을 현재 워크플로에 맞춰 문서화했습니다.
- 검증: Docker Compose 렌더링, 외부 Action 40자리 SHA 고정 검사와 `git diff --check`가 통과했고, .NET 10 Release 빌드는 경고·오류 없이 완료됐으며 자동 테스트 7개가 모두 통과했습니다. 로컬 Docker 데몬 권한이 없어 이미지 아티팩트의 실제 save/load는 GitHub Actions에서 최종 확인해야 합니다.
- 남은 사용자 결정: 없음.

## 2026-08-12 - DuckDNS HTTPS 공개 접속 구성

- 목적: 개인 Ubuntu 서버의 게임 API를 DuckDNS 도메인과 HTTPS로 다른 컴퓨터 및 게임 클라이언트에서 안전하게 사용할 수 있도록 구성했습니다.
- 변경 영역: `compose.yaml`, `app.env.example`, `deployment/caddy/Caddyfile`, `deployment/scripts/deploy.sh`, GitHub CI/CD 워크플로, `deployment/README.md`.
- 반영 내용: Caddy 역방향 프록시와 인증서 영구 볼륨, 자동 배포·상태 확인을 추가하고 개발 CD에서 HTTP 프록시까지 일회성 검증하도록 했습니다. `zombie-survival-3d-game.duckdns.org`의 IP 갱신, Ubuntu 방화벽, 공유기 포트포워딩 및 외부 검증 절차도 문서화했습니다.
- 검증: Docker Compose 렌더링, 공식 Caddy 이미지의 Caddyfile 검증, Ubuntu 기준 Bash 구문, 외부 Action SHA 고정 및 `git diff --check`가 통과했습니다. .NET 10 Release 빌드는 경고·오류 없이 완료됐고 자동 테스트 7개가 모두 통과했습니다. 실제 인증서 발급과 외부 HTTPS 접속은 포트포워딩 후 확인해야 합니다.
- 남은 사용자 결정: 공유기 TCP 80/443 포트포워딩과 DuckDNS 토큰 등록은 개인 네트워크에서 직접 설정해야 합니다.

## 2026-09-18 - 회원가입 문자 검증 및 중복·동시성 처리 개선

- 변경 영역: Auth 서비스·컨트롤러·결과 타입, Contracts/Auth DTO·공통 입력 규칙, 중복 DB 오류 판별, 요청 제한, 인증 테스트, HTTP 예제, MySQL 스모크 스크립트, `Project_Change_Plan.md`.
- 반영 내용:
  - 익명 `GET /api/auth/register/username-availability`를 추가하고 IP별 분당 30회 제한 및 캐시 방지를 적용했습니다.
  - 닉네임은 3~30자의 영문 소문자·숫자·완성형 한글·단독 자모를 허용합니다. 비밀번호는 6~100자의 영문 대소문자·숫자·`!@#$%^*-=+?/`만 허용합니다.
  - 가입 시 이메일을 사전 확인하고 기존 UNIQUE 제약으로 닉네임 경쟁을 차단합니다. `409`의 `code`로 닉네임·이메일 중복을 구분합니다.
  - 저장 충돌 시 실패한 사용자 추적을 해제하고 인증 상태를 다시 읽습니다. 사용자 생성과 인증 소비의 단일 저장·롤백, 인증 만료 정책과 기존 계정 로그인은 유지합니다.
  - 일회성 앱·MySQL에서 동시 가입과 인증 재사용, 강제 DB 오류 롤백, 요청 제한을 검증하는 PowerShell 스크립트를 추가했습니다. 운영 컨테이너·볼륨은 사용하지 않습니다.
- 검증: 빌드 경고·오류 0개, 자동 테스트 89개 통과, 실제 MySQL 8.4.10 스모크 66개 항목 통과, EF 모델 변경 없음, `git diff --check` 및 PowerShell 구문 검사 통과. 검증용 임시 리소스는 정리했습니다.
- 검증 범위: 실제 SMTP 발송과 인증 코드 입력 과정은 이번 스모크에서 실행하지 않았습니다. 테스트 DB에 인증 완료 자료를 준비했습니다.
- 남은 사용자 결정: 없음. 클라이언트에는 새 조회 API·오류 코드·문자 정책 연동이 필요하며, 클라이언트 수정·커밋·배포는 수행하지 않았습니다.

## 2026-09-19 - hotfix CI/CD 트리거 및 회원가입 통합 검증 연결

- 목적: `hotfix/signup-validation`을 포함한 hotfix 브랜치에서도 자동 빌드·테스트·일회성 배포 검증이 실행되도록 하고, 회원가입 MySQL 검증을 CI에 연결했습니다.
- 변경 영역: `.github/workflows/Development-CI.yml`, `.github/workflows/Development-CD.yml`, `.github/workflows/Main-CI.yml`, `deployment/README.md`.
- 반영 내용:
  - Development CI/CD의 push 및 PR 대상 브랜치에 `hotfix/**`를 추가했습니다.
  - Development CI와 Main CI가 기존 빌드 이미지를 재사용해 `pwsh`로 회원가입 통합 검증 스크립트를 실행하도록 연결했습니다.
  - Main CD의 main push·CI 성공 조건 및 운영 배포 활성화 조건은 유지했습니다.
- 검증: Release 빌드 경고·오류 0개, 자동 테스트 89개 통과, 워크플로 YAML 4개 파싱 및 브랜치·이미지·단계 순서·운영 배포 조건 검사 32개 통과, 참조 PowerShell 스크립트 구문 검사 및 `git diff --check` 통과.
- 검증 범위: 이번 변경에서는 MySQL 스모크를 재실행하지 않았습니다. Ubuntu의 `pwsh`를 포함한 실제 GitHub Actions 실행은 변경사항 push 후 확인해야 합니다.
- 남은 사용자 결정: 없음. 커밋·push·운영 배포는 수행하지 않았습니다.

## 2026-12-21 - 훅 타임아웃을 60초로 확대

- 목적: 사용자 요청에 따라 훅 실행 제한 시간을 1분으로 늘립니다.
- 변경 영역: `.codex/hooks.json`의 UserPromptSubmit·PreToolUse·PermissionRequest·PostToolUse·SubagentStop·Stop.
- 반영 내용: 기존 10·20·30초의 제한을 모두 60초로 통일했습니다. 훅 명령과 개별 활성화 상태는 유지합니다.
- 검증: JSON의 6개 command 핸들러가 모두 timeout 60을 가지는 것을 확인했습니다. PreToolUse·PostToolUse 자체 테스트 모두 통과했으며 합계 약 3.7초가 걸렸습니다. 훅 설정의 diff 공백 검사도 통과했습니다.
- 적용 참고: Codex는 변경된 훅 정의의 재신뢰를 요구할 수 있습니다. 사용자 전역 설정에서 PermissionRequest 훅은 비활성 상태였으며 변경하지 않았습니다.

## 2026-09-19 - CI 회원가입 스모크 요청 제한 기준 수정

- 목적: 서버의 닉네임 조회 제한은 분당 20회인데 스모크 테스트가 30회 성공을 기대해 Development CI와 Main CI가 실패한 불일치를 수정했습니다.
- 변경 영역: `deployment/scripts/test-auth-registration.ps1`, `.codex/change-summaries/CHANGE_SUMMARY.md`.
- 반영 내용: 사용자 선택 1번에 따라 서버 정책은 유지하고, 테스트를 첫 20회 HTTP 200 및 21번째 HTTP 429 검증으로 변경했습니다. 실패 메시지의 횟수도 맞췄습니다.
- 검증: PowerShell 구문 검사 및 `git diff --check` 통과. Windows PowerShell에서 새 앱 이미지를 빌드하고 격리된 Production 앱·MySQL 8.4.10으로 전체 스모크 56개 항목을 실행해 모두 통과했습니다. 기존 66개에서 허용 요청 반복 검사가 10회 줄었으며 나머지 검증은 유지했습니다.
- 검증 범위: 실제 SMTP 발송은 제외됩니다. 이번 수정 후 GitHub Actions는 아직 재실행하지 않았으며, 커밋·push 후 원격 CI 결과를 확인해야 합니다.
- 남은 사용자 결정: 없음. 커밋·push·운영 배포는 수행하지 않았습니다.

## 2026-09-21 - PR 회원가입 중복 닉네임 조기 거절

- 목적: 이미 사용 중인 닉네임에도 비밀번호 해시 계산과 DB 저장 실패·롤백을 수행하던 PR의 성능 퇴행을 작은 변경으로 개선했습니다.
- 변경 영역: `Auth/DbAuthService.cs`, `Auth/RegistrationTests.cs`, 변경 요약.
- 반영 내용:
  - 이메일 중복과 인증 상태를 검증한 뒤, 기존 닉네임 조회 메서드를 재사용해 해시 계산 전에 중복 요청을 거절합니다. 서버 구현 변경은 조건문 5줄입니다.
  - 동시 가입을 처리하는 기존 UNIQUE 충돌 처리와 인증 재사용 동작을 유지합니다. 정상 가입에는 닉네임 조회 1회가 추가되며, 이미 중복인 요청은 해시 계산·저장·롤백을 건너뜁니다.
  - 회귀 테스트 5개로 중복 요청의 저장·인증 소비 방지, 새 닉네임 재시도, 이메일 중복 및 인증 오류의 응답 우선순위를 확인합니다.
- 검증: Release 빌드 경고·오류 0개, 자동 테스트 94개 통과, 수정된 이미지로 격리된 MySQL 회원가입 스모크 56개 항목 통과, `git diff --check` 통과.
- 검증 범위: MySQL 스모크는 인증 완료 자료를 사용하며 실제 SMTP 발송은 포함하지 않습니다. EF 모델·API 계약 변경은 없습니다.
- 남은 사용자 결정: 없음. 사용자 요청에 따라 기존 보안 보강과 인증 저장 방식 변경은 보류했습니다. 커밋·push·운영 배포는 수행하지 않았습니다.
## 2026-08-19 - 공개 배포 CI/CD와 롤백 보안 강화

- 변경 영역: Main/Development CI·CD, `Program.cs`, Dockerfile과 Compose, Caddy, DuckDNS updater, 배포·Migration 검증 스크립트, 운영 문서.
- 반영 내용:
  - DB readiness `/health`와 공개 liveness `/live`를 분리하고, Caddy는 공개 `/health`를 404로 차단하며 고정된 RFC1918 `/24`~`/29` 프록시 대역만 신뢰하도록 했습니다.
  - Main CD는 오래된 CI 실행을 건너뛰고 SHA 태그를 게시한 뒤 RepoDigest로 배포하며, 실행 중 바이너리를 내려받는 SSH Action 대신 호스트 지문을 검증한 기본 OpenSSH를 사용합니다.
  - `prepare → 외부 HTTPS 검사 → confirm/rollback` 트랜잭션에 전체 `deployment/`, Compose, 앱·Caddy·백업 컨테이너와 frontend 네트워크 복구를 포함하고, 오래된 잠금 자동 회수와 멱등 롤백을 추가했습니다.
  - MySQL·Caddy·.NET·AWS CLI 기반 이미지를 digest로 고정하고, DuckDNS 토큰의 argv 노출 방지·실행 제한 시간·중복 실행 잠금을 적용했습니다.
  - 컨테이너 롤백으로 되돌릴 수 없는 축소형 EF Migration을 CI에서 거부하고 정책·설정·트랜잭션·DuckDNS 테스트를 개발/메인 CI에 연결했습니다.
- 검증: .NET 10 Release 빌드(경고·오류 0), 자동 테스트 7개, actionlint, ShellCheck, Linux Bash 기반 Migration 정책·배포 설정·트랜잭션/백업 롤백·DuckDNS 테스트, Docker Compose 렌더링, 고정 digest Caddy 설정 검증과 `git diff --check`를 통과했습니다.
- 남은 사용자 결정: 실제 인증서 발급과 외부 HTTPS 접속을 위해 공유기 TCP 80/443 포트포워딩 및 Ubuntu DuckDNS 토큰 등록을 완료한 뒤 모바일 네트워크에서 `/live`를 확인해야 합니다.

## 2026-10-05 - AWS EC2 직접 SSH CD와 운영 절차 정리

- 목적: 실제 운영 중인 AWS EC2 Ubuntu 서버와 Gmail 인증 복구 결과에 맞춰 자동 배포 및 운영 안내를 정리합니다.
- 변경 영역: `.github/workflows/Main-CD.yml`, `deployment/scripts/test-deploy-transaction.sh`, `deployment/README.md`, `README.md`.
- 반영 내용:
  - 사용자 선택에 따라 Tailscale 접속을 제거하고 호스트 키 지문을 검증하는 EC2 직접 SSH로 전환합니다. 배포 실행기 라벨은 `DEPLOY_RUNNER`로 지정할 수 있으며 기본값은 `ubuntu-latest`입니다.
  - 업로드 전에 EC2의 기존 `app.env` 소유권·0600 권한, Docker 접근, Compose와 `flock`을 확인합니다. 운영 비밀값은 서버에 유지합니다.
  - `deployment.env`가 없는 수동 배포 서버의 첫 CD 성공·롤백 및 SMTP를 포함한 `app.env` 보존 회귀 테스트를 추가합니다.
  - EC2 보안 그룹·공개 주소·GitHub Secret 설정과 SMTP 앱 비밀번호 변경 후 현재 이미지로 재생성하는 절차를 문서화합니다.
- 검증: Linux 임시 복사본에서 전체 Bash 구문, 배포 설정·트랜잭션/롤백·DuckDNS·Migration 정책 테스트를 통과했습니다. actionlint 1.7.12의 전체 워크플로·내장 ShellCheck 검사, 추가한 회귀 테스트의 ShellCheck와 `git diff --check`도 통과했습니다. 사용자가 운영 앱·DB 상태와 Gmail 인증 복구 후 이메일 코드 전송 성공을 확인했으며, 변경된 CD 자체의 EC2 실행은 아직 검증하지 않았습니다.
- 남은 사용자 결정: 접속 방식은 EC2 직접 SSH로 확정했습니다. 운영 적용 전 실행기 출발지의 TCP 22 접근과 GitHub production 설정을 확인해야 합니다.

## 2026-10-06 - 회원가입 CI Production 프록시 설정 누락 수정

- 목적: 격리된 회원가입 테스트 앱의 필수 프록시 CIDR 누락을 해결합니다.
- 변경 영역: `deployment/scripts/test-auth-registration.ps1`, 이 변경 요약.
- 반영 내용: 테스트 네트워크에 `172.29.0.0/24`를 지정하고 같은 변수를 `ReverseProxy__KnownNetworkCidr`로 전달합니다.
- 검증: PowerShell 구문 검사, 빌드(경고·오류 0개), 스크립트 diff 검사 통과. Docker 엔진 미실행으로 컨테이너 스모크는 미실행입니다.
- 남은 사용자 결정: 없음. CI 재실행 검증이 필요합니다. 커밋·push·운영 배포는 수행하지 않았습니다.

## 2026-10-06 - 배포 코드리뷰 세 항목 보완

- 목적: Docker 테스트 대역 충돌, 가변 태그 기반 롤백, 제약 강화 Migration의 자동 허용을 보완합니다.
- 변경 영역: 회원가입 스모크 스크립트, 배포·롤백 스크립트와 회귀 테스트, Migration 정책과 회귀 테스트, 배포 문서.
- 반영 내용:
  - 회원가입 테스트는 임의의 RFC1918 IPv4 /24 대역을 시도하고 Docker 대역 충돌 시 최대 32회 재시도합니다. 생성에 성공한 동일 CIDR을 앱에 전달하고 다른 Docker 오류는 즉시 전달합니다.
  - 이전 앱·백업의 실행 이미지 ID를 기록하고 롤백에서는 --pull never로 로컬 이미지만 사용합니다. 가변 태그와 이미지 ID가 다른 회귀 사례를 추가했습니다.
  - 독립적인 FK·PK·UNIQUE·CHECK 추가와 최초 InitialCreate 이후 UNIQUE 인덱스를 보수적으로 차단합니다. 일반 인덱스 및 최초 UNIQUE 인덱스 허용 사례와 제약 강화 거부 사례를 검증합니다.
- 검증: PowerShell 구문 및 네트워크 할당 검사(충돌 재시도·32회 소진·다른 오류 전달), Linux 임시 복사본의 Bash 구문·Migration 정책/회귀·전체 배포 트랜잭션/롤백 테스트 통과. 현재 Migration도 정책 검사를 통과했습니다.
- 검증 범위: 실제 Docker 엔진이 실행되지 않아 실제 컨테이너 시작·EC2 롤백은 미검증입니다. 직전 리뷰의 기존 자동 테스트는 97개 통과했습니다.
- 남은 사용자 결정: 없음. CI 재실행 검증이 필요합니다. 커밋·push·운영 배포는 수행하지 않았습니다.

## 2026-10-06 - PC Ubuntu WSL 배포 실행기 연결

- 목적: 추가 EC2 없이 사용자의 PC에서 Main CD를 실행해 GitHub 기본 실행기의 변동 IP로 인한 SSH 접근 실패를 해결합니다.
- 변경 영역: GitHub 저장소 실행기·변수·외부 PR 승인 정책, PC Ubuntu WSL 실행기 설치, `deployment/pc-runner.md`, 배포 README.
- 반영 내용: 공식 actions/runner v2.337.0 Linux x64 파일을 SHA256 검증 후 WSL 홈에 설치하고 `zombie-deploy-pc`로 등록했습니다. 전용 라벨만 사용하며 `DEPLOY_RUNNER`도 해당 값으로 변경했습니다. 공개 저장소 외부 PR 승인은 `all_external_contributors`로 강화했습니다. 실행기는 숨겨진 WSL 프로세스로 시작했으며 Windows 자동 시작은 설정하지 않았습니다.
- 검증: 실행기 GitHub online·idle 상태, 배포 변수와 승인 정책 적용을 확인했습니다. PC WSL에서 운영 도메인 TCP 22 호스트 키 조회가 성공했습니다. `git diff --check`를 통과했습니다. 실제 배포 SSH_HOST 값의 도달·지문 비교와 배포 자체는 Main CD 재실행으로 확인해야 합니다.
- 남은 사용자 결정: 없음. PC와 실행기가 실행 중이어야 CD가 진행되며 공인 IP 변경 시 AWS 보안 그룹을 갱신해야 합니다. 설정 안내 문서는 미커밋이며 운영 배포는 재실행하지 않았습니다.

## 2026-10-06 - 운영 SSH 인증 복구와 PC CD 배포 검증

- 목적: 유효한 개인 키를 입력한 뒤에도 발생한 Permission denied (publickey)를 복구합니다.
- 변경 영역: GitHub production의 SSH_USER·SSH_KEY Secret, Main CD 재실행. 서버 코드 변경은 없습니다.
- 반영 내용: 사용자가 지정한 PEM 원본으로 운영 도메인의 ubuntu 계정 SSH 로그인을 검증했습니다. 검증한 사용자명과 개인 키를 production Secret에 반영하고 실패한 Main CD를 재실행했습니다. 키 내용은 출력하지 않았으며 임시 복사본은 삭제했습니다.
- 검증: 로컬 SSH 로그인, Main CD SSH 인증·EC2 환경 검사·후보 업로드·배포 준비·외부 HTTPS 검증·배포 확정 단계가 모두 통과했습니다.
- 남은 사용자 결정: 없음. Secret은 두 값을 함께 검증된 조합으로 교체했으므로 기존 사용자명과 키 중 어느 하나가 단독 원인이었는지는 구분하지 않았습니다. PC 실행기가 실행 중인 동안 CD가 동작합니다.

## 2026-12-10 - 4개 도메인 더미 클라이언트 10,000개 실행

- 목적: Auth·Player·Gacha·Inventory의 실제 HTTP 부하, 저장 안정성, 오류를 측정하고 `DummyClientResult.md`에 기록합니다.
- 변경 영역: 기존 미완성 `DummyClient/` 콘솔 프로젝트의 클라이언트·시나리오·계측·보고서, 격리 MySQL·Redis·Kestrel 호스트, Redis 준비 스크립트, 실행 README, 결과 파일과 이 변경 요약.
- 반영 내용: 테스트 호스트에서만 Auth 요청 제한을 해제하고 SMTP를 인메모리 메일함으로 대체합니다. 전용 MySQL과 WSL Redis 7을 사용하며 인증·비밀번호 해시·도메인 서비스는 기존 서버 구현을 실행합니다. 테스트 초기 골드와 JWT 키는 해당 실행에만 적용합니다. 기존 서버 소스와 이전 작업 변경은 수정하지 않았습니다.
- 실행 결과: 고유 계정 10,000개 준비 50,000요청, 본 부하 100,000요청 모두 성공했습니다. 본 부하 131.44초, 760.81req/s, 실제 최대 활성 클라이언트·진행 HTTP는 각각 747개입니다. 골드 9,750·공격력 강화 레벨 2·보유 무기 2개를 10,000개 계정에서 직접 DB 조회로 검증했고 음수 골드는 0개였습니다.
- 검증: Release 빌드 오류 0개, 기존 자동 테스트 200개 통과, 정상·부정 요청 스모크와 실행 전후 health 통과, 테스트 호스트·이번 실행의 MySQL·Redis 정리 완료. Redis 준비 스크립트 Bash 구문을 확인했습니다. 기존 전이 패키지 NU1902·NU1903 경고는 결과에 기록했습니다.
- 계측 보완: 이번 10,000개 실행의 MySQL CPU·메모리는 작업 프로세스 식별 검증이 부족해 보고서에서 제외했습니다. 이후 실행기는 DB PID 파일로 실제 작업 프로세스를 조회하도록 보완했고 추가 10개 스모크가 통과했습니다.
- 해석 제한: 서버와 부하 생성기가 같은 프로세스를 사용합니다. 관측된 동시 부하는 747개이며, 이 결과만으로 10,000개 동시 활성 상태의 수용 여부나 장시간 안정성을 판단할 수 없습니다. 단일 실행의 계정 수와 동시 실행 상한·실제 활성 수를 구분해 기록했습니다.
- 남은 사용자 결정: 없음. 커밋·push·운영 배포는 수행하지 않았습니다.

## 2026-12-21 - Grafana Cloud OpenTelemetry 연결 준비

- 목적: 사용자가 선택한 Grafana Cloud로 API 지연·처리량·오류, .NET 자원, MySQL 클라이언트 지표·추적을 전송할 수 있도록 구성합니다.
- 변경 영역: 서버 `Program.cs`의 계측 등록, `Common/Observability/`와 `Options/ObservabilityOptions.cs`, 패키지·appsettings, Compose·환경변수 예시, 계측 테스트, 더미 호스트의 로그 공급자 유지, 배포 안내·6개 패널 대시보드·로컬 OTLP 검증 스크립트.
- 반영 내용: 기본 비활성, 추적 샘플링 10%, 지표 전송 주기 30초, Cloud HTTPS·전송 자격증명 검증을 적용했습니다. 로컬 loopback 검증은 운영 외 환경에서 자격증명 없이만 허용합니다. SQL·접속 문자열·URL·개인정보와 원문 예외를 제외하고 Warning 이상 로그는 범주·이벤트 ID·예외 형식 중심으로 전송합니다. 제거할 수 없는 스팬 이벤트·링크는 전송 대상에서 제외합니다.
- 의존성: OpenTelemetry 안정 버전 1.22.0을 사용합니다. 새 전이 의존성 `Microsoft.Bcl.Cryptography`의 보안 경고는 수정 버전 10.0.16을 명시해 해소했습니다. 기존 MySqlConnector·Pkcs 경고는 남아 있습니다.
- 검증: Release 빌드 오류 0개, 전체 자동 테스트 221개 통과. 임시 MySQL·Redis·실제 Kestrel과 loopback OTLP 수신기를 사용한 스모크에서 traces·metrics·logs 전송, 프로세스 CPU·메모리와 MySQL 풀 지표, DB Execute 스팬, 개인정보·원문 예외·상속된 인증 헤더 제외를 확인했습니다. 기존 10,000개 결과 파일은 보존했습니다. 대시보드 JSON의 6개 패널 구문을 확인했습니다.
- 실제 연결 상태: Grafana Cloud 연결 도구는 아직 연결되지 않았고 `app.env`의 OTLP 주소·instance ID·ingestion token도 비어 있습니다. Cloud 계정 연결과 전송 설정 후 실제 스택의 수신·대시보드 표시 확인이 남아 있습니다.
- 배포 설정 검사: 기존 WSL의 PyYAML로 Compose YAML·5개 환경변수 매핑·예시 변수와 대시보드 JSON 검사를 통과했습니다. 현재 Windows Docker CLI가 없어 실제 Compose 렌더링과 컨테이너 배포는 검증하지 않았습니다.
- 범위: 현재 계측은 .NET 앱과 MySQL 클라이언트입니다. VM 전체·MySQL 서버·Redis 서버 자원 수집은 포함하지 않습니다. 소스·설정 준비만 수행했으며 운영 배포·커밋·push는 하지 않았습니다.

## 2026-12-23 - Cloud 연동 더미 클라이언트 10,000개 재실행과 WSL NAT 복구

- 목적: Grafana Cloud 전송을 활성화한 실제 10,000개 더미 부하를 실행하고 성능·안정성·오류를 `DummyClientResult.md`에 갱신합니다.
- 변경 영역: 사용자 `.wslconfig`의 NAT·localhost forwarding 설정, 결과 보고서, 이 변경 요약. 이전 정상 결과와 WSL 준비 실패 결과·원래 WSL 설정은 `DummyClient/temp-build/`에 백업했습니다.
- 복구: mirrored 네트워크가 `0x8007054f`로 none 모드에 빠져 WSL Redis에 연결하지 못했습니다. 사용자 선택에 따라 NAT로 전환했고 실제 네트워크 모드와 Windows → WSL localhost TCP 연결을 확인했습니다.
- 실행: 2026-12-23 01:28:03~01:35:21 KST, 전용 MySQL·Redis·테스트 메일함·실제 Kestrel HTTP를 사용했습니다. 서버 http 프로필의 Observability 설정만 자식 프로세스 환경변수에 전달했습니다.
- 검증: 고유 계정 10,000개 준비 50,000요청, 본 부하 100,000요청 모두 성공했습니다. 본 부하 111.24초·898.97req/s, 실제 최대 활성 클라이언트·진행 HTTP 1,038개입니다. 10,000개 계정의 골드 9,750·공격력 강화 레벨 2·보유 무기 2개와 음수 골드 0개를 DB에서 검증했고 테스트 자원 정리까지 종료 코드 0으로 완료했습니다.
- Cloud 확인 범위: 사전 OTLP traces·metrics HTTP 200, logs HTTP 204를 확인했습니다. 이번 회차의 전체 Cloud 수신량과 모든 패널 표시는 별도 검증 범위입니다. 서버와 부하 생성기가 같은 프로세스여서 자원 값은 합산이며, 10,000개 동시 활성 상태를 검증한 결과는 아닙니다.
- 남은 사용자 결정: 없음. 선택한 WSL NAT 설정을 유지합니다.

## 2026-12-23 - 보상 검증 모드 추가 및 수령 시각 정밀도 수정

- 목적: 성능 최적화에 앞서 사용자가 선택한 기존 더미 클라이언트 방식으로 보상 기능을 실제 MySQL·Redis·HTTP에서 검증합니다.
- 변경 영역: `DummyClient`의 `--scenario rewards` 옵션·보상/세션 클라이언트·검증 시나리오·별도 보고서와 README, 격리 Redis의 멱등적 중단 처리, `SurvivalGameSession.Claim`, 보상 회귀 테스트, `RewardClientResult.md`와 이 변경 요약.
- 구현: 기본 정상 계정 10개와 경계·장애 계정 10개를 사용합니다. 정상 지급·시작 재시도·변경된 중복 청구·재로그인 후 인벤토리·TTL·다른 계정·조작 입력·진행 유실·동시 청구·골드 한도·만료·저장 행 생성·실제 Redis 종료와 SQL 확정 결과 지급을 검사합니다. Auth 제한만 기존 테스트 호스트에서 해제하고 PlayerMutation 제한은 유지합니다. 기능 검증의 Cloud 전송은 끕니다.
- 발견 및 사용자 선택: 첫 실DB 실행에서 최초와 재청구의 수령 시각이 .NET 100ns와 MySQL datetime(6)의 정밀도 차이로 달랐습니다. 골드 중복 지급은 없었습니다. 사용자 선택에 따라 저장 전 수령 시각을 마이크로초 단위로 맞춰 추가 조회 없이 응답을 일치시켰습니다.
- 검증: 수정 전 새 회귀 테스트가 소수 시각 불일치로 실패하는 것을 재현했습니다. 수정 후 Release 빌드 오류 0개·전체 자동 테스트 222개 통과, 실제 보상 검증 14/14 통과, 정상 흐름 10/10·요청 실패 0건입니다. 동시 청구 4건은 HTTP 200 1건·409 3건이었으며 최초 지급은 1회였습니다. 20개 계정 골드와 지급 확정 14개 세션을 DB에서 대조했고 상태 불일치·음수 골드는 0개였습니다. 기존 load 모드 계정 2개 회귀 스모크도 통과했습니다.
- 보존: 기존 10,000개 부하 보고서의 SHA256이 작업 전후 일치함을 확인했습니다. 최초 실패한 보상 보고서는 `DummyClient/temp-build/RewardClientResult-before-timestamp-fix.md`에 보존했습니다.
- 제한: Redis 키 삭제와 SQL 시각 배치로 유실·만료 조건을 재현합니다. 실제 TTL과 Redis 프로세스 종료를 검사하지만 Redis 재시작·재연결 복구, 실제 전투의 정당성, Unity UI·실제 SMTP는 이번 범위에 포함하지 않습니다. 기존 MySqlConnector·Pkcs 패키지 경고는 남아 있습니다.
- 남은 사용자 결정: 없음.

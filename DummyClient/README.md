# 더미 클라이언트

Auth·Player·Gacha·Inventory를 기존 서버 구현과 실제 Kestrel HTTP로 실행하는 격리 부하 테스트입니다. 기본값은 고유 계정 10,000개, 본 부하 동시 실행 상한 10,000개입니다.

## 실행

저장소 루트에서 .NET 10 SDK와 로컬 MySQL·Redis 서버 실행 파일이 필요합니다. 별도 임시 포트로 시작하므로 기존 MySQL·Redis 서비스와 Docker는 필요하지 않습니다.

이 PC의 Windows Redis 3.0 인스턴스에서는 연결 실패가 관측되어 WSL Ubuntu의 Redis 7 패키지를 작업 폴더에 추출해 사용합니다. 시스템에 패키지를 설치하지 않습니다. 최초 1회 다음 명령으로 준비하며, `temp-build/redis-tool/extracted`가 있으면 자동으로 사용합니다.

```powershell
wsl -d Ubuntu -- bash DummyClient/prepare-redis.sh
```

다른 설치는 `--mysql`·`--redis`로 지정할 수 있습니다. WSL 실행 파일은 `--redis wsl:배포판:/Linux/절대/경로/redis-server` 형식이며, 추출된 `usr/bin/redis-server`와 인접한 `usr/lib/x86_64-linux-gnu` 구조를 사용합니다. WSL localhost forwarding이 활성화되어 있어야 합니다.

```powershell
dotnet run --project DummyClient/DummyClient.csproj -c Release -- --clients 10000 --concurrency 10000
```

소규모 확인:

```powershell
dotnet run --project DummyClient/DummyClient.csproj -c Release -- --clients 10 --concurrency 10 --output DummyClient/temp-build/SmokeResult.md
```

| 옵션 | 기본값 | 용도 |
|---|---|---|
| `--scenario` | `load` | 기존 4개 도메인 부하 또는 `rewards` 보상 기능 검증 |
| `--clients` | load: 10000 / rewards: 10 | 고유 정상 흐름 계정 수. load 최대 10000, rewards 2~100 |
| `--concurrency` | load: clients / rewards: min(4, clients) | 정상 흐름 동시 실행 상한. 보상 동시 청구 프로브는 별도 4건 |
| `--prepare-concurrency` | min(32, clients) | 회원가입·초기 로그인 동시 실행 상한 |
| `--timeout` | 120 | HTTP 요청별 제한 시간(초) |
| `--mysql` | `C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqld.exe` | 격리 MySQL 실행 파일 |
| `--redis` | 추출된 WSL Ubuntu Redis 우선, 없으면 `C:\Program Files\Redis\redis-server.exe` | 격리 Redis 실행 파일 |
| `--output` | load: `DummyClientResult.md` / rewards: `RewardClientResult.md` | 저장소 루트 기준 결과 Markdown 경로 |

## 보상 기능 검증

```powershell
dotnet run --project DummyClient/DummyClient.csproj -c Release -- --scenario rewards --clients 10 --concurrency 4
```

실제 MySQL·Redis·HTTP를 사용하는 소규모 기능 검증입니다. 정상 흐름 계정 외에 경계·장애 조건마다 별도 계정을 추가하며, 기존 부하 결과를 보존하고 `RewardClientResult.md`에 검증 결과·상태 코드·DB 저장값을 기록합니다.

- 세션 시작 재시도 → 웨이브 1·2 기록 → 보상 지급 → 변경된 중복 청구 → 최초·재청구 수령 시각 일치 → 재로그인 후 인벤토리 골드·SQL 최종 결과·Redis 종료 TTL 확인.
- 비인증·없는 세션·다른 계정·조작 시간·음수 입력·건너뛴 웨이브·처치 감소 거절.
- 실제 Redis 키 유실 뒤 지급 거절과 시작 재시도의 복원 금지.
- 한 세션에 4건을 동시에 청구하고 최초 지급이 1건인지, 최종 골드가 정확히 한 번 증가했는지 확인. HTTP 200 또는 409만 허용합니다.
- 전용 SQL 계정의 골드 한도를 배치해 409로 결과를 확정하고, 해당 Redis 키 삭제 후 변경된 DTO를 보내도 SQL 결과로 지급하는지 확인.
- 전용 세션의 SQL 시작 시각을 과거로 배치해 만료 거절과 새 세션 시작을 확인.
- 전용 검증 계정의 저장 데이터만 제거한 뒤 보상 지급이 새 저장 행을 생성하는지 확인. 이 케이스는 기존 골드가 없는 상태에서 시작합니다.
- 마지막에 이번 실행이 띄운 Redis 프로세스만 종료해 미완료 세션 503, SQL 확정 세션 지급, 이미 지급한 세션의 중복 지급 방지를 검사합니다.

기능 검증에서는 Cloud 전송을 끕니다. 초기 골드는 10,000, Redis 종료 TTL은 30초, 보관은 3일, 시간 허용 차이는 5초로 테스트 프로세스에만 설정합니다. 기존 Auth 제한 해제·테스트 메일함을 재사용하고 PlayerMutation 제한은 유지합니다. 종료 시 예상 `/health`는 503, `/live`는 200이며 장애 주입 결과와 자원 정리는 분리해 기록합니다.

Redis 키 삭제는 실제 만료 대기와 구분하며, TTL 자체는 Redis에서 조회합니다. Redis 재시작·재연결 복구와 Unity 실제 전투·결과 UI 검증은 포함하지 않습니다. 이 모드는 성능 비교나 10,000명 보상 부하 검증 결과가 아닙니다.

## 실행 흐름

1. 실행마다 별도 MySQL·Redis 인스턴스·데이터 디렉터리·임시 포트를 생성합니다. 기존 DB·Redis에 접속하지 않습니다.
2. `WebApplicationFactory`로 기존 서버 진입점을 실행하고 Kestrel을 loopback의 임시 포트에 바인딩합니다. SMTP만 인메모리 메일함으로 교체하고, Auth의 IP별 제한만 테스트 호스트에서 해제합니다. PlayerMutation 제한과 인증·서비스·DB 구현은 유지합니다.
3. 워밍업 계정으로 정상 흐름과 예상 400·401을 확인합니다.
4. 닉네임 검사 → 인증 코드 발급 → 코드 검증 → 회원가입 → 로그인으로 계정을 준비합니다. 실제 PasswordHasher와 MySQL을 사용합니다.
5. 준비된 계정으로 동시에 Auth.Me → Player 조회 → Inventory 조회 → Gacha 풀 → 공격력 강화 → 가챠 뽑기 → Player/풀/Inventory 재조회 → 재로그인을 수행합니다. 한 계정당 본 부하 10요청입니다.
6. 사용자 ID·강화·골드·무기 소유를 검증하고, 종료 후 MySQL에서도 저장값을 직접 조회합니다. 실패한 흐름은 후속 요청을 중단하며 자동 재시도하지 않습니다.
7. 보고서를 저장하고 테스트 호스트와 이번 실행의 MySQL·Redis만 종료·정리합니다. Redis는 readiness 확인에 사용하며 게임 세션 API는 호출하지 않습니다.

테스트 호스트의 초기 골드는 10,000입니다. 강화 비용 150과 뽑기 비용 100을 차감한 최종 골드는 9,750입니다. 기본 서버 설정과 다른 로컬 플레이어 설정 파일이 있으면 스모크 단계에서 기대값 불일치로 중단됩니다.

## 결과 해석

보고서는 계정 준비와 본 부하를 분리해 처리량, 평균·p50·p95·p99·최대 지연시간, 실제 최대 활성 클라이언트/HTTP 요청 수, 상태 코드, 타임아웃, 데이터 검증, 서버 경고·오류를 저장합니다. 400·401 부정 요청 프로브의 기대 응답은 정상 검증으로 계산합니다. 취소·중단 시에도 관측된 결과를 저장합니다.

서버와 클라이언트가 같은 프로세스에서 실행되므로 CPU·메모리는 두 역할의 합산값입니다. MySQL은 별도 프로세스로 측정합니다. 한 회차 결과를 운영 서버의 최대 동접이나 장시간 안정성으로 해석하지 마세요. 실제 SMTP 배달, 외부 네트워크/TLS, 원래 Auth 제한, Redis 세션 기능의 부하 검증은 포함하지 않습니다.

비밀번호·JWT 키는 실행 중 생성하며 토큰·인증 코드·DB 접속 문자열을 보고서에 남기지 않습니다. `Ctrl+C`로 취소할 수 있고 전체 실행 제한은 30분입니다. 성공은 종료 코드 0, 실행·클라이언트·정리 실패는 1, 옵션 오류는 2입니다.

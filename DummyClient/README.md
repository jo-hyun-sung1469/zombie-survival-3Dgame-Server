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
| `--clients` | 10000 | 고유 계정 수. 최대 10000 |
| `--concurrency` | clients | 정상 흐름 동시 실행 상한 |
| `--prepare-concurrency` | min(32, clients) | 회원가입·초기 로그인 동시 실행 상한 |
| `--timeout` | 120 | HTTP 요청별 제한 시간(초) |
| `--mysql` | `C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqld.exe` | 격리 MySQL 실행 파일 |
| `--redis` | 추출된 WSL Ubuntu Redis 우선, 없으면 `C:\Program Files\Redis\redis-server.exe` | 격리 Redis 실행 파일 |
| `--output` | `DummyClientResult.md` | 저장소 루트 기준 결과 Markdown 경로 |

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

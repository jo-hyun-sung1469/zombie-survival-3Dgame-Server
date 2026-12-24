# Google Cloud로 서버 이전

## 현재 단계

2026-11-16 기준 사용자는 Google Cloud 가입 전입니다. 선택한 방식은 **Compute Engine Ubuntu VM 한 대에 기존 앱·MySQL·Redis Primary/Replica·Sentinel 3개·Caddy를 Docker Compose로 실행**하는 것입니다. 기존 GitHub Actions와 GHCR 이미지 저장소를 사용합니다. 이 문서는 준비 절차이며 실제 VM·방화벽·DNS·GitHub Secret은 아직 변경하지 않았습니다.

## 1. Google Cloud 시작

1. [Google Cloud 시작](https://cloud.google.com/free)에 접속해 기존 구글 계정으로 로그인합니다.
2. 표시되는 무료 체험 자격·약관·결제 계정 설정을 확인하고 본인 정보를 직접 입력합니다. 결제 정보는 채팅이나 저장소에 공유하지 않습니다.
3. 가입과 결제 계정 설정이 끝나면 [Google Cloud 콘솔](https://console.cloud.google.com/)에 접속합니다. 현재는 여기까지 준비하면 됩니다.

무료 체험과 항상 무료인 서비스 범위는 서로 다릅니다. 서울 리전의 VM·디스크·외부 IP·네트워크를 모두 영구 무료라고 가정하지 않습니다. VM 생성 전에 콘솔의 예상 비용과 체험 잔액을 확인하세요. [무료 프로그램 공식 안내](https://docs.cloud.google.com/free/docs/free-cloud-features)

## 2. 프로젝트와 VM 준비

계정 준비 후 다음 정보를 정하고 실제 생성 화면을 확인합니다.

- 프로젝트: 서버 리소스를 담을 프로젝트를 생성하고 **프로젝트 ID**를 기록합니다.
- 서비스: Compute Engine API를 활성화합니다.
- VM: `zombie-survival-server` 같은 이름, Ubuntu 24.04 LTS, x86/amd64를 사용합니다. 현재 CI 이미지는 linux/amd64입니다.
- 리전·영역: 한국 접속을 우선하면 서울 `asia-northeast3` 안의 사용 가능한 영역을 검토합니다.
- 메모리: 앱·MySQL·Redis를 함께 실행하므로 초기 검토 사양은 RAM 4GB 이상입니다. 예를 들어 `e2-medium`은 공유 CPU와 RAM 4GB를 제공합니다. 콘솔 예상 비용을 확인한 후 확정합니다.
- 디스크: 데이터와 이미지를 저장할 영구 디스크를 사용하고, VM 삭제 시 디스크 자동 삭제 설정을 확인합니다. 데이터 보존이 필요하면 VM 수명과 함께 삭제되지 않도록 설정합니다.
- 주소: VM에 고정 외부 IPv4를 연결하고 기록합니다.

참고: [VM 생성](https://docs.cloud.google.com/compute/docs/instances/create-start-instance), [E2 사양](https://docs.cloud.google.com/compute/docs/general-purpose-machines), [고정 외부 IP](https://docs.cloud.google.com/vpc/docs/reserve-static-external-ip-address).

## 3. SSH와 방화벽

브라우저 SSH로 VM에 접속한 뒤 `whoami`로 실제 사용자명을 확인합니다. Google Cloud의 기본 사용자가 EC2처럼 항상 `ubuntu`인 것은 아닙니다. 프로젝트에서 OS Login을 사용하면 그 방식에 맞춰 SSH 키와 접근 권한을 설정하고, 메타데이터 SSH 키와 혼용하지 않습니다. [SSH 키 등록](https://docs.cloud.google.com/compute/docs/connect/add-ssh-keys)

해당 VM에 적용되는 VPC 방화벽은 다음 접근을 허용합니다.

- TCP 80·443: 공개 API와 인증서 발급.
- UDP 443: 기존 Caddy의 HTTP/3을 사용할 경우.
- TCP 22: 관리자와 실제 배포 실행기의 출발지 IP/CIDR.

기존 `default-allow-ssh` 같은 규칙이 더 넓은 출발지를 허용하는지도 확인합니다. MySQL 3306·Redis 6379·Sentinel 26379·앱 5000은 외부에 공개하지 않습니다. PC 실행기를 사용하면 PC의 실제 공인 IPv4 `/32`를 SSH 소스로 사용합니다. [PC 실행기 안내](pc-runner.md)

## 4. Docker와 환경 파일

[Docker의 Ubuntu 설치 문서](https://docs.docker.com/engine/install/ubuntu/)에 따라 Docker Engine과 Compose 플러그인을 설치합니다. SSH 배포 계정에서 `sudo` 없이 Docker를 실행할 수 있도록 구성하고, 새 로그인 세션에서 다음을 확인합니다.

```bash
docker info
docker compose version
command -v flock
install -d -m 700 ~/zombie-survival-server
```

배포 계정 소유의 `~/zombie-survival-server/app.env`를 준비합니다. [app.env.example](../app.env.example)의 환경변수 이름을 사용하고 권한을 `chmod 600 app.env`로 설정합니다. 앱·MySQL·Redis 비밀번호, JWT 키, SMTP와 Discord URL은 파일에 직접 설정합니다. 개인키·비밀번호를 Git에 넣지 않습니다.

초기 이전에서는 `BACKUP_ENABLED=false`, `AWS_CREDENTIALS_FILE=/dev/null`을 사용하고 S3 관련 값은 비워둡니다. 현재 선택적 백업 컨테이너는 S3 전용이며 이 설정이 Google Cloud Storage 백업을 제공하는 것은 아닙니다. 운영 시작 전 DB 백업과 복구 방법을 별도로 준비해야 합니다.

## 5. 기존 데이터와 도메인

새 VM 생성만으로 기존 MySQL 데이터나 `app.env`가 복사되지는 않습니다. 기존 AWS DB를 보존해야 하는지 먼저 확인합니다. 보존한다면 접근 가능한 원본이나 검증된 dump를 확보하고, 쓰기 중단·복원·스키마 확인 순서를 정한 뒤 새 앱을 시작합니다. 원본 접근과 백업이 모두 없으면 기존 데이터를 이전할 수 없으므로 새 DB로 시작할지는 별도로 결정합니다.

DuckDNS를 유지한다면 새 고정 IP를 준비한 후 도메인을 해당 주소로 갱신합니다. `APP_DOMAIN`과 GitHub의 같은 이름 변수를 일치시킵니다. 공개 도메인 전환과 운영 트래픽 연결은 데이터 준비와 새 서버 검증 후 수행합니다.

## 6. 기존 CI/CD 연결

GitHub의 production 환경과 저장소 설정을 새 VM에 맞춥니다.

| 설정 | 새 값 |
| --- | --- |
| Secret `SSH_HOST` | 새 VM의 고정 외부 IPv4 또는 공개 DNS |
| Secret `SSH_USER` | `whoami`로 확인한 배포 사용자 |
| Secret `SSH_KEY` | VM에서 허용한 공개키와 짝인 개인키 |
| Secret `SSH_HOST_FINGERPRINT` | 새 VM에서 신뢰할 수 있는 SSH 세션으로 확인한 ED25519 지문 |
| Variable `DEPLOY_RUNNER` | 기존 PC 실행기라면 `zombie-deploy-pc` |
| Variable `APP_DOMAIN` | `app.env`의 도메인과 동일한 값 |
| Variable `SSH_DEPLOY_ENABLED` | 대상·데이터·배포 준비 완료 후 `true` |

VM의 브라우저 SSH 세션에서 호스트 지문을 확인할 수 있습니다.

```bash
ssh-keygen -E sha256 -lf /etc/ssh/ssh_host_ed25519_key.pub
```

기존 EC2의 호스트 지문을 새 VM에 재사용하지 않습니다. Main CD는 `~/zombie-survival-server`를 사용하므로 사용자명이 달라도 배포 경로를 코드에서 변경할 필요가 없습니다. GHCR 이미지 발행·검증과 배포 트랜잭션은 기존 절차를 사용합니다.

Redis 기능과 Discord 알림 수정까지 포함한 새 앱 이미지를 배포해야 실제 게임 세션 저장과 자동 장애 알림이 동작합니다. 이전 EC2에 환경변수만 적용했던 앱 이미지를 그대로 사용하는 것으로는 기능이 활성화되지 않습니다.

## 7. 배포 후 확인

MySQL·Redis Primary/Replica·Sentinel·앱·Caddy의 상태, 비밀번호 일치, 내부 `/health`, 공개 `/live`, 인증과 게임 세션·웨이브 보고·보상 요청을 확인합니다. 공개 `/health`는 기존 Caddy 정책에 따라 404여야 합니다. 데이터 보존이 필요한 경우 복원 결과까지 확인한 후 도메인 전환을 완료합니다. 상세 운영 절차는 [배포 가이드](README.md)를 참고하세요.

# BD2 Auto VPN (BepInEx 5 Plugin)

BrownDust II PC 클라이언트(Unity Mono / BepInEx 5)에서 **로그인 시점에만 자동으로 VPN/프록시를 켜고, 인게임 진입 시 자동으로 꺼주는** BepInEx 플러그인입니다.

> **주의사항**
> - 비공식 모드입니다. 사용에 따른 모든 책임은 사용자 본인에게 있습니다.
> - 이 플러그인에는 VPN 서버나 계정 정보가 포함되어 있지 않으며, 사용자가 보유한 VPN/프록시 설정을 직접 입력해야 합니다.
> - **`BepInEx/config/com.bdx.autovpn.cfg` 파일에는 본인 VPN 계정 정보가 저장되므로 절대 타인에게 공유하지 마세요.**

---

## 주요 기능

- **타 프로그램 간섭 0% 전용 프록시 (`ProcessProxy`, 추천)**
  - Windows 가상 네트워크 어댑터나 라우팅 테이블을 전혀 건드리지 않고, **`BrownDust II.exe` 프로세스 내부에만** 프록시를 적용합니다.
  - 로그인 중에도 다른 실행 중인 게임이나 브라우저 연결이 끊기지 않습니다.
  - **직접 SOCKS5/HTTP 프록시** 및 **`wireproxy` (가상 어댑터 없는 WireGuard)** 자동 실행·종료를 모두 지원합니다.
- **우선순위 기반 자동 선택 & 폴백(Fallback)**
  - 기본 순위: `ProcessProxy,WireGuard,Custom,Cloudflare,OpenVPN`
  - 설정 파일 또는 인게임 `ConfigurationManager`(F1)에서 순서를 자유롭게 변경할 수 있습니다.
  - 앞 순위가 미설정/실패 시 자동으로 다음 순위로 넘어갑니다.
- **씬 전환 기반 자동 ON/OFF**
  - 게임 시작 시 로그인 전에 VPN/프록시 연결 완료까지 대기 (`BlockStartupUntilConnected = true`)
  - `Splash` / `ReGame` (타이틀·재로그인) 진입 시 연결 유지/재연결
  - `Pack` / `MyRoom` (인게임) 진입 후 기본 2초 뒤 자동 해제
  - 게임 종료 시 자동 해제 (`DisconnectOnQuit = true`)

---

## 설치 방법

1. 게임 폴더에 **BepInEx 5 (x64)**가 설치되어 있어야 합니다.
2. `BD2AutoVpn.dll` 파일을 아래 경로에 넣습니다.
   ```text
   <BrownDust II 설치 폴더>\BepInEx\plugins\BD2AutoVpn.dll
   ```
3. 게임을 **한 번 실행했다가 종료**하면 아래 경로에 설정 파일이 자동 생성됩니다.
   ```text
   <BrownDust II 설치 폴더>\BepInEx\config\com.bdx.autovpn.cfg
   ```
4. 아래 설정 방법 중 하나를 골라 `com.bdx.autovpn.cfg`에 입력 후 저장하고 게임을 실행합니다.

---

## 설정 방법 (`com.bdx.autovpn.cfg`)

### 방법 A: NordVPN SOCKS5 프록시 (가장 간단 · 타 앱 간섭 0%)

별도 프로그램 설치 없이 NordVPN 계정만으로 바로 동작합니다.

1. [nordaccount.com](https://my.nordaccount.com) 로그인 → **NordVPN** → 하단 **수동 설정(Set up NordVPN manually)** → **Service credentials**에서 전용 **Username / Password** 복사
   *(NordVPN 로그인 이메일이 아니라 수동 설정용 전용 아이디/비번입니다.)*
2. `com.bdx.autovpn.cfg`의 `[04. Process Proxy]`에 `ProxyUrl` 한 줄만 입력 후 저장:
   ```ini
   [04. Process Proxy]
   ProxyUrl = socks5h://복사한Username:복사한Password@los-angeles.us.socks.nordhold.net:1080
   ```
   - 사용 가능한 NordVPN 공식 SOCKS5 서버 예시(포트 `1080`):
     - 미국 서부(추천): `los-angeles.us.socks.nordhold.net`, `san-francisco.us.socks.nordhold.net`
     - 미국 기타: `us.socks.nordhold.net`, `dallas.us.socks.nordhold.net`, `new-york.us.socks.nordhold.net`
     - 유럽: `amsterdam.nl.socks.nordhold.net`, `stockholm.se.socks.nordhold.net`

---

### 방법 B: WireGuard `.conf` + `wireproxy` (가상 어댑터 없음 · 타 앱 간섭 0%)

ProtonVPN, Mullvad, 개인 서버 등의 해외(일본 등) WireGuard `.conf` 파일을 다른 앱 간섭 없이 쓰고 싶을 때 추천합니다.

1. GitHub [`pufferffish/wireproxy`](https://github.com/pufferffish/wireproxy/releases)에서 Windows용 `wireproxy.exe`를 받아 `BepInEx\plugins\` 폴더에 넣습니다.
2. `com.bdx.autovpn.cfg`의 `[04. Process Proxy]`에 `.conf` 파일 경로를 입력합니다 (`ProxyUrl`은 비워둠):
   ```ini
   [04. Process Proxy]
   WireGuardConfigPath = C:\경로\japan.conf
   ```
3. 게임 실행 시 모드가 자동으로 `127.0.0.1:18080` 로컬 프록시를 띄워 브더에만 적용하고, 인게임 진입 시 자동으로 종료합니다.

---

### 방법 C: 일반 시스템 VPN 사용 (WireGuard / Custom / Cloudflare / OpenVPN)

> 참고: 일반 시스템 VPN은 Windows 가상 네트워크 어댑터를 켜고 끄므로, 로그인하는 몇 초 동안 다른 온라인 게임 연결에 영향을 줄 수 있습니다.

`[03. Priority]`에서 원하는 순서로 `ProviderPriority`를 변경할 수 있습니다.

```ini
[03. Priority]
ProviderPriority = ProcessProxy,WireGuard,Custom,Cloudflare,OpenVPN
```

- **Custom (`[04. Custom VPN]`)**: `ConnectCommand` / `DisconnectCommand`에 원하는 CLI 명령 지정 (예: `rasdial`, Mullvad CLI 등)
- **Cloudflare WARP (`[05. Cloudflare WARP]`)**: `warp-cli.exe` 자동 탐색 *(주의: 한국에서 WARP는 보통 서울 리전으로 연결되어 한국 IP 차단이 안 풀릴 수 있음)*
- **WireGuard (`[06. WireGuard]`)**: `ConfigPath`에 `.conf` 경로 또는 `TunnelName` 지정 *(Windows 서비스 제어에 관리자 권한이 필요할 수 있음)*
- **OpenVPN (`[07. OpenVPN]`)**: `Mode = Gui` (`openvpn-gui.exe`) 또는 `Mode = Cli` (`openvpn.exe`) 지원

---

## 문제 해결 / 팁

- **동작 확인**: 게임 실행 후 `BepInEx\LogOutput.log`에서 아래 로그가 보이면 정상입니다.
  - 연결: `Connected via Process Proxy (App-Only).`
  - 해제: `[Scene] Entered 'Pack'. Scheduling VPN disconnect in 2s...` → `Disconnected Process Proxy (App-Only).`
- **인게임 설정창(F1) / 단축키 유지**: `BepInEx\config\BepInEx.cfg`에서 `HideManagerGameObject = true`로 설정하면 게임 중에도 `ConfigurationManager`(F1)와 수동 토글 단축키(`Ctrl + Shift + V`)를 사용할 수 있습니다.
- **씬 이름이 바뀐 경우**: `LogOutput.log`에 찍히는 `[Scene] Loaded: ...` 이름을 확인해 `ConnectOnScenes` / `DisconnectOnScenes`에 추가하면 됩니다.

---

## 직접 빌드하기

.NET SDK (`.NET Framework 4.7.2` 타겟팅 팩 포함)가 설치된 환경에서:

```powershell
dotnet build -c Release -p:GameDir="E:\Neowiz\Browndust2\BrownDust2_10000002"
```

빌드 결과물: `bin\Release\BD2AutoVpn.dll`

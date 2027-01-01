# RackUp — 리눅스

내 컴퓨터를 서버처럼 돌봅니다: 상태 · 켜짐과 꺼짐 기록 · 서비스 · 바로 고침 · 다른 기기에서 보기. 호스트 · 웹 페이지 · 명령줄은 Windows 판과 같은 코드(`../core/src`)이고 버전도 같습니다. 폰 앱(Android)도 그대로 씁니다.

| 받는 파일 | 누구에게 |
|---|---|
| `.deb` · `.rpm` · `.pkg.tar.zst` | **권함.** 관리 권한(시스템 서비스 켜고 끄기 등)은 꾸러미로 설치했을 때만 됩니다 |
| `RackUp-<버전>-linux-x64.AppImage` · `arm64` | 설치 없이. 실행 권한을 주고 더블 클릭 |
| `.tar.gz` | 풀어서 바로 (`./rackup`) 또는 `./install-user.sh` |

glibc 2.27 이상 (musl 은 안 됨), X11 또는 XWayland.

- **창과 웹 페이지**: 창에는 한눈에 · 오늘과 바로 고침 · 그때 보기 · 켜짐과 꺼짐 · 서비스 · 다른 기기가 있고, 나머지는 브라우저로 여는 웹 페이지에 있습니다. 인증서를 이 컴퓨터가 직접 만들기 때문에 브라우저가 처음에 한 번 경고합니다. 주소가 `127.0.0.1` 인지 보고 계속하세요.
- **처음에는 이 컴퓨터 안에서만** 통합니다(`127.0.0.1`). 다른 기기의 접속은 '다른 기기' 에서 켭니다. 방화벽(ufw · firewalld)이 켜져 있으면 직접 칠 명령을 보여 주고, RackUp 이 바꾸지는 않습니다.
- **root 로 돌지 않습니다.** 네트워크를 받는 호스트는 언제나 내 사용자로 돌고, `sudo rackup host` 는 거절합니다. 관리자 일은 데스크톱의 확인 창(polkit)을 거쳐 켜지는 도우미가 정해진 목록만 합니다. 확인 창이 없는 곳에서는 터미널에서 `sudo rackup services restart 이름` 처럼 하세요.
- **늘 켜 두기**: 설정이나 `rackup service on` 으로 내 systemd 사용자 서비스를 켭니다. 로그인 전에도 켜 두려면 `loginctl enable-linger` 를 직접 실행하세요. 서비스로 도는 호스트에서는 확인 창이 뜨지 않는 데스크톱이 있습니다.
- **켜짐 · 꺼짐 기록**: systemd 기록(시스템 기록을 읽을 수 있는 사용자일 때) → `wtmp` → RackUp 이 남긴 표시 순서로 봅니다. 정상으로 끈 기록 없이 다시 켜졌으면 '갑자기 꺼짐' 으로 적고, 까닭은 리눅스가 남기지 않으므로 모른다고 합니다.
- **재는 횟수**: 보고 있으면 1초, 아니면 15초, 배터리로 쓰면 1분마다.
- **그래픽**: NVIDIA(드라이버의 NVML)와 AMD 는 사용률 · 메모리 · 온도. Intel 은 사용률을 보통 사용자에게 알려 주지 않아 '모름' 으로 둡니다.
- **디스크 건강**: smartmontools 가 있고 관리 권한을 켰을 때만.
- **보여 주기만 하는 것**: 방화벽(ufw · firewalld) · 업데이트(apt · dnf · pacman · zypper) · 설치한 꾸러미.
- **Ruby 의 `rackup`** (ruby-rack 꾸러미)과 명령 이름이 같아 꾸러미끼리는 함께 설치되지 않습니다. 그 컴퓨터에서는 AppImage 나 tar.gz 를 쓰세요.
- **리눅스 판에 없는 것**: Now 앱 다루기, 장면 · 규칙 · 약속(자동화), 앱마다 묶어 다루기와 상한, 메모리 자동 정리와 비우기, 블루 스크린 코드, 로그인 전 서비스 설치, 창 안에서 보는 웹 페이지.

설정 · 기록: `~/.config/NAMU.LABS/RackUp` (나만 읽을 수 있음) · 창 설정 `~/.config/RackUp`.

만들기: `dotnet publish linux -c Release -r linux-x64`.

---
**English.** Looks after a computer like a server: state, on/off history, services, quick fixes, access from other devices. Same host, web page and command line as the Windows version, and the Android app works with it. Install a deb, rpm or pkg package if you want admin rights (starting and stopping system services); the AppImage works without them. Needs glibc 2.27+, X11 or XWayland. It only answers on `127.0.0.1` until you turn on access for other devices, never runs its network side as root, and asks through polkit for administrator tasks, which a helper with a fixed list carries out. The firewall, updates and installed packages are only shown. It can't be installed as a package next to Ruby's `rackup` command (ruby-rack), which has the same name: use the AppImage or tar.gz there. Not on Linux: control of the Now apps, scenes, rules and promises, program groups with limits, memory clean-up, crash codes, and the web page inside the window.

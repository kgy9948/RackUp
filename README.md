# RackUp

**내 PC 를 서버처럼 돌보는 관리 프로그램. 앱 · 웹 페이지 · 명령줄로 같은 것을 봅니다.**
**Looks after your PC like a server, from an app, a web page or the command line.**

> **[웹사이트 · Website](https://kgy9948.github.io/RackUp/)** · [다운로드 · Download](../../releases/latest) · Windows 10 · 11 (x64) · [Linux (x64 · arm64)](linux/README.md)

## 할 수 있는 일
- **한눈에**: CPU(코어별) · 메모리 · 그래픽 · 디스크 · 네트워크 · 온도, 1년까지의 그래프, 바쁜 프로그램. 조각을 옮기고 숨길 수 있음
- **오늘의 PC**: 하루를 몇 줄로. 켜져 있던 시간, 가장 바쁘고 뜨거웠던 때, 줄어든 공간, 갑자기 꺼진 앱
- **바로 고침 · 전후 비교**: 확실한 문제만 카드로 보여 주고, 적힌 그대로만 하고, 되돌림. 설치하기 전에 찍어 두면 무엇이 달라졌는지 보임
- **켜짐 · 꺼짐 기록과 달력**: 켜기 · 끄기 · 다시 시작 · 절전 · 갑자기 꺼짐(정전, 블루 스크린, 전원 단추)을 Windows 기록과 30초마다 남기는 표시로 찾아 하루 한 줄로 보여 줌. 누가 왜 껐는지도, 모르면 모른다고 말함
- **다른 PC**: RackUp 을 쓰는 다른 PC 가 켜졌는지, 꺼졌는지, 다시 시작했는지 지켜보고 알림. 꺼진 PC 는 깨우기(Wake on LAN), 여러 PC 에 한 번에 하고 결과를 한 표로. 말없이 끊기면 "꺼졌거나 네트워크가 끊겼다"고 있는 그대로 표시. 중간 서버 없음
- **Now 앱**: 이 PC 와 이어 둔 다른 PC 의 Now 앱을 보고 켜고 끄고, 앱마다의 일을 시키고, NowDock 으로 업데이트. 앱을 다루는 권한은 기기마다 PC 앞에서 따로 줌
- **자동화**: 여러 PC 의 일을 한 번에 하고 되돌리는 장면, 이럴 때 저절로 하는 규칙(횟수 제한 · 시험 · 기록), 늘 지키고 싶은 상태를 정하는 약속(지우기 · 끝내기는 못 함, 되돌리기). 처음에는 꺼져 있고, 만드는 권한은 PC 앞에서 따로 줌
- **프로그램**: 프로세스를 앱마다 묶어 아이콘 · 쓰는 양과 함께 보고, 끝내기 · 멈춤 · 절전 · 우선순위 · 코어 · CPU 와 메모리 상한, 되돌리기. 켜질 때마다 늘 지킬 것, 지켜볼 것, 30일 동안 쓴 양 (TapCare 의 PC 판)
- **메모리**: 네 단계 비우기와 앞뒤 숫자, 자동 정리, 앱마다의 상한, 새는 앱 찾기, 기록 (MemUp 의 기능)
- **프로세스 · 서비스 · 예약 작업 · 시작 프로그램**: 보고 끄고 켜기. Windows 핵심은 막아 둠
- **저장소**: 디스크 건강, 폴더별 사용량, 찌꺼기 · 큰 파일 · 같은 파일 정리, 허용한 폴더의 파일 올리기 · 받기
- **네트워크**: 어댑터 · 연결 · Wi-Fi · 핑 · 방화벽 · 공유 폴더
- **그 밖에**: 사용자와 그룹, Windows 업데이트, 이벤트 기록, 설치한 프로그램, 하드웨어, 전원 예약, 터미널(기본 꺼짐)
- **알림**: 앱 · 웹 · PingMen · 웹훅(Discord · Slack · ntfy) · 메일. 종류마다 켜고 끄기, 조용한 시간
- **그때 보기**: PC 가 꺼졌거나 느렸던 때를 고르면 앞뒤에 있었던 일을 한 줄기로. 블랙박스(처음에는 꺼짐)를 켜 두면 마지막에 바빴던 프로그램까지. 메모 남기기
- **열린 문 · 지켜볼 곳**: 어느 프로그램에 누가 닿을 수 있는지와 새로 열린 포트, 웹 사이트 · 포트 · 핑이 살아 있는지
- **조용해지면 끄기**: 지금 꺼도 되는지 살피고, 아무도 쓰지 않게 되면 끄기 · 다시 시작 · 절전
- **LABS** (처음에는 꺼짐): 고장 예보(기록의 흐름으로 어림, 추정), 연습(규칙을 지난 기록에 대 보기)
- 심플 라이트 · 심플 다크 · 자동, 한국어 · English

![그때 보기 (예시 화면) · Look back (demo)](docs/img/moment-light.png)

## 다른 기기에서 접속
처음에는 **꺼져 있습니다**. PC 의 RackUp 에서 `설정 › 연결 › 다른 기기에서 접속 받기`를 켜고, `기기와 접속 › 새 기기 연결`로 PIN 을 만드세요.
- 같은 네트워크와 Tailscale 에서 `https://주소:47600`
- 밖에서는 Tailscale 을 권합니다. 연결 코드(P2P)와 인터넷에 직접 열기(UPnP)도 있지만 따로 켜야 하고, 켜기 전에 무엇이 열리는지 알려 줍니다
- 기기마다 보기 · 운영 · 관리자, 한 번 · 횟수나 기간 · 계속. 명령 실행은 PC 앞에서만 허락
- 어떻게 지키는지, 무엇은 지키지 못하는지: [THREATS.md](THREATS.md)

## 명령줄
```
rackup                     시스템 정보
rackup top                 전체 화면 상태 · 프로세스
rackup ps | kill | services | disks | net | mem | power | apps | tasks …
rackup events power        켜짐 · 꺼짐 기록
rackup peers               다른 PC 상태 (add · wake · remove)
rackup now                 다른 Now 앱 상태 (start · quit · do · check · update · log)
rackup prog               프로그램 보기 · 다루기 · 되돌리기 · 늘 지킬 것
rackup today | fix | snap  오늘의 PC, 바로 고침, 전후 비교
rackup moment | note       그때 있었던 일, 메모
rackup doors | spots       열린 문, 지켜볼 곳
rackup power ready | quiet 지금 꺼도 되는지, 조용해지면 끄기
rackup scene | rule        장면 하기 · 되돌리기, 규칙 켜기 · 시험 · 기록
rackup host status | pin | devices | kick | open
```
모든 명령에 `--json`. 전체 목록은 `rackup help`.

## 구성
- `RackUp.exe` 창과 알림 영역 (.NET Framework 4.8, WebView2) · `rackup-core.exe` 호스트 + 웹 페이지 + 명령줄 (.NET 10 NativeAOT) · `RackUp.com` 터미널용 입구
- 만들기: `dotnet publish core -c Release -r win-x64 -o core/out/win` 다음 `dotnet build RackUp.csproj -c Release`
- 다른 Now 앱의 설명은 `core/now/<앱>.json` 한 파일씩 (상태 명령, 보여 줄 값, 할 수 있는 일). 앱을 더할 때 코드는 고치지 않음. 프로그램 옆에 같은 내용의 `rackup-apps.json` 을 두면 다시 만들지 않고도 더할 수 있음
- 다른 프로그램에서 쓰기: [API.md](API.md) (표는 `python tests/api_doc.py` 로 다시 만듦)
- 시험: `tests/` (모두 `127.0.0.1` 에서 예시 호스트와 가짜 앱으로)

---

## English
- **Overview** of CPU, memory, graphics, disks, network and temperatures with up to a year of history
- **Today**: the day in a few lines, from hours on to apps that crashed
- **Quick fixes and before/after**: only clear problems, exactly the steps shown, with undo. Take a snapshot before an install and see what changed
- **On and off history** with a calendar: start, shutdown, restart, sleep and unexpected loss (power cut, crash, held power button), with who and why when Windows recorded it
- **Other PCs**: see whether other PCs running RackUp are on, get told when they go down, restart or come back, wake them over the network, and do one thing on several of them with the results in one table. If a PC goes silent, RackUp says it cannot tell "off" from "network down"
- **Now apps** on this PC and on linked PCs: see their state, start and quit them, run each app's own actions, and update them through NowDock. Each device needs its own permission for this, given at the PC
- **Automation**: scenes that run steps on several PCs at once and can be undone, and rules that act by themselves, with limits, a test button and a log. Promises keep a state you choose, and can never delete files or end programs. Off at first, with a permission of its own
- **Programs**: processes grouped by app with icons and use; end, suspend, efficiency mode, priority, cores, CPU and memory limits, all but ending undoable. Settings applied at every start, a watch list, and use over 30 days
- **Memory**: four levels of clean-up with before and after numbers, automatic clean-up, limits per app, leak finding and history (what MemUp does)
- **Processes, services, tasks, startup apps, storage, files, network, firewall, shares, users, updates, events, programs, hardware, power**, and a terminal that is off by default
- **Alerts** in the app, on the page, through PingMen, webhooks or e-mail, each with its own switch and quiet hours
- **Look back**: pick a time when the PC went off or was slow and see everything around it, down to the busiest programs if the black box (off at first) was on. Leave notes
- **Open doors and watched addresses**: which programs can be reached by whom, new open ports, and whether a website, port or ping still answers
- **When quiet**: see whether it is fine to turn off now, or shut down, restart or sleep once nobody uses the PC
- **LABS** (off at first): early signs, which are estimates from trends, and rehearsal of rules against past records
- **Remote access is off until you turn it on at the PC.** New devices need approval and a PIN. See [THREATS.md](THREATS.md) for what is and is not protected

MIT · NAMU.LABS · kgy9948@naver.com · [X @daenamu_Labs](https://x.com/daenamu_Labs)

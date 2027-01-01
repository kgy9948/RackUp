# Changelog

## 0.11.0 (2027-01-02) — 그때 보기 · Look back
- **그때 보기** (돌보기): PC 가 꺼졌거나 느렸던 때를 고르면 그 앞뒤에 있었던 일을 한 줄기로 보여 줍니다. 그래프, 켜짐과 꺼짐, 알림, 시스템 기록의 오류, 설치한 것, 다른 PC, RackUp 이 한 일. 켜짐 · 꺼짐 기록이나 알림의 시각을 눌러도 열립니다
- **블랙박스** (처음에는 꺼짐): 1분에 한 번 바쁜 프로그램의 이름을 적어, PC 가 갑자기 꺼져도 마지막에 무엇이 바빴는지 남깁니다. 7일치만, 그 PC 안에만. 끄면 적은 것도 지웁니다
- **메모**: 부품을 바꾸거나 무엇을 설치한 날을 적어 두면 그때 보기와 오늘의 PC 에 나옵니다
- **열린 문** (네트워크): 연결을 기다리는 프로그램과 포트, 누가 닿을 수 있는지, 방화벽이 막는지, 전에 없던 것인지. 새 문이 열리면 알리기(처음에는 꺼짐)
- **지켜볼 곳** (네트워크): 웹 사이트 · 포트 · 핑으로 주소가 살아 있는지 확인하고, 끊기면 알립니다. 응답 시간, 30일의 비율, 끊긴 기록, 인증서 기한. 자동화의 규칙에서도 쓸 수 있습니다
- **지금 꺼도 될까요? · 조용해지면 끄기** (전원): 사람, 화면을 채운 프로그램, 바쁜 CPU · 디스크 · 네트워크, 공유 폴더, 원격 접속, 설치 작업을 살핍니다. 쓰지 않게 되면 1분 전에 알린 뒤 끄기 · 다시 시작 · 절전을 하고, 그사이 누가 쓰기 시작하면 그만두고 다시 기다립니다
- **알림 잠시 멈추기**: 멈춘 동안의 알림은 기록만 하고, 끝나면 몇 개였는지 한 번에 알립니다
- Windows · 리눅스 · Android 에서, 웹 페이지와 명령줄(`rackup moment · note · doors · spots · power ready · power quiet · alerts pause`)로도 됩니다. 리눅스 창에는 그때 보기 · 메모 · 블랙박스 · 조용해지면 끄기가 있고, 나머지는 웹 페이지에 있습니다
- **고침 (보안)**: 드라이브처럼 넓은 폴더를 허용한 기기가 RackUp 자신의 설정 폴더에 닿을 수 있던 것을 막았습니다. 넓은 폴더를 허용해 두었다면 꼭 업데이트하세요
- **고침 (보안)**: 로그인 전 요청과 연결 코드 중계가 보내는 글의 크기를 제한하고, 깊게 겹친 JSON 을 거절합니다. Android 앱은 SHA-256 이 맞고 RackUp 의 릴리스에 있는 파일만 업데이트로 받습니다
- **고침 (기록)**: 켤 때 기록 파일을 잠깐 읽지 못하면 켜짐 기록 · 돌보기 기록 · 쓴 양 등이 빈 것으로 바뀌던 것을 막고, 바로 앞의 사본을 남깁니다. 글을 저장하다 디스크가 끊기면 쓴 글을 옆 파일로 남깁니다
- 고침: 다른 PC 가 기다리지 않고 답하면 쉼 없이 되묻던 것. 리눅스의 찌꺼기 정리가 오래 켜 둔 tmux · X · ssh 의 통로 파일을 지울 수 있던 것. 리눅스에서 '잠금'이 되지 않던 것

---
- **Look back** (Care): pick a time when the PC went off or was slow and see everything around it in one line of events: graphs, on and off, alerts, errors from the system log, installs, other PCs, what RackUp did. Times in the on/off history and in alerts open it too
- **Black box** (off at first): writes down the busiest programs once a minute, so you know what was running last even if the PC dies. Kept for 7 days on that PC only, deleted when you turn it off
- **Notes**: write down when you changed a part or installed something. They appear in Look back and Today
- **Open doors** (Network): programs waiting for connections, who can reach them, whether the firewall blocks them, and which are new. Alerts for new doors are off at first
- **Watched addresses** (Network): checks a website, port or ping and tells you when it stops. Response time, share over 30 days, outages, certificate expiry. Rules in Automation can use it
- **Is it fine to turn off now? · When quiet** (Power): looks for people, full-screen programs, a busy CPU, disk or network, shared folders, remote sessions and installs. Once nobody uses the PC it shuts down, restarts or sleeps after a one-minute notice, and goes back to waiting if somebody returns
- **Pause alerts**: alerts are recorded meanwhile and summed up in one afterwards
- Works on Windows, Linux and Android, and from the web page and the command line (`rackup moment, note, doors, spots, power ready, power quiet, alerts pause`). The Linux window has Look back, notes, the black box and When quiet; the rest is on the web page
- **Fixed (security)**: a device allowed into a wide folder, such as a whole drive, could reach RackUp's own settings folder. If you allow such a folder, please update
- **Fixed (security)**: limits on the size of requests before sign-in and of messages from the connection-code relay, and deeply nested JSON is refused. The Android app only takes updates with a matching SHA-256 from RackUp's own releases
- **Fixed (records)**: if a record file could not be read for a moment at start, the on/off history, care records, use and others were replaced with empty ones. That no longer happens, and a last good copy is kept. If the disk fails while saving a text, what you wrote stays in a file next to it
- Fixed: asking another PC without a pause when it answers at once. Linux clean-up could remove socket files of long-running tmux, X and ssh. Lock did not work on Linux

## 0.10.3-2 (리눅스 파일만 다시 · Linux files only, 2026-12-27)
- **켤 때 나오는 로고에 흰 줄이 뒤엉켜 보이던 것을 고쳤습니다**
- **KDE Plasma 의 작업 표시줄과 앱 메뉴에 아이콘이 비어 보이던 것을 고쳤습니다.** 한 번 켜면 이미 있던 메뉴 항목도 고쳐집니다
- 글자 칸에 커서가 있는 동안 CPU 를 2% 쯤 쓰던 것을 고쳤습니다. 한글 입력기(ibus · fcitx)를 데스크톱이 알려 주지 않아도 찾습니다
- 0.10.3 의 리눅스 파일을 바꿔 올린 것이라 먼저 받은 것은 스스로 알아채지 못합니다. 새 NowDock L 이 업데이트로 보여 주고, 아니면 한 번 직접 받아 주세요. rpm 은 `sudo dnf install ./파일.rpm`

---
- **The logo at start is no longer a tangle of white lines**
- **The icon no longer stays empty in the KDE Plasma task bar and app menu.** Opening the app once also repairs the existing menu entry
- A window with the cursor in a text box no longer uses about 2% CPU. The input method (ibus, fcitx) is found even if the desktop does not announce it
- The Linux files of 0.10.3 were replaced, which an earlier download cannot notice. The new NowDock L shows it as an update; otherwise please download it once. For the rpm: `sudo dnf install ./file.rpm`

## 0.10.3 (2026-12-26) — Android 개발자 확인 안내 · Android developer verification notice
- **Android 0.10.3**: 앱을 켜면 Google 의 'Android 개발자 확인' 제도를 알려 주는 안내가 나옵니다. 이번만 닫기 · 다음 업데이트까지 닫기 · 평생 보지 않기 중에서 고르고, 설정에서 다시 볼 수 있습니다
- '고장 예보'(실험실)가 오전에는 모은 날을 하루 적게 세던 것을 고쳤습니다. 지난 시간이 아니라 날짜로 셉니다
- Android: 테마나 글자 크기를 바꾸면 파일 화면이 폴더 목록 맨 앞으로 돌아가던 것을 고쳤습니다

- **리눅스 판 (첫 판)**: 한눈에 · 오늘과 바로 고침 · 켜짐과 꺼짐 기록 · 서비스 · 다른 기기, 그리고 같은 웹 페이지 · 명령줄 · 폰 앱. AppImage · deb · rpm · pkg · tar.gz (x64 · arm64). 네트워크를 받는 쪽은 root 로 돌지 않고, 관리자 일은 polkit 확인을 거친 도우미가 정해진 것만 합니다
- 리눅스 판에 없는 것: Now 앱 다루기, 장면 · 규칙 · 약속, 앱마다 묶어 다루기와 상한, 메모리 자동 정리와 비우기, 블루 스크린 코드, 창 안의 웹 페이지(브라우저로 엽니다). 방화벽 · 업데이트 · 꾸러미는 보여 주기만 합니다

---
- **Android 0.10.3**: A notice about Google's Android developer verification appears when the app opens. Close it once, until the next update or for good; Settings can bring it back
- 'Early signs' (Labs) counted one day too few before noon. It counts dates now, not elapsed hours
- Android: after a change of theme or letter size, the Files page stays in the folder you had open
- **Linux version (first)**: overview, today and fixes, on/off history, services, other devices, and the same web page, command line and phone app. AppImage, deb, rpm, pkg and tar.gz (x64, arm64). The network side never runs as root; administrator tasks go through a polkit prompt to a helper with a fixed list
- Not on Linux: control of the Now apps, scenes, rules and promises, program groups with limits, memory clean-up, crash codes, the web page inside the window (it opens in the browser). The firewall, updates and packages are only shown

## 0.10.2 (2026-12-25) — 잃지 않기 · Nothing lost
**설정과 접속**
- 전원이 나가거나 다른 프로그램이 잡고 있어 설정 파일을 읽지 못하면 빈 설정으로 시작해 기억한 기기 · 계정 · 규칙 · 다른 PC 목록을 모두 덮어쓰던 문제를 고쳤습니다. 깨진 파일은 바로 앞의 것으로 되살리고 알려 줍니다
- 정한 포트를 다른 프로그램이 쓰고 있어도 앱에서 화면이 열립니다. 까닭을 알려 주고, 포트를 바꾸거나 자리가 나면 저절로 돌아옵니다. 쓸 수 없는 포트로는 바뀌지 않습니다
- 포트를 바꾸면 열려 있던 화면과 폰 앱이 새 포트로 따라옵니다
- Windows 방화벽이 정말 막고 있는지 봅니다. 예전 포트의 규칙, 막는 규칙, '공용' 네트워크를 구별해 알려 줍니다. 막힌 기기의 브라우저는 까닭 없이 기다리기만 하던 경우입니다
- 저장하지 못한 설정을 저장했다고 하지 않습니다. 맞지 않는 값은 말없이 버리지 않고 까닭을 알려 줍니다
- 브라우저의 탭 여러 개로 함께 들어오면 한 탭만 되고 정한 횟수도 탭 수만큼 줄던 문제를 고쳤습니다
- 답이 없는 PC 를 끝없이 기다리지 않고 알려 준 뒤 다시 시도합니다

**파일**
- 한국어 Windows 의 옛 글 파일(CP949)이나 UTF-16 파일을 고쳐 저장하면 글자가 깨지던 문제를 고쳤습니다. 글자 방식과 줄 끝을 그대로 지키고, 저장하다 꺼져도 옛 파일이 남습니다
- 휴지통에 들어가지 않는 파일을 말없이 완전히 지우던 문제를 고쳤습니다. 지우지 않고 다시 묻습니다
- 두 기기가 같은 이름의 파일을 함께 올리면 내용이 섞이던 문제를 고쳤습니다. 끊겨도 이어서 올립니다 (폰 앱도)
- 드라이브 전체(D:\)를 허용하면 열리지 않던 문제를 고쳤습니다
- 폴더를 다른 드라이브로 옮길 때 안의 링크가 사라지거나 반만 옮겨지던 문제를 고쳤습니다
- 쓰던 글은 창 옆을 누르거나 접속이 끝나도 사라지지 않습니다
- 같은 파일 정리에서, 남기려던 것이 그사이에 바뀌거나 없어졌으면 지우지 않습니다. 찌꺼기 정리는 방금 풀린 파일과 새 폴더를 건드리지 않습니다

**안전**
- 일회용 코드의 열쇠를 읽을 수 없게 되면 암호만으로 들어와지던 문제를 고쳤습니다
- 멀리 있는 관리자가 자기보다 권한이 많은 계정의 암호를 바꿀 수 없습니다. 이미 있는 이름으로 계정을 만들면 덮어쓰지 않습니다
- RackUp 자신의 설정과 프로그램 폴더는 파일 화면에서 열리지 않습니다

**그 밖에**
- 서비스를 다시 시작하다 실패하면 함께 멈춘 다른 서비스를 도로 켭니다
- 직접 넣은 인증서의 기한이 2주 안으로 남으면 알려 줍니다
- 켜진 직후 네트워크가 없어 보내지 못한 알림(갑자기 꺼짐)을 다시 보냅니다
- 작업 관리자에서 끈 자동 실행이 켜져 있다고 보이던 것, 제거 프로그램이 실패해도 시작했다고만 하던 것, 갑자기 꺼진 뒤 기록이 바뀌었다고 나오던 것을 고쳤습니다

---
**Settings and access**
- If a settings file could not be read, after a power cut or because another program held it, RackUp started empty and then saved that over your devices, accounts, rules and other PCs. A damaged file is now replaced by the last good copy, and you are told
- If another program uses the port, the app still opens its page, says why, and lets you change the port. It goes back by itself once the port is free. A port that cannot be used is refused
- When the port changes, open pages and the phone app follow
- RackUp now checks whether Windows Firewall really lets devices in: rules for an old port, blocking rules and "Public" networks are told apart. In those cases the browser on the other device just kept waiting
- Settings that could not be saved are no longer reported as saved, and values that do not fit are refused with a reason
- Signing in with several browser tabs at once left all but one broken and used up one visit per tab
- A PC that does not answer is no longer waited for without end

**Files**
- Editing old Korean text files (CP949) or UTF-16 files broke their letters. Encoding and line ends now stay as they were, and the old file survives if the PC stops while saving
- Files that cannot go to the Recycle Bin were silently deleted for good. They are now kept, and you are asked
- Two devices uploading a file of the same name no longer mix their contents. Uploads continue after a dropped connection, also on the phone
- Allowing a whole drive (D:\) now works
- Moving a folder to another drive no longer drops links inside or leaves half of it
- Text you are editing is not lost by a click beside it or an ended session
- Duplicates are not deleted if the copy you keep has changed or gone since the scan. Junk clean-up leaves files unpacked just now and new folders alone

**Security**
- An account whose one-time code key could not be read was let in with the password alone. It is now refused
- A remote admin cannot change the password of an account with more permissions, and adding an account does not overwrite one of the same name
- The file page never opens RackUp's own settings and program folders

**Other**
- If restarting a service fails, the services stopped with it are started again
- You are told two weeks before a certificate of your own expires
- Alerts that could not be sent because the network was not up yet are sent again
- Fixed: autostart turned off in Task Manager was shown as on, a failed uninstall was shown as started, and the log was called altered after a power cut

## 0.10.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- RackUp 창과 다른 PC 를 보는 창이 최대화 · 최소화에서 돌아올 때마다 아래로 길어지던 문제를 고쳤습니다
- 앱 안에서 업데이트하면 지금 쓰는 RackUp 이 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다 (PC)

---
- The RackUp window and the windows for other PCs no longer stretch downwards each time they come back from maximised or minimised
- Updating from inside the app now replaces the RackUp you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old (PC)

## 0.10.0 (2026-12-25) — 돌보기 · Care
- **오늘의 PC**: 하루를 몇 줄로 봅니다. 켜져 있던 시간, 가장 바쁘고 뜨거웠던 때, 줄어든 공간, 갑자기 꺼진 앱. 한눈에 화면 맨 앞에도 나오고, 6일 전까지 넘겨 볼 수 있습니다
- **바로 고침**: 멈춰 있는 서비스, 없는 파일을 켜려는 시작 프로그램처럼 확실한 것만 카드로 보여 줍니다. 무엇을 할지 먼저 보여 주고 그대로만 하며, 한 일은 되돌립니다. 지울 것을 고르는 일은 맡기지 않습니다
- **전후 비교**: 무엇을 설치하기 전에 찍어 두면 프로그램 · 시작 프로그램 · 서비스 · 예약 작업 · 방화벽 · 드라이버 · 남은 공간 가운데 무엇이 달라졌는지 보입니다
- **약속** (자동화): "C: 에 늘 20 GB 넘게"처럼 지키고 싶은 상태를 정하면 지켜지는지 보고, 깨지면 정한 일을 합니다. 파일을 지우거나 프로그램을 끝내는 일은 넣을 수 없고, 한 시간에 몇 번까지만 하며, 기록이 남고 되돌릴 수 있습니다
- **여러 PC 한 번에** (다른 PC): 고른 PC 들에 같은 일을 하고 결과를 한 표로 봅니다. 다른 PC 에서는 이을 때 준 권한만큼만 됩니다. 폰에서도 됩니다
- **켜짐 달력** (전원): 날마다 얼마나 켜져 있었는지, 갑자기 꺼진 날은 언제인지 달력으로 봅니다
- **LABS · 고장 예보**: 남은 공간, 디스크, 온도의 흐름으로 앞일을 어림합니다. 추정이라 맞지 않을 수 있고, 무엇을 보고 셌는지 함께 적습니다. 일주일치가 모여야 보입니다
- **LABS · 연습**: 규칙과 약속을 지난 기록에 대 보고 언제 움직였을지 셉니다. 아무 일도 하지 않습니다
- 명령줄: `rackup today` · `fix` · `snap` · `promise`
- 0.9.x 의 PC 나 폰과 그대로 이어집니다. 옛 판에 없는 화면은 나오지 않습니다

---
- **Today**: the day in a few lines. Hours on, the busiest and hottest moments, space lost, apps that crashed. It is also the first tile on the overview, and you can go back six days
- **Quick fixes**: only clear cases, such as a stopped service or a startup entry whose file is gone. It shows what it will do, does exactly that, and can undo it. It never picks things to delete for you
- **Before and after**: take a snapshot before you install something, then see what changed in programs, startup apps, services, tasks, firewall rules, drivers and free space
- **Promises** (Automation): say what should always be true, such as "more than 20 GB free on C:". RackUp watches it and does what you chose when it is not. A promise cannot delete files or end programs, acts only so many times an hour, is logged and can be undone
- **Several PCs at once** (Other PCs): one action on every PC you pick, with the results in one table. On other PCs it can only do what the link allows. Also on the phone
- **Calendar** (Power): how long the PC was on each day, and the days it went off unexpectedly
- **LABS · Early signs**: estimates from trends in free space, drives and temperature. They can be wrong, and each one says what it is based on. Needs a week of readings
- **LABS · Rehearsal**: holds a rule or promise against past records to show when it would have acted. It does nothing
- Command line: `rackup today`, `fix`, `snap`, `promise`
- Works with PCs and phones on 0.9.x as before. Pages an older version does not have are hidden

## 0.9.5 (2026-12-25) — 첫 공개 · First public version
- 누구나 받을 수 있는 첫 버전입니다. 설정 · 기록 · 연결한 기기는 그대로 이어집니다
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트, 폰 포함): 끄면 새 버전으로 바꾸기만 하고 앱을 다시 열지 않습니다. 폰이 막으면 알림으로 알려 드립니다

---
- The first version anyone can download. Settings, records and connected devices stay as they are
- **Reopen after updating** (Settings › Updates, also on the phone): when off, it only installs the new version and does not open the app again. If the phone blocks it, you get a notification

## 0.9.4 (2026-12-25) — 새 아이콘과 색, 다른 앱의 새 이름 · New icon and colour, new names of our other apps
- 새 아이콘과 새 시작 애니메이션, 새 포인트 색. 설정과 연결한 기기는 그대로 이어집니다
- **Now 앱의 새 이름을 압니다**: MemUp (MemNow), SyncPier (SNCNow), Rewynd (ReNow), NowDock (LauncherNow) 등. 아직 옛 이름으로 설치된 앱도 그대로 보이고, 정해 둔 장면 · 규칙 · 권한도 바뀌지 않습니다

---
- New icon, new startup animation and a new accent colour. Settings and linked devices stay as they are
- **Knows the new names of the Now apps**: MemUp (MemNow), SyncPier (SNCNow), Rewynd (ReNow), NowDock (LauncherNow) and the others. Apps still installed under the old name keep working, and your scenes, rules and permissions do not change

## Android 0.9.1 (2026-12-24) — 이 기기와 PC 의 새 화면 · This device and the new PC pages
- **이 기기**: 휴대폰 · 태블릿 자체를 봅니다. 앱 목록, 실행 중, 메모리, 쓴 시간 · 데이터 · 배터리, 시작할 때 스스로 켜지는 앱
- **Shizuku 가 있으면** 앱을 바로 멈추고, 뒤에서 못 돌게 막고, 얼리고, 쉬는 앱을 치우고, 앱마다 쓰는 메모리 · CPU · 배터리를 봅니다. 없어도 쓸 수 있고, Android 가 막아 둔 일은 그렇다고 적었습니다
- **PC 의 프로그램** (PC 0.9.3 부터): 앱마다 묶어 닫기 · 끝내기 · 멈추기 · 상한, 되돌리기, 늘 지킬 것, 지켜볼 것, 쓴 양
- **장면과 규칙** (PC 0.9.2 부터): 실행, 되돌리기, 켜고 끄기, 간단히 만들고 고치기, 기록
- **PC 의 메모리** (PC 0.9.2 부터): 비우기, 자동 정리, 새는 앱, 기록
- PC 가 옛 판이면 없는 화면은 나오지 않습니다. PC 에서 바꾼 권한도 앱을 열 때 바로 맞춥니다
- 아직 없는 것: 연결 코드(P2P)로 연결하기, PC 에서 이 휴대폰 보기

---
- **This device**: the phone or tablet itself. Apps, what is running, memory, time, data and battery use, and apps that start by themselves
- **With Shizuku** you can stop, restrict and freeze apps, clear resting apps and see memory, CPU and battery per app. It is optional, and the app says plainly what Android does not allow
- **Programs on the PC** (PC 0.9.3 or later): grouped by app, with close, end, suspend, limits, undo, standing settings, a watch list and use
- **Scenes and rules** (PC 0.9.2 or later): run, undo, turn on and off, a simple editor, history
- **Memory of the PC** (PC 0.9.2 or later): free memory, automatic clean-up, leaks, history
- Pages an older PC does not have are hidden. Permissions changed on the PC are picked up when the app opens
- Not there yet: connecting with a connection code (P2P), and seeing this phone from the PC

## Android 0.9.0 (2026-12-24) — 첫 시험판 · First test build
- **내 PC 들을 휴대폰에서**: 켜짐 · 꺼짐 · 다시 시작 · 절전을 한 목록에서 봅니다. 대답이 없을 때는 꺼진 것인지 네트워크가 끊긴 것인지 아는 만큼만 말합니다
- **안전한 짝짓기**: PC 의 QR 을 비추거나 주소와 PIN 을 넣습니다. 등록한 인증서와 다르면 아무것도 보내지 않고 크게 알립니다
- **손가락에 맞춘 화면**: 한눈에, 프로세스, 서비스, 저장소, 전원과 켜짐 기록, 이벤트, Now 앱, 파일, 터미널. 태블릿에서는 목록과 내용이 나란히 나옵니다
- **깨우기**: 같은 네트워크에서 직접, 또는 켜져 있는 다른 PC 를 거쳐 신호를 보냅니다
- **알림**: 앱을 닫아 두면 15분 · 30분 · 1시간마다 확인합니다. 배터리를 아끼려고 늘 연결해 두지 않아 바로 오지는 않습니다
- **위젯과 빠른 설정 타일**: 상태를 보고 바로 깨웁니다. 앱을 열 때 화면 잠금 확인을 켤 수 있습니다
- 아직 없는 것: 연결 코드(P2P)로 연결하기, 이 휴대폰 자체를 관리하는 화면

---
- **Your PCs on the phone**: on, off, restarting and asleep in one list. When a PC does not answer, the app only says what it can really know
- **Safe pairing**: scan the PC's QR, or enter its address and a PIN. If the certificate is not the registered one, nothing is sent and you are warned
- **Pages made for fingers**: overview, processes, services, storage, power and on/off history, events, Now apps, files and a terminal. Tablets show the list and the page side by side
- **Wake up**: sends the signal directly on the same network, or through another PC that is on
- **Alerts**: checked every 15, 30 or 60 minutes while the app is closed. To save battery it does not stay connected, so they are not instant
- **Widgets and a quick settings tile**: see the state and wake the PC. The app can ask for the screen lock when it opens
- Not there yet: connecting with a connection code (P2P), and managing the phone itself

## 0.9.3 (2026-12-24) — 프로그램 · Programs
- **프로세스를 앱마다 묶어** 아이콘과 함께 보여 줍니다. CPU · 메모리 · 디스크 · 그래픽과 열린 연결 수, 창이 있는 것 · 뒤에서 도는 것 · Windows 의 것을 나눠 봅니다
- **한 번에 다루기**: 닫기, 끝내기, 잠시 멈춤, 절전으로 돌리기, 우선순위, 쓸 코어, CPU 상한, 메모리 상한. 끝내기 말고는 모두 바꾸기 전으로 되돌릴 수 있습니다
- **늘 지킬 것**: 그 프로그램이 켜질 때마다 저절로 겁니다. 아예 켜지지 못하게 막을 수도 있습니다. 빼면 원래대로 돌려놓습니다
- **지켜볼 것**: 꺼지거나, 켜지거나, CPU · 메모리를 많이 쓰면 알려 줍니다
- **쓴 양**: 어느 프로그램이 CPU · 디스크 · 메모리를 얼마나 썼는지 30일 동안 적습니다 (처음에는 꺼짐, 그 PC 안에만)
- 규칙과 장면에 **프로그램 다루기**와 '프로그램이 CPU · 메모리를 많이 쓰면'이 들어갔습니다
- 이어 둔 **다른 PC 의 프로그램**도 같은 화면에서 다룹니다
- **'프로그램 다루기' 권한**이 따로 있습니다. PC 앞에서 허락한 기기만 할 수 있고, Windows 핵심은 누구도 손댈 수 없습니다
- 명령줄 `rackup prog`
- 고침: 기기 설정에서 '저절로 하는 일' 권한을 바꿔도 저장되지 않던 일

---
- **Processes are grouped by program**, with icons and CPU, memory, disk and graphics use and open connections. See programs with a window, background ones and parts of Windows separately
- **Act on a whole program**: close, end, suspend, efficiency mode, priority, cores, CPU limit, memory limit. Everything except ending can be undone to exactly what it was
- **Always**: settings applied each time a program starts, or do not let it run at all. Removing one puts things back
- **Watch list**: tells you when a program closes, starts, or uses a lot of CPU or memory
- **Use**: CPU, disk and memory per program for 30 days (off at first, kept on that PC only)
- Rules and scenes can **manage programs** and react when one uses a lot of CPU or memory
- **Programs on linked PCs** are managed from the same page
- **A separate “manage programs” permission**, given at the PC only. Windows core processes can never be touched
- Command line: `rackup prog`
- Fixed: changing the automation permission of a remembered device was not saved

## 0.9.2 (2026-12-24) — 자동화와 메모리 · Automation and memory
- **장면**: 자주 함께 하는 일을 묶어 한 번에 합니다. 이어 둔 다른 PC 의 앱도 넣을 수 있고, 이미 그 상태인 것은 건너뛰며, 바꾼 것만 거꾸로 되돌립니다. 한눈에 화면에 단추로 둘 수 있습니다
- **규칙**: 앱이 꺼지거나 상태가 바뀔 때, 다른 프로그램 · 서비스 · 드라이브 · 메모리 · CPU, 다른 PC 가 켜지고 꺼질 때, 정한 시각에 저절로 합니다. 시험 단추와 기록이 있고, 되풀이되면 스스로 쉬면서 알려 줍니다
- **메모리 페이지**가 MemNow 의 일을 이어받았습니다: 네 단계 비우기와 앞뒤 숫자, 자동 정리(최적 · 효율 · 극한 · 직접), 게임 · 자리 비움 · 최소화한 앱, 앱마다의 상한, 새는 앱 찾기, 곧 찰 것 같을 때 알림, 되돌릴 수 있는 Windows 설정, 표로 저장
- **비워도 소용이 없으면 뜸하게** 합니다. MemNow 가 함께 있으면 누가 맡을지 한 번 묻고 하나만 합니다
- 알림 영역 아이콘에 메모리 사용률 보이기, 메모리 비우기 단축키 (앱 설정, 처음에는 꺼짐)
- **'자동화' 권한**이 따로 있습니다. 규칙 · 장면 · 자동 정리를 정하는 것은 PC 앞에서 허락한 기기만 할 수 있습니다
- 명령줄 `rackup scene` · `rackup rule` · `rackup mem auto|clean|leaks|limit|skip|history`, 다른 프로그램을 위한 [API.md](API.md)
- 고침: 앱에 상태를 묻는 순간을 앱이 켜진 것으로 잘못 보던 일, 예시 화면이 진짜 다운로드 폴더의 주소를 보여 주던 일

---
- **Scenes** bundle steps and run them at once, also on linked PCs. Steps that are already done are skipped, and Undo takes back only what was changed. Keep them as buttons on the overview
- **Rules** act by themselves when an app closes or reports something, when a program, service, drive, memory or CPU needs attention, when another PC goes on or off, or at a set time. They have a test button and a log, and pause and tell you when something keeps repeating
- **The memory page took over MemNow's work**: four levels of clean-up with honest before and after numbers, automatic clean-up (light, balanced, strong, custom), games, idle time and minimised apps, limits per app, leak finding, early warnings, reversible Windows settings, export as a table
- **It backs off when cleaning gains nothing.** If MemNow is installed too, RackUp asks once who does it, and only one of them does
- Memory use on the tray icon and a shortcut to free memory (app settings, off at first)
- **A separate “automation” permission**: only devices allowed at the PC may set up rules, scenes or automatic clean-up
- Command line: `rackup scene`, `rackup rule`, `rackup mem auto|clean|leaks|limit|skip|history`; [API.md](API.md) for other programs
- Fixed: asking an app for its state could briefly look like the app had started; demo mode showed the real Downloads path

## 0.9.1 (2026-12-24) — Now 앱 연동 · Now apps
- **Now 앱 페이지**: 설치한 Now 앱을 스스로 찾아 켜짐 · CPU · 메모리 · 연결 수와 앱마다의 상태(서버, 다음 알람, 방화벽, 스트리밍 …)를 보여 줍니다
- **앱 다루기**: 켜기, 저장하고 끄기, 다시 켜기, 로그인할 때 켜기, 앱마다의 일. 되돌릴 수 있는 일은 바로 되돌리기 단추가 나옵니다. 강제로 끄기는 보통 방법이 안 될 때만 나옵니다
- **업데이트와 설치**는 LauncherNow 에 맡깁니다. 확인, 한 번 묻기, 결과까지 이 화면에서 끝납니다
- **다른 PC 의 앱도 한 화면에서**: PIN 으로 이어 두면 한눈에 화면과 Now 앱 페이지에 함께 나옵니다
- **한눈에 화면**에 고른 앱과 자주 쓰는 일을 단추로 둘 수 있고, 켜짐 · 꺼짐 · 상태가 바뀐 일은 기록에 남습니다
- **권한이 따로 있습니다**: 앱을 다루려면 PC 앞에서 기기마다 허락해야 합니다. 파일 이름이나 사용자 이름 같은 개인 정보는 그 PC 에서 허락하기 전에는 다른 기기에 보이지 않습니다
- 명령줄 `rackup now` (list · show · start · quit · restart · do · check · update · log · events)
- 고침: 켜지는 순간에 앱이 빈 인증서 지문을 받아 자기 PC 의 화면을 한 번 거절하던 것

---
- **Now apps page**: finds the installed Now apps by itself and shows whether they run, their CPU, memory and connections, plus each app's own state (server, next alarm, firewall, streaming and more)
- **App control**: start, save and quit, restart, start at sign-in, and each app's own actions. Actions that can be undone show an Undo button. Force close only appears when a normal quit did not work
- **Updates and installs** go through LauncherNow: check, one question, and the result on the same page
- **Apps of your other PCs on one screen**: link a PC with a PIN and its apps join the overview and the Now apps page
- **On the overview** you can keep chosen apps and favourite actions as buttons. Starts, stops and state changes are kept in the history
- **A permission of its own**: controlling apps must be allowed per device at the PC. Private details such as file or user names stay hidden from other devices until allowed on that PC
- Command line: `rackup now` (list, show, start, quit, restart, do, check, update, log, events)
- Fixed: right after starting, the app could receive an empty certificate fingerprint and refuse its own page once

## 0.9.0 (2026-12-24) — 첫 시험판 · First test build
- **내 PC 를 한 화면에서**: 상태 그래프, 프로세스, 서비스, 저장소, 네트워크, 사용자, 업데이트, 이벤트 기록, 전원까지 앱과 웹 페이지에서 똑같이 봅니다
- **켜짐 · 꺼짐 기록**: 언제 켜지고 꺼지고 다시 시작했는지, 정전이나 블루 스크린으로 갑자기 꺼졌는지 하루 한 줄로 보여 줍니다
- **다른 PC 지켜보기**: RackUp 을 쓰는 다른 PC 가 꺼지거나 다시 켜지면 알려 주고, 꺼진 PC 를 깨울 수 있습니다
- **원격 접속은 꺼진 채로 시작**: PC 앞에서 켜야만 열리고, 새 기기는 허용과 PIN 이 필요합니다
- **명령줄**: `rackup` 은 시스템 정보, `rackup top` 은 전체 화면 상태를 보여 줍니다. 모든 명령에 `--json`

---
- **Your PC on one screen**: live graphs, processes, services, storage, network, users, updates, event log and power, the same in the app and on the web page
- **On and off history**: when the PC started, shut down or restarted, and when it lost power or crashed, one line per day
- **Watching other PCs**: get told when another PC running RackUp goes down or comes back, and wake it when it is off
- **Remote access starts turned off**: it can only be opened at the PC, and new devices need approval and a PIN
- **Command line**: `rackup` shows system information, `rackup top` a full-screen monitor. Every command takes `--json`

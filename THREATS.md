# 위협과 방어 · Threats

RackUp 은 PC 를 멀리서 관리하는 프로그램이라, 뚫리면 PC 를 통째로 내주는 것과 같습니다. 이 문서는 공격하는 쪽에서 본 길과 막는 방법, 그리고 **막지 못하는 것**을 적습니다.
*English summary at the end.*

> **리눅스 판에서 다른 점** · 네트워크를 받는 호스트는 언제나 보통 사용자로 돌고 root 로는 켜지지 않습니다(시스템 서비스로 설치하는 길이 없음). · 관리 권한 도우미는 `pkexec`(polkit)로만 켜지고, RackUp 파일과 그 위 폴더를 모두 root 만 바꿀 수 있을 때(꾸러미 설치)만 허용합니다. 도우미는 부른 쪽의 사용자 · 프로세스 · 실행 파일을 커널이 알려 주는 값(`SO_PEERCRED`)으로 확인하고, 같은 고정 목록만 받습니다. · 이 PC 안의 통로는 `$XDG_RUNTIME_DIR`(나만 들어가는 폴더)의 소켓이고 양쪽이 상대를 확인합니다. · 방화벽 · 업데이트 · 꾸러미는 바꾸지 않습니다. · 비밀(인증서 열쇠 등)은 나만 읽는 파일의 열쇠로 잠급니다. Windows 의 DPAPI 와 달리 **같은 사용자로 도는 나쁜 프로그램은 막지 못합니다.**

## 처음 상태
- 원격 접속 · 인터넷 문 · UPnP · 연결 코드 · 터미널 · Windows 서비스 · 방화벽 규칙은 모두 **꺼져 있거나 없습니다**. 웹 서버는 `127.0.0.1` 에서만 듣습니다 (시험: `netstat` 으로 확인).
- 이 가운데 무엇이든 **PC 앞에서만** 켤 수 있습니다. 원격 관리자도 못 켭니다.
- 스스로 인터넷에 연결하지 않습니다. 예외는 사용자가 켠 것뿐입니다: 연결 코드(공개 MQTT 중계와 STUN), 웹훅 · 메일 알림, Windows 업데이트 확인.

## 길마다
| 공격 | 막는 방법 |
|---|---|
| **PIN 맞히기** | 6자리, 5분, 한 번만. 5번 틀리면 PIN 이 사라짐. 주소마다 3번째부터 5초 · 10초 · 20초 … 1시간까지 기다림 (IPv6 은 /64 단위). 인터넷 문은 전체 합계로도 늦춤 |
| **암호 맞히기** | 10자 이상, PBKDF2-SHA256 60만 번, 없는 계정도 같은 시간. 일회용 코드(TOTP)는 한 번만 통하고, 그 열쇠를 읽을 수 없게 되면 암호만으로 들이지 않고 거절함. 인터넷에서 쓸 때는 꼭 켜라고 안내 |
| **허용을 잘못 누르게 하기** | 요청 창에 이름 · 주소 · 확인 번호가 나오고, 허용해도 그 기기에서 PIN 을 넣어야 들어옴. 인터넷 문으로는 요청 자체를 못 보냄. 한 곳에서 잇달아 보내면 거절 |
| **중간에서 가로채기** | HTTPS 만. 인증서는 PC 가 직접 만들고, 앱은 등록한 지문(SHA-256)과 다르면 열지 않음. 브라우저는 첫 접속 때 경고가 나오므로 지문을 PC 화면과 비교해야 함 |
| **다른 웹 사이트가 몰래 요청** | 출처(Origin · Sec-Fetch-Site) 검사, CSRF 값, SameSite=Strict · HttpOnly 쿠키. 아는 이름이나 IP 로 온 것만 받음(DNS rebinding). CSP 로 밖의 스크립트 · 연결 금지 |
| **훔친 세션** | 네트워크 종류가 바뀌면 안 통함. 가만히 두면 30분, 길어도 12시간. 목록에서 끊기 · 모두 끊기. 기기 토큰은 해시만 저장 |
| **원격 관리자 권한을 얻은 공격자** | 자기에게 없는 권한을 가진 계정의 암호나 일회용 코드는 바꿀 수 없음. 명령 실행(터미널 · 새 프로그램 · 새 예약 작업)은 역할과 다른 별도 허락이고 PC 앞에서만 줌. 연결 · 인증 규칙 · 허용 폴더 · 꺼 둔 기능 다시 켜기도 PC 앞에서만. 밖에서는 위험한 일마다 암호를 다시 물음(계정이 있을 때). Windows 핵심 프로세스 · 서비스는 거절 |
| **폴더 빠져나가기** | 절대 경로를 받지 않음. `..` · `:` · 장치 이름 · 끝의 점 거절, 링크가 밖을 가리키면 거절, 연 파일의 실제 위치를 다시 확인 |
| **RackUp 자신의 파일** | 드라이브 전체를 허용했어도 RackUp 의 설정 폴더(암호 해시 · 인증서 · 기록)와 프로그램 폴더는 파일 화면에서 열리지 않음. 링크를 따라간 진짜 자리로도 견주고, 그 폴더를 품은 위 폴더는 옮기기 · 베끼기 · 이름 바꾸기 · 지우기를 거절 |
| **블랙박스로 엿보기** | 처음에는 꺼져 있고, 켜기는 '프로그램' 권한이 있는 관리자만. 프로그램 이름과 쓴 양만(창 제목 · 내용 없음), 7일, 그 PC 안에만. 보기 권한으로는 이름이 나오지 않고, 끄면 지움 |
| **지켜볼 곳으로 안쪽 두드리기** | 더하기는 관리자만, 40곳까지, 1분에 한 번까지. http · https · 포트 · 핑만 되고, 답의 내용은 읽지도 보여 주지도 않음(됐는지 · 걸린 시간 · 오류 번호만). 쿠키와 암호를 보내지 않음 |
| **조용해지면 끄기** | 운영 이상의 접속이 확인한 뒤에만. 예약은 하나뿐이고 1분 예고 뒤에 하며, 누가 쓰기 시작하면 취소됨. 프로그램을 강제로 닫지 않음. RackUp 이 다시 켜지면 사라짐 |
| **큰 글 · 깊은 글로 멈추게 하기** | 로그인 전 요청은 16 KB, 중계가 보낸 글은 64 KB 까지. JSON 은 32겹까지만 |
| **지운 것이 사라지기** | 휴지통에 들어갈 수 없는 것(너무 큼 · 휴지통이 없는 드라이브)은 지우지 않고 알려 주며, 완전히 지우는 것은 다시 물어본 뒤에만 |
| **연결 코드(P2P)** | 코드 120비트. 중계는 해시된 방 이름과 AES-256-GCM 암호문만 봄. 연결마다 새 키, 되풀이 방지. 통로는 웹 문 하나에만 이어지고, 그 뒤에 TLS 와 로그인이 또 있음. 인증 없는 접속은 절대 안 됨 |
| **앱의 한 번짜리 표** | 192비트, 30초, 한 번, 이 PC 안에서만. 주소창에서 바로 지움 |
| **관리 권한 도우미** | 정해진 일 목록만 받고 "아무 명령이나"는 없음. 파이프는 무작위 이름 + 같은 사용자만 + 상대 실행 파일 확인. 사용자 영역에 적힌 제거 명령은 관리자로 실행하지 않음. 사용자 폴더에 쓰지 않음. 30분 안 쓰면 꺼짐 |
| **Windows 서비스** | 네트워크를 받는 쪽은 권한이 거의 없는 LocalService, 관리 일은 네트워크를 안 받는 도우미가 맡음. 실행 파일과 설정은 관리자만 바꿀 수 있는 Program Files 에. 앱이 붙어도 관리자 확인 전에는 보기만 |
| **업데이트** | 이 PC 의 RackUp 창만 새 버전을 받음. 하루 한 번 확인(끌 수 있음)하고, GitHub 의 공식 릴리스에서 HTTPS 로 받아 크기와 SHA-256 을 맞춰 본 뒤 설치. 웹 페이지 · 명령줄 · 원격 기기 · 규칙은 RackUp 업데이트를 시작할 수 없음. 관리 권한이 켜져 있을 때는 거절. 다른 앱의 설치는 LauncherNow 에 이름만 넘김 (관리자 + 앱 권한 + 확인) |
| **다른 PC 지켜보기** | 켜진 때와 "끄는 중"만 알려 줌(이름 · 상태는 안 줌). 인터넷 문에서는 안 되고 끌 수 있음. 주소를 넣어 두드려 보는 일은 PC 앞에서만 |
| **다른 Now 앱 다루기** | 역할과 다른 별도 허락(PC 앞에서만 줌). 밖에서 오는 것은 앱 이름과 일 이름뿐이고, 둘 다 프로그램 안의 고정 목록에 있어야 함. 실행 파일은 설치 기록이나 PC 앞에서 더한 폴더에서만, 인자는 목록에 적힌 그대로. 셸을 거치지 않음. 네트워크 폴더의 프로그램은 실행하지 않음 |
| **규칙과 장면으로 몰래 시키기** | 만들고 고치는 것은 '자동화'라는 별도 허락(관리자이면서 PC 앞에서 받은 기기만)이고, 앱을 다루는 일을 넣으려면 '앱' 허락도 있어야 함. 할 수 있는 일은 정해진 목록뿐: Now 앱의 정해진 일, 메모리 비우기, 서비스 켜기 · 다시 켜기, PC 깨우기, 기다리기, 알리기. 프로그램 경로나 명령을 적는 칸이 없음. 처음에는 하나도 없고, 새 규칙은 켜야 돎. 켜거나 저장할 때 다시 확인. 끄는 것은 관리자면 누구나 |
| **장면을 누를 수 있는 기기** | 앱 허락이 있는 기기는 만들어 둔 장면을 그대로 누를 수만 있음. 다른 PC 의 일이 들어 있어도 내용은 못 바꿈. 상대 PC 에서는 이어 줄 때 준 권한만큼만 됨 |
| **되풀이로 괴롭히기** | 규칙마다 한 시간에 몇 번까지(기본 3), 넘으면 쉬고 알림. 다시 해 보기는 많아야 5번. 사용자가 RackUp 으로 끈 앱은 되살리지 않음. PC 가 꺼지는 중에는 돌지 않음. 모두 기록에 남음 |
| **메모리 정리로 망가뜨리기** | 자동 정리 · 상한 · 되돌릴 수 있는 Windows 설정도 '자동화' 허락. Windows 핵심에는 상한을 걸 수 없음. 도우미가 바꾸는 레지스트리 값은 프로그램 안에 적힌 세 가지뿐이고, 되돌릴 값도 모양이 맞는 것(없음 · 숫자)만 받음 |
| **자동으로 도는 동안의 관리 권한** | 자동 정리나 규칙이 도우미를 써도 '30분 안 쓰면 꺼짐'은 늦춰지지 않음. 꺼지면 관리 권한이 필요한 일은 쉬고 그렇게 말함 |
| **프로그램을 마음대로 끝내거나 묶기** | 앱마다 다루기(`prog.*`)는 역할과 다른 별도 허락이고 PC 앞에서만 줌. 켜질 때마다 저절로 하는 것은 '자동화' 허락까지 있어야 함. 끝내기 · 닫기 · 막기는 다시 확인. 프로그램 경로나 명령을 받지 않고, 목록의 번호나 파일 이름만 받음 |
| **Windows 를 멈추게 하기** | Windows 핵심 · RackUp 자신 · 보호 목록은 앱 쪽과 프로세스 쪽에서 두 번 거름(Windows 가 '중요'로 표시한 것도). 바탕 화면을 그리는 프로그램은 멈추거나 막거나 묶을 수 없음. 번호가 다른 프로세스에 다시 쓰였으면 하지 않음 |
| **되돌릴 수 없게 바꾸기** | 바꾸기 전의 값을 못 읽으면 바꾸지 않음. 우선순위 · 코어 · 효율 모드 · 멈춤 · 상한은 프로세스마다 전의 값으로 되돌림. CPU 상한은 RackUp 이나 도우미가 끝날 때 스스로 풀림 |
| **막아 둔 프로그램과 끝없이 싸우기** | 1분에 10번 넘게 다시 켜지면 10분 쉬고 알림 |
| **어떤 프로그램을 쓰는지 엿보기** | 쓴 양은 처음에 꺼져 있고 30일만, 그 PC 안에만. 보기 권한으로는 못 봄. 창 제목은 읽지 않음 |
| **앱의 답에 속기** | 답은 2 MB · 정해진 시간까지만 읽고 끝냄. JSON 이 아니면 버림. 화면에는 글자로만 넣음 |
| **앱의 개인 정보** | 사용자 · 기기 · 파일 · 곡 이름, 주소, 기록은 그 PC 에서 허락하기 전에는 서버에서 빼고 보냄. 문제 묶음은 이름 · 메일 · 주소 · 토큰을 가림 |
| **관리자 권한으로 앱 실행** | 관리 권한 도우미는 앱을 실행하지 않음. RackUp 자체가 관리자 권한으로 켜져 있으면 다른 앱을 아예 부르지 않음 (사용자 폴더의 파일이 관리자로 도는 길이 되므로) |
| **이어 둔 PC** | 그 PC 가 만든 PIN 으로만 잇고, 등록한 인증서 지문이 다르면 말을 걸지 않음. 토큰은 이 PC 의 키로 잠가 둠. 이 PC 를 거쳐 다른 PC 의 앱을 다루는 것은 관리자이면서 앱 권한이 있는 접속만 |
| **바로 고침으로 속이기** | 카드의 일은 모두 이미 있는 일을 부른 사람의 권한으로 다시 지남(역할 · 꺼 둔 기능 · 보호 목록 · 확인). 보여 준 것과 하려는 것이 달라졌으면 하지 않음. 한 시간에 12번까지. 지우거나 끝내는 카드는 없음 |
| **약속으로 몰래 시키기** | 만드는 데 '자동화' 허락이 있어야 하고, 규칙보다 할 수 있는 일이 적음: 알리기, 찌꺼기 세기, 메모리 비우기, 서비스 · 앱 켜기, 프로그램 얌전하게. 끝내기 · 끄기 · 지우기는 저장되지 않음. 약속마다 한 시간에 몇 번까지, 여섯 번 해도 그대로면 쉼. 기록과 되돌리기 |
| **여러 PC 한 번에** | 관리자이면서 앱 권한이 있는 접속만. 할 일은 정해진 목록뿐이고, 다른 PC 에서는 이을 때 준 권한만큼만 됨. 끄기 · 다시 시작은 1분 뒤에 하고 취소할 수 있음 |
| **오늘 · 전후 비교로 꺼 둔 기능 엿보기** | 꺼 둔 기능과 역할이 모자란 내용은 줄 · 카드 · 비교에서 서버가 뺌. 찍어 둔 것과 날마다 적은 숫자는 그 PC 안에만 있고 파일 내용은 없음 |
| **흔적 지우기** | 감사 기록은 앞 줄의 해시를 이어 적어 중간을 고치면 표시됨. 암호 · PIN 은 적지 않음 |

## 막지 못하는 것
- **이 PC 에서 이미 돌고 있는 나쁜 프로그램.** 같은 사용자로 돌면 RackUp 의 명령줄을 대신 부를 수 있습니다. 특히 **관리 권한을 켜 둔 동안**에는 그 힘(사용자 만들기, 서비스 바꾸기)까지 빌릴 수 있으니, 쓸 때만 켜고 끄세요.
- **인증 없는 접속**을 켠 네트워크의 모든 사람. 공유기나 다른 프로그램이 바깥 연결을 이 PC 안으로 넘겨주면(역방향 프록시, SSH 터널) "이 PC"에서 온 것으로 보입니다. 그런 것을 쓴다면 켜지 마세요.
- 관리자가 한 사람도 없는 상태(암호 계정 없음)에서는 밖에서도 "암호 다시 묻기" 대신 누르기만 확인합니다.
- **드라이브 전체나 Windows 폴더를 바꾸기까지 허용하면** 그 기기는 시작 폴더 같은 곳에 파일을 넣어 다음 로그인 때 실행되게 할 수 있습니다. 필요한 폴더만 허용하세요.
- 앱 다루기를 허락한 기기는 파일 서버를 켜거나 방화벽 상태를 보는 것처럼 그 앱들이 할 수 있는 일을 시킬 수 있습니다. 믿는 기기에만 주세요.
- '자동화'를 허락한 기기는 그 기기를 지운 뒤에도 남는 규칙을 만들어 둘 수 있습니다. 기기를 지울 때 '자동화' 페이지의 규칙도 살펴보세요. 규칙마다 한 일은 기록에 남습니다.
- 규칙은 Now 앱이 말한 상태를 믿습니다. 이 PC 의 나쁜 프로그램이 앱 흉내를 내면 정해 둔 일을 하게 만들 수 있습니다.
- 파일 이름이 같은 프로그램은 구별하지 않습니다. 막아 둔 프로그램도 이름을 바꾸면 켜집니다. 습관을 돕는 기능이지 보안 기능이 아닙니다.
- '프로그램' 권한 없이도 '운영' 역할이면 프로세스 하나씩은 끝낼 수 있습니다 (0.9.0 부터 그대로).
- RackUp 이 강제로 끝나면 걸어 둔 CPU 상한은 그 프로그램을 다시 켤 때까지 남습니다.
- 강한 메모리 상한은 앱을 꺼뜨려 저장하지 않은 것을 잃게 할 수 있습니다. 걸 때 다시 묻습니다.
- 이어 둔 PC 를 빼앗기면 그 PC 에 준 권한만큼 이 PC 의 앱도 다룰 수 있습니다. '기기와 접속'에서 지우면 끊깁니다.
- 명령 실행을 허락한 기기를 잃어버리면 PC 를 내준 것과 같습니다. '기기와 접속'에서 바로 지우세요.
- 감사 기록은 이 PC 의 사용자 폴더에 있어, PC 를 차지한 사람은 통째로 지울 수 있습니다.
- 등록한 주소가 공개 인증 기관의 정식 인증서를 내밀면 WebView2 가 지문 검사를 부르지 않습니다. 이 PC 가 만든 인증서를 쓰는 보통의 경우에는 해당하지 않습니다.

## 이번 점검에서 고친 것 (0.9.0)
관리자 역할만으로 프로그램 실행 · 예약 작업 만들기가 되던 것, 꺼 둔 기능을 원격에서 다시 켤 수 있던 것, 인터넷 문에서 연결 요청 창을 띄울 수 있던 것, 요청을 쏟아붓는 것, 서비스 설정이 누구나 먼저 만들 수 있는 폴더에 있던 것, 서비스 파이프의 관리자 확인이 동작하지 않던 순서, 이름을 가로챈 파이프에 말을 거는 것, 도우미가 사용자 영역의 제거 명령을 받을 수 있던 것, 도우미가 사용자 폴더에 기록하던 것.

## English summary
Everything reachable from outside is off until the user turns it on at the PC itself: remote access, the internet door, UPnP, connection codes, the terminal, the Windows service and the firewall rule. The web server listens on 127.0.0.1 only. Sign-in uses single-use PINs bound to an approval, optional passwords (PBKDF2, TOTP), growing lockouts, and tokens stored as hashes. Pages are protected against CSRF, cross-site requests and DNS rebinding, and the app pins the certificate fingerprint. Running commands (terminal, new programs, new tasks) needs its own permission, which can only be granted at the PC. The elevated helper accepts a fixed list of actions, checks who is calling, and turns off after 30 idle minutes. Controlling other Now apps needs its own per-device permission given at the PC; only fixed actions with fixed arguments are run, without a shell and never with admin rights, and private details are removed unless allowed on that PC. Only the RackUp window on this PC downloads new versions, from the official GitHub releases, and checks size and SHA-256 first; no web page, remote device or rule can start that. Rules, scenes and automatic memory clean-up have a permission of their own, also given only at the PC; their steps come from a fixed list without paths or commands, they start switched off, stop after a set number of runs per hour, and do not keep admin rights alive.

**Programs (0.9.3):** acting on whole programs is its own permission given at the PC, standing settings also need the automation permission. Windows core, RackUp itself and the protected list are refused twice, a change is only made when the old value could be read, and CPU limits are lifted when RackUp ends. Blocking goes by file name: it is a habit aid, not a security feature.

**Care (0.10.0):** a quick fix runs existing actions again with the caller's own rights, only as shown, at most 12 an hour. Promises need the automation permission and cannot delete, end or close anything. Acting on several PCs needs an admin connection with the app permission, and each PC still applies its own. Content of features that are off is removed on the server.

**Kept safe (0.10.2):** RackUp's own settings and program folders are never opened by the file page, even if a whole drive is allowed. A remote admin cannot change the password or one-time code of an account that has more permissions. If the one-time code key cannot be read, the account is refused instead of being let in with the password alone. Files that cannot go to the recycle bin are kept until you confirm deleting them for good.

**Look back and the rest (0.11.0):** RackUp's own folders are also recognised through links, and folders that contain them cannot be copied, moved, renamed or deleted from the file page. The black box is off at first, needs the program permission, and records names and use only. Watched addresses are set by admins, send no credentials, and only tell whether and how fast something answered. “When quiet” gives a one-minute notice, never forces programs to close, and is forgotten when RackUp restarts. Requests before sign-in are limited to 16 KB, relay messages to 64 KB.

**Not covered:** allowing changes on a whole drive or the Windows folder (a file put into the startup folder runs at the next sign-in), malware already running as the same user (it can drive the command line, and borrow admin rights while they are on), everyone on a network where open access is enabled, reverse proxies or tunnels that make outside traffic look local, a lost device that may run commands, rules left behind by a device you removed, and deletion of the whole audit log by someone who controls the PC.

**Linux.** The host that answers the network always runs as a normal user and refuses to start as root; there is no system-service install. The admin helper starts only through `pkexec` (polkit), only when RackUp and every folder above it can be changed by root alone (package install), verifies the caller's user, process and executable with `SO_PEERCRED`, and accepts the same fixed list. The local channel is a socket in `$XDG_RUNTIME_DIR` checked on both sides. The firewall, updates and packages are never changed. Secrets are locked with a key in a file only you can read; unlike DPAPI on Windows this does not stop a malicious program running as the same user.

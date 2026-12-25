// RackUp 창: '내 PC'(호스트의 웹 페이지를 앱 안에서) + '앱 설정'. 왼쪽 메뉴는 웹 페이지 것을 쓰고, 앱만의 일은 페이지가 postMessage 로 부탁한다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace RackUpApp
{
    public sealed class MainForm : KitForm
    {
        public static bool StartInTray; static MainForm _cur; static bool _exit; static NotifyIcon _tray; static string _want = "";
        WebPane _web; readonly Timer _sleep; bool _opened; static bool _setupAsked;
        protected override bool ShowWithoutActivation => Program.Quiet || base.ShowWithoutActivation;

        public MainForm() : base(1240, 820)
        {
            _cur = this; Nav.Visible = false; ExtraSettings = null;
            AddFillPage("pc", "내 PC", "", () => new Panel { BackColor = T.Cur.Window }); AddPage("app", "앱 설정", "", BuildApp);
            _web = NewWeb(); _sleep = new Timer { Interval = 3 * 60 * 1000 }; _sleep.Tick += (s, e) => { _sleep.Stop(); if (!Visible) { _web.Unload(); _opened = false; } };
            Action ch = () => Ui(OnHost); Action<string, J> ev = (k, d) => Ui(() => OnEvent(k, d)); HostLink.Changed += ch; HostLink.Event += ev;
            FormClosed += (s, e) => { HostLink.Changed -= ch; HostLink.Event -= ev; _sleep.Dispose(); if (_cur == this) _cur = null; };
            SetupTray(); Instance.Listen(r => { var f = _cur; f?.Ui(() => f.Request(r)); });
            Shown += (s, e) =>
            {
                if (StartInTray) { StartInTray = false; BeginInvoke(new Action(ToTray)); return; }
                OnHost(); if (!Program.Demo && !FirstRun.Done && !DevShot.On && !Program.Quiet) BeginInvoke(new Action(() => { if (_setupAsked) return; _setupAsked = true; FirstRun.Run(this, Setup.Steps); }));
            };
        }
        WebPane NewWeb() { var w = new WebPane("pc") { Retry = () => { _opened = false; OnHost(); } }; w.OpenOut = async () => { try { var k = (J)await HostLink.Call("host.ticket"); Kit.Open("https://127.0.0.1:" + HostLink.S(k, "port") + "/#t=" + HostLink.S(k, "ticket")); } catch (HostError ex) { Dialogs.Error(this, ex.Message); } }; w.Message += OnMessage; Content.Controls.Add(w); w.BringToFront(); return w; }
        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        protected override void OnLeavePage(string key) { if (_web != null) _web.Visible = false; }
        public new void ShowPage(string key) { base.ShowPage(key); Front(); }
        void Front() { bool pc = Page == "pc"; _web.Visible = pc; if (pc) _web.BringToFront(); }

        // ═══ 호스트와 화면 ═══
        async void OnHost()
        {
            if (IsDisposed) return; SyncTray(); if (Page == "app") { RefreshSoon(); } if (Page == "pc" || Page == null) Front(); if (!Visible) return;
            if (!HostLink.Up) { _opened = false; _web.Say(string.IsNullOrEmpty(HostLink.Error) || HostLink.Error == "pipe" ? I18n.T("관리 기능을 켜는 중입니다") : HostLink.Error, string.IsNullOrEmpty(HostLink.Error)); return; }
            if (_opened) return;
            if (!HostLink.Open)
            {
                var u = new TButton("관리자 확인하고 열기", BtnKind.Primary); u.Click += async (s, e) => { u.Enabled = false; bool ok = await Task.Run(() => HostLink.Unlock()); if (!ok && !IsDisposed) u.Enabled = true; };
                _web.Say(I18n.T("RackUp 이 Windows 서비스로 돌고 있습니다. 이 앱에서 관리하려면 관리자 확인이 한 번 필요합니다."), false, u); return;
            }
            _opened = true;
            try
            {
                var k = (J)await HostLink.Call("host.ticket"); if (IsDisposed) return; string go = _want.Length > 0 ? _want : "home"; _want = "";
                await _web.Go("https://127.0.0.1:" + HostLink.S(k, "port"), HostLink.S(k, "fp"), "#t=" + HostLink.S(k, "ticket") + "/" + go);
            }
            catch (HostError ex) { _opened = false; if (IsDisposed) return; var r = new TButton("다시 시도", BtnKind.Primary); r.Click += (s, e) => OnHost(); _web.Say(ex.Message, false, r); }
        }
        void OnMessage(J m)
        {
            switch (HostLink.S(m, "t"))
            {
                case "app": ShowPage("app"); break;
                case "peer": PeerForm.Open(this, HostLink.S(m, "id")); break;
                case "gone": _opened = false; OnHost(); break;   // 세션이 끝남 → 새 표로 다시
            }
        }

        // ═══ 알림 ═══
        void OnEvent(string k, J d)
        {
            if (Program.Quiet) return; bool quiet = Visible && WindowState != FormWindowState.Minimized && ContainsFocus;
            if (k == "pair" && HostLink.S(d, "state") == "wait" && Kit.GetBool("notify.pair", true) && !quiet) Balloon(I18n.T("새 기기가 연결하려고 합니다"), HostLink.S(d, "name") + " · " + I18n.F("확인 번호 {0}", HostLink.S(d, "match")), "devices");
            else if (k == "alert" && Kit.GetBool("notify.alert", true) && !quiet) Balloon(HostLink.S(d, "title"), HostLink.S(d, "body"), HostLink.S(d, "page") is string p && p.Length > 0 ? p : "alert");
        }
        static string _click = "";
        void Balloon(string title, string text, string page) { if (_tray == null || DevShot.On) return; _click = page; _tray.Visible = true; _tray.ShowBalloonTip(8000, title.Length > 60 ? title.Substring(0, 60) : title, string.IsNullOrEmpty(text) ? " " : text.Length > 250 ? text.Substring(0, 250) : text, ToolTipIcon.None); }

        // ═══ 알림 영역 ═══
        static bool Stay => Kit.GetBool("tray", true);
        void SetupTray()
        {
            if (DevShot.On || Program.Quiet && !Program.TestTray) return;
            if (_tray == null) { _tray = new NotifyIcon { Text = "RackUp" }; NoFlicker.KeepTrayIcon(_tray); _tray.DoubleClick += (s, e) => _cur?.ShowMain(null); _tray.BalloonTipClicked += (s, e) => _cur?.ShowMain(_click); }
            MemTray.Sync(_tray, Icon); var m = new ContextMenuStrip { Renderer = new TMenuRenderer(), ShowImageMargin = false, Font = T.Cur.Font };
            void Add(string t, Action a) { m.Items.Add(I18n.T(t), null, (s, e) => a()); }
            Add("열기", () => _cur?.ShowMain(null)); Add("새 기기 연결", () => _cur?.ShowMain("devices")); Add("앱 설정", () => { _cur?.ShowMain(null); _cur?.ShowPage("app"); }); m.Items.Add(new ToolStripSeparator()); Add("끝내기", () => { _exit = true; if (_cur != null) _cur.Close(); else Application.Exit(); });
            var old = _tray.ContextMenuStrip; _tray.ContextMenuStrip = m; old?.Dispose(); SyncTray();
        }
        void SyncTray() { if (_tray == null) return; _tray.Visible = Stay || !Visible; string s = !HostLink.Up ? I18n.T("켜는 중") : HostLink.Service ? I18n.T("서비스로 켜짐") : I18n.T("켜짐"); _tray.Text = "RackUp · " + s + (MemTray.On ? " · " + I18n.F("메모리 {0}%", MemTray.Load()) : ""); }
        async void CleanNow() { var s = await MemTray.Clean(); if (s != null) { _said = s; if (!Program.Quiet) Balloon(I18n.T("메모리 비우기"), s, "memory/log"); } }
        static string _said = "";
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); MemTray.Register(this); }
        void ToTray() { if (_tray == null) { WindowState = FormWindowState.Minimized; return; } Hide(); ShowInTaskbar = false; SyncTray(); _sleep.Start(); }
        void ShowMain(string page)
        {
            _sleep.Stop(); ShowInTaskbar = true; Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; if (!Program.Quiet) Activate(); SyncTray(); if (Page != "pc" && page != null) ShowPage("pc");
            if (!string.IsNullOrEmpty(page)) { if (_opened && _web.Loaded) _web.Core.PostWebMessageAsJson(MiniJson.Write(MiniJson.O("go", page))); else _want = page; } OnHost();
        }
        void Request(string r) { if (r == "tray") return; if (r == "exit") { _exit = true; Close(); return; } if (r == "app") { ShowMain(null); ShowPage("app"); return; } ShowMain(r.Length > 0 ? r : null); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exit && !Rebuilding && !Program.Demo && !Program.Quiet && !DevShot.On && e.CloseReason == CloseReason.UserClosing)
            {
                if (Stay) { e.Cancel = true; ToTray(); if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); Balloon(I18n.T("RackUp 은 계속 켜져 있습니다"), I18n.T("알림 영역의 아이콘에서 다시 열거나 끝낼 수 있습니다."), ""); } return; }
            }
            base.OnFormClosing(e); if (!e.Cancel && !Rebuilding) { foreach (var f in Application.OpenForms.OfType<PeerForm>().ToList()) f.Close(); if (_tray != null) { _tray.Visible = false; } }
        }
        /// <summary>PC 가 꺼지거나 다시 시작할 때: 접속한 기기들에 먼저 알림 (무엇 때문인지는 호스트가 Windows 기록에서 확인)</summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x16 && m.WParam != IntPtr.Zero && !Program.Demo) HostLink.Quick("host.ending", MiniJson.O("logoff", ((long)m.LParam & 0x80000000L) != 0), 1500);
            if (m.Msg == MemTray.WM_HOTKEY && (int)m.WParam == MemTray.Id) { CleanNow(); return; }
            base.WndProc(ref m);
        }

        // ═══ 앱 설정 ═══
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        /// <summary>작업 관리자의 '시작 앱'에서 끈 표시. 이것이 있으면 Run 에 적혀 있어도 켜지지 않음 → 꺼진 것으로 보이고, 다시 켜면 함께 지움</summary>
        const string OkKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        internal static bool AutoStart
        {
            get { if (Program.Demo || Program.Quiet) return Kit.GetBool("test.autostart", false); try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (!(k?.GetValue("RackUp") is string v && v.IndexOf(Kit.ExePath, StringComparison.OrdinalIgnoreCase) >= 0)) return false; using (var ok = Registry.CurrentUser.OpenSubKey(OkKey)) return !(ok?.GetValue("RackUp") is byte[] b && b.Length > 0 && (b[0] & 1) == 1); } catch { return false; } }
            set { if (Program.Demo || Program.Quiet) { Kit.Set("test.autostart", value); return; } using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (value) { k.SetValue("RackUp", "\"" + Kit.ExePath + "\" --tray"); using (var ok = Registry.CurrentUser.OpenSubKey(OkKey, true)) ok?.DeleteValue("RackUp", false); } else k.DeleteValue("RackUp", false); }
        }
        internal static readonly string[] Themes = { "auto", "light", "dark" }; internal static readonly string[] Langs = { "auto", "ko", "en" };
        static TCheck Sw(string text, bool on, Action<bool> set) { var c = new TCheck(text) { Checked = on }; c.CheckedChanged += (s, e) => set(c.Checked); return c; }

        void BuildApp(FlowLayoutPanel f)
        {
            var back = new TButton("내 PC", BtnKind.Ghost, "\uE72B"); back.Click += (s, e) => { ShowPage("pc"); OnHost(); }; f.Controls.Add(back); Header(f, I18n.T("앱 설정"), I18n.T("이 창과 알림에 대한 설정입니다. 원격 접속과 기기는 '내 PC' 화면의 설정에 있습니다."));
            var look = new TCard("화면"); var th = new TCombo(260, "자동 (Windows 따라감)", "밝게", "어둡게") { SelectedIndex = Math.Max(0, Array.IndexOf(Themes, Kit.Get("theme", "auto"))) }; th.SelectedIndexChanged += (s, e) => { Kit.Set("theme", Themes[th.SelectedIndex]); MarkRebuilding(); Kit.RequestRebuild(); };
            var lg = new TCombo(260, "자동 (Windows 언어)", "한국어", "English") { SelectedIndex = Math.Max(0, Array.IndexOf(Langs, Kit.Get("lang", "auto"))) }; lg.SelectedIndexChanged += (s, e) => { Kit.Set("lang", Langs[lg.SelectedIndex]); MarkRebuilding(); Kit.RequestRebuild(); };
            Row(look, "테마", th); Row(look, "언어", lg); if (BootCheck() is TCheck bc) Full(look, bc); f.Controls.Add(look);

            var run = new TCard("켜기와 알림"); Full(run, Sw("Windows 에 로그인하면 자동으로 켜기 (알림 영역에서 시작)", AutoStart, v => { try { AutoStart = v; } catch (Exception ex) { Dialogs.Error(this, ex.Message); } }));
            Full(run, Sw("창을 닫아도 알림 영역에서 계속 켜 두기", Stay, v => { Kit.Set("tray", v); SyncTray(); })); Full(run, Sw("새 기기가 연결을 요청하면 알리기", Kit.GetBool("notify.pair", true), v => Kit.Set("notify.pair", v))); Full(run, Sw("PC 상태 알림 보여 주기", Kit.GetBool("notify.alert", true), v => Kit.Set("notify.alert", v)));
            Full(run, Sub(I18n.T("앱을 끝내면 원격 접속도 함께 멈춥니다. 로그인하기 전에도 접속하려면 '내 PC' › 설정 › 인증서 · 백업에서 Windows 서비스로 켜세요."))); f.Controls.Add(run);

            var mem = new TCard("메모리"); Full(mem, Sw("알림 영역 아이콘에 메모리 사용률 보이기", MemTray.On, v => { MemTray.On = v; MemTray.Sync(_tray, Icon); SyncTray(); }));
            var hk = new TCombo(260, new[] { I18n.T("끔") }.Concat(MemTray.Keys.Skip(1)).ToArray()) { SelectedIndex = MemTray.Key }; hk.SelectedIndexChanged += (s, e) => { MemTray.Key = hk.SelectedIndex; if (!MemTray.Register(this)) { Dialogs.Error(this, I18n.T("다른 앱이 이미 쓰는 단축키입니다. 다른 것을 고르세요.")); hk.SelectedIndex = 0; } };
            var hl = new TCombo(260, "쉬는 앱만", "가볍게 (덜 쓰는 캐시)", "캐시 모두", "모두") { SelectedIndex = Array.IndexOf(MemTray.Levels, MemTray.Level) }; hl.SelectedIndexChanged += (s, e) => MemTray.Level = MemTray.Levels[hl.SelectedIndex];
            Row(mem, "메모리 비우기 단축키", hk); Row(mem, "단축키로 비울 것", hl); Full(mem, Sub(I18n.T("'쉬는 앱만' 말고는 관리 권한이 켜져 있어야 합니다. 자동 정리는 '내 PC' › 메모리에서 정합니다."))); f.Controls.Add(mem);

            var adm = new TCard("관리 권한"); Full(adm, L.Text(I18n.T(HostLink.Helper ? "켜져 있습니다. 서비스 · 방화벽 · 사용자처럼 관리자만 할 수 있는 일도 RackUp 에서 됩니다." : HostLink.Service ? "서비스가 맡고 있습니다. 따로 켤 필요가 없습니다." : "꺼져 있습니다. 상태 보기와 내 프로그램 끄기는 되지만, 서비스 · 방화벽 · 사용자를 바꾸려면 켜야 합니다."), false, 900));
            Full(adm, Sub(I18n.T("켜면 Windows 가 관리자 확인을 한 번 묻습니다. RackUp 을 끝내거나 30분 동안 쓰지 않으면 저절로 꺼집니다.")));
            if (!HostLink.Service)
            {
                var b = new TButton(HostLink.Helper ? "관리 권한 끄기" : "관리 권한 켜기", HostLink.Helper ? BtnKind.Normal : BtnKind.Primary) { Enabled = HostLink.Up };
                b.Click += async (s, e) => { b.Enabled = false; try { await HostLink.Call(HostLink.Helper ? "host.unelevate" : "host.elevate", null, 120000); } catch (HostError ex) { if (!IsDisposed && ex.Code != "denied") Dialogs.Error(this, ex.Message); } if (!IsDisposed && Page == "app") RefreshPage(); }; Full(adm, L.Row(b));
            }
            f.Controls.Add(adm);

            var up = new TCard("새 버전"); Full(up, Sw("하루에 한 번 확인하고 받아 두기", Updater.AutoCheck, v => Kit.Set("update.auto", v))); Full(up, Sw("RackUp 을 끝낼 때 받아 둔 버전 설치", Updater.AutoInstall, v => Kit.Set("update.install", v))); Full(up, RelaunchCheck());
            var uc = new TButton("업데이트 확인", BtnKind.Normal, "\uE895"); uc.Click += (s, e) => UpdateForm.Open(this); Full(up, L.Row(uc)); Full(up, Sub(I18n.T("업데이트는 이 창에서만 시작됩니다. 웹 페이지나 다른 기기에서는 시킬 수 없습니다."))); f.Controls.Add(up);

            var about = new TCard("정보"); Full(about, L.Text("RackUp v" + Kit.Version + " — " + (I18n.En ? Kit.Meta.DescEn : Kit.Meta.DescKo))); Full(about, Sub("NAMU.LABS · Now · MIT\n" + I18n.T("설정 · 기록 위치: ") + Program.ShownPath(Kit.DataDir)));
            var again = new TButton("처음 설정 다시", BtnKind.Normal, "\uE7C1"); again.Click += (s, e) => FirstRun.Run(this, Setup.Steps); var data = new TButton("설정 폴더 열기", BtnKind.Normal, "\uE8B7"); data.Click += (s, e) => Kit.Open(Kit.DataDir);
            var site = new TButton("웹사이트", BtnKind.Normal, "\uE774"); site.Click += (s, e) => Kit.Open("https://kgy9948.github.io/RackUp/"); var gh = new TButton("GitHub", BtnKind.Normal, "\uE943"); gh.Click += (s, e) => Kit.Open("https://github.com/kgy9948/RackUp"); Full(about, L.Row(again, data, site, gh)); Full(about, Support.Buttons(this)); f.Controls.Add(about);
        }
        /// <summary>관리자로 도는 도우미가 파일을 잡고 있으면 바꿀 수 없음</summary>
        public override string UpdateBlock => HostLink.Helper ? "관리 권한이 켜져 있습니다. 앱 설정에서 끈 다음 업데이트하세요." : null;
        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page) => page == "app" ? new[] { new KeyValuePair<string, Action>("bugreport", () => Support.BugReport(this)) } : new KeyValuePair<string, Action>[0];
    }

    /// <summary>다른 PC 하나의 창. 등록할 때 확인한 인증서 지문만 받음</summary>
    public sealed class PeerForm : ThemedForm
    {
        readonly WebPane _web; readonly string _id;
        protected override bool ShowWithoutActivation => Program.Quiet || base.ShowWithoutActivation;
        public static void Open(Form owner, string id) { if (string.IsNullOrEmpty(id)) return; var o = Application.OpenForms.OfType<PeerForm>().FirstOrDefault(x => x._id == id); if (o != null) { if (o.WindowState == FormWindowState.Minimized) o.WindowState = FormWindowState.Normal; if (!Program.Quiet) o.Activate(); return; } new PeerForm(id).Show(); }
        PeerForm(string id)
        {
            _id = id; T.DpiScale = T.FormScale(this); Text = "RackUp"; try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { } StartPosition = FormStartPosition.CenterScreen; var wa = Screen.FromPoint(Cursor.Position).WorkingArea; ClientSize = new Size(Math.Min(T.Dpi(1180), wa.Width - 60), Math.Min(T.Dpi(780), wa.Height - 60)); MinimumSize = new Size(T.Dpi(420), T.Dpi(480));
            _web = new WebPane("peer") { Retry = Load_ }; Controls.Add(_web); Shown += (s, e) => Load_();
        }
        async void Load_()
        {
            _web.Say(I18n.T("그 PC 에 연결하는 중입니다"), true);
            try { var r = (J)await HostLink.Call("peer.open", MiniJson.O("id", _id), 40000); if (IsDisposed) return; Text = HostLink.S(r, "name") + " — RackUp"; Invalidate(); await _web.Go(HostLink.S(r, "origin"), HostLink.S(r, "fp"), HostLink.S(r, "hash")); }
            catch (HostError ex) { if (IsDisposed) return; var b = new TButton("다시 시도", BtnKind.Primary); b.Click += (s, e) => Load_(); _web.Say(ex.Message, false, b); }
        }
    }
}

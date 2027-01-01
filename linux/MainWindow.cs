// 창: 한눈에 · 오늘과 바로 고침 · 켜짐과 꺼짐 · 서비스 · 다른 기기 · 설정. 나머지 화면은 웹 페이지(브라우저)로
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;
using RackUp;
using L = NowKit.UI.L;

namespace RackUpApp
{
    /// <summary>작은 꺾은선 (한 시간 · 하루). 빈칸은 이어 그리지 않음</summary>
    sealed class Spark : Control
    {
        List<double?> _v = new(); public Spark() { Height = 46; ClipToBounds = true; }
        public void Set(IEnumerable<double?> v) { _v = v.ToList(); InvalidateVisual(); }
        public override void Render(DrawingContext c)
        {
            double w = Bounds.Width, h = Bounds.Height; c.DrawLine(new Pen(T.Border, 1), new Point(0, h - .5), new Point(w, h - .5)); if (_v.Count < 2) return; var pen = new Pen(T.Accent, 1.8); Point? last = null; for (int i = 0; i < _v.Count; i++) { if (_v[i] is not { } y) { last = null; continue; } var p = new Point(i * w / (_v.Count - 1), h - 2 - Math.Clamp(y, 0, 100) / 100 * (h - 5)); if (last is { } q) c.DrawLine(pen, q, p); last = p; }
        }
    }
    /// <summary>코어마다 막대 하나</summary>
    sealed class Cores : Control
    {
        double[] _v = []; public Cores() { Height = 34; } public void Set(double[] v) { _v = v; InvalidateVisual(); }
        public override void Render(DrawingContext c) { int n = _v.Length; if (n == 0) return; double s = Math.Min(18, Bounds.Width / n), g = s > 6 ? 3 : 1; for (int i = 0; i < n; i++) { double h = Math.Max(2, _v[i] / 100 * Bounds.Height); c.FillRectangle(T.Surface2, new Rect(i * s, 0, s - g, Bounds.Height), 2); c.FillRectangle(T.Accent, new Rect(i * s, Bounds.Height - h, s - g, h), 2); } }
    }
    sealed class QrView : Control
    {
        readonly List<string> _r; public QrView(List<string> rows, double size) { _r = rows; Width = Height = size; HorizontalAlignment = HorizontalAlignment.Left; }
        public override void Render(DrawingContext c) { c.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size), 10, 10); int n = _r.Count + 6; double s = Bounds.Width / n; using (c.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased })) for (int y = 0; y < _r.Count; y++) for (int x = 0; x < _r[y].Length; x++) if (_r[y][x] == '1') c.FillRectangle(Brushes.Black, new Rect((x + 3) * s, (y + 3) * s, s + .3, s + .3)); }
    }

    sealed class MainWindow : KitWindow
    {
        readonly bool _tray; readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(2) }; Action<Obj> _live; int _gen; bool _down; static string K(string s) => I18n.Keep(s ?? "");
        public MainWindow() : base(1080, 740)
        {
            _tray = Shot.On || Tray.Available; if (Shot.On) { Demo.Start(); Shot.Scenes["moment"] = w => { _at = U.Now - 30000; ((MainWindow)w).ShowPage("care"); return Task.CompletedTask; }; } AddPage("now", "한눈에", "monitor", Now); AddPage("care", "오늘과 바로 고침", "check", Care); AddPage("power", "켜짐과 꺼짐", "power", Power); AddFillPage("services", "서비스", "list", Services); AddPage("access", "다른 기기", "phone", Access); ExtraSettings = More; AddSettingsPage();
            _tick.Tick += async (s, e) => { if (!Seen || Page != "now") { _tick.Stop(); return; } await Sample(); }; if (Shot.On) return; HostLink.Changed += () => Dispatcher.UIThread.Post(() => { if (Seen && !_down) RefreshPage(); }); HostLink.Event += (ev, d) => Dispatcher.UIThread.Post(() => OnEvent(ev, d)); HostLink.Start();
            Closing += (s, e) => { if (e.Cancel || HideOnClose && e.CloseReason is WindowCloseReason.WindowClosing) return; if (!_down) { _down = true; HostLink.Stop(); } };
        }
        bool Seen => IsVisible && WindowState != WindowState.Minimized;
        public override bool HideOnClose => _tray && !Shot.On && Kit.GetBool("tray.stay", true);
        protected override void OnRebuild() => MakeTray(); protected override async Task OnReady() { MakeTray(); await Task.CompletedTask; }
        void MakeTray() { if (Shot.On) return; if (HideOnClose) Tray.Show("RackUp", NowApp.ShowMain, ("RackUp 열기", NowApp.ShowMain), ("웹 페이지 열기", () => _ = OpenWeb()), (null, null), ("끝내기", Quit)); else Tray.Hide(); }
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if ((e.Property == IsVisibleProperty || e.Property == WindowStateProperty) && Seen && !Shot.On && Page != null) Dispatcher.UIThread.Post(() => { if (Page == "now") _tick.Start(); }); }
        void OnEvent(string ev, Obj d)
        {
            if (ev == "pair" && d.Str("state") == "wait") { if (!Seen && Kit.GetBool("notify.pair", true)) _ = Task.Run(() => Notify.Send(K(I18n.T("새 기기가 연결하려고 합니다")), K(d.Str("name") + " · " + I18n.F("확인 번호 {0}", d.Str("match"))))); if (Page != "access") ShowPage("access"); else RefreshPage(); }
            else if (ev == "alert" && !Seen && Kit.GetBool("notify.alert", true) && d.Str("level") is "warn" or "bad") _ = Task.Run(() => Notify.Send(K(d.Str("title")), K(d.Str("text") ?? d.Str("msg") ?? "")));
            else if (ev is "login" or "session" or "host" && Page == "access" && Seen) RefreshPage(); else if (ev == "helper" && Seen) RefreshPage(); else if (ev == "care" && Page == "care" && Seen || ev == "power" && Page == "power" && Seen) RefreshPage();
        }
        static TextBlock Raw(string s, bool sub = false) { var t = L.Text("", sub); t.Text = s ?? ""; return t; } static TextBlock Bold(string s, double size = 0) { var t = L.Bold(""); t.Text = s; if (size > 0) t.FontSize = size; return t; }
        /// <summary>답이 오면 채움. 그사이 다른 화면으로 갔으면 버림</summary>
        async void Load(StackPanel f, Func<Task> go)
        {
            int g = ++_gen; if (!HostLink.Up) { f.Children.Add(new TCard().Full(L.Text(HostLink.Error ?? "RackUp 을 켜는 중입니다…", true), HostLink.Error == null ? null : new TButton("다시 해 보기", BtnKind.Normal, "refresh", HostLink.Again))); return; }
            try { await go(); } catch (Fail ex) { if (g == _gen) f.Children.Add(L.Note(K(ex.Message), true)); } catch (Exception ex) { Kit.Log(ex.ToString()); if (g == _gen) f.Children.Add(L.Note(K(ex.Message), true)); }
        }
        protected override void OnLeavePage(string key) { _gen++; _live = null; _tick.Stop(); }
        /// <summary>일 하나를 시키고 결과를 말함. 관리 권한이 모자라면 켤지 물어봄</summary>
        async Task<bool> Do(string op, string done, params object[] kv)
        {
            var a = kv.Append("confirm").Append(true).ToArray(); try { await HostLink.Call(op, a); if (done != null) Toast(done); return true; }
            catch (NeedAdmin) { if (!await Dialogs.Confirm(this, "관리자 권한이 필요한 일입니다. 관리 권한을 켤까요? 데스크톱의 확인 창이 뜨고, 30분 동안 쓰지 않으면 저절로 꺼집니다.", "관리 권한 켜기")) return false; if (!await Elevate()) return false; try { await HostLink.Call(op, a); if (done != null) Toast(done); return true; } catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); return false; } }
            catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); return false; }
        }
        async Task<bool> Elevate() { try { await HostLink.Call("host.elevate"); return true; } catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); return false; } }
        async Task OpenWeb()
        {
            if (!Kit.GetBool("web.told", false) && !await Dialogs.Confirm(this, "이 컴퓨터 안에서만 통하는 주소를 브라우저로 엽니다. 인증서를 이 컴퓨터가 직접 만들었기 때문에 처음에는 브라우저가 '안전하지 않음' 이라고 경고합니다. 주소가 127.0.0.1 인지 보고 계속하세요.", "브라우저로 열기")) return; Kit.Set("web.told", true);
            try { var o = await HostLink.Get("host.ticket"); Kit.Open(o.Str("url") + "#t=" + o.Str("ticket")); } catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); }
        }

        // ───────────── 한눈에 ─────────────
        void Now(StackPanel f)
        {
            Load(f, async () =>
            {
                int g = _gen; var i = await HostLink.Get("sys.info"); var s = await HostLink.Get("sys.stats", "look", true); var h = await HostLink.Get("sys.history", "range", "1h", "keys", new List<object> { "cpu", "mem" }); var vols = await HostLink.List("disk.volumes"); if (g != _gen) return;
                Header(f, K(i.Str("name") ?? i.Str("host")), K(i.Str("os") + "  ·  " + I18n.F("켜진 지 {0}", U.Dur(U.Now - i.Long("boot")))), new TButton("모든 기능 (웹 페이지)", BtnKind.Primary, "external", () => _ = OpenWeb())); var grid = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 }; f.Children.Add(grid); double W = 372;
                (TextBlock big, TextBlock sub, StackPanel body) Tile(string title, string note) { var big = Bold("", 24); var sub = Raw("", true); var body = new StackPanel { Spacing = 6 }; grid.Children.Add(new TCard(title) { Width = W }.Full(big, sub, body, note == null ? null : Raw(note, true))); return (big, sub, body); }
                var cpu = Tile("CPU", i.Str("cpu")); var cores = new Cores(); var cs = new Spark(); cpu.body.Children.Add(cores); cpu.body.Children.Add(cs); var mem = Tile("메모리", null); var mb = new TProgress(); var ms = new Spark(); mem.body.Children.Add(mb); mem.body.Children.Add(ms); void Hist(Spark sp, string k) { if (h.Sub("series")?[k] is System.Collections.IEnumerable e) sp.Set(e.Cast<object>().Select(x => x == null ? (double?)null : Convert.ToDouble(x))); } Hist(cs, "cpu"); Hist(ms, "mem");
                var net = Tile("네트워크 · 디스크", null); var temps = s.List("temps")?.OfType<Obj>().ToList() ?? new(); var tb = temps.Count > 0 ? Tile("온도", null) : default; var gp = HostLink.Rows(s["gpu"]); var gt = gp.Count > 0 ? Tile("그래픽", null) : default; var bat = s.Sub("battery") != null ? Tile("배터리", null) : default;
                var dc = new TCard("저장 공간") { Width = W }; foreach (var v in vols.Where(v => v.Bool("ready") && v.Long("total") > 0).Take(6)) { double p = 1 - (double)v.Long("free") / v.Long("total"); dc.Full(L.Split(Raw(v.Str("id")), Raw(I18n.F("{0} 남음 / {1}", U.Size(v.Long("free")), U.Size(v.Long("total"))), true)), new TProgress { Value = p, Fill = p > .9 ? T.Danger : null }); } grid.Children.Add(dc);
                var top = new TCard("바쁜 프로그램") { Width = W }; var tl = new StackPanel { Spacing = 5 }; top.Full(tl); grid.Children.Add(top); int n = 0;
                _live = async x =>
                {
                    var c = x.Sub("cpu"); var m = x.Sub("mem"); cpu.big.Text = c.Num("pct").ToString("0") + "%"; cpu.sub.Text = string.Join("  ·  ", new[] { c.Long("mhz") > 0 ? (c.Long("mhz") / 1000.0).ToString("0.0") + " GHz" : null, c.Has("temp") ? c.Num("temp").ToString("0") + " °C" : null, I18n.F("프로세스 {0}개", x.Int("procs")) }.Where(z => z != null)); cores.Set((c.List("cores") ?? new()).Select(Convert.ToDouble).ToArray());
                    mem.big.Text = m.Num("pct").ToString("0") + "%"; mem.sub.Text = I18n.F("{0} 가운데 {1} 사용", U.Size(m.Num("total")), U.Size(m.Num("used"))) + (m.Num("swapMax") > 0 ? "  ·  " + I18n.F("스왑 {0}", U.Size(m.Num("swap"))) : ""); mb.Value = m.Num("pct") / 100; var d = x.Sub("disk"); var t = x.Sub("net"); net.big.Text = "↓ " + U.Size(t.Num("rx")) + "/s"; net.sub.Text = "↑ " + U.Size(t.Num("tx")) + "/s  ·  " + I18n.F("디스크 읽기 {0}/s · 쓰기 {1}/s", U.Size(d.Num("read")), U.Size(d.Num("write")));
                    if (tb.big != null) { var l = HostLink.Rows(x["temps"]); if (l.Count > 0) { var hot = l.OrderByDescending(z => z.Num("c")).First(); tb.big.Text = hot.Num("c").ToString("0") + " °C"; tb.sub.Text = string.Join("\n", l.Take(6).Select(z => z.Str("name") + "   " + z.Num("c").ToString("0") + " °C")); } }
                    if (gt.big != null) { var o = HostLink.Rows(x["gpu"]).FirstOrDefault(); if (o != null) { gt.big.Text = o.Has("pct") ? o.Num("pct").ToString("0") + "%" : I18n.T("모름"); gt.sub.Text = o.Str("name") + (o.Num("memTotal") > 0 ? "  ·  " + U.Size(o.Num("memUsed")) + " / " + U.Size(o.Num("memTotal")) : "") + (o.Has("temp") ? "  ·  " + o.Num("temp").ToString("0") + " °C" : "") + (o.Has("pct") ? "" : "\n" + I18n.T("이 그래픽은 사용률을 보통 사용자에게 알려 주지 않습니다.")); } }
                    if (bat.big != null && x.Sub("battery") is { } b) { bat.big.Text = b.Int("pct") + "%"; bat.sub.Text = I18n.T(b.Bool("ac") ? "전원에 연결됨" : "배터리로 쓰는 중"); }
                    if (n++ % 2 == 0) try { int gg = _gen; var ps = await HostLink.List("proc.list"); if (gg != _gen) return; tl.Children.Clear(); foreach (var q in ps.GroupBy(z => z.Str("name")).Select(z => (n: z.Key, c: z.Sum(y => y.Num("cpu")), m: z.Sum(y => y.Num("mem")))).OrderByDescending(z => z.c * 3 + z.m / 3e8).Take(6)) tl.Children.Add(L.Split(Raw(q.n), Raw(q.c.ToString("0.0") + "%   " + U.Size(q.m), true))); } catch (Exception) { }
                }; _live(s); if (!Shot.On) _tick.Start();
            });
        }
        async Task Sample() { try { var s = await HostLink.Get("sys.stats", "look", true); if (s != null) _live?.Invoke(s); } catch (Exception) { } }

        // ───────────── 오늘 · 바로 고침 ─────────────
        void Care(StackPanel f)
        {
            if (_at > 0) { Then(f); return; } Header(f, "오늘과 바로 고침", "확실한 것만 말하고, 적힌 그대로만 하고, 되돌릴 수 있습니다."); Load(f, async () =>
            {
                int g = _gen; var t = await HostLink.Get("care.today"); var x = await HostLink.Get("fix.list"); var mo = await HostLink.Get("moment.list"); if (g != _gen) return; var c = new TCard("오늘의 컴퓨터"); c.Full(Bold(t.Str("head") ?? "")); foreach (var l in HostLink.Rows(t["lines"])) { var r = Raw(l.Str("text")); r.Foreground = l.Str("level") switch { "bad" => T.Danger, "warn" => T.Warn, _ => T.Text }; c.Full(r); } f.Children.Add(c);
                var items = HostLink.Rows(x["items"]); if (items.Count == 0) f.Children.Add(new TCard("바로 고침").Full(L.Text(x.Bool("reading") ? "살펴보는 중입니다…" : "고칠 것이 없습니다.", true)));
                foreach (var i in items)
                {
                    var k = new TCard(K(i.Str("title")), K(i.Str("why"))); foreach (var w in i.Strs("will")) k.Full(Raw("→ " + w)); if (i.Str("undo") is { Length: > 0 } u) k.Full(Raw(I18n.T("되돌리기") + ": " + u, true));
                    k.Full(L.Row(i.Str("page") != null ? new TButton("자세히 (웹 페이지)", BtnKind.Normal, "external", () => _ = OpenWeb()) : new TButton("적힌 대로 하기", BtnKind.Primary, "check", async () => { if (await Do("fix.do", "했습니다.", "id", i["id"], "seen", i["seen"])) RefreshPage(); }), new TButton("이대로 두기", BtnKind.Ghost, null, async () => { await Do("fix.hide", null, "id", i["id"], "on", true); RefreshPage(); }))); f.Children.Add(k);
                }
                var log = HostLink.Rows(x["log"]).Where(z => z.Bool("undo")).Take(5).ToList(); if (log.Count > 0) { var k = new TCard("한 일"); foreach (var a in log) k.Full(L.Split(Raw(When(a.Long("t")) + "   " + string.Join(" · ", a.Strs("did"))), new TButton("되돌리기", BtnKind.Normal, "back", async () => { if (await Do("fix.undo", "되돌렸습니다.", "id", a["id"])) RefreshPage(); }))); f.Children.Add(k); }
                Moments(f, mo);
            });
        }
        // ───────────── 그때 보기 ─────────────
        long _at; int _mins = 15; void Go(long at) { _at = at; if (Page == "care") RefreshPage(); else ShowPage("care"); }
        /// <summary>눈에 띄는 때 · 메모 · 블랙박스</summary>
        void Moments(StackPanel f, Obj o)
        {
            var c = new TCard("그때 보기", "컴퓨터가 꺼졌거나 느렸던 때를 고르면, 그 앞뒤에 있었던 일을 한곳에 모아 보여 줍니다."); var l = HostLink.Rows(o["items"]).Take(8).ToList(); if (l.Count == 0) c.Full(L.Text("지난 30일에 눈에 띄는 때가 없습니다.", true)); foreach (var x in l) { var r = Raw(When(x.Long("t")) + "   " + x.Str("text")); r.Foreground = x.Str("level") == "bad" ? T.Danger : T.Text; c.Full(L.Split(r, new TButton("보기", BtnKind.Normal, null, () => Go(x.Long("t"))))); }
            var at = new TInput(190, "2027-01-02 14:30"); c.Full(L.Row(at, new TButton("이때 보기", BtnKind.Normal, "search", () => { if (DateTime.TryParse(at.Text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var d) && U.Unix(d) is var v && v <= U.Now && v > U.Now - 366 * 86400L) Go(v); else Toast("날과 시각을 2027-01-02 14:30 처럼 적으세요."); }))); f.Children.Add(c);
            var n = new TCard("메모", "부품을 바꾸거나 무엇을 설치한 날을 적어 두면, 나중에 그때와 견주기 쉽습니다."); var ti = new TInput(360, "예: 램을 바꿈"); n.Full(L.Row(ti, new TButton("적기", BtnKind.Normal, "edit", async () => { if ((ti.Text ?? "").Trim().Length > 0 && await Do("note.add", "적었습니다.", "text", ti.Text)) RefreshPage(); }))); foreach (var x in HostLink.Rows(o["notes"]).Take(8)) n.Full(L.Split(Raw(When(x.Long("t")) + "   " + x.Str("text")), L.Row(new TButton("그때", BtnKind.Ghost, null, () => Go(x.Long("t"))), new TButton("지우기", BtnKind.Ghost, null, async () => { if (await Dialogs.Confirm(this, "이 메모를 지울까요?", "지우기") && await Do("note.del", null, "id", x["id"])) RefreshPage(); })))); f.Children.Add(n);
            bool on = o.Bool("box"); var b = new TCard("블랙박스", "1분에 한 번 바쁜 프로그램의 이름을 적어, 컴퓨터가 갑자기 꺼져도 마지막에 무엇이 바빴는지 남깁니다. 7일치만, 이 컴퓨터 안에만 있습니다."); var sw = new TCheck("바쁜 프로그램 적어 두기") { Checked = on }; sw.CheckedChanged += async (s, e) => { if (sw.Checked == on) return; if (!sw.Checked && !await Dialogs.Confirm(this, "블랙박스를 끌까요? 지금까지 적은 것도 지웁니다.", "끄기")) { sw.Checked = true; return; } if (await Do("care.box", null, "on", sw.Checked)) on = sw.Checked; else sw.Checked = on; }; f.Children.Add(b.Full(sw));
        }
        void Then(StackPanel f)
        {
            long at = _at; Header(f, I18n.F("그때 보기: {0}", When(at)), "적어 둔 기록을 때로 모은 것입니다. 기록에 없는 일은 나오지 않습니다."); var w = new TCombo(140, "앞뒤 5분", "앞뒤 15분", "앞뒤 1시간", "앞뒤 3시간") { SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 5, 15, 60, 180 }, _mins)) }; w.SelectionChanged += (s, e) => { int m = new[] { 5, 15, 60, 180 }[Math.Max(0, w.SelectedIndex)]; if (m != _mins) { _mins = m; RefreshPage(); } };
            f.Children.Add(L.Row(new TButton("목록으로", BtnKind.Normal, "back", () => Go(0)), new TButton("앞으로", BtnKind.Normal, null, () => Go(at - _mins * 60)), new TButton("뒤로", BtnKind.Normal, null, () => Go(Math.Min(U.Now, at + _mins * 60))), w)); Load(f, async () =>
            {
                int g = _gen; var o = await HostLink.Get("moment.get", "t", at, "mins", _mins); if (g != _gen) return; var c = new TCard(); var hd = Bold(o.Str("head"), 17); if (o.Str("level") == "bad") hd.Foreground = T.Danger; c.Full(hd); if (o.Str("before") is { Length: > 0 } bf) c.Full(Raw(bf));
                var pt = (o["points"] as System.Collections.IEnumerable)?.Cast<object>().Select(x => (x as System.Collections.IEnumerable)?.Cast<object>().ToList()).Where(x => x?.Count >= 6).ToList() ?? new(); if (pt.Count > 1) foreach (var (i, n) in new[] { (1, "CPU"), (2, I18n.T("메모리")) }) { var v = pt.Select(x => x[i] == null ? (double?)null : Convert.ToDouble(x[i])).ToList(); var sp = new Spark(); sp.Set(v); c.Full(Raw(I18n.F("{0}: 평균 {1}%, 높을 때 {2}%", n, Math.Round(v.Average() ?? 0), Math.Round(v.Max() ?? 0)), true), sp); }
                var busy = HostLink.Rows(o["busy"]); if (busy.Count > 0) c.Full(Raw(I18n.T("바쁘던 프로그램") + ": " + string.Join(", ", busy.Select(x => x.Str("name") + " " + x.Num("cpu").ToString("0") + "%")))); f.Children.Add(c);
                var l = new TCard("있었던 일"); var rows = HostLink.Rows(o["lines"]).Where(x => x.Str("kind") != "who").ToList(); if (rows.Count == 0) l.Full(L.Text("적힌 것이 없습니다.", true)); foreach (var x in rows.Take(80)) { var r = Raw(DateTimeOffset.FromUnixTimeSeconds(x.Long("t")).LocalDateTime.ToString("HH:mm") + "   " + x.Str("text") + (x.Str("sub") is { Length: > 0 } s ? "  ·  " + s : "")); r.Foreground = x.Str("level") switch { "bad" => T.Danger, "warn" => T.Warn, _ => T.Text }; l.Full(r); } f.Children.Add(l); foreach (var m in o.Strs("missing")) f.Children.Add(L.Text(K(m), true));
            });
        }
        static string When(long t) => t <= 0 ? "-" : DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("MM-dd HH:mm");

        // ───────────── 켜짐 · 꺼짐 ─────────────
        void Power(StackPanel f)
        {
            Header(f, "켜짐과 꺼짐", "시스템 기록과 RackUp 이 남긴 표시로 만들었습니다. 기록에 없는 것은 모른다고 말합니다."); Load(f, async () =>
            {
                int g = _gen; var o = await HostLink.Get("power.log", "days", 30); if (g != _gen) return; string P(string k) => o[k] == null ? I18n.T("모름") : Convert.ToDouble(o[k]).ToString("0.#") + "%"; f.Children.Add(new TCard("요약").Row("켜진 때", Raw(When(o.Long("boot")) + "  ·  " + U.Dur(o.Long("now") - o.Long("boot")))).Row("7일 동안 켜져 있던 시간", Raw(P("up"))).Row("30일 동안 켜져 있던 시간", Raw(P("up30"))).Row("갑자기 꺼진 횟수 (30일)", Raw(o.Int("lost30").ToString())));
                if (o.Str("source") == "beat") f.Children.Add(L.Note("시스템 기록(journal · wtmp)을 읽지 못해 RackUp 이 켜져 있던 때만으로 만들었습니다.", true)); var l = new TList { Height = 380, EmptyText = "아직 기록이 없습니다." }; l.Col("언제", 165).Col("무엇", 500); l.SetRows(HostLink.Rows(o["entries"]).Select(e => new TRow(e, DateTimeOffset.FromUnixTimeSeconds(e.Long("t")).LocalDateTime.ToString("yyyy-MM-dd HH:mm"), K(e.Str("text"))) { Fore = e.Str("kind") == "lost" ? T.Danger : null }.K(e.Long("t"), e.Str("text")))); f.Children.Add(new TCard("기록").Full(l));
                var st = await HostLink.Get("power.state"); var rd = await HostLink.Get("power.ready"); if (g != _gen) return; var qc = new TCard("지금 꺼도 될까요?", "사람, 바쁜 CPU · 디스크 · 네트워크, 원격 접속, RackUp 이 하는 일을 살핍니다."); qc.Full(Bold(I18n.T(rd.Bool("ok") ? "쓰는 낌새가 없습니다. 지금 꺼도 될 것 같습니다." : HostLink.Rows(rd["busy"]).Count > 0 ? "아직 쓰고 있습니다." : "꺼도 되는지 알 수 없습니다."))); foreach (var b in HostLink.Rows(rd["busy"])) qc.Full(Raw("· " + b.Str("text"))); if (rd.Strs("unknown").Count > 0) qc.Full(Raw(I18n.T("알 수 없는 것") + ": " + string.Join(" · ", rd.Strs("unknown")), true));
                if (st.Sub("quiet") is { } q) qc.Full(L.Row(Raw(I18n.F("조용해지면 {0}: 기다리는 중", I18n.T(q.Str("act") switch { "restart" => "다시 시작", "sleep" => "절전", "hibernate" => "최대 절전", _ => "끄기" }))), new TButton("취소", BtnKind.Normal, "close", async () => { await Do("power.cancel", "취소했습니다."); RefreshPage(); })));
                else { var qa = new TCombo(130, "끄기", "다시 시작", "절전"); qa.SelectedIndex = 0; var qm = new TCombo(190, "5분 안 쓰면", "10분 안 쓰면", "30분 안 쓰면", "1시간 안 쓰면"); qm.SelectedIndex = 1; qc.Full(L.Text("쓰지 않게 되면 저절로 하기. 1분 전에 알리고, 그사이 누가 쓰기 시작하면 다시 기다립니다. 12시간 안에 그런 때가 없으면 하지 않습니다.", true), L.Row(qa, qm, new TButton("기다리기", BtnKind.Normal, "power", async () => { if (await Dialogs.Confirm(this, "쓰지 않게 되면 저절로 할까요? 저장하지 않은 문서를 먼저 확인하세요.", "기다리기") && await Do("power.quiet", "기다립니다.", "act", new[] { "shutdown", "restart", "sleep" }[qa.SelectedIndex], "mins", new[] { 5, 10, 30, 60 }[qm.SelectedIndex], "hours", 12)) RefreshPage(); }))); } f.Children.Add(qc);
                var pw = new TCard("전원", "30초 뒤에 하고, 그동안 취소할 수 있습니다. 저장하지 않은 문서를 먼저 확인하세요."); TButton B(string text, string act, string ic) => new(text, BtnKind.Normal, ic, async () => { if (await Dialogs.Confirm(this, I18n.F("{0}: 30초 뒤에 할까요?", I18n.T(text)), text) && await Do("power.do", null, "act", act, "secs", 30)) Banner(I18n.F("{0}: 30초 뒤에 합니다.", I18n.T(text)), ("취소", async () => { Banner(null); await Do("power.cancel", "취소했습니다."); }, true)); }); f.Children.Add(pw.Full(L.Row(B("절전", "sleep", "moon"), B("다시 시작", "restart", "refresh"), B("끄기", "shutdown", "power"))));
            });
        }

        // ───────────── 서비스 ─────────────
        Control Services()
        {
            var l = new TList { EmptyText = "읽는 중입니다…" }; l.Col("서비스", 250).Col("설명", 330).Col("상태", 90).Col("켤 때", 90); var find = new TInput(220, "찾기"); List<Obj> all = new(); static string St(string s) => s switch { "running" => "켜짐", "done" => "마침", "failed" => "실패", "starting" => "켜는 중", "stopping" => "끄는 중", _ => "꺼짐" }; static string Ty(string s) => s switch { "auto" => "저절로", "manual" => "직접", "disabled" => "막음", "static" => "딸려서", _ => s };
            void Fill() { var q = (find.Text ?? "").Trim(); l.SetRows(all.Where(s => q == "" || s.Str("name").Contains(q, StringComparison.OrdinalIgnoreCase) || (s.Str("title") ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Str("state") switch { "failed" => 0, "running" => 1, _ => 2 }).ThenBy(s => s.Str("name")).Select(s => new TRow(s, K(s.Str("name")), K(s.Str("title")), I18n.T(St(s.Str("state"))), I18n.T(Ty(s.Str("start")))) { Fore = s.Str("state") == "failed" ? T.Danger : null }.K(s.Str("name"), s.Str("title"), s.Str("state"), s.Str("start")))); } find.TextChanged += (s, e) => Fill();
            async void Read() { int g = ++_gen; if (!HostLink.Up) { l.EmptyText = "RackUp 을 켜는 중입니다…"; return; } try { var r = await HostLink.List("svc.list"); if (g != _gen) return; all = r; l.EmptyText = "맞는 서비스가 없습니다."; Fill(); } catch (Exception ex) { l.EmptyText = K(ex.Message); l.SetRows(Array.Empty<TRow>()); } } Read();
            async Task Act(string act, string text) { if (l.SelectedRow?.Tag is not Obj s) { Toast("서비스를 먼저 고르세요."); return; } if (!await Dialogs.Confirm(this, I18n.F(act == "start" ? "'{0}' 서비스를 켤까요?" : act == "stop" ? "'{0}' 서비스를 끌까요? 이 서비스를 쓰는 다른 것도 멈출 수 있습니다." : "'{0}' 서비스를 껐다가 다시 켤까요?", s.Str("title") ?? s.Str("name")), text)) return; if (await Do("svc.act", "했습니다.", "name", s["name"], "act", act)) Read(); }
            return FillPage("서비스", "보는 것은 누구나, 시스템 서비스를 켜고 끄는 것은 관리자 확인을 받은 뒤에만 합니다.", l, L.Row(find, new TButton("켜기", BtnKind.Normal, "play", () => _ = Act("start", "켜기")), new TButton("끄기", BtnKind.Normal, "stop", () => _ = Act("stop", "끄기")), new TButton("다시 켜기", BtnKind.Normal, "refresh", () => _ = Act("restart", "다시 켜기")), new TButton("새로 고침", BtnKind.Ghost, null, Read)));
        }

        // ───────────── 다른 기기 ─────────────
        static Obj _pin;
        void Access(StackPanel f)
        {
            Header(f, "다른 기기", "휴대폰의 RackUp 앱이나 다른 컴퓨터의 브라우저로 이 컴퓨터를 봅니다. 켜기 전에는 이 컴퓨터 안에서만 통합니다."); Load(f, async () =>
            {
                int g = _gen; var o = await HostLink.Get("host.state"); var c = o.Sub("config"); var p = await HostLink.List("pair.list"); var d = await HostLink.Get("dev.list"); if (g != _gen) return; bool on = c.Bool("remote");
                foreach (var r in p) f.Children.Add(new TCard("새 기기가 연결하려고 합니다", K(r.Str("name") + "  ·  " + r.Str("ip"))).Full(L.Row(L.Text("그 기기에 보이는 번호와 같은지 확인하세요:"), Bold(r.Str("match"), 22)), L.Row(new TButton("허용하고 PIN 보기", BtnKind.Primary, "check", async () => { try { var a = await HostLink.Get("pair.allow", "id", r["id"], "role", "admin", "trust", "always", "files", true, "confirm", true); await Dialogs.Info(this, I18n.F("그 기기에 이 PIN 을 넣으세요: {0}\n{1}분 안에 한 번만 통합니다.", a.Str("pin").Insert(3, " "), a["minutes"])); } catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); } }), new TButton("거절", BtnKind.Danger, null, async () => { await Do("pair.deny", "거절했습니다.", "id", r["id"]); RefreshPage(); }))));
                var sw = new TCheck("다른 기기의 접속 받기 (집 · 회사 네트워크 안)") { Checked = on }; sw.CheckedChanged += async (s, e) => { if (sw.Checked == on) return; if (sw.Checked && !await Dialogs.Confirm(this, "같은 네트워크의 기기가 이 컴퓨터의 로그인 화면에 닿을 수 있게 됩니다. 들어오려면 여기서 만든 PIN 이나 암호가 있어야 합니다. 켤까요?", "켜기")) { sw.Checked = false; return; } await Do("host.set", null, "remote", sw.Checked); await Task.Delay(900); RefreshPage(); }; var a0 = new TCard("원격 접속").Full(sw); if (on) { foreach (var u in o.Strs("urls").Take(4)) a0.Full(L.Mono(u)); a0.Full(Raw(I18n.T("인증서 지문") + "  " + o.Sub("web")?.Str("fp"), true)); } f.Children.Add(a0);
                if (on && o.Str("fwHow") is { Length: > 0 } fw) f.Children.Add(new TCard("방화벽", "이 컴퓨터의 방화벽이 켜져 있습니다. 다른 기기가 닿지 못하면 아래 명령을 터미널에서 직접 실행하세요. RackUp 은 방화벽을 바꾸지 않습니다.").Full(L.Mono(fw), new TButton("명령 복사", BtnKind.Normal, "copy", () => { _ = NowApp.Copy(fw); Toast("복사했습니다."); })));
                if (on)
                {
                    var pc = new TCard("새 기기 더하기", "PIN 은 5분 동안 한 번만 통합니다. 휴대폰 앱에서는 QR 을 찍으면 됩니다."); if (_pin != null && _pin.Long("until") > U.Now) { var rows = HostLink.Rows2(await HostLink.Call("host.qr", "text", _pin.Str("link"))); if (g != _gen) return; pc.Full(L.Row(new QrView(rows, 190), new StackPanel { Spacing = 8, Margin = new Thickness(10, 0, 0, 0), Children = { Bold(_pin.Str("pin").Insert(3, " "), 34), Raw(I18n.F("{0} 까지", DateTimeOffset.FromUnixTimeSeconds(_pin.Long("until")).LocalDateTime.ToString("HH:mm")), true), new TButton("PIN 없애기", BtnKind.Ghost, "close", async () => { _pin = null; await Do("pin.drop", null); RefreshPage(); }) } })); }
                    else { var role = new TCombo(260, "관리자 (모두 할 수 있음)", "운영 (보기 · 켜고 끄기)", "보기만") { SelectedIndex = 0 }; pc.Row("이 기기가 할 수 있는 일", role).Full(new TButton("PIN 만들기", BtnKind.Primary, "key", async () => { try { _pin = await HostLink.Get("pin.new", "role", new[] { "admin", "operate", "view" }[role.SelectedIndex], "trust", "always", "files", true, "confirm", true); RefreshPage(); } catch (Exception ex) { await Dialogs.Error(this, K(ex.Message)); } })); } f.Children.Add(pc);
                }
                var ds = HostLink.Rows(d["devices"]); var ss = HostLink.Rows(d["sessions"]).Where(s => s.Str("via") != "local").ToList(); var dc = new TCard("기억한 기기"); if (ds.Count == 0) dc.Full(L.Text("아직 없습니다.", true)); foreach (var x in ds) dc.Full(L.Split(L.Stack(Raw(x.Str("name")), Raw(I18n.T(x.Str("role") switch { "admin" => "관리자", "operate" => "운영", _ => "보기" }) + "  ·  " + I18n.F("마지막 {0}", When(x.Long("lastSeen"))) + "  ·  " + x.Str("lastIp"), true)), new TButton("지우기", BtnKind.Ghost, "trash", async () => { if (await Dialogs.Confirm(this, I18n.F("{0} 을(를) 지울까요? 다시 쓰려면 새 PIN 이 있어야 합니다.", x.Str("name")), "지우기", danger: true)) { await Do("dev.del", "지웠습니다.", "id", x["id"]); RefreshPage(); } })));
                if (ds.Count + ss.Count > 0) dc.Full(L.Row(Raw(I18n.F("지금 연결 {0}개", ss.Count), true), new TButton("모두 끊기", BtnKind.Danger, "close", async () => { if (await Dialogs.Confirm(this, "지금 연결된 것을 모두 끊을까요? 기억한 기기는 다시 들어올 수 있습니다.", "모두 끊기", danger: true)) { await Do("host.kick", "끊었습니다."); RefreshPage(); } }))); f.Children.Add(dc);
                f.Children.Add(L.Text("인터넷에서 닿게 하기 · 연결 코드 · 암호 계정 · 기기마다의 자세한 권한은 웹 페이지의 설정에 있습니다.", true));
            });
        }

        // ───────────── 처음 설정 · 설정 ─────────────
        public override IEnumerable<WizardStep> WizardSteps() => new[] { Wizard.Look(), new WizardStep("무엇을 하나", "RackUp 은 이 컴퓨터의 상태를 읽어 보여 줍니다. 처음에는 이 컴퓨터 안에서만 통하고, 아무것도 바꾸지 않습니다.", p => p.Children.Add(new TCard().Full(L.Text("다른 기기에서 보기 · 관리 권한 · 창 없이 늘 켜 두기는 모두 꺼져 있습니다. 필요할 때 '다른 기기' 와 '설정' 에서 켜세요."), L.Text("상태 그래프와 켜짐 기록은 이 컴퓨터에만 남습니다. 배터리로 쓸 때는 덜 자주 재서 전기를 아낍니다.", true)))), Wizard.System_() };
        void More(StackPanel f)
        {
            bool can = !Shot.On && RackUp.Lin.LService.Can || Shot.On, on = !Shot.On && RackUp.Lin.LService.On; TCheck C(string key, string text, Action after = null) { var c = new TCheck(text) { Checked = Kit.GetBool(key, true) }; c.CheckedChanged += (s, e) => { Kit.Set(key, c.Checked); after?.Invoke(); }; return c; }
            var run = new TCard("켜 두기"); if (_tray) run.Full(C("tray.stay", "창을 닫아도 알림 영역에서 계속 켜 두기", MakeTray)); else run.Full(L.Text("이 데스크톱에는 알림 영역이 없습니다. 창을 닫으면 RackUp 도 끝납니다.", true)); run.Full(C("notify.pair", "새 기기가 연결을 요청하면 알리기"), C("notify.alert", "컴퓨터 상태 알림 보여 주기"));
            var sv = new TCheck("창이 없어도 늘 켜 두기 (내 systemd 사용자 서비스)") { Checked = on, IsEnabled = can }; sv.CheckedChanged += async (s, e) => { if (sv.Checked == RackUp.Lin.LService.On) return; bool want = sv.Checked; string err = null; await Task.Run(() => { try { if (want) HostLink.Give(); RackUp.Lin.LService.Set(want); } catch (Exception ex) { err = ex.Message; } }); HostLink.Again(); if (err != null) await Dialogs.Error(this, K(err)); else Toast(want ? "켰습니다. 로그인하면 저절로 켜집니다." : "껐습니다."); await Task.Delay(1200); RefreshPage(); }; run.Full(sv, L.Text(!can ? "이 시스템에는 systemd 가 없어 쓸 수 없습니다." : on && !RackUp.Lin.LService.Linger ? "로그인해 있는 동안 돕니다. 로그인하기 전에도 켜 두려면 터미널에서 'loginctl enable-linger' 를 직접 실행하세요." : "root 가 아니라 내 사용자로 돕니다.", true)); f.Children.Add(run);
            var ad = new TCard("관리 권한", "시스템 서비스를 켜고 끄기, 남의 프로세스 끝내기, 디스크 건강 읽기처럼 관리자만 할 수 있는 일에 씁니다. 정해진 일 목록만 받는 도우미가 따로 켜지고, 30분 안 쓰면 꺼집니다."); var st = L.Text("…", true); var b = new TButton("관리 권한 켜기", BtnKind.Normal, "lock") { IsEnabled = HostLink.Up }; ad.Full(st, b); f.Children.Add(ad); bool ready = false; b.Click += async (s, e) => { if (ready) await Do("host.unelevate", "껐습니다."); else await Elevate(); RefreshPage(); };
            async void Look() { if (!HostLink.Up) { st.Text = I18n.T("RackUp 을 켜는 중입니다…"); return; } try { ready = (await HostLink.Get("host.state")).Bool("helper"); st.Text = I18n.T(ready ? "켜져 있습니다." : "꺼져 있습니다."); if (ready) b.Text = I18n.T("관리 권한 끄기"); } catch (Exception ex) { st.Text = ex.Message; } } Look();
            f.Children.Add(new TCard("리눅스 판에 없는 것").Full(L.Text("Now 앱 다루기, 장면과 규칙(자동화), 앱마다 묶어 다루기와 상한, 메모리 자동 정리, 방화벽 · 업데이트 · 꾸러미를 바꾸는 일(보여 주기만 함), 블루 스크린 기록. 갑자기 꺼진 까닭은 리눅스가 남기지 않아 언제였는지만 알려 줍니다.", true)));
        }
    }
}

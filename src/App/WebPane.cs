// 호스트의 웹 페이지를 앱 안에서 보여 주는 칸 (WebView2).
//  지문이 등록된 것과 같은 인증서만 받고, 그 주소 밖으로는 나가지 않는다. 다른 링크는 기본 브라우저로.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NowKit;
using NowKit.UI;

namespace RackUpApp
{
    public sealed class WebPane : Panel
    {
        static Task<CoreWebView2Environment> _env;
        static Task<CoreWebView2Environment> Env() => _env ?? (_env = CoreWebView2Environment.CreateAsync(null, Path.Combine(Kit.DataDir, "webview"), new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection,msEdgeShopping --no-default-browser-check")));
        WebView2 _v; string _origin = "", _fp = ""; readonly string _kind; readonly FlowLayoutPanel _note; readonly Label _text; readonly TDots _dots; TButton[] _btns = new TButton[0]; int _run;
        /// <summary>페이지가 앱에 보낸 말 (같은 주소에서 온 것만)</summary>
        public event Action<Dictionary<string, object>> Message;
        public bool Loaded => _v?.CoreWebView2 != null; public CoreWebView2 Core => _v?.CoreWebView2;
        public Action Retry;

        public WebPane(string kind)
        {
            _kind = kind; var t = T.Cur; BackColor = t.Window; Dock = DockStyle.Fill;
            _text = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.None, Margin = new Padding(0, T.Dpi(10), 0, T.Dpi(14)) };
            _dots = new TDots { Anchor = AnchorStyles.None }; _note = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent };
            _note.Controls.Add(_dots); _note.Controls.Add(_text); Controls.Add(_note); Resize += (s, e) => Center();
        }
        void Center() { _text.MaximumSize = new Size(Math.Max(T.Dpi(200), Math.Min(T.Dpi(560), ClientSize.Width - T.Dpi(40))), 0); _note.Location = new Point(Math.Max(0, (ClientSize.Width - _note.Width) / 2), Math.Max(0, (ClientSize.Height - _note.Height) / 2)); }
        /// <summary>글과 단추만 보이는 상태 (기다림 · 문제)</summary>
        public void Say(string text, bool wait, params TButton[] btns)
        {
            foreach (var b in _btns) { _note.Controls.Remove(b); b.Dispose(); } _btns = btns; _text.Text = text; _dots.Visible = wait; foreach (var b in btns) { b.Anchor = AnchorStyles.None; _note.Controls.Add(b); }
            if (_v != null) _v.Visible = false; _note.Visible = true; _note.BringToFront(); Center();
        }
        public static bool Runtime { get { try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); } catch { return false; } } }

        /// <summary>주소 열기. fp = 받아도 되는 인증서 지문 (SHA-256, 대문자 16진수. 콜론은 무시)</summary>
        public async Task Go(string origin, string fp, string hash)
        {
            int run = ++_run; _origin = origin.TrimEnd('/'); _fp = Norm(fp); Say(I18n.T("화면을 여는 중입니다"), true);
            if (_v == null)
            {
                var v = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = T.Cur.Window, Visible = false, AllowExternalDrop = _kind == "pc" }; _v = v; Controls.Add(v);
                try { await v.EnsureCoreWebView2Async(await Env()); } catch (Exception ex) { if (IsDisposed || run != _run) return; Kit.Log("WebView2: " + ex.Message); _env = null; Unload(); Broken(); return; }
                if (IsDisposed || _v != v) return; Wire(v.CoreWebView2);
                await v.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(Inject());
            }
            if (IsDisposed || run != _run) return; await _v.CoreWebView2.ClearServerCertificateErrorActionsAsync(); if (IsDisposed || run != _run || _v?.CoreWebView2 == null) return;
            _v.CoreWebView2.Navigate(_origin + "/?" + run + (hash ?? ""));
        }
        void Broken() => Say(I18n.T("이 PC 에 WebView2 가 없어 앱 안에서 화면을 보여 줄 수 없습니다. 브라우저로 여는 것은 됩니다."), false, OpenOut == null ? new[] { Again() } : new[] { Out(), Again() });
        /// <summary>기본 브라우저로 여는 길 (내 PC 만)</summary>
        public Action OpenOut; TButton Out() { var b = new TButton("브라우저로 열기", BtnKind.Primary); b.Click += (s, e) => OpenOut(); return b; }
        TButton Again() { var b = new TButton("다시 시도", BtnKind.Primary); b.Click += (s, e) => Retry?.Invoke(); return b; }
        /// <summary>화면을 내려 메모리를 돌려줌 (알림 영역에 오래 있을 때)</summary>
        public void Unload() { _run++; var v = _v; _v = null; if (v != null) { Controls.Remove(v); v.Dispose(); } }
        protected override void Dispose(bool d) { if (d) Unload(); base.Dispose(d); }

        static string Norm(string fp) => new string((fp ?? "").Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        bool Mine(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.UserInfo.Length == 0 && string.Equals(u.GetLeftPart(UriPartial.Authority), new Uri(_origin).GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
        static void Outside(string uri, bool user) { if (user && Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https") Kit.Open(u.AbsoluteUri); }

        void Wire(CoreWebView2 c)
        {
            var s = c.Settings; s.AreDevToolsEnabled = false; s.IsStatusBarEnabled = false; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false; s.AreHostObjectsAllowed = false; s.IsSwipeNavigationEnabled = false; s.AreDefaultContextMenusEnabled = true; s.IsZoomControlEnabled = true;
            c.ServerCertificateErrorDetected += (o, e) => { string got = null; try { using (var h = SHA256.Create()) got = BitConverter.ToString(h.ComputeHash(e.ServerCertificate.ToX509Certificate2().RawData)).Replace("-", ""); } catch (Exception ex) { Kit.Log("인증서 읽기: " + ex.Message); } bool ok = Mine(e.RequestUri.Replace("wss://", "https://")) && _fp.Length == 64 && got == _fp; e.Action = ok ? CoreWebView2ServerCertificateErrorAction.AlwaysAllow : CoreWebView2ServerCertificateErrorAction.Cancel; if (!ok) { Kit.Log("인증서를 받지 않음: " + (Mine(e.RequestUri.Replace("wss://", "https://")) ? _fp.Length != 64 ? "견줄 지문을 아직 받지 못함" : "지문이 등록한 것과 다름 " + (got ?? "?").Substring(0, Math.Min(8, (got ?? "?").Length)) : "다른 주소") + " (" + e.ErrorStatus + ")"); _wrong = true; } };
            c.NavigationStarting += (o, e) => { if (Mine(e.Uri)) return; e.Cancel = true; Outside(e.Uri, e.IsUserInitiated); };
            c.FrameNavigationStarting += (o, e) => { if (!Mine(e.Uri) && e.Uri != "about:blank") e.Cancel = true; };
            c.NewWindowRequested += (o, e) => { e.Handled = true; Outside(e.Uri, e.IsUserInitiated); };
            c.PermissionRequested += (o, e) => { e.State = CoreWebView2PermissionState.Deny; e.Handled = true; };
            c.NavigationCompleted += (o, e) =>
            {
                if (IsDisposed || _v == null) return; if (e.IsSuccess) { _wrong = false; _again = 0; _note.Visible = false; _v.Visible = true; _v.BringToFront(); return; } if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                // 내 PC 는 호스트가 막 다시 켜지는 중일 수 있으니 조용히 몇 번 더 (표 · 지문을 새로 받아서)
                if (_kind == "pc" && _again < 3) { _again++; _wrong = false; Say(I18n.T("화면을 여는 중입니다"), true); int run = _run; var t = new Timer { Interval = 1200 }; t.Tick += (x, y) => { t.Dispose(); if (!IsDisposed && run == _run) Retry?.Invoke(); }; t.Start(); return; }
                Say(I18n.T(_wrong && _kind == "peer" ? "그 주소의 인증서 지문이 등록할 때와 다릅니다. 다른 PC 이거나 누군가 끼어든 것일 수 있어 열지 않았습니다. 그 PC 에서 인증서를 새로 만들었다면 목록에서 지우고 다시 추가하세요." : _kind == "pc" ? "화면을 열지 못했습니다. 관리 기능이 켜지는 중일 수 있습니다." : "그 PC 에 닿지 못했습니다. 켜져 있는지, RackUp 의 원격 접속이 켜져 있는지 확인하세요."), false, Again()); _wrong = false;
            };
            c.ProcessFailed += (o, e) => { Kit.Log("WebView2 멈춤: " + e.ProcessFailedKind); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { _env = null; BeginInvoke(new Action(() => { Unload(); Say(I18n.T("화면을 그리는 부분이 멈췄습니다."), false, Again()); })); } else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) try { c.Reload(); } catch { } };
            c.WebMessageReceived += (o, e) => { if (!Mine(e.Source)) return; Dictionary<string, object> m = null; try { m = MiniJson.Obj(MiniJson.Parse(e.WebMessageAsJson)); } catch { } if (m != null) Message?.Invoke(m); };
        }
        bool _wrong; int _again;
        /// <summary>앱의 테마 · 언어를 페이지에 그대로. 시작 애니메이션은 앱이 이미 보여 줬으므로 끔</summary>
        string Inject()
        {
            string th = T.Cur.Dark ? "dark" : "light"; return "(function(){if(location.protocol!=='https:')return;Object.defineProperty(window,'__rackup',{value:Object.freeze({kind:'" + _kind + "'})});try{var s=localStorage;s.setItem('now.theme','" + th + "');s.setItem('mn.lang','" + (I18n.En ? "en" : "ko") + "');s.setItem('mn.boot','0');s.setItem('mn.web',JSON.stringify({boot:false,theme:'" + th + "'}));" + (_kind == "pc" ? "s.removeItem('mn.out');" : "") + "}catch(e){}})();";
        }
    }
}

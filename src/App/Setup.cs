// 처음 설정: 모양 → 다른 기기에서 접속 → 켜기 → 끝. 모든 단계를 건너뛸 수 있고, 건너뛰면 아무것도 바뀌지 않음 (원격 접속은 꺼진 채).
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using J = System.Collections.Generic.Dictionary<string, object>;

namespace RackUpApp
{
    internal static class Setup
    {
        static object Do(string op, J a = null, int ms = 60000) => Task.Run(() => HostLink.Call(op, a, ms)).GetAwaiter().GetResult();

        public static List<FirstRun.Step> Steps() => new List<FirstRun.Step>
        {
            FirstRun.LookStep(),
            new FirstRun.Step
            {
                Title = "다른 기기에서 접속", Desc = "휴대폰이나 다른 PC 에서 이 PC 를 보고 관리할 수 있게 합니다. 지금은 꺼져 있습니다.",
                Build = (w, f) =>
                {
                    var c = w.Card(f, "원격 접속"); var on = new TCheck("다른 기기의 접속을 받기"); var fw = new TCheck("Windows 방화벽에서 RackUp 허용하기 (관리자 확인이 한 번 뜹니다)") { Checked = true, Enabled = false }; on.CheckedChanged += (s, e) => fw.Enabled = on.Checked;
                    KitForm.Full(c, on); KitForm.Full(c, KitForm.Sub("같은 네트워크와 Tailscale 에서만 닿습니다. 인터넷에는 열지 않습니다.\n처음 접속하는 기기는 이 PC 에서 허용하고 PIN 을 넣어야 합니다.")); KitForm.Full(c, fw); KitForm.Full(c, KitForm.Sub("허용하지 않으면 켜 두어도 다른 기기에서 닿지 않을 수 있습니다."));
                    FirstRun.Para(f, "켜면 그 기기에서 이 PC 의 프로그램을 끄고 파일을 볼 수 있으니, 내가 쓰는 네트워크에서만 켜세요. 나중에 '내 PC' › 설정 › 연결에서 언제든 끌 수 있습니다.", true);
                    return () =>
                    {
                        if (!on.Checked) return true; if (Program.Demo) { FirstRun.Changes.Add(I18n.T("원격 접속: 켬")); return true; }
                        Do("host.set", MiniJson.O("remote", true)); FirstRun.Changes.Add(I18n.T("원격 접속: 켬"));
                        if (fw.Checked) try { var st = (J)Do("host.state"); if (!HostLink.B(st, "fwOk")) { var cf = HostLink.Sub(st, "config"); bool was = HostLink.Helper; if (!was) Do("host.elevate", null, 120000); Do("host.firewall", MiniJson.O("on", true, "port", cf["port"], "wanPort", cf["wanPort"])); if (!was) Do("host.unelevate"); } FirstRun.Changes.Add(I18n.T("Windows 방화벽: 허용함")); }
                            catch (HostError ex) { Dialogs.Info(w, ex.Message + "\n\n" + I18n.T("방화벽은 바꾸지 않았습니다. '내 PC' › 설정 › 연결에서 다시 할 수 있습니다.")); }
                        return true;
                    };
                }
            },
            new FirstRun.Step
            {
                Title = "켜기", Desc = "언제 켜져 있을지 정합니다.",
                Build = (w, f) =>
                {
                    var c = w.Card(f, "자동으로 켜기"); var a = new TCheck("Windows 에 로그인하면 자동으로 켜기 (알림 영역에서 시작)") { Checked = MainForm.AutoStart }; var t = new TCheck("창을 닫아도 알림 영역에서 계속 켜 두기") { Checked = Kit.GetBool("tray", true) }; KitForm.Full(c, a); KitForm.Full(c, t); KitForm.Full(c, KitForm.Sub("원격 접속은 RackUp 이 켜져 있을 때만 됩니다."));
                    return () => { if (a.Checked != MainForm.AutoStart) { MainForm.AutoStart = a.Checked; FirstRun.Changes.Add(I18n.T(a.Checked ? "로그인하면 자동으로 켜기: 켬" : "로그인하면 자동으로 켜기: 끔")); } if (t.Checked != Kit.GetBool("tray", true)) { Kit.Set("tray", t.Checked); FirstRun.Changes.Add(I18n.T(t.Checked ? "알림 영역에서 계속 켜 두기: 켬" : "알림 영역에서 계속 켜 두기: 끔")); } return true; };
                }
            },
            FirstRun.EndStep((w, f) => { FirstRun.Para(f, "시작하기를 누르면 이 PC 의 상태가 보입니다. 다른 기기를 연결하려면 왼쪽 메뉴의 '기기와 접속'에서 '새 기기 연결'을 누르세요."); }),
        };
    }
}

// 밖에서 들어오는 길 관리: UPnP(공유기에 포트 열기) · 연결 코드(P2P) · Tailscale 상태
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RackUp;

public sealed class Remote(Host h)
{
    readonly P2p.Listener _p2p = new(() => h.Cfg.ShownName, () => h.Web.P2pPort); Timer _t; public string External = "", UpnpState = "off", UpnpNote = ""; string _code; int _mapped; string Rec => Path.Combine(App.DataDir, "upnp.json"); readonly SemaphoreSlim _one = new(1);
    /// <summary>설정과 실제를 맞춤. UPnP 는 임대 1시간 · 20분마다 다시, 끄면 바로 지움</summary>
    public void Sync()
    {
        if (Demo.On) { External = h.Cfg.Wan ? "203.0.113.24" : ""; UpnpState = h.Cfg.Upnp ? "ok" : "off"; return; }
        if (h.Cfg.P2p && h.Cfg.P2pCode.Length > 0) { if (_code != h.Cfg.P2pCode) { _code = h.Cfg.P2pCode; _p2p.Start(_code); } } else { _code = null; _p2p.Stop(); }
        _t?.Dispose(); _t = null; bool want = h.Cfg.Remote && h.Cfg.Upnp && h.Cfg.Wan; if (want) _t = new Timer(_ => _ = Task.Run(Map), null, 0, 20 * 60 * 1000); else _ = Task.Run(Unmap);
    }
    async Task Map()
    {
        await _one.WaitAsync(); try
        {
            UpnpState = "wait"; var g = await Upnp.Find(); if (g == null) { UpnpState = "fail"; UpnpNote = L.S("공유기가 답하지 않습니다. 공유기 설정에서 UPnP 를 켜거나 포트 포워딩을 직접 하세요.", "The router did not answer. Turn on UPnP in the router or forward the port yourself."); return; }
            if (_mapped != 0 && _mapped != h.Cfg.UpnpPort) await Upnp.Del(g, _mapped); App.WriteAtomic(Rec, new Obj("port", h.Cfg.UpnpPort).ToString()); await Upnp.Add(g, h.Cfg.WanPort, h.Cfg.UpnpPort); _mapped = h.Cfg.UpnpPort; External = await Upnp.Ip(g);
            bool cg = IPAddress.TryParse(External, out var ip) && (Addr.IsPrivate(ip) || Addr.InCidr(ip, "100.64.0.0/10")); UpnpState = cg ? "cgnat" : "ok"; UpnpNote = cg ? L.S("포트는 열렸지만 통신사가 주소를 나눠 쓰고 있어 밖에서 닿지 않습니다. Tailscale 이나 연결 코드를 쓰세요.", "The port is open, but your provider shares the address, so it cannot be reached. Use Tailscale or a connection code.") : ""; Log.Write("upnp: " + UpnpState);
        }
        catch (Exception ex) { UpnpState = "fail"; UpnpNote = ex.Message; Log.Write("upnp: " + ex.Message); } finally { _one.Release(); h.Fire("host", new Obj("changed", true)); }
    }
    async Task Unmap()
    {
        await _one.WaitAsync(); try { int p = _mapped; if (p == 0 && File.Exists(Rec)) p = Json.TryObj(File.ReadAllText(Rec))?.Int("port") ?? 0; UpnpState = "off"; UpnpNote = ""; External = ""; if (p == 0) return; var g = await Upnp.Find(); if (g == null) return; await Upnp.Del(g, p); _mapped = 0; File.Delete(Rec); Log.Write("upnp: closed"); } catch (Exception ex) { Log.Write("upnp close: " + ex.Message); } finally { _one.Release(); }
    }
    public void Stop() { _t?.Dispose(); _p2p.Stop(); P2p.Client.CloseAll(); if (_mapped != 0) Task.Run(Unmap).Wait(5000); }
    public Obj State() { bool ts = App.Demo; string ip = App.Demo ? "100.101.102.103" : ""; if (!App.Demo) try { ip = Addr.TailscaleIp(); ts = ip.Length > 0; } catch { } return new Obj("upnp", UpnpState, "upnpNote", UpnpNote, "external", External, "p2p", h.Cfg.P2p, "p2pReady", Demo.On ? h.Cfg.P2p : _p2p.Brokers > 0, "p2pError", _p2p.Error, "p2pLinks", _p2p.Tunnels(), "tailscale", ts, "tailscaleIp", ip); }
}

/// <summary>UPnP IGD (RemoteNow 에서 가져옴): SSDP 로 공유기를 찾고 포트 매핑을 더하고 지움</summary>
public static class Upnp
{
    public sealed record Gw(string Control, string Service, IPAddress Local); static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 1 << 20 };
    public static async Task<Gw> Find()
    {
        using var u = new UdpClient(new IPEndPoint(IPAddress.Any, 0)); var gws = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).Distinct().ToList();
        foreach (var st in new[] { "urn:schemas-upnp-org:service:WANIPConnection:2", "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANPPPConnection:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:1" }) { var m = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {st}\r\n\r\n"); foreach (var a in gws.Append(IPAddress.Parse("239.255.255.250"))) try { await u.SendAsync(m, m.Length, new IPEndPoint(a, 1900)); } catch { } }
        var end = DateTime.UtcNow.AddSeconds(3); var seen = new HashSet<string>();
        while (DateTime.UtcNow < end)
        {
            using var c = new CancellationTokenSource(end - DateTime.UtcNow > TimeSpan.Zero ? end - DateTime.UtcNow : TimeSpan.Zero); UdpReceiveResult r; try { r = await u.ReceiveAsync(c.Token); } catch { break; } var mt = Regex.Match(Encoding.ASCII.GetString(r.Buffer), @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            // 답한 기기 자신의 주소만 믿음 (다른 곳을 가리키는 답은 무시)
            if (!mt.Success || !seen.Add(mt.Groups[1].Value) || !Uri.TryCreate(mt.Groups[1].Value, UriKind.Absolute, out var loc) || loc.Scheme != "http" || !gws.Any(g => g.ToString() == loc.Host)) continue;
            try { var x = XDocument.Parse(await Http.GetStringAsync(loc)); var ns = x.Root!.Name.Namespace; var s = x.Descendants(ns + "service").FirstOrDefault(e => ((string)e.Element(ns + "serviceType") ?? "") is var t && (t.Contains("WANIPConnection") || t.Contains("WANPPPConnection"))); if (s == null) continue; var ctl = new Uri(loc, (string)s.Element(ns + "controlURL")); if (ctl.Host != loc.Host) continue; using var k = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); k.Connect(loc.Host, loc.Port); return new Gw(ctl.ToString(), (string)s.Element(ns + "serviceType"), ((IPEndPoint)k.LocalEndPoint!).Address); } catch { }
        }
        return null;
    }
    static async Task<string> Soap(Gw g, string act, string args)
    {
        using var q = new HttpRequestMessage(HttpMethod.Post, g.Control) { Content = new StringContent($"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{act} xmlns:u=\"{g.Service}\">{args}</u:{act}></s:Body></s:Envelope>", Encoding.UTF8, "text/xml") }; q.Headers.TryAddWithoutValidation("SOAPAction", $"\"{g.Service}#{act}\"");
        using var r = await Http.SendAsync(q); var t = await r.Content.ReadAsStringAsync(); return r.IsSuccessStatusCode ? t : throw new Exception($"{act}: HTTP {(int)r.StatusCode} {Regex.Match(t, "<errorDescription>([^<]*)<").Groups[1].Value}".Trim());
    }
    public static async Task Add(Gw g, int port, int ext) { string A(int lease) => $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{ext}</NewExternalPort><NewProtocol>TCP</NewProtocol><NewInternalPort>{port}</NewInternalPort><NewInternalClient>{g.Local}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>RackUp</NewPortMappingDescription><NewLeaseDuration>{lease}</NewLeaseDuration>"; try { await Soap(g, "AddPortMapping", A(3600)); } catch { await Soap(g, "AddPortMapping", A(0)); } }
    public static async Task Del(Gw g, int ext) => await Soap(g, "DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{ext}</NewExternalPort><NewProtocol>TCP</NewProtocol>");
    public static async Task<string> Ip(Gw g) { try { return Regex.Match(await Soap(g, "GetExternalIPAddress", ""), "<NewExternalIPAddress>([^<]*)<").Groups[1].Value; } catch { return ""; } }
}

// 다른 Now 앱의 설명 파일(core/now/*.json, 앱마다 하나)과 그 안에서 쓰는 작은 말:
//   값 찾기  st.devices[me=true][0].name · _n = 개수 · #상태의 종료 코드는 상태._code
//   조건     a.b=1&c!=x · a>0 · a (있고 거짓이 아님)
//   글       "사용자 {server.users:count}명" · {drv:sum:free:size}
//  앱을 더할 때는 이 파일이 아니라 json 만 만들면 된다. 명령은 여기 적힌 것만 실행한다.
using System.Globalization;
using System.Text;

namespace RackUp;

public static class NowSpec
{
    static readonly object Lk = new(); static Dictionary<string, Obj> _all; static readonly Dictionary<string, byte[]> _icon = new(); static readonly HashSet<string> _extra = new();
    public static IReadOnlyDictionary<string, Obj> All { get { lock (Lk) { if (_all == null) Load(); return _all; } } }
    static void Load()
    {
        var d = new SortedDictionary<string, Obj>(StringComparer.OrdinalIgnoreCase); var asm = typeof(NowSpec).Assembly;
        foreach (var n in asm.GetManifestResourceNames().Where(x => x.StartsWith("now/")))
        {
            using var s = asm.GetManifestResourceStream(n); var m = new MemoryStream(); s.CopyTo(m); var id = Path.GetFileNameWithoutExtension(n); if (n.EndsWith(".png")) { _icon[id] = m.ToArray(); continue; } if (!n.EndsWith(".json")) continue;
            try { var o = Json.ParseObj(new UTF8Encoding(false).GetString(m.ToArray())); d[o.Str("id")] = o; } catch (Exception ex) { Log.Write("now spec " + n + ": " + ex.Message); }
        }
        Extra(d); _all = new(d, StringComparer.OrdinalIgnoreCase);
    }
    public static Obj Get(string id) => id != null && All.TryGetValue(id, out var o) ? o : throw new Fail("args", L.S("모르는 앱입니다.", "Unknown app."));
    /// <summary>프로그램 옆의 rackup-apps.json (있을 때만): {"apps":[{설명 파일과 같은 내용, "icon":"PNG base64"}]}. 안에 든 앱을 바꾸지는 못하고 더하기만 함.
    /// 믿는 정도는 프로그램 파일 자체와 같음 (같은 폴더에 쓸 수 있는 사람은 프로그램도 바꿀 수 있음). 네트워크나 원격 요청으로는 넣을 수 없음</summary>
    public static string ExtraFile => Path.Combine(AppContext.BaseDirectory, "rackup-apps.json");
    static void Extra(IDictionary<string, Obj> d)
    {
        try
        {
            var f = new FileInfo(ExtraFile); if (!f.Exists || f.Length > 4 << 20) return; foreach (var o in Rows(Json.ParseObj(File.ReadAllText(f.FullName)), "apps"))
            {
                var id = o.Str("id", ""); if (id.Length is 0 or > 40 || !id.All(char.IsAsciiLetterOrDigit) || d.ContainsKey(id) || !Path.GetFileName(o.Str("exe", "")).Equals(o.Str("exe"), StringComparison.Ordinal) || !o.Str("exe", "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { Log.Write("rackup-apps: skipped " + U.Cut(id, 40)); continue; }
                if (o.Str("icon") is { Length: > 0 } i) try { _icon[id] = Convert.FromBase64String(i); } catch (FormatException) { } o.Remove("icon"); d[id] = o; _extra.Add(id);
            }
        }
        catch (Exception ex) { Log.Write("rackup-apps: " + ex.Message); }
    }
    /// <summary>추가 파일로 더한 앱</summary>
    public static bool Added(string id) { _ = All; return _extra.Contains(id); }
    public static string Icon(string id) { _ = All; return _icon.TryGetValue(id, out var b) ? "data:image/png;base64," + Convert.ToBase64String(b) : null; }
    public static List<Obj> Rows(Obj s, string k) => s.List(k)?.OfType<Obj>().ToList() ?? new();
    public static string T(Obj o) => o == null ? null : L.Ko ? o.Str("ko") : o.Str("en");
    public static string Exe(Obj s) => s.Str("exe"); public static string Base(Obj s) => Path.GetFileNameWithoutExtension(Exe(s));
    /// <summary>실행 파일 이름들: 지금 이름, 그리고 이름이 바뀐 앱은 옛 이름(was)도. 아직 옛 버전이 설치된 PC 에서도 찾게</summary>
    public static IEnumerable<string> Exes(Obj s) { yield return Exe(s); if (s.Str("was") is { Length: > 0 } w) yield return w + ".exe"; }
    public static string ExeIn(Obj s, string dir) => Exes(s).FirstOrDefault(x => File.Exists(Path.Combine(dir, x)));

    /// <summary>버전 비교: have 가 min 이상인가 (모르면 아니오)</summary>
    public static bool AtLeast(string have, string min) { if (string.IsNullOrEmpty(min)) return true; return Version.TryParse(Pad(have), out var a) && Version.TryParse(Pad(min), out var b) && a >= b; }
    static string Pad(string v) { var p = new string((v ?? "").TakeWhile(c => char.IsAsciiDigit(c) || c == '.').ToArray()).Trim('.').Split('.', StringSplitOptions.RemoveEmptyEntries); return p.Length == 0 ? "" : string.Join(".", p.Concat(new[] { "0", "0", "0" }).Take(3)); }

    // ── 값 찾기 ──
    static List<string> Split(string s, params char[] at) { var r = new List<string>(); int d = 0, from = 0; for (int i = 0; i < s.Length; i++) { if (s[i] == '[') d++; else if (s[i] == ']') d--; else if (d == 0 && at.Contains(s[i])) { r.Add(s[from..i]); from = i + 1; } } r.Add(s[from..]); return r; }
    public static object Val(object root, string path)
    {
        var cur = root; bool top = true;
        foreach (var part in Split(path, '.').Where(x => x.Length > 0))
        {
            int b = part.IndexOf('['); var name = b < 0 ? part : part[..b];
            if (name.Length > 0)
            {
                if (name == "_n") cur = cur is List<object> l ? (long)l.Count : null;
                else if (name == "_code" && root is Obj r && top == false && _code(r, path) is { } c) cur = c;
                else cur = (cur as Obj)?[name];
            }
            while (b >= 0) { int e = part.IndexOf(']', b); if (e < 0) return null; var sel = part[(b + 1)..e]; var list = cur as List<object>; if (int.TryParse(sel, out var n)) cur = list != null && n >= 0 && n < list.Count ? list[n] : null; else cur = list?.Where(x => If(x, sel)).ToList(); b = part.IndexOf('[', e); }
            top = false; if (cur == null) return null;
        }
        return cur;
    }
    static object _code(Obj root, string path) => root["#" + path[..path.IndexOf('.')]];
    static string Plain(object v) => v switch { null => "", bool b => b ? "true" : "false", double d => d.ToString("0.####", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture) };
    static double? Number(object v) => v switch { double d => d, long l => l, int i => i, string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d, _ => null };
    public static bool If(object root, string cond)
    {
        if (string.IsNullOrEmpty(cond)) return true;
        foreach (var c in Split(cond, '&'))
        {
            int d = 0, at = -1; for (int i = 0; i < c.Length; i++) { if (c[i] == '[') d++; else if (c[i] == ']') d--; else if (d == 0 && c[i] is '=' or '!' or '>' or '<') { if (d == 0) { at = i; break; } } }
            if (at < 0) { var v = Fn(root, c, out _); if (v is null or false or "" || Number(v) == 0) return false; continue; }
            bool ne = c[at] == '!'; var a = Fn(root, c[..at], out _); var want = c[(at + (ne ? 2 : 1))..]; bool ok = c[at] switch { '>' => Number(a) > Number(want), '<' => Number(a) < Number(want), _ => a != null && string.Equals(Plain(a), want, StringComparison.OrdinalIgnoreCase) }; if (ne ? ok : !ok) return false;
        }
        return true;
    }
    /// <summary>조건 · 값이 기대는 상태를 이미 받았는가 (아직이면 단추나 값을 보이지 않음)</summary>
    public static bool Known(Obj root, string expr) => string.IsNullOrEmpty(expr) || Split(expr, '&').All(c => root.Has(new string(c.TakeWhile(x => x is not ('.' or '[' or '=' or '!' or '>' or '<' or ':')).ToArray())));

    // ── 글로 ──
    /// <summary>길:함수:함수 → 값. text = 마지막에 모양을 정한 글</summary>
    static object Fn(object root, string expr, out string text)
    {
        text = null; var p = Split(expr, ':'); var v = p[0].Length == 0 ? root : Val(root, p[0]);
        for (int i = 1; i < p.Count; i++)
            switch (p[i])
            {
                case "count": v = v is List<object> l ? (long)l.Count : null; break;
                case "sum": { var k = ++i < p.Count ? p[i] : ""; v = v is List<object> s ? s.Sum(x => Number((x as Obj)?[k]) ?? 0) : null; break; }
                case "size": text = v == null ? null : U.Size(Number(v) ?? 0); break;
                case "mb": text = v == null ? null : U.Size((Number(v) ?? 0) * 1048576); break;
                case "time": text = When(v as string); break;
            }
        return v;
    }
    static string When(string s)
    {
        if (!DateTime.TryParseExact(s ?? "", new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return s; int d = (t.Date - DateTime.Now.Date).Days; var h = t.ToString("HH:mm", CultureInfo.InvariantCulture);
        return d == 0 ? L.S("오늘 ", "today ") + h : d == 1 ? L.S("내일 ", "tomorrow ") + h : t.ToString(L.S("M월 d일 HH:mm", "MMM d HH:mm"), CultureInfo.InvariantCulture);
    }
    static string Text(object root, string expr) { var v = Fn(root, expr, out var t); return t ?? (v is double d ? Math.Round(d, 1).ToString("0.#", CultureInfo.InvariantCulture) : v is List<object> l ? l.Count.ToString() : U.Clean(Plain(v), 200)); }
    /// <summary>조건에 처음 맞는 글을 고르고 {…} 를 채움. 값이 없으면 null</summary>
    public static string Line(object root, IEnumerable<Obj> rows, bool known = true)
    {
        foreach (var r in rows)
        {
            if (known && root is Obj o && !Known(o, r.Str("if")) || !If(root, r.Str("if"))) continue; var t = T(r) ?? ""; var sb = new StringBuilder(); int at = 0;
            while (true) { int b = t.IndexOf('{', at); if (b < 0) { sb.Append(t, at, t.Length - at); break; } int e = t.IndexOf('}', b); if (e < 0) return null; sb.Append(t, at, b - at).Append(Text(root, t[(b + 1)..e])); at = e + 1; }
            return U.Clean(sb.ToString(), 200);
        }
        return null;
    }
    /// <summary>항목 하나: 보여 줄 글과 원래 값(그래프 · 규칙 · 바뀜 확인용). 아직 모르면 null</summary>
    public static (string text, object v)? Field(Obj f, Obj root)
    {
        var from = f.Str("from", ""); var kind = f.Str("as", "text"); if (!Known(root, from)) return null; string unit = T(f.Sub("unit")) ?? "";
        if (kind == "bool") { bool on = If(root, from); if (!from.Contains('=') && !from.Contains('>') && Fn(root, from, out _) == null) return null; return (T(f.Sub(on ? "on" : "off")) ?? (on ? L.S("켜짐", "On") : L.S("꺼짐", "Off")), on); }
        var v = Fn(root, from, out _); if (v is null or "") return null;
        switch (kind)
        {
            case "count": return v is List<object> l ? (l.Count + unit, (long)l.Count) : null; case "num": return Number(v) is { } n ? (n.ToString("#,0.#", CultureInfo.InvariantCulture) + unit, n) : null; case "pct": return Number(v) is { } p && p >= 0 ? (p.ToString("0", CultureInfo.InvariantCulture) + "%", p) : null;
            case "size": return Number(v) is { } s && s >= 0 ? (U.Size(s), s) : null; case "mb": return Number(v) is { } m ? (U.Size(m * 1048576), m) : null; case "time": return (When(v as string), v);
            case "map": { var k = Plain(v); return (T(f.Sub("map")?.Sub(k)) ?? U.Clean(k, 40), k); }
            case "list": { if (v is not List<object> a || a.Count == 0) return null; var key = f.Str("key", "name"); var t = a.Select(x => U.Clean(x is Obj o ? o.Str(key) : Plain(x), 60)).Where(x => x.Length > 0).ToList(); return t.Count == 0 ? null : (string.Join(", ", t.Take(6)) + (t.Count > 6 ? L.S($" 외 {t.Count - 6}개", $" and {t.Count - 6} more") : ""), (long)t.Count); }
            case "parts": { var t = Rows(f, "parts").Select(x => Line(v, new[] { x }, false)).Where(x => x != null).Take(f.Str("id") is "ports" ? 9 : 1).ToList(); return t.Count == 0 ? null : (string.Join(" · ", t), string.Join(" ", t)); }
            default: return (U.Clean(Plain(v), 120) + unit, Plain(v));
        }
    }
}

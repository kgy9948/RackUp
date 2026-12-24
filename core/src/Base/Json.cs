// 작은 JSON (반사 없이: NativeAOT · 트리밍에서도 그대로). 객체 = Obj(순서 유지), 배열 = List<object>, 수 = double/long
using System.Collections;
using System.Globalization;
using System.Text;

namespace RackUp;

/// <summary>JSON 객체. 없는 키는 null</summary>
public sealed class Obj : IEnumerable<KeyValuePair<string, object>>
{
    readonly Dictionary<string, object> _d = new(StringComparer.Ordinal);
    readonly List<string> _k = new();
    public Obj() { }
    public Obj(params object[] kv) { for (int i = 0; i + 1 < kv.Length; i += 2) this[(string)kv[i]] = kv[i + 1]; }
    public object this[string k] { get => _d.TryGetValue(k, out var v) ? v : null; set { if (!_d.ContainsKey(k)) _k.Add(k); _d[k] = value; } }
    public bool Has(string k) => _d.ContainsKey(k);
    public void Remove(string k) { if (_d.Remove(k)) _k.Remove(k); }
    public int Count => _k.Count;
    public IReadOnlyList<string> Keys => _k;
    public IEnumerator<KeyValuePair<string, object>> GetEnumerator() { foreach (var k in _k) yield return new(k, _d[k]); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public void Add(string k, object v) => this[k] = v;

    public string Str(string k, string def = null) => this[k] is string s ? s : def;
    public double Num(string k, double def = 0) => this[k] switch { double d => d, long l => l, int i => i, _ => def };
    public long Long(string k, long def = 0) => this[k] switch { double d when !double.IsNaN(d) && Math.Abs(d) < 9e18 => (long)d, long l => l, int i => i, uint u => u, ushort s => s, _ => def };
    public int Int(string k, int def = 0) => (int)Math.Clamp(Long(k, def), int.MinValue, int.MaxValue);
    public bool Bool(string k, bool def = false) => this[k] is bool b ? b : def;
    public Obj Sub(string k) => this[k] as Obj;
    public List<object> List(string k) => this[k] is List<object> l ? l : (this[k] as List<string>)?.Cast<object>().ToList();
    public List<string> Strs(string k) => List(k)?.OfType<string>().ToList() ?? new();
    public override string ToString() => Json.Write(this);
}

public sealed class JsonException2(string m) : Exception(m);

public static class Json
{
    const int MaxDepth = 32;

    // ── 쓰기 ──
    public static string Write(object o, bool pretty = false) { var sb = new StringBuilder(); W(sb, o, pretty, 0); return sb.ToString(); }
    static void W(StringBuilder sb, object o, bool p, int ind)
    {
        switch (o)
        {
            case null: sb.Append("null"); return;
            case string s: S(sb, s); return;
            case bool b: sb.Append(b ? "true" : "false"); return;
            case double d: if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null"); else sb.Append(Math.Round(d, 4).ToString("R", CultureInfo.InvariantCulture)); return;
            case float f: W(sb, (double)f, p, ind); return;
            case int or long or short or byte or uint or ulong or ushort: sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); return;
            case DateTime t: S(sb, t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)); return;
            case Enum e: S(sb, e.ToString()); return;
            case Obj m:
            {
                if (m.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{'); bool first = true;
                foreach (var kv in m) { if (!first) sb.Append(','); first = false; NL(sb, p, ind + 1); S(sb, kv.Key); sb.Append(p ? ": " : ":"); W(sb, kv.Value, p, ind + 1); }
                NL(sb, p, ind); sb.Append('}'); return;
            }
            case IEnumerable en:
            {
                sb.Append('['); bool first = true;
                foreach (var x in en) { if (!first) sb.Append(','); first = false; NL(sb, p, ind + 1); W(sb, x, p, ind + 1); }
                if (!first) NL(sb, p, ind);
                sb.Append(']'); return;
            }
            default: S(sb, o.ToString()); return;
        }
    }
    static void NL(StringBuilder sb, bool p, int n) { if (!p) return; sb.Append('\n').Append(' ', n * 2); }
    static void S(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '<': sb.Append("\\u003c"); break;
                case '\u2028': sb.Append("\\u2028"); break;
                case '\u2029': sb.Append("\\u2029"); break;
                default: if (c < 0x20 || char.IsSurrogate(c) && false) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
            }
        sb.Append('"');
    }

    // ── 읽기 (엄격: 깊이 · 뒤에 남은 글 검사) ──
    public static object Parse(string s)
    {
        int i = 0; if (s == null) throw new JsonException2("empty");
        var v = V(s, ref i, 0); Ws(s, ref i);
        if (i != s.Length) throw new JsonException2("trailing data at " + i);
        return v;
    }
    public static Obj ParseObj(string s) => Parse(s) as Obj ?? throw new JsonException2("object expected");
    public static Obj TryObj(string s) { try { return Parse(s) as Obj; } catch { return null; } }
    static void Ws(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r' || s[i] == '\uFEFF')) i++; }
    static object V(string s, ref int i, int depth)
    {
        if (depth > MaxDepth) throw new JsonException2("too deep");
        Ws(s, ref i); if (i >= s.Length) throw new JsonException2("unexpected end");
        char c = s[i];
        if (c == '{')
        {
            var o = new Obj(); i++; Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return o; }
            while (true)
            {
                Ws(s, ref i); if (i >= s.Length || s[i] != '"') throw new JsonException2("key expected at " + i);
                var k = Q(s, ref i); Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new JsonException2("':' expected at " + i); i++;
                o[k] = V(s, ref i, depth + 1); Ws(s, ref i);
                if (i >= s.Length) throw new JsonException2("unexpected end");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return o; }
                throw new JsonException2("',' expected at " + i);
            }
        }
        if (c == '[')
        {
            var l = new List<object>(); i++; Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(V(s, ref i, depth + 1)); Ws(s, ref i);
                if (i >= s.Length) throw new JsonException2("unexpected end");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw new JsonException2("',' expected at " + i);
            }
        }
        if (c == '"') return Q(s, ref i);
        if (Lit(s, ref i, "true")) return true;
        if (Lit(s, ref i, "false")) return false;
        if (Lit(s, ref i, "null")) return null;
        int st = i; bool real = false;
        if (i < s.Length && s[i] == '-') i++;
        while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] is '.' or 'e' or 'E' or '+' or '-')) { if (!char.IsAsciiDigit(s[i])) real = true; i++; }
        var t = s.AsSpan(st, i - st);
        if (!real && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l2)) return l2;
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        throw new JsonException2("bad value at " + st);
    }
    static bool Lit(string s, ref int i, string w) { if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false; i += w.Length; return true; }
    static string Q(string s, ref int i)
    {
        var sb = new StringBuilder(); i++;
        while (true)
        {
            if (i >= s.Length) throw new JsonException2("unterminated string");
            char c = s[i++];
            if (c == '"') return sb.ToString();
            if (c != '\\') { sb.Append(c); continue; }
            if (i >= s.Length) throw new JsonException2("unterminated string");
            c = s[i++];
            switch (c)
            {
                case 'n': sb.Append('\n'); break; case 'r': sb.Append('\r'); break; case 't': sb.Append('\t'); break;
                case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
                case '"': case '\\': case '/': sb.Append(c); break;
                case 'u':
                    if (i + 4 > s.Length || !ushort.TryParse(s.AsSpan(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var u)) throw new JsonException2("bad escape");
                    sb.Append((char)u); i += 4; break;
                default: throw new JsonException2("bad escape");
            }
        }
    }
}

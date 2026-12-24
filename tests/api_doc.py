"""API.md 의 op 표를 소스와 예시 호스트의 진짜 답에서 만듦:  python tests/api_doc.py [--check]
표는 <!-- ops --> 와 <!-- /ops --> 사이. 설명은 아래 TEXT. --check = 표가 코드와 맞는지만 봄."""
import re, sys, io
from mn import *
SRC = os.path.join(ROOT, "core", "src"); DOC = os.path.join(ROOT, "API.md")
# 이름: (인자, 하는 일). 인자가 None 이면 소스에서 읽은 것을 씀
TEXT = json.load(open(os.path.join(ROOT, "tests", "api_text.json"), encoding="utf-8"))
ROLE = {"V": "view", "O": "operate", "A": "admin", "Role.Operate": "operate", "Role.View": "view", "Role.Admin": "admin"}
def ops():
    out = {}
    for f in ("Ops/All.cs", "Host/Host.cs"):
        t = open(os.path.join(SRC, f), encoding="utf-8").read(); ms = list(re.finditer(r'\b[Aa]dd\("([a-z.0-9A-Z]+)", "(\w+)", ([\w.]+), \(c, a\) =>', t))
        for i, m in enumerate(ms):
            body = t[m.end():ms[i + 1].start() if i + 1 < len(ms) else m.end() + 1500]; e = re.search(r'\)\s*;\s*(//.*)?$', body.split("\n        // ")[0], re.M) ; seg = body
            tail = [x for x in ("danger", "elevate", "prefer", "local", "files") if re.search(r'[,(] ?%s: ?(true|!W)' % x, seg.split("\n        // ")[0])]
            args = []
            for a in re.finditer(r'\ba\.(Str|Int|Long|Bool|Strs|Sub|List|Num)\("(\w+)"|Need\(a, "(\w+)"', seg):
                n = a.group(2) or a.group(3); ty = {"Str": "text", None: "text!", "Int": "int", "Long": "int", "Bool": "bool", "Strs": "[text]", "Sub": "{}", "List": "[]", "Num": "num"}[a.group(1)]
                if n not in [x[0] for x in args] and not n.startswith("_"): args.append((n, ty))
            if "Pid(a)" in seg: args.insert(0, ("pid", "int!"))
            if "Vol(a)" in seg: args.insert(0, ("volume", "text!"))
            out[m.group(1)] = dict(module=m.group(2), role=ROLE[m.group(3)], flags=tail, args=args)
    return out
def shape(v, d=0):
    if isinstance(v, dict):
        if d > 5: return "{…}"
        return "{" + ", ".join(k + (":" + shape(x, d + 1) if isinstance(x, (dict, list)) else ":" + kind(x)) for k, x in list(v.items())[:40]) + "}"
    if isinstance(v, list):
        if not v: return "[]"
        if isinstance(v[0], dict):   # 여러 줄의 열쇠를 합침
            m = {}; [m.setdefault(k, x) if x is not None else m.setdefault(k, x) for r in v[:30] for k, x in r.items()]; return "[" + shape(m, d + 1) + "]"
        return "[" + kind(v[0]) + "]"
    return kind(v)
def kind(x): return "bool" if isinstance(x, bool) else "int" if isinstance(x, int) else "num" if isinstance(x, float) else "null" if x is None else "text"
def table(ask):
    o = ops(); s = io.StringIO(); mod = None
    for n, x in o.items():
        if x["module"] != mod: mod = x["module"]; s.write(f"\n### {mod}\n")
        tx = TEXT.get(n) or [None, ""]; a = tx[0] if tx[0] is not None else ", ".join(k + (":" + t if t != "text" else "") for k, t in x["args"]); fl = "".join(f" · {f}" for f in x["flags"] if f not in ("elevate", "prefer"))
        s.write(f"- **`{n}`** ({x['role']}{fl}){' `{' + a + '}`' if a else ''}: {tx[1]}\n"); r = ask.get(n)
        if r: s.write(f"  → `{r}`\n")
    return s.getvalue(), o
if __name__ == "__main__":
    o = ops(); doc = open(DOC, encoding="utf-8").read() if os.path.exists(DOC) else "<!-- ops --><!-- /ops -->"
    if "--check" in sys.argv:
        have = set(re.findall(r"^- \*\*`([\w.]+)`\*\*", doc, re.M)); check("API.md lists every action", have == set(o), have ^ set(o)); check("every action has a description", all(TEXT.get(k, [0, ""])[1] for k in o), [k for k in o if not TEXT.get(k, [0, ""])[1]]); done()
    ans = {}
    with Host(47790) as h:
        TEXT["_ask"]["prog.detail"] = {"id": next(x["id"] for x in h.op("prog.list")["apps"] if x["exe"] == "chrome.exe")}
        for n in o:
            if (o[n]["role"] != "view" and n not in TEXT["_ask"]) or n in TEXT["_skip"]: continue
            r = h.op(n, TEXT["_ask"].get(n, {}))
            if isinstance(r, (dict, list)) and not (isinstance(r, dict) and "error" in r and "code" in r): ans[n] = shape(r)
            else: print("no sample", n, str(r)[:120])
    t, _ = table(ans); a, rest = doc.split("<!-- ops -->"); b = rest.split("<!-- /ops -->")[1]; open(DOC, "w", encoding="utf-8", newline="\n").write(a + "<!-- ops -->\n" + t + "\n<!-- /ops -->" + b); print(len(o), "ops,", len(ans), "samples"); print([k for k in o if not TEXT.get(k, [0, ""])[1]])

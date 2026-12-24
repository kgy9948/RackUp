// 전원: 남은 시간을 보여 주고 취소할 수 있는 예약 하나
namespace RackUp;

public sealed class PowerPlan(Host h)
{
    readonly object _lk = new(); Timer _t; string _act; long _at; bool _force, _native;
    /// <summary>시험용: 진짜 전원 대신 부를 것</summary>
    public Action<string> Fake; public event Action Changed;
    static readonly string[] Acts = { "shutdown", "restart", "sleep", "hibernate", "lock", "signout" };
    public Obj State() { lock (_lk) return new Obj("act", _act, "at", _at, "left", _act == null ? 0 : Math.Max(0, _at - U.Now), "acts", App.Win ? Acts : new[] { "shutdown", "restart", "sleep", "hibernate", "lock" }); }
    public object Do(string act, int secs, bool force, string who)
    {
        if (!Acts.Contains(act)) throw new Fail("args", "act"); if (App.Split && act == "signout") throw new Fail("unsupported", L.S("서비스로 돌 때는 로그아웃을 쓸 수 없습니다.", "Sign-out is not available from the service."));
        if (App.Split && act == "lock") Agent.Need(h);
        lock (_lk)
        {
            CancelNow(); _act = act; _at = U.Now + secs; _force = force; _native = false;
            if (Fake == null && App.Win && act is "shutdown" or "restart" && Fake == null && App.Win) { Win.WPower.Shutdown(act == "restart", secs, force, L.S($"RackUp: {who} 이(가) 요청했습니다.", $"RackUp: requested by {who}.")); _native = true; if (secs > 0) _t = new Timer(_ => { lock (_lk) { _act = null; _native = false; } }, null, secs * 1000L + 5000, -1); else _act = null; }
            else if (secs == 0) { var a = _act; _act = null; Go(a); } else _t = new Timer(_ => { string a; lock (_lk) { a = _act; _act = null; } if (a != null) try { Go(a); } catch (Exception ex) { Log.Write("power: " + ex.Message); } Changed?.Invoke(); }, null, secs * 1000L, -1);
        }
        Changed?.Invoke(); return State();
    }
    void Go(string a) { Log.Write("power: " + a); if (Fake != null) { Fake(a); return; } if (App.Win) { if (a is "shutdown" or "restart") Win.WPower.Shutdown(a == "restart", 0, _force, ""); else if (a == "lock" && App.Split) Agent.Need(h).Call("lock", new()); else Win.WPower.Now(a); } else Lin.LSys.Power(a); }
    void CancelNow() { _t?.Dispose(); _t = null; if (_native && _act != null) Win.WPower.Abort(); _act = null; _native = false; }
    public object Cancel() { lock (_lk) CancelNow(); Changed?.Invoke(); return State(); }
}

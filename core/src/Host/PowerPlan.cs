// 전원: 남은 시간을 보여 주고 취소할 수 있는 예약 하나
namespace RackUp;

public sealed partial class PowerPlan(Host h)
{
    readonly object _lk = new(); Timer _t; string _act; long _at; bool _force, _native;
    /// <summary>시험용: 진짜 전원 대신 부를 것</summary>
    public Action<string> Fake = Trial; public event Action Changed;
    static readonly string[] Acts = { "shutdown", "restart", "sleep", "hibernate", "lock", "signout" };
    public Obj State() { lock (_lk) return new Obj("act", _act, "at", _at, "left", _act == null ? 0 : Math.Max(0, _at - U.Now), "quiet", QuietState(), "acts", App.Win ? Acts : new[] { "shutdown", "restart", "sleep", "hibernate", "lock" }); }
    public object Do(string act, int secs, bool force, string who)
    {
        if (!Acts.Contains(act)) throw new Fail("args", "act"); if (App.Split && act == "signout") throw new Fail("unsupported", L.S("서비스로 돌 때는 로그아웃을 쓸 수 없습니다.", "Sign-out is not available from the service."));
        if (App.Split && act == "lock") Agent.Need(h);
        lock (_lk)
        {
            CancelNow(); StopQuiet(); _act = act; _at = U.Now + secs; _force = force; _native = false;
            if (Fake == null && App.Win && act is "shutdown" or "restart" && Fake == null && App.Win) { try { Win.WPower.Shutdown(act == "restart", secs, force, L.S($"RackUp: {who} 이(가) 요청했습니다.", $"RackUp: requested by {who}.")); } catch { _act = null; throw; } _native = true; if (secs > 0) _t = new Timer(_ => { lock (_lk) { _act = null; _native = false; } }, null, secs * 1000L + 5000, -1); else _act = null; }
            else if (secs == 0)
            {
                // 절전은 깨어난 뒤에야 돌아옴: 답을 먼저 보내고 함. 바로 안 되는 것(지원하지 않음 등)은 알려 줌
                var a = _act; _act = null; var t = Task.Run(async () => { if (a is "sleep" or "hibernate" && Fake == null) await Task.Delay(600); Go(a); }); try { t.Wait(1500); } catch (AggregateException ex) { throw ex.InnerException is Fail f ? f : new Fail("run", U.Clean(ex.InnerException?.Message, 200)); }
            }
            else _t = new Timer(_ => { string a; lock (_lk) { a = _act; _act = null; } if (a != null) try { Go(a); } catch (Exception ex) { Log.Write("power: " + ex.Message); } Changed?.Invoke(); }, null, secs * 1000L, -1);
        }
        Changed?.Invoke(); return State();
    }
    void Go(string a) { Log.Write("power: " + a); if (Fake != null) { Fake(a); return; } if (App.Win) { if (a is "shutdown" or "restart") Win.WPower.Shutdown(a == "restart", 0, _force, ""); else if (a == "lock" && App.Split) Agent.Need(h).Call("lock", new()); else Win.WPower.Now(a); } else Lin.LSys.Power(a); }
    bool CancelNow() { _t?.Dispose(); _t = null; bool ok = true; if (_native && _act != null) ok = Win.WPower.Abort(); _act = null; _native = false; return ok; }
    public object Cancel() { bool ok; lock (_lk) { ok = CancelNow(); StopQuiet(); } if (!ok) { Changed?.Invoke(); throw new Fail("late", L.S("취소하지 못했습니다. PC 가 이미 꺼지는 중일 수 있습니다.", "Could not cancel. The PC may already be going down.")); } Changed?.Invoke(); return State(); }
}

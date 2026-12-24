namespace RackUp;
/// <summary>한 번 부를 때마다 지금 상태 하나 (t · cpu · mem · gpu · disk · net · procs · uptime)</summary>
public interface IStats : IDisposable { Obj Sample(); }

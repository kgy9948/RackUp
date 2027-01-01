package com.namulabs.rackup

import com.namulabs.rackup.core.*
import org.junit.Assert.*
import org.junit.Test

/** Android 17 에뮬레이터에서 받은 dumpsys 글의 일부로 시험 */
class DroidTest {
    private val lru = """ACTIVITY MANAGER LRU PROCESSES (dumpsys activity lru)
  Activities:
  #19: fg       TOP  LCMNFUATI 1044:com.google.android.apps.nexuslauncher/u0a196 act:activities|recents
  Other:
  #18: fg       IMPF -------TI 1537:com.android.printspooler/u0a142
  # 7: cch+10   CEM  ---------- 1600:com.example.rest/u0a150
  # 6: svc      SVC  ---------- 1601:com.example.sync:remote/u0a151
  # 5: svc      SVC  ---------- 1602:com.example.sync/u0a151i4
  # 4: pers     PER  LCMNFUATI 917:com.android.systemui/1000"""
    private val cpu = """Load: 10.96 / 2.43 / 0.8
CPU usage from 6455ms to 209ms ago (2026-12-24 10:12:35.065 to 2026-12-24 10:12:41.312):
  66% 648/system_server: 22% user + 44% kernel / faults: 13924 minor 621 major
  1.5% 1601/com.example.sync:remote: 1% user + 0.5% kernel
46% TOTAL: 11% user + 31% kernel"""
    private val mem = """Total RSS by process:
    414,472K: system (pid 648)

Total PSS by process:
    253,033K: system (pid 648)
    128,007K: com.namulabs.playnow.debug (pid 1685 / activities)
      1,024K: com.example.sync:remote (pid 1601)

Total PSS by OOM adjustment:
    900,000K: Native (pid 1)"""
    @Test fun running() {
        val l = Droid.lru(lru); assertEquals(6, l.size); val m = Droid.mem(mem); assertEquals(253033L, m[648]!!.second); assertEquals(3, m.size); assertEquals(66.0, Droid.cpu(cpu)[648]!!, 0.0)
        val g = Droid.groups(l, Droid.cpu(cpu), m); assertEquals(listOf(10151), g.filter { it.cat == 1 }.map { it.uid }); val s = g.first { it.uid == 10151 }; assertEquals(2, s.procs.size); assertEquals(1024L, s.kb); assertEquals(1.5, s.cpu, 0.0); assertEquals(3, g.first { it.uid == 1000 }.cat); assertEquals(2, g.first { it.uid == 10150 }.cat); assertEquals(0, g.first { it.uid == 10196 }.cat)
    }
    @Test fun power() {
        val p = Droid.power("Battery History\nStatistics since last charge:\n  Estimated battery capacity: 3000 mAh\n  Time on battery: 1h 2m 3s 4ms (50%) realtime\n  Estimated power use (mAh):\n    Capacity: 3000\n    Global\n      screen: 12.5 apps: 1\n  UID u0a151: 7.25 fg: 1 (2m)\n  UID 1000: 3.5\n  All kernel wake locks:\n  UID u0a9: 9.9\n")!!
        assertEquals(3_723_004L, p.onBattery); assertEquals(3000.0, p.capacity, 0.0); assertEquals(mapOf(10151 to 7.25, 1000 to 3.5), p.mah); assertNull(Droid.power("nothing"))
    }
    @Test fun small() {
        assertEquals(setOf("com.android.chrome", "a.b"), Droid.names("com.android.chrome\n a.b \nNo operations.\nError: x")); assertTrue(Droid.atLeast("0.9.3", "0.9.3")); assertTrue(Droid.atLeast("0.10.0", "0.9.3")); assertFalse(Droid.atLeast("0.9.1", "0.9.2")); assertTrue(Droid.atLeast("1.0", "0.9.3")); assertFalse(Droid.atLeast("", "0.9.2"))
    }
    @Test fun uses() {
        val h = 3_600_000L; val e = listOf(DEvent(15, "android", "", 0), DEvent(1, "a", "x", 0), DEvent(1, "a", "y", 100), DEvent(2, "a", "x", 200), DEvent(2, "a", "y", h), DEvent(19, "m", "s", 0), DEvent(16, "android", "", h), DEvent(20, "m", "s", 3 * h), DEvent(19, "n", "s", 2 * h), DEvent(20, "o", "s", h / 2))
        val u = Uses.of(e, 0, 4 * h, false); assertEquals(h, u["a"]!!.fg); assertEquals(1, u["a"]!!.starts); assertEquals(3 * h, u["m"]!!.back); assertEquals(2 * h, u["m"]!!.backOff); assertFalse(u["m"]!!.now); assertTrue(u["n"]!!.now); assertEquals(2 * h, u["n"]!!.back); assertEquals(h / 2, u["o"]!!.back)
    }
    @Test fun updateOnlyFromOwnRelease() {
        val u = "https://github.com/kgy9948/RackUp/releases/download/v0.11.0/RackUp-0.11.0.apk"; assertTrue(UpdateCore.ours(u, "0.11.0"))
        for (x in listOf("http://github.com/kgy9948/RackUp/releases/download/v0.11.0/RackUp-0.11.0.apk", "https://github.com.evil.example/kgy9948/RackUp/releases/download/v0.11.0/RackUp-0.11.0.apk", "https://github.com/other/RackUp/releases/download/v0.11.0/RackUp-0.11.0.apk", "https://github.com/kgy9948/RackUp/releases/download/../../../../x/RackUp-0.11.0.apk", "$u?x=1", "$u#y", "https://github.com/kgy9948/RackUp/releases/download/v0.11.0/RackUp-0.10.0.apk", "")) assertFalse(x, UpdateCore.ours(x, "0.11.0"))
    }
    @Test fun updateNeedsChecksum() {
        val f = java.io.File.createTempFile("rackup", ".apk").apply { writeText("abc"); deleteOnExit() }; val h = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"; fun c(sha: String, n: Long = 3) = UpdateCore.checkFile(f, Release("0.11.0", "", "", n, sha))
        assertNull(c(h)); assertEquals(UpdateCore.Bad.NO_HASH, c("")); assertEquals(UpdateCore.Bad.NO_HASH, c("ba78")); assertEquals(UpdateCore.Bad.HASH, c("0".repeat(64))); assertEquals(UpdateCore.Bad.SIZE, c(h, 4))
    }
    @Test fun tenIsNewerThanNine() { assertTrue(UpdateCore.newer("0.10.0", "0.9.5")); assertFalse(UpdateCore.newer("0.9.5", "0.10.0")); assertEquals("0.10.0", UpdateCore.versionOf("v0.10.0")); assertEquals("RackUp-0.10.0.apk", UpdateCore.assetName("0.10.0")) }
}

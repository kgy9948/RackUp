# RackUp API

For clients of a RackUp PC: the web page, the RackUp window, the Android app, other RackUp PCs. Version 0.11.x (answers of earlier versions stay as they were).
**Promise:** names, arguments and answer fields listed here stay. New fields, new actions and new `ev` kinds may appear at any time, so ignore what you do not know. An unknown action answers `no_op` (that PC is older): hide the function.
The list of actions is written by `tests/api_doc.py` from the source and from real answers of the demo host (`rackup host --demo`), which is also the best thing to develop against: it changes nothing on the PC.

## 1. Connection
- HTTPS only, port 47600 (another port is possible; the internet door is 47601). HTTP/1.1 and HTTP/2, TLS 1.2+.
- The certificate is made by the PC itself. **Pin it**: SHA-256 of the DER certificate, upper-case hex with colons (`fp`). On a mismatch say so and stop; never offer "connect anyway". A changed certificate needs pairing again.
- Always send `X-MN-App: 1` (marks an app: tokens in JSON instead of cookies, no CSRF value needed) and `X-Lang: ko` or `en` (language of every text in the answers).
- After sign-in send `Authorization: Bearer <session>`. Do not send `Origin`.
- Use the IP address or the PC's own name as host; other names get `421`.
- All bodies are JSON objects, `Content-Type: application/json`, UTF-8, at most 4 MB. Times are Unix seconds, sizes are bytes, percent 0–100.
- Limits per device: 40 requests per second (burst 240), without a session 4 per second (burst 30). `429` + `Retry-After`.

Answers: `{"ok":true, …}` or `{"ok":false, "code":"…", "error":"text to show", "extra":{…}}`. Show `error` as it is; decide with `code`.

| code | HTTP | what to do |
|---|---|---|
| `login` | 401 | session over: sign in again with the device token |
| `denied` | 401 | wrong PIN/password; `extra.wait` = seconds to wait |
| `locked` | 429 | blocked for `extra.wait` seconds |
| `busy` | 429 | try again a little later |
| `need_totp` | 400 | ask for the 6-digit code, send again |
| `need_proof` | 403 | ask for the password (`/api/auth/confirm`), then repeat the request |
| `confirm` | 400 | ask the user, then repeat with `confirm:true` |
| `forbidden` | 403 | this connection lacks the role or permission |
| `local_only` | 403 | only possible at the PC itself |
| `module_off` | 403 | feature is switched off on the PC |
| `labs_off` | 400 | an experiment that is not turned on at the PC: hide it |
| `changed` | 400 | what was shown is no longer what would be done: load the list again |
| `net` | 403 | this device may not connect from this network |
| `need_admin` | 400 | the PC's user has to turn on "admin rights" in RackUp |
| `no_user` | 400 | runs as a service and nobody is signed in on the PC |
| `gone` | 404 | the thing no longer exists: reload the list |
| `protected` | 400 | Windows core or on the protected list |
| `deps` | 400 | only `svc.act`: ask, repeat with `deps:true` |
| `unsupported`, `no_op` | 400 | not on that PC / that version |
| `args`, `win`, `io`, others | 400 | show `error` |

## 2. Hello
`GET /api/hello` (no sign-in) → `{app:"RackUp", version, name, net, ask, password, open, fp, demo, win, me?, boot?}`
- `net`: how the PC sees you: `loop lan vpn p2p wan`. `ask`: pairing requests are accepted. `password`: accounts exist. `open`: role without sign-in on this network, or `none`.
- With a valid session it also holds `me`: `{id, name, role, net, via, trust, term, files, apps, auto, confirm:"click"|"secret", proven, accounts, account, helper, service, modules:[{id, ko, en, on}]}`. Hide pages whose module is off. `helper` = admin rights are on.

Discovery: there is no broadcast. The user scans the QR code, or types an address.
**QR / link**: `rackup://pair?h=<ip:port,ip:port>&fp=<sha256 hex, lower case, no colons>&pin=<6 digits>&n=<name>&c=<connection code>` (`c` only if codes are on). Try the addresses in order, compare the certificate with `fp`, then sign in with `pin`.

## 3. Sign-in (`POST /api/auth/…`)

| path | body | answer |
|---|---|---|
| `ask` | `{name}` | `{id, secret, match}`: the PC shows a request; show `match` (two digits) so that the user can compare |
| `state` | `{id, secret}` | `{state}`: `wait`, `pin` (allowed: ask for the PIN shown on the PC), `gone`. Poll every 1.5 s |
| `pin` | `{pin, name, id?, secret?}` | signed in; `id`+`secret` only after `ask` |
| `password` | `{account, password, code?, name}` | signed in for this session |
| `device` | `{device}` | signed in with the remembered token |
| `open` | `{name}` | signed in without asking, if that network allows it |
| `confirm` | `{password, code?, account?}` | risky actions allowed for 5 minutes |
| `logout` | `{forget:bool}` | ends the session, `forget` also deletes the device on the PC |

Signed in = `{ok, me, name, boot, session, device?}`. `session` is the bearer token: memory only. `device` comes only from a PIN with trust `multi` or `always`: keep it in the Android Keystore; it is the key to the PC. `401 login` from `device` = forgotten on the PC, pair again.
A session ends after 30 idle minutes (an open WebSocket keeps it), after 12 hours, or when the network kind changes (home Wi-Fi → Tailscale): sign in with the device token again, silently.

**Roles** `view` < `operate` < `admin`. Extra permissions, given at the PC only: `term` (terminal, `proc.start`, `task.new`), `apps` (control Now apps, run scenes), `auto` (make rules and scenes, automatic memory clean-up; since 0.9.2), `progs` (act on programs with `prog.*`; since 0.9.3; standing settings need `progs` and `auto`). `files` can be taken away.

## 4. Actions
`POST /api/op/<name>` with the arguments as the body → `{"ok":true, "data":…}`.
Marks below: **danger** = the user must be asked first, then send `confirm:true`; `need_proof` may follow. **local** = only at the PC. **files** = needs the files permission. `!` = required. A type without `!` may be left out. "job" = answers at once with `{id, …}`; follow it with `job.get`.
Sample shapes come from the demo; `null` stands for "often empty".

<!-- ops -->

### system
- **`sys.info`** (view): fixed facts about the PC. `host`/`user` are blank when the PC hides its name
  → `{os:text, osId:text, ver:text, build:text, kernel:text, arch:text, host:text, name:text, user:text, boot:int, cpu:text, cores:int, threads:int, mhz:int, gpus:[{name:text, vram:int, driver:text, date:text}], displays:[{name:text, w:int, h:int, hz:int, main:bool}], modules:[{slot:text, size:int, type:text, mhz:int, rated:int, maker:text, part:text}], slots:int, maker:text, model:text, board:text, bios:text, installed:int, theme:text, accent:text}`
- **`sys.stats`** (view) `{look:bool}`: latest sample (same object as the live `stats` event). `gpu` may be empty, `temp`/`fan`/`watt` may be missing
  → `{t:int, cpu:{pct:num, cores:[num], mhz:int, temp:int}, mem:{total:int, used:int, avail:int, pct:num, commit:int, commitMax:int, cache:int, paged:int, nonpaged:int}, gpu:[{name:text, pct:num, memUsed:int, memTotal:int, temp:int, fan:int, watt:int, mhz:int}], disk:{read:int, write:int, list:[{id:text, vols:text, read:int, write:int, busy:num}]}, net:{rx:int, tx:int, list:[{name:text, rx:int, tx:int, main:bool, speed:int}]}, procs:int, threads:int, handles:int, uptime:int}`
- **`sys.history`** (view) `{range:10m|1h|6h|24h|7d|30d|1y, keys:[text]}`: graph data, up to 700 points per key, `null` = no data. Keys: cpu mem gpu vram (%), diskR diskW netR netW (bytes/s), cpuT gpuT (°C)
  → `{t0:int, step:int, series:{cpu:[num], mem:[num]}}`

### care
- **`care.today`** (view) `{back:int}`: one day in a few lines, ready to show. `back` = days ago, 0 to 6. `lines[].level`: good info warn bad, `page` = page of the web app. Lines of features that are off, or need a higher role, are left out. Since 0.10.0, like everything in this block
  → `{t:int, day:text, back:int, level:text, head:text, lines:[{id:text, level:text, text:text, page:text}], forecast:bool}`
- **`care.log`** (view) `{max:int}`: what quick fixes and promises did, newest first. `undo:true` = `fix.undo` works for it
  → `[{id:text, t:int, kind:text, title:text, who:text, ok:bool, did:[text], undo:bool}]`
- **`fix.list`** (view): clear problems that can be fixed at once. `will` = exactly what would be done, `undo` = how it is put back. With `page` there is nothing to press: the person chooses there (nothing is deleted or ended by a fix)
  → `{items:[{id:text, level:text, title:text, why:text, will:[text], undo:text, page:null, seen:text, can:bool, admin:bool, hidden:bool}], hidden:[], reading:bool, perHour:int, log:[]}`
- **`fix.do`** (operate · danger) `{id:text!, seen:text}`: does what `will` said. Send `seen` from the list: if it would now do something else, the answer is `changed`. At most 12 an hour (`busy`). Each step is checked again with this connection's role
  → `{ok:bool, act:{id:text, t:int, kind:text, title:text, who:text, ok:bool, did:[text], undo:bool}}`
- **`fix.undo`** (operate · danger) `{id:text!}`: undoes an entry of `care.log` or of `promise.list` (`last`). Program and app steps also need **progs** or **apps**
- **`fix.hide`** (operate) `{id:text!, on:bool}`: takes a problem off the list, `on:false` puts it back
- **`snap.list`** (view): snapshots for before and after
  → `{items:[{id:text, name:text, t:int, auto:bool, who:text, count:int}], daily:bool, canDaily:bool}`
- **`snap.take`** (operate) `{name:text}`: records installed programs, startup apps, services, tasks, firewall rules, drivers and free space. Takes a few seconds. Keeps 20
- **`snap.diff`** (operate) `{a:text!, b:text}`: what changed between two snapshots. Without `b`: compared with now. Groups of features that are off are left out (`off` = how many)
- **`snap.del`** (operate · danger) `{id:text!}`: deletes a snapshot
- **`snap.daily`** (admin) `{on:bool}`: needs **auto**. One snapshot a day by itself, keeps 7
- **`moment.list`** (view): notable times of the last 30 days (`items`, newest first; `n` = more within ten minutes) and the notes. Since 0.11.0, like everything down to `alert.pause`
  → `{items:[{t:int, level:text, text:text, n:int}], notes:[{id:text, t:int, text:text, who:text}], box:bool, canBox:bool, canOff:bool}`
- **`moment.get`** (view) `{t:unix seconds (0 = now), mins:5…180}`: everything known around one moment. `points[]` = time, CPU %, memory %, graphics %, CPU °C, graphics °C, disk bytes/s, network bytes/s (one minute apart, 15 minutes when `rough`). `lines[].kind`: power alert act note snap auto app peer spot door who event install start end. `before` = last reading before the PC went off. Lines of features that are off, or need a higher role, are left out
  → `{t:int, from:int, to:int, mins:int, now:int, head:text, before:null, level:text, points:[text], rough:bool, lines:[{t:int, kind:text, level:text, text:text, page:text, sub:text, id:text}], more:int, busy:[{name:text, cpu:num, mem:int}], box:bool, missing:[]}`
- **`note.add`** (operate) `{text:text! (300), t:unix seconds}`: a note, shown at its time. Without `t` it is now
- **`note.del`** (operate) `{id:text!}`: delete a note
- **`care.box`** (admin) `{on:bool}`: black box: once a minute the busiest programs, and programs that started or ended, are written to disk for 7 days. Turning on needs the **programs** permission. Turning off deletes what was written
- **`care.forecast`** (view): LABS (`labs_off` until turned on at `host.set` `labs`). Estimates from daily readings: always show them as estimates, with `basis`. `sure`: low mid high. Empty until `need` days exist

### process
- **`proc.list`** (view): all processes. `cpu` is % of the whole PC, `mem` private working set, `sys:true` = Windows core, cannot be touched. For a list on screen use the live `procs` event
  → `[{pid:int, ppid:int, name:text, cpu:num, mem:int, ws:int, commit:int, io:int, threads:int, handles:int, session:int, user:text, start:int, time:int, path:text, desc:text, company:text, pri:int, gpu:int, vram:int, sys:bool}]`
- **`proc.detail`** (view) `{pid:int!}`: one process. `cmd` and `modules` only for operate and above. `why` = reason it is protected
  → `{pid:int, ppid:int, name:text, cpu:num, mem:int, ws:int, commit:int, io:int, threads:int, handles:int, session:int, user:text, start:int, time:int, path:text, desc:text, company:text, pri:int, gpu:int, vram:int, sys:bool, priority:text, affinity:text, cores:text, eco:bool, cmd:text, services:[], ports:[], modules:[text], version:text}`
- **`proc.kill`** (operate · danger) `{pid:int!, start:int, tree:bool}`: end it. Send `start` from the list so that a reused number is never hit. `tree` = children too
- **`proc.priority`** (operate) `{pid:int!, level:idle|below|normal|above|high}`: set the priority
- **`proc.affinity`** (operate) `{pid:int!, mask:text!, start:int}`: cores it may use, as a hex mask (`cores` in proc.detail = all)
- **`proc.eco`** (operate) `{pid:int!, on:bool, start:int}`: efficiency mode
- **`proc.suspend`** (operate) `{pid:int!, on:bool, start:int}`: `on:true` pauses, `on:false` continues
- **`proc.cpu`** (operate): internal (admin helper only). Use `prog.act` with `act:cpu`
- **`prog.list`** (view): processes grouped by program (same file). `kind`: app (has a window) bg win. `why` = protected, offer no actions. `conns` = open TCP connections to other machines (bytes per program are not available without admin rights). `paused` = number of suspended processes, `limit` = CPU limit now, `rule` = standing setting, `ram` = standing memory limit. `can` / `always` = what this connection may do. `undo` newest first. `pcs` (only for those who may use `prog.far`) = linked PCs. Ask every 2 s while it is on screen
  → `{can:bool, always:bool, apps:[{id:text, exe:text, name:text, company:text, kind:text, n:int, cpu:num, mem:int, io:int, conns:int, gpu:int, since:int, why:text, rule:{exe:text, priority:text}}], undo:[], rules:[{exe:text, eco:bool, cpu:int, last:{t:int, ok:bool}, priority:text}], watch:[{exe:text, up:bool, down:bool, cpu:int, mem:int, mins:int, run:bool, since:int, nowCpu:num, nowMem:int}], usage:bool, helper:bool, cores:int, pcs:[]}`
- **`prog.detail`** (view) `{id:text!}`: one program with its processes (`priority`, `cores`/`all` as hex masks, `eco`) and its sign-in entries (`startup`: switch with `startup.set`). `path` only for operate and above
  → `{id:text, exe:text, name:text, company:text, kind:text, n:int, cpu:num, mem:int, io:int, conns:int, gpu:int, since:int, path:text, procs:[{pid:int, start:int, cpu:num, mem:int, io:int, threads:int, user:text, priority:text, cores:text, all:text, eco:bool}], startup:[]}`
- **`prog.icons`** (view) `{ids:[text] (at most 80)}`: `{id: data:image/png;base64,…}`, 48 px, empty text = no icon. Keep them: they do not change
- **`prog.act`** (operate) `{id, act:end|close|suspend|resume|eco.on|eco.off|priority|cores|cpu|mem, level, mask:hex, pct:0…99, mb, pid:int, start:int}`: needs **progs**; `end` and `close` need `confirm:true`. All processes of the program, or one with `pid` + `start`. `pct` is the share of the whole PC for the program together, `mb` is per process, 0 removes. Answer `undo` = id for `prog.undo` (none for end and close). `why` = why some failed
- **`prog.undo`** (operate) `{id:text!}`: needs **progs**. Puts back the values read before the change; processes that ended are skipped (`gone`)
- **`prog.set`** (admin) `{exe:text (file name), priority, eco:bool, cores:hex, cpu:1…99, block:bool, clear:bool}`: standing setting, applied each time a program with that file name starts. Needs admin, **progs** and **auto**; `block:true` (ended as soon as it starts) needs `confirm:true`. Only the fields sent change, `clear:true` removes all and puts running ones back
- **`prog.watch`** (admin) `{exe:text (file name), up:bool, down:bool, cpu:percent, mem:MB, mins, off:bool}`: watch list entry: alerts when it closes, starts, or stays above a mark. Same permission as `prog.set`
- **`prog.keep`** (admin) `{on:bool, clear:bool}`: record use per program (off at first, 30 days, on that PC only)
- **`prog.log`** (view) `{max:int}`: what happened to watched and blocked programs. `kind`: up down cpu mem blocked
  → `[{t:int, exe:text, kind:text}]`
- **`prog.usage`** (operate) `{days:int}`: use per program over the last days: `cpu` seconds, `io` bytes, `mins` running, `mem` peak
  → `{on:bool, days:int, items:[{exe:text, name:text, cpu:int, io:int, mins:int, mem:int}]}`
- **`prog.far`** (operate) `{pc:id, do:list|detail|icons|act|undo|set|watch|keep|log|usage|startup, args:{}}`: the same on a linked PC, through this one. Needs admin + **progs** here; there the permission given when linking counts. Put `confirm:true` beside `do` for end, close and block
- **`proc.start`** (admin · danger) `{file:text!, args, dir}`: run a program as the signed-in user. Needs the **term** permission

### service
- **`svc.list`** (view): services. `state`: running stopped starting stopping paused. `start`: auto delayed manual disabled
  → `[{name:text, title:text, state:text, pid:int, canStop:bool, start:text, account:text, desc:text, path:text, sys:bool}]`
- **`svc.detail`** (view) `{name:text!}`: one service. `why` = why it may not be stopped
  → `{name:text, title:text, state:text, pid:int, canStop:bool, start:text, account:text, desc:text, path:text, sys:bool, needs:[text], usedBy:[text], why:text}`
- **`svc.act`** (operate · danger) `{name:text!, act:start|stop|restart, deps:bool}`: error `deps` = other services would stop too; ask, then send again with `deps:true`
- **`svc.type`** (admin · danger) `{name:text!, type:auto|delayed|manual|disabled}`: start type

### task
- **`task.list`** (view): scheduled tasks
  → `[{path:text, name:text, folder:text, next:text, status:text, last:text, result:text, cmd:text, user:text, on:bool, when:text}]`
- **`task.act`** (operate · danger) `{path:text!, act:run|stop|enable|disable|delete}`: enable, disable and delete need admin
- **`task.new`** (admin · danger) `{name:text!, cmd:text!, when:daily|weekly|once|logon|boot, time:HH:mm, day:MON…SUN}`: new task as the signed-in user. Needs the **term** permission

### startup
- **`startup.list`** (view): programs that open at sign-in. `admin` = needs admin rights to change
  → `[{id:text, name:text, cmd:text, where:text, on:bool, admin:bool, missing:bool}]`
- **`startup.set`** (operate) `{id:text!, on:bool}`: switch one on or off

### storage
- **`disk.volumes`** (view): drives
  → `[{id:text, path:text, kind:text, ready:bool, total:int, free:int, label:text, fs:text, disk:int, system:bool}]`
- **`disk.physical`** (view): disks and their health: `good` `warn` `bad` or empty
  → `[{id:int, model:text, bus:text, ssd:bool, size:int, temp:int, health:text, wear:int, spare:int, hours:int, cycles:int, writeBytes:num, readBytes:num, errors:int, fw:text, realloc:int, pending:int, usb:bool}]`
- **`disk.map`** (operate) `{volume:text!}`: job: folder sizes. Result = tree of `{name, size, dir, kids}`

### clean
- **`clean.junk`** (operate): job: finds junk. Result `{cats:[{id, ko, en, …, size, on}]}`
  → `{id:text, kind:text, title:text, done:bool, error:null, files:int, bytes:int, pct:int, now:text, started:int, result:null}`
- **`clean.run`** (admin · danger) `{ids:[text]}`: job: deletes the chosen kinds of junk
- **`clean.large`** (operate) `{volume:text!, min:int}`: job: files over `min` bytes. Result `{count, size, items:[{id, name, dir, size, time}]}`
- **`clean.dup`** (operate) `{volume:text!, min:int}`: job: same files. Result `{waste, groups:[{size, items:[…]}]}`
- **`clean.delete`** (admin · danger) `{job, ids:[text], forever:bool}`: moves files found by the job `job` to the recycle bin. Only ids of that job, unchanged since the scan. `nobin` = ids that cannot go to the bin and were kept; `forever:true` deletes those for good

### system
- **`job.get`** (operate) `{id}`: state of a job. Ask every 350 ms or slower until `done`; then `error` or `result`
- **`job.list`** (operate): jobs of this run
  → `[{id:text, kind:text, title:text, done:bool, error:null, files:int, bytes:int, pct:int, now:text, started:int}]`
- **`job.stop`** (operate) `{id}`: stop it

### memory
- **`mem.status`** (view): `detail:false` = `standby`, `modified`, `zero` need admin rights on the PC. `packed` = compressed, `pages` = page files
  → `{pages:[{path:text, size:int, used:int, peak:int}], packed:int, detail:bool, standby:int, modified:int, zero:int}`
- **`mem.trim`** (operate): older form of `mem.clean` with level apps
- **`mem.clean`** (operate) `{level:apps|light|standby|all, what:[apps|ws|modified|cache|low|standby|combine]}`: `level` = apps (idle apps only, no admin rights needed), light, standby, all; or a list `what`. `before`/`after` = free memory, `freed` is the difference and may be 0
  → `{freed:int, before:int, after:int, count:int, done:[text]}`
- **`mem.one`** (operate) `{pid:int!, start:int, act:trim|low|normal}`: one process: take idle memory back, or give way first / normal when memory is short. `ok:false` = Windows refused
- **`mem.auto`** (view): automatic clean-up. `state`: off, on, ask (MemUp is installed too, `who` not chosen), memnow (MemUp does it), both (resting because MemUp's preset is on); `why` = text to show. `ram`/`commit` = minutes until full, -1 not growing, -2 not known yet. `can` = may change it. `tunes` = reversible Windows settings
  → `{set:{preset:text, who:text, pct:int, mins:int, what:[text], full:bool, idle:bool, guard:bool, min:bool, forecast:bool, paging:bool, leak:bool, skip:[], limits:[]}, state:text, why:null, memnow:{run:bool, preset:null}, last:{t:int, by:text, done:[text], before:int, after:int, freed:int, count:int}, limited:[], ram:int, commit:int, admin:bool, can:bool, tunes:[{id:text, on:bool, mine:bool, admin:bool, reboot:bool}]}`
- **`mem.history`** (view) `{max:int}`: what was freed, newest first. `by` = a name, or auto:<preset>, idle, full
  → `[{t:int, by:text, done:[text], before:int, after:int, freed:int, count:int}]`
- **`mem.leaks`** (view): programs whose memory only grows. Watching starts with the first call and goes on for 30 s after the last one, so ask every 10 s; it takes 5 minutes to tell (`mins`)
  → `{mins:int, items:[{pid:int, start:int, name:text, rate:num, fit:num, from:int, now:int, mins:int}]}`
- **`mem.set`** (admin) `{preset:off|optimal|efficient|extreme|custom, who:rackup|memnow, pct:int, mins:int, what:[text], skip:[exe], limits:[{exe, mode:soft|hard|low, mb}], full:bool, idle:bool, guard:bool, min:bool, forecast:bool, paging:bool, leak:bool}`: needs the **auto** permission. Only the keys you send. `limits` and `skip` are whole lists
- **`mem.tune`** (admin · danger) `{id:kernelram|edgeboost|bgapps, on:bool}`: needs **auto**. Reversible Windows setting; the old value is kept and put back
- **`mem.reg`** (admin): helper only

### network
- **`net.ifaces`** (view): adapters
  → `[{id:text, name:text, desc:text, type:text, up:bool, speed:int, mac:text, ips:[text], gw:[text], dns:[text], dhcp:bool, rx:int, tx:int}]`
- **`net.conns`** (view): open connections and listening ports
  → `[{proto:text, local:text, lport:int, remote:text, rport:int, state:text, pid:int, name:text}]`
- **`net.flush`** (operate): empty the DNS cache
- **`net.dns`** (admin · danger) `{id:text!, servers:[text]}`: empty list = automatic
- **`net.nic`** (admin · danger) `{id:text!, on:bool}`: adapter on/off. The adapter you came in through is refused
- **`door.list`** (view): programs that wait for connections. `reach`: 0 this PC, 1 VPN, 2 one network, 3 all networks. `wall` (Windows Firewall, estimated from its rules): open near some blocked off null. `new` = not seen before
  → `{items:[{id:text, proto:text, port:int, name:text, pid:int, reach:int, what:text, wall:text, first:int, new:bool, say:text}], open:int, new:int, watch:bool, fw:bool, past:[{t:int, text:text}], port:int}`
- **`door.ok`** (operate) `{ids:[text] | all:bool}`: mark new doors as known
- **`door.watch`** (admin) `{on:bool}`: look every two minutes and tell about new doors that can be reached
- **`spot.list`** (view): watched addresses. `state`: new up down nonet off. `up` = percent of answers over 30 days, `ms` = last answer, `cert` = expiry of the certificate
  → `{items:[{id:text, name:text, kind:text, host:text, port:int, url:text, mins:int, on:bool, tell:bool, self:bool, state:text, since:int, at:int, ms:int, why:null, up:num, checks:int, days:[{d:text, pct:int, ms:int}], hist:[{t:int, kind:text, down:int, why:text}], cert:int}], down:int}`
- **`spot.check`** (operate) `{id:text!}`: knock now and wait for the result
  → `{id:text, name:text, kind:text, host:text, port:int, url:text, mins:int, on:bool, tell:bool, self:bool, state:text, since:int, at:int, ms:int, why:null, up:num, checks:int, days:[{d:text, pct:int, ms:int}], hist:[{t:int, kind:text, down:int, why:text}]}`
- **`spot.set`** (admin) `{id:text, name:text, kind:tcp|web|ping, host:text, port:int, url:text, mins:int, on:bool, tell:bool, self:bool}`: add (no `id`) or change. `self` accepts a certificate the server made itself. Content of pages is never read
- **`spot.del`** (admin) `{id:text!}`: stop watching and delete its history
- **`net.wifi`** (view) `{scan:bool}`: Wi-Fi networks. `scan:true` searches again
  → `{has:bool, nic:text, nets:[{ssid:text, signal:int, secure:bool, saved:bool}]}`
- **`net.ping`** (operate) `{host:text!, count:int}`: ping from that PC
  → `{ip:text, times:[int], lost:int, avg:num, min:int, max:int}`
- **`net.trace`** (operate) `{host:text!}`: route from that PC
- **`net.lookup`** (operate) `{host:text!}`: name lookup from that PC
- **`net.wol`** (operate) `{mac:text!}`: wake a device on that PC's network
- **`net.scan`** (operate): devices that PC has seen on its network
  → `[{ip:text, mac:text}]`

### firewall
- **`fw.list`** (view): firewall state and rules; `mine` = made by RackUp
  → `{profiles:{domain:bool, private:bool, public:bool}, rules:[{id:text, name:text, on:bool, dir:text, allow:bool, proto:text, port:text, app:text, profile:text, mine:bool}]}`
- **`fw.add`** (admin · danger) `{name, dir:in|out, proto:TCP|UDP, port, allow:bool, profile:Private|Domain|Public|Any}`: new rule
- **`fw.del`** (admin · danger) `{id:text!}`: only rules made by RackUp
- **`fw.set`** (admin · danger) `{id:text!, on:bool}`: switch a rule

### share
- **`share.list`** (view): shared folders and who is connected
  → `{shares:[{name:text, note:text, system:bool, kind:text, path:text, users:int}], sessions:[{from:text, user:text, secs:int, idle:int}]}`
- **`share.add`** (admin · danger) `{name, path, note}`: share a folder
- **`share.del`** (admin · danger) `{name:text!}`: stop sharing, files stay

### user
- **`user.list`** (operate): accounts
  → `[{name:text, full:text, note:text, on:bool, last:int, admin:bool, me:bool}]`
- **`group.list`** (operate): groups
  → `[{name:text, note:text, members:[text]}]`
- **`user.add`** (admin · danger) `{name, password, full}`: new standard account
- **`user.del`** (admin · danger) `{name}`: delete the account
- **`user.enable`** (admin · danger) `{name, on:bool}`: switch the account
- **`user.password`** (admin · danger) `{name, password}`: new password. Never store it in the app
- **`user.group`** (admin · danger) `{group, user, on:bool}`: add to or remove from a group

### update
- **`upd.state`** (view) `{fresh:bool}`: `fresh:true` asks Windows Update again (slow)
  → `{pending:[{title:text, size:int, kb:text, down:bool, reboot:int}], history:[{title:text, t:int, result:int, op:int, code:int}], checked:int, installed:int, reboot:bool, error:text}`
- **`upd.install`** (admin · danger): install the pending updates

### event
- **`evt.read`** (operate) `{channel:text!, level:int, hours:int, source, max:int}`: `level`: 0 all, 1 critical, 2 error, 3 warning; at most the last `hours`
  → `[{t:int, level:int, source:text, id:int, msg:text}]`
- **`evt.channels`** (operate): channel names
  → `[text]`

### app
- **`app.list`** (view): installed programs. `can` = may be removed from here, `quiet` = without windows on the PC
  → `[{id:text, name:text, version:text, company:text, date:text, size:int, can:bool, quiet:bool}]`
- **`app.uninstall`** (admin · danger) `{id:text!, quiet:bool}`: remove

### hardware
- **`hw.devices`** (view): devices and drivers. `problem` > 0 = a fault code
  → `[{name:text, class:text, maker:text, problem:int, driver:text, date:text, provider:text}]`

### power
- **`power.do`** (operate · danger) `{act:shutdown|restart|sleep|hibernate|lock|signout, secs:int, force:bool}`: planned after `secs` (30 by default), then `power.cancel` still works. Allowed `act` values come from `power.state.acts`
- **`power.cancel`** (operate): call off the plan
- **`power.state`** (view): `act` null = nothing planned, else `left` seconds
  → `{act:null, at:int, left:int, quiet:null, acts:[text]}`
- **`power.ready`** (operate): is anybody using the PC? `busy[]` = signs, `unknown[]` = what cannot be known here
  → `{ok:bool, busy:[{id:text, text:text, page:text}], unknown:[]}`
- **`power.quiet`** (operate · danger) `{act:shutdown|restart|sleep|hibernate, mins:2…240, hours:1…72}`: do it once nobody has used the PC for `mins` minutes, with a one-minute notice that is taken back if somebody returns. Given up after `hours`. `power.cancel` cancels. Forgotten when RackUp closes

### file
- **`file.list`** (view · files) `{path}`: no `path` = the allowed folders. Paths look like `/name/sub` and never leave them
  → `{path:text, write:bool, free:int, items:[{name:text, path:text, dir:bool, size:int, time:int}]}`
- **`file.text`** (view · files) `{path:text!}`: text of a small file (up to 1 MB). `enc` = its encoding, `ver` = send it back when saving, `why` = why it can only be viewed
  → `{text:text, write:bool, time:int}`
- **`file.save`** (operate · files) `{path:text!, text, time:int, ver, utf8:bool}`: send `ver` from file.text (or `time`); error `changed` if someone else saved in between. Encoding and line ends stay as they were; error `enc` = some characters do not fit, send again with `utf8:true` to convert
- **`file.mkdir`** (operate · files) `{path:text!, name}`: new folder in `path`
- **`file.rename`** (operate · files) `{path:text!, name}`: new name
- **`file.delete`** (operate · danger · files) `{paths:[text], forever:bool}`: to the recycle bin. What cannot go there is kept: error `nobin` with `extra.failed`, or `failed` and `code` in the answer. `forever:true` deletes for good
- **`file.paste`** (operate · files) `{from:[text], to:text!, move:bool}`: copy or move into `to`. Answer `done`, `failed` and `why`

### alert
- **`alert.get`** (operate): alert switches and channels
  → `{disk:bool, diskPct:int, cpu:bool, cpuPct:int, cpuMin:int, mem:bool, memPct:int, temp:bool, tempC:int, health:bool, login:bool, pcOn:bool, pcOff:bool, pcLost:bool, services:[], clanoti:bool, webhook:text, webhookKind:text, mail:bool, mailHost:text, mailPort:int, mailUser:text, mailTo:text, quietFrom:int, quietTo:int, mailHasPw:bool, clanotiHere:bool, pause:int}`
- **`alert.set`** (admin) `{any key of alert.get, mailPw}`: only the keys you send are changed
- **`alert.pause`** (operate) `{mins:int (0 = end)}`: alerts are recorded but not sent, then summed up in one
- **`alert.test`** (admin): sends a test through every channel
- **`alert.list`** (view): last 100. `level`: info warn bad, `page` = where it leads. Use `t`+`key` as the id
  → `[{t:int, key:text, level:text, title:text, body:text}]`

### log
- **`log.audit`** (admin) `{max:int, find}`: who did what. `broken` > 0 = the log was altered
  → `{items:[{t:int, who:text, ip:text, net:text, act:text, target:text, ok:bool, h:text}], broken:int}`
- **`log.app`** (admin) `{max:int}`: RackUp's own log

### now
- **`now.list`** (view) `{wait:bool, fresh:bool, brief:bool}`: Now apps on the PC. `can` = this connection may control them, `line` = one line of state, `fields[].hidden` = private, shown only if that PC allows it, `acts` = what fits right now, `ctl` = basic controls, `err` = last error. `wait:true` asks every app first (slow, up to 30 s); without it the known state comes at once and newer state is announced by the `now` event
  → `{apps:[{id:text, name:text, sub:text, color:text, ver:text, run:bool, since:int, cpu:num, mem:int, io:int, conns:int, auto:{on:bool, can:bool}, src:text, at:int, latest:null, update:bool, admin:bool, dir:text, line:null, wait:bool, fields:[], acts:[], ctl:{start:bool, open:bool, quit:bool, ask:null, kill:bool, why:null}, err:{t:int, text:text}}], can:bool, priv:bool, why:null, elevated:bool, launcher:bool, checked:int, other:[], rest:[{id:text, name:text, sub:text}], watch:[], extra:[], privOn:bool}`
- **`now.icons`** (view): 96 px PNG as data URLs, one per app id: `{<id>:text}`
- **`now.events`** (view) `{days:int, id, max:int}`: history. `kind`: start stop crash act field
  → `[{t:int, id:text, name:text, kind:text, text:text}]`
- **`now.act`** (operate) `{id:text!, act:text!}`: needs the **apps** permission. `act` = start open quit restart kill auto.on auto.off or an id from `acts`; quit, restart, kill and acts with `danger` need `confirm:true`. Errors `refused`/`still` = the app did not close; for 2 minutes `ctl.kill` is offered. The answer may hold `undo:{act, label}` and `job`
  → `{ok:bool, text:null, note:null, app:{id:text, name:text, sub:text, color:text, ver:text, run:bool, since:int, cpu:num, mem:int, io:int, conns:int, auto:{on:bool, can:bool}, src:text, at:int, latest:null, update:bool, admin:bool, dir:text, line:text, wait:bool, fields:[{id:text, label:text, text:text, v:int}], acts:[{id:text, label:text, danger:bool, ask:text, hint:null, group:null, job:bool}], ctl:{start:bool, open:bool, quit:bool, ask:null, kill:bool, why:null}}}`
- **`now.log`** (operate) `{id:text!, max:int}`: needs apps; error `private` when the PC keeps logs to itself
- **`now.report`** (operate) `{id:text!}`: needs apps. ZIP (base64) with names, addresses and tokens masked
- **`now.set`** (admin) `{watch:[id], priv:bool, add:folder, drop:id}`: `priv`, `add`, `drop` only at the PC
- **`now.check`** (operate): job: asks NowDock for new versions. Then `now.checked`
- **`now.checked`** (operate) `{job:text!}`: puts the job's result into the list
- **`now.update`** (admin) `{id:text!}`: job through NowDock, needs apps + confirm
- **`now.install`** (admin) `{id:text!}`: job through NowDock, needs apps + confirm
- **`now.remove`** (admin) `{id:text!}`: job through NowDock, needs apps + confirm
- **`now.fleet`** (view): this PC (`pc:""`) and the PCs linked to it
  → `[{apps:[{id:text, name:text, sub:text, color:text, ver:text, run:bool, since:int, cpu:num, mem:int, io:int, conns:int, auto:{on:bool, can:bool}, src:text, at:int, latest:null, update:bool, admin:bool, dir:text, line:text, wait:bool, fields:[{id:text, label:text, text:text, v:int}], acts:[{id:text, label:text, danger:bool, ask:text, hint:null, group:null, job:bool}], ctl:{start:bool, open:bool, quit:bool, ask:null, kill:bool, why:null}, err:{t:int, text:text}}], can:bool, priv:bool, why:null, elevated:bool, launcher:bool, checked:int, pc:text, name:text}]`
- **`now.far`** (operate) `{pc:text!, id:text!, act:text!}`: act on a linked PC through this one. Needs admin + apps

### auto
- **`auto.list`** (view): scenes and rules. `can` = may make them, `run` = may run scenes. `last` of a scene: `end:0` = still running, `steps[].state` = wait run ok same bad skip, `undo` > 0 = can be undone. `rest` of a rule = paused until
  → `{can:bool, run:bool, on:bool, rehearse:bool, scenes:[{id:text, name:text, pin:bool, stop:bool, steps:[{do:text, pc:text, app:text, act:text, say:text, danger:bool, level:text}]}], rules:[{id:text, name:text, on:bool, when:{on:text, app:text, crash:bool}, say:text, max:int, tries:int, steps:[{do:text, pc:text, app:text, act:text, say:text, danger:bool, text:text}], last:{t:int, ok:bool, test:null}}]}`
- **`auto.choices`** (admin): needs **auto**. Everything the editor offers: PCs, their apps with `acts:[{id, label, danger, undo}]` and `fields:[{id, label, as, opts:[{v, label}]}]`
  → `{pcs:[{pc:text, name:text, state:text, can:bool, apps:[{id:text, name:text, acts:[{…}], fields:[{…}]}]}], peers:[{id:text, name:text, wake:bool}], spots:[{id:text, name:text}], helper:bool}`
- **`auto.log`** (view) `{max:int}`: what ran, newest first. `kind`: scene undo rule rest
  → `[{t:int, kind:text, id:text, name:text, why:text, ok:bool, steps:[{say:text, state:text, try:int}]}]`
- **`scene.set`** (admin) `{id, name, pin:bool, stop:bool, steps:[{do:app, pc:text, app:id, act:id} | {do:prog, name:text (file name), act:end|suspend|resume|eco.on|eco.off|priority|cpu, level, pct} | {do:mem, level} | {do:svc, name, act:start|restart} | {do:wake, pc} | {do:wait, secs} | {do:notify, text}]}`: needs **auto** (and **apps** for app steps, **progs** for program steps), `confirm:true`. Without `id` a new one
- **`scene.del`** (admin) `{id:text!}`: needs **auto**
- **`scene.run`** (operate) `{id:text!, wait:bool}`: needs **apps**, `confirm:true` if a step has `danger`. Answers at once; follow the `auto` event, or `wait:true`
  → `{id:text, last:{t:int, end:int, undoing:bool, ok:bool, by:text, undo:int, steps:[{say:text, state:text, note:text}]}}`
- **`scene.undo`** (operate) `{id:text!, wait:bool}`: takes back what the last run changed
- **`rule.set`** (admin) `{id, name, on:bool, when:{on, …}, tries:1…5, max:per hour, steps:[{do:app, pc:text, app:id, act:id} | {do:prog, name:text (file name), act:end|suspend|resume|eco.on|eco.off|priority|cpu, level, pct} | {do:mem, level} | {do:svc, name, act:start|restart} | {do:wake, pc} | {do:wait, secs} | {do:notify, text} | {do:scene, id}]}`: needs **auto**, `confirm:true`. `when.on`: app.stop {app, crash}, app.start {app}, app.field {app, field, is:eq|up|above|change, value}, proc.stop / proc.start {name}, prog.cpu {name, pct, mins}, prog.mem {name, mb, mins} (all processes with that file name together), svc.stop {name}, disk {vol, pct}, cpu / mem {pct, mins}, peer {pc, state:off|on|restart|sleep|app}, pc {state:any|on|restart|lost}, time {at:HH:mm, days:[0=Sunday…6]}
- **`rule.del`** (admin) `{id:text!}`: needs **auto**
- **`rule.on`** (admin) `{id:text!, on:bool}`: on needs **auto** + `confirm:true`; off needs only admin
- **`rule.test`** (admin) `{id:text!, wait:bool}`: needs **auto**. Really runs the steps once
- **`promise.list`** (view): states to be kept. `ok`: true kept, false broken, null not measured. `since`, `now` (text), `last` = the last thing it did (`fix.undo` with `last.id`)
  → `{can:bool, on:bool, rehearse:bool, items:[{id:text, name:text, on:bool, kind:text, max:int, steps:[{do:text, say:text, text:text}], vol:text, gb:int, say:text, ok:bool, since:int, at:int, now:text, broke30:int, c:int, mins:int, svc:text, rest:int, days:int}]}`
- **`promise.set`** (admin) `{id:text, name:text, on:bool, kind:disk|temp|mem|proc|svc|up, vol, gb, c, pct, mins, exe, svc, days, max:int, steps:[…]!}`: needs **auto**; steps on programs or apps also **progs** or **apps**. Steps: notify, scan (measures junk, deletes nothing), mem, svc start, app start, prog eco.on / priority / cpu. Anything that ends, closes or deletes is refused
- **`promise.del`** (admin) `{id:text!}`: needs **auto**
- **`promise.on`** (admin) `{id:text!, on:bool}`: turning on needs **auto**, turning off only admin
- **`auto.rehearse`** (admin) `{id:text | promise:text}`: LABS. Holds a rule or a promise against past records: `act` = times it would have acted, `rest` = held back by the hourly limit. Does nothing. `can:false` = nothing is recorded for that trigger (`why`)

### host
- **`host.state`** (view): the RackUp on that PC. View and operate get the first part only; `config`, `urls`, `modules` and so on are for admin
  → `{name:text, version:text, service:bool, win:bool, helper:bool, admin:bool, web:{on:bool, error:text, port:int, live:int, fp:text, conns:int, certFrom:text, certTo:text, certSelf:bool}, sessions:int, power:{act:null, at:int, left:int, quiet:null, acts:[text]}, agent:bool, demo:bool, config:{port:int, wanPort:int, upnpPort:int, remote:bool, lan:bool, vpn:bool, wan:bool, upnp:bool, p2p:bool, hostName:text, extraHosts:[], vpnRanges:[], openNets:[], openCidrs:[], openRole:text, pinMinutes:int, idleMinutes:int, sessionHours:int, confirmNear:text, confirmFar:text, askNew:bool, watch:bool, hideName:bool, off:[text], roots:[{path:text, write:bool}], protect:[], labs:{}}, urls:[text], addrs:[{ip:text, v6:bool, net:text, nic:text, main:bool}], remote:{upnp:text, upnpNote:text, external:text, p2p:bool, p2pReady:bool, p2pError:text, p2pLinks:[], tailscale:bool, tailscaleIp:text}, devices:int, accounts:int, fwOk:bool, fw:null, fwNet:null, svcInstalled:bool, svcVersion:text, data:text, modules:[{id:text, ko:text, en:text, dko:text, den:text, on:bool}]}`
- **`host.set`** (admin) `{any key of host.state.config}`: only the keys you send. Connection and sign-in keys only at the PC (error `local_only`)
- **`host.module`** (admin) `{id, on:bool}`: feature off (admin) or on again (only at the PC)
- **`host.ui`** (view) `{set:{}}`: this device's own small settings, kept on the PC (max 8 KB). Without `set` just reads
  → `{}`
- **`pair.list`** (admin): waiting requests
  → `[]`
- **`pair.allow`** (admin · danger) `{id:text!, role, trust:once|multi|always, uses:int, days:int, term:bool, files:bool, apps:bool, auto:bool}`: answers with the PIN for that request
- **`pair.deny`** (admin) `{id}`: refuse for 10 minutes
- **`pin.new`** (admin · danger) `{role, trust:once|multi|always, uses:int, days:int, term:bool, files:bool, apps:bool, auto:bool, minutes:int, reuse:bool}`: PIN made in advance. `link` = text for the QR code
  → `{pin:text, until:int, urls:[text], fp:text, link:text}`
- **`pin.get`** (admin · local): the PIN on screen
  → `{pin:text, until:int, role:text, trust:text}`
- **`pin.drop`** (admin): throw it away
- **`host.ticket`** (admin · local): one-time ticket for the app on the PC
- **`host.qr`** (admin) `{text}`: QR rows for a text
- **`host.proof`** (admin · danger): does nothing, only asks for the password again
- **`dev.list`** (admin): remembered devices, sessions, blocked addresses. `me` = you
  → `{devices:[{id:text, name:text, trust:text, kind:text, role:text, left:int, until:int, created:int, lastSeen:int, lastIp:text, term:bool, files:bool, apps:bool, auto:bool, progs:bool, nets:[text], me:bool}], sessions:[], locks:[]}`
- **`dev.set`** (admin · danger) `{id, name, role, term:bool, files:bool, apps:bool, auto:bool, progs:bool, nets:[text], trust, uses:int, days:int}`: `term`/`apps`/`auto` can only be given at the PC. Ends the device's sessions
- **`dev.del`** (admin) `{id}`: forget a device
- **`ses.end`** (admin) `{id}`: end a session
- **`host.kick`** (admin) `{forget:bool, close:bool}`: end all sessions; `forget` devices too; `close` remote access too
- **`lock.clear`** (admin): forget wrong tries
- **`acc.list`** (admin): password accounts
  → `[]`
- **`acc.set`** (admin · danger) `{name, create:bool, password, role, term:bool, files:bool, apps:bool, auto:bool, progs:bool}`: new or changed account. `create:true` = error `exists` instead of changing an account of that name. An account with more permissions than the caller can only be changed at the PC
- **`acc.del`** (admin · danger) `{name}`: delete
- **`acc.totp`** (admin · danger) `{name, off:bool, seed, code}`: without `seed` returns a new one, then send it back with a `code` to switch on
- **`cert.new`** (admin · danger · local): new certificate: every paired device must check the new fingerprint
- **`cert.set`** (admin · danger · local) `{pfx, password, cert, key}`: own certificate
- **`p2p.code`** (admin · local) `{new:bool}`: connection code
- **`p2p.open`** (admin · local) `{code, close:bool}`: open a tunnel to another PC
- **`cfg.export`** (admin): settings without secrets
- **`cfg.import`** (admin · danger · local) `{config:{}}`: settings from a file
- **`host.elevate`** (admin · local): admin rights on (UAC on the PC)
- **`host.unelevate`** (admin · local): admin rights off
- **`host.ending`** (admin · local) `{logoff:bool}`: told by the app when Windows ends

### peer
- **`peer.list`** (view): other PCs known to this one. `state`: on off sleep restarting stopping app nonet cert new. `sure:false` = off or unreachable, cannot tell. Addresses and fingerprints only for admin
  → `[{id:text, name:text, group:text, state:text, sure:bool, said:null, note:text, since:int, boot:int, seen:int, p2p:bool, canWake:bool, hist:[{t:int, kind:text, sure:bool}], addr:text, fp:text, mac:text, macSet:bool, tellOff:bool, tellOn:bool, tellRestart:bool, hasCode:bool, linked:bool}]`
- **`peer.look`** (admin · local) `{text}`: look at an address before adding it
- **`peer.set`** (admin · local) `{id, name, addr, fp, code, mac, group, pin, tellOff:bool, tellOn:bool, tellRestart:bool}`: add or change
- **`peer.del`** (admin · local) `{id}`: remove
- **`peer.link`** (admin · local) `{id, pin}`: link for Now apps and scenes with a PIN made on that PC
- **`peer.unlink`** (admin · local) `{id}`: unlink
- **`peer.wake`** (operate) `{id}`: wake on LAN from this PC
- **`peer.check`** (view) `{id}`: look again now
  → `{id:text, name:text, group:text, state:text, sure:bool, said:null, note:text, since:int, boot:int, seen:int, p2p:bool, canWake:bool, hist:[{t:int, kind:text, sure:bool}], linked:bool}`
- **`peer.open`** (admin · local) `{id}`: address for the app's window

### power
- **`power.log`** (view) `{days:int}`: when the PC went on and off. `kind`: on restart off sleep wake lost … `text` is ready to show. `lost` = went off without notice
  → `{boot:int, now:int, source:text, going:null, days:int, first:int, up:num, up30:num, lost30:int, entries:[{t:int, kind:text, by:text, down:int, text:text, hib:bool, why:text, fast:bool, after:text, act:text, who:text, approx:bool, known:bool, code:text}]}`
- **`power.days`** (view) `{days:int}`: seconds on, asleep, off and unknown for every day, oldest first; `usualOn` and `usualOff` are the usual times (null when unclear)
  → `{now:int, days:[{d:text, t:int, len:int, on:int, sleep:int, off:int, none:int, boots:int, lost:int}], known:int, avg:int, lost:int, usualOn:null, usualOff:null}`

### peer
- **`fleet.run`** (operate) `{do:text!, pcs:[text]!, name:text}`: one action on several PCs, `""` = this one. Needs admin + **apps** here; on a linked PC only what the link allows. `rows[].state`: ok same off bad. Restart and shutdown wait one minute and can be cancelled (`undo`)
  → `{do:text, t:int, rows:[{pc:text, name:text, state:text, level:text, text:text, ms:int}], undo:null}`
- **`fleet.list`** (view): PCs and actions for `fleet.run`
  → `{can:bool, acts:[{id:text, name:text, safe:bool}], pcs:[{id:text, name:text, state:text, linked:bool, me:bool, sure:bool, wake:bool}]}`

### host
- **`host.firewall`** (admin · local) `{on:bool, port:int, wanPort:int, public:bool}`: rule for RackUp's own ports. `public:true` = also on networks Windows calls public, same subnet only
- **`host.service`** (admin · local) `{on:bool, data:bool}`: Windows service on or off
- **`svc.install`** (admin · local) `{config, secrets:{}, owner}`: helper only
- **`svc.remove`** (admin · local) `{data:bool}`: helper only

<!-- /ops -->

## 5. Live events
`GET wss://…/ws/live` with the same headers. Send `{"sub":["stats","procs"]}` (either, both, or none) whenever the screen changes; unsubscribe in the background. Text frames `{"ev":…, "data":…}`:

| ev | data |
|---|---|
| `stats` | every second: same object as `sys.stats` |
| `procs` | every 2 s, no `data` but `{add:[full rows], dyn:[[pid, cpu, mem, io, threads, handles, gpu, vram, time, paused]], gone:[pid]}`. The first frame holds everything in `add`; keep a map by pid. Clear it on reconnect and when unsubscribing |
| `alert` | a new alert, like a row of `alert.list` (`quiet:true` = quiet hours: no sound) |
| `peer` | `{id, state}` or `{id, gone:true}`: reload `peer.list` |
| `now` | `{id}` or `{changed:true}` or `{pc}`: reload `now.list` / `now.fleet` |
| `auto` | `{scene:id}`, `{rule:id}`, `{changed:true}` or `{log:true}`: reload `auto.list` / `auto.log` |
| `prog` | `{act, exe}`, `{undo:id}`, `{changed:true}` or `{log:true}`: reload `prog.list` / `prog.log` |
| `mem` | `{freed, by}` after a clean-up or `{changed:true}` |
| `power` | like `power.state` |
| `going` | `{act, t}`: the PC is about to go off, restart or sleep; `act:null` = it is back |
| `helper` | `{on}` admin rights |
| `moving` | `{port}`: the port is about to change; go on at the same address with the new port |
| `host` | `{changed:true}`: settings changed, ask `hello` again |
| `pair`, `login`, `session` | admin only: new request, sign-in, ended session |

Close code `4401` = session ended: sign in again. Otherwise reconnect after 1, 2, 4 … 15 s. The server pings every 20 s.

## 6. Is the PC on?
`GET /api/watch?n=<last n, -1 at first>` (no sign-in, not through the internet door) waits up to 25 s and answers `{app, boot, going, n}` as soon as something changes. `boot` = start time: a new value means it restarted. `going`: `shutdown restart sleep off app` just before it goes away. `code:"off"` = switched off on that PC. At most 6 per address. In the background prefer `peer.list` of one PC that is always on.
Wake a PC: `peer.wake` or `net.wol` on another PC in its network, or send the magic packet yourself from the same Wi-Fi.

## 7. Files
- Download: `GET /api/file/down?path=/name/file` (Range supported). Upload: `PUT /api/file/up?dir=/name&name=a.jpg&off=0&end=0|1` with raw bytes, at most 64 MB per piece; answer `data.pos` = where to go on; the last piece has `end=1` and its answer the final `name`. Send `id=` (random, the same for all pieces of one file) and `size=` (the whole length): two uploads of one name stay apart, a repeated last piece is answered as before, and a short file is refused. `stop=1` drops an unfinished upload.
- Speed test: `GET /api/speed/down?mb=1…64`, `PUT /api/speed/up`.

## 8. Terminal
`GET wss://…/ws/term?shell=&c=80&r=24` (admin + `term`, module `terminal` on; ask `host.proof` first). Binary frames = bytes in both directions, text frame `{"c":cols,"r":rows}` = new size.

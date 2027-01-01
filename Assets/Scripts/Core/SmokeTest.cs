using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// Automated play test. Launch a build with:
    ///   FlagRush.exe -smoke [-smokeOut DIR] [-smokeSeconds N] [-smokeSpectate] [-smokeMap INDEX]
    /// Default: the player slot is driven by a bot (autopilot) so the first-person view + HUD are exercised.
    /// Saves screenshots, writes smoke_log.txt, and quits (exit 0 = no errors).
    /// </summary>
    public class SmokeTest : MonoBehaviour
    {
        const float Speed = 3f;
        string outDir = ".";
        float duration = 60f;
        readonly float[] shotTimes = { 3f, 8f, 14f, 22f, 32f, 45f };
        int shotIdx, errors;
        float start, nextBeat;
        string firstError = "";
        GameManager gm;

        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool spectate = false, botClimb = false, climb = false, take = false, stairs = false, rooms = false, heli = false, upper = false;
            int map = -1, size = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-smokeSpectate") spectate = true;
                if (args[i] == "-smokeClimb") climb = true;
                if (args[i] == "-smokeBotClimb") botClimb = true;
                if (args[i] == "-smokeTake") take = true;
                if (args[i] == "-smokeStairs") stairs = true;
                if (args[i] == "-smokeRooms") rooms = true;
                if (args[i] == "-smokeHeli") heli = true;
                if (args[i] == "-smokeUpper") upper = true;
                if (args[i] == "-smokeRoomsAll") { rooms = true; RoomProbe.All = true; }
                if (i + 1 >= args.Length) continue;
                if (args[i] == "-smokeOut") outDir = args[i + 1];
                if (args[i] == "-smokeMap") int.TryParse(args[i + 1], out map);
                if (args[i] == "-smokeSize") int.TryParse(args[i + 1], out size);
                if (args[i] == "-smokeSeconds") float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out duration);
            }
            Directory.CreateDirectory(outDir);
            BotBrain.DebugFly = true;
            Application.logMessageReceived += OnLog;
            Application.quitting += () => Write("[SMOKE] quitting event at t=" + (Time.realtimeSinceStartup - start).ToString("0.0"));
            gm = GetComponent<GameManager>();
            gm.mode = spectate ? GameMode.Spectate : GameMode.Solo;
            gm.autopilot = !spectate;
            gm.teamSize = 3;
            gm.roundsToWin = 2;
            gm.roundTime = 90f;
            gm.difficulty = Difficulty.Hard;
            int savedMap = gm.mapChoice, savedSize = gm.mapSize;
            gm.mapChoice = map;
            if (size >= 0) gm.mapSize = size;
            gm.StartMatch();
            PlayerPrefs.SetInt("FR3_Map", savedMap);
            PlayerPrefs.SetInt("FR3_MapSize", savedSize);   // don't leave the test's map choice in the player's settings
            start = Time.realtimeSinceStartup;
            if (climb) { var cp = gameObject.AddComponent<ClimbProbe>(); cp.smoke = this; cp.outDir = outDir; }
            if (botClimb) { var bp = gameObject.AddComponent<BotClimbProbe>(); bp.smoke = this; }
            if (take) { var tp = gameObject.AddComponent<TakeProbe>(); tp.smoke = this; tp.outDir = outDir; }
            if (upper) { var up = gameObject.AddComponent<UpperProbe>(); up.smoke = this; up.outDir = outDir; }
            if (heli) { var hp = gameObject.AddComponent<HeliProbe>(); hp.smoke = this; hp.outDir = outDir; }
            if (rooms) { var rp = gameObject.AddComponent<RoomProbe>(); rp.smoke = this; rp.outDir = outDir; }
            if (stairs) { var sp = gameObject.AddComponent<StairProbe>(); sp.smoke = this; sp.outDir = outDir; }
            Write("[SMOKE] started mode=" + gm.mode + " out=" + Path.GetFullPath(outDir) + " duration=" + duration);
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            if (firstError.Length == 0) firstError = msg + "\n" + stack;
        }

        public void Write(string line)
        {
            Debug.Log(line);
            try { File.AppendAllText(Path.Combine(outDir, "smoke_log.txt"), line + "\n"); } catch { }
        }

        void Update()
        {
            if (gm.State == GState.Playing || gm.State == GState.Countdown || gm.State == GState.RoundOver)
                Time.timeScale = Speed;

            float t = Time.realtimeSinceStartup - start;
            if (t >= nextBeat)
            {
                nextBeat += 5f;
                var p = gm.Player;
                Write($"[SMOKE] t={t:0} state={gm.State} round={gm.RoundIndex + 1} caps R{gm.Captures(Team.Red)}-B{gm.Captures(Team.Blue)} " +
                      $"wins R{gm.RoundWins(Team.Red)}-B{gm.RoundWins(Team.Blue)} errors={errors} fps={1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime):0} veh={VehInfo(gm)}" +
                      (p != null ? $" player hp={p.Hp:0} alive={p.Alive} k={p.kills} d={p.deaths} wpn={p.Current.def.name} mag={p.Current.mag}" : ""));
            }
            if (shotIdx < shotTimes.Length && t >= shotTimes[shotIdx])
            {
                string path = Path.Combine(outDir, "smoke_" + shotIdx + ".png");
                ScreenCapture.CaptureScreenshot(path);
                Write("[SMOKE] screenshot " + path + " state=" + gm.State);
                shotIdx++;
            }
            // Kill cam check: one capture per death, once the zoom has settled.
            var pl = gm.Player;
            if (pl != null && !pl.Alive && deathShots < 3 && pl.RespawnDelay - pl.RespawnLeft > 2.5f && pl.deaths != lastDeathShot)
            {
                lastDeathShot = pl.deaths;
                string path = Path.Combine(outDir, "smoke_death_" + deathShots++ + ".png");
                ScreenCapture.CaptureScreenshot(path);
                Write("[SMOKE] death screenshot " + path + " by " + gm.KilledBy);
            }
            StuckWatch(t);
            if (t >= duration || gm.State == GState.MatchOver) Finish(t);
        }

        // Stuck bots: on foot, alive, playing, goal > 3 m away, moved < 1.5 m in 8 s.
        readonly Dictionary<Soldier, (Vector3 pos, float since, bool logged)> stuckTrack = new Dictionary<Soldier, (Vector3, float, bool)>();
        public int StuckEvents, StuckInRoom, LongInRoom;
        float nextStuckCheck;
        readonly Dictionary<Soldier, float> roomSince = new Dictionary<Soldier, float>();
        readonly HashSet<Soldier> roomLogged = new HashSet<Soldier>();
        int UpstairsSecs;

        void StuckWatch(float t)
        {
            if (Time.time < nextStuckCheck) return;
            nextStuckCheck = Time.time + 1f;
            foreach (var s in gm.Soldiers)
            {
                var bb = s.GetComponent<BotBrain>();
                // Long stays inside a building (pacing around, can't find the way out).
                bool inside = bb != null && bb.enabled && s.Alive && s.Vehicle == null && gm.State == GState.Playing && gm.Arena.InRoom(s.Pos) && s.Pos.y < Arena.RoofY - 1f;
                if (bb != null && bb.enabled && s.Alive && s.Vehicle == null && s.Pos.y > Arena.RoofY - 1f && s.Grounded) UpstairsSecs++;
                if (!inside) { roomSince.Remove(s); roomLogged.Remove(s); }
                else
                {
                    if (!roomSince.ContainsKey(s)) roomSince[s] = Time.time;
                    if (Time.time - roomSince[s] > 15f && roomLogged.Add(s))
                    {
                        LongInRoom++;
                        string near = "";
                        foreach (var o in gm.Soldiers)
                            if (o != s && o.Alive && Vector3.Distance(o.Pos, s.Pos) < 2.5f) near += $" {o.label}@{o.Pos}{(o.Climbing ? "C" : "")}";
                        Write($"[SMOKE] LONG-IN-ROOM {s.label} t={t:0} at {s.Pos} goal={bb.DebugGoal} wp={bb.DebugWaypoint} target={bb.DebugTarget} climbing={s.Climbing} grounded={s.Grounded} botClimb={s.BotClimb} {bb.DebugStep} near:{near}");
                    }
                }
                if (bb == null || !bb.enabled || !s.Alive || s.Vehicle != null || gm.State != GState.Playing || !bb.DebugHasGoal ||
                    Vector3.Distance(s.Pos, bb.DebugGoal) < 3f)
                { stuckTrack[s] = (s.Pos, Time.time, false); continue; }
                if (!stuckTrack.TryGetValue(s, out var st) || Vector3.Distance(st.pos, s.Pos) > 1.5f) { stuckTrack[s] = (s.Pos, Time.time, false); continue; }
                if (!st.logged && Time.time - st.since > 8f)
                {
                    bool room = gm.Arena.InRoom(s.Pos);
                    StuckEvents++; if (room) StuckInRoom++;
                    string hits = "";
                    foreach (var c in Physics.OverlapCapsule(s.Pos + Vector3.up * 0.5f, s.Pos + Vector3.up * 1.5f, 0.62f))
                        if (c.transform.root != s.transform.root) hits += $" {c.name}({c.transform.root.name})@{c.bounds.center}";
                    Write($"[SMOKE] STUCK {s.label} t={t:0} at {s.Pos} inRoom={room} goal={bb.DebugGoal} wp={bb.DebugWaypoint} touching:{hits}");
                    stuckTrack[s] = (st.pos, st.since, true);
                }
            }
        }

        int deathShots, lastDeathShot = -1;

        void Finish(float t)
        {
            enabled = false;
            Write($"[SMOKE] done after {t:0.0}s state={gm.State} rounds R{gm.RoundWins(Team.Red)}-B{gm.RoundWins(Team.Blue)} errors={errors} stuck={StuckEvents} stuckInRoom={StuckInRoom} longInRoom={LongInRoom} upstairsBotSecs={UpstairsSecs} climbs={BotBrain.ClimbsDone} drops={BotBrain.DropsDone} stepFails={BotBrain.StepFails}");
            // Nav check: every upper floor and roof tile should be reachable from the ground.
            {
                var a = gm.Arena;
                int tiles = 0, bad = 0;
                string ex = "";
                for (int y = 0; y < a.H; y++)
                for (int x = 0; x < a.W; x++)
                {
                    Vector3 c = a.TileXZ(x, y);
                    if (!a.InRoom(c)) continue;
                    for (int l = 1; l <= 2; l++)
                    {
                        Vector3 p = c + Vector3.up * (l == 1 ? Arena.RoofY : Arena.Roof3Y);
                        tiles++;
                        if (!BotNav.Nearest(p, 1f, out var q) || Mathf.Abs(q.y - p.y) > 0.5f) { tiles--; continue; }
                        if (!BotNav.Reachable(a.Base(x < a.W / 2 ? Team.Red : Team.Blue), q)) { bad++; if (ex.Length < 200) ex += $" ({x},{y})L{l}"; }
                    }
                }
                Write($"[SMOKE] nav bake={BotNav.BakeSeconds:0.00}s links={BotNav.LinkCount} upper tiles={tiles} unreachable={bad}{ex}");
            }
            foreach (var e in BotBrain.DebugEvents) Write("[SMOKE] event " + e);
            foreach (var s in gm.Soldiers)
                Write($"[SMOKE]   {s.team} {s.label,-8} K{s.kills} D{s.deaths} HS{s.headshots} C{s.caps} R{s.returns}");
            if (firstError.Length > 0) Write("[SMOKE] first error: " + firstError);
            Time.timeScale = 1f;
            Invoke(nameof(QuitNow), 0.2f);
        }

        void QuitNow() => Application.Quit(errors == 0 ? 0 : 1);

        static string VehInfo(GameManager gm)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var v in gm.Vehicles)
                sb.Append($"[{v.homeTeam.ToString()[0]}{v.type.ToString()[0]} hp{v.Hp:0} {(v.Driver != null ? v.Driver.name : "-")} {v.ForwardSpeed:0.0}{(v.Flies ? $" y{v.transform.position.y:0}{(v.OnPad ? " pad" : "")}{(v.Driver != null && v.Driver.GetComponent<BotBrain>() != null ? " " + v.Driver.GetComponent<BotBrain>().FlyDebug : "")}" : "")}]");
            return sb.ToString();
        }
    }

    /// <summary>
    /// -smokeBotClimb: puts a bot next to floor hatch ladders with a goal on the floor above and logs every frame of its climb.
    /// </summary>
    public class BotClimbProbe : MonoBehaviour
    {
        public SmokeTest smoke;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.State != GState.Playing) yield return null;
            yield return new WaitForSeconds(0.5f);
            int ok = 0, tried = 0;
            var hatches = gm.Arena.Ladders.FindAll(l => l.hatch && l.bottom.y < 1f);
            for (int k = 0; k < Mathf.Min(6, hatches.Count); k++)
            {
                var lad = hatches[k * hatches.Count / Mathf.Min(6, hatches.Count)];
                Soldier bot = null;
                foreach (var s in gm.Soldiers) if (s != gm.Player && s.Alive && s.Vehicle == null && s.GetComponent<BotBrain>() != null) { bot = s; break; }
                if (bot == null) break;
                var bb = bot.GetComponent<BotBrain>();
                Vector3 goal = Vector3.zero;
                bool found = false;
                foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                    if (!found && BotNav.Nearest(new Vector3(lad.bottom.x, lad.top, lad.bottom.z) + d * 2f, 0.6f, out goal) && Mathf.Abs(goal.y - lad.top) < 0.3f) found = true;
                Vector3 start = Vector3.zero;
                bool sfound = false;
                foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    if (!sfound && BotNav.Nearest(lad.bottom + d * 2.5f, 0.5f, out start) && start.y < 0.5f && BotNav.Reachable(start, lad.bottom)) sfound = true;
                if (!found || !sfound) { smoke.Write($"[SMOKE] botclimb {k} skip ladder={lad.bottom} goal={found} start={sfound}"); continue; }
                tried++;
                var cc = bot.GetComponent<CharacterController>();
                cc.enabled = false; bot.transform.position = start + Vector3.up * 0.05f; cc.enabled = true;
                bb.DebugForceGoal = goal;
                float t0 = Time.time, nextLog = 0f;
                bool done = false;
                while (Time.time - t0 < 7f && bot.Alive)
                {
                    if (Time.time >= nextLog)
                    {
                        nextLog = Time.time + 0.15f;
                        Vector3 off = bot.Pos - lad.bottom; off.y = 0f;
                        smoke.Write($"[SMOKE] botclimb {k} t={Time.time - t0:0.00} y={bot.Pos.y:0.00} off={off.magnitude:0.00} climbing={bot.Climbing} botClimb={bot.BotClimb} grounded={bot.Grounded} wp={bb.DebugWaypoint} {bb.DebugMove}");
                    }
                    if (bot.Pos.y > lad.top - 0.3f && bot.Grounded) { done = true; break; }
                    yield return null;
                }
                if (done) ok++;
                smoke.Write($"[SMOKE] botclimb {k} result up={done} y={bot.Pos.y:0.00}");
                bb.DebugForceGoal = null;
            }
            smoke.Write($"[SMOKE] botclimb summary {ok}/{tried}");
        }
    }

    /// <summary>
    /// -smokeClimb: takes over the player, walks into the first wall ladder and the first hatch ladder,
    /// logs how high it got and saves screenshots on the ladder and on the roof.
    /// </summary>
    public class ClimbProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;
        Soldier p;
        Vector3 drive;
        bool driving;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null) yield return null;
            p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            p.SetInput(new SoldierInput { switchTo = -1 });
            while (gm.State != GState.Playing) yield return null;
            yield return new WaitForSeconds(0.3f);
            smoke.Write("[SMOKE] probe player vehicle=" + (p.Vehicle != null) + " pos=" + p.Pos);
            smoke.Write("[SMOKE] ladders=" + gm.Arena.Ladders.Count);
            for (int pass = 0; pass < 4; pass++)
            {
                bool hatch = pass > 0;
                int idx = pass == 3 ? gm.Arena.Ladders.FindLastIndex(l => l.hatch && l.bottom.y > 1f)
                        : pass == 2 ? gm.Arena.Ladders.FindLastIndex(l => l.hatch && l.bottom.y < 1f)
                        : gm.Arena.Ladders.FindIndex(l => l.hatch == hatch);
                string tag = pass == 0 ? "wall" : pass == 1 ? "hatch" : pass == 2 ? "building" : "roof";
                if (idx < 0) { smoke.Write("[SMOKE] climb hatch=" + hatch + " none on this map"); continue; }
                var lad = gm.Arena.Ladders[idx];
                Vector3 inward = hatch ? Vector3.left : lad.inward;
                Vector3 from = hatch ? lad.bottom + Vector3.right * 1.1f : lad.bottom - lad.inward * 1.4f;
                var cc = p.GetComponent<CharacterController>();
                cc.enabled = false;
                p.transform.position = from + Vector3.up * 0.05f;
                cc.enabled = true;
                p.Yaw = Quaternion.LookRotation(inward).eulerAngles.y;
                p.Pitch = 0f;
                drive = inward;
                driving = true;
                float t0 = Time.time, maxY = 0f;
                bool shot = false, climbed = false;
                while (Time.time - t0 < 5f && p.Alive)
                {
                    maxY = Mathf.Max(maxY, p.Pos.y);
                    climbed |= p.Climbing;
                    if (!shot && p.Climbing && p.Pos.y > 1.6f)
                    {
                        shot = true;
                        p.Pitch = -25f;
                        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "climb_" + tag + "_0.png"));
                    }
                    yield return null;
                }
                driving = false;
                p.SetInput(new SoldierInput { switchTo = -1 });
                smoke.Write($"[SMOKE] climb {tag} climbed={climbed} maxY={maxY:0.00} endY={p.Pos.y:0.00} top={lad.top} alive={p.Alive} grounded={p.Grounded}");
                p.Yaw += 180f;
                p.Pitch = 8f;
                yield return new WaitForSeconds(0.4f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "climb_" + tag + "_1.png"));
                yield return new WaitForSeconds(0.4f);
            }
        }

        void Update()
        {
            if (driving && p != null) p.SetInput(new SoldierInput { move = drive, switchTo = -1 });
        }
    }

    /// <summary>
    /// -smokeTake: takes over the player, waits for bots to drive vehicles, stands next to one and presses use.
    /// Logs whether the player ended up driving (teammate hand-over and enemy hijack).
    /// </summary>
    public class TakeProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null) yield return null;
            var p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            p.SetInput(new SoldierInput { switchTo = -1 });
            int tries = 0;
            float until = Time.time + 80f;
            while (tries < 4 && Time.time < until)
            {
                yield return new WaitForSeconds(0.5f);
                if (gm.State != GState.Playing || !p.Alive || p.Vehicle != null)
                {
                    if (p.Vehicle != null) { p.SetInput(new SoldierInput { use = true, switchTo = -1 }); yield return null; p.SetInput(new SoldierInput { switchTo = -1 }); }
                    continue;
                }
                Vehicle v = null;
                foreach (var c in gm.Vehicles)
                    if (c.Alive && c.Driver != null && !c.Driver.isHuman && (c.Driver.team == p.team || !c.ProtectsDriver)) { v = c; break; }
                if (v == null) continue;
                tries++;
                string who = v.Driver.label + (v.Driver.team == p.team ? " (ally)" : " (enemy)");
                // Make it slow enough to hijack, then stand beside it.
                var rb = v.GetComponent<Rigidbody>();
                if (rb != null) rb.linearVelocity = Vector3.zero;
                var cc = p.GetComponent<CharacterController>();
                cc.enabled = false;
                p.transform.position = v.transform.position - v.transform.right * (v.Radius * 0.6f + 1.2f) + Vector3.up * 0.3f;
                cc.enabled = true;
                yield return null;
                var near = p.NearestEnterable();
                var old = v.Driver;
                // One frame of "use", like a real key press (holding it would get straight back out).
                p.SetInput(new SoldierInput { use = true, switchTo = -1 });
                yield return null;
                p.SetInput(new SoldierInput { switchTo = -1 });
                yield return new WaitForSeconds(0.3f);
                bool ok = p.Vehicle == v && v.Driver == p;
                smoke.Write($"[SMOKE] take {v.DisplayName} from {who}: prompt={(near == v)} driving={ok} oldDriverOnFoot={(old.Vehicle == null)} oldAlive={old.Alive}");
                if (ok) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "take_" + tries + ".png"));
                yield return new WaitForSeconds(1.5f);
            }
        }
    }
    /// <summary>-smokeStairs: puts the player in a vehicle at the foot of each flight of stairs and drives up it.</summary>
    public class StairProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null || gm.State != GState.Playing) yield return null;
            var p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            p.SetInput(SoldierInput.None);
            var feet = gm.Arena.StairFeet();
            smoke.Write($"[SMOKE] stairs: {feet.Count} flights, tile {Arena.T}");
            int n = 0;
            foreach (var type in new[] { VehicleType.Rover, VehicleType.Tank })
            for (int k = 0; k < feet.Count && k < 3; k++)
            {
                var (foot, dir) = feet[k];
                if (p.Vehicle != null) { p.SetInput(new SoldierInput { use = true, switchTo = -1 }); yield return null; p.SetInput(SoldierInput.None); yield return new WaitForSeconds(0.3f); }
                if (!p.Alive) { yield return new WaitForSeconds(4f); if (!p.Alive) continue; }
                Vehicle v = null;
                foreach (var c in gm.Vehicles) if (c.Alive && c.type == type) { v = c; break; }
                if (v == null) continue;
                if (v.Driver != null) v.Driver.ExitVehicle(true);
                bool narrow = v.Width > Arena.T - 0.3f;
                var rb = v.GetComponent<Rigidbody>();
                Vector3 start = foot - dir * (Arena.T * 0.5f) + Vector3.up * 0.05f;
                rb.position = start; rb.rotation = Quaternion.LookRotation(dir);
                v.transform.SetPositionAndRotation(start, Quaternion.LookRotation(dir));
                rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                yield return new WaitForFixedUpdate();
                var cc = p.GetComponent<CharacterController>();
                cc.enabled = false;
                p.transform.position = start - v.transform.right * (v.Radius * 0.6f + 1.2f) + Vector3.up * 0.3f;
                cc.enabled = true;
                yield return null;
                p.SetInput(new SoldierInput { use = true, switchTo = -1 });
                yield return null;
                p.SetInput(SoldierInput.None);
                yield return new WaitForSeconds(0.2f);
                if (p.Vehicle != v) { smoke.Write($"[SMOKE] stairs {type} #{k}: could not enter"); continue; }
                float maxY = 0f, t0 = Time.time, topT = -1f;
                bool shot = false;
                while (Time.time - t0 < 3.2f && p.Vehicle == v)
                {
                    Vector3 lf = v.transform.InverseTransformDirection(dir);
                    float steer = Mathf.Clamp(Mathf.Atan2(lf.x, lf.z) * 3f, -1f, 1f);
                    if (v.transform.position.y > Arena.LevelH - 0.1f && topT < 0f) topT = Time.time;
                    float throttle = Time.time - t0 < 2.6f && (topT < 0f || Time.time - topT < 0.25f) ? 0.55f : 0f;
                    p.SetInput(new SoldierInput { drive = new Vector2(steer, throttle), switchTo = -1 });
                    maxY = Mathf.Max(maxY, v.transform.position.y);
                    if (!shot && v.transform.position.y > 0.8f && v.transform.position.y < 1.4f && n < 3)
                    {
                        shot = true; n++;
                        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "stairs_" + n + ".png"));
                    }
                    yield return null;
                }
                Vector3 e = v.transform.position;
                float floor = gm.Arena.FloorAt(e);
                smoke.Write($"[SMOKE] stairs {type} #{k}{(narrow ? " (narrow)" : "")}: maxY={maxY:F2} endY={e.y:F2} floorThere={floor:F2} climbed={(e.y > Arena.LevelH - 0.15f)} moved={(e - start).magnitude:F1}");
                p.SetInput(SoldierInput.None);
                yield return new WaitForSeconds(0.3f);
            }
            smoke.Write("[SMOKE] stairs probe done");
        }
    }
    /// <summary>-smokeRooms: walks the player through room doorways and checks they end up inside.</summary>
    public class RoomProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;
        public static bool All;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null || gm.State != GState.Playing) yield return null;
            var p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            var doors = gm.Arena.Doorways();
            smoke.Write($"[SMOKE] rooms: {gm.Arena.RoomTiles} room tiles, {doors.Count} doorways, tile {Arena.T}");
            int ok = 0, tried = 0, shots = 0;
            for (int k = 0; k < doors.Count && (All || tried < 10); k += All ? 1 : Mathf.Max(1, doors.Count / 10))
            {
                while (gm.State != GState.Playing) yield return null;
                if (!p.Alive || p.Vehicle != null) { yield return new WaitForSeconds(4f); if (!p.Alive || p.Vehicle != null) continue; }
                tried++;
                var (outside, inward) = doors[k];
                for (int attempt = 0; attempt < 2; attempt++) {
                var cc = p.GetComponent<CharacterController>();
                cc.enabled = false;
                p.transform.position = outside + Vector3.up * 0.1f;
                cc.enabled = true;
                p.Yaw = Quaternion.LookRotation(inward).eulerAngles.y;
                float t0 = Time.time, nextTrace = 0f;
                bool inside = false;
                var trace = new System.Text.StringBuilder();
                while (Time.time - t0 < 2.5f)
                {
                    if (Time.time - t0 >= nextTrace) { nextTrace += 0.25f; trace.Append($" {p.Pos.x:F1},{p.Pos.z:F1}{(p.Climbing ? "C" : "")}{(p.Vehicle != null ? "V" : "")}"); }
                    p.SetInput(new SoldierInput { move = inward, switchTo = -1 });
                    if (gm.Arena.InRoom(p.Pos)) inside = true;
                    if (inside && Time.time - t0 > 1.2f) break;
                    yield return null;
                }
                p.SetInput(SoldierInput.None);
                float nearV = float.MaxValue;
                foreach (var v in gm.Vehicles) if (v.Alive) nearV = Mathf.Min(nearV, Vector3.Distance(v.transform.position, p.Pos));
                if (!inside) smoke.Write($"[SMOKE] room door #{k} attempt {attempt}: missed, nearest vehicle {nearV:F1} m, trace:{trace}");
                if (!inside && attempt == 1)
                    foreach (var col in Physics.OverlapCapsule(outside + Vector3.up * 0.5f, outside + Vector3.up * 1.5f, 0.45f))
                        smoke.Write($"[SMOKE]    overlaps {col.name} ({col.GetType().Name}) parent={(col.transform.parent ? col.transform.parent.name : "-")} bounds={col.bounds.center} size={col.bounds.size}");
                if (!inside && attempt == 0) { yield return new WaitForSeconds(1f); continue; }
                if (inside) ok++;
                if (!All || !inside) smoke.Write($"[SMOKE] room door #{k}: inside={inside} at {p.Pos} from {outside} state={gm.State} alive={p.Alive} in={inward} trace:{trace}");
                if (inside && shots < 3) { shots++; p.Yaw += 180f; p.Pitch = 0f; yield return new WaitForSeconds(0.25f); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "room_" + shots + ".png")); }
                yield return new WaitForSeconds(0.3f);
                break; }
            }
            smoke.Write($"[SMOKE] rooms probe done: {ok}/{tried} doorways entered");
        }
    }
    /// <summary>-smokeHeli: the player gets into the team helicopter on its roof, takes off, flies forward and lands.</summary>
    public class HeliProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null || gm.State != GState.Playing) yield return null;
            var p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            p.SetInput(SoldierInput.None);
            Vehicle h = null;
            foreach (var v in gm.Vehicles) if (v.Flies && v.homeTeam == p.team) h = v;
            smoke.Write($"[SMOKE] heli: pads={gm.Arena.HeliPads.Count} mine={(h != null ? h.transform.position.ToString() : "none")} onPad={(h != null && h.OnPad)}");
            if (h == null) yield break;
            if (h.Driver != null) h.Driver.ExitVehicle(true);
            var cc = p.GetComponent<CharacterController>();
            cc.enabled = false;
            p.transform.position = h.transform.position + Vector3.up * 2.4f;
            cc.enabled = true;
            yield return null;
            p.SetInput(new SoldierInput { use = true, switchTo = -1 });
            yield return null;
            p.SetInput(SoldierInput.None);
            yield return new WaitForSeconds(0.3f);
            smoke.Write($"[SMOKE] heli entered={(p.Vehicle == h)}");
            if (p.Vehicle != h) yield break;
            float t0 = Time.time, maxY = 0f;
            Vector3 start = h.transform.position;
            bool shot = false;
            while (Time.time - t0 < 14f && p.Vehicle == h)
            {
                float t = Time.time - t0;
                var inp = new SoldierInput { switchTo = -1 };
                if (t < 5f) inp.lift = 1f;                       // spool up and climb
                else if (t < 9f) inp.drive = new Vector2(0.15f, 1f);
                else inp.lift = -1f;                            // come down wherever we are
                p.SetInput(inp);
                maxY = Mathf.Max(maxY, h.transform.position.y);
                if (!shot && t > 7f) { shot = true; ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "heli_air.png")); }
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            smoke.Write($"[SMOKE] heli flight: maxY={maxY:F1} endY={h.transform.position.y:F1} landed={h.Landed} moved={Vector3.Distance(new Vector3(start.x, 0, start.z), new Vector3(h.transform.position.x, 0, h.transform.position.z)):F1} hp={h.Hp:0}");
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "heli_landed.png"));
            yield return new WaitForSeconds(0.3f);
            p.SetInput(new SoldierInput { use = true, switchTo = -1 });
            yield return null;
            p.SetInput(SoldierInput.None);
            yield return new WaitForSeconds(0.5f);
            smoke.Write($"[SMOKE] heli exit: onFoot={(p.Vehicle == null)} playerY={p.Pos.y:F1} alive={p.Alive}");
        }
    }
    /// <summary>-smokeUpper: walks through helipad doorways and walkways into upper floors, and out onto balconies.</summary>
    public class UpperProbe : MonoBehaviour
    {
        public SmokeTest smoke;
        public string outDir;

        System.Collections.IEnumerator Start()
        {
            var gm = GetComponent<GameManager>();
            while (gm.Player == null || gm.State != GState.Playing) yield return null;
            var p = gm.Player;
            var bb = p.GetComponent<BotBrain>();
            if (bb != null) bb.enabled = false;
            var exits = gm.Arena.UpperExits();
            int pads = 0, bridges = 0, balconies = 0;
            foreach (var e in exits) { if (e.kind == "pad") pads++; else if (e.kind == "bridge") bridges++; else balconies++; }
            smoke.Write($"[SMOKE] upper: {pads} helipad doorways, {bridges} walkways, {balconies} balconies");
            var ok = new Dictionary<string, int>(); var tried = new Dictionary<string, int>();
            var shots = new HashSet<string>();
            foreach (var e in exits)
            {
                tried.TryGetValue(e.kind, out int tk);
                if (tk >= (e.kind == "balcony" ? 8 : 6)) continue;
                while (gm.State != GState.Playing) yield return null;
                if (!p.Alive || p.Vehicle != null) { yield return new WaitForSeconds(4f); if (!p.Alive || p.Vehicle != null) continue; }
                tried[e.kind] = tk + 1;
                var cc = p.GetComponent<CharacterController>();
                cc.enabled = false;
                p.transform.position = e.from;
                cc.enabled = true;
                p.Yaw = Quaternion.LookRotation(e.dir).eulerAngles.y;
                p.Pitch = 0f;
                float t0 = Time.time;
                while (Time.time - t0 < 3.2f)
                {
                    p.SetInput(new SoldierInput { move = e.dir, switchTo = -1 });
                    yield return null;
                }
                p.SetInput(SoldierInput.None);
                yield return new WaitForSeconds(0.3f);
                bool inRoom = gm.Arena.InRoom(p.Pos);
                bool good = p.Pos.y > 3.5f && (e.kind == "balcony" ? !inRoom : inRoom);
                if (good) { ok.TryGetValue(e.kind, out int c); ok[e.kind] = c + 1; }
                else smoke.Write($"[SMOKE] upper {e.kind} failed: from {e.from} dir {e.dir} ended {p.Pos} inRoom={inRoom}");
                if (good && shots.Add(e.kind))
                {
                    p.Yaw += e.kind == "balcony" ? 150f : 180f;
                    p.Pitch = 10f;
                    yield return new WaitForSeconds(0.3f);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, "upper_" + e.kind + ".png"));
                    yield return new WaitForSeconds(0.2f);
                }
            }
            foreach (var k in tried.Keys) { ok.TryGetValue(k, out int c); smoke.Write($"[SMOKE] upper {k}: {c}/{tried[k]} ok"); }
            smoke.Write("[SMOKE] upper probe done");
        }
    }
}

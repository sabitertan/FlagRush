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
            bool spectate = false;
            int map = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-smokeSpectate") spectate = true;
                if (i + 1 >= args.Length) continue;
                if (args[i] == "-smokeOut") outDir = args[i + 1];
                if (args[i] == "-smokeMap") int.TryParse(args[i + 1], out map);
                if (args[i] == "-smokeSeconds") float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out duration);
            }
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += OnLog;
            Application.quitting += () => Write("[SMOKE] quitting event at t=" + (Time.realtimeSinceStartup - start).ToString("0.0"));
            gm = GetComponent<GameManager>();
            gm.mode = spectate ? GameMode.Spectate : GameMode.Solo;
            gm.autopilot = !spectate;
            gm.teamSize = 3;
            gm.roundsToWin = 2;
            gm.roundTime = 90f;
            gm.difficulty = Difficulty.Hard;
            int savedMap = gm.mapChoice;
            gm.mapChoice = map;
            gm.StartMatch();
            PlayerPrefs.SetInt("FR3_Map", savedMap);   // don't leave the test's map choice in the player's settings
            start = Time.realtimeSinceStartup;
            Write("[SMOKE] started mode=" + gm.mode + " out=" + Path.GetFullPath(outDir) + " duration=" + duration);
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            if (firstError.Length == 0) firstError = msg + "\n" + stack;
        }

        void Write(string line)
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
            if (t >= duration || gm.State == GState.MatchOver) Finish(t);
        }

        int deathShots, lastDeathShot = -1;

        void Finish(float t)
        {
            enabled = false;
            Write($"[SMOKE] done after {t:0.0}s state={gm.State} rounds R{gm.RoundWins(Team.Red)}-B{gm.RoundWins(Team.Blue)} errors={errors}");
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
                sb.Append($"[{v.homeTeam.ToString()[0]}{v.type.ToString()[0]} hp{v.Hp:0} {(v.Driver != null ? v.Driver.name : "-")} {v.ForwardSpeed:0.0}]");
            return sb.ToString();
        }
    }
}

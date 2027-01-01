using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    public enum GState { Menu, Countdown, Playing, Paused, RoundOver, MatchOver }
    public enum GameMode { Solo, Spectate }
    public enum Difficulty { Easy, Normal, Hard }

    /// <summary>
    /// Owns match flow (menu -> rounds with countdown/overtime -> result), the world (arena, flags,
    /// power-ups), the soldiers, the camera and lighting. The HUD (Hud.cs) reads its public state.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        [Header("Match settings (editable from the menu)")]
        public GameMode mode = GameMode.Solo;
        public Difficulty difficulty = Difficulty.Normal;
        [Range(1, 6)] public int teamSize = 3;
        [Range(1, 3)] public int roundsToWin = 2;
        [Tooltip("0 Compact (3 m tiles), 1 Large (4.5 m), 2 Huge (6 m)")]
        [Range(0, 2)] public int mapSize = 1;
        /// <summary>-1 = rotate through every map each round, otherwise a fixed map index.</summary>
        public int mapChoice = -1;
        public float baseFov = 75f;
        [Tooltip("Human slot is driven by a bot (used by the automated smoke test).")]
        public bool autopilot;

        [Header("Rules")]
        public int capturesToWinRound = 3;
        public float roundTime = 300f;
        public float overtimeLength = 90f;
        public float powerRespawn = 15f;

        public GState State { get; private set; } = GState.Menu;
        public Arena Arena { get; private set; }
        public Transform ArenaRoot { get; private set; }
        public int RoundIndex { get; private set; }
        public readonly List<Soldier> Soldiers = new List<Soldier>();
        public readonly List<Vehicle> Vehicles = new List<Vehicle>();
        public Soldier Player { get; private set; }
        public Camera Cam { get; private set; }
        public bool Overtime { get; private set; }
        public float RoundTimer { get; private set; }
        public float Countdown { get; private set; }
        public float RoundOverTimer { get; private set; }
        public bool MatchDecided { get; private set; }
        public Team? LastRoundWinner { get; private set; }
        public Team? MatchWinner { get; private set; }
        public string RoundReason { get; private set; } = "";
        public PowerUp[] PowerSlots { get; private set; } = new PowerUp[0];

        // HUD feed data
        public struct FeedLine { public string killer, victim, weapon; public bool head; public Color kc, vc; public float time; }
        public readonly List<FeedLine> Feed = new List<FeedLine>();
        public struct DamageMark { public Vector3 from; public float time; }
        public readonly List<DamageMark> DamageMarks = new List<DamageMark>();
        public string Banner { get; private set; } = "";
        public Color BannerColor { get; private set; } = Color.white;
        public float BannerTimer { get; private set; }
        public float HitMarkerTime { get; private set; } = -9f;
        public bool HitMarkerHead { get; private set; }
        public bool HitMarkerKill { get; private set; }
        public string KilledBy { get; private set; } = "";

        Transform soldiersRoot;
        Flag redFlag, blueFlag;
        readonly int[] captures = new int[2];
        readonly int[] roundWins = new int[2];
        readonly int[] roundKills = new int[2];
        float[] powerTimers = new float[0];
        int lastBeep;
        GState pausedFrom;
        float shake, orbitT;
        Soldier killer;

        static readonly string[] RedBotNames = { "Ember", "Blaze", "Flint", "Rust", "Coral", "Garnet" };
        static readonly string[] BlueBotNames = { "Frost", "Tide", "Cobalt", "Slate", "Indigo", "Glacier" };
        static readonly float[] BaseSkill = { 0.08f, 0.32f, 0.58f };
        float EnemySkill => Mathf.Min(BaseSkill[(int)difficulty] + 0.04f * RoundIndex, 0.75f);
        const float AllySkill = 0.4f;

        public int Captures(Team t) => captures[(int)t];
        public int RoundWins(Team t) => roundWins[(int)t];
        public Flag FlagOf(Team t) => t == Team.Red ? redFlag : blueFlag;
        public bool InputLocked => Player != null && !autopilot && (State == GState.Playing || State == GState.Countdown);

        // ------------------------------------------------------------ lifecycle

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Ragdoll.SetupLayers();
            SetupCamera();
            SetupLighting();
            Sfx.Init(gameObject);
            if (GetComponent<Hud>() == null) gameObject.AddComponent<Hud>();
            LoadPrefs();
            GoMenu();
        }

        void SetupCamera()
        {
            Cam = Camera.main;
            if (Cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                Cam = go.AddComponent<Camera>();
            }
            if (Cam.GetComponent<AudioListener>() == null) Cam.gameObject.AddComponent<AudioListener>();
            if (RenderSettings.skybox == null) RenderSettings.skybox = Resources.Load<Material>("FR_Sky");
            Cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            Cam.backgroundColor = SkyColor;
            Cam.allowHDR = true;
            Cam.allowMSAA = true;
            if (Cam.GetComponent<PostFX>() == null) Cam.gameObject.AddComponent<PostFX>();

            QualitySettings.shadowDistance = 110f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.pixelLightCount = 4;
            Cam.nearClipPlane = 0.05f;
            Cam.farClipPlane = 400f;
            Cam.fieldOfView = baseFov;
        }

        static readonly Color SkyColor = new Color(0.62f, 0.72f, 0.84f);
        static readonly Color HazeColor = new Color(0.74f, 0.8f, 0.86f);
        ReflectionProbe probe;

        /// <summary>Capture the sky and the freshly built arena for metal / glossy reflections.</summary>
        void UpdateReflections()
        {
            if (probe == null)
            {
                var go = new GameObject("ReflectionProbe");
                probe = go.AddComponent<ReflectionProbe>();
                probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
                probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                probe.resolution = 128;
                probe.hdr = true;
                probe.intensity = 1f;
                probe.cullingMask = ~(1 << Viewmodel.Layer);
            }
            probe.transform.position = new Vector3(0f, 3f, 0f);
            float sx = Arena != null ? Arena.SizeX + 80f : 300f, sz = Arena != null ? Arena.SizeZ + 80f : 300f;
            probe.size = new Vector3(sx, 80f, sz);
            probe.RenderProbe();
        }

        void SetupLighting()
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var go = new GameObject("Sun");
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(47f, -38f, 0f);
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 1.55f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.88f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;
            sunLight = sun;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.64f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.6f, 0.56f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.36f, 0.28f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 0.85f;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = HazeColor;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 420f;
        }

        void LoadPrefs()
        {
            difficulty = (Difficulty)PlayerPrefs.GetInt("FR3_Diff", (int)difficulty);
            teamSize = Mathf.Clamp(PlayerPrefs.GetInt("FR3_Size", teamSize), 1, 6);
            roundsToWin = Mathf.Clamp(PlayerPrefs.GetInt("FR3_Rounds", roundsToWin), 1, 3);
            mapSize = Mathf.Clamp(PlayerPrefs.GetInt("FR3_MapSize", mapSize), 0, 2);
            mapChoice = Mathf.Clamp(PlayerPrefs.GetInt("FR3_Map", mapChoice), -1, Arena.Count - 1);
            PlayerInput.Sensitivity = PlayerPrefs.GetFloat("FR3_Sens", PlayerInput.Sensitivity);
            baseFov = PlayerPrefs.GetFloat("FR3_Fov", baseFov);
            Sfx.Muted = PlayerPrefs.GetInt("FR3_Muted", 0) == 1;
        }

        public void SavePrefs()
        {
            PlayerPrefs.SetInt("FR3_Diff", (int)difficulty);
            PlayerPrefs.SetInt("FR3_Size", teamSize);
            PlayerPrefs.SetInt("FR3_Rounds", roundsToWin);
            PlayerPrefs.SetInt("FR3_MapSize", mapSize);
            PlayerPrefs.SetInt("FR3_Map", mapChoice);
            PlayerPrefs.SetFloat("FR3_Sens", PlayerInput.Sensitivity);
            PlayerPrefs.SetFloat("FR3_Fov", baseFov);
            PlayerPrefs.SetInt("FR3_Muted", Sfx.Muted ? 1 : 0);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------ flow

        public void GoMenu()
        {
            Time.timeScale = 1f;
            DetachCamera();
            DestroySoldiers();
            RebuildArena(mapChoice >= 0 ? mapChoice : 0);
            redFlag = Flag.Create(Team.Red, Arena.RedBase, ArenaRoot);
            blueFlag = Flag.Create(Team.Blue, Arena.BlueBase, ArenaRoot);
            State = GState.Menu;
        }

        public void StartMatch()
        {
            SavePrefs();
            RoundIndex = 0;
            roundWins[0] = roundWins[1] = 0;
            MatchWinner = null;
            MatchDecided = false;
            CreateSoldiers();
            StartRound();
        }

        void RebuildArena(int index)
        {
            if (ArenaRoot != null) Destroy(ArenaRoot.gameObject);
            Ragdoll.ClearAll();
            ArenaRoot = new GameObject("Arena").transform;
            Arena.T = Arena.SizeOptions[Mathf.Clamp(mapSize, 0, Arena.SizeOptions.Length - 1)];
            Arena = Arena.Build(index, ArenaRoot);
            ApplyTheme(Arena.Look);
            BotNav.Build(Arena, ArenaRoot);   // bake before vehicles and flags exist: they aren't walkable ground
            Vehicles.Clear();
            foreach (var vs in Arena.VehicleSpawns)
            {
                var rot = Quaternion.Euler(0f, vs.type == VehicleType.Heli ? vs.yaw : vs.team == Team.Red ? 90f : -90f, 0f);
                Vehicles.Add(Vehicle.Create(vs.type, vs.team, vs.pos, rot, ArenaRoot));
            }
            probeFrames = 2;   // render reflections once the old arena is really gone
        }

        int probeFrames;
        Light sunLight;

        void ApplyTheme(Arena.Theme t)
        {
            if (sunLight != null)
            {
                sunLight.transform.rotation = Quaternion.Euler(t.sunEuler);
                sunLight.color = t.sun;
                sunLight.intensity = t.sunIntensity;
                sunLight.shadowStrength = t.shadow;
            }
            RenderSettings.ambientSkyColor = t.sky;
            RenderSettings.ambientEquatorColor = t.equator;
            RenderSettings.ambientGroundColor = t.ground;
            RenderSettings.fogColor = t.haze;
            RenderSettings.fogStartDistance = t.fogStart;
            RenderSettings.fogEndDistance = t.fogEnd;
            if (Cam != null) Cam.backgroundColor = t.haze;
        }

        void StartRound()
        {
            Time.timeScale = 1f;
            DetachCamera();
            RebuildArena(mapChoice >= 0 ? mapChoice : RoundIndex);
            redFlag = Flag.Create(Team.Red, Arena.RedBase, ArenaRoot);
            blueFlag = Flag.Create(Team.Blue, Arena.BlueBase, ArenaRoot);

            int n = Arena.PowerSpawns.Count;
            PowerSlots = new PowerUp[n];
            powerTimers = new float[n];
            for (int i = 0; i < n; i++) powerTimers[i] = 2f + i * 0.3f;

            captures[0] = captures[1] = 0;
            roundKills[0] = roundKills[1] = 0;
            RoundTimer = roundTime;
            Overtime = false;

            int ri = 0, bi = 0;
            foreach (var s in Soldiers)
            {
                var list = Arena.Spawns(s.team);
                int k = s.team == Team.Red ? ri++ : bi++;
                s.ResetForRound(list[k % list.Count]);
                var bot = s.GetComponent<BotBrain>();
                if (bot != null)
                {
                    bool ally = Player != null && s.team == Player.team && s != Player;
                    bot.SetSkill(s == Player ? 0.75f : ally ? AllySkill : EnemySkill);
                }
            }

            Feed.Clear();
            DamageMarks.Clear();
            State = GState.Countdown;
            Countdown = 3f;
            lastBeep = 4;
            ShowBanner("ROUND " + (RoundIndex + 1) + "  -  " + Arena.Name + "  (" + Arena.Look.label + ")", Color.white, 3f);
        }

        void EndRound(Team? winner, string reason)
        {
            if (State != GState.Playing) return;
            LastRoundWinner = winner;
            RoundReason = reason;
            if (winner.HasValue) roundWins[(int)winner.Value]++;
            State = GState.RoundOver;
            RoundOverTimer = 3f;
            int maxRounds = roundsToWin * 2 + 1;
            if (roundWins[0] >= roundsToWin) { MatchDecided = true; MatchWinner = Team.Red; }
            else if (roundWins[1] >= roundsToWin) { MatchDecided = true; MatchWinner = Team.Blue; }
            else if (RoundIndex + 1 >= maxRounds)
            {
                MatchDecided = true;
                MatchWinner = roundWins[0] == roundWins[1] ? (Team?)null : roundWins[0] > roundWins[1] ? Team.Red : Team.Blue;
            }
            Sfx.Capture();
        }

        void NextAfterRound()
        {
            if (MatchDecided)
            {
                State = GState.MatchOver;
                RecordResult();
            }
            else
            {
                RoundIndex++;
                StartRound();
            }
        }

        void RecordResult()
        {
            if (Player == null || autopilot || !MatchWinner.HasValue) return;
            string key = MatchWinner.Value == Player.team ? "FR3_Wins" : "FR3_Losses";
            PlayerPrefs.SetInt(key, PlayerPrefs.GetInt(key, 0) + 1);
            PlayerPrefs.Save();
        }

        public void Pause()
        {
            if (State != GState.Playing && State != GState.Countdown) return;
            pausedFrom = State;
            State = GState.Paused;
            Time.timeScale = 0f;
        }

        public void Resume()
        {
            if (State != GState.Paused) return;
            State = pausedFrom;
            Time.timeScale = 1f;
        }

        // ------------------------------------------------------------ soldiers

        void DestroySoldiers()
        {
            Soldiers.Clear();
            Player = null;
            if (soldiersRoot != null) Destroy(soldiersRoot.gameObject);
            soldiersRoot = null;
        }

        void CreateSoldiers()
        {
            DetachCamera();
            DestroySoldiers();
            soldiersRoot = new GameObject("Soldiers").transform;
            bool human = mode == GameMode.Solo;
            AddTeam(Team.Red, human ? 1 : 0);
            AddTeam(Team.Blue, 0);
        }

        void AddTeam(Team team, int humans)
        {
            int size = Mathf.Max(teamSize, humans);
            var names = team == Team.Red ? RedBotNames : BlueBotNames;
            int bots = size - humans;
            for (int h = 0; h < humans; h++)
            {
                var s = Soldier.Create(team, "YOU", true, soldiersRoot);
                if (autopilot) s.gameObject.AddComponent<BotBrain>().role = BotRole.Attacker;
                else s.gameObject.AddComponent<PlayerInput>();
                Player = s;
                Soldiers.Add(s);
            }
            for (int b = 0; b < bots; b++)
            {
                var s = Soldier.Create(team, names[b % names.Length], false, soldiersRoot);
                var bot = s.gameObject.AddComponent<BotBrain>();
                bool defender = (bots >= 2 && b == 0) || (bots == 1 && humans > 0);
                bot.role = defender ? BotRole.Defender : BotRole.Attacker;
                Soldiers.Add(s);
            }
        }

        public Vector3 RandomSpawn(Team t)
        {
            var list = Arena.Spawns(t);
            return list[Random.Range(0, list.Count)];
        }

        public PowerUp NearestPowerUp(Soldier s, float maxDist)
        {
            PowerUp best = null;
            float bestD = maxDist;
            foreach (var p in PowerSlots)
            {
                if (p == null || !s.Wants(p.type)) continue;
                float d = Vector3.Distance(s.Pos, p.Pos);
                if (d < bestD && Arena.HasClearPath(s.Pos, p.Pos)) { bestD = d; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------ camera

        void AttachCameraTo(Soldier s)
        {
            Cam.transform.SetParent(s.Eye, false);
            Cam.transform.localPosition = Vector3.zero;
            Cam.transform.localRotation = Quaternion.identity;
            Viewmodel.Attach(Cam, s);
        }

        void DetachCamera()
        {
            if (Cam == null) return;
            if (Cam.transform.parent != null) Cam.transform.SetParent(null, true);
            var vm = Cam.GetComponentInChildren<Viewmodel>(true);
            if (vm != null) vm.SetVisible(false);
        }

        void LateUpdate()
        {
            if (Cam == null) return;
            float dt = Time.unscaledDeltaTime;
            shake = Mathf.MoveTowards(shake, 0f, dt * 2f);

            bool inGame = Player != null && Player.Alive && State != GState.Menu && State != GState.MatchOver;
            if (inGame && Player.Vehicle != null)
            {
                if (Cam.transform.parent != null) DetachCamera();
                var v = Player.Vehicle;
                Quaternion rot = Quaternion.Euler(Mathf.Clamp(Player.Pitch, -30f, 45f) + 8f, Player.Yaw, 0f);
                Vector3 pivot = v.transform.position + Vector3.up * v.CamHeight;
                Vector3 want = pivot - rot * Vector3.forward * v.CamDistance;
                // Keep the camera out of walls.
                if (Physics.Raycast(pivot, want - pivot, out var hit, v.CamDistance, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<Vehicle>() != v)
                    want = hit.point + (pivot - want).normalized * 0.4f;
                Cam.transform.SetPositionAndRotation(want, rot);
                Vector2 sh = Random.insideUnitCircle * shake;
                Cam.transform.rotation *= Quaternion.Euler(sh.y, sh.x, 0f);
                Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, baseFov, dt * 8f);
                return;
            }
            bool fps = inGame;
            if (fps)
            {
                if (Cam.transform.parent != Player.Eye) AttachCameraTo(Player);
                float target = Player.Aiming ? Player.Current.def.aimFov * baseFov / 75f : baseFov;
                if (Player.Sprinting) target += 6f;
                Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, target, dt * 14f);
                Vector2 sh = Random.insideUnitCircle * shake;
                Cam.transform.localRotation = Quaternion.Euler(sh.y, sh.x, 0f);
                return;
            }

            if (Cam.transform.parent != null) DetachCamera();

            if (Player != null && !Player.Alive && State != GState.Menu && State != GState.MatchOver && killer != null && killer != Player)
            {
                // Kill cam: stay where you fell, turn to whoever got you and zoom in on them until respawn.
                Vector3 eyeP = Player.Pos + Vector3.up * 1.6f;
                Vector3 focus = killer.Vehicle != null ? killer.Vehicle.transform.position + Vector3.up * 1.4f : killer.Pos + Vector3.up * 1.2f;
                // From where you fell if the killer is in view; otherwise rise above it, or move up close with a clear line.
                Vector3 camWant = eyeP;
                if (!ClearView(eyeP, focus))
                {
                    Vector3 back = eyeP - focus; back.y = 0f; back = back.sqrMagnitude > 0.01f ? back.normalized : -killer.transform.forward;
                    Vector3 near = focus + back * 7f + Vector3.up * 2.5f;
                    if (Physics.Linecast(focus, near, out var nh, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore) && !IsKillerCollider(nh.collider))
                        near = nh.point + (focus - near).normalized * 0.5f;
                    camWant = ClearView(eyeP + Vector3.up * 3f, focus) ? eyeP + Vector3.up * 3f
                            : ClearView(eyeP + Vector3.up * 6f, focus) ? eyeP + Vector3.up * 6f : near;
                }
                deathCamWant = Vector3.Lerp(deathCamWant, camWant, dt * 4f);
                float dist = Mathf.Max(1f, Vector3.Distance(Cam.transform.position, focus));
                float zoomFov = Mathf.Clamp(2f * Mathf.Atan((killer.Vehicle != null ? 4f : 2.2f) / dist) * Mathf.Rad2Deg, 5f, 60f);
                float since = Player.RespawnDelay - Player.RespawnLeft;
                if (since < 0.1f) deathCamWant = eyeP;
                Cam.transform.position = Vector3.Lerp(Cam.transform.position, deathCamWant, dt * 6f);
                Cam.transform.rotation = Quaternion.Slerp(Cam.transform.rotation, Quaternion.LookRotation(focus - Cam.transform.position), dt * 7f);
                // A brief beat at normal view, then the zoom.
                Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, since < 0.5f ? baseFov : zoomFov, dt * 3.5f);
                return;
            }
            Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, 60f, dt * 4f);

            if (Player != null && !Player.Alive && State != GState.Menu && State != GState.MatchOver)
            {
                // Death cam: rise above the body and look at whoever got you.
                Vector3 focus = killer != null && killer.Alive ? killer.Pos + Vector3.up : Player.Pos;
                Vector3 want = Player.Pos + Vector3.up * 6f - (focus - Player.Pos).normalized * 3f;
                Cam.transform.position = Vector3.Lerp(Cam.transform.position, want, dt * 2f);
                Cam.transform.rotation = Quaternion.Slerp(Cam.transform.rotation, Quaternion.LookRotation(focus - Cam.transform.position), dt * 4f);
                return;
            }

            // Menu / spectator orbit.
            orbitT += dt * 0.05f;
            float r = Arena != null ? Arena.SizeX * 0.62f : 60f;
            Vector3 pos = new Vector3(Mathf.Sin(orbitT) * r, r * 0.55f, -Mathf.Cos(orbitT) * r * 0.75f);
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(-pos + Vector3.up * 4f);
        }

        Vector3 deathCamWant;

        bool IsKillerCollider(Collider c) =>
            killer != null && (c.GetComponentInParent<Soldier>() == killer || (killer.Vehicle != null && c.GetComponentInParent<Vehicle>() == killer.Vehicle));

        /// <summary>Nothing but the killer between the camera point and the killer.</summary>
        bool ClearView(Vector3 from, Vector3 to) =>
            !Physics.Linecast(from, to, out var h, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore) || IsKillerCollider(h.collider);

        // ------------------------------------------------------------ events

        public void OnCapture(Soldier carrier, Flag flag)
        {
            int t = (int)carrier.team;
            captures[t]++;
            carrier.caps++;
            flag.ReturnHome();
            ShowBanner(carrier.label + " CAPTURED the " + flag.team.Label() + " flag!", carrier.team.Main(), 3f);
            FX.Burst(carrier.Pos + Vector3.up, carrier.team.Light(), 30);
            Sfx.Capture();
            if (captures[t] >= capturesToWinRound) EndRound(carrier.team, captures[t] + " captures");
            else if (Overtime) EndRound(carrier.team, "Overtime capture");
        }

        public void OnFlagTaken(Flag flag, Soldier by)
        {
            bool ours = Player != null && flag.team == Player.team;
            ShowBanner(by.label + (ours ? " has YOUR flag!" : " has the " + flag.team.Label() + " flag!"), by.team.Main(), 2.5f);
            Sfx.FlagAlert();
        }

        public void OnFlagDropped(Flag flag) => ShowBanner(flag.team.Label() + " flag dropped", flag.team.Light(), 1.5f);

        public void OnFlagReturned(Flag flag, Soldier by)
        {
            ShowBanner(flag.team.Label() + " flag returned" + (by != null ? " by " + by.label : ""), flag.team.Main(), 2f);
            Sfx.Pickup(flag.Pos);
        }

        public void OnKill(Soldier k, Soldier victim, bool head, WeaponDef weapon)
        {
            if (k != null) roundKills[(int)k.team]++;
            Feed.Add(new FeedLine
            {
                killer = k != null ? k.label : "?", victim = victim.label, weapon = weapon != null ? weapon.name : "",
                head = head, kc = k != null ? k.team.Main() : Color.gray, vc = victim.team.Main(), time = Time.unscaledTime
            });
            if (Feed.Count > 6) Feed.RemoveAt(0);
            Sfx.Die(victim.Pos);
            if (k != null && k == Player) { HitMarkerKill = true; HitMarkerTime = Time.unscaledTime; Sfx.KillConfirm(); }
            if (victim == Player)
            {
                killer = k;
                KilledBy = k != null ? k.label + "  (" + (weapon != null ? weapon.name : "") + (head ? ", headshot" : "") + ")" : "";
                shake = 1.2f;
            }
        }

        public void OnDamaged(Soldier victim, Soldier attacker)
        {
            if (victim != Player) return;
            shake = Mathf.Max(shake, 0.6f);
            DamageMarks.Add(new DamageMark { from = attacker != null ? attacker.Pos : victim.Pos, time = Time.unscaledTime });
            if (DamageMarks.Count > 6) DamageMarks.RemoveAt(0);
            Sfx.Hurt();
        }

        public void OnPlayerHitConfirmed(bool head)
        {
            HitMarkerTime = Time.unscaledTime;
            HitMarkerHead = head;
            HitMarkerKill = false;
            if (head) Sfx.Headshot(); else Sfx.HitTick();
        }

        public void OnVehicleDamaged(Vehicle v, Soldier attacker)
        {
            if (Player != null && v.Driver == Player)
            {
                shake = Mathf.Max(shake, 0.35f);
                DamageMarks.Add(new DamageMark { from = attacker != null ? attacker.Pos : v.transform.position, time = Time.unscaledTime });
                if (DamageMarks.Count > 6) DamageMarks.RemoveAt(0);
            }
        }

        public void OnVehicleDestroyed(Vehicle v, Soldier attacker)
        {
            Feed.Add(new FeedLine
            {
                killer = attacker != null ? attacker.label : "?", victim = v.homeTeam.Label() + " " + v.DisplayName, weapon = "destroyed",
                kc = attacker != null ? attacker.team.Main() : Color.gray, vc = v.homeTeam.Main(), time = Time.unscaledTime
            });
            if (Feed.Count > 6) Feed.RemoveAt(0);
            if (attacker != null && attacker == Player) { HitMarkerKill = true; HitMarkerTime = Time.unscaledTime; Sfx.KillConfirm(); }
        }

        public void Shake(float amount) => shake = Mathf.Max(shake, amount);

        public void OnExplosion(Vector3 pos, float radius)
        {
            if (Player == null || !Player.Alive) return;
            float d = Vector3.Distance(Player.Pos, pos);
            if (d < radius * 4f) shake = Mathf.Max(shake, Mathf.Lerp(1.2f, 0.1f, d / (radius * 4f)));
        }

        public void OnRespawn(Soldier s)
        {
            if (s == Player) killer = null;
        }

        public void OnPowerTaken(PowerUp p, Soldier by)
        {
            if (p.slot >= 0 && p.slot < PowerSlots.Length)
            {
                PowerSlots[p.slot] = null;
                powerTimers[p.slot] = powerRespawn;
            }
            Sfx.Pickup(p.Pos);
            if (by == Player) ShowBanner("+ " + PowerUp.LabelOf(p.type), PowerUp.ColorOf(p.type), 1.2f);
        }

        public void ShowBanner(string text, Color c, float time)
        {
            Banner = text;
            BannerColor = c;
            BannerTimer = time;
        }

        // ------------------------------------------------------------ update

        void Update()
        {
            if (probeFrames > 0 && --probeFrames == 0) UpdateReflections();
            float dt = Time.deltaTime;
            if (Input.GetKeyDown(KeyCode.M)) { Sfx.Muted = !Sfx.Muted; SavePrefs(); }
            bool esc = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);

            switch (State)
            {
                case GState.Menu:
                    if (Input.GetKeyDown(KeyCode.Return)) StartMatch();
                    break;
                case GState.Countdown:
                    if (esc) { Pause(); break; }
                    Countdown -= dt;
                    int c = Mathf.CeilToInt(Countdown);
                    if (c < lastBeep && c > 0) { lastBeep = c; Sfx.Beep(); }
                    if (Countdown <= 0f)
                    {
                        State = GState.Playing;
                        ShowBanner("GO!", Color.white, 1f);
                        Sfx.Go();
                    }
                    break;
                case GState.Playing:
                    if (esc) { Pause(); break; }
                    TickRound(dt);
                    break;
                case GState.Paused:
                    if (esc) Resume();
                    break;
                case GState.RoundOver:
                    RoundOverTimer -= dt;
                    if ((RoundOverTimer <= 0f && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0)))
                        || RoundOverTimer < -6f) NextAfterRound();
                    break;
                case GState.MatchOver:
                    if (Input.GetKeyDown(KeyCode.Return)) StartMatch();
                    else if (Input.GetKeyDown(KeyCode.Escape)) GoMenu();
                    break;
            }

            // Cursor: locked only while actually playing as a human.
            bool lockIt = InputLocked && Application.isFocused;
            if (lockIt && Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
            if (!InputLocked && Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (InputLocked && State == GState.Countdown && Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;

            BannerTimer -= Time.unscaledDeltaTime;
            Feed.RemoveAll(f => Time.unscaledTime - f.time > 7f);
            DamageMarks.RemoveAll(d => Time.unscaledTime - d.time > 1.2f);
        }

        void TickRound(float dt)
        {
            RoundTimer -= dt;
            for (int i = 0; i < PowerSlots.Length; i++)
            {
                if (PowerSlots[i] != null) continue;
                powerTimers[i] -= dt;
                if (powerTimers[i] <= 0f)
                    PowerSlots[i] = PowerUp.Create(PowerUp.RandomType(), i, Arena.PowerSpawns[i], ArenaRoot);
            }
            if (RoundTimer > 0f) return;
            if (!Overtime)
            {
                if (captures[0] != captures[1])
                    EndRound(captures[0] > captures[1] ? Team.Red : Team.Blue, "Most captures at time");
                else
                {
                    Overtime = true;
                    RoundTimer = overtimeLength;
                    ShowBanner("OVERTIME  -  next capture wins!", new Color(1f, 0.85f, 0.3f), 3f);
                    Sfx.Go();
                }
            }
            else if (roundKills[0] != roundKills[1])
                EndRound(roundKills[0] > roundKills[1] ? Team.Red : Team.Blue, "Most eliminations in overtime");
            else
                EndRound(null, "Draw");
        }
    }
}

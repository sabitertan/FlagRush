using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlagRush
{
    public struct SoldierInput
    {
        public Vector3 move;      // world-space XZ direction, magnitude <= 1
        public bool sprint, jump, dash, fire, firePressed, aim, reload, use;
        public Vector2 drive;     // vehicle: x steer, y throttle
        public float lift;        // helicopter: +1 climb, -1 descend
        public int switchTo;      // -1 = none
        public int cycle;         // -1 / 0 / +1

        public static SoldierInput None => new SoldierInput { switchTo = -1 };
    }

    /// <summary>
    /// One combatant (player or bot). Brains write Yaw/Pitch and call SetInput each frame.
    /// Movement: CharacterController with ground/air acceleration, coyote time, jump buffering and a dash.
    /// Combat: hitscan weapons with spread, bloom, recoil (auto-recovering), headshots, armor and regen.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Soldier : MonoBehaviour
    {
        public const float MaxHp = 100f, MaxArmor = 50f, EyeHeight = 1.6f;

        public Team team;
        public string label;
        public bool isHuman;

        [Header("Movement")]
        public float walkSpeed = 5.0f;
        public float sprintSpeed = 7.2f;
        public float aimSpeed = 3.2f;
        public float groundAccel = 50f;
        public float groundDecel = 45f;
        public float airAccel = 12f;
        public float jumpSpeed = 7.4f;
        public float gravity = 22f;
        public float coyoteTime = 0.12f;
        public float jumpBufferTime = 0.12f;
        public float dashSpeed = 14f;
        public float dashDuration = 0.16f;
        public float dashCooldown = 1.8f;

        [Header("Combat")]
        public float respawnDelay = 4f;
        public float spawnProtect = 2f;
        public float regenDelay = 5f;
        public float regenRate = 15f;

        [Header("Bot handicaps (set by BotBrain)")]
        public float speedMultiplier = 1f;
        public float damageMultiplier = 1f;
        public float extraSpread;

        [Header("Stats (match)")]
        public int kills, deaths, caps, returns, headshots;

        public float Yaw, Pitch;
        public float RecoilPitch { get; private set; }
        public bool Alive { get; private set; }
        public float Hp { get; private set; }
        public float Armor { get; private set; }
        public Flag Carrying { get; set; }
        public Weapon[] Weapons { get; private set; }
        public int CurrentIndex { get; private set; }
        public Weapon Current => Weapons[CurrentIndex];
        public bool Grounded { get; private set; }
        /// <summary>On a ladder right now.</summary>
        public bool Climbing { get; private set; }
        /// <summary>Set by a bot's brain while it climbs to a rooftop helicopter (bots otherwise stay on the ground).</summary>
        public bool BotClimb;
        /// <summary>Standing at the foot of (or on) a ladder.</summary>
        public bool NearLadder { get; private set; }
        public float climbSpeed = 3.2f;
        public bool Aiming { get; private set; }
        public bool Sprinting { get; private set; }
        public bool Dashing => dashT > 0f;
        public bool Protected => Time.time < protectUntil;
        public bool Switching => Time.time < switchEnd;
        public float DashCharge01 => 1f - Mathf.Clamp01(dashCd / dashCooldown);
        public float RespawnLeft => Mathf.Max(0f, respawnT);
        public float RespawnDelay => respawnDelay;
        public float SpeedLeft => Mathf.Max(0f, speedUntil - Time.time);
        public float DamageLeft => Mathf.Max(0f, damageUntil - Time.time);
        public float LastFiredTime { get; private set; } = -99f;
        public float LastDamagedTime { get; private set; } = -99f;
        public Soldier LastAttacker { get; private set; }
        public Vector3 Velocity => vel;
        public Vector3 Pos => transform.position;
        public Vector3 EyePos => eye.position;
        public Vector3 Forward => eye.forward;
        public Transform Eye => eye;
        public Collider HeadCollider => headCol;
        public float CurrentSpread { get; private set; }
        public Viewmodel Viewmodel { get; set; }
        public Vehicle Vehicle { get; private set; }
        public const float EnterRange = 3.8f;

        SoldierInput input = SoldierInput.None;
        CharacterController cc;
        Vector3 vel, dashDir;
        float coyote, jumpBuf, dashT, dashCd, protectUntil, respawnT, deathT, switchEnd;
        float speedUntil, damageUntil;
        Transform eye, body, gunPivot, muzzle;
        Renderer[] bodyRenderers;
        SphereCollider headCol;
        GameObject muzzleFlash;
        float flashOff;

        // ------------------------------------------------------------ construction

        public static Soldier Create(Team team, string label, bool human, Transform parent)
        {
            var go = new GameObject("Soldier " + label) { layer = Ragdoll.ActorLayer };
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<Soldier>();
            s.team = team;
            s.label = label;
            s.isHuman = human;
            s.Build();
            return s;
        }

        void Build()
        {
            cc = GetComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            eye = new GameObject("Eye").transform;
            eye.SetParent(transform, false);
            eye.localPosition = new Vector3(0f, EyeHeight, 0f);

            BuildBody();

            Weapons = new Weapon[Arsenal.All.Length];
            for (int i = 0; i < Weapons.Length; i++) Weapons[i] = new Weapon(Arsenal.All[i]);
            Alive = true;
            Hp = MaxHp;
        }

        // Segmented body: each bone has a "Mesh" child with its visuals, so ragdolls can copy them.
        readonly List<Ragdoll.Seg> segs = new List<Ragdoll.Seg>();
        Transform hips, spine, thighL, thighR, shinL, shinR;
        float walkPhase;

        static Transform Bone(Transform parent, string name, Vector3 pos, Quaternion? rot = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            if (rot.HasValue) t.localRotation = rot.Value;
            new GameObject("Mesh").transform.SetParent(t, false);
            return t;
        }

        static Transform M(Transform bone) => bone.GetChild(0);

        int AddSeg(Transform bone, Vector3 center, Vector3 size, int parent, float mass, float lo, float hi, float swing)
        {
            segs.Add(new Ragdoll.Seg { bone = bone, mesh = M(bone), center = center, size = size, parent = parent, mass = mass, lowTwist = lo, highTwist = hi, swing = swing });
            return segs.Count - 1;
        }

        /// <summary>Arm built as upper arm + forearm bones aimed from shoulder to elbow to hand (gun-pivot space).</summary>
        void Arm(string side, Vector3 shoulder, Vector3 elbow, Vector3 hand, int torsoSeg, Color sleeve, Color glove)
        {
            var upper = Bone(gunPivot, "UpperArm" + side, shoulder, Quaternion.FromToRotation(Vector3.down, elbow - shoulder));
            float lu = (elbow - shoulder).magnitude;
            Mats.Part(M(upper), "Sleeve", new Vector3(0, -lu * 0.5f, 0), new Vector3(0.12f, lu, 0.12f), Surf.Fabric, sleeve);
            Mats.Part(M(upper), "Patch", new Vector3(0, -0.08f, 0), new Vector3(0.125f, 0.07f, 0.125f), Surf.Fabric, team.Main());
            int iu = AddSeg(upper, new Vector3(0, -lu * 0.5f, 0), new Vector3(0.12f, lu, 0.12f), torsoSeg, 3f, -90f, 90f, 70f);
            var fore = Bone(upper, "Forearm" + side, new Vector3(0, -lu, 0));
            fore.rotation = gunPivot.rotation * Quaternion.FromToRotation(Vector3.down, hand - elbow);
            float lf = (hand - elbow).magnitude;
            Mats.Part(M(fore), "Sleeve", new Vector3(0, -lf * 0.45f, 0), new Vector3(0.1f, lf * 0.9f, 0.1f), Surf.Fabric, sleeve);
            Mats.Part(M(fore), "Glove", new Vector3(0, -lf, 0), new Vector3(0.085f, 0.1f, 0.09f), Surf.Fabric, glove);
            AddSeg(fore, new Vector3(0, -lf * 0.5f, 0), new Vector3(0.1f, lf, 0.1f), iu, 2f, -5f, 125f, 15f);
        }

        void BuildBody()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            segs.Clear();
            Color uni = Color.Lerp(team.Main(), new Color(0.42f, 0.42f, 0.38f), 0.35f);
            Color vest = Color.Lerp(team.Dark(), new Color(0.27f, 0.28f, 0.25f), 0.45f);
            Color pants = Color.Lerp(team.Dark(), new Color(0.44f, 0.42f, 0.36f), 0.6f);
            Color gearC = new Color(0.32f, 0.32f, 0.28f);
            Color glove = new Color(0.22f, 0.21f, 0.2f);
            Color skinC = new Color(0.86f, 0.7f, 0.56f);

            hips = Bone(body, "Hips", new Vector3(0f, 0.95f, 0f));
            Mats.Part(M(hips), "Pelvis", new Vector3(0, -0.03f, 0), new Vector3(0.36f, 0.2f, 0.22f), Surf.Fabric, pants);
            Mats.Part(M(hips), "Belt", new Vector3(0, 0.06f, 0), new Vector3(0.38f, 0.05f, 0.24f), Surf.Rubber, Color.white);
            Mats.Part(M(hips), "Holster", new Vector3(0.2f, -0.06f, 0.02f), new Vector3(0.06f, 0.16f, 0.1f), Surf.Polymer, Color.white);
            int iH = AddSeg(hips, new Vector3(0, -0.02f, 0), new Vector3(0.36f, 0.24f, 0.22f), -1, 12f, 0f, 0f, 0f);

            spine = Bone(hips, "Spine", new Vector3(0f, 0.08f, 0f));
            Mats.Part(M(spine), "Torso", new Vector3(0, 0.25f, 0), new Vector3(0.4f, 0.5f, 0.22f), Surf.Fabric, uni);
            Mats.Part(M(spine), "Vest", new Vector3(0, 0.27f, 0.005f), new Vector3(0.43f, 0.38f, 0.27f), Surf.Fabric, vest);
            for (int i = -1; i <= 1; i++)
                Mats.Part(M(spine), "Pouch", new Vector3(i * 0.12f, 0.16f, 0.15f), new Vector3(0.1f, 0.13f, 0.05f), Surf.Fabric, vest * 0.85f);
            Mats.Part(M(spine), "Radio", new Vector3(-0.13f, 0.36f, 0.15f), new Vector3(0.06f, 0.1f, 0.04f), Surf.Polymer, Color.white);
            Mats.Part(M(spine), "Pack", new Vector3(0, 0.3f, -0.19f), new Vector3(0.32f, 0.36f, 0.12f), Surf.Fabric, gearC);
            Mats.Part(M(spine), "Collar", new Vector3(0, 0.51f, 0), new Vector3(0.2f, 0.05f, 0.18f), Surf.Fabric, vest);
            int iS = AddSeg(spine, new Vector3(0, 0.27f, 0), new Vector3(0.43f, 0.52f, 0.28f), iH, 20f, -20f, 30f, 20f);

            var head = Bone(spine, "Head", new Vector3(0f, 0.55f, 0f));
            Mats.Part(M(head), "Face", new Vector3(0, 0.12f, 0.01f), new Vector3(0.19f, 0.23f, 0.21f), Surf.Skin, skinC);
            Mats.Prim(PrimitiveType.Sphere, M(head), "Helmet", new Vector3(0, 0.2f, -0.005f), new Vector3(0.29f, 0.22f, 0.31f),
                Mats.Surface(Surf.PaintedMetal, vest, 1f, new Vector2(0.3f, 0.3f)));
            Mats.Part(M(head), "Rim", new Vector3(0, 0.15f, -0.005f), new Vector3(0.27f, 0.025f, 0.29f), Surf.Fabric, vest * 0.8f);
            Mats.Part(M(head), "Goggles", new Vector3(0, 0.235f, 0.13f), new Vector3(0.19f, 0.045f, 0.04f), Surf.Polymer, Color.white);
            Mats.Part(M(head), "Lens", new Vector3(0, 0.235f, 0.152f), new Vector3(0.16f, 0.03f, 0.005f), Surf.Metal, new Color(0.4f, 0.6f, 0.7f));
            AddSeg(head, new Vector3(0, 0.14f, 0), new Vector3(0.24f, 0.3f, 0.27f), iS, 5f, -35f, 35f, 35f);

            for (int side = -1; side <= 1; side += 2)
            {
                var thigh = Bone(hips, side < 0 ? "ThighL" : "ThighR", new Vector3(side * 0.1f, -0.06f, 0f));
                Mats.Part(M(thigh), "Thigh", new Vector3(0, -0.22f, 0), new Vector3(0.16f, 0.46f, 0.18f), Surf.Fabric, pants);
                Mats.Part(M(thigh), "Pocket", new Vector3(side * 0.085f, -0.22f, 0.01f), new Vector3(0.03f, 0.12f, 0.12f), Surf.Fabric, pants * 0.9f);
                int it = AddSeg(thigh, new Vector3(0, -0.22f, 0), new Vector3(0.16f, 0.46f, 0.18f), iH, 8f, -75f, 25f, 25f);
                var shin = Bone(thigh, side < 0 ? "ShinL" : "ShinR", new Vector3(0f, -0.45f, 0f));
                Mats.Part(M(shin), "Shin", new Vector3(0, -0.2f, 0), new Vector3(0.14f, 0.42f, 0.15f), Surf.Fabric, pants);
                Mats.Part(M(shin), "Knee", new Vector3(0, -0.02f, 0.07f), new Vector3(0.12f, 0.1f, 0.05f), Surf.Rubber, Color.white);
                Mats.Part(M(shin), "Boot", new Vector3(0, -0.42f, 0.04f), new Vector3(0.15f, 0.12f, 0.27f), Surf.Rubber, new Color(1.4f, 1.2f, 1f));
                AddSeg(shin, new Vector3(0, -0.24f, 0.01f), new Vector3(0.15f, 0.48f, 0.18f), it, 5f, -3f, 120f, 8f);
                if (side < 0) { thighL = thigh; shinL = shin; } else { thighR = thigh; shinR = shin; }
            }

            gunPivot = new GameObject("GunPivot").transform;
            gunPivot.SetParent(body, false);
            gunPivot.localPosition = new Vector3(0f, 1.43f, 0f);
            Arm("R", new Vector3(0.22f, -0.02f, 0f), new Vector3(0.28f, -0.3f, 0.12f), new Vector3(0.1f, -0.17f, 0.36f), iS, uni, glove);
            Arm("L", new Vector3(-0.2f, -0.02f, 0.04f), new Vector3(-0.1f, -0.28f, 0.32f), new Vector3(0.08f, -0.14f, 0.6f), iS, uni, glove);

            // Third-person rifle (its own segment so it drops when the soldier dies).
            var gun = Bone(gunPivot, "Gun", new Vector3(0.1f, -0.1f, 0.5f));
            var gm = M(gun);
            Mats.Part(gm, "Receiver", Vector3.zero, new Vector3(0.055f, 0.08f, 0.4f), Surf.Metal, Color.white);
            Mats.Part(gm, "Handguard", new Vector3(0, 0.005f, 0.27f), new Vector3(0.06f, 0.065f, 0.2f), Surf.Polymer, Color.white);
            Mats.Cyl(gm, "Barrel", new Vector3(0, 0.01f, 0.45f), 0.022f, 0.22f, Surf.Metal, Color.white, Quaternion.Euler(90f, 0f, 0f));
            Mats.Part(gm, "Mag", new Vector3(0, -0.09f, 0.04f), new Vector3(0.035f, 0.13f, 0.075f), Surf.Polymer, Color.white, Quaternion.Euler(-12f, 0f, 0f));
            Mats.Part(gm, "Stock", new Vector3(0, -0.02f, -0.28f), new Vector3(0.045f, 0.09f, 0.18f), Surf.Polymer, Color.white);
            Mats.Part(gm, "Optic", new Vector3(0, 0.07f, 0.02f), new Vector3(0.04f, 0.05f, 0.09f), Surf.Polymer, Color.white);
            Mats.Part(gm, "Tape", new Vector3(0, 0.005f, 0.3f), new Vector3(0.062f, 0.067f, 0.02f), Surf.Fabric, team.Main());
            AddSeg(gun, new Vector3(0, 0f, 0.05f), new Vector3(0.07f, 0.12f, 0.75f), iS, 3.5f, -177f, 177f, 177f);

            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(gunPivot, false);
            muzzle.localPosition = new Vector3(0.1f, -0.09f, 1.08f);
            muzzleFlash = Mats.Box(muzzle, "Flash", Vector3.zero, new Vector3(0.18f, 0.18f, 0.3f), Mats.Unlit(new Color(1f, 0.85f, 0.4f, 0.9f)));
            muzzleFlash.SetActive(false);

            var headGo = new GameObject("HeadHitbox");
            headGo.transform.SetParent(transform, false);
            headGo.transform.localPosition = new Vector3(0f, 1.68f, 0f);
            headCol = headGo.AddComponent<SphereCollider>();
            headCol.radius = 0.2f;
            headCol.isTrigger = true;

            bodyRenderers = body.GetComponentsInChildren<Renderer>(true);
            if (isHuman) SetFirstPerson(true);
        }

        /// <summary>Procedural walk / run / air / seated pose for the legs and a little torso lean.</summary>
        void AnimateBody(float dt, bool seated)
        {
            if (seated)
            {
                thighL.localRotation = thighR.localRotation = Quaternion.Euler(-80f, 0f, 0f);
                shinL.localRotation = shinR.localRotation = Quaternion.Euler(80f, 0f, 0f);
                spine.localRotation = Quaternion.identity;
                hips.localPosition = new Vector3(0f, 0.95f, 0f);
                return;
            }
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            float spd = flat.magnitude;
            float amt = Grounded ? Mathf.Clamp01(spd / 5f) : 0f;
            float back = Vector3.Dot(flat, transform.forward) < -0.5f ? -1f : 1f;
            walkPhase += dt * spd * 1.7f * back;
            float air = Grounded ? 0f : 1f;
            float swing = Mathf.Sin(walkPhase) * Mathf.Lerp(25f, 42f, Mathf.Clamp01(spd / 7f)) * amt;
            thighL.localRotation = Quaternion.Euler(-swing - air * 40f, 0f, 0f);
            thighR.localRotation = Quaternion.Euler(swing - air * 15f, 0f, 0f);
            shinL.localRotation = Quaternion.Euler(Mathf.Max(0f, Mathf.Sin(walkPhase + 1.4f)) * 60f * amt + air * 70f, 0f, 0f);
            shinR.localRotation = Quaternion.Euler(Mathf.Max(0f, Mathf.Sin(walkPhase + Mathf.PI + 1.4f)) * 60f * amt + air * 30f, 0f, 0f);
            hips.localPosition = new Vector3(0f, 0.95f - Mathf.Abs(Mathf.Cos(walkPhase)) * 0.045f * amt, 0f);
            spine.localRotation = Quaternion.Euler(Sprinting ? 14f : 4f * amt, Mathf.Sin(walkPhase) * 6f * amt, 0f);
        }

        void SpawnRagdoll(Soldier killer, bool head, WeaponDef weapon)
        {
            Vector3 dir = killer != null && killer != this ? Pos - killer.Pos : -transform.forward;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : -transform.forward;
            float power = weapon != null ? Mathf.Clamp(weapon.damage * weapon.pellets * 1.6f, 30f, 170f) : 45f;
            int seg = head ? 2 : 1;
            Vector3 hit = segs[seg].bone.TransformPoint(segs[seg].center) + Random.insideUnitSphere * 0.08f;
            Ragdoll.Spawn(segs, vel, dir * power + Vector3.up * power * 0.2f, hit, seg);
        }

        /// <summary>Hide our own body from our camera but keep its shadow.</summary>
        public void SetFirstPerson(bool fp)
        {
            foreach (var r in bodyRenderers)
                r.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        public void SetInput(SoldierInput i) => input = i;

        // ------------------------------------------------------------ frame

        void Update()
        {
            var gm = GameManager.I;
            float dt = Time.deltaTime;

            if (!Alive)
            {
                deathT += dt;
                if (gm != null && gm.State == GState.Playing)
                {
                    respawnT -= dt;
                    if (respawnT <= 0f) Respawn(gm.RandomSpawn(team));
                }
                return;
            }

            if (gm == null || gm.State != GState.Playing) input = SoldierInput.None;

            if (Vehicle != null) { AnimateBody(dt, true); RideUpdate(dt); return; }
            if (input.use && TryEnterVehicle()) return;

            // Look (+ recoil that recovers on its own).
            RecoilPitch = Mathf.MoveTowards(RecoilPitch, 0f, (6f + Mathf.Abs(RecoilPitch) * 6f) * dt);
            Pitch = Mathf.Clamp(Pitch, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, Yaw, 0f);
            eye.localRotation = Quaternion.Euler(Mathf.Clamp(Pitch + RecoilPitch, -89f, 89f), 0f, 0f);
            gunPivot.localRotation = Quaternion.Euler(Mathf.Clamp(Pitch, -60f, 60f), 0f, 0f);

            Move(dt);
            AnimateBody(dt, false);
            UpdateWeapons();

            if (Time.time - LastDamagedTime > regenDelay && Hp < MaxHp)
                Hp = Mathf.Min(MaxHp, Hp + regenRate * dt);

            if (muzzleFlash.activeSelf && Time.time > flashOff) muzzleFlash.SetActive(false);
            if (Pos.y < -20f && gm != null) Respawn(gm.RandomSpawn(team));
        }

        // ------------------------------------------------------------ vehicles

        public Vehicle NearestEnterable()
        {
            var gm = GameManager.I;
            if (gm == null) return null;
            Vehicle best = null;
            float bestD = EnterRange;
            foreach (var v in gm.Vehicles)
            {
                if (!v.CanEnter(this) && !v.CanTakeOver(this)) continue;
                if (Mathf.Abs(v.transform.position.y - Pos.y) > 2.5f) continue;
                Vector3 d = v.transform.position - Pos; d.y = 0f;
                float dist = d.magnitude - v.Radius * 0.6f;
                if (dist < bestD) { bestD = dist; best = v; }
            }
            return best;
        }

        public bool TryEnterVehicle()
        {
            var v = NearestEnterable();
            if (v == null) return false;
            if (v.Driver != null)
            {
                // Taking over from a bot: it gets out (an enemy is thrown out and dazed for a moment).
                var old = v.Driver;
                bool enemy = old.team != team;
                old.ExitVehicle(true);
                if (enemy) old.Push((old.Pos - v.transform.position).normalized * 6f + Vector3.up * 3f);
                var gm = GameManager.I;
                if (gm != null) gm.ShowBanner(enemy ? "Hijacked the " + v.DisplayName + "!" : old.label + " handed you the " + v.DisplayName, team.Light(), 2f);
            }
            Vehicle = v;
            v.SetDriver(this);
            cc.enabled = false;
            vel = Vector3.zero;
            dashT = 0f;
            foreach (var w in Weapons) w.reloadEnd = 0f;
            if (v.ProtectsDriver) { body.gameObject.SetActive(false); headCol.enabled = false; }
            else body.localPosition = new Vector3(0f, -0.35f, 0f);
            if (isHuman) SetFirstPerson(false);
            Sfx.Pickup(Pos);
            return true;
        }

        public void ExitVehicle(bool forced = false)
        {
            var v = Vehicle;
            if (v == null) return;
            var gm = GameManager.I;
            Vector3 at = v.ExitPoint(gm != null ? gm.Arena : null);
            v.SetDriver(null);
            Vehicle = null;
            transform.position = at;
            transform.rotation = Quaternion.Euler(0f, Yaw, 0f);
            body.localPosition = Vector3.zero;
            if (Alive)
            {
                body.gameObject.SetActive(true);
                headCol.enabled = true;
                cc.enabled = true;
                if (isHuman) SetFirstPerson(true);
            }
        }

        void RideUpdate(float dt)
        {
            var v = Vehicle;
            if (v == null || !v.Alive) { ExitVehicle(true); return; }
            transform.SetPositionAndRotation(v.SeatPos, v.transform.rotation);
            Pitch = Mathf.Clamp(Pitch, -60f, 45f);
            RecoilPitch = 0f;
            eye.rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            Aiming = Sprinting = Grounded = false;
            v.SetDriverInput(input);
            if (input.use) { ExitVehicle(); return; }
            if (Time.time - LastDamagedTime > regenDelay && Hp < MaxHp)
                Hp = Mathf.Min(MaxHp, Hp + regenRate * dt);
        }

        /// <summary>External knockback (vehicles, explosions).</summary>
        public void Push(Vector3 impulse)
        {
            if (Vehicle != null) return;
            vel += impulse;
        }

        void Move(float dt)
        {
            Grounded = cc.isGrounded;
            coyote = Grounded ? coyoteTime : coyote - dt;
            jumpBuf = input.jump ? jumpBufferTime : jumpBuf - dt;
            dashCd -= dt;
            if (Climb(dt)) return;

            var w = Current;
            Aiming = input.aim && !w.Reloading && !Switching && !Dashing;
            bool moving = input.move.sqrMagnitude > 0.05f;
            // Sprint starts on the ground and is kept through jumps.
            Sprinting = input.sprint && moving && !Aiming && !input.fire && (Grounded || Sprinting);

            float max = Sprinting ? sprintSpeed : Aiming ? aimSpeed : walkSpeed;
            max *= speedMultiplier * w.def.moveMult;
            if (Time.time < speedUntil) max *= 1.3f;
            if (Carrying != null) max *= 0.9f;

            Vector3 hv = new Vector3(vel.x, 0f, vel.z);
            if (input.dash && dashCd <= 0f && dashT <= 0f)
            {
                dashDir = moving ? input.move.normalized : transform.forward;
                dashT = dashDuration;
                dashCd = dashCooldown * (Carrying != null ? 1.5f : 1f);
                Sfx.Dash(transform.position, isHuman);
            }

            if (dashT > 0f)
            {
                dashT -= dt;
                hv = dashDir * dashSpeed;
            }
            else
            {
                Vector3 target = input.move * max;
                float a = Grounded ? (moving ? groundAccel : groundDecel) : airAccel;
                hv = Vector3.MoveTowards(hv, target, a * dt);
            }

            if (Grounded && vel.y < 0f) vel.y = -2f;
            if (jumpBuf > 0f && coyote > 0f)
            {
                vel.y = jumpSpeed;
                jumpBuf = 0f;
                coyote = 0f;
            }
            vel.y -= gravity * dt;
            vel = new Vector3(hv.x, vel.y, hv.z);

            var flags = cc.Move(vel * dt);
            if ((flags & CollisionFlags.Above) != 0 && vel.y > 0f) vel.y = 0f;
            // Keep horizontal velocity honest when blocked by walls (prevents "sticky" acceleration).
            Vector3 actual = cc.velocity;
            if (dashT <= 0f) { vel.x = actual.x; vel.z = actual.z; }
        }

        /// <summary>
        /// Ladders: walk into one (W) to climb, S to go down, Space to jump off. At the top you are pushed onto the roof
        /// (or off the hatch). Only players climb; bots keep to the ground so they never get stranded on a roof.
        /// </summary>
        bool Climb(float dt)
        {
            var gm = GameManager.I;
            NearLadder = false;
            if ((!isHuman && !BotClimb) || gm == null || gm.Arena == null || !gm.Arena.LadderAt(transform.position, out var lad)) { Climbing = false; return false; }
            if (!isHuman && lad.hatch) { Climbing = false; return false; }
            NearLadder = true;
            Vector3 pos = transform.position;
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 inward = lad.inward;
            if (lad.hatch)
            {
                // Free-standing ladder: start by walking at it; once on, W/S are up/down relative to where you face.
                Vector3 to = lad.bottom - pos; to.y = 0f;
                inward = Climbing || to.sqrMagnitude < 0.04f || Vector3.Dot(to.normalized, fwd) > 0.3f ? fwd : to.normalized;
            }
            float into = Vector3.Dot(input.move, inward);
            bool onTop = pos.y > lad.top - 0.3f;
            if (!Climbing)
            {
                if (into < 0.3f || (onTop && Grounded)) return false;
                Climbing = true;
            }
            if (input.jump)
            {
                Climbing = false;
                vel = -inward * 3f + Vector3.up * 4f;
                return false;
            }
            float vy = into > 0.1f ? climbSpeed : into < -0.1f ? -climbSpeed : 0f;
            if (vy < 0f && Grounded) { Climbing = false; return false; }
            // Hold the body on the ladder line, then step off at the top.
            Vector3 hold = (lad.hatch ? lad.bottom : lad.bottom - lad.inward * 0.45f) - pos; hold.y = 0f;
            Vector3 v = Vector3.up * vy + hold * 6f;
            if (vy > 0f && pos.y >= lad.top - 0.05f) v = (lad.hatch ? fwd : lad.inward) * 3.5f + Vector3.up * 1.2f;
            vel = v;
            Grounded = false; Sprinting = false; Aiming = false;
            cc.Move(vel * dt);
            return true;
        }

        // ------------------------------------------------------------ weapons

        void UpdateWeapons()
        {
            int len = Weapons.Length;
            if (input.switchTo >= 0 && input.switchTo < len && input.switchTo != CurrentIndex) SwitchTo(input.switchTo);
            else if (input.cycle != 0) SwitchTo((CurrentIndex + input.cycle + len) % len);

            var w = Current;
            if (w.Reloading && Time.time >= w.reloadEnd)
            {
                w.FinishReload();
                if (isHuman) Sfx.ReloadDone();
            }
            if (input.reload && w.CanReload) StartReload(w);

            w.bloom = Mathf.MoveTowards(w.bloom, 0f, Time.deltaTime * 5f);
            float spread = (Aiming ? w.def.aimSpread : w.def.hipSpread) + w.bloom + extraSpread;
            float hs = new Vector2(vel.x, vel.z).magnitude;
            if (!Grounded) spread *= 2.2f;
            else if (hs > 1f) spread *= Aiming ? 1.2f : 1.5f;
            if (Sprinting) spread *= 1.6f;
            CurrentSpread = spread;

            bool want = w.def.auto ? input.fire : input.firePressed;
            if (!want || w.Reloading || Switching || Dashing || Time.time < w.nextFire) return;
            if (w.mag <= 0)
            {
                if (w.CanReload) StartReload(w);
                else if (isHuman && input.firePressed) Sfx.Empty();
                w.nextFire = Time.time + 0.25f;
                return;
            }
            Fire(w, spread);
        }

        public void SwitchTo(int i)
        {
            if (i == CurrentIndex) return;
            Current.reloadEnd = 0f;
            CurrentIndex = i;
            switchEnd = Time.time + 0.35f;
            if (isHuman) Sfx.Switch();
        }

        void StartReload(Weapon w)
        {
            w.reloadEnd = Time.time + w.def.reloadTime;
            if (isHuman) Sfx.Reload();
        }

        void Fire(Weapon w, float spread)
        {
            var d = w.def;
            w.mag--;
            w.nextFire = Time.time + d.interval;
            w.bloom = Mathf.Min(w.bloom + d.bloomPerShot, 5f);
            LastFiredTime = Time.time;

            Vector3 origin = EyePos;
            Vector3 tracerStart = Viewmodel != null ? Viewmodel.MuzzleWorld : muzzle.position;
            bool hitAny = false, headAny = false;
            var gm = GameManager.I;

            if (d.projectile)
            {
                Vector3 pdir = Combat.Spread(Forward, spread);
                Shell.Spawn(origin + pdir * 0.8f, pdir, d, this, null);
                RecoilPitch -= d.recoil * (isHuman ? 1f : 0.5f);
                if (Viewmodel != null) Viewmodel.Kick(d.recoil);
                muzzleFlash.SetActive(true);
                flashOff = Time.time + 0.06f;
                Sfx.Gun(d.kind, muzzle.position, isHuman);
                return;
            }

            for (int p = 0; p < d.pellets; p++)
            {
                Vector3 dir = Combat.Spread(Forward, spread);
                Vector3 end = origin + dir * d.range;
                if (Combat.Trace(this, origin, dir, d.range, out var hit, out var victim, out bool head, out var veh))
                {
                    end = hit.point;
                    if (veh != null)
                    {
                        if (Combat.IsHostile(this, veh))
                        {
                            veh.TakeDamage(d.damage * d.vehicleMult * damageMultiplier, this, d);
                            hitAny = true;
                        }
                        FX.Impact(hit.point, hit.normal);
                    }
                    else if (victim != null)
                    {
                        if (victim.team != team)
                        {
                            float dist = hit.distance;
                            float fall = dist <= d.falloffStart ? 1f
                                : Mathf.Lerp(1f, 0.4f, (dist - d.falloffStart) / Mathf.Max(1f, d.range - d.falloffStart));
                            float dmg = d.damage * fall * (head ? d.headMult : 1f) * damageMultiplier * (Time.time < damageUntil ? 1.5f : 1f);
                            victim.TakeDamage(dmg, this, head, d);
                            hitAny = true;
                            headAny |= head;
                            FX.Hit(hit.point, victim.team.Main());
                        }
                    }
                    else FX.Impact(hit.point, hit.normal);
                }
                if (p == 0 || p % 3 == 0) FX.Tracer(tracerStart, end, team.Light());
            }

            float kick = d.recoil * (Aiming ? 0.6f : 1f) * (isHuman ? 1f : 0.5f);
            RecoilPitch -= kick;
            Yaw += Random.Range(-0.35f, 0.35f) * kick;
            if (Viewmodel != null) Viewmodel.Kick(d.recoil);
            muzzleFlash.SetActive(true);
            flashOff = Time.time + 0.04f;
            Sfx.Gun(d.kind, muzzle.position, isHuman);
            if (hitAny && isHuman && gm != null) gm.OnPlayerHitConfirmed(headAny);
        }

        // ------------------------------------------------------------ damage / life

        public void TakeDamage(float dmg, Soldier attacker, bool head, WeaponDef weapon)
        {
            if (!Alive || Protected) return;
            if (Vehicle != null && Vehicle.ProtectsDriver && weapon != Arsenal.Wreck) return;
            LastDamagedTime = Time.time;
            LastAttacker = attacker;
            if (Armor > 0f)
            {
                float absorb = Mathf.Min(Armor, dmg * 0.6f);
                Armor -= absorb;
                dmg -= absorb;
            }
            Hp -= dmg;
            var gm = GameManager.I;
            if (gm != null) gm.OnDamaged(this, attacker);
            if (Hp <= 0f) Die(attacker, head, weapon);
        }

        void Die(Soldier killer, bool head, WeaponDef weapon)
        {
            if (Vehicle != null) ExitVehicle(true);
            Alive = false;
            Hp = 0f;
            deaths++;
            if (killer != null && killer != this)
            {
                killer.kills++;
                if (head) killer.headshots++;
            }
            if (Carrying != null) Carrying.Drop(Pos);
            Carrying = null;
            if (body.gameObject.activeSelf) SpawnRagdoll(killer, head, weapon);
            body.gameObject.SetActive(false);
            cc.enabled = false;
            headCol.enabled = false;
            deathT = 0f;
            respawnT = respawnDelay;
            if (isHuman) SetFirstPerson(false);
            FX.Burst(Pos + Vector3.up, team.Main(), 14);
            var gm = GameManager.I;
            if (gm != null) gm.OnKill(killer, this, head, weapon);
        }

        public void ResetForRound(Vector3 spawn)
        {
            if (Vehicle != null) Vehicle.SetDriver(null);
            Vehicle = null;
            body.localPosition = Vector3.zero;
            body.gameObject.SetActive(true);
            Carrying = null;
            foreach (var w in Weapons) w.Refill();
            CurrentIndex = 0;
            Respawn(spawn);
        }

        void Respawn(Vector3 at)
        {
            var gm = GameManager.I;
            Vector2 jitter = Random.insideUnitCircle * 0.8f;
            cc.enabled = false;
            transform.position = at + new Vector3(jitter.x, 0.05f, jitter.y);
            cc.enabled = true;
            headCol.enabled = true;
            Yaw = team == Team.Red ? 90f : -90f;
            Pitch = 0f;
            RecoilPitch = 0f;
            vel = Vector3.zero;
            Alive = true;
            Hp = MaxHp;
            Armor = 0f;
            speedUntil = damageUntil = 0f;
            dashT = 0f; dashCd = 0f;
            foreach (var w in Weapons) w.Refill();
            protectUntil = Time.time + spawnProtect;
            body.gameObject.SetActive(true);
            body.localRotation = Quaternion.identity;
            if (isHuman) SetFirstPerson(true);
            if (gm != null) gm.OnRespawn(this);
        }

        // ------------------------------------------------------------ power-ups

        public bool Wants(PowerType t)
        {
            switch (t)
            {
                case PowerType.Medkit: return Hp < MaxHp - 1f;
                case PowerType.Armor: return Armor < MaxArmor - 1f;
                case PowerType.Ammo:
                    foreach (var w in Weapons) if (!w.Full) return true;
                    return false;
                default: return true;
            }
        }

        public void ApplyPower(PowerType t)
        {
            float now = Time.time;
            switch (t)
            {
                case PowerType.Medkit: Hp = Mathf.Min(MaxHp, Hp + 60f); break;
                case PowerType.Armor: Armor = MaxArmor; break;
                case PowerType.Ammo: foreach (var w in Weapons) { int m = w.mag; w.Refill(); w.mag = Mathf.Max(m, w.mag); } break;
                case PowerType.Speed: speedUntil = Mathf.Max(speedUntil, now) + 8f; break;
                case PowerType.Damage: damageUntil = Mathf.Max(damageUntil, now) + 8f; break;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    public enum BotRole { Attacker, Defender }

    /// <summary>
    /// Goal-driven CTF bot for the 3D game. A few times a second it picks a goal (run the flag home,
    /// return/chase our flag, grab theirs, escort, patrol, power-up detour), paths there with grid A*,
    /// and fights what it can see (raycast LOS). Skill 0..1 scales reaction, aim error, turn speed,
    /// spread handicap, damage, strafing and dodging.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class BotBrain : MonoBehaviour
    {
        public BotRole role = BotRole.Attacker;
        [Range(0f, 1f)] public float skill = 0.5f;

        Soldier s;
        List<Vector3> path = new List<Vector3>();
        int idx;
        Vector3 goal;
        bool hasGoal;
        float repathT, thinkT, scanT, rideStuckT;
        Soldier target;
        Vector3 targetPoint;
        float seen, aimHeight = 1.2f;
        float strafeSign = 1f, strafeT;
        Vector3 patrol;
        float patrolT;
        Vector3 lastPos;
        float stuckT, lastSwitch, nextJump;
        float noise;
        Vehicle wantVehicle, targetVeh;
        float driveStuckT, reverseUntil, rideStart = -1f;
        // Human-like aim: a miss offset that is large when a target is first acquired and
        // settles over time, plus a lagged aim point and burst fire with pauses.
        Vector3 aimOffset, smoothAim;
        object lastAimTarget;
        float burstUntil, pauseUntil;

        void Awake()
        {
            s = GetComponent<Soldier>();
            noise = Random.value * 100f;
        }

        public void SetSkill(float k)
        {
            skill = Mathf.Clamp01(k);
            s.speedMultiplier = Mathf.Lerp(0.78f, 0.92f, skill);
            s.extraSpread = Mathf.Lerp(3.2f, 0.9f, skill);
            s.damageMultiplier = Mathf.Lerp(0.5f, 0.85f, skill);
            path.Clear();
            hasGoal = false;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (s == null || gm == null || gm.Arena == null) return;
            if (!s.Alive || gm.State != GState.Playing)
            {
                path.Clear();
                hasGoal = false;
                target = null;
                targetVeh = null;
                StopBoarding();
                s.SetInput(SoldierInput.None);
                return;
            }

            float dt = Time.deltaTime;
            thinkT -= dt;
            if (thinkT <= 0f) { thinkT = Random.Range(0.25f, 0.4f); ChooseGoal(gm); }
            scanT -= dt;
            if (scanT <= 0f) { scanT = 0.12f; Scan(gm); }
            if (target != null || targetVeh != null) seen += dt;

            repathT -= dt;
            if (hasGoal && (repathT <= 0f || path.Count == 0)) Repath(gm);

            if (s.Vehicle != null)
            {
                StopBoarding();
                if (wantVehicle != null || rideStart < 0f)
                {
                    // Just got in: the goal was the vehicle itself, so pick the real one.
                    wantVehicle = null;
                    rideStart = Time.time;
                    ChooseGoal(gm);
                    Repath(gm);
                }
                if (s.Vehicle.Flies) FlyUpdate(gm, dt); else DriveUpdate(gm, dt);
                return;
            }
            rideStart = -1f;
            if (boardHeli != null && !BoardValid()) StopBoarding();

            var inp = SoldierInput.None;
            Vector3 move = FollowPath(gm);
            bool special = false;
            if (boardHeli != null)
            {
                var bm = BoardMove(gm, ref inp);
                if (bm.HasValue) { move = bm.Value; special = true; }
            }
            else if (OnRoof(gm)) { move = RoofEscape(gm); special = true; }
            float turn = Mathf.Lerp(90f, 260f, skill);

            if (target != null || targetVeh != null)
            {
                Vector3 eye = s.EyePos;
                Vector3 tp = targetVeh != null ? targetVeh.Center : target.Pos + Vector3.up * aimHeight;
                float dist = Vector3.Distance(eye, tp);
                if (targetVeh != null && s.CurrentIndex == 4)
                    tp += targetVeh.Velocity * (dist / Arsenal.All[4].projSpeed) * skill * 0.7f;
                Vector3 aimAt = HumanAim(tp, dist, dt);
                Look(aimAt, turn, dt);

                float angle = Vector3.Angle(s.Forward, aimAt - eye);
                float tol = Mathf.Atan2(0.6f, dist) * Mathf.Rad2Deg + Mathf.Lerp(5f, 2f, skill);
                float reaction = Mathf.Lerp(0.9f, 0.4f, skill);
                bool canFire = seen > reaction && angle < tol && Bursting();
                inp.fire = canFire;
                inp.firePressed = canFire;

                // Weapon by range.
                int want = dist < 9f ? 1 : dist > 38f ? 2 : 0;
                if (targetVeh != null && !s.Weapons[4].Empty && dist > 6f) want = 4;
                if (want != s.CurrentIndex && Time.time - lastSwitch > (want == 4 ? 0.5f : 2.5f) && (s.Weapons[want].mag > 0 || s.Weapons[want].CanReload))
                {
                    inp.switchTo = want;
                    lastSwitch = Time.time;
                }
                inp.aim = s.CurrentIndex == 2 && dist > 20f || (s.CurrentIndex == 0 && dist > 28f && skill > 0.6f);

                // Duel movement: strafe and hop (carriers just run).
                if (s.Carrying == null && dist < 30f && !special)
                {
                    strafeT -= dt;
                    if (strafeT <= 0f) { strafeSign = -strafeSign; strafeT = Random.Range(0.9f, 2f); }
                    Vector3 to = tp - eye; to.y = 0f; to.Normalize();
                    Vector3 perp = new Vector3(-to.z, 0f, to.x) * strafeSign;
                    Vector3 mixed = move * 0.6f + perp * Mathf.Lerp(0.15f, 0.55f, skill);
                    if (gm.Arena.HasClearPath(s.Pos, s.Pos + mixed.normalized * 1.2f)) move = mixed.normalized;
                    if (Time.time > nextJump && skill > 0.6f && Random.value < skill * dt * 0.25f)
                    {
                        inp.jump = true;
                        nextJump = Time.time + 4f;
                    }
                }
            }
            else
            {
                Vector3 dir = move.sqrMagnitude > 0.01f ? move : s.transform.forward;
                Look(s.EyePos + dir * 10f, turn * 0.6f, dt);
                if (s.Current.mag < s.Current.def.magSize * 0.4f && s.Current.CanReload) inp.reload = true;
                if (s.CurrentIndex != 0 && Time.time - lastSwitch > 3f) { inp.switchTo = 0; lastSwitch = Time.time; }
            }
            if (s.Current.mag == 0 && s.Current.CanReload) inp.reload = true;
            if (wantVehicle != null && s.Vehicle == null)
            {
                Vector3 dv = wantVehicle.transform.position - s.Pos; dv.y = 0f;
                if (!wantVehicle.CanEnter(s)) wantVehicle = null;
                else if (dv.magnitude < Soldier.EnterRange + wantVehicle.Radius * 0.6f - 0.6f) inp.use = true;
            }

            // Dodge when shot at.
            if (Time.time - s.LastDamagedTime < 0.25f && s.DashCharge01 >= 1f && Random.value < skill * 0.12f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, s.transform.forward) * (Random.value < 0.5f ? 1f : -1f);
                if (gm.Arena.HasClearPath(s.Pos, s.Pos + side * 3f, 0.4f)) { move = side; inp.dash = true; }
            }
            // Carrier bursts home on open ground.
            if (s.Carrying != null && s.DashCharge01 >= 1f && move.sqrMagnitude > 0.5f &&
                gm.Arena.HasClearPath(s.Pos, s.Pos + move * 5f, 0.4f) && Random.value < skill * dt * 0.5f)
                inp.dash = true;

            // Stuck: hop, re-path and wiggle.
            if (!special && move.sqrMagnitude > 0.05f && (s.Pos - lastPos).sqrMagnitude < 0.0009f)
            {
                stuckT += dt;
                if (stuckT > 0.5f)
                {
                    stuckT = 0f;
                    inp.jump = true;
                    Repath(gm);
                    Vector2 r = Random.insideUnitCircle.normalized;
                    move = new Vector3(r.x, 0f, r.y);
                }
            }
            else stuckT = 0f;
            lastPos = s.Pos;

            inp.move = move;
            inp.sprint = (target == null || s.Carrying != null) && move.sqrMagnitude > 0.5f;
            s.SetInput(inp);
        }

        /// Where the bot actually points: the real target plus an error that starts big on a fresh
        /// target (or after being hit) and settles, followed by a lagged tracking point.
        Vector3 HumanAim(Vector3 tp, float dist, float dt)
        {
            object cur = targetVeh != null ? (object)targetVeh : target;
            float spread = Mathf.Clamp(dist / 10f, 0.6f, 3f);
            if (cur != lastAimTarget)
            {
                lastAimTarget = cur;
                aimOffset = Random.insideUnitSphere * Mathf.Lerp(3.5f, 1.6f, skill) * spread;
                smoothAim = tp + aimOffset;
            }
            if (Time.time - s.LastDamagedTime < 0.1f)
                aimOffset += Random.insideUnitSphere * Mathf.Lerp(1.2f, 0.4f, skill);   // flinch
            aimOffset = Vector3.MoveTowards(aimOffset, Vector3.zero, Mathf.Lerp(0.8f, 2.2f, skill) * dt);

            float t = Time.time;
            float err = Mathf.Lerp(1.6f, 0.45f, skill) * spread * 0.5f;
            Vector3 wobble = new Vector3(Mathf.Sin(t * 1.7f + noise), Mathf.Sin(t * 2.3f + noise * 2f) * 0.6f,
                                         Mathf.Cos(t * 1.3f + noise)) * err;
            Vector3 want = tp + aimOffset + wobble;
            smoothAim = Vector3.Lerp(smoothAim, want, 1f - Mathf.Exp(-Mathf.Lerp(3f, 7f, skill) * dt));
            return smoothAim;
        }

        /// Holds the trigger in bursts with short pauses instead of a perfect continuous stream.
        bool Bursting()
        {
            float now = Time.time;
            if (now < pauseUntil) return false;
            if (now >= burstUntil)
            {
                if (burstUntil > 0f && now - burstUntil < 0.1f)
                {
                    pauseUntil = now + Random.Range(0.3f, 0.75f) * Mathf.Lerp(1.4f, 0.8f, skill);
                    burstUntil = pauseUntil + Random.Range(0.35f, 0.9f);
                    return false;
                }
                burstUntil = now + Random.Range(0.35f, 0.9f);
            }
            return true;
        }

        void Look(Vector3 point, float degPerSec, float dt)
        {
            Vector3 d = point - s.EyePos;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            s.Yaw = Mathf.MoveTowardsAngle(s.Yaw, yaw, degPerSec * dt);
            s.Pitch = Mathf.MoveTowardsAngle(s.Pitch, pitch, degPerSec * dt);
        }

        void Scan(GameManager gm)
        {
            Soldier best = null;
            float bestScore = float.MaxValue;
            Flag mine = gm.FlagOf(s.team);
            Vector3 fwd = s.transform.forward;
            foreach (var e in gm.Soldiers)
            {
                if (!e.Alive || e.team == s.team) continue;
                Vector3 to = e.Pos - s.Pos;
                float d = to.magnitude;
                if (d > 70f) continue;
                bool aware = d < 8f || Vector3.Angle(fwd, to) < 70f || e == s.LastAttacker && Time.time - s.LastDamagedTime < 2f
                             || Time.time - e.LastFiredTime < 0.5f && d < 35f;
                if (!aware) continue;
                if (!Combat.CanSee(s, e, out var p)) continue;
                float score = d;
                if (mine.Carrier == e) score -= 15f;
                if (e == target) score -= 6f;
                if (score < bestScore) { bestScore = score; best = e; targetPoint = p; }
            }
            Vehicle bestV = null;
            float bestVD = 85f;
            foreach (var v in gm.Vehicles)
            {
                if (!v.Alive || v.Driver == null || v.Driver.team == s.team) continue;
                float d = Vector3.Distance(s.Pos, v.Center);
                if (d >= bestVD || !Combat.CanSee(s, v)) continue;
                bestVD = d;
                bestV = v;
            }
            // Prefer the vehicle unless a soldier is clearly closer (or we're driving the MG rover).
            if (bestV != null && (best == null || bestVD < bestScore + 10f))
            {
                if (targetVeh != bestV) seen = 0f;
                targetVeh = bestV;
                target = null;
                return;
            }
            targetVeh = null;
            if (best != target)
            {
                target = best;
                seen = 0f;
                aimHeight = skill > 0.8f && Random.value < 0.2f ? 1.6f : 1.1f;
            }
        }

        void ChooseGoal(GameManager gm)
        {
            var arena = gm.Arena;
            Flag mine = gm.FlagOf(s.team), theirs = gm.FlagOf(s.team.Other());
            Vector3 myBase = arena.Base(s.team);
            Vector3 g;

            if (s.Carrying != null) g = myBase;
            else if (mine.State == FlagState.Dropped && (role == BotRole.Defender || Vector3.Distance(s.Pos, mine.Pos) < 28f))
                g = mine.Pos;
            else if (mine.State == FlagState.Carried && mine.Carrier != null &&
                     (role == BotRole.Defender || IsClosestTeammate(gm, mine.Carrier.Pos) || theirs.State == FlagState.Carried))
                g = mine.Carrier.Pos;
            else if (role == BotRole.Attacker)
            {
                if (theirs.State == FlagState.Carried && theirs.Carrier != null)
                {
                    Vector3 c = theirs.Carrier.Pos;
                    Vector3 toBase = (myBase - c); toBase.y = 0f; toBase.Normalize();
                    g = arena.ClampToOpen(c + toBase * 4f + new Vector3(-toBase.z, 0f, toBase.x) * 3f);
                }
                else g = theirs.Pos;
            }
            else
            {
                patrolT -= 0.3f;
                if (patrolT <= 0f || Vector3.Distance(s.Pos, patrol) < 1.5f)
                {
                    patrol = arena.RandomOpenNear(myBase, Arena.T * 3.3f);
                    patrolT = Random.Range(3f, 6f);
                }
                g = patrol;
                if (target != null && Vector3.Distance(target.Pos, myBase) < 25f) g = target.Pos;
            }

            if (s.Carrying == null && s.Vehicle == null)
            {
                var p = gm.NearestPowerUp(s, 15f);
                if (p != null && (role == BotRole.Attacker || Vector3.Distance(p.Pos, myBase) < 22f)) g = p.Pos;
            }
            wantVehicle = null;
            if (boardHeli != null && BoardValid())
            {
                SetGoal(gm, s.Pos.y > Arena.RoofY - 0.7f ? boardHeli.transform.position : LadderFoot(boardLad));
                return;
            }
            if (s.Vehicle == null && (role == BotRole.Attacker || s.Carrying != null) && target == null &&
                Vector3.Distance(s.Pos, g) > 45f && TryClaimHeli(gm))
            {
                SetGoal(gm, LadderFoot(boardLad));
                return;
            }
            if (s.Vehicle == null && (role == BotRole.Attacker || s.Carrying != null) && target == null &&
                Vector3.Distance(s.Pos, g) > 45f)
            {
                float bestD = 24f;
                foreach (var v in gm.Vehicles)
                {
                    // Any free vehicle, either team's. A helicopter only if it's down at street level (rooftop ones are boarded by ladder).
                    if (!v.CanEnter(s) || (v.Flies && Mathf.Abs(v.transform.position.y - s.Pos.y) > 1.5f)) continue;
                    float d = Vector3.Distance(s.Pos, v.transform.position);
                    if (d < bestD) { bestD = d; wantVehicle = v; }
                }
                if (wantVehicle != null) g = wantVehicle.transform.position;
            }
            SetGoal(gm, g);
        }

        // ------------------------------------------------------------ rooftop helicopter

        // Bot boarding a parked helicopter: walk to its roof's ladder, climb, cross the roof, get in.
        Vehicle boardHeli;
        Arena.Ladder boardLad;
        float boardStart;
        static readonly Dictionary<Vehicle, BotBrain> heliClaims = new Dictionary<Vehicle, BotBrain>();

        bool BoardValid() => boardHeli != null && boardHeli.OnPad && boardHeli.CanEnter(s) && Time.time - boardStart < 40f;

        void StopBoarding()
        {
            if (boardHeli != null && heliClaims.TryGetValue(boardHeli, out var who) && who == this) heliClaims.Remove(boardHeli);
            boardHeli = null;
            s.BotClimb = false;
        }

        /// <summary>A parked helicopter worth climbing to: on its pad, free, its ladder close, not claimed by a teammate.</summary>
        bool TryClaimHeli(GameManager gm)
        {
            foreach (var v in gm.Vehicles)
            {
                if (!v.Flies || !v.OnPad || !v.CanEnter(s)) continue;
                if (heliClaims.TryGetValue(v, out var who) && who != this && who != null && who.boardHeli == v && who.s.Alive) continue;
                foreach (var pad in gm.Arena.HeliPads)
                {
                    if ((pad.pos - v.PadPos).sqrMagnitude > 1f) continue;
                    Vector3 foot = LadderFoot(pad.ladder);
                    if (Vector3.Distance(s.Pos, foot) > 32f) continue;
                    boardHeli = v;
                    boardLad = pad.ladder;
                    boardStart = Time.time;
                    heliClaims[v] = this;
                    return true;
                }
            }
            return false;
        }

        static Vector3 LadderFoot(Arena.Ladder l) => l.bottom - l.inward * 0.6f;

        bool OnRoof(GameManager gm) => s.Pos.y > Arena.RoofY - 0.7f && gm.Arena.IsBlockedAt(s.Pos) && !s.Climbing;

        /// <summary>Movement while boarding; null when the normal path should be used (walking to the ladder).</summary>
        Vector3? BoardMove(GameManager gm, ref SoldierInput inp)
        {
            var lad = boardLad;
            if (s.Climbing) return lad.inward;
            if (s.Pos.y > lad.top - 0.7f)
            {
                Vector3 to = boardHeli.transform.position - s.Pos; to.y = 0f;
                if (to.magnitude < Soldier.EnterRange + boardHeli.Radius * 0.6f - 0.6f) inp.use = true;
                return to.normalized;
            }
            Vector3 tf = LadderFoot(lad) - s.Pos; tf.y = 0f;
            if (tf.magnitude < 1.3f) { s.BotClimb = true; return lad.inward; }
            return null;
        }

        /// <summary>Stuck up on a roof (helicopter gone, or landed there): walk out through the ladder gap and drop down.</summary>
        Vector3 RoofEscape(GameManager gm)
        {
            float best = float.MaxValue;
            Arena.Ladder pick = default;
            foreach (var l in gm.Arena.Ladders)
            {
                if (l.hatch || Mathf.Abs(l.top - s.Pos.y) > 1.2f) continue;
                Vector3 d = l.bottom - s.Pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; pick = l; }
            }
            if (best == float.MaxValue) return Vector3.zero;
            Vector3 gap = pick.bottom + pick.inward * 0.9f;
            Vector3 to = gap - s.Pos; to.y = 0f;
            return to.magnitude < 0.5f ? -pick.inward : to.normalized;
        }

        // ------------------------------------------------------------ flying

        float flyStuckT, climbUntil;
        public string FlyDebug = "";
        public static bool DebugFly;   // smoke tests log what flying bots are doing

        void FlyUpdate(GameManager gm, float dt)
        {
            var v = s.Vehicle;
            var inp = SoldierInput.None;
            Vector3 pos = v.transform.position;
            Vector3 flat = goal - pos; flat.y = 0f;
            float dist = flat.magnitude;
            float since = Time.time - rideStart;

            // Down and near the goal (or badly hurt and down): get out.
            if (v.Landed && since > 3f && (dist < 12f || v.Hp < v.maxHp * 0.3f || since > 60f))
            {
                inp.use = true; s.SetInput(inp); return;
            }

            // Teams cruise at different heights so the two helicopters never meet head-on; if blocked anyway, climb.
            float cruise = s.team == Team.Red ? 20f : 26f;
            flyStuckT = (v.Velocity.magnitude < 1f && since > 6f) ? flyStuckT + dt : 0f;
            if (flyStuckT > 1.5f) { flyStuckT = 0f; climbUntil = Time.time + 2.5f; }
            if (Time.time < climbUntil) cruise += 5f;
            bool overGoal = dist < 3.5f;
            bool hurt = v.Hp < v.maxHp * 0.3f;
            float lift;
            if (overGoal || hurt) lift = -1f;                                  // land
            else lift = Mathf.Clamp((cruise - pos.y) / 3f, -1f, 1f);          // hold cruise height
            float ang = Vector3.SignedAngle(v.transform.forward, flat, Vector3.up);
            float steer = dist > 1.5f ? Mathf.Clamp(ang / 30f, -1f, 1f) : 0f;
            float throttle = 0f;
            if (pos.y > Mathf.Min(18f, cruise - 2f) || overGoal) throttle = Mathf.Lerp(1f, 0.15f, Mathf.Abs(ang) / 90f) * Mathf.Clamp(dist / 18f, 0.15f, 1f);
            if (overGoal) throttle = Mathf.Clamp(dist / 6f, 0f, 0.3f);
            if (hurt && !overGoal && pos.y < 8f) throttle *= 0.3f;
            inp.drive = new Vector2(steer, throttle);
            inp.lift = lift;
            if (DebugFly) FlyDebug = $"goal={goal} dist={dist:F1} ang={ang:F0} thr={throttle:F2} lift={lift:F2}";

            Vector3? aim = null;
            if (targetVeh != null) aim = targetVeh.Center;
            else if (target != null) aim = target.Pos + Vector3.up * 1.1f;
            float turn = Mathf.Lerp(60f, 170f, skill);
            if (aim.HasValue)
            {
                Vector3 a = HumanAim(aim.Value, Vector3.Distance(v.Center, aim.Value), dt);
                Look(a, turn, dt);
                if (seen > Mathf.Lerp(1.2f, 0.6f, skill) && Bursting() && v.GunAngleTo(a) < 6f) { inp.fire = true; inp.firePressed = true; }
            }
            else Look(s.EyePos + v.transform.forward * 20f + Vector3.down * 6f, turn * 0.5f, dt);
            s.SetInput(inp);
        }

        // ------------------------------------------------------------ driving

        void DriveUpdate(GameManager gm, float dt)
        {
            var v = s.Vehicle;
            var inp = SoldierInput.None;
            wantVehicle = null;

            Vector3 flat = goal - v.transform.position; flat.y = 0f;
            bool arrived = s.Carrying == null && flat.magnitude < 10f && Time.time - rideStart > 1.5f;
            // Wedged against something for a while: get out and walk.
            rideStuckT = v.Velocity.magnitude < 0.8f && Time.time - rideStart > 2f ? rideStuckT + dt : 0f;
            if (v.Hp < v.maxHp * 0.25f || arrived || rideStuckT > 3.5f) { rideStuckT = 0f; inp.use = true; s.SetInput(inp); return; }

            Vector3 wp = NextVehicleWaypoint(gm);
            Vector3 to = wp - v.transform.position; to.y = 0f;
            float ang = Vector3.SignedAngle(v.transform.forward, to, Vector3.up);
            float steer = Mathf.Clamp(ang / 35f, -1f, 1f);
            float throttle = v.type == VehicleType.Tank
                ? (Mathf.Abs(ang) > 45f ? 0.15f : 0.8f)
                : Mathf.Lerp(0.7f, 0.3f, Mathf.Abs(ang) / 90f);

            if (Time.time < reverseUntil) { throttle = -1f; steer = -steer; }
            else if (Mathf.Abs(v.ForwardSpeed) < 0.8f && throttle > 0.1f)
            {
                driveStuckT += dt;
                if (driveStuckT > 1.2f) { driveStuckT = 0f; reverseUntil = Time.time + 1.1f; Repath(gm); }
            }
            else driveStuckT = 0f;
            inp.drive = new Vector2(steer, throttle);

            Vector3? aim = null;
            Vector3 tvel = Vector3.zero;
            if (targetVeh != null) { aim = targetVeh.Center; tvel = targetVeh.Velocity; }
            else if (target != null) { aim = target.Pos + Vector3.up * 1.1f; tvel = target.Velocity; }
            float turn = Mathf.Lerp(60f, 170f, skill);
            if (aim.HasValue)
            {
                Vector3 a = aim.Value;
                if (v.type == VehicleType.Tank)
                    a += tvel * (Vector3.Distance(v.Center, a) / Arsenal.TankCannon.projSpeed) * skill * 0.6f;
                a = HumanAim(a, Vector3.Distance(v.Center, a), dt);
                Look(a, turn, dt);
                float reaction = Mathf.Lerp(1.2f, 0.6f, skill);
                float tol = v.type == VehicleType.Tank ? 3f : 6f;
                bool ok = v.type == VehicleType.Tank || Bursting();
                if (seen > reaction && ok && v.GunAngleTo(a) < tol) { inp.fire = true; inp.firePressed = true; }
            }
            else Look(s.EyePos + v.transform.forward * 20f, turn * 0.5f, dt);
            s.SetInput(inp);
        }

        Vector3 NextVehicleWaypoint(GameManager gm)
        {
            if (path.Count == 0) return goal;
            var arena = gm.Arena;
            for (int k = 0; k < 3 && idx < path.Count - 1; k++)
            {
                if (arena.HasClearPath(s.Pos, path[idx + 1], 1.4f)) idx++;
                else break;
            }
            if (idx >= path.Count) return goal;
            Vector3 to = path[idx] - s.Pos; to.y = 0f;
            if (to.magnitude < 3f && idx < path.Count - 1) idx++;
            return path[Mathf.Min(idx, path.Count - 1)];
        }

        bool IsClosestTeammate(GameManager gm, Vector3 point)
        {
            float mine = Vector3.Distance(s.Pos, point);
            foreach (var o in gm.Soldiers)
            {
                if (o == s || !o.Alive || o.team != s.team) continue;
                if (Vector3.Distance(o.Pos, point) < mine) return false;
            }
            return true;
        }

        void SetGoal(GameManager gm, Vector3 g)
        {
            bool changed = !hasGoal || (g - goal).sqrMagnitude > 2f;
            goal = g;
            hasGoal = true;
            if (changed) Repath(gm);
        }

        void Repath(GameManager gm)
        {
            path = gm.Arena.FindPath(s.Pos, goal, s.Vehicle != null ? s.Vehicle.Width : 0f);
            idx = 0;
            repathT = 1.2f;
        }

        Vector3 FollowPath(GameManager gm)
        {
            if (!hasGoal || path.Count == 0) return Vector3.zero;
            var arena = gm.Arena;
            for (int k = 0; k < 3 && idx < path.Count - 1; k++)
            {
                if (arena.HasClearPath(s.Pos, path[idx + 1], 0.55f)) idx++;
                else break;
            }
            if (idx >= path.Count) return Vector3.zero;
            Vector3 to = path[idx] - s.Pos; to.y = 0f;
            float d = to.magnitude;
            bool last = idx == path.Count - 1;
            if (d < (last ? 0.4f : 0.9f))
            {
                idx++;
                if (idx >= path.Count) return Vector3.zero;
                to = path[idx] - s.Pos; to.y = 0f;
                d = to.magnitude;
            }
            Vector3 dir = to / Mathf.Max(d, 0.001f);
            if (last && d < 1.5f) dir *= Mathf.Clamp01(d / 1.5f);
            return dir;
        }
    }
}

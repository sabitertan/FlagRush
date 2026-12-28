using UnityEngine;

namespace FlagRush
{
    public enum WeaponKind { Rifle = 0, Shotgun = 1, Marksman = 2, Sidearm = 3, Rocket = 4, RoverMG = 5, Cannon = 6, Ram = 7, Wreck = 8 }

    /// <summary>Static weapon tuning. Change numbers here to rebalance.</summary>
    public class WeaponDef
    {
        public WeaponKind kind;
        public string name;
        public float damage;          // per pellet (or explosion center damage)
        public int pellets = 1;
        public float interval;        // seconds between shots
        public bool auto;
        public float hipSpread;       // degrees (cone half-angle)
        public float aimSpread;
        public float bloomPerShot;    // extra spread per shot, recovers over time
        public float range;
        public float falloffStart;    // meters; damage lerps to 40% at range
        public float recoil;          // degrees of upward kick
        public float headMult = 1.8f;
        public int magSize;
        public int reserve;           // < 0 = infinite
        public float reloadTime;
        public float aimFov = 55f;
        public float moveMult = 1f;
        public float vehicleMult = 1f; // damage multiplier against vehicles
        public bool projectile;        // fires a Shell instead of hitscan
        public float projSpeed = 50f;
        public float splash;           // explosion radius (projectiles)
    }

    public static class Arsenal
    {
        public static readonly WeaponDef[] All =
        {
            new WeaponDef
            {
                kind = WeaponKind.Rifle, name = "VX-9 Carbine", damage = 21f, interval = 0.095f, auto = true,
                hipSpread = 2.0f, aimSpread = 0.45f, bloomPerShot = 0.28f, range = 140f, falloffStart = 45f,
                recoil = 0.85f, magSize = 30, reserve = 150, reloadTime = 1.7f, aimFov = 55f, vehicleMult = 0.5f
            },
            new WeaponDef
            {
                kind = WeaponKind.Shotgun, name = "Breaker 12", damage = 12f, pellets = 9, interval = 0.8f, auto = false,
                hipSpread = 5.5f, aimSpread = 4.2f, bloomPerShot = 0f, range = 45f, falloffStart = 9f,
                recoil = 4.5f, headMult = 1.4f, magSize = 6, reserve = 36, reloadTime = 2.1f, aimFov = 62f, vehicleMult = 0.4f
            },
            new WeaponDef
            {
                kind = WeaponKind.Marksman, name = "Longbow DMR", damage = 58f, interval = 0.42f, auto = false,
                hipSpread = 3.0f, aimSpread = 0.04f, bloomPerShot = 1.2f, range = 250f, falloffStart = 200f,
                recoil = 3.2f, headMult = 2.0f, magSize = 8, reserve = 40, reloadTime = 2.2f, aimFov = 32f, moveMult = 0.92f, vehicleMult = 0.5f
            },
            new WeaponDef
            {
                kind = WeaponKind.Sidearm, name = "P-7 Sidearm", damage = 27f, interval = 0.16f, auto = false,
                hipSpread = 1.4f, aimSpread = 0.5f, bloomPerShot = 0.5f, range = 90f, falloffStart = 25f,
                recoil = 1.6f, magSize = 12, reserve = -1, reloadTime = 1.2f, aimFov = 62f, moveMult = 1.05f, vehicleMult = 0.4f
            },
            new WeaponDef
            {
                kind = WeaponKind.Rocket, name = "Hammer RL", damage = 110f, interval = 0.6f, auto = false,
                hipSpread = 1.0f, aimSpread = 0.2f, range = 200f, falloffStart = 200f, recoil = 5f, headMult = 1f,
                magSize = 1, reserve = 5, reloadTime = 2.4f, aimFov = 60f, moveMult = 0.88f,
                vehicleMult = 2.6f, projectile = true, projSpeed = 48f, splash = 4f
            },
        };

        // Vehicle weapons and environmental damage sources (used for damage + kill feed names).
        public static readonly WeaponDef RoverMG = new WeaponDef
        {
            kind = WeaponKind.RoverMG, name = "Rover MG", damage = 13f, interval = 0.085f, auto = true,
            hipSpread = 1.3f, aimSpread = 1.3f, range = 120f, falloffStart = 40f, headMult = 1.5f, vehicleMult = 0.6f
        };
        public static readonly WeaponDef TankCannon = new WeaponDef
        {
            kind = WeaponKind.Cannon, name = "Tank Cannon", damage = 120f, interval = 2.4f, range = 300f,
            headMult = 1f, vehicleMult = 2.2f, projectile = true, projSpeed = 75f, splash = 5f
        };
        public static readonly WeaponDef Roadkill = new WeaponDef { kind = WeaponKind.Ram, name = "Roadkill", damage = 0f, headMult = 1f };
        public static readonly WeaponDef Wreck = new WeaponDef { kind = WeaponKind.Wreck, name = "Wreck", damage = 90f, headMult = 1f, splash = 6f, vehicleMult = 0.5f };
    }

    public class Weapon
    {
        public readonly WeaponDef def;
        public int mag, reserve;
        public float nextFire, reloadEnd, bloom;

        public Weapon(WeaponDef d) { def = d; Refill(); }

        public bool Reloading => reloadEnd > 0f;
        public bool InfiniteReserve => def.reserve < 0;
        public bool CanReload => !Reloading && mag < def.magSize && (InfiniteReserve || reserve > 0);
        public bool Full => mag == def.magSize && (InfiniteReserve || reserve == def.reserve);
        public bool Empty => mag == 0 && !InfiniteReserve && reserve == 0;
        public float ReloadProgress => Reloading ? 1f - Mathf.Clamp01((reloadEnd - Time.time) / def.reloadTime) : 0f;

        public void Refill()
        {
            mag = def.magSize;
            reserve = def.reserve < 0 ? 0 : def.reserve;
            reloadEnd = 0f;
            bloom = 0f;
        }

        public void FinishReload()
        {
            int need = def.magSize - mag;
            int take = InfiniteReserve ? need : Mathf.Min(need, reserve);
            mag += take;
            if (!InfiniteReserve) reserve -= take;
            reloadEnd = 0f;
        }
    }

    public static class Combat
    {
        static readonly RaycastHit[] buf = new RaycastHit[24];

        /// <summary>
        /// Hitscan that skips the shooter, the shooter's vehicle and dead bodies. Head colliders are triggers,
        /// so triggers are included. Returns the first solid thing: a soldier, a vehicle, or world geometry.
        /// </summary>
        public static bool Trace(Soldier self, Vector3 origin, Vector3 dir, float range,
            out RaycastHit hit, out Soldier victim, out bool head, out Vehicle vehicle)
        {
            Vehicle selfVeh = self != null ? self.Vehicle : null;
            int n = Physics.RaycastNonAlloc(origin, dir, buf, range, Ragdoll.ShotMask, QueryTriggerInteraction.Collide);
            for (int i = 1; i < n; i++)
            {
                var k = buf[i];
                int j = i - 1;
                while (j >= 0 && buf[j].distance > k.distance) { buf[j + 1] = buf[j]; j--; }
                buf[j + 1] = k;
            }
            for (int i = 0; i < n; i++)
            {
                var c = buf[i].collider;
                var s = c.GetComponentInParent<Soldier>();
                if (s != null)
                {
                    if (s == self || !s.Alive) continue;
                    hit = buf[i]; victim = s; head = c == s.HeadCollider; vehicle = null;
                    return true;
                }
                var v = c.GetComponentInParent<Vehicle>();
                if (v != null)
                {
                    if (v == selfVeh || !v.Alive) continue;
                    hit = buf[i]; victim = null; head = false; vehicle = v;
                    return true;
                }
                if (c.isTrigger) continue;
                hit = buf[i]; victim = null; head = false; vehicle = null;
                return true;
            }
            hit = default; victim = null; head = false; vehicle = null;
            return false;
        }

        public static bool Trace(Soldier self, Vector3 origin, Vector3 dir, float range,
            out RaycastHit hit, out Soldier victim, out bool head) =>
            Trace(self, origin, dir, range, out hit, out victim, out head, out _);

        /// <summary>Random direction inside a cone of half-angle deg around fwd.</summary>
        public static Vector3 Spread(Vector3 fwd, float deg)
        {
            if (deg <= 0.001f) return fwd;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(deg * Mathf.Deg2Rad);
            return (Quaternion.LookRotation(fwd) * new Vector3(r.x, r.y, 1f)).normalized;
        }

        /// <summary>Can 'from' see any part of 'target'? Returns the visible point (head or chest).</summary>
        public static bool CanSee(Soldier from, Soldier target, out Vector3 point)
        {
            Vector3 eye = from.EyePos;
            Vector3 chest = target.Pos + Vector3.up * 1.15f;
            Vector3 headP = target.Pos + Vector3.up * 1.62f;
            foreach (var p in new[] { chest, headP })
            {
                Vector3 d = p - eye;
                if (Trace(from, eye, d.normalized, d.magnitude + 0.5f, out _, out var v, out _) && v == target)
                {
                    point = p;
                    return true;
                }
            }
            point = chest;
            return false;
        }

        public static bool CanSee(Soldier from, Vehicle target)
        {
            Vector3 eye = from.EyePos, c = target.Center;
            Vector3 d = c - eye;
            return Trace(from, eye, d.normalized, d.magnitude + 1f, out _, out _, out _, out var v) && v == target;
        }

        /// <summary>Friendly fire is off: you can't hurt teammates or your own team's parked vehicles.</summary>
        public static bool IsHostile(Soldier attacker, Vehicle v)
        {
            if (attacker == null) return true;
            Team owner = v.Driver != null ? v.Driver.team : v.homeTeam;
            return owner != attacker.team;
        }

        static readonly RaycastHit[] los = new RaycastHit[16];

        static bool Blocked(Vector3 from, Vector3 to, Soldier target)
        {
            Vector3 d = to - from;
            int n = Physics.RaycastNonAlloc(from, d.normalized, los, d.magnitude, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = los[i].collider;
                if (c.GetComponentInParent<Soldier>() != null) continue;
                if (c.GetComponentInParent<Vehicle>() != null) continue;
                return true;
            }
            return false;
        }

        /// <summary>Splash damage with falloff; walls block it, people and vehicles don't.</summary>
        public static void Explode(Vector3 pos, WeaponDef def, Soldier attacker, Vehicle sourceVehicle = null)
        {
            var gm = GameManager.I;
            if (gm == null) return;
            float r = def.splash;
            Vector3 probe = pos + Vector3.up * 0.3f;
            foreach (var s in gm.Soldiers)
            {
                if (!s.Alive) continue;
                if (s.Vehicle != null && s.Vehicle.ProtectsDriver) continue;
                bool self = s == attacker;
                if (!self && attacker != null && s.team == attacker.team) continue;
                Vector3 chest = s.Pos + Vector3.up * 1.1f;
                float d = Vector3.Distance(chest, pos);
                if (d > r || Blocked(probe, chest, s)) continue;
                float dmg = def.damage * (1f - 0.75f * d / r) * (self ? 0.5f : 1f);
                s.TakeDamage(dmg, attacker, false, def);
            }
            foreach (var v in gm.Vehicles)
            {
                if (!v.Alive || v == sourceVehicle || !IsHostile(attacker, v)) continue;
                float d = Mathf.Max(0f, Vector3.Distance(v.Center, pos) - v.Radius);
                if (d > r) continue;
                v.TakeDamage(def.damage * def.vehicleMult * (1f - 0.6f * d / r), attacker, def);
            }
            FX.Explosion(pos, r);
            Sfx.Explosion(pos);
            gm.OnExplosion(pos, r);
            Ragdoll.Explosion(pos, r);
        }
    }
}

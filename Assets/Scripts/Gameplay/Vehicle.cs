using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    public enum VehicleType { Rover, Tank, Heli }

    /// <summary>
    /// Arcade vehicle on the flat arena. The driver's SoldierInput.drive (x steer, y throttle) drives it,
    /// the driver's look (Yaw/Pitch, or the camera ray for the human) aims the turret, fire uses the mounted weapon.
    /// Rover: fast, exposed driver, overheating MG, flag carriers allowed. Tank: slow, armored, splash cannon.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Vehicle : MonoBehaviour
    {
        public VehicleType type;
        public Team homeTeam;
        public string DisplayName => type == VehicleType.Rover ? "ROVER" : type == VehicleType.Tank ? "TANK" : "HELI";

        [Header("Handling")]
        public float maxSpeed, reverseSpeed, accel, brake, drag, turnRate, grip;
        public bool pivotTurn;
        [Header("Durability")]
        public float maxHp;
        public float respawnTime = 30f;

        public float Hp { get; private set; }
        public bool Alive { get; private set; } = true;
        public Soldier Driver { get; private set; }
        public bool ProtectsDriver => type != VehicleType.Rover;
        public bool AllowsFlagCarrier => true;   // anyone can take any vehicle, flag carriers included
        public bool Flies => type == VehicleType.Heli;
        /// <summary>Helicopter resting on something (its pad, a roof or the street).</summary>
        public bool Landed { get; private set; } = true;
        public Vector3 PadPos => padPos;
        /// <summary>Parked on its rooftop pad: reach it by the roof's ladder.</summary>
        public bool OnPad => Alive && (transform.position - padPos).sqrMagnitude < 2.5f && Landed;
        public const float MaxAltitude = 34f;
        public Vector3 Center => transform.position + Vector3.up * (type == VehicleType.Tank ? 1.2f : type == VehicleType.Heli ? 1.2f : 0.9f);
        public float Radius => halfL;
        public float Width => halfW * 2f;
        public float ForwardSpeed => Vector3.Dot(rb.linearVelocity, transform.forward);
        public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;
        public float Heat01 => heat;
        public bool Overheated => overheated;
        public float Reload01 => type == VehicleType.Tank ? 1f - Mathf.Clamp01((nextFire - Time.time) / Arsenal.TankCannon.interval) : 1f;
        public Vector3 AimPoint { get; private set; }
        public float CamDistance => type == VehicleType.Tank ? 10f : type == VehicleType.Heli ? 12f : 7.5f;
        public float CamHeight => type == VehicleType.Tank ? 3.6f : type == VehicleType.Heli ? 4.2f : 2.8f;
        public float RespawnLeft => Mathf.Max(0f, respawnT);
        public Soldier LastAttacker { get; private set; }

        Rigidbody rb;
        BoxCollider box;
        UnityEngine.AI.NavMeshObstacle navObstacle;
        Transform visual, turret, barrel, muzzle, rotor, tailRotor;
        float spool, rotorAngle, groundRoll, visRoll;
        Vector3 seatLocal, padPos;
        Quaternion padRot;
        float halfW, halfL;
        // Ground following: the body rides the floor height (stairs, terraces) and the hull pitches to the slope.
        float vy, visPitch, visDrop, groundPitch, groundDrop;
        const float MaxClimbStep = 0.45f;   // higher than this in one physics step = a wall, not a slope
        const float Gravity = 24f;
        SoldierInput input = SoldierInput.None;
        float nextFire, heat, respawnT, flashOff;
        bool overheated;
        GameObject flash;
        AudioSource engine;
        readonly Dictionary<Soldier, float> lastRam = new Dictionary<Soldier, float>();
        static readonly RaycastHit[] aimBuf = new RaycastHit[16];

        public Vector3 SeatPos => transform.TransformPoint(seatLocal);

        // ------------------------------------------------------------ build

        public static Vehicle Create(VehicleType type, Team team, Vector3 pos, Quaternion rot, Transform parent)
        {
            var go = new GameObject(team.Label() + " " + type);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var v = go.AddComponent<Vehicle>();
            v.type = type;
            v.homeTeam = team;
            v.padPos = pos;
            v.padRot = rot;
            v.Build();
            return v;
        }

        void Build()
        {
            rb = GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            box = gameObject.AddComponent<BoxCollider>();
            navObstacle = gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            navObstacle.carving = true;
            navObstacle.carveOnlyStationary = true;
            navObstacle.carvingTimeToStationary = 0.5f;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);

            var main = Mats.Surface(Surf.PaintedMetal, Color.Lerp(homeTeam.Main(), new Color(0.5f, 0.5f, 0.45f), 0.3f));
            var dark = Mats.Surface(Surf.PaintedMetal, Color.Lerp(homeTeam.Dark(), new Color(0.35f, 0.36f, 0.33f), 0.35f));
            var gear = Mats.Surface(Surf.Rubber, Color.white);
            var metal = Mats.Surface(Surf.Metal, new Color(1.6f, 1.6f, 1.65f));
            var lamp = Mats.Unlit(new Color(1f, 0.95f, 0.7f));

            if (type == VehicleType.Rover)
            {
                maxSpeed = 17f; reverseSpeed = 7f; accel = 13f; brake = 26f; drag = 5f; turnRate = 100f; grip = 12f; maxHp = 260f;
                halfW = 1.1f; halfL = 1.8f;
                rb.mass = 900f;
                box.center = new Vector3(0f, 0.85f, 0f);
                box.size = new Vector3(2.2f, 1.2f, 3.6f);
                seatLocal = new Vector3(0f, 0.45f, -0.3f);

                VBox(visual, "Chassis", new Vector3(0, 0.7f, 0), new Vector3(2.0f, 0.45f, 3.4f), main);
                VBox(visual, "Hood", new Vector3(0, 1.0f, 1.05f), new Vector3(1.8f, 0.25f, 1.1f), dark);
                VBox(visual, "Rear", new Vector3(0, 0.98f, -1.35f), new Vector3(1.9f, 0.25f, 0.6f), dark);
                VBox(visual, "Bumper", new Vector3(0, 0.55f, 1.75f), new Vector3(2.1f, 0.25f, 0.15f), gear);
                foreach (var wp in new[] { new Vector3(-1.08f, 0.45f, 1.15f), new Vector3(1.08f, 0.45f, 1.15f), new Vector3(-1.08f, 0.45f, -1.15f), new Vector3(1.08f, 0.45f, -1.15f) })
                {
                    var w = Mats.Prim(PrimitiveType.Cylinder, visual, "Wheel", wp, new Vector3(0.9f, 0.16f, 0.9f), gear);
                    w.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    VBox(visual, "Hub", wp + new Vector3(Mathf.Sign(wp.x) * 0.17f, 0, 0), new Vector3(0.04f, 0.3f, 0.3f), metal);
                }
                VBox(visual, "PostL", new Vector3(-0.75f, 1.4f, -0.75f), new Vector3(0.1f, 0.95f, 0.1f), metal);
                VBox(visual, "PostR", new Vector3(0.75f, 1.4f, -0.75f), new Vector3(0.1f, 0.95f, 0.1f), metal);
                VBox(visual, "Bar", new Vector3(0, 1.88f, -0.75f), new Vector3(1.6f, 0.1f, 0.1f), metal);
                VBox(visual, "Seat", new Vector3(0, 0.95f, -0.35f), new Vector3(0.7f, 0.2f, 0.7f), gear);
                VBox(visual, "LampL", new Vector3(-0.65f, 0.85f, 1.76f), new Vector3(0.3f, 0.15f, 0.05f), lamp);
                VBox(visual, "LampR", new Vector3(0.65f, 0.85f, 1.76f), new Vector3(0.3f, 0.15f, 0.05f), lamp);

                turret = new GameObject("GunMount").transform;
                turret.SetParent(visual, false);
                turret.localPosition = new Vector3(0, 2.0f, -0.75f);
                VBox(turret, "MountBase", Vector3.zero, new Vector3(0.25f, 0.15f, 0.25f), gear);
                barrel = new GameObject("GunPitch").transform;
                barrel.SetParent(turret, false);
                barrel.localPosition = new Vector3(0, 0.1f, 0);
                VBox(barrel, "Gun", new Vector3(0, 0, 0.45f), new Vector3(0.14f, 0.16f, 0.95f), gear);
                VBox(barrel, "Shield", new Vector3(0, 0.05f, 0.2f), new Vector3(0.5f, 0.3f, 0.04f), dark);
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(barrel, false);
                muzzle.localPosition = new Vector3(0, 0, 0.95f);
            }
            else if (type == VehicleType.Tank)
            {
                maxSpeed = 7.5f; reverseSpeed = 4f; accel = 5f; brake = 12f; drag = 4f; turnRate = 48f; grip = 30f; maxHp = 750f;
                pivotTurn = true;
                halfW = 1.6f; halfL = 2.45f;
                rb.mass = 4000f;
                box.center = new Vector3(0f, 1.0f, 0f);
                box.size = new Vector3(3.2f, 1.6f, 4.9f);
                seatLocal = new Vector3(0f, 0.6f, 0f);

                VBox(visual, "TrackL", new Vector3(-1.4f, 0.45f, 0), new Vector3(0.6f, 0.85f, 4.9f), gear);
                VBox(visual, "TrackR", new Vector3(1.4f, 0.45f, 0), new Vector3(0.6f, 0.85f, 4.9f), gear);
                VBox(visual, "Hull", new Vector3(0, 0.85f, 0), new Vector3(2.4f, 0.8f, 4.6f), dark);
                VBox(visual, "Deck", new Vector3(0, 1.35f, -0.1f), new Vector3(2.9f, 0.25f, 4.0f), main);
                VBox(visual, "Glacis", new Vector3(0, 1.05f, 2.3f), new Vector3(2.4f, 0.4f, 0.35f), main);
                for (int i = 0; i < 4; i++)
                {
                    float z = -1.7f + i * 1.13f;
                    VBox(visual, "WheelL", new Vector3(-1.72f, 0.4f, z), new Vector3(0.06f, 0.5f, 0.5f), metal);
                    VBox(visual, "WheelR", new Vector3(1.72f, 0.4f, z), new Vector3(0.06f, 0.5f, 0.5f), metal);
                }
                turret = new GameObject("Turret").transform;
                turret.SetParent(visual, false);
                turret.localPosition = new Vector3(0, 1.5f, -0.25f);
                VBox(turret, "TurretBody", new Vector3(0, 0.35f, 0), new Vector3(1.8f, 0.7f, 2.0f), main);
                VBox(turret, "TurretTop", new Vector3(0, 0.75f, -0.2f), new Vector3(1.3f, 0.15f, 1.2f), dark);
                VBox(turret, "Hatch", new Vector3(0.35f, 0.88f, -0.35f), new Vector3(0.5f, 0.1f, 0.5f), gear);
                barrel = new GameObject("BarrelPitch").transform;
                barrel.SetParent(turret, false);
                barrel.localPosition = new Vector3(0, 0.4f, 0.95f);
                VBox(barrel, "Mantlet", new Vector3(0, 0, 0.1f), new Vector3(0.6f, 0.45f, 0.3f), dark);
                VBox(barrel, "Barrel", new Vector3(0, 0, 1.35f), new Vector3(0.22f, 0.22f, 2.5f), gear);
                VBox(barrel, "Brake", new Vector3(0, 0, 2.6f), new Vector3(0.34f, 0.3f, 0.3f), gear);
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(barrel, false);
                muzzle.localPosition = new Vector3(0, 0, 2.8f);
            }
            else
            {
                // Helicopter: closed cockpit, chin gun, flies. Lives on a rooftop pad.
                maxSpeed = 20f; reverseSpeed = 8f; accel = 9f; brake = 12f; drag = 6f; turnRate = 75f; grip = 10f; maxHp = 420f;
                halfW = 1.0f; halfL = 2.4f;
                rb.mass = 1500f;
                box.center = new Vector3(0f, 0.92f, 0.2f);   // bottom flush with the skids
                box.size = new Vector3(1.9f, 1.8f, 4.8f);
                seatLocal = new Vector3(0f, 0.9f, 0.9f);
                var glass = Mats.Lit(new Color(0.08f, 0.12f, 0.15f), 0.95f);

                for (int s = -1; s <= 1; s += 2)
                {
                    VBox(visual, "Skid", new Vector3(s * 0.85f, 0.08f, 0.2f), new Vector3(0.12f, 0.12f, 3.6f), metal);
                    VBox(visual, "SkidTip", new Vector3(s * 0.85f, 0.16f, 2.05f), new Vector3(0.12f, 0.12f, 0.3f), metal);
                    for (int f = -1; f <= 1; f += 2)
                        VBox(visual, "Strut", new Vector3(s * 0.72f, 0.38f, 0.2f + f * 1.0f), new Vector3(0.08f, 0.6f, 0.08f), metal);
                }
                VBox(visual, "Cabin", new Vector3(0f, 1.15f, 0.4f), new Vector3(1.7f, 1.3f, 2.9f), main);
                VBox(visual, "Belly", new Vector3(0f, 0.58f, 0.4f), new Vector3(1.4f, 0.16f, 2.6f), dark);
                VBox(visual, "Nose", new Vector3(0f, 0.98f, 2.1f), new Vector3(1.4f, 0.95f, 0.6f), dark);
                VBox(visual, "Canopy", new Vector3(0f, 1.48f, 1.55f), new Vector3(1.52f, 0.72f, 1.25f), glass);
                VBox(visual, "DoorWindow", new Vector3(0f, 1.42f, 0.2f), new Vector3(1.74f, 0.5f, 0.9f), glass);
                VBox(visual, "EngineHousing", new Vector3(0f, 1.98f, -0.25f), new Vector3(1.1f, 0.5f, 1.9f), dark);
                VBox(visual, "Exhaust", new Vector3(0f, 2.0f, -1.3f), new Vector3(0.5f, 0.35f, 0.3f), gear);
                VBox(visual, "TailBoom", new Vector3(0f, 1.4f, -2.75f), new Vector3(0.36f, 0.36f, 3.4f), main);
                VBox(visual, "TailFin", new Vector3(0f, 1.95f, -4.35f), new Vector3(0.12f, 1.0f, 0.65f), main);
                VBox(visual, "Stabiliser", new Vector3(0f, 1.45f, -3.9f), new Vector3(1.6f, 0.07f, 0.4f), dark);
                VBox(visual, "NavL", new Vector3(-0.8f, 0.98f, 1.9f), new Vector3(0.06f, 0.1f, 0.1f), Mats.Unlit(new Color(1f, 0.15f, 0.1f)));
                VBox(visual, "NavR", new Vector3(0.8f, 0.98f, 1.9f), new Vector3(0.06f, 0.1f, 0.1f), Mats.Unlit(new Color(0.2f, 1f, 0.3f)));
                VBox(visual, "TeamStripe", new Vector3(0f, 1.0f, -2.2f), new Vector3(0.4f, 0.12f, 1.2f), Mats.Unlit(homeTeam.Main()));

                rotor = new GameObject("Rotor").transform;
                rotor.SetParent(visual, false);
                rotor.localPosition = new Vector3(0f, 2.38f, -0.2f);
                VBox(rotor, "Mast", new Vector3(0f, -0.1f, 0f), new Vector3(0.14f, 0.32f, 0.14f), metal);
                VBox(rotor, "Hub", new Vector3(0f, 0.06f, 0f), new Vector3(0.4f, 0.1f, 0.4f), gear);
                VBox(rotor, "BladeA", new Vector3(0f, 0.08f, 0f), new Vector3(7.2f, 0.04f, 0.28f), gear);
                VBox(rotor, "BladeB", new Vector3(0f, 0.08f, 0f), new Vector3(0.28f, 0.04f, 7.2f), gear);
                tailRotor = new GameObject("TailRotor").transform;
                tailRotor.SetParent(visual, false);
                tailRotor.localPosition = new Vector3(0.12f, 1.95f, -4.45f);
                VBox(tailRotor, "TailBladeA", Vector3.zero, new Vector3(0.04f, 1.25f, 0.14f), gear);
                VBox(tailRotor, "TailBladeB", Vector3.zero, new Vector3(0.04f, 0.14f, 1.25f), gear);

                turret = new GameObject("ChinGun").transform;
                turret.SetParent(visual, false);
                turret.localPosition = new Vector3(0f, 0.5f, 2.2f);
                VBox(turret, "GunBall", Vector3.zero, new Vector3(0.34f, 0.3f, 0.34f), dark);
                barrel = new GameObject("GunPitch").transform;
                barrel.SetParent(turret, false);
                barrel.localPosition = Vector3.zero;
                VBox(barrel, "Gun", new Vector3(0f, 0f, 0.42f), new Vector3(0.12f, 0.12f, 0.8f), gear);
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(barrel, false);
                muzzle.localPosition = new Vector3(0f, 0f, 0.85f);
            }

            flash = Mats.Box(muzzle, "Flash", Vector3.zero, Vector3.one * (type == VehicleType.Tank ? 0.7f : 0.25f), Mats.Unlit(new Color(1f, 0.8f, 0.4f, 0.95f)));
            flash.SetActive(false);

            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = Sfx.EngineClip(type == VehicleType.Tank);
            if (type == VehicleType.Heli) rb.mass = 1500f;
            engine.loop = true;
            engine.spatialBlend = 1f;
            engine.rolloffMode = AudioRolloffMode.Linear;
            engine.minDistance = 4f;
            engine.maxDistance = 60f;
            engine.volume = 0f;
            engine.dopplerLevel = 0f;
            engine.Play();

            Hp = maxHp;
            AimPoint = muzzle.position + transform.forward * 50f;
        }

        // ------------------------------------------------------------ occupancy

        public bool CanEnter(Soldier s) =>
            Alive && Driver == null && s.Alive && s.Vehicle == null && (s.Carrying == null || AllowsFlagCarrier);

        /// <summary>Max speed at which an enemy driver can be pulled out of an open vehicle.</summary>
        public const float HijackSpeed = 6f;

        /// <summary>
        /// A player can take a vehicle a bot is driving: a teammate hands it over, an enemy can be thrown out of a
        /// slow open vehicle (tanks are closed, so destroy those).
        /// </summary>
        public bool CanTakeOver(Soldier s) =>
            Alive && Driver != null && !Driver.isHuman && Driver != s && s.isHuman && s.Alive && s.Vehicle == null &&
            (s.Carrying == null || AllowsFlagCarrier) &&
            (Driver.team == s.team || (!ProtectsDriver && Velocity.magnitude < HijackSpeed));

        public void SetDriver(Soldier s)
        {
            Driver = s;
            input = SoldierInput.None;
        }

        public void SetDriverInput(SoldierInput i) => input = i;

        /// <summary>A free spot next to the vehicle to put an exiting driver.</summary>
        public Vector3 ExitPoint(Arena arena)
        {
            Vector3[] offsets =
            {
                -transform.right * (halfW + 1.1f), transform.right * (halfW + 1.1f),
                -transform.forward * (halfL + 1.2f), transform.forward * (halfL + 1.2f)
            };
            if (type == VehicleType.Heli)
            {
                // Beside it at its own height (pad on a roof, street), or straight down if it's in the air.
                foreach (var o in offsets)
                {
                    Vector3 p = transform.position + o + Vector3.up * 0.1f;
                    if (!Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.4f, 0.42f, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore)) return p;
                }
                return transform.position + Vector3.down * 0.6f;
            }
            foreach (var o in offsets)
            {
                Vector3 p = transform.position + o;
                if (arena == null) return new Vector3(p.x, 0.05f, p.z);
                if (arena.HasClearPath(transform.position, p)) return new Vector3(p.x, arena.FloorAt(p) + 0.05f, p.z);
            }
            return transform.position + Vector3.up * 2.5f;
        }

        // ------------------------------------------------------------ simulation

        void FixedUpdate()
        {
            if (!Alive) return;
            float dt = Time.fixedDeltaTime;
            var gm = GameManager.I;
            bool live = Driver != null && gm != null && gm.State == GState.Playing;
            float throttle = live ? Mathf.Clamp(input.drive.y, -1f, 1f) : 0f;
            float steer = live ? Mathf.Clamp(input.drive.x, -1f, 1f) : 0f;

            if (type == VehicleType.Heli) { Fly(dt, live, throttle, steer); return; }

            Vector3 fwd = transform.forward;
            Vector3 v = rb.linearVelocity; v.y = 0f;
            float vF = Vector3.Dot(v, fwd);
            Vector3 lat = v - fwd * vF;

            if (throttle > 0.05f)
                vF = vF < -0.5f ? Mathf.MoveTowards(vF, 0f, brake * dt) : Mathf.MoveTowards(vF, maxSpeed * throttle, accel * dt);
            else if (throttle < -0.05f)
                vF = vF > 0.5f ? Mathf.MoveTowards(vF, 0f, brake * dt) : Mathf.MoveTowards(vF, -reverseSpeed * -throttle, accel * dt);
            else
                vF = Mathf.MoveTowards(vF, 0f, drag * dt);
            lat = Vector3.MoveTowards(lat, Vector3.zero, grip * dt);

            float speedFactor = pivotTurn ? 1f : Mathf.Clamp01(Mathf.Abs(vF) / 5f);
            float dir = pivotTurn ? (vF < -0.3f ? -1f : 1f) : Mathf.Sign(vF);
            float yawRate = steer * turnRate * speedFactor * dir;
            rb.angularVelocity = new Vector3(0f, yawRate * Mathf.Deg2Rad, 0f);
            rb.linearVelocity = fwd * vF + lat + Vector3.up * GroundFollow(dt);

            if (live) RamCheck(Mathf.Abs(vF));
        }

        /// <summary>Vertical speed that keeps the hull on the floor: climbs stairs smoothly, falls off ledges,
        /// and ignores floor that is too high to be a slope (a terrace wall stays a wall).</summary>
        float GroundFollow(float dt)
        {
            var arena = GameManager.I != null ? GameManager.I.Arena : null;
            float y = rb.position.y;
            if (arena == null) { vy = 0f; return 0f; }
            Vector3 p = rb.position, f = transform.forward, r = transform.right;
            float hf = float.MinValue, hb = float.MinValue, best = float.MinValue;
            for (int i = 0; i < 6; i++)
            {
                float sz = i < 2 ? halfL : i < 4 ? -halfL : 0f;
                float sx = i < 4 ? ((i & 1) == 0 ? -halfW : halfW) : (i == 4 ? -halfW : halfW);
                float h = arena.FloorAt(p + f * sz + r * sx);
                if (h > y + MaxClimbStep) continue;
                best = Mathf.Max(best, h);
                if (sz > 0f) hf = Mathf.Max(hf, h); else if (sz < 0f) hb = Mathf.Max(hb, h);
            }
            if (best == float.MinValue) best = Mathf.Min(y, arena.FloorAt(p));
            if (hf == float.MinValue) hf = best;
            if (hb == float.MinValue) hb = best;
            groundPitch = -Mathf.Atan2(hf - hb, halfL * 2f) * Mathf.Rad2Deg;
            groundDrop = (hf + hb) * 0.5f - best;
            if (best >= y - 0.02f)
                vy = Mathf.Min((best - y) / dt, 14f);        // climb (or rest on the floor)
            else
                vy = Mathf.Max(vy - Gravity * dt, (best - y) / dt);  // fall, land on the floor
            return vy;
        }

        /// <summary>
        /// Helicopter flight: W/S fly forward/back, A/D yaw, lift (Space/Ctrl) climbs and descends. The rotor has to
        /// spool up first; with nobody at the controls it settles to whatever is below it.
        /// </summary>
        void Fly(float dt, bool live, float throttle, float steer)
        {
            bool manned = Driver != null;
            spool = Mathf.MoveTowards(spool, manned ? 1f : 0f, dt * (manned ? 0.6f : 0.35f));
            bool powered = spool > 0.6f;
            float lift = live && powered ? Mathf.Clamp(input.lift, -1f, 1f) : 0f;
            if (!powered) throttle = steer = 0f;

            Landed = Physics.Raycast(rb.position + Vector3.up * 0.3f, Vector3.down, 0.42f, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore);
            Vector3 fwd = transform.forward;
            Vector3 v = rb.linearVelocity;
            Vector3 h = new Vector3(v.x, 0f, v.z);
            Vector3 want = fwd * (throttle >= 0f ? throttle * maxSpeed : throttle * reverseSpeed);
            if (Landed && lift <= 0f) want = Vector3.zero;
            h = Vector3.MoveTowards(h, want, (Mathf.Abs(throttle) > 0.05f ? accel : drag) * dt);

            float wantVy = !powered ? -6f : lift * 7f;
            if (rb.position.y > MaxAltitude && wantVy > 0f) wantVy = 0f;
            vy = Mathf.MoveTowards(vy, wantVy, 14f * dt);
            if (Landed && vy < 0f) vy = 0f;
            // Stay over the town: the arena edge is a soft wall, and never below street level.
            var arena = GameManager.I != null ? GameManager.I.Arena : null;
            if (arena != null)
            {
                Vector3 pos = rb.position;
                float hx = arena.SizeX * 0.5f - 3f, hz = arena.SizeZ * 0.5f - 3f;
                if (pos.x > hx && h.x > 0f) h.x = -2f; else if (pos.x < -hx && h.x < 0f) h.x = 2f;
                if (pos.z > hz && h.z > 0f) h.z = -2f; else if (pos.z < -hz && h.z < 0f) h.z = 2f;
                if (pos.y < 0f) { rb.position = new Vector3(pos.x, 0.02f, pos.z); if (vy < 0f) vy = 0f; }
            }
            rb.linearVelocity = h + Vector3.up * vy;
            rb.angularVelocity = new Vector3(0f, steer * turnRate * Mathf.Deg2Rad, 0f);

            // Lean into the motion (visual only).
            groundPitch = Landed ? 0f : Vector3.Dot(h, fwd) / maxSpeed * 11f;
            groundRoll = Landed ? 0f : -steer * 9f;
            groundDrop = 0f;
        }

        void RamCheck(float speed)
        {
            var gm = GameManager.I;
            foreach (var s in gm.Soldiers)
            {
                if (!s.Alive || s.Vehicle != null || s == Driver) continue;
                Vector3 local = transform.InverseTransformPoint(s.Pos);
                if (Mathf.Abs(local.x) > halfW + 0.55f || Mathf.Abs(local.z) > halfL + 0.8f || local.y > 2.5f) continue;
                Vector3 away = s.Pos - transform.position; away.y = 0f; away.Normalize();
                if (s.team == Driver.team || speed < 5f)
                {
                    s.Push(away * 4f);
                    continue;
                }
                if (lastRam.TryGetValue(s, out float t) && Time.time - t < 0.6f) continue;
                lastRam[s] = Time.time;
                float dmg = speed * (type == VehicleType.Tank ? 10f : 6.5f);
                s.Push(Velocity * 0.7f + away * 5f + Vector3.up * 5f);
                s.TakeDamage(dmg, Driver, false, Arsenal.Roadkill);
                Sfx.Thud(s.Pos);
            }
        }

        void Update()
        {
            var gm = GameManager.I;
            float dt = Time.deltaTime;
            if (navObstacle != null)
            {
                // A parked vehicle carves its footprint out of the bots' NavMesh (not while flying, or once wrecked).
                navObstacle.enabled = Alive && !(Flies && !Landed);
                navObstacle.center = box.center;
                navObstacle.size = box.size + new Vector3(0.2f, 0f, 0.2f);
            }
            if (Alive && visual != null)
            {
                float k = 1f - Mathf.Exp(-12f * dt);
                visPitch = Mathf.Lerp(visPitch, groundPitch, k);
                visDrop = Mathf.Lerp(visDrop, groundDrop, k);
                visRoll = Mathf.Lerp(visRoll, groundRoll, k);
                visual.localRotation = Quaternion.Euler(visPitch, 0f, visRoll);
                if (rotor != null)
                {
                    rotorAngle += spool * 1300f * dt;
                    rotor.localRotation = Quaternion.Euler(0f, rotorAngle, 0f);
                    tailRotor.localRotation = Quaternion.Euler(rotorAngle * 1.7f, 0f, 0f);
                }
                visual.localPosition = new Vector3(0f, visDrop, 0f);
            }

            if (!Alive)
            {
                if (gm != null && gm.State == GState.Playing)
                {
                    respawnT -= dt;
                    if (respawnT <= 0f) Respawn();
                }
                return;
            }

            float spd = new Vector2(Velocity.x, Velocity.z).magnitude;
            if (type == VehicleType.Heli)
            {
                engine.volume = Sfx.Muted ? 0f : 0.4f * spool;
                engine.pitch = 0.45f + spool * 0.5f + spd / maxSpeed * 0.25f;
            }
            else
            {
                engine.volume = Sfx.Muted ? 0f : Driver != null ? 0.35f : 0f;
                engine.pitch = 0.6f + spd / maxSpeed * 0.9f;
            }

            heat = Mathf.MoveTowards(heat, 0f, dt * 0.45f);
            if (overheated && heat < 0.3f) overheated = false;
            if (flash.activeSelf && Time.time > flashOff) flash.SetActive(false);

            if (Driver == null) return;
            UpdateAim(gm, dt);

            bool live = gm != null && gm.State == GState.Playing;
            if (!live) return;
            if (type != VehicleType.Tank && input.fire && !overheated && Time.time >= nextFire) FireMG();
            if (type == VehicleType.Tank && (input.fire || input.firePressed) && Time.time >= nextFire) FireCannon();
        }

        void UpdateAim(GameManager gm, float dt)
        {
            // Human: aim where the screen center points. Bot: along its look direction.
            Vector3 target;
            if (Driver.isHuman && !gm.autopilot && gm.Cam != null)
            {
                var ray = new Ray(gm.Cam.transform.position, gm.Cam.transform.forward);
                target = ray.origin + ray.direction * 200f;
                int n = Physics.RaycastNonAlloc(ray, aimBuf, 200f, Ragdoll.ShotMask, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (aimBuf[i].distance < 2f || aimBuf[i].distance > best) continue;
                    if (aimBuf[i].collider.GetComponentInParent<Vehicle>() == this) continue;
                    if (aimBuf[i].collider.GetComponentInParent<Soldier>() == Driver) continue;
                    best = aimBuf[i].distance;
                    target = aimBuf[i].point;
                }
            }
            else target = Driver.EyePos + Driver.Forward * 80f;
            AimPoint = target;

            Vector3 local = transform.InverseTransformPoint(target) - turret.localPosition;
            float wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            if (type == VehicleType.Rover) wantYaw = Mathf.Clamp(wantYaw, -110f, 110f);
            if (type == VehicleType.Heli) wantYaw = Mathf.Clamp(wantYaw, -75f, 75f);
            float curYaw = turret.localEulerAngles.y;
            float yawSpeed = type == VehicleType.Tank ? 70f : 420f;
            turret.localRotation = Quaternion.Euler(0f, Mathf.MoveTowardsAngle(curYaw, wantYaw, yawSpeed * dt), 0f);

            Vector3 fromBarrel = target - barrel.position;
            Vector3 inTurret = turret.InverseTransformDirection(fromBarrel);
            float wantPitch = -Mathf.Atan2(inTurret.y, new Vector2(inTurret.x, inTurret.z).magnitude) * Mathf.Rad2Deg;
            wantPitch = type == VehicleType.Heli ? Mathf.Clamp(wantPitch, -12f, 75f) : Mathf.Clamp(wantPitch, -25f, type == VehicleType.Tank ? 8f : 15f);
            float curPitch = barrel.localEulerAngles.x;
            barrel.localRotation = Quaternion.Euler(Mathf.MoveTowardsAngle(curPitch, wantPitch, yawSpeed * dt), 0f, 0f);
        }

        /// <summary>Angle between where the gun points and a world point (bots use this to decide to fire).</summary>
        public float GunAngleTo(Vector3 point) => Vector3.Angle(muzzle.forward, point - muzzle.position);

        void FireMG()
        {
            var d = Arsenal.RoverMG;
            nextFire = Time.time + d.interval;
            heat += 0.04f;
            if (heat >= 1f) { heat = 1f; overheated = true; }
            Vector3 origin = muzzle.position;
            Vector3 dir = Combat.Spread(muzzle.forward, d.hipSpread + (Driver.isHuman ? 0f : Driver.extraSpread * 0.6f));
            Vector3 end = origin + dir * d.range;
            if (Combat.Trace(Driver, origin, dir, d.range, out var hit, out var victim, out bool head, out var veh))
            {
                end = hit.point;
                float fall = hit.distance <= d.falloffStart ? 1f : Mathf.Lerp(1f, 0.4f, (hit.distance - d.falloffStart) / (d.range - d.falloffStart));
                if (victim != null && victim.team != Driver.team)
                {
                    victim.TakeDamage(d.damage * fall * (head ? d.headMult : 1f) * Driver.damageMultiplier, Driver, head, d);
                    FX.Hit(hit.point, victim.team.Main());
                    if (Driver.isHuman) GameManager.I.OnPlayerHitConfirmed(head);
                }
                else if (veh != null && Combat.IsHostile(Driver, veh))
                {
                    veh.TakeDamage(d.damage * d.vehicleMult * fall, Driver, d);
                    FX.Impact(hit.point, hit.normal);
                    if (Driver.isHuman) GameManager.I.OnPlayerHitConfirmed(false);
                }
                else FX.Impact(hit.point, hit.normal);
            }
            FX.Tracer(origin, end, Driver.team.Light());
            Flash();
            Sfx.Gun(WeaponKind.RoverMG, origin, Driver.isHuman);
        }

        void FireCannon()
        {
            var d = Arsenal.TankCannon;
            nextFire = Time.time + d.interval;
            Shell.Spawn(muzzle.position, muzzle.forward, d, Driver, this);
            rb.linearVelocity -= transform.forward * 1.2f;
            Flash();
            Sfx.Gun(WeaponKind.Cannon, muzzle.position, Driver.isHuman);
            if (Driver.isHuman) GameManager.I.Shake(0.5f);
        }

        void Flash()
        {
            flash.SetActive(true);
            flash.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 90f));
            flashOff = Time.time + 0.05f;
        }

        // ------------------------------------------------------------ damage

        public void TakeDamage(float dmg, Soldier attacker, WeaponDef def)
        {
            if (!Alive || dmg <= 0f) return;
            Hp -= dmg;
            LastAttacker = attacker;
            var gm = GameManager.I;
            if (gm != null) gm.OnVehicleDamaged(this, attacker);
            if (Hp <= 0f) Wreck(attacker);
        }

        void Wreck(Soldier attacker)
        {
            Alive = false;
            Hp = 0f;
            var gm = GameManager.I;
            var drv = Driver;
            if (drv != null)
            {
                drv.ExitVehicle(true);
                drv.TakeDamage(ProtectsDriver ? 70f : 999f, attacker, false, Arsenal.Wreck);
            }
            Combat.Explode(Center, Arsenal.Wreck, attacker, this);
            FX.Burst(Center, homeTeam.Dark(), 26);
            visual.gameObject.SetActive(false);
            box.enabled = false;
            rb.isKinematic = true;
            engine.volume = 0f;
            respawnT = respawnTime;
            if (gm != null) gm.OnVehicleDestroyed(this, attacker);
        }

        void Respawn()
        {
            rb.isKinematic = false;
            transform.SetPositionAndRotation(padPos, padRot);
            rb.position = padPos;
            rb.rotation = padRot;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            vy = 0f; groundPitch = groundDrop = visPitch = visDrop = groundRoll = visRoll = 0f; spool = 0f; Landed = true;
            visual.localPosition = Vector3.zero; visual.localRotation = Quaternion.identity;
            Hp = maxHp;
            heat = 0f;
            overheated = false;
            Alive = true;
            visual.gameObject.SetActive(true);
            box.enabled = true;
            lastRam.Clear();
        }

        /// <summary>Vehicle part with object-space real-scale UVs (textures don't stretch with the part size).</summary>
        static GameObject VBox(Transform parent, string name, Vector3 pos, Vector3 size, Material mat) =>
            Mats.TexBox(parent, name, pos, size, mat, 1.2f, false, false);
    }
}

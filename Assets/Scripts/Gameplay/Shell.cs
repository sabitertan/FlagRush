using UnityEngine;

namespace FlagRush
{
    /// <summary>Visible projectile (rockets, tank shells). Ray-stepped each frame; explodes on contact.</summary>
    public class Shell : MonoBehaviour
    {
        WeaponDef def;
        Soldier owner;
        Vehicle ownerVeh;
        Vector3 vel;
        float life = 5f, gravity, puffT;
        static readonly RaycastHit[] buf = new RaycastHit[16];

        public static void Spawn(Vector3 pos, Vector3 dir, WeaponDef def, Soldier owner, Vehicle ownerVeh)
        {
            var gm = GameManager.I;
            var go = new GameObject(def.name + " Shell");
            go.transform.SetParent(gm != null ? gm.ArenaRoot : null, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(dir);
            bool cannon = def.kind == WeaponKind.Cannon;
            Mats.Box(go.transform, "Body", Vector3.zero, cannon ? new Vector3(0.22f, 0.22f, 0.6f) : new Vector3(0.14f, 0.14f, 0.5f),
                Mats.Lit(new Color(0.3f, 0.3f, 0.32f)));
            Mats.Box(go.transform, "Glow", new Vector3(0, 0, -0.32f), Vector3.one * (cannon ? 0.26f : 0.2f), Mats.Unlit(new Color(1f, 0.75f, 0.35f, 0.95f)));
            var s = go.AddComponent<Shell>();
            s.def = def;
            s.owner = owner;
            s.ownerVeh = ownerVeh;
            s.vel = dir.normalized * def.projSpeed;
            s.gravity = cannon ? 3f : 1.5f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector3 pos = transform.position;
            vel.y -= gravity * dt;
            Vector3 step = vel * dt;
            float len = step.magnitude;
            if (len > 0.0001f)
            {
                int n = Physics.RaycastNonAlloc(pos, step / len, buf, len, Ragdoll.ShotMask, QueryTriggerInteraction.Collide);
                float best = float.MaxValue;
                Vector3 hitPoint = Vector3.zero;
                for (int i = 0; i < n; i++)
                {
                    var c = buf[i].collider;
                    var s = c.GetComponentInParent<Soldier>();
                    if (s != null && (s == owner || !s.Alive)) continue;
                    var v = c.GetComponentInParent<Vehicle>();
                    if (v != null && (v == ownerVeh || !v.Alive)) continue;
                    if (c.isTrigger && s == null) continue;
                    if (buf[i].distance < best) { best = buf[i].distance; hitPoint = buf[i].point; }
                }
                if (best < float.MaxValue) { Detonate(hitPoint - step / len * 0.15f); return; }
            }
            pos += step;
            if (pos.y <= 0.05f) { Detonate(new Vector3(pos.x, 0.1f, pos.z)); return; }
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(vel);

            puffT -= dt;
            if (puffT <= 0f) { puffT = 0.025f; FX.Puff(pos - vel.normalized * 0.4f); }
            life -= dt;
            if (life <= 0f) Detonate(pos);
        }

        void Detonate(Vector3 at)
        {
            Combat.Explode(at, def, owner, null);
            Destroy(gameObject);
        }
    }
}

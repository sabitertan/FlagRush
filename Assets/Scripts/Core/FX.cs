using UnityEngine;

namespace FlagRush
{
    /// <summary>Fire-and-forget effects: tracers, impact debris, hit puffs, death bursts.</summary>
    public class FX : MonoBehaviour
    {
        Vector3 velocity;
        float life, maxLife, gravity, floorY = 0.03f;
        Vector3 startScale;
        LineRenderer line;

        static Transform Parent => GameManager.I != null ? GameManager.I.ArenaRoot : null;

        public static void Tracer(Vector3 from, Vector3 to, Color c)
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(Parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            lr.startWidth = 0.035f;
            lr.endWidth = 0.02f;
            c.a = 0.85f;
            lr.sharedMaterial = Mats.Unlit(Color.white);
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g, c.b, 0.2f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            var fx = go.AddComponent<FX>();
            fx.line = lr;
            fx.life = fx.maxLife = 0.07f;
        }

        static void Debris(Vector3 pos, Color c, float size, Vector3 vel, float life, float gravity)
        {
            var go = Mats.Box(Parent, "Debris", pos, Vector3.one * size, Mats.Lit(c));
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fx = go.AddComponent<FX>();
            fx.velocity = vel;
            fx.life = fx.maxLife = life;
            fx.gravity = gravity;
            var gm = GameManager.I;
            if (gm != null && gm.Arena != null) fx.floorY = gm.Arena.SurfaceBelow(pos) + 0.03f;
            fx.startScale = go.transform.localScale;
        }

        public static void Impact(Vector3 pos, Vector3 normal)
        {
            for (int i = 0; i < 4; i++)
                Debris(pos + normal * 0.05f, new Color(0.7f, 0.66f, 0.58f), Random.Range(0.04f, 0.08f),
                    (normal + Random.insideUnitSphere * 0.8f) * Random.Range(2f, 4f), Random.Range(0.25f, 0.45f), 12f);
        }

        public static void Hit(Vector3 pos, Color c)
        {
            for (int i = 0; i < 3; i++)
                Debris(pos, c, Random.Range(0.05f, 0.09f), Random.insideUnitSphere * 3f, 0.3f, 8f);
        }

        public static void Burst(Vector3 pos, Color c, int n)
        {
            for (int i = 0; i < n; i++)
                Debris(pos + Random.insideUnitSphere * 0.3f, c, Random.Range(0.08f, 0.18f),
                    Random.insideUnitSphere * 5f + Vector3.up * 2f, Random.Range(0.5f, 0.9f), 14f);
        }

        public static void Explosion(Vector3 pos, float radius)
        {
            var go = Mats.Prim(PrimitiveType.Sphere, Parent, "Blast", pos, Vector3.one * 0.5f, Mats.Unlit(new Color(1f, 0.6f, 0.2f, 0.75f)));
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fx = go.AddComponent<FX>();
            fx.life = fx.maxLife = 0.35f;
            fx.grow = radius * 1.6f;
            fx.startScale = go.transform.localScale;
            for (int i = 0; i < 10; i++)
                Debris(pos + Random.insideUnitSphere * 0.4f, i % 2 == 0 ? new Color(0.25f, 0.24f, 0.23f) : new Color(1f, 0.55f, 0.2f),
                    Random.Range(0.12f, 0.3f), Random.insideUnitSphere * 9f + Vector3.up * 5f, Random.Range(0.5f, 1.1f), 14f);
        }

        public static void Puff(Vector3 pos)
        {
            var go = Mats.Box(Parent, "Puff", pos, Vector3.one * 0.18f, Mats.Unlit(new Color(0.8f, 0.8f, 0.8f, 0.45f)));
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fx = go.AddComponent<FX>();
            fx.life = fx.maxLife = 0.45f;
            fx.grow = 0.7f;
            fx.startScale = go.transform.localScale;
            fx.velocity = Vector3.up * 0.6f;
        }

        float grow;

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }
            float k = life / maxLife;
            if (line != null)
            {
                line.widthMultiplier = k;
                return;
            }
            if (grow > 0f)
            {
                transform.position += velocity * dt;
                transform.localScale = startScale + Vector3.one * grow * (1f - k);
                return;
            }
            velocity.y -= gravity * dt;
            transform.position += velocity * dt;
            if (transform.position.y < floorY) { var p = transform.position; p.y = floorY; transform.position = p; velocity *= 0.5f; velocity.y = 0f; }
            transform.localScale = startScale * Mathf.Clamp01(k * 1.5f);
        }
    }
}

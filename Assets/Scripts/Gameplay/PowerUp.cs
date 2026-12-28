using UnityEngine;

namespace FlagRush
{
    public enum PowerType { Medkit, Armor, Ammo, Speed, Damage }

    public class PowerUp : MonoBehaviour
    {
        const float PickupRadius = 1.3f;

        public PowerType type;
        public int slot;
        public Vector3 Pos => transform.position;

        Transform spinner;
        float phase;

        public static Color ColorOf(PowerType t)
        {
            switch (t)
            {
                case PowerType.Medkit: return new Color(0.35f, 0.95f, 0.45f);
                case PowerType.Armor: return new Color(0.35f, 0.85f, 1f);
                case PowerType.Ammo: return new Color(0.95f, 0.8f, 0.25f);
                case PowerType.Speed: return new Color(1f, 1f, 0.55f);
                default: return new Color(1f, 0.4f, 0.85f);
            }
        }

        public static string LabelOf(PowerType t)
        {
            switch (t)
            {
                case PowerType.Medkit: return "HEALTH";
                case PowerType.Armor: return "ARMOR";
                case PowerType.Ammo: return "AMMO";
                case PowerType.Speed: return "SPEED";
                default: return "DAMAGE x1.5";
            }
        }

        public static PowerType RandomType()
        {
            float r = Random.value * 100f;
            if (r < 26f) return PowerType.Medkit;
            if (r < 48f) return PowerType.Armor;
            if (r < 70f) return PowerType.Ammo;
            if (r < 85f) return PowerType.Speed;
            return PowerType.Damage;
        }

        public static PowerUp Create(PowerType type, int slot, Vector3 pos, Transform parent)
        {
            var go = new GameObject("PowerUp " + type);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var p = go.AddComponent<PowerUp>();
            p.type = type;
            p.slot = slot;
            p.phase = Random.value * 10f;
            var c = ColorOf(type);
            Mats.Prim(PrimitiveType.Cylinder, go.transform, "Pad", new Vector3(0, 0.03f, 0), new Vector3(1.5f, 0.03f, 1.5f), Mats.Lit(new Color(0.3f, 0.3f, 0.33f)));
            var ring = c; ring.a = 0.35f;
            Mats.Prim(PrimitiveType.Cylinder, go.transform, "Glow", new Vector3(0, 0.07f, 0), new Vector3(1.3f, 0.02f, 1.3f), Mats.Unlit(ring));
            p.spinner = new GameObject("Spinner").transform;
            p.spinner.SetParent(go.transform, false);
            Mats.Box(p.spinner, "Core", Vector3.zero, Vector3.one * 0.5f, Mats.Lit(c, 0.6f));
            if (type == PowerType.Medkit)
            {
                Mats.Box(p.spinner, "CrossH", Vector3.zero, new Vector3(0.56f, 0.16f, 0.16f), Mats.Lit(Color.white));
                Mats.Box(p.spinner, "CrossV", Vector3.zero, new Vector3(0.16f, 0.56f, 0.16f), Mats.Lit(Color.white));
            }
            else Mats.Box(p.spinner, "Band", Vector3.zero, new Vector3(0.56f, 0.12f, 0.56f), Mats.Lit(c * 0.6f));
            return p;
        }

        void Update()
        {
            float t = Time.time + phase;
            spinner.localPosition = new Vector3(0f, 0.9f + Mathf.Sin(t * 2.5f) * 0.12f, 0f);
            spinner.localRotation = Quaternion.Euler(20f, t * 90f, 0f);

            var gm = GameManager.I;
            if (gm == null || gm.State != GState.Playing) return;
            foreach (var s in gm.Soldiers)
            {
                if (!s.Alive || s.Vehicle != null) continue;
                Vector3 d = s.Pos - Pos;
                if (new Vector2(d.x, d.z).sqrMagnitude > PickupRadius * PickupRadius) continue;
                if (!s.Wants(type)) continue;
                s.ApplyPower(type);
                gm.OnPowerTaken(this, s);
                Destroy(gameObject);
                return;
            }
        }
    }
}

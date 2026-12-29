using UnityEngine;

namespace FlagRush
{
    public enum FlagState { Home, Carried, Dropped }

    /// <summary>
    /// CTF rules: touch the enemy flag to grab it; bring it to your base while YOUR flag is home to score.
    /// A dropped flag returns instantly when a defender touches it, or by itself after a timeout.
    /// </summary>
    public class Flag : MonoBehaviour
    {
        public const float PickupRadius = 1.4f;
        public const float CaptureRadius = 3.3f;   // covers the whole base disc (5.4 m) plus a body
        public const float AutoReturnTime = 12f;

        public Team team;
        public Vector3 HomePos;
        public FlagState State { get; private set; } = FlagState.Home;
        public Soldier Carrier { get; private set; }
        public float DropTimeLeft { get; private set; }
        public Vector3 Pos => transform.position;

        Transform visual, cloth;

        public static Flag Create(Team team, Vector3 home, Transform parent)
        {
            var go = new GameObject(team.Label() + " Flag");
            go.transform.SetParent(parent, false);
            go.transform.position = home;
            var f = go.AddComponent<Flag>();
            f.team = team;
            f.HomePos = home;
            f.visual = new GameObject("Visual").transform;
            f.visual.SetParent(go.transform, false);
            Mats.Prim(PrimitiveType.Cylinder, f.visual, "Pole", new Vector3(0, 1.2f, 0), new Vector3(0.08f, 1.2f, 0.08f), Mats.Lit(new Color(0.85f, 0.85f, 0.85f), 0.5f));
            Mats.Box(f.visual, "Cap", new Vector3(0, 2.44f, 0), new Vector3(0.16f, 0.1f, 0.16f), Mats.Lit(new Color(0.95f, 0.8f, 0.3f), 0.6f));
            f.cloth = Mats.Box(f.visual, "Cloth", new Vector3(0.48f, 2.0f, 0), new Vector3(0.9f, 0.6f, 0.04f), Mats.Lit(team.Main())).transform;
            Mats.Box(f.visual, "Emblem", new Vector3(0.48f, 2.0f, 0), new Vector3(0.3f, 0.3f, 0.06f), Mats.Lit(team.Dark()));
            return f;
        }

        void Update()
        {
            Animate();
            var gm = GameManager.I;
            if (gm == null || gm.State != GState.Playing) return;

            if (State == FlagState.Carried)
            {
                if (Carrier == null || !Carrier.Alive) { Drop(Carrier != null ? Carrier.Pos : Pos); return; }
                transform.position = Carrier.transform.TransformPoint(new Vector3(0.15f, 0.2f, -0.35f));
                transform.rotation = Carrier.transform.rotation;
                if (Flat(Carrier.Pos - gm.Arena.Base(Carrier.team)) < CaptureRadius && Mathf.Abs(Carrier.Pos.y - gm.Arena.Base(Carrier.team).y) < 3f &&
                    gm.FlagOf(Carrier.team).State == FlagState.Home)
                    gm.OnCapture(Carrier, this);
                return;
            }

            if (State == FlagState.Dropped)
            {
                DropTimeLeft -= Time.deltaTime;
                if (DropTimeLeft <= 0f)
                {
                    ReturnHome();
                    gm.OnFlagReturned(this, null);
                    return;
                }
            }

            foreach (var s in gm.Soldiers)
            {
                if (!s.Alive || s.Vehicle != null || Flat(s.Pos - Pos) > PickupRadius || Mathf.Abs(s.Pos.y - Pos.y) > 2f) continue;
                if (s.team != team)
                {
                    if (s.Carrying != null) continue;
                    State = FlagState.Carried;
                    Carrier = s;
                    s.Carrying = this;
                    gm.OnFlagTaken(this, s);
                    return;
                }
                if (State == FlagState.Dropped)
                {
                    ReturnHome();
                    s.returns++;
                    gm.OnFlagReturned(this, s);
                    return;
                }
            }
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        public void Drop(Vector3 at)
        {
            if (Carrier != null && Carrier.Carrying == this) Carrier.Carrying = null;
            Carrier = null;
            State = FlagState.Dropped;
            DropTimeLeft = AutoReturnTime;
            var gm = GameManager.I;
            transform.position = gm != null && gm.Arena != null ? gm.Arena.ClampToOpen(at) : new Vector3(at.x, 0f, at.z);
            transform.rotation = Quaternion.identity;
            if (gm != null) gm.OnFlagDropped(this);
        }

        public void ReturnHome()
        {
            if (Carrier != null && Carrier.Carrying == this) Carrier.Carrying = null;
            Carrier = null;
            State = FlagState.Home;
            transform.position = HomePos;
            transform.rotation = Quaternion.identity;
        }

        void Animate()
        {
            float t = Time.time;
            bool carried = State == FlagState.Carried;
            visual.localScale = Vector3.one * (carried ? 0.6f : 1f);
            visual.localPosition = new Vector3(0f, carried ? 0f : 0.05f + Mathf.Sin(t * 2f) * 0.05f, 0f);
            if (!carried) visual.localRotation = Quaternion.Euler(0f, t * 25f, 0f);
            else visual.localRotation = Quaternion.identity;
            cloth.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 5f) * 12f, 0f);
            bool blink = State == FlagState.Dropped && DropTimeLeft < 3f && Mathf.Repeat(t * 5f, 1f) < 0.4f;
            visual.gameObject.SetActive(!blink);
        }
    }
}

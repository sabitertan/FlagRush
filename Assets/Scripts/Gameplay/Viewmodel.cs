using UnityEngine;
using UnityEngine.Rendering;

namespace FlagRush
{
    /// <summary>
    /// First-person weapon models, drawn by a dedicated overlay camera on layer 8 so guns never clip into walls
    /// and keep a constant FOV while the main camera zooms for ADS.
    /// </summary>
    public class Viewmodel : MonoBehaviour
    {
        public const int Layer = 8;

        Soldier owner;
        Camera vmCam;
        Transform sway, root;
        GameObject[] models;
        Transform[] muzzles;
        GameObject flash;
        Light flashLight;
        float flashOff, kick, bobT, aimT, switchAnim;
        int shown = -1;
        Vector2 swayV;

        static readonly Vector3 HipPos = new Vector3(0.21f, -0.21f, 0.5f);
        Vector3 AdsPos => shown >= 0 ? new Vector3(-sights[shown].x, -sights[shown].y, 0.26f) : new Vector3(0f, -0.12f, 0.26f);

        public Vector3 MuzzleWorld => shown >= 0 ? muzzles[shown].position : transform.position;

        public static Viewmodel Attach(Camera main, Soldier owner)
        {
            var existing = main.GetComponentInChildren<Viewmodel>(true);
            if (existing != null) Destroy(existing.gameObject);

            var go = new GameObject("Viewmodel");
            go.transform.SetParent(main.transform, false);
            var vm = go.AddComponent<Viewmodel>();
            vm.owner = owner;
            vm.Build(main);
            owner.Viewmodel = vm;
            return vm;
        }

        void Build(Camera main)
        {
            main.cullingMask &= ~(1 << Layer);
            vmCam = gameObject.AddComponent<Camera>();
            vmCam.clearFlags = CameraClearFlags.Depth;
            vmCam.cullingMask = 1 << Layer;
            vmCam.depth = main.depth + 1;
            vmCam.fieldOfView = 58f;
            vmCam.nearClipPlane = 0.01f;
            vmCam.farClipPlane = 5f;

            sway = new GameObject("Sway").transform;
            sway.SetParent(transform, false);
            root = new GameObject("Root").transform;
            root.SetParent(sway, false);
            sway.localScale = Vector3.one * 0.85f;

            models = new GameObject[Arsenal.All.Length];
            muzzles = new Transform[Arsenal.All.Length];
            sights = new Vector2[Arsenal.All.Length];
            for (int i = 0; i < models.Length; i++) models[i] = BuildGun(Arsenal.All[i].kind, out muzzles[i], out sights[i]);

            flash = new GameObject("Flash");
            flash.transform.SetParent(root, false);
            var fm = Mats.Unlit(new Color(1f, 0.8f, 0.4f, 0.9f));
            for (int i = 0; i < 3; i++)
                Mats.Box(flash.transform, "Blade", new Vector3(0, 0, 0.04f), new Vector3(0.16f, 0.012f, 0.1f), fm).transform.localRotation = Quaternion.Euler(0, 0, i * 60f);
            Mats.Box(flash.transform, "Core", new Vector3(0, 0, 0.02f), new Vector3(0.05f, 0.05f, 0.08f), Mats.Unlit(new Color(1f, 0.95f, 0.75f, 1f)));
            flash.SetActive(false);
            var lgo = new GameObject("FlashLight");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = new Vector3(0.1f, -0.1f, 0.8f);
            flashLight = lgo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.range = 7f;
            flashLight.intensity = 2.2f;
            flashLight.color = new Color(1f, 0.8f, 0.45f);
            flashLight.enabled = false;

            Mats.SetLayer(gameObject, Layer);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            Show(owner.CurrentIndex);
        }

        // Sight line per weapon (gun-local x/y of the sight centre) so ADS lines up exactly.
        Vector2[] sights;

        static Quaternion Rx(float a) => Quaternion.Euler(a, 0f, 0f);
        static readonly Quaternion AlongZ = Quaternion.Euler(90f, 0f, 0f);

        /// <summary>Cylinder limb/segment between two gun-local points.</summary>
        static GameObject Seg(Transform g, string name, Vector3 a, Vector3 b, float dia, Surf s, Color tint)
        {
            Vector3 d = b - a;
            return Mats.Cyl(g, name, (a + b) * 0.5f, dia, d.magnitude, s, tint, Quaternion.FromToRotation(Vector3.up, d));
        }

        /// <summary>Open tube along Z (octagon of thin plates), so you can look through optics when aiming.</summary>
        static void Ring(Transform g, string name, Vector3 c, float dia, float len, float thick, Surf s, Color tint)
        {
            float side = dia * Mathf.Tan(Mathf.PI / 8f) * 1.08f;
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f;
                Vector3 p = c + new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0f) * (dia * 0.5f + thick * 0.5f);
                Mats.Part(g, name, p, new Vector3(thick, side + thick * 0.8f, len), s, tint, Quaternion.Euler(0f, 0f, a));
            }
        }

        static Material Glass => Mats.Unlit(new Color(0.55f, 0.8f, 0.9f, 0.1f));

        GameObject BuildGun(WeaponKind kind, out Transform muzzle, out Vector2 sight)
        {
            var g = new GameObject(kind.ToString()).transform;
            g.SetParent(root, false);
            Color steel = new Color(0.95f, 0.95f, 1f), blackened = new Color(0.7f, 0.7f, 0.72f);
            Color poly = Color.white, tan = new Color(0.78f, 0.68f, 0.5f), wood = new Color(0.85f, 0.62f, 0.42f);
            Color team = owner.team.Main();
            float muzzleZ;
            Vector3 handR = new Vector3(0f, -0.075f, -0.045f), handL = new Vector3(0f, 0.015f, 0.3f);

            switch (kind)
            {
                case WeaponKind.Rifle:
                case WeaponKind.Marksman:
                {
                    bool dmr = kind == WeaponKind.Marksman;
                    float len = dmr ? 0.06f : 0f;
                    // Receivers.
                    Mats.Part(g, "Lower", new Vector3(0, -0.005f, 0.04f), new Vector3(0.05f, 0.06f, 0.24f), Surf.Metal, blackened);
                    Mats.Part(g, "Upper", new Vector3(0, 0.05f, 0.07f), new Vector3(0.056f, 0.055f, 0.3f), Surf.Metal, steel);
                    Mats.Part(g, "Port", new Vector3(0.002f, 0.048f, 0.1f), new Vector3(0.056f, 0.02f, 0.055f), Surf.Polymer, poly * 0.5f);
                    Mats.Part(g, "Rail", new Vector3(0, 0.084f, 0.1f), new Vector3(0.03f, 0.012f, 0.36f), Surf.Metal, blackened);
                    for (int i = 0; i < 13; i++)
                        Mats.Part(g, "Tooth", new Vector3(0, 0.092f, -0.06f + i * 0.026f), new Vector3(0.033f, 0.006f, 0.011f), Surf.Metal, blackened);
                    Mats.Part(g, "Charge", new Vector3(0, 0.07f, -0.075f), new Vector3(0.05f, 0.014f, 0.02f), Surf.Metal, blackened);
                    // Handguard with slots and a strip of team-colour tape.
                    var hgS = dmr ? Surf.PaintedMetal : Surf.Polymer;
                    var hgC = dmr ? tan : poly;
                    Mats.Part(g, "Handguard", new Vector3(0, 0.045f, 0.34f + len * 0.5f), new Vector3(0.06f, 0.06f, 0.26f + len), hgS, hgC);
                    for (int i = 0; i < 4; i++)
                        Mats.Part(g, "Slot", new Vector3(0, 0.045f, 0.26f + i * 0.055f), new Vector3(0.062f, 0.012f, 0.028f), Surf.Polymer, poly * 0.4f);
                    Mats.Part(g, "Tape", new Vector3(0, 0.045f, 0.45f + len), new Vector3(0.063f, 0.063f, 0.02f), Surf.Fabric, team);
                    // Barrel, gas block, muzzle device.
                    float bl = dmr ? 0.32f : 0.2f;
                    Mats.Cyl(g, "Barrel", new Vector3(0, 0.045f, 0.47f + len + bl * 0.5f), 0.017f, bl, Surf.Metal, steel, AlongZ);
                    Mats.Part(g, "GasBlock", new Vector3(0, 0.05f, 0.5f + len), new Vector3(0.026f, 0.03f, 0.022f), Surf.Metal, blackened);
                    float mz = 0.47f + len + bl;
                    Mats.Cyl(g, "Muzzle", new Vector3(0, 0.045f, mz + 0.03f), 0.028f, 0.06f, Surf.Metal, blackened, AlongZ);
                    for (int i = 0; i < 3; i++)
                        Mats.Part(g, "Port", new Vector3(0, 0.058f, mz + 0.012f + i * 0.016f), new Vector3(0.012f, 0.006f, 0.007f), Surf.Polymer, poly * 0.3f);
                    muzzleZ = mz + 0.07f;
                    // Magazine (curved, three segments) + well.
                    Mats.Part(g, "MagWell", new Vector3(0, -0.04f, 0.12f), new Vector3(0.054f, 0.04f, 0.085f), Surf.Metal, blackened);
                    var magS = dmr ? Surf.Metal : Surf.Polymer;
                    if (dmr)
                        Mats.Part(g, "Mag", new Vector3(0, -0.09f, 0.125f), new Vector3(0.03f, 0.08f, 0.075f), magS, blackened);
                    else
                    {
                        Mats.Part(g, "Mag1", new Vector3(0, -0.085f, 0.125f), new Vector3(0.03f, 0.06f, 0.075f), magS, poly, Rx(-8f));
                        Mats.Part(g, "Mag2", new Vector3(0, -0.138f, 0.136f), new Vector3(0.03f, 0.055f, 0.074f), magS, poly, Rx(-17f));
                        Mats.Part(g, "Mag3", new Vector3(0, -0.186f, 0.153f), new Vector3(0.032f, 0.05f, 0.078f), magS, poly, Rx(-26f));
                    }
                    // Grip, trigger, guard.
                    Mats.Part(g, "Grip", new Vector3(0, -0.075f, -0.035f), new Vector3(0.034f, 0.1f, 0.046f), Surf.Polymer, poly, Rx(20f));
                    Mats.Part(g, "Guard", new Vector3(0, -0.062f, 0.035f), new Vector3(0.012f, 0.007f, 0.065f), Surf.Metal, blackened);
                    Mats.Part(g, "Trigger", new Vector3(0, -0.045f, 0.03f), new Vector3(0.007f, 0.025f, 0.008f), Surf.Metal, steel, Rx(15f));
                    // Stock.
                    Mats.Cyl(g, "Tube", new Vector3(0, 0.035f, -0.17f), 0.03f, 0.18f, Surf.Metal, blackened, AlongZ);
                    Mats.Part(g, "Stock", new Vector3(0, 0.015f, -0.23f), new Vector3(0.044f, 0.075f, 0.13f), Surf.Polymer, poly);
                    Mats.Part(g, "Cheek", new Vector3(0, 0.058f, -0.22f), new Vector3(0.04f, 0.014f, 0.1f), Surf.Polymer, poly);
                    Mats.Part(g, "Butt", new Vector3(0, -0.005f, -0.3f), new Vector3(0.048f, 0.115f, 0.02f), Surf.Rubber, Color.white);
                    if (!dmr)
                    {
                        // Red-dot sight.
                        Mats.Part(g, "Mount", new Vector3(0, 0.104f, 0.04f), new Vector3(0.03f, 0.022f, 0.05f), Surf.Metal, blackened);
                        Ring(g, "Optic", new Vector3(0, 0.14f, 0.04f), 0.04f, 0.075f, 0.006f, Surf.Polymer, poly);
                        Mats.Box(g, "Lens", new Vector3(0, 0.14f, 0.076f), new Vector3(0.04f, 0.04f, 0.001f), Glass);
                        Mats.Box(g, "Dot", new Vector3(0, 0.14f, 0.077f), new Vector3(0.0022f, 0.0022f, 0.001f), Mats.Unlit(new Color(1f, 0.12f, 0.08f)));
                        Mats.Part(g, "FrontSight", new Vector3(0, 0.09f, 0.45f), new Vector3(0.008f, 0.03f, 0.01f), Surf.Metal, blackened);
                        sight = new Vector2(0f, 0.14f);
                    }
                    else
                    {
                        // Magnified scope with rings and turrets.
                        Ring(g, "ScopeTube", new Vector3(0, 0.135f, 0.05f), 0.03f, 0.26f, 0.004f, Surf.Metal, steel);
                        Ring(g, "Objective", new Vector3(0, 0.135f, 0.2f), 0.046f, 0.07f, 0.005f, Surf.Metal, steel);
                        Ring(g, "Ocular", new Vector3(0, 0.135f, -0.095f), 0.04f, 0.05f, 0.006f, Surf.Rubber, Color.white);
                        var ret = Mats.Unlit(new Color(0.02f, 0.02f, 0.02f, 1f));
                        Mats.Box(g, "ReticleH", new Vector3(0, 0.135f, 0.232f), new Vector3(0.046f, 0.0009f, 0.0005f), ret);
                        Mats.Box(g, "ReticleV", new Vector3(0, 0.135f, 0.232f), new Vector3(0.0009f, 0.046f, 0.0005f), ret);
                        Mats.Box(g, "ReticleDot", new Vector3(0, 0.135f, 0.231f), new Vector3(0.0016f, 0.0016f, 0.0005f), Mats.Unlit(new Color(1f, 0.2f, 0.1f)));
                        Mats.Cyl(g, "TurretT", new Vector3(0, 0.16f, 0.05f), 0.022f, 0.022f, Surf.Metal, steel);
                        Mats.Cyl(g, "TurretS", new Vector3(0.026f, 0.135f, 0.05f), 0.022f, 0.02f, Surf.Metal, steel, Quaternion.Euler(0, 0, 90f));
                        for (int i = -1; i <= 1; i += 2)
                            Mats.Part(g, "Ring", new Vector3(0, 0.11f, 0.05f + i * 0.07f), new Vector3(0.038f, 0.04f, 0.016f), Surf.Metal, blackened);
                        Mats.Box(g, "LensF", new Vector3(0, 0.135f, 0.236f), new Vector3(0.046f, 0.046f, 0.001f), Glass);
                        sight = new Vector2(0f, 0.135f);
                    }
                    break;
                }
                case WeaponKind.Shotgun:
                    Mats.Part(g, "Receiver", new Vector3(0, 0.035f, 0.03f), new Vector3(0.05f, 0.07f, 0.22f), Surf.Metal, steel);
                    Mats.Part(g, "Port", new Vector3(0.002f, 0.045f, 0.06f), new Vector3(0.05f, 0.025f, 0.07f), Surf.Polymer, poly * 0.5f);
                    Mats.Cyl(g, "Barrel", new Vector3(0, 0.058f, 0.39f), 0.026f, 0.5f, Surf.Metal, steel, AlongZ);
                    Mats.Cyl(g, "MagTube", new Vector3(0, 0.025f, 0.34f), 0.024f, 0.4f, Surf.Metal, blackened, AlongZ);
                    Mats.Part(g, "Pump", new Vector3(0, 0.03f, 0.3f), new Vector3(0.052f, 0.048f, 0.14f), Surf.Wood, wood);
                    for (int i = 0; i < 5; i++)
                        Mats.Part(g, "Rib", new Vector3(0, 0.03f, 0.25f + i * 0.025f), new Vector3(0.055f, 0.05f, 0.006f), Surf.Wood, wood * 0.7f);
                    Mats.Part(g, "Bead", new Vector3(0, 0.075f, 0.63f), new Vector3(0.006f, 0.008f, 0.006f), Surf.Metal, new Color(1f, 0.85f, 0.5f));
                    Mats.Part(g, "Rib", new Vector3(0, 0.073f, 0.38f), new Vector3(0.008f, 0.005f, 0.5f), Surf.Metal, blackened);
                    Mats.Part(g, "Guard", new Vector3(0, -0.02f, 0.03f), new Vector3(0.012f, 0.008f, 0.06f), Surf.Metal, blackened);
                    Mats.Part(g, "Grip", new Vector3(0, -0.04f, -0.08f), new Vector3(0.036f, 0.09f, 0.05f), Surf.Wood, wood, Rx(25f));
                    Mats.Part(g, "Stock", new Vector3(0, 0.0f, -0.23f), new Vector3(0.042f, 0.085f, 0.24f), Surf.Wood, wood, Rx(-6f));
                    Mats.Part(g, "Butt", new Vector3(0, -0.012f, -0.355f), new Vector3(0.046f, 0.1f, 0.02f), Surf.Rubber, Color.white, Rx(-6f));
                    Mats.Part(g, "Stripe", new Vector3(0, 0.02f, -0.2f), new Vector3(0.044f, 0.02f, 0.05f), Surf.Fabric, team, Rx(-6f));
                    muzzleZ = 0.65f;
                    handL = new Vector3(0f, 0.005f, 0.3f);
                    handR = new Vector3(0f, -0.045f, -0.085f);
                    sight = new Vector2(0f, 0.079f);
                    break;
                case WeaponKind.Rocket:
                {
                    var olive = new Color(0.5f, 0.55f, 0.4f);
                    Mats.Cyl(g, "Tube", new Vector3(0.02f, 0.06f, 0.12f), 0.105f, 0.85f, Surf.PaintedMetal, olive, AlongZ);
                    Mats.Cyl(g, "Front", new Vector3(0.02f, 0.06f, 0.55f), 0.125f, 0.06f, Surf.PaintedMetal, olive * 0.8f, AlongZ);
                    Mats.Cyl(g, "Back", new Vector3(0.02f, 0.06f, -0.31f), 0.13f, 0.08f, Surf.PaintedMetal, olive * 0.8f, AlongZ);
                    Mats.Cyl(g, "Band", new Vector3(0.02f, 0.06f, 0.3f), 0.11f, 0.02f, Surf.Fabric, team, AlongZ);
                    Mats.Prim(PrimitiveType.Sphere, g, "Warhead", new Vector3(0.02f, 0.06f, 0.6f), new Vector3(0.085f, 0.085f, 0.14f),
                        Mats.Surface(Surf.PaintedMetal, new Color(0.62f, 0.55f, 0.4f)));
                    Ring(g, "SightTube", new Vector3(-0.065f, 0.115f, 0.1f), 0.03f, 0.09f, 0.006f, Surf.Polymer, poly);
                    Mats.Part(g, "SightArm", new Vector3(-0.04f, 0.09f, 0.1f), new Vector3(0.03f, 0.012f, 0.04f), Surf.Polymer, poly);
                    Mats.Box(g, "SightPost", new Vector3(-0.065f, 0.105f, 0.14f), new Vector3(0.0015f, 0.012f, 0.001f), Mats.Unlit(new Color(1f, 0.5f, 0.1f)));
                    Mats.Part(g, "Grip", new Vector3(0.02f, -0.04f, -0.035f), new Vector3(0.034f, 0.1f, 0.046f), Surf.Polymer, poly, Rx(15f));
                    Mats.Part(g, "Housing", new Vector3(0.02f, 0.0f, 0.0f), new Vector3(0.04f, 0.04f, 0.12f), Surf.Polymer, poly);
                    Mats.Part(g, "FrontGrip", new Vector3(0.02f, -0.03f, 0.3f), new Vector3(0.03f, 0.08f, 0.035f), Surf.Polymer, poly);
                    muzzleZ = 0.62f;
                    handR = new Vector3(0.02f, -0.045f, -0.04f);
                    handL = new Vector3(0.02f, -0.03f, 0.3f);
                    sight = new Vector2(-0.065f, 0.115f);
                    break;
                }
                default:
                    Mats.Part(g, "Slide", new Vector3(0, 0.028f, 0.055f), new Vector3(0.03f, 0.033f, 0.18f), Surf.Metal, steel);
                    for (int i = 0; i < 6; i++)
                        Mats.Part(g, "Serration", new Vector3(0, 0.03f, -0.025f + i * 0.008f), new Vector3(0.031f, 0.028f, 0.003f), Surf.Polymer, poly * 0.4f);
                    Mats.Part(g, "Port", new Vector3(0.002f, 0.035f, 0.07f), new Vector3(0.03f, 0.012f, 0.035f), Surf.Polymer, poly * 0.4f);
                    Mats.Part(g, "Frame", new Vector3(0, 0.0f, 0.05f), new Vector3(0.028f, 0.024f, 0.16f), Surf.Polymer, poly);
                    Mats.Part(g, "Guard", new Vector3(0, -0.02f, 0.045f), new Vector3(0.01f, 0.006f, 0.045f), Surf.Polymer, poly);
                    Mats.Part(g, "Grip", new Vector3(0, -0.045f, -0.012f), new Vector3(0.03f, 0.095f, 0.046f), Surf.Polymer, poly, Rx(16f));
                    Mats.Part(g, "Tape", new Vector3(0, -0.05f, -0.016f), new Vector3(0.032f, 0.02f, 0.047f), Surf.Fabric, team, Rx(16f));
                    Mats.Cyl(g, "BarrelTip", new Vector3(0, 0.03f, 0.146f), 0.012f, 0.004f, Surf.Polymer, poly * 0.3f, AlongZ);
                    Mats.Part(g, "RearSight", new Vector3(0, 0.05f, -0.025f), new Vector3(0.026f, 0.008f, 0.008f), Surf.Metal, blackened);
                    Mats.Part(g, "FrontSight", new Vector3(0, 0.05f, 0.135f), new Vector3(0.005f, 0.008f, 0.006f), Surf.Metal, blackened);
                    muzzleZ = 0.16f;
                    handR = new Vector3(0f, -0.045f, -0.015f);
                    handL = new Vector3(-0.02f, -0.055f, 0.0f);
                    sight = new Vector2(0f, 0.054f);
                    break;
            }

            BuildArms(g, handR, handL, kind == WeaponKind.Sidearm);

            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(g, false);
            muzzle.localPosition = new Vector3(kind == WeaponKind.Rocket ? 0.02f : 0f, kind == WeaponKind.Rocket ? 0.06f : 0.04f, muzzleZ);
            g.gameObject.SetActive(false);
            return g.gameObject;
        }

        /// <summary>Gloved hands wrapped around the grip / handguard, sleeves running back out of view.</summary>
        void BuildArms(Transform g, Vector3 handR, Vector3 handL, bool pistol)
        {
            var glove = new Color(0.22f, 0.21f, 0.2f);
            var sleeve = Color.Lerp(owner.team.Dark(), new Color(0.35f, 0.36f, 0.3f), 0.45f);
            // Right hand on the pistol grip.
            Mats.Part(g, "PalmR", handR + new Vector3(0.022f, 0f, -0.005f), new Vector3(0.03f, 0.08f, 0.075f), Surf.Fabric, glove, Rx(18f));
            for (int i = 0; i < 4; i++)
                Mats.Part(g, "FingerR", handR + new Vector3(-0.004f, 0.022f - i * 0.02f, 0.03f), new Vector3(0.05f, 0.018f, 0.022f), Surf.Fabric, glove, Rx(18f));
            Mats.Part(g, "ThumbR", handR + new Vector3(-0.024f, 0.035f, 0.01f), new Vector3(0.018f, 0.018f, 0.05f), Surf.Fabric, glove);
            Vector3 wristR = handR + new Vector3(0.035f, -0.04f, -0.04f), elbowR = handR + new Vector3(0.16f, -0.2f, -0.36f);
            Seg(g, "CuffR", wristR, wristR + (elbowR - wristR).normalized * 0.05f, 0.07f, Surf.Fabric, glove * 0.8f);
            Seg(g, "ForearmR", wristR + (elbowR - wristR).normalized * 0.04f, elbowR, 0.085f, Surf.Fabric, sleeve);

            // Left hand under the handguard (or cupping the right hand on a pistol).
            Mats.Part(g, "PalmL", handL + new Vector3(-0.03f, -0.025f, 0f), new Vector3(0.03f, 0.06f, 0.085f), Surf.Fabric, glove, Quaternion.Euler(0, 0, -25f));
            for (int i = 0; i < 4; i++)
                Mats.Part(g, "FingerL", handL + new Vector3(0.028f, -0.012f, -0.03f + i * 0.021f), new Vector3(0.02f, 0.045f, 0.019f), Surf.Fabric, glove, Quaternion.Euler(0, 0, 18f));
            Mats.Part(g, "ThumbL", handL + new Vector3(-0.03f, 0.022f, 0.025f), new Vector3(0.016f, 0.016f, 0.05f), Surf.Fabric, glove);
            Vector3 wristL = handL + new Vector3(-0.045f, -0.05f, -0.04f);
            Vector3 elbowL = pistol ? handL + new Vector3(-0.2f, -0.2f, -0.3f) : handL + new Vector3(-0.17f, -0.2f, -0.26f);
            Seg(g, "CuffL", wristL, wristL + (elbowL - wristL).normalized * 0.05f, 0.07f, Surf.Fabric, glove * 0.8f);
            Seg(g, "ForearmL", wristL + (elbowL - wristL).normalized * 0.04f, elbowL, 0.085f, Surf.Fabric, sleeve);
        }

        void Show(int i)
        {
            if (i == shown) return;
            for (int k = 0; k < models.Length; k++) models[k].SetActive(k == i);
            shown = i;
            switchAnim = 1f;
        }

        public void Kick(float amount)
        {
            kick = Mathf.Min(kick + 0.35f + amount * 0.12f, 1.6f);
            flash.transform.localPosition = muzzles[shown].localPosition + new Vector3(0, 0, 0.06f);
            flash.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 90f));
            flash.SetActive(true);
            flashLight.enabled = true;
            flashOff = Time.time + 0.045f;
        }

        public void SetVisible(bool v) => root.gameObject.SetActive(v);

        void LateUpdate()
        {
            if (owner == null) return;
            float dt = Time.deltaTime;
            SetVisible(owner.Alive && owner.Vehicle == null);
            Show(owner.CurrentIndex);
            var w = owner.Current;

            if (Time.time > flashOff)
            {
                flash.SetActive(false);
                flashLight.enabled = false;
            }

            aimT = Mathf.MoveTowards(aimT, owner.Aiming ? 1f : 0f, dt * 7f);
            kick = Mathf.MoveTowards(kick, 0f, dt * 7f);
            switchAnim = Mathf.MoveTowards(switchAnim, 0f, dt * 3.5f);

            float speed = new Vector2(owner.Velocity.x, owner.Velocity.z).magnitude;
            if (owner.Grounded) bobT += dt * speed * (owner.Sprinting ? 1.6f : 1.3f);
            float bobAmt = Mathf.Lerp(1f, 0.15f, aimT) * Mathf.Clamp01(speed / 6f) * (owner.Grounded ? 1f : 0.2f);
            Vector3 bob = new Vector3(Mathf.Sin(bobT) * 0.012f, Mathf.Abs(Mathf.Cos(bobT)) * 0.012f, 0f) * bobAmt;

            // Mouse sway (lags behind look a little).
            var pi = owner.GetComponent<PlayerInput>();
            Vector2 look = pi != null ? pi.LookDelta : Vector2.zero;
            swayV = Vector2.Lerp(swayV, look * Mathf.Lerp(1f, 0.2f, aimT), dt * 10f);
            sway.localRotation = Quaternion.Euler(swayV.y * 1.2f, -swayV.x * 1.2f, 0f);

            Vector3 pos = Vector3.Lerp(HipPos, AdsPos, aimT) + bob;
            pos.z -= kick * 0.05f;
            pos.y -= switchAnim * 0.25f;

            float pitch = -kick * 6f, yaw = 0f, roll = 0f;
            if (owner.Sprinting && aimT < 0.01f) { pitch += 12f; yaw -= 25f; roll += 10f; pos += new Vector3(-0.04f, -0.04f, -0.04f); }
            if (w.Reloading)
            {
                float p = w.ReloadProgress;
                float dip = Mathf.Sin(p * Mathf.PI);
                pitch += dip * 28f;
                roll += dip * 20f;
                pos.y -= dip * 0.06f;
            }
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(pitch, yaw, roll);
        }
    }
}

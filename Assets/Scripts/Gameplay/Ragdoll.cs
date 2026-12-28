using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlagRush
{
    /// <summary>
    /// Physics ragdolls built with Unity's own PhysX (Rigidbody + CharacterJoint), no extra packages.
    /// When a soldier dies, each body segment's visuals are copied onto a rigidbody at its exact pose,
    /// the segments are jointed with anatomical limits, inherit the soldier's velocity and get the
    /// killing shot's impulse at the hit point. Explosions push nearby ragdolls. Bodies settle, then
    /// sink into the ground and are removed.
    /// </summary>
    public class Ragdoll : MonoBehaviour
    {
        public const int Layer = 9;            // ragdoll parts
        public const int ActorLayer = 10;      // soldiers' character controllers (ragdolls don't block them)
        public static int ShotMask => ~(1 << Layer);

        /// <summary>One body segment: its bone, the "Mesh" child holding its visuals and its physics shape.</summary>
        public struct Seg
        {
            public Transform bone, mesh;
            public Vector3 center, size;
            public int parent;
            public float mass, lowTwist, highTwist, swing;
        }

        const int MaxLive = 14;
        const float SettleTime = 9f, SinkTime = 2f;
        static readonly List<Ragdoll> live = new List<Ragdoll>();

        Rigidbody[] bodies;
        float age;
        bool sinking;

        public static void SetupLayers()
        {
            Physics.IgnoreLayerCollision(Layer, ActorLayer, true);
        }

        public static Ragdoll Spawn(IList<Seg> segs, Vector3 velocity, Vector3 impulse, Vector3 hitPoint, int hitSeg)
        {
            while (live.Count >= MaxLive)
            {
                var old = live[0];
                live.RemoveAt(0);
                if (old != null) Destroy(old.gameObject);
            }

            var root = new GameObject("Ragdoll");
            var rd = root.AddComponent<Ragdoll>();
            int n = segs.Count;
            rd.bodies = new Rigidbody[n];
            var cols = new Collider[n];
            for (int i = 0; i < n; i++)
            {
                var sg = segs[i];
                var go = new GameObject(sg.bone.name) { layer = Layer };
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(sg.bone.position, sg.bone.rotation);

                var vis = Instantiate(sg.mesh.gameObject, go.transform);
                vis.transform.localPosition = sg.mesh.localPosition;
                vis.transform.localRotation = sg.mesh.localRotation;
                vis.transform.localScale = Vector3.one;
                foreach (var c in vis.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in vis.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.gameObject.layer = Layer;
                }
                vis.SetActive(true);

                var bc = go.AddComponent<BoxCollider>();
                bc.center = sg.center;
                bc.size = sg.size;
                cols[i] = bc;

                var rb = go.AddComponent<Rigidbody>();
                rb.mass = sg.mass;
                rb.linearDamping = 0.05f;
                rb.angularDamping = 0.9f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = i <= 1 ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
                rb.solverIterations = 14;
                rb.solverVelocityIterations = 4;
                rb.maxAngularVelocity = 25f;
                rb.linearVelocity = velocity;
                rd.bodies[i] = rb;
            }

            for (int i = 0; i < n; i++)
            {
                var sg = segs[i];
                if (sg.parent < 0) continue;
                var j = rd.bodies[i].gameObject.AddComponent<CharacterJoint>();
                j.connectedBody = rd.bodies[sg.parent];
                j.anchor = Vector3.zero;
                j.axis = Vector3.right;
                j.swingAxis = Vector3.forward;
                j.lowTwistLimit = new SoftJointLimit { limit = sg.lowTwist };
                j.highTwistLimit = new SoftJointLimit { limit = sg.highTwist };
                j.swing1Limit = new SoftJointLimit { limit = sg.swing };
                j.swing2Limit = new SoftJointLimit { limit = sg.swing * 0.7f };
                j.twistLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = 0f };
                j.enableProjection = true;
                j.projectionDistance = 0.05f;
                j.projectionAngle = 20f;
                j.enableCollision = false;
            }
            for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
                Physics.IgnoreCollision(cols[a], cols[b], true);

            if (hitSeg >= 0 && hitSeg < n)
                rd.bodies[hitSeg].AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);
            // A little extra spread so bodies don't fall like planks.
            rd.bodies[0].AddTorque(Random.insideUnitSphere * 6f, ForceMode.Impulse);

            live.Add(rd);
            return rd;
        }

        /// <summary>Blast push for ragdolls near an explosion (called after its damage has been dealt).</summary>
        public static void Explosion(Vector3 pos, float radius, float strength = 9f)
        {
            foreach (var rd in live)
            {
                if (rd == null || rd.sinking) continue;
                foreach (var rb in rd.bodies)
                    if (rb != null) rb.AddExplosionForce(strength, pos, radius * 1.6f, 1.2f, ForceMode.VelocityChange);
            }
        }

        public static void ClearAll()
        {
            foreach (var rd in live) if (rd != null) Destroy(rd.gameObject);
            live.Clear();
        }

        void Update()
        {
            age += Time.deltaTime;
            if (!sinking && age > SettleTime)
            {
                sinking = true;
                foreach (var rb in bodies)
                {
                    if (rb == null) continue;
                    rb.isKinematic = true;
                    var c = rb.GetComponent<Collider>();
                    if (c != null) c.enabled = false;
                }
            }
            if (sinking)
            {
                foreach (var rb in bodies)
                    if (rb != null) rb.transform.position += Vector3.down * (0.5f * Time.deltaTime);
                if (age > SettleTime + SinkTime) Destroy(gameObject);
            }
        }

        void OnDestroy() => live.Remove(this);
    }
}

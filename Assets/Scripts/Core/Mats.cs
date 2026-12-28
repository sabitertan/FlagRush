using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// Runtime material + primitive helpers for the flat-shaded low-poly look.
    /// Base materials live in Resources (created by Flag Rush > Create Main Scene) so their
    /// shaders are guaranteed to be included in player builds.
    /// </summary>
    public static class Mats
    {
        static Material litBase, unlitBase;
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        static Material LitBase
        {
            get
            {
                if (litBase != null) return litBase;
                litBase = Resources.Load<Material>("FR_Lit");
                if (litBase == null)
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    litBase = tmp.GetComponent<Renderer>().sharedMaterial;
                    Object.Destroy(tmp);
                }
                return litBase;
            }
        }

        static Material UnlitBase
        {
            get
            {
                if (unlitBase != null) return unlitBase;
                unlitBase = Resources.Load<Material>("FR_Unlit");
                if (unlitBase == null) unlitBase = new Material(Shader.Find("Sprites/Default"));
                return unlitBase;
            }
        }

        public static Material Lit(Color c, float gloss = 0.05f)
        {
            string key = "L" + c + gloss;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(LitBase) { color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            cache[key] = m;
            return m;
        }

        public static Material Unlit(Color c)
        {
            string key = "U" + c;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(UnlitBase) { color = c };
            cache[key] = m;
            return m;
        }

        public static Material Textured(Texture tex)
        {
            var m = new Material(LitBase) { color = Color.white, mainTexture = tex };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
            return m;
        }

        public static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 localPos,
            Vector3 scale, Material mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        public static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider = false) =>
            Prim(PrimitiveType.Cube, parent, name, localPos, size, mat, collider);

        // ------------------------------------------------------------ textured PBR surfaces

        static Material pbrBase;

        static Material PbrBase
        {
            get
            {
                if (pbrBase != null) return pbrBase;
                pbrBase = Resources.Load<Material>("FR_PBR");
                if (pbrBase == null) pbrBase = new Material(LitBase);
                return pbrBase;
            }
        }

        /// <summary>Real-world size of one texture tile for a surface (for UV scaling).</summary>
        public static float Meters(Surf s) => TexGen.Get(s).meters;

        /// <summary>Material using a procedural texture set (albedo, normal, metal/AO/smoothness), tinted.</summary>
        public static Material Surface(Surf s, Color tint, float smoothness = 1f, Vector2? tiling = null)
        {
            Vector2 tile = tiling ?? Vector2.one;
            string key = "S" + s + tint + smoothness + tile;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            var t = TexGen.Get(s);
            m = new Material(PbrBase) { color = tint, mainTexture = t.albedo, name = "FR_" + s };
            m.mainTextureScale = tile;
            m.SetTexture("_BumpMap", t.normal);
            m.SetFloat("_BumpScale", 1f);
            m.SetTexture("_MetallicGlossMap", t.mask);
            m.SetFloat("_GlossMapScale", smoothness);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", t.mask);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_METALLICGLOSSMAP");
            cache[key] = m;
            return m;
        }

        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        /// <summary>
        /// A box whose UVs are in metres / <paramref name="meters"/>, so textures keep real scale on any size.
        /// With worldUV the UVs also include the position, so neighbouring boxes do not repeat identically.
        /// </summary>
        public static GameObject TexBox(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat,
            float meters, bool collider = false, bool worldUV = true, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMesh(size, meters, worldUV ? localPos : Vector3.zero, !worldUV);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>TexBox sized from a surface's texture scale (object-space UVs: good for small/moving parts).</summary>
        public static GameObject Part(Transform parent, string name, Vector3 localPos, Vector3 size, Surf s, Color tint,
            Quaternion? rot = null, float smooth = 1f) =>
            TexBox(parent, name, localPos, size, Surface(s, tint, smooth), Meters(s), false, false, rot);

        static readonly Vector3[] FaceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        static Mesh BoxMesh(Vector3 size, float meters, Vector3 off, bool cacheIt)
        {
            string key = size.ToString("F3") + meters.ToString("F3");
            if (cacheIt && meshCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var verts = new List<Vector3>(24); var norms = new List<Vector3>(24); var uvs = new List<Vector2>(24);
            var tris = new List<int>(36);
            foreach (var n in FaceN)
            {
                Vector3 u = Mathf.Abs(n.x) > 0.5f ? Vector3.forward : Vector3.right;
                Vector3 v = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up;
                int b = verts.Count;
                for (int k = 0; k < 4; k++)
                {
                    float su = k == 0 || k == 1 ? -0.5f : 0.5f, sv = k == 0 || k == 3 ? -0.5f : 0.5f;
                    Vector3 c = Vector3.Scale(n * 0.5f + u * su + v * sv, size);
                    Vector3 w = c + off;
                    verts.Add(c); norms.Add(n);
                    uvs.Add(new Vector2(Vector3.Dot(w, u), Vector3.Dot(w, v)) / meters);
                }
                Vector3 cr = Vector3.Cross(verts[b + 1] - verts[b], verts[b + 2] - verts[b]);
                if (Vector3.Dot(cr, n) >= 0f) tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                else tris.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
            var mesh = new Mesh { name = "TexBox" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            if (cacheIt) meshCache[key] = mesh;
            return mesh;
        }

        /// <summary>Cylinder primitive (Y axis) with a textured surface scaled to its real dimensions.</summary>
        public static GameObject Cyl(Transform parent, string name, Vector3 localPos, float diameter, float length, Surf s,
            Color tint, Quaternion? rot = null, bool collider = false, float smooth = 1f)
        {
            float m = Meters(s);
            var go = Prim(PrimitiveType.Cylinder, parent, name, localPos, new Vector3(diameter, length * 0.5f, diameter),
                Surface(s, tint, smooth, new Vector2(Mathf.Max(0.05f, diameter * Mathf.PI / m), Mathf.Max(0.05f, length / m))), collider);
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            return go;
        }

        public static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }
    }
}

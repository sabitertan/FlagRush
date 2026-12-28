using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace FlagRush
{
    /// <summary>Surface types with procedurally generated PBR texture sets.</summary>
    public enum Surf { Plaster, Cobble, Wood, Metal, Polymer, PaintedMetal, Fabric, Terracotta, Stone, Dirt, Foliage, Skin, Rubber }

    public struct SurfTex
    {
        public Texture2D albedo, normal, mask;   // mask: R metallic, G occlusion, A smoothness
        public float meters;                     // real-world size one tile of the texture covers
    }

    /// <summary>
    /// Generates seamless (tileable) albedo + normal + metallic/occlusion/smoothness textures entirely
    /// in code. Noise is periodic so every texture wraps without seams. Heavy work runs on worker threads.
    /// </summary>
    public static class TexGen
    {

        /// <summary>Parallel on desktop; a plain loop in the browser (WebGL has no threads).</summary>
        static void ParFor(int from, int to, System.Action<int> body)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            for (int i = from; i < to; i++) body(i);
#else
            Parallel.For(from, to, body);
#endif
        }
        static readonly Dictionary<Surf, SurfTex> cache = new Dictionary<Surf, SurfTex>();

        struct Px { public float r, g, b, h, metal, smooth; }

        struct Spec
        {
            public int size; public float meters, bump, ao;
            public Func<float, float, Px> fn;
        }

        public static SurfTex Get(Surf s)
        {
            if (cache.TryGetValue(s, out var t) && t.albedo != null) return t;
            t = Build(SpecFor(s), s.ToString());
            cache[s] = t;
            return t;
        }

        /// <summary>Generate all surfaces up front (worker-thread parallel), so the first arena build has no hitches.</summary>
        public static void Warm()
        {
            foreach (Surf s in Enum.GetValues(typeof(Surf))) Get(s);
        }

        // ------------------------------------------------------------------ build

        static SurfTex Build(Spec sp, string name)
        {
            int n = sp.size;
            var px = new Px[n * n];
            ParFor(0, n, y =>
            {
                float v = (y + 0.5f) / n;
                for (int x = 0; x < n; x++) px[y * n + x] = sp.fn((x + 0.5f) / n, v);
            });

            // Height -> normal (central differences, wrapping) and cavity occlusion (height vs blurred height).
            var h = new float[n * n];
            for (int i = 0; i < h.Length; i++) h[i] = px[i].h;
            var blur = BoxBlur(h, n, Math.Max(2, n / 48));
            var alb = new Color32[n * n];
            var nrm = new Color32[n * n];
            var msk = new Color32[n * n];
            float k = sp.bump * n / 1024f;
            ParFor(0, n, y =>
            {
                int yu = (y + 1) % n, yd = (y - 1 + n) % n;
                for (int x = 0; x < n; x++)
                {
                    int xr = (x + 1) % n, xl = (x - 1 + n) % n, i = y * n + x;
                    float dx = (h[y * n + xr] - h[y * n + xl]) * k;
                    float dy = (h[yu * n + x] - h[yd * n + x]) * k;
                    float il = 1f / (float)Math.Sqrt(dx * dx + dy * dy + 1f);
                    nrm[i] = new Color32(B(-dx * il * 0.5f + 0.5f), B(-dy * il * 0.5f + 0.5f), B(il * 0.5f + 0.5f), 255);
                    var p = px[i];
                    float occ = 1f - Clamp01((blur[i] - h[i]) * sp.ao);
                    occ = Math.Max(occ, 0.35f);
                    alb[i] = new Color32(B(p.r), B(p.g), B(p.b), 255);
                    msk[i] = new Color32(B(p.metal), B(occ), 0, B(p.smooth));
                }
            });

            return new SurfTex
            {
                albedo = Make(name + "_A", n, alb, false),
                normal = Make(name + "_N", n, nrm, true),
                mask = Make(name + "_M", n, msk, true),
                meters = sp.meters
            };
        }

        static Texture2D Make(string name, int n, Color32[] data, bool linear)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, linear)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            t.SetPixels32(data);
            t.Apply(true, true);
            return t;
        }

        static float[] BoxBlur(float[] src, int n, int r)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            float inv = 1f / (2 * r + 1);
            ParFor(0, n, y =>
            {
                float s = 0f;
                for (int i = -r; i <= r; i++) s += src[y * n + ((i + n) % n)];
                for (int x = 0; x < n; x++)
                {
                    tmp[y * n + x] = s * inv;
                    s += src[y * n + ((x + r + 1) % n)] - src[y * n + ((x - r + n) % n)];
                }
            });
            ParFor(0, n, x =>
            {
                float s = 0f;
                for (int i = -r; i <= r; i++) s += tmp[((i + n) % n) * n + x];
                for (int y = 0; y < n; y++)
                {
                    dst[y * n + x] = s * inv;
                    s += tmp[((y + r + 1) % n) * n + x] - tmp[((y - r + n) % n) * n + x];
                }
            });
            return dst;
        }

        // ------------------------------------------------------------------ noise (periodic, thread-safe)

        static byte B(float v) => (byte)(Clamp01(v) * 255f + 0.5f);
        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Smooth(float a, float b, float x) { float t = Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Frac(float v) => v - (float)Math.Floor(v);
        static int Mod(int a, int p) { int m = a % p; return m < 0 ? m + p : m; }

        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(s * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; h *= 0x27d4eb2d; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Value noise on a lattice that wraps every px (x) / py (y) cells.</summary>
        static float VN(float x, float y, int px, int py, int s)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = Mod(xi, px), x1 = Mod(xi + 1, px), y0 = Mod(yi, py), y1 = Mod(yi + 1, py);
            float a = Hash(x0, y0, s), b = Hash(x1, y0, s), c = Hash(x0, y1, s), d = Hash(x1, y1, s);
            return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
        }

        /// <summary>Fractal noise over u,v in [0,1), seamless; px/py = base frequency per axis.</summary>
        static float Fbm(float u, float v, int px, int py, int oct, int s)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                sum += amp * VN(u * px, v * py, px, py, s + i * 31);
                norm += amp; amp *= 0.5f; px *= 2; py *= 2;
            }
            return sum / norm;
        }

        static float Fbm(float u, float v, int p, int oct, int s) => Fbm(u, v, p, p, oct, s);

        /// <summary>Seamless Voronoi: nearest and second-nearest feature distances (in cell units) + cell id.</summary>
        static void Voronoi(float u, float v, int n, int s, out float f1, out float f2, out int id)
        {
            float x = u * n, y = v * n;
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            f1 = f2 = 9f; id = 0;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int cx = ix + i, cy = iy + j, wx = Mod(cx, n), wy = Mod(cy, n);
                float fx = cx + 0.12f + 0.76f * Hash(wx, wy, s) - x;
                float fy = cy + 0.12f + 0.76f * Hash(wx, wy, s + 7) - y;
                float d = (float)Math.Sqrt(fx * fx + fy * fy);
                if (d < f1) { f2 = f1; f1 = d; id = wx + wy * 1031; }
                else if (d < f2) f2 = d;
            }
        }

        /// <summary>Thin random scratches: distance to a random segment per grid cell (seamless).</summary>
        static float Scratches(float u, float v, int n, int s, float width)
        {
            float x = u * n, y = v * n;
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float best = 0f;
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int cx = ix + i, cy = iy + j, wx = Mod(cx, n), wy = Mod(cy, n);
                if (Hash(wx, wy, s + 3) > 0.55f) continue;
                float ox = cx + Hash(wx, wy, s), oy = cy + Hash(wx, wy, s + 1);
                float ang = Hash(wx, wy, s + 2) * 6.2832f, len = 0.6f + Hash(wx, wy, s + 4) * 1.4f;
                float dxs = (float)Math.Cos(ang) * len, dys = (float)Math.Sin(ang) * len;
                float px = x - ox, py = y - oy;
                float t = Clamp01((px * dxs + py * dys) / (dxs * dxs + dys * dys));
                float ex = px - dxs * t, ey = py - dys * t;
                float d = (float)Math.Sqrt(ex * ex + ey * ey);
                best = Math.Max(best, 1f - Smooth(0f, width, d));
            }
            return best;
        }

        static Px P(float r, float g, float b, float h, float metal, float smooth) =>
            new Px { r = r, g = g, b = b, h = h, metal = metal, smooth = smooth };

        // ------------------------------------------------------------------ surfaces

        static Spec SpecFor(Surf s)
        {
            switch (s)
            {
                case Surf.Plaster: return new Spec { size = 512, meters = 4f, bump = 5f, ao = 2.5f, fn = Plaster };
                case Surf.Cobble: return new Spec { size = 512, meters = 3f, bump = 9f, ao = 3f, fn = Cobble };
                case Surf.Wood: return new Spec { size = 256, meters = 1.2f, bump = 5f, ao = 3f, fn = Wood };
                case Surf.Metal: return new Spec { size = 256, meters = 0.5f, bump = 1.2f, ao = 1f, fn = Metal };
                case Surf.Polymer: return new Spec { size = 256, meters = 0.3f, bump = 2.5f, ao = 1f, fn = Polymer };
                case Surf.PaintedMetal: return new Spec { size = 256, meters = 2f, bump = 3f, ao = 1.5f, fn = PaintedMetal };
                case Surf.Fabric: return new Spec { size = 256, meters = 0.6f, bump = 3f, ao = 1.5f, fn = Fabric };
                case Surf.Terracotta: return new Spec { size = 256, meters = 2f, bump = 7f, ao = 3f, fn = Terracotta };
                case Surf.Stone: return new Spec { size = 256, meters = 1.5f, bump = 3f, ao = 2f, fn = Stone };
                case Surf.Dirt: return new Spec { size = 256, meters = 6f, bump = 4f, ao = 2f, fn = Dirt };
                case Surf.Foliage: return new Spec { size = 256, meters = 1.2f, bump = 6f, ao = 3f, fn = Foliage };
                case Surf.Skin: return new Spec { size = 128, meters = 0.3f, bump = 0.6f, ao = 0.5f, fn = Skin };
                default: return new Spec { size = 256, meters = 0.5f, bump = 3f, ao = 1.5f, fn = Rubber };
            }
        }

        // Warm off-white lime plaster with mottling, rain streaks and chipped patches showing brick.
        static Px Plaster(float u, float v)
        {
            float n1 = Fbm(u, v, 4, 5, 1), n2 = Fbm(u, v, 24, 3, 2);
            float tone = 0.8f + (n1 - 0.5f) * 0.2f + (n2 - 0.5f) * 0.08f;
            float streak = Fbm(u, v, 32, 3, 3, 4);
            tone -= Math.Max(0f, streak - 0.55f) * 0.45f;
            float r = tone, g = tone * 0.975f, b = tone * 0.93f;
            float h = 0.6f + (n2 - 0.5f) * 0.25f + (Fbm(u, v, 64, 2, 9) - 0.5f) * 0.12f;
            float smooth = 0.1f + n2 * 0.06f;

            float chipN = Fbm(u, v, 5, 5, 7);
            float chip = Smooth(0.71f, 0.73f, chipN);
            if (chip > 0f)
            {
                int row = (int)Math.Floor(v * 48f);
                float bx = u * 16f + ((row & 1) == 0 ? 0f : 0.5f);
                float fx = Frac(bx), fy = Frac(v * 48f);
                bool mortar = fx < 0.07f || fy < 0.14f;
                float br = 0.75f + 0.35f * Hash(Mod((int)Math.Floor(bx), 16), row, 5);
                float cr = mortar ? 0.6f : 0.56f * br, cg = mortar ? 0.56f : 0.4f * br, cb = mortar ? 0.5f : 0.32f * br;
                float bh = mortar ? 0.12f : 0.28f;
                r = Lerp(r, cr, chip); g = Lerp(g, cg, chip); b = Lerp(b, cb, chip);
                h = Lerp(h, bh, chip);
                // Broken plaster rim casts a little darker edge.
                float rim = Smooth(0.7f, 0.712f, chipN) * (1f - chip);
                r -= rim * 0.12f; g -= rim * 0.12f; b -= rim * 0.12f;
            }
            return P(r, g, b, h, 0f, smooth);
        }

        // Rounded worn stones with sandy grout.
        static Px Cobble(float u, float v)
        {
            Voronoi(u, v, 16, 11, out float f1, out float f2, out int id);
            float edge = f2 - f1;
            float stone = Smooth(0.02f, 0.13f, edge + (Fbm(u, v, 64, 2, 17) - 0.5f) * 0.06f);
            float rnd = Hash(id, 1, 12), rnd2 = Hash(id, 2, 13);
            float grit = Fbm(u, v, 48, 3, 14);
            float tone = (0.86f + 0.26f * rnd) * (0.9f + (grit - 0.5f) * 0.25f);
            float sr = Lerp(0.5f, 0.66f, rnd2) * tone, sg = Lerp(0.49f, 0.6f, rnd2) * tone, sb = Lerp(0.47f, 0.53f, rnd2) * tone;
            float gN = Fbm(u, v, 96, 2, 15);
            float gr = 0.3f + gN * 0.08f, gg = 0.27f + gN * 0.07f, gb = 0.22f + gN * 0.05f;
            float dome = 1f - Math.Min(1f, f1 * 0.9f);
            float h = stone * (0.55f + 0.25f * rnd + 0.25f * dome) + (grit - 0.5f) * 0.06f + gN * 0.05f * (1f - stone);
            // Occasional darker stains across many stones.
            float stain = Smooth(0.6f, 0.8f, Fbm(u, v, 3, 4, 16)) * 0.18f;
            return P(Lerp(gr, sr, stone) - stain, Lerp(gg, sg, stone) - stain, Lerp(gb, sb, stone) - stain * 0.8f,
                     h, 0f, Lerp(0.04f, 0.3f, stone) * (0.8f + 0.4f * grit));
        }

        // Horizontal boards with grain, seams and nails.
        static Px Wood(float u, float v)
        {
            const int rows = 6;
            int row = (int)Math.Floor(v * rows);
            float fy = Frac(v * rows);
            float seam = Hash(row, 0, 21);
            float lu = Frac(u - seam);
            float plankTone = 0.82f + 0.3f * Hash(row, lu < 0.5f ? 1 : 2, 22);
            float grain = Fbm(u, v, 4, 64, 4, 23);
            float rings = Frac(v * rows * 2.5f + grain * 3f + Hash(row, 3, 24) * 5f);
            rings = Smooth(0.2f, 0.5f, rings) * Smooth(1f, 0.7f, rings);
            float tone = plankTone * (0.85f + rings * 0.2f) * (0.92f + Fbm(u, v, 16, 3, 25) * 0.16f);
            float r = 0.56f * tone, g = 0.41f * tone, b = 0.26f * tone;
            float h = 0.6f + rings * 0.08f + grain * 0.1f;
            float gap = Math.Max(1f - Smooth(0f, 0.04f, fy), 1f - Smooth(0f, 0.04f, 1f - fy));
            float joint = 1f - Smooth(0f, 0.006f, Math.Min(lu, 1f - lu));
            float dark = Math.Max(gap, joint);
            r = Lerp(r, 0.1f, dark); g = Lerp(g, 0.07f, dark); b = Lerp(b, 0.05f, dark);
            h = Lerp(h, 0.1f, dark);
            float metal = 0f, smooth = 0.14f;
            // Nails near each board end.
            for (int k = 0; k < 2; k++)
            {
                float nu = k == 0 ? 0.025f : 0.975f;
                float dx = lu - nu, dy = (fy - 0.5f) / rows;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < 0.007f) { r = g = b = 0.25f; metal = 0.8f; smooth = 0.35f; h = 0.66f; }
            }
            return P(r, g, b, h, metal, smooth);
        }

        // Parkerized gunmetal with fine scratches.
        static Px Metal(float u, float v)
        {
            float n = Fbm(u, v, 32, 4, 31);
            float sc = Scratches(u, v, 18, 32, 0.035f);
            float tone = 0.16f + (n - 0.5f) * 0.05f + sc * 0.22f;
            return P(tone, tone * 1.01f, tone * 1.05f, n * 0.3f - sc * 0.15f, 0.85f, 0.42f + n * 0.12f + sc * 0.25f);
        }

        // Matte stippled black polymer.
        static Px Polymer(float u, float v)
        {
            float st = Fbm(u, v, 96, 2, 41);
            float n = Fbm(u, v, 8, 3, 42);
            float tone = 0.085f + (n - 0.5f) * 0.02f + st * 0.02f;
            return P(tone * 1.04f, tone, tone * 0.96f, st, 0f, 0.28f + n * 0.1f);
        }

        // Painted steel with chips (bare metal) and rust bleed.
        static Px PaintedMetal(float u, float v)
        {
            float n = Fbm(u, v, 6, 5, 51);
            float chipN = Fbm(u, v, 10, 5, 52);
            float chip = Smooth(0.68f, 0.7f, chipN);
            float rust = Smooth(0.6f, 0.68f, chipN) * (1f - chip) + Smooth(0.55f, 0.75f, Fbm(u, v, 24, 4, 2, 53)) * 0.35f;
            float tone = 0.86f + (n - 0.5f) * 0.12f;
            float r = tone, g = tone, b = tone * 0.97f;
            r = Lerp(r, 0.42f, rust * 0.7f); g = Lerp(g, 0.24f, rust * 0.7f); b = Lerp(b, 0.12f, rust * 0.7f);
            r = Lerp(r, 0.3f, chip); g = Lerp(g, 0.29f, chip); b = Lerp(b, 0.28f, chip);
            return P(r, g, b, 0.6f - chip * 0.25f + n * 0.05f, chip * 0.8f, Lerp(0.36f, 0.08f, rust) + chip * 0.15f);
        }

        // Twill-woven cloth with subtle mottling (tinted by the material color).
        static Px Fabric(float u, float v)
        {
            float tw = 0.5f + 0.5f * (float)Math.Sin((u * 120f + v * 120f) * 6.2832f);
            float weft = 0.5f + 0.5f * (float)Math.Sin(v * 240f * 6.2832f);
            float mott = Fbm(u, v, 4, 4, 61);
            float tone = 0.7f + tw * 0.12f + weft * 0.05f + (mott - 0.5f) * 0.3f;
            return P(tone, tone, tone, tw * 0.6f + weft * 0.2f, 0f, 0.06f);
        }

        // Rows of curved clay roof tiles.
        static Px Terracotta(float u, float v)
        {
            const int cols = 10, rows = 6;
            int c = (int)Math.Floor(u * cols);
            float x = Frac(u * cols), y = Frac(v * rows + ((c & 1) == 0 ? 0f : 0.15f));
            int r = (int)Math.Floor(v * rows + ((c & 1) == 0 ? 0f : 0.15f));
            float prof = (float)Math.Sqrt(Math.Max(0f, 1f - (2f * x - 1f) * (2f * x - 1f)));
            float lap = Smooth(0f, 0.12f, y);
            float rnd = Hash(c, Mod(r, rows), 71);
            float n = Fbm(u, v, 16, 3, 72);
            float lichen = Smooth(0.62f, 0.75f, Fbm(u, v, 12, 4, 73));
            float tone = (0.8f + 0.35f * rnd) * (0.9f + n * 0.2f) * (0.55f + 0.45f * prof);
            float cr = 0.74f * tone, cg = 0.37f * tone, cb = 0.2f * tone;
            cr = Lerp(cr, 0.5f, lichen * 0.5f); cg = Lerp(cg, 0.48f, lichen * 0.5f); cb = Lerp(cb, 0.36f, lichen * 0.5f);
            float shadow = 1f - lap;
            cr *= 1f - shadow * 0.6f; cg *= 1f - shadow * 0.6f; cb *= 1f - shadow * 0.6f;
            return P(cr, cg, cb, prof * 0.6f + y * 0.3f * lap, 0f, 0.18f);
        }

        // Pale limestone blocks with pores.
        static Px Stone(float u, float v)
        {
            float n = Fbm(u, v, 6, 5, 81);
            float pores = Smooth(0.72f, 0.8f, Fbm(u, v, 64, 2, 82));
            int row = (int)Math.Floor(v * 3f);
            float bx = Frac(u * 2f + (row & 1) * 0.5f), by = Frac(v * 3f);
            float joint = 1f - Smooth(0f, 0.03f, Math.Min(Math.Min(bx, 1f - bx) * 0.66f, Math.Min(by, 1f - by)));
            float tone = 0.86f + (n - 0.5f) * 0.14f - pores * 0.18f;
            float r = tone, g = tone * 0.97f, b = tone * 0.9f;
            r = Lerp(r, 0.55f, joint); g = Lerp(g, 0.52f, joint); b = Lerp(b, 0.46f, joint);
            return P(r, g, b, 0.6f - pores * 0.2f - joint * 0.4f + n * 0.1f, 0f, 0.16f);
        }

        // Packed sandy dirt with pebbles.
        static Px Dirt(float u, float v)
        {
            float n = Fbm(u, v, 4, 5, 91);
            Voronoi(u, v, 48, 92, out float f1, out float f2, out int id);
            float pebble = (1f - Smooth(0.18f, 0.3f, f1)) * (Hash(id, 0, 93) < 0.35f ? 1f : 0f);
            float tone = 0.82f + (n - 0.5f) * 0.3f;
            float r = 0.72f * tone, g = 0.62f * tone, b = 0.47f * tone;
            float pt = 0.6f + 0.4f * Hash(id, 1, 94);
            r = Lerp(r, 0.6f * pt, pebble); g = Lerp(g, 0.57f * pt, pebble); b = Lerp(b, 0.52f * pt, pebble);
            return P(r, g, b, n * 0.4f + pebble * 0.4f, 0f, 0.05f + pebble * 0.15f);
        }

        // Dense leaf clusters.
        static Px Foliage(float u, float v)
        {
            Voronoi(u, v, 22, 101, out float f1, out float f2, out int id);
            float leaf = Smooth(0.02f, 0.25f, f2 - f1);
            float rnd = Hash(id, 0, 102);
            float n = Fbm(u, v, 6, 4, 103);
            float tone = (0.6f + 0.6f * rnd) * (0.7f + n * 0.5f) * (0.4f + 0.6f * leaf);
            return P(0.16f * tone, 0.27f * tone, 0.1f * tone, leaf * (0.6f + 0.4f * rnd), 0f, 0.2f * leaf);
        }

        static Px Skin(float u, float v)
        {
            float n = Fbm(u, v, 8, 4, 111);
            float tone = 0.9f + (n - 0.5f) * 0.12f;
            return P(tone, tone * 0.98f, tone * 0.96f, n * 0.3f, 0f, 0.3f);
        }

        // Rubber with a block tread (for tyres / track pads).
        static Px Rubber(float u, float v)
        {
            float tread = Frac(v * 24f);
            float groove = Smooth(0.0f, 0.12f, tread) * Smooth(1f, 0.7f, tread);
            float n = Fbm(u, v, 32, 3, 121);
            float tone = 0.07f + n * 0.03f;
            return P(tone, tone, tone, groove * 0.8f, 0f, 0.18f);
        }
    }
}

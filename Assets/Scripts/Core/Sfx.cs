using System;
using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// Procedurally synthesized sounds (no audio files). 2D one-shots for the local player,
    /// a pool of 3D sources for everything happening in the world. Press M to mute.
    /// </summary>
    public static class Sfx
    {
        public static bool Muted;
        static AudioSource ui;
        static AudioSource[] pool;
        static int next;
        const int Rate = 44100;

        static AudioClip rifle, shotgun, dmr, pistol, hitTick, headDing, killDing, hurt, die, pickup, capture,
            dash, beep, go, reload, reloadDone, empty, swap, flagTaken, mg, cannon, rocket, boom, thud;
        static AudioClip engineRover, engineTank;

        public static void Init(GameObject host)
        {
            ui = host.AddComponent<AudioSource>();
            ui.playOnAwake = false;
            pool = new AudioSource[20];
            for (int i = 0; i < pool.Length; i++)
            {
                var g = new GameObject("Sfx3D_" + i);
                g.transform.SetParent(host.transform, false);
                var a = g.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 1f;
                a.rolloffMode = AudioRolloffMode.Linear;
                a.minDistance = 4f;
                a.maxDistance = 90f;
                a.dopplerLevel = 0f;
                pool[i] = a;
            }

            rifle = Tone("rifle", 0.11f, t => Mathf.Lerp(240f, 90f, t), 0.75f, 0.5f, true, 30f);
            shotgun = Tone("shotgun", 0.32f, t => Mathf.Lerp(160f, 50f, t), 0.85f, 0.7f, true, 12f);
            dmr = Tone("dmr", 0.22f, t => Mathf.Lerp(420f, 80f, t), 0.7f, 0.65f, true, 20f);
            pistol = Tone("pistol", 0.09f, t => Mathf.Lerp(500f, 160f, t), 0.6f, 0.45f, true, 35f);
            hitTick = Tone("hit", 0.05f, t => 1900f, 0f, 0.35f, false, 40f);
            headDing = Tone("head", 0.16f, t => 2600f, 0f, 0.35f, false, 15f);
            killDing = Tone("kill", 0.25f, t => t < 0.4f ? 1300f : 1950f, 0f, 0.4f, false, 10f);
            hurt = Tone("hurt", 0.12f, t => Mathf.Lerp(220f, 120f, t), 0.5f, 0.5f, true, 20f);
            die = Tone("die", 0.45f, t => Mathf.Lerp(260f, 45f, t), 0.5f, 0.5f, true, 6f);
            pickup = Tone("pickup", 0.18f, t => t < 0.5f ? 660f : 990f, 0f, 0.35f, true, 10f);
            capture = Tone("capture", 0.6f, t => t < 0.25f ? 523f : t < 0.5f ? 659f : t < 0.75f ? 784f : 1046f, 0f, 0.4f, true, 4f);
            flagTaken = Tone("flag", 0.35f, t => t < 0.5f ? 880f : 587f, 0f, 0.35f, true, 6f);
            dash = Tone("dash", 0.14f, t => Mathf.Lerp(200f, 700f, t), 0.75f, 0.25f, false, 14f);
            beep = Tone("beep", 0.12f, t => 440f, 0f, 0.3f, false, 12f);
            go = Tone("go", 0.3f, t => 880f, 0f, 0.35f, false, 6f);
            reload = Tone("reload", 0.08f, t => 900f, 0.5f, 0.25f, true, 50f);
            reloadDone = Tone("reloadDone", 0.07f, t => 1300f, 0.4f, 0.25f, true, 50f);
            empty = Tone("empty", 0.04f, t => 1500f, 0.3f, 0.2f, true, 80f);
            swap = Tone("swap", 0.06f, t => 700f, 0.6f, 0.15f, true, 50f);
            mg = Tone("mg", 0.08f, t => Mathf.Lerp(320f, 120f, t), 0.7f, 0.45f, true, 35f);
            cannon = Tone("cannon", 0.7f, t => Mathf.Lerp(110f, 35f, t), 0.85f, 0.9f, true, 4f);
            rocket = Tone("rocket", 0.45f, t => Mathf.Lerp(300f, 600f, t), 0.9f, 0.45f, false, 5f);
            boom = Tone("boom", 1.0f, t => Mathf.Lerp(90f, 25f, t), 0.9f, 1f, true, 3f);
            thud = Tone("thud", 0.15f, t => Mathf.Lerp(140f, 60f, t), 0.6f, 0.7f, true, 15f);
            engineRover = Loop("engineRover", 85f, 0.25f);
            engineTank = Loop("engineTank", 48f, 0.35f);
        }

        static AudioClip Tone(string name, float dur, Func<float, float> freq, float noise, float vol, bool square, float decay)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var data = new float[n];
            float phase = 0f;
            var rng = new System.Random(name.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                phase += freq(t) / Rate;
                float w = square ? (Mathf.Repeat(phase, 1f) < 0.5f ? 1f : -1f) : Mathf.Sin(phase * Mathf.PI * 2f);
                float nz = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (nz - lp) * 0.35f; // softer noise
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * decay * dur * 10f) * (1f - t);
                data[i] = (w * (1f - noise) + lp * noise * 1.6f) * env * vol;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Seamless 1 s engine loop (pitch-shifted by speed at runtime).</summary>
        static AudioClip Loop(string name, float freq, float vol)
        {
            int n = Rate;
            var data = new float[n];
            var rng = new System.Random(name.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float saw = Mathf.Repeat(t * freq, 1f) * 2f - 1f;
                float sub = Mathf.Sin(t * freq * 0.5f * Mathf.PI * 2f);
                lp += ((float)(rng.NextDouble() * 2.0 - 1.0) - lp) * 0.05f;
                data[i] = (saw * 0.5f + sub * 0.4f + lp * 0.6f) * vol;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip EngineClip(bool tank) => tank ? engineTank : engineRover;

        static void Play2D(AudioClip c, float vol = 1f)
        {
            if (Muted || ui == null || c == null) return;
            ui.PlayOneShot(c, vol);
        }

        static void PlayAt(AudioClip c, Vector3 pos, float vol = 1f)
        {
            if (Muted || pool == null || c == null) return;
            var a = pool[next];
            next = (next + 1) % pool.Length;
            a.transform.position = pos;
            a.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            a.PlayOneShot(c, vol);
        }

        public static void Gun(WeaponKind k, Vector3 pos, bool local)
        {
            AudioClip c;
            switch (k)
            {
                case WeaponKind.Shotgun: c = shotgun; break;
                case WeaponKind.Marksman: c = dmr; break;
                case WeaponKind.Sidearm: c = pistol; break;
                case WeaponKind.Rocket: c = rocket; break;
                case WeaponKind.RoverMG: c = mg; break;
                case WeaponKind.Cannon: c = cannon; break;
                default: c = rifle; break;
            }
            if (local) Play2D(c, 0.55f);
            else PlayAt(c, pos, 0.9f);
        }

        public static void Dash(Vector3 pos, bool local) { if (local) Play2D(dash, 0.6f); else PlayAt(dash, pos, 0.5f); }
        public static void Explosion(Vector3 pos) => PlayAt(boom, pos, 1f);
        public static void Thud(Vector3 pos) => PlayAt(thud, pos, 1f);
        public static void HitTick() => Play2D(hitTick);
        public static void Headshot() => Play2D(headDing);
        public static void KillConfirm() => Play2D(killDing);
        public static void Hurt() => Play2D(hurt, 0.7f);
        public static void Die(Vector3 pos) => PlayAt(die, pos, 0.8f);
        public static void Pickup(Vector3 pos) => PlayAt(pickup, pos);
        public static void Capture() => Play2D(capture);
        public static void FlagAlert() => Play2D(flagTaken);
        public static void Beep() => Play2D(beep);
        public static void Go() => Play2D(go);
        public static void Reload() => Play2D(reload);
        public static void ReloadDone() => Play2D(reloadDone);
        public static void Empty() => Play2D(empty);
        public static void Switch() => Play2D(swap);
    }
}

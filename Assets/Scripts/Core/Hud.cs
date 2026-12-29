using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    /// <summary>Immediate-mode HUD and menus. Everything is drawn in a 1280x720-ish virtual space scaled to the screen.</summary>
    public class Hud : MonoBehaviour
    {
        GameManager gm;
        GUIStyle sTitle, sBig, sMid, sSmall, sLeft, sRight, sBtn, sTiny;
        Texture2D dot, tri, diamond;
        float k;
        const float VH = 720f;
        float VW => Screen.width / k;

        void Awake() => gm = GetComponent<GameManager>();

        void Init()
        {
            if (sTitle != null) return;
            sTitle = new GUIStyle(GUI.skin.label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            sBig = new GUIStyle(sTitle) { fontSize = 38 };
            sMid = new GUIStyle(sTitle) { fontSize = 22 };
            sSmall = new GUIStyle(sTitle) { fontSize = 15, fontStyle = FontStyle.Normal };
            sTiny = new GUIStyle(sTitle) { fontSize = 12, fontStyle = FontStyle.Bold };
            sLeft = new GUIStyle(sSmall) { alignment = TextAnchor.MiddleLeft };
            sRight = new GUIStyle(sSmall) { alignment = TextAnchor.MiddleRight };
            foreach (var s in new[] { sTitle, sBig, sMid, sSmall, sTiny, sLeft, sRight }) s.normal.textColor = Color.white;
            sBtn = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            dot = MakeTex(16, (x, y) => new Vector2(x, y).magnitude < 0.9f);
            tri = MakeTex(32, (x, y) => y > -0.8f && Mathf.Abs(x) < (0.9f - y) * 0.5f);
            diamond = MakeTex(32, (x, y) => Mathf.Abs(x) + Mathf.Abs(y) < 0.92f);
        }

        static Texture2D MakeTex(int n, System.Func<float, float, bool> inside)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                t.SetPixel(x, y, inside(fx, fy) ? Color.white : new Color(1, 1, 1, 0));
            }
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------ primitives

        void Box(Rect r, Color c)
        {
            var o = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = o;
        }

        void Icon(Texture2D t, Rect r, Color c)
        {
            var o = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, t);
            GUI.color = o;
        }

        void Text(Rect r, string s, GUIStyle st, Color c)
        {
            var o = GUI.color;
            GUI.color = c;
            GUI.Label(r, s, st);
            GUI.color = o;
        }

        bool ToScreen(Vector3 world, out Vector2 gui)
        {
            Vector3 sp = gm.Cam.WorldToScreenPoint(world);
            gui = new Vector2(sp.x / k, (Screen.height - sp.y) / k);
            return sp.z > 0f;
        }

        // ------------------------------------------------------------ main

        void OnGUI()
        {
            if (gm == null || gm.Cam == null) return;
            Init();
            k = Screen.height / VH;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(k, k, 1f));

            switch (gm.State)
            {
                case GState.Menu: DrawMenu(); return;
                case GState.MatchOver: DrawMatchOver(); return;
            }

            DrawWorldMarkers();
            DrawTopBar();
            DrawFeed();
            DrawMinimap();
            if (gm.Player != null) DrawPlayerHud(gm.Player);
            else Text(new Rect(0, VH - 40, VW, 30), "SPECTATING  -  Esc menu", sMid, new Color(1, 1, 1, 0.7f));

            if (gm.BannerTimer > 0f && gm.State != GState.RoundOver)
            {
                var c = gm.BannerColor; c.a = Mathf.Clamp01(gm.BannerTimer * 2f);
                Text(new Rect(0, 150, VW, 50), gm.Banner, sBig, c);
            }
            if (gm.State == GState.Countdown)
                Text(new Rect(0, VH / 2 - 120, VW, 120), Mathf.CeilToInt(gm.Countdown).ToString(), sTitle, Color.white);

            bool tab = Input.GetKey(KeyCode.Tab);
            if (gm.State == GState.RoundOver) DrawRoundOver();
            else if (tab) DrawScoreboard(170);
            if (gm.State == GState.Paused) DrawPause();
        }

        // ------------------------------------------------------------ HUD pieces

        void DrawTopBar()
        {
            float vw = VW, w = 680, x = vw / 2 - w / 2, y = 8;
            Box(new Rect(x, y, w, 52), new Color(0.05f, 0.06f, 0.08f, 0.78f));
            DrawTeamCells(Team.Red, x + 6, y + 6, true);
            DrawTeamCells(Team.Blue, x + w - 6, y + 6, false);
            Text(new Rect(vw / 2 - 110, y, 60, 52), gm.Captures(Team.Red).ToString(), sBig, Team.Red.Main());
            Text(new Rect(vw / 2 + 50, y, 60, 52), gm.Captures(Team.Blue).ToString(), sBig, Team.Blue.Main());
            float t = Mathf.Max(0f, gm.RoundTimer);
            string time = Mathf.FloorToInt(t / 60f) + ":" + Mathf.FloorToInt(t % 60f).ToString("00");
            Text(new Rect(vw / 2 - 50, y + 2, 100, 30), gm.Overtime ? "OT " + time : time, sMid, gm.Overtime ? new Color(1f, 0.85f, 0.3f) : Color.white);
            Text(new Rect(vw / 2 - 50, y + 28, 100, 20), "R" + (gm.RoundIndex + 1) + " " + gm.Arena.Name, sTiny, new Color(1, 1, 1, 0.6f));
            for (int i = 0; i < gm.roundsToWin; i++)
            {
                Box(new Rect(vw / 2 - 150 - i * 14, y + 56, 10, 4), i < gm.RoundWins(Team.Red) ? Team.Red.Main() : new Color(1, 1, 1, 0.25f));
                Box(new Rect(vw / 2 + 140 + i * 14, y + 56, 10, 4), i < gm.RoundWins(Team.Blue) ? Team.Blue.Main() : new Color(1, 1, 1, 0.25f));
            }
        }

        void DrawTeamCells(Team team, float x, float y, bool leftToRight)
        {
            const float cw = 44, ch = 40;
            int i = 0;
            foreach (var s in gm.Soldiers)
            {
                if (s.team != team) continue;
                float cx = leftToRight ? x + i * (cw + 3) : x - (i + 1) * (cw + 3) + 3;
                var r = new Rect(cx, y, cw, ch);
                Box(r, s.Alive ? team.Dark() : new Color(0.15f, 0.15f, 0.15f, 0.9f));
                float hp = s.Alive ? s.Hp / Soldier.MaxHp : 0f;
                Box(new Rect(cx, y + ch - 5, cw * hp, 5), team.Light());
                string top = s.Alive ? Mathf.CeilToInt(s.Hp).ToString() : Mathf.CeilToInt(s.RespawnLeft).ToString();
                Text(new Rect(cx, y + 1, cw, 22), top, sSmall, s.Alive ? Color.white : new Color(1, 1, 1, 0.5f));
                Text(new Rect(cx, y + 19, cw, 16), s.label.Length > 6 ? s.label.Substring(0, 6) : s.label, sTiny,
                    s == gm.Player ? new Color(1f, 0.9f, 0.4f) : new Color(1, 1, 1, 0.7f));
                if (s.Carrying != null) Icon(diamond, new Rect(cx + cw - 12, y + 2, 10, 10), s.Carrying.team.Main());
                i++;
                if (i >= 6) break;
            }
        }

        void DrawFeed()
        {
            float vw = VW;
            for (int i = 0; i < gm.Feed.Count; i++)
            {
                var f = gm.Feed[i];
                float y = 74 + i * 24;
                Box(new Rect(vw - 340, y, 330, 22), new Color(0, 0, 0, 0.45f));
                Text(new Rect(vw - 336, y, 110, 22), f.killer, sRight, f.kc);
                Text(new Rect(vw - 222, y, 104, 22), (f.head ? "[HS] " : "") + ShortWeapon(f.weapon), sSmall, new Color(1, 1, 1, 0.75f));
                Text(new Rect(vw - 116, y, 104, 22), f.victim, sLeft, f.vc);
            }
        }

        static string ShortWeapon(string w)
        {
            int sp = w.IndexOf(' ');
            return sp > 0 ? w.Substring(0, sp) : w;
        }

        void DrawMinimap()
        {
            var a = gm.Arena;
            if (a == null || a.MapTexture == null) return;
            float w = 280, h = w * a.SizeZ / a.SizeX;
            Rect r = new Rect(12, VH - h - 12, w, h);
            Box(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(0, 0, 0, 0.55f));
            var o = GUI.color; GUI.color = new Color(1, 1, 1, 0.92f);
            GUI.DrawTexture(r, a.MapTexture);
            GUI.color = o;

            Vector2 M(Vector3 p) { var u = a.WorldToMap01(p); return new Vector2(r.x + u.x * r.width, r.y + u.y * r.height); }

            foreach (var t in new[] { Team.Red, Team.Blue })
            {
                var f = gm.FlagOf(t);
                if (f == null) continue;
                var p = M(f.Pos);
                Icon(diamond, new Rect(p.x - 7, p.y - 7, 14, 14), t.Main());
                Icon(diamond, new Rect(p.x - 4, p.y - 4, 8, 8), Color.white);
            }

            foreach (var v in gm.Vehicles)
            {
                if (!v.Alive) continue;
                var p = M(v.transform.position);
                Color vc = v.Driver != null ? v.Driver.team.Main() : v.homeTeam.Dark();
                float s = v.type == VehicleType.Tank ? 10 : 7;
                Box(new Rect(p.x - s / 2 - 1, p.y - s / 2 - 1, s + 2, s + 2), new Color(0, 0, 0, 0.7f));
                Box(new Rect(p.x - s / 2, p.y - s / 2, s, s), vc);
            }

            Team? mine = gm.Player != null ? gm.Player.team : (Team?)null;
            foreach (var s in gm.Soldiers)
            {
                if (!s.Alive || s == gm.Player) continue;
                bool ally = !mine.HasValue || s.team == mine.Value;
                bool spotted = ally || Time.time - s.LastFiredTime < 1.2f || s.Carrying != null;
                if (!spotted) continue;
                var p = M(s.Pos);
                Icon(dot, new Rect(p.x - 4, p.y - 4, 8, 8), s.team.Main());
            }
            if (gm.Player != null && gm.Player.Alive)
            {
                var p = M(gm.Player.Pos);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(gm.Player.Yaw + 180f, p * k);
                Icon(tri, new Rect(p.x - 7, p.y - 8, 14, 16), Color.white);
                GUI.matrix = m;
            }
        }

        void DrawWorldMarkers()
        {
            var me = gm.Player;
            if (me == null || !me.Alive) return;
            Flag mine = gm.FlagOf(me.team), theirs = gm.FlagOf(me.team.Other());
            if (mine == null || theirs == null) return;

            if (me.Carrying != null)
            {
                bool canScore = mine.State == FlagState.Home;
                Marker(gm.Arena.Base(me.team) + Vector3.up * 2.5f, canScore ? "CAPTURE" : "CAPTURE (needs your flag home)", me.team.Main(), me);
                // Standing on the base but our own flag is away: say why nothing happens.
                Vector3 d = me.Pos - gm.Arena.Base(me.team); d.y = 0f;
                if (!canScore && d.magnitude < Flag.CaptureRadius + 3f)
                {
                    string why = mine.State == FlagState.Carried ? "Your flag was stolen - kill the carrier to get it back, then capture"
                                                                  : "Your flag is dropped - a teammate must touch it (or wait " + Mathf.CeilToInt(mine.DropTimeLeft) + "s), then capture";
                    float y = VH * 0.3f;
                    Box(new Rect(VW / 2 - 330, y - 4, 660, 34), new Color(0, 0, 0, 0.5f));
                    Text(new Rect(0, y, VW, 26), why, sMid, new Color(1f, 0.85f, 0.4f));
                }
            }
            else if (theirs.State == FlagState.Carried && theirs.Carrier != null) Marker(theirs.Carrier.Pos + Vector3.up * 2.6f, "ESCORT", me.team.Light(), me);
            else Marker(theirs.Pos + Vector3.up * 3f, theirs.State == FlagState.Home ? "ATTACK" : "TAKE", theirs.team.Main(), me);

            if (mine.State == FlagState.Carried && mine.Carrier != null) Marker(mine.Carrier.Pos + Vector3.up * 2.6f, "KILL CARRIER", mine.team.Main(), me);
            else if (mine.State == FlagState.Dropped) Marker(mine.Pos + Vector3.up * 3f, "RETURN " + Mathf.CeilToInt(mine.DropTimeLeft), mine.team.Main(), me);

            foreach (var p in gm.PowerSlots)
            {
                if (p == null) continue;
                float d = Vector3.Distance(me.Pos, p.Pos);
                if (d > 25f) continue;
                if (ToScreen(p.Pos + Vector3.up * 1.6f, out var g))
                    Text(new Rect(g.x - 60, g.y - 10, 120, 20), PowerUp.LabelOf(p.type), sTiny, PowerUp.ColorOf(p.type));
            }

            // Vehicle health bars.
            foreach (var v in gm.Vehicles)
            {
                if (!v.Alive || v == me.Vehicle) continue;
                float d = Vector3.Distance(me.Pos, v.transform.position);
                if (d > 70f) continue;
                if (!ToScreen(v.transform.position + Vector3.up * (v.type == VehicleType.Rover ? 2.8f : 3.6f), out var g)) continue;
                Color tc = v.Driver != null ? v.Driver.team.Main() : v.homeTeam.Main();
                Box(new Rect(g.x - 31, g.y - 1, 62, 7), new Color(0, 0, 0, 0.6f));
                Box(new Rect(g.x - 30, g.y, 60 * v.Hp / v.maxHp, 5), tc);
                Text(new Rect(g.x - 60, g.y - 18, 120, 16), v.DisplayName + (v.Driver == null ? "" : "  " + v.Driver.label), sTiny, tc);
            }

            // Teammate name tags.
            foreach (var s in gm.Soldiers)
            {
                if (s == me || !s.Alive || s.team != me.team) continue;
                if (Vector3.Distance(me.Pos, s.Pos) > 60f) continue;
                if (ToScreen(s.Pos + Vector3.up * 2.15f, out var g))
                    Text(new Rect(g.x - 50, g.y - 10, 100, 20), s.label, sTiny, s.team.Light());
            }
        }

        void Marker(Vector3 world, string label, Color c, Soldier me)
        {
            bool front = ToScreen(world, out var g);
            float vw = VW;
            if (!front) g = new Vector2(vw - g.x, VH - g.y);
            bool clamped = !front || g.x < 30 || g.x > vw - 30 || g.y < 80 || g.y > VH - 30;
            g.x = Mathf.Clamp(g.x, 30, vw - 30);
            g.y = Mathf.Clamp(g.y, 80, VH - 30);
            if (!front) g.y = VH - 140;
            g.y = Mathf.Min(g.y, VH - 140);
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.08f;
            float s = 26 * pulse;
            Icon(diamond, new Rect(g.x - s / 2, g.y - s / 2, s, s), new Color(0, 0, 0, 0.6f));
            Icon(diamond, new Rect(g.x - s / 2 + 3, g.y - s / 2 + 3, s - 6, s - 6), c);
            int dist = Mathf.RoundToInt(Vector3.Distance(me.Pos, world));
            Text(new Rect(g.x - 80, g.y + 12, 160, 18), label + (clamped ? "" : "  " + dist + "m"), sTiny, Color.white);
        }

        void DrawPlayerHud(Soldier p)
        {
            float vw = VW, cx = vw / 2, cy = VH / 2;

            if (!p.Alive)
            {
                // Kept low on screen so the kill cam's view of the killer stays clear.
                float deathY = VH * 0.74f;
                Box(new Rect(0, deathY - 60, vw, 120), new Color(0, 0, 0, 0.45f));
                Text(new Rect(0, deathY - 55, vw, 50), "ELIMINATED", sBig, new Color(1f, 0.45f, 0.45f));
                Text(new Rect(0, deathY - 8, vw, 26), gm.KilledBy, sMid, Color.white);
                Text(new Rect(0, deathY + 24, vw, 26), "Respawn in " + p.RespawnLeft.ToString("0.0"), sMid, new Color(1, 1, 1, 0.8f));
                return;
            }

            if (p.Vehicle != null) { DrawVehicleHud(p, p.Vehicle); return; }
            var near = p.NearestEnterable();
            if (near != null)
                Text(new Rect(0, VH / 2 + 70, vw, 26), near.Driver == null ? "E   Enter " + near.DisplayName
                    : near.Driver.team == p.team ? "E   Take the " + near.DisplayName + " from " + near.Driver.label
                    : "E   Hijack the " + near.DisplayName, sMid, new Color(1f, 0.95f, 0.6f));
            else if (p.NearLadder && !p.Climbing && p.Pos.y < Arena.RoofY - 0.5f)
                Text(new Rect(0, VH / 2 + 70, vw, 26), "W   Climb ladder", sMid, new Color(1f, 0.95f, 0.6f));
            else if (p.Climbing)
                Text(new Rect(0, VH / 2 + 70, vw, 26), "W up   S down   Space jump off", sSmall, new Color(1f, 0.95f, 0.6f, 0.8f));

            // Crosshair (gap follows real spread).
            var w = p.Current;
            float spreadPx = Mathf.Tan(p.CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(gm.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * (VH / 2f);
            float gap = Mathf.Clamp(spreadPx, 3f, 120f);
            // Aiming down sights uses the weapon's own optic / iron sights instead of the HUD crosshair.
            var cc = new Color(1, 1, 1, p.Aiming ? 0f : 0.9f);
            Box(new Rect(cx - gap - 9, cy - 1, 9, 2), cc);
            Box(new Rect(cx + gap, cy - 1, 9, 2), cc);
            Box(new Rect(cx - 1, cy - gap - 9, 2, 9), cc);
            Box(new Rect(cx - 1, cy + gap, 2, 9), cc);
            if (!p.Aiming) Box(new Rect(cx - 1, cy - 1, 2, 2), cc);

            // Hit marker.
            float hm = Time.unscaledTime - gm.HitMarkerTime;
            if (hm < 0.18f)
            {
                var hc = gm.HitMarkerKill ? new Color(1f, 0.3f, 0.3f) : gm.HitMarkerHead ? new Color(1f, 0.85f, 0.3f) : Color.white;
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy) * k);
                float L = gm.HitMarkerKill ? 14 : 10;
                Box(new Rect(cx - L - 4, cy - 1, L, 2), hc);
                Box(new Rect(cx + 4, cy - 1, L, 2), hc);
                Box(new Rect(cx - 1, cy - L - 4, 2, L), hc);
                Box(new Rect(cx - 1, cy + 4, 2, L), hc);
                GUI.matrix = m;
            }

            // Damage direction arcs.
            foreach (var d in gm.DamageMarks)
            {
                float age = Time.unscaledTime - d.time;
                Vector3 to = d.from - p.Pos; to.y = 0f;
                float ang = Vector3.SignedAngle(p.transform.forward, to, Vector3.up);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, new Vector2(cx, cy) * k);
                Box(new Rect(cx - 40, cy - 130, 80, 7), new Color(1f, 0.15f, 0.1f, Mathf.Clamp01(1.2f - age)));
                GUI.matrix = m;
            }
            if (p.Hp < 35f) Box(new Rect(0, 0, vw, VH), new Color(0.7f, 0f, 0f, (35f - p.Hp) / 35f * 0.25f));

            // Vitals (bottom center).
            float bx = cx - 160, by = VH - 66;
            Box(new Rect(bx, by, 320, 54), new Color(0.05f, 0.06f, 0.08f, 0.7f));
            Text(new Rect(bx + 2, by + 2, 80, 50), Mathf.CeilToInt(p.Hp).ToString(), sBig, p.Hp < 35f ? new Color(1f, 0.4f, 0.4f) : Color.white);
            Box(new Rect(bx + 84, by + 10, 226, 10), new Color(1, 1, 1, 0.12f));
            Box(new Rect(bx + 84, by + 10, 226 * p.Hp / Soldier.MaxHp, 10), new Color(0.4f, 0.95f, 0.5f));
            Box(new Rect(bx + 84, by + 23, 226 * p.Armor / Soldier.MaxArmor, 5), new Color(0.4f, 0.85f, 1f));
            Text(new Rect(bx + 84, by + 30, 50, 20), "DASH", sTiny, new Color(1, 1, 1, 0.6f));
            Box(new Rect(bx + 124, by + 37, 90, 5), new Color(1, 1, 1, 0.12f));
            Box(new Rect(bx + 124, by + 37, 90 * p.DashCharge01, 5), p.DashCharge01 >= 1f ? Color.white : new Color(1, 1, 1, 0.45f));
            string pw = "";
            if (p.SpeedLeft > 0) pw += "SPD " + p.SpeedLeft.ToString("0") + " ";
            if (p.DamageLeft > 0) pw += "DMG " + p.DamageLeft.ToString("0") + " ";
            if (p.Carrying != null) pw += "FLAG";
            Text(new Rect(bx + 220, by + 28, 96, 24), pw, sTiny, new Color(1f, 0.9f, 0.45f));

            // Weapon + ammo (bottom right).
            float ax = vw - 300, ay = VH - 98;
            Box(new Rect(ax, ay, 288, 86), new Color(0.05f, 0.06f, 0.08f, 0.7f));
            Text(new Rect(ax + 10, ay + 4, 268, 22), w.def.name, sLeft, new Color(1, 1, 1, 0.85f));
            string res = w.InfiniteReserve ? "inf" : w.reserve.ToString();
            Text(new Rect(ax + 10, ay + 24, 160, 44), w.mag.ToString(), new GUIStyle(sBig) { alignment = TextAnchor.MiddleLeft },
                w.mag == 0 ? new Color(1f, 0.4f, 0.4f) : Color.white);
            Text(new Rect(ax + 80, ay + 34, 100, 30), "/ " + res, sLeft, new Color(1, 1, 1, 0.6f));
            if (w.Reloading)
            {
                Box(new Rect(ax + 10, ay + 70, 268, 6), new Color(1, 1, 1, 0.15f));
                Box(new Rect(ax + 10, ay + 70, 268 * w.ReloadProgress, 6), new Color(1f, 0.85f, 0.4f));
            }
            else if (w.mag <= w.def.magSize / 4 && w.def.magSize > 1) Text(new Rect(ax + 150, ay + 58, 130, 20), "R  RELOAD", sTiny, new Color(1f, 0.7f, 0.3f));
            for (int i = 0; i < p.Weapons.Length; i++)
            {
                bool cur = i == p.CurrentIndex;
                Box(new Rect(ax + 158 + i * 25, ay + 34, 22, 22), cur ? new Color(1f, 1f, 1f, 0.85f) : new Color(1, 1, 1, 0.15f));
                Text(new Rect(ax + 158 + i * 25, ay + 34, 22, 22), (i + 1).ToString(), sTiny, cur ? Color.black : Color.white);
            }

            Text(new Rect(0, VH - 18, vw, 16), "Esc menu   Tab scores   1-5 weapons   E vehicle   Shift sprint   Q dash   M mute" + (Sfx.Muted ? " (muted)" : ""),
                sTiny, new Color(1, 1, 1, 0.35f));
            if (Cursor.lockState != CursorLockMode.Locked && gm.InputLocked)
                Text(new Rect(0, VH / 2 + 60, vw, 30), "Click to capture the mouse", sMid, new Color(1, 1, 1, 0.85f));
        }

        void DrawVehicleHud(Soldier p, Vehicle v)
        {
            float vw = VW, cx = vw / 2, cy = VH / 2;
            // Reticle where the gun will actually hit.
            Vector2 g;
            if (!ToScreen(v.AimPoint, out g)) g = new Vector2(cx, cy);
            Box(new Rect(g.x - 12, g.y - 1, 8, 2), Color.white);
            Box(new Rect(g.x + 4, g.y - 1, 8, 2), Color.white);
            Box(new Rect(g.x - 1, g.y - 12, 2, 8), Color.white);
            Box(new Rect(g.x - 1, g.y + 4, 2, 8), Color.white);
            Box(new Rect(cx - 2, cy - 2, 4, 4), new Color(1, 1, 1, 0.35f));

            float hm = Time.unscaledTime - gm.HitMarkerTime;
            if (hm < 0.18f) Text(new Rect(g.x - 20, g.y - 30, 40, 20), "x", sMid, gm.HitMarkerKill ? new Color(1f, 0.3f, 0.3f) : Color.white);

            foreach (var d in gm.DamageMarks)
            {
                float age = Time.unscaledTime - d.time;
                Vector3 to = d.from - v.transform.position; to.y = 0f;
                Vector3 camF = gm.Cam.transform.forward; camF.y = 0f;
                float ang = Vector3.SignedAngle(camF, to, Vector3.up);
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, new Vector2(cx, cy) * k);
                Box(new Rect(cx - 40, cy - 130, 80, 7), new Color(1f, 0.15f, 0.1f, Mathf.Clamp01(1.2f - age)));
                GUI.matrix = m;
            }

            float bx = cx - 200, by = VH - 80;
            Box(new Rect(bx, by, 400, 68), new Color(0.05f, 0.06f, 0.08f, 0.75f));
            Text(new Rect(bx + 10, by + 4, 200, 24), v.DisplayName, new GUIStyle(sMid) { alignment = TextAnchor.MiddleLeft }, v.homeTeam.Light());
            Text(new Rect(bx + 200, by + 4, 190, 24), Mathf.CeilToInt(Mathf.Abs(v.ForwardSpeed) * 3.6f) + " km/h", sRight, new Color(1, 1, 1, 0.7f));
            Box(new Rect(bx + 10, by + 32, 380, 10), new Color(1, 1, 1, 0.12f));
            float hp01 = v.Hp / v.maxHp;
            Box(new Rect(bx + 10, by + 32, 380 * hp01, 10), hp01 < 0.3f ? new Color(1f, 0.4f, 0.3f) : new Color(0.5f, 0.9f, 1f));
            if (v.type == VehicleType.Heli)
            {
                float agl = v.transform.position.y;
                Text(new Rect(bx + 200, by + 44, 60, 20), "ALT " + Mathf.RoundToInt(agl) + " m", sTiny, new Color(1, 1, 1, 0.7f));
                Text(new Rect(bx, by - 24, 400, 20), "W/S fly   A/D turn   Space up   Ctrl/C down   mouse aims the gun", sTiny, new Color(1, 1, 1, 0.6f));
            }
            if (v.type != VehicleType.Tank)
            {
                Text(new Rect(bx + 10, by + 44, 60, 20), "HEAT", sTiny, new Color(1, 1, 1, 0.6f));
                Box(new Rect(bx + 52, by + 50, v.type == VehicleType.Heli ? 140 : 200, 6), new Color(1, 1, 1, 0.12f));
                Box(new Rect(bx + 52, by + 50, (v.type == VehicleType.Heli ? 140 : 200) * v.Heat01, 6), v.Overheated ? new Color(1f, 0.3f, 0.2f) : new Color(1f, 0.75f, 0.3f));
            }
            else
            {
                Text(new Rect(bx + 10, by + 44, 80, 20), "CANNON", sTiny, new Color(1, 1, 1, 0.6f));
                Box(new Rect(bx + 70, by + 50, 182, 6), new Color(1, 1, 1, 0.12f));
                Box(new Rect(bx + 70, by + 50, 182 * v.Reload01, 6), v.Reload01 >= 1f ? Color.white : new Color(1f, 0.75f, 0.3f));
            }
            Text(new Rect(bx + 260, by + 44, 130, 20), v.Overheated ? "OVERHEATED" : "E  exit", sTiny,
                v.Overheated ? new Color(1f, 0.4f, 0.3f) : new Color(1, 1, 1, 0.6f));

            Text(new Rect(bx - 90, by + 10, 80, 50), Mathf.CeilToInt(p.Hp).ToString(), sBig, p.Hp < 35f ? new Color(1f, 0.4f, 0.4f) : Color.white);
            if (p.Carrying != null) Text(new Rect(bx + 410, by + 20, 80, 30), "FLAG", sMid, new Color(1f, 0.9f, 0.45f));
        }

        // ------------------------------------------------------------ screens

        void DrawMenu()
        {
            float vw = VW;
            Box(new Rect(0, 0, vw, VH), new Color(0.03f, 0.04f, 0.07f, 0.55f));
            Text(new Rect(0, 40, vw, 80), "FLAG RUSH", sTitle, Color.white);
            Text(new Rect(0, 106, vw, 30), "RED vs BLUE  -  team capture the flag", sMid, new Color(1, 1, 1, 0.75f));

            float x = vw / 2 - 230, y = 160;
            string[] modes = { "Play  (you + bots)", "Spectate  (bots only)" };
            gm.mode = (GameMode)Option(ref y, x, "Mode", modes[(int)gm.mode], (int)gm.mode, 2);
            gm.difficulty = (Difficulty)Option(ref y, x, "Difficulty", gm.difficulty.ToString(), (int)gm.difficulty, 3);
            gm.teamSize = Option(ref y, x, "Team size", gm.teamSize + " v " + gm.teamSize, gm.teamSize - 1, 6) + 1;
            gm.roundsToWin = Option(ref y, x, "Match", gm.roundsToWin == 1 ? "Single round" : "First to " + gm.roundsToWin + " rounds", gm.roundsToWin - 1, 3) + 1;
            int mc = Option(ref y, x, "Map", gm.mapChoice < 0 ? "Rotation (all " + Arena.Count + ")" : Arena.MapNames[gm.mapChoice] + "  -  " + Arena.Themes[gm.mapChoice].label,
                gm.mapChoice + 1, Arena.Count + 1) - 1;
            if (mc != gm.mapChoice) { gm.mapChoice = mc; gm.GoMenu(); }
            int ms = Option(ref y, x, "Map size", Arena.SizeNames[gm.mapSize], gm.mapSize, Arena.SizeNames.Length);
            if (ms != gm.mapSize) { gm.mapSize = ms; gm.GoMenu(); }
            PlayerInput.Sensitivity = Slider(ref y, x, "Mouse sens.", PlayerInput.Sensitivity, 0.3f, 6f, PlayerInput.Sensitivity.ToString("0.0"));
            gm.baseFov = Mathf.Round(Slider(ref y, x, "Field of view", gm.baseFov, 60f, 100f, gm.baseFov.ToString("0")));

            if (GUI.Button(new Rect(vw / 2 - 120, y + 10, 240, 52), "START  (Enter)", sBtn)) gm.StartMatch();

            float cy = y + 80;
            Box(new Rect(vw / 2 - 340, cy, 680, 128), new Color(0, 0, 0, 0.5f));
            Text(new Rect(vw / 2 - 330, cy + 6, 660, 20), "WASD move  -  Mouse look  -  Left Click fire  -  Right Click aim  -  R reload  -  1-5 / wheel weapons", sSmall, Color.white);
            Text(new Rect(vw / 2 - 330, cy + 28, 660, 20), "Shift sprint  -  Space jump  -  Q / Ctrl dash  -  E enter/exit ROVER & TANK  -  Tab scores  -  Esc pause", sSmall, Color.white);
            Text(new Rect(vw / 2 - 330, cy + 56, 660, 20), "Grab the enemy flag and bring it to your base while your own flag is home.", sSmall, new Color(1f, 0.9f, 0.6f));
            Text(new Rect(vw / 2 - 330, cy + 78, 660, 20), "Touch your dropped flag to return it. Headshots hurt. Bots sharpen up each round.", sSmall, new Color(1f, 0.9f, 0.6f));
            Text(new Rect(vw / 2 - 330, cy + 102, 660, 20),
                "Record:  " + PlayerPrefs.GetInt("FR3_Wins", 0) + " wins  /  " + PlayerPrefs.GetInt("FR3_Losses", 0) + " losses", sSmall, new Color(1, 1, 1, 0.7f));
        }

        int Option(ref float y, float x, string label, string value, int index, int count)
        {
            Text(new Rect(x, y, 140, 34), label, sLeft, new Color(1, 1, 1, 0.85f));
            if (GUI.Button(new Rect(x + 150, y, 34, 34), "<", sBtn)) index = (index - 1 + count) % count;
            Text(new Rect(x + 188, y, 236, 34), value, sSmall, Color.white);
            if (GUI.Button(new Rect(x + 426, y, 34, 34), ">", sBtn)) index = (index + 1) % count;
            y += 40;
            return index;
        }

        float Slider(ref float y, float x, string label, float v, float min, float max, string shown)
        {
            Text(new Rect(x, y, 140, 30), label, sLeft, new Color(1, 1, 1, 0.85f));
            v = GUI.HorizontalSlider(new Rect(x + 150, y + 10, 230, 20), v, min, max);
            Text(new Rect(x + 390, y, 70, 30), shown, sSmall, Color.white);
            y += 36;
            return v;
        }

        void DrawPause()
        {
            float vw = VW;
            Box(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.6f));
            Text(new Rect(0, 170, vw, 70), "PAUSED", sTitle, Color.white);
            if (GUI.Button(new Rect(vw / 2 - 120, 270, 240, 46), "Resume", sBtn)) gm.Resume();
            if (GUI.Button(new Rect(vw / 2 - 120, 324, 240, 46), "Restart match", sBtn)) gm.StartMatch();
            if (GUI.Button(new Rect(vw / 2 - 120, 378, 240, 46), "Main menu", sBtn)) gm.GoMenu();
            float y = 440;
            PlayerInput.Sensitivity = Slider(ref y, vw / 2 - 230, "Mouse sens.", PlayerInput.Sensitivity, 0.3f, 6f, PlayerInput.Sensitivity.ToString("0.0"));
        }

        void DrawRoundOver()
        {
            float vw = VW;
            Box(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.5f));
            string title = gm.LastRoundWinner.HasValue ? gm.LastRoundWinner.Value.Label() + " WINS THE ROUND" : "ROUND DRAW";
            Color c = gm.LastRoundWinner.HasValue ? gm.LastRoundWinner.Value.Main() : Color.white;
            Text(new Rect(0, 90, vw, 60), title, sBig, c);
            Text(new Rect(0, 140, vw, 26), gm.RoundReason + "   (rounds " + gm.RoundWins(Team.Red) + " - " + gm.RoundWins(Team.Blue) + ")", sMid, Color.white);
            DrawScoreboard(180);
            if (gm.RoundOverTimer <= 0f)
                Text(new Rect(0, VH - 70, vw, 30), gm.MatchDecided ? "Click / Space for results" : "Click / Space for the next round", sMid, new Color(1, 1, 1, 0.85f));
        }

        void DrawMatchOver()
        {
            float vw = VW;
            Box(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.65f));
            string title;
            if (!gm.MatchWinner.HasValue) title = "MATCH DRAW";
            else if (gm.Player == null) title = gm.MatchWinner.Value.Label() + " WINS";
            else title = gm.MatchWinner.Value == gm.Player.team ? "VICTORY" : "DEFEAT";
            Text(new Rect(0, 70, vw, 80), title, sTitle, gm.MatchWinner.HasValue ? gm.MatchWinner.Value.Main() : Color.white);
            Text(new Rect(0, 140, vw, 30), "Rounds  " + gm.RoundWins(Team.Red) + " - " + gm.RoundWins(Team.Blue), sMid, Color.white);
            DrawScoreboard(180);
            if (GUI.Button(new Rect(vw / 2 - 250, VH - 100, 240, 50), "Rematch (Enter)", sBtn)) gm.StartMatch();
            if (GUI.Button(new Rect(vw / 2 + 10, VH - 100, 240, 50), "Menu (Esc)", sBtn)) gm.GoMenu();
        }

        void DrawScoreboard(float y)
        {
            float vw = VW, w = 640, x = vw / 2 - w / 2;
            var list = new List<Soldier>(gm.Soldiers);
            list.Sort((a, b) => a.team != b.team ? a.team.CompareTo(b.team) : (b.caps * 5 + b.kills).CompareTo(a.caps * 5 + a.kills));
            Box(new Rect(x, y, w, 30 + list.Count * 26), new Color(0.03f, 0.04f, 0.06f, 0.82f));
            string[] heads = { "KILLS", "DEATHS", "HS", "CAPS", "RETURNS" };
            Text(new Rect(x + 14, y + 4, 200, 22), "PLAYER", sLeft, new Color(1, 1, 1, 0.55f));
            for (int i = 0; i < heads.Length; i++)
                Text(new Rect(x + 230 + i * 80, y + 4, 80, 22), heads[i], sSmall, new Color(1, 1, 1, 0.55f));
            for (int r = 0; r < list.Count; r++)
            {
                var s = list[r];
                float ry = y + 30 + r * 26;
                if (s == gm.Player) Box(new Rect(x, ry, w, 26), new Color(1f, 1f, 1f, 0.08f));
                Box(new Rect(x, ry + 2, 4, 22), s.team.Main());
                Text(new Rect(x + 14, ry, 200, 26), s.label, sLeft, s.team.Light());
                int[] v = { s.kills, s.deaths, s.headshots, s.caps, s.returns };
                for (int i = 0; i < v.Length; i++)
                    Text(new Rect(x + 230 + i * 80, ry, 80, 26), v[i].ToString(), sSmall, Color.white);
            }
        }
    }
}

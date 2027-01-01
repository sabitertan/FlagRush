using System.Collections.Generic;
using UnityEngine;

namespace FlagRush
{
    /// <summary>
    /// 3D town arena on a tile grid. Each map is authored as its LEFT half; the right half is either mirrored or
    /// rotated 180 degrees (point symmetry, which reads far less "designed"), with team symbols swapped, so every map is fair.
    /// Legend:
    ///   # building block (height varies per lot)   . street          + raised terrace (LevelH up)
    ///   &gt; &lt; A V stairs rising east/west/north/south  u underpass/arcade (street with a roof over it)
    ///   c crates   w low stone wall   T tree in a planter
    ///   H house interior (window openings on open sides)   D house interior with doorways   h interior with a ladder up through a roof hatch
    ///   n low building with a walkable roof   L ladder against the neighbouring house / low building (up to its roof)
    ///   R red flag base   r red spawn   P power-up   * power-up on a terrace   v rover pad   t tank pad
    /// The grid drives bot pathfinding (with height levels and stairs) and the minimap; physics colliders drive movement and bullets.
    /// </summary>
    public class Arena
    {
        /// <summary>Tile size in meters. Set before Build (menu "Map size"). Layouts stay the same, everything scales.</summary>
        public static float T = 4.5f;
        public static readonly float[] SizeOptions = { 3f, 4.5f, 6f };
        public static readonly string[] SizeNames = { "Compact", "Large", "Huge" };
        static float Scale01 => Mathf.InverseLerp(3f, 6f, T);

        /// <summary>Height of a terrace above the street.</summary>
        public const float LevelH = 1.8f;
        /// <summary>Clear height under underpasses and arcades.</summary>
        public const float TunnelH = 3.5f;
        /// <summary>Walkable roof height of houses and low buildings.</summary>
        public const float RoofY = 4.0f;
        /// <summary>Ceiling of a town building's first (upper) floor; the solid storeys start here.</summary>
        public const float Floor2Top = 7.8f;
        /// <summary>Walkable roof of a town building (its third level).</summary>
        public const float Roof3Y = Floor2Top + 0.3f;

        struct MapDef
        {
            public string name; public bool rot; public string[] rows;
            public MapDef(string n, bool r, string[] rows) { name = n; rot = r; this.rows = rows; }
        }

        static readonly MapDef[] Maps =
        {
            new MapDef("Sandgate", true, new[]
            {
                "##################",
                "##########........",
                "###.......uu......",
                "###..#####..#+++..",
                "###..#####..#+*+.#",
                "#....#####..#+++.#",
                "#.r..######.##A#.#",
                "#..v..#####....#..",
                "#......#####......",
                "#....R.uu.....c...",
                "#.r....uu.........",
                "#.....##HHHH..w...",
                "#..t..##HhHD.....#",
                "#.r...######..T..#",
                "###..#######.....#",
                "###.Lnnn###..#####",
                "###.....uuu.......",
                "###.c...uuu....P..",
                "##########........",
                "##################",
            }),
            new MapDef("San Velo", true, new[]
            {
                "##################",
                "#+++++############",
                "#++*++++++<.......",
                "#+++++####...#####",
                "#+++++####.c.#####",
                "##.A.#####...#####",
                "#.....#####.uLnn..",
                "#.r...####..#.....",
                "#.....####..#..c..",
                "#..R..uu.......T..",
                "#.r...uu.....w....",
                "#.....####..#.P...",
                "#..v..####..#..c..",
                "##....####..#HHhD#",
                "##....#.....c#####",
                "##....#.###..#####",
                "#..t..#.###.......",
                "#.....uu###...w...",
                "###########.......",
                "##################",
            }),
            new MapDef("Porto Lume", false, new[]
            {
                "##################",
                "######......######",
                "#.r...+++++.......",
                "#.....+*+++..##...",
                "#..##.+++++..##..#",
                "#..##.##A####....#",
                "#.r.......c....w.#",
                "#.....uuuuuu...###",
                "#.....###HHH......",
                "#..R..###hHD..P.T.",
                "#.....###HHH......",
                "#.....uuuuuu...###",
                "#.r.......c....w.#",
                "#..#.....######..#",
                "#..#..T.Lnnn###..#",
                "#...........c.....",
                "#..v.....t........",
                "#.....c.......T...",
                "#.................",
                "##################",
            }),
            new MapDef("Kasbah", true, new[]
            {
                "##################",
                "#.....####.....###",
                "#.r...uuuu..c..###",
                "#.....####..##....",
                "###.####....##.P..",
                "###.#..uuu..##....",
                "#.....##########.#",
                "#.r...###++++####.",
                "#..v..###+*+<..##.",
                "#...R.##++++....u.",
                "#.......##HHHD..u.",
                "#.r.....##HhHH..#.",
                "#..t...###........",
                "#......###.uuu....",
                "####.Lnnn#.###.##.",
                "####.......###.##.",
                "##.....##..c.....P",
                "##.c...##........#",
                "#######uuuu#######",
                "##################",
            }),
            new MapDef("Citadel", false, new[]
            {
                "##################",
                "#........#..P.....",
                "#.r......#.....c..",
                "#..##.......##....",
                "#..##..T....##.+++",
                "#.r....nnn......++",
                "#.....Lnnn..w..>++",
                "#..v.....c.......+",
                "##...#.....###..>+",
                "#..R...uu..HhD..++",
                "#......uu..HHH..++",
                "##...#.....###..>+",
                "#..t.....c.......+",
                "#.....Lnnn..w..>++",
                "#.r....nnn......++",
                "#..##..T....##.+*+",
                "#..##.......##....",
                "#.r......#.....c..",
                "#........#........",
                "##################",
            }),
            new MapDef("Boulevard", true, new[]
            {
                "##################",
                "###....#####......",
                "#.r....#####.c....",
                "#......uuu........",
                "#..v...#####.T..T.",
                "#.r....#####......",
                "####.#######...w..",
                "#........##.......",
                "#..R.....##..T..T.",
                "#........uu..P....",
                "#.r......uu..c....",
                "#..t.....##.......",
                "#....#######..HHH.",
                "###...######..hHD.",
                "###.c.#######.HHH.",
                "###.....uuu.......",
                "#####..Lnnn#...P..",
                "#####.c.####......",
                "#####...####......",
                "##################",
            }),
        };

        public static readonly string[] MapNames = System.Array.ConvertAll(Maps, m => m.name);
        public static int Count => Maps.Length;

        /// <summary>Per-map look: time of day / weather, a wall colour cast and the town style.</summary>
        public struct Theme
        {
            public string label;
            public Vector3 sunEuler; public Color sun; public float sunIntensity, shadow;
            public Color sky, equator, ground, haze; public float fogStart, fogEnd;
            public Color wallTint;
            /// <summary>Sandstone desert town (packed sand streets, flat roofs, domes, palms) instead of an Italian hill town.</summary>
            public bool desert;
        }

        static Theme Th(string label, bool desert, Vector3 e, Color sun, float si, float sh, Color sky, Color eq, Color gr, Color haze, float f0, float f1, Color wall) =>
            new Theme { label = label, desert = desert, sunEuler = e, sun = sun, sunIntensity = si, shadow = sh, sky = sky, equator = eq, ground = gr, haze = haze, fogStart = f0, fogEnd = f1, wallTint = wall };

        public static readonly Theme[] Themes =
        {
            Th("Desert midday", true, new Vector3(52, -38, 0), new Color(1f, 0.92f, 0.78f), 1.65f, 0.9f, new Color(0.56f, 0.66f, 0.82f), new Color(0.66f, 0.6f, 0.5f), new Color(0.5f, 0.42f, 0.3f), new Color(0.84f, 0.8f, 0.72f), 70, 420, Color.white),
            Th("Late afternoon", false, new Vector3(26, -70, 0), new Color(1f, 0.8f, 0.58f), 1.45f, 0.85f, new Color(0.5f, 0.56f, 0.7f), new Color(0.62f, 0.52f, 0.42f), new Color(0.4f, 0.32f, 0.24f), new Color(0.85f, 0.75f, 0.65f), 60, 380, new Color(1f, 0.96f, 0.9f)),
            Th("Morning", false, new Vector3(32, 115, 0), new Color(1f, 0.95f, 0.88f), 1.35f, 0.8f, new Color(0.58f, 0.66f, 0.8f), new Color(0.58f, 0.58f, 0.56f), new Color(0.38f, 0.36f, 0.32f), new Color(0.78f, 0.83f, 0.9f), 60, 400, new Color(0.97f, 0.97f, 1f)),
            Th("Desert noon", true, new Vector3(66, -15, 0), new Color(1f, 0.95f, 0.85f), 1.75f, 0.9f, new Color(0.58f, 0.68f, 0.82f), new Color(0.68f, 0.62f, 0.52f), new Color(0.52f, 0.43f, 0.31f), new Color(0.86f, 0.82f, 0.74f), 70, 420, new Color(1f, 0.97f, 0.92f)),
            Th("Golden hour", false, new Vector3(15, 200, 0), new Color(1f, 0.68f, 0.42f), 1.35f, 0.8f, new Color(0.48f, 0.5f, 0.62f), new Color(0.62f, 0.5f, 0.4f), new Color(0.36f, 0.28f, 0.22f), new Color(0.9f, 0.72f, 0.56f), 50, 340, new Color(1f, 0.93f, 0.84f)),
            Th("Overcast", false, new Vector3(58, 40, 0), new Color(0.92f, 0.94f, 1f), 0.85f, 0.5f, new Color(0.66f, 0.7f, 0.76f), new Color(0.62f, 0.62f, 0.6f), new Color(0.45f, 0.43f, 0.4f), new Color(0.72f, 0.74f, 0.77f), 45, 280, new Color(0.9f, 0.9f, 0.9f)),
        };

        public int Index;
        public Theme Look => Themes[Index % Themes.Length];

        Color WallTint(Color c) { var t = c * Look.wallTint; t.a = 1f; return t; }

        public string Name;
        public int W, H;
        bool[,] wall, roof, post;
        byte[,] prop, lvl;      // prop: 0 none, 1 crates, 2 low wall, 3 tree
        sbyte[,] ramp;          // -1 none, else 0 east, 1 west, 2 north, 3 south (direction of rise)
        byte[,] bld;            // 0 none, 1 house interior (windows), 2 interior with doors, 3 interior with hatch ladder, 4 low building
        sbyte[,] ladderDir;     // ladder tiles: index into DX/DY toward the roof it leans on, else -1
        // Enterable ground floors of the town blocks: '#' tiles keep their building mass above RoofY, but the
        // ground floor is a room. room = id (tiles of one 2x2 lot), doorMask/winMask = DX/DY edges with a doorway / window.
        short[,] room;
        byte[,] doorMask, winMask;
        bool[,] hatchTile;      // room tile with the ladder up through the first-floor hatch
        bool[,] roofHatch;      // room tile with the ladder from the upper floor up to the roof
        bool rotSym;
        /// <summary>A climbable ladder: against a wall (inward points at the wall) or free-standing under a roof hatch.</summary>
        public struct Ladder { public Vector3 bottom, inward; public float top; public bool hatch; }
        public readonly List<Ladder> Ladders = new List<Ladder>();
        public Vector3 RedBase, BlueBase;
        public readonly List<Vector3> RedSpawns = new List<Vector3>();
        public readonly List<Vector3> BlueSpawns = new List<Vector3>();
        public readonly List<Vector3> PowerSpawns = new List<Vector3>();
        public struct VehicleSpawn { public Vector3 pos; public VehicleType type; public Team team; public float yaw; }
        public readonly List<VehicleSpawn> VehicleSpawns = new List<VehicleSpawn>();
        public Texture2D MapTexture { get; private set; }

        public Vector3 Base(Team t) => t == Team.Red ? RedBase : BlueBase;
        public List<Vector3> Spawns(Team t) => t == Team.Red ? RedSpawns : BlueSpawns;
        public float SizeX => W * T;
        public float SizeZ => H * T;

        public static Arena Build(int index, Transform root)
        {
            index = ((index % Count) + Count) % Count;
            var def = Maps[index];
            int hw = def.rows[0].Length;
            var a = new Arena { Name = def.name, W = hw * 2, H = def.rows.Length, Index = index, rotSym = def.rot };
            a.wall = new bool[a.W, a.H];
            a.roof = new bool[a.W, a.H];
            a.prop = new byte[a.W, a.H];
            a.lvl = new byte[a.W, a.H];
            a.ramp = new sbyte[a.W, a.H];
            a.bld = new byte[a.W, a.H];
            a.ladderDir = new sbyte[a.W, a.H];
            a.post = new bool[a.W + 1, a.H + 1];
            for (int y = 0; y < a.H; y++) for (int x = 0; x < a.W; x++) { a.ramp[x, y] = -1; a.ladderDir[x, y] = -1; }
            for (int y = 0; y < a.H; y++)
            {
                string row = def.rows[y];
                row = row.Length >= hw ? row.Substring(0, hw) : row.PadRight(hw, '.');
                for (int x = 0; x < hw; x++)
                {
                    char c = row[x];
                    if (x == 0 || y == 0 || y == a.H - 1) c = '#';
                    a.Place(x, y, c);
                    if (def.rot) a.Place(a.W - 1 - x, a.H - 1 - y, Flip(c, true));
                    else a.Place(a.W - 1 - x, y, Flip(c, false));
                }
            }
            if (a.RedSpawns.Count == 0) a.RedSpawns.Add(a.RedBase);
            if (a.BlueSpawns.Count == 0) a.BlueSpawns.Add(a.BlueBase);
            a.FindPosts();
            a.ResolveLadders();
            a.ComputeRooms();
            a.ComputeHeliPads();
            a.ComputeUpperDoors();
            a.BuildWorld(root);
            return a;
        }

        static char Flip(char c, bool rot)
        {
            switch (c)
            {
                case 'R': return 'B';
                case 'B': return 'R';
                case 'r': return 'b';
                case 'b': return 'r';
                case '>': return '<';
                case '<': return '>';
                case 'A': return rot ? 'V' : 'A';
                case 'V': return rot ? 'A' : 'V';
                default: return c;
            }
        }

        void Place(int x, int y, char c)
        {
            switch (c)
            {
                case '#': wall[x, y] = true; return;
                case 'c': prop[x, y] = 1; return;
                case 'w': prop[x, y] = 2; return;
                case 'T': prop[x, y] = 3; return;
                case '+': lvl[x, y] = 1; return;
                case '*': lvl[x, y] = 1; PowerSpawns.Add(TileToWorld(x, y)); return;
                case '>': ramp[x, y] = 0; return;
                case '<': ramp[x, y] = 1; return;
                case 'A': ramp[x, y] = 2; return;
                case 'V': ramp[x, y] = 3; return;
                case 'u': roof[x, y] = true; return;
                case 'H': bld[x, y] = 1; return;
                case 'D': bld[x, y] = 2; return;
                case 'h': bld[x, y] = 3; return;
                case 'n': bld[x, y] = 4; return;
                case 'L': ladderDir[x, y] = 9; return;   // resolved once the whole grid is placed
            }
            Vector3 p = TileToWorld(x, y);
            switch (c)
            {
                case 'R': RedBase = p; break;
                case 'B': BlueBase = p; break;
                case 'r': RedSpawns.Add(p); break;
                case 'b': BlueSpawns.Add(p); break;
                case 'P': PowerSpawns.Add(p); break;
                case 'v':
                case 't':
                    VehicleSpawns.Add(new VehicleSpawn { pos = p, type = c == 'v' ? VehicleType.Rover : VehicleType.Tank, team = x < W / 2 ? Team.Red : Team.Blue });
                    break;
            }
        }

        /// <summary>Arcade columns: tile corners on the edge of a roofed area that no building supports.</summary>
        void FindPosts()
        {
            for (int j = 1; j < H; j++)
            for (int i = 1; i < W; i++)
            {
                int roofed = 0; bool walled = false;
                for (int k = 0; k < 4; k++)
                {
                    int x = i - 1 + (k & 1), y = j - 1 + (k >> 1);
                    if (wall[x, y] || bld[x, y] != 0) walled = true;
                    if (roof[x, y]) roofed++;
                }
                post[i, j] = !walled && roofed > 0 && roofed < 4;
            }
        }

        // ---------------------------------------------------------------- coordinates & heights

        /// <summary>Tile centre at street level (y = 0).</summary>
        public Vector3 TileXZ(int x, int y) =>
            new Vector3((x - W * 0.5f + 0.5f) * T, 0f, ((H - 1 - y) - H * 0.5f + 0.5f) * T);

        /// <summary>Tile centre on its walkable surface (terraces are raised).</summary>
        public Vector3 TileToWorld(int x, int y) => TileXZ(x, y) + Vector3.up * FloorY(x, y);

        Vector3 CornerXZ(int i, int j) => new Vector3((i - W * 0.5f) * T, 0f, (H * 0.5f - j) * T);

        public Vector2Int WorldToTile(Vector3 p) =>
            new Vector2Int(Mathf.FloorToInt(p.x / T + W * 0.5f), H - 1 - Mathf.FloorToInt(p.z / T + H * 0.5f));

        /// <summary>World position to minimap UV (0..1, origin top-left).</summary>
        public Vector2 WorldToMap01(Vector3 p) =>
            new Vector2(p.x / SizeX + 0.5f, 0.5f - p.z / SizeZ);

        bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public bool IsBlocked(int x, int y) => !In(x, y) || (wall[x, y] && room[x, y] < 0) || prop[x, y] != 0 || bld[x, y] == 4;
        bool Hollow(int x, int y) => In(x, y) && room[x, y] >= 0;
        bool Interior(int x, int y) => In(x, y) && ((bld[x, y] >= 1 && bld[x, y] <= 3) || room[x, y] >= 0);
        bool RoofTile(int x, int y) => In(x, y) && bld[x, y] != 0;
        /// <summary>Doorway or open floor between two tiles (house walls block, except on door tiles).</summary>
        bool EdgeOpen(int ax, int ay, int bx, int by)
        {
            bool ia = Interior(ax, ay), ib = Interior(bx, by);
            bool ra = Hollow(ax, ay), rb = Hollow(bx, by);
            if (ra || rb)
            {
                if (ra && rb) return room[ax, ay] == room[bx, by];
                if (ia && ib) return false;                       // room next to a house: solid wall
                int d = DirIndex(bx - ax, by - ay);
                return ra ? ((doorMask[ax, ay] >> d) & 1) != 0 : ((doorMask[bx, by] >> (d ^ 1)) & 1) != 0;
            }
            if (ia == ib) return true;
            return ia ? bld[ax, ay] == 2 : bld[bx, by] == 2;
        }
        public bool IsWall(int x, int y) => !In(x, y) || wall[x, y];
        static int DirIndex(int dx, int dy) => dx > 0 ? 0 : dx < 0 ? 1 : dy > 0 ? 2 : 3;

        /// <summary>Street tile a doorway (or a window) of a room may open onto.</summary>
        bool RoomOpening(int x, int y, bool door) =>
            In(x, y) && !wall[x, y] && bld[x, y] == 0 && lvl[x, y] == 0 && ramp[x, y] < 0 && (!door || (prop[x, y] == 0 && ladderDir[x, y] < 0));

        /// <summary>
        /// Splits every inner building block into ground-floor rooms (one per 2x2 lot) and gives each room a
        /// doorway (sometimes two) and windows onto the street. Decided on the left half and mirrored, so it stays fair.
        /// Rooms with no street to open onto stay solid.
        /// </summary>
        void ComputeRooms()
        {
            room = new short[W, H];
            doorMask = new byte[W, H];
            winMask = new byte[W, H];
            hatchTile = new bool[W, H];
            roofHatch = new bool[W, H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) room[x, y] = -1;
            int half = W / 2;
            short next = 0;
            var tiles = new List<Vector2Int>();
            var cands = new List<(Vector2Int t, int d, int key)>();
            for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < half; x++)
            {
                if (!wall[x, y] || room[x, y] >= 0) continue;
                // The whole connected block (this half) is one room.
                tiles.Clear(); cands.Clear();
                tiles.Add(new Vector2Int(x, y));
                room[x, y] = next;
                for (int i = 0; i < tiles.Count; i++)
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = tiles[i].x + DX[d], ny = tiles[i].y + DY[d];
                        if (nx < 1 || nx >= half || ny < 1 || ny >= H - 1 || !wall[nx, ny] || room[nx, ny] >= 0) continue;
                        room[nx, ny] = next;
                        tiles.Add(new Vector2Int(nx, ny));
                    }
                foreach (var t in tiles)
                    for (int d = 0; d < 4; d++)
                        if (RoomOpening(t.x + DX[d], t.y + DY[d], true)) cands.Add((t, d, Hash(t.x * 7 + d * 3 + 1, t.y * 11 + 5)));
                if (cands.Count == 0)
                {
                    foreach (var t in tiles) room[t.x, t.y] = -1;
                    continue;
                }
                // Doorways: about one per five tiles (1-4), spread over different sides and never side by side.
                cands.Sort((a, b) => a.key.CompareTo(b.key));
                int want = Mathf.Clamp(1 + tiles.Count / 5, 1, 4);
                var used = new List<(Vector2Int t, int d)>();
                for (int pass = 0; pass < 2 && used.Count < want; pass++)
                    foreach (var c in cands)
                    {
                        if (used.Count >= want) break;
                        bool ok = true;
                        foreach (var u in used)
                        {
                            if (u.t == c.t && u.d == c.d) { ok = false; break; }
                            if (pass == 0 && u.d == c.d) { ok = false; break; }          // first pass: one per side
                            if (Mathf.Abs(u.t.x - c.t.x) + Mathf.Abs(u.t.y - c.t.y) < 2 && u.d == c.d) { ok = false; break; }
                        }
                        if (!ok) continue;
                        used.Add((c.t, c.d));
                        doorMask[c.t.x, c.t.y] |= (byte)(1 << c.d);
                    }
                foreach (var t in tiles)
                    for (int d = 0; d < 4; d++)
                        if (((doorMask[t.x, t.y] >> d) & 1) == 0 && RoomOpening(t.x + DX[d], t.y + DY[d], false))
                            winMask[t.x, t.y] |= (byte)(1 << d);
                // Ladder up to the first floor: the most enclosed tile that has no doorway.
                Vector2Int hatch = tiles[0];
                int bestScore = int.MinValue;
                foreach (var t in tiles)
                {
                    int score = (doorMask[t.x, t.y] != 0 ? -10 : 0);
                    for (int d = 0; d < 4; d++) if (In(t.x + DX[d], t.y + DY[d]) && room[t.x + DX[d], t.y + DY[d]] == next) score += 2;
                    score -= (Hash(t.x, t.y) & 1);
                    if (score > bestScore) { bestScore = score; hatch = t; }
                }
                hatchTile[hatch.x, hatch.y] = true;
                // Roof ladder: as far from the first one as the building allows (none in a one-tile building).
                int far = 0;
                Vector2Int up = hatch;
                foreach (var t in tiles)
                {
                    int dd = Mathf.Abs(t.x - hatch.x) + Mathf.Abs(t.y - hatch.y);
                    if (dd > far) { far = dd; up = t; }
                }
                if (far > 0) roofHatch[up.x, up.y] = true;
                next++;
            }
            // Mirror onto the right half (edge directions flip with the symmetry).
            for (int y = 0; y < H; y++)
            for (int x = 0; x < half; x++)
            {
                if (room[x, y] < 0) continue;
                int mx = W - 1 - x, my = rotSym ? H - 1 - y : y;
                if (!wall[mx, my]) continue;
                room[mx, my] = (short)(room[x, y] + next);
                doorMask[mx, my] = MirrorMask(doorMask[x, y]);
                winMask[mx, my] = MirrorMask(winMask[x, y]);
                hatchTile[mx, my] = hatchTile[x, y];
                roofHatch[mx, my] = roofHatch[x, y];
            }
            // A block that straddles the middle is still one space: merge rooms that touch.
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W - 1; x++)
                    for (int k = 0; k < 2; k++)
                    {
                        int nx = x + (k == 0 ? 1 : 0), ny = y + (k == 1 ? 1 : 0);
                        if (!In(nx, ny) || room[x, y] < 0 || room[nx, ny] < 0 || room[x, y] == room[nx, ny]) continue;
                        short from = (short)Mathf.Max(room[x, y], room[nx, ny]), to = (short)Mathf.Min(room[x, y], room[nx, ny]);
                        for (int j = 0; j < H; j++) for (int i = 0; i < W; i++) if (room[i, j] == from) room[i, j] = to;
                        merged = true;
                    }
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (room[x, y] >= 0 && hatchTile[x, y])
                    Ladders.Add(new Ladder { bottom = TileXZ(x, y), inward = Vector3.forward, top = RoofY, hatch = true });
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (room[x, y] >= 0 && roofHatch[x, y])
                    Ladders.Add(new Ladder { bottom = TileXZ(x, y) + Vector3.up * RoofY, inward = Vector3.forward, top = Roof3Y, hatch = true });
        }

        byte MirrorMask(byte m)
        {
            int r = 0;
            for (int d = 0; d < 4; d++)
            {
                if (((m >> d) & 1) == 0) continue;
                int md = d < 2 ? d ^ 1 : (rotSym ? d ^ 1 : d);
                r |= 1 << md;
            }
            return (byte)r;
        }
        public bool IsRoofed(int x, int y) => In(x, y) && roof[x, y];

        static Vector2Int RampDir(int r) =>
            r == 0 ? new Vector2Int(1, 0) : r == 1 ? new Vector2Int(-1, 0) : r == 2 ? new Vector2Int(0, -1) : new Vector2Int(0, 1);
        /// <summary>Grid direction to world direction (grid y grows southward = world -z).</summary>
        static Vector3 GridToWorldDir(Vector2Int d) => new Vector3(d.x, 0f, -d.y);

        public float FloorY(int x, int y)
        {
            if (!In(x, y)) return 0f;
            if (ramp[x, y] >= 0) return LevelH * 0.5f;
            return lvl[x, y] * LevelH;
        }

        /// <summary>Walkable surface height at a world position (follows stairs).</summary>
        public float FloorAt(Vector3 p)
        {
            var t = WorldToTile(p);
            if (!In(t.x, t.y)) return 0f;
            int r = ramp[t.x, t.y];
            if (r < 0) return lvl[t.x, t.y] * LevelH;
            Vector3 d = GridToWorldDir(RampDir(r));
            float s = Vector3.Dot(p - TileXZ(t.x, t.y), d) / T + 0.5f;
            return LevelH * Mathf.Clamp01(s);
        }

        /// <summary>Street tiles at the foot of a flight of stairs that leads up onto a terrace, with the uphill direction.</summary>
        public List<(Vector3 foot, Vector3 dir)> StairFeet()
        {
            var list = new List<(Vector3, Vector3)>();
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (ramp[x, y] < 0) continue;
                var g = RampDir(ramp[x, y]);
                int lx = x - g.x, ly = y - g.y, ux = x + g.x, uy = y + g.y;
                if (!In(lx, ly) || !In(ux, uy) || IsBlocked(lx, ly) || IsBlocked(ux, uy)) continue;
                if (ramp[lx, ly] >= 0 || lvl[lx, ly] != 0 || lvl[ux, uy] != 1) continue;
                list.Add((TileXZ(lx, ly), GridToWorldDir(g)));
            }
            return list;
        }

        /// <summary>Every room doorway: a point on the street in front of it and the direction into the room.</summary>
        public List<(Vector3 outside, Vector3 inward)> Doorways()
        {
            var list = new List<(Vector3, Vector3)>();
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Hollow(x, y)) continue;
                for (int d = 0; d < 4; d++)
                    if (((doorMask[x, y] >> d) & 1) != 0)
                    {
                        Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                        list.Add((TileXZ(x, y) + n * T, -n));
                    }
            }
            return list;
        }

        public bool InRoom(Vector3 p) { var t = WorldToTile(p); return Hollow(t.x, t.y); }
        public int RoomTiles { get { int n = 0; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Hollow(x, y)) n++; return n; } }

        /// <summary>Floor under a point for effects: like FloorAt, but the upper floor of a building counts.</summary>
        public float SurfaceBelow(Vector3 p)
        {
            var t = WorldToTile(p);
            if (Hollow(t.x, t.y) && p.y > Roof3Y - 0.1f) return Roof3Y;
            if (Hollow(t.x, t.y) && p.y > RoofY - 0.1f && p.y < Floor2Top) return RoofY;
            return FloorAt(p);
        }

        public bool IsBlockedAt(Vector3 p)
        {
            var t = WorldToTile(p);
            return IsBlocked(t.x, t.y);
        }

        /// <summary>Can you walk from tile a to the 4-neighbour b (same level, or along a flight of stairs)?</summary>
        public bool CanStep(int ax, int ay, int bx, int by)
        {
            if (IsBlocked(ax, ay) || IsBlocked(bx, by)) return false;
            if (!EdgeOpen(ax, ay, bx, by)) return false;
            int dx = bx - ax, dy = by - ay;
            int ra = ramp[ax, ay], rb = ramp[bx, by];
            if (ra >= 0)
            {
                var r = RampDir(ra);
                if (dx == r.x && dy == r.y) return rb < 0 && lvl[bx, by] == 1;
                if (dx == -r.x && dy == -r.y) return rb < 0 && lvl[bx, by] == 0;
                return rb == ra;   // side by side flights form wide stairs
            }
            if (rb >= 0) return CanStep(bx, by, ax, ay);
            return lvl[ax, ay] == lvl[bx, by];
        }

        bool CanDiag(int cx, int cy, int nx, int ny)
        {
            if (IsBlocked(nx, cy) || IsBlocked(cx, ny) || IsBlocked(nx, ny)) return false;
            if (!EdgeOpen(cx, cy, nx, cy) || !EdgeOpen(cx, cy, cx, ny) || !EdgeOpen(nx, cy, nx, ny) || !EdgeOpen(cx, ny, nx, ny)) return false;
            if (ramp[cx, cy] >= 0 || ramp[nx, ny] >= 0 || ramp[nx, cy] >= 0 || ramp[cx, ny] >= 0) return false;
            int l = lvl[cx, cy];
            if (lvl[nx, ny] != l || lvl[nx, cy] != l || lvl[cx, ny] != l) return false;
            return !post[Mathf.Max(cx, nx), Mathf.Max(cy, ny)];
        }

        bool Connected(Vector2Int a, Vector2Int b)
        {
            int dx = b.x - a.x, dy = b.y - a.y;
            if (Mathf.Abs(dx) + Mathf.Abs(dy) == 1) return CanStep(a.x, a.y, b.x, b.y);
            if (Mathf.Abs(dx) == 1 && Mathf.Abs(dy) == 1)
                return (CanStep(a.x, a.y, b.x, a.y) && CanStep(b.x, a.y, b.x, b.y)) ||
                       (CanStep(a.x, a.y, a.x, b.y) && CanStep(a.x, b.y, b.x, b.y));
            return In(b.x, b.y) && FloorY(a.x, a.y) == FloorY(b.x, b.y);
        }

        bool NearPost(Vector3 p, float r)
        {
            int i = Mathf.RoundToInt(p.x / T + W * 0.5f), j = Mathf.RoundToInt(H * 0.5f - p.z / T);
            if (i < 0 || j < 0 || i > W || j > H || !post[i, j]) return false;
            Vector3 c = CornerXZ(i, j);
            return new Vector2(p.x - c.x, p.z - c.z).sqrMagnitude < r * r;
        }

        /// <summary>Walkability of a straight segment on the grid (XZ), with a body radius. Respects ledges and stairs.</summary>
        public bool HasClearPath(Vector3 a, Vector3 b, float radius = 0f)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.001f) return !IsBlockedAt(a);
            Vector3 dir = d / len;
            Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * radius;
            int steps = Mathf.CeilToInt(len / 0.5f);
            Vector2Int prev = WorldToTile(a);
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = a + d * (i / (float)steps);
                var t = WorldToTile(p);
                if (IsBlocked(t.x, t.y)) return false;
                if (t != prev)
                {
                    if (!Connected(prev, t)) return false;
                    if (Hollow(prev.x, prev.y) != Hollow(t.x, t.y) && !DoorwayCrossing(a, d, prev, t, radius)) return false;
                    prev = t;
                }
                if (radius > 0f && (SideBlocked(t, p + perp) || SideBlocked(t, p - perp))) return false;
                if (NearPost(p, radius + 0.35f)) return false;
            }
            return true;
        }

        /// <summary>Body edge test: blocked, or over a room wall (room walls stand on tile edges, so the tile itself is open).</summary>
        bool SideBlocked(Vector2Int centre, Vector3 q)
        {
            var u = WorldToTile(q);
            if (IsBlocked(u.x, u.y)) return true;
            if (u == centre) return false;
            bool hc = Hollow(centre.x, centre.y), hu = Hollow(u.x, u.y);
            return hc != hu || (hc && room[u.x, u.y] != room[centre.x, centre.y]);
        }

        /// <summary>Does the segment a..a+d pass the doorway between tiles p and q close enough to its middle for a body of this radius?</summary>
        bool DoorwayCrossing(Vector3 a, Vector3 d, Vector2Int p, Vector2Int q, float radius)
        {
            if (p.x != q.x && p.y != q.y) return false;
            Vector3 cp = TileXZ(p.x, p.y), cq = TileXZ(q.x, q.y);
            Vector3 e = (cp + cq) * 0.5f, nrm = (cq - cp).normalized, along = new Vector3(-nrm.z, 0f, nrm.x);
            a.y = 0f;
            float dn = Vector3.Dot(d, nrm);
            if (Mathf.Abs(dn) < 0.001f) return false;
            Vector3 c = a + d * (Vector3.Dot(e - a, nrm) / dn);
            return Mathf.Abs(Vector3.Dot(c - e, along)) < Mathf.Max(0.2f, 0.72f - radius);
        }

        public Vector2Int NearestOpen(Vector2Int t)
        {
            if (!IsBlocked(t.x, t.y)) return t;
            for (int r = 1; r <= 5; r++)
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                if (!IsBlocked(t.x + dx, t.y + dy)) return new Vector2Int(t.x + dx, t.y + dy);
            }
            return t;
        }

        public Vector3 ClampToOpen(Vector3 p)
        {
            var t = WorldToTile(p);
            if (!IsBlocked(t.x, t.y)) return new Vector3(p.x, FloorAt(p), p.z);
            var f = NearestOpen(t);
            return TileToWorld(f.x, f.y);
        }

        public Vector3 RandomOpenNear(Vector3 center, float radius)
        {
            for (int i = 0; i < 24; i++)
            {
                Vector2 r = Random.insideUnitCircle * radius;
                Vector3 p = center + new Vector3(r.x, 0f, r.y);
                var t = WorldToTile(p);
                if (!IsBlocked(t.x, t.y) && HasClearPath(center, p)) return TileToWorld(t.x, t.y);
            }
            return center;
        }

        // ---------------------------------------------------------------- A* (8-dir, no corner cutting, levels + stairs)

        static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        /// <summary>Grid path. Vehicles stay on the streets: no stairs, no terraces.</summary>
        /// <param name="vehicleWidth">0 for people; a vehicle's width keeps it off stairs too narrow for it.</param>
        /// <summary>The ladder a climb step of a bot's path goes up (the step's point is the ladder's foot, at its top's height).</summary>
        public bool LadderOfStep(Vector3 step, out Ladder found)
        {
            foreach (var l in Ladders)
            {
                Vector3 d = l.bottom - step; d.y = 0f;
                if (d.sqrMagnitude < 0.01f && Mathf.Abs(l.top - step.y) < 0.05f) { found = l; return true; }
            }
            found = default;
            return false;
        }

        /// <summary>A random spot on an upper floor or a roof near a point that bots can walk to (defenders like a high perch).</summary>
        public bool RandomUpperNear(Vector3 center, float radius, out Vector3 p)
        {
            for (int i = 0; i < 20; i++)
            {
                Vector2 r = Random.insideUnitCircle * radius;
                var t = WorldToTile(center + new Vector3(r.x, 0f, r.y));
                if (!Hollow(t.x, t.y) || hatchTile[t.x, t.y] || roofHatch[t.x, t.y]) continue;
                float h = Random.value < 0.55f ? RoofY : Roof3Y;
                if (!BotNav.Nearest(TileXZ(t.x, t.y) + Vector3.up * h, 1f, out p) || Mathf.Abs(p.y - h) > 0.5f) continue;
                if (BotNav.Reachable(center, p)) return true;
            }
            p = center;
            return false;
        }

        public List<Vector3> FindPath(Vector3 fromW, Vector3 toW, float vehicleWidth = 0f)
        {
            var result = new List<Vector3>();
            toW.y = 0f;
            Vector2Int goalRaw = WorldToTile(toW);
            Vector2Int s = NearestOpen(WorldToTile(fromW));
            Vector2Int g = NearestOpen(goalRaw);
            if (s == g) { result.Add(toW); return result; }

            int n = W * H;
            var gScore = new float[n];
            var f = new float[n];
            var came = new int[n];
            var closed = new bool[n];
            for (int i = 0; i < n; i++) { gScore[i] = float.MaxValue; came[i] = -1; }
            int si = s.x + s.y * W, gi = g.x + g.y * W;
            gScore[si] = 0f;
            f[si] = Heuristic(s, g);
            var open = new List<int> { si };

            while (open.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                    if (f[open[i]] < f[open[best]]) best = i;
                int cur = open[best];
                open[best] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                if (cur == gi) break;
                if (closed[cur]) continue;
                closed[cur] = true;
                int cx = cur % W, cy = cur / W;
                foreach (var d in Dirs)
                {
                    int nx = cx + d.x, ny = cy + d.y;
                    if (IsBlocked(nx, ny)) continue;
                    if (vehicleWidth > 0f && ((ramp[nx, ny] >= 0 && vehicleWidth > T - 0.3f) || Interior(nx, ny))) continue;
                    bool diag = d.x != 0 && d.y != 0;
                    if (diag ? !CanDiag(cx, cy, nx, ny) : !CanStep(cx, cy, nx, ny)) continue;
                    int ni = nx + ny * W;
                    if (closed[ni]) continue;
                    float ng = gScore[cur] + (diag ? 1.4142f : 1f);
                    if (ng < gScore[ni])
                    {
                        gScore[ni] = ng;
                        came[ni] = cur;
                        f[ni] = ng + Heuristic(new Vector2Int(nx, ny), g);
                        open.Add(ni);
                    }
                }
            }

            if (came[gi] == -1) { result.Add(toW); return result; }
            for (int c = gi; c != si && c != -1; c = came[c])
                result.Add(TileToWorld(c % W, c / W));
            result.Reverse();
            if (g == goalRaw) result[result.Count - 1] = toW;
            return result;
        }

        static float Heuristic(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(a.x - b.x), dy = Mathf.Abs(a.y - b.y);
            return Mathf.Max(dx, dy) + 0.4142f * Mathf.Min(dx, dy);
        }

        // ---------------------------------------------------------------- world building

        static readonly Color CrateC = new Color(0.62f, 0.45f, 0.27f);
        static readonly Color[] PlasterTints =
        {
            new Color(0.97f, 0.93f, 0.85f), new Color(0.95f, 0.82f, 0.62f), new Color(1f, 0.98f, 0.94f),
            new Color(0.96f, 0.86f, 0.78f), new Color(0.92f, 0.88f, 0.8f), new Color(0.98f, 0.76f, 0.6f)
        };
        static readonly Color[] SandTints =
        {
            new Color(0.93f, 0.8f, 0.6f), new Color(0.88f, 0.74f, 0.55f), new Color(0.96f, 0.87f, 0.7f),
            new Color(0.85f, 0.72f, 0.56f), new Color(0.98f, 0.9f, 0.76f)
        };
        static readonly Color GlassC = new Color(0.04f, 0.05f, 0.06f);

        float[,] wallH, roofTop;
        Color[,] wallTint;
        System.Random rng;
        Material stoneM, glassM;

        float Rnd() => (float)rng.NextDouble();
        int Hash(int x, int y) { unchecked { int h = x * 73856093 ^ y * 19349663 ^ Name.GetHashCode(); h ^= h >> 13; h *= 0x5bd1e995; return (h ^ (h >> 15)) & 0x7fffffff; } }

        /// <summary>Size vector for a box lying flat against a wall face with the given (axis-aligned) normal.</summary>
        static Vector3 FaceSize(Vector3 n, float w, float h, float d) =>
            Mathf.Abs(n.x) > 0.5f ? new Vector3(d, h, w) : new Vector3(w, h, d);

        static readonly int[] DX = { 1, -1, 0, 0 }, DY = { 0, 0, 1, -1 };

        Material FloorMat(bool terrace) =>
            Look.desert ? (terrace ? Mats.Surface(Surf.Stone, new Color(1f, 0.92f, 0.78f)) : Mats.Surface(Surf.Dirt, new Color(1.12f, 1.02f, 0.86f)))
                        : (terrace ? Mats.Surface(Surf.Cobble, new Color(0.95f, 0.93f, 0.9f)) : Mats.Surface(Surf.Cobble, Color.white));

        void BuildWorld(Transform root)
        {
            BuildMapTexture();
            rng = new System.Random(Name.GetHashCode());
            stoneM = Mats.Surface(Surf.Stone, Look.desert ? new Color(1f, 0.9f, 0.74f) : Color.white);
            glassM = Mats.Lit(GlassC, 0.92f);
            var deco = new GameObject("Decor").transform;
            deco.SetParent(root, false);
            var walls = new GameObject("Walls").transform;
            walls.SetParent(root, false);

            // Street surface with real-scale world UVs.
            var floor = new GameObject("Floor");
            floor.transform.SetParent(root, false);
            var mesh = new Mesh { name = "FloorQuad" };
            float hx = SizeX * 0.5f, hz = SizeZ * 0.5f, cm = Look.desert ? 3.5f : Mats.Meters(Surf.Cobble);
            mesh.vertices = new[] { new Vector3(-hx, 0, -hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, hz), new Vector3(hx, 0, -hz) };
            mesh.uv = new[] { new Vector2(-hx, -hz) / cm, new Vector2(-hx, hz) / cm, new Vector2(hx, hz) / cm, new Vector2(hx, -hz) / cm };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            floor.AddComponent<MeshFilter>().sharedMesh = mesh;
            floor.AddComponent<MeshRenderer>().sharedMaterial = FloorMat(false);
            var fc = floor.AddComponent<BoxCollider>();
            fc.center = new Vector3(0, -0.5f, 0);
            fc.size = new Vector3(SizeX, 1f, SizeZ);

            // Ground beyond the arena.
            Mats.TexBox(deco, "Outskirts", new Vector3(0, -0.06f, 0), new Vector3(800, 0.1f, 800),
                Mats.Surface(Surf.Dirt, Look.desert ? new Color(1.1f, 1f, 0.85f) : new Color(0.95f, 0.92f, 0.88f)), Mats.Meters(Surf.Dirt));

            ComputeHeights();
            BuildBlocks(walls, deco);
            BuildFaces(deco);
            BuildUnderpasses(walls, deco);
            BuildHouses(walls, deco);
            BuildHeliPads(deco);
            BuildBridges(walls, deco);
            BuildRooms(walls, deco);
            BuildTerraces(walls, deco);
            BuildStairs(walls, deco);

            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (prop[x, y] == 1) CrateStack(walls, deco, TileToWorld(x, y), Hash(x, y));
                else if (prop[x, y] == 2) LowWall(walls, deco, x, y);
                else if (prop[x, y] == 3) Tree(walls, deco, x, y);
            }

            Barrels(walls);
            StreetLines(deco);

            BuildBase(root, Team.Red, RedBase);
            BuildBase(root, Team.Blue, BlueBase);

            foreach (var t in new[] { Team.Red, Team.Blue })
            foreach (var sp in Spawns(t))
                Mats.Prim(PrimitiveType.Cylinder, root, "SpawnPad", sp + Vector3.up * 0.02f, new Vector3(1.6f, 0.02f, 1.6f),
                    Mats.Surface(Surf.Stone, Color.Lerp(Color.white, t.Main(), 0.55f)));

            Skyline(deco);

            // Batch the many static decor meshes (only our own readable meshes).
            var batch = new List<GameObject>();
            foreach (var mf in deco.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && (mf.sharedMesh.name == "TexBox" || mf.sharedMesh.name == "Prism")) batch.Add(mf.gameObject);
            StaticBatchingUtility.Combine(batch.ToArray(), deco.gameObject);
            batch.Clear();
            foreach (var mf in walls.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.sharedMesh.name == "TexBox") batch.Add(mf.gameObject);
            StaticBatchingUtility.Combine(batch.ToArray(), walls.gameObject);
        }

        // ---------------------------------------------------------------- buildings

        /// <summary>
        /// Every building tile gets a height from its "lot" (2x2 tiles), so a block reads as a row of houses with
        /// 1-3 storeys. Single-tile-thick walls between two streets stay low (courtyard / garden walls).
        /// </summary>
        void ComputeHeights()
        {
            wallH = new float[W, H];
            roofTop = new float[W, H];
            wallTint = new Color[W, H];
            float scale = Mathf.Lerp(1f, 1.2f, Scale01);
            var tints = Look.desert ? SandTints : PlasterTints;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!wall[x, y]) continue;
                bool border = x == 0 || y == 0 || x == W - 1 || y == H - 1;
                bool openX = !IsWall(x - 1, y) && !IsWall(x + 1, y);
                bool openY = !IsWall(x, y - 1) && !IsWall(x, y + 1);
                int lot = Hash(x / 2 + 101, y / 2 + 37);
                int storeys;
                if (border) storeys = 2 + lot % 2;
                else if (openX || openY) storeys = 1;
                else storeys = 1 + lot % (Look.desert ? 2 : 3) + (lot % 5 == 0 ? 1 : 0);
                if (Look.desert) storeys = Mathf.Min(storeys, 3);
                float h = (1.2f + storeys * 3.1f) * scale;
                if (storeys == 1 && (openX || openY)) h = 3.9f * scale;
                h = Mathf.Max(h, Floor2Top + 0.8f);   // every town building has at least two floors
                // Never lower than a terrace next to it plus a parapet.
                for (int d = 0; d < 4; d++)
                    if (In(x + DX[d], y + DY[d]) && lvl[x + DX[d], y + DY[d]] == 1) h = Mathf.Max(h, LevelH + 3.2f);
                if (room[x, y] >= 0) h = Roof3Y;                      // two floors and a walkable roof
                else if (border) h = Mathf.Max(h, Roof3Y + 2.6f);      // the edge of the map stays out of reach
                wallH[x, y] = h;
                wallTint[x, y] = WallTint(tints[Hash(x / 2 + 7, y / 2 + 3) % tints.Length]);
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!roof[x, y]) continue;
                float top = TunnelH + 2.4f;
                for (int d = 0; d < 4; d++)
                    if (In(x + DX[d], y + DY[d]) && wall[x + DX[d], y + DY[d]]) top = Mathf.Max(top, wallH[x + DX[d], y + DY[d]]);
                roofTop[x, y] = top;
            }
        }

        /// <summary>Greedy rectangles over a tile mask with one key per tile (equal keys merge).</summary>
        List<RectInt> Rects(System.Func<int, int, bool> mask, System.Func<int, int, float> key)
        {
            var used = new bool[W, H];
            var list = new List<RectInt>();
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (used[x, y] || !mask(x, y)) continue;
                float k = key(x, y);
                int x2 = x;
                while (x2 + 1 < W && !used[x2 + 1, y] && mask(x2 + 1, y) && key(x2 + 1, y) == k) x2++;
                int y2 = y;
                bool grow = true;
                while (grow && y2 + 1 < H)
                {
                    for (int i = x; i <= x2; i++)
                        if (used[i, y2 + 1] || !mask(i, y2 + 1) || key(i, y2 + 1) != k) { grow = false; break; }
                    if (grow) y2++;
                }
                for (int j = y; j <= y2; j++) for (int i = x; i <= x2; i++) used[i, j] = true;
                list.Add(new RectInt(x, y, x2 - x + 1, y2 - y + 1));
            }
            return list;
        }

        Vector3 RectCenter(RectInt r) => (TileXZ(r.xMin, r.yMin) + TileXZ(r.xMax - 1, r.yMax - 1)) * 0.5f;

        void BuildBlocks(Transform walls, Transform deco)
        {
            float pm = Mats.Meters(Surf.Plaster);
            foreach (var r in Rects((x, y) => wall[x, y] && room[x, y] < 0, (x, y) => wallH[x, y] * 1000f + (wallTint[x, y].r + wallTint[x, y].g * 7f) + (room[x, y] >= 0 ? 50f : 0f)))
            {
                float h = wallH[r.xMin, r.yMin];
                float y0 = Hollow(r.xMin, r.yMin) ? Floor2Top : 0f;
                Vector3 c = RectCenter(r);
                Vector3 size = new Vector3(r.width * T, h, r.height * T);
                Mats.TexBox(walls, "Building", c + Vector3.up * (y0 + h) * 0.5f, new Vector3(size.x, h - y0, size.z), Mats.Surface(Surf.Plaster, wallTint[r.xMin, r.yMin]), pm, true);
                Roof(deco, r, c, size);
            }
        }

        /// <summary>Gabled terracotta roofs (hill town) or flat roofs with clutter, rooftop rooms and domes (desert).</summary>
        void Roof(Transform deco, RectInt r, Vector3 c, Vector3 size)
        {
            int hash = Hash(r.xMin * 3 + 5, r.yMin * 7 + 1);
            float h = size.y;
            bool low = h < 5f;
            if (!Look.desert && !low && Mathf.Min(r.width, r.height) <= 3 && hash % 4 != 0)
            {
                bool alongX = r.width >= r.height;
                Gable(deco, c + Vector3.up * h, alongX ? size.x : size.z, alongX ? size.z : size.x, alongX, wallTint[r.xMin, r.yMin]);
                if (hash % 3 == 0)
                {
                    // Chimney poking out of the slope.
                    Vector3 cp = c + (alongX ? Vector3.right * size.x * 0.25f : Vector3.forward * size.z * 0.25f) + Vector3.up * (h + 1.2f);
                    Mats.TexBox(deco, "Chimney", cp, new Vector3(0.6f, 2.0f, 0.6f), Mats.Surface(Surf.Plaster, wallTint[r.xMin, r.yMin]), Mats.Meters(Surf.Plaster));
                    Mats.TexBox(deco, "ChimneyCap", cp + Vector3.up * 1.05f, new Vector3(0.8f, 0.12f, 0.8f), Mats.Surface(Surf.Terracotta, Color.white), 2f);
                }
                return;
            }
            if (low) return;
            // Flat roof: rooftop clutter.
            float span = Mathf.Min(size.x, size.z);
            if (Look.desert && span >= T * 1.5f && hash % 3 == 0)
            {
                // A smaller rooftop room set back from the edge.
                Vector3 rs = new Vector3(size.x * 0.45f, 2.6f, size.z * 0.45f);
                Vector3 rc = c + new Vector3(size.x * (((hash >> 3) & 1) == 0 ? -0.2f : 0.2f), h + 1.3f, size.z * (((hash >> 4) & 1) == 0 ? -0.2f : 0.2f));
                Mats.TexBox(deco, "RoofRoom", rc, rs, Mats.Surface(Surf.Plaster, wallTint[r.xMin, r.yMin]), Mats.Meters(Surf.Plaster));
                Mats.TexBox(deco, "RoofRoomCap", rc + Vector3.up * 1.36f, rs + new Vector3(0.2f, -2.48f, 0.2f), stoneM, 1.5f);
                if (hash % 4 == 1)
                {
                    float rr = Mathf.Min(rs.x, rs.z) * 0.42f;
                    Mats.Prim(PrimitiveType.Sphere, deco, "Dome", rc + Vector3.up * 1.4f, new Vector3(rr * 2f, rr * 1.7f, rr * 2f),
                        Mats.Surface(Surf.Plaster, (hash & 32) == 0 ? new Color(0.98f, 0.96f, 0.92f) : new Color(0.45f, 0.62f, 0.7f), 1f, new Vector2(2f, 1f)));
                }
            }
            else if (hash % 4 == 1)
                Mats.Cyl(deco, "Tank", c + Vector3.up * (h + 0.9f), 1.3f, 1.5f, Surf.PaintedMetal, new Color(0.86f, 0.86f, 0.82f));
            else if (hash % 4 == 2)
            {
                Mats.TexBox(deco, "Vent", c + new Vector3(size.x * 0.2f, h + 0.45f, -size.z * 0.15f), new Vector3(1.1f, 0.9f, 0.8f), Mats.Surface(Surf.Metal, new Color(0.8f, 0.8f, 0.78f)), 0.5f);
                Mats.TexBox(deco, "Vent", c + new Vector3(-size.x * 0.15f, h + 0.35f, size.z * 0.2f), new Vector3(0.7f, 0.7f, 0.7f), Mats.Surface(Surf.Metal, new Color(0.75f, 0.75f, 0.72f)), 0.5f);
            }
        }

        /// <summary>A closed gabled roof (slopes + gable ends + eave soffits) as one mesh with two materials.</summary>
        void Gable(Transform deco, Vector3 baseC, float length, float width, bool alongX, Color wallC)
        {
            const float pitch = 26f, over = 0.35f, endOver = 0.15f;
            float half = width * 0.5f, rise = Mathf.Tan(pitch * Mathf.Deg2Rad) * half;
            float L = length * 0.5f + endOver, hw = half + over, eave = -over * Mathf.Tan(pitch * Mathf.Deg2Rad);
            float slope = Mathf.Sqrt(hw * hw + (rise - eave) * (rise - eave));
            float rm = Mats.Meters(Surf.Terracotta), pm = Mats.Meters(Surf.Plaster);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tiles = new List<int>(); var plaster = new List<int>();
            void Quad(List<int> tris, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(cc); v.Add(d); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            // Slopes (+z side and -z side), local ridge along X.
            Quad(tiles, new Vector3(-L, eave, hw), new Vector3(-L, rise, 0), new Vector3(L, rise, 0), new Vector3(L, eave, hw),
                new Vector2(-L / rm, 0), new Vector2(-L / rm, slope / rm), new Vector2(L / rm, slope / rm), new Vector2(L / rm, 0));
            Quad(tiles, new Vector3(L, eave, -hw), new Vector3(L, rise, 0), new Vector3(-L, rise, 0), new Vector3(-L, eave, -hw),
                new Vector2(L / rm, 0), new Vector2(L / rm, slope / rm), new Vector2(-L / rm, slope / rm), new Vector2(-L / rm, 0));
            // Eave soffits (seen from the street).
            Quad(plaster, new Vector3(-L, eave, hw), new Vector3(L, eave, hw), new Vector3(L, eave, -hw), new Vector3(-L, eave, -hw),
                new Vector2(-L / pm, hw / pm), new Vector2(L / pm, hw / pm), new Vector2(L / pm, -hw / pm), new Vector2(-L / pm, -hw / pm));
            // Gable ends.
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * (length * 0.5f + 0.01f);
                int i = v.Count;
                v.Add(new Vector3(x, eave, -hw)); v.Add(new Vector3(x, rise, 0)); v.Add(new Vector3(x, eave, hw));
                uv.Add(new Vector2(-hw / pm, 0)); uv.Add(new Vector2(0, (rise - eave) / pm)); uv.Add(new Vector2(hw / pm, 0));
                if (s > 0) plaster.AddRange(new[] { i, i + 1, i + 2 }); else plaster.AddRange(new[] { i + 2, i + 1, i });
            }
            var m = new Mesh { name = "Prism" };
            m.SetVertices(v); m.SetUVs(0, uv);
            m.subMeshCount = 2;
            m.SetTriangles(tiles, 0); m.SetTriangles(plaster, 1);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            var go = new GameObject("Roof");
            go.transform.SetParent(deco, false);
            go.transform.localPosition = baseC;
            if (!alongX) go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mats.Surface(Surf.Terracotta, Color.white), Mats.Surface(Surf.Plaster, wallC) };
            Mats.TexBox(deco, "Ridge", baseC + Vector3.up * (rise + 0.05f), alongX ? new Vector3(length + 0.4f, 0.2f, 0.34f) : new Vector3(0.34f, 0.2f, length + 0.4f),
                Mats.Surface(Surf.Terracotta, new Color(0.9f, 0.85f, 0.8f)), rm);
        }

        /// <summary>Plinths, copings, doors, windows, balconies and lamps on every exposed building face.</summary>
        void BuildFaces(Transform deco)
        {
            var plinth = Mats.Surface(Surf.Stone, Look.desert ? new Color(0.92f, 0.8f, 0.62f) : new Color(0.85f, 0.8f, 0.74f));
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!wall[x, y]) continue;
                float h = wallH[x, y];
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (!In(nx, ny)) continue;
                    float nTop = wall[nx, ny] ? wallH[nx, ny] : roof[nx, ny] ? roofTop[nx, ny] : bld[nx, ny] != 0 ? RoofY : 0f;
                    if (nTop >= h - 0.3f) continue;
                    Vector3 c = TileXZ(x, y), n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 face = c + n * T * 0.5f;
                    // Coping along the top edge.
                    Mats.TexBox(deco, "Coping", face + Vector3.up * (h + 0.08f) - n * 0.06f, FaceSize(n, T + 0.12f, 0.2f, 0.3f), stoneM, 1.5f);
                    if (wall[nx, ny] || bld[nx, ny] != 0) continue;
                    float baseY = ramp[nx, ny] >= 0 ? 0f : lvl[nx, ny] * LevelH;
                    bool hollow = Hollow(x, y);
                    if (!hollow || baseY > 0f || ramp[nx, ny] >= 0)
                        Mats.TexBox(deco, "Plinth", face + Vector3.up * (baseY + 0.45f) + n * 0.04f, FaceSize(n, T, 0.9f, 0.08f), plinth, 1.5f);
                    if (roof[nx, ny] || ramp[nx, ny] >= 0) continue;
                    Facade(deco, x, y, face, n, baseY, h, hollow);
                }
            }
        }

        /// <param name="hollow">The ground floor is a real room: no painted-on door or lamp, windows only above it.</param>
        void Facade(Transform deco, int x, int y, Vector3 face, Vector3 n, float baseY, float h, bool hollow = false)
        {
            Vector3 along = Vector3.Cross(Vector3.up, n);
            int hash = Hash(x * 7 + (int)(n.x * 3), y * 5 + (int)(n.z * 3));
            Team side = x < W / 2 ? Team.Red : Team.Blue;
            Color shutterC = Look.desert
                ? ((hash & 3) == 0 ? new Color(0.25f, 0.45f, 0.58f) : (hash & 3) == 1 ? new Color(0.3f, 0.5f, 0.45f) : new Color(0.55f, 0.4f, 0.28f))
                : (side == Team.Red ? new Color(0.62f, 0.2f, 0.15f) : new Color(0.2f, 0.42f, 0.55f));
            if (!Look.desert && (hash & 7) == 3) shutterC = new Color(0.3f, 0.46f, 0.32f);
            float avail = h - baseY;
            bool border = x == 0 || y == 0 || x == W - 1 || y == H - 1;

            // Ground floor: doors and gates.
            bool door = !hollow && avail > 3.2f && ((border && (hash % 3) == 0) || (!border && (hash % 5) == 0));
            if (door)
            {
                float off = ((hash >> 4) & 1) == 0 ? -T * 0.2f : T * 0.2f;
                Vector3 dp = face + along * off + Vector3.up * baseY;
                Mats.TexBox(deco, "DoorFrameL", dp - along * 0.78f + Vector3.up * 1.3f + n * 0.06f, FaceSize(n, 0.18f, 2.6f, 0.12f), stoneM, 1.5f);
                Mats.TexBox(deco, "DoorFrameR", dp + along * 0.78f + Vector3.up * 1.3f + n * 0.06f, FaceSize(n, 0.18f, 2.6f, 0.12f), stoneM, 1.5f);
                Mats.TexBox(deco, "DoorLintel", dp + Vector3.up * 2.68f + n * 0.06f, FaceSize(n, 1.74f, 0.2f, 0.14f), stoneM, 1.5f);
                var doorC = ((hash >> 6) & 1) == 0 ? new Color(0.55f, 0.42f, 0.3f) : shutterC * 0.9f;
                Mats.TexBox(deco, "Door", dp + Vector3.up * 1.25f + n * 0.03f, FaceSize(n, 1.4f, 2.5f, 0.06f), Mats.Surface(Surf.Wood, doorC), 1.2f);
                Mats.TexBox(deco, "Step", dp + Vector3.up * 0.06f + n * 0.25f, FaceSize(n, 1.8f, 0.12f, 0.5f), stoneM, 1.5f);
                if (avail > 4.2f && ((hash >> 8) % (Look.desert ? 2 : 3)) == 0)
                {
                    Color fc = Look.desert
                        ? (((hash >> 9) & 1) == 0 ? new Color(0.85f, 0.78f, 0.62f) : new Color(0.7f, 0.32f, 0.22f))
                        : (side == Team.Red ? new Color(0.75f, 0.3f, 0.22f) : new Color(0.25f, 0.45f, 0.65f));
                    var rot = Quaternion.LookRotation(n) * Quaternion.Euler(22f, 0f, 0f);
                    Mats.TexBox(deco, "Awning", dp + Vector3.up * 3.05f + n * 0.5f, new Vector3(2.3f, 0.04f, 1.1f), Mats.Surface(Surf.Fabric, fc), 0.6f, false, false, rot);
                }
            }

            // Upper floor windows, one row per storey.
            int count = T >= 5.5f ? 2 : 1;
            int row = 0;
            for (float wy = hollow ? Mathf.Max(baseY + 3.7f, Floor2Top + 1.9f) : baseY + 3.7f; wy < h - 1.0f; wy += 3.1f, row++)
            for (int i = 0; i < count; i++)
            {
                float off = count == 1 ? 0f : (i == 0 ? -T * 0.25f : T * 0.25f);
                Vector3 wp = face + along * off + Vector3.up * wy;
                int style = (hash >> (10 + i + row * 2)) & 3;
                Window(deco, wp, n, along, shutterC, stoneM, glassM, Look.desert && style == 3 ? 1 : style);
                if (!Look.desert && row == 0 && ((hash >> (14 + i)) % 4) == 0) Balcony(deco, wp, n, along);
            }
            // Wall lamp now and then.
            if (!hollow && (hash % 7) == 2 && avail > 3.5f)
            {
                Vector3 lp = face + along * (T * 0.35f) + Vector3.up * (baseY + 2.6f);
                Mats.TexBox(deco, "LampArm", lp + n * 0.18f, FaceSize(n, 0.05f, 0.05f, 0.36f), Mats.Surface(Surf.Metal, Color.white), 0.5f);
                Mats.TexBox(deco, "Lamp", lp + n * 0.36f - Vector3.up * 0.15f, new Vector3(0.18f, 0.3f, 0.18f), Mats.Lit(new Color(0.95f, 0.9f, 0.7f), 0.8f), 1f);
            }
        }

        void Window(Transform deco, Vector3 wp, Vector3 n, Vector3 along, Color shutterC, Material stone, Material glass, int style)
        {
            const float ww = 0.95f, wh = 1.35f;
            Mats.TexBox(deco, "Glass", wp + n * 0.015f, FaceSize(n, ww, wh, 0.03f), glass, 1f);
            Mats.TexBox(deco, "Mullion", wp + n * 0.03f, FaceSize(n, 0.05f, wh, 0.04f), Mats.Surface(Surf.Wood, new Color(0.9f, 0.88f, 0.82f)), 1.2f);
            Mats.TexBox(deco, "FrameT", wp + Vector3.up * (wh * 0.5f + 0.07f) + n * 0.05f, FaceSize(n, ww + 0.3f, 0.14f, 0.1f), stone, 1.5f);
            Mats.TexBox(deco, "Sill", wp - Vector3.up * (wh * 0.5f + 0.06f) + n * 0.08f, FaceSize(n, ww + 0.36f, 0.1f, 0.18f), stone, 1.5f);
            Mats.TexBox(deco, "FrameL", wp - along * (ww * 0.5f + 0.07f) + n * 0.05f, FaceSize(n, 0.14f, wh, 0.1f), stone, 1.5f);
            Mats.TexBox(deco, "FrameR", wp + along * (ww * 0.5f + 0.07f) + n * 0.05f, FaceSize(n, 0.14f, wh, 0.1f), stone, 1.5f);
            if (style == 0) return;   // bare window
            var wood = Mats.Surface(Surf.Wood, shutterC);
            if (style == 3)
            {
                Mats.TexBox(deco, "ShutterC", wp + n * 0.05f, FaceSize(n, ww, wh, 0.04f), wood, 0.3f);
                return;
            }
            float sw = ww * 0.5f;
            Mats.TexBox(deco, "ShutterL", wp - along * (ww * 0.5f + 0.14f + sw * 0.5f) + n * 0.03f, FaceSize(n, sw, wh, 0.04f), wood, 0.3f);
            Mats.TexBox(deco, "ShutterR", wp + along * (ww * 0.5f + 0.14f + sw * 0.5f) + n * 0.03f, FaceSize(n, sw, wh, 0.04f), wood, 0.3f);
        }

        void Balcony(Transform deco, Vector3 wp, Vector3 n, Vector3 along)
        {
            var iron = Mats.Surface(Surf.PaintedMetal, new Color(0.16f, 0.17f, 0.17f));
            Vector3 b = wp - Vector3.up * 0.8f;
            Mats.TexBox(deco, "BalconySlab", b + n * 0.4f, FaceSize(n, 1.8f, 0.12f, 0.8f), stoneM, 1.5f);
            Mats.TexBox(deco, "BalconyRail", b + n * 0.76f + Vector3.up * 0.95f, FaceSize(n, 1.8f, 0.05f, 0.05f), iron, 0.5f);
            for (int s = -1; s <= 1; s += 2)
                Mats.TexBox(deco, "BalconySide", b + n * 0.4f + along * s * 0.88f + Vector3.up * 0.95f, FaceSize(n, 0.05f, 0.05f, 0.75f), iron, 0.5f);
            for (int k = 0; k <= 8; k++)
            {
                Vector3 bp = b + n * 0.76f + along * (-0.88f + k * 0.22f) + Vector3.up * 0.5f;
                Mats.TexBox(deco, "Baluster", bp, new Vector3(0.03f, 0.9f, 0.03f), iron, 0.5f);
            }
        }

        // ---------------------------------------------------------------- underpasses, terraces, stairs

        void BuildUnderpasses(Transform walls, Transform deco)
        {
            float pm = Mats.Meters(Surf.Plaster);
            var soffit = Mats.Surface(Surf.Wood, new Color(0.55f, 0.42f, 0.32f));
            foreach (var r in Rects((x, y) => roof[x, y], (x, y) => roofTop[x, y]))
            {
                float top = roofTop[r.xMin, r.yMin];
                Vector3 c = RectCenter(r);
                Vector3 size = new Vector3(r.width * T, top - TunnelH, r.height * T);
                Color tint = WallTint((Look.desert ? SandTints : PlasterTints)[Hash(r.xMin, r.yMin) % 5]);
                Mats.TexBox(walls, "Overpass", c + Vector3.up * (TunnelH + size.y * 0.5f), size, Mats.Surface(Surf.Plaster, tint), pm, true);
                // Timber ceiling with beams.
                Mats.TexBox(deco, "Ceiling", c + Vector3.up * (TunnelH - 0.04f), new Vector3(size.x - 0.02f, 0.08f, size.z - 0.02f), soffit, 1.2f);
                bool beamsX = r.width < r.height;
                int beams = Mathf.RoundToInt((beamsX ? size.z : size.x) / 1.2f);
                for (int b = 0; b < beams; b++)
                {
                    float t = (b + 0.5f) / beams - 0.5f;
                    Vector3 bp = c + Vector3.up * (TunnelH - 0.16f) + (beamsX ? Vector3.forward * t * size.z : Vector3.right * t * size.x);
                    Mats.TexBox(deco, "Beam", bp, beamsX ? new Vector3(size.x - 0.05f, 0.18f, 0.16f) : new Vector3(0.16f, 0.18f, size.z - 0.05f), soffit, 1.2f);
                }
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!roof[x, y]) continue;
                Vector3 c = TileXZ(x, y);
                // Hanging lantern.
                Mats.TexBox(deco, "Lantern", c + Vector3.up * (TunnelH - 0.55f), new Vector3(0.22f, 0.32f, 0.22f), Mats.Lit(new Color(1f, 0.88f, 0.6f), 0.8f), 1f);
                Mats.TexBox(deco, "LanternRod", c + Vector3.up * (TunnelH - 0.3f), new Vector3(0.03f, 0.3f, 0.03f), Mats.Surface(Surf.Metal, Color.white), 0.5f);
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (!In(nx, ny) || wall[nx, ny] || roof[nx, ny]) continue;
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 face = c + n * T * 0.5f;
                    // Stone lintel over the opening and coping on top.
                    Mats.TexBox(deco, "Lintel", face + Vector3.up * (TunnelH + 0.2f) + n * 0.05f, FaceSize(n, T + 0.1f, 0.45f, 0.2f), stoneM, 1.5f);
                    Mats.TexBox(deco, "Coping", face + Vector3.up * (roofTop[x, y] + 0.08f) - n * 0.06f, FaceSize(n, T + 0.12f, 0.2f, 0.3f), stoneM, 1.5f);
                }
            }
            // Columns where the roof edge is not carried by a building (arcades).
            for (int j = 0; j <= H; j++)
            for (int i = 0; i <= W; i++)
            {
                if (!post[i, j]) continue;
                Vector3 p = CornerXZ(i, j);
                Mats.TexBox(walls, "Column", p + Vector3.up * TunnelH * 0.5f, new Vector3(0.5f, TunnelH, 0.5f), stoneM, 1.5f, true);
                Mats.TexBox(deco, "ColumnBase", p + Vector3.up * 0.15f, new Vector3(0.7f, 0.3f, 0.7f), stoneM, 1.5f);
                Mats.TexBox(deco, "ColumnCap", p + Vector3.up * (TunnelH - 0.12f), new Vector3(0.7f, 0.24f, 0.7f), stoneM, 1.5f);
            }
        }

        void BuildTerraces(Transform walls, Transform deco)
        {
            var retaining = Mats.Surface(Surf.Stone, Look.desert ? new Color(0.95f, 0.84f, 0.66f) : new Color(0.92f, 0.88f, 0.82f));
            var top = FloorMat(true);
            foreach (var r in Rects((x, y) => lvl[x, y] == 1 && ramp[x, y] < 0, (x, y) => 1f))
            {
                Vector3 c = RectCenter(r);
                Vector3 size = new Vector3(r.width * T, LevelH, r.height * T);
                Mats.TexBox(walls, "Terrace", c + Vector3.up * LevelH * 0.5f, size, retaining, 1.5f, true);
                Mats.TexBox(deco, "TerraceTop", c + Vector3.up * (LevelH - 0.02f), new Vector3(size.x - 0.01f, 0.05f, size.z - 0.01f), top, Look.desert ? 1.5f : Mats.Meters(Surf.Cobble));
            }
            // Kerb stones along open edges (the drop you can hop down from).
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (lvl[x, y] != 1 || ramp[x, y] >= 0) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (!In(nx, ny) || wall[nx, ny] || lvl[nx, ny] == 1 || ramp[nx, ny] >= 0) continue;
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 edge = TileXZ(x, y) + n * (T * 0.5f - 0.15f);
                    Mats.TexBox(deco, "Kerb", edge + Vector3.up * (LevelH + 0.05f), FaceSize(n, T, 0.1f, 0.3f), stoneM, 1.5f);
                }
            }
        }

        void BuildStairs(Transform walls, Transform deco)
        {
            int steps = Mathf.Max(6, Mathf.RoundToInt(LevelH / 0.19f));
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (ramp[x, y] < 0) continue;
                Vector3 c = TileXZ(x, y), d = GridToWorldDir(RampDir(ramp[x, y]));
                bool alongX = Mathf.Abs(d.x) > 0.5f;
                for (int i = 0; i < steps; i++)
                {
                    float topY = (i + 1) * LevelH / steps;
                    Vector3 sp = c + d * (-T * 0.5f + (i + 0.5f) * T / steps) + Vector3.up * topY * 0.5f;
                    Vector3 size = alongX ? new Vector3(T / steps + 0.01f, topY, T) : new Vector3(T, topY, T / steps + 0.01f);
                    Mats.TexBox(deco, "Step", sp, size, stoneM, 1.5f);
                }
                // One smooth wedge collider so bodies and vehicles glide up.
                var go = new GameObject("StairRamp");
                go.transform.SetParent(walls, false);
                go.transform.localPosition = c;
                go.transform.localRotation = Quaternion.LookRotation(d);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = WedgeMesh();
                mc.convex = true;
                // Side rails where the stairs are open to a drop.
                var iron = Mats.Surface(Surf.PaintedMetal, new Color(0.16f, 0.17f, 0.17f));
                Vector3 side = Vector3.Cross(Vector3.up, d);
                for (int s = -1; s <= 1; s += 2)
                {
                    var sv = new Vector2Int(Mathf.RoundToInt(side.x * s), -Mathf.RoundToInt(side.z * s));
                    int sx = x + sv.x, sy = y + sv.y;
                    if (!In(sx, sy) || wall[sx, sy] || ramp[sx, sy] == ramp[x, y]) continue;
                    Vector3 rp = c + side * s * (T * 0.5f - 0.08f) + Vector3.up * (LevelH * 0.5f + 0.95f);
                    float ang = Mathf.Atan2(LevelH, T) * Mathf.Rad2Deg;
                    Mats.TexBox(deco, "StairRail", rp, new Vector3(0.05f, 0.05f, Mathf.Sqrt(T * T + LevelH * LevelH)), iron, 0.5f, false, false,
                        Quaternion.LookRotation(d) * Quaternion.Euler(-ang, 0f, 0f));
                    for (int k = 0; k <= 2; k++)
                    {
                        float t = k / 2f - 0.5f;
                        Vector3 pp = c + side * s * (T * 0.5f - 0.08f) + d * t * (T - 0.2f);
                        float floorY = LevelH * (t + 0.5f);
                        Mats.TexBox(deco, "StairPost", pp + Vector3.up * (floorY + 0.5f), new Vector3(0.05f, 1f, 0.05f), iron, 0.5f);
                    }
                }
            }
        }

        Mesh wedge; float wedgeT;
        Mesh WedgeMesh()
        {
            if (wedge != null && wedgeT == T) return wedge;
            float h = T * 0.5f;
            wedge = new Mesh { name = "Wedge" };
            wedge.vertices = new[]
            {
                new Vector3(-h, 0, -h), new Vector3(h, 0, -h), new Vector3(h, 0, h), new Vector3(-h, 0, h),
                new Vector3(-h, LevelH, h), new Vector3(h, LevelH, h),
            };
            wedge.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 5, 0, 5, 4, 3, 4, 5, 3, 5, 2, 0, 4, 3, 1, 2, 5 };
            wedge.RecalculateNormals();
            wedge.RecalculateBounds();
            wedgeT = T;
            return wedge;
        }

        // ---------------------------------------------------------------- houses, roofs, ladders

        /// <summary>Point every 'L' tile at the roof it leans on and register all climbable ladders.</summary>
        void ResolveLadders()
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (bld[x, y] == 3)
                    Ladders.Add(new Ladder { bottom = TileXZ(x, y), inward = Vector3.forward, top = RoofY, hatch = true });
                if (ladderDir[x, y] < 0) continue;
                ladderDir[x, y] = -1;
                for (int d = 0; d < 4; d++)
                {
                    if (!RoofTile(x + DX[d], y + DY[d])) continue;
                    ladderDir[x, y] = (sbyte)d;
                    Vector3 n = GridToWorldDir(new Vector2Int(-DX[d], -DY[d]));   // wall face normal, toward the ladder tile
                    Vector3 face = TileXZ(x + DX[d], y + DY[d]) + n * T * 0.5f;
                    Ladders.Add(new Ladder { bottom = face, inward = -n, top = RoofY, hatch = false });
                    break;
                }
            }
        }

        /// <summary>A rooftop helipad: where the helicopter parks, and the ladder that climbs to it.</summary>
        public struct HeliPad { public Vector3 pos; public float yaw; public Team team; public Ladder ladder; public RectInt roof; }
        public readonly List<HeliPad> HeliPads = new List<HeliPad>();

        /// <summary>
        /// Each team gets a helicopter on the walkable low roof ('n') with a ladder that is closest to its base,
        /// on its own half. The pad sits along the roof's long axis.
        /// </summary>
        void ComputeHeliPads()
        {
            foreach (var team in new[] { Team.Red, Team.Blue })
            {
                bool left = team == Team.Red;
                Vector3 home = Base(team);
                float best = float.MaxValue;
                HeliPad pick = default;
                bool found = false;
                foreach (var r in Rects((x, y) => bld[x, y] == 4 && (x < W / 2) == left, (x, y) => 0f))
                {
                    // A ladder against this roof?
                    Ladder lad = default;
                    bool has = false;
                    for (int y = r.yMin; y < r.yMax && !has; y++)
                    for (int x = r.xMin; x < r.xMax && !has; x++)
                        for (int d = 0; d < 4 && !has; d++)
                            if (LadderFace(x, y, d))
                            {
                                Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                                Vector3 face = TileXZ(x, y) + n * T * 0.5f;
                                foreach (var l in Ladders)
                                    if (!l.hatch && (l.bottom - face).sqrMagnitude < 0.1f) { lad = l; has = true; break; }
                            }
                    if (!has) continue;
                    Vector3 c = RectCenter(r);
                    float score = Vector3.Distance(c, home) - Mathf.Max(r.width, r.height) * T * 0.5f;
                    if (score >= best) continue;
                    best = score;
                    found = true;
                    pick = new HeliPad
                    {
                        pos = c + Vector3.up * (RoofY + 0.02f),
                        yaw = r.width >= r.height ? (left ? 90f : -90f) : (left ? 0f : 180f),
                        team = team, ladder = lad, roof = r
                    };
                }
                if (!found) continue;
                HeliPads.Add(pick);
                VehicleSpawns.Add(new VehicleSpawn { pos = pick.pos, type = VehicleType.Heli, team = team, yaw = pick.yaw });
            }
        }

        // Upper-floor doorways: onto a helipad roof (or a walkway to it) and onto balconies.
        byte[,] upDoorMask, balconyMask;
        /// <summary>A plank walkway at first-floor height over a street tile: from a helipad roof (behind it, against d) to a building (ahead, along d).</summary>
        public struct Bridge { public Vector2Int street; public int d, len; }
        public readonly List<Bridge> Bridges = new List<Bridge>();

        bool BridgeStreet(int x, int y) { return BridgeOf(x, y, out _); }
        bool BridgeOf(int x, int y, out Bridge found)
        {
            foreach (var b in Bridges)
                for (int k = 0; k < b.len; k++)
                    if (b.street.x + DX[b.d] * k == x && b.street.y + DY[b.d] * k == y) { found = b; return true; }
            found = default;
            return false;
        }
        bool BridgeFace(int px, int py, int d) { foreach (var b in Bridges) if (b.d == d && b.street.x - DX[d] == px && b.street.y - DY[d] == py) return true; return false; }

        /// <summary>
        /// Buildings next to a helipad roof get upper-floor doorways straight onto it; the nearest building one street
        /// away gets a doorway and a walkway across. Elsewhere some upper-floor walls open onto balconies.
        /// </summary>
        void ComputeUpperDoors()
        {
            upDoorMask = new byte[W, H];
            balconyMask = new byte[W, H];
            foreach (var pad in HeliPads)
            {
                var r = pad.roof;
                float best = float.MaxValue;
                Bridge pick = default;
                int bx = -1, by = -1;
                for (int y = r.yMin; y < r.yMax; y++)
                for (int x = r.xMin; x < r.xMax; x++)
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + DX[d], ny = y + DY[d];
                        if (Hollow(nx, ny)) { upDoorMask[nx, ny] |= (byte)(1 << (d ^ 1)); continue; }
                        // A walkway over one or two street tiles to the nearest building.
                        for (int len = 1; len <= 2; len++)
                        {
                            int sx = nx + DX[d] * (len - 1), sy = ny + DY[d] * (len - 1);
                            if (!In(sx, sy) || wall[sx, sy] || bld[sx, sy] != 0 || roof[sx, sy] || ramp[sx, sy] >= 0 || lvl[sx, sy] != 0 ||
                                ladderDir[sx, sy] >= 0 || prop[sx, sy] == 3) break;
                            int fx = sx + DX[d], fy = sy + DY[d];
                            if (!Hollow(fx, fy)) continue;
                            float dist = len * 100f + Vector3.Distance(TileXZ(nx, ny), new Vector3(pad.pos.x, 0f, pad.pos.z)) + d * 0.01f;
                            if (dist < best)
                            {
                                best = dist;
                                pick = new Bridge { street = new Vector2Int(nx, ny), d = d, len = len };
                                bx = fx; by = fy;
                            }
                            break;
                        }
                    }
                if (bx >= 0)
                {
                    Bridges.Add(pick);
                    upDoorMask[bx, by] |= (byte)(1 << (pick.d ^ 1));
                }
            }
            int half = W / 2;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Hollow(x, y)) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (((upDoorMask[x, y] >> d) & 1) != 0) continue;
                    if (!RoomOpening(nx, ny, false) || roof[nx, ny] || prop[nx, ny] == 3 || BridgeStreet(nx, ny)) continue;
                    // Decide on the left half's coordinates so both halves match.
                    int cx = x, cy = y, cd = d;
                    if (x >= half) { cx = W - 1 - x; cy = rotSym ? H - 1 - y : y; cd = d < 2 ? d ^ 1 : (rotSym ? d ^ 1 : d); }
                    if (Hash(cx * 17 + cd * 5 + 3, cy * 23 + cd) % 6 == 0) balconyMask[x, y] |= (byte)(1 << d);
                }
            }
        }

        /// <summary>Probe helper: every upper-floor exit as (start, walking direction, kind).</summary>
        public List<(Vector3 from, Vector3 dir, string kind)> UpperExits()
        {
            var list = new List<(Vector3, Vector3, string)>();
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Hollow(x, y)) continue;
                for (int d = 0; d < 4; d++)
                {
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 c = TileXZ(x, y) + Vector3.up * (RoofY + 0.1f);
                    if (((balconyMask[x, y] >> d) & 1) != 0) list.Add((c + n * (T * 0.5f - 0.5f), n, "balcony"));
                    else if (((upDoorMask[x, y] >> d) & 1) != 0)
                    {
                        int nx = x + DX[d], ny = y + DY[d];
                        Bridge br = default;
                        bool bridge = In(nx, ny) && BridgeOf(nx, ny, out br);
                        Vector3 from = bridge ? TileXZ(nx, ny) + n * (T * (br.len - 0.5f) + 0.7f) : TileXZ(x, y) + n * (T * 0.5f + 0.8f);
                        list.Add((from + Vector3.up * (RoofY + 0.1f), -n, bridge ? "bridge" : "pad"));
                    }
                }
            }
            return list;
        }

        static GameObject ColliderOnly(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Iron railing along a run: top and bottom rails, balusters, and a collider so nobody walks through.</summary>
        void Railing(Transform walls, Transform deco, Vector3 a, Vector3 b, Material iron)
        {
            Vector3 mid = (a + b) * 0.5f, run = b - a;
            float len = run.magnitude;
            bool alongX = Mathf.Abs(run.x) > Mathf.Abs(run.z);
            Vector3 sz(float h, float t) => alongX ? new Vector3(len, h, t) : new Vector3(t, h, len);
            Mats.TexBox(deco, "RailTop", mid + Vector3.up * 1.0f, sz(0.06f, 0.08f), iron, 0.5f);
            Mats.TexBox(deco, "RailLow", mid + Vector3.up * 0.12f, sz(0.04f, 0.05f), iron, 0.5f);
            int posts = Mathf.Max(2, Mathf.RoundToInt(len / 0.22f));
            for (int i = 0; i <= posts; i++)
                Mats.TexBox(deco, "Baluster", Vector3.Lerp(a, b, i / (float)posts) + Vector3.up * 0.55f, new Vector3(0.035f, 0.9f, 0.035f), iron, 0.5f);
            ColliderOnly(walls, "RailCollider", mid + Vector3.up * 0.55f, sz(1.1f, 0.12f));
        }

        /// <summary>A walk-out balcony on an upper-floor doorway: stone slab on brackets with railings.</summary>
        void UsableBalcony(Transform walls, Transform deco, Vector3 c, Vector3 n, Vector3 along, Material iron)
        {
            float w = Mathf.Min(2.4f, T - 0.4f), dep = 1.2f;
            Vector3 face = c + n * T * 0.5f + Vector3.up * RoofY;
            Mats.TexBox(walls, "BalconySlab", face + n * (dep * 0.5f) + Vector3.down * 0.1f, FaceSize(n, w, 0.2f, dep), stoneM, 1.5f, true);
            for (int s = -1; s <= 1; s += 2)
                Mats.TexBox(deco, "Corbel", face + along * s * (w * 0.38f) + n * 0.3f + Vector3.down * 0.42f, FaceSize(n, 0.18f, 0.5f, 0.55f), stoneM, 1.5f);
            Vector3 fl = face + n * (dep - 0.05f) - along * (w * 0.5f), fr = face + n * (dep - 0.05f) + along * (w * 0.5f);
            Railing(walls, deco, fl, fr, iron);
            Railing(walls, deco, face - along * (w * 0.5f) + n * 0.02f, fl, iron);
            Railing(walls, deco, face + along * (w * 0.5f) + n * 0.02f, fr, iron);
        }

        /// <summary>Plank walkways from helipad roofs across a street to a building's upper floor.</summary>
        void BuildBridges(Transform walls, Transform deco)
        {
            var plank = Mats.Surface(Surf.Wood, new Color(0.62f, 0.48f, 0.34f));
            var iron = Mats.Surface(Surf.PaintedMetal, new Color(0.18f, 0.19f, 0.19f));
            const float w = 1.6f;
            foreach (var b in Bridges)
            {
                Vector3 n = GridToWorldDir(new Vector2Int(DX[b.d], DY[b.d]));
                Vector3 c = TileXZ(b.street.x, b.street.y) + n * (T * (b.len - 1) * 0.5f);
                Vector3 along = Vector3.Cross(Vector3.up, n);
                float len = T * b.len + 0.5f;
                Mats.TexBox(walls, "Walkway", c + Vector3.up * (RoofY - 0.08f), FaceSize(n, w, 0.16f, len), plank, 1.2f, true);
                for (int s = -1; s <= 1; s += 2)
                {
                    Mats.TexBox(deco, "WalkwayBeam", c + along * s * (w * 0.45f) + Vector3.up * (RoofY - 0.26f), FaceSize(n, 0.14f, 0.22f, len), plank, 1.2f);
                    Vector3 a = c + along * s * (w * 0.5f) - n * (T * b.len * 0.5f) + Vector3.up * RoofY;
                    Railing(walls, deco, a, a + n * T * b.len, iron);
                }
            }
        }

        /// <summary>Painted pad: a pale disc with an H, plus a windsock pole.</summary>
        void BuildHeliPads(Transform deco)
        {
            var paint = Mats.Lit(new Color(0.92f, 0.9f, 0.84f), 0.2f);
            var mark = Mats.Lit(new Color(0.95f, 0.78f, 0.2f), 0.2f);
            foreach (var p in HeliPads)
            {
                float r = Mathf.Min(Mathf.Min(p.roof.width, p.roof.height) * T * 0.5f - 0.35f, 2.4f);
                Mats.Prim(PrimitiveType.Cylinder, deco, "HeliPad", p.pos + Vector3.up * 0.005f, new Vector3(r * 2f, 0.004f, r * 2f), paint);
                var rot = Quaternion.Euler(0f, p.yaw, 0f);
                float hs = r * 0.55f;
                Mats.TexBox(deco, "PadH", p.pos + rot * new Vector3(-hs * 0.55f, 0.02f, 0f), new Vector3(0.22f, 0.01f, hs * 1.6f), mark, 1f, false, false, rot);
                Mats.TexBox(deco, "PadH", p.pos + rot * new Vector3(hs * 0.55f, 0.02f, 0f), new Vector3(0.22f, 0.01f, hs * 1.6f), mark, 1f, false, false, rot);
                Mats.TexBox(deco, "PadH", p.pos + Vector3.up * 0.02f, new Vector3(hs * 1.1f, 0.01f, 0.22f), mark, 1f, false, false, rot);
            }
        }

        /// <summary>Is there a ladder (or the climbable column above it) at this position?</summary>
        public bool LadderAt(Vector3 p, out Ladder found)
        {
            foreach (var l in Ladders)
            {
                if (p.y < l.bottom.y - 0.3f || p.y > l.top + 0.4f) continue;
                Vector3 d = p - l.bottom; d.y = 0f;
                if (l.hatch)
                {
                    if (d.sqrMagnitude < 0.8f * 0.8f) { found = l; return true; }
                    continue;
                }
                Vector3 n = -l.inward;
                float depth = Vector3.Dot(d, n), lat = Vector3.Dot(d, Vector3.Cross(Vector3.up, n));
                if (depth > -0.6f && depth < 1.0f && Mathf.Abs(lat) < 0.65f) { found = l; return true; }
            }
            found = default;
            return false;
        }

        /// <summary>Does the face of roof tile (x,y) toward direction d carry an outside ladder?</summary>
        bool LadderFace(int x, int y, int d)
        {
            int lx = x + DX[d], ly = y + DY[d];
            if (!In(lx, ly) || ladderDir[lx, ly] < 0) return false;
            int k = ladderDir[lx, ly];
            return lx + DX[k] == x && ly + DY[k] == y;
        }

        /// <summary>Ground-floor rooms inside the town blocks: floor, ceiling lamp, and walls with doorways and windows.</summary>
        void BuildRooms(Transform walls, Transform deco)
        {
            const float slab = 0.3f, hole = 1.3f;
            float pm = Mats.Meters(Surf.Plaster);
            var floorM = Look.desert ? Mats.Surface(Surf.Stone, new Color(0.95f, 0.82f, 0.66f)) : Mats.Surface(Surf.Wood, new Color(0.74f, 0.6f, 0.46f));
            var upperM = Mats.Surface(Surf.Wood, new Color(0.7f, 0.56f, 0.42f));
            var lampM = Mats.Lit(new Color(1f, 0.92f, 0.7f), 0.8f);
            var beamM = Mats.Surface(Surf.Wood, new Color(0.45f, 0.34f, 0.24f));
            float upperH = Floor2Top - RoofY;
            var balconyIron = Mats.Surface(Surf.PaintedMetal, new Color(0.16f, 0.17f, 0.17f));
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Hollow(x, y)) continue;
                Vector3 c = TileXZ(x, y);
                var plaster = Mats.Surface(Surf.Plaster, wallTint[x, y]);
                int hash = Hash(x * 5 + 9, y * 13 + 1);
                Mats.TexBox(deco, "RoomFloor", c + Vector3.up * 0.015f, new Vector3(T, 0.03f, T), floorM, 1.2f);

                // Floor of the upper storey (ceiling of the ground floor), with a hatch hole over the ladder.
                float sy = RoofY - slab * 0.5f;
                if (hatchTile[x, y])
                {
                    float side = (T - hole) * 0.5f, off = hole * 0.5f + side * 0.5f;
                    Mats.TexBox(walls, "Floor2", c + new Vector3(-off, sy, 0f), new Vector3(side, slab, T), plaster, pm, true);
                    Mats.TexBox(walls, "Floor2", c + new Vector3(off, sy, 0f), new Vector3(side, slab, T), plaster, pm, true);
                    Mats.TexBox(walls, "Floor2", c + new Vector3(0f, sy, -off), new Vector3(hole, slab, side), plaster, pm, true);
                    Mats.TexBox(walls, "Floor2", c + new Vector3(0f, sy, off), new Vector3(hole, slab, side), plaster, pm, true);
                    Mats.TexBox(deco, "UpperFloor", c + new Vector3(-off, RoofY + 0.015f, 0f), new Vector3(side, 0.03f, T), upperM, 1.2f);
                    Mats.TexBox(deco, "UpperFloor", c + new Vector3(off, RoofY + 0.015f, 0f), new Vector3(side, 0.03f, T), upperM, 1.2f);
                    Mats.TexBox(deco, "UpperFloor", c + new Vector3(0f, RoofY + 0.015f, -off), new Vector3(hole, 0.03f, side), upperM, 1.2f);
                    Mats.TexBox(deco, "UpperFloor", c + new Vector3(0f, RoofY + 0.015f, off), new Vector3(hole, 0.03f, side), upperM, 1.2f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Mats.TexBox(deco, "HatchRim", c + new Vector3(s * (hole * 0.5f + 0.05f), RoofY + 0.06f, 0f), new Vector3(0.1f, 0.1f, hole + 0.2f), beamM, 1.2f);
                        Mats.TexBox(deco, "HatchRim", c + new Vector3(0f, RoofY + 0.06f, s * (hole * 0.5f + 0.05f)), new Vector3(hole + 0.2f, 0.1f, 0.1f), beamM, 1.2f);
                    }
                    LadderVisual(deco, c, Vector3.forward, RoofY + 0.9f, beamM);
                }
                else
                {
                    Mats.TexBox(walls, "Floor2", c + Vector3.up * sy, new Vector3(T, slab, T), plaster, pm, true);
                    Mats.TexBox(deco, "UpperFloor", c + Vector3.up * (RoofY + 0.015f), new Vector3(T, 0.03f, T), upperM, 1.2f);
                }
                if ((hash & 1) == 0)
                    Mats.TexBox(deco, "CeilingLamp", c + Vector3.up * (RoofY - slab - 0.12f) + Vector3.right * T * 0.3f, new Vector3(0.3f, 0.12f, 0.3f), lampM, 1f);
                else if (!Look.desert && !hatchTile[x, y])
                    Mats.TexBox(deco, "CeilingBeam", c + Vector3.up * (RoofY - slab - 0.1f), (hash & 2) == 0 ? new Vector3(T, 0.2f, 0.22f) : new Vector3(0.22f, 0.2f, T), beamM, 1.2f);
                if ((hash & 4) == 0)
                    Mats.TexBox(deco, "CeilingLamp", c + Vector3.up * (Floor2Top - 0.12f), new Vector3(0.3f, 0.12f, 0.3f), lampM, 1f);

                // Roof (the third level): slab over the upper floor, a hatch where the roof ladder comes up, parapets.
                float ry = Floor2Top + slab * 0.5f;
                var roofCap = Look.desert ? Mats.Surface(Surf.Stone, new Color(1f, 0.9f, 0.74f)) : Mats.Surface(Surf.Stone, new Color(0.86f, 0.82f, 0.76f));
                if (roofHatch[x, y])
                {
                    float side = (T - hole) * 0.5f, off = hole * 0.5f + side * 0.5f;
                    Mats.TexBox(walls, "Roof3", c + new Vector3(-off, ry, 0f), new Vector3(side, slab, T), plaster, pm, true);
                    Mats.TexBox(walls, "Roof3", c + new Vector3(off, ry, 0f), new Vector3(side, slab, T), plaster, pm, true);
                    Mats.TexBox(walls, "Roof3", c + new Vector3(0f, ry, -off), new Vector3(hole, slab, side), plaster, pm, true);
                    Mats.TexBox(walls, "Roof3", c + new Vector3(0f, ry, off), new Vector3(hole, slab, side), plaster, pm, true);
                    Mats.TexBox(deco, "RoofCap", c + new Vector3(-off, Roof3Y + 0.01f, 0f), new Vector3(side, 0.04f, T), roofCap, 2f);
                    Mats.TexBox(deco, "RoofCap", c + new Vector3(off, Roof3Y + 0.01f, 0f), new Vector3(side, 0.04f, T), roofCap, 2f);
                    Mats.TexBox(deco, "RoofCap", c + new Vector3(0f, Roof3Y + 0.01f, -off), new Vector3(hole, 0.04f, side), roofCap, 2f);
                    Mats.TexBox(deco, "RoofCap", c + new Vector3(0f, Roof3Y + 0.01f, off), new Vector3(hole, 0.04f, side), roofCap, 2f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Mats.TexBox(deco, "HatchRim", c + new Vector3(s * (hole * 0.5f + 0.05f), Roof3Y + 0.06f, 0f), new Vector3(0.1f, 0.1f, hole + 0.2f), beamM, 1.2f);
                        Mats.TexBox(deco, "HatchRim", c + new Vector3(0f, Roof3Y + 0.06f, s * (hole * 0.5f + 0.05f)), new Vector3(hole + 0.2f, 0.1f, 0.1f), beamM, 1.2f);
                    }
                    LadderVisual(deco, c + Vector3.up * RoofY, Vector3.forward, Roof3Y - RoofY + 0.9f, beamM);
                }
                else
                {
                    Mats.TexBox(walls, "Roof3", c + Vector3.up * ry, new Vector3(T, slab, T), plaster, pm, true);
                    Mats.TexBox(deco, "RoofCap", c + Vector3.up * (Roof3Y + 0.01f), new Vector3(T - 0.01f, 0.04f, T - 0.01f), roofCap, 2f);
                }
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (Hollow(nx, ny)) continue;                                        // roofs of touching buildings join up
                    if (In(nx, ny) && roof[nx, ny] && roofTop[nx, ny] >= Roof3Y - 0.3f) continue;   // bridge over an underpass
                    if (In(nx, ny) && wall[nx, ny] && wallH[nx, ny] > Roof3Y + 1.0f) continue;    // a taller building is the wall
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 e = c + n * (T * 0.5f - 0.15f);
                    const float ph = 1.0f;
                    Mats.TexBox(walls, "Parapet", e + Vector3.up * (Roof3Y + ph * 0.5f), FaceSize(n, T, ph, 0.3f), plaster, pm, true);
                    Mats.TexBox(deco, "ParapetCap", e + Vector3.up * (Roof3Y + ph + 0.05f), FaceSize(n, T + 0.04f, 0.1f, 0.42f), stoneM, 1.5f);
                }

                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 along = Vector3.Cross(Vector3.up, n);
                    if (Hollow(nx, ny))
                    {
                        // Wall between two different buildings that touch, built once on the shared edge.
                        if (room[nx, ny] != room[x, y] && (d == 0 || d == 2))
                        {
                            RoomWall(walls, deco, c + n * T * 0.5f, n, along, RoofY, 0, plaster, 0);
                            RoomWall(walls, deco, c + n * T * 0.5f, n, along, upperH, 0, plaster, 0, RoofY);
                        }
                        continue;
                    }
                    if (!In(nx, ny) || wall[nx, ny]) continue;   // the neighbour's own mass is the wall
                    Vector3 e = c + n * (T * 0.5f - 0.15f);
                    // Ground floor: doorways and windows onto the street (a low building's box is wall enough).
                    if (bld[nx, ny] != 4)
                    {
                        int kind = ((doorMask[x, y] >> d) & 1) != 0 ? 2 : ((winMask[x, y] >> d) & 1) != 0 ? 1 : 0;
                        RoomWall(walls, deco, e, n, along, RoofY, kind, plaster, hash >> d);
                    }
                    // Upper floor: windows all round, except where an overpass block sits against it.
                    bool upDoor = ((upDoorMask[x, y] >> d) & 1) != 0, balcony = ((balconyMask[x, y] >> d) & 1) != 0;
                    RoomWall(walls, deco, e, n, along, upperH, upDoor || balcony ? 2 : roof[nx, ny] ? 0 : 1, plaster, hash >> (d + 3), RoofY);
                    if (balcony) UsableBalcony(walls, deco, c, n, along, balconyIron);
                }
            }
        }

        void BuildHouses(Transform walls, Transform deco)
        {
            const float slab = 0.3f;
            float pm = Mats.Meters(Surf.Plaster);
            var tints = Look.desert ? SandTints : PlasterTints;
            var floorM = Mats.Surface(Surf.Wood, new Color(0.78f, 0.64f, 0.5f));
            var roofCap = Look.desert ? Mats.Surface(Surf.Stone, new Color(1f, 0.9f, 0.74f)) : Mats.Surface(Surf.Terracotta, new Color(0.92f, 0.86f, 0.8f));
            var iron = Mats.Surface(Surf.PaintedMetal, new Color(0.2f, 0.21f, 0.21f));
            var wood = Mats.Surface(Surf.Wood, new Color(0.62f, 0.48f, 0.34f));
            Color TintAt(int x, int y) => WallTint(tints[Hash(x / 2 + 7, y / 2 + 3) % tints.Length]);

            // Low solid buildings: one block each, flat walkable roof.
            foreach (var r in Rects((x, y) => bld[x, y] == 4, (x, y) => Hash(x / 2 + 7, y / 2 + 3) % tints.Length))
            {
                Vector3 c = RectCenter(r);
                Vector3 size = new Vector3(r.width * T, RoofY, r.height * T);
                Mats.TexBox(walls, "LowHouse", c + Vector3.up * RoofY * 0.5f, size, Mats.Surface(Surf.Plaster, TintAt(r.xMin, r.yMin)), pm, true);
                Mats.TexBox(deco, "RoofCap", c + Vector3.up * (RoofY + 0.01f), new Vector3(size.x - 0.02f, 0.04f, size.z - 0.02f), roofCap, 2f);
            }

            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!RoofTile(x, y)) continue;
                Vector3 c = TileXZ(x, y);
                var plaster = Mats.Surface(Surf.Plaster, TintAt(x, y));
                int hash = Hash(x * 11 + 3, y * 7 + 5);

                if (Interior(x, y))
                {
                    // Timber floor, ceiling slab that is also the roof, a lamp.
                    Mats.TexBox(deco, "HouseFloor", c + Vector3.up * 0.015f, new Vector3(T, 0.03f, T), floorM, 1.2f);
                    float sy = RoofY - slab * 0.5f;
                    if (bld[x, y] == 3)
                    {
                        // Hatch: the slab is four pieces around a hole, with a timber rim on top.
                        const float hole = 1.3f;
                        float side = (T - hole) * 0.5f, off = hole * 0.5f + side * 0.5f;
                        Mats.TexBox(walls, "Roof", c + new Vector3(-off, sy, 0f), new Vector3(side, slab, T), plaster, pm, true);
                        Mats.TexBox(walls, "Roof", c + new Vector3(off, sy, 0f), new Vector3(side, slab, T), plaster, pm, true);
                        Mats.TexBox(walls, "Roof", c + new Vector3(0f, sy, -off), new Vector3(hole, slab, side), plaster, pm, true);
                        Mats.TexBox(walls, "Roof", c + new Vector3(0f, sy, off), new Vector3(hole, slab, side), plaster, pm, true);
                        Mats.TexBox(deco, "RoofCap", c + new Vector3(-off, RoofY + 0.01f, 0f), new Vector3(side, 0.04f, T), roofCap, 2f);
                        Mats.TexBox(deco, "RoofCap", c + new Vector3(off, RoofY + 0.01f, 0f), new Vector3(side, 0.04f, T), roofCap, 2f);
                        Mats.TexBox(deco, "RoofCap", c + new Vector3(0f, RoofY + 0.01f, -off), new Vector3(hole, 0.04f, side), roofCap, 2f);
                        Mats.TexBox(deco, "RoofCap", c + new Vector3(0f, RoofY + 0.01f, off), new Vector3(hole, 0.04f, side), roofCap, 2f);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Mats.TexBox(deco, "HatchRim", c + new Vector3(s * (hole * 0.5f + 0.05f), RoofY + 0.06f, 0f), new Vector3(0.1f, 0.1f, hole + 0.2f), wood, 1.2f);
                            Mats.TexBox(deco, "HatchRim", c + new Vector3(0f, RoofY + 0.06f, s * (hole * 0.5f + 0.05f)), new Vector3(hole + 0.2f, 0.1f, 0.1f), wood, 1.2f);
                        }
                        LadderVisual(deco, c, Vector3.forward, RoofY + 0.9f, wood);
                        Mats.TexBox(deco, "CeilingLamp", c + new Vector3(T * 0.3f, RoofY - slab - 0.12f, T * 0.3f), new Vector3(0.3f, 0.12f, 0.3f), Mats.Lit(new Color(1f, 0.92f, 0.7f), 0.8f), 1f);
                    }
                    else
                    {
                        Mats.TexBox(walls, "Roof", c + Vector3.up * sy, new Vector3(T, slab, T), plaster, pm, true);
                        Mats.TexBox(deco, "RoofCap", c + Vector3.up * (RoofY + 0.01f), new Vector3(T - 0.01f, 0.04f, T - 0.01f), roofCap, 2f);
                        Mats.TexBox(deco, "CeilingLamp", c + Vector3.up * (RoofY - slab - 0.12f), new Vector3(0.3f, 0.12f, 0.3f), Mats.Lit(new Color(1f, 0.92f, 0.7f), 0.8f), 1f);
                    }
                }

                for (int d = 0; d < 4; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    Vector3 n = GridToWorldDir(new Vector2Int(DX[d], DY[d]));
                    Vector3 along = Vector3.Cross(Vector3.up, n);
                    Vector3 e = c + n * (T * 0.5f - 0.15f);
                    bool ladder = LadderFace(x, y, d);
                    bool walkway = bld[x, y] == 4 && BridgeFace(x, y, d);

                    // Walls of the room toward open ground: door, window or (behind a ladder) solid.
                    if (Interior(x, y) && In(nx, ny) && !wall[nx, ny] && !RoofTile(nx, ny))
                        RoomWall(walls, deco, e, n, along, RoofY - slab, ladder ? 0 : bld[x, y] == 2 ? 2 : 1, plaster, hash >> d);
                    else if (bld[x, y] == 4 && In(nx, ny) && !wall[nx, ny] && !RoofTile(nx, ny) && !ladder)
                        Facade(deco, x, y, c + n * T * 0.5f, n, 0f, RoofY);

                    // Parapet around the roof (shoot over it), with a gap where a ladder arrives.
                    if (In(nx, ny) && (RoofTile(nx, ny) || (wall[nx, ny] && wallH[nx, ny] > RoofY + 0.6f))) continue;
                    const float ph = 1.0f;
                    if (ladder || walkway)
                    {
                        float gap = ladder ? 1.3f : 1.8f;
                        float sw = (T - gap) * 0.5f;
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Vector3 pc = e + along * s * (gap * 0.5f + sw * 0.5f);
                            Mats.TexBox(walls, "Parapet", pc + Vector3.up * (RoofY + ph * 0.5f), FaceSize(n, sw, ph, 0.3f), plaster, pm, true);
                            Mats.TexBox(deco, "ParapetCap", pc + Vector3.up * (RoofY + ph + 0.05f), FaceSize(n, sw + 0.04f, 0.1f, 0.42f), stoneM, 1.5f);
                        }
                        if (ladder) LadderVisual(deco, c + n * T * 0.5f + n * 0.12f, n, RoofY + 1.1f, iron);
                    }
                    else
                    {
                        Mats.TexBox(walls, "Parapet", e + Vector3.up * (RoofY + ph * 0.5f), FaceSize(n, T, ph, 0.3f), plaster, pm, true);
                        Mats.TexBox(deco, "ParapetCap", e + Vector3.up * (RoofY + ph + 0.05f), FaceSize(n, T + 0.04f, 0.1f, 0.42f), stoneM, 1.5f);
                    }
                }
            }
        }

        /// <summary>One room wall across a tile edge. kind: 0 solid, 1 window (chest-high opening), 2 doorway.</summary>
        void RoomWall(Transform walls, Transform deco, Vector3 e, Vector3 n, Vector3 along, float hgt, int kind, Material plaster, int hash, float baseY = 0f)
        {
            e += Vector3.up * baseY;
            float pm = Mats.Meters(Surf.Plaster);
            if (kind == 0)
            {
                Mats.TexBox(walls, "RoomWall", e + Vector3.up * hgt * 0.5f, FaceSize(n, T, hgt, 0.3f), plaster, pm, true);
                return;
            }
            float ow = Mathf.Min(kind == 2 ? 1.5f : 1.7f, T * 0.5f);
            float y0 = kind == 2 ? 0f : 1.05f, y1 = kind == 2 ? 2.35f : 2.2f;
            float sideW = (T - ow) * 0.5f;
            for (int s = -1; s <= 1; s += 2)
                Mats.TexBox(walls, "RoomWall", e + along * s * (ow * 0.5f + sideW * 0.5f) + Vector3.up * hgt * 0.5f, FaceSize(n, sideW, hgt, 0.3f), plaster, pm, true);
            Mats.TexBox(walls, "RoomWall", e + Vector3.up * ((y1 + hgt) * 0.5f), FaceSize(n, ow, hgt - y1, 0.3f), plaster, pm, true);
            if (y0 > 0f) Mats.TexBox(walls, "RoomWall", e + Vector3.up * (y0 * 0.5f), FaceSize(n, ow, y0, 0.3f), plaster, pm, true);

            // Stone surround on the street side.
            Vector3 o = e + n * 0.17f;
            Mats.TexBox(deco, "OpeningTop", o + Vector3.up * (y1 + 0.07f), FaceSize(n, ow + 0.3f, 0.14f, 0.06f), stoneM, 1.5f);
            for (int s = -1; s <= 1; s += 2)
                Mats.TexBox(deco, "OpeningSide", o + along * s * (ow * 0.5f + 0.07f) + Vector3.up * ((y0 + y1) * 0.5f), FaceSize(n, 0.14f, y1 - y0, 0.06f), stoneM, 1.5f);
            if (kind == 1)
            {
                Mats.TexBox(deco, "Sill", e + Vector3.up * (y0 + 0.04f), FaceSize(n, ow + 0.36f, 0.08f, 0.5f), stoneM, 1.5f);
                if ((hash & 1) == 0)
                {
                    // Shutters folded open against the outside wall.
                    var sh = Mats.Surface(Surf.Wood, Look.desert ? new Color(0.3f, 0.5f, 0.55f) : new Color(0.32f, 0.46f, 0.32f));
                    for (int s = -1; s <= 1; s += 2)
                        Mats.TexBox(deco, "Shutter", o + along * s * (ow * 0.5f + 0.16f + ow * 0.25f) + Vector3.up * ((y0 + y1) * 0.5f), FaceSize(n, ow * 0.5f, y1 - y0, 0.04f), sh, 0.3f);
                }
            }
            else
                Mats.TexBox(deco, "Threshold", e + Vector3.up * 0.03f, FaceSize(n, ow, 0.06f, 0.34f), stoneM, 1.5f);
        }

        /// <summary>Two rails and rungs. 'n' is the direction the ladder faces (away from what it leans on).</summary>
        void LadderVisual(Transform deco, Vector3 bottom, Vector3 n, float height, Material m)
        {
            Vector3 along = Vector3.Cross(Vector3.up, n);
            for (int s = -1; s <= 1; s += 2)
                Mats.TexBox(deco, "LadderRail", bottom + along * s * 0.26f + Vector3.up * height * 0.5f, new Vector3(0.06f, height, 0.06f), m, 0.5f);
            for (float ry = 0.3f; ry < height - 0.1f; ry += 0.3f)
                Mats.TexBox(deco, "Rung", bottom + Vector3.up * ry, FaceSize(n, 0.52f, 0.04f, 0.04f), m, 0.5f);
        }

        // ---------------------------------------------------------------- props

        /// <summary>One cover tile: a tidy stack of real-size crates (or a tarp-covered pallet) + one collider.</summary>
        void CrateStack(Transform walls, Transform deco, Vector3 p, int hash)
        {
            float s = T * 0.8f;
            var col = new GameObject("CrateCover");
            col.transform.SetParent(walls, false);
            col.transform.localPosition = p + Vector3.up * 0.65f;
            col.AddComponent<BoxCollider>().size = new Vector3(s, 1.3f, s);

            if (hash % 4 == 1)
            {
                var tarp = Mats.Surface(Surf.Fabric, (hash & 8) == 0 ? new Color(0.42f, 0.48f, 0.4f) : new Color(0.36f, 0.42f, 0.5f));
                Mats.TexBox(deco, "Pallet", p + Vector3.up * 0.07f, new Vector3(s, 0.14f, s), Mats.Surface(Surf.Wood, new Color(0.8f, 0.7f, 0.55f)), 1.2f);
                Mats.TexBox(deco, "Tarp", p + Vector3.up * 0.72f, new Vector3(s - 0.04f, 1.16f, s - 0.04f), tarp, 0.6f);
                var strap = Mats.Lit(new Color(0.12f, 0.11f, 0.1f), 0.2f);
                for (int i = -1; i <= 1; i += 2)
                    Mats.TexBox(deco, "Strap", p + Vector3.up * 0.72f + Vector3.right * i * s * 0.25f, new Vector3(0.06f, 1.2f, s + 0.02f), strap, 1f);
                return;
            }
            int n = s > 2.4f ? 2 : 1;
            float cs = s / n;
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                Vector3 cp = p + new Vector3((i - (n - 1) * 0.5f) * cs, 0f, (j - (n - 1) * 0.5f) * cs);
                Crate(deco, cp + Vector3.up * 0.65f, new Vector3(cs - 0.06f, 1.3f, cs - 0.06f), (hash >> (i * 2 + j)) & 3);
            }
            if (hash % 3 == 0)
            {
                float t = Mathf.Min(1f, cs * 0.6f);
                Vector3 tp = p + new Vector3(-s * 0.5f + t * 0.5f + 0.05f, 1.3f + t * 0.5f, s * 0.5f - t * 0.5f - 0.05f);
                Crate(deco, tp, Vector3.one * t, 1);
                var tc = new GameObject("TopCol");
                tc.transform.SetParent(walls, false);
                tc.transform.localPosition = tp;
                tc.AddComponent<BoxCollider>().size = Vector3.one * t;
            }
        }

        GameObject Crate(Transform parent, Vector3 c, Vector3 size, int tone)
        {
            Color body = tone == 0 ? new Color(0.92f, 0.82f, 0.66f) : tone == 1 ? new Color(0.8f, 0.68f, 0.5f) : new Color(0.7f, 0.6f, 0.46f);
            var root = Mats.TexBox(parent, "Crate", c, size, Mats.Surface(Surf.Wood, body), 1.2f);
            var frame = Mats.Surface(Surf.Wood, body * 0.72f);
            const float f = 0.1f;
            Vector3 hs = size * 0.5f;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                Mats.TexBox(parent, "Post", c + new Vector3(i * (hs.x - f * 0.4f), 0f, j * (hs.z - f * 0.4f)), new Vector3(f, size.y + 0.01f, f), frame, 1.2f);
            for (int k = -1; k <= 1; k += 2)
            {
                float yy = k * (hs.y - f * 0.4f);
                for (int i = -1; i <= 1; i += 2)
                {
                    Mats.TexBox(parent, "RailX", c + new Vector3(0f, yy, i * (hs.z - f * 0.4f)), new Vector3(size.x + 0.01f, f, f), frame, 1.2f);
                    Mats.TexBox(parent, "RailZ", c + new Vector3(i * (hs.x - f * 0.4f), yy, 0f), new Vector3(f, f, size.z + 0.01f), frame, 1.2f);
                }
            }
            return root;
        }

        /// <summary>Waist-high stone wall across a tile (shoot over it, crouch-peek style cover).</summary>
        void LowWall(Transform walls, Transform deco, int x, int y)
        {
            Vector3 p = TileToWorld(x, y);
            bool alongX;
            bool l = IsBlocked(x - 1, y), r = IsBlocked(x + 1, y), u = IsBlocked(x, y - 1), d = IsBlocked(x, y + 1);
            if (l || r) alongX = true;
            else if (u || d) alongX = false;
            else alongX = (Hash(x, y) & 1) == 0;
            float len = T * 0.92f;
            var mat = Look.desert ? Mats.Surface(Surf.Plaster, WallTint(SandTints[Hash(x, y) % SandTints.Length])) : Mats.Surface(Surf.Stone, new Color(0.9f, 0.86f, 0.8f));
            Vector3 size = alongX ? new Vector3(len, 1.15f, 0.75f) : new Vector3(0.75f, 1.15f, len);
            Mats.TexBox(walls, "LowWall", p + Vector3.up * 0.575f, size, mat, Look.desert ? Mats.Meters(Surf.Plaster) : 1.5f, true);
            Mats.TexBox(deco, "LowWallCap", p + Vector3.up * 1.2f, size + new Vector3(0.12f, 0.1f - size.y, 0.12f), stoneM, 1.5f);
        }

        /// <summary>A tree in a stone planter: date palm in the desert, olive tree in the hill town.</summary>
        void Tree(Transform walls, Transform deco, int x, int y)
        {
            Vector3 p = TileToWorld(x, y);
            int hash = Hash(x * 5, y * 3);
            float ps = T * 0.55f;
            Mats.TexBox(walls, "Planter", p + Vector3.up * 0.3f, new Vector3(ps, 0.6f, ps), stoneM, 1.5f, true);
            Mats.TexBox(deco, "Soil", p + Vector3.up * 0.6f, new Vector3(ps - 0.25f, 0.04f, ps - 0.25f), Mats.Surface(Surf.Dirt, new Color(0.6f, 0.5f, 0.4f)), 2f);
            var leaf = Mats.Surface(Surf.Foliage, Look.desert ? new Color(1.05f, 1.1f, 0.85f) : Color.white, 1f, new Vector2(3f, 3f));
            if (Look.desert)
            {
                // Slightly leaning segmented trunk with a crown of drooping fronds.
                float lean = ((hash & 1) == 0 ? -1f : 1f) * 6f;
                Vector3 top = p + Vector3.up * 0.6f;
                var bark = new Color(0.62f, 0.5f, 0.38f);
                var q = Quaternion.Euler(lean, (hash % 360), 0f);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 seg = q * Vector3.up * 1.15f;
                    Mats.Cyl(walls, "Trunk", top + seg * 0.5f, 0.36f - i * 0.025f, 1.2f, Surf.Wood, bark, q, i == 0);
                    top += seg;
                }
                for (int f = 0; f < 9; f++)
                {
                    var fr = Quaternion.Euler(0f, f * 40f + hash % 40, 0f) * Quaternion.Euler(28f + (f % 3) * 10f, 0f, 0f);
                    Vector3 dir = fr * Vector3.forward;
                    Mats.TexBox(deco, "Frond", top + dir * 1.5f, new Vector3(0.7f, 0.04f, 3f), leaf, 1.2f, false, false, fr);
                }
                Mats.Prim(PrimitiveType.Sphere, deco, "Crown", top, new Vector3(0.7f, 0.6f, 0.7f), leaf);
                return;
            }
            Mats.Cyl(walls, "Trunk", p + Vector3.up * 1.7f, 0.32f, 2.4f, Surf.Wood, new Color(0.45f, 0.38f, 0.3f), Quaternion.Euler(4f, hash % 90, 0f), true);
            for (int i = 0; i < 4; i++)
            {
                float a = (hash % 90 + i * 97) * Mathf.Deg2Rad;
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (i == 0 ? 0f : 0.9f);
                float s = i == 0 ? 2.8f : 1.9f;
                Mats.Prim(PrimitiveType.Sphere, deco, "Canopy", p + Vector3.up * (3.4f + (i == 0 ? 0.6f : 0f)) + o, new Vector3(s, s * 0.7f, s), leaf);
            }
        }

        /// <summary>Oil drums tucked into corners next to walls.</summary>
        void Barrels(Transform walls)
        {
            Color[] tints = { new Color(0.35f, 0.47f, 0.6f), new Color(0.62f, 0.3f, 0.2f), new Color(0.47f, 0.5f, 0.33f), new Color(0.9f, 0.88f, 0.82f) };
            for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                if (IsBlocked(x, y) || wall[x, y] || ramp[x, y] >= 0 || roof[x, y] || bld[x, y] != 0 || ladderDir[x, y] >= 0) continue;
                bool doorway = false;
                for (int d = 0; d < 4; d++)
                    if (Hollow(x + DX[d], y + DY[d]) && ((doorMask[x + DX[d], y + DY[d]] >> (d ^ 1)) & 1) != 0) doorway = true;
                if (doorway) continue;
                int hash = Hash(x * 3 + 1, y * 11 + 2);
                if (hash % 9 != 0) continue;
                Vector3 p = TileToWorld(x, y);
                if (TooCloseToGameplay(p)) continue;
                int wx = wall[x + 1, y] ? 1 : wall[x - 1, y] ? -1 : 0;
                int wy = wall[x, y + 1] ? 1 : wall[x, y - 1] ? -1 : 0;
                if (wx == 0 && wy == 0) continue;
                Vector3 toWall = wx != 0 ? GridToWorldDir(new Vector2Int(wx, 0)) : GridToWorldDir(new Vector2Int(0, wy));
                Vector3 side = Vector3.Cross(Vector3.up, toWall) * (((hash >> 3) & 1) == 0 ? 1f : -1f);
                Vector3 basePos = p + toWall * (T * 0.5f - 0.38f) + side * (T * 0.5f - 0.45f);
                int count = 1 + (hash >> 5) % 3;
                for (int i = 0; i < count; i++)
                {
                    Vector3 bp = basePos - side * (i * 0.66f) + Vector3.up * 0.45f;
                    var tint = tints[(hash >> (7 + i)) % tints.Length];
                    var b = Mats.Cyl(walls, "Barrel", bp, 0.6f, 0.9f, Surf.PaintedMetal, tint, null, true);
                    for (int r = -1; r <= 1; r += 2)
                        Mats.Cyl(b.transform.parent, "Hoop", bp + Vector3.up * r * 0.22f, 0.625f, 0.04f, Surf.PaintedMetal, tint * 0.7f);
                    Mats.Cyl(b.transform.parent, "Lid", bp + Vector3.up * 0.455f, 0.56f, 0.02f, Surf.Metal, Color.white);
                }
            }
        }

        /// <summary>Washing lines (hill town) or shade sails (desert) strung across narrow alleys, high above head height.</summary>
        void StreetLines(Transform deco)
        {
            var rope = Mats.Lit(new Color(0.15f, 0.14f, 0.13f), 0.1f);
            Color[] cloth = { new Color(0.95f, 0.95f, 0.92f), new Color(0.75f, 0.3f, 0.25f), new Color(0.3f, 0.45f, 0.7f), new Color(0.9f, 0.8f, 0.45f), new Color(0.5f, 0.65f, 0.45f) };
            for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                if (wall[x, y] || roof[x, y] || lvl[x, y] != 0 || ramp[x, y] >= 0 || bld[x, y] != 0) continue;
                int hash = Hash(x * 13 + 4, y * 17 + 9);
                if (hash % 4 != 0) continue;
                bool ew = wall[x - 1, y] && wall[x + 1, y], ns = wall[x, y - 1] && wall[x, y + 1];
                if (!ew && !ns) continue;
                float hA = ew ? wallH[x - 1, y] : wallH[x, y - 1], hB = ew ? wallH[x + 1, y] : wallH[x, y + 1];
                float lineY = Mathf.Min(hA, hB) - 1.3f;
                if (lineY < 4.4f) continue;
                Vector3 c = TileXZ(x, y) + Vector3.up * lineY;
                Vector3 across = ew ? Vector3.right : Vector3.forward;
                if (Look.desert)
                {
                    var sail = Mats.Surface(Surf.Fabric, cloth[(hash >> 4) % cloth.Length] * 0.95f);
                    Mats.TexBox(deco, "ShadeSail", c, ew ? new Vector3(T, 0.03f, T * 0.7f) : new Vector3(T * 0.7f, 0.03f, T), sail, 0.6f, false, false,
                        Quaternion.AngleAxis(((hash >> 6) & 1) == 0 ? 6f : -6f, across));
                    continue;
                }
                Mats.TexBox(deco, "Line", c, ew ? new Vector3(T, 0.025f, 0.025f) : new Vector3(0.025f, 0.025f, T), rope, 1f);
                int items = 2 + (hash >> 5) % 3;
                for (int i = 0; i < items; i++)
                {
                    float t = (i + 0.5f) / items - 0.5f;
                    float w = 0.5f + ((hash >> (8 + i)) & 1) * 0.35f, hgt = 0.5f + ((hash >> (11 + i)) & 1) * 0.4f;
                    Vector3 cp = c + across * t * T * 0.85f - Vector3.up * (hgt * 0.5f + 0.02f);
                    Mats.TexBox(deco, "Laundry", cp, ew ? new Vector3(w, hgt, 0.02f) : new Vector3(0.02f, hgt, w),
                        Mats.Surface(Surf.Fabric, cloth[(hash >> (3 + i)) % cloth.Length]), 0.6f);
                }
            }
        }

        bool TooCloseToGameplay(Vector3 p)
        {
            float r = T * 1.6f;
            if (Vector3.Distance(p, RedBase) < r * 1.4f || Vector3.Distance(p, BlueBase) < r * 1.4f) return true;
            foreach (var q in RedSpawns) if (Vector3.Distance(p, q) < r) return true;
            foreach (var q in BlueSpawns) if (Vector3.Distance(p, q) < r) return true;
            foreach (var q in PowerSpawns) if (Vector3.Distance(p, q) < r) return true;
            foreach (var q in VehicleSpawns) if (Vector3.Distance(p, q.pos) < r * 1.3f) return true;
            return false;
        }

        /// <summary>Town buildings, roofs and trees around the arena (outside the playable area, no colliders).</summary>
        void Skyline(Transform deco)
        {
            float hx = SizeX * 0.5f, hz = SizeZ * 0.5f;
            var roofM = Mats.Surface(Surf.Terracotta, Color.white);
            float rm = Mats.Meters(Surf.Terracotta), pm = Mats.Meters(Surf.Plaster);
            var tints = Look.desert ? SandTints : PlasterTints;
            for (int sideI = 0; sideI < 4; sideI++)
            {
                Vector3 n = sideI == 0 ? Vector3.forward : sideI == 1 ? Vector3.back : sideI == 2 ? Vector3.right : Vector3.left;
                Vector3 along = Vector3.Cross(Vector3.up, n);
                float half = Mathf.Abs(n.z) > 0.5f ? hx : hz;
                float edge = Mathf.Abs(n.z) > 0.5f ? hz : hx;
                float t = -half - 14f;
                while (t < half + 14f)
                {
                    float w = 7f + Rnd() * 8f, d = 9f + Rnd() * 6f, h = 10f + Rnd() * 11f;
                    float setback = 1.5f + Rnd() * 7f;
                    Vector3 c = n * (edge + setback + d * 0.5f) + along * (t + w * 0.5f);
                    Vector3 size = Mathf.Abs(n.x) > 0.5f ? new Vector3(d, h, w) : new Vector3(w, h, d);
                    var tint = WallTint(tints[rng.Next(tints.Length)]);
                    if (!Look.desert && Rnd() < 0.2f) tint = new Color(0.95f, 0.7f, 0.5f);
                    Mats.TexBox(deco, "Building", c + Vector3.up * h * 0.5f, size, Mats.Surface(Surf.Plaster, tint), pm);
                    Vector3 face = c - n * d * 0.5f;
                    var shutterC = Rnd() < 0.5f ? new Color(0.3f, 0.5f, 0.42f) : new Color(0.55f, 0.32f, 0.2f);
                    int cols = Mathf.Max(1, Mathf.FloorToInt(w / 2.6f));
                    for (float wy = 7.5f; wy < h - 1.2f; wy += 3.2f)
                    for (int ci = 0; ci < cols; ci++)
                    {
                        float off = (ci - (cols - 1) * 0.5f) * (w / cols);
                        Window(deco, face + along * off + Vector3.up * wy, -n, -along, shutterC, stoneM, glassM, rng.Next(4));
                    }
                    float roll = Rnd();
                    if (!Look.desert && roll < 0.55f)
                    {
                        bool ridgeAlongX = Mathf.Abs(n.z) > 0.5f;
                        Gable(deco, c + Vector3.up * h, ridgeAlongX ? size.x : size.z, ridgeAlongX ? size.z : size.x, ridgeAlongX, tint);
                    }
                    else
                    {
                        Mats.TexBox(deco, "Parapet", c + Vector3.up * (h + 0.35f), size + new Vector3(0.3f, 0.7f - size.y, 0.3f), stoneM, 1.5f);
                        if (roll > (Look.desert ? 0.7f : 0.9f))
                        {
                            float r = Mathf.Min(w, d) * 0.3f;
                            Mats.TexBox(deco, "Drum", c + Vector3.up * (h + 1.2f), new Vector3(r * 2f, 2.4f, r * 2f), Mats.Surface(Surf.Plaster, Color.white), pm);
                            Mats.Prim(PrimitiveType.Sphere, deco, "Dome", c + Vector3.up * (h + 2.4f), new Vector3(r * 2f, r * 1.6f, r * 2f),
                                Mats.Surface(Surf.Plaster, Look.desert && roll > 0.85f ? new Color(0.4f, 0.6f, 0.68f) : new Color(0.98f, 0.97f, 0.95f), 1f, new Vector2(2f, 1f)));
                        }
                        else if (roll > 0.6f)
                            Mats.Cyl(deco, "Tank", c + Vector3.up * (h + 1.3f) + along * w * 0.2f, 1.4f, 1.6f, Surf.PaintedMetal, new Color(0.85f, 0.85f, 0.82f));
                    }
                    if (Rnd() < 0.35f)
                    {
                        Vector3 tp = n * (edge + 1.2f + Rnd() * 1.5f) + along * (t + w + 0.6f);
                        if (Look.desert)
                        {
                            float th = 6f + Rnd() * 3f;
                            Mats.Cyl(deco, "Trunk", tp + Vector3.up * th * 0.5f, 0.35f, th, Surf.Wood, new Color(0.62f, 0.5f, 0.38f));
                            Mats.Prim(PrimitiveType.Sphere, deco, "PalmTop", tp + Vector3.up * th, new Vector3(4.5f, 1.2f, 4.5f),
                                Mats.Surface(Surf.Foliage, new Color(1.05f, 1.1f, 0.85f), 1f, new Vector2(4f, 2f)));
                        }
                        else
                        {
                            float th = 7f + Rnd() * 5f;
                            Mats.Cyl(deco, "Trunk", tp + Vector3.up * 1f, 0.3f, 2f, Surf.Wood, new Color(0.45f, 0.35f, 0.28f));
                            Mats.Prim(PrimitiveType.Sphere, deco, "Cypress", tp + Vector3.up * (th * 0.5f + 1.2f), new Vector3(1.9f, th, 1.9f),
                                Mats.Surface(Surf.Foliage, Color.white, 1f, new Vector2(4f, 6f)));
                        }
                    }
                    t += w + (Rnd() < 0.25f ? 2.5f : 0f);
                }
            }
        }

        void BuildBase(Transform root, Team team, Vector3 pos)
        {
            Mats.Prim(PrimitiveType.Cylinder, root, team.Label() + " Base", pos + Vector3.up * 0.05f,
                new Vector3(5.4f, 0.05f, 5.4f), Mats.Surface(Surf.Stone, Color.Lerp(Color.white, team.Main(), 0.6f), 1f, new Vector2(3f, 3f)));
            Mats.Prim(PrimitiveType.Cylinder, root, team.Label() + " BaseInner", pos + Vector3.up * 0.08f,
                new Vector3(4.2f, 0.05f, 4.2f), Mats.Surface(Surf.Stone, Color.Lerp(team.Dark(), Color.white, 0.25f), 1f, new Vector2(2.5f, 2.5f)));
            var beam = team.Main(); beam.a = 0.18f;
            Mats.Prim(PrimitiveType.Cylinder, root, team.Label() + " Beam", pos + Vector3.up * 10f,
                new Vector3(0.6f, 10f, 0.6f), Mats.Unlit(beam));
        }

        void BuildMapTexture()
        {
            const int P = 4; // pixels per tile
            var tex = new Texture2D(W * P, H * P, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var floorA = new Color(0.62f, 0.56f, 0.44f);
            var floorB = new Color(0.58f, 0.52f, 0.41f);
            var line = new Color(0.48f, 0.43f, 0.33f);
            var wallC = new Color(0.3f, 0.28f, 0.26f);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Vector3 p = TileToWorld(x, y);
                Color c;
                if (wall[x, y] && room[x, y] < 0) c = wallC;
                else if (wall[x, y]) c = Color.Lerp(wallC, new Color(0.55f, 0.4f, 0.28f), 0.55f);
                else if (bld[x, y] == 4) c = new Color(0.52f, 0.47f, 0.4f);
                else if (prop[x, y] != 0) c = prop[x, y] == 3 ? new Color(0.35f, 0.5f, 0.3f) : CrateC;
                else
                {
                    c = ((x + y) & 1) == 0 ? floorA : floorB;
                    if (lvl[x, y] == 1) c = Color.Lerp(c, Color.white, 0.3f);
                    if (ramp[x, y] >= 0) c = Color.Lerp(c, Color.white, 0.15f);
                    if (roof[x, y]) c *= 0.72f;
                    if (Interior(x, y)) c = Color.Lerp(c * 0.8f, new Color(0.55f, 0.4f, 0.28f), 0.4f);
                    if (ladderDir[x, y] >= 0) c = Color.Lerp(c, new Color(1f, 0.9f, 0.4f), 0.5f);
                    c = Color.Lerp(c, x < W / 2 ? Team.Red.Main() : Team.Blue.Main(), 0.07f);
                    if (Vector3.Distance(p, RedBase) < T * 1.5f) c = Color.Lerp(c, Team.Red.Main(), 0.4f);
                    if (Vector3.Distance(p, BlueBase) < T * 1.5f) c = Color.Lerp(c, Team.Blue.Main(), 0.4f);
                }
                c.a = 1f;
                for (int py = 0; py < P; py++)
                for (int px = 0; px < P; px++)
                {
                    bool edge = !IsBlocked(x, y) && (px == 0 || py == 0);
                    bool stairLine = ramp[x, y] >= 0 && ((ramp[x, y] < 2 ? px : py) % 2 == 1);
                    Color o = edge ? Color.Lerp(c, line, 0.5f) : stairLine ? Color.Lerp(c, line, 0.35f) : c;
                    tex.SetPixel(x * P + px, (H - 1 - y) * P + py, o);
                }
            }
            tex.Apply();
            MapTexture = tex;
        }
    }
}

# Flag Rush

**Play in the browser:** https://sabitertan.github.io/FlagRush/ (desktop, keyboard and mouse)

An original low-poly 3D first-person Red vs Blue capture-the-flag shooter for Unity 6 (tested with 6000.7.1f1, Built-in Render Pipeline).
All art, sound and maps are generated from code, so there are no imported assets.

## Open, play, build
- **Play in the editor:** open this folder in Unity and press **Play** in any scene. `Assets/Scenes/Main.unity` is the real scene.
- **Menu items:**
  - **Flag Rush > Create Main Scene** recreates the scene, the base materials in `Assets/Resources` and the fog settings.
  - **Flag Rush > Build Windows Player** builds to `Builds/Windows/FlagRush.exe`.
- **From the CLI:**
  ```
  Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod FlagRush.EditorTools.ProjectSetup.BuildWindows -logFile Logs/build.log
  ```

## Automated smoke test
```
Builds/Windows/FlagRush.exe -smoke -smokeOut <dir> -smokeSeconds 60 [-smokeSpectate] [-smokeMap 0-5] [-smokeSize 0-2] [-smokeClimb] [-smokeTake] [-smokeStairs] [-smokeRooms|-smokeRoomsAll] [-smokeHeli] [-smokeUpper] [-smokeBotClimb] -screen-fullscreen 0
```
This plays a match at 3× speed with a bot in the player slot, so the first-person view and HUD are exercised. With `-smokeSpectate` it runs bots only. It saves screenshots and `smoke_log.txt`, then quits. Exit code 0 means no errors or exceptions were logged.

## Rules
- Touch the enemy flag to grab it. Bring it to your base while **your** flag is home to score.
- If the carrier dies, the flag drops. A defender who touches it returns it instantly; otherwise it returns by itself after 12 s.
- A round ends at 3 captures, or at the timer (most captures wins). A tie goes to overtime, where the next capture wins; if overtime runs out, the team with more eliminations wins.
- The match is first to N rounds. Maps rotate each round, and enemy bots get sharper each round.
- **Maps** (menu "Map"): choose **Rotation** (a new map each round) or one fixed map. There are 6 town maps. Each has streets between solid building blocks of 1 to 3 storeys, so the playable area has an irregular outline rather than a rectangle. They also have raised terraces with stairs, covered underpasses and arcades, low walls, trees, and laundry lines or shade sails over the alleys. Maps are fair: the right half is mirrored or rotated 180 degrees from the left.

  | Map | Style | Light |
  |---|---|---|
  | Sandgate | desert town: a long road, a central gate, a south underpass, and a terrace overlooking the road | Desert midday |
  | San Velo | Italian hill village: tight lanes, an upper town on terraces, and a fountain piazza | Late afternoon |
  | Porto Lume | Italian harbour: arcades, a raised piazza, and a wide quay that suits vehicles | Morning |
  | Kasbah | desert souk maze: covered alleys, terraces and long dead-ends | Desert noon |
  | Citadel | a raised central citadel with four flights of stairs, ringed by streets | Golden hour |
  | Boulevard | a broad tree-lined avenue with side alleys; the most vehicle-friendly map | Overcast |
- **Taking vehicles from bots**: press E next to a vehicle a bot is driving. A teammate gets out and hands it over. An enemy can be thrown out of a rover going under 6 m/s; tanks are closed, so you have to destroy an enemy tank.
- **Houses and rooftops**: every map has houses you can enter and shoot from through chest-high windows. Their flat roofs, and some low buildings, can be walked on and have a waist-high parapet to shoot over. To reach a roof, walk into a ladder (W) to climb it, either against an outside wall or up through a roof hatch inside a house. S climbs down, and Space jumps off. You can drop back down off the edge or through the hatch. Bots climb these ladders too when their route goes up.
- **Every town building can be entered, and has two floors**: each building block is one open space. Its ground floor is a hall about 4 m high, with one to four doorways (spread over its sides) and windows onto the street. A ladder climbs through a hatch to the upper floor, which has windows all round to shoot from. A second ladder, at the far end of the building, climbs through another hatch to the flat roof, the third level, with a waist-high parapet to shoot over. Roofs of buildings that touch, or that meet across an underpass, join up. The outer boundary buildings are taller, so you can't leave the map from a roof. Buildings next to a helipad roof have upper-floor doorways straight onto it. Where the nearest building is one or two streets away, a railed plank walkway crosses at first-floor height to a doorway, so you can reach the helicopter through the buildings as well as by its ladder. Some upper-floor walls open onto walk-out balconies with iron railings, mirrored between the halves. Door and ladder placement is mirrored between the two halves, so maps stay fair. Only the outer boundary walls, and blocks with no street to open onto, stay solid. Bots use the doorways, climb the hatch ladders to the upper floors and roofs, and drop back down through the hatches. Defenders sometimes take a perch upstairs near their base. Vehicles stay out. The small houses and low buildings keep their walkable roof as their second level.
- **Map size** (menu): Compact, Large (the default) or Huge, which scales every tile to 3, 4.5 or 6 m.

## Graphics
Everything is still generated from code, with no imported assets:
- **Procedural PBR textures** (`Core/TexGen.cs`). These are seamless, generated at startup on worker threads, and each has albedo, a normal map and a metallic/occlusion/smoothness map. Surfaces: lime plaster with chipped brick, cobblestone, wood planks, gunmetal with scratches, polymer, painted steel with rust, fabric, terracotta, limestone, dirt, foliage, rubber and skin.
- **Real-scale UVs**: `Mats.TexBox` builds box meshes so textures keep their real size on any wall or part.
- **Town**: plaster buildings with stone trim, windows, shutters (red or blue by side), doors, awnings and lamps, plus barrels, crate stacks and tarps. Outside the walls there is a skyline of houses with terracotta roofs, domes and cypress trees.
- **Lighting**: linear color space, HDR, a procedural sky, a warm sun with 4-cascade soft shadows, a realtime reflection probe, ACES tone mapping with a vignette (`Core/PostFX.cs`, `Shaders/FRPost.shader`), and 4× MSAA.
- **Guns**: detailed first-person models. The carbine has a red-dot sight, the DMR a scope with a reticle, and the rocket launcher an optic; all optics are see-through when aiming. The shotgun has wood furniture, and the sidearm has a slide with serrations. All are held by gloved hands with sleeves. Aiming lines up with each gun's own sight.

## Ragdolls
Soldiers have jointed bodies: hips, spine, head, thighs, shins, upper arms and forearms, plus the rifle. They have a procedural walk, run, jump and seated animation. When a soldier dies, the body becomes a physics ragdoll using Unity's built-in PhysX (`Rigidbody` + `CharacterJoint` with joint limits; no extra package needed):
- The ragdoll keeps the soldier's velocity and gets the killing shot's impulse at the hit point. A headshot snaps the head back.
- Explosions throw nearby bodies, and the rifle drops separately.
- Bodies settle, sink into the ground after about 9 s, and at most 14 are kept at once.
- Ragdolls live on their own layer, so they never block bullets or players (`Gameplay/Ragdoll.cs`).

## Vehicles
Each team has two vehicles on pads near its base, plus a **helicopter** parked on a painted pad on a low roof near its base. Anyone can get into any free vehicle, the other team's included, and a flag carrier can ride in all of them. Walk up and press **E** to get in, and **E** again to get out. A destroyed vehicle respawns on its pad after 30 s.

Vehicles can drive up and down the stairs onto terraces, and the hull tilts with the slope. Driving off a terrace edge drops you to the street, but a terrace wall can't be driven up. On the smallest map size the stairs are 3 m wide, which is too narrow for a tank (3.2 m), so only the rover fits.

| | Rover | Tank |
|---|---|---|
| Speed | fast (~60 km/h) | slow, turns on the spot |
| Armor | 260 HP. The driver is exposed and can be shot. | 750 HP. The driver is fully protected. |
| Weapon | turret machine gun that overheats if fired too long | cannon shell with splash damage, 2.4 s reload |
| Flag | can carry the flag | cannot carry the flag |

- When a vehicle is wrecked, its driver is thrown out: a tank driver takes heavy damage, and a rover driver dies.
- Ramming enemies at speed hurts them.
- Infantry answer vehicles with the **Hammer RL** (slot 5), a rocket launcher with splash damage that hits vehicles hard. Small arms only scratch vehicles.
- **Helicopter**: climb the roof's ladder and press E. W/S fly forward/back, A/D turn, Space climbs, Ctrl or C descends, the mouse aims the chin gun and LMB fires. It's closed (like the tank), so you can't pull an enemy pilot out. The rotor needs a moment to spool up, and an empty helicopter settles to whatever is below it. You can land anywhere, roofs included, and get out. Getting out in the air drops you straight down. You can only capture a flag on the ground.
- Bots on foot navigate with Unity's AI Navigation package. Each round the arena's colliders are baked into a NavMesh, which covers every floor, roof, stair, balcony and walkway. Every ladder and hatch becomes a NavMeshLink, climbed on the way up and dropped down on the way back. Parked vehicles carve themselves out of the NavMesh, so bots walk around them. Vehicles still plan on the street grid.
- Bots climb the ladder to board a parked helicopter. They fly high over the roofs (the two teams at different heights) and land on the street near their goal. A bot left on a roof walks out through the ladder gap and drops down.
- Bots use vehicles for long trips, shoot at them with rockets, and bail out of a vehicle that is about to blow.

## Controls
WASD move · mouse look · **LMB** fire · **RMB** aim (ADS) · **R** reload · **1-5 / wheel** weapons · **E** enter/exit vehicle (in a vehicle: WASD drive, mouse aims the turret, LMB fires; in the helicopter Space climbs and Ctrl/C descends) · **Shift** sprint · **Space** jump · **Q / Ctrl** dash · **Tab** scoreboard · **Esc** pause · **M** mute

## Where to tune gameplay
| What | File |
|---|---|
| Weapon damage, fire rate, spread, recoil, mags, ADS zoom | `Assets/Scripts/Gameplay/Weapons.cs` (`Arsenal`) |
| Move speeds, accel, jump, coyote/buffer, dash, regen, respawn | `Assets/Scripts/Gameplay/Soldier.cs` (inspector headers) |
| Bot goals, aim error, reaction, strafing, weapon choice | `Assets/Scripts/AI/BotBrain.cs` (`SetSkill`) |
| Bot NavMesh bake, ladder links, paths on foot | `Assets/Scripts/World/BotNav.cs`; agent size in `ProjectSettings/NavMeshAreas.asset` |
| Round length, captures to win, overtime, difficulty ramp | `Assets/Scripts/Core/GameManager.cs` |
| Power-ups | `Assets/Scripts/Gameplay/PowerUp.cs`, `Soldier.ApplyPower` |
| Maps (ASCII left half, mirrored or rotated, tile size set by Map size), per-map lighting and town style (`Themes`) | `Assets/Scripts/World/Arena.cs` |
| HUD, menus, minimap | `Assets/Scripts/Core/Hud.cs` |
| Gun models / viewmodel animation | `Assets/Scripts/Gameplay/Viewmodel.cs` |
| Vehicle speed, HP, handling, turret, respawn | `Assets/Scripts/Gameplay/Vehicle.cs` |
| Rockets and tank shells (projectiles and splash) | `Assets/Scripts/Gameplay/Shell.cs`, `Combat.Explode` in `Weapons.cs` |

Map legend: `#` building (becomes an enterable building: two floors and a walkable roof; the outer boundary stays solid), `.` street, `+` terrace (1.8 m up), `> < A V` stairs rising east, west, north or south, `u` underpass or arcade, `c` crates, `w` low wall, `T` tree, `R` flag base, `r` spawn, `P` power-up spot, `*` power-up on a terrace, `v` rover pad, `t` tank pad, `H` house interior with window openings, `D` house interior with doorways, `h` house interior with a ladder up through a roof hatch, `n` low building with a walkable roof, `L` ladder up to the roof next to it. Bots on foot follow the baked NavMesh, which includes stairs, doorways and ladders. Vehicles drive up stairs onto terraces too, but a bot only takes a vehicle up stairs that are wide enough for it.

## Web build (GitHub Pages)

`FlagRush.EditorTools.ProjectSetup.BuildWebGL` builds to `Builds/WebGL` with the full-window page in `Assets/WebGLTemplates/FlagRush`. The build uses gzip with a decompression fallback, because GitHub Pages can't send `Content-Encoding` headers. To deploy, copy the contents of `Builds/WebGL` to the `gh-pages` branch.

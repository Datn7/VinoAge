# VinoAge — VR MMORPG for Meta Quest

An original dark-fantasy VR MMORPG in the classic "Eastern MMO" style: open-world PvP/PvE, clans, castle sieges, raid bosses, gear grades, and a long leveling road.
**Setting:** an ancient land of vineyards, stone fortresses, and wine-blood magic, inspired by Georgian/Caucasian history and wine culture. All names, races, classes, art, and lore are our own. We are not copying any existing game.

---

## 1. Tech stack

| Layer | Choice | Why |
|---|---|---|
| Engine | Unity 6.3 (6000.3.7f1), URP | Already set up |
| XR | OpenXR + Meta OpenXR, XR Interaction Toolkit 3.5, XR Hands | Already installed; supports controllers and hand tracking |
| Target | Quest 3 / 3S (Quest 2 as stretch goal), Android, Vulkan, single-pass instanced, 72–90 Hz | |
| Netcode | **FishNet 4.7** (Tugboat/UDP) with headless Linux **dedicated realm servers** | Free; distance-based interest management suits one huge world |
| Backend | ASP.NET Core 9 minimal API plus PostgreSQL (SQLite in dev), in `Server/VinoAge.Backend` | Same language as the client; handles accounts, characters and saves |
| Auth | **Meta account only**: Platform SDK entitlement check + user proof, verified by the backend with Meta; the backend issues a JWT; the realm checks it via `/internal/join` | No passwords to type in VR; required ownership check for the Store |
| Voice and chat | Text chat over Netcode first; Vivox voice later | |
| Hosting | Docker on one VPS (login + DB + 1–2 zones), then scale zones horizontally | |

Client architecture: the client is **server-authoritative**. It sends only inputs and intents (swing velocities, spell gestures, movement). The server validates hits, damage, loot, and XP.

## 2. VR design pillars
- **Physical combat:** melee damage scales with swing speed and angle. A ray "target lock" assists with MMO-style tab-targeting. Spells are cast with hand gestures or a radial menu.
- **Wrist UI:** look at your left wrist to see HP/MP/CP and the menu (inventory, skills, clan, map, chat).
- **Comfort:** teleport, smooth, or snap turning, plus a vignette and a seated mode. These settings are always available.
- **Quest performance:** each zone has a budget of about 150k tris on screen. Use baked lighting, GPU instancing, LODs, and impostors for remote players.

## 3. Game systems (target scope)
- 4 races and 3 base archetypes (Warrior, Mystic, Ranger), with class transfers at levels 20, 40, and 76
- Leveling, XP and SP, skill trees, and gear grades (None → D → C → B → A → S)
- Mobs, raid bosses, drops and spoils, crafting, enchanting (with a risk of breaking items), and private stores
- Parties, clans, alliances, clan halls, and **castle sieges**
- Open-world PvP with a karma/outlaw system, plus a ranked arena (the "Grand Tournament")
- Quests, NPC towns, teleporters, and seasonal events

## 4. Roadmap

| Phase | Deliverable | Status |
|---|---|---|
| **0. Foundation** | Folder structure, placeholder art, **VR login scene** with an in-world keyboard, auth service interface (mock + HTTP) | ✅ in progress |
| **0.5 Training Grounds** | Cube monsters (Lv 1–90), levels 1–95 with an XP curve, 3 professions with **controller-motion skills**, HUD and board, haptics, placeholder SFX | ✅ first pass |
| **0.6 World terrain** | Terrain Generator tool, baked chunk streaming, 4 LODs, biomes, GPU-instanced vegetation, water, colliders near the player | ✅ first pass |
| **0.10 Classic MMO systems** | Crowns, items & bag, 7-slot gear in 6 grades, enchanting (+3 safe, shatter risk), merchants, warehouse, potions & quick buttons, Wine Spirit shots, loot drops, kill quests, champions, raid bosses, social monsters, SP & skill trainer, priestess blessings, death XP penalty, sit/rest, targeting with con colours, system log, teleport fees, Scroll of Return | ✅ first pass |
| **0.9 Hunting grounds** | Named monster zones in the wild, level rising with distance from town; wandering/aggressive monsters that fight back; player HP, death → respawn at nearest settlement; gatekeepers teleport to hunts | ✅ first pass |
| **0.8 Places & travel** | Named settlements (villages, hamlets, monasteries, watchtowers, old marani, outposts) and regions; Gatekeeper NPCs teleport between them; "Entering ..." banners; prefab-replaceable vegetation + NPC | ✅ first pass |
| **0.7 Endless open world** | Runtime-generated infinite world (regions, mountain ranges, rivers, lakes, named settlements with vineyard belts), horizon out to 3 km, live editing, interactive map, day/night | ✅ first pass |
| **1. Accounts & online foundation** | Meta sign-in + entitlement, backend (accounts, characters, saves), character select/create, FishNet realm server (editor host or dedicated), player avatars with head/hands/nameplate, distance culling, saves through the realm | ✅ first pass |
| 2. Offline core | Locomotion presets, player stats, melee and spell combat, target lock, mob AI, loot, wrist UI, inventory | |
| 3. Online | **Server-authoritative** monsters, combat, loot, inventory and shops (rules move from client to realm); chat; several realm processes | next |
| 4. MMO systems | Parties, clans, quests, NPC shops, crafting, enchanting, gear grades | |
| 5. PvP and endgame | Karma PvP, raid bosses, castle sieges, arena | |
| 6. Ship | Content, optimization, Meta Horizon Store submission | |

## 4a. Online (Meta login + FishNet + own backend)

**Flow:** Login scene → Meta Platform SDK (initialise, entitlement, user + user proof) → `POST /api/auth/meta` (backend asks Meta's `user_nonce_validate`) → JWT → character list/create → `GET /api/realm` → FishNet connect → `JoinRequest{token, characterId}` → realm calls `POST /internal/join` → character + saved state → client loads the world → `EnterWorld` → realm spawns `Net_Avatar`.

**Parts**
- `Server/VinoAge.Backend`: accounts (one per Meta user), characters (max 3, unique names), `StateJson` save column, `/internal/*` for the realm (header `X-Server-Key`). See `Server/README.md`.
- `Runtime/Online`: `OnlineConfig` (Resources/VinoAgeOnline: backend URL, Meta app id, dev login, editor-hosts-realm), `BackendClient`, `MetaPlatform`, `SaveStore`.
- `Runtime/Online/Net`: `VinoAuthenticator`, `RealmServer` (sessions, one login per account, sanity-checked saves flushed every 20 s and on leave), `RealmClient` (join, world load, save reports, disconnect → back to login), `NetworkAvatar` (pose 15 Hz, teleport snap, nameplate, profession tint).
- Editor: VinoAge > Online > Settings / Rebuild Network Prefabs / Build Realm Server Scene / Build Realm Server (Linux | Windows local test).
- Visibility: FishNet `DistanceCondition`, 150 m (`Prefabs/Online/PlayerDistance.asset`).

**Transitional (to fix in phase 3):** the client still runs combat, loot and the bag and reports its save; the realm only sanity-checks it (level can rise by at most 5 per report). Monsters are still local to each player.

## 4b. Professions (first pass, tune in `ProfessionDatabase.cs` / `LevelTable.cs`)
| Profession | Lv 1 | Lv 5 | Lv 15 |
|---|---|---|---|
| **Vinewarden** (sword) | Blade Strike: swing through a target; damage scales with swing speed | Crimson Arc: fast sideways slash hits a cone in front | Earthsplitter: fast downward chop sends a shockwave line forward |
| **Qvevri Mystic** (staff) | Wine Bolt: push a hand forward | Grape Nova: slam both hands down for an area blast | Crimson Meteor: raise both hands to drop a meteor where you look |
| **Thornstalker** (bow) | Thorn Arrow: hold the trigger near the bow, draw back, release | Piercing Shot: hold a full draw for 1 s | Rain of Thorns: shoot straight up to rain arrows ahead |

## 4c. Terrain pipeline (VinoAge > Terrain Generator)
There are two world modes. Pick one in the Terrain Generator window:

- **Endless (default):** the world is generated around the player while they play. It has no edges and nothing is baked to disk. Every height is a pure function of the seed and the world position, so every client, and later the server, gets exactly the same world.
- **Baked:** a fixed-size map generated once in the editor. Only this mode supports the hydraulic erosion pass. Use it for hand-tuned zones such as dungeons or arenas.

### Endless generation (`EndlessGenerator`)
1. **Regions** (about 3 km across) decide whether an area is wide lowland or a mountain range.
2. **Detail layers:** warped continents, softened ridge mountains, hills, and fine detail.
3. **Water:** the "water coverage" value is calibrated once per seed from a sample of the land.
4. **Rivers** follow the zero lines of a warped noise. A wide valley eases the land down toward the river, and a narrow channel cuts below the water level. Rivers fade out where mountain ranges begin.
5. **Settlements:**
   - A world grid places at most one settlement per cell. Each gets a generated Georgian-style name.
   - A settlement is only placed on lowland that is flat enough.
   - Its plaza is flattened to the local average height. The blend widens automatically, so no cliffs form.
   - The plaza itself stays open meadow, and a vineyard belt surrounds it.
6. **Spawn:** the nearest flat lowland to `spawnPoint`, found with a spiral search.

### Runtime (`TerrainStreamer`), shared by both modes
- **Loading:** chunks are generated (Endless) or loaded asynchronously from `Resources/Worlds/<id>/` (Baked), on worker threads.
- **LOD:** 4 levels with skirts. Far LODs get deep skirts so the edge of the streamed area never shows a gap.
- **Uploads** to the GPU are limited per frame.
- **Colliders** exist only near the player and are baked off the main thread.
- **Vegetation** is GPU-instanced and culled by frustum and by distance per layer.
- **Horizon** (Endless only): one coarse mesh out to 3 km. It is built on a worker thread, re-centred as the player moves, and sunk under the detailed chunks. Fog then fades distant mountain ranges instead of cutting them off at 320 m.
- **Live editing:** editing the settings asset rebuilds the world within about 0.35 s, in Play mode too. With **Preview In Editor** turned on, the world also streams around the Scene view camera while you edit. These preview objects are never saved.
- **`DayNightCycle`:** sun, ambient light, fog and sky exposure follow a single `timeOfDay` value, which a server can sync later.

### Places, names & travel
- **Starting town:** *Qvevri Crossing*. You can rename it with `spawnName`.
- **Settlements:**
  - A settlement is one of six kinds: Village, Hamlet, Monastery, Watchtower, Old Marani (wine cellar) or Outpost.
  - Each gets an invented Georgian-flavoured name, such as *Monastery of Shilvari* or *Old Marani of Ghvirisi*, and a gatekeeper with a random name.
- **Regions** are named from their terrain, for example *Thornspine Range*, *Mistwater Mere*, *Ashwood Forest* or *Saperavi Hills*. The names show on the map and in "Entering ..." banners as you travel.
- **`WorldPopulator`** (on the World object) spawns a Gatekeeper at every settlement within 220 m of the player.
- **Travel menu:**
  - Walk within 3 m of a gatekeeper and a menu opens. It lists the starting town plus the nearest settlements within 6 km.
  - Use a ray or poke to pick a button. **Farewell** closes the menu until you step away.
  - The teleport fades to black, loads the ground at the destination, and leaves you facing that place's gatekeeper.

### Mountains
- The tallest peaks reach about 340 m (`heightScale`).
- **Big ranges:** `mountainCoverage` controls how much of the world they cover. `massifVariation` decides whether a range is a towering, snow-capped massif or low and rolling. The core of a range always climbs higher than its foothills.
- **Standalone mountains:** knolls, buttes and lone peaks rise from the lowlands. `peakCoverage` sets how many, `peakSpacing` how far apart, `peakScale` their footprint and `peakStrength` their height.
- Rivers fade out where any mountain rises. Settlements avoid rough ground.

### Hunting grounds
- **Placement:**
  - Hunting grounds are generated between settlements and never overlap villages or vineyards. They are 35–60 m across and stay on dry land.
  - Each has a name chosen from the terrain, for example *Gravemoss Hollow*, *Redfang Barrows* or *Cinder Gorge*.
- **Level:** monster level rises with distance from Qvevri Crossing. A ground at about 0.4 km is Lv 1–5, one at 2 km is around Lv 25, and around Lv 90 is reached at `levelDistance` (7 km).
- **Monsters** come from `WorldSettings.monsters`. Each type has a prefab, a level range, an aggressive flag, speed, HP/XP multipliers and a weight. A ground uses one or two of the types that fit its level range.
  - Tusked Boar: Lv 1–22, passive.
  - Thornhound: Lv 6–40, aggressive.
  - Vine Golem: Lv 14–45, passive.
  - Stone Golem: Lv 30–66, aggressive.
  - Wine Wraith: Lv 45–85, aggressive.
  - Ancient Colossus: Lv 70–95, aggressive and rare.
- **Monster behaviour (`MonsterAI`):**
  - Monsters wander around their spawn point. Aggressive ones charge when you come within about 10 m; passive ones fight back when hit.
  - They melee you, with damage scaling by level difference.
  - They give up when pulled 25 m past the ground's edge or when you are more than 70 m away, then walk home and heal.
  - After dying they respawn at home 25 s later.
- **Player:**
  - HP regenerates after 6 s out of combat.
  - Each hit shows a red flash and a damage number.
  - At 0 HP: "You have fallen", then a fade to the nearest settlement with full HP. There is no XP penalty yet.
- **Gatekeepers** list up to 4 hunting grounds, at most one per 10-level bracket, sorted by level. You arrive just outside the ground's edge, facing it.
- **Map:** the generator window draws hunting grounds as red rings with their name and level range.

### Classic MMO systems (0.10)
All of these are offline-first. The save lives in PlayerPrefs per account, under `vinoage.inventory.<user>`, and moves to the server in the online phase.

- **Economy:**
  - The currency is **Crowns**.
  - Monsters drop a loot pouch on the ground; walk over it to pick it up. A pouch can hold crowns, trophies, potions, Wine Spirits, Scrolls of Return, and rarely enchant scrolls or gear.
  - Champions drop about 5× more, and raid bosses drop a hoard.
- **Gear:**
  - There are 7 slots: weapon, helm, chest, gloves, boots, necklace and ring.
  - There are 6 grades: Plain (1), Bronze (20), Iron (40), Silver (52), Golden (61) and Amber (76).
  - Weapons match a profession: sword, staff or bow. Any other weapon gives only half its attack.
- **Enchanting:** enchant scrolls are graded and come as weapon or armor scrolls. Enchanting is always safe up to +3. Beyond that it succeeds about 66% of the time, and a failure shatters the item into Wine Crystals. The maximum is +16.
- **Stats:**
  - Atk = level base × profession + weapon, multiplied by blessings.
  - Def from armor soaks part of each hit.
  - The necklace adds HP; the ring adds crit chance.
  - Skill levels multiply damage, and Wine Spirits multiply it by 1.8. Each hit uses one Wine Spirit of the weapon's grade, and they can be toggled in Stats.
- **Townsfolk per settlement:** gatekeeper, plus:

  | Settlement | Townsfolk |
  |---|---|
  | Town | Merchant, Warehouse Keeper, Village Elder, Priestess, Skill Trainer |
  | Village | Merchant, Warehouse Keeper, Village Elder |
  | Monastery | Priestess, Skill Trainer, Village Elder |
  | Wine cellar | Merchant, Warehouse Keeper |
  | Hamlet | Merchant |
  | Outpost and watchtower | Merchant, Village Elder |
- **What townsfolk do:**
  - **Merchant:** sells potions, scrolls, Wine Spirits and gear of your grade and the one below. Buys anything back at half price.
  - **Warehouse Keeper:** storage, shared across all warehouses.
  - **Village Elder:** kill quests from nearby hunting grounds that fit your level, at most 5 active. Rewards are XP, Crowns, SP and items, and you can claim them at any elder.
  - **Priestess:** 5 blessings lasting 20 minutes each. Free up to level 40, paid after that.
  - **Skill Trainer:** spend SP (1/8 of the XP you earn) to raise skill levels 1–10. Each level adds +10% power.
- **Monsters:**
  - About 5% are champions: gold aura, ×6 HP, ×5 XP.
  - About one hunting ground in five is the lair of a named raid boss: red aura, ×30 HP, ×25 XP, respawns after 10 minutes, and is shown in the banner and the gatekeeper menu.
  - Monsters of the same kind join a fight when one of them is hit.
- **Player:**
  - Dying from level 5 costs 4% of the current level's XP.
  - Sitting triples regeneration.
  - Gatekeepers charge Crowns from level 20.
  - A Scroll of Return takes you to the nearest settlement.
  - Point at a monster (right controller, or your view on desktop) to target it. The target panel shows a difficulty colour: grey / green / blue / white / yellow / orange / red.
- **Controls:**

  | Action | Controller | Keyboard |
  |---|---|---|
  | Menu | Y or left menu button | Tab or I |
  | Healing Draught | X | H |
  | Mana Draught | A | J |
  | Sit / stand | B | Z |

  The menu has tabs for Bag, Gear, Stats, Skills, Quests and Log. The HUD shows potions, Wine Spirits, Crowns, blessings and the last 3 system messages.
- **Placeholders:** `NPC_Townsfolk.prefab` and `Loot_Bag.prefab` in `Prefabs/Placeholders/World/`.

### Replacing assets (prefabs)
- **Vegetation:** each layer has a `prefab`, and placeholders live in `Prefabs/Placeholders/World/Veg_*.prefab`.
  - Every MeshRenderer in the prefab is drawn GPU-instanced. If it has a LODGroup, only LOD0 is used.
  - The prefab's own colliders become pooled collision proxies near the player. If it has none, a capsule is used.
- **Monsters:** `Prefabs/Placeholders/World/Mon_*.prefab`, or set any prefab on a monster type. The prefab is visual only: feet at the pivot, facing +Z. Its colliders are the hit boxes; if it has none, a capsule is fitted.
- **Gatekeeper:** `Prefabs/Placeholders/World/NPC_Gatekeeper.prefab` is visual only. Renderers named `Robe*` get a random colour.
- **Ground and water:** swap the detail texture in `Materials/World/M_Terrain.mat` and edit `M_Water.mat`.

### Tool
- **Interactive map:** drag to pan, use the wheel to zoom, and click to fly the Scene view to that spot. Settlement names and the streaming radius are drawn on it.
- **Controls:** Live Scene Preview, a seed dice button, Go to Spawn, and Build World Scene.

### Quest budget at the defaults
- About 78 chunks loaded, with about 55k terrain triangles on screen.
- The horizon mesh is about 18k triangles in 1 draw call.
- Endless mode uses 0 KB on disk.

### Known limits
- Past roughly 5–10 km from the origin, float precision will make VR jitter. A floating origin is needed before the world is opened that far.
- Endless mode has no erosion.

## 5. Project layout
```
Assets/VinoAge/
  Art/Generated/     placeholder PNGs (replace freely, keep the file names)
  Materials/         generated materials
  Prefabs/Placeholders/  primitive-built props (pillars, brazier, altar...)
  Scenes/            Login.unity, (later) CharacterSelect.unity, World_*.unity
  Scripts/Runtime/   Auth/, UI/, Core/
  Scripts/Editor/    scene builders and tools
Tools/               Python placeholder-art generator
Docs/                design docs (this file)
```

## 6. Replacing placeholder assets
- **Images:** overwrite the PNG in `Assets/VinoAge/Art/Generated/` with a new file of the same name. Unity reimports it and every reference updates.
- **Models:** open the prefab in `Prefabs/Placeholders/`, delete the primitive children, and drop your model in. Every instance in every scene updates.
- **Backend:** set `AuthServiceMode` to `Http` and fill in `Base Url` on the `LoginController` object.

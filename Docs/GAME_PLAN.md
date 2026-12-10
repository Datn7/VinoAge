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
| Netcode | Netcode for GameObjects plus Unity Transport, with headless Linux **dedicated servers**, one process per zone | First-party; Multiplayer Center is already in the project |
| Backend | ASP.NET Core Web API plus PostgreSQL | Same language as the client; handles accounts, characters, inventory, clans, and the market |
| Auth | Login API issues a JWT; zone servers validate the token on connect | |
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
| 1. Accounts | ASP.NET backend (register/login/JWT), server list, **character select and creation** scene (race, class, appearance) | |
| 2. Offline core | Locomotion presets, player stats, melee and spell combat, target lock, mob AI, loot, wrist UI, inventory | |
| 3. Online | NGO dedicated server, player sync, server-authoritative combat, chat, zone handoff | |
| 4. MMO systems | Parties, clans, quests, NPC shops, crafting, enchanting, gear grades | |
| 5. PvP and endgame | Karma PvP, raid bosses, castle sieges, arena | |
| 6. Ship | Content, optimization, Meta Horizon Store submission | |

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

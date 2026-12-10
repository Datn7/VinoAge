using System.IO;
using UnityEditor;
using UnityEngine;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// VinoAge > Capture Player-Eye Preview: renders the open scene from a standing player's
    /// eye position (0, 1.6, 0) to Temp/vinoage_preview.png. Also triggered by creating
    /// Temp/vinoage_capture.request; Temp/vinoage_rebuild.request rebuilds a scene ("training", "world", else Login).
    /// </summary>
    [InitializeOnLoad]
    static class PreviewCapture
    {
        const string RequestFile = "Temp/vinoage_capture.request";
        const string RebuildFile = "Temp/vinoage_rebuild.request";
        const string OutputFile = "Temp/vinoage_preview.png";
        static double nextCheck;

        static PreviewCapture() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 1.0;
            if (File.Exists(RebuildFile))
            {
                var which = File.ReadAllText(RebuildFile).Trim();
                File.Delete(RebuildFile);
                if (which == "play" || which == "play login")
                {
                    if (!Application.isPlaying)
                    {
                        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(which == "play login"
                            ? LoginSceneBuilder.ScenePath
                            : WorldTools.ScenePath(WorldTools.GetOrCreateDefault()));
                        EditorApplication.isPlaying = true;
                    }
                    return;
                }
                if (which == "stop") { EditorApplication.isPlaying = false; return; }
                if (which == "training") TrainingGroundsBuilder.Build();
                else if (which == "world") WorldTools.BakeBuildAndPreview();
                else if (which.StartsWith("tp ") && Application.isPlaying && VinoAge.World.WorldPopulator.Instance != null)
                {
                    // dev: "tp N" teleports to the Nth destination offered at the starting town
                    var pop = VinoAge.World.WorldPopulator.Instance;
                    var list = pop.Destinations(pop.streamer.Generator.Spawn);
                    int n = Mathf.Clamp(int.Parse(which.Substring(3)), 0, list.Count - 1);
                    pop.TeleportTo(list[n]);
                    VinoAge.World.WorldPopulator.Arrival(list[n], out var a, out float arriveYaw);
                    Debug.Log($"[VinoAge] Teleporting to {list[n].displayName} at {a} yaw {arriveYaw:0}");
                }
                else if (which == "near" && Application.isPlaying && VinoAge.World.WorldPopulator.Instance != null)
                {
                    // dev: stand 2 m in front of the gatekeeper of the settlement you're in (opens its menu)
                    var pop = VinoAge.World.WorldPopulator.Instance;
                    var cam = Camera.main.transform.position;
                    var here = pop.streamer.Generator.SettlementAt(cam.x, cam.z);
                    if (here != null)
                    {
                        VinoAge.World.WorldPopulator.Placement(here, out var npc, out var facing);
                        var stand = npc + facing * 2f;
                        var look = npc - stand;
                        VinoAge.World.PlayerTeleport.To(pop, new Vector3(stand.x, 0, stand.y), Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg);
                        Debug.Log("[VinoAge] Standing next to the gatekeeper of " + here.displayName);
                    }
                }
                else if (which.StartsWith("hunt ") && Application.isPlaying && VinoAge.World.WorldPopulator.Instance != null)
                {
                    // dev: "hunt N" teleports to the Nth hunting ground offered at the starting town
                    var pop = VinoAge.World.WorldPopulator.Instance;
                    var from = pop.streamer.Generator.Spawn.center;
                    var list = pop.HuntingDestinations(from);
                    if (list.Count > 0)
                    {
                        int n = Mathf.Clamp(int.Parse(which.Substring(5)), 0, list.Count - 1);
                        pop.TeleportTo(list[n], from);
                        Debug.Log($"[VinoAge] Hunting at {list[n].name} ({list[n].LevelLabel}) centre {list[n].center} r {list[n].radius:0}");
                    }
                }
                else if (which == "approach" && Application.isPlaying)
                {
                    // dev: stand 4 m from the nearest living monster, facing it
                    var cam = Camera.main.transform.position;
                    VinoAge.Gameplay.TrainingTarget best = null;
                    foreach (var t in VinoAge.Gameplay.TrainingTarget.All)
                        if (t.IsAlive && (best == null || (t.transform.position - cam).sqrMagnitude < (best.transform.position - cam).sqrMagnitude)) best = t;
                    if (best != null && VinoAge.World.WorldPopulator.Instance != null)
                    {
                        var to = best.transform.position;
                        var dir = cam - to; dir.y = 0; dir = dir.normalized;
                        var stand = to + dir * 4f;
                        var look = to - stand;
                        VinoAge.World.PlayerTeleport.To(VinoAge.World.WorldPopulator.Instance, stand, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg);
                        Debug.Log($"[VinoAge] Approaching {best.displayName} Lv {best.level} at {to}");
                    }
                }
                else if (which == "strike" && Application.isPlaying && VinoAge.Gameplay.PlayerProgress.Instance != null)
                {
                    // dev: one player-strength hit on the nearest monster (as if swung at)
                    var cam = Camera.main.transform.position;
                    VinoAge.Gameplay.TrainingTarget best = null;
                    foreach (var t in VinoAge.Gameplay.TrainingTarget.All)
                        if (t.IsAlive && (best == null || (t.transform.position - cam).sqrMagnitude < (best.transform.position - cam).sqrMagnitude)) best = t;
                    if (best != null)
                    {
                        var pp = VinoAge.Gameplay.PlayerProgress.Instance;
                        best.TakeDamage(pp.Damage * 4f, best.AimPoint);
                        Debug.Log($"[VinoAge] Struck {best.displayName}: {best.Hp:0}/{best.MaxHp:0}, player XP {pp.Xp} Lv {pp.Level}");
                    }
                }
                else if (which.StartsWith("hurt ") && Application.isPlaying && VinoAge.Gameplay.PlayerProgress.Instance != null)
                {
                    var pp = VinoAge.Gameplay.PlayerProgress.Instance;
                    pp.TakeDamage(float.Parse(which.Substring(5)), "dev");
                    Debug.Log($"[VinoAge] Player HP {pp.Hp:0}/{pp.MaxHp:0} dead={pp.IsDead}");
                }
                else if (which == "status" && Application.isPlaying && VinoAge.Gameplay.PlayerProgress.Instance != null)
                {
                    var pp = VinoAge.Gameplay.PlayerProgress.Instance;
                    int alive = 0;
                    foreach (var t in VinoAge.Gameplay.TrainingTarget.All) if (t.IsAlive) alive++;
                    Debug.Log($"[VinoAge] Status: Lv {pp.Level} HP {pp.Hp:0}/{pp.MaxHp:0} dead={pp.IsDead} pos {Camera.main.transform.position} monsters alive {alive}/{VinoAge.Gameplay.TrainingTarget.All.Count}");
                }
                else if (Application.isPlaying && DevHook(which)) { }
                else if (which == "login") LoginSceneBuilder.Build();
                else if (!which.StartsWith("tp ") && which != "near" && !Application.isPlaying)
                    Debug.LogWarning("[VinoAge] Unknown rebuild request: " + which);
            }
            if (!File.Exists(RequestFile)) return;
            var args = File.ReadAllText(RequestFile).Trim();
            File.Delete(RequestFile);
            if (args == "main" && Camera.main != null)
            {
                // capture exactly what the player's camera sees (used after teleports in Play mode)
                var e = Camera.main.transform.eulerAngles;
                Capture(e.x, e.y, Camera.main.transform.position);
                return;
            }
            var parts = args.Split(' ');
            float pitch = parts.Length > 0 && float.TryParse(parts[0], out var p) ? p : 10f;
            float yaw = parts.Length > 1 && float.TryParse(parts[1], out var y) ? y : 0f;
            var pos = new Vector3(0, 1.6f, 0);
            if (parts.Length >= 5 && float.TryParse(parts[2], out var px) && float.TryParse(parts[3], out var py) &&
                float.TryParse(parts[4], out var pz)) pos = new Vector3(px, py, pz);
            Capture(pitch, yaw, pos);
        }

        [MenuItem("VinoAge/Capture Player-Eye Preview", priority = 20)]
        static void CaptureMenu() => Capture(10f, 0f, new Vector3(0, 1.6f, 0));

        static void Capture(float pitch, float yaw, Vector3 pos)
        {
            // streamed worlds: make sure the ground around the shot exists
            foreach (var ts in Object.FindObjectsByType<VinoAge.World.TerrainStreamer>(FindObjectsSortMode.None))
                if (ts.settings != null) ts.LoadAroundImmediate(pos, ts.settings.loadRadius);
            var go = new GameObject("PreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, 0));
                cam.farClipPlane = 3000f;
                cam.fieldOfView = 90f;
                cam.nearClipPlane = 0.05f;
                cam.clearFlags = CameraClearFlags.Skybox;
                var rt = new RenderTexture(1600, 1200, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(OutputFile, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
                Debug.Log("[VinoAge] Preview saved: " + Path.GetFullPath(OutputFile));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    
        /// <summary>Play-mode test hooks for the RPG systems (menus, NPCs, loot, inventory).</summary>
        static bool DevHook(string which)
        {
            var parts = which.Split(' ');
            var inv = VinoAge.Gameplay.PlayerInventory.Instance;
            var pop = VinoAge.World.WorldPopulator.Instance;
            var cam = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            switch (parts[0])
            {
                case "menu":
                    if (VinoAge.Gameplay.PlayerMenu.Instance == null) return false;
                    if (parts.Length > 1 && parts[1] == "close") VinoAge.Gameplay.PlayerMenu.Instance.Close();
                    else VinoAge.Gameplay.PlayerMenu.Instance.Open(parts.Length > 1 ? int.Parse(parts[1]) : 0);
                    Debug.Log("[VinoAge] Menu " + which);
                    return true;
                case "npc":
                {
                    // "npc Merchant": stand 2 m in front of that townsperson in this settlement (its menu opens)
                    if (pop == null) return false;
                    VinoAge.World.ServiceNPC best = null;
                    foreach (var n in pop.Townsfolk)
                        if (n.Role.ToString() == parts[1] && (best == null || (n.transform.position - cam).sqrMagnitude < (best.transform.position - cam).sqrMagnitude)) best = n;
                    if (best == null) { Debug.Log("[VinoAge] No " + parts[1] + " nearby"); return true; }
                    var at = best.transform.position + best.transform.forward * 2f;
                    var look = best.transform.position - at;
                    VinoAge.World.PlayerTeleport.To(pop, at, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg);
                    Debug.Log($"[VinoAge] Standing at {best.RoleTitle()} {best.PersonName} of {best.Home.displayName}");
                    return true;
                }
                case "kill":
                {
                    VinoAge.Gameplay.TrainingTarget best = null;
                    foreach (var t in VinoAge.Gameplay.TrainingTarget.All)
                        if (t.IsAlive && (parts.Length < 2 || t.rank.ToString() == parts[1]) &&
                            (best == null || (t.transform.position - cam).sqrMagnitude < (best.transform.position - cam).sqrMagnitude)) best = t;
                    if (best == null) return true;
                    Debug.Log($"[VinoAge] Killing {best.displayName} Lv {best.level} rank {best.rank}");
                    best.TakeDamage(best.MaxHp * 10f, best.AimPoint);
                    return true;
                }
                case "loot":
                    foreach (var b in new System.Collections.Generic.List<VinoAge.World.LootBag>(VinoAge.World.LootBag.All))
                        if ((b.transform.position - cam).magnitude < 60f) b.Collect();
                    Debug.Log("[VinoAge] Looted");
                    return true;
                case "give":
                    if (inv == null) return false;
                    inv.Add(parts[1], parts.Length > 2 ? int.Parse(parts[2]) : 1);
                    return true;
                case "inv":
                {
                    if (inv == null) return false;
                    var sb = new System.Text.StringBuilder($"[VinoAge] Inventory: {inv.Crowns} Cr, {inv.Sp} SP, Atk {VinoAge.Gameplay.PlayerProgress.Instance.Damage:0} Def {VinoAge.Gameplay.PlayerProgress.Instance.Defense:0} HP {VinoAge.Gameplay.PlayerProgress.Instance.MaxHp:0} | ");
                    foreach (var it in inv.Items) sb.Append($"{it.id}x{it.count}+{it.enchant}; ");
                    sb.Append("| equipped: ");
                    for (int i = 0; i < VinoAge.Gameplay.PlayerInventory.SlotCount; i++)
                    {
                        var e = inv.Equipped((VinoAge.Gameplay.EquipSlot)i);
                        if (e != null) sb.Append($"{e.id}+{e.enchant}; ");
                    }
                    sb.Append("| quests: ");
                    foreach (var q in inv.Quests) sb.Append($"{q.title} {q.have}/{q.need}; ");
                    sb.Append("| log: ");
                    var log = VinoAge.Gameplay.SystemLog.Entries;
                    for (int i = Mathf.Max(0, log.Count - 6); i < log.Count; i++) sb.Append(log[i].text + " / ");
                    Debug.Log(sb.ToString());
                    return true;
                }
                case "equipall":
                    if (inv == null) return false;
                    foreach (var it in new System.Collections.Generic.List<VinoAge.Gameplay.ItemStack>(inv.Items))
                        if (it.Def.Equippable && inv.CanEquip(it.Def, out _)) inv.Equip(it);
                    return true;
                case "enchant":
                {
                    // "enchant e_armor_0": read that scroll on the first valid target
                    if (inv == null) return false;
                    var scroll = inv.Find(parts[1]);
                    if (scroll == null) return true;
                    var targets = inv.EnchantTargets(scroll.Def);
                    if (targets.Count > 0) inv.Enchant(scroll, targets[0]);
                    return true;
                }
                case "quest":
                {
                    if (pop == null || inv == null) return false;
                    var st = pop.streamer.Generator.SettlementAt(cam.x, cam.z) ?? pop.streamer.Generator.Spawn;
                    var offers = pop.QuestsFor(st, VinoAge.Gameplay.PlayerProgress.Instance.Level);
                    if (offers.Count > 0) inv.Accept(offers[0]);
                    Debug.Log($"[VinoAge] {offers.Count} quests offered at {st.displayName}");
                    return true;
                }
                case "claim":
                    if (inv == null) return false;
                    foreach (var q in new System.Collections.Generic.List<VinoAge.Gameplay.QuestState>(inv.Quests)) if (q.Done) inv.Claim(q);
                    return true;
                case "bless":
                    foreach (var b in VinoAge.Gameplay.PlayerBuffs.Blessings) VinoAge.Gameplay.PlayerBuffs.Instance.Apply(b, 1200f);
                    return true;
                case "reset":
                    if (inv != null) inv.ResetAll();
                    VinoAge.Gameplay.PlayerProgress.Instance.ResetProgress();
                    return true;
                case "boss":
                {
                    // teleport next to the nearest raid boss lair offered from spawn
                    if (pop == null) return false;
                    var gen = pop.streamer.Generator;
                    foreach (var g in gen.HuntingGroundsWithin(gen.Spawn.center, 3000f))
                        if (g.raidBoss != null)
                        {
                            pop.TeleportTo(g, gen.Spawn.center);
                            Debug.Log($"[VinoAge] Lair of {g.raidBoss} at {g.name} ({g.LevelLabel})");
                            break;
                        }
                    return true;
                }
                case "click":
                {
                    // click a visible UI button by GameObject name, e.g. "click Enter Button"
                    var name = which.Substring(6);
                    foreach (var b in Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
                        if (b.name == name && b.isActiveAndEnabled)
                        {
                            Debug.Log($"[VinoAge] click {name} (interactable {b.interactable})");
                            b.onClick.Invoke();
                            return true;
                        }
                    Debug.LogWarning("[VinoAge] No active button named " + name);
                    return true;
                }
                case "type":
                {
                    // put text into the first active input field, e.g. "type Saperavi"
                    var f = Object.FindAnyObjectByType<TMPro.TMP_InputField>();
                    if (f != null) f.text = which.Substring(5);
                    return true;
                }
                case "say":
                {
                    // log every visible TMP text on world canvases (what the login window shows)
                    foreach (var t in Object.FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsSortMode.None))
                        if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && t.GetComponentInParent<VinoAge.UI.VRKeyboard>() == null)
                            Debug.Log($"[VinoAge] ui {t.transform.parent.name}/{t.name}: {t.text}");
                    return true;
                }
                case "net":
                {
                    var server = VinoAge.Online.Net.RealmServer.Instance;
                    Debug.Log($"[VinoAge] net: inRealm {VinoAge.Online.Net.RealmClient.InRealm}, online save {VinoAge.Online.SaveStore.IsOnline}, " +
                              $"server {(server != null && server.IsRunning)}, sessions {(server != null ? server.Sessions.Count : 0)}");
                    foreach (var a in Object.FindObjectsByType<VinoAge.Online.Net.NetworkAvatar>(FindObjectsSortMode.None))
                        Debug.Log($"[VinoAge] avatar {a.CharacterName} Lv {a.Level} owner {a.IsOwner} at {a.transform.position}");
                    return true;
                }
            }
            return false;
        }
}
}

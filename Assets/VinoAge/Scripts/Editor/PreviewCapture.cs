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
                if (which == "play")
                {
                    if (!Application.isPlaying)
                    {
                        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(WorldTools.ScenePath(WorldTools.GetOrCreateDefault()));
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
                else if (which == "login") LoginSceneBuilder.Build();
                else if (!which.StartsWith("tp ") && which != "near")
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
    }
}

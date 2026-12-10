using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VinoAge.World;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// VinoAge > Terrain Generator.
    /// Endless worlds: live map (drag = pan, wheel = zoom, click = fly the Scene view there),
    /// live 3D streaming around the Scene camera, everything regenerates as you edit settings.
    /// Baked worlds: preview, bake chunk files, static 3D preview.
    /// </summary>
    public class WorldGeneratorWindow : EditorWindow
    {
        [SerializeField] WorldSettings settings;
        [SerializeField] Vector2 mapCenter;
        [SerializeField] float mapSizeKm = 4f;
        [SerializeField] bool autoRefresh = true;
        [SerializeField] bool showNames = true;

        Editor inspector;
        Vector2 scroll;
        Texture2D heightTex, biomeTex, mapTex;
        WorldHeightfield last;
        EndlessGenerator gen;
        readonly List<Settlement> settlements = new List<Settlement>();
        Vector2 mapTexCenter;
        float mapTexSize;
        double refreshAt = -1;
        bool dragging;
        Vector2 dragOffsetPx;
        string mapInfo = "";

        const int MapRes = 320;

        [MenuItem("VinoAge/Terrain Generator", priority = 10)]
        static void Open() => GetWindow<WorldGeneratorWindow>("VinoAge Terrain").minSize = new Vector2(460, 640);

        void OnEnable()
        {
            if (settings == null) settings = AssetDatabase.LoadAssetAtPath<WorldSettings>(WorldTools.DefaultSettingsPath);
            WorldSettings.Changed += OnSettingsChanged;
            EditorApplication.update += OnEditorUpdate;
            SceneView.duringSceneGui += OnSceneGui;
            if (settings != null && settings.mode == WorldMode.Endless) refreshAt = 0;
        }

        void OnDisable()
        {
            WorldSettings.Changed -= OnSettingsChanged;
            EditorApplication.update -= OnEditorUpdate;
            SceneView.duringSceneGui -= OnSceneGui;
            if (inspector != null) DestroyImmediate(inspector);
            if (mapTex != null) DestroyImmediate(mapTex);
        }

        void OnSettingsChanged(WorldSettings s)
        {
            if (s != settings) return;
            gen = null;
            if (autoRefresh && s.mode == WorldMode.Endless) refreshAt = EditorApplication.timeSinceStartup + 0.4;
        }

        void OnEditorUpdate()
        {
            if (refreshAt >= 0 && EditorApplication.timeSinceStartup >= refreshAt)
            {
                refreshAt = -1;
                RefreshMap();
            }
        }

        void OnSceneGui(SceneView sv) => Repaint(); // keep the camera marker on the map in sync

        // ------------------------------------------------------------------ GUI
        void OnGUI()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("VinoAge Terrain Generator", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (WorldSettings)EditorGUILayout.ObjectField("World Settings", settings, typeof(WorldSettings), false);
                if (next != settings) { settings = next; last = null; gen = null; refreshAt = 0; }
                if (GUILayout.Button("Default", GUILayout.Width(70))) { settings = WorldTools.GetOrCreateDefault(); gen = null; refreshAt = 0; }
            }
            if (settings == null)
            {
                EditorGUILayout.HelpBox("Create or pick a World Settings asset to start.", MessageType.Info);
                if (GUILayout.Button("Create Default World (Kakheti)", GUILayout.Height(30)))
                    settings = WorldTools.GetOrCreateDefault();
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                var mode = (WorldMode)EditorGUILayout.EnumPopup("Mode", settings.mode);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(settings, "World mode");
                    settings.mode = mode;
                    EditorUtility.SetDirty(settings);
                    settings.NotifyChanged();
                    refreshAt = 0;
                }
                EditorGUI.BeginChangeCheck();
                int seed = EditorGUILayout.IntField("Seed", settings.seed);
                if (GUILayout.Button("🎲", GUILayout.Width(28))) seed = Random.Range(1, 999999);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(settings, "World seed");
                    settings.seed = seed;
                    EditorUtility.SetDirty(settings);
                    settings.NotifyChanged();
                }
            }

            DrawStats();
            if (settings.mode == WorldMode.Endless) DrawEndless();
            else DrawBaked();

            EditorGUILayout.Space(6);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Editor.CreateCachedEditor(settings, null, ref inspector);
            inspector.OnInspectorGUI();
            if (GUILayout.Button("Reset zones + vegetation to defaults"))
            {
                Undo.RecordObject(settings, "Reset world defaults");
                settings.ResetToDefaults();
                EditorUtility.SetDirty(settings);
                settings.NotifyChanged();
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawEndless()
        {
            bool live = WorldTools.IsLivePreviewOn(settings);
            using (new EditorGUILayout.HorizontalScope())
            {
                var c = GUI.backgroundColor;
                if (live) GUI.backgroundColor = new Color(0.5f, 1f, 0.6f);
                if (GUILayout.Button(live ? "● Live Scene Preview: ON" : "○ Live Scene Preview: OFF", GUILayout.Height(28)))
                    WorldTools.SetLivePreview(settings, !live);
                GUI.backgroundColor = c;
                if (GUILayout.Button("Build World Scene", GUILayout.Height(28))) WorldTools.BuildWorldScene(settings);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Go to Spawn"))
                {
                    gen ??= new EndlessGenerator(settings);
                    mapCenter = gen.Spawn.center;
                    RefreshMap();
                    WorldTools.FocusSceneView(settings, mapCenter);
                }
                if (GUILayout.Button("Map ← Scene Camera") && SceneView.lastActiveSceneView != null)
                {
                    var p = SceneView.lastActiveSceneView.camera.transform.position;
                    mapCenter = new Vector2(p.x, p.z);
                    RefreshMap();
                }
                if (GUILayout.Button("Refresh Map")) RefreshMap();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                mapSizeKm = EditorGUILayout.Slider("Map size (km)", mapSizeKm, 0.5f, 32f);
                if (EditorGUI.EndChangeCheck()) refreshAt = EditorApplication.timeSinceStartup + 0.25;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                autoRefresh = GUILayout.Toggle(autoRefresh, "Auto refresh on edit");
                showNames = GUILayout.Toggle(showNames, "Settlement names");
            }

            if (mapTex == null) return;
            float w = Mathf.Min(position.width - 12, 520);
            var rect = GUILayoutUtility.GetRect(w, w, GUILayout.ExpandWidth(false));
            rect.x = (position.width - w) * 0.5f;
            HandleMapInput(rect);

            GUI.BeginClip(rect);
            var inner = new Rect(dragOffsetPx.x, -dragOffsetPx.y, rect.width, rect.height);
            // texture row 0 = south, GUI y grows downward → flip
            GUI.DrawTextureWithTexCoords(inner, mapTex, new Rect(0, 1, 1, -1));
            DrawMarkers(new Rect(dragOffsetPx.x, -dragOffsetPx.y, rect.width, rect.height));
            GUI.EndClip();
            EditorGUILayout.LabelField(mapInfo, EditorStyles.miniLabel);
            EditorGUILayout.LabelField("Drag = pan · wheel = zoom · click = fly the Scene view there (north is up)", EditorStyles.miniLabel);
            EditorGUILayout.HelpBox("Every settlement gets a Gatekeeper NPC (teleporter) at runtime. Red rings are hunting " +
                "grounds: monster level rises with distance from the starting town (see Level Distance). Vegetation, " +
                "monsters and the Gatekeeper are prefabs in " + WorldPrefabs.PrefabDir + ": replace their contents, or set " +
                "your own prefab on a vegetation layer / monster type below, or on the World object's WorldPopulator.", MessageType.None);
        }

        void DrawBaked()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("1. Generate Preview", GUILayout.Height(28)))
                {
                    last = WorldTools.Generate(settings);
                    heightTex = WorldTools.HeightPreview(settings, last);
                    biomeTex = WorldTools.BiomePreview(settings, last);
                }
                if (GUILayout.Button("2. Bake World Data", GUILayout.Height(28)))
                    WorldTools.Bake(settings);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show 3D Preview in Scene"))
                    WorldTools.BuildScenePreview(settings, last ?? WorldTools.Generate(settings));
                if (GUILayout.Button("Clear 3D Preview")) WorldTools.ClearScenePreview();
                if (GUILayout.Button("Build World Scene")) WorldTools.BuildWorldScene(settings);
            }
            if (heightTex == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                float w = (position.width - 20) / 2f;
                GUILayout.Box(heightTex, GUILayout.Width(w), GUILayout.Height(w));
                GUILayout.Box(biomeTex, GUILayout.Width(w), GUILayout.Height(w));
            }
            EditorGUILayout.LabelField("Left: height (blue = water)   Right: biomes with hill shading (north is up)",
                EditorStyles.miniLabel);
        }

        // ------------------------------------------------------------------ map
        void RefreshMap()
        {
            if (settings == null || settings.mode != WorldMode.Endless) return;
            gen ??= new EndlessGenerator(settings);
            var t0 = EditorApplication.timeSinceStartup;
            var tex = WorldTools.EndlessMap(settings, gen, mapCenter, mapSizeKm * 1000f, MapRes, settlements);
            if (mapTex != null) DestroyImmediate(mapTex);
            mapTex = tex;
            mapTex.hideFlags = HideFlags.HideAndDontSave;
            mapTexCenter = mapCenter;
            mapTexSize = mapSizeKm * 1000f;
            dragOffsetPx = Vector2.zero;
            mapInfo = $"Center {mapCenter.x:0}, {mapCenter.y:0} m · {settlements.Count} settlements · " +
                      $"{(EditorApplication.timeSinceStartup - t0) * 1000:0} ms";
            Repaint();
        }

        Vector2 MapToWorld(Rect r, Vector2 guiPos)
        {
            float u = (guiPos.x - r.x) / r.width - 0.5f, v = 0.5f - (guiPos.y - r.y) / r.height;
            return mapTexCenter + new Vector2(u, v) * mapTexSize;
        }

        Vector2 WorldToMap(Rect r, Vector2 world)
        {
            var d = (world - mapTexCenter) / mapTexSize;
            return new Vector2(r.x + (d.x + 0.5f) * r.width, r.y + (0.5f - d.y) * r.height);
        }

        void HandleMapInput(Rect rect)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when rect.Contains(e.mousePosition) && e.button == 0:
                    GUIUtility.hotControl = id;
                    dragging = false;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    dragging = true;
                    dragOffsetPx += new Vector2(e.delta.x, -e.delta.y);
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (dragging)
                    {
                        mapCenter = mapTexCenter - new Vector2(dragOffsetPx.x, dragOffsetPx.y) / rect.width * mapTexSize;
                        RefreshMap();
                    }
                    else WorldTools.FocusSceneView(settings, MapToWorld(rect, e.mousePosition));
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition):
                    var focus = MapToWorld(rect, e.mousePosition);
                    float k = e.delta.y > 0 ? 1.25f : 0.8f;
                    mapSizeKm = Mathf.Clamp(mapSizeKm * k, 0.5f, 32f);
                    mapCenter = focus + (mapTexCenter - focus) * k; // zoom around the cursor
                    refreshAt = EditorApplication.timeSinceStartup + 0.15;
                    e.Use();
                    break;
            }
        }

        void DrawMarkers(Rect r)
        {
            var label = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = Color.white } };
            var shadow = new GUIStyle(label) { normal = { textColor = new Color(0, 0, 0, 0.8f) } };
            if (showNames && gen != null)
            {
                var regionStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontStyle = FontStyle.BoldAndItalic, fontSize = 13, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f, 0.95f, 0.8f, 0.75f) }
                };
                var regionShadow = new GUIStyle(regionStyle) { normal = { textColor = new Color(0, 0, 0, 0.55f) } };
                var seen = new HashSet<Vector2>();
                for (int y = 0; y < 7; y++)
                for (int x = 0; x < 7; x++)
                {
                    var w = mapTexCenter + new Vector2((x + 0.5f) / 7f - 0.5f, (y + 0.5f) / 7f - 0.5f) * mapTexSize;
                    var reg = gen.RegionAt(w.x, w.y);
                    if (!seen.Add(reg.center)) continue;
                    var rp = WorldToMap(r, reg.center);
                    if (rp.x < r.x || rp.y < r.y || rp.x > r.xMax || rp.y > r.yMax) continue;
                    var rr = new Rect(rp.x - 90, rp.y - 10, 180, 20);
                    GUI.Label(new Rect(rr.x + 1, rr.y + 1, rr.width, rr.height), reg.name.ToUpperInvariant(), regionShadow);
                    GUI.Label(rr, reg.name.ToUpperInvariant(), regionStyle);
                }
            }
            foreach (var s in settlements)
            {
                var p = WorldToMap(r, s.center);
                float rad = Mathf.Max(3f, s.radius / mapTexSize * r.width);
                var col = s.isSpawn ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 1f, 1f, 0.9f);
                EditorGUI.DrawRect(new Rect(p.x - rad, p.y - rad, rad * 2, rad * 2), new Color(col.r, col.g, col.b, 0.35f));
                EditorGUI.DrawRect(new Rect(p.x - 2, p.y - 2, 4, 4), col);
                if (!showNames && !s.isSpawn) continue;
                var text = s.isSpawn ? "★ " + s.displayName : s.displayName;
                GUI.Label(new Rect(p.x + 5, p.y - 7, 200, 16), text, shadow);
                GUI.Label(new Rect(p.x + 4, p.y - 8, 200, 16), text, label);
            }
            if (gen != null)
            {
                // hunting grounds: red rings, name + level range when zoomed in
                var huntStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 0.6f, 0.5f) } };
                var huntShadow = new GUIStyle(huntStyle) { normal = { textColor = new Color(0, 0, 0, 0.8f) } };
                foreach (var hg in gen.HuntingGroundsWithin(mapTexCenter, mapTexSize * 0.72f))
                {
                    var p = WorldToMap(r, hg.center);
                    if (!r.Contains(p)) continue;
                    float rad = Mathf.Max(2.5f, hg.radius / mapTexSize * r.width);
                    Handles.color = new Color(1f, 0.3f, 0.25f, 0.9f);
                    Handles.DrawWireDisc(p, Vector3.forward, rad);
                    if (!showNames || mapSizeKm > 8f) continue;
                    var text = $"{hg.name} ({hg.LevelLabel})";
                    GUI.Label(new Rect(p.x + rad + 3, p.y - 7, 220, 16), text, huntShadow);
                    GUI.Label(new Rect(p.x + rad + 2, p.y - 8, 220, 16), text, huntStyle);
                }
            }
            var sv = SceneView.lastActiveSceneView;
            if (sv != null && sv.camera != null)
            {
                var t = sv.camera.transform;
                var p = WorldToMap(r, new Vector2(t.position.x, t.position.z));
                var f = new Vector2(t.forward.x, -t.forward.z).normalized * 12f;
                EditorGUI.DrawRect(new Rect(p.x - 3, p.y - 3, 6, 6), Color.red);
                if (Event.current.type == EventType.Repaint)
                {
                    Handles.color = Color.red;
                    Handles.DrawLine(p, p + f);
                    Handles.color = new Color(1, 0.3f, 0.3f, 0.6f); // streaming radius
                    Handles.DrawWireDisc(p, Vector3.forward, settings.loadRadius / mapTexSize * r.width);
                }
            }
        }

        void DrawStats()
        {
            var s = settings;
            int res = Mathf.Max(2, s.chunkResolution);
            int lod0Tris = res * res * 2;
            float loadedChunks = Mathf.PI * s.loadRadius * s.loadRadius / (s.chunkSize * s.chunkSize);
            string msg;
            if (s.mode == WorldMode.Endless)
            {
                msg = $"Endless world · generated around the player at runtime · {s.chunkSize:0} m chunks · {s.Spacing:0.##} m grid\n" +
                      $"~{loadedChunks:0} chunks loaded at once · nothing baked, 0 KB on disk · same seed = same world on every client";
            }
            else
            {
                int stride = res + 1 + 2 * WorldSettings.Border;
                float chunkKb = (stride * stride * 3 + 16) / 1024f;
                msg = $"World {s.WorldSizeX:0} x {s.WorldSizeZ:0} m   •   {s.chunksX * s.chunksZ} chunks of {s.chunkSize:0} m   •   " +
                      $"{s.Spacing:0.##} m grid\n" +
                      $"Data: {chunkKb:0.0} KB / chunk, {chunkKb * s.chunksX * s.chunksZ / 1024f:0.0} MB total   •   " +
                      $"~{loadedChunks:0} chunks loaded at once";
            }
            msg += $"\nTriangles per chunk: LOD0 {lod0Tris}, LOD1 {lod0Tris / 4}, LOD2 {lod0Tris / 16}, LOD3 {lod0Tris / 64}";
            if (!Mathf.IsPowerOfTwo(res)) msg += "\n⚠ Chunk Resolution should be a power of two.";
            EditorGUILayout.HelpBox(msg, Mathf.IsPowerOfTwo(res) ? MessageType.None : MessageType.Warning);
        }
    }
}

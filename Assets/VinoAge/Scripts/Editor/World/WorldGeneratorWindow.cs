using UnityEditor;
using UnityEngine;
using VinoAge.World;

namespace VinoAge.EditorTools
{
    /// <summary>VinoAge > Terrain Generator: edit world settings, preview maps, bake streaming data.</summary>
    public class WorldGeneratorWindow : EditorWindow
    {
        [SerializeField] WorldSettings settings;
        Editor inspector;
        Vector2 scroll;
        Texture2D heightTex, biomeTex;
        WorldHeightfield last;

        [MenuItem("VinoAge/Terrain Generator", priority = 10)]
        static void Open() => GetWindow<WorldGeneratorWindow>("VinoAge Terrain").minSize = new Vector2(460, 600);

        void OnEnable()
        {
            if (settings == null) settings = AssetDatabase.LoadAssetAtPath<WorldSettings>(WorldTools.DefaultSettingsPath);
        }

        void OnDisable()
        {
            if (inspector != null) DestroyImmediate(inspector);
        }

        void OnGUI()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("VinoAge Terrain Generator", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (WorldSettings)EditorGUILayout.ObjectField("World Settings", settings, typeof(WorldSettings), false);
                if (next != settings) { settings = next; last = null; }
                if (GUILayout.Button("Default", GUILayout.Width(70))) settings = WorldTools.GetOrCreateDefault();
            }
            if (settings == null)
            {
                EditorGUILayout.HelpBox("Create or pick a World Settings asset to start.", MessageType.Info);
                if (GUILayout.Button("Create Default World (Kakheti)", GUILayout.Height(30)))
                    settings = WorldTools.GetOrCreateDefault();
                return;
            }

            DrawStats();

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

            if (heightTex != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    float w = (position.width - 20) / 2f;
                    GUILayout.Box(heightTex, GUILayout.Width(w), GUILayout.Height(w));
                    GUILayout.Box(biomeTex, GUILayout.Width(w), GUILayout.Height(w));
                }
                EditorGUILayout.LabelField("Left: height (blue = water)   Right: biomes with hill shading (north is up)",
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(6);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Editor.CreateCachedEditor(settings, null, ref inspector);
            inspector.OnInspectorGUI();
            if (GUILayout.Button("Reset zones + vegetation to defaults"))
            {
                Undo.RecordObject(settings, "Reset world defaults");
                settings.ResetToDefaults();
                EditorUtility.SetDirty(settings);
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawStats()
        {
            var s = settings;
            int res = Mathf.Max(2, s.chunkResolution);
            int stride = res + 1 + 2 * WorldSettings.Border;
            float chunkKb = (stride * stride * 3 + 16) / 1024f;
            int lod0Tris = res * res * 2;
            float loadedChunks = Mathf.PI * s.loadRadius * s.loadRadius / (s.chunkSize * s.chunkSize);
            string msg =
                $"World {s.WorldSizeX:0} x {s.WorldSizeZ:0} m   •   {s.chunksX * s.chunksZ} chunks of {s.chunkSize:0} m   •   " +
                $"{s.Spacing:0.##} m grid\n" +
                $"Data: {chunkKb:0.0} KB / chunk, {chunkKb * s.chunksX * s.chunksZ / 1024f:0.0} MB total   •   " +
                $"~{loadedChunks:0} chunks loaded at once\n" +
                $"Triangles per chunk: LOD0 {lod0Tris}, LOD1 {lod0Tris / 4}, LOD2 {lod0Tris / 16}, LOD3 {lod0Tris / 64}";
            if (!Mathf.IsPowerOfTwo(res)) msg += "\n⚠ Chunk Resolution should be a power of two.";
            EditorGUILayout.HelpBox(msg, Mathf.IsPowerOfTwo(res) ? MessageType.None : MessageType.Warning);
        }
    }
}

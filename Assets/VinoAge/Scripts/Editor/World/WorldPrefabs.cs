using System.IO;
using UnityEditor;
using UnityEngine;
using VinoAge.World;
using static VinoAge.EditorTools.LoginSceneBuilder;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// Placeholder prefabs for everything the world places, so each one can be swapped for a real
    /// model: open the prefab and replace its contents, or point the WorldSettings layer / the
    /// WorldPopulator at your own prefab.
    /// </summary>
    public static class WorldPrefabs
    {
        public const string PrefabDir = "Assets/VinoAge/Prefabs/Placeholders/World";
        const string MeshDir = "Assets/VinoAge/Art/Generated/Meshes";
        public const string GatekeeperPath = PrefabDir + "/NPC_Gatekeeper.prefab";

        /// <summary>Give every vegetation layer without a prefab a placeholder prefab (never overwrites yours).</summary>
        public static void EnsureVegetationPrefabs(WorldSettings s)
        {
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(MeshDir);
            bool changed = false;
            foreach (var layer in s.vegetation)
            {
                if (layer.prefab != null) continue;
                string safe = MakeSafe(layer.name);
                string path = $"{PrefabDir}/Veg_{safe}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    var mesh = SaveMesh(layer.shape == VegetationShape.Custom && layer.customMesh != null
                        ? layer.customMesh : ProceduralVegetationMeshes.Get(layer.shape), $"Veg_{layer.shape}");
                    var go = new GameObject($"Veg_{safe}", typeof(MeshFilter), typeof(MeshRenderer));
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = s.vegetationMaterial;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (layer.collider)
                    {
                        var cap = go.AddComponent<CapsuleCollider>();
                        cap.radius = layer.colliderRadius;
                        cap.height = Mathf.Max(layer.colliderHeight, layer.colliderRadius * 2f);
                        cap.center = new Vector3(0, cap.height * 0.5f, 0);
                    }
                    prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
                    Object.DestroyImmediate(go);
                }
                layer.prefab = prefab;
                changed = true;
            }
            if (changed)
            {
                EditorUtility.SetDirty(s);
                AssetDatabase.SaveAssets();
            }
        }

        static Mesh SaveMesh(Mesh source, string name)
        {
            string path = $"{MeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var copy = Object.Instantiate(source);
            copy.name = name;
            AssetDatabase.CreateAsset(copy, path);
            return copy;
        }

        static string MakeSafe(string n)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n.Replace(' ', '_');
        }

        /// <summary>Robed gatekeeper built from primitives. Renderers named "Robe*" get a random colour per NPC.</summary>
        public static GameObject GetOrCreateGatekeeper()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(GatekeeperPath);
            if (existing != null) return existing;
            Directory.CreateDirectory(PrefabDir);

            var robe = Lit("M_NPC_Robe", new Color(0.45f, 0.08f, 0.12f), null, Vector2.one, 0f, 0.15f);
            var trim = Lit("M_NPC_Trim", new Color(0.85f, 0.66f, 0.3f), null, Vector2.one, 0.6f, 0.5f);
            var skin = Lit("M_NPC_Skin", new Color(0.82f, 0.62f, 0.5f), null, Vector2.one, 0f, 0.3f);
            var beard = Lit("M_NPC_Beard", new Color(0.78f, 0.76f, 0.72f), null, Vector2.one, 0f, 0.1f);
            var wood = Lit("M_NPC_Staff", new Color(0.3f, 0.2f, 0.12f), null, Vector2.one, 0f, 0.2f);
            var crystal = Lit("M_NPC_Crystal", new Color(0.55f, 0.35f, 0.9f), null, Vector2.one, 0f, 0.9f,
                new Color(0.7f, 0.35f, 1.2f));

            var root = new GameObject("NPC_Gatekeeper");
            var t = root.transform;
            Prim(PrimitiveType.Cylinder, "Robe Skirt", t, new Vector3(0, 0.45f, 0), new Vector3(0.62f, 0.45f, 0.62f), robe);
            Prim(PrimitiveType.Capsule, "Robe Body", t, new Vector3(0, 1.08f, 0), new Vector3(0.5f, 0.42f, 0.42f), robe);
            Prim(PrimitiveType.Cylinder, "Belt", t, new Vector3(0, 0.92f, 0), new Vector3(0.47f, 0.035f, 0.43f), trim);
            Prim(PrimitiveType.Cube, "Stole", t, new Vector3(0, 1.1f, 0.2f), new Vector3(0.12f, 0.6f, 0.04f), trim);
            Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, 1.6f, 0), new Vector3(0.24f, 0.27f, 0.24f), skin);
            Prim(PrimitiveType.Sphere, "Beard", t, new Vector3(0, 1.5f, 0.07f), new Vector3(0.2f, 0.24f, 0.14f), beard);
            Prim(PrimitiveType.Cylinder, "Robe Hood", t, new Vector3(0, 1.74f, -0.02f), new Vector3(0.29f, 0.06f, 0.29f), robe);
            Prim(PrimitiveType.Cylinder, "Hat", t, new Vector3(0, 1.84f, -0.02f), new Vector3(0.18f, 0.1f, 0.18f), trim);
            Prim(PrimitiveType.Capsule, "Robe Arm L", t, new Vector3(-0.3f, 1.12f, 0.05f), new Vector3(0.14f, 0.28f, 0.14f), robe)
                .transform.localRotation = Quaternion.Euler(10, 0, 12);
            Prim(PrimitiveType.Capsule, "Robe Arm R", t, new Vector3(0.3f, 1.12f, 0.12f), new Vector3(0.14f, 0.28f, 0.14f), robe)
                .transform.localRotation = Quaternion.Euler(-30, 0, -10);
            Prim(PrimitiveType.Cylinder, "Staff", t, new Vector3(0.38f, 1.0f, 0.28f), new Vector3(0.05f, 1.0f, 0.05f), wood);
            Prim(PrimitiveType.Sphere, "Staff Crystal", t, new Vector3(0.38f, 2.06f, 0.28f), new Vector3(0.14f, 0.2f, 0.14f), crystal);
            var light = new GameObject("Crystal Light").AddComponent<Light>();
            light.transform.SetParent(t, false);
            light.transform.localPosition = new Vector3(0.38f, 2.1f, 0.28f);
            light.type = LightType.Point;
            light.color = new Color(0.7f, 0.45f, 1f);
            light.range = 4f;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
            foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c); // visual only

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, GatekeeperPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        [MenuItem("VinoAge/World/Create Placeholder Prefabs", priority = 34)]
        static void CreateAll()
        {
            var s = WorldTools.GetOrCreateDefault();
            WorldTools.EnsureMaterials(s);
            EnsureVegetationPrefabs(s);
            Selection.activeObject = GetOrCreateGatekeeper();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }
    }
}

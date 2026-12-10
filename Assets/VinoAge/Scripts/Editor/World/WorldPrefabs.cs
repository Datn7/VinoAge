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

        // ------------------------------------------------------------------ monsters
        struct MonsterDefault
        {
            public string name, file;
            public int min, max;
            public bool aggressive;
            public float speed, label, hp, xp, weight;
            public Color hit;
        }

        static readonly MonsterDefault[] DefaultMonsters =
        {
            new MonsterDefault { name = "Tusked Boar", file = "TuskedBoar", min = 1, max = 22, speed = 3.2f, label = 1.5f, hp = 1f, xp = 1f, weight = 1f, hit = new Color(0.95f, 0.7f, 0.45f) },
            new MonsterDefault { name = "Thornhound", file = "Thornhound", min = 6, max = 40, aggressive = true, speed = 4.2f, label = 1.55f, hp = 0.9f, xp = 1.1f, weight = 1f, hit = new Color(0.6f, 1f, 0.4f) },
            new MonsterDefault { name = "Vine Golem", file = "VineGolem", min = 14, max = 45, speed = 2.3f, label = 2.4f, hp = 1.1f, xp = 1.1f, weight = 1f, hit = new Color(0.5f, 1f, 0.4f) },
            new MonsterDefault { name = "Stone Golem", file = "StoneGolem", min = 30, max = 66, aggressive = true, speed = 2.2f, label = 3.1f, hp = 1.3f, xp = 1.25f, weight = 1f, hit = new Color(0.8f, 0.8f, 0.85f) },
            new MonsterDefault { name = "Wine Wraith", file = "WineWraith", min = 45, max = 85, aggressive = true, speed = 3.6f, label = 3.0f, hp = 1.2f, xp = 1.3f, weight = 1f, hit = new Color(1f, 0.3f, 0.45f) },
            new MonsterDefault { name = "Ancient Colossus", file = "AncientColossus", min = 70, max = 95, aggressive = true, speed = 2f, label = 5.7f, hp = 3f, xp = 3f, weight = 0.5f, hit = new Color(1f, 0.4f, 0.5f) },
        };

        /// <summary>
        /// Fills an empty monster list with the placeholder roster, and gives entries without a
        /// prefab their placeholder (Prefabs/Placeholders/World/Mon_*.prefab). Never overwrites yours.
        /// </summary>
        public static void EnsureMonsters(WorldSettings s)
        {
            Directory.CreateDirectory(PrefabDir);
            bool changed = false;
            if (s.monsters == null) s.monsters = new System.Collections.Generic.List<MonsterType>();
            if (s.monsters.Count == 0)
            {
                foreach (var d in DefaultMonsters)
                    s.monsters.Add(new MonsterType
                    {
                        name = d.name, minLevel = d.min, maxLevel = d.max, aggressive = d.aggressive, moveSpeed = d.speed,
                        labelHeight = d.label, hpMultiplier = d.hp, xpMultiplier = d.xp, weight = d.weight, hitColor = d.hit
                    });
                changed = true;
            }
            foreach (var m in s.monsters)
            {
                if (m.prefab != null) continue;
                foreach (var d in DefaultMonsters)
                {
                    if (d.name != m.name) continue;
                    m.prefab = GetOrCreateMonster(d.file);
                    changed |= m.prefab != null;
                }
            }
            if (changed)
            {
                EditorUtility.SetDirty(s);
                AssetDatabase.SaveAssets();
            }
        }

        static GameObject GetOrCreateMonster(string file)
        {
            string path = $"{PrefabDir}/Mon_{file}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            GameObject root;
            if (file == "TuskedBoar") root = BuildBoar();
            else if (file == "Thornhound") root = BuildHound();
            else
            {
                // reuse the Training Grounds monster's model (its "Visual" child), without the training logic
                var training = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrainingGroundsBuilder.MonsterDir}/{file}.prefab");
                if (training == null) return null;
                var temp = (GameObject)PrefabUtility.InstantiatePrefab(training);
                PrefabUtility.UnpackPrefabInstance(temp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var visual = temp.transform.Find("Visual");
                if (visual == null) { Object.DestroyImmediate(temp); return null; }
                visual.SetParent(null, false);
                visual.name = "Mon_" + file;
                root = visual.gameObject;
                Object.DestroyImmediate(temp);
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject Rot(GameObject go, float x, float y, float z)
        {
            go.transform.localRotation = Quaternion.Euler(x, y, z);
            return go;
        }

        static GameObject BuildBoar()
        {
            var hide = Lit("M_Mon_BoarHide", new Color(0.36f, 0.24f, 0.17f), null, Vector2.one, 0f, 0.15f);
            var dark = Lit("M_Mon_BoarBristle", new Color(0.16f, 0.11f, 0.08f), null, Vector2.one, 0f, 0.1f);
            var tusk = Lit("M_Mon_Tusk", new Color(0.92f, 0.88f, 0.76f), null, Vector2.one, 0f, 0.5f);
            var snout = Lit("M_Mon_Snout", new Color(0.55f, 0.36f, 0.32f), null, Vector2.one, 0f, 0.3f);
            var eye = Lit("M_Mon_EyeRed", new Color(0.9f, 0.2f, 0.1f), null, Vector2.one, 0f, 0.6f, new Color(0.8f, 0.15f, 0.05f));

            var root = new GameObject("Mon_TuskedBoar");
            var t = root.transform;
            Prim(PrimitiveType.Cube, "Body", t, new Vector3(0, 0.62f, -0.05f), new Vector3(0.72f, 0.62f, 1.15f), hide);
            Prim(PrimitiveType.Cube, "Shoulders", t, new Vector3(0, 0.72f, 0.38f), new Vector3(0.8f, 0.7f, 0.45f), hide);
            Prim(PrimitiveType.Cube, "Bristles", t, new Vector3(0, 1.08f, 0.15f), new Vector3(0.18f, 0.16f, 0.95f), dark);
            Prim(PrimitiveType.Cube, "Head", t, new Vector3(0, 0.6f, 0.78f), new Vector3(0.5f, 0.46f, 0.42f), hide);
            Prim(PrimitiveType.Cube, "Snout", t, new Vector3(0, 0.5f, 1.05f), new Vector3(0.28f, 0.24f, 0.2f), snout);
            Rot(Prim(PrimitiveType.Cube, "Tusk L", t, new Vector3(-0.18f, 0.5f, 1.07f), new Vector3(0.05f, 0.22f, 0.05f), tusk), -30, 0, 20);
            Rot(Prim(PrimitiveType.Cube, "Tusk R", t, new Vector3(0.18f, 0.5f, 1.07f), new Vector3(0.05f, 0.22f, 0.05f), tusk), -30, 0, -20);
            Rot(Prim(PrimitiveType.Cube, "Ear L", t, new Vector3(-0.2f, 0.9f, 0.7f), new Vector3(0.1f, 0.18f, 0.05f), dark), 0, 0, 25);
            Rot(Prim(PrimitiveType.Cube, "Ear R", t, new Vector3(0.2f, 0.9f, 0.7f), new Vector3(0.1f, 0.18f, 0.05f), dark), 0, 0, -25);
            Prim(PrimitiveType.Cube, "Eye L", t, new Vector3(-0.16f, 0.7f, 0.99f), new Vector3(0.06f, 0.05f, 0.02f), eye);
            Prim(PrimitiveType.Cube, "Eye R", t, new Vector3(0.16f, 0.7f, 0.99f), new Vector3(0.06f, 0.05f, 0.02f), eye);
            foreach (var (x, z) in new[] { (-0.24f, 0.4f), (0.24f, 0.4f), (-0.24f, -0.45f), (0.24f, -0.45f) })
                Prim(PrimitiveType.Cube, "Leg", t, new Vector3(x, 0.17f, z), new Vector3(0.15f, 0.36f, 0.15f), dark);
            Rot(Prim(PrimitiveType.Cube, "Tail", t, new Vector3(0, 0.75f, -0.66f), new Vector3(0.05f, 0.2f, 0.05f), dark), 30, 0, 0);
            return root;
        }

        static GameObject BuildHound()
        {
            var fur = Lit("M_Mon_HoundFur", new Color(0.2f, 0.22f, 0.17f), null, Vector2.one, 0f, 0.15f);
            var thorn = Lit("M_Mon_Thorn", new Color(0.32f, 0.45f, 0.16f), null, Vector2.one, 0f, 0.35f);
            var bone = Lit("M_Mon_Tusk", new Color(0.92f, 0.88f, 0.76f), null, Vector2.one, 0f, 0.5f);
            var eye = Lit("M_Mon_EyeGreen", new Color(0.6f, 1f, 0.3f), null, Vector2.one, 0f, 0.6f, new Color(0.5f, 1.2f, 0.2f));

            var root = new GameObject("Mon_Thornhound");
            var t = root.transform;
            Prim(PrimitiveType.Cube, "Body", t, new Vector3(0, 0.78f, -0.05f), new Vector3(0.4f, 0.42f, 1.05f), fur);
            Prim(PrimitiveType.Cube, "Chest", t, new Vector3(0, 0.82f, 0.38f), new Vector3(0.46f, 0.52f, 0.36f), fur);
            Rot(Prim(PrimitiveType.Cube, "Neck", t, new Vector3(0, 1.0f, 0.58f), new Vector3(0.26f, 0.3f, 0.3f), fur), -35, 0, 0);
            Prim(PrimitiveType.Cube, "Head", t, new Vector3(0, 1.12f, 0.78f), new Vector3(0.32f, 0.28f, 0.34f), fur);
            Prim(PrimitiveType.Cube, "Muzzle", t, new Vector3(0, 1.04f, 1.02f), new Vector3(0.18f, 0.15f, 0.26f), fur);
            Prim(PrimitiveType.Cube, "Fangs", t, new Vector3(0, 0.95f, 1.08f), new Vector3(0.14f, 0.05f, 0.1f), bone);
            Rot(Prim(PrimitiveType.Cube, "Ear L", t, new Vector3(-0.1f, 1.32f, 0.72f), new Vector3(0.07f, 0.18f, 0.07f), fur), -15, 0, 15);
            Rot(Prim(PrimitiveType.Cube, "Ear R", t, new Vector3(0.1f, 1.32f, 0.72f), new Vector3(0.07f, 0.18f, 0.07f), fur), -15, 0, -15);
            Prim(PrimitiveType.Cube, "Eye L", t, new Vector3(-0.09f, 1.17f, 0.96f), new Vector3(0.06f, 0.04f, 0.02f), eye);
            Prim(PrimitiveType.Cube, "Eye R", t, new Vector3(0.09f, 1.17f, 0.96f), new Vector3(0.06f, 0.04f, 0.02f), eye);
            foreach (var (x, z) in new[] { (-0.14f, 0.38f), (0.14f, 0.38f), (-0.14f, -0.45f), (0.14f, -0.45f) })
                Prim(PrimitiveType.Cube, "Leg", t, new Vector3(x, 0.3f, z), new Vector3(0.1f, 0.6f, 0.12f), fur);
            Rot(Prim(PrimitiveType.Cube, "Tail", t, new Vector3(0, 0.88f, -0.75f), new Vector3(0.08f, 0.08f, 0.5f), fur), 25, 0, 0);
            for (int i = 0; i < 5; i++)
                Rot(Prim(PrimitiveType.Cube, "Thorn " + i, t, new Vector3(0, 1.03f, 0.35f - i * 0.2f), new Vector3(0.07f, 0.22f, 0.07f), thorn), -30, 45, 0);
            return root;
        }

        public const string TownsfolkPath = PrefabDir + "/NPC_Townsfolk.prefab";
        public const string LootBagPath = PrefabDir + "/Loot_Bag.prefab";

        /// <summary>Merchant / elder / priestess... built from primitives. "Robe*" renderers are tinted per role.</summary>
        public static GameObject GetOrCreateTownsfolk()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(TownsfolkPath);
            if (existing != null) return existing;
            Directory.CreateDirectory(PrefabDir);
            var robe = Lit("M_NPC_Robe", new Color(0.45f, 0.08f, 0.12f), null, Vector2.one, 0f, 0.15f);
            var trim = Lit("M_NPC_Trim", new Color(0.85f, 0.66f, 0.3f), null, Vector2.one, 0.6f, 0.5f);
            var skin = Lit("M_NPC_Skin", new Color(0.82f, 0.62f, 0.5f), null, Vector2.one, 0f, 0.3f);
            var hair = Lit("M_NPC_Hair", new Color(0.18f, 0.12f, 0.08f), null, Vector2.one, 0f, 0.2f);
            var cloth = Lit("M_NPC_Cloth", new Color(0.82f, 0.78f, 0.68f), null, Vector2.one, 0f, 0.1f);

            var root = new GameObject("NPC_Townsfolk");
            var t = root.transform;
            Prim(PrimitiveType.Cylinder, "Robe Skirt", t, new Vector3(0, 0.42f, 0), new Vector3(0.56f, 0.42f, 0.56f), robe);
            Prim(PrimitiveType.Capsule, "Robe Body", t, new Vector3(0, 1.05f, 0), new Vector3(0.46f, 0.4f, 0.38f), robe);
            Prim(PrimitiveType.Cube, "Apron", t, new Vector3(0, 0.75f, 0.2f), new Vector3(0.36f, 0.6f, 0.03f), cloth);
            Prim(PrimitiveType.Cylinder, "Belt", t, new Vector3(0, 0.9f, 0), new Vector3(0.43f, 0.03f, 0.4f), trim);
            Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, 1.56f, 0), new Vector3(0.23f, 0.26f, 0.23f), skin);
            Prim(PrimitiveType.Sphere, "Hair", t, new Vector3(0, 1.62f, -0.03f), new Vector3(0.25f, 0.22f, 0.25f), hair);
            Prim(PrimitiveType.Capsule, "Robe Arm L", t, new Vector3(-0.28f, 1.08f, 0.04f), new Vector3(0.13f, 0.27f, 0.13f), robe)
                .transform.localRotation = Quaternion.Euler(10, 0, 10);
            Prim(PrimitiveType.Capsule, "Robe Arm R", t, new Vector3(0.28f, 1.08f, 0.04f), new Vector3(0.13f, 0.27f, 0.13f), robe)
                .transform.localRotation = Quaternion.Euler(10, 0, -10);
            foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, TownsfolkPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>A small coin pouch for monster drops.</summary>
        public static GameObject GetOrCreateLootBag()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(LootBagPath);
            if (existing != null) return existing;
            Directory.CreateDirectory(PrefabDir);
            var leather = Lit("M_Loot_Leather", new Color(0.45f, 0.28f, 0.14f), null, Vector2.one, 0f, 0.25f);
            var gold = Lit("M_Loot_Gold", new Color(1f, 0.78f, 0.3f), null, Vector2.one, 0.9f, 0.7f, new Color(0.6f, 0.4f, 0.1f));
            var root = new GameObject("Loot_Bag");
            var t = root.transform;
            Prim(PrimitiveType.Sphere, "Pouch", t, new Vector3(0, 0.12f, 0), new Vector3(0.26f, 0.24f, 0.26f), leather);
            Prim(PrimitiveType.Cylinder, "Neck", t, new Vector3(0, 0.26f, 0), new Vector3(0.12f, 0.04f, 0.12f), leather);
            Prim(PrimitiveType.Cylinder, "Tie", t, new Vector3(0, 0.25f, 0), new Vector3(0.14f, 0.012f, 0.14f), gold);
            Prim(PrimitiveType.Cylinder, "Coin", t, new Vector3(0.16f, 0.02f, 0.05f), new Vector3(0.08f, 0.008f, 0.08f), gold);
            Prim(PrimitiveType.Cylinder, "Coin 2", t, new Vector3(-0.12f, 0.02f, 0.12f), new Vector3(0.08f, 0.008f, 0.08f), gold);
            foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, LootBagPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        [MenuItem("VinoAge/World/Create Placeholder Prefabs", priority = 34)]
        static void CreateAll()
        {
            var s = WorldTools.GetOrCreateDefault();
            WorldTools.EnsureMaterials(s);
            EnsureVegetationPrefabs(s);
            EnsureMonsters(s);
            GetOrCreateTownsfolk();
            GetOrCreateLootBag();
            Selection.activeObject = GetOrCreateGatekeeper();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }
    }
}

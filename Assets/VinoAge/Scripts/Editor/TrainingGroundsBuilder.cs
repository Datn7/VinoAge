using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VinoAge.Core;
using VinoAge.Gameplay;
using static VinoAge.EditorTools.LoginSceneBuilder;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// VinoAge > Build Training Grounds
    /// Farming zone: cube-built monsters (Lv 1 → 90), profession board, player systems,
    /// placeholder weapons/spells. All visuals are saved as prefabs under Prefabs/Placeholders.
    /// </summary>
    public static class TrainingGroundsBuilder
    {
        public const string TrainingScenePath = Root + "/Scenes/TrainingGrounds.unity";
        internal const string MonsterDir = PrefabDir + "/Monsters";
        const string GearDir = PrefabDir + "/Gear";

        class GMats
        {
            public Mats baseMats;
            public Material wood, straw, vine, leaf, stoneDark, wraith, eyeGlow, steel, gold, staffWood, fxRing;
        }

        [MenuItem("VinoAge/Build Training Grounds", priority = 1)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureFolders();
            System.IO.Directory.CreateDirectory(MonsterDir);
            System.IO.Directory.CreateDirectory(GearDir);
            AssetDatabase.Refresh();
            ConfigureTextureImports();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var m = CreateGameplayMaterials();

            SetupLighting(m.baseMats);
            RenderSettings.ambientSkyColor *= 2.6f;
            RenderSettings.ambientEquatorColor *= 2.6f;
            RenderSettings.ambientGroundColor *= 3f;
            RenderSettings.fogDensity = 0.015f;
            // Moonlight from behind the player so monster fronts are lit.
            RenderSettings.sun.intensity = 1.1f;
            RenderSettings.sun.transform.rotation = Quaternion.Euler(42f, -25f, 0f);

            BuildArena(m);
            SetupXR();
            var monsters = BuildMonsterPrefabs(m);
            PlaceMonsters(monsters);
            BuildPlayerSystems(m);
            BuildBoard();

            EditorSceneManager.SaveScene(scene, TrainingScenePath);
            AddAfterLogin(TrainingScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[VinoAge] Training Grounds built: " + TrainingScenePath);
        }

        // ------------------------------------------------------------------ materials
        static GMats CreateGameplayMaterials()
        {
            var b = CreateMaterials();
            return new GMats
            {
                baseMats = b,
                wood = Lit("M_Wood", new Color(0.42f, 0.27f, 0.15f), null, Vector2.one),
                straw = Lit("M_Straw", new Color(0.85f, 0.72f, 0.4f), null, Vector2.one),
                vine = Lit("M_Vine", new Color(0.22f, 0.38f, 0.14f), null, Vector2.one),
                leaf = Lit("M_Leaf", new Color(0.35f, 0.6f, 0.2f), null, Vector2.one),
                stoneDark = Lit("M_StoneDark", new Color(0.3f, 0.28f, 0.3f), LoadTex("ground_stone"), Vector2.one),
                wraith = Lit("M_Wraith", new Color(0.25f, 0.03f, 0.08f), null, Vector2.one, smooth: 0.6f,
                    emission: new Color(0.12f, 0.01f, 0.03f)),
                eyeGlow = Lit("M_EyeGlow", new Color(1f, 0.8f, 0.3f), null, Vector2.one,
                    emission: new Color(1f, 0.7f, 0.2f)),
                steel = Lit("M_Steel", new Color(0.75f, 0.76f, 0.8f), null, Vector2.one, metallic: 0.9f, smooth: 0.75f),
                gold = Lit("M_Gold", new Color(0.9f, 0.68f, 0.3f), null, Vector2.one, metallic: 1f, smooth: 0.6f),
                staffWood = Lit("M_StaffWood", new Color(0.3f, 0.16f, 0.1f), null, Vector2.one, smooth: 0.4f),
                fxRing = AdditiveUnlit("M_FxRing"),
            };
        }

        static Material AdditiveUnlit(string name)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1);
            mat.SetFloat("_Blend", 2);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_Cull", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return SaveMat(mat, name);
        }

        // ------------------------------------------------------------------ arena
        static void BuildArena(GMats m)
        {
            var env = new GameObject("Environment").transform;
            Prim(PrimitiveType.Plane, "Ground", env, Vector3.zero, new Vector3(10, 1, 10), m.baseMats.ground).isStatic = true;
            Prim(PrimitiveType.Cylinder, "Arena Floor", env, new Vector3(0, -0.08f, 3f), new Vector3(16, 0.1f, 16),
                m.baseMats.stone).isStatic = true;

            var pillar = SavePrefab(MakePillar(m.baseMats), "Pillar");
            var brazier = SavePrefab(MakeBrazier(m.baseMats), "Brazier");
            const int count = 14;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var p = Place(pillar, env, new Vector3(Mathf.Sin(a) * 15f, 0, 3f + Mathf.Cos(a) * 15f));
                p.transform.Rotate(0, i * 23f, 0);
                if (i % 3 == 1) p.transform.localScale = new Vector3(1, 0.55f, 1);
            }
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6 + 0.5f;
                Place(brazier, env, new Vector3(Mathf.Sin(a) * 7.5f, 0, 3f + Mathf.Cos(a) * 7.5f));
            }
        }

        // ------------------------------------------------------------------ monsters
        static GameObject[] BuildMonsterPrefabs(GMats m)
        {
            return new[]
            {
                Monster("TrainingDummy", "Training Dummy", 1, 1f, 1f, 2.0f, v => Dummy(v, m), new Color(1f, 0.85f, 0.5f)),
                Monster("VineGolem", "Vine Golem", 10, 1f, 1f, 2.4f, v => Golem(v, 1f, m.vine, m.leaf, m.eyeGlow, null), new Color(0.5f, 1f, 0.4f)),
                Monster("StoneGolem", "Stone Golem", 30, 1.2f, 1.2f, 3.1f, v => Golem(v, 1.35f, m.baseMats.stone, m.stoneDark, m.eyeGlow, null), new Color(0.8f, 0.8f, 0.85f)),
                Monster("WineWraith", "Wine Wraith", 60, 1.2f, 1.3f, 3.0f, v => Wraith(v, m), new Color(1f, 0.3f, 0.45f)),
                Monster("AncientColossus", "Ancient Colossus", 90, 3f, 3f, 5.7f, v => Golem(v, 2.4f, m.stoneDark, m.baseMats.stone, m.eyeGlow, m.baseMats.crystal), new Color(1f, 0.4f, 0.5f)),
            };
        }

        static GameObject Monster(string file, string displayName, int level, float hpMult, float xpMult, float labelHeight,
            System.Action<Transform> buildVisual, Color hitColor)
        {
            var root = new GameObject(file);
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            buildVisual(visual);
            var t = root.AddComponent<TrainingTarget>();
            t.displayName = displayName;
            t.level = level;
            t.hpMultiplier = hpMult;
            t.xpMultiplier = xpMult;
            t.labelHeight = labelHeight;
            t.hitColor = hitColor;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{MonsterDir}/{file}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void Dummy(Transform v, GMats m)
        {
            Prim(PrimitiveType.Cube, "Base", v, new Vector3(0, 0.05f, 0), new Vector3(0.6f, 0.1f, 0.6f), m.wood);
            Prim(PrimitiveType.Cylinder, "Post", v, new Vector3(0, 0.8f, 0), new Vector3(0.12f, 0.8f, 0.12f), m.wood);
            Prim(PrimitiveType.Cube, "Torso", v, new Vector3(0, 1.2f, 0), new Vector3(0.5f, 0.6f, 0.32f), m.straw);
            Prim(PrimitiveType.Cube, "Head", v, new Vector3(0, 1.72f, 0), new Vector3(0.3f, 0.3f, 0.3f), m.straw);
            Prim(PrimitiveType.Cube, "Arms", v, new Vector3(0, 1.35f, 0), new Vector3(1.0f, 0.12f, 0.12f), m.wood);
            Prim(PrimitiveType.Cube, "Target", v, new Vector3(0, 1.22f, 0.165f), new Vector3(0.22f, 0.22f, 0.01f), m.wraith);
        }

        static void Golem(Transform v, float s, Material body, Material head, Material eyes, Material core)
        {
            Vector3 S(float x, float y, float z) => new Vector3(x, y, z) * s;
            Prim(PrimitiveType.Cube, "Leg L", v, S(-0.2f, 0.35f, 0), S(0.28f, 0.7f, 0.28f), body);
            Prim(PrimitiveType.Cube, "Leg R", v, S(0.2f, 0.35f, 0), S(0.28f, 0.7f, 0.28f), body);
            Prim(PrimitiveType.Cube, "Body", v, S(0, 1.1f, 0), S(0.9f, 0.8f, 0.6f), body);
            Prim(PrimitiveType.Cube, "Head", v, S(0, 1.75f, 0.02f), S(0.45f, 0.45f, 0.45f), head);
            var armL = Prim(PrimitiveType.Cube, "Arm L", v, S(-0.62f, 1.0f, 0.05f), S(0.24f, 0.85f, 0.24f), body);
            var armR = Prim(PrimitiveType.Cube, "Arm R", v, S(0.62f, 1.0f, 0.05f), S(0.24f, 0.85f, 0.24f), body);
            armL.transform.localRotation = Quaternion.Euler(-15, 0, -8);
            armR.transform.localRotation = Quaternion.Euler(-15, 0, 8);
            var sh1 = Prim(PrimitiveType.Cube, "Shoulder L", v, S(-0.5f, 1.5f, 0), S(0.3f, 0.2f, 0.3f), head);
            var sh2 = Prim(PrimitiveType.Cube, "Shoulder R", v, S(0.5f, 1.5f, 0), S(0.3f, 0.2f, 0.3f), head);
            sh1.transform.localRotation = sh2.transform.localRotation = Quaternion.Euler(0, 45, 0);
            Prim(PrimitiveType.Cube, "Eye L", v, S(-0.1f, 1.8f, 0.25f), S(0.08f, 0.05f, 0.02f), eyes);
            Prim(PrimitiveType.Cube, "Eye R", v, S(0.1f, 1.8f, 0.25f), S(0.08f, 0.05f, 0.02f), eyes);
            if (core != null)
            {
                var c = Prim(PrimitiveType.Cube, "Core", v, S(0, 1.15f, 0.3f), S(0.25f, 0.25f, 0.25f), core);
                c.transform.localRotation = Quaternion.Euler(45, 0, 45);
                var light = new GameObject("Core Light").AddComponent<Light>();
                light.transform.SetParent(v, false);
                light.transform.localPosition = S(0, 1.15f, 0.8f);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.25f, 0.35f);
                light.range = 6f;
                light.intensity = 2f;
            }
        }

        static void Wraith(Transform v, GMats m)
        {
            var body = new GameObject("Body").transform;
            body.SetParent(v, false);
            Prim(PrimitiveType.Cube, "Robe 1", body, new Vector3(0, 0.9f, 0), new Vector3(0.9f, 0.5f, 0.9f), m.wraith);
            Prim(PrimitiveType.Cube, "Robe 2", body, new Vector3(0, 1.4f, 0), new Vector3(0.75f, 0.5f, 0.75f), m.wraith);
            Prim(PrimitiveType.Cube, "Robe 3", body, new Vector3(0, 1.85f, 0), new Vector3(0.6f, 0.4f, 0.6f), m.wraith);
            Prim(PrimitiveType.Sphere, "Head", body, new Vector3(0, 2.25f, 0), Vector3.one * 0.45f, m.stoneDark);
            Prim(PrimitiveType.Cube, "Eye L", body, new Vector3(-0.08f, 2.28f, 0.2f), new Vector3(0.07f, 0.04f, 0.04f), m.eyeGlow);
            Prim(PrimitiveType.Cube, "Eye R", body, new Vector3(0.08f, 2.28f, 0.2f), new Vector3(0.07f, 0.04f, 0.04f), m.eyeGlow);
            for (int i = 0; i < 5; i++)
            {
                var spike = Prim(PrimitiveType.Cube, "Crown " + i, body,
                    new Vector3(Mathf.Sin(i * 1.256f) * 0.17f, 2.5f, Mathf.Cos(i * 1.256f) * 0.17f),
                    new Vector3(0.05f, 0.16f, 0.05f), m.gold);
                spike.transform.localRotation = Quaternion.Euler(0, i * 72f, 0);
            }
            var hover = body.gameObject.AddComponent<HoverSpin>();
            hover.degreesPerSecond = 0f;
            hover.bobHeight = 0.15f;
            hover.bobSpeed = 1.5f;
        }

        static void PlaceMonsters(GameObject[] p)
        {
            var root = new GameObject("Monsters").transform;
            void Put(GameObject prefab, float x, float z)
            {
                var go = Place(prefab, root, new Vector3(x, 0, z));
                var face = -new Vector3(x, 0, z);
                go.transform.rotation = Quaternion.LookRotation(face.normalized);
            }
            Put(p[0], 0.4f, 1.9f);
            Put(p[0], 1.5f, 1.6f);
            Put(p[0], 2.3f, 0.7f);
            Put(p[1], -0.6f, 4.3f);
            Put(p[1], 1.4f, 4.6f);
            Put(p[2], 3.9f, 3.6f);
            Put(p[3], -3.4f, 5.6f);
            Put(p[4], 0.5f, 9.5f);
        }

        // ------------------------------------------------------------------ gear
        static GameObject Gear(string name, System.Action<Transform> build)
        {
            var root = new GameObject(name);
            build(root.transform);
            foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{GearDir}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Transform Empty(string name, Transform parent, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static GameObject AlongZ(GameObject go)
        {
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            return go;
        }

        static void AddLight(Transform parent, Vector3 pos, Color color, float range, float intensity)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.localPosition = pos;
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
        }

        static void AddTrail(GameObject go, Material mat, Color color, float width, float time)
        {
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat;
            tr.time = time;
            tr.startWidth = width;
            tr.endWidth = 0f;
            tr.startColor = color;
            tr.endColor = new Color(color.r, color.g, color.b, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildPlayerSystems(GMats m)
        {
            var crystal = m.baseMats.crystal;
            var fx = m.baseMats.fire;

            var sword = Gear("Sword", r =>
            {
                AlongZ(Prim(PrimitiveType.Cylinder, "Grip", r, new Vector3(0, 0, -0.02f), new Vector3(0.035f, 0.1f, 0.035f), m.staffWood));
                Prim(PrimitiveType.Sphere, "Pommel", r, new Vector3(0, 0, -0.13f), Vector3.one * 0.05f, m.gold);
                Prim(PrimitiveType.Cube, "Guard", r, new Vector3(0, 0, 0.09f), new Vector3(0.24f, 0.035f, 0.05f), m.gold);
                Prim(PrimitiveType.Cube, "Blade", r, new Vector3(0, 0, 0.54f), new Vector3(0.06f, 0.012f, 0.86f), m.steel);
                var tip = Prim(PrimitiveType.Cube, "Tip", r, new Vector3(0, 0, 0.97f), new Vector3(0.042f, 0.011f, 0.042f), m.steel);
                tip.transform.localRotation = Quaternion.Euler(0, 45, 0);
                Prim(PrimitiveType.Cube, "Fuller", r, new Vector3(0, 0.007f, 0.45f), new Vector3(0.015f, 0.004f, 0.6f), crystal);
                var mw = r.gameObject.AddComponent<MeleeWeapon>();
                mw.bladeBase = Empty("Blade Base", r, new Vector3(0, 0, 0.12f));
                mw.bladeTip = Empty("Blade Tip", r, new Vector3(0, 0, 0.98f));
            });

            var staff = Gear("Staff", r =>
            {
                AlongZ(Prim(PrimitiveType.Cylinder, "Shaft", r, new Vector3(0, 0, 0.35f), new Vector3(0.04f, 0.75f, 0.04f), m.staffWood));
                Prim(PrimitiveType.Cube, "Cradle", r, new Vector3(0, 0, 1.08f), new Vector3(0.12f, 0.12f, 0.06f), m.gold);
                var orb = Prim(PrimitiveType.Cube, "Crystal", r, new Vector3(0, 0, 1.2f), Vector3.one * 0.13f, crystal);
                orb.transform.localRotation = Quaternion.Euler(45, 0, 45);
                AddLight(r, new Vector3(0, 0, 1.2f), new Color(0.95f, 0.2f, 0.4f), 2.5f, 1.5f);
                var mw = r.gameObject.AddComponent<MeleeWeapon>();
                mw.bladeBase = Empty("Blade Base", r, new Vector3(0, 0, 0.5f));
                mw.bladeTip = Empty("Blade Tip", r, new Vector3(0, 0, 1.25f));
            });

            var focus = Gear("FocusOrb", r =>
            {
                Prim(PrimitiveType.Sphere, "Orb", r, new Vector3(0, 0.05f, 0.05f), Vector3.one * 0.08f, crystal);
                AddLight(r, new Vector3(0, 0.05f, 0.05f), new Color(0.95f, 0.2f, 0.4f), 1.5f, 1f);
            });

            var bow = Gear("Bow", r =>
            {
                Prim(PrimitiveType.Cube, "Riser", r, Vector3.zero, new Vector3(0.04f, 0.24f, 0.045f), m.staffWood);
                var up = Prim(PrimitiveType.Cube, "Limb Upper", r, new Vector3(0, 0.3f, -0.06f), new Vector3(0.03f, 0.4f, 0.03f), m.wood);
                up.transform.localRotation = Quaternion.Euler(-20, 0, 0);
                var lo = Prim(PrimitiveType.Cube, "Limb Lower", r, new Vector3(0, -0.3f, -0.06f), new Vector3(0.03f, 0.4f, 0.03f), m.wood);
                lo.transform.localRotation = Quaternion.Euler(20, 0, 0);
                Prim(PrimitiveType.Cube, "Grip Wrap", r, Vector3.zero, new Vector3(0.046f, 0.09f, 0.05f), m.gold);
                var bv = r.gameObject.AddComponent<BowVisual>();
                bv.topTip = Empty("Top Tip", r, new Vector3(0, 0.488f, -0.128f));
                bv.bottomTip = Empty("Bottom Tip", r, new Vector3(0, -0.488f, -0.128f));
                var line = r.gameObject.GetComponent<LineRenderer>();
                line.sharedMaterial = fx;
                line.startWidth = line.endWidth = 0.006f;
                line.startColor = line.endColor = new Color(0.9f, 0.85f, 0.7f);
                line.shadowCastingMode = ShadowCastingMode.Off;
            });

            var arrow = Gear("Arrow", r =>
            {
                Prim(PrimitiveType.Cube, "Shaft", r, new Vector3(0, 0, 0.35f), new Vector3(0.012f, 0.012f, 0.7f), m.wood);
                var head = Prim(PrimitiveType.Cube, "Head", r, new Vector3(0, 0, 0.71f), new Vector3(0.03f, 0.008f, 0.07f), m.steel);
                head.transform.localRotation = Quaternion.Euler(0, 0, 0);
                Prim(PrimitiveType.Cube, "Fletch V", r, new Vector3(0, 0, 0.06f), new Vector3(0.004f, 0.05f, 0.1f), m.wraith);
                Prim(PrimitiveType.Cube, "Fletch H", r, new Vector3(0, 0, 0.06f), new Vector3(0.05f, 0.004f, 0.1f), m.wraith);
            });

            var bolt = Gear("WineBolt", r =>
            {
                Prim(PrimitiveType.Sphere, "Core", r, Vector3.zero, Vector3.one * 0.2f, crystal);
                AddLight(r, Vector3.zero, new Color(0.95f, 0.2f, 0.4f), 3f, 2f);
                AddTrail(r.gameObject, fx, new Color(0.95f, 0.25f, 0.45f), 0.16f, 0.25f);
            });

            var meteor = Gear("Meteor", r =>
            {
                Prim(PrimitiveType.Sphere, "Core", r, Vector3.zero, Vector3.one * 0.9f, crystal);
                AddLight(r, Vector3.zero, new Color(1f, 0.35f, 0.25f), 10f, 4f);
                AddTrail(r.gameObject, fx, new Color(1f, 0.45f, 0.2f), 0.9f, 0.4f);
            });

            CreatePlayerObjects(sword, staff, focus, bow, arrow, bolt, meteor, fx, m.fxRing);
        }

        /// <summary>
        /// Player systems for another scene (the open world): reuses the saved gear prefabs and FX
        /// materials, and only builds them (with the training materials) if they do not exist yet.
        /// </summary>
        internal static void EnsurePlayerSystems()
        {
            GameObject G(string n) => AssetDatabase.LoadAssetAtPath<GameObject>($"{GearDir}/{n}.prefab");
            var fx = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_FireParticle.mat");
            var ring = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_FxRing.mat");
            GameObject sword = G("Sword"), staff = G("Staff"), focus = G("FocusOrb"), bow = G("Bow"),
                arrow = G("Arrow"), bolt = G("WineBolt"), meteor = G("Meteor");
            if (sword == null || staff == null || focus == null || bow == null || arrow == null || bolt == null ||
                meteor == null || fx == null || ring == null)
            {
                System.IO.Directory.CreateDirectory(GearDir);
                AssetDatabase.Refresh();
                BuildPlayerSystems(CreateGameplayMaterials());
                return;
            }
            CreatePlayerObjects(sword, staff, focus, bow, arrow, bolt, meteor, fx, ring);
        }

        static void CreatePlayerObjects(GameObject sword, GameObject staff, GameObject focus, GameObject bow,
            GameObject arrow, GameObject bolt, GameObject meteor, Material fx, Material ring)
        {
            var go = new GameObject("Player Systems");
            go.AddComponent<PlayerProgress>();
            var rig = go.AddComponent<PlayerRig>();
            rig.swordPrefab = sword;
            rig.staffPrefab = staff;
            rig.focusOrbPrefab = focus;
            rig.bowPrefab = bow;
            rig.arrowPrefab = arrow;
            rig.boltPrefab = bolt;
            rig.meteorPrefab = meteor;
            go.AddComponent<VinewardenBehaviour>().enabled = false;
            go.AddComponent<QvevriMysticBehaviour>().enabled = false;
            go.AddComponent<ThornstalkerBehaviour>().enabled = false;
            go.AddComponent<PlayerHUD>();
            go.AddComponent<PlayerBuffs>();
            go.AddComponent<PlayerInventory>();
            go.AddComponent<TargetSystem>();
            var menu = go.AddComponent<PlayerMenu>();
            menu.panelSprite = LoadSprite("ui_panel_frame");
            menu.buttonSprite = LoadSprite("ui_button_secondary");
            menu.altButtonSprite = LoadSprite("ui_button");

            var fxGo = new GameObject("Combat FX").AddComponent<CombatFx>();
            fxGo.particleMaterial = fx;
            fxGo.ringMaterial = ring;
        }

        // ------------------------------------------------------------------ board
        static void BuildBoard()
        {
            var pos = new Vector3(-1.5f, 1.45f, 1.5f);
            var flat = new Vector3(pos.x, 0, pos.z);
            var canvas = WorldCanvas("Training Board", pos, Quaternion.LookRotation(flat.normalized),
                TrainingBoard.Size, 0.0011f);
            var board = canvas.gameObject.AddComponent<TrainingBoard>();
            var so = new SerializedObject(board);
            so.FindProperty("panelSprite").objectReferenceValue = LoadSprite("ui_panel_frame");
            so.FindProperty("buttonSprite").objectReferenceValue = LoadSprite("ui_button");
            so.FindProperty("button2Sprite").objectReferenceValue = LoadSprite("ui_button_secondary");
            so.FindProperty("dividerSprite").objectReferenceValue = LoadSprite("ui_divider");
            so.ApplyModifiedPropertiesWithoutUndo();
            board.Build();
            EditorUtility.SetDirty(board);
        }

        static void AddAfterLogin(string path)
        {
            var list = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            int loginIdx = list.FindIndex(s => s.path == ScenePath);
            list.Insert(loginIdx >= 0 ? loginIdx + 1 : list.Count, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}

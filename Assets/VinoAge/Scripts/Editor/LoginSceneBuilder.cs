using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using VinoAge.Core;
using VinoAge.UI;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// VinoAge > Build Login Scene
    /// Generates Assets/VinoAge/Scenes/Login.unity: XR rig, night-time ruins environment
    /// (placeholder prefabs), world-space login window and in-world keyboard.
    /// Safe to re-run: it overwrites the scene, materials and placeholder prefabs.
    /// </summary>
    public static class LoginSceneBuilder
    {
        internal const string Root = "Assets/VinoAge";
        internal const string ArtDir = Root + "/Art/Generated";
        internal const string MatDir = Root + "/Materials";
        internal const string PrefabDir = Root + "/Prefabs/Placeholders";
        internal const string ScenePath = Root + "/Scenes/Login.unity";

        internal static readonly string[] XrRigCandidates =
        {
            "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab",
            "Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab",
        };

        // 9-slice borders (pixels) for the generated UI sprites
        internal static readonly Dictionary<string, int> SpriteBorders = new Dictionary<string, int>
        {
            { "ui_panel_frame", 48 }, { "ui_button", 24 }, { "ui_button_secondary", 24 },
            { "ui_input_field", 16 }, { "ui_key", 20 }, { "ui_toggle_bg", 14 },
            { "ui_toggle_check", 0 }, { "ui_divider", 0 }, { "crest_icon", 0 }, { "logo_vinoage", 0 },
        };

        [MenuItem("VinoAge/Build Login Scene", priority = 0)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            EnsureFolders();
            ConfigureTextureImports();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var mats = CreateMaterials();
            SetupLighting(mats);
            BuildEnvironment(mats);
            SetupXR();
            BuildLoginUI();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettingsFirst(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[VinoAge] Login scene built: " + ScenePath);
        }

        // ------------------------------------------------------------------ assets
        internal static void EnsureFolders()
        {
            foreach (var dir in new[] { MatDir, PrefabDir, Path.GetDirectoryName(ScenePath) })
                Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
        }

        internal static void ConfigureTextureImports()
        {
            foreach (var kv in SpriteBorders)
            {
                var path = $"{ArtDir}/{kv.Key}.png";
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true; // world-space UI is viewed at a distance
                ti.spriteBorder = new Vector4(kv.Value, kv.Value, kv.Value, kv.Value);
                ti.SaveAndReimport();
            }

            Configure($"{ArtDir}/sky_panorama.png", ti =>
            {
                ti.textureType = TextureImporterType.Default;
                ti.mipmapEnabled = false; // avoids a seam at the panorama wrap
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.maxTextureSize = 4096;
            });
            Configure($"{ArtDir}/ground_stone.png", ti =>
            {
                ti.textureType = TextureImporterType.Default;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 4;
            });
            Configure($"{ArtDir}/fx_soft_particle.png", ti =>
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
            });
        }

        internal static void Configure(string path, System.Action<TextureImporter> apply)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti) return;
            apply(ti);
            ti.SaveAndReimport();
        }

        internal static Sprite LoadSprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/{name}.png");
        internal static Texture2D LoadTex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/{name}.png");

        internal class Mats
        {
            public Material ground, stone, darkMetal, crystal, fire, sky;
        }

        internal static Mats CreateMaterials()
        {
            var m = new Mats
            {
                ground = Lit("M_Ground", new Color(0.75f, 0.7f, 0.68f), LoadTex("ground_stone"), new Vector2(24, 24)),
                stone = Lit("M_Stone", new Color(0.55f, 0.5f, 0.5f), LoadTex("ground_stone"), new Vector2(1, 3)),
                darkMetal = Lit("M_DarkMetal", new Color(0.12f, 0.1f, 0.1f), null, Vector2.one, metallic: 0.8f, smooth: 0.5f),
                crystal = Lit("M_WineCrystal", new Color(0.45f, 0.05f, 0.15f), null, Vector2.one, smooth: 0.9f,
                    emission: new Color(0.85f, 0.08f, 0.22f)),
                fire = ParticleAdditive("M_FireParticle", LoadTex("fx_soft_particle")),
            };

            var sky = new Material(Shader.Find("Skybox/Panoramic"));
            sky.SetTexture("_MainTex", LoadTex("sky_panorama"));
            sky.SetFloat("_Mapping", 1); // latitude-longitude
            sky.SetFloat("_ImageType", 0); // 360
            sky.SetFloat("_Exposure", 1.1f);
            m.sky = SaveMat(sky, "M_Sky");
            return m;
        }

        internal static Material Lit(string name, Color color, Texture2D tex, Vector2 tiling, float metallic = 0f,
            float smooth = 0.2f, Color? emission = null)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", color);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smooth);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            mat.enableInstancing = true;
            return SaveMat(mat, name);
        }

        internal static Material ParticleAdditive(string name, Texture2D tex)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1);   // transparent
            mat.SetFloat("_Blend", 2);     // additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return SaveMat(mat, name);
        }

        internal static Material SaveMat(Material mat, string name)
        {
            var path = $"{MatDir}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = mat.shader;
                existing.CopyPropertiesFromMaterial(mat);
                existing.shaderKeywords = mat.shaderKeywords;
                existing.renderQueue = mat.renderQueue;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ environment
        internal static void SetupLighting(Mats m)
        {
            RenderSettings.skybox = m.sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.20f, 0.14f, 0.28f);
            RenderSettings.ambientEquatorColor = new Color(0.14f, 0.07f, 0.09f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.02f, 0.03f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.10f, 0.05f, 0.08f);
            RenderSettings.fogDensity = 0.03f;

            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.62f, 0.66f, 0.95f);
            moon.intensity = 0.55f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(38f, 160f, 0f);
            RenderSettings.sun = moon;
        }

        internal static void BuildEnvironment(Mats m)
        {
            var env = new GameObject("Environment").transform;

            var ground = Prim(PrimitiveType.Plane, "Ground", env, Vector3.zero, new Vector3(8, 1, 8), m.ground);
            ground.isStatic = true;
            var platform = Prim(PrimitiveType.Cylinder, "Platform", env, new Vector3(0, -0.08f, 0),
                new Vector3(9, 0.1f, 9), m.stone);
            platform.isStatic = true;

            var pillar = SavePrefab(MakePillar(m), "Pillar");
            var brazier = SavePrefab(MakeBrazier(m), "Brazier");
            var altar = SavePrefab(MakeAltar(m), "Altar");

            // ring of ruined pillars
            var rng = new System.Random(42);
            const int count = 10;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count + Mathf.PI / count;
                var p = Place(pillar, env, new Vector3(Mathf.Sin(a) * 9f, 0, Mathf.Cos(a) * 9f));
                if (rng.NextDouble() < 0.35) // some are broken
                    p.transform.localScale = new Vector3(1, 0.45f + (float)rng.NextDouble() * 0.3f, 1);
                p.transform.Rotate(0, (float)rng.NextDouble() * 90f, 0);
            }

            foreach (var pos in new[]
                     { new Vector3(-3.4f, 0, 3.2f), new Vector3(3.4f, 0, 3.2f), new Vector3(-3.4f, 0, -3.2f), new Vector3(3.4f, 0, -3.2f) })
                Place(brazier, env, pos);

            Place(altar, env, new Vector3(0, 0, 9.5f));
        }

        internal static GameObject MakePillar(Mats m)
        {
            var root = new GameObject("Pillar");
            Prim(PrimitiveType.Cube, "Base", root.transform, new Vector3(0, 0.15f, 0), new Vector3(1.0f, 0.3f, 1.0f), m.stone);
            Prim(PrimitiveType.Cylinder, "Shaft", root.transform, new Vector3(0, 2.5f, 0), new Vector3(0.6f, 2.2f, 0.6f), m.stone);
            Prim(PrimitiveType.Cube, "Capital", root.transform, new Vector3(0, 4.87f, 0), new Vector3(1.1f, 0.35f, 1.1f), m.stone);
            return root;
        }

        internal static GameObject MakeBrazier(Mats m)
        {
            var root = new GameObject("Brazier");
            Prim(PrimitiveType.Cylinder, "Stand", root.transform, new Vector3(0, 0.5f, 0), new Vector3(0.14f, 0.5f, 0.14f), m.darkMetal);
            Prim(PrimitiveType.Sphere, "Bowl", root.transform, new Vector3(0, 1.05f, 0), new Vector3(0.5f, 0.18f, 0.5f), m.darkMetal);

            var fire = new GameObject("Fire");
            fire.transform.SetParent(root.transform, false);
            fire.transform.localPosition = new Vector3(0, 1.12f, 0);
            fire.transform.localRotation = Quaternion.Euler(-90, 0, 0);

            var ps = fire.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 0.1f), new Color(1f, 0.75f, 0.3f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            var emission = ps.emission;
            emission.rateOverTime = 35;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8;
            shape.radius = 0.15f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, 0.3f, 0.1f), 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.2f));
            fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = m.fire;

            var lightGo = new GameObject("Fire Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0, 1.5f, 0);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.25f);
            light.range = 6f;
            light.intensity = 2.5f;
            lightGo.AddComponent<LightFlicker>();
            return root;
        }

        internal static GameObject MakeAltar(Mats m)
        {
            var root = new GameObject("Altar");
            Prim(PrimitiveType.Cube, "Base", root.transform, new Vector3(0, 0.5f, 0), new Vector3(2.4f, 1f, 2.4f), m.stone);
            Prim(PrimitiveType.Cube, "Obelisk", root.transform, new Vector3(0, 1.9f, 0), new Vector3(0.9f, 1.8f, 0.9f), m.stone);

            var crystal = Prim(PrimitiveType.Cube, "Heart of the Vine", root.transform, new Vector3(0, 4.6f, 0),
                Vector3.one * 0.9f, m.crystal);
            crystal.transform.localRotation = Quaternion.Euler(45, 0, 45);
            Object.DestroyImmediate(crystal.GetComponent<Collider>());
            crystal.AddComponent<HoverSpin>();

            var lightGo = new GameObject("Crystal Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0, 4.2f, -1f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.95f, 0.2f, 0.35f);
            light.range = 10f;
            light.intensity = 3f;
            return root;
        }

        internal static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        internal static GameObject SavePrefab(GameObject temp, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(temp, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(temp);
            return prefab;
        }

        internal static GameObject Place(GameObject prefab, Transform parent, Vector3 pos)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = pos;
            return go;
        }

        // ------------------------------------------------------------------ XR
        internal static void SetupXR()
        {
            var rigPath = XrRigCandidates.FirstOrDefault(p => AssetDatabase.LoadAssetAtPath<GameObject>(p) != null);
            if (rigPath == null)
            {
                Debug.LogError("[VinoAge] No XR Origin prefab found. Import XRI Starter Assets.");
                var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
                cam.tag = "MainCamera";
                cam.transform.position = new Vector3(0, 1.6f, 0);
            }
            else
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(rigPath));
                rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            if (Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
                es.transform.SetAsLastSibling();
            }
        }

        // ------------------------------------------------------------------ UI
        internal static void BuildLoginUI()
        {
            var panelSprite = LoadSprite("ui_panel_frame");
            var buttonSprite = LoadSprite("ui_button");
            var button2Sprite = LoadSprite("ui_button_secondary");
            var inputSprite = LoadSprite("ui_input_field");
            var divider = LoadSprite("ui_divider");
            var crest = LoadSprite("crest_icon");
            var logo = LoadSprite("logo_vinoage");

            // ---- main window (≈0.95 m x 1.05 m, 1.45 m in front of the player)
            var canvas = WorldCanvas("Login Canvas", new Vector3(0, 1.48f, 1.45f), Quaternion.identity,
                new Vector2(1000, 1100), 0.00095f);
            var c = canvas.transform;

            UIFactory.Image("Logo", c, new Vector2(0, 0), new Vector2(820, 256), logo);
            var frame = UIFactory.Image("Frame", c, new Vector2(0, 280), new Vector2(760, 800), panelSprite,
                sliced: true, raycast: true).transform;

            // ---- sign-in panel (Meta account: nothing to type)
            var signIn = UIFactory.Stretch("Sign In Panel", frame).transform;
            Title(signIn, "ENTER THE REALM", divider);
            UIFactory.Image("Realm Crest", signIn, new Vector2(0, 260), new Vector2(160, 160), crest);
            UIFactory.Text("Realm", signIn, new Vector2(0, 380), new Vector2(560, 48),
                "Realm:  <color=#F5CC7A>Kakheti</color>", 30, UITheme.Text);
            UIFactory.Text("Hint", signIn, new Vector2(0, 440), new Vector2(620, 40),
                "Signing in with your Meta account", 24, UITheme.GoldDim);
            var retry = UIFactory.Button("Retry Button", signIn, new Vector2(0, 540), new Vector2(560, 84),
                buttonSprite, "TRY AGAIN", 38);
            var exit = UIFactory.Button("Exit Button", signIn, new Vector2(0, 634), new Vector2(276, 64),
                button2Sprite, "Exit", 28);

            // ---- characters panel
            var chars = UIFactory.Stretch("Characters Panel", frame).transform;
            Title(chars, "CHOOSE YOUR HERO", divider);
            var account = UIFactory.Text("Account", chars, new Vector2(0, 140), new Vector2(620, 36), "", 24, UITheme.Text);
            var slots = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                slots[i] = UIFactory.Button($"Slot {i + 1}", chars, new Vector2(0, 212 + i * 92), new Vector2(600, 80),
                    button2Sprite, "", 32);
                var label = slots[i].GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.margin = new Vector4(30, 0, 20, 0);
            }
            var enter = UIFactory.Button("Enter Button", chars, new Vector2(0, 528), new Vector2(560, 84),
                buttonSprite, "ENTER REALM", 40);
            var delete = UIFactory.Button("Delete Button", chars, new Vector2(-142, 634), new Vector2(276, 64),
                button2Sprite, "Delete", 28);
            var charsExit = UIFactory.Button("Exit Button", chars, new Vector2(142, 634), new Vector2(276, 64),
                button2Sprite, "Exit", 28);
            chars.gameObject.SetActive(false);

            // ---- create panel
            var create = UIFactory.Stretch("Create Panel", frame).transform;
            Title(create, "NEW HERO", divider);
            Label(create, "Name (3-16 letters or digits)", 138);
            var nameField = UIFactory.InputField("Name Field", create, new Vector2(-70, 176), new Vector2(420, 64),
                inputSprite, "Hero name...", characterLimit: 16);
            var random = UIFactory.Button("Random Name Button", create, new Vector2(215, 176), new Vector2(130, 64),
                button2Sprite, "Random", 24);
            Label(create, "Profession", 250);
            var profs = new Button[3];
            for (int i = 0; i < 3; i++)
                profs[i] = UIFactory.Button($"Profession {i}", create, new Vector2(-190 + i * 190, 300),
                    new Vector2(182, 70), button2Sprite, "", 22);
            var blurb = UIFactory.Text("Profession Text", create, new Vector2(0, 380), new Vector2(600, 80), "", 24,
                UITheme.Text);
            blurb.textWrappingMode = TextWrappingModes.Normal;
            var createBtn = UIFactory.Button("Create Button", create, new Vector2(0, 528), new Vector2(560, 84),
                buttonSprite, "CREATE HERO", 38);
            var back = UIFactory.Button("Back Button", create, new Vector2(0, 634), new Vector2(276, 64),
                button2Sprite, "Back", 28);
            create.gameObject.SetActive(false);

            // ---- shared status + version
            var status = UIFactory.Text("Status", frame, new Vector2(0, 718), new Vector2(700, 46), "", 26, UITheme.Text);
            UIFactory.Text("Version", frame, new Vector2(250, 766), new Vector2(220, 24), "v0.2 · online alpha", 18,
                UITheme.GoldDim, TextAlignmentOptions.MidlineRight);

            // ---- keyboard (tilted, below the window; only shown while naming a hero)
            var kbCanvas = WorldCanvas("Keyboard Canvas", new Vector3(0, 0.85f, 1.05f), Quaternion.Euler(40f, 0, 0),
                VRKeyboard.PreferredSize, 0.0008f);
            var keyboard = kbCanvas.gameObject.AddComponent<VRKeyboard>();
            var kso = new SerializedObject(keyboard);
            kso.FindProperty("keySprite").objectReferenceValue = LoadSprite("ui_key");
            kso.FindProperty("backgroundSprite").objectReferenceValue = panelSprite;
            kso.ApplyModifiedPropertiesWithoutUndo();
            keyboard.Build();

            // ---- network (persists into the world scene)
            PrefabUtility.InstantiatePrefab(OnlineBuilder.EnsureNetworkManagerPrefab());

            // ---- controller
            var controller = new GameObject("Login Controller").AddComponent<LoginController>();
            var so = new SerializedObject(controller);
            Set(so, "signInPanel", signIn.gameObject);
            Set(so, "charactersPanel", chars.gameObject);
            Set(so, "createPanel", create.gameObject);
            Set(so, "retryButton", retry);
            Set(so, "exitButton", exit);
            SetArray(so, "slotButtons", slots);
            Set(so, "enterButton", enter);
            Set(so, "deleteButton", delete);
            Set(so, "charactersExitButton", charsExit);
            Set(so, "nameField", nameField);
            Set(so, "randomNameButton", random);
            SetArray(so, "professionButtons", profs);
            Set(so, "professionText", blurb);
            Set(so, "createButton", createBtn);
            Set(so, "backButton", back);
            Set(so, "statusText", status);
            Set(so, "accountText", account);
            Set(so, "keyboard", keyboard);
            SetArray(so, "worldCanvases", new Object[] { canvas, kbCanvas });
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetArray(SerializedObject so, string prop, IList<Object> values)
        {
            var arr = so.FindProperty(prop);
            if (arr == null) { Debug.LogError($"[VinoAge] Missing property {prop}"); return; }
            arr.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        internal static void Title(Transform parent, string text, Sprite divider)
        {
            UIFactory.Text("Title", parent, new Vector2(0, 38), new Vector2(620, 60), text, 46, UITheme.Gold,
                TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Image("Divider", parent, new Vector2(0, 100), new Vector2(480, 24), divider);
        }

        internal static void Label(Transform parent, string text, float y) =>
            UIFactory.Text(text + " Label", parent, new Vector2(0, y), new Vector2(560, 34), text, 25, UITheme.GoldDim,
                TextAlignmentOptions.MidlineLeft);

        internal static Canvas WorldCanvas(string name, Vector3 pos, Quaternion rot, Vector2 size, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2;
            go.AddComponent<GraphicRaycaster>();          // mouse (editor testing)
            go.AddComponent<TrackedDeviceGraphicRaycaster>(); // XR rays / poke
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.SetPositionAndRotation(pos, rot);
            rt.localScale = Vector3.one * scale;
            return canvas;
        }

        internal static void Set(SerializedObject so, string prop, Object value)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogError($"[VinoAge] Missing property {prop}"); return; }
            p.objectReferenceValue = value;
        }

        internal static void AddSceneToBuildSettingsFirst(string path)
        {
            var list = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}

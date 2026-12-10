using System.IO;
using System.Linq;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Observing;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Component.Observing;
using FishNet.Transporting.Tugboat;
using TMPro;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using VinoAge.Online;
using VinoAge.Online.Net;

namespace VinoAge.EditorTools
{
    /// <summary>
    /// VinoAge > Online: the network prefab (FishNet NetworkManager + VinoAge realm scripts),
    /// the player avatar prefab, the online settings asset, and the dedicated-server scene/build.
    /// </summary>
    public static class OnlineBuilder
    {
        const string Dir = LoginSceneBuilder.Root + "/Prefabs/Online";
        const string ManagerPath = Dir + "/NetworkManager.prefab";
        const string AvatarPath = Dir + "/Net_Avatar.prefab";
        const string DistancePath = Dir + "/PlayerDistance.asset";
        const string ConfigPath = LoginSceneBuilder.Root + "/Resources/VinoAgeOnline.asset";
        const string ServerScenePath = LoginSceneBuilder.Root + "/Scenes/Realm_Server.unity";

        /// <summary>How far away (m) other players are visible and send you updates.</summary>
        const float PlayerViewDistance = 150f;

        [MenuItem("VinoAge/Online/Settings", priority = 40)]
        static void SelectConfig() => Selection.activeObject = EnsureConfig();

        [MenuItem("VinoAge/Online/Rebuild Network Prefabs", priority = 41)]
        static void Rebuild()
        {
            EnsureNetworkManagerPrefab(force: true);
            Debug.Log("[VinoAge] Network prefabs rebuilt");
        }

        public static OnlineConfig EnsureConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<OnlineConfig>(ConfigPath);
            if (cfg != null) return cfg;
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            cfg = ScriptableObject.CreateInstance<OnlineConfig>();
            AssetDatabase.CreateAsset(cfg, ConfigPath);
            return cfg;
        }

        public static GameObject EnsureNetworkManagerPrefab(bool force = false)
        {
            EnsureConfig();
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ManagerPath);
            if (existing != null && !force) return existing;
            Directory.CreateDirectory(Dir);

            var avatar = EnsureAvatarPrefab(force);

            var go = new GameObject("NetworkManager");
            var nm = go.AddComponent<NetworkManager>();
            var tug = go.AddComponent<Tugboat>();
            go.AddComponent<TransportManager>().Transport = tug;

            // Players only see (and are sent) other players within PlayerViewDistance.
            var distance = AssetDatabase.LoadAssetAtPath<DistanceCondition>(DistancePath);
            if (distance == null)
            {
                distance = ScriptableObject.CreateInstance<DistanceCondition>();
                AssetDatabase.CreateAsset(distance, DistancePath);
            }
            var dso = new SerializedObject(distance);
            dso.FindProperty("_maximumDistance").floatValue = PlayerViewDistance;
            dso.ApplyModifiedPropertiesWithoutUndo();
            var observers = go.AddComponent<ObserverManager>();
            var oso = new SerializedObject(observers);
            var conds = oso.FindProperty("_defaultConditions");
            conds.arraySize = 1;
            conds.GetArrayElementAtIndex(0).objectReferenceValue = distance;
            oso.ApplyModifiedPropertiesWithoutUndo();

            go.AddComponent<VinoAuthenticator>();
            var server = go.AddComponent<RealmServer>();
            var sso = new SerializedObject(server);
            sso.FindProperty("avatarPrefab").objectReferenceValue = avatar.GetComponent<NetworkObject>();
            sso.ApplyModifiedPropertiesWithoutUndo();
            go.AddComponent<RealmClient>();

            // Spawnable prefabs: FishNet's auto-generated list, with our avatar in it.
            var prefabs = AssetDatabase.LoadAssetAtPath<SinglePrefabObjects>("Assets/DefaultPrefabObjects.asset");
            if (prefabs != null)
            {
                prefabs.AddObject(avatar.GetComponent<NetworkObject>(), checkForDuplicates: true);
                EditorUtility.SetDirty(prefabs);
                nm.SpawnablePrefabs = prefabs;
            }
            else Debug.LogWarning("[VinoAge] Assets/DefaultPrefabObjects.asset missing: open FishNet settings to regenerate it");

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, ManagerPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        static GameObject EnsureAvatarPrefab(bool force)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPath);
            if (existing != null && !force) return existing;

            var robe = LoginSceneBuilder.SaveMat(new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.55f, 0.2f, 0.25f) }, "Net_AvatarRobe");
            var skin = LoginSceneBuilder.SaveMat(new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.86f, 0.7f, 0.58f) }, "Net_AvatarSkin");

            var root = new GameObject("Net_Avatar");
            root.AddComponent<NetworkObject>();
            var avatar = root.AddComponent<NetworkAvatar>();

            var head = Part(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0, 1.6f, 0), new Vector3(0.22f, 0.26f, 0.24f), skin);
            Part(PrimitiveType.Cube, "Visor", head.transform, new Vector3(0, 0.05f, 0.42f), new Vector3(0.8f, 0.2f, 0.2f), robe);
            var body = Part(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0, 0.85f, 0), new Vector3(0.42f, 0.62f, 0.3f), robe);
            var left = Part(PrimitiveType.Cube, "LeftHand", root.transform, new Vector3(-0.3f, 1.1f, 0.2f), new Vector3(0.08f, 0.1f, 0.15f), skin);
            var right = Part(PrimitiveType.Cube, "RightHand", root.transform, new Vector3(0.3f, 1.1f, 0.2f), new Vector3(0.08f, 0.1f, 0.15f), skin);

            var plate = new GameObject("Nameplate").AddComponent<TextMeshPro>();
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0, 1.95f, 0);
            plate.fontSize = 2.2f;
            plate.alignment = TextAlignmentOptions.Center;
            plate.color = new Color(0.93f, 0.89f, 0.82f);
            plate.outlineWidth = 0.2f;
            plate.rectTransform.sizeDelta = new Vector2(3f, 1f);
            plate.text = "Hero";

            var so = new SerializedObject(avatar);
            so.FindProperty("head").objectReferenceValue = head.transform;
            so.FindProperty("leftHand").objectReferenceValue = left.transform;
            so.FindProperty("rightHand").objectReferenceValue = right.transform;
            so.FindProperty("body").objectReferenceValue = body.transform;
            so.FindProperty("nameplate").objectReferenceValue = plate;
            var tinted = so.FindProperty("tinted");
            tinted.arraySize = 1;
            tinted.GetArrayElementAtIndex(0).objectReferenceValue = body.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, AvatarPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // players walk through each other
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // ------------------------------------------------------------------ dedicated server
        [MenuItem("VinoAge/Online/Build Realm Server Scene", priority = 50)]
        public static void BuildServerScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PrefabUtility.InstantiatePrefab(EnsureNetworkManagerPrefab());
            EditorSceneManager.SaveScene(scene, ServerScenePath);
            Debug.Log("[VinoAge] Realm server scene built: " + ServerScenePath);
        }

        [MenuItem("VinoAge/Online/Build Realm Server (Linux)", priority = 51)]
        static void BuildLinuxServer() => BuildServer(BuildTarget.StandaloneLinux64, true, "Builds/RealmServer-Linux/VinoAgeRealm.x86_64");

        [MenuItem("VinoAge/Online/Build Realm Server (Windows, local test)", priority = 52)]
        static void BuildWindowsServer() => BuildServer(BuildTarget.StandaloneWindows64, false, "Builds/RealmServer-Win/VinoAgeRealm.exe");

        static void BuildServer(BuildTarget target, bool dedicatedSubtarget, string output)
        {
            if (!File.Exists(ServerScenePath)) BuildServerScene();
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
            {
                EditorUtility.DisplayDialog("VinoAge", $"{target} build support is not installed.\nAdd it in Unity Hub > Installs > Add modules" +
                    (dedicatedSubtarget ? " (Linux Dedicated Server Build Support)." : "."), "OK");
                return;
            }
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ServerScenePath },
                target = target,
                locationPathName = output,
                subtarget = dedicatedSubtarget ? (int)StandaloneBuildSubtarget.Server : (int)StandaloneBuildSubtarget.Player,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[VinoAge] Realm server build {report.summary.result}: {output} ({report.summary.totalTime})");
            if (report.summary.result == BuildResult.Succeeded && !dedicatedSubtarget)
                Debug.Log("[VinoAge] Run it with:  VinoAgeRealm.exe -batchmode -nographics -realm -port 7770");
        }
    }
}

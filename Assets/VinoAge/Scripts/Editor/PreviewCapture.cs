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
                if (which == "training") TrainingGroundsBuilder.Build();
                else if (which == "world") WorldTools.BakeBuildAndPreview();
                else LoginSceneBuilder.Build();
            }
            if (!File.Exists(RequestFile)) return;
            var args = File.ReadAllText(RequestFile).Trim();
            File.Delete(RequestFile);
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

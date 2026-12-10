using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

namespace VinoAge.World
{
    /// <summary>
    /// Moves the player (XR Origin) to a ground position with a short fade to black, making sure
    /// the terrain there is loaded first. Works without XR too (moves the main camera's root).
    /// </summary>
    public static class PlayerTeleport
    {
        public static bool Busy { get; private set; }
        public static float LastTeleportTime { get; private set; } = -100f;

        public static void To(MonoBehaviour host, Vector3 groundPosition, float yawDegrees, System.Action arrived = null)
        {
            if (Busy || host == null) return;
            host.StartCoroutine(Run(groundPosition, yawDegrees, arrived));
        }

        static IEnumerator Run(Vector3 target, float yaw, System.Action arrived)
        {
            Busy = true;
            var cam = Camera.main;
            var fader = ScreenFader.For(cam);
            if (fader != null) yield return fader.Fade(1f, 0.25f);

            var streamer = TerrainStreamer.Instance;
            if (streamer != null && streamer.settings != null)
            {
                streamer.LoadAroundImmediate(target, streamer.settings.chunkSize * 1.5f);
                if (streamer.TryGetHeight(target, out float h)) target.y = h;
            }

            var origin = Object.FindAnyObjectByType<XROrigin>();
            Transform rig = origin != null ? origin.transform : cam != null ? cam.transform.root : null;
            if (rig != null)
            {
                var cc = rig.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                // face the requested direction (rotate around the head so the player doesn't swing)
                if (origin != null && cam != null)
                {
                    float current = cam.transform.eulerAngles.y;
                    origin.RotateAroundCameraUsingOriginUp(Mathf.DeltaAngle(current, yaw));
                }
                // put the feet under the camera onto the target
                var head = cam != null ? cam.transform.position : rig.position;
                var feet = new Vector3(head.x, rig.position.y, head.z);
                rig.position += target + Vector3.up * 0.05f - feet;

                if (cc != null) cc.enabled = true;
            }
            LastTeleportTime = Time.time;
            arrived?.Invoke();
            yield return null; // let one frame of streaming settle before revealing
            if (fader != null) yield return fader.Fade(0f, 0.35f);
            Busy = false;
        }
    }

    /// <summary>Black world-space quad in front of the camera (works in VR, unlike screen-space overlays).</summary>
    public class ScreenFader : MonoBehaviour
    {
        Image image;

        public static ScreenFader For(Camera cam)
        {
            if (cam == null) return null;
            var f = cam.GetComponentInChildren<ScreenFader>();
            if (f != null) return f;
            var go = new GameObject("Screen Fader", typeof(RectTransform));
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0, 0, Mathf.Max(cam.nearClipPlane * 2f, 0.12f));
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.001f;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 32000;
            ((RectTransform)go.transform).sizeDelta = new Vector2(2000, 2000);
            f = go.AddComponent<ScreenFader>();
            var img = new GameObject("Black", typeof(RectTransform)).AddComponent<Image>();
            img.transform.SetParent(go.transform, false);
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            img.color = new Color(0, 0, 0, 0);
            img.raycastTarget = false;
            f.image = img;
            return f;
        }

        /// <summary>Brief coloured flash (e.g. red when hurt). Skipped while a fade is running.</summary>
        public IEnumerator Flash(Color color, float seconds)
        {
            if (image.color.a > 0.01f && image.color.r < 0.01f) yield break; // black fade in progress
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (PlayerTeleport.Busy) yield break;
                image.color = new Color(color.r, color.g, color.b, color.a * (1f - t / seconds));
                yield return null;
            }
            if (!PlayerTeleport.Busy) image.color = new Color(0, 0, 0, 0);
        }

        public IEnumerator Fade(float to, float seconds)
        {
            float from = image.color.a;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                image.color = new Color(0, 0, 0, Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            image.color = new Color(0, 0, 0, to);
        }
    }
}

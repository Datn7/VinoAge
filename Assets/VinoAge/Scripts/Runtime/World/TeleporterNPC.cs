using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using VinoAge.UI;

namespace VinoAge.World
{
    /// <summary>
    /// A settlement's Gatekeeper. Walk up to it and a travel menu opens beside it (point with a
    /// controller ray and pull the trigger, or poke a button); walk away and it closes.
    /// Name plate above the head. Look and size come from the populator's prefab.
    /// </summary>
    public class TeleporterNPC : MonoBehaviour
    {
        public float openDistance = 3f;
        public float closeDistance = 4.2f;

        public Settlement Home { get; private set; }

        WorldPopulator populator;
        Transform nameplate;
        Canvas menu;
        bool dismissed; // closed with "Farewell": stays closed until the player walks away

        public void Init(WorldPopulator owner, Settlement home)
        {
            populator = owner;
            Home = home;
            BuildNameplate();
        }

        void BuildNameplate()
        {
            var go = new GameObject("Nameplate");
            go.transform.SetParent(transform, false);
            // TextMeshPro swaps the Transform for a RectTransform: take the reference afterwards
            var name = go.AddComponent<TextMeshPro>();
            nameplate = name.transform;
            nameplate.localPosition = new Vector3(0, 2.15f, 0);
            name.text = $"<b>{Home.keeperName}</b>\n<size=70%><color=#B8946A>Gatekeeper</color></size>";
            name.fontSize = 1.6f;
            name.alignment = TextAlignmentOptions.Center;
            name.color = new Color(0.96f, 0.8f, 0.48f);
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.rectTransform.sizeDelta = new Vector2(2.5f, 0.6f);
            name.outlineWidth = 0.15f;
            name.outlineColor = new Color32(0, 0, 0, 180);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = cam.transform.position;

            var flat = new Vector3(head.x - transform.position.x, 0, head.z - transform.position.z);
            float d = flat.magnitude;
            bool justArrived = Time.time - PlayerTeleport.LastTeleportTime < 1f;
            if (d > closeDistance) dismissed = false;
            if (menu == null && d < openDistance && !dismissed && !PlayerTeleport.Busy && !justArrived) OpenMenu(cam);
            else if (menu != null && d > closeDistance) CloseMenu();

            // turn to greet the traveller
            if (d < 8f && d > 0.1f)
            {
                var want = Quaternion.LookRotation(flat / d);
                transform.rotation = Quaternion.Slerp(transform.rotation, want, Time.deltaTime * 3f);
            }
            // billboard last (after the body turned), aligned with the view like the location banner
            if (nameplate != null) nameplate.rotation = cam.transform.rotation;
        }

        public void CloseMenu()
        {
            if (menu != null) Destroy(menu.gameObject);
            menu = null;
        }

        void OpenMenu(Camera cam)
        {
            var destinations = populator.Destinations(Home);
            const float rowH = 84f, top = 200f;
            var size = new Vector2(780, top + destinations.Count * rowH + 120);

            var go = new GameObject($"{Home.keeperName} Travel Menu", typeof(RectTransform));
            go.layer = 5;
            menu = go.AddComponent<Canvas>();
            menu.renderMode = RenderMode.WorldSpace;
            menu.worldCamera = cam;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            go.AddComponent<GraphicRaycaster>();          // mouse (editor testing)
            go.AddComponent<TrackedDeviceGraphicRaycaster>(); // XR rays / poke
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * 0.0011f;

            // beside the gatekeeper, at chest height, facing the player
            var head = cam.transform.position;
            var toPlayer = head - transform.position;
            toPlayer.y = 0;
            toPlayer.Normalize();
            var side = Vector3.Cross(Vector3.up, toPlayer);
            var pos = transform.position + toPlayer * 1.2f + side * 0.5f + Vector3.up * 1.3f;
            rt.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head));

            var bg = go.AddComponent<Image>();
            bg.sprite = populator.panelSprite;
            bg.type = Image.Type.Sliced;
            if (bg.sprite == null) bg.color = new Color(0.08f, 0.06f, 0.06f, 0.92f);

            UIFactory.Text("Title", rt, new Vector2(0, 34), new Vector2(700, 60), $"Gatekeeper {Home.keeperName}", 46,
                UITheme.Gold, TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Text("Subtitle", rt, new Vector2(0, 100), new Vector2(700, 40),
                $"{Home.displayName} · <i>Where shall I send you, traveller?</i>", 26, UITheme.Text);

            var here = new Vector2(transform.position.x, transform.position.z);
            for (int i = 0; i < destinations.Count; i++)
            {
                var dest = destinations[i];
                float km = (dest.center - here).magnitude / 1000f;
                string label = $"{dest.displayName}  <size=65%><color=#B8946A>{EndlessGenerator.KindLabel(dest.kind)} · {km:0.0} km</color></size>";
                var btn = UIFactory.Button("Go " + dest.displayName, rt, new Vector2(0, top + i * rowH), new Vector2(680, 72),
                    populator.buttonSprite, label, 30);
                btn.onClick.AddListener(() => populator.TeleportTo(dest));
            }
            if (destinations.Count == 0)
                UIFactory.Text("None", rt, new Vector2(0, top), new Vector2(680, 60), "No destinations within reach.", 28, UITheme.Text);

            var close = UIFactory.Button("Farewell", rt, new Vector2(0, top + destinations.Count * rowH + 24), new Vector2(300, 60),
                populator.closeButtonSprite != null ? populator.closeButtonSprite : populator.buttonSprite, "Farewell", 28);
            close.onClick.AddListener(() => { dismissed = true; CloseMenu(); });
        }

        void OnDestroy() => CloseMenu();
    }
}

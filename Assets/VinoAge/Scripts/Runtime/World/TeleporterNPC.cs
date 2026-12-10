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
            var here = new Vector2(transform.position.x, transform.position.z);
            var destinations = populator.Destinations(Home);
            var hunts = populator.HuntingDestinations(here);
            const float rowH = 74f, top = 190f, headerH = 64f;
            int rows = destinations.Count + hunts.Count;
            float height = top + rows * rowH + (hunts.Count > 0 ? headerH : 0) + 120;
            var size = new Vector2(780, height);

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
            rt.localScale = Vector3.one * 0.001f;

            // beside the gatekeeper, at chest height, facing the player
            var head = cam.transform.position;
            var toPlayer = head - transform.position;
            toPlayer.y = 0;
            toPlayer.Normalize();
            var side = Vector3.Cross(Vector3.up, toPlayer);
            var pos = transform.position + toPlayer * 1.2f + side * 0.5f + Vector3.up * 1.35f;
            rt.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head));

            var bg = go.AddComponent<Image>();
            bg.sprite = populator.panelSprite;
            bg.type = Image.Type.Sliced;
            if (bg.sprite == null) bg.color = new Color(0.08f, 0.06f, 0.06f, 0.92f);

            UIFactory.Text("Title", rt, new Vector2(0, 34), new Vector2(700, 60), $"Gatekeeper {Home.keeperName}", 46,
                UITheme.Gold, TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Text("Subtitle", rt, new Vector2(0, 100), new Vector2(700, 40),
                $"{Home.displayName} · <i>Where shall I send you, traveller?</i>", 26, UITheme.Text);

            float y = top;
            foreach (var dest in destinations)
            {
                float km = (dest.center - here).magnitude / 1000f;
                long cost = populator.TeleportCost(here, dest.center);
                string label = $"{dest.displayName}  <size=65%><color=#B8946A>{EndlessGenerator.KindLabel(dest.kind)} · {km:0.0} km · {CostLabel(cost)}</color></size>";
                var btn = UIFactory.Button("Go " + dest.displayName, rt, new Vector2(0, y), new Vector2(680, 64),
                    populator.buttonSprite, label, 28);
                btn.interactable = CanAfford(cost);
                btn.onClick.AddListener(() => populator.TeleportTo(dest, here));
                y += rowH;
            }
            if (destinations.Count == 0 && hunts.Count == 0)
                UIFactory.Text("None", rt, new Vector2(0, y), new Vector2(680, 60), "No destinations within reach.", 28, UITheme.Text);

            if (hunts.Count > 0)
            {
                UIFactory.Text("Hunting Header", rt, new Vector2(0, y + 8), new Vector2(680, 44),
                    "<color=#FF8A70>— Hunting grounds —</color>", 30, UITheme.Gold, TextAlignmentOptions.Center, FontStyles.Bold);
                y += headerH;
                foreach (var g in hunts)
                {
                    float km = (g.center - here).magnitude / 1000f;
                    long cost = populator.TeleportCost(here, g.center);
                    string boss = g.raidBoss != null ? " <color=#FF5A3C>(boss)</color>" : "";
                    string label = $"{g.name}{boss}  <size=65%><color=#FF9A80>{g.LevelLabel}</color><color=#B8946A> · {km:0.0} km · {CostLabel(cost)}</color></size>";
                    var btn = UIFactory.Button("Hunt " + g.name, rt, new Vector2(0, y), new Vector2(680, 64),
                        populator.buttonSprite, label, 28);
                    btn.interactable = CanAfford(cost);
                    btn.onClick.AddListener(() => populator.TeleportTo(g, here));
                    y += rowH;
                }
            }

            var close = UIFactory.Button("Farewell", rt, new Vector2(0, y + 24), new Vector2(300, 60),
                populator.closeButtonSprite != null ? populator.closeButtonSprite : populator.buttonSprite, "Farewell", 28);
            close.onClick.AddListener(() => { dismissed = true; CloseMenu(); });
        }

        static string CostLabel(long cost) => cost <= 0 ? "free" : $"{cost:N0} Cr";
        static bool CanAfford(long cost) => cost <= 0 || (VinoAge.Gameplay.PlayerInventory.Instance != null && VinoAge.Gameplay.PlayerInventory.Instance.Crowns >= cost);

        void OnDestroy() => CloseMenu();
    }
}

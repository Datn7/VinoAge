using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using TMPro;
using UnityEngine;
using VinoAge.Gameplay;

namespace VinoAge.Online.Net
{
    /// <summary>
    /// A player in the realm as others see them: head, two hands, a body and a nameplate.
    /// The owner sends its VR pose ~15 times a second; the server checks it, moves the object
    /// (so distance-based visibility works) and relays it to nearby players, who smooth it.
    /// </summary>
    public class NetworkAvatar : NetworkBehaviour
    {
        [SerializeField] Transform head, leftHand, rightHand, body;
        [SerializeField] TextMeshPro nameplate;
        [SerializeField] Renderer[] tinted;
        [SerializeField] float sendRate = 15f;
        [Tooltip("Faster than this (m/s) between two poses counts as a teleport: snap, no smoothing.")]
        [SerializeField] float snapSpeed = 40f;

        readonly SyncVar<string> charName = new();
        readonly SyncVar<int> level = new();
        readonly SyncVar<int> profession = new();

        struct Pose { public Vector3 hp, lp, rp; public Quaternion hr, lr, rr; }
        Pose target;
        bool hasTarget;
        float nextSend;

        static readonly Color[] ProfessionColors =
        {
            new Color(0.55f, 0.2f, 0.25f),  // Vinewarden: wine red
            new Color(0.3f, 0.35f, 0.65f),  // Qvevri Mystic: clay blue
            new Color(0.3f, 0.5f, 0.25f),   // Thornstalker: vine green
        };

        public string CharacterName => charName.Value;
        public int Level => level.Value;

        void Awake()
        {
            charName.OnChange += (_, _, _) => RefreshPlate();
            level.OnChange += (_, _, _) => RefreshPlate();
            profession.OnChange += (_, next, _) => Tint(next);
        }

        // ------------------------------------------------------------------ server
        public void ServerInit(string name, int lvl, int prof)
        {
            charName.Value = name;
            level.Value = lvl;
            profession.Value = prof;
        }

        public void ServerSetLevel(int lvl) => level.Value = lvl;

        [ServerRpc(RequireOwnership = true)]
        void SendPose(Vector3 hp, Quaternion hr, Vector3 lp, Quaternion lr, Vector3 rp, Quaternion rr,
            Channel channel = Channel.Unreliable)
        {
            if (!Valid(hp) || !Valid(lp) || !Valid(rp)) return;
            // Hands must stay near the head; anything else is a bad or forged packet.
            if ((lp - hp).sqrMagnitude > 4f || (rp - hp).sqrMagnitude > 4f) return;
            ApplyPose(hp, hr, lp, lr, rp, rr);
            RelayPose(hp, hr, lp, lr, rp, rr);
        }

        [ObserversRpc(ExcludeOwner = true)]
        void RelayPose(Vector3 hp, Quaternion hr, Vector3 lp, Quaternion lr, Vector3 rp, Quaternion rr,
            Channel channel = Channel.Unreliable)
        {
            if (IsServerInitialized) return; // already applied in SendPose (host)
            ApplyPose(hp, hr, lp, lr, rp, rr);
        }

        void ApplyPose(Vector3 hp, Quaternion hr, Vector3 lp, Quaternion lr, Vector3 rp, Quaternion rr)
        {
            // Teleports (gatekeepers, death) jump far: snap instead of sliding across the map.
            bool snap = !hasTarget || (hp - target.hp).magnitude * sendRate > snapSpeed;
            target = new Pose { hp = hp, hr = hr, lp = lp, lr = lr, rp = rp, rr = rr };
            hasTarget = true;
            // The root follows the feet so observer distance checks use the player's position.
            transform.position = new Vector3(hp.x, hp.y - 1.6f, hp.z);
            if (snap) Place(1f);
        }

        static bool Valid(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) && v.sqrMagnitude < 1e10f;

        // ------------------------------------------------------------------ client
        public override void OnStartClient()
        {
            base.OnStartClient();
            // You never see your own avatar: your real hands and head are already there.
            if (IsOwner) foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            RefreshPlate();
            Tint(profession.Value);
        }

        void Update()
        {
            if (IsOwner)
            {
                if (Time.unscaledTime < nextSend) return;
                nextSend = Time.unscaledTime + 1f / sendRate;
                var rig = PlayerRig.Instance;
                if (rig == null || rig.Head == null) return;
                var l = rig.Left != null ? rig.Left.transform : rig.Head;
                var r = rig.Right != null ? rig.Right.transform : rig.Head;
                SendPose(rig.Head.position, rig.Head.rotation, l.position, l.rotation, r.position, r.rotation);
                return;
            }
            if (hasTarget) Place(1f - Mathf.Exp(-12f * Time.deltaTime));

            if (nameplate != null && Camera.main != null)
                nameplate.transform.rotation = Quaternion.LookRotation(nameplate.transform.position - Camera.main.transform.position);
        }

        void Place(float t)
        {
            head.SetPositionAndRotation(Vector3.Lerp(head.position, target.hp, t), Quaternion.Slerp(head.rotation, target.hr, t));
            leftHand.SetPositionAndRotation(Vector3.Lerp(leftHand.position, target.lp, t), Quaternion.Slerp(leftHand.rotation, target.lr, t));
            rightHand.SetPositionAndRotation(Vector3.Lerp(rightHand.position, target.rp, t), Quaternion.Slerp(rightHand.rotation, target.rr, t));
            if (body != null)
            {
                // Body hangs under the head and turns with the head's yaw only.
                var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = body.forward;
                body.SetPositionAndRotation(head.position + Vector3.down * 0.75f, Quaternion.LookRotation(fwd));
            }
            if (nameplate != null) nameplate.transform.position = head.position + Vector3.up * 0.35f;
        }

        void RefreshPlate()
        {
            if (nameplate != null) nameplate.text = $"{charName.Value}\n<size=70%><color=#F5CC7A>Lv {level.Value}</color></size>";
        }

        void Tint(int prof)
        {
            var c = ProfessionColors[Mathf.Clamp(prof, 0, 2)];
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", c);
            foreach (var r in tinted) if (r != null) r.SetPropertyBlock(block);
        }
    }
}

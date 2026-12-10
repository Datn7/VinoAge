using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Connects gameplay to the XR rig: finds head + controllers, tracks hand motion,
    /// runs skill cooldowns, and switches the active profession behaviour.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PlayerRig : MonoBehaviour
    {
        public static PlayerRig Instance { get; private set; }

        [Header("Weapon / spell visuals (placeholder prefabs, replace freely)")]
        public GameObject swordPrefab;
        public GameObject staffPrefab;
        public GameObject focusOrbPrefab;
        public GameObject bowPrefab;
        public GameObject arrowPrefab;
        public GameObject boltPrefab;
        public GameObject meteorPrefab;

        [Tooltip("Extra rotation for weapons in the hand. OpenXR grip pose: +Z runs out of the top of the fist.")]
        public Vector3 weaponRotationOffset = Vector3.zero;

        public Transform Origin { get; private set; }
        public Transform Head { get; private set; }
        public TrackedHand Left { get; private set; }
        public TrackedHand Right { get; private set; }
        public PlayerProgress Progress { get; private set; }

        /// <summary>Head forward in origin space (for gesture classification).</summary>
        public Vector3 HeadForwardLocal => Origin != null ? Origin.InverseTransformDirection(Head.forward) : Head.forward;
        public Vector3 HeadForwardFlat
        {
            get
            {
                var f = Head.forward;
                f.y = 0;
                return f.sqrMagnitude < 0.001f ? Vector3.forward : f.normalized;
            }
        }
        public Vector3 FeetPosition
        {
            get
            {
                var p = Head.position;
                p.y = Origin != null ? Origin.position.y : 0f;
                return p;
            }
        }

        readonly Dictionary<string, float> cooldownUntil = new Dictionary<string, float>();
        ProfessionBehaviour[] behaviours;
        float lastMpWarning;

        void Awake()
        {
            Instance = this;
            Progress = GetComponent<PlayerProgress>();
            FindRig();
            behaviours = GetComponents<ProfessionBehaviour>();
            foreach (var b in behaviours) b.enabled = false;
        }

        void Start()
        {
            Progress.ProfessionChanged += _ => ActivateProfession();
            Progress.LeveledUp += OnLevelUp;
            ActivateProfession();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void FindRig()
        {
            var xrOrigin = FindAnyObjectByType<XROrigin>();
            Origin = xrOrigin != null ? xrOrigin.transform : null;
            var cam = xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;
            Head = cam != null ? cam.transform : transform;

            Transform left = null, right = null;
            if (Origin != null)
            {
                foreach (var t in Origin.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Left Controller") left = t;
                    else if (t.name == "Right Controller") right = t;
                }
            }

            // Desktop fallback: fake hands in front of the camera.
            if (left == null) left = MakeFakeHand("Fake Left Hand", new Vector3(-0.25f, -0.3f, 0.4f));
            if (right == null) right = MakeFakeHand("Fake Right Hand", new Vector3(0.25f, -0.3f, 0.4f));

            Left = new TrackedHand(left, XRNode.LeftHand, Origin);
            Right = new TrackedHand(right, XRNode.RightHand, Origin);
        }

        Transform MakeFakeHand(string name, Vector3 offset)
        {
            var t = new GameObject(name).transform;
            t.SetParent(Head, false);
            t.localPosition = offset;
            return t;
        }

        void Update()
        {
            Left.Tick();
            Right.Tick();
        }

        void ActivateProfession()
        {
            var id = Progress.Profession;
            foreach (var b in behaviours) b.enabled = b.Profession == id;
        }

        void OnLevelUp(int level)
        {
            var feet = FeetPosition + Vector3.up * 0.05f;
            CombatFx.Ring(feet, new Color(1f, 0.8f, 0.35f), 2.5f, 0.9f, 0.06f);
            CombatFx.Burst(feet + Vector3.up * 1f, new Color(1f, 0.85f, 0.4f), 60, 3f, 0.1f, 1.4f, -0.3f);
            CombatFx.Text($"LEVEL UP!\n<size=70%>Level {level}</size>", Head.position + HeadForwardFlat * 1.4f,
                new Color(1f, 0.85f, 0.45f), 110, 2.2f, 0.3f);
            CombatFx.Sound("levelup", Head.position);
            Left.Haptic(0.6f, 0.3f);
            Right.Haptic(0.6f, 0.3f);
        }

        // ------------------------------------------------------------------ skills
        public bool IsUnlocked(SkillDef s) => Progress.Level >= s.unlockLevel;

        /// <summary>The last skill cast (skill levels scale its hits for a few seconds).</summary>
        public SkillDef LastSkill { get; private set; }
        public float LastSkillTime { get; private set; } = -100f;

        public float CooldownRemaining(SkillDef s) =>
            cooldownUntil.TryGetValue(s.id, out var until) ? Mathf.Max(0, until - Time.time) : 0f;

        /// <summary>Checks level, cooldown and MP; spends MP and starts the cooldown if allowed.</summary>
        public bool TryUseSkill(SkillDef s)
        {
            if (!IsUnlocked(s) || CooldownRemaining(s) > 0) return false;
            if (!Progress.TrySpendMp(s.mpCost))
            {
                if (Time.time - lastMpWarning > 1.5f)
                {
                    lastMpWarning = Time.time;
                    CombatFx.Text("Not enough MP", Head.position + HeadForwardFlat * 1.2f + Vector3.down * 0.3f,
                        new Color(0.5f, 0.7f, 1f), 50, 1f, 0.2f);
                }
                return false;
            }
            cooldownUntil[s.id] = Time.time + s.cooldown;
            LastSkill = s;
            LastSkillTime = Time.time;
            if (Progress.IsSitting) Progress.SetSitting(false);
            return true;
        }

        /// <summary>Equip a weapon prefab in a hand.</summary>
        public GameObject Equip(GameObject prefab, TrackedHand hand)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, hand.transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(weaponRotationOffset);
            // weapon colliders must never block our own rays/projectiles
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            return go;
        }

        public Projectile Launch(GameObject prefab, Vector3 pos, Vector3 velocity, float damage)
        {
            var go = prefab != null ? Instantiate(prefab, pos, Quaternion.LookRotation(velocity)) : new GameObject("Projectile");
            go.transform.position = pos;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            var p = go.AddComponent<Projectile>();
            p.velocity = velocity;
            p.damage = damage;
            p.ignoreRoot = Origin != null ? Origin : transform;
            return p;
        }
    }
}

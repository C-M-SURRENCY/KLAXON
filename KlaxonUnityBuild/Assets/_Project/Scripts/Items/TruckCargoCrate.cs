using System.Collections.Generic;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Open-top Soviet wooden-and-steel Supply Crate mounted on the Ural/ZiL truck side flank near the tailgate.
    /// - Any non-armed WorldItemPickup tossed/dropped inside settles cleanly (gentle damping, zero trampoline rebound!).
    /// - Ignores active lit/armed throwables (Signal Flare / Wind-Up Timer keep burning for friend-slop comedy!).
    /// - Plays a crisp wood/metal THUD SFX routed through KlaxonMixer.SFX.
    /// - Updates a diegetic "STOWED: X/6" readout and lets players pull items back out with [E].
    /// - Persists stowed item kinds on Deploy from StagingLobby -> Phase1_GreyboxTest.
    /// </summary>
    public sealed class TruckCargoCrate : MonoBehaviour, IInteractable
    {
        [Header("Crate Setup")]
        [SerializeField] private int softCapacity = 6;
        [SerializeField] private Transform stowOrigin;
        [SerializeField] private TextMesh manifestText;

        private readonly List<WorldItemPickup> _stowedItems = new List<WorldItemPickup>(8);
        private AudioSource _thudSource;
        private AudioClip _thudClip;

        public int StowedCount => _stowedItems.Count;
        public int SoftCapacity => softCapacity;
        public float HoldDurationSec => 0f;

        public bool ContainsItem(WorldItemPickup pickup)
        {
            PruneMissing();
            return pickup != null && _stowedItems.Contains(pickup);
        }

        public string PromptKey
        {
            get
            {
                PruneMissing();
                if (_stowedItems.Count > 0)
                {
                    WorldItemPickup top = _stowedItems[_stowedItems.Count - 1];
                    string name = top != null ? top.DisplayName : "Item";
                    return $"[E] Take {name} ({_stowedItems.Count}/{softCapacity})";
                }
                return $"GEAR CRATE (0/{softCapacity} — Toss [X] to Stow)";
            }
        }

        public bool CanInteract(PlayerContext ctx)
        {
            PruneMissing();
            if (_stowedItems.Count > 0) return true;
            return ctx != null && ctx.EquippedItem != null;
        }

        public void OnInteractStart(PlayerContext ctx)
        {
            PruneMissing();
            if (_stowedItems.Count == 0 || ctx == null || ctx.PlayerObject == null) return;
            PlayerInventory inv = ctx.PlayerObject.GetComponent<PlayerInventory>();
            if (inv == null) return;

            WorldItemPickup top = _stowedItems[_stowedItems.Count - 1];
            if (top != null && inv.TryPickup(top))
            {
                _stowedItems.Remove(top);
                RefreshManifest();
            }
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void Configure(Transform origin, TextMesh readout, int capacity = 6)
        {
            stowOrigin = origin;
            manifestText = readout;
            softCapacity = Mathf.Clamp(capacity, 4, 8);
            RefreshManifest();
        }

        private void Awake()
        {
            EnsureAudio();
            WorldItemPickup.OnAnyPickedUp += HandleItemPickedUp;
            RefreshManifest();
        }

        private void OnDestroy()
        {
            WorldItemPickup.OnAnyPickedUp -= HandleItemPickedUp;
            if (_thudClip != null) Destroy(_thudClip);
        }

        public List<WorldItemKind> GetStowedKinds()
        {
            PruneMissing();
            var list = new List<WorldItemKind>(_stowedItems.Count);
            for (int i = 0; i < _stowedItems.Count; i++)
            {
                if (_stowedItems[i] != null && !_stowedItems[i].IsShattered && !_stowedItems[i].IsArmedThrow)
                {
                    list.Add(_stowedItems[i].Kind);
                }
            }

            return list;
        }

        public void PopulateFromCarryOver(List<int> stowedKinds)
        {
            if (stowedKinds == null || stowedKinds.Count == 0) return;
            for (int i = 0; i < stowedKinds.Count && _stowedItems.Count < softCapacity; i++)
            {
                WorldItemKind kind = (WorldItemKind)stowedKinds[i];
                if (kind == WorldItemKind.None) continue;
                Vector3 slotPos = ComputeSlotWorldPosition(_stowedItems.Count);
                WorldItemPickup p = WorldItemFactory.Spawn(kind, slotPos, stowOrigin != null ? stowOrigin : transform, startDynamic: false);
                _stowedItems.Add(p);
            }

            RefreshManifest();
        }

        public void ResetCrate()
        {
            _stowedItems.Clear();
            RefreshManifest();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;
            WorldItemPickup pickup = other.GetComponentInParent<WorldItemPickup>();
            if (pickup == null || pickup.IsShattered) return;

            // Leave active lit flares / armed timers burning for friend-slop comedy!
            if (pickup.IsArmedThrow) return;
            if (_stowedItems.Contains(pickup) || _stowedItems.Count >= softCapacity) return;

            // Gently damp rebound so thrown items settle cleanly inside instead of trampolining out!
            Rigidbody rb = pickup.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }

                rb.isKinematic = true;
            }

            int idx = _stowedItems.Count;
            _stowedItems.Add(pickup);
            pickup.transform.SetParent(stowOrigin != null ? stowOrigin : transform, true);
            pickup.transform.position = ComputeSlotWorldPosition(idx);
            pickup.transform.rotation = Quaternion.Euler(0f, (idx * 37f) % 360f, 0f);

            if (_thudSource != null && _thudClip != null)
            {
                _thudSource.pitch = Random.Range(0.90f, 1.08f);
                _thudSource.PlayOneShot(_thudClip, 0.85f);
            }

            RefreshManifest();
        }

        private void HandleItemPickedUp(WorldItemPickup pickup)
        {
            if (pickup != null && _stowedItems.Remove(pickup))
            {
                pickup.transform.SetParent(null, true);
                RefreshManifest();
            }
        }

        private void Update()
        {
            // Keep manifest accurate if items get pulled via PlayerInventory.TryPickup() directly.
            int before = _stowedItems.Count;
            PruneMissing();
            if (_stowedItems.Count != before) RefreshManifest();
        }

        private void PruneMissing()
        {
            for (int i = _stowedItems.Count - 1; i >= 0; i--)
            {
                WorldItemPickup p = _stowedItems[i];
                if (p == null || !p.gameObject.activeInHierarchy || p.IsShattered || p.IsArmedThrow)
                {
                    _stowedItems.RemoveAt(i);
                }
            }
        }

        private Vector3 ComputeSlotWorldPosition(int idx)
        {
            Transform origin = stowOrigin != null ? stowOrigin : transform;
            int col = idx % 3;
            int row = (idx / 3) % 2;
            Vector3 local = new Vector3((col - 1) * 0.24f, 0.14f, (row - 0.5f) * 0.24f);
            return origin.TransformPoint(local);
        }

        private void RefreshManifest()
        {
            if (manifestText != null)
            {
                manifestText.text = $"STOWED: {_stowedItems.Count}/{softCapacity}";
            }
        }

        private void EnsureAudio()
        {
            _thudSource = gameObject.AddComponent<AudioSource>();
            _thudSource.playOnAwake = false;
            _thudSource.spatialBlend = 1f;
            _thudSource.minDistance = 1.5f;
            _thudSource.maxDistance = 18f;
            KlaxonAudioGroups.Route(_thudSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.22f);
            float[] buf = new float[len];
            var rng = new System.Random(5502);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float wood = Mathf.Sin(t * Mathf.PI * 2f * 112f) * Mathf.Exp(-t * 22f) * 0.72f;
                float clack = Mathf.Sin(t * Mathf.PI * 2f * 340f) * Mathf.Exp(-t * 42f) * 0.34f;
                float knock = n * Mathf.Exp(-t * 58f) * 0.45f;
                buf[i] = Mathf.Clamp(wood + clack + knock, -1f, 1f);
            }

            _thudClip = AudioClip.Create("Greybox_CrateStowThud", len, 1, sr, false);
            _thudClip.SetData(buf, 0);
        }
    }
}

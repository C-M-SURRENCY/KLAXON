using Klaxon.Acoustics;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    public enum LootContainerKind
    {
        SteelLocker,
        SupplyCrate,
        FilingDrawer
    }

    /// <summary>
    /// Interactive physical loot container (hinged Steel Locker, flipping Supply Crate lid, sliding Filing Drawer).
    /// Opening plays procedural SFX (routed to KlaxonMixer SFX) and emits an AcousticBus noise event so looting
    /// carelessly inside branching side-rooms can draw the Geiger Hunter!
    /// Nested WorldItemPickups remain locked/disabled inside until opened.
    /// </summary>
    public sealed class LootContainer : MonoBehaviour, IInteractable
    {
        [Header("Container Setup")]
        [SerializeField] private LootContainerKind containerKind = LootContainerKind.SteelLocker;
        [SerializeField] private Transform animatedPart;
        [SerializeField] private WorldItemPickup[] containedItems;
        [SerializeField] private float noiseRadiusM = 13.5f;

        private bool _isOpen;
        private float _anim01;
        private Vector3 _closedLocalPos;
        private Quaternion _closedLocalRot;
        private AudioSource _sfxSource;
        private AudioClip _openClip;

        public LootContainerKind Kind => containerKind;
        public bool IsOpen => _isOpen;
        public float HoldDurationSec => 0f;

        public string PromptKey
        {
            get
            {
                if (_isOpen) return string.Empty;
                return containerKind switch
                {
                    LootContainerKind.SteelLocker => "[E] Open Locker",
                    LootContainerKind.SupplyCrate => "[E] Open Crate",
                    LootContainerKind.FilingDrawer => "[E] Pull Drawer",
                    _ => "[E] Open"
                };
            }
        }

        private void Awake()
        {
            if (animatedPart != null)
            {
                _closedLocalPos = animatedPart.localPosition;
                _closedLocalRot = animatedPart.localRotation;
            }

            EnsureAudio();
            SetContainedItemsAccessible(false);
        }

        private void OnDestroy()
        {
            if (_openClip != null) Destroy(_openClip);
        }

        public void Configure(LootContainerKind kind, Transform movingPart, WorldItemPickup[] items, float acousticRadiusM = 13.5f)
        {
            containerKind = kind;
            animatedPart = movingPart;
            containedItems = items;
            noiseRadiusM = acousticRadiusM;
            if (animatedPart != null)
            {
                _closedLocalPos = animatedPart.localPosition;
                _closedLocalRot = animatedPart.localRotation;
            }

            SetContainedItemsAccessible(false);
        }

        public bool CanInteract(PlayerContext ctx) => !_isOpen;

        public void OnInteractStart(PlayerContext ctx)
        {
            if (_isOpen) return;
            _isOpen = true;
            SetContainedItemsAccessible(true);

            if (_sfxSource != null && _openClip != null)
            {
                _sfxSource.pitch = containerKind == LootContainerKind.SupplyCrate ? 0.85f : Random.Range(0.95f, 1.12f);
                _sfxSource.PlayOneShot(_openClip, 0.78f);
            }

            // Emit AcousticBus noise so opening lockers/crates carelessly can attract the Geiger Hunter!
            AcousticBus.Emit(AcousticEventId.ACT_BLAST_DOOR_WHEEL, transform.position, noiseRadiusM, 0, 0);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void ResetContainer()
        {
            _isOpen = false;
            _anim01 = 0f;
            ApplyPartTransform(0f);
            if (containedItems != null)
            {
                for (int i = 0; i < containedItems.Length; i++)
                {
                    if (containedItems[i] != null) containedItems[i].ResetToInitial();
                }
            }

            SetContainedItemsAccessible(false);
        }

        public void ApplyNetworkOpen()
        {
            if (_isOpen) return;
            _isOpen = true;
            SetContainedItemsAccessible(true);
            if (_sfxSource != null && _openClip != null)
            {
                _sfxSource.pitch = containerKind == LootContainerKind.SupplyCrate ? 0.85f : Random.Range(0.95f, 1.12f);
                _sfxSource.PlayOneShot(_openClip, 0.78f);
            }
        }

        private void Update()
        {
            float target = _isOpen ? 1f : 0f;
            if (Mathf.Abs(_anim01 - target) > 0.002f)
            {
                _anim01 = Mathf.MoveTowards(_anim01, target, Time.deltaTime * 3.4f);
                ApplyPartTransform(Mathf.SmoothStep(0f, 1f, _anim01));
            }
        }

        private void ApplyPartTransform(float u)
        {
            if (animatedPart == null) return;
            switch (containerKind)
            {
                case LootContainerKind.SteelLocker:
                    animatedPart.localRotation = _closedLocalRot * Quaternion.Euler(0f, -108f * u, 0f);
                    break;
                case LootContainerKind.SupplyCrate:
                    animatedPart.localRotation = _closedLocalRot * Quaternion.Euler(-104f * u, 0f, 0f);
                    break;
                case LootContainerKind.FilingDrawer:
                    animatedPart.localPosition = _closedLocalPos + new Vector3(0f, 0f, 0.44f * u);
                    break;
            }
        }

        private void SetContainedItemsAccessible(bool accessible)
        {
            if (containedItems == null) return;
            for (int i = 0; i < containedItems.Length; i++)
            {
                WorldItemPickup item = containedItems[i];
                if (item == null) continue;
                item.gameObject.SetActive(accessible);
                Collider[] cols = item.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null) cols[c].enabled = accessible;
                }
            }
        }

        private void EnsureAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f;
            _sfxSource.minDistance = 1.5f;
            _sfxSource.maxDistance = 18f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.34f);
            float[] buf = new float[len];
            var rng = new System.Random(containerKind == LootContainerKind.SupplyCrate ? 2211 : 7731);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float latch = Mathf.Sin(t * Mathf.PI * 2f * 410f) * Mathf.Exp(-t * 34f) * 0.45f;
                float scrape = Mathf.Sin(t * Mathf.PI * 2f * (220f + t * 240f)) * Mathf.Exp(-t * 8f) * 0.28f;
                float thump = n * Mathf.Exp(-t * 28f) * 0.42f;
                buf[i] = Mathf.Clamp(latch + scrape + thump, -1f, 1f);
            }

            _openClip = AudioClip.Create("Greybox_ContainerOpen", len, 1, sr, false);
            _openClip.SetData(buf, 0);
        }
    }
}

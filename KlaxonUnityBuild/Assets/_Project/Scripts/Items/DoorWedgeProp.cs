using Klaxon.Acoustics;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Physical doorstop/junk prop component attached to bunker junk (cinderblocks, toolboxes,
    /// oil drums, wheel chocks, ammo crates, pallets, extinguisher shells), Heavy Rubber Door Wedges,
    /// and thrown empty Nagant M1895 revolvers.
    /// ManualDoorLeaf checks for DoorWedgeProp in its closing arc to physically catch &amp; hold open.
    /// Hunter/Watchman bangs decrement RemainingKickResistance and kick it flying at 0!
    /// </summary>
    public sealed class DoorWedgeProp : MonoBehaviour
    {
        [SerializeField] private bool isHeavyRubberWedge;
        [SerializeField] private int remainingKickResistance = 1;
        [SerializeField] private string propLabel = "Junk Prop";

        private Rigidbody _rb;
        private AudioSource _sfxSrc;
        private AudioClip _kickClatterClip;
        private float _lastWedgedTime = -10f;

        public bool IsHeavyRubberWedge => isHeavyRubberWedge;
        public int RemainingKickResistance => remainingKickResistance;
        public bool IsCurrentlyWedging => Time.time - _lastWedgedTime < 0.25f;
        public string PropLabel => propLabel;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            EnsureAudio();
        }

        private void OnDestroy()
        {
            if (_kickClatterClip != null) Destroy(_kickClatterClip);
        }

        public void Configure(string label, bool heavyRubber, int kickResist = 1)
        {
            propLabel = label;
            isHeavyRubberWedge = heavyRubber;
            remainingKickResistance = Mathf.Max(1, kickResist);
        }

        public void NotifyWedgingDoor()
        {
            _lastWedgedTime = Time.time;
        }

        /// <summary>
        /// Returns true if the monster successfully dislodged/kicked the prop away.
        /// Heavy Rubber Door Wedges absorb 1 kick before flying out on the 2nd!
        /// </summary>
        public bool TryMonsterKick(Vector3 kickDir)
        {
            remainingKickResistance--;
            if (remainingKickResistance > 0)
            {
                PlayClatter(0.72f, 0.85f);
                AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, transform.position, 14f, 0, 0);
                return false;
            }

            // Reset resistance for next player placement once dislodged, then launch violently across the room!
            remainingKickResistance = isHeavyRubberWedge ? 2 : 1;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.WakeUp();
                Vector3 d = kickDir.sqrMagnitude > 0.01f ? kickDir.normalized : Vector3.forward;
                _rb.AddForce(d * 11.5f + Vector3.up * 4.2f, ForceMode.Impulse);
                _rb.AddTorque(Random.insideUnitSphere * 14f, ForceMode.Impulse);
            }

            PlayClatter(1.0f, Random.Range(0.92f, 1.08f));
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_DROP, transform.position, 24f, 0, 0);
            TraumaCamera.AddTraumaAt(0.32f, transform.position, 20f);
            return true;
        }

        private void PlayClatter(float vol, float pitch)
        {
            if (_sfxSrc == null || _kickClatterClip == null) return;
            _sfxSrc.pitch = pitch;
            _sfxSrc.PlayOneShot(_kickClatterClip, vol);
        }

        private void EnsureAudio()
        {
            if (_sfxSrc != null) return;
            GameObject ao = new GameObject("WedgeAudio");
            ao.transform.SetParent(transform, false);
            _sfxSrc = ao.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false;
            _sfxSrc.spatialBlend = 1f;
            _sfxSrc.minDistance = 2f;
            _sfxSrc.maxDistance = 26f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.36f);
            float[] buf = new float[len];
            var rng = new System.Random(GetEntityId().GetHashCode() ^ 0x337);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float clang = Mathf.Sin(t * Mathf.PI * 2f * 285f) * Mathf.Exp(-t * 14f) * 0.6f;
                float thud = Mathf.Sin(t * Mathf.PI * 2f * 88f) * Mathf.Exp(-t * 22f) * 0.7f;
                buf[i] = Mathf.Clamp(clang + thud + n * Mathf.Exp(-t * 34f) * 0.55f, -1f, 1f);
            }

            _kickClatterClip = AudioClip.Create("Greybox_WedgeKickClatter", len, 1, sr, false);
            _kickClatterClip.SetData(buf, 0);
        }
    }
}

using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Heavy Soviet industrial spring-loaded double swing doors (bunker crash doors).
    /// - Two wide hinged steel leaves with generous bomb-dolly clearance (total >= 1.90m => ~0.40m/side).
    /// - Two-way damped spring physics: players, heavy bomb dolly, or Geiger Hunter smoothly push
    ///   both leaves open in EITHER direction (+102° / -102°), bounce/oscillate naturally, and spring shut once clear.
    /// - Zero snap-clipping or wedging against the bomb cart!
    /// - Includes procedural pneumatic WHOOSH/THUD audio hook.
    /// </summary>
    public sealed class SpringDoubleDoor : MonoBehaviour
    {
        [Header("Hinges & Colliders")]
        [SerializeField] private Transform leftHinge;
        [SerializeField] private Transform rightHinge;
        [SerializeField] private Collider[] leafSolidColliders;

        [Header("Damped Spring Physics")]
        [SerializeField] private float springK = 26.0f;
        [SerializeField] private float damperC = 5.4f;
        [SerializeField] private float maxAngleDeg = 104.0f;
        [SerializeField] private float pushDetectHalfWidthM = 1.15f;
        [SerializeField] private float pushDetectDepthM = 1.18f;
        [SerializeField] private float pushTargetAngleDeg = 94.0f;

        private float _angleDeg; // shared mirrored swing angle (+ pushes toward +Z, - pushes toward -Z)
        private float _angularVelDeg;
        private bool _wasClosed = true;
        private float _whooshCooldown;
        private AudioSource _doorAudio;
        private AudioClip _whooshThudClip;

        public float AngleDeg => _angleDeg;
        public bool IsClosed => Mathf.Abs(_angleDeg) < 8.0f;

        private void Awake()
        {
            EnsureAudio();
        }

        private void OnDestroy()
        {
            if (_whooshThudClip != null) Destroy(_whooshThudClip);
        }

        public void Configure(Transform left, Transform right, Collider[] leafCols)
        {
            leftHinge = left;
            rightHinge = right;
            leafSolidColliders = leafCols;
        }

        public void ForcePushOpen(float signDir, float impulseDegPerSec = 260f)
        {
            _angularVelDeg += Mathf.Sign(signDir == 0f ? 1f : signDir) * impulseDegPerSec;
            PlayWhoosh(0.95f);
        }

        public void ResetClosed()
        {
            _angleDeg = 0f;
            _angularVelDeg = 0f;
            _wasClosed = true;
            ApplyAngles();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_whooshCooldown > 0f) _whooshCooldown -= dt;

            // Detect player, bomb dolly, or Geiger Hunter pushing from either side in local door space.
            float targetPushAngle = 0f;
            bool anyonePushing = DetectPusherLocal(out float pushSign);
            if (anyonePushing)
            {
                targetPushAngle = pushSign * pushTargetAngleDeg;
                if (_wasClosed && _whooshCooldown <= 0f)
                {
                    _whooshCooldown = 0.65f;
                    PlayWhoosh(1.02f);
                }
            }

            // Damped harmonic spring equation: accel = k * (target - angle) - c * vel
            float forceK = anyonePushing ? springK * 1.45f : springK;
            float accel = (targetPushAngle - _angleDeg) * forceK - (_angularVelDeg * damperC);
            _angularVelDeg += accel * dt;
            _angleDeg = Mathf.Clamp(_angleDeg + _angularVelDeg * dt, -maxAngleDeg, maxAngleDeg);

            bool closedNow = Mathf.Abs(_angleDeg) < 6.0f;
            if (closedNow && !_wasClosed && _whooshCooldown <= 0f)
            {
                _whooshCooldown = 0.45f;
                PlayWhoosh(0.72f);
            }

            _wasClosed = closedNow;
            ApplyAngles();

            // Disable leaf solid blockers while pushed open (>16°) so the 380kg dolly NEVER wedges/snags!
            if (leafSolidColliders != null)
            {
                bool block = Mathf.Abs(_angleDeg) < 16f && !anyonePushing;
                for (int i = 0; i < leafSolidColliders.Length; i++)
                {
                    if (leafSolidColliders[i] != null)
                    {
                        leafSolidColliders[i].enabled = block;
                    }
                }
            }
        }

        private bool DetectPusherLocal(out float pushSign)
        {
            pushSign = 0f;
            Vector3 worldCenter = transform.position + Vector3.up * 1.1f;
            Collider[] hits = Physics.OverlapBox(
                worldCenter,
                new Vector3(pushDetectHalfWidthM, 1.0f, pushDetectDepthM),
                transform.rotation,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider h = hits[i];
                if (h == null || h.transform.IsChildOf(transform)) continue;

                string n = h.name;
                bool isValidPusher = h.CompareTag("Player")
                    || h.transform.root.name == "BombDolly"
                    || n.Contains("Chassis")
                    || h.transform.root.name.Contains("GeigerHunter");

                if (!isValidPusher) continue;

                Vector3 localPos = transform.InverseTransformPoint(h.transform.position);
                // If pusher is on -Z side, push toward +Z (+1); if on +Z side, push toward -Z (-1).
                pushSign = localPos.z <= 0f ? 1f : -1f;
                return true;
            }

            return false;
        }

        private void ApplyAngles()
        {
            // Mirrored swing so both leaves open cleanly forward/back without clipping each other.
            if (leftHinge != null)
            {
                leftHinge.localRotation = Quaternion.Euler(0f, -_angleDeg, 0f);
            }

            if (rightHinge != null)
            {
                rightHinge.localRotation = Quaternion.Euler(0f, _angleDeg, 0f);
            }
        }

        private void PlayWhoosh(float pitch)
        {
            if (_doorAudio != null && _whooshThudClip != null)
            {
                _doorAudio.pitch = pitch;
                _doorAudio.PlayOneShot(_whooshThudClip, 0.72f);
            }
        }

        private void EnsureAudio()
        {
            _doorAudio = gameObject.AddComponent<AudioSource>();
            _doorAudio.playOnAwake = false;
            _doorAudio.loop = false;
            _doorAudio.spatialBlend = 1.0f;
            _doorAudio.minDistance = 2.0f;
            _doorAudio.maxDistance = 22.0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_doorAudio, Klaxon.Core.KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.42f);
            float[] buf = new float[len];
            var rng = new System.Random(6204);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.16f);
                float whoosh = lp * Mathf.Sin(Mathf.Clamp01(t / 0.42f) * Mathf.PI) * 0.65f;
                float thud = Mathf.Sin(t * Mathf.PI * 2f * 68f) * Mathf.Exp(-t * 22f) * 0.45f;
                buf[i] = Mathf.Clamp(whoosh + thud, -1f, 1f);
            }

            _whooshThudClip = AudioClip.Create("Greybox_SpringDoorWhoosh", len, 1, sr, false);
            _whooshThudClip.SetData(buf, 0);
        }
    }
}

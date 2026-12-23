using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Voice
{
    /// <summary>
    /// Throttled (0.11s) 3-ray acoustic occlusion probe between listener Camera.main and remote VoiceEmitter.
    /// Differentiates closed steel doors / bulkheads (900 Hz / 850 Hz) from concrete walls (1150 Hz).
    /// Completely skips raycasts when the speaker is silent or farther than 32m away.
    /// Zero GC allocations per frame (uses Physics.Linecast!).
    /// </summary>
    public sealed class VoiceOcclusionFilter : MonoBehaviour
    {
        [SerializeField] private RemoteVoicePlayer voicePlayer;

        private float _probeTimer;
        private float _targetCutoffHz = VoiceConstants.OpenCutoffHz;
        private float _targetVolMult = 1.0f;
        private float _currentCutoffHz = VoiceConstants.OpenCutoffHz;
        private float _currentVolMult = 1.0f;
        private float _externalCutoffCapHz = VoiceConstants.OpenCutoffHz;
        private int _lastBlockedRays;
        private int _occlusionMask;
        private bool _maskReady;

        public float CurrentOcclusion01 => _lastBlockedRays / 3.0f;
        public float CurrentCutoffHz => _currentCutoffHz;
        public float CurrentVolumeMult => _currentVolMult;
        public int LastBlockedRayCount => _lastBlockedRays;

        private void Awake()
        {
            if (voicePlayer == null) voicePlayer = GetComponent<RemoteVoicePlayer>();
            EnsureMask();
        }

        public void SetVoicePlayer(RemoteVoicePlayer vp)
        {
            voicePlayer = vp;
        }

        /// <summary>
        /// Allows IVoiceSystem hooks (e.g. airlock seal static cutoff or manual wall count)
        /// to clamp occlusion cleanly on top of live ray probes.
        /// </summary>
        public void SetExternalCutoffCap(float maxCutoffHz)
        {
            _externalCutoffCapHz = Mathf.Clamp(maxCutoffHz, 220f, VoiceConstants.OpenCutoffHz);
        }

        public void SetManualOccludedWalls(int wallCount)
        {
            if (wallCount <= 0)
            {
                _lastBlockedRays = 0;
                _targetCutoffHz = VoiceConstants.OpenCutoffHz;
                _targetVolMult = 1.0f;
                return;
            }

            float occ = Mathf.Clamp01(wallCount / 3.0f);
            _lastBlockedRays = Mathf.Clamp(wallCount, 0, 3);
            _targetCutoffHz = Mathf.Lerp(VoiceConstants.OpenCutoffHz, VoiceConstants.WallCutoffHz, occ);
            _targetVolMult = Mathf.Lerp(1.0f, VoiceConstants.WallVolMult, occ);
        }

        private void EnsureMask()
        {
            if (_maskReady) return;
            _maskReady = true;
            // Exclude player self-layers so helmets/arms never muffle voices
            int ignoreMask = (1 << KlaxonLayers.Player)
                           | (1 << KlaxonLayers.LocalPlayerBody)
                           | (1 << KlaxonLayers.PlayerFirstPersonArms)
                           | (1 << LayerMask.NameToLayer("Ignore Raycast"));
            _occlusionMask = ~ignoreMask;
        }

        private void Update()
        {
            if (voicePlayer == null) return;
            EnsureMask();

            if (voicePlayer.IsSpeaking)
            {
                _probeTimer -= Time.deltaTime;
                if (_probeTimer <= 0f)
                {
                    _probeTimer = VoiceConstants.OcclusionProbeIntervalSec;
                    RunOcclusionProbe();
                }
            }
            else
            {
                _probeTimer = 0f;
                _lastBlockedRays = 0;
                _targetCutoffHz = VoiceConstants.OpenCutoffHz;
                _targetVolMult = 1.0f;
            }

            float finalTargetCutoff = Mathf.Min(_targetCutoffHz, _externalCutoffCapHz);
            float blend = 1f - Mathf.Exp(-VoiceConstants.OcclusionSmoothSpeed * Time.deltaTime);
            _currentCutoffHz = Mathf.Lerp(_currentCutoffHz, finalTargetCutoff, blend);
            _currentVolMult = Mathf.Lerp(_currentVolMult, _targetVolMult, blend);

            if (voicePlayer.LowPass != null)
            {
                voicePlayer.LowPass.cutoffFrequency = _currentCutoffHz;
            }

            voicePlayer.SetVolumeMultiplier(_currentVolMult);
        }

        private void RunOcclusionProbe()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                _lastBlockedRays = 0;
                _targetCutoffHz = VoiceConstants.OpenCutoffHz;
                _targetVolMult = 1.0f;
                return;
            }

            Vector3 listenerPos = cam.transform.position;
            Vector3 speakerPos = transform.position;
            float sqrDist = (speakerPos - listenerPos).sqrMagnitude;
            if (sqrDist > VoiceConstants.OcclusionMaxDistM * VoiceConstants.OcclusionMaxDistM)
            {
                _lastBlockedRays = 3;
                _targetCutoffHz = VoiceConstants.WallCutoffHz;
                _targetVolMult = 0.0f;
                return;
            }

            Vector3 right = cam.transform.right * VoiceConstants.OcclusionEarOffsetM;
            int blocked = 0;
            bool hitDoor = false;
            float minDoorCutoff = VoiceConstants.DoorCutoffHz;
            float minDoorVol = VoiceConstants.DoorVolMult;

            CheckRay(listenerPos, speakerPos, ref blocked, ref hitDoor, ref minDoorCutoff, ref minDoorVol);
            CheckRay(listenerPos - right, speakerPos, ref blocked, ref hitDoor, ref minDoorCutoff, ref minDoorVol);
            CheckRay(listenerPos + right, speakerPos, ref blocked, ref hitDoor, ref minDoorCutoff, ref minDoorVol);

            _lastBlockedRays = blocked;
            float occ = blocked / 3.0f;
            if (blocked == 0)
            {
                _targetCutoffHz = VoiceConstants.OpenCutoffHz;
                _targetVolMult = 1.0f;
            }
            else if (hitDoor)
            {
                _targetCutoffHz = Mathf.Lerp(VoiceConstants.OpenCutoffHz, minDoorCutoff, occ);
                _targetVolMult = Mathf.Lerp(1.0f, minDoorVol, occ);
            }
            else
            {
                _targetCutoffHz = Mathf.Lerp(VoiceConstants.OpenCutoffHz, VoiceConstants.WallCutoffHz, occ);
                _targetVolMult = Mathf.Lerp(1.0f, VoiceConstants.WallVolMult, occ);
            }
        }

        private void CheckRay(
            Vector3 from,
            Vector3 to,
            ref int blocked,
            ref bool hitDoor,
            ref float minDoorCutoff,
            ref float minDoorVol)
        {
            if (!Physics.Linecast(from, to, out RaycastHit hit, _occlusionMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Ignore glass portholes or character/self colliders if on Default layer
            Collider col = hit.collider;
            if (col == null) return;
            string n = col.name;
            if (n.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Porthole", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Player", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            // Skip speaker's own root colliders
            if (col.transform.root == transform.root) return;

            IVoiceOccluder occluder = col.GetComponentInParent<IVoiceOccluder>();
            if (occluder != null)
            {
                if (!occluder.IsOccluding) return;
                blocked++;
                hitDoor = true;
                if (occluder.OcclusionCutoffHz < minDoorCutoff) minDoorCutoff = occluder.OcclusionCutoffHz;
                if (occluder.OcclusionVolumeMult < minDoorVol) minDoorVol = occluder.OcclusionVolumeMult;
                return;
            }

            // Solid bunker wall / ceiling / pillar
            blocked++;
        }
    }
}

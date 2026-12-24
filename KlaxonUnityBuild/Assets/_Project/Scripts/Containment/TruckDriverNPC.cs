using System;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Deadpan Soviet Ural/ZiL truck driver seated facing forward inside the cab.
    /// - NEVER turns head/body around toward the cargo bed — watches crew strictly via the rearview backup mirror!
    /// - Every 10–18s in lobby idle, lifts right arm casually to tap/adjust the rearview mirror.
    /// - Plays placeholder low bass grunt SFX routed through KlaxonMixer.SFX on interaction/confirm.
    /// </summary>
    public sealed class TruckDriverNPC : MonoBehaviour
    {
        private static readonly string[] OpenBarks =
        {
            "Pick a hole.",
            "Don't scrape the truck.",
            "Engine's cold. Hurry.",
            "State pays fuel. Not nerves."
        };

        private static readonly string[] ConfirmBarks =
        {
            "Don't drop it.",
            "Sit down.",
            "Hatch coming down."
        };

        [SerializeField] private Transform torsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform mirrorArmPivot;
        [SerializeField] private Transform wheelArmPivot;

        private Quaternion _headBaseRot;
        private Quaternion _mirrorArmBaseRot;
        private Vector3 _torsoBaseLocalPos;

        private float _nextMirrorAdjustTimer;
        private float _mirrorAdjustAnimTimer = -1f;
        private float _nodAnimTimer;
        private int _barkCursor;
        private System.Random _rng = new System.Random(1981);

        private AudioSource _voiceSrc;
        private AudioClip _gruntClip;

        public bool IsAdjustingMirror => _mirrorAdjustAnimTimer >= 0f;
        public float HeadYawLocalDeg => headPivot != null ? Mathf.DeltaAngle(0f, headPivot.localEulerAngles.y) : 0f;
        public string LastBark { get; private set; } = string.Empty;

        public event Action<string> OnBark;

        public void ConfigureRig(Transform torso, Transform head, Transform mirrorArm, Transform wheelArm)
        {
            torsoPivot = torso;
            headPivot = head;
            mirrorArmPivot = mirrorArm;
            wheelArmPivot = wheelArm;
            CacheBasePose();
        }

        private void Awake()
        {
            CacheBasePose();
            ScheduleNextMirrorAdjust();
            EnsureAudio();
        }

        private void OnDestroy()
        {
            if (_gruntClip != null) Destroy(_gruntClip);
        }

        public void TriggerMirrorAdjustNow()
        {
            _mirrorAdjustAnimTimer = 0f;
            ScheduleNextMirrorAdjust();
        }

        public string OnInteractOpen()
        {
            string bark = OpenBarks[_barkCursor % OpenBarks.Length];
            _barkCursor++;
            LastBark = bark;
            _nodAnimTimer = 0.45f;
            PlayGrunt(0.92f);
            OnBark?.Invoke(bark);
            return bark;
        }

        public string OnConfirmDispatch(BunkerDestination dest)
        {
            string bark = dest == BunkerDestination.ReactorAnnex
                ? "Reactor Annex? Don't drop the cargo."
                : ConfirmBarks[_barkCursor % ConfirmBarks.Length];
            _barkCursor++;
            LastBark = bark;
            _nodAnimTimer = 0.55f;
            PlayGrunt(0.78f);
            OnBark?.Invoke(bark);
            return bark;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            // Slow bored breathing bob on torso
            if (torsoPivot != null)
            {
                float breath = Mathf.Sin(Time.time * 1.45f) * 0.014f;
                torsoPivot.localPosition = _torsoBaseLocalPos + new Vector3(0f, breath, 0f);
            }

            // NEVER turns around! Subtle upward mirror-glance tilt ONLY (+/- 4 deg yaw, never rear-facing!)
            if (headPivot != null)
            {
                float glance = _nodAnimTimer > 0f ? Mathf.Sin((_nodAnimTimer / 0.45f) * Mathf.PI) * -9f : 0f;
                float idlePitch = _mirrorAdjustAnimTimer >= 0f ? -7f : -2f;
                headPivot.localRotation = _headBaseRot * Quaternion.Euler(idlePitch + glance, 0f, Mathf.Sin(Time.time * 0.6f) * 1.5f);
            }

            if (_nodAnimTimer > 0f) _nodAnimTimer = Mathf.Max(0f, _nodAnimTimer - dt);

            // Idle backup-mirror adjust loop every 10–18s!
            if (_mirrorAdjustAnimTimer < 0f)
            {
                _nextMirrorAdjustTimer -= dt;
                if (_nextMirrorAdjustTimer <= 0f)
                {
                    _mirrorAdjustAnimTimer = 0f;
                    ScheduleNextMirrorAdjust();
                }
            }
            else
            {
                _mirrorAdjustAnimTimer += dt;
                float dur = 1.65f;
                float u = Mathf.Clamp01(_mirrorAdjustAnimTimer / dur);
                float lift;
                if (u < 0.28f) lift = Mathf.SmoothStep(0f, 1f, u / 0.28f);
                else if (u < 0.72f) lift = 1f + Mathf.Sin((u - 0.28f) * 28f) * 0.05f;
                else lift = Mathf.SmoothStep(1f, 0f, (u - 0.72f) / 0.28f);

                if (mirrorArmPivot != null)
                {
                    // Reach forward/upward/inward toward the center rearview backup mirror!
                    mirrorArmPivot.localRotation = _mirrorArmBaseRot * Quaternion.Euler(-lift * 64f, -lift * 22f, lift * 14f);
                }

                if (u >= 1f)
                {
                    _mirrorAdjustAnimTimer = -1f;
                    if (mirrorArmPivot != null) mirrorArmPivot.localRotation = _mirrorArmBaseRot;
                }
            }
        }

        private void ScheduleNextMirrorAdjust()
        {
            _nextMirrorAdjustTimer = 10f + (float)_rng.NextDouble() * 8f; // 10..18s
        }

        private void CacheBasePose()
        {
            if (torsoPivot != null) _torsoBaseLocalPos = torsoPivot.localPosition;
            if (headPivot != null) _headBaseRot = headPivot.localRotation;
            if (mirrorArmPivot != null) _mirrorArmBaseRot = mirrorArmPivot.localRotation;
        }

        private void PlayGrunt(float pitch)
        {
            if (_voiceSrc == null || _gruntClip == null) return;
            _voiceSrc.pitch = pitch + (float)(_rng.NextDouble() * 0.12 - 0.06);
            _voiceSrc.PlayOneShot(_gruntClip, 0.78f);
        }

        private void EnsureAudio()
        {
            _voiceSrc = gameObject.AddComponent<AudioSource>();
            _voiceSrc.playOnAwake = false;
            _voiceSrc.spatialBlend = 0.75f;
            _voiceSrc.minDistance = 2.0f;
            _voiceSrc.maxDistance = 14.0f;
            KlaxonAudioGroups.Route(_voiceSrc, KlaxonAudioChannel.SFX);

            // Deadpan low gruff Russian driver grunt placeholder
            const int sr = 22050;
            int len = (int)(sr * 0.34f);
            float[] buf = new float[len];
            var rng = new System.Random(1972);
            float ph = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float f = Mathf.Lerp(96f, 74f, t / 0.34f);
                ph += f * Mathf.PI * 2f / sr;
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 6.5f);
                float rasp = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.16f;
                buf[i] = Mathf.Clamp((Mathf.Sin(ph) * 0.65f + Mathf.Sin(ph * 2f) * 0.25f + rasp) * env, -1f, 1f);
            }

            _gruntClip = AudioClip.Create("Greybox_DriverGrunt", len, 1, sr, false);
            _gruntClip.SetData(buf, 0);
        }
    }
}

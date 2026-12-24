using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    public enum TruckIntroPhase
    {
        Idle,
        Reversing,
        LoweringRamp,
        Complete
    }

    /// <summary>
    /// Stylized low-poly Cold-War Soviet flatbed cargo truck (Ural/ZiL silhouette)
    /// reverse-arrival intro sequence + seamless drop tailgate unloading ramp.
    /// Reverses smoothly up to the closed Entry Blast Door with engine rumble,
    /// reverse-alarm beeps, slight suspension bounce, and air-brake hiss stop,
    /// then lowers the hinged tailgate into a wheel-friendly shallow ramp with zero lip snag.
    /// Anchors bomb dolly &amp; player(s) safely during motion so nothing clips or falls out.
    /// </summary>
    public sealed class SovietTruckIntro : MonoBehaviour
    {
        [Header("Timeline & Poses")]
        [SerializeField] private Vector3 startPosition = new Vector3(0f, 0f, -24.0f);
        [SerializeField] private Vector3 stopPosition = new Vector3(0f, 0f, -15.4f); // ramp tip at -10.82 => 6.0m pad clearance before blast door!
        [SerializeField] private float reverseDurationSec = 5.8f;
        [SerializeField] private float rampLowerDurationSec = 1.35f;
        [SerializeField] private bool playOnStart = true;

        [Header("Rig References")]
        [SerializeField] private Transform bodyBounceRoot;
        [SerializeField] private Transform tailgatePivot;
        [SerializeField] private Transform[] wheelTransforms = new Transform[6];
        [SerializeField] private Transform dollyBedAnchor;
        [SerializeField] private Transform playerBedAnchor;
        [SerializeField] private Transform[] seatAnchors = new Transform[4];
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private Transform playerRig;
        [SerializeField] private AudioSource engineSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Ramp Angles")]
        [SerializeField] private float tailgateRaisedAngleDeg = -90f; // vertical closed
        [SerializeField] private float tailgateLoweredAngleDeg = 14.4f; // shallow wheel-friendly slope

        private TruckIntroPhase _phase = TruckIntroPhase.Idle;
        private float _phaseTimer;
        private float _beepTimer;
        private float _wheelSpinDeg;
        private float _brakeDipAmt;
        private Vector3 _bodyBaseLocalPos;
        private Vector3 _prevTruckPos;
        private AudioClip _engineClip;
        private AudioClip _beepClip;
        private AudioClip _brakeHissClip;
        private AudioClip _tailgateClankClip;

        public event Action<TruckIntroPhase> OnPhaseChanged;
        public event Action OnIntroComplete;
        public event Action<bool> OnPlayerAnchorStateChanged;
        public event Action<bool, float> OnSeatedStateChanged; // (seated, baseYawDeg)

        public TruckIntroPhase Phase => _phase;
        public bool IsPlayingIntro => _phase == TruckIntroPhase.Reversing || _phase == TruckIntroPhase.LoweringRamp;
        public Transform DollyBedAnchor => dollyBedAnchor;
        public Transform PlayerBedAnchor => playerBedAnchor;
        public Transform[] SeatAnchors => seatAnchors;
        public Vector3 StopPosition => stopPosition;

        public float NormalizedProgress
        {
            get
            {
                float total = Mathf.Max(0.1f, reverseDurationSec + rampLowerDurationSec);
                if (_phase == TruckIntroPhase.Complete) return 1f;
                if (_phase == TruckIntroPhase.Reversing) return Mathf.Clamp01(_phaseTimer / total);
                if (_phase == TruckIntroPhase.LoweringRamp) return Mathf.Clamp01((reverseDurationSec + _phaseTimer) / total);
                return 0f;
            }
        }

        private void Awake()
        {
            if (bodyBounceRoot != null)
            {
                _bodyBaseLocalPos = bodyBounceRoot.localPosition;
            }

            EnsureAudio();
        }

        private void Start()
        {
            if (bombDolly == null)
            {
                bombDolly = FindAnyObjectByType<BombDollyController>();
            }

            if (playOnStart && playerRig == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerRig = p.transform;
            }

            if (playOnStart)
            {
                BeginIntro();
            }
            else
            {
                CompleteImmediately();
            }
        }

        private void OnDestroy()
        {
            if (_engineClip != null) Destroy(_engineClip);
            if (_beepClip != null) Destroy(_beepClip);
            if (_brakeHissClip != null) Destroy(_brakeHissClip);
            if (_tailgateClankClip != null) Destroy(_tailgateClankClip);
        }

        public void ConfigureRig(
            Transform bounceRoot,
            Transform tailgate,
            Transform[] wheels,
            Transform dollyAnchor,
            Transform playerAnchor,
            BombDollyController dolly,
            Transform player,
            Transform[] seats = null,
            bool shouldPlayOnStart = true)
        {
            bodyBounceRoot = bounceRoot;
            tailgatePivot = tailgate;
            wheelTransforms = wheels;
            dollyBedAnchor = dollyAnchor;
            playerBedAnchor = playerAnchor;
            if (seats != null) seatAnchors = seats;
            playOnStart = shouldPlayOnStart;
            bombDolly = dolly;
            playerRig = player;
            if (bodyBounceRoot != null) _bodyBaseLocalPos = bodyBounceRoot.localPosition;
        }

        public void SetParkedInLobby(Vector3 lobbyPos, float yawDeg)
        {
            playOnStart = false;
            startPosition = lobbyPos;
            stopPosition = lobbyPos;
            transform.SetPositionAndRotation(lobbyPos, Quaternion.Euler(0f, yawDeg, 0f));
            SetTailgateAngle(tailgateLoweredAngleDeg);
            _phase = TruckIntroPhase.Complete;
        }

        public void SetDollyAndPlayer(BombDollyController dolly, Transform player)
        {
            bombDolly = dolly;
            playerRig = player;
        }

        public void BeginIntro()
        {
            _phaseTimer = 0f;
            _beepTimer = 0.15f;
            _brakeDipAmt = 0f;
            transform.position = startPosition;
            _prevTruckPos = startPosition;
            SetTailgateAngle(tailgateRaisedAngleDeg);

            if (bombDolly != null)
            {
                bombDolly.SetTransportLocked(true);
                SyncAnchoredDolly();
            }

            SyncSeatedPlayer();
            if (engineSource != null && _engineClip != null)
            {
                engineSource.clip = _engineClip;
                engineSource.volume = 0.42f;
                engineSource.pitch = 0.92f;
                if (!engineSource.isPlaying) engineSource.Play();
            }

            SetPhase(TruckIntroPhase.Reversing);
            Transform seat = GetAssignedSeat();
            float seatYaw = seat != null ? seat.eulerAngles.y : 0f;
            OnSeatedStateChanged?.Invoke(true, seatYaw);
            OnPlayerAnchorStateChanged?.Invoke(true);
        }

        public void SkipIntro()
        {
            if (!IsPlayingIntro)
            {
                return;
            }

            CompleteImmediately();
        }

        public void CompleteImmediately()
        {
            transform.position = stopPosition;
            _prevTruckPos = stopPosition;
            _brakeDipAmt = 0f;
            if (bodyBounceRoot != null) bodyBounceRoot.localPosition = _bodyBaseLocalPos;
            SetTailgateAngle(tailgateLoweredAngleDeg);

            if (engineSource != null)
            {
                engineSource.volume = 0.12f;
                engineSource.pitch = 0.68f;
            }

            if (bombDolly != null)
            {
                SyncAnchoredDolly();
                bombDolly.SetInitialPose(dollyBedAnchor != null ? dollyBedAnchor.position : bombDolly.transform.position,
                    dollyBedAnchor != null ? dollyBedAnchor.rotation : bombDolly.transform.rotation);
                bombDolly.SetTransportLocked(false);
            }

            if (playOnStart)
            {
                SyncAnchoredPlayer();
            }
            SetPhase(TruckIntroPhase.Complete);
            OnSeatedStateChanged?.Invoke(false, 0f);
            OnPlayerAnchorStateChanged?.Invoke(false);
            OnIntroComplete?.Invoke();
        }

        public void SilenceAudioForDetonation(bool silenced)
        {
            if (engineSource != null) engineSource.mute = silenced;
            if (sfxSource != null) sfxSource.mute = silenced;
        }

        public void ApplyNetworkPhase(TruckIntroPhase phase, float normalizedProgress)
        {
            if (phase == TruckIntroPhase.Complete && _phase != TruckIntroPhase.Complete)
            {
                CompleteImmediately();
                return;
            }

            if (phase != _phase)
            {
                SetPhase(phase);
                if (phase == TruckIntroPhase.LoweringRamp && sfxSource != null && _brakeHissClip != null)
                {
                    sfxSource.PlayOneShot(_brakeHissClip, 0.72f);
                }
            }

            float total = Mathf.Max(0.1f, reverseDurationSec + rampLowerDurationSec);
            if (phase == TruckIntroPhase.Reversing)
            {
                _phaseTimer = Mathf.Clamp(normalizedProgress * total, 0f, reverseDurationSec);
            }
            else if (phase == TruckIntroPhase.LoweringRamp)
            {
                _phaseTimer = Mathf.Clamp(normalizedProgress * total - reverseDurationSec, 0f, rampLowerDurationSec);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_phase == TruckIntroPhase.Reversing)
            {
                _phaseTimer += dt;
                float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.1f, reverseDurationSec));
                // Smooth heavy diesel reverse: slow build, steady crawl, air-brake stop.
                float eased = u < 0.18f
                    ? (u / 0.18f) * (u / 0.18f) * 0.12f
                    : u > 0.80f
                        ? 1f - Mathf.Pow((1f - u) / 0.20f, 2f) * 0.16f
                        : Mathf.Lerp(0.12f, 0.84f, (u - 0.18f) / 0.62f);

                Vector3 nextPos = Vector3.Lerp(startPosition, stopPosition, Mathf.Clamp01(eased));
                float frameDist = (nextPos - _prevTruckPos).magnitude;
                _prevTruckPos = nextPos;
                transform.position = nextPos;

                // Spin dual rear & front wheels backwards (rolling toward +Z).
                _wheelSpinDeg += (frameDist / 0.48f) * Mathf.Rad2Deg;
                for (int i = 0; i < wheelTransforms.Length; i++)
                {
                    if (wheelTransforms[i] != null)
                    {
                        wheelTransforms[i].localRotation = Quaternion.Euler(_wheelSpinDeg, 0f, 90f);
                    }
                }

                // Subtle engine/suspension cab+bed bounce.
                if (bodyBounceRoot != null)
                {
                    float bounce = Mathf.Sin(Time.time * 14f) * 0.018f + Mathf.Sin(Time.time * 5.2f) * 0.012f;
                    bodyBounceRoot.localPosition = _bodyBaseLocalPos + Vector3.up * bounce;
                }

                // Reverse alarm beep cadence.
                _beepTimer -= dt;
                if (_beepTimer <= 0f)
                {
                    _beepTimer = 0.82f;
                    if (sfxSource != null && _beepClip != null)
                    {
                        sfxSource.PlayOneShot(_beepClip, 0.42f);
                    }

                    AcousticBus.Emit(AcousticEventId.ACT_BLAST_DOOR_WHEEL, transform.position + Vector3.forward * 2.5f, 16f, 0, 0);
                }

                SyncAnchoredDolly();
                SyncSeatedPlayer();

                if (u >= 1f)
                {
                    _phaseTimer = 0f;
                    _brakeDipAmt = 0.08f;
                    if (engineSource != null)
                    {
                        engineSource.volume = 0.16f;
                        engineSource.pitch = 0.72f;
                    }

                    if (sfxSource != null && _brakeHissClip != null)
                    {
                        sfxSource.PlayOneShot(_brakeHissClip, 0.72f);
                    }
                    TraumaCamera.AddTraumaAt(0.11f, transform.position, 14f);

                    SetPhase(TruckIntroPhase.LoweringRamp);
                }
            }
            else if (_phase == TruckIntroPhase.LoweringRamp)
            {
                _phaseTimer += dt;
                float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.1f, rampLowerDurationSec));
                // Heavy tailgate accelerates slightly downward before latching on concrete pad.
                float eased = u * u * (3f - 2f * u);
                SetTailgateAngle(Mathf.Lerp(tailgateRaisedAngleDeg, tailgateLoweredAngleDeg, eased));

                // Brake settle bounce decay.
                _brakeDipAmt = Mathf.Lerp(_brakeDipAmt, 0f, dt * 4.5f);
                if (bodyBounceRoot != null)
                {
                    bodyBounceRoot.localPosition = _bodyBaseLocalPos + Vector3.down * _brakeDipAmt;
                }

                SyncAnchoredDolly();
                SyncSeatedPlayer();

                if (u >= 1f)
                {
                    if (sfxSource != null && _tailgateClankClip != null)
                    {
                        sfxSource.PlayOneShot(_tailgateClankClip, 0.65f);
                    }

                    if (bombDolly != null)
                    {
                        bombDolly.SetInitialPose(bombDolly.transform.position, bombDolly.transform.rotation);
                        bombDolly.SetTransportLocked(false);
                    }

                    SetPhase(TruckIntroPhase.Complete);
                    if (playOnStart)
                    {
                        SyncAnchoredPlayer();
                    }
                    OnSeatedStateChanged?.Invoke(false, 0f);
                    OnPlayerAnchorStateChanged?.Invoke(false);
                    OnIntroComplete?.Invoke();
                }
            }
        }

        private void SyncAnchoredDolly()
        {
            if (bombDolly == null || dollyBedAnchor == null)
            {
                return;
            }

            bombDolly.transform.SetPositionAndRotation(dollyBedAnchor.position, dollyBedAnchor.rotation);
            if (bombDolly.Body != null)
            {
                bombDolly.Body.position = dollyBedAnchor.position;
                bombDolly.Body.rotation = dollyBedAnchor.rotation;
            }
        }

        private Transform GetAssignedSeat()
        {
            if (seatAnchors == null || seatAnchors.Length == 0) return playerBedAnchor;
            int idx = Mathf.Abs(LobbySessionState.SelectedSeatIndex) % seatAnchors.Length;
            return seatAnchors[idx] != null ? seatAnchors[idx] : playerBedAnchor;
        }

        private void SyncSeatedPlayer()
        {
            Transform seat = GetAssignedSeat();
            if (playerRig == null || seat == null) return;
            CharacterController cc = playerRig.GetComponent<CharacterController>();
            if (cc != null)
            {
                bool prev = cc.enabled;
                cc.enabled = false;
                playerRig.position = seat.position;
                cc.enabled = prev;
            }
            else
            {
                playerRig.position = seat.position;
            }
        }

        private void SyncAnchoredPlayer()
        {
            if (playerRig == null || playerBedAnchor == null)
            {
                return;
            }

            CharacterController cc = playerRig.GetComponent<CharacterController>();
            if (cc != null)
            {
                bool prev = cc.enabled;
                cc.enabled = false;
                playerRig.position = playerBedAnchor.position;
                cc.enabled = prev;
            }
            else
            {
                playerRig.position = playerBedAnchor.position;
            }
        }

        private void SetTailgateAngle(float localPitchDeg)
        {
            if (tailgatePivot != null)
            {
                tailgatePivot.localRotation = Quaternion.Euler(localPitchDeg, 0f, 0f);
            }
        }

        private void SetPhase(TruckIntroPhase next)
        {
            if (_phase == next) return;
            _phase = next;
            OnPhaseChanged?.Invoke(_phase);
        }

        private void EnsureAudio()
        {
            if (engineSource == null)
            {
                engineSource = gameObject.AddComponent<AudioSource>();
                engineSource.loop = true;
                engineSource.playOnAwake = false;
                engineSource.spatialBlend = 0.7f;
                engineSource.minDistance = 3f;
                engineSource.maxDistance = 36f;
            }

            KlaxonAudioGroups.Route(engineSource, KlaxonAudioChannel.Ambient);

            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.loop = false;
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0.6f;
                sfxSource.minDistance = 3f;
                sfxSource.maxDistance = 36f;
            }

            KlaxonAudioGroups.Route(sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;

            // Procedural diesel rumble loop (dev greybox placeholder).
            int engLen = sr;
            float[] eng = new float[engLen];
            var rng = new System.Random(7104);
            float lp = 0f;
            for (int i = 0; i < engLen; i++)
            {
                float t = i / (float)sr;
                float chug = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f * 13f);
                float tone = Mathf.Sin(t * Mathf.PI * 2f * 44f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 88f) * 0.25f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.08f);
                eng[i] = Mathf.Clamp((tone * chug + lp * 0.5f) * 0.55f, -1f, 1f);
            }

            _engineClip = AudioClip.Create("Greybox_SovietTruckDiesel", engLen, 1, sr, false);
            _engineClip.SetData(eng, 0);

            // Reverse alarm beep (920 Hz industrial piezo beep).
            int beepLen = (int)(sr * 0.26f);
            float[] beep = new float[beepLen];
            for (int i = 0; i < beepLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.015f) * Mathf.Clamp01((0.26f - t) / 0.03f);
                beep[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 920f) * env * 0.45f, -1f, 1f);
            }

            _beepClip = AudioClip.Create("Greybox_TruckReverseBeep", beepLen, 1, sr, false);
            _beepClip.SetData(beep, 0);

            // Air-brake hiss stop.
            int hissLen = (int)(sr * 0.72f);
            float[] hiss = new float[hissLen];
            float lp2 = 0f;
            for (int i = 0; i < hissLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 4.2f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp2 = Mathf.Lerp(lp2, noise, 0.35f);
                hiss[i] = Mathf.Clamp((noise - lp2 * 0.6f) * env * 0.65f, -1f, 1f);
            }

            _brakeHissClip = AudioClip.Create("Greybox_TruckAirBrake", hissLen, 1, sr, false);
            _brakeHissClip.SetData(hiss, 0);

            // Tailgate metallic clank on landing.
            int clankLen = (int)(sr * 0.28f);
            float[] clank = new float[clankLen];
            for (int i = 0; i < clankLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 16f);
                float sig = Mathf.Sin(t * Mathf.PI * 2f * 92f) * 0.6f + Mathf.Sin(t * Mathf.PI * 2f * 214f) * 0.38f;
                clank[i] = Mathf.Clamp(sig * env, -1f, 1f);
            }

            _tailgateClankClip = AudioClip.Create("Greybox_TailgateClank", clankLen, 1, sr, false);
            _tailgateClankClip.SetData(clank, 0);
        }
    }
}

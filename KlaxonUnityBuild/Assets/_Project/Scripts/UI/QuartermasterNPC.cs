using System;
using Klaxon.Core;
using Klaxon.Player;
using Klaxon.Voice;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Procedural alive reactions for the grumpy Soviet Quartermaster clerk behind the wire-mesh booth window.
    /// Zero heavy Animator graphs: breathing sway, head/torso gaze tracking (&lt;5m), purchase nod/slide,
    /// broke head-shake/counter-thump, flashlight-in-face squint/recoil, and loiter/spam barks.
    /// AudioClip[] fields expose clean slots for human-recorded voice lines later (zero AI voice assets).
    /// </summary>
    public sealed class QuartermasterNPC : MonoBehaviour
    {
        private static readonly string[] GreetLines = { "What.", "Cash first.", "Make it quick." };
        private static readonly string[] BuyOkLines = { "Break it, buy it.", "No refunds.", "Move." };
        private static readonly string[] BrokeLines = { "No cash.", "Cash first.", "Empty pockets. Move." };
        private static readonly string[] FlashlightLines = { "Stop flashing me.", "Out of my eyes." };
        private static readonly string[] LoiterLines = { "Buy or move.", "Off the glass." };
        private static readonly string[] SaluteScoffLines = { "Save it.", "No discount.", "Hands down." };
        private static readonly string[] SaluteNodLines = { "...Don't blow up." };
        private static readonly string[] YellLines = { "Quiet.", "Not deaf.", "Shut up." };
        private static readonly string[] FortunaBustLines = { "Idiot.", "Again?", "I keep the cash.", "Good investment." };
        private static readonly string[] FortunaJackpotLines = { "Rigged. Machine's broken.", "...Take it and go." };

        [Header("Rig Pivots")]
        [SerializeField] private Transform upperTorsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform faceFocusPoint;

        [Header("Human Voice Swap Slots (Optional)")]
        [SerializeField] private AudioClip[] greetVoiceBank;
        [SerializeField] private AudioClip[] buyVoiceBank;
        [SerializeField] private AudioClip[] brokeVoiceBank;
        [SerializeField] private AudioClip[] flashlightVoiceBank;

        public event Action<string> OnBark;

        private GreyboxPlayerController _player;
        private AudioSource _voiceSource;
        private AudioSource _sfxSource;
        private AudioClip _gruntClip;
        private AudioClip _thumpClip;
        private AudioClip _stampClunkClip;
        private AudioClip _trayClatterClip;

        private float _reactTimer;
        private int _reactMode; // 0=idle, 1=nodBuy, 2=shakeBroke, 3=flashSquint, 4=tapLoiter
        private float _flashlightCooldown;
        private float _yellCooldown;
        private float _loiterTimer;
        private float _lastInteractTime = -10f;
        private int _spamCount;
        private float _yawCur;
        private float _pitchCur;
        private Quaternion _baseRightArmRot = Quaternion.identity;
        private Quaternion _baseLeftArmRot = Quaternion.identity;
        private readonly System.Random _rng = new System.Random(1981);

        public string LastBark { get; private set; } = string.Empty;

        public void PlayNetworkReaction(string line, int reactMode)
        {
            if (!string.IsNullOrEmpty(line))
            {
                LastBark = line;
                OnBark?.Invoke(line);
            }

            _reactMode = reactMode;
            _reactTimer = reactMode == 1 ? 0.80f : (reactMode == 2 ? 0.72f : 0.65f);
            if (reactMode == 1)
            {
                if (_sfxSource != null && _stampClunkClip != null) _sfxSource.PlayOneShot(_stampClunkClip, 0.85f);
                if (_sfxSource != null && _trayClatterClip != null) _sfxSource.PlayOneShot(_trayClatterClip, 0.72f);
            }
            else if (reactMode == 2 && _sfxSource != null && _thumpClip != null)
            {
                _sfxSource.PlayOneShot(_thumpClip, 0.88f);
            }
        }

        public void ConfigureRig(Transform torso, Transform head, Transform armR, Transform armL, Transform facePt = null)
        {
            upperTorsoPivot = torso;
            headPivot = head;
            rightArmPivot = armR;
            leftArmPivot = armL;
            faceFocusPoint = facePt != null ? facePt : head;
            if (rightArmPivot != null) _baseRightArmRot = rightArmPivot.localRotation;
            if (leftArmPivot != null) _baseLeftArmRot = leftArmPivot.localRotation;
        }

        private void Awake()
        {
            if (rightArmPivot != null) _baseRightArmRot = rightArmPivot.localRotation;
            if (leftArmPivot != null) _baseLeftArmRot = leftArmPivot.localRotation;
            EnsureAudio();
        }

        private void Start()
        {
            _player = FindAnyObjectByType<GreyboxPlayerController>();
            FishNetProximityVoiceSystem.OnLoudVoiceNearWorldPos += HandleLoudVoice;
        }

        private void OnDestroy()
        {
            FishNetProximityVoiceSystem.OnLoudVoiceNearWorldPos -= HandleLoudVoice;
            if (_gruntClip != null) Destroy(_gruntClip);
            if (_thumpClip != null) Destroy(_thumpClip);
            if (_stampClunkClip != null) Destroy(_stampClunkClip);
            if (_trayClatterClip != null) Destroy(_trayClatterClip);
        }

        public void OnGreet()
        {
            if (Time.time - _lastInteractTime < 1.1f) _spamCount++;
            else _spamCount = 0;
            _lastInteractTime = Time.time;

            if (_spamCount >= 2)
            {
                _spamCount = 0;
                TriggerLoiterBark();
                return;
            }

            EmitBark(GreetLines, greetVoiceBank, _gruntClip, 0.95f);
            _reactMode = 1;
            _reactTimer = 0.55f;
        }

        public void OnPurchaseOk()
        {
            EmitBark(BuyOkLines, buyVoiceBank, _gruntClip, 0.90f);
            if (_sfxSource != null && _stampClunkClip != null) _sfxSource.PlayOneShot(_stampClunkClip, 0.85f);
            if (_sfxSource != null && _trayClatterClip != null) _sfxSource.PlayOneShot(_trayClatterClip, 0.72f);
            _reactMode = 1;
            _reactTimer = 0.80f;
            _loiterTimer = 0f;
        }

        public void OnPurchaseBroke()
        {
            EmitBark(BrokeLines, brokeVoiceBank, _gruntClip, 0.78f);
            if (_sfxSource != null && _thumpClip != null) _sfxSource.PlayOneShot(_thumpClip, 0.92f);
            _reactMode = 2;
            _reactTimer = 0.85f;
            _loiterTimer = 0f;
        }

        public void TriggerLoiterBark()
        {
            EmitBark(LoiterLines, brokeVoiceBank, _gruntClip, 0.84f);
            if (_sfxSource != null && _thumpClip != null) _sfxSource.PlayOneShot(_thumpClip, 0.80f);
            _reactMode = 4;
            _reactTimer = 0.75f;
            _loiterTimer = 0f;
        }

        public void OnCrewRitualSalute()
        {
            bool rareNod = _rng.NextDouble() < 0.20;
            EmitBark(rareNod ? SaluteNodLines : SaluteScoffLines, greetVoiceBank, _gruntClip, rareNod ? 0.88f : 0.76f);
            _reactMode = rareNod ? 1 : 2;
            _reactTimer = 0.75f;
            _loiterTimer = 0f;
        }

        public void OnFortunaResult(bool isSkull, bool isJackpot, bool isBust)
        {
            if (isJackpot)
            {
                EmitBark(FortunaJackpotLines, brokeVoiceBank, _gruntClip, 0.80f);
                _reactMode = 2;
                _reactTimer = 0.90f;
                return;
            }

            if (isSkull || isBust)
            {
                EmitBark(FortunaBustLines, brokeVoiceBank, _gruntClip, isSkull ? 0.74f : 0.84f);
                if (isSkull && _sfxSource != null && _thumpClip != null) _sfxSource.PlayOneShot(_thumpClip, 0.78f);
                _reactMode = isSkull ? 2 : 1;
                _reactTimer = 0.85f;
            }
        }

        public void TriggerFlashlightReaction()
        {
            if (_flashlightCooldown > 0f) return;
            _flashlightCooldown = 5.5f;
            EmitBark(FlashlightLines, flashlightVoiceBank, _gruntClip, 1.12f);
            if (_sfxSource != null && _thumpClip != null) _sfxSource.PlayOneShot(_thumpClip, 0.72f);
            _reactMode = 3;
            _reactTimer = 1.25f;
        }

        private void HandleLoudVoice(Vector3 speakerWorldPos, float smoothedRms)
        {
            if (_yellCooldown > 0f || smoothedRms < VoiceConstants.QuartermasterYellRms) return;
            if (Vector3.Distance(transform.position, speakerWorldPos) > VoiceConstants.QuartermasterYellDistM) return;

            _yellCooldown = VoiceConstants.QuartermasterYellCooldownSec;
            EmitBark(YellLines, brokeVoiceBank, _gruntClip, 0.80f);
            if (_sfxSource != null && _thumpClip != null) _sfxSource.PlayOneShot(_thumpClip, 0.85f);
            _reactMode = 2; // sharp scowl / wave-off head shake
            _reactTimer = 0.95f;
            _loiterTimer = 0f;
        }

        private void EmitBark(string[] lines, AudioClip[] bank, AudioClip fallback, float pitch)
        {
            string line = lines[_rng.Next(lines.Length)];
            LastBark = line;
            OnBark?.Invoke(line);

            AudioClip chosen = (bank != null && bank.Length > 0) ? bank[_rng.Next(bank.Length)] : fallback;
            if (_voiceSource != null && chosen != null)
            {
                _voiceSource.pitch = pitch + (float)(_rng.NextDouble() * 0.10 - 0.05);
                _voiceSource.PlayOneShot(chosen, 0.82f);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_player == null) _player = FindAnyObjectByType<GreyboxPlayerController>();
            if (_flashlightCooldown > 0f) _flashlightCooldown -= dt;
            if (_yellCooldown > 0f) _yellCooldown -= dt;
            if (_reactTimer > 0f)
            {
                _reactTimer -= dt;
                if (_reactTimer <= 0f) _reactMode = 0;
            }

            Vector3 targetHeadPos = transform.position + transform.forward * 2.5f + Vector3.up * 1.55f;
            float targetYaw = 0f;
            float targetPitch = 0f;
            bool playerNear = false;

            if (_player != null)
            {
                float dist = Vector3.Distance(transform.position, _player.transform.position);
                if (dist <= 5.0f)
                {
                    playerNear = true;
                    targetHeadPos = _player.PlayerCamera != null ? _player.PlayerCamera.transform.position : (_player.transform.position + Vector3.up * 1.55f);
                    Vector3 localDir = transform.InverseTransformDirection(targetHeadPos - (headPivot != null ? headPivot.position : transform.position + Vector3.up * 1.5f));
                    if (localDir.z > 0.05f)
                    {
                        targetYaw = Mathf.Clamp(Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg, -42f, 42f);
                        float hz = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
                        targetPitch = Mathf.Clamp(-Mathf.Atan2(localDir.y, hz) * Mathf.Rad2Deg, -22f, 22f);
                    }

                    // Flashlight-in-face friend-slop reaction!
                    if (_player.IsFlashlightOn && _player.PlayerCamera != null && _flashlightCooldown <= 0f)
                    {
                        Vector3 toFace = ((faceFocusPoint != null ? faceFocusPoint.position : transform.position + Vector3.up * 1.5f) - _player.PlayerCamera.transform.position).normalized;
                        if (Vector3.Dot(_player.PlayerCamera.transform.forward, toFace) >= 0.88f)
                        {
                            TriggerFlashlightReaction();
                        }
                    }

                    _loiterTimer += dt;
                    if (_loiterTimer >= 12.5f)
                    {
                        TriggerLoiterBark();
                    }
                }
                else
                {
                    _loiterTimer = 0f;
                }
            }

            _yawCur = Mathf.Lerp(_yawCur, targetYaw, dt * 5f);
            _pitchCur = Mathf.Lerp(_pitchCur, targetPitch, dt * 5f);

            float breath = Mathf.Sin(Time.time * 1.55f) * 0.015f;
            float sway = Mathf.Sin(Time.time * 0.72f) * 1.6f;

            if (upperTorsoPivot != null)
            {
                float leanX = _reactMode == 1 ? 10f : (_reactMode == 3 ? -12f : 0f);
                upperTorsoPivot.localPosition = new Vector3(0f, breath, 0f);
                upperTorsoPivot.localRotation = Quaternion.Euler(leanX, _yawCur * 0.35f, sway);
            }

            if (headPivot != null)
            {
                float rx = 0f, ry = 0f, rz = playerNear ? 4.5f : 0f;
                if (_reactMode == 1) rx = Mathf.Sin(_reactTimer * 14f) * 14f;       // skeptical nod
                else if (_reactMode == 2) ry = Mathf.Sin(_reactTimer * 22f) * 24f;  // sharp head shake
                else if (_reactMode == 3) { rx = -14f; rz = -14f; }                 // squint recoil
                headPivot.localRotation = Quaternion.Euler(_pitchCur + rx, _yawCur * 0.7f + ry, rz);
            }

            if (rightArmPivot != null)
            {
                Quaternion extra = Quaternion.identity;
                if (_reactMode == 3) extra = Quaternion.Euler(-115f, -18f, 15f); // shield brow from flashlight!
                else if (_reactMode == 2 || _reactMode == 4) extra = Quaternion.Euler(Mathf.Sin(Time.time * 24f) * 16f, 0f, 0f); // tap/thump counter!
                else if (_reactMode == 1) extra = Quaternion.Euler(-28f, 0f, 0f); // push item across counter!
                rightArmPivot.localRotation = Quaternion.Slerp(rightArmPivot.localRotation, _baseRightArmRot * extra, dt * 11f);
            }

            if (leftArmPivot != null)
            {
                leftArmPivot.localRotation = _baseLeftArmRot * Quaternion.Euler(Mathf.Sin(Time.time * 1.1f) * 2.5f, 0f, 0f);
            }
        }

        private void EnsureAudio()
        {
            _voiceSource = gameObject.AddComponent<AudioSource>();
            _voiceSource.playOnAwake = false;
            _voiceSource.spatialBlend = 0.85f;
            _voiceSource.minDistance = 2.0f;
            _voiceSource.maxDistance = 14.0f;
            KlaxonAudioGroups.Route(_voiceSource, KlaxonAudioChannel.SFX);

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0.85f;
            _sfxSource.minDistance = 2.0f;
            _sfxSource.maxDistance = 14.0f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.UI);

            const int sr = 22050;
            var rng = new System.Random(1972);

            // Low grumpy Russian muttered cadence / grunt placeholder
            int gLen = (int)(sr * 0.36f);
            float[] g = new float[gLen];
            float lp = 0f;
            for (int i = 0; i < gLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.14f);
                float f = 96f - t * 28f + Mathf.Sin(t * 36f) * 8f;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.36f) * Mathf.PI);
                g[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * f) * 0.65f + lp * 0.35f) * env, -1f, 1f);
            }

            _gruntClip = AudioClip.Create("Greybox_ClerkGrunt", gLen, 1, sr, false);
            _gruntClip.SetData(g, 0);

            // Heavy palm thump on counter
            int tLen = (int)(sr * 0.18f);
            float[] th = new float[tLen];
            for (int i = 0; i < tLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                th[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 68f) * Mathf.Exp(-t * 24f) * 0.85f + n * Mathf.Exp(-t * 60f) * 0.45f, -1f, 1f);
            }

            _thumpClip = AudioClip.Create("Greybox_ClerkThump", tLen, 1, sr, false);
            _thumpClip.SetData(th, 0);

            // Mechanical Soviet stamp / cash-drawer cha-chunk
            int sLen = (int)(sr * 0.30f);
            float[] st = new float[sLen];
            for (int i = 0; i < sLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float chunk = t < 0.08f ? Mathf.Sin(t * Mathf.PI * 2f * 240f) * Mathf.Exp(-t * 45f) * 0.7f : 0f;
                float chime = t >= 0.09f ? Mathf.Sin((t - 0.09f) * Mathf.PI * 2f * 880f) * Mathf.Exp(-(t - 0.09f) * 16f) * 0.35f : 0f;
                st[i] = Mathf.Clamp(chunk + chime + n * Mathf.Exp(-t * 50f) * 0.35f, -1f, 1f);
            }

            _stampClunkClip = AudioClip.Create("Greybox_StampCashDrawer", sLen, 1, sr, false);
            _stampClunkClip.SetData(st, 0);

            // Metal delivery tray clatter
            int cLen = (int)(sr * 0.22f);
            float[] cl = new float[cLen];
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                cl[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 520f) * 0.4f + Mathf.Sin(t * Mathf.PI * 2f * 840f) * 0.25f) * Mathf.Exp(-t * 22f), -1f, 1f);
            }

            _trayClatterClip = AudioClip.Create("Greybox_TrayClatter", cLen, 1, sr, false);
            _trayClatterClip.SetData(cl, 0);
        }
    }
}

using Klaxon.Containment;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.AI
{
    /// <summary>
    /// Bloom-reactive deeply recessed Hunter eyes + 1 zero-shadow ultra-short brow fill light +
    /// uncanny gaze-tracking IK (with cocked sideways head tilt) + rare deliberate slow blink
    /// + dramatic LightDisruptor blackness-beat micro-flicker.
    /// Zero shadow-atlas cost (LightShadows.None).
    /// </summary>
    public sealed class HunterEyeController : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private HunterAuraConfigSO auraConfig;
        [SerializeField] private GeigerHunterAI hunterAI;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Renderer[] eyeRenderers;
        [SerializeField] private Light browMicroLight;

        private MaterialPropertyBlock _mpb;
        private Color _currentColor;
        private float _blinkTimer;
        private float _blinkStateTime = -1f; // >=0 during active blink
        private float _disruptFlickerTimer;
        private float _cockSign = 1f;
        private float _cockAngleDeg = 11f;
        private float _gazeYawDeg;
        private float _gazePitchDeg;
        private GreyboxPlayerController _player;
        private HunterCeilingHunchIK _ceilingHunch;
        private HunterVentCrawler _ventCrawler;
        private float _externalFlareMult = 1f;

        public float CurrentBlinkScale { get; private set; } = 1f;
        public bool IsInBlacknessBeat => _disruptFlickerTimer > 0f;
        public void SetExternalFlare(float mult) => _externalFlareMult = Mathf.Clamp(mult, 0.2f, 2.6f);

        public void Configure(HunterAuraConfigSO cfg, GeigerHunterAI ai, Transform head, Renderer[] eyes, Light browLight)
        {
            auraConfig = cfg;
            hunterAI = ai;
            headPivot = head;
            eyeRenderers = eyes;
            browMicroLight = browLight;
            if (browMicroLight != null) browMicroLight.shadows = LightShadows.None;
            _mpb = new MaterialPropertyBlock();
            _currentColor = cfg != null ? cfg.stalkEyeColor : new Color(0.76f, 0.92f, 1.0f, 1f);
            ResetBlinkTimer();
            ApplyEyeVisual(1f);
        }

        private void OnEnable()
        {
            BunkerLightFixture.OnAnyOverheadFixturePopped += HandleOverheadPopped;
        }

        private void OnDisable()
        {
            BunkerLightFixture.OnAnyOverheadFixturePopped -= HandleOverheadPopped;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (hunterAI == null) hunterAI = GetComponent<GeigerHunterAI>();
            _ceilingHunch = GetComponent<HunterCeilingHunchIK>();
            _ventCrawler = GetComponent<HunterVentCrawler>();
            if (browMicroLight != null) browMicroLight.shadows = LightShadows.None;
            ResetBlinkTimer();
        }

        private void HandleOverheadPopped(BunkerLightFixture fixture)
        {
            if (fixture == null) return;
            float d = Vector3.Distance(fixture.transform.position, transform.position);
            if (d <= 6.2f)
            {
                // 0.15–0.3s dramatic beat of total overhead darkness + eye micro-flicker!
                _disruptFlickerTimer = 0.24f;
                _cockSign = Random.value > 0.5f ? 1f : -1f;
                float minC = auraConfig != null ? auraConfig.headCockTiltMinDeg : 8f;
                float maxC = auraConfig != null ? auraConfig.headCockTiltMaxDeg : 14f;
                _cockAngleDeg = Random.Range(minC, maxC) * _cockSign;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (_player == null) _player = FindAnyObjectByType<GreyboxPlayerController>();

            // Choose state color (Ice-white flare on vent emergence -> amber telegraph -> razor crimson pursuit!)
            Color targetColor = auraConfig != null ? auraConfig.stalkEyeColor : new Color(0.76f, 0.92f, 1.0f, 1f);
            if (hunterAI != null)
            {
                if (hunterAI.State == HunterState.ClosePursuit || EmergencyKlaxonSystem.IsEmergencyActive)
                {
                    targetColor = new Color(1.0f, 0.14f, 0.09f, 1f); // #FF2418 razor crimson
                }
                else if (hunterAI.State == HunterState.EmergingFromVent)
                {
                    targetColor = new Color(0.91f, 0.97f, 1.0f, 1f); // #E8F8FF ice-white flare inside dark vent!
                }
                else if (hunterAI.State == HunterState.Telegraph)
                {
                    targetColor = Color.Lerp(new Color(1.0f, 0.66f, 0.17f, 1f), new Color(1.0f, 0.14f, 0.09f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 12f));
                }
                else if (hunterAI.State == HunterState.InvestigateNoise)
                {
                    targetColor = new Color(1.0f, 0.66f, 0.17f, 1f); // #FFAA2B sodium-amber
                }
            }

            _currentColor = Color.Lerp(_currentColor, targetColor, dt * 4.2f);

            // Rare slow deliberate blink (7–14s, close 0.08s, reopen 0.25s)
            float closeT = auraConfig != null ? auraConfig.blinkCloseSec : 0.08f;
            float openT = auraConfig != null ? auraConfig.blinkReopenSec : 0.25f;
            if (_blinkStateTime >= 0f)
            {
                _blinkStateTime += dt;
                if (_blinkStateTime < closeT)
                {
                    CurrentBlinkScale = Mathf.Lerp(1f, 0.06f, _blinkStateTime / Mathf.Max(0.01f, closeT));
                }
                else if (_blinkStateTime < closeT + openT)
                {
                    CurrentBlinkScale = Mathf.Lerp(0.06f, 1f, (_blinkStateTime - closeT) / Mathf.Max(0.01f, openT));
                }
                else
                {
                    CurrentBlinkScale = 1f;
                    _blinkStateTime = -1f;
                    ResetBlinkTimer();
                }
            }
            else
            {
                CurrentBlinkScale = 1f;
                _blinkTimer -= dt;
                if (_blinkTimer <= 0f) _blinkStateTime = 0f;
            }

            float flicker = 1f;
            if (_disruptFlickerTimer > 0f)
            {
                _disruptFlickerTimer -= dt;
                flicker = Mathf.Sin(Time.time * 72f) > 0f ? 1.15f : 0.30f;
            }

            ApplyEyeVisual(CurrentBlinkScale * flicker * _externalFlareMult);
            UpdateHeadGaze(dt);
        }

        private void UpdateHeadGaze(float dt)
        {
            if (headPivot == null) return;
            float maxDist = auraConfig != null ? auraConfig.gazeMaxDistanceM : 18f;
            float maxYaw = auraConfig != null ? auraConfig.gazeMaxYawDeg : 68f;
            float maxPitch = auraConfig != null ? auraConfig.gazeMaxPitchDeg : 28f;

            Vector3? lookTarget = null;
            if (hunterAI != null && hunterAI.State == HunterState.InvestigateNoise)
            {
                lookTarget = hunterAI.InvestigateTarget + Vector3.up * 1.1f;
            }
            else if (_player != null && Vector3.Distance(_player.transform.position, transform.position) <= maxDist)
            {
                lookTarget = _player.transform.position + Vector3.up * 1.55f;
            }

            float desiredYaw = 0f;
            float baseDownBias = _ceilingHunch != null ? _ceilingHunch.HeadDownPitchBiasDeg : 14f;
            float desiredPitch = baseDownBias;
            if (lookTarget.HasValue)
            {
                Vector3 localDir = transform.InverseTransformDirection(lookTarget.Value - headPivot.position);
                if (localDir.z > 0.1f)
                {
                    desiredYaw = Mathf.Clamp(Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg, -maxYaw, maxYaw);
                    float horiz = Mathf.Sqrt(localDir.x * localDir.x + localDir.z * localDir.z);
                    float targetLookPitch = -Mathf.Atan2(localDir.y, horiz) * Mathf.Rad2Deg;
                    // Keep neck sharply bent downward under low ceiling, while letting aggroed eyes peer UP at player!
                    float peerUpRelief = hunterAI != null && hunterAI.State == HunterState.ClosePursuit ? -12f : -6f;
                    desiredPitch = Mathf.Clamp(targetLookPitch + baseDownBias * 0.45f + peerUpRelief, -maxPitch, maxPitch + 8f);
                }
            }

            _gazeYawDeg = Mathf.Lerp(_gazeYawDeg, desiredYaw, dt * 4.2f);
            _gazePitchDeg = Mathf.Lerp(_gazePitchDeg, desiredPitch, dt * 4.2f);
            float hunchCock = _ceilingHunch != null ? _ceilingHunch.HeadSideCockExtraDeg * _cockSign : _cockAngleDeg;
            float baseTilt = hunterAI != null && hunterAI.State == HunterState.Telegraph
                ? 18f * _cockSign
                : (hunterAI != null && hunterAI.State != HunterState.Dormant ? hunchCock : 6f * _cockSign);
            float crawlW = _ventCrawler != null ? _ventCrawler.CrawlWeight : 0f;
            float finalPitch = Mathf.Lerp(_gazePitchDeg, _ventCrawler != null ? _ventCrawler.DesiredCrawlHeadPitchDeg : -58f, crawlW);
            float finalYaw = Mathf.Lerp(_gazeYawDeg, Mathf.Clamp(_gazeYawDeg, -24f, 24f), crawlW);
            float finalTilt = Mathf.Lerp(baseTilt, 8f * _cockSign, crawlW);
            headPivot.localRotation = Quaternion.Euler(finalPitch, finalYaw, finalTilt);
        }

        private void ApplyEyeVisual(float brightnessMult)
        {
            float hdr = (auraConfig != null ? auraConfig.eyeHdrIntensity : 4.8f) * brightnessMult;
            // HDR linear emission strictly > Bloom threshold (0.90) so eyes radiate a crisp haunting halo!
            Color hdrCol = _currentColor.linear * hdr;
            hdrCol.a = 1f;

            if (eyeRenderers != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                for (int i = 0; i < eyeRenderers.Length; i++)
                {
                    Renderer r = eyeRenderers[i];
                    if (r == null) continue;
                    r.transform.localScale = new Vector3(
                        r.transform.localScale.x,
                        Mathf.Max(0.002f, 0.020f * Mathf.Clamp01(CurrentBlinkScale)),
                        r.transform.localScale.z);
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, hdrCol);
                    _mpb.SetColor(ColorId, hdrCol);
                    r.SetPropertyBlock(_mpb);
                }
            }

            if (browMicroLight != null)
            {
                browMicroLight.color = _currentColor;
                browMicroLight.range = auraConfig != null ? auraConfig.eyeBrowLightRangeM : 1.30f;
                browMicroLight.intensity = (auraConfig != null ? auraConfig.eyeBrowLightIntensity : 0.55f) * brightnessMult;
                browMicroLight.shadows = LightShadows.None;
            }
        }

        private void ResetBlinkTimer()
        {
            float minB = auraConfig != null ? auraConfig.blinkIntervalMinSec : 7.0f;
            float maxB = auraConfig != null ? auraConfig.blinkIntervalMaxSec : 14.0f;
            _blinkTimer = Random.Range(minB, maxB);
        }
    }
}

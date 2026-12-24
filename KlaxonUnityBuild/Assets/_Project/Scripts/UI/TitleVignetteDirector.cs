using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Live animated 3D Cold-War vignette director for TitleScreen.unity:
    /// - Slow sweeping low-angle camera framing the wet concrete bunker pad, idling Ural/ZiL canopy truck
    ///   (gently trembling cab + rippling canvas ribs + headlight dust motes), and pulsing Entry Blast Door beacon.
    /// - Procedural atmospheric audio bed routed 100% through KlaxonMixer.mixer (Ambient + Siren):
    ///   distant muffled diesel idle, wind across sheet metal, far subterranean metallic groans,
    ///   and a faint echoing Purge-style KLAXON horn pulse every ~35s!
    /// </summary>
    public sealed class TitleVignetteDirector : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Transform cameraRig;
        [SerializeField] private Transform cameraLookTarget;
        [SerializeField] private Transform truckBounceRoot;
        [SerializeField] private Transform truckCanopyRoot;
        [SerializeField] private Renderer beaconRenderer;
        [SerializeField] private Light beaconLight;

        private Vector3 _camBasePos;
        private Vector3 _truckBasePos;
        private Vector3 _canopyBaseScale = Vector3.one;
        private MaterialPropertyBlock _mpb;

        private AudioSource _dieselSrc;
        private AudioSource _windSrc;
        private AudioSource _groanSrc;
        private AudioSource _klaxonSrc;
        private AudioClip _dieselClip;
        private AudioClip _windClip;
        private AudioClip _groanClip;
        private AudioClip _klaxonClip;

        private float _groanTimer = 9.5f;
        private float _klaxonTimer = 24.0f; // first echoing horn pulse ~24s in, then every ~35s!

        public void Configure(
            Transform camTransform,
            Transform lookTarget,
            Transform truckBody,
            Transform canopyRoot,
            Renderer beaconRend,
            Light beaconLgt)
        {
            cameraRig = camTransform;
            cameraLookTarget = lookTarget;
            truckBounceRoot = truckBody;
            truckCanopyRoot = canopyRoot;
            beaconRenderer = beaconRend;
            beaconLight = beaconLgt;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (cameraRig != null) _camBasePos = cameraRig.position;
            if (truckBounceRoot != null) _truckBasePos = truckBounceRoot.localPosition;
            if (truckCanopyRoot != null) _canopyBaseScale = truckCanopyRoot.localScale;
            EnsureAtmosphericAudio();
        }

        private void OnDestroy()
        {
            if (_dieselClip != null) Destroy(_dieselClip);
            if (_windClip != null) Destroy(_windClip);
            if (_groanClip != null) Destroy(_groanClip);
            if (_klaxonClip != null) Destroy(_klaxonClip);
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            // 1. Slow cinematic low-angle camera sweep across wet pad, truck & blast door
            if (cameraRig != null)
            {
                Vector3 drift = new Vector3(
                    Mathf.Sin(t * 0.11f) * 1.15f,
                    Mathf.Sin(t * 0.17f) * 0.16f,
                    Mathf.Cos(t * 0.09f) * 0.72f);
                cameraRig.position = _camBasePos + drift;
                if (cameraLookTarget != null)
                {
                    Vector3 aim = cameraLookTarget.position + new Vector3(Mathf.Sin(t * 0.08f) * 0.45f, Mathf.Sin(t * 0.13f) * 0.10f, 0f);
                    cameraRig.rotation = Quaternion.LookRotation((aim - cameraRig.position).normalized, Vector3.up);
                }
            }

            // 2. Subtle diesel idle vibration & cold-wind canvas canopy ripple on Ural/ZiL flatbed
            if (truckBounceRoot != null)
            {
                float vib = Mathf.Sin(t * 38f) * 0.0045f + Mathf.Sin(t * 17f) * 0.0025f;
                truckBounceRoot.localPosition = _truckBasePos + new Vector3(0f, vib, 0f);
            }

            if (truckCanopyRoot != null)
            {
                float ripple = 1f + Mathf.Sin(t * 2.4f) * 0.008f + Mathf.Sin(t * 5.1f) * 0.004f;
                truckCanopyRoot.localScale = new Vector3(_canopyBaseScale.x * ripple, _canopyBaseScale.y, _canopyBaseScale.z);
            }

            // 3. Slowly pulsing Constructivist amber hazard beacon above Entry Blast Door
            float pulse = 0.25f + 0.75f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 1.85f), 2.2f);
            Color amber = new Color(1.0f, 0.66f, 0.17f, 1f); // #FFAA2B sodium-amber
            if (beaconRenderer != null)
            {
                beaconRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, amber);
                _mpb.SetColor(EmissionColorId, amber * (0.4f + pulse * 4.4f));
                beaconRenderer.SetPropertyBlock(_mpb);
            }

            if (beaconLight != null)
            {
                beaconLight.color = amber;
                beaconLight.intensity = 1.2f + pulse * 14.0f;
            }

            // 4. Distant subterranean metallic groan & echoing ~35s KLAXON horn pulse
            _groanTimer -= dt;
            if (_groanTimer <= 0f)
            {
                _groanTimer = Random.Range(14.0f, 23.0f);
                if (_groanSrc != null && _groanClip != null)
                {
                    _groanSrc.pitch = Random.Range(0.76f, 0.98f);
                    _groanSrc.PlayOneShot(_groanClip, 0.42f);
                }
            }

            _klaxonTimer -= dt;
            if (_klaxonTimer <= 0f)
            {
                _klaxonTimer = 35.0f;
                if (_klaxonSrc != null && _klaxonClip != null)
                {
                    _klaxonSrc.PlayOneShot(_klaxonClip, 0.36f);
                }
            }
        }

        private void EnsureAtmosphericAudio()
        {
            const int sr = 22050;
            var rng = new System.Random(1986);

            // Distant muffled Ural diesel idle loop (2.0s seamless)
            int dLen = sr * 2;
            float[] dBuf = new float[dLen];
            float dlp = 0f;
            for (int i = 0; i < dLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                dlp = Mathf.Lerp(dlp, n, 0.08f);
                float chug = 0.65f + 0.35f * Mathf.Sin(t * Mathf.PI * 2f * 9.5f);
                float baseTone = Mathf.Sin(t * Mathf.PI * 2f * 38f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 76f) * 0.25f;
                dBuf[i] = Mathf.Clamp((baseTone * chug + dlp * 0.32f) * 0.42f, -1f, 1f);
            }
            _dieselClip = AudioClip.Create("Title_DieselIdle", dLen, 1, sr, false);
            _dieselClip.SetData(dBuf, 0);

            _dieselSrc = gameObject.AddComponent<AudioSource>();
            _dieselSrc.clip = _dieselClip;
            _dieselSrc.loop = true;
            _dieselSrc.spatialBlend = 0f;
            _dieselSrc.volume = 0.24f;
            KlaxonAudioGroups.Route(_dieselSrc, KlaxonAudioChannel.Ambient);
            _dieselSrc.Play();

            // Cold wind across sheet metal loop (3.0s seamless)
            int wLen = sr * 3;
            float[] wBuf = new float[wLen];
            float wlp = 0f;
            for (int i = 0; i < wLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                wlp = Mathf.Lerp(wlp, n, 0.055f);
                float gust = 0.55f + 0.45f * Mathf.Sin(t * Mathf.PI * 2f / 3.0f);
                float whistle = Mathf.Sin(t * Mathf.PI * 2f * (290f + Mathf.Sin(t * 2.1f) * 18f)) * 0.045f * gust;
                wBuf[i] = Mathf.Clamp((wlp * 0.62f * gust + whistle) * 0.45f, -1f, 1f);
            }
            _windClip = AudioClip.Create("Title_ColdWind", wLen, 1, sr, false);
            _windClip.SetData(wBuf, 0);

            _windSrc = gameObject.AddComponent<AudioSource>();
            _windSrc.clip = _windClip;
            _windSrc.loop = true;
            _windSrc.spatialBlend = 0f;
            _windSrc.volume = 0.26f;
            KlaxonAudioGroups.Route(_windSrc, KlaxonAudioChannel.Ambient);
            _windSrc.Play();

            // Far-off subterranean metallic bunker groan (2.4s)
            int gLen = (int)(sr * 2.4f);
            float[] gBuf = new float[gLen];
            float glp = 0f;
            for (int i = 0; i < gLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                glp = Mathf.Lerp(glp, n, 0.06f);
                float env = Mathf.Sin(Mathf.Clamp01(t / 2.4f) * Mathf.PI);
                float f = Mathf.Lerp(78f, 44f, t / 2.4f);
                gBuf[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * f) * 0.52f + Mathf.Sin(t * Mathf.PI * 2f * (f * 1.49f)) * 0.28f + glp * 0.25f) * env * 0.68f, -1f, 1f);
            }
            _groanClip = AudioClip.Create("Title_SubterraneanGroan", gLen, 1, sr, false);
            _groanClip.SetData(gBuf, 0);

            _groanSrc = gameObject.AddComponent<AudioSource>();
            _groanSrc.playOnAwake = false;
            _groanSrc.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_groanSrc, KlaxonAudioChannel.Ambient);

            // Distant echoing Purge-style Soviet KLAXON horn pulse (3.2s)
            int kLen = (int)(sr * 3.2f);
            float[] kBuf = new float[kLen];
            for (int i = 0; i < kLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.22f) * Mathf.Exp(-Mathf.Max(0f, t - 1.05f) * 1.45f);
                float f = t < 0.85f ? Mathf.Lerp(178f, 198f, t / 0.85f) : Mathf.Lerp(198f, 146f, Mathf.Clamp01((t - 0.85f) / 1.9f));
                float raw = Mathf.Sin(t * Mathf.PI * 2f * f) * 0.55f
                          + Mathf.Sin(t * Mathf.PI * 2f * (f * 1.503f)) * 0.30f
                          + Mathf.Sin(t * Mathf.PI * 2f * (f * 2.01f)) * 0.14f;
                kBuf[i] = Mathf.Clamp(raw * env * 0.58f, -1f, 1f);
            }
            _klaxonClip = AudioClip.Create("Title_DistantKlaxonEcho", kLen, 1, sr, false);
            _klaxonClip.SetData(kBuf, 0);

            _klaxonSrc = gameObject.AddComponent<AudioSource>();
            _klaxonSrc.playOnAwake = false;
            _klaxonSrc.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_klaxonSrc, KlaxonAudioChannel.Siren);
        }
    }
}

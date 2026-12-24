using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Lightweight ambient life component: gently sways hanging overhead pendants/cables
    /// and optionally emits quiet water-drip plink SFX over puddles (all routed through KlaxonMixer).
    /// Zero per-frame allocations, zero shadows.
    /// </summary>
    public sealed class AmbientSwayProp : MonoBehaviour
    {
        [Header("Pendulum Sway")]
        [SerializeField] private float swayAmplitudeDeg = 2.6f;
        [SerializeField] private float swaySpeedHz = 0.34f;
        [SerializeField] private float phaseOffset;
        [SerializeField] private Vector3 swayAxis = new Vector3(0f, 0f, 1f);

        [Header("Optional Water Drip Audio & Puddle Ripple")]
        [SerializeField] private bool enableDripAudio;
        [SerializeField] private float dripMinIntervalSec = 2.2f;
        [SerializeField] private float dripMaxIntervalSec = 5.0f;
        [SerializeField] private bool spawnFloorRipple = true;
        [SerializeField] private float rippleFloorWorldY = 0.018f;

        [Header("Optional Electrical Panel Vibration")]
        [SerializeField] private bool enablePanelVibration;
        [SerializeField] private float vibrationAmplitudeM = 0.0022f;

        private Quaternion _baseRot;
        private Vector3 _baseLocalPos;
        private AudioSource _dripSrc;
        private AudioClip _dripClip;
        private float _dripTimer;
        private System.Random _rng;
        private Transform _rippleRing;
        private Renderer _rippleRend;
        private MaterialPropertyBlock _rippleMpb;
        private float _rippleAge = 99f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _baseRot = transform.localRotation;
            _baseLocalPos = transform.localPosition;
            if (enableDripAudio)
            {
                _rng = new System.Random(GetEntityId().GetHashCode() ^ 0x41B9);
                _dripTimer = 0.8f + (float)_rng.NextDouble() * 2.5f;
                EnsureDripAudio();
                if (spawnFloorRipple) EnsureRippleRing();
            }
        }

        private void OnDestroy()
        {
            if (_dripClip != null) Destroy(_dripClip);
        }

        public void ConfigureSway(float ampDeg, float speedHz, float phase)
        {
            swayAmplitudeDeg = ampDeg;
            swaySpeedHz = speedHz;
            phaseOffset = phase;
        }

        public void EnableDripAudio(float minSec = 2.2f, float maxSec = 5.0f, bool floorRipple = true)
        {
            enableDripAudio = true;
            spawnFloorRipple = floorRipple;
            dripMinIntervalSec = minSec;
            dripMaxIntervalSec = maxSec;
            if (_rng == null) _rng = new System.Random(GetEntityId().GetHashCode() ^ 0x41B9);
            _dripTimer = minSec + (float)_rng.NextDouble() * (maxSec - minSec);
            if (_dripSrc == null) EnsureDripAudio();
            if (spawnFloorRipple && _rippleRing == null) EnsureRippleRing();
        }

        public void EnablePanelVibration(float ampM = 0.0022f)
        {
            enablePanelVibration = true;
            vibrationAmplitudeM = ampM;
            _baseLocalPos = transform.localPosition;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (swayAmplitudeDeg > 0.01f)
            {
                float angle = Mathf.Sin((Time.time * swaySpeedHz * Mathf.PI * 2f) + phaseOffset) * swayAmplitudeDeg;
                transform.localRotation = _baseRot * Quaternion.AngleAxis(angle, swayAxis);
            }

            if (enablePanelVibration)
            {
                float jx = Mathf.Sin(Time.time * 118f + phaseOffset) * vibrationAmplitudeM;
                float jy = Mathf.Cos(Time.time * 93f + phaseOffset) * vibrationAmplitudeM * 0.6f;
                transform.localPosition = _baseLocalPos + new Vector3(jx, jy, 0f);
            }

            if (enableDripAudio && _dripSrc != null && _dripClip != null)
            {
                _dripTimer -= dt;
                if (_dripTimer <= 0f)
                {
                    _dripTimer = dripMinIntervalSec + (float)_rng.NextDouble() * Mathf.Max(0.2f, dripMaxIntervalSec - dripMinIntervalSec);
                    _dripSrc.pitch = 0.88f + (float)_rng.NextDouble() * 0.28f;
                    _dripSrc.PlayOneShot(_dripClip, 0.22f);
                    if (_rippleRing != null) _rippleAge = 0f;
                }
            }

            if (_rippleRing != null && _rippleAge < 0.72f)
            {
                _rippleAge += dt;
                float u = Mathf.Clamp01(_rippleAge / 0.72f);
                float sz = Mathf.Lerp(0.06f, 0.62f, 1f - Mathf.Pow(1f - u, 2f));
                _rippleRing.localScale = new Vector3(sz, 0.003f, sz);
                if (_rippleRend != null)
                {
                    float a = (1f - u) * (1f - u) * 0.42f;
                    _rippleRend.enabled = a > 0.01f;
                    if (_rippleMpb == null) _rippleMpb = new MaterialPropertyBlock();
                    _rippleRend.GetPropertyBlock(_rippleMpb);
                    _rippleMpb.SetColor(BaseColorId, new Color(0.68f, 0.84f, 0.88f, a));
                    _rippleRend.SetPropertyBlock(_rippleMpb);
                }
            }
            else if (_rippleRend != null && _rippleRend.enabled)
            {
                _rippleRend.enabled = false;
            }
        }

        private void EnsureRippleRing()
        {
            GameObject rGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rGo.name = "PuddleDripRipple";
            Destroy(rGo.GetComponent<Collider>());
            rGo.transform.position = new Vector3(transform.position.x, rippleFloorWorldY, transform.position.z);
            rGo.transform.localScale = new Vector3(0.06f, 0.003f, 0.06f);
            rGo.transform.SetParent(transform, true);
            _rippleRing = rGo.transform;
            _rippleRend = rGo.GetComponent<Renderer>();
            _rippleRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _rippleRend.receiveShadows = false;
            Material savedSpray = KlaxonVfxMaterials.WaterSpray;
            if (savedSpray != null) _rippleRend.sharedMaterial = savedSpray;
            _rippleRend.enabled = false;
        }

        private void EnsureDripAudio()
        {
            _dripSrc = gameObject.AddComponent<AudioSource>();
            _dripSrc.playOnAwake = false;
            _dripSrc.loop = false;
            _dripSrc.spatialBlend = 1f;
            _dripSrc.minDistance = 1.2f;
            _dripSrc.maxDistance = 11.0f;
            KlaxonAudioGroups.Route(_dripSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.085f);
            float[] buf = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(1180f, 2100f, t / 0.085f);
                buf[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * freq) * Mathf.Exp(-t * 52f) * 0.65f, -1f, 1f);
            }

            _dripClip = AudioClip.Create("Greybox_WaterDrip", len, 1, sr, false);
            _dripClip.SetData(buf, 0);
        }
    }
}

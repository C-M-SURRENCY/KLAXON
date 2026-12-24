using Klaxon.Core;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Tracks generous battery runtime (~7 min / 420s) for buyable SovietFlashlight pickups.
    /// - Dims smoothly as battery drops (never abruptly cheap).
    /// - Updates subtle emissive battery LED (green -> amber -> red).
    /// - Remains LIVE shining a warm tungsten SpotLight (LightShadows.None) wherever dropped or thrown on the floor,
    ///   replicated over FishNet via NetworkItemPickupSync and with KlaxonMixer.mixer-routed switch click SFX!
    /// </summary>
    public sealed class SovietFlashlightItem : MonoBehaviour
    {
        public const float DefaultBatterySec = 420f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private float maxBatterySec = DefaultBatterySec;
        [SerializeField] private float remainingBatterySec = DefaultBatterySec;

        private bool _isSwitchedOn;
        private Light _worldSpotLight;
        private Renderer _ledRenderer;
        private MaterialPropertyBlock _mpb;
        private NetworkItemPickupSync _netSync;
        private AudioSource _clickSrc;
        private AudioClip _clickClip;

        public float Battery01 => maxBatterySec > 0.1f ? Mathf.Clamp01(remainingBatterySec / maxBatterySec) : 0f;
        public bool HasPower => remainingBatterySec > 0.5f;
        public bool IsSwitchedOn => _isSwitchedOn && HasPower;

        public float BrightnessMult
        {
            get
            {
                if (!HasPower) return 0f;
                float b = Battery01;
                if (b >= 0.25f) return 1.0f;
                return Mathf.Lerp(0.18f, 1.0f, b / 0.25f);
            }
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _netSync = GetComponent<NetworkItemPickupSync>();
            EnsureWorldBeamAndLed();
            EnsureClickAudio();
        }

        private void OnDestroy()
        {
            if (_clickClip != null) Destroy(_clickClip);
        }

        public void SetSwitchedOn(bool on, bool notifyNetwork = true)
        {
            bool next = on && HasPower;
            if (next != _isSwitchedOn && _clickSrc != null && _clickClip != null && gameObject.activeInHierarchy)
            {
                _clickSrc.pitch = next ? 1.08f : 0.90f;
                _clickSrc.PlayOneShot(_clickClip, 0.55f);
            }

            _isSwitchedOn = next;
            RefreshWorldVisuals();

            if (notifyNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerSetActiveStateRpc(false, _isSwitchedOn, Mathf.RoundToInt(Battery01 * 100f), transform.position, Vector3.zero);
            }
        }

        public void Consume(float dt)
        {
            if (remainingBatterySec > 0f)
            {
                remainingBatterySec = Mathf.Max(0f, remainingBatterySec - Mathf.Max(0f, dt));
                if (!HasPower) _isSwitchedOn = false;
            }
        }

        public void RechargeFull()
        {
            remainingBatterySec = maxBatterySec;
        }

        private void Update()
        {
            if (_isSwitchedOn && HasPower)
            {
                Consume(Time.deltaTime);
            }

            RefreshWorldVisuals();
        }

        private void RefreshWorldVisuals()
        {
            bool liveOnFloor = _isSwitchedOn && HasPower && gameObject.activeInHierarchy;
            if (_worldSpotLight != null)
            {
                _worldSpotLight.enabled = liveOnFloor;
                if (liveOnFloor)
                {
                    _worldSpotLight.intensity = 28f * BrightnessMult;
                }
            }

            if (_ledRenderer != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                float b = Battery01;
                Color c = !HasPower
                    ? new Color(0.15f, 0.04f, 0.04f, 1f)
                    : b >= 0.50f
                        ? new Color(0.22f, 0.92f, 0.36f, 1f)
                        : b >= 0.20f
                            ? new Color(0.98f, 0.66f, 0.16f, 1f)
                            : new Color(1.0f, 0.20f, 0.14f, 1f);
                _ledRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(EmissionColorId, c * (_isSwitchedOn ? 3.0f : 0.65f));
                _ledRenderer.SetPropertyBlock(_mpb);
            }
        }

        private void EnsureWorldBeamAndLed()
        {
            if (_worldSpotLight == null)
            {
                GameObject beamGo = new GameObject("DroppedFlashlightBeam");
                beamGo.transform.SetParent(transform, false);
                beamGo.transform.localPosition = new Vector3(0f, 0f, 0.16f);
                beamGo.transform.localRotation = Quaternion.identity;
                _worldSpotLight = beamGo.AddComponent<Light>();
                _worldSpotLight.type = LightType.Spot;
                _worldSpotLight.color = new Color(1.0f, 0.93f, 0.80f, 1f);
                _worldSpotLight.spotAngle = 58f;
                _worldSpotLight.innerSpotAngle = 22f;
                _worldSpotLight.range = 20f;
                _worldSpotLight.intensity = 28f;
                _worldSpotLight.shadows = LightShadows.None;
                _worldSpotLight.enabled = false;
            }

            if (_ledRenderer == null)
            {
                GameObject led = GameObject.CreatePrimitive(PrimitiveType.Cube);
                led.name = "BatteryLed";
                Destroy(led.GetComponent<Collider>());
                led.transform.SetParent(transform, false);
                led.transform.localPosition = new Vector3(0f, 0.052f, 0.04f);
                led.transform.localScale = new Vector3(0.022f, 0.012f, 0.026f);
                _ledRenderer = led.GetComponent<Renderer>();
                _ledRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (KlaxonItemMaterials.EmissiveLens != null)
                {
                    _ledRenderer.sharedMaterial = KlaxonItemMaterials.EmissiveLens;
                }
            }
        }

        private void EnsureClickAudio()
        {
            _clickSrc = gameObject.AddComponent<AudioSource>();
            _clickSrc.playOnAwake = false;
            _clickSrc.spatialBlend = 1f;
            _clickSrc.minDistance = 1.5f;
            _clickSrc.maxDistance = 12f;
            KlaxonAudioGroups.Route(_clickSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.045f);
            float[] b = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                b[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 1640f) * 0.65f + Mathf.Sin(t * Mathf.PI * 2f * 2820f) * 0.30f) * Mathf.Exp(-t * 145f), -1f, 1f);
            }
            _clickClip = AudioClip.Create("Klaxon_FlashlightClick", len, 1, sr, false);
            _clickClip.SetData(b, 0);
        }
    }
}

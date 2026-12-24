using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// 2.8-second first-person "Suit Up &amp; Release" intro inside StagingLobby's Personnel Airlock Chamber.
    /// Skippable anytime via [Tab] or [Space]:
    /// - 0.00–0.85s: Thick stubby EOD-7 arms lower oversized helmet/blast-visor (custom visor tint) down over camera.
    /// - 0.85–1.35s: Two-beat metallic CLUNK-CLICK latch seal + gentle bump (trauma +0.10) + AudioLowPassFilter
    ///               sweep (900 Hz -&gt; 18,000 Hz) + visor breath haze fade (~0.6s).
    /// - 1.35–2.80s: Overhead lamp flips amber -&gt; green, hydraulic PSSSHH steam burst, parting ribbed steel doors
    ///               slide wide open revealing the warm garage! Full FPS movement unlocks cleanly at 2.45s.
    /// </summary>
    public sealed class LobbyAirlockIntro : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Scene Rig References")]
        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private KlaxonHudController hudController;
        [SerializeField] private CharacterCustomizationCatalogSO catalog;
        [SerializeField] private Transform leftDoorLeaf;
        [SerializeField] private Transform rightDoorLeaf;
        [SerializeField] private Renderer overheadLampRenderer;
        [SerializeField] private Light overheadLampLight;
        [SerializeField] private Transform steamPipeTip;

        [Header("Timeline")]
        [SerializeField] private float totalDurationSec = 2.80f;
        [SerializeField] private float unlockMovementAtSec = 2.45f;
        [SerializeField] private float doorSlideDistanceM = 1.24f;

        private Vector3 _leftClosedLocal;
        private Vector3 _rightClosedLocal;
        private float _elapsed;
        private bool _playing;
        private bool _latched;
        private bool _released;
        private bool _unlocked;
        private float _breathHaze01;
        private float _lpfTimer = -1f;

        // First-person helmet prop lifted onto camera during 0.00..1.35s
        private Transform _fpHelmetRoot;
        private Material _helmMat;
        private Material _frameMat;
        private Material _visorMat;
        private PauseAndSummaryController _pauseCtrl;
        private SecondOrderDynamicsFloat _helmYDyn = new SecondOrderDynamicsFloat(3.4f, 0.72f, 0.35f, -0.52f);
        private ParticleSystem _steamPs;
        private Texture2D _steamTex;
        private AudioLowPassFilter _listenerLpf;
        private MaterialPropertyBlock _mpb;

        private AudioSource _sfxSrc;
        private AudioClip _latchClunkClip;
        private AudioClip _steamHissClip;
        private AudioClip _doorSlideClip;

        public bool IsPlaying => _playing;
        public bool IsDoorOpen => _released;
        public float ElapsedSec => _elapsed;

        public void Configure(
            GreyboxPlayerController p,
            KlaxonHudController hud,
            CharacterCustomizationCatalogSO cat,
            Transform leftLeaf,
            Transform rightLeaf,
            Renderer lampRend,
            Light lampLight,
            Transform steamTip)
        {
            player = p;
            hudController = hud;
            catalog = cat;
            leftDoorLeaf = leftLeaf;
            rightDoorLeaf = rightLeaf;
            overheadLampRenderer = lampRend;
            overheadLampLight = lampLight;
            steamPipeTip = steamTip;
            if (leftDoorLeaf != null) _leftClosedLocal = leftDoorLeaf.localPosition;
            if (rightDoorLeaf != null) _rightClosedLocal = rightDoorLeaf.localPosition;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (leftDoorLeaf != null) _leftClosedLocal = leftDoorLeaf.localPosition;
            if (rightDoorLeaf != null) _rightClosedLocal = rightDoorLeaf.localPosition;
            EnsureAudio();
            EnsureSteamFx();
        }

        private void Start()
        {
            if (player == null) player = FindAnyObjectByType<GreyboxPlayerController>();
            if (hudController == null) hudController = FindAnyObjectByType<KlaxonHudController>();
            _pauseCtrl = FindAnyObjectByType<PauseAndSummaryController>();
            EnsureFirstPersonHelmetRig();
            BeginIntro();
        }

        private void OnDestroy()
        {
            if (_latchClunkClip != null) Destroy(_latchClunkClip);
            if (_steamHissClip != null) Destroy(_steamHissClip);
            if (_doorSlideClip != null) Destroy(_doorSlideClip);
            if (_steamTex != null) Destroy(_steamTex);
            if (_listenerLpf != null) Destroy(_listenerLpf);
            if (_fpHelmetRoot != null) Destroy(_fpHelmetRoot.gameObject);
            if (_helmMat != null) Destroy(_helmMat);
            if (_frameMat != null) Destroy(_frameMat);
            if (_visorMat != null) Destroy(_visorMat);
        }

        public void BeginIntro()
        {
            _elapsed = 0f;
            _playing = true;
            _latched = false;
            _released = false;
            _unlocked = false;
            _breathHaze01 = 0f;
            _lpfTimer = -1f;
            _helmYDyn.Reset(-0.56f);

            if (leftDoorLeaf != null) leftDoorLeaf.localPosition = _leftClosedLocal;
            if (rightDoorLeaf != null) rightDoorLeaf.localPosition = _rightClosedLocal;
            SetLampColor(new Color(0.96f, 0.56f, 0.14f, 1f), 2.4f);

            if (_fpHelmetRoot != null) _fpHelmetRoot.gameObject.SetActive(true);
            player?.SetExternalMovementLock(true);
            _pauseCtrl?.SetIntroSkipBannerVisible(true, "AIRLOCK SUIT-UP  |  [TAB / SPACE] SKIP");
        }

        public void SkipIntro()
        {
            if (!_playing && _unlocked) return;
            _playing = false;
            _latched = true;
            _released = true;
            _unlocked = true;
            _elapsed = totalDurationSec;
            if (_fpHelmetRoot != null) _fpHelmetRoot.gameObject.SetActive(false);
            if (leftDoorLeaf != null) leftDoorLeaf.localPosition = _leftClosedLocal + new Vector3(0f, 0f, -doorSlideDistanceM);
            if (rightDoorLeaf != null) rightDoorLeaf.localPosition = _rightClosedLocal + new Vector3(0f, 0f, doorSlideDistanceM);
            SetLampColor(new Color(0.24f, 0.94f, 0.38f, 1f), 2.6f);
            hudController?.SetVisorSteamHaze(0f);
            if (_listenerLpf != null) _listenerLpf.cutoffFrequency = 22000f;
            _pauseCtrl?.SetIntroSkipBannerVisible(false);
            player?.SetExternalMovementLock(false);
            Debug.Log("[KLAXON Airlock] Intro skipped -> door open, player released.");
        }

        private void Update()
        {
            // Decay breath haze & audio low-pass sweep cleanly even slightly after movement unlocks
            if (_breathHaze01 > 0f)
            {
                _breathHaze01 = Mathf.Max(0f, _breathHaze01 - Time.deltaTime / 0.65f);
                hudController?.SetVisorSteamHaze(_breathHaze01);
            }

            if (_lpfTimer >= 0f && _listenerLpf != null)
            {
                _lpfTimer += Time.deltaTime;
                float u = Mathf.Clamp01(_lpfTimer / 0.65f);
                _listenerLpf.cutoffFrequency = Mathf.Lerp(900f, 18000f, u * u);
                if (u >= 1f)
                {
                    _listenerLpf.cutoffFrequency = 22000f;
                    _lpfTimer = -1f;
                }
            }

            if (!_playing) return;
            if (_pauseCtrl != null && _pauseCtrl.IsPaused) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.tabKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            {
                SkipIntro();
                return;
            }

            float dt = Time.deltaTime;
            _elapsed += dt;

            // Phase 1 (0.00–0.85s): Lower oversized EOD-7 helmet & visor smoothly from below onto camera
            // Keep z strictly ahead of cam.nearClipPlane + 0.16m so the brow mesh NEVER slices/pops!
            if (_fpHelmetRoot != null && player != null && player.PlayerCamera != null)
            {
                Camera cam = player.PlayerCamera;
                float safeMinZ = Mathf.Max(0.22f, cam.nearClipPlane + 0.16f);
                if (_elapsed < 0.85f)
                {
                    float y = _helmYDyn.Update(dt, 0.02f);
                    _fpHelmetRoot.position = cam.transform.TransformPoint(new Vector3(0f, y, Mathf.Max(0.30f, safeMinZ + 0.08f)));
                    _fpHelmetRoot.rotation = cam.transform.rotation * Quaternion.Euler(Mathf.Clamp(-y * 32f, -12f, 20f), 0f, 0f);
                }
                else if (_elapsed < 1.35f)
                {
                    float settle = Mathf.Clamp01((_elapsed - 0.85f) / 0.50f);
                    float y = Mathf.Lerp(0.02f, 0.28f, settle * settle);
                    float z = Mathf.Lerp(Mathf.Max(0.30f, safeMinZ + 0.08f), safeMinZ, settle);
                    _fpHelmetRoot.position = cam.transform.TransformPoint(new Vector3(0f, y, z));
                    _fpHelmetRoot.rotation = cam.transform.rotation;
                    if (settle > 0.78f) _fpHelmetRoot.gameObject.SetActive(false);
                }
                else
                {
                    _fpHelmetRoot.gameObject.SetActive(false);
                }
            }

            // Beat 2 (0.85s): Metallic CLUNK-CLICK seal + trauma +0.10 + LPF sweep + breath fog
            if (!_latched && _elapsed >= 0.85f)
            {
                _latched = true;
                TraumaCamera.AddTrauma(0.10f);
                _breathHaze01 = 0.52f;
                hudController?.SetVisorSteamHaze(_breathHaze01);
                if (_sfxSrc != null && _latchClunkClip != null) _sfxSrc.PlayOneShot(_latchClunkClip, 0.90f);
                EnsureListenerLpf();
                if (_listenerLpf != null)
                {
                    _listenerLpf.cutoffFrequency = 900f;
                    _lpfTimer = 0f;
                }
            }

            // Beat 3 (1.35s): Amber -> GREEN lamp, hydraulic PSSSHH steam burst, parting steel doors slide wide!
            if (!_released && _elapsed >= 1.35f)
            {
                _released = true;
                SetLampColor(new Color(0.24f, 0.94f, 0.38f, 1f), 2.8f);
                if (_steamPs != null) _steamPs.Emit(24);
                if (_sfxSrc != null && _steamHissClip != null) _sfxSrc.PlayOneShot(_steamHissClip, 0.72f);
                if (_sfxSrc != null && _doorSlideClip != null) _sfxSrc.PlayOneShot(_doorSlideClip, 0.78f);
            }

            if (_released)
            {
                float dU = Mathf.Clamp01((_elapsed - 1.35f) / 1.15f);
                float eased = 1f - Mathf.Pow(1f - dU, 3f);
                if (leftDoorLeaf != null) leftDoorLeaf.localPosition = _leftClosedLocal + new Vector3(0f, 0f, -doorSlideDistanceM * eased);
                if (rightDoorLeaf != null) rightDoorLeaf.localPosition = _rightClosedLocal + new Vector3(0f, 0f, doorSlideDistanceM * eased);
            }

            // Unlock full FPS movement cleanly around 2.45s so player steps straight out mid-open!
            if (!_unlocked && _elapsed >= unlockMovementAtSec)
            {
                _unlocked = true;
                _pauseCtrl?.SetIntroSkipBannerVisible(false);
                player?.SetExternalMovementLock(false);
            }

            if (_elapsed >= totalDurationSec)
            {
                _playing = false;
                _pauseCtrl?.SetIntroSkipBannerVisible(false);
                if (_fpHelmetRoot != null) _fpHelmetRoot.gameObject.SetActive(false);
            }
        }

        private void SetLampColor(Color c, float intensity)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            if (overheadLampRenderer != null)
            {
                overheadLampRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(EmissionColorId, c * intensity);
                overheadLampRenderer.SetPropertyBlock(_mpb);
            }

            if (overheadLampLight != null)
            {
                overheadLampLight.color = c;
                overheadLampLight.intensity = intensity * 1.8f;
                overheadLampLight.shadows = LightShadows.None;
            }
        }

        private void EnsureListenerLpf()
        {
            if (_listenerLpf != null || player == null || player.PlayerCamera == null) return;
            AudioLowPassFilter existing = player.PlayerCamera.GetComponent<AudioLowPassFilter>();
            if (existing == null)
            {
                existing = player.PlayerCamera.gameObject.AddComponent<AudioLowPassFilter>();
            }
            _listenerLpf = existing;
            _listenerLpf.cutoffFrequency = 22000f;
        }

        private void EnsureFirstPersonHelmetRig()
        {
            if (_fpHelmetRoot != null) return;
            CharacterAppearanceState st = AppearancePersistence.Load();
            Color helmCol = catalog != null ? catalog.GetHelmetColor(st.helmetColorIndex) : new Color(0.32f, 0.37f, 0.25f, 1f);
            Color visorCol = catalog != null ? catalog.GetVisorColor(st.visorTintIndex) : new Color(0.66f, 0.74f, 0.72f, 1f);

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _helmMat = new Material(sh); _helmMat.SetColor("_BaseColor", helmCol); _helmMat.SetFloat("_Smoothness", 0.36f);
            _frameMat = new Material(sh); _frameMat.SetColor("_BaseColor", new Color(0.08f, 0.09f, 0.09f, 1f)); _frameMat.SetFloat("_Metallic", 0.5f);
            _visorMat = new Material(sh);
            _visorMat.SetFloat("_Surface", 1f);
            _visorMat.SetOverrideTag("RenderType", "Transparent");
            _visorMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _visorMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _visorMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _visorMat.SetInt("_ZWrite", 0);
            _visorMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _visorMat.SetColor("_BaseColor", new Color(visorCol.r, visorCol.g, visorCol.b, 0.38f));

            GameObject root = new GameObject("FP_AirlockHelmetRig");
            _fpHelmetRoot = root.transform;
            MakePart("Brow", _fpHelmetRoot, new Vector3(0f, 0.145f, 0f), new Vector3(0.46f, 0.08f, 0.14f), _helmMat);
            MakePart("FrameL", _fpHelmetRoot, new Vector3(-0.21f, 0f, 0f), new Vector3(0.055f, 0.28f, 0.07f), _frameMat);
            MakePart("FrameR", _fpHelmetRoot, new Vector3(+0.21f, 0f, 0f), new Vector3(0.055f, 0.28f, 0.07f), _frameMat);
            MakePart("FrameBot", _fpHelmetRoot, new Vector3(0f, -0.135f, 0f), new Vector3(0.47f, 0.055f, 0.075f), _frameMat);
            MakePart("VisorGlass", _fpHelmetRoot, new Vector3(0f, 0.0f, 0.01f), new Vector3(0.38f, 0.23f, 0.02f), _visorMat);
            KlaxonLayers.SetLayerRecursive(root, KlaxonLayers.PlayerFirstPersonArms);
        }

        private static void MakePart(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void EnsureSteamFx()
        {
            if (steamPipeTip == null) return;
            _steamTex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = 15.5f;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float a = Mathf.Pow(1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy)), 1.9f);
                    _steamTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            _steamTex.Apply();

            _steamPs = steamPipeTip.gameObject.AddComponent<ParticleSystem>();
            var m = _steamPs.main;
            m.playOnAwake = false; m.loop = false; m.maxParticles = 32;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            m.startColor = new Color(0.90f, 0.92f, 0.92f, 0.42f);
            var em = _steamPs.emission; em.enabled = false;
            var sh = _steamPs.shape; sh.angle = 26f; sh.radius = 0.08f;

            Material savedSteam = KlaxonVfxMaterials.SteamPuff;
            if (savedSteam != null)
            {
                steamPipeTip.GetComponent<ParticleSystemRenderer>().sharedMaterial = savedSteam;
            }
        }

        private void EnsureAudio()
        {
            _sfxSrc = gameObject.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false;
            _sfxSrc.spatialBlend = 0.35f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1985);

            // Two-beat metallic helmet latch CLUNK-CLICK!
            int lLen = (int)(sr * 0.34f);
            float[] l = new float[lLen];
            for (int i = 0; i < lLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float c1 = (Mathf.Sin(t * Mathf.PI * 2f * 130f) * 0.72f + n * 0.4f) * Mathf.Exp(-t * 36f);
                float t2 = Mathf.Max(0f, t - 0.16f);
                float c2 = t >= 0.16f ? (Mathf.Sin(t2 * Mathf.PI * 2f * 1240f) * 0.5f + Mathf.Sin(t2 * Mathf.PI * 2f * 260f) * 0.65f) * Mathf.Exp(-t2 * 48f) : 0f;
                l[i] = Mathf.Clamp(c1 + c2, -1f, 1f);
            }
            _latchClunkClip = AudioClip.Create("Greybox_HelmetLatchClunk", lLen, 1, sr, false);
            _latchClunkClip.SetData(l, 0);

            // Hydraulic PSSSHH steam release
            int sLen = (int)(sr * 0.95f);
            float[] s = new float[sLen];
            float lp = 0f;
            for (int i = 0; i < sLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.32f);
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 3.1f);
                s[i] = Mathf.Clamp((n - lp * 0.25f) * env * 0.68f, -1f, 1f);
            }
            _steamHissClip = AudioClip.Create("Greybox_AirlockSteamHiss", sLen, 1, sr, false);
            _steamHissClip.SetData(s, 0);

            // Ribbed steel door pneumatic slide rumble
            int dLen = (int)(sr * 1.15f);
            float[] d = new float[dLen];
            for (int i = 0; i < dLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float env = Mathf.Sin(Mathf.Clamp01(t / 1.10f) * Mathf.PI);
                d[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 58f) * 0.45f + n * 0.22f) * env * 0.58f, -1f, 1f);
            }
            _doorSlideClip = AudioClip.Create("Greybox_AirlockDoorSlide", dLen, 1, sr, false);
            _doorSlideClip.SetData(d, 0);
        }
    }
}

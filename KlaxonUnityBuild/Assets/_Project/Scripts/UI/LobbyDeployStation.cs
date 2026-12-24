using System;
using Klaxon.Core;
using Klaxon.Items;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Klaxon.UI
{
    /// <summary>
    /// Physical red industrial deploy switch beside the Ural/ZiL rear tailgate in StagingLobby.
    /// Hold [E] 0.6s -> flips lever with heavy mechanical CLUNK, turns bay lamp amber->green,
    /// plays truck engine-rev/horn chirp (routed via KlaxonMixer SFX), rumbles bay roll-up door upward,
    /// fades screen (~0.7s), saves CharacterAppearanceState, and loads Phase1_GreyboxTest!
    /// Tracks Ready / TotalConnected for multiplayer readiness.
    /// </summary>
    public sealed class LobbyDeployStation : MonoBehaviour, IProgressInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Deploy Targets")]
        [SerializeField] private string sectorSceneName = "Phase1_GreyboxTest";
        [SerializeField] private float holdDurationSec = 0.60f;
        [SerializeField] private Transform leverPivot;
        [SerializeField] private Renderer statusLampRenderer;
        [SerializeField] private Light statusLampLight;
        [SerializeField] private Transform bayRollUpDoor;

        private bool _deploying;
        private float _progressSec;
        private float _deployTimer;
        private Vector3 _doorClosedLocalPos;
        private Quaternion _leverBaseRot;
        private MaterialPropertyBlock _mpb;

        private AudioSource _sfxSource;
        private AudioClip _clunkRevClip;

        public event Action<float> OnFadeAlphaChanged;
        public event Action OnDeployTriggered;
        public Action ExternalDeployHandler { get; set; }

        public bool IsDeploying => _deploying;
        public float HoldDurationSec => holdDurationSec;
        public float HoldProgressNormalized => holdDurationSec > 0.01f ? Mathf.Clamp01(_progressSec / holdDurationSec) : 0f;

        public string PromptKey
        {
            get
            {
                if (_deploying) return $"DEPLOYING TO {ContractCycleState.FormatDestinationLabel(ContractCycleState.SelectedDestination)}...";
                int rdy = Mathf.Max(1, LobbySessionState.ReadyPlayerCount);
                int tot = Mathf.Max(1, LobbySessionState.TotalConnectedPlayers);
                string multi = tot > 1 ? $" ({rdy}/{tot} READY)" : string.Empty;
                return _progressSec > 0.02f
                    ? $"[Hold E] Deploying ({HoldProgressNormalized * 100f:0}%){multi}"
                    : $"[Hold E] Board & Deploy{multi}";
            }
        }

        public void Configure(Transform lever, Renderer lampRend, Light lampLight, Transform rollDoor, string targetScene = "Phase1_GreyboxTest")
        {
            leverPivot = lever;
            statusLampRenderer = lampRend;
            statusLampLight = lampLight;
            bayRollUpDoor = rollDoor;
            sectorSceneName = targetScene;
            if (leverPivot != null) _leverBaseRot = leverPivot.localRotation;
            if (bayRollUpDoor != null) _doorClosedLocalPos = bayRollUpDoor.localPosition;
            SetLampColor(new Color(0.95f, 0.56f, 0.12f, 1f), 2.2f);
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (leverPivot != null) _leverBaseRot = leverPivot.localRotation;
            if (bayRollUpDoor != null) _doorClosedLocalPos = bayRollUpDoor.localPosition;
            EnsureAudio();
            SetLampColor(new Color(0.95f, 0.56f, 0.12f, 1f), 2.2f);
        }

        private void OnDestroy()
        {
            if (_clunkRevClip != null) Destroy(_clunkRevClip);
        }

        public bool CanInteract(PlayerContext ctx) => !_deploying;

        public void OnInteractStart(PlayerContext ctx) => _progressSec = 0f;

        public void OnInteractTick(PlayerContext ctx, float dt)
        {
            if (_deploying) return;
            _progressSec += dt;
            if (_progressSec >= holdDurationSec)
            {
                TriggerDeploy();
            }
        }

        public void OnInteractComplete(PlayerContext ctx)
        {
            if (!_deploying) TriggerDeploy();
        }

        public void OnInteractCancel(PlayerContext ctx)
        {
            if (!_deploying) _progressSec = 0f;
        }

        public void TriggerDeploy()
        {
            if (_deploying) return;
            if (ExternalDeployHandler != null)
            {
                ExternalDeployHandler();
                return;
            }

            ExecuteLocalDeploySequence();
        }

        public void ExecuteLocalDeploySequence()
        {
            if (_deploying) return;
            _deploying = true;
            _deployTimer = 0f;
            _progressSec = 0f;

            // Persist active customization AND carried/stowed gear before crossing into Phase1_GreyboxTest!
            if (LobbySessionState.ActiveSeed == 0)
            {
                LobbySessionState.ActiveSeed = (System.Environment.TickCount ^ UnityEngine.Random.Range(1, int.MaxValue)) & 0x7FFFFFFF;
                if (LobbySessionState.ActiveSeed == 0) LobbySessionState.ActiveSeed = 198601;
            }
            CharacterAppearanceState st = AppearancePersistence.Load();
            LobbySessionState.SelectedSeatIndex = st.stencilNumber;
            AppearancePersistence.Save(st);

            PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
            TruckCargoCrate crate = FindAnyObjectByType<TruckCargoCrate>();
            CargoCarryOverPersistence.SaveForDeploy(
                inv != null ? inv.GetHeldItemKinds() : null,
                crate != null ? crate.GetStowedKinds() : null);

            SetLampColor(new Color(0.22f, 0.92f, 0.36f, 1f), 3.4f);
            if (_sfxSource != null && _clunkRevClip != null)
            {
                _sfxSource.PlayOneShot(_clunkRevClip, 0.95f);
            }

            OnDeployTriggered?.Invoke();
            Debug.Log($"[KLAXON Lobby] Deploy triggered -> launching {ContractCycleState.FormatDestinationLabel(ContractCycleState.SelectedDestination)} (seed={LobbySessionState.ActiveSeed})!");
        }

        private void Update()
        {
            if (!_deploying) return;
            _deployTimer += Time.deltaTime;
            float u = Mathf.Clamp01(_deployTimer / 0.78f);

            if (leverPivot != null)
            {
                leverPivot.localRotation = _leverBaseRot * Quaternion.Euler(Mathf.Lerp(0f, 68f, Mathf.Clamp01(_deployTimer / 0.16f)), 0f, 0f);
            }

            if (bayRollUpDoor != null)
            {
                bayRollUpDoor.localPosition = _doorClosedLocalPos + Vector3.up * (u * 2.65f);
            }

            OnFadeAlphaChanged?.Invoke(Mathf.Clamp01((u - 0.15f) / 0.85f));
            if (_deployTimer >= 1.05f)
            {
                Time.timeScale = 1f;
                if (ExternalDeployHandler == null)
                {
                    SceneManager.LoadScene(sectorSceneName);
                }
            }
        }

        private void SetLampColor(Color c, float intensity)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            if (statusLampRenderer != null)
            {
                statusLampRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(EmissionColorId, c * intensity);
                statusLampRenderer.SetPropertyBlock(_mpb);
            }

            if (statusLampLight != null)
            {
                statusLampLight.color = c;
                statusLampLight.intensity = intensity * 2.2f;
            }
        }

        private void EnsureAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0.25f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.90f);
            float[] buf = new float[len];
            var rng = new System.Random(1984);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Heavy lever clunk (0..0.15s) + punchy diesel rev & faint brass horn chirp (0.18..0.85s)
                float clunk = t < 0.18f ? (Mathf.Sin(t * Mathf.PI * 2f * 74f) * Mathf.Exp(-t * 24f) + n * Mathf.Exp(-t * 55f) * 0.6f) : 0f;
                float rev = t >= 0.15f ? Mathf.Sin(t * Mathf.PI * 2f * (52f + (t - 0.15f) * 65f)) * Mathf.Clamp01((t - 0.15f) / 0.1f) * Mathf.Exp(-(t - 0.15f) * 2.2f) * 0.5f : 0f;
                float chirp = (t >= 0.28f && t <= 0.48f) ? (Mathf.Sin(t * Mathf.PI * 2f * 340f) * 0.22f + Mathf.Sin(t * Mathf.PI * 2f * 425f) * 0.18f) : 0f;
                buf[i] = Mathf.Clamp(clunk * 0.9f + rev + chirp, -1f, 1f);
            }

            _clunkRevClip = AudioClip.Create("Greybox_DeployLeverRev", len, 1, sr, false);
            _clunkRevClip.SetData(buf, 0);
        }
    }
}

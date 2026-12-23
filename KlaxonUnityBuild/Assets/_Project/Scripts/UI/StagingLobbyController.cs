using Klaxon.Core;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Coordinates StagingLobby runtime:
    /// - Pipes world-target prompts into minimal KlaxonHud
    /// - Updates diegetic Contract Manifest Board crew lamps (01..04)
    /// - Fades screen black smoothly during Deploy lever launch
    /// - Plays subtle ambient garage generator hum + ventilation hiss + idling truck diesel (ALL routed to KlaxonMixer!)
    /// </summary>
    public sealed class StagingLobbyController : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private KlaxonHudController hudController;
        [SerializeField] private LobbyDeployStation deployStation;
        [SerializeField] private CustomizationScreenController customizationScreen;
        [SerializeField] private QuartermasterShopController shopController;
        [SerializeField] private QuartermasterNPC quartermasterNpc;
        [SerializeField] private DriverDispatchController dispatchController;
        [SerializeField] private Klaxon.Containment.TruckDriverNPC driverNpc;
        [SerializeField] private PauseAndSummaryController pauseController;
        [SerializeField] private Renderer[] crewReadyLamps = new Renderer[4];
        [SerializeField] private TextMesh rublesBoardText;
        [SerializeField] private TextMesh manifestBoardText;
        [SerializeField] private Renderer deadlineLampRenderer;
        [SerializeField] private Light deadlineLampLight;
        [SerializeField] private UIDocument fadeDocument;

        private VisualElement _fadeCurtain;
        private AudioSource _generatorSource;
        private AudioSource _ventSource;
        private AudioClip _generatorClip;
        private AudioClip _ventClip;
        private MaterialPropertyBlock _mpb;

        public void SetReferences(
            GreyboxPlayerController p,
            KlaxonHudController hud,
            LobbyDeployStation deploy,
            CustomizationScreenController customUi,
            PauseAndSummaryController pauseUi,
            Renderer[] slotLamps,
            UIDocument fadeDoc = null,
            QuartermasterShopController shop = null,
            QuartermasterNPC npc = null,
            TextMesh walletText = null,
            TextMesh contractBoardText = null,
            Renderer deadlineLamp = null,
            Light deadlineLight = null)
        {
            player = p;
            hudController = hud;
            deployStation = deploy;
            customizationScreen = customUi;
            pauseController = pauseUi;
            crewReadyLamps = slotLamps;
            fadeDocument = fadeDoc;
            shopController = shop;
            quartermasterNpc = npc;
            rublesBoardText = walletText;
            manifestBoardText = contractBoardText;
            deadlineLampRenderer = deadlineLamp;
            deadlineLampLight = deadlineLight;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            EnsureAmbientAudio();
        }

        private void OnEnable()
        {
            if (deployStation != null) deployStation.OnFadeAlphaChanged += SetFadeAlpha;
            if (customizationScreen != null) customizationScreen.OnAppearanceChanged += HandleAppearanceChanged;
            if (quartermasterNpc != null) quartermasterNpc.OnBark += HandleQuartermasterBark;
            if (driverNpc != null) driverNpc.OnBark += HandleDriverBark;
            CrewWalletPersistence.OnBalanceChanged += RefreshRublesBoard;
            ContractCycleState.OnContractChanged += RefreshContractBoard;
        }

        private void OnDisable()
        {
            if (deployStation != null) deployStation.OnFadeAlphaChanged -= SetFadeAlpha;
            if (customizationScreen != null) customizationScreen.OnAppearanceChanged -= HandleAppearanceChanged;
            if (quartermasterNpc != null) quartermasterNpc.OnBark -= HandleQuartermasterBark;
            if (driverNpc != null) driverNpc.OnBark -= HandleDriverBark;
            CrewWalletPersistence.OnBalanceChanged -= RefreshRublesBoard;
            ContractCycleState.OnContractChanged -= RefreshContractBoard;
        }

        private void Start()
        {
            if (player == null) player = FindAnyObjectByType<GreyboxPlayerController>();
            if (hudController == null) hudController = FindAnyObjectByType<KlaxonHudController>();
            if (deployStation == null) deployStation = FindAnyObjectByType<LobbyDeployStation>();
            if (customizationScreen == null) customizationScreen = FindAnyObjectByType<CustomizationScreenController>();
            if (pauseController == null) pauseController = FindAnyObjectByType<PauseAndSummaryController>();
            if (shopController == null) shopController = FindAnyObjectByType<QuartermasterShopController>();
            if (quartermasterNpc == null) quartermasterNpc = FindAnyObjectByType<QuartermasterNPC>();
            if (dispatchController == null) dispatchController = FindAnyObjectByType<DriverDispatchController>();
            if (driverNpc == null) driverNpc = FindAnyObjectByType<Klaxon.Containment.TruckDriverNPC>();
            if (driverNpc != null)
            {
                driverNpc.OnBark -= HandleDriverBark;
                driverNpc.OnBark += HandleDriverBark;
            }
            if (quartermasterNpc != null)
            {
                quartermasterNpc.OnBark -= HandleQuartermasterBark;
                quartermasterNpc.OnBark += HandleQuartermasterBark;
            }

            RefreshRublesBoard(CrewWalletPersistence.Balance);
            RefreshContractBoard();

            string cycleBark = ContractCycleState.ConsumePendingQuartermasterBark();
            if (!string.IsNullOrEmpty(cycleBark) && quartermasterNpc != null)
            {
                quartermasterNpc.PlayNetworkReaction(cycleBark, ContractCycleState.LastOutcome == ContractOutcome.RunFailed ? 2 : 0);
            }

            // Build simple fullscreen fade overlay element on HUD root if no dedicated fade doc exists.
            if (fadeDocument != null && fadeDocument.rootVisualElement != null)
            {
                _fadeCurtain = fadeDocument.rootVisualElement.Q<VisualElement>("detonation-flash");
            }

            RefreshManifestLamps(AppearancePersistence.Load());
            player?.ApplyPersistedAppearance();
        }

        private void OnDestroy()
        {
            if (_generatorClip != null) Destroy(_generatorClip);
            if (_ventClip != null) Destroy(_ventClip);
        }

        private void HandleAppearanceChanged(CharacterAppearanceState state)
        {
            RefreshManifestLamps(state);
        }

        public void RefreshManifestLamps(CharacterAppearanceState activeLocal)
        {
            if (crewReadyLamps == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            int activeIdx = Mathf.Clamp(activeLocal.stencilNumber, 0, 3);
            for (int i = 0; i < crewReadyLamps.Length; i++)
            {
                Renderer r = crewReadyLamps[i];
                if (r == null) continue;
                bool active = i == activeIdx || i < LobbySessionState.ReadyPlayerCount;
                Color c = active ? new Color(0.24f, 0.90f, 0.38f, 1f) : new Color(0.45f, 0.32f, 0.12f, 1f);
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(EmissionColorId, c * (active ? 2.6f : 0.45f));
                r.SetPropertyBlock(_mpb);
            }
        }

        private void SetFadeAlpha(float alpha)
        {
            if (_fadeCurtain == null) return;
            _fadeCurtain.style.backgroundColor = Color.black;
            _fadeCurtain.style.opacity = Mathf.Clamp01(alpha);
            if (alpha > 0.01f) _fadeCurtain.RemoveFromClassList("hidden");
            else _fadeCurtain.AddToClassList("hidden");
        }

        private void HandleQuartermasterBark(string line)
        {
            hudController?.ShowBark($"QUARTERMASTER: \"{line}\"", 2.8f);
        }

        private void HandleDriverBark(string line)
        {
            hudController?.ShowBark($"DRIVER: \"{line}\"", 2.8f);
        }

        private void RefreshRublesBoard(int balance)
        {
            if (rublesBoardText != null)
            {
                rublesBoardText.text = $"RUBLES: {balance}₽";
            }

            RefreshContractBoard();
        }

        public void RefreshContractBoard()
        {
            if (manifestBoardText != null)
            {
                int cyc = ContractCycleState.CurrentCycle;
                int run = ContractCycleState.RunInCycle;
                int earned = ContractCycleState.QuotaEarned;
                int target = ContractCycleState.QuotaTarget;
                string mod = ContractCycleState.FormatModifierLabel(ContractCycleState.ActiveModifier);
                int wallet = CrewWalletPersistence.Balance;
                int rdy = Mathf.Max(1, LobbySessionState.ReadyPlayerCount);
                int tot = Mathf.Max(1, LobbySessionState.TotalConnectedPlayers);
                string left = ContractCycleState.FormatRunsRemainingLabel();

                manifestBoardText.text =
                    $"CYCLE {cyc:00}  |  RUN {run}/3  ({left})\n" +
                    $"QUOTA: {earned} / {target} ₽\n" +
                    $"MODIFIER: [{mod}]\n" +
                    $"WALLET: {wallet} ₽   |   CREW READY: {rdy}/{tot}";
            }
        }

        private void Update()
        {
            // Pulse amber/red deadline warning lamp urgently on Run 3/3 (FINAL RUN)!
            if (deadlineLampRenderer != null || deadlineLampLight != null)
            {
                bool finalRun = ContractCycleState.IsFinalRun;
                float pulse = finalRun ? (0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 4.8f))) : 0.10f;
                Color c = finalRun ? new Color(1.0f, 0.22f, 0.10f, 1f) : new Color(0.24f, 0.65f, 0.30f, 1f);
                if (deadlineLampRenderer != null)
                {
                    if (_mpb == null) _mpb = new MaterialPropertyBlock();
                    deadlineLampRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, c);
                    _mpb.SetColor(EmissionColorId, c * (finalRun ? pulse * 3.8f : 0.8f));
                    deadlineLampRenderer.SetPropertyBlock(_mpb);
                }

                if (deadlineLampLight != null)
                {
                    deadlineLampLight.color = c;
                    deadlineLampLight.intensity = finalRun ? pulse * 5.2f : 0.4f;
                    deadlineLampLight.shadows = LightShadows.None;
                }
            }

            if (hudController != null && player != null)
            {
                bool uiOpen = (customizationScreen != null && customizationScreen.IsOpen)
                    || (shopController != null && shopController.IsOpen)
                    || (dispatchController != null && dispatchController.IsOpen)
                    || (pauseController != null && pauseController.IsPaused);
                hudController.SetPrompt(uiOpen ? string.Empty : player.CurrentPrompt, uiOpen ? 0f : player.HoldProgressNormalized);
            }
        }

        private void EnsureAmbientAudio()
        {
            const int sr = 22050;
            var rng = new System.Random(1979);

            // Soft distant generator hum
            int gLen = sr * 2;
            float[] gBuf = new float[gLen];
            for (int i = 0; i < gLen; i++)
            {
                float t = i / (float)sr;
                float hum = Mathf.Sin(t * Mathf.PI * 2f * 50f) * 0.45f + Mathf.Sin(t * Mathf.PI * 2f * 100f) * 0.22f;
                float pulse = 0.85f + 0.15f * Mathf.Sin(t * Mathf.PI * 2f * 1.5f);
                gBuf[i] = Mathf.Clamp(hum * pulse * 0.28f, -1f, 1f);
            }

            _generatorClip = AudioClip.Create("Greybox_LobbyGeneratorHum", gLen, 1, sr, false);
            _generatorClip.SetData(gBuf, 0);

            _generatorSource = gameObject.AddComponent<AudioSource>();
            _generatorSource.clip = _generatorClip;
            _generatorSource.loop = true;
            _generatorSource.volume = 0.28f;
            _generatorSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_generatorSource, KlaxonAudioChannel.Ambient);
            _generatorSource.Play();

            // Faint ventilation hiss
            int vLen = sr * 2;
            float[] vBuf = new float[vLen];
            float lp = 0f;
            for (int i = 0; i < vLen; i++)
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.12f);
                vBuf[i] = Mathf.Clamp((n - lp) * 0.08f, -1f, 1f);
            }

            _ventClip = AudioClip.Create("Greybox_LobbyVentHiss", vLen, 1, sr, false);
            _ventClip.SetData(vBuf, 0);

            _ventSource = gameObject.AddComponent<AudioSource>();
            _ventSource.clip = _ventClip;
            _ventSource.loop = true;
            _ventSource.volume = 0.22f;
            _ventSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_ventSource, KlaxonAudioChannel.Ambient);
            _ventSource.Play();
        }
    }
}

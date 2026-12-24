using Klaxon.AI;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Player;
using Klaxon.Settings;
using Klaxon.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Klaxon.UI
{
    public enum DetonationStage
    {
        None,
        Stage1_Runaway,
        Stage2_Flash,
        Stage3_ChamberCut,
        Stage4_Debrief
    }

    /// <summary>
    /// Coordinates the 100% enclosed, camera-locked Soviet Bomb Detonation / Mission Failure ending:
    /// - Beat 1 (0.0s - 1.4s): Input locked, violent trauma shake + 0.06s hit-stop, incandescent amber/white Bloom
    ///   flash + shockwave sub-bass thump transitioning into muffled tinnitus low-pass filter sweep.
    /// - Beat 2 (1.4s - 4.2s): Hard cut into a permanently sealed 6-sided double-walled concrete DetonationChamber
    ///   (off-map at y=-90, CameraClearFlags.SolidColor #0d0c0b, skybox cleared) with scorched bulkhead, bent rebar,
    ///   flickering crimson strobe beacon, falling concrete ash/dust (saved URP CorditeSmoke/DustPuff), spark pops
    ///   (saved URP ImpactSparks), and slow handheld CCTV settle + concrete creak/Geiger ambience.
    ///   ZERO Unity Editor void, ZERO blue-grey skybox, ZERO unloaded floor on any frame or aspect ratio.
    /// - Beat 3 (2.6s+): Diegetic UI Toolkit Failure Tribunal ("SIGNAL LOST // OBJECT LOST" / "MISSION FAILED").
    /// </summary>
    public sealed class DetonationSequenceController : MonoBehaviour
    {
        private static readonly Color ChamberAshClearColor = new Color(13f / 255f, 12f / 255f, 11f / 255f, 1f); // #0d0c0b warm dark ash

        [Header("Scene References")]
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private GreyboxPlayerController playerController;
        [SerializeField] private PauseAndSummaryController pauseAndSummary;
        [SerializeField] private SovietTruckIntro truckIntro;
        [SerializeField] private BlastDoorBulkhead entryBlastDoor;
        [SerializeField] private BunkerAtmosphereController atmosphere;
        [SerializeField] private Camera replayCamera;
        [SerializeField] private KlaxonHudController hudController;
        [SerializeField] private GeigerHunterAI hunterAI;

        [Header("Timings")]
        [SerializeField] private float flashBeatDurationSec = 1.40f;
        [SerializeField] private float debriefRevealTimeSec = 2.60f;
        [SerializeField] private int sectorRublesAtRisk = 350;

        private IVoiceSystem _voiceSystem = new NullVoiceSystem();
        private DetonationStage _stage = DetonationStage.None;
        private float _stageTimer;
        private float _elapsedSinceDetonation;
        private float _peakHeatPct;
        private float _runStartTime;
        private bool _debriefShown;
        private string _failureCause = "THERMAL RUNAWAY";

        // Sealed 6-sided double-walled post-blast concrete chamber (zero skybox/void leaks at 120° FOV / 21:9!)
        private GameObject _chamberRoot;
        private Light _chamberStrobeLight;
        private Renderer _chamberStrobeLens;
        private ParticleSystem _chamberAshPs;
        private ParticleSystem _chamberSparkPs;
        private Light _flashPointLight;
        private Material _savedOriginalSkybox;
        private bool _skyboxOverridden;
        private float _sparkPopTimer;

        private AudioSource _whineSource;
        private AudioSource _blastSource;
        private AudioSource _chamberAmbSource;
        private AudioLowPassFilter _tinnitusLpf;
        private AudioClip _whineClip;
        private AudioClip _boomTinnitusClip;
        private AudioClip _chamberCreakLoopClip;

        public DetonationStage CurrentStage => _stage;
        public bool IsDetonationChamberActive => _chamberRoot != null && _chamberRoot.activeSelf;
        public GameObject DetonationChamberRoot => _chamberRoot;
        public Camera ReplayCamera => replayCamera;
        public bool IsTinnitusFilterActive => _tinnitusLpf != null && _tinnitusLpf.enabled;

        private void Awake()
        {
            _runStartTime = Time.time;
            if (bombDolly == null) bombDolly = FindAnyObjectByType<BombDollyController>();
            if (playerController == null) playerController = FindAnyObjectByType<GreyboxPlayerController>();
            if (pauseAndSummary == null) pauseAndSummary = FindAnyObjectByType<PauseAndSummaryController>();
            if (truckIntro == null) truckIntro = FindAnyObjectByType<SovietTruckIntro>();
            if (entryBlastDoor == null) entryBlastDoor = FindAnyObjectByType<BlastDoorBulkhead>();
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
            if (hudController == null) hudController = FindAnyObjectByType<KlaxonHudController>();
            if (hunterAI == null) hunterAI = FindAnyObjectByType<GeigerHunterAI>();

            EnsureDetonationChamber();
            EnsureReplayCamera();
            EnsureProceduralAudio();
        }

        private void OnEnable()
        {
            if (bombDolly != null)
            {
                bombDolly.OnBombRunaway += HandleBombRunaway;
                bombDolly.OnBombDetonated += HandleBombDetonated;
                bombDolly.OnWallScrape += HandleWallScrape;
            }

            if (truckIntro != null)
            {
                truckIntro.OnPlayerAnchorStateChanged += HandleTruckAnchorChanged;
                truckIntro.OnSeatedStateChanged += HandleTruckSeatedChanged;
            }

            if (pauseAndSummary != null)
            {
                pauseAndSummary.SetCustomRetryHandler(ResetSectorState);
            }
        }

        private void OnDisable()
        {
            if (bombDolly != null)
            {
                bombDolly.OnBombRunaway -= HandleBombRunaway;
                bombDolly.OnBombDetonated -= HandleBombDetonated;
                bombDolly.OnWallScrape -= HandleWallScrape;
            }

            if (truckIntro != null)
            {
                truckIntro.OnPlayerAnchorStateChanged -= HandleTruckAnchorChanged;
                truckIntro.OnSeatedStateChanged -= HandleTruckSeatedChanged;
            }

            RestoreSkyboxIfNeeded();
        }

        private void OnDestroy()
        {
            RestoreSkyboxIfNeeded();
            if (_whineClip != null) Destroy(_whineClip);
            if (_boomTinnitusClip != null) Destroy(_boomTinnitusClip);
            if (_chamberCreakLoopClip != null) Destroy(_chamberCreakLoopClip);
        }

        public void SetReferences(
            BombDollyController dolly,
            GreyboxPlayerController player,
            PauseAndSummaryController pauseUi,
            SovietTruckIntro truck,
            BlastDoorBulkhead door,
            BunkerAtmosphereController atmos,
            Camera replayCam = null)
        {
            bombDolly = dolly;
            playerController = player;
            pauseAndSummary = pauseUi;
            truckIntro = truck;
            entryBlastDoor = door;
            atmosphere = atmos;
            if (replayCam != null) replayCamera = replayCam;
        }

        public void BindVoiceSystem(IVoiceSystem voice)
        {
            if (voice != null) _voiceSystem = voice;
        }

        /// <summary>
        /// Programmatic trigger used by automated PlayMode validation (Phase 8) &amp; dev cheats.
        /// Immediately starts the enclosed detonation ending sequence.
        /// </summary>
        public void TriggerDetonationSequenceNow(string cause = "CORE OVERHEAT / THERMAL RUNAWAY", bool skipToChamber = false)
        {
            _failureCause = string.IsNullOrEmpty(cause) ? "THERMAL RUNAWAY" : cause;
            _peakHeatPct = bombDolly != null ? Mathf.Max(100f, bombDolly.HeatPct) : 100f;
            BeginDetonationBeat1();
            if (skipToChamber)
            {
                _elapsedSinceDetonation = flashBeatDurationSec + 0.05f;
                EnterSealedDetonationChamber();
                ShowFailureTribunalCard();
            }
        }

        private void HandleTruckSeatedChanged(bool seated, float baseYawDeg)
        {
            if (playerController != null)
            {
                playerController.SetSeatedRideMode(seated, baseYawDeg, 0.014f);
            }
        }

        private void HandleTruckAnchorChanged(bool anchored)
        {
            if (playerController != null && !anchored)
            {
                playerController.SetExternalMovementLock(false);
            }

            if (pauseAndSummary != null)
            {
                pauseAndSummary.SetIntroSkipBannerVisible(anchored, "ARRIVAL  |  [TAB] SKIP");
            }
        }

        private void HandleWallScrape(float _)
        {
            atmosphere?.TriggerImpactAberrationPulse(0.65f);
        }

        private void HandleBombRunaway()
        {
            if (_stage != DetonationStage.None) return;
            _stage = DetonationStage.Stage1_Runaway;
            _stageTimer = 0f;
            _peakHeatPct = bombDolly != null ? bombDolly.HeatPct : 100f;
            _failureCause = bombDolly != null ? bombDolly.LastFailureCause : "THERMAL RUNAWAY";

            if (_whineSource != null && _whineClip != null)
            {
                _whineSource.pitch = 0.72f;
                _whineSource.volume = 0.55f;
                _whineSource.Play();
            }

            TraumaCamera.AddTrauma(0.55f);
        }

        private void HandleBombDetonated()
        {
            if (_stage == DetonationStage.Stage2_Flash || _stage == DetonationStage.Stage3_ChamberCut || _stage == DetonationStage.Stage4_Debrief)
            {
                return;
            }

            _peakHeatPct = Mathf.Max(_peakHeatPct, bombDolly != null ? bombDolly.HeatPct : 100f);
            _failureCause = bombDolly != null ? bombDolly.LastFailureCause : _failureCause;
            BeginDetonationBeat1();
        }

        private void BeginDetonationBeat1()
        {
            _stage = DetonationStage.Stage2_Flash;
            _stageTimer = 0f;
            _elapsedSinceDetonation = 0f;
            _debriefShown = false;

            // Lock player input & freeze free-look drift immediately
            if (playerController != null)
            {
                playerController.SetExternalMovementLock(true);
                playerController.TriggerVisualHitStop(0.060f, -4.5f);
            }

            // Close-in warm incandescent Bloom flash + trauma shake (NO skybox exposure!)
            Vector3 origin = bombDolly != null ? bombDolly.transform.position + Vector3.up * 0.8f : Vector3.zero;
            if (_flashPointLight != null)
            {
                _flashPointLight.transform.position = origin + Vector3.up * 1.1f;
                _flashPointLight.intensity = 165f;
                _flashPointLight.enabled = true;
            }

            pauseAndSummary?.TriggerDetonationFlash(1.35f);
            TraumaCamera.AddTrauma(1.0f);

            // Silence world loops & activate muffled tinnitus low-pass sweep on KlaxonMixer.mixer
            if (_whineSource != null) _whineSource.Stop();
            bombDolly?.SilenceAudioForDetonation(true);
            truckIntro?.SilenceAudioForDetonation(true);
            _voiceSystem?.SetDetonationMute(true);

            if (_tinnitusLpf != null)
            {
                _tinnitusLpf.enabled = true;
                _tinnitusLpf.cutoffFrequency = 1100f;
            }

            if (_blastSource != null && _boomTinnitusClip != null)
            {
                _blastSource.PlayOneShot(_boomTinnitusClip, 0.94f);
            }

            atmosphere?.SetAct3AlertWeight(1.0f);
            atmosphere?.TriggerImpactAberrationPulse(1.0f);
        }

        private void EnterSealedDetonationChamber()
        {
            _stage = DetonationStage.Stage3_ChamberCut;
            _stageTimer = 0f;

            if (_flashPointLight != null) _flashPointLight.enabled = false;
            EnsureDetonationChamber();
            EnsureReplayCamera();

            // Lock skybox off & force SolidColor #0d0c0b so ZERO skybox/void can EVER appear!
            if (!_skyboxOverridden)
            {
                _savedOriginalSkybox = RenderSettings.skybox;
                _skyboxOverridden = true;
            }
            RenderSettings.skybox = null;

            if (_chamberRoot != null)
            {
                _chamberRoot.SetActive(true);
            }

            if (replayCamera != null)
            {
                replayCamera.clearFlags = CameraClearFlags.SolidColor;
                replayCamera.backgroundColor = ChamberAshClearColor;
                replayCamera.fieldOfView = 56f;
                replayCamera.transform.position = _chamberRoot.transform.TransformPoint(new Vector3(-1.35f, 1.85f, -2.55f));
                replayCamera.transform.LookAt(_chamberRoot.transform.TransformPoint(new Vector3(0.25f, 1.35f, 1.80f)));
                replayCamera.enabled = true;
            }

            if (playerController != null)
            {
                playerController.SetExternalCameraOverride(true);
            }

            if (_chamberAshPs != null) _chamberAshPs.Play();
            if (_chamberSparkPs != null) _chamberSparkPs.Emit(14);
            _sparkPopTimer = 0.8f;

            if (_chamberAmbSource != null && _chamberCreakLoopClip != null && !_chamberAmbSource.isPlaying)
            {
                _chamberAmbSource.Play();
            }
        }

        private void ShowFailureTribunalCard()
        {
            if (_debriefShown) return;
            _debriefShown = true;
            _stage = DetonationStage.Stage4_Debrief;

            float survivedSec = Mathf.Max(0f, Time.time - _runStartTime);
            ProceduralBunkerRuntimeBuilder bunkerBuilder = FindAnyObjectByType<ProceduralBunkerRuntimeBuilder>();
            int seed = bunkerBuilder != null && bunkerBuilder.CurrentSeed != 0 ? bunkerBuilder.CurrentSeed : LobbySessionState.ActiveSeed;

            SectorLoopController loop = FindAnyObjectByType<SectorLoopController>();
            if (loop != null)
            {
                string detail =
                    $"{_failureCause} | PEAK HEAT {_peakHeatPct:0.0}%\n" +
                    $"TIME SURVIVED: {survivedSec:0.0}s  |  SEED: {seed}";
                loop.NotifyExternalRunFailure(bombDetonated: true, crewLost: false, detail);
            }
            else
            {
                string body =
                    $"REASON: {_failureCause}\n" +
                    $"PEAK CORE HEAT: {_peakHeatPct:0.0}%  |  SURVIVED: {survivedSec:0.0}s\n" +
                    $"QUOTA: {ContractCycleState.QuotaEarned} / {ContractCycleState.QuotaTarget} ₽  |  SEED: {seed}\n" +
                    $"CONTRACT LOSS: -{sectorRublesAtRisk} ₽";
                pauseAndSummary?.ShowSummary(
                    "SIGNAL LOST // OBJECT LOST",
                    body,
                    isDetonation: true,
                    primaryBtnLabel: "GARAGE",
                    stampText: "MISSION FAILED");
            }
        }

        private void RestoreSkyboxIfNeeded()
        {
            if (_skyboxOverridden)
            {
                RenderSettings.skybox = _savedOriginalSkybox;
                _skyboxOverridden = false;
            }
        }

        public void ResetSectorState()
        {
            _stage = DetonationStage.None;
            _stageTimer = 0f;
            _elapsedSinceDetonation = 0f;
            _debriefShown = false;
            _runStartTime = Time.time;
            _peakHeatPct = GameConstants.BOMB_HEAT_START;

            RestoreSkyboxIfNeeded();
            if (_whineSource != null) _whineSource.Stop();
            if (_blastSource != null) _blastSource.Stop();
            if (_chamberAmbSource != null) _chamberAmbSource.Stop();
            if (_tinnitusLpf != null) _tinnitusLpf.enabled = false;
            if (_flashPointLight != null) _flashPointLight.enabled = false;
            if (_chamberAshPs != null) _chamberAshPs.Stop();
            if (_chamberRoot != null) _chamberRoot.SetActive(false);
            if (replayCamera != null) replayCamera.enabled = false;

            _voiceSystem?.SetDetonationMute(false);
            atmosphere?.ResetAtmosphere();
            pauseAndSummary?.HideSummary();
            pauseAndSummary?.SetIntroSkipBannerVisible(false);

            if (entryBlastDoor != null) entryBlastDoor.ResetDoor();
            if (hunterAI != null) hunterAI.ResetToDormant();

            var fixtures = FindObjectsByType<BunkerLightFixture>();
            for (int i = 0; i < fixtures.Length; i++) fixtures[i]?.ResetFixture();

            var emSys = FindAnyObjectByType<EmergencyKlaxonSystem>();
            emSys?.ResetEmergency();

            var swingDoors = FindObjectsByType<SpringDoubleDoor>();
            for (int i = 0; i < swingDoors.Length; i++) swingDoors[i]?.ResetClosed();

            if (bombDolly != null)
            {
                bombDolly.SilenceAudioForDetonation(false);
                bombDolly.ResetDolly();
            }

            if (truckIntro != null)
            {
                truckIntro.SilenceAudioForDetonation(false);
                truckIntro.CompleteImmediately();
            }

            if (playerController != null)
            {
                playerController.ResetPlayerVisualAndLook();
                if (truckIntro != null && truckIntro.PlayerBedAnchor != null)
                {
                    playerController.TeleportPlayer(truckIntro.PlayerBedAnchor.position, 0f);
                }
                else
                {
                    playerController.TeleportPlayer(new Vector3(0f, 0.05f, -2.6f), 0f);
                }

                playerController.SetCursorUnlockedByUi(false);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (truckIntro != null && truckIntro.IsPlayingIntro && Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
            {
                truckIntro.SkipIntro();
            }

            if (atmosphere != null && bombDolly != null && _stage == DetonationStage.None)
            {
                atmosphere.SetHeatLevel(bombDolly.HeatPct);
            }

            if (hudController != null && playerController != null)
            {
                hudController.SetVisorSteamHaze(playerController.VisorSteamHaze01);
            }

            if (_stage == DetonationStage.Stage1_Runaway)
            {
                _stageTimer += dt;
                float u = Mathf.Clamp01(_stageTimer / Mathf.Max(0.5f, GameConstants.RUNAWAY_FUSE_SEC));
                if (_whineSource != null)
                {
                    _whineSource.pitch = Mathf.Lerp(0.72f, 2.35f, u * u);
                    _whineSource.volume = Mathf.Lerp(0.35f, 0.85f, u);
                }

                atmosphere?.SetAct3AlertWeight(Mathf.Lerp(0.35f, 1.0f, u));
                atmosphere?.TriggerImpactAberrationPulse(Mathf.Lerp(0.15f, 0.55f, u));
                playerController?.ApplyExternalShake(Mathf.Lerp(0.03f, 0.22f, u), 0.14f);
                if (bombDolly != null) _peakHeatPct = Mathf.Max(_peakHeatPct, bombDolly.HeatPct);
            }
            else if (_stage == DetonationStage.Stage2_Flash)
            {
                _stageTimer += dt;
                _elapsedSinceDetonation += dt;
                float u = Mathf.Clamp01(_stageTimer / Mathf.Max(0.2f, flashBeatDurationSec));
                if (_flashPointLight != null)
                {
                    _flashPointLight.intensity = Mathf.Lerp(165f, 0f, u * u);
                }

                if (_tinnitusLpf != null)
                {
                    _tinnitusLpf.cutoffFrequency = Mathf.Lerp(1400f, 620f, u);
                }

                if (_stageTimer >= flashBeatDurationSec)
                {
                    EnterSealedDetonationChamber();
                }
            }
            else if (_stage == DetonationStage.Stage3_ChamberCut || _stage == DetonationStage.Stage4_Debrief)
            {
                _stageTimer += dt;
                _elapsedSinceDetonation += dt;

                // Flickering red emergency strobe inside the sealed concrete chamber
                if (_chamberStrobeLight != null)
                {
                    float pulse = 0.25f + 0.75f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f), 2.5f);
                    float stutter = Mathf.PerlinNoise(Time.unscaledTime * 11f, 0.7f) > 0.22f ? 1f : 0.35f;
                    _chamberStrobeLight.intensity = 16.0f * pulse * stutter;
                }

                // Slow cracked-CCTV handheld camera settle inside the enclosed blast chamber (strictly inside walls!)
                if (replayCamera != null && _chamberRoot != null)
                {
                    float swayX = Mathf.Sin(Time.unscaledTime * 0.42f) * 0.14f;
                    float swayY = Mathf.Cos(Time.unscaledTime * 0.31f) * 0.06f;
                    replayCamera.transform.position = _chamberRoot.transform.TransformPoint(new Vector3(-1.35f + swayX, 1.82f + swayY, -2.50f));
                    Vector3 aimPt = _chamberRoot.transform.TransformPoint(new Vector3(0.20f, 1.25f, 1.95f));
                    replayCamera.transform.LookAt(aimPt);
                    replayCamera.transform.Rotate(0f, 0f, -3.2f + Mathf.Sin(Time.unscaledTime * 0.55f) * 0.8f); // crooked CCTV bracket tilt!
                }

                // Periodic electrical spark pops off bent overhead conduits
                _sparkPopTimer -= dt;
                if (_sparkPopTimer <= 0f)
                {
                    _sparkPopTimer = Random.Range(1.4f, 3.2f);
                    if (_chamberSparkPs != null) _chamberSparkPs.Emit(Random.Range(8, 18));
                }

                if (!_debriefShown && _elapsedSinceDetonation >= debriefRevealTimeSec)
                {
                    ShowFailureTribunalCard();
                }
            }
        }

        private void EnsureReplayCamera()
        {
            if (replayCamera == null)
            {
                GameObject go = new GameObject("DetonationChamberCCTV");
                go.transform.SetParent(transform, false);
                replayCamera = go.AddComponent<Camera>();
                var urp = go.AddComponent<UniversalAdditionalCameraData>();
                urp.renderPostProcessing = true;
            }

            replayCamera.enabled = false;
            replayCamera.clearFlags = CameraClearFlags.SolidColor;
            replayCamera.backgroundColor = ChamberAshClearColor;
            replayCamera.nearClipPlane = 0.08f;
            replayCamera.farClipPlane = 30f;
            replayCamera.fieldOfView = 56f;
            replayCamera.allowHDR = true;
        }

        /// <summary>
        /// Builds the permanently sealed 6-sided double-walled concrete DetonationChamber off-map at (0, -90, 0).
        /// Guaranteed opaque from every angle up to 120° FOV / 21:9 aspect ratio with saved URP VFX materials.
        /// </summary>
        private void EnsureDetonationChamber()
        {
            if (_chamberRoot != null) return;

            _chamberRoot = new GameObject("DetonationChamber_Sealed");
            _chamberRoot.transform.SetParent(transform, false);
            _chamberRoot.transform.position = new Vector3(0f, -90f, 0f);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material scorchedMat = MakeChamberMat(lit, "Chamber_ScorchedConcrete", new Color(0.11f, 0.105f, 0.10f, 1f), 0.06f, 0.18f);
            Material darkOuterMat = MakeChamberMat(lit, "Chamber_OuterSeal", new Color(0.055f, 0.052f, 0.050f, 1f), 0.04f, 0.10f);
            Material rebarMat = MakeChamberMat(lit, "Chamber_BentSteel", new Color(0.16f, 0.14f, 0.13f, 1f), 0.72f, 0.34f);
            Material redLensMat = MakeChamberMat(lit, "Chamber_StrobeLens", new Color(0.96f, 0.16f, 0.10f, 1f), 0.10f, 0.75f);
            redLensMat.EnableKeyword("_EMISSION");
            redLensMat.SetColor("_EmissionColor", new Color(1.0f, 0.14f, 0.08f, 1f) * 3.8f);

            Transform r = _chamberRoot.transform;

            // Inner sealed concrete shell (6.4m W x 3.2m H x 7.6m D)
            ChamberBox("Inner_Floor", r, new Vector3(0f, -0.25f, 0f), new Vector3(7.0f, 0.50f, 8.2f), scorchedMat);
            ChamberBox("Inner_Ceil", r, new Vector3(0f, 3.45f, 0f), new Vector3(7.0f, 0.50f, 8.2f), scorchedMat);
            ChamberBox("Inner_WallFront", r, new Vector3(0f, 1.60f, +3.85f), new Vector3(7.0f, 3.8f, 0.50f), scorchedMat);
            ChamberBox("Inner_WallBack", r, new Vector3(0f, 1.60f, -3.85f), new Vector3(7.0f, 3.8f, 0.50f), scorchedMat);
            ChamberBox("Inner_WallLeft", r, new Vector3(-3.25f, 1.60f, 0f), new Vector3(0.50f, 3.8f, 8.2f), scorchedMat);
            ChamberBox("Inner_WallRight", r, new Vector3(+3.25f, 1.60f, 0f), new Vector3(0.50f, 3.8f, 8.2f), scorchedMat);

            // Outer backup double-wall shell (eliminates ANY possible seam crack at extreme FOVs!)
            ChamberBox("Outer_Floor", r, new Vector3(0f, -0.65f, 0f), new Vector3(8.2f, 0.40f, 9.4f), darkOuterMat);
            ChamberBox("Outer_Ceil", r, new Vector3(0f, 3.85f, 0f), new Vector3(8.2f, 0.40f, 9.4f), darkOuterMat);
            ChamberBox("Outer_Front", r, new Vector3(0f, 1.60f, +4.45f), new Vector3(8.2f, 4.8f, 0.40f), darkOuterMat);
            ChamberBox("Outer_Back", r, new Vector3(0f, 1.60f, -4.45f), new Vector3(8.2f, 4.8f, 0.40f), darkOuterMat);
            ChamberBox("Outer_Left", r, new Vector3(-3.85f, 1.60f, 0f), new Vector3(0.40f, 4.8f, 9.4f), darkOuterMat);
            ChamberBox("Outer_Right", r, new Vector3(+3.85f, 1.60f, 0f), new Vector3(0.40f, 4.8f, 9.4f), darkOuterMat);

            // Scorched blast bulkhead silhouette, concrete rubble chunks & twisted overhead steel rebar/pipes!
            ChamberBox("BlastBulkhead_Plate", r, new Vector3(0.15f, 1.35f, 3.35f), new Vector3(3.40f, 2.55f, 0.24f), rebarMat, Quaternion.Euler(4f, -3f, 2.5f));
            ChamberBox("Bulkhead_RibA", r, new Vector3(0.15f, 2.15f, 3.18f), new Vector3(3.25f, 0.16f, 0.14f), rebarMat, Quaternion.Euler(4f, -3f, 2.5f));
            ChamberBox("Bulkhead_RibB", r, new Vector3(0.15f, 0.65f, 3.18f), new Vector3(3.25f, 0.16f, 0.14f), rebarMat, Quaternion.Euler(4f, -3f, 2.5f));
            ChamberBox("BentRebar_1", r, new Vector3(-1.15f, 2.25f, 1.85f), new Vector3(0.08f, 1.85f, 0.08f), rebarMat, Quaternion.Euler(28f, 15f, -34f));
            ChamberBox("BentRebar_2", r, new Vector3(1.25f, 1.95f, 2.15f), new Vector3(0.10f, 2.10f, 0.10f), rebarMat, Quaternion.Euler(-22f, -18f, 42f));
            ChamberBox("TwistedPipe", r, new Vector3(-0.35f, 2.68f, 0.95f), new Vector3(2.90f, 0.14f, 0.14f), rebarMat, Quaternion.Euler(8f, 14f, -12f));
            ChamberBox("RubbleChunk_A", r, new Vector3(-0.85f, 0.24f, 1.90f), new Vector3(0.75f, 0.44f, 0.62f), scorchedMat, Quaternion.Euler(12f, 26f, -8f));
            ChamberBox("RubbleChunk_B", r, new Vector3(1.10f, 0.18f, 1.45f), new Vector3(0.60f, 0.32f, 0.72f), scorchedMat, Quaternion.Euler(-9f, -34f, 14f));
            ChamberBox("RubbleChunk_C", r, new Vector3(0.25f, 0.14f, 0.75f), new Vector3(0.48f, 0.24f, 0.42f), rebarMat, Quaternion.Euler(6f, 44f, -18f));

            // Flickering crimson emergency strobe beacon (LightShadows.None -> zero shadow atlas impact!)
            GameObject lensObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(lensObj.GetComponent<Collider>());
            lensObj.name = "Chamber_StrobeDome";
            lensObj.transform.SetParent(r, false);
            lensObj.transform.localPosition = new Vector3(1.55f, 2.78f, 2.95f);
            lensObj.transform.localScale = new Vector3(0.24f, 0.20f, 0.24f);
            _chamberStrobeLens = lensObj.GetComponent<Renderer>();
            _chamberStrobeLens.sharedMaterial = redLensMat;

            GameObject strobeGo = new GameObject("Chamber_RedStrobeLight");
            strobeGo.transform.SetParent(r, false);
            strobeGo.transform.localPosition = new Vector3(1.25f, 2.45f, 2.35f);
            _chamberStrobeLight = strobeGo.AddComponent<Light>();
            _chamberStrobeLight.type = LightType.Point;
            _chamberStrobeLight.color = new Color(1.0f, 0.20f, 0.12f, 1f);
            _chamberStrobeLight.range = 10.5f;
            _chamberStrobeLight.intensity = 14.0f;
            _chamberStrobeLight.shadows = LightShadows.None;

            // Soft warm ash fill light so scorched concrete reads cleanly (never pure #000000!)
            GameObject fillGo = new GameObject("Chamber_AshFillLight");
            fillGo.transform.SetParent(r, false);
            fillGo.transform.localPosition = new Vector3(-1.10f, 2.15f, -0.45f);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.54f, 0.44f, 0.36f, 1f);
            fill.range = 9.5f;
            fill.intensity = 3.8f;
            fill.shadows = LightShadows.None;

            // Dense falling concrete ash / dust particles (uses saved URP DustPuff material!)
            GameObject ashGo = new GameObject("Chamber_FallingAshParticles");
            ashGo.transform.SetParent(r, false);
            ashGo.transform.localPosition = new Vector3(0f, 3.05f, 0.65f);
            _chamberAshPs = ashGo.AddComponent<ParticleSystem>();
            var am = _chamberAshPs.main;
            am.playOnAwake = false; am.loop = true; am.maxParticles = 96;
            am.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            am.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            am.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.24f);
            am.gravityModifier = 0.18f;
            am.startColor = new Color(0.68f, 0.62f, 0.56f, 0.36f);
            var ae = _chamberAshPs.emission; ae.rateOverTime = 24f;
            var ashShape = _chamberAshPs.shape; ashShape.shapeType = ParticleSystemShapeType.Box; ashShape.scale = new Vector3(4.8f, 0.2f, 5.2f);
            if (KlaxonVfxMaterials.DustPuff != null) ashGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.DustPuff;

            // Periodic electrical spark pops off bent pipe (uses saved URP ImpactSparks material!)
            GameObject spGo = new GameObject("Chamber_ElectricalSparkPops");
            spGo.transform.SetParent(r, false);
            spGo.transform.localPosition = new Vector3(-0.35f, 2.55f, 1.05f);
            _chamberSparkPs = spGo.AddComponent<ParticleSystem>();
            var sm = _chamberSparkPs.main;
            sm.playOnAwake = false; sm.loop = false; sm.maxParticles = 40;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4.4f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
            sm.gravityModifier = 1.15f;
            sm.startColor = new Color(2.6f, 1.7f, 0.6f, 1f);
            var se = _chamberSparkPs.emission; se.rateOverTime = 0f;
            if (KlaxonVfxMaterials.ImpactSparks != null) spGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.ImpactSparks;

            // Close-in incandescent flash light (world space Beat 1)
            GameObject lGo = new GameObject("Detonation_FlashPointLight");
            lGo.transform.SetParent(transform, false);
            _flashPointLight = lGo.AddComponent<Light>();
            _flashPointLight.type = LightType.Point;
            _flashPointLight.color = new Color(1f, 0.84f, 0.54f, 1f);
            _flashPointLight.range = 48f;
            _flashPointLight.intensity = 0f;
            _flashPointLight.shadows = LightShadows.None;
            _flashPointLight.enabled = false;

            _chamberRoot.SetActive(false);
        }

        private static GameObject ChamberBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion rot = default)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot == default ? Quaternion.identity : rot;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Material MakeChamberMat(Shader sh, string name, Color col, float met, float smooth)
        {
            Material m = new Material(sh) { name = name };
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Metallic", met);
            m.SetFloat("_Smoothness", smooth);
            return m;
        }

        private void EnsureProceduralAudio()
        {
            _whineSource = gameObject.AddComponent<AudioSource>();
            _whineSource.loop = true;
            _whineSource.playOnAwake = false;
            _whineSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_whineSource, KlaxonAudioChannel.Siren);

            _blastSource = gameObject.AddComponent<AudioSource>();
            _blastSource.loop = false;
            _blastSource.playOnAwake = false;
            _blastSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_blastSource, KlaxonAudioChannel.SFX);

            _tinnitusLpf = gameObject.AddComponent<AudioLowPassFilter>();
            _tinnitusLpf.cutoffFrequency = 1100f;
            _tinnitusLpf.enabled = false;

            GameObject ambGo = new GameObject("DetonationChamberAmbience");
            ambGo.transform.SetParent(transform, false);
            _chamberAmbSource = ambGo.AddComponent<AudioSource>();
            _chamberAmbSource.loop = true;
            _chamberAmbSource.playOnAwake = false;
            _chamberAmbSource.spatialBlend = 0f;
            _chamberAmbSource.volume = 0.62f;
            KlaxonAudioGroups.Route(_chamberAmbSource, KlaxonAudioChannel.Ambient);

            const int sr = 22050;

            int wLen = sr;
            float[] w = new float[wLen];
            for (int i = 0; i < wLen; i++)
            {
                float t = i / (float)sr;
                w[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 260f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 523f) * 0.3f) * 0.6f, -1f, 1f);
            }
            _whineClip = AudioClip.Create("Greybox_RunawayWhine", wLen, 1, sr, false);
            _whineClip.SetData(w, 0);
            _whineSource.clip = _whineClip;

            int bLen = (int)(sr * 4.2f);
            float[] b = new float[bLen];
            var rng = new System.Random(9001);
            float lp = 0f;
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.045f);
                float boom = (lp * 1.45f + Mathf.Sin(t * Mathf.PI * 2f * 40f) * 0.72f) * Mathf.Exp(-t * 1.25f);
                float ring = Mathf.Sin(t * Mathf.PI * 2f * 3520f) * Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 0.50f) * 0.18f;
                b[i] = Mathf.Clamp(boom + ring, -1f, 1f);
            }
            _boomTinnitusClip = AudioClip.Create("Greybox_DetonationBoomAndRing", bLen, 1, sr, false);
            _boomTinnitusClip.SetData(b, 0);

            // Looping sealed-chamber ambience: muffled concrete creak + distant klaxon groan + Geiger clicks
            int cLen = sr * 4;
            float[] c = new float[cLen];
            var cRng = new System.Random(9009);
            float cLp = 0f;
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(cRng.NextDouble() * 2.0 - 1.0);
                cLp = Mathf.Lerp(cLp, n, 0.03f);
                float rumble = cLp * 0.32f + Mathf.Sin(t * Mathf.PI * 2f * 54f) * 0.14f;
                float groan = Mathf.Sin(t * Mathf.PI * 2f * (126f - Mathf.Sin(t * 1.57f) * 14f)) * 0.09f * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * 0.785f)));
                float geiger = cRng.NextDouble() < 0.0018 ? (n * 0.55f) : 0f;
                c[i] = Mathf.Clamp(rumble + groan + geiger, -1f, 1f);
            }
            _chamberCreakLoopClip = AudioClip.Create("Greybox_DetonationChamberAmbience", cLen, 1, sr, false);
            _chamberCreakLoopClip.SetData(c, 0);
            _chamberAmbSource.clip = _chamberCreakLoopClip;
        }
    }
}

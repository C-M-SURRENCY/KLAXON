using Klaxon.AI;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Player;
using Klaxon.Settings;
using Klaxon.Voice;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    public enum DetonationStage
    {
        None,
        Stage1_Runaway,
        Stage2_Flash,
        Stage3_OverheadReplay,
        Stage4_Debrief
    }

    /// <summary>
    /// Coordinates the 4-stage atomic bomb detonation sequence AND bridges the Soviet truck
    /// arrival skip/anchor lock and BunkerAtmosphereController heat/impact feedback.
    /// Stage 1 — Runaway (3.5-4s): rising metallic whine, casing rattle/sparks/steam, escalating shake.
    /// Stage 2 — Detonation Flash: expanding emissive shockwave sphere + dust ring + point light spike + UI white flash.
    /// Stage 3 — Audio Cutoff &amp; Overhead Blast Replay (~3.5s): VoiceBridgeInterface.SetDetonationMute(true), tinnitus ring + boom.
    /// Stage 4 — Deadpan Debrief: UI Toolkit failure card with Retry Sector (full clean reset) / Return to Title.
    /// </summary>
    public sealed class DetonationSequenceController : MonoBehaviour
    {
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
        [SerializeField] private float overheadReplayDurationSec = 3.5f;
        [SerializeField] private int sectorRublesAtRisk = 350;

        private IVoiceSystem _voiceSystem = new NullVoiceSystem();
        private DetonationStage _stage = DetonationStage.None;
        private float _stageTimer;
        private float _peakHeatPct;
        private string _failureCause = "THERMAL RUNAWAY";

        // Runtime VFX objects for shockwave / dust ring / flash light
        private GameObject _shockwaveSphere;
        private GameObject _dustRing;
        private Light _flashPointLight;
        private AudioSource _whineSource;
        private AudioSource _blastSource;
        private AudioClip _whineClip;
        private AudioClip _boomTinnitusClip;

        public DetonationStage CurrentStage => _stage;

        private void Awake()
        {
            if (bombDolly == null) bombDolly = FindAnyObjectByType<BombDollyController>();
            if (playerController == null) playerController = FindAnyObjectByType<GreyboxPlayerController>();
            if (pauseAndSummary == null) pauseAndSummary = FindAnyObjectByType<PauseAndSummaryController>();
            if (truckIntro == null) truckIntro = FindAnyObjectByType<SovietTruckIntro>();
            if (entryBlastDoor == null) entryBlastDoor = FindAnyObjectByType<BlastDoorBulkhead>();
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
            if (hudController == null) hudController = FindAnyObjectByType<KlaxonHudController>();
            if (hunterAI == null) hunterAI = FindAnyObjectByType<GeigerHunterAI>();

            EnsureReplayCamera();
            EnsureBlastVfxObjects();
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
        }

        private void OnDestroy()
        {
            if (_whineClip != null) Destroy(_whineClip);
            if (_boomTinnitusClip != null) Destroy(_boomTinnitusClip);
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
                pauseAndSummary.SetIntroSkipBannerVisible(anchored, "TRUCK ARRIVING  |  [TAB] SKIP ARRIVAL");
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

            Klaxon.Core.TraumaCamera.AddTrauma(0.55f);
        }

        private void HandleBombDetonated()
        {
            if (_stage == DetonationStage.Stage2_Flash || _stage == DetonationStage.Stage3_OverheadReplay || _stage == DetonationStage.Stage4_Debrief)
            {
                return;
            }

            _peakHeatPct = Mathf.Max(_peakHeatPct, bombDolly != null ? bombDolly.HeatPct : 100f);
            _failureCause = bombDolly != null ? bombDolly.LastFailureCause : _failureCause;
            BeginStage2And3();
        }

        private void BeginStage2And3()
        {
            _stage = DetonationStage.Stage2_Flash;
            _stageTimer = 0f;

            Vector3 origin = bombDolly != null ? bombDolly.transform.position + Vector3.up * 0.8f : Vector3.zero;
            if (_shockwaveSphere != null)
            {
                _shockwaveSphere.transform.position = origin;
                _shockwaveSphere.transform.localScale = Vector3.one * 0.8f;
                _shockwaveSphere.SetActive(true);
            }

            if (_dustRing != null)
            {
                _dustRing.transform.position = new Vector3(origin.x, 0.25f, origin.z);
                _dustRing.transform.localScale = new Vector3(1.5f, 0.35f, 1.5f);
                _dustRing.SetActive(true);
            }

            if (_flashPointLight != null)
            {
                _flashPointLight.transform.position = origin + Vector3.up * 1.4f;
                _flashPointLight.intensity = 140f;
                _flashPointLight.enabled = true;
            }

            // Stage 2 blinding white flash (softened automatically when ReducedFlashes is on).
            pauseAndSummary?.TriggerDetonationFlash(0.95f);
            Klaxon.Core.TraumaCamera.AddTrauma(1.0f);
            playerController?.TriggerVisualHitStop(0.080f, -4.5f);

            // Stage 3 instant audio cutoff + muffled ringing tinnitus / low-pass boom.
            if (_whineSource != null) _whineSource.Stop();
            bombDolly?.SilenceAudioForDetonation(true);
            truckIntro?.SilenceAudioForDetonation(true);
            _voiceSystem?.SetDetonationMute(true);

            if (_blastSource != null && _boomTinnitusClip != null)
            {
                _blastSource.PlayOneShot(_boomTinnitusClip, 0.92f);
            }

            EnsureReplayCamera();
            if (replayCamera != null)
            {
                replayCamera.transform.position = new Vector3(-9.5f, 11.5f, -19.5f);
                replayCamera.transform.LookAt(new Vector3(0f, 1.2f, -5.5f));
                replayCamera.enabled = true;
            }

            // Lock player & switch to high-angle exterior/overhead replay camera AFTER replayCamera is enabled.
            if (playerController != null)
            {
                playerController.SetExternalMovementLock(true);
                playerController.SetExternalCameraOverride(true);
            }

            atmosphere?.SetAct3AlertWeight(1.0f);
            atmosphere?.TriggerImpactAberrationPulse(1.0f);
            _stage = DetonationStage.Stage3_OverheadReplay;
        }

        public void ResetSectorState()
        {
            _stage = DetonationStage.None;
            _stageTimer = 0f;
            _peakHeatPct = GameConstants.BOMB_HEAT_START;

            if (_whineSource != null) _whineSource.Stop();
            if (_blastSource != null) _blastSource.Stop();
            if (_shockwaveSphere != null) _shockwaveSphere.SetActive(false);
            if (_dustRing != null) _dustRing.SetActive(false);
            if (_flashPointLight != null) _flashPointLight.enabled = false;
            if (replayCamera != null) replayCamera.enabled = false;

            _voiceSystem?.SetDetonationMute(false);
            atmosphere?.ResetAtmosphere();
            pauseAndSummary?.HideSummary();
            pauseAndSummary?.SetIntroSkipBannerVisible(false);

            if (entryBlastDoor != null)
            {
                entryBlastDoor.ResetDoor();
            }

            if (hunterAI != null)
            {
                hunterAI.ResetToDormant();
            }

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

            // Allow instant skip of the Soviet truck arrival intro with Tab.
            if (truckIntro != null && truckIntro.IsPlayingIntro && Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
            {
                truckIntro.SkipIntro();
            }

            // Feed live bomb heat into dynamic URP atmosphere volume.
            if (atmosphere != null && bombDolly != null && _stage == DetonationStage.None)
            {
                atmosphere.SetHeatLevel(bombDolly.HeatPct);
            }

            // Pipe visor steam condensation haze cleanly into HUD overlay.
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

                if (playerController != null)
                {
                    playerController.ApplyExternalShake(Mathf.Lerp(0.03f, 0.22f, u), 0.14f);
                }

                if (bombDolly != null)
                {
                    _peakHeatPct = Mathf.Max(_peakHeatPct, bombDolly.HeatPct);
                }
            }
            else if (_stage == DetonationStage.Stage3_OverheadReplay)
            {
                _stageTimer += dt;
                float u = Mathf.Clamp01(_stageTimer / Mathf.Max(0.5f, overheadReplayDurationSec));

                // Expanding shockwave sphere & dust ring rolling over bunker entrance and truck.
                if (_shockwaveSphere != null)
                {
                    float s = Mathf.Lerp(0.8f, 34f, Mathf.Pow(u, 0.65f));
                    _shockwaveSphere.transform.localScale = Vector3.one * s;
                    Renderer r = _shockwaveSphere.GetComponent<Renderer>();
                    if (r != null)
                    {
                        Color c = Color.Lerp(new Color(1f, 0.92f, 0.72f, 0.85f), new Color(1f, 0.45f, 0.15f, 0f), u);
                        r.material.color = c;
                    }
                }

                if (_dustRing != null)
                {
                    float d = Mathf.Lerp(1.5f, 44f, Mathf.Pow(u, 0.75f));
                    _dustRing.transform.localScale = new Vector3(d, Mathf.Lerp(0.45f, 2.6f, u), d);
                    Renderer r = _dustRing.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.material.color = new Color(0.62f, 0.56f, 0.48f, Mathf.Lerp(0.75f, 0f, u));
                    }
                }

                if (_flashPointLight != null)
                {
                    _flashPointLight.intensity = Mathf.Lerp(140f, 0f, Mathf.Pow(u, 0.5f));
                }

                if (replayCamera != null)
                {
                    // Gentle dramatic exterior pan overlooking truck & entrance.
                    float angle = Mathf.Lerp(-0.35f, 0.25f, u);
                    Vector3 offset = new Vector3(Mathf.Sin(angle) * 18f, Mathf.Lerp(10.5f, 15.5f, u), -19.5f);
                    replayCamera.transform.position = offset;
                    replayCamera.transform.LookAt(new Vector3(0f, 1.4f, -6.0f));
                }

                if (_stageTimer >= overheadReplayDurationSec)
                {
                    _stage = DetonationStage.Stage4_Debrief;
                    if (_shockwaveSphere != null) _shockwaveSphere.SetActive(false);
                    if (_dustRing != null) _dustRing.SetActive(false);
                    if (_flashPointLight != null) _flashPointLight.enabled = false;

                    SectorLoopController loop = FindAnyObjectByType<SectorLoopController>();
                    if (loop != null)
                    {
                        loop.NotifyExternalRunFailure(bombDetonated: true, crewLost: false, $"{_failureCause} | PEAK HEAT {_peakHeatPct:0.0}%");
                    }
                    else
                    {
                        string body = $"CAUSE: {_failureCause}\n" +
                                      $"PEAK CORE HEAT: {_peakHeatPct:0.0}%\n" +
                                      $"CONTRACT LOSS: -{sectorRublesAtRisk} ₽\n" +
                                      $"STATUS: PERSONNEL UNACCOUNTED";
                        pauseAndSummary?.ShowSummary("DETONATION CONFIRMED — RUN FAILED", body, isDetonation: true, primaryBtnLabel: "RETURN TO LOBBY");
                    }
                }
            }
        }

        private void EnsureReplayCamera()
        {
            if (replayCamera != null)
            {
                replayCamera.enabled = false;
                return;
            }

            GameObject go = new GameObject("DetonationReplayCamera");
            go.transform.SetParent(transform, false);
            replayCamera = go.AddComponent<Camera>();
            replayCamera.enabled = false;
            replayCamera.nearClipPlane = 0.2f;
            replayCamera.farClipPlane = 160f;
            replayCamera.fieldOfView = 58f;
        }

        private void EnsureBlastVfxObjects()
        {
            Shader transShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");

            _shockwaveSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _shockwaveSphere.name = "Detonation_ShockwaveSphere";
            _shockwaveSphere.transform.SetParent(transform, false);
            Destroy(_shockwaveSphere.GetComponent<Collider>());
            Material shockMat = CreateAlphaUnlitMat(transShader, new Color(1f, 0.9f, 0.65f, 0.8f));
            _shockwaveSphere.GetComponent<Renderer>().material = shockMat;
            _shockwaveSphere.SetActive(false);

            _dustRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _dustRing.name = "Detonation_DustRing";
            _dustRing.transform.SetParent(transform, false);
            Destroy(_dustRing.GetComponent<Collider>());
            Material dustMat = CreateAlphaUnlitMat(transShader, new Color(0.60f, 0.54f, 0.46f, 0.72f));
            _dustRing.GetComponent<Renderer>().material = dustMat;
            _dustRing.SetActive(false);

            GameObject lGo = new GameObject("Detonation_FlashPointLight");
            lGo.transform.SetParent(transform, false);
            _flashPointLight = lGo.AddComponent<Light>();
            _flashPointLight.type = LightType.Point;
            _flashPointLight.color = new Color(1f, 0.86f, 0.60f, 1f);
            _flashPointLight.range = 65f;
            _flashPointLight.intensity = 0f;
            _flashPointLight.enabled = false;
        }

        private static Material CreateAlphaUnlitMat(Shader shader, Color color)
        {
            Material m = new Material(shader);
            m.SetFloat("_Surface", 1f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3050;
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            return m;
        }

        private void EnsureProceduralAudio()
        {
            _whineSource = gameObject.AddComponent<AudioSource>();
            _whineSource.loop = true;
            _whineSource.playOnAwake = false;
            _whineSource.spatialBlend = 0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_whineSource, Klaxon.Core.KlaxonAudioChannel.Siren);

            _blastSource = gameObject.AddComponent<AudioSource>();
            _blastSource.loop = false;
            _blastSource.playOnAwake = false;
            _blastSource.spatialBlend = 0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_blastSource, Klaxon.Core.KlaxonAudioChannel.SFX);

            const int sr = 22050;

            // Rising metallic runaway whine loop.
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

            // Low-pass concussive boom + muffled tinnitus ring (3.6s).
            int bLen = (int)(sr * 3.6f);
            float[] b = new float[bLen];
            var rng = new System.Random(9001);
            float lp = 0f;
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.04f);
                float boom = (lp * 1.4f + Mathf.Sin(t * Mathf.PI * 2f * 42f) * 0.65f) * Mathf.Exp(-t * 1.35f);
                float ring = Mathf.Sin(t * Mathf.PI * 2f * 3450f) * Mathf.Clamp01(t / 0.15f) * Mathf.Exp(-t * 0.62f) * 0.16f;
                b[i] = Mathf.Clamp(boom + ring, -1f, 1f);
            }

            _boomTinnitusClip = AudioClip.Create("Greybox_DetonationBoomAndRing", bLen, 1, sr, false);
            _boomTinnitusClip.SetData(b, 0);
        }
    }
}

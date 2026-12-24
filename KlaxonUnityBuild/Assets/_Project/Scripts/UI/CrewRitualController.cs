using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    public enum CrewRitualKind : byte
    {
        None = 0,
        SlapBombCasing = 1,
        TapHandlebarGlass = 2,
        KnockDoor = 3,
        TruckHorn = 4,
        QuartermasterSalute = 5,
        CrewSalute = 6
    }

    /// <summary>
    /// Cult-classic [V] Crew Micro-Ritual Controller (0.10s input buffered):
    /// Context-sensitive physical gag/ritual targeting:
    /// - Stuck DiegeticHandlebarPanel -> Tap the Glass (tink-tink, clears needle stickiness)
    /// - BombDolly casing -> Slap the Casing (metallic CLANG!, spark/clunk, r=12m noise)
    /// - Closed ManualDoorLeaf -> Knock Twice (steel THUD-THUD, r=14m bait noise)
    /// - SovietTruckIntro -> Honk the Truck Horn (deep brass/air HONK, r=26m noise)
    /// - QuartermasterNPC -> Salute / Tap Glass (scoff or rare grudging nod)
    /// - Open air / teammate -> Crew Salute + brief flashlight flick!
    /// Replicates over FishNet via KlaxonSectorNetSync / KlaxonLobbyNetSync ObserversRpc.
    /// Also hooks EmergencyKlaxonSystem.OnBreakerSlam to fire local visual hit-stop (zero Time.timeScale freeze!).
    /// </summary>
    public sealed class CrewRitualController : MonoBehaviour
    {
        [Header("References (auto-resolved if empty)")]
        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private float cooldownSec = 0.65f;

        private InputBuffer _ritualBuffer;
        private float _cooldownTimer;
        private AudioSource _sfxSrc;
        private AudioClip _slapClip;
        private AudioClip _tapGlassClip;
        private AudioClip _knockClip;
        private AudioClip _truckHornClip;
        private ParticleSystem _slapSparksPs;

        public CrewRitualKind LastRitual { get; private set; }
        public int RitualCount { get; private set; }

        private void Awake()
        {
            if (player == null) player = GetComponent<GreyboxPlayerController>() ?? FindAnyObjectByType<GreyboxPlayerController>();
            EnsureAudioAndVfx();
        }

        private void OnEnable()
        {
            EmergencyKlaxonSystem.OnBreakerSlam += HandleBreakerSlam;
        }

        private void OnDisable()
        {
            EmergencyKlaxonSystem.OnBreakerSlam -= HandleBreakerSlam;
        }

        private void OnDestroy()
        {
            if (_slapClip != null) Destroy(_slapClip);
            if (_tapGlassClip != null) Destroy(_tapGlassClip);
            if (_knockClip != null) Destroy(_knockClip);
            if (_truckHornClip != null) Destroy(_truckHornClip);
        }

        private void HandleBreakerSlam()
        {
            player?.TriggerVisualHitStop(0.055f, -2.8f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _ritualBuffer.Tick(dt);
            if (_cooldownTimer > 0f) _cooldownTimer = Mathf.Max(0f, _cooldownTimer - dt);

            if (player == null || player.IsDead || player.IsExternalMovementLocked) return;
            if (Cursor.lockState != CursorLockMode.Locked) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame)
            {
                _ritualBuffer.Press(InputBuffer.DefaultWindowSec);
            }

            if (_ritualBuffer.IsBuffered && _cooldownTimer <= 0f)
            {
                _ritualBuffer.Clear();
                TriggerContextRitual();
            }
        }

        /// <summary>
        /// Public entry point for tests or UI triggers: executes context-sensitive [V] ritual.
        /// </summary>
        public CrewRitualKind TriggerContextRitual()
        {
            if (player == null) player = GetComponent<GreyboxPlayerController>() ?? FindAnyObjectByType<GreyboxPlayerController>();
            Camera cam = player != null ? player.PlayerCamera : Camera.main;
            Vector3 origin = cam != null ? cam.transform.position : transform.position + Vector3.up * 1.5f;
            Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;

            CrewRitualKind chosen = ResolveTarget(origin, fwd, out Vector3 hitPos, out DiegeticHandlebarPanel hitPanel, out QuartermasterNPC hitNpc);
            ExecuteLocalEffects(chosen, hitPos, hitPanel, hitNpc, isLocalActor: true);
            BroadcastNetworkRitual(chosen, hitPos);

            _cooldownTimer = cooldownSec;
            LastRitual = chosen;
            RitualCount++;
            return chosen;
        }

        private readonly RaycastHit[] _ritualHits = new RaycastHit[16];

        private CrewRitualKind ResolveTarget(
            Vector3 origin, Vector3 fwd, out Vector3 hitPos,
            out DiegeticHandlebarPanel panelOut, out QuartermasterNPC npcOut)
        {
            hitPos = origin + fwd * 1.5f;
            panelOut = null;
            npcOut = null;

            // Priority 1: If actively gripping dolly handles -> ring bolt-on bell if installed, clear stuck glass, else slap casing!
            if (player != null && player.IsHoldingHandle && player.BombDolly != null)
            {
                DiegeticHandlebarPanel p = player.BombDolly.GetComponentInChildren<DiegeticHandlebarPanel>();
                if (p != null && p.IsNeedleStuck)
                {
                    panelOut = p;
                    hitPos = p.transform.position;
                    return CrewRitualKind.TapHandlebarGlass;
                }

                if (player.BombDolly.HasCartBell)
                {
                    player.BombDolly.RingCartBell();
                    hitPos = player.BombDolly.transform.position + Vector3.up * 1.1f;
                    return CrewRitualKind.TapHandlebarGlass;
                }

                hitPos = player.BombDolly.transform.position + Vector3.up * 0.9f;
                return CrewRitualKind.SlapBombCasing;
            }

            // Priority 2: Direct forward raycast skipping non-matching zone triggers (TruckExtractionZone, AtmosphereTrigger, etc.)
            int mask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            int count = Physics.RaycastNonAlloc(new Ray(origin, fwd), _ritualHits, 5.5f, mask, QueryTriggerInteraction.Collide);
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = _ritualHits[i];
                int j = i - 1;
                while (j >= 0 && _ritualHits[j].distance > key.distance) { _ritualHits[j + 1] = _ritualHits[j]; j--; }
                _ritualHits[j + 1] = key;
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _ritualHits[i];
                if (hit.collider == null) continue;
                hitPos = hit.point;

                DiegeticHandlebarPanel p = hit.collider.GetComponentInParent<DiegeticHandlebarPanel>();
                if (p != null && hit.distance <= 3.0f)
                {
                    panelOut = p;
                    return CrewRitualKind.TapHandlebarGlass;
                }

                BombDollyController dolly = hit.collider.GetComponentInParent<BombDollyController>();
                if (dolly != null && hit.distance <= 3.8f)
                {
                    DiegeticHandlebarPanel dp = dolly.GetComponentInChildren<DiegeticHandlebarPanel>();
                    if (dp != null && dp.IsNeedleStuck && Vector3.Distance(hit.point, dp.transform.position) <= 1.25f)
                    {
                        panelOut = dp;
                        return CrewRitualKind.TapHandlebarGlass;
                    }

                    return CrewRitualKind.SlapBombCasing;
                }

                ManualDoorLeaf door = hit.collider.GetComponentInParent<ManualDoorLeaf>();
                if (door != null && door.IsClosed && hit.distance <= 3.5f)
                {
                    return CrewRitualKind.KnockDoor;
                }

                QuartermasterNPC npc = hit.collider.GetComponentInParent<QuartermasterNPC>();
                if (npc == null && hit.collider.GetComponentInParent<QuartermasterCounterInteractable>() != null)
                {
                    npc = FindAnyObjectByType<QuartermasterNPC>();
                }
                if (npc != null && hit.distance <= 5.0f)
                {
                    npcOut = npc;
                    return CrewRitualKind.QuartermasterSalute;
                }

                SovietTruckIntro truck = hit.collider.GetComponentInParent<SovietTruckIntro>();
                if (truck != null && hit.distance <= 5.5f)
                {
                    return CrewRitualKind.TruckHorn;
                }

                if (!hit.collider.isTrigger) break;
            }

            return CrewRitualKind.CrewSalute;
        }

        public void PlayRemoteRitual(byte kindByte, Vector3 worldPos)
        {
            CrewRitualKind kind = (CrewRitualKind)kindByte;
            DiegeticHandlebarPanel panel = kind == CrewRitualKind.TapHandlebarGlass ? FindAnyObjectByType<DiegeticHandlebarPanel>() : null;
            QuartermasterNPC npc = kind == CrewRitualKind.QuartermasterSalute ? FindAnyObjectByType<QuartermasterNPC>() : null;
            ExecuteLocalEffects(kind, worldPos, panel, npc, isLocalActor: false);
        }

        private void ExecuteLocalEffects(
            CrewRitualKind kind, Vector3 worldPos,
            DiegeticHandlebarPanel hitPanel, QuartermasterNPC hitNpc, bool isLocalActor)
        {
            if (_sfxSrc != null)
            {
                _sfxSrc.transform.position = worldPos;
                _sfxSrc.spatialBlend = isLocalActor ? 0.25f : 1.0f;
            }

            switch (kind)
            {
                case CrewRitualKind.SlapBombCasing:
                    if (isLocalActor)
                    {
                        player?.PlayerArms?.TriggerSlapAnim();
                        player?.TriggerVisualHitStop(0.042f, -1.6f);
                        TraumaCamera.AddTrauma(0.18f);
                    }
                    if (_slapSparksPs != null)
                    {
                        _slapSparksPs.transform.position = worldPos;
                        _slapSparksPs.Emit(10);
                    }
                    PlayClip(_slapClip, 0.90f, Random.Range(0.92f, 1.08f));
                    if (isLocalActor) AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, worldPos, 12.0f, 0, 1);
                    Debug.Log("[KLAXON Ritual] SLAP CASING (CLANG! r=12m)");
                    break;

                case CrewRitualKind.TapHandlebarGlass:
                    if (isLocalActor) player?.PlayerArms?.TriggerTapGlassAnim();
                    hitPanel?.TapGlass();
                    PlayClip(_tapGlassClip, 0.85f, Random.Range(0.95f, 1.06f));
                    Debug.Log("[KLAXON Ritual] TAP GLASS (needle cleared)");
                    break;

                case CrewRitualKind.KnockDoor:
                    if (isLocalActor)
                    {
                        player?.PlayerArms?.TriggerKnockAnim();
                        TraumaCamera.AddTrauma(0.10f);
                    }
                    PlayClip(_knockClip, 0.92f, Random.Range(0.94f, 1.06f));
                    if (isLocalActor) AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, worldPos, 14.0f, 0, 1);
                    Debug.Log("[KLAXON Ritual] KNOCK TWICE (THUD-THUD r=14m)");
                    break;

                case CrewRitualKind.TruckHorn:
                    if (isLocalActor)
                    {
                        player?.PlayerArms?.TriggerSlapAnim();
                        TraumaCamera.AddTrauma(0.22f);
                    }
                    PlayClip(_truckHornClip, 0.88f, Random.Range(0.96f, 1.03f));
                    if (isLocalActor) AcousticBus.Emit(AcousticEventId.ACT_KLAXON_SIREN, worldPos, 26.0f, 0, 1);
                    Debug.Log("[KLAXON Ritual] SOVIET TRUCK HORN (HONK! r=26m)");
                    break;

                case CrewRitualKind.QuartermasterSalute:
                    if (isLocalActor) player?.PlayerArms?.TriggerSaluteAnim();
                    hitNpc?.OnCrewRitualSalute();
                    Debug.Log("[KLAXON Ritual] QUARTERMASTER SALUTE");
                    break;

                default:
                    if (isLocalActor)
                    {
                        player?.PlayerArms?.TriggerSaluteAnim();
                        player?.TriggerFlashlightFlickOnce();
                    }
                    Debug.Log("[KLAXON Ritual] CREW SALUTE / FLICK");
                    break;
            }
        }

        private static void BroadcastNetworkRitual(CrewRitualKind kind, Vector3 worldPos)
        {
            KlaxonSectorNetSync sec = FindAnyObjectByType<KlaxonSectorNetSync>();
            if (sec != null && sec.IsClientInitialized)
            {
                sec.ServerTriggerCrewRitualRpc((byte)kind, worldPos);
                return;
            }

            KlaxonLobbyNetSync lob = FindAnyObjectByType<KlaxonLobbyNetSync>();
            if (lob != null && lob.IsClientInitialized)
            {
                lob.ServerTriggerCrewRitualRpc((byte)kind, worldPos);
            }
        }

        private void PlayClip(AudioClip clip, float vol, float pitch)
        {
            if (_sfxSrc == null || clip == null) return;
            _sfxSrc.pitch = pitch;
            _sfxSrc.PlayOneShot(clip, vol);
        }

        private void EnsureAudioAndVfx()
        {
            GameObject sfxObj = new GameObject("CrewRitualAudio");
            sfxObj.transform.SetParent(transform, false);
            _sfxSrc = sfxObj.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false;
            _sfxSrc.loop = false;
            _sfxSrc.spatialBlend = 0.5f;
            _sfxSrc.minDistance = 2f;
            _sfxSrc.maxDistance = 30f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1983);

            // 1. Hollow metallic casing SLAP / CLANG!
            int slLen = (int)(sr * 0.34f);
            float[] sl = new float[slLen];
            for (int i = 0; i < slLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float ring = Mathf.Sin(t * Mathf.PI * 2f * 265f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 412f) * 0.35f;
                sl[i] = Mathf.Clamp((ring * Mathf.Exp(-t * 11f) + n * Mathf.Exp(-t * 58f) * 0.65f), -1f, 1f);
            }
            _slapClip = AudioClip.Create("Greybox_RitualSlapClang", slLen, 1, sr, false);
            _slapClip.SetData(sl, 0);

            // 2. Crisp double glass TAP (tink-tink!)
            int tpLen = (int)(sr * 0.28f);
            float[] tp = new float[tpLen];
            for (int i = 0; i < tpLen; i++)
            {
                float t = i / (float)sr;
                float a = t < 0.14f ? Mathf.Sin(t * Mathf.PI * 2f * 2480f) * Mathf.Exp(-t * 62f) : 0f;
                float b = t >= 0.14f ? Mathf.Sin((t - 0.14f) * Mathf.PI * 2f * 2620f) * Mathf.Exp(-(t - 0.14f) * 62f) : 0f;
                tp[i] = Mathf.Clamp((a + b) * 0.72f, -1f, 1f);
            }
            _tapGlassClip = AudioClip.Create("Greybox_RitualGlassTap", tpLen, 1, sr, false);
            _tapGlassClip.SetData(tp, 0);

            // 3. Steel door KNOCK-KNOCK (THUD-THUD!)
            int knLen = (int)(sr * 0.42f);
            float[] kn = new float[knLen];
            for (int i = 0; i < knLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float a = t < 0.20f ? (Mathf.Sin(t * Mathf.PI * 2f * 102f) * 0.85f + n * 0.35f) * Mathf.Exp(-t * 28f) : 0f;
                float b = t >= 0.20f ? (Mathf.Sin((t - 0.20f) * Mathf.PI * 2f * 96f) * 0.85f + n * 0.35f) * Mathf.Exp(-(t - 0.20f) * 28f) : 0f;
                kn[i] = Mathf.Clamp(a + b, -1f, 1f);
            }
            _knockClip = AudioClip.Create("Greybox_RitualDoorKnock", knLen, 1, sr, false);
            _knockClip.SetData(kn, 0);

            // 4. Deep Cold-War Ural/ZiL dual-tone air horn (HONK!)
            int hnLen = (int)(sr * 0.52f);
            float[] hn = new float[hnLen];
            for (int i = 0; i < hnLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((0.52f - t) / 0.12f);
                float f1 = Mathf.Sin(t * Mathf.PI * 2f * 168f) + 0.4f * Mathf.Sin(t * Mathf.PI * 2f * 336f);
                float f2 = Mathf.Sin(t * Mathf.PI * 2f * 211f) + 0.35f * Mathf.Sin(t * Mathf.PI * 2f * 422f);
                hn[i] = Mathf.Clamp((f1 + f2) * 0.28f * env, -1f, 1f);
            }
            _truckHornClip = AudioClip.Create("Greybox_RitualTruckHorn", hnLen, 1, sr, false);
            _truckHornClip.SetData(hn, 0);

            // Tiny spark/dust puff on bomb slap
            GameObject spGo = new GameObject("RitualSlapSparks");
            spGo.transform.SetParent(transform, false);
            _slapSparksPs = spGo.AddComponent<ParticleSystem>();
            var main = _slapSparksPs.main;
            main.playOnAwake = false; main.loop = false; main.maxParticles = 24;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.035f);
            main.startColor = new Color(1f, 0.82f, 0.38f, 1f);
            main.gravityModifier = 1.4f;
            var em = _slapSparksPs.emission; em.enabled = false;
            Material savedSlap = KlaxonVfxMaterials.SlapSparks;
            if (savedSlap != null)
            {
                spGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = savedSlap;
            }
        }
    }
}

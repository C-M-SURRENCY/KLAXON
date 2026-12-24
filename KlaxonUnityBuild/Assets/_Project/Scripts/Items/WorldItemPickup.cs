using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Discoverable physical world item supporting Lethal Company-style 4-slot pickup/drop/use,
    /// full FishNet replication (INetworkItemSyncTarget), saved-material URP flare/thermite particle VFX,
    /// and 100% KlaxonMixer.mixer-routed spatial SFX (flare hiss, timer tick/alarm, radio decoy, glass shatter).
    /// </summary>
    public sealed class WorldItemPickup : MonoBehaviour, IInteractable, INetworkItemSyncTarget
    {
        [SerializeField] private WorldItemKind kind = WorldItemKind.Canteen;
        [SerializeField] private string displayName = "Canteen";
        [SerializeField] private string slotCode = "CNT";
        [SerializeField] private int charges = 1;
        [SerializeField] private int maxCharges = 1;
        [SerializeField] private int valueRub;
        [SerializeField] private bool isFragile;
        [SerializeField] private float shatterSpeedMps = 3.8f;

        private bool _isHeld;
        private bool _isShattered;
        private bool _armedThrow;
        private bool _applyingNetwork;
        private float _armedTimer;
        private float _pulseTimer;
        private float _tickAudioTimer;
        private float _emberEmitAccum;
        private int _timerStage;
        private Light _flareLight;
        private Rigidbody _rb;
        private Collider[] _colliders;
        private NetworkItemPickupSync _netSync;
        private Vector3 _initialPos;
        private Quaternion _initialRot;

        private AudioSource _radioSrc;
        private AudioClip _radioMusicClip;
        private AudioSource _itemSpatialSrc;
        private AudioClip _flareHissLoop;
        private AudioClip _timerTickClip;
        private AudioClip _timerRingClip;

        private ParticleSystem _flareSparkPs;
        private ParticleSystem _flareSmokePs;
        private ParticleSystem _flareEmberPs;

        public static event Action<WorldItemPickup> OnAnyPickedUp;
        public static event Action<WorldItemPickup> OnVialShattered;
        public static readonly System.Collections.Generic.List<WorldItemPickup> ActiveBurners = new System.Collections.Generic.List<WorldItemPickup>(8);

        public WorldItemKind Kind => kind;
        public string DisplayName => displayName;
        public string SlotCode => slotCode;
        public int Charges => charges;
        public int MaxCharges => maxCharges;
        public int ValueRub => _isShattered ? 0 : valueRub;
        public bool IsFragile => isFragile;
        public bool IsShattered => _isShattered;
        public bool IsArmedThrow => _armedThrow;
        public bool IsActiveLightSource => _armedThrow && (kind == WorldItemKind.SignalFlare || kind == WorldItemKind.ThermiteFlare);
        public bool IsThermiteBurning => _armedThrow && kind == WorldItemKind.ThermiteFlare;
        public bool IsTwoHanded => kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.Co2Extinguisher || kind == WorldItemKind.JunkWoodPallet || kind == WorldItemKind.JunkOilDrum;
        public bool LocksDollyHandles => IsTwoHanded;
        public float HoldDurationSec => 0f;

        public string UsePromptHint => kind switch
        {
            WorldItemKind.Canteen => charges > 0 ? "[LMB] Pour" : "Empty — Refill at Pipe",
            WorldItemKind.SignalFlare => "[LMB] Throw Flare",
            WorldItemKind.WindUpTimer => "[LMB] Throw Timer",
            WorldItemKind.WheelGrease => "[LMB] Grease Wheels",
            WorldItemKind.CoolantPatch => "[LMB] Apply Patch",
            WorldItemKind.Co2Extinguisher => charges > 0 ? "[LMB] Blast CO2" : "Empty",
            WorldItemKind.CartBell => "[LMB] Bolt Bell to Cart",
            WorldItemKind.VodkaFlask => "[LMB] Drink Tonic",
            WorldItemKind.SovietFlashlight => "[F] Toggle Lamp",
            WorldItemKind.DuctTape => "[LMB] Patch Casing (+15 HP)",
            WorldItemKind.ThermiteFlare => "[LMB] Throw Thermite",
            WorldItemKind.GramophoneRadio => "[LMB] Toss Radio Decoy",
            WorldItemKind.NagantRevolver => charges > 0 ? $"[LMB] Fire ({charges}/7) | [RMB] Cock | [R] Check" : "EMPTY — [G] Toss",
            WorldItemKind.RubberDoorWedge => "[G] Drop in Door Arc",
            _ => "[G] Drop / Wedge Door"
        };

        public bool IsJunkOrWedge =>
            kind == WorldItemKind.RubberDoorWedge ||
            kind == WorldItemKind.JunkCinderblock ||
            kind == WorldItemKind.JunkToolbox ||
            kind == WorldItemKind.JunkOilDrum ||
            kind == WorldItemKind.JunkWheelChock ||
            kind == WorldItemKind.JunkAmmoCrate ||
            kind == WorldItemKind.JunkWoodPallet ||
            kind == WorldItemKind.JunkExtinguisherShell;

        public string PromptKey
        {
            get
            {
                if (_isShattered) return "Shattered Vial";
                string suffix = kind == WorldItemKind.Canteen && charges == 0 ? " (Empty)" : string.Empty;
                string verb = IsJunkOrWedge ? "Grab" : "Pick Up";
                return $"[E] {verb} {displayName}{suffix}";
            }
        }

        public string GetSwapPromptKey()
        {
            if (_isShattered) return "Shattered Vial";
            string suffix = kind == WorldItemKind.Canteen && charges == 0 ? " (Empty)" : string.Empty;
            return $"[E] Swap {displayName}{suffix}";
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _netSync = GetComponent<NetworkItemPickupSync>();
            _initialPos = transform.position;
            _initialRot = transform.rotation;
        }

        private void OnDisable()
        {
            ActiveBurners.Remove(this);
        }

        private void OnDestroy()
        {
            ActiveBurners.Remove(this);
            if (_radioMusicClip != null) Destroy(_radioMusicClip);
            if (_flareHissLoop != null) Destroy(_flareHissLoop);
            if (_timerTickClip != null) Destroy(_timerTickClip);
            if (_timerRingClip != null) Destroy(_timerRingClip);
        }

        public void Configure(WorldItemKind itemKind, int seed = 0)
        {
            kind = itemKind;
            var rng = seed != 0 ? new System.Random(seed) : new System.Random(System.Environment.TickCount);
            isFragile = false;
            valueRub = 0;

            switch (itemKind)
            {
                case WorldItemKind.Canteen:
                    displayName = "Canteen"; slotCode = "CNT"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.SignalFlare:
                    displayName = "Signal Flare"; slotCode = "FLR"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.WindUpTimer:
                    displayName = "Wind-Up Timer"; slotCode = "TMR"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.WheelGrease:
                    displayName = "Wheel Grease"; slotCode = "GRS"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.CoolantPatch:
                    displayName = "Coolant Patch"; slotCode = "PCH"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.Co2Extinguisher:
                    displayName = "CO2 Extinguisher"; slotCode = "CO2"; charges = 2; maxCharges = 2; break;
                case WorldItemKind.FilmReel:
                    displayName = "Film Reel"; slotCode = "FLM"; charges = 0; maxCharges = 0; valueRub = 100; break;
                case WorldItemKind.ClassifiedDossier:
                    displayName = "Dossier"; slotCode = "DOS"; charges = 0; maxCharges = 0; valueRub = rng.Next(150, 251); break;
                case WorldItemKind.IsotopeVial:
                    displayName = "Isotope Vial"; slotCode = "VIA"; charges = 0; maxCharges = 0; valueRub = rng.Next(300, 401); isFragile = true; break;
                case WorldItemKind.TelemetryCore:
                    displayName = "Telemetry Core"; slotCode = "COR"; charges = 0; maxCharges = 0; valueRub = rng.Next(500, 651); break;
                case WorldItemKind.RubberDoorWedge:
                    displayName = "Rubber Door Wedge"; slotCode = "WDG"; charges = 0; maxCharges = 0;
                    EnsureWedge("Heavy Rubber Wedge", true, 2); break;
                case WorldItemKind.CartBell:
                    displayName = "Bolt-On Cart Bell"; slotCode = "BEL"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.VodkaFlask:
                    displayName = "Vodka Tonic"; slotCode = "VDK"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.SovietFlashlight:
                    displayName = "Soviet Flashlight"; slotCode = "FLT"; charges = 1; maxCharges = 1;
                    if (GetComponent<SovietFlashlightItem>() == null) gameObject.AddComponent<SovietFlashlightItem>(); break;
                case WorldItemKind.DuctTape:
                    displayName = "Heavy Duct Tape"; slotCode = "TPE"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.ThermiteFlare:
                    displayName = "Thermite Flare"; slotCode = "THM"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.GramophoneRadio:
                    displayName = "Gramophone Radio"; slotCode = "RAD"; charges = 1; maxCharges = 1; break;
                case WorldItemKind.NagantRevolver:
                    displayName = "Nagant M1895"; slotCode = "NGT"; charges = 7; maxCharges = 7;
                    EnsureWedge("Empty Nagant M1895", false, 1); break;
                case WorldItemKind.JunkCinderblock:
                    displayName = "Cinderblock"; slotCode = "BLK"; charges = 0; maxCharges = 0; EnsureWedge("Cinderblock", false, 1); break;
                case WorldItemKind.JunkToolbox:
                    displayName = "Rusty Toolbox"; slotCode = "TBX"; charges = 0; maxCharges = 0; EnsureWedge("Rusty Toolbox", false, 1); break;
                case WorldItemKind.JunkOilDrum:
                    displayName = "Steel Oil Drum"; slotCode = "DRM"; charges = 0; maxCharges = 0; EnsureWedge("Steel Oil Drum", false, 1); break;
                case WorldItemKind.JunkWheelChock:
                    displayName = "Wheel Chock"; slotCode = "CHK"; charges = 0; maxCharges = 0; EnsureWedge("Wheel Chock", false, 1); break;
                case WorldItemKind.JunkAmmoCrate:
                    displayName = "Ammo Crate"; slotCode = "AMO"; charges = 0; maxCharges = 0; EnsureWedge("Ammo Crate", false, 1); break;
                case WorldItemKind.JunkWoodPallet:
                    displayName = "Wood Pallet"; slotCode = "PLT"; charges = 0; maxCharges = 0; EnsureWedge("Wood Pallet", false, 1); break;
                case WorldItemKind.JunkExtinguisherShell:
                    displayName = "Ext. Shell"; slotCode = "SHL"; charges = 0; maxCharges = 0; EnsureWedge("Extinguisher Shell", false, 1); break;
                default:
                    displayName = "Item"; slotCode = "ITM"; charges = 0; maxCharges = 0; break;
            }
        }

        private void EnsureWedge(string label, bool heavyRubber, int kickResist)
        {
            DoorWedgeProp w = GetComponent<DoorWedgeProp>() ?? gameObject.AddComponent<DoorWedgeProp>();
            w.Configure(label, heavyRubber, kickResist);
        }

        public bool CanInteract(PlayerContext ctx) => !_isHeld && !_isShattered && !_armedThrow;

        public void OnInteractStart(PlayerContext ctx)
        {
            OnAnyPickedUp?.Invoke(this);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void SetHeldInInventory(bool held)
        {
            bool wasHeld = _isHeld;
            _isHeld = held;
            gameObject.SetActive(!held);
            if (held && !wasHeld)
            {
                OnAnyPickedUp?.Invoke(this);
                if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
                {
                    _netSync.ServerRequestPickupRpc(_netSync.LocalConnection != null ? _netSync.LocalConnection.ClientId : 0);
                }
            }
            if (!held && _rb != null)
            {
                _rb.WakeUp();
            }
        }

        public void DropAtWorld(Vector3 worldPos, Vector3 velocityImpulse)
        {
            _isHeld = false;
            Vector3 safePos = worldPos;
            Vector3 dir = velocityImpulse.sqrMagnitude > 0.01f ? velocityImpulse.normalized : Vector3.forward;
            if (Physics.SphereCast(worldPos - dir * 0.45f, 0.14f, dir, out RaycastHit hit, 0.55f, ~0, QueryTriggerInteraction.Ignore))
            {
                safePos = hit.point + hit.normal * 0.16f;
            }

            Quaternion dropRot = velocityImpulse.sqrMagnitude > 0.25f
                ? Quaternion.LookRotation(new Vector3(velocityImpulse.x, 0f, velocityImpulse.z).sqrMagnitude > 0.01f
                    ? new Vector3(velocityImpulse.x, 0f, velocityImpulse.z).normalized
                    : Vector3.forward)
                : Quaternion.identity;
            transform.SetPositionAndRotation(safePos, dropRot);
            gameObject.SetActive(true);

            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            float heavyFactor = Mathf.Lerp(1.0f, 0.62f, Mathf.Clamp01((_rb.mass - 1f) / 5f));
            _rb.AddForce(velocityImpulse * heavyFactor, ForceMode.VelocityChange);

            AcousticPropBody prop = GetComponent<AcousticPropBody>();
            if (prop == null) prop = gameObject.AddComponent<AcousticPropBody>();
            prop.Configure(null, isClutter: false);

            if (_colliders == null || _colliders.Length == 0)
            {
                _colliders = GetComponentsInChildren<Collider>(true);
            }

            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = true;
            }

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerRequestDropRpc(safePos, dropRot, velocityImpulse);
            }
        }

        public void ConsumeCharge()
        {
            charges = Mathf.Max(0, charges - 1);
            if (kind == WorldItemKind.NagantRevolver && charges <= 0)
            {
                ApplyEmptyOpenCylinderVisual();
            }

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerUpdateChargesRpc(charges);
            }
        }

        public void NotifyConsumed()
        {
            gameObject.SetActive(false);
            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerConsumeItemRpc();
            }
        }

        private void ApplyEmptyOpenCylinderVisual()
        {
            Transform cyl = transform.Find("NagantM1895_Sculpted/GasSealCylinder");
            if (cyl != null)
            {
                cyl.localPosition = new Vector3(-0.032f, 0.010f, 0.028f);
                cyl.localRotation = Quaternion.Euler(0f, 12f, -52f);
            }
        }

        public void RefillFull()
        {
            charges = maxCharges;
            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerUpdateChargesRpc(charges);
            }
        }

        public void ArmAsThrownThermite(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _armedTimer = 18.0f;
            _pulseTimer = 0f;
            if (!ActiveBurners.Contains(this)) ActiveBurners.Add(this);
            if (_flareLight == null)
            {
                _flareLight = gameObject.AddComponent<Light>();
                _flareLight.type = LightType.Point;
                _flareLight.color = new Color(1f, 0.72f, 0.56f, 1f);
                _flareLight.range = 17f;
                _flareLight.intensity = 9.5f;
                _flareLight.shadows = LightShadows.None;
            }
            _flareLight.enabled = true;
            EnsureFlareVfxAndAudio(isThermite: true);
            StartFlareBurnEffects(isThermite: true);

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerSetActiveStateRpc(true, true, 0, worldPos, impulse);
            }
        }

        public void ArmAsGramophoneRadio(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _armedTimer = 28.0f;
            _pulseTimer = 0f;
            EnsureRadioAudio();
            if (_radioSrc != null && _radioMusicClip != null) _radioSrc.Play();

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerSetActiveStateRpc(true, false, 0, worldPos, impulse);
            }
        }

        public void ArmAsThrownFlare(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _armedTimer = GameConstants.FLARE_DURATION_SEC;
            _pulseTimer = 0f;
            if (!ActiveBurners.Contains(this)) ActiveBurners.Add(this);
            if (_flareLight == null)
            {
                _flareLight = gameObject.AddComponent<Light>();
                _flareLight.type = LightType.Point;
                _flareLight.color = new Color(1f, 0.22f, 0.14f, 1f);
                _flareLight.range = 13f;
                _flareLight.intensity = 5.5f;
                _flareLight.shadows = LightShadows.None;
            }

            _flareLight.enabled = true;
            EnsureFlareVfxAndAudio(isThermite: false);
            StartFlareBurnEffects(isThermite: false);

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerSetActiveStateRpc(true, true, 0, worldPos, impulse);
            }
        }

        public void ArmAsThrownTimer(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _timerStage = 1;
            _armedTimer = GameConstants.TIMER_DELAY_SEC;
            _pulseTimer = 0f;
            _tickAudioTimer = 0.05f;
            EnsureTimerAudio();

            if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned)
            {
                _netSync.ServerSetActiveStateRpc(true, false, 0, worldPos, impulse);
            }
        }

        public void ResetToInitial()
        {
            _isHeld = false;
            _isShattered = false;
            _armedThrow = false;
            _timerStage = 0;
            charges = maxCharges;
            if (_flareLight != null) _flareLight.enabled = false;
            StopFlareBurnEffects();
            if (_radioSrc != null) _radioSrc.Stop();
            if (_rb != null)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.isKinematic = true;
            }

            transform.SetPositionAndRotation(_initialPos, _initialRot);
            gameObject.SetActive(true);
        }

        // =====================================================================
        // INetworkItemSyncTarget — FishNet replication hooks
        // =====================================================================
        public void ApplyNetworkPickupState(bool pickedUp, int ownerClientId)
        {
            _applyingNetwork = true;
            _isHeld = pickedUp;
            gameObject.SetActive(!pickedUp && !_isShattered);
            _applyingNetwork = false;
        }

        public void ApplyNetworkDropState(Vector3 worldPos, Quaternion worldRot, Vector3 velocityImpulse)
        {
            _applyingNetwork = true;
            _isHeld = false;
            transform.SetPositionAndRotation(worldPos, worldRot);
            gameObject.SetActive(!_isShattered);
            if (_rb != null && !_rb.isKinematic && velocityImpulse.sqrMagnitude > 0.001f)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.AddForce(velocityImpulse, ForceMode.VelocityChange);
            }
            _applyingNetwork = false;
        }

        public void ApplyNetworkActiveState(bool armed, bool lightOn, int syncedCharges, Vector3 worldPos, Vector3 velocityImpulse)
        {
            _applyingNetwork = true;
            charges = syncedCharges;
            if (kind == WorldItemKind.SovietFlashlight)
            {
                SovietFlashlightItem fl = GetComponent<SovietFlashlightItem>();
                if (fl != null) fl.SetSwitchedOn(lightOn, notifyNetwork: false);
            }
            else if (armed && !_armedThrow)
            {
                if (kind == WorldItemKind.SignalFlare) ArmAsThrownFlare(worldPos, velocityImpulse);
                else if (kind == WorldItemKind.ThermiteFlare) ArmAsThrownThermite(worldPos, velocityImpulse);
                else if (kind == WorldItemKind.WindUpTimer) ArmAsThrownTimer(worldPos, velocityImpulse);
                else if (kind == WorldItemKind.GramophoneRadio) ArmAsGramophoneRadio(worldPos, velocityImpulse);
            }
            _applyingNetwork = false;
        }

        public void ApplyNetworkCharges(int syncedCharges)
        {
            charges = syncedCharges;
            if (kind == WorldItemKind.NagantRevolver && charges <= 0) ApplyEmptyOpenCylinderVisual();
        }

        public void ApplyNetworkConsumed()
        {
            _isHeld = false;
            _armedThrow = false;
            StopFlareBurnEffects();
            gameObject.SetActive(false);
        }

        public void ApplyNetworkShattered(Vector3 worldPos)
        {
            _isShattered = true;
            _isHeld = false;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!_armedThrow) return;
            float dt = Time.deltaTime;

            if (kind == WorldItemKind.SignalFlare || kind == WorldItemKind.ThermiteFlare)
            {
                bool thermite = kind == WorldItemKind.ThermiteFlare;
                _armedTimer -= dt;
                _pulseTimer -= dt;
                if (_flareLight != null)
                {
                    _flareLight.intensity = thermite
                        ? 8.8f + Mathf.Sin(Time.time * 36f) * 2.2f
                        : 4.6f + Mathf.Sin(Time.time * 28f) * 1.4f;
                }

                // Continuous burning embers & smoke column (saved URP particle materials!)
                _emberEmitAccum += (thermite ? 28f : 14f) * dt;
                if (_emberEmitAccum >= 1f)
                {
                    int n = Mathf.Min(6, (int)_emberEmitAccum);
                    _emberEmitAccum -= n;
                    if (_flareEmberPs != null) _flareEmberPs.Emit(n);
                    if (_flareSmokePs != null && UnityEngine.Random.value < 0.55f) _flareSmokePs.Emit(1);
                    if (thermite && _flareSparkPs != null && UnityEngine.Random.value < 0.45f) _flareSparkPs.Emit(2);
                }

                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = thermite ? 0.7f : 0.8f;
                    AcousticBus.Emit(AcousticEventId.ACT_FLARE_HISS, transform.position, thermite ? 28f : 26f, 2, 0);
                }

                if (_armedTimer <= 0f)
                {
                    _armedThrow = false;
                    ActiveBurners.Remove(this);
                    if (_flareLight != null) _flareLight.enabled = false;
                    StopFlareBurnEffects();
                }
            }
            else if (kind == WorldItemKind.GramophoneRadio)
            {
                _armedTimer -= dt;
                _pulseTimer -= dt;
                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = 0.9f;
                    AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, transform.position, 34f, 3, 0);
                }

                if (_armedTimer <= 0f)
                {
                    _armedThrow = false;
                    if (_radioSrc != null) _radioSrc.Stop();
                }
            }
            else if (kind == WorldItemKind.WindUpTimer)
            {
                if (_timerStage == 1)
                {
                    _armedTimer -= dt;
                    _tickAudioTimer -= dt;
                    if (_tickAudioTimer <= 0f)
                    {
                        _tickAudioTimer = 0.28f;
                        if (_itemSpatialSrc != null && _timerTickClip != null)
                        {
                            _itemSpatialSrc.pitch = UnityEngine.Random.Range(0.96f, 1.05f);
                            _itemSpatialSrc.PlayOneShot(_timerTickClip, 0.58f);
                        }
                    }

                    if (_armedTimer <= 0f)
                    {
                        _timerStage = 2;
                        _armedTimer = GameConstants.TIMER_RING_DURATION_SEC;
                        _pulseTimer = 0f;
                    }
                }
                else if (_timerStage == 2)
                {
                    _armedTimer -= dt;
                    _pulseTimer -= dt;
                    if (_pulseTimer <= 0f)
                    {
                        _pulseTimer = 0.45f;
                        if (_itemSpatialSrc != null && _timerRingClip != null)
                        {
                            _itemSpatialSrc.pitch = UnityEngine.Random.Range(0.98f, 1.03f);
                            _itemSpatialSrc.PlayOneShot(_timerRingClip, 0.92f);
                        }
                        AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, transform.position, 32f, 3, 0);
                    }

                    if (_armedTimer <= 0f)
                    {
                        _timerStage = 3;
                        _armedThrow = false;
                    }
                }
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isFragile || _isShattered || _isHeld) return;
            if (collision.relativeVelocity.magnitude >= shatterSpeedMps)
            {
                _isShattered = true;
                AcousticBus.Emit(AcousticEventId.ACT_VIAL_SHATTER, transform.position, 28f, 1, 0);
                BombDollyController dolly = FindAnyObjectByType<BombDollyController>();
                if (dolly != null)
                {
                    dolly.ApplyHeatDelta(18f);
                    dolly.TriggerBumpImpact(0.85f, transform.position);
                }

                if (!_applyingNetwork && _netSync != null && _netSync.IsSpawned && _netSync.IsServerInitialized)
                {
                    _netSync.RpcNotifyShatter(transform.position);
                }

                OnVialShattered?.Invoke(this);
                gameObject.SetActive(false);
            }
        }

        private void EnsureFlareVfxAndAudio(bool isThermite)
        {
            if (_flareSparkPs == null)
            {
                GameObject spGo = new GameObject("FlareIgnitionSparks");
                spGo.transform.SetParent(transform, false);
                spGo.transform.localPosition = new Vector3(0f, 0.04f, 0.14f);
                _flareSparkPs = spGo.AddComponent<ParticleSystem>();
                var sm = _flareSparkPs.main;
                sm.playOnAwake = false; sm.loop = false; sm.maxParticles = 48;
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.52f);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.8f);
                sm.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.048f);
                sm.startColor = isThermite ? new Color(1.0f, 0.88f, 0.58f, 1f) : new Color(1.0f, 0.42f, 0.22f, 1f);
                sm.gravityModifier = 1.25f;
                sm.simulationSpace = ParticleSystemSimulationSpace.World;
                var sem = _flareSparkPs.emission; sem.enabled = false;
                var ssh = _flareSparkPs.shape; ssh.shapeType = ParticleSystemShapeType.Cone; ssh.angle = 36f; ssh.radius = 0.03f;
                if (KlaxonVfxMaterials.ImpactSparks != null)
                {
                    spGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.ImpactSparks;
                }
            }

            if (_flareSmokePs == null)
            {
                GameObject smGo = new GameObject("FlareSmokePlume");
                smGo.transform.SetParent(transform, false);
                smGo.transform.localPosition = new Vector3(0f, 0.05f, 0.14f);
                _flareSmokePs = smGo.AddComponent<ParticleSystem>();
                var mm = _flareSmokePs.main;
                mm.playOnAwake = false; mm.loop = false; mm.maxParticles = 32;
                mm.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
                mm.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
                mm.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.36f);
                mm.startColor = isThermite ? new Color(0.92f, 0.86f, 0.80f, 0.34f) : new Color(0.84f, 0.38f, 0.34f, 0.32f);
                mm.gravityModifier = -0.18f;
                mm.simulationSpace = ParticleSystemSimulationSpace.World;
                var mem = _flareSmokePs.emission; mem.enabled = false;
                if (KlaxonVfxMaterials.CorditeSmoke != null)
                {
                    smGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.CorditeSmoke;
                }
            }

            if (_flareEmberPs == null)
            {
                GameObject emGo = new GameObject("FlareEmberTrail");
                emGo.transform.SetParent(transform, false);
                emGo.transform.localPosition = new Vector3(0f, 0.04f, 0.14f);
                _flareEmberPs = emGo.AddComponent<ParticleSystem>();
                var emm = _flareEmberPs.main;
                emm.playOnAwake = false; emm.loop = false; emm.maxParticles = 48;
                emm.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.78f);
                emm.startSpeed = new ParticleSystem.MinMaxCurve(0.85f, 2.6f);
                emm.startSize = new ParticleSystem.MinMaxCurve(0.028f, 0.062f);
                emm.startColor = isThermite ? new Color(1.0f, 0.78f, 0.42f, 1f) : new Color(1.0f, 0.24f, 0.14f, 1f);
                emm.gravityModifier = 0.25f;
                emm.simulationSpace = ParticleSystemSimulationSpace.World;
                var eem = _flareEmberPs.emission; eem.enabled = false;
                Material emberMat = KlaxonVfxMaterials.EmberGlow ?? KlaxonVfxMaterials.ImpactSparks;
                if (emberMat != null)
                {
                    emGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = emberMat;
                }
            }

            EnsureSpatialAudioSource();
            if (_flareHissLoop == null)
            {
                const int sr = 22050;
                int len = sr;
                float[] buf = new float[len];
                var rng = new System.Random(1987);
                float lp = 0f;
                for (int i = 0; i < len; i++)
                {
                    float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = Mathf.Lerp(lp, n, 0.24f);
                    float sputter = rng.NextDouble() < 0.015 ? 0.45f : 0f;
                    buf[i] = Mathf.Clamp((n - lp) * 0.42f + sputter * n, -1f, 1f);
                }
                _flareHissLoop = AudioClip.Create("Klaxon_FlareBurnHiss", len, 1, sr, false);
                _flareHissLoop.SetData(buf, 0);
            }
        }

        private void StartFlareBurnEffects(bool isThermite)
        {
            if (_flareSparkPs != null) _flareSparkPs.Emit(isThermite ? 26 : 16);
            if (_flareSmokePs != null) _flareSmokePs.Emit(6);
            if (_itemSpatialSrc != null && _flareHissLoop != null)
            {
                _itemSpatialSrc.clip = _flareHissLoop;
                _itemSpatialSrc.loop = true;
                _itemSpatialSrc.volume = isThermite ? 0.56f : 0.42f;
                _itemSpatialSrc.pitch = isThermite ? 1.15f : 0.96f;
                _itemSpatialSrc.Play();
            }
        }

        private void StopFlareBurnEffects()
        {
            if (_itemSpatialSrc != null && _itemSpatialSrc.isPlaying) _itemSpatialSrc.Stop();
        }

        private void EnsureTimerAudio()
        {
            EnsureSpatialAudioSource();
            const int sr = 22050;
            if (_timerTickClip == null)
            {
                int len = (int)(sr * 0.04f);
                float[] b = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    b[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 2400f) * Mathf.Exp(-t * 160f) * 0.72f, -1f, 1f);
                }
                _timerTickClip = AudioClip.Create("Klaxon_TimerTick", len, 1, sr, false);
                _timerTickClip.SetData(b, 0);
            }

            if (_timerRingClip == null)
            {
                int len = (int)(sr * 0.36f);
                float[] b = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float trill = Mathf.Sin(t * Mathf.PI * 2f * 26f) > 0f ? 1f : 0.25f;
                    float bell = Mathf.Sin(t * Mathf.PI * 2f * 1880f) * 0.45f + Mathf.Sin(t * Mathf.PI * 2f * 2840f) * 0.35f;
                    b[i] = Mathf.Clamp(bell * trill * Mathf.Exp(-t * 2.5f), -1f, 1f);
                }
                _timerRingClip = AudioClip.Create("Klaxon_TimerAlarmRing", len, 1, sr, false);
                _timerRingClip.SetData(b, 0);
            }
        }

        private void EnsureSpatialAudioSource()
        {
            if (_itemSpatialSrc != null) return;
            GameObject aGo = new GameObject("ItemSpatialSfx");
            aGo.transform.SetParent(transform, false);
            _itemSpatialSrc = aGo.AddComponent<AudioSource>();
            _itemSpatialSrc.playOnAwake = false;
            _itemSpatialSrc.spatialBlend = 1f;
            _itemSpatialSrc.minDistance = 1.8f;
            _itemSpatialSrc.maxDistance = 26f;
            KlaxonAudioGroups.Route(_itemSpatialSrc, KlaxonAudioChannel.SFX);
        }

        private void EnsureRadioAudio()
        {
            if (_radioSrc != null) return;
            GameObject rObj = new GameObject("RadioDecoyAudio");
            rObj.transform.SetParent(transform, false);
            _radioSrc = rObj.AddComponent<AudioSource>();
            _radioSrc.playOnAwake = false;
            _radioSrc.loop = true;
            _radioSrc.spatialBlend = 1f;
            _radioSrc.minDistance = 2.5f;
            _radioSrc.maxDistance = 36f;
            KlaxonAudioGroups.Route(_radioSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            float dur = 2.4f;
            int len = (int)(sr * dur);
            float[] buf = new float[len];
            var rng = new System.Random(1860);
            float[] notes = { 293.66f, 329.63f, 349.23f, 293.66f, 440f, 392f, 349.23f, 329.63f };
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                int ni = Mathf.Min(notes.Length - 1, (int)(t / (dur / notes.Length)));
                float f = notes[ni];
                float sig = Mathf.Sin(t * Mathf.PI * 2f * f) * 0.45f + Mathf.Sin(t * Mathf.PI * 2f * (f * 2f)) * 0.18f;
                float crackle = (float)(rng.NextDouble() * 2.0 - 1.0) * (rng.NextDouble() < 0.02 ? 0.45f : 0.08f);
                buf[i] = Mathf.Clamp((sig + crackle) * 0.55f, -1f, 1f);
            }
            _radioMusicClip = AudioClip.Create("Greybox_RadioFolkLoop", len, 1, sr, false);
            _radioMusicClip.SetData(buf, 0);
            _radioSrc.clip = _radioMusicClip;
        }
    }
}

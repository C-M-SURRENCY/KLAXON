using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Discoverable physical world item supporting Lethal Company-style 4-slot pickup/drop/use.
    /// Zero starting canteen — items sit on crates, entry shelves, alcove racks, and pedestals.
    /// </summary>
    public sealed class WorldItemPickup : MonoBehaviour, IInteractable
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
        private float _armedTimer;
        private float _pulseTimer;
        private int _timerStage;
        private Light _flareLight;
        private Rigidbody _rb;
        private Collider[] _colliders;
        private Vector3 _initialPos;
        private Quaternion _initialRot;

        public static event Action<WorldItemPickup> OnAnyPickedUp;
        public static event Action<WorldItemPickup> OnVialShattered;

        public WorldItemKind Kind => kind;
        public string DisplayName => displayName;
        public string SlotCode => slotCode;
        public int Charges => charges;
        public int MaxCharges => maxCharges;
        public int ValueRub => _isShattered ? 0 : valueRub;
        public bool IsFragile => isFragile;
        public bool IsShattered => _isShattered;
        public bool IsTwoHanded => kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.Co2Extinguisher;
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
            _ => "[G] Drop"
        };

        public string PromptKey
        {
            get
            {
                if (_isShattered) return "Shattered Vial";
                string suffix = kind == WorldItemKind.Canteen && charges == 0 ? " (Empty)" : string.Empty;
                return $"[E] Take {displayName}{suffix}";
            }
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _initialPos = transform.position;
            _initialRot = transform.rotation;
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
                default:
                    displayName = "Item"; slotCode = "ITM"; charges = 0; maxCharges = 0; break;
            }
        }

        public bool CanInteract(PlayerContext ctx) => !_isHeld && !_isShattered && !_armedThrow;

        public void OnInteractStart(PlayerContext ctx)
        {
            // Handled via PlayerInventory.TryPickup() directly from GreyboxPlayerController.
            OnAnyPickedUp?.Invoke(this);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void SetHeldInInventory(bool held)
        {
            _isHeld = held;
            gameObject.SetActive(!held);
            if (!held && _rb != null)
            {
                _rb.WakeUp();
            }
        }

        public void DropAtWorld(Vector3 worldPos, Vector3 velocityImpulse)
        {
            _isHeld = false;
            transform.SetPositionAndRotation(worldPos, Quaternion.identity);
            gameObject.SetActive(true);

            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.AddForce(velocityImpulse, ForceMode.Impulse);

            if (_colliders == null || _colliders.Length == 0)
            {
                _colliders = GetComponentsInChildren<Collider>(true);
            }

            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = true;
            }
        }

        public void ConsumeCharge()
        {
            charges = Mathf.Max(0, charges - 1);
        }

        public void RefillFull()
        {
            charges = maxCharges;
        }

        public void ArmAsThrownFlare(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _armedTimer = GameConstants.FLARE_DURATION_SEC;
            _pulseTimer = 0f;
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
        }

        public void ArmAsThrownTimer(Vector3 worldPos, Vector3 impulse)
        {
            DropAtWorld(worldPos, impulse);
            _armedThrow = true;
            _timerStage = 1;
            _armedTimer = GameConstants.TIMER_DELAY_SEC;
            _pulseTimer = 0f;
        }

        public void ResetToInitial()
        {
            _isHeld = false;
            _isShattered = false;
            _armedThrow = false;
            _timerStage = 0;
            charges = maxCharges;
            if (_flareLight != null) _flareLight.enabled = false;
            if (_rb != null)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.isKinematic = true;
            }

            transform.SetPositionAndRotation(_initialPos, _initialRot);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_armedThrow) return;

            if (kind == WorldItemKind.SignalFlare)
            {
                _armedTimer -= Time.deltaTime;
                _pulseTimer -= Time.deltaTime;
                if (_flareLight != null)
                {
                    _flareLight.intensity = 4.6f + Mathf.Sin(Time.time * 28f) * 1.4f;
                }

                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = 0.8f;
                    AcousticBus.Emit(AcousticEventId.ACT_FLARE_HISS, transform.position, 26f, 2, 0);
                }

                if (_armedTimer <= 0f)
                {
                    _armedThrow = false;
                    if (_flareLight != null) _flareLight.enabled = false;
                }
            }
            else if (kind == WorldItemKind.WindUpTimer)
            {
                if (_timerStage == 1)
                {
                    _armedTimer -= Time.deltaTime;
                    if (_armedTimer <= 0f)
                    {
                        _timerStage = 2;
                        _armedTimer = GameConstants.TIMER_RING_DURATION_SEC;
                        _pulseTimer = 0f;
                    }
                }
                else if (_timerStage == 2)
                {
                    _armedTimer -= Time.deltaTime;
                    _pulseTimer -= Time.deltaTime;
                    if (_pulseTimer <= 0f)
                    {
                        _pulseTimer = 0.45f;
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

                OnVialShattered?.Invoke(this);
                gameObject.SetActive(false);
            }
        }
    }
}

using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    public interface IUsableDollyItem
    {
        string ItemId { get; }
        CarryType CarryType { get; }
        int Charges { get; }
        bool TryUse(BombDollyController dolly, Vector3 origin, Vector3 forward);
    }

    /// <summary>
    /// Wheel Grease Can: -50% scrape/squeak noise for 90s + slipperier lateral friction (0.62x).
    /// </summary>
    public sealed class WheelGreaseItem : MonoBehaviour, IUsableDollyItem
    {
        private int _charges = 1;
        public string ItemId => "wheel_grease";
        public CarryType CarryType => CarryType.OneHand;
        public int Charges => _charges;

        public bool TryUse(BombDollyController dolly, Vector3 origin, Vector3 forward)
        {
            if (_charges <= 0 || dolly == null) return false;
            _charges--;
            dolly.ApplyNoiseModifier(GameConstants.GREASE_NOISE_MULT, GameConstants.GREASE_DURATION_SEC);
            dolly.RegisterPuddleEnter(GameConstants.GREASE_LATERAL_FRICTION_MULT);
            AcousticBus.Emit(AcousticEventId.ACT_GREASE_APPLY, dolly.transform.position, 6.0f, 0, 0);
            return true;
        }
    }

    /// <summary>
    /// CO2 Extinguisher: 2-hand, 2 charges, -35% heat, clears active steam clouds,
    /// applies knockback impulse in cone and visor fog trigger event.
    /// </summary>
    public sealed class Co2ExtinguisherItem : MonoBehaviour, IUsableDollyItem
    {
        private int _charges = 2;
        public string ItemId => "co2_extinguisher";
        public CarryType CarryType => CarryType.TwoHand;
        public int Charges => _charges;

        public static event Action<Vector3, Vector3, float> OnCo2Blast; // (origin, forward, visorFogSec)

        public bool TryUse(BombDollyController dolly, Vector3 origin, Vector3 forward)
        {
            if (_charges <= 0) return false;
            _charges--;

            if (dolly != null && Vector3.Distance(origin, dolly.transform.position) <= 5.5f)
            {
                dolly.ApplyHeatDelta(GameConstants.CO2_HEAT_DELTA);
            }

            // Clear active steam clouds within range.
            SteamCloud[] clouds = FindObjectsByType<SteamCloud>();
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i] != null && Vector3.Distance(origin, clouds[i].transform.position) <= 8.0f)
                {
                    Destroy(clouds[i].gameObject);
                }
            }

            // Knock back dynamic rigidbodies in cone.
            Collider[] hits = Physics.OverlapSphere(origin, 5.0f);
            for (int i = 0; i < hits.Length; i++)
            {
                Vector3 toTarget = hits[i].transform.position - origin;
                if (toTarget.sqrMagnitude < 0.01f || Vector3.Angle(forward, toTarget) > 40f) continue;
                Rigidbody rb = hits[i].attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForce(forward.normalized * GameConstants.CO2_KNOCKBACK_IMPULSE, ForceMode.Impulse);
                }
            }

            AcousticBus.Emit(AcousticEventId.ACT_CO2_BLAST, origin, 20.0f, 1, 0);
            OnCo2Blast?.Invoke(origin, forward, GameConstants.CO2_VISOR_FOG_SEC);
            return true;
        }
    }

    /// <summary>
    /// Signal Flare: throwable 1-hand decoy emitting loud hiss (26m, priority 2) + red glow for 8s.
    /// </summary>
    public sealed class SignalFlareItem : MonoBehaviour
    {
        private float _remainingSec;
        private float _emitTimer;
        private bool _armed;
        private Light _flareLight;

        public string ItemId => "signal_flare";
        public bool IsArmed => _armed;

        public void Throw(Vector3 impulse)
        {
            Rigidbody rb = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            rb.AddForce(impulse, ForceMode.Impulse);
            Arm();
        }

        public void Arm()
        {
            _armed = true;
            _remainingSec = GameConstants.FLARE_DURATION_SEC;
            _emitTimer = 0f;

            if (_flareLight == null)
            {
                _flareLight = gameObject.AddComponent<Light>();
                _flareLight.type = LightType.Point;
                _flareLight.color = new Color(1f, 0.18f, 0.12f, 1f);
                _flareLight.range = 10f;
                _flareLight.intensity = 4.5f;
            }
        }

        private void Update()
        {
            if (!_armed) return;
            _remainingSec -= Time.deltaTime;
            _emitTimer -= Time.deltaTime;
            if (_emitTimer <= 0f)
            {
                _emitTimer = 0.8f;
                AcousticBus.Emit(AcousticEventId.ACT_FLARE_HISS, transform.position, 26.0f, 2, 0);
            }

            if (_remainingSec <= 0f)
            {
                _armed = false;
                if (_flareLight != null) _flareLight.enabled = false;
            }
        }
    }

    /// <summary>
    /// Wind-Up Timer: throwable pocket decoy, 6s quiet countdown then 2.5s loud ring (32m, priority 3).
    /// </summary>
    public sealed class WindUpTimerItem : MonoBehaviour
    {
        private float _delaySec;
        private float _ringSec;
        private float _pulseTimer;
        private int _stage; // 0 idle, 1 ticking, 2 ringing, 3 spent

        public string ItemId => "windup_timer";
        public int Stage => _stage;

        public void Throw(Vector3 impulse)
        {
            Rigidbody rb = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            rb.AddForce(impulse, ForceMode.Impulse);
            _delaySec = GameConstants.TIMER_DELAY_SEC;
            _ringSec = GameConstants.TIMER_RING_DURATION_SEC;
            _stage = 1;
        }

        private void Update()
        {
            if (_stage == 1)
            {
                _delaySec -= Time.deltaTime;
                if (_delaySec <= 0f)
                {
                    _stage = 2;
                    _pulseTimer = 0f;
                }
            }
            else if (_stage == 2)
            {
                _ringSec -= Time.deltaTime;
                _pulseTimer -= Time.deltaTime;
                if (_pulseTimer <= 0f)
                {
                    _pulseTimer = 0.5f;
                    AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, transform.position, 32.0f, 3, 0);
                }

                if (_ringSec <= 0f)
                {
                    _stage = 3;
                }
            }
        }
    }

    /// <summary>
    /// Coolant Patch: -50% passive heat climb for 45s; emits ACT_PATCH_BURNOUT (22m) on expiry.
    /// </summary>
    public sealed class CoolantPatchItem : MonoBehaviour, IUsableDollyItem
    {
        private int _charges = 1;
        private BombDollyController _activeDolly;
        private float _burnoutTimer;

        public string ItemId => "coolant_patch";
        public CarryType CarryType => CarryType.OneHand;
        public int Charges => _charges;

        public bool TryUse(BombDollyController dolly, Vector3 origin, Vector3 forward)
        {
            if (_charges <= 0 || dolly == null) return false;
            _charges--;
            _activeDolly = dolly;
            _burnoutTimer = GameConstants.COOLANT_PATCH_DURATION_SEC;
            dolly.ApplyHeatRateModifier(GameConstants.COOLANT_PATCH_HEAT_RATE_MULT, GameConstants.COOLANT_PATCH_DURATION_SEC);
            return true;
        }

        private void Update()
        {
            if (_burnoutTimer <= 0f) return;
            _burnoutTimer -= Time.deltaTime;
            if (_burnoutTimer <= 0f && _activeDolly != null)
            {
                AcousticBus.Emit(AcousticEventId.ACT_PATCH_BURNOUT, _activeDolly.transform.position, 22.0f, 1, 0);
                _activeDolly = null;
            }
        }
    }
}

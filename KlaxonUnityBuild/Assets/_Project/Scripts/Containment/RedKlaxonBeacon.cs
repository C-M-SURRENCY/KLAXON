using System.Collections.Generic;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Caged red spinning emergency KLAXON beacon (glass dome + rotating internal reflector + crimson SpotLight).
    /// Dormant dark red dome during normal play; spins up with HDR bloom dome &amp; sweeping crimson cone
    /// when EmergencyKlaxonSystem triggers (Heat >= 80%, Runaway, or Act 3 Evacuation).
    /// BunkerLightManager promotes only the 2 nearest beacons to real-time shadows (ZERO atlas overflow!).
    /// </summary>
    public sealed class RedKlaxonBeacon : MonoBehaviour
    {
        private static readonly List<RedKlaxonBeacon> AllBeacons = new List<RedKlaxonBeacon>(16);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static IReadOnlyList<RedKlaxonBeacon> ActiveRegistry => AllBeacons;

        [SerializeField] private Transform rotorPivot;
        [SerializeField] private Light sweepSpotLight;
        [SerializeField] private Renderer domeRenderer;
        [SerializeField] private float spinDegPerSec = 340f;
        [SerializeField] private float activeSpotIntensity = 48f;
        [SerializeField] private float phaseOffsetDeg;

        private bool _active;
        private MaterialPropertyBlock _mpb;

        public Light SweepSpotLight => sweepSpotLight;
        public bool IsEmergencySpinning => _active;

        private void OnEnable()
        {
            if (!AllBeacons.Contains(this)) AllBeacons.Add(this);
        }

        private void OnDisable()
        {
            AllBeacons.Remove(this);
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (rotorPivot != null) rotorPivot.localRotation = Quaternion.Euler(0f, phaseOffsetDeg, 0f);
            ApplyState(false);
        }

        public void Configure(Transform rotor, Light spot, Renderer dome, float phaseDeg, float intensity = 48f)
        {
            rotorPivot = rotor;
            sweepSpotLight = spot;
            domeRenderer = dome;
            phaseOffsetDeg = phaseDeg;
            activeSpotIntensity = intensity;
            _mpb = new MaterialPropertyBlock();
            if (rotorPivot != null) rotorPivot.localRotation = Quaternion.Euler(0f, phaseDeg, 0f);
            ApplyState(false);
        }

        public void SetEmergencyActive(bool active)
        {
            if (_active == active) return;
            _active = active;
            ApplyState(active);
        }

        private void Update()
        {
            if (!_active) return;

            if (rotorPivot != null)
            {
                rotorPivot.Rotate(0f, spinDegPerSec * Time.deltaTime, 0f, Space.Self);
            }

            if (domeRenderer != null)
            {
                float pulse = 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(Time.time * 6.0f + phaseOffsetDeg * Mathf.Deg2Rad));
                ApplyDomeColor(new Color(1.0f, 0.08f, 0.06f, 1f), 5.6f * pulse);
            }
        }

        private void ApplyState(bool active)
        {
            if (sweepSpotLight != null)
            {
                sweepSpotLight.enabled = active;
                sweepSpotLight.intensity = active ? activeSpotIntensity : 0f;
                sweepSpotLight.color = new Color(1.0f, 0.10f, 0.07f, 1f);
                if (!active) sweepSpotLight.shadows = LightShadows.None;
            }

            if (active)
            {
                ApplyDomeColor(new Color(1.0f, 0.08f, 0.06f, 1f), 5.6f);
            }
            else
            {
                ApplyDomeColor(new Color(0.24f, 0.03f, 0.03f, 1f), 0.06f);
            }
        }

        private void ApplyDomeColor(Color col, float hdrEmissionMult)
        {
            if (domeRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            domeRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(EmissionColorId, col * hdrEmissionMult);
            domeRenderer.SetPropertyBlock(_mpb);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Enforces a strict URP 2048x2048 shadow-atlas budget (ZERO overflow warnings!).
    /// - Normal mode: Helmet Flashlight (1 Spot map) + N nearest hero BunkerLightFixture SpotLights (default 2).
    /// - Emergency KLAXON mode: Helmet Flashlight (1 Spot map) + N nearest active RedKlaxonBeacon SpotLights (default 2).
    /// Kick lights &amp; eye point lights always stay LightShadows.None.
    /// </summary>
    public sealed class BunkerLightManager : MonoBehaviour
    {
        [SerializeField] private int maxHeroShadowLights = 2;
        [SerializeField] private float maxShadowDistanceM = 22.0f;
        [SerializeField] private float updateIntervalSec = 0.22f;

        private readonly List<(Light light, float distSqr)> _candidates = new List<(Light, float)>(24);
        private float _timer;

        private void LateUpdate()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = updateIntervalSec;

            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 camPos = cam.transform.position;
            float maxDistSqr = maxShadowDistanceM * maxShadowDistanceM;

            _candidates.Clear();

            // Clear shadows on ALL managed overhead fixtures & red beacons first!
            IReadOnlyList<BunkerLightFixture> fixtures = BunkerLightFixture.ActiveRegistry;
            for (int i = 0; i < fixtures.Count; i++)
            {
                BunkerLightFixture f = fixtures[i];
                if (f == null || f.FixtureLight == null) continue;
                f.FixtureLight.shadows = LightShadows.None;
                if (!EmergencyKlaxonSystem.IsEmergencyActive && f.IsHeroShadowCandidate && !f.IsBlackedOut &&
                    f.FixtureLight.enabled && f.FixtureLight.type == LightType.Spot)
                {
                    float dSqr = (f.transform.position - camPos).sqrMagnitude;
                    if (dSqr <= maxDistSqr) _candidates.Add((f.FixtureLight, dSqr));
                }
            }

            IReadOnlyList<RedKlaxonBeacon> beacons = RedKlaxonBeacon.ActiveRegistry;
            for (int i = 0; i < beacons.Count; i++)
            {
                RedKlaxonBeacon b = beacons[i];
                if (b == null || b.SweepSpotLight == null) continue;
                b.SweepSpotLight.shadows = LightShadows.None;
                if (EmergencyKlaxonSystem.IsEmergencyActive && b.IsEmergencySpinning && b.SweepSpotLight.enabled)
                {
                    float dSqr = (b.transform.position - camPos).sqrMagnitude;
                    if (dSqr <= maxDistSqr) _candidates.Add((b.SweepSpotLight, dSqr));
                }
            }

            _candidates.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));
            int count = Mathf.Min(maxHeroShadowLights, _candidates.Count);
            for (int i = 0; i < count; i++)
            {
                _candidates[i].light.shadows = LightShadows.Soft;
            }
        }
    }
}

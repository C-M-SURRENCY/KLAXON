using System.Collections.Generic;
using Klaxon.Containment;
using UnityEngine;

namespace Klaxon.AI
{
    /// <summary>
    /// Monster Light-Kill Aura attached to the Geiger Hunter.
    /// Sweeps nearby BunkerLightFixtures within radius (~5.0m): triggers a sharp electrical stutter
    /// then pops them pitch black with a relay click so players track the monster by dying lights!
    /// </summary>
    public sealed class LightDisruptor : MonoBehaviour
    {
        [SerializeField] private float disruptRadiusM = 5.2f;
        [SerializeField] private float pollIntervalSec = 0.12f;

        private float _timer;
        private GeigerHunterAI _hunterAi;

        private void Awake()
        {
            _hunterAi = GetComponent<GeigerHunterAI>();
        }

        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = pollIntervalSec;

            // Only pop overhead lights when physically active in hallways (not dormant or hidden in ducts).
            if (_hunterAi != null && (_hunterAi.State == HunterState.Dormant || _hunterAi.State == HunterState.InVentTransit))
            {
                return;
            }

            IReadOnlyList<BunkerLightFixture> fixtures = BunkerLightFixture.ActiveRegistry;
            float rSqr = disruptRadiusM * disruptRadiusM;
            Vector3 myPos = transform.position;

            for (int i = 0; i < fixtures.Count; i++)
            {
                BunkerLightFixture f = fixtures[i];
                if (f == null) continue;
                Vector3 delta = f.transform.position - myPos;
                // Ignore vertical ceiling delta so 3.5m high fixtures always trigger cleanly!
                delta.y *= 0.35f;
                if (delta.sqrMagnitude <= rSqr)
                {
                    f.TriggerMonsterDisruption();
                }
            }
        }
    }
}

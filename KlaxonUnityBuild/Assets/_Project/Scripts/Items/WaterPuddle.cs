using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Water puddle spawned under canteen steam cooling discharge.
    /// Reduces bomb dolly lateral friction to PUDDLE_LATERAL_FRICTION_MULT (0.55f).
    /// </summary>
    public sealed class WaterPuddle : MonoBehaviour
    {
        [SerializeField] private float radiusM = GameConstants.PUDDLE_RADIUS_M;
        [SerializeField] private float lateralFrictionMult = GameConstants.PUDDLE_LATERAL_FRICTION_MULT;
        [SerializeField] private float lifetimeSec = 25.0f;

        private BombDollyController _activeDolly;

        public float RadiusM => radiusM;
        public float LateralFrictionMult => lateralFrictionMult;

        public void Initialize(float radius, float frictionMult, float durationSec = 25.0f)
        {
            radiusM = radius;
            lateralFrictionMult = frictionMult;
            lifetimeSec = durationSec;
            transform.localScale = new Vector3(radius * 2f, 0.02f, radius * 2f);
        }

        private void Update()
        {
            if (lifetimeSec > 0f)
            {
                lifetimeSec -= Time.deltaTime;
                if (lifetimeSec <= 0f)
                {
                    Destroy(gameObject);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            BombDollyController dolly = other.GetComponentInParent<BombDollyController>();
            if (dolly != null && _activeDolly != dolly)
            {
                _activeDolly = dolly;
                dolly.RegisterPuddleEnter(lateralFrictionMult);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            BombDollyController dolly = other.GetComponentInParent<BombDollyController>();
            if (dolly != null && _activeDolly == dolly)
            {
                dolly.RegisterPuddleExit();
                _activeDolly = null;
            }
        }

        private void OnDestroy()
        {
            if (_activeDolly != null)
            {
                _activeDolly.RegisterPuddleExit();
                _activeDolly = null;
            }
        }
    }
}

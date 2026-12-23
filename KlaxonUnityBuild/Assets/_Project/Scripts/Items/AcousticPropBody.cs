using Klaxon.Acoustics;
using Klaxon.Data;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Attaches to thrown items and kickable ambient bunker clutter (cans/cones/crates).
    /// Routes collisions into AcousticBus scaled by (mass * impactSpeed) with cooldown gating,
    /// using ContinuousDynamic + Interpolate so fast throws never tunnel through walls.
    /// Lightweight clutter props gently yield and never fight or snag the heavy 380 kg bomb dolly.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class AcousticPropBody : MonoBehaviour
    {
        [SerializeField] private PhysicsFeelConfigSO feelConfig;
        [SerializeField] private float minImpactSpeedMps = 1.6f;
        [SerializeField] private float acousticRadiusScale = 1.8f;
        [SerializeField] private float impactCooldownSec = 0.35f;
        [SerializeField] private bool ignoreDollyCollision = true;
        [SerializeField] private AcousticEventId impactEventId = AcousticEventId.ACT_FOOTSTEP_SPRINT;

        private Rigidbody _rb;
        private float _cooldownTimer;
        private Collider _ownCollider;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _ownCollider = GetComponent<Collider>();
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;

            if (ignoreDollyCollision && _ownCollider != null)
            {
                IgnoreAllDollyColliders();
            }
        }

        public void Configure(PhysicsFeelConfigSO cfg, bool isClutter = true)
        {
            feelConfig = cfg;
            ignoreDollyCollision = isClutter;
            if (cfg != null)
            {
                minImpactSpeedMps = cfg.propImpactMinSpeedMps;
                acousticRadiusScale = cfg.propImpactAcousticScale;
                impactCooldownSec = cfg.propImpactCooldownSec;
            }
        }

        private void IgnoreAllDollyColliders()
        {
            GameObject dolly = GameObject.Find("BombDolly");
            if (dolly == null || _ownCollider == null) return;
            Collider[] dollyCols = dolly.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < dollyCols.Length; i++)
            {
                if (dollyCols[i] != null && !dollyCols[i].isTrigger)
                {
                    Physics.IgnoreCollision(_ownCollider, dollyCols[i], true);
                }
            }
        }

        private void Update()
        {
            if (_cooldownTimer > 0f)
            {
                _cooldownTimer = Mathf.Max(0f, _cooldownTimer - Time.deltaTime);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_cooldownTimer > 0f || collision == null) return;
            float speed = collision.relativeVelocity.magnitude;
            float minSpd = feelConfig != null ? feelConfig.propImpactMinSpeedMps : minImpactSpeedMps;
            if (speed < minSpd) return;

            float cd = feelConfig != null ? feelConfig.propImpactCooldownSec : impactCooldownSec;
            float scale = feelConfig != null ? feelConfig.propImpactAcousticScale : acousticRadiusScale;
            _cooldownTimer = cd;

            float mass = _rb != null ? Mathf.Clamp(_rb.mass, 0.35f, 12f) : 1f;
            float radius = Mathf.Clamp(mass * speed * scale, 4.5f, 26f);
            AcousticBus.Emit(impactEventId, transform.position, radius, 0, 0);
        }
    }
}

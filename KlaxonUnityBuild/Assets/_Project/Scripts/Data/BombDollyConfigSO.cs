using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    /// <summary>
    /// Legacy/structural tuning ScriptableObject for the bomb dolly (suspension geometry, camera bob, cradle sway).
    /// NOTE: PhysicsFeelConfig.asset is the SINGLE SOURCE OF TRUTH for live mass, drive accel/speed,
    /// steering, handbrake, and heat penalties at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "BombDollyConfig", menuName = "Klaxon/Bomb Dolly Config")]
    public sealed class BombDollyConfigSO : ScriptableObject
    {
        [Header("Chassis Rigidbody (Hundreds of Kilos of Steel & Lead)")]
        public float massKg = 380f;
        public Vector3 centerOfMassOffset = new Vector3(0f, -0.38f, 0f);
        public float linearAirDamping = 0.14f;
        public float angularAirDamping = 1.95f;
        public float pitchDipTorquePerMps2 = 210f; // heavy nose dip on hard stop / rear squat on pull

        [Header("4-Point Raycast Suspension (Deeper Sag & Rebound)")]
        public float suspensionRestLengthM = 0.26f;
        public float wheelRadiusM = 0.16f;
        public float suspensionSpringK = 13800f;   // +20% stiffened heavy steel thump
        public float suspensionDamperC = 1954f;    // +32% damped (no boat bobbing!)
        public float maxSuspensionForceN = 7200f;
        public Vector3[] wheelMountLocalPositions =
        {
            new Vector3(-0.48f, 0.30f, +0.82f), // FL
            new Vector3(+0.48f, 0.30f, +0.82f), // FR
            new Vector3(-0.48f, 0.30f, -0.82f), // RL
            new Vector3(+0.48f, 0.30f, -0.82f)  // RR
        };

        [Header("Directional Rolling vs Lateral Caster Friction")]
        public float rollingFrictionCoeff = 0.94f;       // dense planted heavy steel roll resistance
        public float brakeSlideFactor = 0.92f;           // plants firmly on release (~0.35–0.55m coast!)
        public float fourGripBrakeMult = 2.05f;          // crisp firm stop when crew stops together
        public float lateralGripCoeff = 5.2f;            // grippy sideways when slow
        public float lateralSlideThresholdMps = 1.30f;   // breaks into caster slide on sharp turns
        public float lateralSlideGripMult = 0.24f;       // slippery slide once broken loose
        public float puddleLateralFrictionMult = GameConstants.PUDDLE_LATERAL_FRICTION_MULT; // 0.55

        [Header("Clamped PD Handle Spring (F = k*error - c*relVel)")]
        public float handleSpringK = 1950f;
        public float handleDamperC = 420f;
        public float handleMaxForceN = 2200f;
        public float handleBreakDistM = 2.15f;

        [Header("Hand-Count Scaling (1 = Heavy Strain, 4 = Smooth Cruise)")]
        public float soloMaxSpeedMps = 0.80f;
        public float twoGripMaxSpeedMps = 1.55f;
        public float threeGripMaxSpeedMps = 2.55f;
        public float fourGripMaxSpeedMps = 3.90f;
        public float soloForceMult = 0.36f;       // ~790 N vs 380 kg => ~1.2–1.5s ramp-up
        public float twoGripForceMult = 0.62f;
        public float threeGripForceMult = 0.90f;
        public float fourGripForceMult = 1.32f;

        [Header("Player Handle-Grip Coupling (Zero Stuck-In-Cart)")]
        public float gripStandoffDistM = 0.90f;
        public float gripMinStandoffM = 0.74f;
        public float gripMaxStandoffM = 1.12f;
        public float gripLateralLimitM = 0.56f;
        public float gripLookSensitivityMult = 0.42f;
        public float gripStrafeSpeedMult = 0.52f;
        public float gripStrainLeadM = 0.58f;
        public float releaseClearanceMarginM = 0.14f;
        public float releasePushOutSpeedMps = 4.5f;

        [Header("Camera Sway, Bob & Arm Strain")]
        public float soloCameraDropM = 0.085f;
        public float soloCameraBobAmpM = 0.032f;
        public float soloCameraBobFreqHz = 1.9f;
        public float strainArmDropM = 0.045f;
        public float cameraRollSwayDeg = 2.8f;
        public float cameraTurnLagDeg = 1.4f;

        [Header("Fun Jank, Wobble & Cradle Sway")]
        public float soloOffAxisPullTorqueNm = 240f;
        public float rhythmicWobbleTorqueNm = 210f;
        public float wobbleFrequencyHz = 2.1f;
        public float uprightSpringNm = 1650f;
        public float uprightDamperNm = 310f;
        public float casingSwayMaxDeg = 9.0f;
        public float casingSwaySpringK = 28f;
        public float casingSwayDamperC = 3.8f;
        public float cradleClunkAngleDeg = 4.2f;
        public float cradleClunkCooldownSec = 0.48f;

        [Header("Scrape, Impact & Heat")]
        public float sectorPassiveHeatScale = 0.85f;
        public float wallScrapeMinSpeedMps = GameConstants.DOLLY_WALL_SCRAPE_MIN_SPEED_MPS;
        public float wallScrapeCooldownSec = GameConstants.DOLLY_WALL_SCRAPE_COOLDOWN_SEC;
        public float wallScrapeHeatPenalty = GameConstants.WALL_SCRAPE_HEAT_PENALTY;
        public float wallScrapeIntegrityDamage = GameConstants.SCRAPE_INTEGRITY_DAMAGE;
        public float dropTiltDeg = GameConstants.DOLLY_DROP_TILT_DEG;
        public float dropCooldownSec = GameConstants.DOLLY_DROP_COOLDOWN_SEC;
        public float dropHeatPenalty = GameConstants.DROP_HEAT_PENALTY;
        public float dropIntegrityDamage = GameConstants.DROP_INTEGRITY_DAMAGE;

        [Header("Audio / Visual Juice")]
        public float cameraShakeIntensity = 0.16f;
        public float cameraShakeDurationSec = 0.28f;
        public float wheelRattleBasePitch = 0.60f;
        public float wheelRattleMaxPitch = 1.55f;
        public float rumbleBaseVolume = 0.06f;
        public float rumbleMaxVolume = 0.50f;
        public float sharpTurnStrainThreshold = 0.85f;
    }
}

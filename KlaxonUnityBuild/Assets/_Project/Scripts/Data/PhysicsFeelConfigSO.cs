using UnityEngine;

namespace Klaxon.Data
{
    /// <summary>
    /// Single unified tuning ScriptableObject for live Play-mode adjustment of:
    /// - Smooth non-lurchy bomb cart drive, look-direction steering, free-look &amp; handbrake
    /// - Exterior/Interior atmosphere blend &amp; Geiger-proximity flashlight flicker
    /// - Geiger Hunter depth gate, slow dread speeds, hearing &amp; audio occlusion
    /// - EOD player movement, crouch, jump, impulse knockback, lean/bob &amp; charged throwing
    /// </summary>
    [CreateAssetMenu(fileName = "PhysicsFeelConfig", menuName = "Klaxon/Physics Feel Config")]
    public sealed class PhysicsFeelConfigSO : ScriptableObject
    {
        [Header("1. Bomb Cart 6-DOF Omnidirectional Swivel-Caster Drive (Single Source of Truth)")]
        public float forceRampSec = 0.16f;                 // crisp responsive ramp (0.16s)
        public float maxAccel1Hand = 2.40f;                // m/s^2 (heavy & nimble solo!)
        public float maxAccel2Hand = 3.05f;
        public float maxAccel3Hand = 3.65f;
        public float maxAccel4Hand = 4.25f;
        public float maxSpeed1Hand = 1.35f;                // m/s (forward, back, diagonal, omni)
        public float maxSpeed2Hand = 1.85f;
        public float maxSpeed3Hand = 2.35f;
        public float maxSpeed4Hand = 2.85f;
        public float lateralCrabComfortMult = 0.85f;       // slight comfort factor on pure lateral crabbing
        public float isotropicRollingFriction = 0.94f;     // dense planted rolling resistance (no ice skating!)
        public float idleStopDampingMult = 2.6f;           // extra firm settle when no WASD input is held (~0.35–0.55m coast)
        public float puddleGripMult = 0.48f;               // hilarious all-axis drift on wet puddles
        public float rotateTorqueNm = 1450f;               // fine Q/R pivot torque while gripping
        public float uprightSpringNm = 2050f;              // firm anti-flip restoring spring (dense feel)
        public float uprightDamperNm = 440f;
        public float dropTiltTriggerDeg = 32.0f;           // violent tilt > 32° triggers Drop penalty
        public Vector3 dollyCenterOfMassOffset = new Vector3(0f, -0.44f, 0f);
        public float lookSteerDeadzoneDeg = 12.0f;
        public float lookSteerKp = 2200f;
        public float lookSteerKd = 980f;
        public float maxSteerTorqueNm = 2400f;
        public float maxTurnRateDegPerSec = 58.0f;
        public float crewAngularDamp = 6.8f;               // crisp planted pivot damping (stops where aimed!)
        public float freeLookMaxAngleDeg = 140.0f;         // Alt over-shoulder glance clamp
        public float handbrakeClampRate = 11.0f;           // Shift/Space wheel clamp deceleration
        public float handbrakeHeatPerSec = 4.5f;           // subtle heat tick if slammed at speed
        public float handbrakeMinSpeedForHeat = 1.0f;
        public float puddleTrackDurationSec = 10.0f;
        public float puddleTrackSpacingM = 0.44f;

        [Header("2. Atmosphere Blend & Flashlight Horror Juice")]
        public float exteriorAmbientIntensity = 0.92f;
        public float interiorAmbientIntensity = 0.90f;    // Readable dim slate-teal baseline (never crushed gamma-black!)
        public float emergencyAmbientIntensity = 0.42f;   // Drops during red spinning KLAXON takeover while staying readable
        public float exteriorReflectionIntensity = 1.0f;
        public float interiorReflectionIntensity = 0.25f;  // Subtle steel/enamel/wet concrete rim highlights
        public Color exteriorAmbientColor = new Color(0.62f, 0.66f, 0.65f, 1f);
        public Color interiorAmbientColor = new Color(0.14f, 0.16f, 0.18f, 1f);
        public Color exteriorFogColor = new Color(0.32f, 0.34f, 0.32f, 1f);
        public Color interiorFogColor = new Color(0.071f, 0.090f, 0.114f, 1f); // #12171D crisp slate
        public float exteriorFogDensity = 0.008f;
        public float interiorFogDensity = 0.009f;         // Far-only linear depth fog (14m-46m — zero milky soup!)
        public float exteriorFogStart = 18.0f;
        public float exteriorFogEnd = 68.0f;
        public float interiorFogStart = 14.0f;
        public float interiorFogEnd = 46.0f;
        public float zoneBlendSpeed = 3.2f;
        public float hunterFlickerStartDistM = 11.0f;
        public float hunterFlickerMaxDistM = 3.2f;

        [Header("3. Geiger Hunter AI Pacing, Dread Director & Vent Network")]
        public float hunterAwakenDepthZ = 18.0f;           // fallback depth gate when no spine waypoints
        public float hunterAwakenSpineProgress = 0.38f;    // >= 38% into generated spine triggers giant vent burst
        public float hunterAwakenLoudNoiseRadiusM = 24.0f; // loud noise spike >= 24m wakes dormant Hunter
        public float hunterStalkSpeedMps = 1.35f;          // deliberate, eerie creeping stalk
        public float hunterInvestigateSpeedMps = 1.85f;    // following sounds / manual doors
        public float hunterPursuitSpeedMps = 2.45f;        // slow dread chase (< sprint 6.8 m/s, > solo push 1.25 m/s)
        public float hunterEnragedPursuitSpeedMps = 2.85f; // Act 3 KLAXON cap (still outrunnable on foot!)
        public float hunterRetreatToVentSpeedMps = 2.55f;  // retreat scramble into nearest vent node
        public float hunterVentTransitSpeedMps = 5.5f;     // audio-only overhead duct travel speed
        public float hunterTelegraphMinSec = 0.90f;        // freeze + head-cock + eye-flare beat before pursuit
        public float hunterTelegraphMaxSec = 1.40f;
        public float hunterAttackWindUpSec = 0.55f;        // visible claw raise before swipe lands
        public float hunterAttackDamage = 55.0f;           // 2 hits to kill (100 HP)
        public float hunterChaseGiveUpSec = 14.0f;         // max failed chase before retreating to vent
        public float hunterLostTargetGiveUpSec = 8.0f;     // max lost detection before retreating to vent
        public float hunterVentCooldownMinSec = 25.0f;     // hidden duct relief beat min
        public float hunterVentCooldownMaxSec = 40.0f;     // hidden duct relief beat max
        public float hunterVentExitMinDistM = 14.0f;       // never emerge on top of BombDolly / players
        public float hunterVentExitMaxDistM = 22.0f;
        public float hunterCrawlBlendSec = 0.45f;          // hunched <-> low vent crawl posture blend time
        public float hunterHearThreshold = 0.22f;
        public float hunterClosePursuitDistM = 14.0f;      // dread sight/hearing trigger distance for Telegraph
        public float hunterOcclusionWallCutoffHz = 850f;
        public float hunterOcclusionClearCutoffHz = 22000f;

        [Header("4. EOD Player Movement, Crouch, Impulse & Lean")]
        public float walkSpeedMps = 3.9f;
        public float sprintSpeedMps = 6.8f;
        public float crouchSpeedMps = 2.15f;
        public float groundAccelMps2 = 28.0f;
        public float groundDecelMps2 = 24.0f;
        public float airAccelMps2 = 9.5f;
        public float standHeightM = 1.60f;
        public float crouchHeightM = 1.05f;
        public float crouchLerpSpeed = 11.0f;
        public float jumpHeightM = 1.12f;
        public float gravity = -21.5f;
        public float fallGravityMult = 1.50f;
        public float coyoteTimeSec = 0.14f;
        public float jumpBufferSec = 0.14f;
        public float telemetryCoreSpeedMult = 0.78f;       // ~22% slower when carrying 2-hand core
        public float puddleTractionMult = 0.56f;
        public float impulseDragPerSec = 9.0f;
        public float sprintFovBoostDeg = 4.5f;
        public float strafeRollDeg = 0.45f;
        public float torsoLeanMaxDeg = 8.5f;
        public float waddleAmpDeg = 3.4f;

        [Header("5. Prop Throwing & Acoustic Impacts")]
        public float throwChargeTimeSec = 1.05f;
        public float throwMinSpeedMps = 4.2f;
        public float throwMaxSpeedMps = 14.5f;
        public float dropForwardSpeedMps = 2.1f;
        public float propImpactAcousticScale = 1.8f;
        public float propImpactMinSpeedMps = 1.6f;
        public float propImpactCooldownSec = 0.35f;
        [Header("6. Bomb Heat & Balance (Single Source of Truth)")]
        public float dollyMassKg = 360f;
        public float sector1PassiveHeatScale = 0.72f;
        public float wallScrapeHeatPenalty = 5.0f;
        public float wallScrapeIntegrityDamage = 8.0f;
        public float doorBumpHeatPenalty = 4.0f;
        public float doorBumpIntegrityDamage = 6.0f;
        public float doorBumpCooldownSec = 1.25f;
        public float hunterBombSlashHeat = 12.0f;
        public float hunterBombSlashDamage = 18.0f;
        public float hunterBombSlashCooldownSec = 3.5f;
        [Header("8. Watchman Light-Locked Stalker & Flashlight/Nagant")]
        public float watchmanStalkSpeedMps = 2.70f;
        public float watchmanAttackDamage = 45.0f;
        public float watchmanAttackWindUpSec = 0.48f;
        public float flashlightIntensity = 33.0f;
        public float flashlightInnerAngleDeg = 22.0f;
        public float flashlightOuterAngleDeg = 58.0f;
        public float flashlightShadowNearPlane = 0.26f;
        public float nagantBodyStunSec = 3.5f;
        public float nagantHeadshotStunSec = 5.5f;
        public float nagantAcousticRadiusM = 42.0f;
        public float nagantNearBombHeatTick = 3.0f;
    }
}

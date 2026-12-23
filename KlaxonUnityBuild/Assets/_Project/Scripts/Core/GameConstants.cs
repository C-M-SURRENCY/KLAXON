namespace Klaxon.Core
{
    public static class GameConstants
    {
        // Network & Simulation
        public const int MAX_PLAYERS = 4;
        public const float FIXED_TIMESTEP_SEC = 0.02f; // 50 Hz physics
        public const int NET_TICK_RATE_HZ = 30;
        public const float VOICE_PROXIMITY_MAX_DIST_M = 22.0f;
        public const float VOICE_PROXIMITY_MIN_DIST_M = 2.0f;

        // Core Loop
        public const int TOTAL_SECTORS = 3;
        public const float STAGING_BAY_BREATHER_SEC = 60.0f;
        public const float AIRLOCK_SEAL_HOLD_SEC = 2.0f;
        public const float AMBER_WARNING_SEC = 15.0f;
        public const float DETONATION_WHITE_FLASH_SEC = 0.65f;
        public const float DETONATION_REPLAY_SEC = 4.5f;

        // Bomb Dolly Dimensions & Physics (meters, kg) — NOTE: PhysicsFeelConfig.asset governs live drive/speed/accel/mass feel!
        public const float DOLLY_MASS_KG = 380.0f;
        public const float DOLLY_LINEAR_DRAG = 3.2f;
        public const float DOLLY_ANGULAR_DRAG = 4.8f;
        public const float DOLLY_LENGTH_M = 2.20f;
        public const float DOLLY_WIDTH_M = 1.10f;
        public const float DOLLY_HEIGHT_M = 1.25f;
        public const float DOLLY_TURN_RADIUS_M = 2.45f;
        public const float DOLLY_MAX_TILT_DEG = 28.0f;
        public const float DOLLY_DROP_TILT_DEG = 35.0f;
        public const float DOLLY_DROP_COOLDOWN_SEC = 2.0f;
        public const float DOLLY_HANDLE_SPRING_K = 650.0f;
        public const float DOLLY_HANDLE_DAMPER_C = 85.0f;
        public const float DOLLY_HANDLE_MAX_FORCE_N = 900.0f;
        public const float DOLLY_HANDLE_BREAK_DIST_M = 1.35f;
        public const float DOLLY_WALL_SCRAPE_MIN_SPEED_MPS = 0.45f;
        public const float DOLLY_WALL_SCRAPE_COOLDOWN_SEC = 1.25f;

        // Bomb Heat & Integrity
        public const float BOMB_HEAT_MIN = 0.0f;
        public const float BOMB_HEAT_MAX = 100.0f;
        public const float BOMB_HEAT_START = 15.0f;
        public const float BASE_PASSIVE_HEAT_RATE_PER_SEC = 0.35f;
        public const float WALL_SCRAPE_HEAT_PENALTY = 5.0f;
        public const float DOOR_BUMP_HEAT_PENALTY = 4.0f;
        public const float DROP_HEAT_PENALTY = 15.0f;
        public const float RUNAWAY_THRESHOLD_HEAT = 100.0f;
        public const float RUNAWAY_FUSE_SEC = 4.0f;

        // Integrity Tiers (0 = Intact, 1 = Compromised, 2 = Critical)
        public const float INTEGRITY_TIER_1_MIN_HEAT = 40.0f;
        public const float INTEGRITY_TIER_2_MIN_HEAT = 75.0f;
        public const float INTEGRITY_TIER_1_MAX_HP = 65.0f;
        public const float INTEGRITY_TIER_2_MAX_HP = 35.0f;
        public const float INTEGRITY_START_HP = 100.0f;
        public const float SCRAPE_INTEGRITY_DAMAGE = 8.0f;
        public const float DOOR_BUMP_INTEGRITY_DAMAGE = 6.0f;
        public const float DROP_INTEGRITY_DAMAGE = 25.0f;

        // Procedural Bunker Grid
        public const float GRID_UNIT_M = 4.0f;
        public const float MIN_CORRIDOR_WIDTH_M = 4.0f;    // >= 2 * DOLLY_WIDTH_M + 1.8m margin
        public const float MIN_CORRIDOR_HEIGHT_M = 3.5f;   // >= DOLLY_HEIGHT_M + 2.25m headroom
        public const float MIN_TURN_CLEARANCE_M = 5.4f;    // >= 2 * DOLLY_TURN_RADIUS_M + 0.5m
        public const int MAX_GEN_RETRIES = 12;

        // Containment Station Durations
        public const float BLAST_DOOR_WHEEL_HOLD_SEC = 3.5f;
        public const float BREAKER_FLIP_HOLD_SEC = 1.2f;
        public const float STABILIZER_ROD_HOLD_SEC = 2.0f;
        public const int REQUIRED_COOLANT_BREAKERS = 2;
        public const int REQUIRED_STABILIZER_RODS = 3;

        // Item Constants
        public const float PIPE_REFILL_HOLD_SEC = 3.0f;
        public const float PUDDLE_RADIUS_M = 2.2f;
        public const float PUDDLE_LATERAL_FRICTION_MULT = 0.55f;
        public const float GREASE_LATERAL_FRICTION_MULT = 0.62f;
        public const float GREASE_DURATION_SEC = 90.0f;
        public const float GREASE_NOISE_MULT = 0.50f;
        public const float COOLANT_PATCH_DURATION_SEC = 45.0f;
        public const float COOLANT_PATCH_HEAT_RATE_MULT = 0.50f;
        public const float CANTEEN_STEAM_DURATION_SEC = 6.0f;
        public const float CANTEEN_STEAM_BLIND_RADIUS_M = 4.5f;
        public const float CANTEEN_STEAM_HEAT_DELTA = -25.0f;
        public const float CANTEEN_STEAM_ALERT_RADIUS_M = 18.0f;
        public const float CO2_HEAT_DELTA = -35.0f;
        public const float CO2_KNOCKBACK_IMPULSE = 6.5f;
        public const float CO2_VISOR_FOG_SEC = 2.5f;
        public const float FLARE_DURATION_SEC = 8.0f;
        public const float TIMER_DELAY_SEC = 6.0f;
        public const float TIMER_RING_DURATION_SEC = 2.5f;

        // Economy & Payout
        public const int BASE_CLEAN_DISARM_PAYOUT = 350;
        public const float SQUAD_ALL_EXTRACTED_BONUS_MULT = 1.50f;
        public const float CLEAN_DISARM_NO_DROP_BONUS = 150.0f;
    }
}

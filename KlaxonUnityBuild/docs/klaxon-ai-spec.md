# KLAXON_AI_SPEC.md — Authoritative Machine-Readable Game & Technical Specification

```yaml
spec_version: "1.0.0"
last_updated: "2026-12-21"
project_title: "KLAXON"
root_namespace: "Klaxon"
target_engine: "Unity 6.7 LTS (6000.7.x, pinned)"
render_pipeline: "Universal Render Pipeline (URP)"
ui_framework: "UI Toolkit (.uxml / .uss)"
input_framework: "Unity New Input System (com.unity.inputsystem)"
networking: "FishNet (FirstGearGames) + Facepunch.Steamworks (SteamNetworkingSockets P2P)"
voice: "Dissonance Voice Chat + DissonanceVoiceForFishNet"
dev_hardware: "2019 Intel MacBook Pro (x86_64), macOS Ventura 13+"
demo_target: "Steam Next Fest: 2027-06-14 to 2027-06-21"
launch_target: "Steam 1.0: 2027-09-21 to 2027-09-23"
demo_scope: "1 full 3-sector contract, 1 active enemy (GeigerHunter), 1 biome kit"
launch_price_usd: "7.99 - 9.99"
monetization: "Buy-to-play only. Zero MTX."
```

---

## 1. Hard Invariants & Constraints

### 1.1 Mandatory Invariants

| ID | Constraint | Exact Rule | Verification Check |
| --- | --- | --- | --- |
| `INV-01` | Title & Namespace | Product title is `KLAXON`. Root C# namespace is `Klaxon`. Zero references to any prior working title anywhere in code, namespaces, assets, asmdefs, or strings. | `grep -rni "object-4\|object4" Assets/ ProjectSettings/` returns 0 matches. |
| `INV-02` | Engine Pin | Pin Unity `6000.7.x` (6.7 LTS). Do NOT upgrade to `6000.8+` (Intel x86_64 macOS Editor/Player support is deprecated in 6.6/6.7 and removed in 6.8). | `ProjectSettings/ProjectVersion.txt` matches `^m_EditorVersion: 6000\.7\.`. |
| `INV-03` | Render Pipeline | URP only. Native display resolution (`renderScale = 1.0`). Optional film-grain post-process toggle (`0.0f` to `0.10f`). | `Packages/manifest.json` contains `com.unity.render-pipelines.universal` and NOT `high-definition`. |
| `INV-04` | UI Framework | All menus, HUD, terminals, shop UI, lobby UI, and debug overlays use UI Toolkit (`.uxml` / `.uss`). Zero `UnityEngine.UI` (uGUI) Canvas/TextMeshPro gameplay UI. | Zero `.prefab` or `.unity` references to `UnityEngine.UI.Canvas`. |
| `INV-05` | Input System | Unity New Input System only (`Active Input Handling = Input System Package (New)`). Zero calls to legacy `UnityEngine.Input`. | `grep -rn "UnityEngine\.Input\." Assets/_Project/Scripts/` returns 0 matches. |
| `INV-06` | Networking | Server-authoritative host P2P via FishNet + Facepunch.Steamworks (`SteamNetworkingSockets`). Zero dedicated servers. Use FishNet `SyncVar<T>` class fields (NOT legacy `[SyncVar]` attributes). | All networked scripts inherit `FishNet.Object.NetworkBehaviour` and use `new SyncVar<T>()`. |
| `INV-07` | Voice Chat | Dissonance Voice Chat via FishNet bridge. Proximity spatial audio + bunker wall occlusion + radio static cutoff on airlock seal + blast cut on detonation. | `IVoiceSystem` decouples game code from Dissonance types where possible; Impostor buffer interface defined but gated off. |
| `INV-08` | Valve AI Disclosure (Jan 2026) | ZERO AI-generated shipped art, 3D meshes, textures, audio clips, SFX, music, localization text, or Steam store capsule art. AI coding/debugging agents are permitted for code/specs/tests only. | All shipped assets live under `Assets/_Project/Art/Human/` and `Assets/_Project/Audio/Human/` with artist attribution entries in `ASSET_MANIFEST.json`. |
| `INV-09` | Asset Decoupling | Every gameplay prefab binds human-artist meshes, materials, and `AudioClip` assets through serialized `ScriptableObject` swap-slot configs behind greybox placeholders. | Gameplay compiles and passes PlayMode tests using only `Greybox/` placeholders. |
| `INV-10` | Feature Flags | `ENABLE_FULL_ROSTER` scripting define MUST be OFF (`false`) in June 2027 demo build. Only `GeigerHunter` spawns when OFF. `SoloLooterPunisher` and `RadioImpostor` compile cleanly behind the flag. | Build script verifies `!ENABLE_FULL_ROSTER` for demo profile. |
| `INV-11` | Audio Identity | Signature bunker warning sound is a deep metallic echoing submarine/industrial klaxon siren (Purge-style tension). No vintage "ah-oo-ga" horn. | Verified by human audio asset tag `klaxon_siren_deep_metallic`. |
| `INV-12` | Core Physics | 4-handle spring-physics bomb dolly is server-authoritative in `FixedUpdate` (`fixedDeltaTime = 0.02s`). All clearances derived mathematically from `DollyBounds`. | Physics assertions in `PlayMode` test suite pass with 0/1/2/3/4 grips. |

### 1.2 `DO_NOT_BUILD` (Strict Anti-Scope List)

Coding agents MUST refuse or halt if instructed to implement any of the following without explicit spec revision:

 1. **No microtransactions, battle passes, paid cosmetics, or store APIs** (in-game unlockable cosmetics only).
 2. **No HDRP** features, volumetric fog passes, ray tracing, or deferred+ shader graphs exceeding Intel Mac GPU budget.
 3. **No crunchy 640x480 / PSX downscaling** or mandatory CRT warping filters (native resolution + optional `0–10%` grain toggle only).
 4. **No vintage "ah-oo-ga" horn** or comedic office-parody tone/SFX/UI copy.
 5. **No multi-biome art kits** for the June 2027 Steam Next Fest demo (single brutalist Soviet concrete bunker kit only).
 6. **No dedicated server binaries** or external relay backends outside Steamworks (`SteamNetworkingSockets`).
 7. **No Solo-Looter Punisher or Radio Impostor active spawns** in the demo build (keep strictly behind `ENABLE_FULL_ROSTER`).
 8. **No uGUI (`Canvas`, `Text`, `Button`)** anywhere in runtime menus or HUD.
 9. **No legacy `UnityEngine.Input`** polling anywhere in runtime code.
10. **No AI-generated shipped art, textures, meshes, voice lines, SFX, translations, or capsules.**
11. **No third-party dependency sprawl** outside the locked package list in Section 2.2.

---

## 2. Repository, Unity Folder Layout & Assembly Definitions

### 2.1 Directory Layout

```text
klaxon/
├── AGENTS.md
├── KLAXON_AI_SPEC.md
├── ASSET_MANIFEST.json                 # Human-asset provenance & Valve disclosure audit
├── .gitignore
├── Tools/
│   ├── build_demo_macos_x64.sh         # Unity CLI batchmode demo build
│   ├── build_demo_win64.sh
│   ├── run_tests.sh                    # EditMode + PlayMode batchmode runner
│   └── verify_invariants.sh            # grep checks for INV-01..INV-10
└── UnityProject/
    ├── Packages/manifest.json
    ├── ProjectSettings/
    └── Assets/
        └── _Project/
            ├── Art/
            │   ├── Greybox/            # Primitive placeholders (dev/CI only)
            │   └── Human/              # 100% human-authored shipped meshes/mats/textures
            │       ├── Characters/EOD_Suit/
            │       ├── Props/BombDolly/
            │       ├── Props/Items/
            │       ├── Environment/BunkerKit/
            │       └── Enemies/GeigerHunter/
            ├── Audio/
            │   ├── Greybox/            # Minimal sine/click test tones (never shipped)
            │   └── Human/              # 100% human-authored shipped AudioClips
            ├── Config/
            │   ├── Game/               # ScriptableObject instances
            │   ├── Sectors/
            │   ├── Items/
            │   ├── Cosmetics/
            │   ├── Enemies/
            │   └── Audio/
            ├── Input/
            │   └── KlaxonInputActions.inputactions
            ├── Prefabs/
            │   ├── Core/
            │   ├── Player/
            │   ├── Bomb/
            │   ├── Items/
            │   ├── Chunks/
            │   ├── Interactables/
            │   └── Enemies/
            ├── Scenes/
            │   ├── Boot.unity
            │   ├── MainMenu.unity
            │   ├── StagingBay.unity
            │   └── BunkerRun.unity
            ├── UI/
            │   ├── Styles/             # Shared .uss theme sheets
            │   ├── Menu/               # Main menu, Steam lobby, settings .uxml/.uss
            │   ├── HUD/                # Reticle, heat gauge, hand indicator, stam .uxml/.uss
            │   ├── Shop/               # Staging Bay terminal .uxml/.uss
            │   └── Debug/              # DEBUG_CHEATS overlay .uxml/.uss
            ├── Scripts/
            │   ├── Core/               # Klaxon.Core.asmdef
            │   ├── Data/               # Klaxon.Data.asmdef
            │   ├── Input/              # Klaxon.Input.asmdef
            │   ├── Networking/         # Klaxon.Networking.asmdef
            │   ├── Voice/              # Klaxon.Voice.asmdef
            │   ├── Acoustics/          # Klaxon.Acoustics.asmdef
            │   ├── Player/             # Klaxon.Player.asmdef
            │   ├── BombDolly/          # Klaxon.BombDolly.asmdef
            │   ├── Items/              # Klaxon.Items.asmdef
            │   ├── BunkerGen/          # Klaxon.BunkerGen.asmdef
            │   ├── Containment/        # Klaxon.Containment.asmdef
            │   ├── AI/                 # Klaxon.AI.asmdef
            │   ├── Economy/            # Klaxon.Economy.asmdef
            │   ├── UI/                 # Klaxon.UI.asmdef
            │   ├── Debug/              # Klaxon.Debug.asmdef
            │   └── Editor/             # Klaxon.Editor.asmdef (Editor only)
            └── Tests/
                ├── EditMode/           # Klaxon.Tests.EditMode.asmdef
                └── PlayMode/           # Klaxon.Tests.PlayMode.asmdef
```

### 2.2 Locked Package Dependencies

| Package / Dependency | Source | Purpose |
| --- | --- | --- |
| `com.unity.render-pipelines.universal` | Unity Registry (6000.7-matched) | URP rendering |
| `com.unity.inputsystem` | Unity Registry | New Input System |
| `com.unity.ai.navigation` | Unity Registry | Runtime/baked `NavMeshSurface` |
| `com.unity.test-framework` | Unity Registry | EditMode & PlayMode NUnit tests |
| `com.unity.timeline` | Unity Registry | Detonation replay camera sequence |
| `FishNet` | OpenUPM / Git (pinned commit) | Host-authoritative networking |
| `Facepunch.Steamworks` | Local plugin / Git (pinned commit) | Steam lobbies & `SteamNetworkingSockets` |
| `Dissonance Voice Chat` | Asset Store (pinned version) | Spatial proximity & radio VoIP |
| `DissonanceVoiceForFishNet` | Git (pinned commit) | FishNet transport bridge for Dissonance |

### 2.3 Assembly Definition (`.asmdef`) Dependency DAG

Designed for minimal recompilation blast radius on 2019 Intel MacBook Pro (keep leaf assemblies decoupled; no circular references).

| Assembly | Root Namespace | References | Platform / Define Constraints |
| --- | --- | --- | --- |
| `Klaxon.Core` | `Klaxon.Core` | *(none)* | All |
| `Klaxon.Data` | `Klaxon.Data` | `Klaxon.Core` | All |
| `Klaxon.Input` | `Klaxon.Input` | `Klaxon.Core`, `Unity.InputSystem` | All |
| `Klaxon.Acoustics` | `Klaxon.Acoustics` | `Klaxon.Core`, `Klaxon.Data` | All |
| `Klaxon.Networking` | `Klaxon.Networking` | `Klaxon.Core`, `Klaxon.Data`, `FishNet.Runtime`, `Facepunch.Steamworks` | All |
| `Klaxon.Voice` | `Klaxon.Voice` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Networking`, `DissonanceVoip` | All |
| `Klaxon.BunkerGen` | `Klaxon.BunkerGen` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Networking`, `Unity.AI.Navigation` | All |
| `Klaxon.BombDolly` | `Klaxon.BombDolly` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Acoustics`, `Klaxon.Networking` | All |
| `Klaxon.Items` | `Klaxon.Items` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Acoustics`, `Klaxon.Networking`, `Klaxon.BombDolly` | All |
| `Klaxon.Player` | `Klaxon.Player` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Input`, `Klaxon.Acoustics`, `Klaxon.Networking`, `Klaxon.Voice`, `Klaxon.BombDolly`, `Klaxon.Items` | All |
| `Klaxon.Containment` | `Klaxon.Containment` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Acoustics`, `Klaxon.Networking`, `Klaxon.BombDolly`, `Klaxon.Voice` | All |
| `Klaxon.AI` | `Klaxon.AI` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Acoustics`, `Klaxon.Networking`, `Klaxon.Voice`, `Klaxon.Player`, `Klaxon.BombDolly`, `Unity.AI.Navigation` | All |
| `Klaxon.Economy` | `Klaxon.Economy` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Networking` | All |
| `Klaxon.UI` | `Klaxon.UI` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.Input`, `Klaxon.Networking`, `Klaxon.Voice`, `Klaxon.BombDolly`, `Klaxon.Items`, `Klaxon.Economy`, `Klaxon.Containment` | All |
| `Klaxon.Debug` | `Klaxon.DebugTools` | All runtime assemblies | `DEBUG_CHEATS \|\| UNITY_EDITOR` |
| `Klaxon.Editor` | `Klaxon.Editor` | All runtime assemblies | `Editor` only |
| `Klaxon.Tests.EditMode` | `Klaxon.Tests.EditMode` | `Klaxon.Core`, `Klaxon.Data`, `Klaxon.BunkerGen`, `Klaxon.Acoustics`, `Klaxon.Economy`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner` | `Editor` only, `UNITY_INCLUDE_TESTS` |
| `Klaxon.Tests.PlayMode` | `Klaxon.Tests.PlayMode` | All runtime assemblies except `Klaxon.Editor`, `UnityEngine.TestRunner` | All, `UNITY_INCLUDE_TESTS` |

---

## 3. Canonical Numeric Constants & Config Schemas

### 3.1 Core Run & Sector Table

| Constant / Parameter | Sector 1 | Sector 2 | Sector 3 | Notes |
| --- | --- | --- | --- | --- |
| `sector_index` | `1` | `2` | `3` | 3-sector contract = \~25–30 min total |
| `spine_chunk_count` | `4` | `5` | `6` | Mandatory contiguous main spine |
| `side_room_min` / `max` | `1` / `2` | `2` / `3` | `2` / `4` | Optional dead-end loot/pipe rooms |
| `evac_duration_sec` | `60.0` | `50.0` | `40.0` | Starts after Act 2 containment completes |
| `amber_warning_lead_sec` | `15.0` | `15.0` | `15.0` | Amber klaxon lights before bulkhead 0 begins closing |
| `passive_heat_scale` | `0.85` | `1.00` | `1.20` | Multiplier on `BASE_PASSIVE_HEAT_RATE_PER_SEC` (`0.35%/s`) |
| `effective_passive_heat_pct_s` | `0.2975` | `0.35` | `0.42` | Before `CoolantPatch` (`0.5x`) or modifier |
| `sector_modifier_count` | `0` | `1` | `1` | Random from `SectorModifierType` (S2/S3) |
| `payout_multiplier` | `1.00` | `1.35` | `1.75` | Applied to loot + disarm base payout |
| `staging_bay_duration_sec` | `60.0` | `60.0` | `0.0` | Breather between S1→S2 and S2→S3 |
| `daily_seed_reset_utc` | `00:00:00` | `00:00:00` | `00:00:00` | `seed = FNV1a("KLAXON_" + yyyyMMdd)` |

#### Sector Modifiers (`enum SectorModifierType`)

| Modifier | Exact Mechanical Effect |
| --- | --- |
| `None` | No modifier (Sector 1 always). |
| `Blackout` | Overhead fluorescent fixtures drop to `0.15x` intensity; emergency red/amber strips remain `1.0x`; player headlamps `1.0x`. |
| `HairTriggerCasing` | Wall-scrape and drop heat penalties multiplied by `1.40x` (`+11.2%` scrape, `+21.0%` drop). |
| `BurstPipes` | `2x` active leaking pipe hazards in spine; water puddles spawn automatically (`lateral_friction_mult = 0.60`), pipe refill always available. |
| `DoubleLeak` | Ambient passive heat climb `+25%` (`1.25x` on top of `passive_heat_scale`), extra steam vents along spine. |

### 3.2 Canonical C# Constants (`Klaxon.Core.GameConstants`)

```csharp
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

        // Bomb Dolly Dimensions & Physics (meters, kg)
        public const float DOLLY_MASS_KG = 240.0f;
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
        public const float WALL_SCRAPE_HEAT_PENALTY = 8.0f;
        public const float DROP_HEAT_PENALTY = 15.0f;
        public const float RUNAWAY_THRESHOLD_HEAT = 100.0f;
        public const float RUNAWAY_FUSE_SEC = 4.0f;

        // Integrity Tiers (0 = Intact, 1 = Compromised, 2 = Critical)
        public const float INTEGRITY_TIER_1_MIN_HEAT = 40.0f;
        public const float INTEGRITY_TIER_2_MIN_HEAT = 75.0f;
        public const float INTEGRITY_START_HP = 100.0f;
        public const float SCRAPE_INTEGRITY_DAMAGE = 12.0f;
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
        public const float PUDDLE_LATERAL_FRICTION_MULT = 0.55f;
        public const float GREASE_LATERAL_FRICTION_MULT = 0.62f;
        public const float GREASE_DURATION_SEC = 90.0f;
        public const float GREASE_NOISE_MULT = 0.50f;
        public const float COOLANT_PATCH_DURATION_SEC = 45.0f;
        public const float COOLANT_PATCH_HEAT_RATE_MULT = 0.50f;
        public const float CANTEEN_STEAM_DURATION_SEC = 6.0f;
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
```

### 3.3 4-Handle Dolly Grip Attachment & Hand-Count Scaling Table

Local-space handle anchor points relative to dolly center `(0, 0, 0)` (forward = `+Z`, right = `+X`, up = `+Y`):

| Handle ID | Local Position `(x, y, z)` m | Role | Required Hand State |
| --- | --- | --- | --- |
| `FL` (0) | `(-0.62, 0.92, +1.08)` | Front-Left pull/steer | Player not holding 2-hand item |
| `FR` (1) | `(+0.62, 0.92, +1.08)` | Front-Right pull/steer | Player not holding 2-hand item |
| `RL` (2) | `(-0.62, 0.92, -1.08)` | Rear-Left push/brake | Player not holding 2-hand item |
| `RR` (3) | `(+0.62, 0.92, -1.08)` | Rear-Right push/brake | Player not holding 2-hand item |

| Active Grips | Max Speed Mult | Linear Force Mult | Sway Torque Amp (N·m) | Balance Stability Mult | Squeak/Scrape Noise Mult | Can Clear Obstacles Safely |
| --- | --- | --- | --- | --- | --- | --- |
| `4` | `1.15` | `1.35` | `0.0` | `1.50` | `0.75` | Yes |
| `3` | `1.00` | `1.05` | `18.0` | `1.15` | `1.00` | Yes |
| `2` | `0.80` | `0.80` | `45.0` | `0.85` | `1.30` | Yes (diagonal wobble) |
| `1` | `0.48` | `0.45` | `92.0` | `0.45` | `1.75` | High drop risk |
| `0` | `0.00` (coast/roll) | `0.00` | `0.0` | `1.00` (parked brake off) | `0.20` | Uncontrolled on slope |

### 3.4 Bomb Heat & Integrity Tiers

| Tier | Condition | Visual Hook (Human Art Slot) | Audio Hook (Human Audio Slot) | Mechanical Effect |
| --- | --- | --- | --- | --- |
| `Tier0_Nominal` | `Heat < 40%` and `Integrity > 65` | Steady green/amber dial lamp | Slow Geiger tick (`0.8 Hz`) | Baseline passive heat climb |
| `Tier1_Elevated` | `40% <= Heat < 75%` or `35 < Integrity <= 65` | Rapid amber blink + light casing vent | Faster Geiger tick (`2.5 Hz`) + metallic ping | Passive heat climb `1.10x` |
| `Tier2_Critical` | `Heat >= 75%` or `Integrity <= 35` | Red strobe + heavy steam jets + shaking gauge | Rapid Geiger buzz (`8 Hz`) + rising whine | Passive heat climb `1.25x`; `WallScrape` triggers camera shake |
| `Runaway` | `Heat >= 100%` or `Integrity <= 0` | Max strobe + core breach glow | Continuous alarm tone for `4.0s` | Cannot be cooled; transitions to `Detonated` at `t = 4.0s` |
| `Detonated` | `RunawayTimer <= 0` | White flash (`0.65s`) → overhead blast replay (`4.5s`) | Deep detonation thump; immediate VOIP cut | Match ends (`Failure`), zero extraction payout |

### 3.5 Full Item & Loot Catalog (YAML Schema)

```yaml
utility_items:
  - id: "canteen"
    name: "Cooling Canteen"
    carry_type: "OneHand"
    shop_cost_rub: 120
    max_charges: 1
    refillable: true
    refill_source: "LeakingPipe"
    refill_hold_sec: 3.0
    heat_delta: -25.0
    steam_duration_sec: 6.0
    steam_blinds_radius_m: 4.5
    acoustic_use_id: "ACT_CANTEEN_STEAM"
    acoustic_use_radius_m: 18.0
    acoustic_refill_id: "ACT_PIPE_DRIP"
    acoustic_refill_radius_m: 14.0
    spawns_puddle: true
    puddle_radius_m: 2.2
    puddle_lateral_friction_mult: 0.55

  - id: "wheel_grease"
    name: "Wheel Grease Can"
    carry_type: "OneHand"
    shop_cost_rub: 160
    max_charges: 1
    refillable: false
    effect_duration_sec: 90.0
    squeak_scrape_noise_mult: 0.50
    lateral_friction_mult: 0.62
    acoustic_use_id: "ACT_GREASE_APPLY"
    acoustic_use_radius_m: 6.0

  - id: "co2_extinguisher"
    name: "CO2 Extinguisher"
    carry_type: "TwoHand"
    shop_cost_rub: 240
    max_charges: 2
    refillable: false
    heat_delta: -35.0
    clears_steam: true
    knockback_impulse: 6.5
    knockback_cone_deg: 40.0
    knockback_range_m: 5.0
    teammate_visor_fog_sec: 2.5
    acoustic_use_id: "ACT_CO2_BLAST"
    acoustic_use_radius_m: 20.0

  - id: "signal_flare"
    name: "Signal Flare"
    carry_type: "OneHand"
    shop_cost_rub: 140
    max_charges: 1
    throwable: true
    active_duration_sec: 8.0
    smoke_enabled: true
    acoustic_use_id: "ACT_FLARE_HISS"
    acoustic_use_radius_m: 26.0
    decoy_priority: 2

  - id: "windup_timer"
    name: "Wind-Up Timer"
    carry_type: "Pocket"
    shop_cost_rub: 180
    max_charges: 1
    throwable: true
    arm_delay_sec: 6.0
    ring_duration_sec: 2.5
    acoustic_use_id: "ACT_TIMER_RING"
    acoustic_use_radius_m: 32.0
    decoy_priority: 3

  - id: "coolant_patch"
    name: "Coolant Patch"
    carry_type: "OneHand"
    shop_cost_rub: 220
    max_charges: 1
    refillable: false
    effect_duration_sec: 45.0
    passive_heat_rate_mult: 0.50
    burnout_acoustic_id: "ACT_PATCH_BURNOUT"
    burnout_acoustic_radius_m: 22.0

loot_valuables:
  - id: "film_reel"
    name: "Film Reel"
    carry_type: "OneHand"
    locks_dolly_handles: false
    value_min_rub: 100
    value_max_rub: 100
    fragile: false
    spawn_weight: 40

  - id: "classified_dossier"
    name: "Classified Dossier"
    carry_type: "Pocket"
    locks_dolly_handles: false
    value_min_rub: 150
    value_max_rub: 250
    fragile: false
    spawn_weight: 30

  - id: "isotope_vial"
    name: "Fragile Isotope Vial"
    carry_type: "OneHand"
    locks_dolly_handles: false
    value_min_rub: 300
    value_max_rub: 400
    fragile: true
    shatter_impact_mps: 3.8
    shatter_heat_spike: 18.0
    shatter_acoustic_id: "ACT_VIAL_SHATTER"
    shatter_acoustic_radius_m: 28.0
    spawn_weight: 20

  - id: "telemetry_core"
    name: "Telemetry Core"
    carry_type: "TwoHand"
    locks_dolly_handles: true
    value_min_rub: 500
    value_max_rub: 650
    fragile: false
    spawn_weight: 10
```

### 3.6 Staging Bay Shop Table & Payout Formula

```csharp
// Authoritative Server Payout Math (called on Sector Extraction)
// cleanDisarm = (bombDroppedCount == 0 && bombIntegrityTier < Critical)
// allExtracted = (extractedAlivePlayers == totalStartingPlayers)
int basePayout = sectorDef.BaseDisarmPayout; // 350 RUB
int lootTotal = extractedLootItems.Sum(i => i.ResolvedValueRub);
int cleanBonus = cleanDisarm ? 150 : 0;
float rawSectorTotal = (basePayout + lootTotal + cleanBonus) * sectorDef.PayoutMultiplier;
int finalSectorPayout = Mathf.RoundToInt(rawSectorTotal * (allExtracted ? 1.50f : 1.00f));
```

| Shop Slot | Item ID | Cost (₽) | Max Stock / Bay |
| --- | --- | --- | --- |
| `1` | `canteen` | `120` | `2` |
| `2` | `signal_flare` | `140` | `3` |
| `3` | `wheel_grease` | `160` | `2` |
| `4` | `windup_timer` | `180` | `2` |
| `5` | `coolant_patch` | `220` | `2` |
| `6` | `co2_extinguisher` | `240` | `1` |

### 3.7 Cosmetics Schema (In-Game Unlock Only, Zero MTX)

| Category | Option Count | IDs / Values | Unlock Condition |
| --- | --- | --- | --- |
| `HelmetTapeColor` | 6 | `olive_default`, `amber_hazard`, `white_arctic`, `red_lead`, `blue_tech`, `yellow_stripe` | Default / Sector clears (`1`, `2`, `3`) / Daily Seed completion |
| `StencilID` | 4 | `01`, `02`, `03`, `04` | Assigned by lobby slot or manual pick (free) |
| `VisorSticker` | 4 | `none`, `radiation_mark`, `klaxon_chevron`, `sputnik_star` | Clean disarm / All-extracted streak |
| `ChestPatch` | 4 | `eod_standard`, `containment_unit`, `zero_drop_badge`, `daily_veteran` | Contract completion milestones |

---

## 4. Explicit Finite State Machines (FSMs)

### 4.1 Match / Contract FSM (`MatchFlowController`)

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Lobby` | Steam lobby created/joined | Sync ready flags, cosmetics, daily seed toggle | `AllReady && HostStart` → `GeneratingSector` | `OnLobbyStateChanged` | Server |
| `GeneratingSector` | Load `BunkerRun`, read `SectorConfig[idx]` + `seed` | Run deterministic `BunkerGenerator.Generate()`; wait client acks | `AllClientsLoaded` → `Act1_Haul` / `GenFail` → retry | `OnSectorGenerated(seed, idx)` | Server |
| `Act1_Haul` | Unlock dolly handles; start passive heat tick; spawn `GeigerHunter` | Tick heat/integrity, acoustic events, loot pickups | `BombInContainmentZone` → `Act2_Containment` / `BombDetonated` → `DetonationSequence` | `OnActChanged(Act1)` | Server |
| `Act2_Containment` | Lock dolly into cradle; arm blast door, 2 breakers, 3 rods | Track station progress flags | `DoorSealed && BreakersDone && RodsInserted` → `Act3_Evacuation` / `BombDetonated` → `DetonationSequence` | `OnActChanged(Act2)` | Server |
| `Act3_Evacuation` | Fire `klaxon_siren_deep_metallic`; start `AMBER_WARNING_SEC` (15s) | Tick evac timer; close bulkheads sequentially; track airlock lever | `AirlockSealed && AlivePlayersInside >= 1` → `SectorExtracted` / \`Timer<=0 |  | AllDead`→`ContractFailed\` |
| `SectorExtracted` | Compute payout + bonuses; mute sealed-outside VOIP | Wait `4.0s` summary card | `sectorIdx < 3` → `StagingBay` / `sectorIdx == 3` → `ContractVictory` | `OnSectorExtracted(payout)` | Server |
| `StagingBay` | Load `StagingBay`, unlock shop terminal, set `timer = 60s` | Tick `60s` breather; process purchases | `Timer<=0 \|\| AllReady` → `GeneratingSector(idx+1)` | `OnStagingBayTick(sec)` | Server |
| `DetonationSequence` | Cut VOIP instantly; white flash `0.65s`; switch camera to overhead blast rig | Wait `DETONATION_REPLAY_SEC` (4.5s) | `ReplayDone` → `ContractFailed` | `OnBombDetonated(pos)` | Server |
| `ContractVictory` | Record run stats, unlock cosmetics, submit Daily Seed time if daily | Display final UI Toolkit summary | `ReturnToLobby` → `Lobby` | `OnContractFinished(true)` | Server |
| `ContractFailed` | Record run stats, show failure summary | Display final UI Toolkit summary | `ReturnToLobby` → `Lobby` | `OnContractFinished(false)` | Server |

### 4.2 Bomb & Dolly FSM (`BombDollyController`)

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Idle` | Spawned at sector start | Passive heat ticks; brake off; no grip forces | `ActiveGrips > 0` → `Hauled` / `Heat>=100` → `Runaway` | `OnDollyStateChanged` | Server |
| `Hauled` | `>= 1` player attached to handle | Sum spring forces (`k`, `c`), apply sway torque by grip count, detect wall scrape (`>0.45 m/s`) | `ActiveGrips == 0` → `Idle` / `Tilt >= 35°` → `Dropped` / `InContainmentCradle` → `Cradled` / `Heat>=100` → `Runaway` | `OnWallScrape(speed)` | Server |
| `Dropped` | Force-release all handles; `+15%` heat; `+25` integrity dmg; loud clang | Enforce `DOLLY_DROP_COOLDOWN_SEC` (2.0s) | `Cooldown<=0 && Upright` → `Idle` / `Heat>=100 \|\| Integrity<=0` → `Runaway` | `OnDollyDropped(pos)` | Server |
| `Cradled` | Snap dolly to Act 2 containment cradle; disable rigidbody movement | Continue passive heat tick until rods complete | `AllRodsInserted` → `Disarmed` / `Heat>=100` → `Runaway` | `OnBombCradled` | Server |
| `Disarmed` | Freeze heat climb; green steady lamp | Idle visual state | Sector ends | `OnBombDisarmed` | Server |
| `Runaway` | Lock cooling inputs; start `RUNAWAY_FUSE_SEC` (4.0s) | Count down fuse; max strobe + alarm | `Fuse<=0` → `Detonated` | `OnBombRunaway` | Server |
| `Detonated` | Trigger detonation VFX/SFX/VOIP cut | Terminal | Match reset | `OnBombDetonated` | Server |

### 4.3 Item, Canteen & Pipe FSMs

| System | State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- | --- |
| `Canteen` | `Full` | Initial / refill complete | Idle | `UseOnBomb` → `Dispensing` | `OnItemStateChanged` | Server |
| `Canteen` | `Dispensing` | Apply `-25%` heat; spawn steam cloud (`6s`) + puddle; emit `ACT_CANTEEN_STEAM` (`18m`) | Decrement steam VFX timer | `Immediate` → `Empty` | `OnSteamCloudSpawned` | Server |
| `Canteen` | `Empty` | Zero charges | Idle | `HoldRefillAtPipe >= 3.0s` → `Full` | `OnCanteenEmpty` | Server |
| `LeakingPipe` | `Active` | Spawned with sector | Ambient slow drip sound | `PlayerHoldInteract` → `Refilling` | `OnPipeActive` | Server |
| `LeakingPipe` | `Refilling` | Emit `ACT_PIPE_DRIP` (`14m`) loop | Accumulate `holdTimer` (`3.0s`) | `holdTimer >= 3.0s` → fill canteen, `Active` / `Cancel` → `Active` | `OnPipeRefillProgress` | Server |
| `CO2Extinguisher` | `Ready(charges)` | `charges ∈ {1,2}` | Idle | `Use` → decrement, `-35%` heat, clear steam, cone knockback + visor fog (`2.5s`) | `OnCO2Fired` | Server |
| `SignalFlare` | `Armed` | Thrown rigidbody | Emit `ACT_FLARE_HISS` (`26m`) + smoke for `8.0s` | `timer<=0` → `Spent` | `OnDecoyActive` | Server |
| `WindUpTimer` | `Ticking` | Thrown rigidbody | Quiet tick for `6.0s` | `timer<=0` → `Ringing` | `OnTimerArmed` | Server |
| `WindUpTimer` | `Ringing` | Emit `ACT_TIMER_RING` (`32m`) for `2.5s` | Pulse decoy priority `3` | `timer<=0` → `Spent` | `OnDecoyActive` | Server |

### 4.4 Act 2 Containment Station FSMs

| Station | State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- | --- |
| `BlastDoorWheel` | `Open` | Act 2 starts | Idle | `HoldE` → `Turning` | — | Server |
| `BlastDoorWheel` | `Turning` | Play metal groan (`14m`) | Advance `0→1` over `3.5s` | `progress>=1` → `Sealed` / `Release` → `Open` (holds 20% decay/s) | `OnBlastDoorProgress` | Server |
| `BlastDoorWheel` | `Sealed` | Lock door collider; update NavMesh obstacle | Terminal | — | `OnBlastDoorSealed` | Server |
| `CoolantBreaker` (x2) | `Off` | Act 2 starts | Idle | `HoldE (1.2s)` → `On` | `OnBreakerFlipped(id)` | Server |
| `StabilizerRod` (x3) | `Retracted` | Act 2 starts | Idle | `HoldE (2.0s)` → `Inserted` | `OnRodInserted(id)` | Server |

### 4.5 Act 3 Evacuation & Bulkhead FSM

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Inactive` | Sector start | Idle | `Act2Complete` → `AmberWarning` | — | Server |
| `AmberWarning` | Flash amber lights; play `klaxon_siren_deep_metallic`; `t = 15.0s` | Decrement `amberTimer` | `amberTimer<=0` → `BulkheadsClosing` | `OnAmberWarning` | Server |
| `BulkheadsClosing` | Start sequential bulkhead close from containment → airlock (`interval = (evacSec - 15s) / bulkheadCount`) | Close bulkhead `i` smoothly over `3.0s`; kill/crush players caught in doorway | `AllClosed \|\| AirlockSealed` → `Sealed` | `OnBulkheadClosed(i)` | Server |
| `AirlockLeverHold` | Any alive player holds `E` on Surface Airlock Seal Lever | Advance `0→2.0s` | `t >= 2.0s` → `Sealed` (players outside trapped + radio static cutoff) | `OnAirlockSealProgress` | Server |
| `Sealed` | Lock airlock door; apply muffled static filter on outside players' Dissonance channels | Wait `1.0s` | Transition Match FSM to `SectorExtracted` | `OnAirlockSealed` | Server |

### 4.6 Enemy FSMs

#### A. `GeigerHunter` (Active in June 2027 Demo & 1.0)

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Patrol` | Spawn in side room/far spine | Walk `NavMeshAgent` patrol waypoints (`2.2 m/s`); emit soft Geiger clicks | `HeardAcoustic(score >= 0.45)` → `Investigate` / `PlayerInLoS(14m)` → `Stalk` | `OnHunterState(Patrol)` | Server |
| `Investigate` | Set destination to highest-priority acoustic source (`decoy_priority` beats footstep) | Move at `3.6 m/s`; scan left/right on arrival (`4.0s`) | `PlayerInLoS(14m)` → `Chase` / `ScanTimeout` → `Patrol` | `OnHunterState(Investigate)` | Server |
| `Stalk` | Track player behind cover at `2.8 m/s` | Maintain `6–12m` standoff for `2.5s` | `PlayerLooksAway \|\| NoiseSpike` → `Chase` / `LoSLost(6s)` → `Patrol` | `OnHunterState(Stalk)` | Server |
| `Chase` | Sprint toward target (`5.4 m/s`); emit aggressive Geiger buzz | Re-path every `0.25s`; melee check at `1.8m` | `InMeleeRange` → `Attack` / `BlindedBySteam` → `Stunned` / `LoSLost(8s)` → `Investigate` | `OnHunterState(Chase)` | Server |
| `Attack` | Swing strike; deal `50` player dmg (`100` HP max) or knock player off dolly handle | `0.8s` recovery | `Done` → `Chase` | `OnHunterAttack(target)` | Server |
| `Stunned` | CO2 knockback or flare direct flash (`2.0s`) | Halt movement | `Timer<=0` → `Investigate` | `OnHunterState(Stunned)` | Server |

#### B. `SoloLooterPunisher` (Compiled ONLY when `ENABLE_FULL_ROSTER` is defined)

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Dormant` | Spawned hidden in bunker ceiling/vents | Monitor player-to-bomb distance every `0.5s` | `PlayerIsolated(>22m from bomb && >18m from teammates for 8s)` → `Lurk` | — | Server |
| `Lurk` | Emerge from nearest vent behind isolated player | Approach silently (`4.0 m/s`) | `PlayerTurnsToGroup(<15m)` → `Dormant` / `Dist<10m` → `Ambush` | `OnPunisherLurk` | Server |
| `Ambush` | Sprint (`6.2 m/s`); grab/damage isolated player | Chase until target rejoins squad or dies | `TargetDown \|\| RejoinedSquad` → `Dormant` | `OnPunisherAmbush` | Server |

#### C. `RadioImpostor` (Compiled ONLY when `ENABLE_FULL_ROSTER` is defined)

| State | Entry | Tick | Exit / Transitions | Event Emitted | Authority |
| --- | --- | --- | --- | --- | --- |
| `Listening` | Sample live Dissonance PCM into `IVoiceRingBuffer` (`10.0s` circular buffer, max 4 speakers) | Maintain per-player clip segments | `Cooldown<=0 && PlayersSeparated(>12m)` → `Mimicking` | — | Server |
| `Mimicking` | Select random recorded `2.5–4.0s` clip; apply pitch/static filter | Broadcast over radio channel with distorted origin marker | `ClipDone` → `Luring` | `OnImpostorMimic` | Server |
| `Luring` | Wait near false-origin waypoint | Hold ambush `8.0s` | `PlayerApproaches(<4m)` → `Strike` / `Timeout` → `Listening` | — | Server |
| `Strike` | Deal `45` dmg + drop held item + short static jam (`3.0s`) | Recover `2.0s` | `Done` → `Listening` | `OnImpostorStrike` | Server |

---

## 5. Procedural Bunker Generator Contract (`Klaxon.BunkerGen`)

### 5.1 Grid & Socket Contract

* Grid cell size: `GRID_UNIT_M = 4.0f` (`X`, `Z` integer coordinates; `Y = 0` single-level per sector for demo).
* Chunk prefab pivot: center of footprint, rotated in `90°` increments (`0`, `90`, `180`, `270`).
* Required sockets (`ChunkSocket` struct): `Vector2Int localCell`, `CardinalDir outwardDir`, `SocketType { Spine, SideRoom, ContainmentEntry, StartAirlock }`.

### 5.2 Guaranteed Dolly Clearance Math

```text
DOLLY_WIDTH_M       = 1.10 m
DOLLY_LENGTH_M      = 2.20 m
DOLLY_HEIGHT_M      = 1.25 m
DOLLY_TURN_RADIUS_M = 2.45 m

MIN_CORRIDOR_WIDTH_M  >= 2 * DOLLY_WIDTH_M + 1.80 m = 4.00 m  (1 full grid cell wide)
MIN_CORRIDOR_HEIGHT_M >= DOLLY_HEIGHT_M + 2.25 m    = 3.50 m
MIN_TURN_CLEARANCE_M  >= 2 * DOLLY_TURN_RADIUS_M + 0.50 m = 5.40 m (corner chunks MUST use 2x2 grid = 8m x 8m swept interior)
```

### 5.3 Generation Algorithm & Determinism

```text
1. Seed PRNG: System.Random rng = new(sectorSeed);
   (Daily Seed Bunker: sectorSeed = FNV1a32($"KLAXON_{utcDate:yyyyMMdd}_S{sectorIndex}"))
2. Place StartAirlock chunk at Grid(0, 0), facing +Z.
3. Generate Main Spine FIRST (count = SectorConfig.spineChunkCount):
   - Maintain HashSet<Vector2Int> occupied.
   - Prefer straight/corner chunks that keep clearance >= MIN_TURN_CLEARANCE_M.
   - If a candidate overlaps occupied, backtrack 1 chunk and pick next valid shuffled candidate.
4. Attach ContainmentRoom chunk to final Spine outward socket.
5. Generate optional dead-end Side Rooms (count in [sideRoomMin, sideRoomMax]):
   - Only attach to unused Spine side sockets.
   - Must NOT intersect occupied spine or containment cells.
   - Place leaking pipes, loot spawns, and enemy patrol waypoints inside side rooms.
6. Seal all remaining open sockets with BulkheadCap / WallCap prefabs.
7. Bake/update NavMeshSurface on server (or enable pre-validated per-chunk NavMeshData instances).
8. Validate invariants:
   - Path exists from StartAirlock → ContainmentRoom along Spine sockets only.
   - Every doorway clear width >= 3.20m and height >= 3.00m.
   - If validation fails, increment attempt and retry with seed = seed ^ (attempt * 0x9E3779B9).
   - After MAX_GEN_RETRIES (12), load guaranteed FallbackLinearLayout prefab (ZERO softlocks possible).
9. Replicate compact LayoutManifest { int seed, int sectorIndex, int fallbackUsed, ChunkPlacement[] placements } over FishNet.
```

---

## 6. C# Architecture, Interfaces, Network Matrix & Acoustic Matrix

### 6.1 Core Interfaces & ScriptableObjects

| Type | Namespace | Kind | Key Members / Signatures |
| --- | --- | --- | --- |
| `IInteractable` | `Klaxon.Core` | interface | `string PromptKey { get; }`, `float HoldDurationSec { get; }`, `bool CanInteract(PlayerContext ctx)`, `void OnInteractStart(PlayerContext ctx)`, `void OnInteractTick(PlayerContext ctx, float dt)`, `void OnInteractComplete(PlayerContext ctx)`, `void OnInteractCancel(PlayerContext ctx)` |
| `IAcousticEmitter` | `Klaxon.Acoustics` | interface | `void Emit(AcousticEventId id, Vector3 pos, float radiusM, int decoyPriority = 0, ulong sourceNetId = 0)` |
| `IAcousticListener` | `Klaxon.Acoustics` | interface | `void OnAcousticEvent(in AcousticEvent evt)` |
| `IVoiceSystem` | `Klaxon.Voice` | interface | `void SetRadioFilter(ulong targetPlayerId, bool muffled)`, `void CutAllVoice()`, `void RestoreVoice()`, `void BindRingBuffer(IVoiceRingBuffer buffer)` |
| `IVoiceRingBuffer` | `Klaxon.Voice` | interface | `void PushPcm(ulong speakerId, ReadOnlySpan<float> samples, int sampleRate)`, `bool TryPopRandomClip(out ulong speakerId, out float[] pcm, float minSec, float maxSec)` |
| `SectorConfigSO` | `Klaxon.Data` | `ScriptableObject` | `int sectorIndex`, `int spineChunkCount`, `int sideRoomMin`, `int sideRoomMax`, `float evacDurationSec`, `float passiveHeatScale`, `float payoutMultiplier`, `SectorModifierType[] allowedModifiers` |
| `ItemDefinitionSO` | `Klaxon.Data` | `ScriptableObject` | `string itemId`, `CarryType carryType`, `int shopCostRub`, `int valueMinRub`, `int valueMaxRub`, `float heatDelta`, `float durationSec`, `GameObject worldPrefab`, `Sprite iconSprite`, `AudioClip useClip` |
| `AssetSwapProfileSO` | `Klaxon.Data` | `ScriptableObject` | Serialized human-art references (`GameObject eodSuitPrefab`, `GameObject bombDollyPrefab`, `GameObject geigerHunterPrefab`, `AudioClip klaxonSirenClip`, `AudioClip[] geigerClicks`) |

### 6.2 Key Runtime Classes

| Class | Namespace | Base Class | Key Fields / Properties | Public Method Signatures |
| --- | --- | --- | --- | --- |
| `MatchFlowController` | `Klaxon.Networking` | `NetworkBehaviour` | `SyncVar<MatchState> CurrentState`, `SyncVar<int> SectorIndex`, `SyncVar<int> ActiveSeed`, `SyncVar<float> PhaseTimerSec` | `void RequestStartContract()`, `void NotifyBombCradled()`, `void NotifyAct2Complete()`, `void NotifyAirlockSealed()` |
| `SteamLobbyService` | `Klaxon.Networking` | `MonoBehaviour` | `SteamId CurrentLobbyId`, `bool IsHost`, `IReadOnlyList<LobbyMember> Members` | `Task<bool> CreateLobbyAsync(int maxPlayers)`, `Task<bool> JoinLobbyAsync(SteamId id)`, `void LeaveLobby()` |
| `BombDollyController` | `Klaxon.BombDolly` | `NetworkBehaviour` | `SyncVar<DollyState> State`, `SyncVar<float> HeatPct`, `SyncVar<float> IntegrityHp`, `SyncVar<int> ActiveGripMask`, `SyncVar<int> DropCount` | `bool TryAttachHandle(int handleIdx, ulong playerNetId)`, `void DetachHandle(int handleIdx)`, `void ApplyHeatDelta(float delta)`, `void ApplyHeatRateModifier(float mult, float durationSec)` |
| `PlayerController` | `Klaxon.Player` | `NetworkBehaviour` | `SyncVar<float> Health`, `SyncVar<bool> IsAlive`, `SyncVar<int> HeldHandleIndex`, `SyncVar<bool> HasTwoHandItem` | `void ApplyDamage(float dmg, Vector3 knockback)`, `void ApplyVisorFog(float durationSec)`, `void SetExtracted(bool extracted)` |
| `InventoryController` | `Klaxon.Items` | `NetworkBehaviour` | `SyncVar<string> EquippedItemId`, `SyncVar<int> Charges` | `bool TryPickup(NetworkItem item)`, `void UseEquipped()`, `void DropEquipped(Vector3 impulse)` |
| `BunkerGenerator` | `Klaxon.BunkerGen` | `NetworkBehaviour` | `SyncVar<int> SeedUsed`, `SyncVar<bool> FallbackUsed` | `LayoutManifest GenerateServer(SectorConfigSO cfg, int seed)`, `void BuildFromManifestClient(LayoutManifest manifest)` |
| `GeigerHunterAI` | `Klaxon.AI` | `NetworkBehaviour` | `SyncVar<EnemyState> State`, `NavMeshAgent Agent` | `void OnAcousticEvent(in AcousticEvent evt)`, `void ApplyStun(float sec)` |
| `AcousticBus` | `Klaxon.Acoustics` | static / `MonoBehaviour` | `List<IAcousticListener> listeners` | `void Emit(AcousticEvent evt)`, `float ComputeAttenuatedIntensity(AcousticEvent evt, Vector3 listenerPos)` |
| `StagingBayShop` | `Klaxon.Economy` | `NetworkBehaviour` | `SyncVar<int> SquadRubles` | `bool ServerTryPurchase(string itemId, ulong buyerNetId)` |
| `KlaxonHudController` | `Klaxon.UI` | `MonoBehaviour` | `UIDocument hudDoc` | `void BindBomb(BombDollyController dolly)`, `void BindPlayer(PlayerController player)` |

### 6.3 Network RPC & SyncVar Matrix (FishNet)

| Component | Member | Type | Direction | Reliability | Rate / Notes |
| --- | --- | --- | --- | --- | --- |
| `MatchFlowController` | `CurrentState`, `SectorIndex`, `ActiveSeed`, `PhaseTimerSec` | `SyncVar<T>` | Server → All | Reliable | On change (`PhaseTimerSec` throttled `2 Hz`) |
| `MatchFlowController` | `RpcPlayDetonationSequence` | `[ObserversRpc]` | Server → All | Reliable | Includes blast origin `Vector3` |
| `MatchFlowController` | `ServerRequestStart` | `[ServerRpc(RequireOwnership = false)]` | Host/Client → Server | Reliable | Validated host-only |
| `BombDollyController` | `HeatPct`, `IntegrityHp`, `State`, `ActiveGripMask` | `SyncVar<T>` | Server → All | Reliable / Unreliable | `HeatPct` quantized `0.25%` at `10 Hz` |
| `BombDollyController` | `ServerRequestGrip` | `[ServerRpc(RequireOwnership = false)]` | Client → Server | Reliable | `(int handleIdx, bool attach)` |
| `BombDollyController` | `RpcWallScrapeFeedback` | `[ObserversRpc]` | Server → All | Unreliable | Position + impact speed |
| `PlayerController` | `ServerSendMoveInput` | `[ServerRpc]` | Owner → Server | Unreliable | `30 Hz` move/look intent |
| `InventoryController` | `ServerUseItem` | `[ServerRpc]` | Owner → Server | Reliable | Server validates charges/range |
| `BunkerGenerator` | `RpcReplicateManifest` | `[ObserversRpc(BufferLast = true)]` | Server → All | Reliable | Compact struct array once per sector |
| `StagingBayShop` | `ServerRequestBuy` | `[ServerRpc(RequireOwnership = false)]` | Client → Server | Reliable | Validates `SquadRubles >= cost` |
| `ContainmentStation` | `ServerSetInteract` | `[ServerRpc(RequireOwnership = false)]` | Client → Server | Reliable | `(stationId, bool holding)` |
| `GeigerHunterAI` | `State` | `SyncVar<EnemyState>` | Server → All | Reliable | Audio/animation trigger only |

### 6.4 Dissonance Voice Channel Rules

| Channel | Spatialized | Condition | DSP Filter |
| --- | --- | --- | --- |
| `Proximity` | Yes (`3D`, min `2m`, max `22m`) | Always active while alive & unsealed | Wall occlusion low-pass (`1800 Hz` occluded / `22000 Hz` clear) |
| `Radio` | No (2D non-spatial) | Players inside bunker, `>18m` apart | Band-pass `450–3200 Hz` + mild hiss |
| `AirlockCutoff` | No | Airlock sealed with player outside | Heavy static + `-18 dB` drop for `2.5s`, then muted |
| `DetonationCut` | N/A | `MatchState == DetonationSequence` | Immediate hard mute (`CutAllVoice()`) until summary screen |

### 6.5 Acoustic Matrix & Occlusion Formula

```csharp
// Effective intensity at listener (0.0 .. 1.0)
float raw = Mathf.Clamp01(1.0f - (distanceM / evt.BaseRadiusM));
float wallPenalty = Mathf.Pow(0.62f, occludedWallCount); // each concrete wall cuts 38%
float effective = raw * wallPenalty * (1.0f + 0.35f * evt.DecoyPriority);
```

| Acoustic Event ID | Base Radius (m) | Decoy Priority | Trigger Source |
| --- | --- | --- | --- |
| `ACT_FOOTSTEP_WALK` | `7.0` | `0` | Player walk |
| `ACT_FOOTSTEP_SPRINT` | `14.0` | `0` | Player sprint |
| `ACT_DOLLY_SQUEAK` | `12.0` (`6.0` greased) | `0` | Rolling dolly wheels |
| `ACT_DOLLY_WALL_SCRAPE` | `22.0` (`11.0` greased) | `0` | Wall scrape impact |
| `ACT_DOLLY_DROP` | `30.0` | `0` | Tilt drop threshold exceeded |
| `ACT_CANTEEN_STEAM` | `18.0` | `1` | Canteen cooling use |
| `ACT_PIPE_DRIP` | `14.0` | `0` | Pipe refill hold |
| `ACT_GREASE_APPLY` | `6.0` | `0` | Wheel grease applied |
| `ACT_CO2_BLAST` | `20.0` | `1` | CO2 extinguisher burst |
| `ACT_FLARE_HISS` | `26.0` | `2` | Signal flare active |
| `ACT_TIMER_RING` | `32.0` | `3` | Wind-up timer ringing |
| `ACT_PATCH_BURNOUT` | `22.0` | `1` | Coolant patch end hiss |
| `ACT_VIAL_SHATTER` | `28.0` | `1` | Isotope vial impact |
| `ACT_BLAST_DOOR_WHEEL` | `14.0` | `0` | Turning Act 2 wheel |
| `ACT_KLAXON_SIREN` | `999.0` | `0` | Act 3 evac start (ambient) |

---

## 7. URP Rendering Budget & Human-Artist Asset Specs

### 7.1 URP Budget (2019 Intel MacBook Pro Baseline)

| Setting | Target Value |
| --- | --- |
| Render Scale | `1.0` (native; zero 640x480 downscale) |
| Anti-Aliasing | `SMAA` (Medium) |
| Main Directional Light | Disabled indoors (bunker uses baked/mixed point & spot) |
| Realtime Shadow-Casting Lights | Max `4` concurrent in view |
| Shadow Resolution | `1024` (URP Asset), distance `28m` |
| Fog | Linear tinted bunker haze (`#1E2623`, start `10m`, end `48m`) |
| Post-Processing | Tonemapping `ACES`, subtle Bloom (`intensity = 0.25`), optional Film Grain toggle (`0.0–0.10`) |
| Target Framerate | `60 FPS` @ 1080p native on 2019 Intel MacBook Pro discrete GPU |

### 7.2 Human-Artist Asset Hooks (Valve Jan 2026 Compliant)

| Asset Hook ID | Target Budget (Tris) | UV / Texture Spec | Collider Spec | Visual Spec (No AI Art) |
| --- | --- | --- | --- | --- |
| `EOD_Suit_Character` | `6,500 – 9,500` | Single `1024x1024` PBR sheet (Albedo/Rough/Normal) + swatch mask | Capsule `r=0.38m, h=1.85m` | Bulky olive-drab Cold-War EOD bomb suit, visor glass, helmet tape/stencil `01–04`/patch swap slots |
| `BombDolly_Assembly` | `5,000 – 8,000` | `1024x1024` PBR | Box chassis + 4 wheel spheres + 4 handle triggers | Heavy steel dolly frame, cylindrical Soviet warhead casing, dial lamp material slot |
| `BunkerKit_Modular` | `400 – 1,800` / chunk | `1024x1024` trim sheet (concrete/painted steel/hazard stripes) | Static primitive box colliders matching interior walls | Brutalist concrete, recessed fluorescent strip frames, blast door & bulkhead sockets |
| `GeigerHunter_Enemy` | `6,000 – 9,000` | `1024x1024` PBR | Capsule `r=0.45m, h=2.10m` | Tall asymmetrical silhouette, high-contrast metallic resonator chest, emissive sensor eye |
| `Item_Props` (each) | `400 – 1,200` | Shared `512x512` atlas | Box/Capsule convex collider | Readable silhouettes: canteen, grease can, CO2 tank, flare, timer, patch, reel, dossier, vial, core |

---

## 8. `DEBUG_CHEATS` & Solo 4-Handle Test Harness

Compiled ONLY under `#if DEBUG_CHEATS || UNITY_EDITOR`.

| Shortcut / Command | Action | Purpose |
| --- | --- | --- |
| `F1` | Toggle UI Toolkit debug panel | Solo testing HUD |
| `F2` | Spawn `0–3` dummy spring-handle anchors on free dolly handles (`SimulatedHandAnchor`) | Solo-test 4/3/2/1/0-hand dolly physics without 3 real players |
| `F3` | Set bomb heat (`0`, `40`, `75`, `98`) | Verify integrity tiers & runaway |
| `F4` | Trigger `WallScrape` / `Drop` impulse | Test heat/integrity/acoustic spikes |
| `F5` | Warp dolly to `ContainmentCradle` | Fast-test Act 2 stations |
| `F6` | Auto-complete Act 2 stations | Fast-test Act 3 Klaxon Evac & Bulkheads |
| `F7` | Spawn `GeigerHunter` at `12m` ahead | Test acoustic attract & steam blind |
| `F8` | Grant `+1000 RUB` & spawn all utility/loot items | Test Staging Bay shop & inventory |
| `F9` | Dump `LayoutManifest` JSON & clearance validation | Verify procedural generator invariants |

---

## 9. Phased Build Plan & Verification Assertions

Target cadence: `10–15 hrs/wk` from `2026-12-21` → **June 14–21, 2027 Steam Next Fest Demo** → **Sept 21–23, 2027 1.0 Launch**.

### Phase 0: Project Skeleton & Guardrails (Weeks 1–2: Dec 21, 2026 – Jan 3, 2027)

* **Files:** `Packages/manifest.json`, all `.asmdef` files, `Klaxon.Core.GameConstants`, `Tools/verify_invariants.sh`, `ASSET_MANIFEST.json`, `KlaxonInputActions.inputactions`.
* **Verification:** `Tools/verify_invariants.sh` exits `0`. Empty scenes compile in batchmode with zero errors: `Unity -batchmode -quit -projectPath UnityProject -logFile -`
* **DoD:** Zero legacy `Input`, zero `uGUI`, zero `legacy working-title` strings, pinned `6000.7.x`.

### Phase 1: Core Bomb Dolly Physics & Solo Harness (Weeks 3–6: Jan 4 – Jan 31, 2027)

* **Files:** `BombDollyController.cs`, `SimulatedHandAnchor.cs`, `PlayerController.cs`, `AcousticBus.cs`, `KlaxonHudController.cs` (`.uxml`/`.uss`).
* **PlayMode Tests:**
  * `Dolly_4Handles_FasterAndMoreStableThan_1Handle()`
  * `Dolly_ExceedingDropTilt_TransitionsToDroppedAndAddsHeat15()`
  * `Dolly_WallScrape_AddsHeat8AndEmitsAcousticEvent()`
* **DoD:** Solo dev can push/steer/scrape/drop dolly with `F2` dummy handles and watch live UI Toolkit heat/integrity/grip meters.

### Phase 2: FishNet + Steam P2P + Dissonance Voice (Weeks 7–10: Feb 1 – Feb 28, 2027)

* **Files:** `SteamLobbyService.cs`, `FishNet` transport config, `VoiceSystemDissonance.cs`, `IVoiceRingBuffer.cs`.
* **Assertions:** 2-client local/Steam lobby connects; `SyncVar<float> HeatPct` converges within `0.5%` across peers; proximity voice attenuates with wall raycasts; `CutAllVoice()` silences both channels instantly.
* **DoD:** Two players can push the same bomb dolly together over Steam P2P with proximity voice.

### Phase 3: Procedural Bunker Generator & Sector Loop (Weeks 11–14: Mar 1 – Mar 28, 2027)

* **Files:** `BunkerGenerator.cs`, `ChunkSocket.cs`, `SectorConfigSO` assets (S1/S2/S3), `FallbackLinearLayout.prefab`, `NavMeshSurface` bake step.
* **EditMode Tests:**
  * `BunkerGen_100Seeds_GuaranteesSpinePathAndClearance()`
  * `BunkerGen_SameSeed_ProducesIdenticalManifest()`
  * `BunkerGen_DailySeed_IsUtcDeterministic()`
* **DoD:** All 3 sectors generate deterministically with zero softlocks and verified `>= 5.4m` corner turning clearance.

### Phase 4: Items, Containment Stations & Act 3 Evac (Weeks 15–18: Mar 29 – Apr 25, 2027)

* **Files:** `InventoryController.cs`, `CanteenItem.cs`, `LeakingPipe.cs`, `GreaseItem.cs`, `Co2Item.cs`, `FlareItem.cs`, `TimerItem.cs`, `CoolantPatchItem.cs`, `LootItem.cs`, `BlastDoorWheel.cs`, `CoolantBreaker.cs`, `StabilizerRod.cs`, `BulkheadController.cs`, `AirlockSealLever.cs`.
* **PlayMode Tests:**
  * `Canteen_ReducesHeat25_SpawnsSteam_RefillsAtPipe3s()`
  * `Act2_CompletingAllStations_TriggersAct3AmberWarning15s()`
  * `AirlockSeal_2sHold_CutsOutsideRadioWithStatic()`
* **DoD:** Full 3-act single-sector run playable end-to-end with greybox assets.

### Phase 5: `GeigerHunter` AI, Staging Bay Shop & Match Flow (Weeks 19–21: Apr 26 – May 16, 2027)

* **Files:** `GeigerHunterAI.cs`, `MatchFlowController.cs`, `StagingBayShop.cs`, `CosmeticRegistry.cs`, `ShopUI.uxml`.
* **PlayMode Tests:**
  * `GeigerHunter_PrioritizesTimerDecoyOverFootsteps()`
  * `GeigerHunter_StunnedByCO2OrSteamBlind()`
  * `Payout_AppliesAllExtracted150BonusAndSectorMultiplier()`
* **DoD:** Full 3-sector contract (`S1 → Bay → S2 → Bay → S3 → Victory/Fail`) + Daily Seed mode playable with 1–4 players.

### Phase 6: Human Art/Audio Integration & Demo Freeze (Weeks 22–25: May 17 – Jun 13, 2027)

* **Files:** Populate `AssetSwapProfileSO` with 100% human-authored assets under `Assets/_Project/Art/Human/` & `Audio/Human/`; update `ASSET_MANIFEST.json`.
* **Verification:** `Tools/verify_invariants.sh` confirms `!ENABLE_FULL_ROSTER`, zero AI-asset placeholders shipped, `60 FPS` target profiling on 2019 Intel MacBook Pro, `Tools/build_demo_win64.sh` & `build_demo_macos_x64.sh` pass.
* **DoD:** **Steam Next Fest Demo live (June 14–21, 2027).**

### Phase 7: Post-Demo 1.0 Roster & Polish (Jun 22 – Sep 21, 2027)

* **Files:** Enable `ENABLE_FULL_ROSTER`; implement & test `SoloLooterPunisherAI.cs` & `RadioImpostorAI.cs` using `IVoiceRingBuffer`; polish cosmetics, Steam leaderboards (Daily Seed), crash telemetry, Class 9 trademark clearance check.
* **DoD:** **Steam 1.0 Launch (Sept 21–23, 2027) at \$7.99–\$9.99.**
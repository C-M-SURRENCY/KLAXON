# AGENTS.md — Root Rules for Coding Agents (KLAXON)

Read `KLAXON_AI_SPEC.md` before creating, modifying, or deleting any file. Treat `KLAXON_AI_SPEC.md` as the single source of truth.

## Non-Negotiable Constraints

 1. **Title & Namespace:** Project title is `KLAXON`. Root C# namespace is `Klaxon`. Never write or reintroduce the old working title anywhere in code, assets, comments, or strings.
 2. **Engine Pin:** Unity `6000.7.x` (6.7 LTS) only. Never upgrade packages to `6000.8+` (breaks Intel Mac x86_64 dev support).
 3. **Render Pipeline:** URP only. Native resolution (`renderScale = 1.0`). Optional `0–10%` film grain toggle only. No HDRP. No 640x480/crunchy downscaling.
 4. **UI Framework:** UI Toolkit (`.uxml` / `.uss`) exclusively. Never introduce uGUI (`Canvas`, `Text`, `Button`, `TextMeshProUGUI`).
 5. **Input:** Unity New Input System (`com.unity.inputsystem`) only. Never call legacy `UnityEngine.Input`.
 6. **Networking:** FishNet + Facepunch.Steamworks (`SteamNetworkingSockets` P2P). Use FishNet `SyncVar<T>` class fields (`new SyncVar<T>()`), NOT legacy `[SyncVar]` attributes. No dedicated servers.
 7. **Voice:** Dissonance Voice Chat via FishNet bridge behind `IVoiceSystem` / `IVoiceRingBuffer`.
 8. **AI Asset Policy (Valve Jan 2026):** Never generate, download, or commit AI-generated shipped art, meshes, textures, audio, SFX, music, localization, or capsule art. Use `Greybox/` placeholders and expose serialized slots in `AssetSwapProfileSO` for human-authored assets.
 9. **Demo Feature Flag:** Keep `ENABLE_FULL_ROSTER` OFF for demo builds. Only `GeigerHunter` may spawn in demo builds. `SoloLooterPunisher` and `RadioImpostor` must remain gated under `#if ENABLE_FULL_ROSTER`.
10. **Anti-Scope (`DO_NOT_BUILD`):** No microtransactions, no paid cosmetics, no vintage "ah-oo-ga" horn, no multi-biome art kits for June 2027 demo, no unapproved third-party packages.

## Workflow Rules

* **Assembly Boundaries:** Respect the `.asmdef` dependency DAG in `KLAXON_AI_SPEC.md` Section 2.3. Do not introduce circular references or put gameplay code inside `Klaxon.Core`.
* **Server Authority:** Mutate match state, bomb heat/integrity, inventory, economy, doors, and AI strictly on the server (`[Server]` / `[ServerRpc]`).
* **Determinism:** Use seeded `System.Random` in `Klaxon.BunkerGen`. Never use `UnityEngine.Random` inside procedural generation.
* **No Unverified APIs:** Do not invent Unity, FishNet, Facepunch.Steamworks, or Dissonance API signatures. If unsure, inspect the installed package source first.
* **Atomic Changes:** Execute one phase/task at a time from `KLAXON_AI_SPEC.md` Section 9. After edits, run `Tools/verify_invariants.sh` and the relevant EditMode/PlayMode test assertions before reporting completion.
* **No Fluff:** Output exact file paths changed, test commands run, pass/fail status, and any blocker.
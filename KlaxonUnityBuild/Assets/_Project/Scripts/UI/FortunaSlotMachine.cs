using System;
using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.UI
{
    public enum FortunaSymbol : byte
    {
        Star = 0,
        Nagant = 1,
        Canteen = 2,
        Seven = 3,
        Boot = 4,
        Skull = 5
    }

    /// <summary>
    /// Tactile Soviet mechanical gambling cabinet ("FORTUNA-7") for StagingLobby.unity.
    /// - 3 physical rotating 3D cylindrical drums with 6 stamped symbols (STAR, NAGANT, CANTEEN, 7, BOOT, SKULL).
    /// - SecondOrderDynamics pull lever, selectable bet (25 / 50 / 100 RUB), sequential reel locks (0.65s / 1.20s / 1.68s)
    ///   with a +0.75s dramatic suspense stutter on Reel 3 whenever Reels 1 &amp; 2 match!
    /// - Honest fixed probability table (~89.8% pure cash RTP, ~94% effective RTP with physical item drops).
    /// - 3x SKULL blowout uses saved URP CorditeSmoke &amp; ImpactSparks, knocks back player, trauma +0.28, 8s lockout,
    ///   and triggers a dry Quartermaster mock.
    /// - Server-authoritative multiplayer sync via ExternalSpinHandler (KlaxonLobbyNetSync) with clean solo fallback.
    /// - 100% AudioSources routed through KlaxonMixer.mixer (SFX).
    /// </summary>
    public sealed class FortunaSlotMachine : MonoBehaviour, IInteractable
    {
        private static readonly int[] BetSteps = { 25, 50, 100 };

        [Header("Scene Rig References")]
        [SerializeField] private Transform[] reelDrums = new Transform[3];
        [SerializeField] private Transform leverPivot;
        [SerializeField] private Transform chuteSpawnPoint;
        [SerializeField] private Transform smokeOrigin;
        [SerializeField] private Light reelBacklight;
        [SerializeField] private Renderer statusLampRenderer;
        [SerializeField] private TextMesh displayReadout;
        [SerializeField] private QuartermasterNPC quartermasterNpc;

        // Hooked by KlaxonLobbyNetSync for server-authoritative multiplayer spins!
        public Action<int> ExternalSpinHandler { get; set; }
        public Action<int> OnServerGrantPayout { get; set; }

        private int _betIndex = 1; // default 50 RUB
        private bool _isSpinning;
        private float _spinElapsed;
        private float _lockoutTimer;
        private int _activeBetRub;
        private int _pendingPayoutRub;
        private WorldItemKind _pendingPrizeItem;
        private readonly FortunaSymbol[] _targetSymbols = new FortunaSymbol[3];
        private readonly float[] _reelAngles = new float[3];
        private readonly float[] _reelStopTimes = { 0.65f, 1.20f, 1.68f };
        private readonly bool[] _reelLocked = new bool[3];
        private bool _hasSuspense;
        private GreyboxPlayerController _lastSpinner;

        private SecondOrderDynamicsFloat _leverDyn = new SecondOrderDynamicsFloat(6.2f, 0.56f, 1.15f, 0f);
        private float _leverTargetDeg;
        private float _leverPullHoldTimer;
        private float _winFlashTimer;
        private bool _winFlashIsJackpot;
        private float _nextTickSoundTime;

        private AudioSource _sfxSource;
        private AudioClip _leverClip;
        private AudioClip _reelTickClip;
        private AudioClip _reelStopClip;
        private AudioClip _winCoinClip;
        private AudioClip _jackpotFanfareClip;
        private AudioClip _skullBlowoutClip;
        private AudioClip _dialClickClip;
        private Texture2D _reelStripTex;
        private Material _reelMat;
        private MaterialPropertyBlock _lampMpb;
        private static readonly System.Random LocalRng = new System.Random(unchecked(Environment.TickCount ^ 1977));

        public int CurrentBetRub => BetSteps[_betIndex];
        public bool IsBusy => _isSpinning || _lockoutTimer > 0f;
        public float HoldDurationSec => 0f;

        public string PromptKey
        {
            get
            {
                if (_lockoutTimer > 0f) return $"OUT OF ORDER ({Mathf.CeilToInt(_lockoutTimer)}s)";
                if (_isSpinning) return "SPINNING...";
                int bet = CurrentBetRub;
                return CrewWalletPersistence.Balance >= bet
                    ? $"[E] Pull ({bet}₽)"
                    : $"NO CASH ({bet}₽)";
            }
        }

        public void Configure(
            Transform[] drums,
            Transform lever,
            Transform chute,
            Transform smokePt,
            Light backlight,
            Renderer statusLamp,
            TextMesh readout,
            QuartermasterNPC npc)
        {
            reelDrums = drums;
            leverPivot = lever;
            chuteSpawnPoint = chute;
            smokeOrigin = smokePt;
            reelBacklight = backlight;
            statusLampRenderer = statusLamp;
            displayReadout = readout;
            quartermasterNpc = npc;
        }

        private void Awake()
        {
            _lampMpb = new MaterialPropertyBlock();
            if (quartermasterNpc == null) quartermasterNpc = FindAnyObjectByType<QuartermasterNPC>();
            EnsureAudio();
            ApplyProceduralReelTextures();
            ResetMachineState();
        }

        private void OnDestroy()
        {
            if (_leverClip != null) Destroy(_leverClip);
            if (_reelTickClip != null) Destroy(_reelTickClip);
            if (_reelStopClip != null) Destroy(_reelStopClip);
            if (_winCoinClip != null) Destroy(_winCoinClip);
            if (_jackpotFanfareClip != null) Destroy(_jackpotFanfareClip);
            if (_skullBlowoutClip != null) Destroy(_skullBlowoutClip);
            if (_dialClickClip != null) Destroy(_dialClickClip);
            if (_reelStripTex != null) Destroy(_reelStripTex);
            if (_reelMat != null) Destroy(_reelMat);
        }

        public void ResetMachineState()
        {
            _isSpinning = false;
            _spinElapsed = 0f;
            _lockoutTimer = 0f;
            _winFlashTimer = 0f;
            _leverTargetDeg = 0f;
            for (int i = 0; i < 3; i++)
            {
                _reelLocked[i] = true;
                _reelAngles[i] = i * 60f;
                ApplyReelAngle(i, _reelAngles[i]);
            }
            SetDisplayText($"BET {CurrentBetRub}₽\nREADY");
            SetStatusLamp(new Color(0.28f, 0.88f, 0.36f, 1f), 1.4f);
        }

        public void CycleBet()
        {
            if (_isSpinning) return;
            _betIndex = (_betIndex + 1) % BetSteps.Length;
            if (_sfxSource != null && _dialClickClip != null)
            {
                _sfxSource.pitch = UnityEngine.Random.Range(0.95f, 1.06f);
                _sfxSource.PlayOneShot(_dialClickClip, 0.80f);
            }
            if (_lockoutTimer <= 0f)
            {
                SetDisplayText($"BET {CurrentBetRub}₽\nREADY");
            }
        }

        public bool CanInteract(PlayerContext ctx) => !_isSpinning && _lockoutTimer <= 0f;

        public void OnInteractStart(PlayerContext ctx)
        {
            if (IsBusy) return;
            int bet = CurrentBetRub;
            _lastSpinner = ctx != null && ctx.PlayerObject != null
                ? ctx.PlayerObject.GetComponent<GreyboxPlayerController>()
                : FindAnyObjectByType<GreyboxPlayerController>();

            if (CrewWalletPersistence.Balance < bet)
            {
                SetDisplayText("NO CASH.");
                quartermasterNpc?.OnPurchaseBroke();
                return;
            }

            if (ExternalSpinHandler != null)
            {
                ExternalSpinHandler.Invoke(bet);
                return;
            }

            // Solo / offline authoritative spin
            if (!CrewWalletPersistence.TrySpend(bet))
            {
                SetDisplayText("NO CASH.");
                quartermasterNpc?.OnPurchaseBroke();
                return;
            }

            RollOutcome(bet, out FortunaSymbol r0, out FortunaSymbol r1, out FortunaSymbol r2, out int payout, out WorldItemKind prize);
            BeginSyncedSpin(bet, r0, r1, r2, payout, prize, creditLocallyOnEnd: true);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        /// <summary>
        /// Authoritative honest outcome roller (~89.8% pure cash RTP, ~94% effective RTP w/ physical drops).
        /// </summary>
        public static void RollOutcome(
            int betRub,
            out FortunaSymbol r0,
            out FortunaSymbol r1,
            out FortunaSymbol r2,
            out int payoutRub,
            out WorldItemKind prizeItem,
            System.Random rng = null)
        {
            System.Random r = rng ?? LocalRng;
            double roll = r.NextDouble();
            prizeItem = WorldItemKind.None;

            if (roll < 0.014) // 1.4%: 3x STAR (10x jackpot + Kalinka fanfare!)
            {
                r0 = r1 = r2 = FortunaSymbol.Star;
                payoutRub = betRub * 10;
            }
            else if (roll < 0.046) // 3.2%: 3x SEVEN (5x)
            {
                r0 = r1 = r2 = FortunaSymbol.Seven;
                payoutRub = betRub * 5;
            }
            else if (roll < 0.068) // 2.2%: 3x NAGANT (2x + physical fresh 7-shot Nagant!)
            {
                r0 = r1 = r2 = FortunaSymbol.Nagant;
                payoutRub = betRub * 2;
                prizeItem = WorldItemKind.NagantRevolver;
            }
            else if (roll < 0.110) // 4.2%: 3x CANTEEN (2x + physical Canteen/Torch/Flare!)
            {
                r0 = r1 = r2 = FortunaSymbol.Canteen;
                payoutRub = betRub * 2;
                int pick = r.Next(3);
                prizeItem = pick == 0 ? WorldItemKind.Canteen
                    : pick == 1 ? WorldItemKind.SovietFlashlight
                    : WorldItemKind.SignalFlare;
            }
            else if (roll < 0.166) // 5.6%: 3x BOOT (2.5x)
            {
                r0 = r1 = r2 = FortunaSymbol.Boot;
                payoutRub = Mathf.RoundToInt(betRub * 2.5f);
            }
            else if (roll < 0.386) // 22.0%: 2-Match Non-Skull (1.5x)
            {
                FortunaSymbol sym = (FortunaSymbol)r.Next(5); // 0..4 (non-skull)
                FortunaSymbol other = (FortunaSymbol)(((int)sym + 1 + r.Next(4)) % 5);
                int oddPos = r.Next(3);
                r0 = oddPos == 0 ? other : sym;
                r1 = oddPos == 1 ? other : sym;
                r2 = oddPos == 2 ? other : sym;
                payoutRub = Mathf.RoundToInt(betRub * 1.5f);
            }
            else if (roll < 0.440) // 5.4%: 3x SKULL BLOWOUT (0x + smoke + knockback + 8s lockout!)
            {
                r0 = r1 = r2 = FortunaSymbol.Skull;
                payoutRub = 0;
            }
            else // 56.0%: Bust (35% of busts tease with 2 matching skulls on reels 1 & 2, rest clean misses!)
            {
                payoutRub = 0;
                if (r.NextDouble() < 0.25)
                {
                    r0 = FortunaSymbol.Skull;
                    r1 = FortunaSymbol.Skull;
                    r2 = (FortunaSymbol)r.Next(5);
                }
                else
                {
                    // Distinct 3 symbols (zero accidental matches)
                    int a = r.Next(6);
                    int b = (a + 1 + r.Next(5)) % 6;
                    int c = (b + 1 + r.Next(4)) % 6;
                    if (c == a) c = (c + 1) % 6;
                    r0 = (FortunaSymbol)a;
                    r1 = (FortunaSymbol)b;
                    r2 = (FortunaSymbol)c;
                }
            }
        }

        private bool _creditLocallyOnEnd;

        public void BeginSyncedSpin(
            int betRub,
            FortunaSymbol r0,
            FortunaSymbol r1,
            FortunaSymbol r2,
            int payoutRub,
            WorldItemKind prizeItem,
            bool creditLocallyOnEnd)
        {
            _activeBetRub = betRub;
            _targetSymbols[0] = r0;
            _targetSymbols[1] = r1;
            _targetSymbols[2] = r2;
            _pendingPayoutRub = payoutRub;
            _pendingPrizeItem = prizeItem;
            _creditLocallyOnEnd = creditLocallyOnEnd;

            _isSpinning = true;
            _spinElapsed = 0f;
            _hasSuspense = (r0 == r1);
            _reelStopTimes[0] = 0.65f;
            _reelStopTimes[1] = 1.20f;
            _reelStopTimes[2] = _hasSuspense ? 1.95f : 1.68f; // +0.75s suspense stutter when Reels 1 & 2 match!
            for (int i = 0; i < 3; i++) _reelLocked[i] = false;

            _leverTargetDeg = -62f;
            _leverPullHoldTimer = 0.22f;
            _leverDyn.AddImpulse(-260f);
            _nextTickSoundTime = 0.08f;

            if (_sfxSource != null && _leverClip != null)
            {
                _sfxSource.pitch = UnityEngine.Random.Range(0.94f, 1.05f);
                _sfxSource.PlayOneShot(_leverClip, 0.90f);
            }

            SetDisplayText($"BET {betRub}₽\nROLLING...");
            SetStatusLamp(new Color(0.96f, 0.72f, 0.20f, 1f), 2.0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            // Spring-driven pull handle
            if (_leverPullHoldTimer > 0f)
            {
                _leverPullHoldTimer -= dt;
                if (_leverPullHoldTimer <= 0f) _leverTargetDeg = 0f;
            }
            if (leverPivot != null)
            {
                float angle = _leverDyn.Update(dt, _leverTargetDeg);
                leverPivot.localRotation = Quaternion.Euler(angle, 0f, 0f);
            }

            // Lockout countdown (after 3x SKULL blowout)
            if (_lockoutTimer > 0f)
            {
                _lockoutTimer -= dt;
                float blink = Mathf.Sin(Time.time * 9f) > 0f ? 2.4f : 0.35f;
                SetStatusLamp(new Color(0.96f, 0.16f, 0.12f, 1f), blink);
                if (_lockoutTimer <= 0f)
                {
                    _lockoutTimer = 0f;
                    SetDisplayText($"BET {CurrentBetRub}₽\nREADY");
                    SetStatusLamp(new Color(0.28f, 0.88f, 0.36f, 1f), 1.4f);
                }
            }

            // Win lamp strobe
            if (_winFlashTimer > 0f)
            {
                _winFlashTimer -= dt;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (_winFlashIsJackpot ? 24f : 14f));
                Color c = _winFlashIsJackpot
                    ? Color.Lerp(new Color(1.0f, 0.78f, 0.16f), new Color(1.0f, 0.18f, 0.12f), pulse)
                    : new Color(0.32f, 0.94f, 0.42f);
                SetStatusLamp(c, 1.2f + pulse * 2.2f);
                if (reelBacklight != null) reelBacklight.intensity = 2.4f + pulse * 2.4f;
                if (_winFlashTimer <= 0f)
                {
                    if (reelBacklight != null) reelBacklight.intensity = 2.6f;
                    if (_lockoutTimer <= 0f && !_isSpinning) SetStatusLamp(new Color(0.28f, 0.88f, 0.36f, 1f), 1.4f);
                }
            }

            if (!_isSpinning) return;

            _spinElapsed += dt;

            // Mechanical drum ratchet ticks while spinning
            if (_spinElapsed >= _nextTickSoundTime)
            {
                bool inSuspense = _hasSuspense && _reelLocked[1] && !_reelLocked[2];
                float interval = inSuspense
                    ? Mathf.Lerp(0.065f, 0.19f, Mathf.Clamp01((_spinElapsed - 1.20f) / 0.75f))
                    : 0.058f;
                _nextTickSoundTime = _spinElapsed + interval;
                if (_sfxSource != null && _reelTickClip != null)
                {
                    _sfxSource.pitch = (inSuspense ? 1.18f : 1.0f) + UnityEngine.Random.Range(-0.05f, 0.05f);
                    _sfxSource.PlayOneShot(_reelTickClip, inSuspense ? 0.55f : 0.36f);
                }
            }

            // Rotate unlocked reels + snap locked reels onto target symbol
            for (int i = 0; i < 3; i++)
            {
                if (_reelLocked[i]) continue;

                if (_spinElapsed >= _reelStopTimes[i])
                {
                    _reelLocked[i] = true;
                    _reelAngles[i] = SymbolToDrumAngle(_targetSymbols[i]);
                    ApplyReelAngle(i, _reelAngles[i]);
                    if (_sfxSource != null && _reelStopClip != null)
                    {
                        _sfxSource.pitch = 0.92f + i * 0.08f + UnityEngine.Random.Range(-0.04f, 0.04f);
                        _sfxSource.PlayOneShot(_reelStopClip, 0.85f);
                    }
                }
                else
                {
                    float speedDeg = 820f + i * 95f;
                    if (i == 2 && _hasSuspense && _reelLocked[1])
                    {
                        // Dramatic deceleration stutter on Reel 3!
                        float rem = Mathf.Clamp01((_reelStopTimes[2] - _spinElapsed) / 0.75f);
                        speedDeg = Mathf.Lerp(110f, 720f, rem * rem);
                        if (reelBacklight != null)
                        {
                            reelBacklight.intensity = 2.6f + Mathf.Abs(Mathf.Sin(_spinElapsed * 22f)) * 2.2f;
                        }
                    }

                    _reelAngles[i] = (_reelAngles[i] + speedDeg * dt) % 360f;
                    ApplyReelAngle(i, _reelAngles[i]);
                }
            }

            if (_reelLocked[0] && _reelLocked[1] && _reelLocked[2])
            {
                ResolveSpinOutcome();
            }
        }

        private void ResolveSpinOutcome()
        {
            _isSpinning = false;
            if (reelBacklight != null) reelBacklight.intensity = 2.6f;

            bool isTripleSkull = _targetSymbols[0] == FortunaSymbol.Skull
                              && _targetSymbols[1] == FortunaSymbol.Skull
                              && _targetSymbols[2] == FortunaSymbol.Skull;
            bool isJackpot = _targetSymbols[0] == FortunaSymbol.Star
                          && _targetSymbols[1] == FortunaSymbol.Star
                          && _targetSymbols[2] == FortunaSymbol.Star;

            if (isTripleSkull)
            {
                _lockoutTimer = 8.0f;
                SetDisplayText("BLOWOUT!\nOUT OF ORDER");
                TriggerSkullBlowout();
                quartermasterNpc?.OnFortunaResult(isSkull: true, isJackpot: false, isBust: true);
                OnServerGrantPayout?.Invoke(0);
                return;
            }

            if (_pendingPayoutRub > 0)
            {
                if (_creditLocallyOnEnd)
                {
                    CrewWalletPersistence.Credit(_pendingPayoutRub);
                }
                OnServerGrantPayout?.Invoke(_pendingPayoutRub);

                _winFlashTimer = isJackpot ? 3.8f : 1.8f;
                _winFlashIsJackpot = isJackpot;
                string label = isJackpot
                    ? $"JACKPOT!\n+{_pendingPayoutRub}₽"
                    : _pendingPrizeItem != WorldItemKind.None
                        ? $"PRIZE!\n+{_pendingPayoutRub}₽"
                        : $"WIN!\n+{_pendingPayoutRub}₽";
                SetDisplayText(label);

                if (_sfxSource != null)
                {
                    if (isJackpot && _jackpotFanfareClip != null)
                    {
                        _sfxSource.pitch = 1.0f;
                        _sfxSource.PlayOneShot(_jackpotFanfareClip, 0.95f);
                    }
                    else if (_winCoinClip != null)
                    {
                        _sfxSource.pitch = UnityEngine.Random.Range(0.96f, 1.05f);
                        _sfxSource.PlayOneShot(_winCoinClip, 0.88f);
                    }
                }

                if (_pendingPrizeItem != WorldItemKind.None)
                {
                    DropPhysicalPrize(_pendingPrizeItem);
                }

                if (isJackpot)
                {
                    quartermasterNpc?.OnFortunaResult(isSkull: false, isJackpot: true, isBust: false);
                }
            }
            else
            {
                SetDisplayText($"BUST.\nBET {CurrentBetRub}₽");
                SetStatusLamp(new Color(0.62f, 0.24f, 0.16f, 1f), 1.1f);
                if (LocalRng.NextDouble() < 0.45)
                {
                    quartermasterNpc?.OnFortunaResult(isSkull: false, isJackpot: false, isBust: true);
                }
                OnServerGrantPayout?.Invoke(0);
            }
        }

        private void DropPhysicalPrize(WorldItemKind kind)
        {
            Vector3 pos = chuteSpawnPoint != null
                ? chuteSpawnPoint.position
                : transform.position + transform.forward * 0.55f + Vector3.up * 0.52f;
            WorldItemPickup item = WorldItemFactory.Spawn(kind, pos, null, startDynamic: true);
            Rigidbody rb = item != null ? item.GetComponent<Rigidbody>() : null;
            if (rb != null)
            {
                rb.AddForce(transform.forward * 1.45f + Vector3.up * 1.15f, ForceMode.VelocityChange);
            }
        }

        private void TriggerSkullBlowout()
        {
            Vector3 origin = smokeOrigin != null ? smokeOrigin.position : transform.position + Vector3.up * 1.25f + transform.forward * 0.36f;

            if (_sfxSource != null && _skullBlowoutClip != null)
            {
                _sfxSource.pitch = UnityEngine.Random.Range(0.94f, 1.04f);
                _sfxSource.PlayOneShot(_skullBlowoutClip, 0.96f);
            }

            // Saved URP smoke + spark burst (ZERO purple quads!)
            SpawnBurst(origin, KlaxonVfxMaterials.CorditeSmoke, new Color(0.22f, 0.22f, 0.21f, 0.85f), 26, 0.28f, 0.65f, 1.9f);
            SpawnBurst(origin, KlaxonVfxMaterials.ImpactSparks, new Color(1.0f, 0.72f, 0.22f, 1f), 32, 0.04f, 0.10f, 4.2f);

            // Knockback + camera trauma to anyone standing right in front of the cabinet!
            GreyboxPlayerController p = _lastSpinner != null ? _lastSpinner : FindAnyObjectByType<GreyboxPlayerController>();
            if (p != null && Vector3.Distance(p.transform.position, transform.position) <= 3.6f)
            {
                Vector3 push = (p.transform.position - transform.position);
                push.y = 0f;
                if (push.sqrMagnitude < 0.01f) push = transform.forward;
                p.AddImpulse(push.normalized * 5.2f + Vector3.up * 2.1f);
                TraumaCamera.AddTrauma(0.28f);
            }
            else
            {
                TraumaCamera.AddTraumaAt(0.28f, origin, 8f);
            }
        }

        private static void SpawnBurst(Vector3 pos, Material savedMat, Color col, int count, float minSz, float maxSz, float speed)
        {
            GameObject go = new GameObject("FortunaBlowoutBurst");
            go.transform.position = pos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSz, maxSz);
            main.startColor = col;
            main.gravityModifier = maxSz < 0.15f ? 1.2f : -0.18f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 36f;
            shape.radius = 0.12f;
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            if (savedMat != null) pr.sharedMaterial = savedMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            Destroy(go, 2.2f);
        }

        private void ApplyReelAngle(int index, float deg)
        {
            if (reelDrums == null || index >= reelDrums.Length || reelDrums[index] == null) return;
            // Cylinders are oriented sideways along local X (rotZ = 90) so spinning around X rolls symbols vertically!
            reelDrums[index].localRotation = Quaternion.Euler(deg, 0f, 90f);
        }

        private static float SymbolToDrumAngle(FortunaSymbol sym)
        {
            // 6 evenly spaced bands around the 360-deg drum
            return ((int)sym) * 60f;
        }

        private void SetDisplayText(string txt)
        {
            if (displayReadout != null) displayReadout.text = txt;
        }

        private void SetStatusLamp(Color col, float emissionMult)
        {
            if (statusLampRenderer == null) return;
            if (_lampMpb == null) _lampMpb = new MaterialPropertyBlock();
            statusLampRenderer.GetPropertyBlock(_lampMpb);
            _lampMpb.SetColor("_BaseColor", col);
            _lampMpb.SetColor("_EmissionColor", col * emissionMult);
            statusLampRenderer.SetPropertyBlock(_lampMpb);
        }

        private void ApplyProceduralReelTextures()
        {
            // Build a crisp 6-symbol strip texture wrapped around the 3 cylindrical drums!
            const int w = 256;
            const int h = 128;
            _reelStripTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            Color paper = new Color(0.88f, 0.83f, 0.70f, 1f);
            Color ink = new Color(0.11f, 0.11f, 0.10f, 1f);
            Color red = new Color(0.82f, 0.18f, 0.14f, 1f);
            Color teal = new Color(0.16f, 0.62f, 0.68f, 1f);
            Color olive = new Color(0.28f, 0.36f, 0.22f, 1f);
            Color gold = new Color(0.86f, 0.62f, 0.14f, 1f);

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int band = (x * 6) / w; // 0..5 around circumference
                    float u = ((x * 6f) / w - band) * 2f - 1f;
                    float v = (y / (float)h) * 2f - 1f;
                    Color c = paper;

                    // Crisp dark divider bar between drum bands
                    if (Mathf.Abs(u) > 0.90f || Mathf.Abs(v) > 0.88f)
                    {
                        c = ink;
                    }
                    else
                    {
                        switch (band)
                        {
                            case 0: // STAR (crimson 5-point star)
                                float ang = Mathf.Atan2(v, u);
                                float rad = Mathf.Sqrt(u * u + v * v);
                                float starR = 0.44f + 0.24f * Mathf.Cos(ang * 5f - Mathf.PI * 0.5f);
                                if (rad < starR) c = red;
                                break;
                            case 1: // NAGANT (revolver block silhouette)
                                bool bar = v > 0.04f && v < 0.26f && u > -0.15f && u < 0.72f;
                                bool cyl = Mathf.Abs(u + 0.12f) < 0.20f && Mathf.Abs(v - 0.08f) < 0.20f;
                                bool grp = u > -0.62f && u < -0.22f && v < 0.10f && v > -0.62f && Mathf.Abs(u + 0.42f - v * 0.25f) < 0.15f;
                                if (bar || cyl) c = ink;
                                else if (grp) c = gold;
                                break;
                            case 2: // CANTEEN (rounded teal flask)
                                if (u * u * 1.4f + (v + 0.10f) * (v + 0.10f) < 0.34f || (Mathf.Abs(u) < 0.16f && v > 0.35f && v < 0.68f))
                                    c = teal;
                                break;
                            case 3: // SEVEN (bold Soviet numeral 7)
                                bool topBar = v > 0.32f && v < 0.62f && u > -0.52f && u < 0.52f;
                                bool diag = v <= 0.34f && v > -0.64f && Mathf.Abs(u - (v * 0.42f + 0.16f)) < 0.17f;
                                if (topBar || diag) c = red;
                                break;
                            case 4: // BOOT (heavy EOD boot silhouette)
                                bool shaft = u > -0.45f && u < 0.05f && v > -0.45f && v < 0.58f;
                                bool toe = u > -0.45f && u < 0.58f && v > -0.58f && v < -0.12f;
                                if (shaft || toe) c = olive;
                                break;
                            case 5: // SKULL (stark skull on black band!)
                                c = ink;
                                bool cranium = u * u + (v - 0.14f) * (v - 0.14f) < 0.34f;
                                bool jaw = Mathf.Abs(u) < 0.30f && v > -0.56f && v < 0.02f;
                                if (cranium || jaw) c = paper;
                                bool eyeL = (u + 0.22f) * (u + 0.22f) + (v - 0.12f) * (v - 0.12f) < 0.028f;
                                bool eyeR = (u - 0.22f) * (u - 0.22f) + (v - 0.12f) * (v - 0.12f) < 0.028f;
                                if (eyeL || eyeR) c = red;
                                break;
                        }
                    }

                    px[y * w + x] = c;
                }
            }

            _reelStripTex.SetPixels(px);
            _reelStripTex.Apply(false, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _reelMat = new Material(sh) { name = "Fortuna_ReelDrumMat" };
            _reelMat.SetTexture("_BaseMap", _reelStripTex);
            _reelMat.SetColor("_BaseColor", Color.white);
            _reelMat.SetFloat("_Smoothness", 0.28f);

            if (reelDrums != null)
            {
                for (int i = 0; i < reelDrums.Length; i++)
                {
                    if (reelDrums[i] == null) continue;
                    Renderer rend = reelDrums[i].GetComponent<Renderer>();
                    if (rend != null) rend.sharedMaterial = _reelMat;
                }
            }
        }

        private void EnsureAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1.0f;
            _sfxSource.minDistance = 1.8f;
            _sfxSource.maxDistance = 15.0f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1983);

            _leverClip = MakeClip("Fortuna_Lever", sr, 0.28f, (t, n) =>
                (Mathf.Sin(t * Mathf.PI * 2f * (160f - t * 220f)) * 0.7f + n * 0.4f) * Mathf.Exp(-t * 16f));

            _reelTickClip = MakeClip("Fortuna_Tick", sr, 0.032f, (t, n) =>
                (Mathf.Sin(t * Mathf.PI * 2f * 920f) * 0.45f + n * 0.55f) * Mathf.Exp(-t * 120f));

            _reelStopClip = MakeClip("Fortuna_Stop", sr, 0.14f, (t, n) =>
                (Mathf.Sin(t * Mathf.PI * 2f * 135f) * 0.85f + Mathf.Sin(t * Mathf.PI * 2f * 410f) * 0.35f + n * 0.35f) * Mathf.Exp(-t * 28f));

            _dialClickClip = MakeClip("Fortuna_Dial", sr, 0.055f, (t, n) =>
                (Mathf.Sin(t * Mathf.PI * 2f * 1450f) * 0.55f + n * 0.3f) * Mathf.Exp(-t * 75f));

            _winCoinClip = MakeClip("Fortuna_WinCoins", sr, 0.65f, (t, n) =>
            {
                float ping = 0f;
                for (int k = 0; k < 5; k++)
                {
                    float dt = t - k * 0.09f;
                    if (dt > 0f) ping += Mathf.Sin(dt * Mathf.PI * 2f * (1850f + k * 210f)) * Mathf.Exp(-dt * 24f) * 0.38f;
                }
                return ping;
            });

            // Brief playful 8-note Soviet folk (Kalinka-inspired) accordion/balalaika burst!
            float[] notes = { 587.3f, 523.3f, 440.0f, 493.9f, 523.3f, 440.0f, 587.3f, 659.3f };
            _jackpotFanfareClip = MakeClip("Fortuna_Kalinka", sr, 1.35f, (t, n) =>
            {
                int idx = Mathf.Clamp((int)(t / 0.16f), 0, notes.Length - 1);
                float lt = t - idx * 0.16f;
                float f = notes[idx];
                float env = Mathf.Exp(-lt * 7.5f);
                return (Mathf.Sin(t * Mathf.PI * 2f * f) * 0.5f + Mathf.Sin(t * Mathf.PI * 2f * f * 2f) * 0.22f) * env;
            });

            _skullBlowoutClip = MakeClip("Fortuna_SkullPop", sr, 0.85f, (t, n) =>
            {
                float pop = Mathf.Sin(t * Mathf.PI * 2f * 72f) * Mathf.Exp(-t * 14f) * 0.95f;
                float fizz = n * Mathf.Exp(-t * 3.8f) * 0.65f;
                float clang = Mathf.Sin(t * Mathf.PI * 2f * 340f) * Mathf.Exp(-t * 12f) * 0.35f;
                return pop + fizz + clang;
            });
        }

        private static AudioClip MakeClip(string name, int sr, float dur, Func<float, float, float> eval)
        {
            int len = Mathf.Max(64, (int)(sr * dur));
            float[] buf = new float[len];
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                buf[i] = Mathf.Clamp(eval(t, n), -1f, 1f);
            }
            AudioClip c = AudioClip.Create(name, len, 1, sr, false);
            c.SetData(buf, 0);
            return c;
        }
    }
}

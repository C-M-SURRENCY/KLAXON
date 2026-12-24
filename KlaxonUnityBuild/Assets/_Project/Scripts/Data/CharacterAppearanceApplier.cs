using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    public enum AvatarSwapPart : byte
    {
        Helmet = 0,
        Visor = 1,
        Suit = 2,
        Patch = 3
    }

    /// <summary>
    /// Modular EOD-7 avatar applier + alive procedural stance &amp; motion driver shared across:
    /// 1) Lobby Local Mirror Body (Layer LocalPlayerBody)
    /// 2) Truck Intro Seated Bodies (Phase1_GreyboxTest)
    /// 3) Remote NetworkPlayer Rigs (FishNet synced)
    ///
    /// Replaces stiff mannequin posture with a relaxed, wide-shouldered heavy bomb-suit stance:
    /// - Slight knee bend, contrapposto weight shift, heavy shoulder slump, bowed A-frame arms
    /// - Slow deep breathing, deadpan idle fidgets every 7–14s (visor adjust / strap tug / shoulder roll)
    /// - SecondOrderDynamics reactive bounce on gear swaps inside the Lobby Mirror
    /// - Live real-time mirroring of crouch kneel, walk/sprint waddle, head look, groin-apron lag, &amp; Kalinka jig!
    /// </summary>
    public sealed class CharacterAppearanceApplier : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Catalog")]
        [SerializeField] private CharacterCustomizationCatalogSO defaultCatalog;

        [Header("Sockets & Variant Groups")]
        [SerializeField] private Transform socketHelmet;
        [SerializeField] private Transform socketVisor;
        [SerializeField] private Transform socketShoulderPatch;
        [SerializeField] private GameObject[] helmetStyleVariants;
        [SerializeField] private GameObject[] patchStyleVariants;

        [Header("Colorable Renderers")]
        [SerializeField] private Renderer[] suitRenderers;
        [SerializeField] private Renderer[] helmetAccentRenderers;
        [SerializeField] private Renderer[] visorRenderers;
        [SerializeField] private Renderer[] patchRenderers;
        [SerializeField] private Renderer radioMicLedRenderer;

        [Header("Stencil Display")]
        [SerializeField] private TextMesh chestStencilText;
        [SerializeField] private TextMesh backStencilText;

        [Header("Articulated EOD-7 Rig Pivots")]
        [SerializeField] private Transform upperBodyPivot;
        [SerializeField] private Transform torsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform groinApronPivot;
        [SerializeField] private Transform blastCollarPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftKneePivot;
        [SerializeField] private Transform rightKneePivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftElbowPivot;
        [SerializeField] private Transform rightElbowPivot;

        private MaterialPropertyBlock _mpb;
        private CharacterAppearanceState _currentState = CharacterAppearanceState.Default;
        private bool _seatedMode;
        private float _walkCyclePhase;
        private float _fidgetCooldown = 8.5f;
        private float _fidgetTimer = -1f;
        private int _fidgetKind; // 0 = visor adjust, 1 = strap tug, 2 = shoulder roll
        private int _fidgetSeq;
        private System.Random _rng = new System.Random(1987);

        // SecondOrderDynamics reactive swap juice & groin apron pendulum lag!
        private SecondOrderDynamicsFloat _helmDropDyn = new SecondOrderDynamicsFloat(4.8f, 0.56f, 0.9f, 0f);
        private SecondOrderDynamicsFloat _visorFlipDyn = new SecondOrderDynamicsFloat(5.6f, 0.62f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _shoulderShakeDyn = new SecondOrderDynamicsFloat(6.2f, 0.50f, 1.2f, 0f);
        private SecondOrderDynamicsFloat _apronSwingDyn = new SecondOrderDynamicsFloat(3.8f, 0.60f, 0.8f, 0f);
        private Vector3 _helmetSocketBasePos;
        private bool _baseCached;
        private float _speakingRms;

        public CharacterAppearanceState CurrentState => _currentState;
        public CharacterCustomizationCatalogSO DefaultCatalog => defaultCatalog;
        public bool IsFidgeting => _fidgetTimer >= 0f;
        public float ActiveKneeBendDeg => leftKneePivot != null ? leftKneePivot.localEulerAngles.x : 0f;
        public float ActiveTorsoTiltDeg => torsoPivot != null ? Mathf.DeltaAngle(0f, torsoPivot.localEulerAngles.z) : 0f;
        public bool IsSeated => _seatedMode;

        public void ConfigureRig(
            CharacterCustomizationCatalogSO catalog,
            Transform helmSocket,
            Transform visorSocket,
            Transform patchSocket,
            GameObject[] helmVariants,
            GameObject[] patchVariants,
            Renderer[] suitRends,
            Renderer[] helmAccentRends,
            Renderer[] visorRends,
            Renderer[] patchRends,
            TextMesh chestStencil,
            TextMesh backStencil,
            Transform upperPivot = null,
            Transform legL = null,
            Transform legR = null,
            Transform armL = null,
            Transform armR = null,
            Transform torso = null,
            Transform head = null,
            Transform groinApron = null,
            Transform collar = null,
            Transform kneeL = null,
            Transform kneeR = null,
            Transform elbowL = null,
            Transform elbowR = null,
            Renderer micLed = null)
        {
            defaultCatalog = catalog;
            socketHelmet = helmSocket;
            socketVisor = visorSocket;
            socketShoulderPatch = patchSocket;
            helmetStyleVariants = helmVariants;
            patchStyleVariants = patchVariants;
            suitRenderers = suitRends;
            helmetAccentRenderers = helmAccentRends;
            visorRenderers = visorRends;
            patchRenderers = patchRends;
            chestStencilText = chestStencil;
            backStencilText = backStencil;
            upperBodyPivot = upperPivot;
            leftLegPivot = legL;
            rightLegPivot = legR;
            leftArmPivot = armL;
            rightArmPivot = armR;
            torsoPivot = torso;
            headPivot = head;
            groinApronPivot = groinApron;
            blastCollarPivot = collar;
            leftKneePivot = kneeL;
            rightKneePivot = kneeR;
            leftElbowPivot = elbowL;
            rightElbowPivot = elbowR;
            if (micLed != null) radioMicLedRenderer = micLed;
            CacheBasePoses();
        }

        private void Awake()
        {
            CacheBasePoses();
            _fidgetCooldown = 7f + (float)_rng.NextDouble() * 7f;
        }

        private void CacheBasePoses()
        {
            if (_baseCached) return;
            if (socketHelmet != null) _helmetSocketBasePos = socketHelmet.localPosition;
            _baseCached = true;
        }

        public void Apply(CharacterAppearanceState state, CharacterCustomizationCatalogSO catalog = null)
        {
            CharacterCustomizationCatalogSO cat = catalog != null ? catalog : defaultCatalog;
            if (cat != null) state = cat.Sanitize(state);

            _currentState = state;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            if (helmetStyleVariants != null)
            {
                for (int i = 0; i < helmetStyleVariants.Length; i++)
                {
                    if (helmetStyleVariants[i] != null) helmetStyleVariants[i].SetActive(i == state.helmetStyleIndex);
                }
            }

            if (patchStyleVariants != null)
            {
                for (int i = 0; i < patchStyleVariants.Length; i++)
                {
                    if (patchStyleVariants[i] != null) patchStyleVariants[i].SetActive(i == state.patchStyleIndex);
                }
            }

            Color suitCol = cat != null ? cat.GetSuitColor(state.suitColorIndex) : new Color(0.25f, 0.30f, 0.21f, 1f);
            Color helmCol = cat != null ? cat.GetHelmetColor(state.helmetColorIndex) : new Color(0.32f, 0.37f, 0.25f, 1f);
            Color visorCol = cat != null ? cat.GetVisorColor(state.visorTintIndex) : new Color(0.14f, 0.16f, 0.16f, 1f);

            ApplyColorBatch(suitRenderers, suitCol, Color.black);
            ApplyColorBatch(helmetAccentRenderers, helmCol, helmCol * 0.05f);
            ApplyColorBatch(visorRenderers, visorCol, visorCol * 0.04f);
            ApplyColorBatch(patchRenderers, helmCol, Color.black);

            string num = state.StencilDisplay;
            if (chestStencilText != null) chestStencilText.text = num;
            if (backStencilText != null) backStencilText.text = num;
        }

        public void SetRadioSpeaking(float smoothedRms)
        {
            _speakingRms = Mathf.Clamp01(smoothedRms);
            if (radioMicLedRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            Color baseCol;
            Color emCol;
            if (_speakingRms < 0.04f)
            {
                radioMicLedRenderer.gameObject.SetActive(false);
                return;
            }
            radioMicLedRenderer.gameObject.SetActive(true);
            if (_speakingRms < 0.32f)
            {
                baseCol = new Color(0.22f, 0.92f, 0.36f, 1f);
                emCol = baseCol * Mathf.Lerp(1.2f, 2.4f, _speakingRms / 0.32f);
            }
            else if (_speakingRms < 0.58f)
            {
                baseCol = new Color(0.98f, 0.68f, 0.16f, 1f);
                emCol = baseCol * 2.8f;
            }
            else
            {
                baseCol = new Color(1.0f, 0.22f, 0.16f, 1f);
                emCol = baseCol * 3.4f;
            }

            radioMicLedRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, baseCol);
            _mpb.SetColor(ColorId, baseCol);
            _mpb.SetColor(EmissionColorId, emCol);
            radioMicLedRenderer.SetPropertyBlock(_mpb);
        }

        public void TriggerSwapBounce(AvatarSwapPart part)
        {
            switch (part)
            {
                case AvatarSwapPart.Helmet:
                    _helmDropDyn.Reset(0.14f);
                    _shoulderShakeDyn.AddImpulse(60f);
                    break;
                case AvatarSwapPart.Visor:
                    _visorFlipDyn.Reset(-52f);
                    break;
                default:
                    _shoulderShakeDyn.AddImpulse(110f);
                    break;
            }
        }

        public void TriggerIdleFidgetNow(int fidgetType = -1)
        {
            _fidgetKind = fidgetType >= 0 ? fidgetType % 3 : (_fidgetSeq++) % 3;
            _fidgetTimer = 0f;
            _fidgetCooldown = 7f + (float)_rng.NextDouble() * 7f;
        }

        public void SetSeatedPose(bool seated)
        {
            _seatedMode = seated;
            if (leftLegPivot != null) leftLegPivot.localRotation = seated ? Quaternion.Euler(-84f, -8f, 0f) : Quaternion.Euler(-7f, -7f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = seated ? Quaternion.Euler(-84f, 8f, 0f) : Quaternion.Euler(-7f, 7f, 0f);
            if (leftKneePivot != null) leftKneePivot.localRotation = seated ? Quaternion.Euler(78f, 0f, 0f) : Quaternion.Euler(14f, 0f, 0f);
            if (rightKneePivot != null) rightKneePivot.localRotation = seated ? Quaternion.Euler(78f, 0f, 0f) : Quaternion.Euler(14f, 0f, 0f);
            if (leftArmPivot != null) leftArmPivot.localRotation = seated ? Quaternion.Euler(-20f, 0f, -15f) : Quaternion.Euler(-6f, 0f, -15f);
            if (rightArmPivot != null) rightArmPivot.localRotation = seated ? Quaternion.Euler(-20f, 0f, 15f) : Quaternion.Euler(-6f, 0f, 15f);
            if (leftElbowPivot != null) leftElbowPivot.localRotation = seated ? Quaternion.Euler(-44f, 0f, 0f) : Quaternion.Euler(-18f, 0f, 0f);
            if (rightElbowPivot != null) rightElbowPivot.localRotation = seated ? Quaternion.Euler(-44f, 0f, 0f) : Quaternion.Euler(-18f, 0f, 0f);
            if (upperBodyPivot != null) upperBodyPivot.localPosition = seated ? new Vector3(0f, -0.06f, 0f) : Vector3.zero;
        }

        /// <summary>
        /// Drives the living heavy EOD-7 pose every frame (Mirror, Customization, Remote peers &amp; Kalinka jig).
        /// </summary>
        public void UpdateAlivePose(
            float dt,
            float time,
            bool isCrouching,
            float moveSpeed01,
            float headPitchDeg,
            float headYawDeg,
            bool isDancingJig,
            float jigBeatPhase01 = 0f,
            bool lookingAtMirror = false)
        {
            CacheBasePoses();
            float cdt = Mathf.Clamp(dt, 0f, 0.06f);

            // Solve reactive swap springs & groin apron pendulum
            float helmDrop = _helmDropDyn.Update(cdt, 0f);
            float visorFlip = _visorFlipDyn.Update(cdt, 0f);
            float shakeRoll = _shoulderShakeDyn.Update(cdt, 0f);

            if (socketHelmet != null) socketHelmet.localPosition = _helmetSocketBasePos + Vector3.up * helmDrop;
            if (socketVisor != null) socketVisor.localRotation = Quaternion.Euler(visorFlip, 0f, 0f);

            if (_seatedMode)
            {
                if (torsoPivot != null) torsoPivot.localRotation = Quaternion.Euler(4f + Mathf.Sin(time * 1.4f) * 1.2f, 0f, shakeRoll * 0.25f);
                return;
            }

            // Advance gait / idle timers
            float breath = Mathf.Sin(time * 1.45f);
            float weightShift = Mathf.Sin(time * 0.62f);
            float speed = Mathf.Clamp01(moveSpeed01);
            if (speed > 0.05f) _walkCyclePhase += cdt * Mathf.Lerp(5.4f, 10.6f, speed);

            // Deadpan idle fidgets every 7–14s when standing still & not dancing
            float fidArmR = 0f, fidArmL = 0f, fidElbowR = 0f, fidElbowL = 0f, fidShrug = 0f, fidHeadX = 0f;
            if (speed < 0.06f && !isDancingJig && !isCrouching)
            {
                if (_fidgetTimer < 0f)
                {
                    _fidgetCooldown -= cdt;
                    if (_fidgetCooldown <= 0f) TriggerIdleFidgetNow();
                }
                else
                {
                    _fidgetTimer += cdt;
                    float dur = _fidgetKind == 2 ? 1.3f : 1.75f;
                    float u = Mathf.Clamp01(_fidgetTimer / dur);
                    float w = Mathf.Sin(u * Mathf.PI);
                    if (_fidgetKind == 0) { fidArmR = -w * 88f; fidElbowR = -w * 54f; fidHeadX = -w * 8f; } // adjust visor
                    else if (_fidgetKind == 1) { fidArmL = -w * 52f; fidElbowL = -w * 64f; } // tug chest strap
                    else { fidShrug = w * 0.036f; } // roll heavy shoulders
                    if (u >= 1f) _fidgetTimer = -1f;
                }
            }
            else _fidgetTimer = -1f;

            // Default relaxed wide heavy EOD-7 stance + live overrides
            float hipY = -0.015f; // slight stubby athletic bend (keeps top helmet ~1.42–1.45m!)
            float legLX = -7f, legRX = -7f;
            float kneeLX = 14f, kneeRX = 14f;
            float armLX = -6f, armRX = -6f;
            float armLY = 0f, armRY = 0f;
            float armLZ = -15f, armRZ = 15f; // bowed wide OUTWARD A-frame arms!
            float elbowLX = -18f, elbowRX = -18f;
            float torsoX = 4.2f; // heavy forward slump
            float torsoZ = weightShift * 3.2f + shakeRoll * 0.35f; // funny penguin contrapposto shift!
            float targetApronX = -4f + breath * 1.6f;

            if (isDancingJig)
            {
                // Hilarious stubby penguin Kazachok Russian Squat Jig!
                float kick = Mathf.Sin(jigBeatPhase01 * Mathf.PI * 2f);
                float bounce = Mathf.Abs(kick) * 0.12f;
                hipY = -0.22f + bounce;
                torsoZ = kick * 9.0f + shakeRoll * 0.3f;
                torsoX = 11f;
                armLX = -36f; armRX = -36f; armLY = 30f; armRY = -30f; armLZ = 14f; armRZ = -14f;
                elbowLX = -78f; elbowRX = -78f;
                if (kick >= 0f)
                {
                    legLX = -72f; kneeLX = 10f;
                    legRX = -66f; kneeRX = 88f;
                }
                else
                {
                    legLX = -66f; kneeLX = 88f;
                    legRX = -72f; kneeRX = 10f;
                }
                targetApronX = -28f - Mathf.Abs(kick) * 24f;
            }
            else if (isCrouching)
            {
                // Stubby armored EOD kneel
                hipY = -0.20f;
                legLX = -58f; kneeLX = 82f;
                legRX = -42f; kneeRX = 72f;
                torsoX = 16f;
                armLX = -18f; armRX = -18f;
                targetApronX = -22f;
            }
            else if (speed > 0.05f)
            {
                // Extra comical bouncy external waddle on stubby suits (FP camera stays super calm!)
                float s = Mathf.Sin(_walkCyclePhase);
                float c = Mathf.Cos(_walkCyclePhase);
                hipY = -0.015f - Mathf.Abs(c) * 0.040f * speed;
                legLX = -7f + s * 32f * speed;
                legRX = -7f - s * 32f * speed;
                kneeLX = 14f + Mathf.Max(0f, -s) * 32f * speed;
                kneeRX = 14f + Mathf.Max(0f, s) * 32f * speed;
                armLX = -6f - s * 24f * speed;
                armRX = -6f + s * 24f * speed;
                torsoX = 4.2f + speed * 9.5f;
                torsoZ = s * (5.2f + speed * 4.2f) + shakeRoll * 0.35f;
                targetApronX = -8f - Mathf.Abs(s) * 20f * speed;
            }

            float apronX = _apronSwingDyn.Update(cdt, targetApronX);

            if (upperBodyPivot != null)
            {
                upperBodyPivot.localPosition = new Vector3(
                    isDancingJig ? Mathf.Sin(jigBeatPhase01 * Mathf.PI * 2f) * 0.06f : weightShift * 0.014f,
                    hipY,
                    0f);
            }

            if (torsoPivot != null)
            {
                torsoPivot.localPosition = new Vector3(0f, 0.62f + breath * 0.012f + fidShrug, 0f);
                torsoPivot.localRotation = Quaternion.Euler(torsoX, 0f, torsoZ);
            }

            if (blastCollarPivot != null)
            {
                blastCollarPivot.localPosition = new Vector3(0f, 0.42f + breath * 0.008f + fidShrug * 0.6f, -0.01f);
            }

            if (groinApronPivot != null)
            {
                groinApronPivot.localRotation = Quaternion.Euler(apronX, 0f, -torsoZ * 0.5f);
            }

            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(legLX, -7f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(legRX, 7f, 0f);
            if (leftKneePivot != null) leftKneePivot.localRotation = Quaternion.Euler(kneeLX, 0f, 0f);
            if (rightKneePivot != null) rightKneePivot.localRotation = Quaternion.Euler(kneeRX, 0f, 0f);

            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(armLX + fidArmL, armLY, armLZ);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(armRX + fidArmR, armRY, armRZ);
            if (leftElbowPivot != null) leftElbowPivot.localRotation = Quaternion.Euler(elbowLX + fidElbowL, 0f, 0f);
            if (rightElbowPivot != null) rightElbowPivot.localRotation = Quaternion.Euler(elbowRX + fidElbowR, 0f, 0f);

            if (headPivot != null)
            {
                float mirrorTilt = lookingAtMirror ? Mathf.Sin(time * 0.55f) * 3.5f : 0f;
                float jigBob = isDancingJig ? Mathf.Sin(jigBeatPhase01 * Mathf.PI * 4f) * 6f : 0f;
                // Subtle ~1.5-3.0 deg head/helmet talk bob proportional to active voice RMS!
                float talkBob = _speakingRms >= 0.05f
                    ? Mathf.Sin(time * 22f) * Mathf.Lerp(1.4f, 3.1f, Mathf.Clamp01(_speakingRms * 1.6f))
                    : 0f;
                headPivot.localRotation = Quaternion.Euler(
                    Mathf.Clamp(headPitchDeg, -42f, 42f) + fidHeadX + jigBob + talkBob,
                    Mathf.Clamp(headYawDeg, -55f, 55f),
                    mirrorTilt - torsoZ * 0.35f);
            }
        }

        public void ApplyIdleBreathing(float t)
        {
            UpdateAlivePose(Time.deltaTime, t, false, 0f, 0f, 0f, false, 0f, lookingAtMirror: true);
        }

        private void ApplyColorBatch(Renderer[] rends, Color baseCol, Color emissionCol)
        {
            if (rends == null) return;
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, baseCol);
                _mpb.SetColor(ColorId, baseCol);
                if (emissionCol.maxColorComponent > 0.001f) _mpb.SetColor(EmissionColorId, emissionCol);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}

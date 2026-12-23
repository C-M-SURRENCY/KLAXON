using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    /// <summary>
    /// Modular avatar applier shared across ALL 3 places:
    /// 1) Lobby Local Mirror Body (Layer LocalPlayerBody)
    /// 2) Truck Intro Seated Bodies (Phase1_GreyboxTest)
    /// 3) Remote NetworkPlayer Rigs (FishNet synced)
    /// Swaps pre-parented helmet/patch style variants cleanly and applies tints via MaterialPropertyBlock (zero leaks).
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

        [Header("Stencil Display")]
        [SerializeField] private TextMesh chestStencilText;
        [SerializeField] private TextMesh backStencilText;

        [Header("Optional Seated Pose")]
        [SerializeField] private Transform upperBodyPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;

        private MaterialPropertyBlock _mpb;
        private CharacterAppearanceState _currentState = CharacterAppearanceState.Default;

        public CharacterAppearanceState CurrentState => _currentState;
        public CharacterCustomizationCatalogSO DefaultCatalog => defaultCatalog;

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
            Transform armR = null)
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
        }

        public void Apply(CharacterAppearanceState state, CharacterCustomizationCatalogSO catalog = null)
        {
            CharacterCustomizationCatalogSO cat = catalog != null ? catalog : defaultCatalog;
            if (cat != null)
            {
                state = cat.Sanitize(state);
            }

            _currentState = state;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // 1. Toggle pre-parented helmet variants (zero Instantiate/Destroy churn)
            if (helmetStyleVariants != null)
            {
                for (int i = 0; i < helmetStyleVariants.Length; i++)
                {
                    if (helmetStyleVariants[i] != null)
                    {
                        helmetStyleVariants[i].SetActive(i == state.helmetStyleIndex);
                    }
                }
            }

            // 2. Toggle patch/stripe variants
            if (patchStyleVariants != null)
            {
                for (int i = 0; i < patchStyleVariants.Length; i++)
                {
                    if (patchStyleVariants[i] != null)
                    {
                        patchStyleVariants[i].SetActive(i == state.patchStyleIndex);
                    }
                }
            }

            // 3. Apply tints via MaterialPropertyBlock
            Color suitCol = cat != null ? cat.GetSuitColor(state.suitColorIndex) : new Color(0.25f, 0.30f, 0.22f, 1f);
            Color helmCol = cat != null ? cat.GetHelmetColor(state.helmetColorIndex) : new Color(0.78f, 0.56f, 0.16f, 1f);
            Color visorCol = cat != null ? cat.GetVisorColor(state.visorTintIndex) : new Color(0.66f, 0.74f, 0.72f, 1f);

            ApplyColorBatch(suitRenderers, suitCol, Color.black);
            ApplyColorBatch(helmetAccentRenderers, helmCol, helmCol * 0.08f);
            ApplyColorBatch(visorRenderers, visorCol, visorCol * 0.06f);
            ApplyColorBatch(patchRenderers, helmCol, Color.black);

            // 4. Update chest & back stencil ("01".."04")
            string num = state.StencilDisplay;
            if (chestStencilText != null) chestStencilText.text = num;
            if (backStencilText != null) backStencilText.text = num;
        }

        public void SetSeatedPose(bool seated)
        {
            if (leftLegPivot != null)
            {
                leftLegPivot.localRotation = seated ? Quaternion.Euler(-86f, 0f, 0f) : Quaternion.identity;
            }

            if (rightLegPivot != null)
            {
                rightLegPivot.localRotation = seated ? Quaternion.Euler(-86f, 0f, 0f) : Quaternion.identity;
            }

            if (leftArmPivot != null)
            {
                leftArmPivot.localRotation = seated ? Quaternion.Euler(-28f, 0f, 10f) : Quaternion.identity;
            }

            if (rightArmPivot != null)
            {
                rightArmPivot.localRotation = seated ? Quaternion.Euler(-28f, 0f, -10f) : Quaternion.identity;
            }

            if (upperBodyPivot != null)
            {
                upperBodyPivot.localPosition = seated ? new Vector3(0f, -0.46f, 0f) : Vector3.zero;
            }
        }

        public void ApplyIdleBreathing(float t)
        {
            if (upperBodyPivot != null)
            {
                float breath = Mathf.Sin(t * 1.45f) * 0.012f;
                Vector3 basePos = upperBodyPivot.localPosition;
                upperBodyPivot.localPosition = new Vector3(basePos.x, basePos.y + (breath - _lastBreath), basePos.z);
                _lastBreath = breath;
            }
        }

        private float _lastBreath;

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
                if (emissionCol.maxColorComponent > 0.001f)
                {
                    _mpb.SetColor(EmissionColorId, emissionCol);
                }

                r.SetPropertyBlock(_mpb);
            }
        }
    }
}

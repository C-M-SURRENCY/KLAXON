using Klaxon.Containment;
using UnityEngine;

namespace Klaxon.AI
{
    /// <summary>
    /// Procedural ceiling-scraping hunch IK for the towering (~3.45m upright) Geiger Hunter inside
    /// ~2.85–3.26m corridors:
    /// - Upward SphereCast from shoulder height (~1.6m range) detects real ceiling/pipe clearance every frame.
    /// - Drives upper spine forward pitch (32°–48° stoop), lifts shoulders around the ears, bends knees deeper
    ///   (drops hip Y so skull/hunched back stays ~0.02–0.08m under the ceiling slab), and feeds downward+cocked
    ///   neck bias to HunterEyeController so recessed glowing eyes peer UP and down the hall at players!
    /// </summary>
    public sealed class HunterCeilingHunchIK : MonoBehaviour
    {
        [Header("Rig Pivots")]
        [SerializeField] private Transform bodyRigRoot;
        [SerializeField] private Transform upperSpinePivot;
        [SerializeField] private Transform leftShoulderPivot;
        [SerializeField] private Transform rightShoulderPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;

        [Header("Ceiling Probe")]
        [SerializeField] private float standingHeightM = 3.45f;
        [SerializeField] private float probeStartHeightM = 1.20f;
        [SerializeField] private float probeRadiusM = 0.24f;
        [SerializeField] private float probeRangeM = 2.60f;
        [SerializeField] private float targetCeilingClearanceM = 0.14f;
        [SerializeField] private float minStoopDeg = 34f;
        [SerializeField] private float maxStoopDeg = 68f;

        private float _currentStoopDeg = 46f;
        private float _currentHipDropM = 0.72f;
        private float _currentShoulderLiftM = 0.14f;
        private float _detectedCeilingHeightM = 2.35f;
        private GeigerHunterAI _hunterAI;
        private HunterVentCrawler _ventCrawler;
        private Vector3 _baseLeftShoulderPos;
        private Vector3 _baseRightShoulderPos;
        private bool _capturedBases;

        public float CurrentStoopDeg => _currentStoopDeg;
        public float DetectedCeilingHeightM => _detectedCeilingHeightM;
        public float HeadDownPitchBiasDeg => Mathf.Lerp(14f, 24f, Mathf.InverseLerp(minStoopDeg, maxStoopDeg, _currentStoopDeg));
        public float HeadSideCockExtraDeg => Mathf.Lerp(12f, 22f, Mathf.InverseLerp(minStoopDeg, maxStoopDeg, _currentStoopDeg));

        private void Awake()
        {
            _hunterAI = GetComponent<GeigerHunterAI>();
            _ventCrawler = GetComponent<HunterVentCrawler>();
            CaptureBaseOffsets();
        }

        public void Configure(
            Transform rigRoot,
            Transform spine,
            Transform shoulderL,
            Transform shoulderR,
            Transform legL,
            Transform legR,
            float uprightHeight = 3.45f)
        {
            bodyRigRoot = rigRoot;
            upperSpinePivot = spine;
            leftShoulderPivot = shoulderL;
            rightShoulderPivot = shoulderR;
            leftLegPivot = legL;
            rightLegPivot = legR;
            standingHeightM = uprightHeight;
            _capturedBases = false;
            CaptureBaseOffsets();
        }

        private void CaptureBaseOffsets()
        {
            if (_capturedBases) return;
            if (leftShoulderPivot != null) _baseLeftShoulderPos = leftShoulderPivot.localPosition;
            if (rightShoulderPivot != null) _baseRightShoulderPos = rightShoulderPivot.localPosition;
            _capturedBases = true;
        }

        private void LateUpdate()
        {
            CaptureBaseOffsets();
            float dt = Time.deltaTime;
            float crawlW = _ventCrawler != null ? _ventCrawler.CrawlWeight : 0f;
            float standW = 1f - crawlW;
            if (standW <= 0.01f) return;

            float ceilH = MeasureCeilingHeightM();
            _detectedCeilingHeightM = Mathf.Lerp(_detectedCeilingHeightM, ceilH, dt * 10f);

            // Clamp effective skull height strictly to ceilingClearance - 0.14m under 2.25-2.45m ceilings & 1.95-2.10m ducts!
            float maxAllowedHeadY = Mathf.Max(1.65f, _detectedCeilingHeightM - targetCeilingClearanceM);
            float deficitM = Mathf.Max(0f, standingHeightM - maxAllowedHeadY);
            float deficit = Mathf.Clamp01(deficitM / 1.55f);
            float targetStoop = Mathf.Lerp(minStoopDeg, maxStoopDeg, deficit);
            // Combine spine stoop foreshortening + hip knee-drop so skull NEVER penetrates low ceilings or 1.95m ducts!
            float stoopForeshortenM = 0.65f * (1f - Mathf.Cos(targetStoop * Mathf.Deg2Rad));
            float targetDrop = Mathf.Clamp(deficitM - stoopForeshortenM, 0.18f, 1.24f);
            float targetShLift = Mathf.Lerp(0.06f, 0.15f, deficit);

            _currentStoopDeg = Mathf.Lerp(_currentStoopDeg, targetStoop, dt * 9f);
            _currentHipDropM = Mathf.Lerp(_currentHipDropM, targetDrop, dt * 10f);
            _currentShoulderLiftM = Mathf.Lerp(_currentShoulderLiftM, targetShLift, dt * 8f);

            float stride = _hunterAI != null ? _hunterAI.StridePhase : 0f;
            float bob = _hunterAI != null && _hunterAI.CurrentMoveSpeed > 0.1f
                ? Mathf.Abs(Mathf.Sin(stride)) * 0.035f
                : 0f;

            if (bodyRigRoot != null)
            {
                float limpRoll = _hunterAI != null && _hunterAI.CurrentMoveSpeed > 0.1f
                    ? Mathf.Sin(stride) * 5.2f + Mathf.Sin(stride * 0.5f) * 2.5f
                    : 0f;
                bodyRigRoot.localPosition = new Vector3(0f, (-_currentHipDropM + bob) * standW, 0f);
                bodyRigRoot.localRotation = Quaternion.Euler(_currentStoopDeg * 0.34f * standW, 0f, limpRoll * standW);
            }

            if (upperSpinePivot != null)
            {
                upperSpinePivot.localRotation = Quaternion.Euler(_currentStoopDeg * 0.68f * standW, 0f, 2.5f * standW);
            }

            // Raise shoulders awkwardly around the ears!
            if (leftShoulderPivot != null)
            {
                leftShoulderPivot.localPosition = _baseLeftShoulderPos + Vector3.up * (_currentShoulderLiftM * standW);
            }

            if (rightShoulderPivot != null)
            {
                rightShoulderPivot.localPosition = _baseRightShoulderPos + Vector3.up * (_currentShoulderLiftM * 1.15f * standW);
            }

            // Bend knees deeper under extreme 2.25-2.45m crouch weight!
            float kneeBendDeg = Mathf.Lerp(22f, 54f, deficit);
            if (leftLegPivot != null)
            {
                leftLegPivot.localRotation = Quaternion.Euler((-kneeBendDeg + Mathf.Sin(stride) * 14f) * standW, 0f, 0f);
            }

            if (rightLegPivot != null)
            {
                rightLegPivot.localRotation = Quaternion.Euler((-kneeBendDeg - Mathf.Sin(stride) * 14f) * standW, 0f, 0f);
            }
        }

        private float MeasureCeilingHeightM()
        {
            Vector3 origin = transform.position + Vector3.up * probeStartHeightM;
            RaycastHit[] hits = Physics.SphereCastAll(origin, probeRadiusM, Vector3.up, probeRangeM, ~0, QueryTriggerInteraction.Ignore);
            float closest = standingHeightM + 0.5f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<ManualDoorLeaf>() != null) continue;
                if (c.GetComponentInParent<SpringDoubleDoor>() != null) continue;
                if (c.CompareTag("Player")) continue;
                if (c.transform.root.name == "BombDolly") continue;
                float hitY = hits[i].point.y - transform.position.y;
                if (hitY > 1.55f && hitY < closest)
                {
                    closest = hitY;
                }
            }

            return closest;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Klaxon.BombDolly
{
    /// <summary>
    /// Solo test helper that attaches 0–3 simulated teammate spring anchors to free dolly handles.
    /// Drives strong PD spring lead along the player's push intent and draws blocky amber EOD hands.
    /// </summary>
    public sealed class SimulatedHandAnchor : MonoBehaviour
    {
        private const ulong SimulatedIdBase = 9000;

        [SerializeField] private BombDollyController dolly;
        [SerializeField] private float springLeadDistanceM = 0.85f;

        private readonly List<int> _ownedHandles = new List<int>(3);
        private readonly Dictionary<int, GameObject> _dummyHandVisuals = new Dictionary<int, GameObject>(3);
        private Vector3 _sharedMoveIntent;
        private float _sharedLookYawDeg;
        private bool _sharedHandbrake;

        public int ActiveSimulatedCount => _ownedHandles.Count;

        private void Awake()
        {
            if (dolly == null)
            {
                dolly = GetComponent<BombDollyController>();
            }
        }

        public void SetDolly(BombDollyController targetDolly)
        {
            ReleaseAll();
            dolly = targetDolly;
        }

        public void SetSimulatedHandCount(int targetCount)
        {
            if (dolly == null)
            {
                return;
            }

            int clamped = Mathf.Clamp(targetCount, 0, 3);

            while (_ownedHandles.Count > clamped)
            {
                int lastIdx = _ownedHandles.Count - 1;
                int handleIdx = _ownedHandles[lastIdx];
                _ownedHandles.RemoveAt(lastIdx);
                RemoveDummyVisual(handleIdx);
                dolly.DetachHandle(handleIdx);
            }

            if (dolly.Handles == null)
            {
                return;
            }

            for (int i = 0; i < dolly.Handles.Length && _ownedHandles.Count < clamped; i++)
            {
                DollyHandleAnchor h = dolly.Handles[i];
                if (h == null || h.IsOccupied)
                {
                    continue;
                }

                ulong fakeId = SimulatedIdBase + (ulong)i;
                if (dolly.TryAttachHandle(i, fakeId, null, true))
                {
                    _ownedHandles.Add(i);
                    CreateDummyVisual(i, h);
                }
            }
        }

        public void CycleSimulatedHandCount()
        {
            int next = (_ownedHandles.Count + 1) % 4; // 0 -> 1 -> 2 -> 3 -> 0
            SetSimulatedHandCount(next);
        }

        public void ReleaseAll()
        {
            if (dolly != null)
            {
                for (int i = 0; i < _ownedHandles.Count; i++)
                {
                    int handleIdx = _ownedHandles[i];
                    RemoveDummyVisual(handleIdx);
                    dolly.DetachHandle(handleIdx);
                }
            }

            _ownedHandles.Clear();
            foreach (var kv in _dummyHandVisuals)
            {
                if (kv.Value != null)
                {
                    Destroy(kv.Value);
                }
            }

            _dummyHandVisuals.Clear();
        }

        public void SetSharedMoveIntent(Vector3 worldMoveDirection, float lookYawDeg = 0f, bool handbrakeHeld = false)
        {
            _sharedMoveIntent = worldMoveDirection.sqrMagnitude > 1f
                ? worldMoveDirection.normalized
                : worldMoveDirection;
            _sharedLookYawDeg = lookYawDeg;
            _sharedHandbrake = handbrakeHeld;
        }

        private void FixedUpdate()
        {
            if (dolly == null || _ownedHandles.Count == 0 || dolly.Handles == null)
            {
                return;
            }

            for (int i = _ownedHandles.Count - 1; i >= 0; i--)
            {
                int handleIdx = _ownedHandles[i];
                DollyHandleAnchor h = dolly.Handles[handleIdx];
                if (h == null || !h.IsOccupied || !h.IsSimulated)
                {
                    RemoveDummyVisual(handleIdx);
                    _ownedHandles.RemoveAt(i);
                    continue;
                }

                dolly.SetCrewDriveIntent(h.OccupantId, _sharedMoveIntent, _sharedLookYawDeg, false, _sharedHandbrake);
            }
        }

        private void CreateDummyVisual(int handleIdx, DollyHandleAnchor anchor)
        {
            if (anchor == null || dolly == null)
            {
                return;
            }

            RemoveDummyVisual(handleIdx);

            GameObject visual = new GameObject($"SimTeammateHand_{handleIdx}");
            visual.transform.SetParent(dolly.transform, false);
            Vector3 localPos = anchor.LocalGripOffset;
            float signZ = localPos.z >= 0f ? 1f : -1f;
            visual.transform.localPosition = new Vector3(localPos.x * 0.72f, localPos.y, localPos.z);

            GameObject glove = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glove.name = "Glove";
            Destroy(glove.GetComponent<Collider>());
            glove.transform.SetParent(visual.transform, false);
            glove.transform.localScale = new Vector3(0.14f, 0.13f, 0.16f);
            SetCubeColor(glove, new Color(0.86f, 0.58f, 0.16f, 1f));

            GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arm.name = "Sleeve";
            Destroy(arm.GetComponent<Collider>());
            arm.transform.SetParent(visual.transform, false);
            arm.transform.localPosition = new Vector3(0f, -0.04f, signZ * 0.24f);
            arm.transform.localRotation = Quaternion.Euler(signZ * -12f, 0f, 0f);
            arm.transform.localScale = new Vector3(0.12f, 0.12f, 0.36f);
            SetCubeColor(arm, new Color(0.30f, 0.34f, 0.26f, 1f));

            _dummyHandVisuals[handleIdx] = visual;
        }

        private void RemoveDummyVisual(int handleIdx)
        {
            if (_dummyHandVisuals.TryGetValue(handleIdx, out GameObject go))
            {
                if (go != null)
                {
                    Destroy(go);
                }

                _dummyHandVisuals.Remove(handleIdx);
            }
        }

        private static void SetCubeColor(GameObject obj, Color color)
        {
            Renderer rend = obj.GetComponent<Renderer>();
            if (rend == null)
            {
                return;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.2f);
            rend.material = mat;
        }
    }
}

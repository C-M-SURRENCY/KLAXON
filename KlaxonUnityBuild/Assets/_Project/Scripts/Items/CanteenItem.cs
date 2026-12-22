using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Cooling Canteen implementing Section 4.3 FSM: Full -> Dispensing -> Empty -> (Pipe Refill 3s) -> Full.
    /// Applies -25% heat, spawns greybox SteamCloud (6.0s) and WaterPuddle (0.55x lateral friction),
    /// and emits ACT_CANTEEN_STEAM (18m, decoyPriority 1).
    /// </summary>
    public sealed class CanteenItem : MonoBehaviour
    {
        [SerializeField] private CanteenState initialState = CanteenState.Full;
        [SerializeField] private GameObject steamCloudPrefab;
        [SerializeField] private GameObject puddlePrefab;
        [SerializeField] private Material greyboxSteamMaterial;
        [SerializeField] private Material greyboxPuddleMaterial;

        private CanteenState _state;
        private float _refillProgressSec;
        private SteamCloud _lastSteamCloud;
        private WaterPuddle _lastPuddle;

        public event Action<CanteenState> OnStateChanged;
        public event Action<SteamCloud> OnSteamCloudSpawned;

        public CanteenState State => _state;
        public int Charges => _state == CanteenState.Full ? 1 : 0;
        public float RefillProgressNormalized => Mathf.Clamp01(_refillProgressSec / GameConstants.PIPE_REFILL_HOLD_SEC);
        public float RefillProgressSec => _refillProgressSec;
        public SteamCloud LastSteamCloud => _lastSteamCloud;
        public WaterPuddle LastPuddle => _lastPuddle;

        private void Awake()
        {
            _state = initialState;
        }

        public bool UseOnBomb(BombDollyController dolly)
        {
            if (dolly == null || _state != CanteenState.Full)
            {
                return false;
            }

            if (dolly.State == DollyState.Runaway ||
                dolly.State == DollyState.Detonated ||
                dolly.State == DollyState.Disarmed)
            {
                return false;
            }

            SetState(CanteenState.Dispensing);

            dolly.ApplyHeatDelta(GameConstants.CANTEEN_STEAM_HEAT_DELTA);
            SpawnSteamCloud(dolly.transform.position + Vector3.up * 0.9f);
            SpawnWaterPuddle(new Vector3(dolly.transform.position.x, 0.015f, dolly.transform.position.z));
            AcousticBus.Emit(
                AcousticEventId.ACT_CANTEEN_STEAM,
                dolly.transform.position,
                GameConstants.CANTEEN_STEAM_ALERT_RADIUS_M,
                1,
                0);

            SetState(CanteenState.Empty);
            return true;
        }

        public bool CanRefill()
        {
            return _state == CanteenState.Empty;
        }

        public void BeginRefill()
        {
            if (_state != CanteenState.Empty)
            {
                return;
            }

            _refillProgressSec = 0f;
        }

        public bool TickRefill(float dt)
        {
            if (_state != CanteenState.Empty)
            {
                return false;
            }

            _refillProgressSec += dt;
            if (_refillProgressSec >= GameConstants.PIPE_REFILL_HOLD_SEC)
            {
                CompleteRefill();
                return true;
            }

            return false;
        }

        public void CancelRefill()
        {
            _refillProgressSec = 0f;
        }

        public void CompleteRefill()
        {
            _refillProgressSec = 0f;
            SetState(CanteenState.Full);
        }

        public void SetGreyboxMaterials(Material steamMat, Material puddleMat)
        {
            greyboxSteamMaterial = steamMat;
            greyboxPuddleMaterial = puddleMat;
        }

        private void SpawnSteamCloud(Vector3 worldPos)
        {
            GameObject cloudObj;
            if (steamCloudPrefab != null)
            {
                cloudObj = Instantiate(steamCloudPrefab, worldPos, Quaternion.identity);
            }
            else
            {
                cloudObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cloudObj.name = "Greybox_SteamCloud";
                cloudObj.transform.position = worldPos;
                Collider col = cloudObj.GetComponent<Collider>();
                if (col != null)
                {
                    Destroy(col);
                }

                Renderer rend = cloudObj.GetComponent<Renderer>();
                if (rend != null)
                {
                    if (greyboxSteamMaterial != null)
                    {
                        rend.sharedMaterial = greyboxSteamMaterial;
                    }
                    else
                    {
                        rend.material.color = new Color(0.85f, 0.90f, 0.92f, 0.45f);
                    }
                }
            }

            SteamCloud cloud = cloudObj.GetComponent<SteamCloud>();
            if (cloud == null)
            {
                cloud = cloudObj.AddComponent<SteamCloud>();
            }

            cloud.Initialize(GameConstants.CANTEEN_STEAM_DURATION_SEC, GameConstants.CANTEEN_STEAM_BLIND_RADIUS_M);
            _lastSteamCloud = cloud;
            OnSteamCloudSpawned?.Invoke(cloud);
        }

        private void SpawnWaterPuddle(Vector3 worldPos)
        {
            GameObject puddleObj;
            if (puddlePrefab != null)
            {
                puddleObj = Instantiate(puddlePrefab, worldPos, Quaternion.identity);
            }
            else
            {
                puddleObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                puddleObj.name = "Greybox_WaterPuddle";
                puddleObj.transform.position = worldPos;
                Collider col = puddleObj.GetComponent<Collider>();
                if (col != null)
                {
                    col.isTrigger = true;
                }

                Renderer rend = puddleObj.GetComponent<Renderer>();
                if (rend != null)
                {
                    if (greyboxPuddleMaterial != null)
                    {
                        rend.sharedMaterial = greyboxPuddleMaterial;
                    }
                    else
                    {
                        rend.material.color = new Color(0.18f, 0.36f, 0.48f, 0.72f);
                    }
                }
            }

            WaterPuddle puddle = puddleObj.GetComponent<WaterPuddle>();
            if (puddle == null)
            {
                puddle = puddleObj.AddComponent<WaterPuddle>();
            }

            puddle.Initialize(GameConstants.PUDDLE_RADIUS_M, GameConstants.PUDDLE_LATERAL_FRICTION_MULT);
            _lastPuddle = puddle;
        }

        private void SetState(CanteenState next)
        {
            if (_state == next)
            {
                return;
            }

            _state = next;
            OnStateChanged?.Invoke(_state);
        }
    }
}

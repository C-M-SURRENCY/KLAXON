using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Lethal Company-style 4-slot hand inventory. Starts COMPLETELY EMPTY (zero starting canteen).
    /// Supports 1–4 slot selection + scroll wheel, physical first-person holding, two-hand dolly lock
    /// (TelemetryCore / Co2Extinguisher), dropping (G), and LMB usage for every item in the catalog.
    /// </summary>
    public sealed class PlayerInventory : MonoBehaviour
    {
        public const int SlotCount = 4;

        [SerializeField] private Material steamMat;
        [SerializeField] private Material puddleMat;

        private readonly WorldItemPickup[] _slots = new WorldItemPickup[SlotCount];
        private int _activeSlot;
        private float _refillProgressSec;
        private float _lastActivityTime = -10f;

        public event Action OnInventoryChanged;
        public event Action<int, WorldItemPickup> OnActiveItemChanged;

        public int ActiveSlot => _activeSlot;
        public WorldItemPickup ActiveItem => _slots[_activeSlot];
        public WorldItemKind ActiveKind => ActiveItem != null ? ActiveItem.Kind : WorldItemKind.None;
        public bool HasTwoHandEquipped => ActiveItem != null && ActiveItem.LocksDollyHandles;
        public float LastActivityTime => _lastActivityTime;
        public float RefillProgressNormalized => Mathf.Clamp01(_refillProgressSec / GameConstants.PIPE_REFILL_HOLD_SEC);

        public SovietFlashlightItem FindOwnedFlashlight()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null && _slots[i].Kind == WorldItemKind.SovietFlashlight)
                {
                    return _slots[i].GetComponent<SovietFlashlightItem>() ?? _slots[i].gameObject.AddComponent<SovietFlashlightItem>();
                }
            }

            return null;
        }

        public WorldItemPickup GetSlot(int index)
        {
            if (index < 0 || index >= SlotCount) return null;
            return _slots[index];
        }

        public System.Collections.Generic.List<WorldItemKind> GetHeldItemKinds()
        {
            var list = new System.Collections.Generic.List<WorldItemKind>(SlotCount);
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null && !_slots[i].IsShattered)
                {
                    list.Add(_slots[i].Kind);
                }
            }

            return list;
        }

        public bool TryInsertCarried(WorldItemPickup pickup)
        {
            if (pickup == null) return false;
            int idx = FindFirstEmptySlot();
            if (idx < 0) return false;
            _slots[idx] = pickup;
            pickup.SetHeldInInventory(true);
            _lastActivityTime = Time.time;
            if (idx == _activeSlot || ActiveItem == null)
            {
                _activeSlot = idx;
                OnActiveItemChanged?.Invoke(_activeSlot, ActiveItem);
            }

            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool IsEmpty
        {
            get
            {
                for (int i = 0; i < SlotCount; i++)
                {
                    if (_slots[i] != null) return false;
                }

                return true;
            }
        }

        public void SetGreyboxMaterials(Material steam, Material puddle)
        {
            steamMat = steam;
            puddleMat = puddle;
        }

        public bool TrySelectSlot(int index)
        {
            if (index < 0 || index >= SlotCount || index == _activeSlot)
            {
                return false;
            }

            // Lock switching away while hauling a two-handed heavy item until dropped with G.
            if (HasTwoHandEquipped)
            {
                return false;
            }

            _activeSlot = index;
            _refillProgressSec = 0f;
            _lastActivityTime = Time.time;
            OnActiveItemChanged?.Invoke(_activeSlot, ActiveItem);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public void CycleSlot(int delta)
        {
            if (delta == 0 || HasTwoHandEquipped) return;
            int next = (_activeSlot + (delta > 0 ? -1 : 1) + SlotCount) % SlotCount;
            TrySelectSlot(next);
        }

        public bool TryPickup(WorldItemPickup pickup)
        {
            if (pickup == null || !pickup.CanInteract(null))
            {
                return false;
            }

            if (HasTwoHandEquipped)
            {
                return false;
            }

            int targetIdx = _slots[_activeSlot] == null ? _activeSlot : FindFirstEmptySlot();
            if (targetIdx < 0)
            {
                return false;
            }

            _slots[targetIdx] = pickup;
            pickup.SetHeldInInventory(true);
            _activeSlot = targetIdx;
            _refillProgressSec = 0f;
            _lastActivityTime = Time.time;

            AcousticBus.Emit(AcousticEventId.ACT_FOOTSTEP_WALK, transform.position, 3.0f, 0, 1);
            OnActiveItemChanged?.Invoke(_activeSlot, ActiveItem);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public WorldItemPickup DropActiveItem(Vector3 worldPos, Vector3 impulse)
        {
            WorldItemPickup item = _slots[_activeSlot];
            if (item == null) return null;

            _slots[_activeSlot] = null;
            item.DropAtWorld(worldPos, impulse);
            _refillProgressSec = 0f;
            _lastActivityTime = Time.time;
            OnActiveItemChanged?.Invoke(_activeSlot, null);
            OnInventoryChanged?.Invoke();
            return item;
        }

        public bool TryUseActiveItem(BombDollyController dolly, Vector3 origin, Vector3 forward, out bool triggeredPourAnim)
        {
            triggeredPourAnim = false;
            WorldItemPickup item = ActiveItem;
            if (item == null) return false;

            _lastActivityTime = Time.time;
            switch (item.Kind)
            {
                case WorldItemKind.Canteen:
                    if (item.Charges <= 0 || dolly == null) return false;
                    if (Vector3.Distance(origin, dolly.transform.position) > 4.6f) return false;
                    if (dolly.State == DollyState.Runaway || dolly.State == DollyState.Detonated || dolly.State == DollyState.Disarmed) return false;

                    item.ConsumeCharge();
                    dolly.ApplyHeatDelta(GameConstants.CANTEEN_STEAM_HEAT_DELTA);
                    dolly.NotifyCoolantPulse(1.0f);
                    SpawnGreyboxSteam(dolly.transform.position + Vector3.up * 0.9f);
                    SpawnGreyboxPuddle(new Vector3(dolly.transform.position.x, 0.015f, dolly.transform.position.z));
                    AcousticBus.Emit(AcousticEventId.ACT_CANTEEN_STEAM, dolly.transform.position, GameConstants.CANTEEN_STEAM_ALERT_RADIUS_M, 1, 0);
                    triggeredPourAnim = true;
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.WheelGrease:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f) return false;
                    item.ConsumeCharge();
                    dolly.ApplyNoiseModifier(GameConstants.GREASE_NOISE_MULT, GameConstants.GREASE_DURATION_SEC);
                    dolly.RegisterPuddleEnter(GameConstants.GREASE_LATERAL_FRICTION_MULT);
                    AcousticBus.Emit(AcousticEventId.ACT_GREASE_APPLY, dolly.transform.position, 6.0f, 0, 0);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.CoolantPatch:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f) return false;
                    item.ConsumeCharge();
                    dolly.ApplyHeatRateModifier(GameConstants.COOLANT_PATCH_HEAT_RATE_MULT, GameConstants.COOLANT_PATCH_DURATION_SEC);
                    dolly.NotifyCoolantPulse(0.75f);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.Co2Extinguisher:
                    if (item.Charges <= 0) return false;
                    item.ConsumeCharge();
                    if (dolly != null && Vector3.Distance(origin, dolly.transform.position) <= 5.5f)
                    {
                        dolly.ApplyHeatDelta(GameConstants.CO2_HEAT_DELTA);
                        dolly.NotifyCoolantPulse(1.0f);
                    }

                    SteamCloud[] clouds = FindObjectsByType<SteamCloud>();
                    for (int i = 0; i < clouds.Length; i++)
                    {
                        if (clouds[i] != null && Vector3.Distance(origin, clouds[i].transform.position) <= 8f)
                        {
                            Destroy(clouds[i].gameObject);
                        }
                    }

                    AcousticBus.Emit(AcousticEventId.ACT_CO2_BLAST, origin, 20f, 1, 0);
                    SendMessage("ApplyCo2VisorFog", 1.5f, SendMessageOptions.DontRequireReceiver);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.SignalFlare:
                    _slots[_activeSlot] = null;
                    item.ArmAsThrownFlare(origin + forward * 0.65f, forward * 7.2f + Vector3.up * 2.0f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.WindUpTimer:
                    _slots[_activeSlot] = null;
                    item.ArmAsThrownTimer(origin + forward * 0.65f, forward * 6.5f + Vector3.up * 2.2f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.ThermiteFlare:
                    _slots[_activeSlot] = null;
                    item.ArmAsThrownThermite(origin + forward * 0.65f, forward * 7.0f + Vector3.up * 2.1f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.GramophoneRadio:
                    _slots[_activeSlot] = null;
                    item.ArmAsGramophoneRadio(origin + forward * 0.65f, forward * 5.2f + Vector3.up * 1.4f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.DuctTape:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f) return false;
                    item.ConsumeCharge();
                    dolly.ApplyIntegrityRepair(15f);
                    AcousticBus.Emit(AcousticEventId.ACT_GREASE_APPLY, dolly.transform.position, 6.5f, 0, 0);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.VodkaFlask:
                    if (item.Charges <= 0) return false;
                    item.ConsumeCharge();
                    SendMessage("ApplyVodkaMoraleBuff", 15.0f, SendMessageOptions.DontRequireReceiver);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.CartBell:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f) return false;
                    item.ConsumeCharge();
                    dolly.InstallCartBell();
                    AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, dolly.transform.position, 14.0f, 1, 0);
                    ConsumeAndClearActiveSlot();
                    return true;

                default:
                    return false;
            }
        }

        public bool TickCanteenRefill(float dt)
        {
            WorldItemPickup item = ActiveItem;
            if (item == null || item.Kind != WorldItemKind.Canteen || item.Charges > 0)
            {
                _refillProgressSec = 0f;
                return false;
            }

            _refillProgressSec += dt;
            if (_refillProgressSec >= GameConstants.PIPE_REFILL_HOLD_SEC)
            {
                _refillProgressSec = 0f;
                item.RefillFull();
                _lastActivityTime = Time.time;
                OnInventoryChanged?.Invoke();
                return true;
            }

            return false;
        }

        public void CancelRefill() => _refillProgressSec = 0f;

        public void ClearAllAndResetWorldItems()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] != null)
                {
                    _slots[i].ResetToInitial();
                    _slots[i] = null;
                }
            }

            _activeSlot = 0;
            _refillProgressSec = 0f;
            OnActiveItemChanged?.Invoke(_activeSlot, null);
            OnInventoryChanged?.Invoke();
        }

        private void ConsumeAndClearActiveSlot()
        {
            WorldItemPickup item = _slots[_activeSlot];
            if (item != null)
            {
                item.gameObject.SetActive(false);
                _slots[_activeSlot] = null;
            }

            OnActiveItemChanged?.Invoke(_activeSlot, null);
            OnInventoryChanged?.Invoke();
        }

        private int FindFirstEmptySlot()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] == null) return i;
            }

            return -1;
        }

        private void SpawnGreyboxSteam(Vector3 worldPos)
        {
            GameObject cloudObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cloudObj.name = "Greybox_SteamCloud";
            cloudObj.transform.position = worldPos;
            Collider col = cloudObj.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = cloudObj.GetComponent<Renderer>();
            if (r != null)
            {
                if (steamMat != null) r.sharedMaterial = steamMat;
                else r.material.color = new Color(0.85f, 0.90f, 0.92f, 0.45f);
            }

            cloudObj.AddComponent<SteamCloud>().Initialize(GameConstants.CANTEEN_STEAM_DURATION_SEC, GameConstants.CANTEEN_STEAM_BLIND_RADIUS_M);
        }

        private void SpawnGreyboxPuddle(Vector3 worldPos)
        {
            GameObject puddleObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            puddleObj.name = "Greybox_WaterPuddle";
            puddleObj.transform.position = worldPos;
            Collider col = puddleObj.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            Renderer r = puddleObj.GetComponent<Renderer>();
            if (r != null)
            {
                if (puddleMat != null) r.sharedMaterial = puddleMat;
                else r.material.color = new Color(0.18f, 0.36f, 0.48f, 0.72f);
            }

            puddleObj.AddComponent<WaterPuddle>().Initialize(GameConstants.PUDDLE_RADIUS_M, GameConstants.PUDDLE_LATERAL_FRICTION_MULT);
        }
    }
}

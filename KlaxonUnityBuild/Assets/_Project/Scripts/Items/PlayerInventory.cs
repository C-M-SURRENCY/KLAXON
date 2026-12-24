using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Lethal Company-style 4-slot hand inventory. Starts COMPLETELY EMPTY (zero starting canteen).
    /// Supports 1-4 slot selection + scroll wheel, physical first-person holding, two-hand dolly lock
    /// (TelemetryCore / Co2Extinguisher), dropping (G), LMB usage for every item in the catalog,
    /// and 100% KlaxonMixer.mixer-routed SFX/UI audio feedback for pickup, drop, swap, use, and empty-click.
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

        private AudioSource _sfxSource;
        private AudioSource _uiSource;
        private AudioClip _pickupClip;
        private AudioClip _dropClip;
        private AudioClip _slotTickClip;
        private AudioClip _emptyClickClip;
        private AudioClip _steamBlastClip;
        private AudioClip _toolApplyClip;
        private AudioClip _bellDingClip;
        private AudioClip _glugClip;

        public event Action OnInventoryChanged;
        public event Action<int, WorldItemPickup> OnActiveItemChanged;

        public int ActiveSlot => _activeSlot;
        public WorldItemPickup ActiveItem => _slots[_activeSlot];
        public WorldItemKind ActiveKind => ActiveItem != null ? ActiveItem.Kind : WorldItemKind.None;
        public bool HasTwoHandEquipped => ActiveItem != null && ActiveItem.LocksDollyHandles;
        public float LastActivityTime => _lastActivityTime;
        public float RefillProgressNormalized => Mathf.Clamp01(_refillProgressSec / GameConstants.PIPE_REFILL_HOLD_SEC);

        private void Awake()
        {
            EnsureInventoryAudio();
        }

        private void OnDestroy()
        {
            if (_pickupClip != null) Destroy(_pickupClip);
            if (_dropClip != null) Destroy(_dropClip);
            if (_slotTickClip != null) Destroy(_slotTickClip);
            if (_emptyClickClip != null) Destroy(_emptyClickClip);
            if (_steamBlastClip != null) Destroy(_steamBlastClip);
            if (_toolApplyClip != null) Destroy(_toolApplyClip);
            if (_bellDingClip != null) Destroy(_bellDingClip);
            if (_glugClip != null) Destroy(_glugClip);
        }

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

        public bool IsFull => FindFirstEmptySlot() < 0;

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

            if (HasTwoHandEquipped)
            {
                PlaySfx(_emptyClickClip, 0.45f, 0.85f);
                return false;
            }

            _activeSlot = index;
            _refillProgressSec = 0f;
            _lastActivityTime = Time.time;
            PlayUi(_slotTickClip, 0.35f, 0.96f + index * 0.04f);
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

        public bool TryPickup(WorldItemPickup pickup, Vector3? swapDropPos = null, Vector3? swapDropVel = null)
        {
            if (pickup == null || !pickup.CanInteract(null))
            {
                return false;
            }

            if (HasTwoHandEquipped)
            {
                PlaySfx(_emptyClickClip, 0.50f, 0.84f);
                return false;
            }

            int targetIdx = _slots[_activeSlot] == null ? _activeSlot : FindFirstEmptySlot();
            if (targetIdx < 0)
            {
                targetIdx = _activeSlot;
                WorldItemPickup oldItem = _slots[targetIdx];
                if (oldItem != null)
                {
                    Vector3 dropAt = swapDropPos ?? (pickup.transform.position + Vector3.up * 0.12f);
                    Vector3 dropVel = swapDropVel ?? Vector3.up * 0.6f;
                    _slots[targetIdx] = null;
                    oldItem.DropAtWorld(dropAt, dropVel);
                }
            }

            _slots[targetIdx] = pickup;
            pickup.SetHeldInInventory(true);
            _activeSlot = targetIdx;
            _refillProgressSec = 0f;
            _lastActivityTime = Time.time;

            PlaySfx(_pickupClip, 0.65f, UnityEngine.Random.Range(0.94f, 1.08f));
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
            PlaySfx(_dropClip, 0.60f, UnityEngine.Random.Range(0.90f, 1.06f));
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
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.6f
                        || dolly.State == DollyState.Runaway || dolly.State == DollyState.Detonated || dolly.State == DollyState.Disarmed)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.88f);
                        return false;
                    }

                    item.ConsumeCharge();
                    dolly.ApplyHeatDelta(GameConstants.CANTEEN_STEAM_HEAT_DELTA);
                    dolly.NotifyCoolantPulse(1.0f);
                    SpawnGreyboxSteam(dolly.transform.position + Vector3.up * 0.9f);
                    SpawnGreyboxPuddle(new Vector3(dolly.transform.position.x, 0.015f, dolly.transform.position.z));
                    PlaySfx(_steamBlastClip, 0.82f, 0.96f);
                    AcousticBus.Emit(AcousticEventId.ACT_CANTEEN_STEAM, dolly.transform.position, GameConstants.CANTEEN_STEAM_ALERT_RADIUS_M, 1, 0);
                    triggeredPourAnim = true;
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.WheelGrease:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.90f);
                        return false;
                    }
                    item.ConsumeCharge();
                    dolly.ApplyNoiseModifier(GameConstants.GREASE_NOISE_MULT, GameConstants.GREASE_DURATION_SEC);
                    dolly.RegisterPuddleEnter(GameConstants.GREASE_LATERAL_FRICTION_MULT);
                    PlaySfx(_toolApplyClip, 0.72f, 0.86f);
                    AcousticBus.Emit(AcousticEventId.ACT_GREASE_APPLY, dolly.transform.position, 6.0f, 0, 0);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.CoolantPatch:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.92f);
                        return false;
                    }
                    item.ConsumeCharge();
                    dolly.ApplyHeatRateModifier(GameConstants.COOLANT_PATCH_HEAT_RATE_MULT, GameConstants.COOLANT_PATCH_DURATION_SEC);
                    dolly.NotifyCoolantPulse(0.75f);
                    PlaySfx(_toolApplyClip, 0.75f, 1.15f);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.Co2Extinguisher:
                    if (item.Charges <= 0)
                    {
                        PlaySfx(_emptyClickClip, 0.62f, 0.82f);
                        return false;
                    }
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

                    PlaySfx(_steamBlastClip, 0.95f, 1.24f);
                    AcousticBus.Emit(AcousticEventId.ACT_CO2_BLAST, origin, 20f, 1, 0);
                    SendMessage("ApplyCo2VisorFog", 1.5f, SendMessageOptions.DontRequireReceiver);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.SignalFlare:
                    _slots[_activeSlot] = null;
                    PlaySfx(_dropClip, 0.68f, 1.16f);
                    item.ArmAsThrownFlare(origin + forward * 0.65f, forward * 7.2f + Vector3.up * 2.0f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.WindUpTimer:
                    _slots[_activeSlot] = null;
                    PlaySfx(_dropClip, 0.64f, 1.08f);
                    item.ArmAsThrownTimer(origin + forward * 0.65f, forward * 6.5f + Vector3.up * 2.2f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.ThermiteFlare:
                    _slots[_activeSlot] = null;
                    PlaySfx(_dropClip, 0.72f, 1.22f);
                    item.ArmAsThrownThermite(origin + forward * 0.65f, forward * 7.0f + Vector3.up * 2.1f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.GramophoneRadio:
                    _slots[_activeSlot] = null;
                    PlaySfx(_dropClip, 0.62f, 0.88f);
                    item.ArmAsGramophoneRadio(origin + forward * 0.65f, forward * 5.2f + Vector3.up * 1.4f);
                    OnActiveItemChanged?.Invoke(_activeSlot, null);
                    OnInventoryChanged?.Invoke();
                    return true;

                case WorldItemKind.DuctTape:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.90f);
                        return false;
                    }
                    item.ConsumeCharge();
                    dolly.ApplyIntegrityRepair(15f);
                    PlaySfx(_toolApplyClip, 0.78f, 1.04f);
                    AcousticBus.Emit(AcousticEventId.ACT_GREASE_APPLY, dolly.transform.position, 6.5f, 0, 0);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.VodkaFlask:
                    if (item.Charges <= 0)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.94f);
                        return false;
                    }
                    item.ConsumeCharge();
                    PlaySfx(_glugClip, 0.78f, 1.0f);
                    SendMessage("ApplyVodkaMoraleBuff", 15.0f, SendMessageOptions.DontRequireReceiver);
                    ConsumeAndClearActiveSlot();
                    return true;

                case WorldItemKind.CartBell:
                    if (item.Charges <= 0 || dolly == null || Vector3.Distance(origin, dolly.transform.position) > 4.4f)
                    {
                        PlaySfx(_emptyClickClip, 0.55f, 0.92f);
                        return false;
                    }
                    item.ConsumeCharge();
                    dolly.InstallCartBell();
                    PlaySfx(_bellDingClip, 0.88f, 1.0f);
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
                PlaySfx(_glugClip, 0.65f, 1.18f);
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
                item.NotifyConsumed();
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
                else if (KlaxonVfxMaterials.SteamPuff != null) r.sharedMaterial = KlaxonVfxMaterials.SteamPuff;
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

        private void PlaySfx(AudioClip clip, float vol, float pitch)
        {
            if (_sfxSource == null || clip == null) return;
            _sfxSource.pitch = pitch;
            _sfxSource.PlayOneShot(clip, vol);
        }

        private void PlayUi(AudioClip clip, float vol, float pitch)
        {
            if (_uiSource == null || clip == null) return;
            _uiSource.pitch = pitch;
            _uiSource.PlayOneShot(clip, vol);
        }

        private void EnsureInventoryAudio()
        {
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
                _sfxSource.spatialBlend = 0f;
                KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);
            }

            if (_uiSource == null)
            {
                _uiSource = gameObject.AddComponent<AudioSource>();
                _uiSource.playOnAwake = false;
                _uiSource.spatialBlend = 0f;
                KlaxonAudioGroups.Route(_uiSource, KlaxonAudioChannel.UI);
            }

            const int sr = 22050;
            var rng = new System.Random(6104);

            // Crisp metallic/canvas pickup grab
            _pickupClip = MakeClip("Inv_Pickup", (int)(sr * 0.11f), sr, (t, _) =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                return Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 420f) * 0.45f + n * 0.35f) * Mathf.Exp(-t * 36f), -1f, 1f);
            });

            // Weighted drop/throw whoosh
            _dropClip = MakeClip("Inv_Drop", (int)(sr * 0.14f), sr, (t, _) =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.14f) * Mathf.PI);
                return Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 190f) * 0.30f + n * 0.32f) * env, -1f, 1f);
            });

            // Soft UI slot tick
            _slotTickClip = MakeClip("Inv_SlotTick", (int)(sr * 0.045f), sr, (t, _) =>
                Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 1380f) * Mathf.Exp(-t * 110f) * 0.55f, -1f, 1f));

            // Dry hollow empty click
            _emptyClickClip = MakeClip("Inv_EmptyClick", (int)(sr * 0.065f), sr, (t, _) =>
                Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 1760f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 920f) * 0.30f) * Mathf.Exp(-t * 130f), -1f, 1f));

            // Steam / CO2 cold hiss blast
            float lp = 0f;
            _steamBlastClip = MakeClip("Inv_SteamBlast", (int)(sr * 0.42f), sr, (t, _) =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.25f);
                return Mathf.Clamp((n - lp) * Mathf.Exp(-t * 4.8f) * 0.92f, -1f, 1f);
            });

            // Tape rip / grease / patch seal
            _toolApplyClip = MakeClip("Inv_ToolApply", (int)(sr * 0.26f), sr, (t, _) =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float rip = Mathf.Sin(t * Mathf.PI * 2f * 580f) * 0.22f + n * 0.48f;
                return Mathf.Clamp(rip * Mathf.Exp(-t * 9.5f), -1f, 1f);
            });

            // Crisp brass Cart Bell DING!
            _bellDingClip = MakeClip("Inv_CartBell", (int)(sr * 0.55f), sr, (t, _) =>
                Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 1560f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 3120f) * 0.30f) * Mathf.Exp(-t * 6.5f), -1f, 1f));

            // Vodka / water glug
            _glugClip = MakeClip("Inv_Glug", (int)(sr * 0.28f), sr, (t, _) =>
            {
                float f = 240f + Mathf.Sin(t * Mathf.PI * 2f * 11f) * 140f;
                return Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * f) * Mathf.Exp(-t * 6.2f) * 0.62f, -1f, 1f);
            });
        }

        private static AudioClip MakeClip(string name, int samples, int sr, Func<float, int, float> fn)
        {
            float[] buf = new float[samples];
            for (int i = 0; i < samples; i++) buf[i] = fn(i / (float)sr, i);
            AudioClip clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(buf, 0);
            return clip;
        }
    }
}

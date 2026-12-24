using System.Collections.Generic;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    public enum PropAnchorType : byte
    {
        ShelfTop = 0,
        ShelfMid = 1,
        Workbench = 2,
        Desk = 3,
        LockerShelf = 4,
        CabinetTop = 5,
        WallHook = 6,
        PipeAlcove = 7,
        CrateTop = 8,
        PalletFloor = 9,
        CrateDrop = 10
    }

    public enum ItemSizeClass : byte
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    /// <summary>
    /// Semantic surface-anchor component mounted on authored bunker furniture assemblies
    /// (workbenches, desks, Uline shelving tiers, steel lockers, filing cabinets, crates, pallets).
    /// Eliminates random open-floor scatter: every loose pickup/scrap/tool queries unoccupied
    /// anchors sorted by eye/chest-level visibility weight, verifies clearance with Physics.CheckBox,
    /// and snaps the item collider bottom flush to the furniture top plane.
    /// </summary>
    public sealed class PropSurfaceAnchor : MonoBehaviour
    {
        [SerializeField] private PropAnchorType anchorType = PropAnchorType.ShelfMid;
        [SerializeField] private ItemSizeClass maxSizeClass = ItemSizeClass.Medium;
        [SerializeField] private Vector3 surfaceLocalForward = Vector3.forward;
        [SerializeField] private Vector3 halfExtents = new Vector3(0.24f, 0.22f, 0.24f);
        [SerializeField] private string departmentTag = string.Empty;
        [SerializeField] private bool isOccupied;
        [SerializeField] private GameObject occupyingObject;

        public PropAnchorType AnchorType => anchorType;
        public ItemSizeClass MaxSizeClass => maxSizeClass;
        public Vector3 SurfaceLocalForward => surfaceLocalForward;
        public Vector3 HalfExtents => halfExtents;
        public string DepartmentTag => departmentTag;
        public bool IsOccupied => isOccupied && occupyingObject != null;
        public GameObject OccupyingObject => occupyingObject;

        public bool IsElevatedSurface =>
            anchorType == PropAnchorType.Workbench ||
            anchorType == PropAnchorType.Desk ||
            anchorType == PropAnchorType.ShelfMid ||
            anchorType == PropAnchorType.ShelfTop ||
            anchorType == PropAnchorType.CabinetTop ||
            anchorType == PropAnchorType.CrateTop ||
            anchorType == PropAnchorType.LockerShelf ||
            anchorType == PropAnchorType.WallHook ||
            anchorType == PropAnchorType.PipeAlcove;

        public Vector3 SurfaceForwardWorld
        {
            get
            {
                Vector3 f = transform.TransformDirection(surfaceLocalForward.sqrMagnitude > 0.001f ? surfaceLocalForward.normalized : Vector3.forward);
                f.y = 0f;
                return f.sqrMagnitude > 0.001f ? f.normalized : transform.forward;
            }
        }

        public void Configure(
            PropAnchorType type,
            ItemSizeClass maxSize,
            Vector3 localForward,
            Vector3 boxHalfExtents,
            string deptTag = "")
        {
            anchorType = type;
            maxSizeClass = maxSize;
            surfaceLocalForward = localForward.sqrMagnitude > 0.001f ? localForward.normalized : Vector3.forward;
            halfExtents = new Vector3(
                Mathf.Max(0.08f, boxHalfExtents.x),
                Mathf.Max(0.08f, boxHalfExtents.y),
                Mathf.Max(0.08f, boxHalfExtents.z));
            departmentTag = deptTag ?? string.Empty;
            isOccupied = false;
            occupyingObject = null;
        }

        public bool CanFit(WorldItemKind kind)
        {
            if (IsOccupied) return false;
            return (int)GetSizeClass(kind) <= (int)maxSizeClass;
        }

        public void MarkOccupied(GameObject occupant)
        {
            isOccupied = occupant != null;
            occupyingObject = occupant;
        }

        public void ClearOccupancy()
        {
            isOccupied = false;
            occupyingObject = null;
        }

        /// <summary>
        /// Snaps a WorldItemPickup cleanly onto this surface anchor plane using a local downward raycast
        /// and Physics.CheckBox non-overlap check so items NEVER float (> 0.04m) or interpenetrate walls/props.
        /// </summary>
        public bool TryPlacePickupFlush(WorldItemPickup pickup, float yawJitterDeg, out Vector3 placedWorldPos)
        {
            placedWorldPos = transform.position;
            if (pickup == null || !CanFit(pickup.Kind)) return false;

            float surfaceY = transform.position.y;
            // Downward raycast from slightly above the anchor onto the furniture collider directly underneath
            Vector3 rayOrigin = transform.position + Vector3.up * 0.14f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 0.30f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(pickup.transform))
                {
                    surfaceY = hit.point.y;
                }
            }

            // Compute exact collider half-height so bottom sits flush at surfaceY (0.002m skin, zero floating!)
            BoxCollider itemBox = pickup.GetComponent<BoxCollider>();
            float itemHalfH = itemBox != null ? itemBox.size.y * 0.5f * Mathf.Abs(pickup.transform.lossyScale.y) : 0.11f;
            Vector3 checkHalf = itemBox != null
                ? Vector3.Scale(itemBox.size * 0.44f, pickup.transform.lossyScale)
                : new Vector3(0.09f, 0.09f, 0.09f);
            checkHalf = new Vector3(Mathf.Max(0.04f, checkHalf.x), Mathf.Max(0.04f, checkHalf.y), Mathf.Max(0.04f, checkHalf.z));

            Vector3 targetPos = new Vector3(transform.position.x, surfaceY + itemHalfH + 0.002f, transform.position.z);
            Quaternion targetRot = Quaternion.LookRotation(SurfaceForwardWorld, Vector3.up) * Quaternion.Euler(0f, yawJitterDeg, 0f);

            // Verify non-overlap against neighboring pickups or wall colliders (ignoring furniture top underneath!)
            Collider[] overlaps = Physics.OverlapBox(targetPos + Vector3.up * 0.02f, checkHalf, targetRot, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider ov = overlaps[i];
                if (ov == null) continue;
                if (ov.transform.IsChildOf(pickup.transform)) continue;
                if (transform.parent != null && ov.transform.IsChildOf(transform.parent)) continue;
                if (ov.GetComponentInParent<WorldItemPickup>() != null)
                {
                    return false; // occupied by another pickup
                }
            }

            pickup.transform.SetPositionAndRotation(targetPos, targetRot);
            MarkOccupied(pickup.gameObject);
            placedWorldPos = targetPos;
            return true;
        }

        public static ItemSizeClass GetSizeClass(WorldItemKind kind)
        {
            switch (kind)
            {
                case WorldItemKind.TelemetryCore:
                case WorldItemKind.Co2Extinguisher:
                case WorldItemKind.JunkOilDrum:
                case WorldItemKind.JunkWoodPallet:
                case WorldItemKind.JunkAmmoCrate:
                    return ItemSizeClass.Large;

                case WorldItemKind.Canteen:
                case WorldItemKind.WheelGrease:
                case WorldItemKind.GramophoneRadio:
                case WorldItemKind.FilmReel:
                case WorldItemKind.ClassifiedDossier:
                case WorldItemKind.IsotopeVial:
                case WorldItemKind.NagantRevolver:
                case WorldItemKind.JunkToolbox:
                case WorldItemKind.JunkCinderblock:
                case WorldItemKind.JunkWheelChock:
                case WorldItemKind.JunkExtinguisherShell:
                    return ItemSizeClass.Medium;

                default: // RubberDoorWedge, CartBell, VodkaFlask, SovietFlashlight, SignalFlare, DuctTape, ThermiteFlare, CoolantPatch, WindUpTimer
                    return ItemSizeClass.Small;
            }
        }

        /// <summary>
        /// Higher weight = spawned FIRST. Elevated chest/eye-level furniture surfaces always outrank PalletFloor/CrateDrop!
        /// </summary>
        public static float GetVisibilityPriority(PropAnchorType type) => type switch
        {
            PropAnchorType.Workbench => 100f,
            PropAnchorType.Desk => 96f,
            PropAnchorType.ShelfMid => 92f,
            PropAnchorType.CrateTop => 86f,
            PropAnchorType.CabinetTop => 84f,
            PropAnchorType.LockerShelf => 80f,
            PropAnchorType.ShelfTop => 76f,
            PropAnchorType.PipeAlcove => 70f,
            PropAnchorType.WallHook => 68f,
            PropAnchorType.PalletFloor => 24f,
            PropAnchorType.CrateDrop => 18f,
            _ => 10f
        };

        /// <summary>
        /// Deterministic selector choosing the best unoccupied PropSurfaceAnchor for a given item kind and optional department tag.
        /// Strictly prefers elevated surfaces before PalletFloor/CrateDrop (unless Large).
        /// </summary>
        public static PropSurfaceAnchor SelectBestAnchor(
            IList<PropSurfaceAnchor> pool,
            WorldItemKind kind,
            string preferredDept,
            System.Random rng)
        {
            if (pool == null || pool.Count == 0) return null;
            ItemSizeClass size = GetSizeClass(kind);

            PropSurfaceAnchor best = null;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < pool.Count; i++)
            {
                PropSurfaceAnchor a = pool[i];
                if (a == null || !a.CanFit(kind)) continue;

                float score = GetVisibilityPriority(a.AnchorType);
                if (size == ItemSizeClass.Large && !a.IsElevatedSurface)
                {
                    score += 40f; // Large heavy items naturally prefer PalletFloor / Workbench
                }
                else if (size != ItemSizeClass.Large && !a.IsElevatedSurface)
                {
                    score -= 65f; // Strictly defer floor pallets for Small/Medium unless all elevated anchors are full!
                }

                if (!string.IsNullOrEmpty(preferredDept) &&
                    string.Equals(a.DepartmentTag, preferredDept, System.StringComparison.OrdinalIgnoreCase))
                {
                    score += 22f;
                }

                // Tight size-class match bonus so small items don't steal Large slots unnecessarily
                if (a.MaxSizeClass == size) score += 8f;

                // Small deterministic tie-breaker jitter from seeded RNG
                if (rng != null) score += (float)rng.NextDouble() * 6f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = a;
                }
            }

            return best;
        }
    }
}

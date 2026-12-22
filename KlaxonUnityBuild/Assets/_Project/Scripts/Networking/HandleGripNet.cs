using System;

namespace Klaxon.Networking
{
    /// <summary>
    /// Server-authoritative atomic 4-slot handle ownership table (FL=0, FR=1, RL=2, RR=3).
    /// Prevents two clients from ever owning the same handle slot and cleans up automatically
    /// on release, breakaway distance, or client disconnect (zero ghost hands).
    /// </summary>
    public sealed class HandleGripNet
    {
        public const int HandleCount = 4;
        public const int NoOwnerClientId = -1;

        private readonly int[] _owners = { NoOwnerClientId, NoOwnerClientId, NoOwnerClientId, NoOwnerClientId };

        public int ActiveBitmask
        {
            get
            {
                int mask = 0;
                for (int i = 0; i < HandleCount; i++)
                {
                    if (_owners[i] != NoOwnerClientId)
                    {
                        mask |= 1 << i;
                    }
                }

                return mask;
            }
        }

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < HandleCount; i++)
                {
                    if (_owners[i] != NoOwnerClientId)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public int GetOwnerClientId(int handleIdx)
        {
            return IsValidSlot(handleIdx) ? _owners[handleIdx] : NoOwnerClientId;
        }

        public int FindSlotHeldBy(int clientId)
        {
            if (clientId < 0)
            {
                return -1;
            }

            for (int i = 0; i < HandleCount; i++)
            {
                if (_owners[i] == clientId)
                {
                    return i;
                }
            }

            return -1;
        }

        public bool IsSlotOccupied(int handleIdx)
        {
            return IsValidSlot(handleIdx) && _owners[handleIdx] != NoOwnerClientId;
        }

        /// <summary>
        /// Atomic server claim: succeeds only if the requested slot is valid and unoccupied,
        /// and releases any prior slot held by the same client so one player never hogs two slots.
        /// </summary>
        public bool TryClaim(int handleIdx, int clientId)
        {
            if (!IsValidSlot(handleIdx) || clientId < 0)
            {
                return false;
            }

            if (_owners[handleIdx] == clientId)
            {
                return true;
            }

            if (_owners[handleIdx] != NoOwnerClientId)
            {
                return false;
            }

            ReleaseAllForClient(clientId);
            _owners[handleIdx] = clientId;
            return true;
        }

        public bool TryClaimNearestFree(int clientId, bool preferFrontBar, out int claimedIdx)
        {
            claimedIdx = -1;
            if (clientId < 0)
            {
                return false;
            }

            int[] order = preferFrontBar ? new[] { 0, 1, 2, 3 } : new[] { 2, 3, 0, 1 };
            for (int i = 0; i < order.Length; i++)
            {
                int slot = order[i];
                if (_owners[slot] == NoOwnerClientId)
                {
                    return TryClaim(slot, clientId) && AssignOut(slot, out claimedIdx);
                }
            }

            return false;
        }

        public bool Release(int handleIdx, int clientId)
        {
            if (!IsValidSlot(handleIdx))
            {
                return false;
            }

            if (_owners[handleIdx] != clientId)
            {
                return false;
            }

            _owners[handleIdx] = NoOwnerClientId;
            return true;
        }

        public int ReleaseAllForClient(int clientId)
        {
            int released = 0;
            for (int i = 0; i < HandleCount; i++)
            {
                if (_owners[i] == clientId)
                {
                    _owners[i] = NoOwnerClientId;
                    released++;
                }
            }

            return released;
        }

        public void ClearAll()
        {
            Array.Fill(_owners, NoOwnerClientId);
        }

        public static bool IsValidSlot(int handleIdx) => handleIdx >= 0 && handleIdx < HandleCount;

        private static bool AssignOut(int value, out int target)
        {
            target = value;
            return true;
        }
    }
}

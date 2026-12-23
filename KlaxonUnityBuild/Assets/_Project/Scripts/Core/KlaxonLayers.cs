using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Shared Unity layer constants &amp; lobby session flags for KLAXON.
    /// Layer 8 = Player (collider/self-shadow exclusion), Layer 9 = LocalPlayerBody (mirror-only),
    /// Layer 10 = PlayerFirstPersonArms (FPS-camera-only).
    /// </summary>
    public static class KlaxonLayers
    {
        public const int Default = 0;
        public const int Player = 8;
        public const int LocalPlayerBody = 9;
        public const int PlayerFirstPersonArms = 10;

        public const string PlayerName = "Player";
        public const string LocalPlayerBodyName = "LocalPlayerBody";
        public const string PlayerFirstPersonArmsName = "PlayerFirstPersonArms";

        public static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null || layer < 0) return;
            root.layer = layer;
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }
    }

    public enum LobbyLaunchMode
    {
        Solo,
        HostLocal,
        JoinLocal,
        HostSteam,
        JoinSteam
    }

    /// <summary>
    /// Lightweight cross-scene handoff flags between TitleScreen, StagingLobby, and Sector scenes.
    /// </summary>
    public static class LobbySessionState
    {
        public static LobbyLaunchMode ActiveMode = LobbyLaunchMode.Solo;
        public static int SelectedSeatIndex = 0; // 0: Left Rear, 1: Right Rear, 2: Left Front, 3: Right Front
        public static int ReadyPlayerCount = 1;
        public static int TotalConnectedPlayers = 1;
        public static int ActiveSeed = 0;
        public static string LastDirectIp = "127.0.0.1";
        public static ushort LastDirectPort = 7770;
        public static string PendingDisconnectReason = string.Empty;
    }
}

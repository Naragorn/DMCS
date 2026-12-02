namespace DMCS.Core
{
    /// <summary>
    /// The battle cry's clip (headset run 2026-12-01: 18 of 20 cries were played while their clip was still loading and
    /// were not heard). The player's attack shouts load when the meter fills; the cry takes the picked clip if it is
    /// loaded, else another loaded one, else waits for one to load.
    /// </summary>
    public static class BattleCryRule
    {
        /// <summary>A cry that waits longer than this is dropped: it would no longer belong to the hit.</summary>
        public const float MaxWait = 0.5f;

        /// <summary>Index of the clip to play: <paramref name="picked"/> if loaded, else the first loaded one; -1: none loaded.</summary>
        public static int Pick(bool[] loaded, int picked)
        {
            if (loaded == null || loaded.Length == 0)
            {
                return -1;
            }
            if (picked >= 0 && picked < loaded.Length && loaded[picked])
            {
                return picked;
            }
            for (var i = 0; i < loaded.Length; i++)
            {
                if (loaded[i])
                {
                    return i;
                }
            }
            return -1;
        }

        public static bool StillWaits(float since, float now) => now - since <= MaxWait;

        /// <summary>
        /// Since game 1.4.0 a voice's dialog holds no sounds until someone asks for them, and gives them back when its
        /// last user is done (VoiceData.Dialog.LazyLoadContainer, ReleaseAddressableAssets). The player never speaks its
        /// attack shout through the game, so DMCS asks for them itself, once per dialog, and holds them until it stops.
        /// </summary>
        public static bool AsksForShouts(bool hasDialog, bool held) => hasDialog && !held;
    }
}

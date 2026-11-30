namespace DMCS.Core
{
    /// <summary>
    /// Whether the game's current player body is still the player. Player.ReleaseCreature (the player died) clears
    /// Creature.isPlayer but leaves Player.currentCreature on the corpse until the next body is taken (ThunderRoad 1.3.2).
    /// Windows run 2026-11-28: for 8 s after the death, the corpse's hits fed the adrenaline meter and Charge Stagger.
    /// </summary>
    public static class PossessedBody
    {
        public static bool IsPlayer(bool exists, bool possessed) => exists && possessed;

        /// <summary>
        /// The player's body is gone (death) while the meter holds something or an execution window is open: the meter
        /// empties and the windows close, so the vignette and the heartbeat fade out instead of running on over the
        /// game's death screen for the rest of the window (state-change audit 2026-11-28, finding 7).
        /// </summary>
        public static bool AdrenalineEnds(bool hasBody, bool meterEmpty, bool executionWindow) =>
            !hasBody && (!meterEmpty || executionWindow);
    }
}

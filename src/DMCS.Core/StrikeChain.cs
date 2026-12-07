using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>
    /// One strike per enemy (Nadi 2026-12-07: "adrenalin einmal pro schlag ja"). The game raises a hit for every contact,
    /// and one swing touches an enemy several times: 1 to 40 ms apart in the headset log of 2026-12-07, where every contact
    /// gave meter points and a charge stagger knocked the same enemy down again on each one. A contact continues the
    /// strike when the enemy's last marked contact is less than <see cref="Gap"/> seconds old; every mark moves the chain
    /// on, so a blade that keeps grinding stays one strike. The caller passes real time (the player's pace): in
    /// Hyperfocus the player keeps full speed while game time runs at a tenth.
    /// </summary>
    public sealed class StrikeChain
    {
        /// <summary>Longer than one swing's contacts spread (about 0.1 s), shorter than any second swing.</summary>
        public const float Gap = 0.25f;

        /// <summary>Above this many enemies, marks older than the gap are dropped: they decide nothing any more.</summary>
        private const int PruneAbove = 32;

        private readonly Dictionary<int, float> _last = new Dictionary<int, float>();
        private readonly List<int> _stale = new List<int>();

        public int Count => _last.Count;

        /// <summary>A contact now continues a strike marked on this enemy (it does not mark).</summary>
        public bool Continues(int enemy, float now) =>
            _last.TryGetValue(enemy, out var last) && now >= last && now - last < Gap;

        /// <summary>Marks a contact of a strike that counts (its first one or a later one).</summary>
        public void Mark(int enemy, float now)
        {
            _last[enemy] = now;
            if (_last.Count > PruneAbove)
            {
                Prune(now);
            }
        }

        /// <summary>Marks the contact and says whether it starts a new strike.</summary>
        public bool Starts(int enemy, float now)
        {
            var continues = Continues(enemy, now);
            Mark(enemy, now);
            return !continues;
        }

        public void Forget(int enemy) => _last.Remove(enemy);

        public void Clear() => _last.Clear();

        private void Prune(float now)
        {
            _stale.Clear();
            foreach (var mark in _last)
            {
                if (now < mark.Value || now - mark.Value >= Gap)
                {
                    _stale.Add(mark.Key);
                }
            }
            foreach (var enemy in _stale)
            {
                _last.Remove(enemy);
            }
        }
    }
}

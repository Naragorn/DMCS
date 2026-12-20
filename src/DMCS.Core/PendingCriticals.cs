using System.Collections.Generic;

namespace DMCS.Core
{
    /// <summary>Creature.Damage ends a lethal hit with Kill.End instead of Hit.End.
    /// Both paths consume the same decision before any effect can cause a nested kill.</summary>
    public sealed class PendingCriticals<THit>
    {
        public readonly struct Decision
        {
            public readonly int Target;
            public readonly HitSource Source;
            public readonly MagicElement Element;
            public readonly bool Execution;

            public Decision(int target, HitSource source, MagicElement element, bool execution)
            {
                Target = target;
                Source = source;
                Element = element;
                Execution = execution;
            }
        }

        private readonly Dictionary<THit, Decision> _hits = new Dictionary<THit, Decision>();

        public void Begin(THit hit, int target, HitSource source, MagicElement element = MagicElement.None, bool execution = false)
            => _hits[hit] = new Decision(target, source, element, execution);

        public bool Take(THit hit, int target, out Decision decision) =>
            _hits.TryGetValue(hit, out decision) && decision.Target == target && _hits.Remove(hit);

        public void Cancel(THit hit) => _hits.Remove(hit);
        public void Clear() => _hits.Clear();
    }
}

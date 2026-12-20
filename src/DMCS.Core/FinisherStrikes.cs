namespace DMCS.Core
{
    /// <summary>A strike that started upright cannot finish its own knockdown.</summary>
    public sealed class FinisherStrikes
    {
        private readonly StrikeChain _upright = new StrikeChain();

        public void Begin(int enemy, float now, bool down)
        {
            if (!down || _upright.Continues(enemy, now))
            {
                _upright.Mark(enemy, now);
            }
        }

        public bool CanFinish(int enemy, float now, bool down) => down && !_upright.Continues(enemy, now);
        public void Forget(int enemy) => _upright.Forget(enemy);
        public void Clear() => _upright.Clear();
    }
}

namespace DMCS.Core
{
    /// <summary>Real seconds spent in a live lock. Discard gaps spanning pause or tracking resume.</summary>
    public sealed class ClashClock
    {
        private float _last;
        private bool _paused;

        public float Elapsed { get; private set; }

        public void Start(float now)
        {
            _last = now;
            Elapsed = 0f;
            _paused = false;
        }

        public bool Advance(float now, bool paused, out float dt)
        {
            dt = paused || _paused ? 0f : System.Math.Max(0f, now - _last);
            _last = now;
            _paused = paused;
            Elapsed += dt;
            return dt > 0f;
        }
    }
}

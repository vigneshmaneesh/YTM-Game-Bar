using System;

namespace YouTubeMusicGameBar
{
    // Pure state machine; timestamps come from a monotonic Stopwatch, not wall time.
    internal sealed class PlaybackActivityPolicy
    {
        internal static readonly TimeSpan IdleGrace = TimeSpan.FromSeconds(30);
        private bool _hasPlayback;
        internal TimeSpan? ReleaseAt { get; private set; }

        internal void ReportPlayback(bool active, TimeSpan now)
        {
            if (active)
            {
                _hasPlayback = true;
                ReleaseAt = null;
            }
            else if (_hasPlayback && !ReleaseAt.HasValue)
            {
                // Repeated inactive reports must not extend this grace forever.
                ReleaseAt = now + IdleGrace;
            }
        }

        internal bool ShouldKeepAlive(TimeSpan now)
        {
            return _hasPlayback && (!ReleaseAt.HasValue || now < ReleaseAt.Value);
        }

        internal void Reset()
        {
            _hasPlayback = false;
            ReleaseAt = null;
        }
    }
}

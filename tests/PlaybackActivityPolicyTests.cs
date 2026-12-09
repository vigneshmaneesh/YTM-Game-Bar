using System;

namespace YouTubeMusicGameBar
{
    public static class PlaybackActivityPolicyTests
    {
        public static int Run()
        {
            int checks = 0;
            var policy = new PlaybackActivityPolicy();
            Check(!policy.ShouldKeepAlive(TimeSpan.Zero), "An idle widget must not acquire an activity.", ref checks);
            policy.ReportPlayback(false, TimeSpan.Zero);
            Check(!policy.ReleaseAt.HasValue, "Initial inactivity needs no timer.", ref checks);

            policy.ReportPlayback(true, TimeSpan.Zero);
            Check(policy.ShouldKeepAlive(TimeSpan.Zero), "Play must acquire an activity immediately.", ref checks);
            Check(policy.ShouldKeepAlive(TimeSpan.FromHours(2)), "Uninterrupted two-hour playback must not time out.", ref checks);
            Check(policy.ShouldKeepAlive(TimeSpan.FromHours(48)), "Playback has no fixed session timeout.", ref checks);

            var end = TimeSpan.FromHours(2);
            policy.ReportPlayback(false, end);
            Check(policy.ShouldKeepAlive(end + TimeSpan.FromSeconds(29)), "A track gap must retain the activity.", ref checks);
            policy.ReportPlayback(false, end + TimeSpan.FromSeconds(20));
            Check(!policy.ShouldKeepAlive(end + TimeSpan.FromSeconds(30)), "Repeated paused reports must not postpone idle release.", ref checks);

            policy.ReportPlayback(true, end + TimeSpan.FromSeconds(35));
            Check(!policy.ReleaseAt.HasValue, "Resuming cancels the pending deadline.", ref checks);
            Check(policy.ShouldKeepAlive(end + TimeSpan.FromHours(2)), "Playback can restart after idle release.", ref checks);

            for (int track = 0; track < 100; track++)
            {
                var now = TimeSpan.FromSeconds(20000 + track * 180);
                policy.ReportPlayback(false, now);
                Check(policy.ShouldKeepAlive(now + TimeSpan.FromSeconds(2)), "Keep alive across every playlist transition.", ref checks);
                policy.ReportPlayback(true, now + TimeSpan.FromSeconds(2));
                Check(!policy.ReleaseAt.HasValue, "New track clears the old pause deadline.", ref checks);
            }

            policy.Reset();
            Check(!policy.ShouldKeepAlive(TimeSpan.FromHours(24)), "Close/navigation resets active playback immediately.", ref checks);
            policy.ReportPlayback(true, TimeSpan.Zero);
            policy.ReportPlayback(false, TimeSpan.FromSeconds(1));
            policy.Reset();
            Check(!policy.ReleaseAt.HasValue && !policy.ShouldKeepAlive(TimeSpan.FromSeconds(2)), "Close during grace clears both state and timer deadline.", ref checks);
            return checks;
        }

        private static void Check(bool condition, string message, ref int checks)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }
    }
}

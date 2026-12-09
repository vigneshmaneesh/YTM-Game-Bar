using System;

namespace YouTubeMusicGameBar
{
    public static class MusicOriginTests
    {
        public static int Run()
        {
            int checks = 0;
            string[] accepted =
            {
                "https://music.youtube.com/",
                "https://music.youtube.com",
                "https://music.youtube.com/watch?v=x",
                "https://MUSIC.YouTube.com/",
                "https://music.youtube.com:443/library",
            };
            foreach (string source in accepted)
            {
                CheckOrigin(MusicOrigin.IsMusicOrigin(source), "Must accept " + source, ref checks);
            }

            string[] rejected =
            {
                "http://music.youtube.com/",
                "https://music.youtube.com:444/",
                "https://music.youtube.com.evil.test/",
                "https://evilmusic.youtube.com/",
                "https://www.youtube.com/",
                "https://youtube.com/",
                "wss://music.youtube.com/",
                "/watch?v=x",
                "music.youtube.com/watch?v=x",
                "//music.youtube.com/",
                null,
                string.Empty,
                "   ",
                "not a url",
                "about:blank",
            };
            foreach (string source in rejected)
            {
                CheckOrigin(!MusicOrigin.IsMusicOrigin(source), "Must reject " + (source ?? "(null)"), ref checks);
            }

            CheckOrigin(MusicOrigin.Host == "music.youtube.com", "The host constant must not drift.", ref checks);
            return checks;
        }

        private static void CheckOrigin(bool condition, string message, ref int checks)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }
    }
}

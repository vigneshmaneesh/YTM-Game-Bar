using System;
using System.Globalization;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Data.Json;
using Windows.Foundation;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace YouTubeMusicGameBar
{
    public sealed partial class MainWidget : Page
    {
        private static readonly Uri YouTubeMusicHome = new Uri("https://music.youtube.com/");
        private static readonly Size DesktopMinWindowSize = new Size(240, 300);
        private static readonly Size DesktopMaxWindowSize = new Size(1600, 1000);
        private static readonly Size CompactMinWindowSize = new Size(464, 300);
        private static readonly Size CompactMaxWindowSize = new Size(900, 1000);
        private static readonly int[] ZoomPercentages =
            { 50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200 };
        private const string UserAgentPreferenceKey = "UserAgentMode";
        private const string ZoomPreferenceKey = "ZoomPercentage";
        private const string MobileUserAgentPreference = "mobile";
        private const string DesktopUserAgentPreference = "desktop";
        // The full toolbar needs roughly 460 epx; the margin above that keeps the
        // origin label readable before the wide-only buttons fold into More.
        private const double NarrowToolbarThreshold = 480;
        private const string HideScrollBarsScript =
            "(() => { " +
            "const styleId = 'youtube-music-game-bar-hidden-scrollbars'; " +
            "const installStyle = () => { " +
            "if (!document.documentElement || document.getElementById(styleId)) return; " +
            "const style = document.createElement('style'); " +
            "style.id = styleId; " +
            "style.textContent = '* { scrollbar-width: none !important; -ms-overflow-style: none !important; } " +
            "*::-webkit-scrollbar { display: none !important; width: 0 !important; height: 0 !important; }'; " +
            "(document.head || document.documentElement).appendChild(style); " +
            "}; " +
            "if (document.readyState === 'loading') " +
            "document.addEventListener('DOMContentLoaded', installStyle, { once: true }); " +
            "else installStyle(); " +
            "})();";
        private const string ReadSelectionScript =
            "(() => { const el = document.activeElement; " +
            "if (el && (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') && " +
            "typeof el.selectionStart === 'number') " +
            "return el.value.substring(el.selectionStart, el.selectionEnd); " +
            "const selection = window.getSelection(); " +
            "return selection ? selection.toString() : ''; })()";
        // Files written by the Remote Media Control artwork export in 1.6.3.0.
        private static readonly string[] LegacyArtworkFiles = { "remote-artwork.json", "remote-artwork.tmp" };

        private XboxGameBarWidget _gameBarWidget;
        private Uri _pendingNavigationUri;
        private bool _showingBlockedNavigationNotice;
        private bool _initializationStarted;
        private bool _isInitialized;
        private bool _hasCompletedInitialNavigation;
        private bool _widgetEventsSubscribed;
        // The CoreWebView2 that currently carries this page's event handlers and
        // document scripts. A browser-process crash replaces the core, so this is
        // tracked per instance rather than with a single "already subscribed" flag.
        private CoreWebView2 _configuredCore;
        private bool _resourcesReleased;
        private bool _useMobileUserAgent;
        private int _zoomPercentage;
        private bool? _isToolbarNarrow;
        private string _defaultUserAgent;
        private string _zoomDocumentScriptId;
        private CoreWebView2MemoryUsageTargetLevel? _currentMemoryUsageTargetLevel;
        private XboxGameBarWidgetActivity _playbackActivity;
        private bool? _lastReportedPlaybackActive;
        private readonly PlaybackActivityPolicy _playbackPolicy = new PlaybackActivityPolicy();
        private readonly System.Diagnostics.Stopwatch _playbackClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly DispatcherTimer _playbackIdleTimer = new DispatcherTimer();

        // Now-playing notification. A short settle delay means skipping through
        // several songs produces one notification for the song that stays.
        private static readonly TimeSpan NowPlayingSettleDelay = TimeSpan.FromSeconds(2);
        private readonly NowPlayingTracker _nowPlayingTracker = new NowPlayingTracker();
        private readonly DispatcherTimer _nowPlayingTimer = new DispatcherTimer { Interval = NowPlayingSettleDelay };
        private XboxGameBarWidgetNotificationManager _notificationManager;
        private bool _nowPlayingFailureLogged;
        private string _pendingNowPlayingTitle;
        private string _pendingNowPlayingArtist;
        private Uri _pendingNowPlayingArtwork;

        // Home-menu navigation. YouTube Music normally switches pages in place;
        // if the page has not changed after this delay, the full-page fallback
        // is offered instead. The address changes only once the new page's data
        // has arrived (0.15-1 s on a normal connection), so the delay is generous
        // and a late in-page switch still withdraws the fallback (see
        // _quickLinkConfirmationSource).
        private static readonly TimeSpan QuickLinkFallbackDelay = TimeSpan.FromSeconds(5);
        private readonly DispatcherTimer _quickLinkFallbackTimer = new DispatcherTimer { Interval = QuickLinkFallbackDelay };
        private QuickLink _pendingQuickLink;
        private string _quickLinkSourceAtDispatch;

        // The action the "this will stop the music" confirmation is holding;
        // non-null exactly while that confirmation is open.
        private Action _pendingStopMusicAction;

        // Set while the open confirmation is a quick-link fallback: the page
        // address it was raised for. If YouTube Music switches pages in place
        // after all, the confirmation is withdrawn.
        private string _quickLinkConfirmationSource;

        public MainWidget()
        {
            InitializeComponent();
            _useMobileUserAgent = LoadUserAgentPreference();
            _zoomPercentage = LoadZoomPreference();
            UpdateUserAgentMenuState();
            UpdateZoomControlState();
            Loaded += MainWidget_Loaded;
            _playbackIdleTimer.Tick += PlaybackIdleTimer_Tick;
            _nowPlayingTimer.Tick += NowPlayingTimer_Tick;
            _quickLinkFallbackTimer.Tick += QuickLinkFallbackTimer_Tick;
            DeleteLegacyArtworkSnapshot();
        }

        protected override void OnNavigatedTo(NavigationEventArgs args)
        {
            base.OnNavigatedTo(args);
            _gameBarWidget = args.Parameter as XboxGameBarWidget;
            SubscribeToWidgetEvents();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs args)
        {
            ReleaseResources("page navigation");
            base.OnNavigatedFrom(args);
        }

        private async void MainWidget_Loaded(object sender, RoutedEventArgs args)
        {
            UpdateToolbarWidthState(RootGrid.ActualWidth);
            await InitializeWebViewAsync();
        }

        private async System.Threading.Tasks.Task InitializeWebViewAsync()
        {
            if (_resourcesReleased || _initializationStarted || _isInitialized)
            {
                return;
            }

            _initializationStarted = true;
            ShowLoadingState();
            DebugLog.Write("WebView2 initialisation started.");

            try
            {
                // WinUI 2's default UWP user-data folder is persistent package-local app data.
                // It is deliberately neither replaced nor deleted, so cookies and site storage persist.
                await MusicWebView.EnsureCoreWebView2Async();

                if (_resourcesReleased)
                {
                    _initializationStarted = false;
                    return;
                }

                if (MusicWebView.CoreWebView2 == null)
                {
                    throw new InvalidOperationException("WebView2 returned no CoreWebView2 instance.");
                }

                await ConfigureCoreWebViewAsync();
                if (_resourcesReleased)
                {
                    _initializationStarted = false;
                    return;
                }
                _isInitialized = true;
                _initializationStarted = false;
                RefreshButton.IsEnabled = true;
                ZoomButton.IsEnabled = true;
                ClipboardButton.IsEnabled = true;
                MoreZoomSubItem.IsEnabled = true;
                MoreCopySelectionMenuItem.IsEnabled = true;
                MorePasteMenuItem.IsEnabled = true;

                DebugLog.Write("WebView2 initialised successfully.");
                // Navigate the core directly: after a crash recovery the Source
                // property may already hold a URI, and assigning it again is not
                // guaranteed to start a navigation.
                MusicWebView.CoreWebView2.Navigate(YouTubeMusicHome.AbsoluteUri);
            }
            catch (Exception exception)
            {
                _initializationStarted = false;
                _isInitialized = false;
                DebugLog.Write("WebView2 initialisation failed: {0}", exception);
                if (_resourcesReleased)
                {
                    return;
                }

                ShowError(
                    "Microsoft Edge WebView2 Runtime could not be started.",
                    "Install or repair Microsoft Edge WebView2 Runtime and restart the widget.");
            }
        }

        private async System.Threading.Tasks.Task ConfigureCoreWebViewAsync()
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            core.IsMuted = false;
            if (_defaultUserAgent == null)
            {
                // Read once, before any override. A retry that reuses this core
                // would otherwise record the mobile override as the genuine default.
                _defaultUserAgent = core.Settings.UserAgent;
            }
            ApplyUserAgent(core);
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsZoomControlEnabled = false;
            // No native alert/confirm/prompt. YouTube Music renders its own
            // in-page dialogs, and a native one raised by an off-site page is a
            // credential-prompt surface the user cannot attribute to an origin.
            core.Settings.AreDefaultScriptDialogsEnabled = false;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
#endif

            if (core != _configuredCore)
            {
                // A new core (first start, or a replacement after the browser
                // process exited) has none of the old core's handlers, document
                // scripts or memory target. Without this, a recovered browser
                // would silently lose the certificate, download, permission and
                // popup policies below.
                DetachCoreWebViewEvents();
                _zoomDocumentScriptId = null;
                _currentMemoryUsageTargetLevel = null;

                // This changes only the scrollbar's appearance. Overflow and scrolling
                // remain enabled for wheel, touch, keyboard, and controller input.
                await core.AddScriptToExecuteOnDocumentCreatedAsync(HideScrollBarsScript);
                await RegisterZoomDocumentScriptAsync(core);
                StorageFile playbackScript = await Windows.ApplicationModel.Package.Current.InstalledLocation
                    .GetFileAsync("PlaybackState.js");
                await core.AddScriptToExecuteOnDocumentCreatedAsync(await FileIO.ReadTextAsync(playbackScript));

                if (_resourcesReleased)
                {
                    return;
                }

                core.NewWindowRequested += CoreWebView2_NewWindowRequested;
                core.IsDocumentPlayingAudioChanged += CoreWebView2_IsDocumentPlayingAudioChanged;
                core.IsMutedChanged += CoreWebView2_IsMutedChanged;
                core.WebMessageReceived += CoreWebView2_WebMessageReceived;
                core.SourceChanged += CoreWebView2_SourceChanged;
                core.ServerCertificateErrorDetected += CoreWebView2_ServerCertificateErrorDetected;
                core.DownloadStarting += CoreWebView2_DownloadStarting;
                core.PermissionRequested += CoreWebView2_PermissionRequested;
                core.BasicAuthenticationRequested += CoreWebView2_BasicAuthenticationRequested;
                _configuredCore = core;
            }

            UpdateWebViewMemoryUsageTarget(IsWidgetVisible());
            UpdateOriginIndicator();
            // WebView2 already owns the real Windows media session, including song
            // metadata, artwork and media-key handlers. Do not register a second SMTC.
            PlaybackDiagnostics.Write("browser-ready; native WebView2 media session only");
        }

        private static async void DeleteLegacyArtworkSnapshot()
        {
            // 1.6.3.0 wrote the current track's title, artist and artwork URL to
            // these files for the separate Remote Media Control app. That export
            // has been removed, so delete the last snapshot instead of leaving
            // stale listening metadata in app data.
            foreach (string name in LegacyArtworkFiles)
            {
                try
                {
                    IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(name);
                    if (item != null)
                    {
                        await item.DeleteAsync(StorageDeleteOption.PermanentDelete);
                        DebugLog.Write("Deleted legacy artwork file {0}.", name);
                    }
                }
                catch (Exception exception)
                {
                    DebugLog.Write("Could not delete legacy artwork file {0}: {1}", name, exception);
                }
            }
        }

        private void CoreWebView2_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            // Only the top-level music site may use this bridge. It carries the
            // playing state and, for the now-playing notification, the current
            // title, artist and artwork address. No credentials, and nothing is
            // written to disk.
            if (_resourcesReleased || !MusicOrigin.IsMusicOrigin(args.Source) || !MusicOrigin.IsMusicOrigin(sender.Source))
            {
                return;
            }

            try
            {
                string message = args.WebMessageAsJson;
                JsonObject state;
                if (message.Length > 4096 || !JsonObject.TryParse(message, out state))
                {
                    return;
                }

                string type = state.GetNamedString("type", "");
                if (type == "ytm-now-playing")
                {
                    QueueNowPlayingNotification(state);
                    return;
                }

                if (type != "ytm-playback-state" ||
                    !state.ContainsKey("active") || state["active"].ValueType != JsonValueType.Boolean)
                {
                    return;
                }

                bool active = state.GetNamedBoolean("active");
                if (_lastReportedPlaybackActive != active)
                {
                    _lastReportedPlaybackActive = active;
                    PlaybackDiagnostics.Write("page-playback-active=" + active);
                }
                _playbackPolicy.ReportPlayback(active, _playbackClock.Elapsed);
                UpdatePlaybackActivity();
            }
            catch (Exception exception)
            {
                DebugLog.Write("Ignored invalid playback-state message: {0}", exception.HResult);
            }
        }

        private void QueueNowPlayingNotification(JsonObject notice)
        {
            string title = ReadJsonString(notice, "title");
            string artist = ReadJsonString(notice, "artist");
            if (!_nowPlayingTracker.IsNewTrack(title, artist))
            {
                return;
            }

            // A song that starts while the player is on screen needs no
            // notification. Remembering it as seen still stops it from being
            // announced later, when the overlay closes.
            if (IsWidgetVisible())
            {
                _nowPlayingTimer.Stop();
                _pendingNowPlayingTitle = null;
                return;
            }

            _pendingNowPlayingTitle = NowPlayingTracker.CleanText(title);
            _pendingNowPlayingArtist = NowPlayingTracker.CleanText(artist);
            _pendingNowPlayingArtwork = NowPlayingTracker.SafeArtworkUri(ReadJsonString(notice, "artwork"));
            _nowPlayingTimer.Stop();
            _nowPlayingTimer.Start();
        }

        private static string ReadJsonString(JsonObject value, string name)
        {
            IJsonValue item;
            return value.TryGetValue(name, out item) && item.ValueType == JsonValueType.String
                ? item.GetString()
                : string.Empty;
        }

        private async void NowPlayingTimer_Tick(object sender, object args)
        {
            _nowPlayingTimer.Stop();
            string title = _pendingNowPlayingTitle;
            string artist = _pendingNowPlayingArtist;
            Uri artwork = _pendingNowPlayingArtwork;
            _pendingNowPlayingTitle = null;
            _pendingNowPlayingArtist = null;
            _pendingNowPlayingArtwork = null;

            try
            {
                // Rechecked after the settle delay: the user may have opened Game
                // Bar in the meantime, which already shows the song.
                if (_resourcesReleased || string.IsNullOrEmpty(title) || _gameBarWidget == null || IsWidgetVisible())
                {
                    return;
                }

                if (_notificationManager == null)
                {
                    _notificationManager = new XboxGameBarWidgetNotificationManager(_gameBarWidget);
                }

                // Game Bar's own per-widget notification switch decides; the
                // widget adds no setting of its own.
                if (_notificationManager.Setting != XboxGameBarWidgetNotificationSetting.Enabled)
                {
                    return;
                }

                XboxGameBarWidgetNotificationShowResult result =
                    await _notificationManager.TryShowAsync(BuildNowPlayingNotification(title, artist, artwork));
                if (result == XboxGameBarWidgetNotificationShowResult.Error && artwork != null && !_resourcesReleased &&
                    _notificationManager != null)
                {
                    // Game Bar downloads the artwork itself. If that is what
                    // failed, the song is still worth announcing without it.
                    result = await _notificationManager.TryShowAsync(BuildNowPlayingNotification(title, artist, null));
                }

                // The result goes to the debug log only: writing a diagnostics
                // line for every song would be a disk write on every track change.
                DebugLog.Write("Now-playing notification: {0}", result);
            }
            catch (Exception exception)
            {
                // Start fresh with the next song in case Game Bar restarted. The
                // on-disk diagnostics line is written once per widget session, so
                // a lasting failure never means a disk write on every song.
                _notificationManager = null;
                DebugLog.Write("Now-playing notification failed: {0}", exception.HResult);
                if (!_nowPlayingFailureLogged)
                {
                    _nowPlayingFailureLogged = true;
                    PlaybackDiagnostics.Write("now-playing-notification-failed; hr=" + exception.HResult);
                }
            }
        }

        private static XboxGameBarWidgetNotification BuildNowPlayingNotification(string title, string artist, Uri artwork)
        {
            XboxGameBarWidgetNotificationBuilder builder = new XboxGameBarWidgetNotificationBuilder(title);
            if (!string.IsNullOrEmpty(artist))
            {
                builder = builder.Content(artist);
            }

            if (artwork != null)
            {
                builder = builder.PrimaryImageFromUri(artwork, XboxGameBarWidgetNotificationImageCrop.Default);
            }

            return builder.BuildNotification();
        }

        private void RequestPlaybackState()
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (_resourcesReleased || core == null || !MusicOrigin.IsMusicOrigin(core.Source))
            {
                return;
            }

            try
            {
                core.PostWebMessageAsString("ytm-request-playback-state");
            }
            catch (Exception exception)
            {
                PlaybackDiagnostics.Write("state-request-failed; hr=" + exception.HResult);
            }
        }

        private void UpdatePlaybackActivity()
        {
            bool keepAlive = !_resourcesReleased && _playbackPolicy.ShouldKeepAlive(_playbackClock.Elapsed);
            _playbackIdleTimer.Stop();
            if (keepAlive && _playbackPolicy.ReleaseAt.HasValue)
            {
                TimeSpan remaining = _playbackPolicy.ReleaseAt.Value - _playbackClock.Elapsed;
                _playbackIdleTimer.Interval = remaining > TimeSpan.Zero ? remaining : TimeSpan.FromMilliseconds(1);
                _playbackIdleTimer.Start();
            }

            try
            {
                if (keepAlive && _playbackActivity == null && _gameBarWidget != null)
                {
                    // Keep this object strongly referenced for the whole listening
                    // session, not merely while the overlay is on screen.
                    _playbackActivity = new XboxGameBarWidgetActivity(_gameBarWidget, "YouTubeMusicPlayback");
                    PlaybackDiagnostics.Write("playback-activity-started");
                }
                else if (!keepAlive && _playbackActivity != null)
                {
                    XboxGameBarWidgetActivity activity = _playbackActivity;
                    _playbackActivity = null;
                    activity.Complete();
                    PlaybackDiagnostics.Write("playback-activity-completed");
                }
            }
            catch (Exception exception)
            {
                PlaybackDiagnostics.Write("playback-activity-failed; hr=" + exception.HResult);
            }

            if (!_resourcesReleased)
            {
                UpdateWebViewMemoryUsageTarget(IsWidgetVisible());
            }
        }

        private void PlaybackIdleTimer_Tick(object sender, object args)
        {
            UpdatePlaybackActivity();
        }

        internal void RefreshPlaybackAfterResume()
        {
            if (_resourcesReleased)
            {
                return;
            }

            EnsureWebViewAudioOutputEnabled(MusicWebView.CoreWebView2, "app resume");
            UpdatePlaybackActivity();
            RequestPlaybackState();
        }

        private void CoreWebView2_IsDocumentPlayingAudioChanged(CoreWebView2 sender, object args)
        {
            // Audible output is not the same as playback intent: silence, buffering
            // and muted tracks must not tear down the background activity.
            RequestPlaybackState();
            DebugLog.Write("WebView2 audio-playing state changed: {0}", sender.IsDocumentPlayingAudio);
            PlaybackDiagnostics.Write("audio-audible=" + sender.IsDocumentPlayingAudio);
        }

        private void CoreWebView2_IsMutedChanged(CoreWebView2 sender, object args)
        {
            // Game Bar can hide the hosted window when its overlay is dismissed.
            // Do not allow that transition to mute WebView2 itself. This does not
            // alter YouTube's player mute state or the user's Windows mixer volume.
            EnsureWebViewAudioOutputEnabled(sender, "WebView2 mute-state change");
        }

        private void EnsureWebViewAudioOutputEnabled(CoreWebView2 core, string reason)
        {
            try
            {
                if (_resourcesReleased || core == null || !core.IsMuted)
                {
                    return;
                }
                core.IsMuted = false;
                DebugLog.Write("Cleared WebView2 host mute after {0}.", reason);
                PlaybackDiagnostics.Write("host-mute-cleared");
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not clear WebView2 host mute after {0}: {1}", reason, exception);
            }
        }

        private void UpdateWebViewMemoryUsageTarget(bool isVisible)
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (core == null || _resourcesReleased)
            {
                return;
            }

            CoreWebView2MemoryUsageTargetLevel targetLevel =
                isVisible || _playbackPolicy.ShouldKeepAlive(_playbackClock.Elapsed)
                ? CoreWebView2MemoryUsageTargetLevel.Normal
                : CoreWebView2MemoryUsageTargetLevel.Low;

            if (_currentMemoryUsageTargetLevel == targetLevel)
            {
                return;
            }

            try
            {
                // Only trim an idle, hidden player. Never trim active/buffering
                // playback merely because the user returned to their game.
                core.MemoryUsageTargetLevel = targetLevel;
                _currentMemoryUsageTargetLevel = targetLevel;
                DebugLog.Write("WebView2 memory target changed: {0}", targetLevel);
                PlaybackDiagnostics.Write("memory-target=" + targetLevel);
            }
            catch (Exception exception)
            {
                // Older Evergreen runtimes may not expose a newly added API even
                // though the application was compiled with a current SDK.
                DebugLog.Write("Could not change WebView2 memory target: {0}", exception);
            }
        }

        private static bool LoadUserAgentPreference()
        {
            try
            {
                object storedValue = ApplicationData.Current.LocalSettings.Values[UserAgentPreferenceKey];
                string storedMode = storedValue as string;
                return !string.Equals(storedMode, DesktopUserAgentPreference, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not read user-agent preference: {0}", exception);
                return true;
            }
        }

        private void SaveUserAgentPreference()
        {
            try
            {
                ApplicationData.Current.LocalSettings.Values[UserAgentPreferenceKey] =
                    _useMobileUserAgent ? MobileUserAgentPreference : DesktopUserAgentPreference;
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not save user-agent preference: {0}", exception);
            }
        }

        private void ApplyUserAgent(CoreWebView2 core)
        {
            // The mobile override changes presentation only. Desktop mode restores
            // the runtime's genuine default UA instead of spoofing another value.
            if (_useMobileUserAgent)
            {
                // Built from the runtime's own Chrome/Edge version so the advertised
                // engine does not drift from the one actually rendering the page.
                core.Settings.UserAgent = MobileUserAgent.Build(_defaultUserAgent);
            }
            else if (!string.IsNullOrWhiteSpace(_defaultUserAgent))
            {
                core.Settings.UserAgent = _defaultUserAgent;
            }

            DebugLog.Write(
                "WebView2 user-agent mode applied: {0}",
                _useMobileUserAgent ? MobileUserAgentPreference : DesktopUserAgentPreference);
        }

        private void UpdateUserAgentMenuState()
        {
            MobileUserAgentMenuItem.IsChecked = _useMobileUserAgent;
            DesktopUserAgentMenuItem.IsChecked = !_useMobileUserAgent;
            MoreMobileUserAgentMenuItem.IsChecked = _useMobileUserAgent;
            MoreDesktopUserAgentMenuItem.IsChecked = !_useMobileUserAgent;
            ToolTipService.SetToolTip(
                UserAgentButton,
                _useMobileUserAgent ? "User agent: mobile layout" : "User agent: desktop layout");
        }

        private static int LoadZoomPreference()
        {
            try
            {
                object storedValue = ApplicationData.Current.LocalSettings.Values[ZoomPreferenceKey];
                int storedPercentage = storedValue is int ? (int)storedValue : 100;
                return ZoomPercentages[FindClosestZoomIndex(storedPercentage)];
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not read zoom preference: {0}", exception);
                return 100;
            }
        }

        private void SaveZoomPreference()
        {
            try
            {
                ApplicationData.Current.LocalSettings.Values[ZoomPreferenceKey] = _zoomPercentage;
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not save zoom preference: {0}", exception);
            }
        }

        private static int FindClosestZoomIndex(int percentage)
        {
            int closestIndex = 0;
            int closestDistance = Math.Abs(ZoomPercentages[0] - percentage);

            for (int index = 1; index < ZoomPercentages.Length; index++)
            {
                int distance = Math.Abs(ZoomPercentages[index] - percentage);
                if (distance < closestDistance)
                {
                    closestIndex = index;
                    closestDistance = distance;
                }
            }

            return closestIndex;
        }

        private string BuildZoomScript()
        {
            string zoomFactor = (_zoomPercentage / 100.0).ToString("0.##", CultureInfo.InvariantCulture);
            return
                "(() => { " +
                "if (window.top !== window) return; " +
                "const applyZoom = () => { " +
                "if (!document.documentElement) return; " +
                "document.documentElement.style.setProperty('zoom', '" + zoomFactor + "', 'important'); " +
                "}; " +
                "if (document.readyState === 'loading') " +
                "document.addEventListener('DOMContentLoaded', applyZoom, { once: true }); " +
                "else applyZoom(); " +
                "})();";
        }

        private async System.Threading.Tasks.Task RegisterZoomDocumentScriptAsync(CoreWebView2 core)
        {
            if (!string.IsNullOrEmpty(_zoomDocumentScriptId))
            {
                try
                {
                    core.RemoveScriptToExecuteOnDocumentCreated(_zoomDocumentScriptId);
                }
                catch (Exception exception)
                {
                    DebugLog.Write("Could not replace the previous zoom script: {0}", exception);
                }
            }

            _zoomDocumentScriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildZoomScript());
        }

        private void UpdateZoomControlState()
        {
            int currentIndex = FindClosestZoomIndex(_zoomPercentage);
            string label = _zoomPercentage.ToString(CultureInfo.InvariantCulture) + "%";
            ZoomButton.Content = label;
            ZoomResetButton.Content = label;
            ZoomOutButton.IsEnabled = currentIndex > 0;
            ZoomInButton.IsEnabled = currentIndex < ZoomPercentages.Length - 1;
            ToolTipService.SetToolTip(ZoomButton, "Page zoom: " + label);

            MoreZoomSubItem.Text = "Zoom (" + label + ")";
            Windows.UI.Xaml.Automation.AutomationProperties.SetName(MoreZoomSubItem, "Page zoom: " + label);
            MoreZoomOutMenuItem.IsEnabled = ZoomOutButton.IsEnabled;
            MoreZoomInMenuItem.IsEnabled = ZoomInButton.IsEnabled;
        }

        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs args)
        {
            UpdateToolbarWidthState(args.NewSize.Width);
        }

        private void UpdateToolbarWidthState(double pageWidth)
        {
            // Zero means layout has not run yet; SizeChanged will follow with a real
            // width, and guessing now could flash the wrong toolbar.
            if (pageWidth <= 0)
            {
                return;
            }

            bool narrow = pageWidth < NarrowToolbarThreshold;
            if (_isToolbarNarrow == narrow)
            {
                return;
            }

            // Only remember the state once it has actually been applied, so a failed
            // transition is retried on the next size change instead of sticking.
            if (VisualStateManager.GoToState(this, narrow ? "NarrowToolbar" : "WideToolbar", false))
            {
                _isToolbarNarrow = narrow;
            }
        }

        private async System.Threading.Tasks.Task ApplyZoomAsync(int percentage)
        {
            _zoomPercentage = ZoomPercentages[FindClosestZoomIndex(percentage)];
            UpdateZoomControlState();
            SaveZoomPreference();

            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (!_isInitialized || core == null)
            {
                return;
            }

            try
            {
                await RegisterZoomDocumentScriptAsync(core);
                await core.ExecuteScriptAsync(BuildZoomScript());
                DebugLog.Write("Page zoom changed: {0}%", _zoomPercentage);
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not change page zoom: {0}", exception);
            }
        }

        private void MusicWebView_CoreWebView2Initialized(WebView2 sender, CoreWebView2InitializedEventArgs args)
        {
            if (args.Exception == null)
            {
                DebugLog.Write("CoreWebView2Initialized event completed.");
            }
            else
            {
                DebugLog.Write("CoreWebView2Initialized event failed: {0}", args.Exception);
            }
        }

        private void MusicWebView_NavigationStarting(WebView2 sender, CoreWebView2NavigationStartingEventArgs args)
        {
            Uri destination;
            if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out destination))
            {
                args.Cancel = true;
                DebugLog.Write("Blocked malformed navigation URI.");
                return;
            }

            if (IsPlainHttpNavigation(destination))
            {
                args.Cancel = true;
                ReportBlockedHttpNavigation(destination);
                return;
            }

            if (!IsHttpsNavigation(destination))
            {
                args.Cancel = true;
                BlockUnsupportedProtocol(destination);
                return;
            }

            _showingBlockedNavigationNotice = false;
            _pendingNavigationUri = destination;
            SetNavigationBusy(true);
            DebugLog.Write("Navigation starting: {0}", destination.GetLeftPart(UriPartial.Authority));
        }

        private void MusicWebView_NavigationCompleted(WebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            SetNavigationBusy(false);
            UpdateNavigationButtons();

            if (args.IsSuccess)
            {
                _showingBlockedNavigationNotice = false;
                _hasCompletedInitialNavigation = true;
                LoadingOverlay.Visibility = Visibility.Collapsed;
                ErrorOverlay.Visibility = Visibility.Collapsed;
                EnsureWebViewAudioOutputEnabled(MusicWebView.CoreWebView2, "navigation completion");
                RequestPlaybackState();
                DebugLog.Write("Navigation completed successfully.");
                return;
            }

            DebugLog.Write("Navigation failed: {0}", args.WebErrorStatus);

            if (_showingBlockedNavigationNotice)
            {
                // A block message (plain HTTP, or a rejected TLS certificate) is
                // already on screen. Cancelling a navigation also completes it as a
                // failure, and that must not replace the specific explanation with a
                // generic "check your internet connection" message.
                _showingBlockedNavigationNotice = false;
                return;
            }

            bool authenticationNavigation = _pendingNavigationUri != null &&
                string.Equals(_pendingNavigationUri.Host, "accounts.google.com", StringComparison.OrdinalIgnoreCase);

            if (authenticationNavigation)
            {
                ShowError(
                    "Google sign-in did not complete",
                    "Google may restrict authentication in embedded browsers. The widget does not bypass or modify Google's sign-in security. You can retry, but availability is controlled by Google and WebView2.");
            }
            else
            {
                ShowError(
                    "YouTube Music could not be loaded",
                    "Check your internet connection and try again. WebView2 reported: " + args.WebErrorStatus + ".");
            }
        }

        private void MusicWebView_CoreProcessFailed(WebView2 sender, CoreWebView2ProcessFailedEventArgs args)
        {
            DebugLog.Write("WebView2 process failure: {0}, reason={1}", args.ProcessFailedKind, args.Reason);
            PlaybackDiagnostics.Write(
                "browser-process-failed; kind=" + args.ProcessFailedKind +
                "; reason=" + args.Reason + DescribeFailedProcess(args));

            switch (args.ProcessFailedKind)
            {
                case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                    // The whole CoreWebView2 is unusable. Try again must create and
                    // fully configure a replacement rather than reload this one.
                    _isInitialized = false;
                    ResetPlaybackActivity();
                    break;
                case CoreWebView2ProcessFailedKind.RenderProcessExited:
                    ResetPlaybackActivity();
                    break;
                case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                    break;
                default:
                    // GPU, utility, sandbox-helper and iframe-only renderer exits are
                    // restarted by the runtime while the page (and its audio) carries
                    // on, so covering the page with an error would only hide a
                    // working player. The failure is still logged above.
                    return;
            }

            SetNavigationBusy(false);
            UpdateNavigationButtons();
            ShowError(
                "The YouTube Music browser process stopped",
                "Select Try again to restart the page. If this continues, repair Microsoft Edge WebView2 Runtime.");
        }

        private static string DescribeFailedProcess(CoreWebView2ProcessFailedEventArgs args)
        {
            try
            {
                // Process descriptions are Chromium names such as "Audio Service";
                // they carry no page or user data.
                return "; exit=" + args.ExitCode +
                    "; process=" + (string.IsNullOrEmpty(args.ProcessDescription) ? "unknown" : args.ProcessDescription);
            }
            catch (Exception)
            {
                // Older runtimes may not expose these properties.
                return "";
            }
        }

        private void ResetPlaybackActivity()
        {
            _playbackPolicy.Reset();
            _lastReportedPlaybackActive = null;
            UpdatePlaybackActivity();
        }

        private void CoreWebView2_NewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            args.Handled = true;

            // A popup that no click or keypress asked for is a page moving the
            // widget on its own. Only a real user gesture may replace the view.
            if (!args.IsUserInitiated)
            {
                DebugLog.Write("Blocked popup that was not user initiated.");
                return;
            }

            Uri destination;
            if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out destination))
            {
                DebugLog.Write("Ignored malformed new-window request.");
                return;
            }

            if (IsPlainHttpNavigation(destination))
            {
                ReportBlockedHttpNavigation(destination);
                return;
            }

            if (IsHttpsNavigation(destination))
            {
                DebugLog.Write("Redirecting new-window request into the existing WebView: {0}", destination.Host);
                MusicWebView.Source = destination;
                return;
            }

            BlockUnsupportedProtocol(destination);
        }

        private static void BlockUnsupportedProtocol(Uri destination)
        {
            // The widget hosts one music site and never needs to hand a URI to
            // another Windows application. No scheme is forwarded to the shell, so
            // page content cannot launch a mail client, dialer, or store handler.
            DebugLog.Write("Blocked non-HTTPS protocol: {0}", destination.Scheme);
        }

        private void ReportBlockedHttpNavigation(Uri destination)
        {
            DebugLog.Write("Blocked insecure HTTP navigation: {0}", destination.Host);
            SetNavigationBusy(false);
            _showingBlockedNavigationNotice = true;
            ShowError(
                "Insecure connection blocked",
                "This widget only permits encrypted HTTPS pages. The plain HTTP request was not opened.");
        }

        private void CoreWebView2_SourceChanged(CoreWebView2 sender, CoreWebView2SourceChangedEventArgs args)
        {
            if (args.IsNewDocument)
            {
                // A replaced document must not retain the previous page's activity.
                // Same-document track changes deliberately do not take this path.
                ResetPlaybackActivity();
            }

            // Any page change after an in-page quick-link request means
            // YouTube Music handled it, so no full-page fallback is needed.
            if (_pendingQuickLink != null &&
                !string.Equals(sender.Source, _quickLinkSourceAtDispatch, StringComparison.Ordinal))
            {
                CancelQuickLinkFallback();
            }

            // A slow in-page switch can land after the fallback already asked
            // to reload. The page is there now, so withdraw that question.
            if (_quickLinkConfirmationSource != null &&
                !string.Equals(sender.Source, _quickLinkConfirmationSource, StringComparison.Ordinal))
            {
                _pendingStopMusicAction = null;
                _quickLinkConfirmationSource = null;
                StopMusicFlyout.Hide();
            }

            UpdateOriginIndicator();
        }

        private void UpdateOriginIndicator()
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            Uri current;

            if (core == null ||
                !Uri.TryCreate(core.Source, UriKind.Absolute, out current) ||
                string.IsNullOrEmpty(current.Host))
            {
                // No committed origin yet (the initial about:blank). Keep whatever
                // the label already shows rather than flashing a warning at startup.
                return;
            }

            if (string.Equals(current.Host, YouTubeMusicHome.Host, StringComparison.OrdinalIgnoreCase))
            {
                OriginWarningIcon.Visibility = Visibility.Collapsed;
                OriginLabel.Text = "YouTube Music";
                OriginLabel.Foreground = (Windows.UI.Xaml.Media.Brush)Resources["TrustedOriginBrush"];
                ToolTipService.SetToolTip(OriginLabel, "YouTube Music (" + YouTubeMusicHome.Host + ")");
                return;
            }

            // IdnHost rather than Host: a look-alike internationalised domain is
            // shown in its punycode form, so a homograph cannot dress itself up as
            // the real host in the one place the user checks.
            string displayHost = current.IdnHost;

            OriginWarningIcon.Visibility = Visibility.Visible;
            OriginLabel.Text = displayHost;
            OriginLabel.Foreground = (Windows.UI.Xaml.Media.Brush)Resources["ExternalOriginBrush"];
            ToolTipService.SetToolTip(
                OriginLabel,
                "You are on " + displayHost + ", not " + YouTubeMusicHome.Host +
                ". Do not enter your Google password unless you trust this site.");
            DebugLog.Write("Origin indicator switched to external host: {0}", displayHost);
        }

        private void CoreWebView2_ServerCertificateErrorDetected(
            CoreWebView2 sender,
            CoreWebView2ServerCertificateErrorDetectedEventArgs args)
        {
            // With no handler WebView2 falls back to Edge's TLS interstitial, which
            // offers a "continue anyway" path. Refusing plain HTTP while allowing a
            // click-through past a bad certificate would only be half a promise.
            args.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            DebugLog.Write("Blocked TLS certificate error: {0}", args.ErrorStatus);
            _showingBlockedNavigationNotice = true;
            ShowError(
                "Insecure connection blocked",
                "This site's TLS certificate could not be validated (" + args.ErrorStatus +
                "). The connection was refused, and there is no option to continue.");
        }

        private void CoreWebView2_DownloadStarting(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs args)
        {
            // Nothing this widget does requires saving a file, so downloads are
            // refused before the runtime's download UI ever appears.
            args.Cancel = true;
            args.Handled = true;
            DebugLog.Write("Blocked download request.");
        }

        private void CoreWebView2_PermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args)
        {
            // Autoplay is deliberately left at the WebView2 default so playback can
            // still start on its own. Every other permission is refused without a
            // prompt, because a prompt raised by an off-site page gives the user no
            // reliable way to tell who is asking.
            if (args.PermissionKind == CoreWebView2PermissionKind.Autoplay)
            {
                return;
            }

            args.State = CoreWebView2PermissionState.Deny;
            args.Handled = true;
            DebugLog.Write("Denied permission request: {0}", args.PermissionKind);
        }

        private void CoreWebView2_BasicAuthenticationRequested(
            CoreWebView2 sender,
            CoreWebView2BasicAuthenticationRequestedEventArgs args)
        {
            // YouTube Music never uses HTTP authentication, so such a prompt comes
            // from somewhere else. Cancelling fails the navigation, which the
            // existing NavigationCompleted error path already reports.
            args.Cancel = true;
            DebugLog.Write("Blocked HTTP authentication prompt.");
        }

        private static bool IsHttpsNavigation(Uri destination)
        {
            return string.Equals(destination.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPlainHttpNavigation(Uri destination)
        {
            return string.Equals(destination.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
        }

        private void BackButton_Click(object sender, RoutedEventArgs args)
        {
            if (_isInitialized && MusicWebView.CanGoBack)
            {
                MusicWebView.GoBack();
            }
        }

        private void ForwardButton_Click(object sender, RoutedEventArgs args)
        {
            if (_isInitialized && MusicWebView.CanGoForward)
            {
                MusicWebView.GoForward();
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs args)
        {
            if (!_isInitialized)
            {
                return;
            }

            RunUnlessItStopsMusic(
                "Refreshing reloads YouTube Music and stops the song that is playing.",
                RefreshButton,
                () =>
                {
                    if (_isInitialized)
                    {
                        MusicWebView.Reload();
                    }
                });
        }

        private async void QuickLinkMenuItem_Click(object sender, RoutedEventArgs args)
        {
            MenuFlyoutItem menuItem = sender as MenuFlyoutItem;
            QuickLink link = QuickLinks.Find(menuItem == null ? null : menuItem.Tag as string);
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (link == null || !_isInitialized || core == null)
            {
                return;
            }

            CancelQuickLinkFallback();
            string source = core.Source;
            if (MusicOrigin.IsMusicOrigin(source))
            {
                try
                {
                    // In-page navigation, the same request YouTube Music's own
                    // menu makes, keeps the current song playing.
                    string result = await core.ExecuteScriptAsync(link.BuildInPageNavigationScript());
                    if (result == "true" && !_resourcesReleased)
                    {
                        if (!link.IsShowing(source))
                        {
                            _pendingQuickLink = link;
                            _quickLinkSourceAtDispatch = source;
                            _quickLinkFallbackTimer.Start();
                        }

                        return;
                    }
                }
                catch (Exception exception)
                {
                    DebugLog.Write("In-page navigation failed: {0}", exception.HResult);
                }
            }

            if (!_resourcesReleased)
            {
                NavigateToQuickLink(link);
            }
        }

        private void QuickLinkFallbackTimer_Tick(object sender, object args)
        {
            QuickLink link = _pendingQuickLink;
            string sourceAtDispatch = _quickLinkSourceAtDispatch;
            CancelQuickLinkFallback();
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (link == null || _resourcesReleased || !_isInitialized || core == null ||
                !string.Equals(core.Source, sourceAtDispatch, StringComparison.Ordinal))
            {
                return;
            }

            DebugLog.Write("In-page navigation to {0} did not happen; offering a full navigation.", link.Tag);
            NavigateToQuickLink(link, sourceAtDispatch);
        }

        private void CancelQuickLinkFallback()
        {
            _quickLinkFallbackTimer.Stop();
            _pendingQuickLink = null;
            _quickLinkSourceAtDispatch = null;
        }

        // sourceAtDispatch is set for the fallback after an in-page attempt: the
        // full navigation then only happens if the page is still where it was.
        private void NavigateToQuickLink(QuickLink link, string sourceAtDispatch = null)
        {
            bool asked = RunUnlessItStopsMusic(
                "Opening " + link.Name + " needs a full page load, which stops the song that is playing.",
                HomeButton,
                () =>
                {
                    CoreWebView2 core = MusicWebView.CoreWebView2;
                    if (!_isInitialized || core == null ||
                        (sourceAtDispatch != null && !string.Equals(core.Source, sourceAtDispatch, StringComparison.Ordinal)))
                    {
                        return;
                    }

                    core.Navigate(link.FallbackUri.AbsoluteUri);
                });
            if (asked && sourceAtDispatch != null)
            {
                _quickLinkConfirmationSource = sourceAtDispatch;
            }
        }

        // Runs an action that replaces the page. While music is playing it asks
        // first, because a new page always ends the current song. Returns true
        // when it opened the confirmation instead of running the action.
        private bool RunUnlessItStopsMusic(string message, FrameworkElement anchor, Action action)
        {
            if (_lastReportedPlaybackActive != true)
            {
                action();
                return false;
            }

            if (_pendingStopMusicAction != null && StopMusicFlyout.IsOpen)
            {
                // One question at a time. The open confirmation keeps the action
                // and the message it was opened with; this request is dropped,
                // which leaves the music playing. A stale action whose flyout
                // never opened is simply replaced below.
                return false;
            }

            if (Toolbar.Visibility != Visibility.Visible)
            {
                // The anchor buttons live on the toolbar. With it hidden (only a
                // delayed quick-link fallback can get here) there is nowhere to
                // ask, so do nothing: the music keeps playing.
                return false;
            }

            _pendingStopMusicAction = action;
            _quickLinkConfirmationSource = null;
            StopMusicMessage.Text = message;
            try
            {
                StopMusicFlyout.ShowAt(anchor);
                return true;
            }
            catch (Exception exception)
            {
                // A flyout cannot open on an element that is not in the visual
                // tree. Doing nothing is the safe outcome: the music keeps playing.
                _pendingStopMusicAction = null;
                DebugLog.Write("Could not show the stop-music confirmation: {0}", exception.HResult);
                return false;
            }
        }

        private void StopMusicConfirmButton_Click(object sender, RoutedEventArgs args)
        {
            Action action = _pendingStopMusicAction;
            _pendingStopMusicAction = null;
            _quickLinkConfirmationSource = null;
            StopMusicFlyout.Hide();
            if (action != null && !_resourcesReleased)
            {
                action();
            }
        }

        private void StopMusicCancelButton_Click(object sender, RoutedEventArgs args)
        {
            _pendingStopMusicAction = null;
            _quickLinkConfirmationSource = null;
            StopMusicFlyout.Hide();
        }

        private void StopMusicFlyout_Closed(object sender, object args)
        {
            // Light dismiss (Escape, clicking elsewhere) counts as "keep playing".
            _pendingStopMusicAction = null;
            _quickLinkConfirmationSource = null;
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs args)
        {
            ErrorOverlay.Visibility = Visibility.Collapsed;
            ShowLoadingState();

            if (!_isInitialized || MusicWebView.CoreWebView2 == null)
            {
                _initializationStarted = false;
                await InitializeWebViewAsync();
                return;
            }

            try
            {
                if (MusicWebView.Source == null)
                {
                    MusicWebView.Source = YouTubeMusicHome;
                }
                else
                {
                    MusicWebView.Reload();
                }
            }
            catch (Exception exception)
            {
                DebugLog.Write("WebView2 retry failed: {0}", exception);
                _isInitialized = false;
                _initializationStarted = false;
                await InitializeWebViewAsync();
            }
        }

        private void HideToolbarButton_Click(object sender, RoutedEventArgs args)
        {
            Toolbar.Visibility = Visibility.Collapsed;
            ToolbarRow.Height = new GridLength(0);
            ShowToolbarButton.Visibility = Visibility.Visible;
        }

        private void ShowToolbarButton_Click(object sender, RoutedEventArgs args)
        {
            ToolbarRow.Height = new GridLength(36);
            Toolbar.Visibility = Visibility.Visible;
            ShowToolbarButton.Visibility = Visibility.Collapsed;
        }

        private async void SizeMenuItem_Click(object sender, RoutedEventArgs args)
        {
            if (_gameBarWidget == null)
            {
                return;
            }

            MenuFlyoutItem menuItem = sender as MenuFlyoutItem;
            string requestedPreset = menuItem == null ? null : menuItem.Tag as string;
            Size requestedSize;

            switch (requestedPreset)
            {
                case "phone":
                    // 464x1000 is approximately the modern iPhone 19.5:9 portrait ratio
                    // while remaining inside Game Bar's Compact mode width limits.
                    requestedSize = new Size(464, 1000);
                    break;
                case "portrait":
                    requestedSize = new Size(600, 900);
                    break;
                case "square":
                    requestedSize = new Size(900, 900);
                    break;
                default:
                    return;
            }

            try
            {
                bool resized = await _gameBarWidget.TryResizeWindowAsync(requestedSize);
                DebugLog.Write(
                    "Preset resize requested: {0:0}x{1:0}, accepted={2}",
                    requestedSize.Width,
                    requestedSize.Height,
                    resized);
            }
            catch (Exception exception)
            {
                DebugLog.Write("Preset resize request failed: {0}", exception);
            }
        }

        private void UserAgentMenuItem_Click(object sender, RoutedEventArgs args)
        {
            ToggleMenuFlyoutItem menuItem = sender as ToggleMenuFlyoutItem;
            string requestedMode = menuItem == null ? null : menuItem.Tag as string;

            if (requestedMode != MobileUserAgentPreference && requestedMode != DesktopUserAgentPreference)
            {
                return;
            }

            bool requestedMobileMode = requestedMode == MobileUserAgentPreference;
            if (requestedMobileMode == _useMobileUserAgent)
            {
                // A toggle item flips its own check mark when clicked; put it back.
                UpdateUserAgentMenuState();
                return;
            }

            if (!_isInitialized || MusicWebView.CoreWebView2 == null)
            {
                // Nothing loaded yet, so nothing can stop: just remember the choice.
                SetUserAgentMode(requestedMobileMode);
                return;
            }

            // Until the user decides, the menus keep showing the current layout.
            UpdateUserAgentMenuState();
            FrameworkElement anchor = UserAgentButton.Visibility == Visibility.Visible
                ? (FrameworkElement)UserAgentButton
                : MoreButton;
            RunUnlessItStopsMusic(
                "Switching the layout reloads YouTube Music and stops the song that is playing.",
                anchor,
                () =>
                {
                    SetUserAgentMode(requestedMobileMode);
                    if (_isInitialized && MusicWebView.CoreWebView2 != null)
                    {
                        ApplyUserAgent(MusicWebView.CoreWebView2);
                        SetNavigationBusy(true);
                        MusicWebView.Reload();
                    }
                });
        }

        private void SetUserAgentMode(bool useMobileUserAgent)
        {
            _useMobileUserAgent = useMobileUserAgent;
            UpdateUserAgentMenuState();
            SaveUserAgentPreference();
        }

        private async void ZoomOutButton_Click(object sender, RoutedEventArgs args)
        {
            int currentIndex = FindClosestZoomIndex(_zoomPercentage);
            if (currentIndex > 0)
            {
                await ApplyZoomAsync(ZoomPercentages[currentIndex - 1]);
            }
        }

        private async void ZoomResetButton_Click(object sender, RoutedEventArgs args)
        {
            await ApplyZoomAsync(100);
        }

        private async void ZoomInButton_Click(object sender, RoutedEventArgs args)
        {
            int currentIndex = FindClosestZoomIndex(_zoomPercentage);
            if (currentIndex < ZoomPercentages.Length - 1)
            {
                await ApplyZoomAsync(ZoomPercentages[currentIndex + 1]);
            }
        }

        private async void CopySelectionMenuItem_Click(object sender, RoutedEventArgs args)
        {
            await CopySelectionToClipboardAsync();
        }

        private async void PasteMenuItem_Click(object sender, RoutedEventArgs args)
        {
            await PasteClipboardIntoPageAsync();
        }

        private async System.Threading.Tasks.Task CopySelectionToClipboardAsync()
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (!_isInitialized || core == null)
            {
                return;
            }

            try
            {
                string selection = DecodeScriptString(await core.ExecuteScriptAsync(ReadSelectionScript));
                if (string.IsNullOrEmpty(selection))
                {
                    DebugLog.Write("Copy requested with nothing selected.");
                    return;
                }

                DataPackage package = new DataPackage();
                package.RequestedOperation = DataPackageOperation.Copy;
                package.SetText(selection);
                Clipboard.SetContent(package);
                DebugLog.Write("Copied {0} characters from the page selection.", selection.Length);
            }
            catch (Exception exception)
            {
                DebugLog.Write("Copy failed: {0}", exception);
            }
        }

        private async System.Threading.Tasks.Task PasteClipboardIntoPageAsync()
        {
            CoreWebView2 core = MusicWebView.CoreWebView2;
            if (!_isInitialized || core == null)
            {
                return;
            }

            string text;
            try
            {
                DataPackageView clipboard = Clipboard.GetContent();
                if (!clipboard.Contains(StandardDataFormats.Text))
                {
                    DebugLog.Write("Paste requested but the clipboard holds no text.");
                    return;
                }

                text = await clipboard.GetTextAsync();
            }
            catch (Exception exception)
            {
                // Windows can refuse clipboard reads to a window it does not treat
                // as foreground, which a Game Bar overlay is not always considered.
                DebugLog.Write("Clipboard could not be read: {0}", exception);
                return;
            }

            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                // Input.insertText types the text into whatever element currently has
                // focus. It is driven from the host on an explicit user action, so the
                // clipboard is never exposed to page script and no host object or
                // clipboard permission has to be granted to the site to make it work.
                string payload = "{\"text\":" + JsonValue.CreateStringValue(text).Stringify() + "}";
                await core.CallDevToolsProtocolMethodAsync("Input.insertText", payload);
                DebugLog.Write("Pasted {0} characters into the focused element.", text.Length);
            }
            catch (Exception exception)
            {
                DebugLog.Write("Paste failed: {0}", exception);
            }
        }

        private static string DecodeScriptString(string encoded)
        {
            // ExecuteScriptAsync returns its result as JSON, so a plain string comes
            // back quoted and escaped rather than as the raw text.
            JsonValue value;
            if (string.IsNullOrEmpty(encoded) ||
                !JsonValue.TryParse(encoded, out value) ||
                value.ValueType != JsonValueType.String)
            {
                return null;
            }

            return value.GetString();
        }

        private void SetNavigationBusy(bool isBusy)
        {
            ToolbarProgressRing.IsActive = isBusy;
            ToolbarProgressRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateNavigationButtons()
        {
            BackButton.IsEnabled = _isInitialized && MusicWebView.CanGoBack;
            ForwardButton.IsEnabled = _isInitialized && MusicWebView.CanGoForward;
            RefreshButton.IsEnabled = _isInitialized;
        }

        private void ShowLoadingState()
        {
            ErrorOverlay.Visibility = Visibility.Collapsed;
            if (!_hasCompletedInitialNavigation)
            {
                LoadingOverlay.Visibility = Visibility.Visible;
            }
        }

        private void ShowError(string title, string message)
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            ErrorTitle.Text = title;
            ErrorMessage.Text = message;
            ErrorOverlay.Visibility = Visibility.Visible;
        }

        private void SubscribeToWidgetEvents()
        {
            if (_gameBarWidget == null || _widgetEventsSubscribed)
            {
                return;
            }

            _gameBarWidget.VisibleChanged += GameBarWidget_VisibleChanged;
            _gameBarWidget.PinnedChanged += GameBarWidget_PinnedChanged;
            _gameBarWidget.WindowBoundsChanged += GameBarWidget_WindowBoundsChanged;
            _gameBarWidget.GameBarDisplayModeChanged += GameBarWidget_DisplayModeChanged;
            _gameBarWidget.CompactModeEnabledChanged += GameBarWidget_CompactModeEnabledChanged;
            _widgetEventsSubscribed = true;
            ConfigureWidgetSizing(_gameBarWidget);
        }

        private void UnsubscribeFromWidgetEvents()
        {
            if (_gameBarWidget == null || !_widgetEventsSubscribed)
            {
                return;
            }

            try
            {
                _gameBarWidget.VisibleChanged -= GameBarWidget_VisibleChanged;
                _gameBarWidget.PinnedChanged -= GameBarWidget_PinnedChanged;
                _gameBarWidget.WindowBoundsChanged -= GameBarWidget_WindowBoundsChanged;
                _gameBarWidget.GameBarDisplayModeChanged -= GameBarWidget_DisplayModeChanged;
                _gameBarWidget.CompactModeEnabledChanged -= GameBarWidget_CompactModeEnabledChanged;
            }
            catch (Exception exception)
            {
                // Game Bar runs in another process. If it has already gone away,
                // cleanup must still reach the WebView2 shutdown below.
                DebugLog.Write("Could not unsubscribe Game Bar events: {0}", exception);
            }
            finally
            {
                _widgetEventsSubscribed = false;
            }
        }

        private void DetachCoreWebViewEvents()
        {
            CoreWebView2 core = _configuredCore;
            _configuredCore = null;
            if (core == null)
            {
                return;
            }

            try
            {
                core.NewWindowRequested -= CoreWebView2_NewWindowRequested;
                core.IsDocumentPlayingAudioChanged -= CoreWebView2_IsDocumentPlayingAudioChanged;
                core.IsMutedChanged -= CoreWebView2_IsMutedChanged;
                core.WebMessageReceived -= CoreWebView2_WebMessageReceived;
                core.SourceChanged -= CoreWebView2_SourceChanged;
                core.ServerCertificateErrorDetected -= CoreWebView2_ServerCertificateErrorDetected;
                core.DownloadStarting -= CoreWebView2_DownloadStarting;
                core.PermissionRequested -= CoreWebView2_PermissionRequested;
                core.BasicAuthenticationRequested -= CoreWebView2_BasicAuthenticationRequested;
            }
            catch (Exception exception)
            {
                // A core whose browser process exited can reject calls. It no
                // longer raises events either, so there is nothing left to undo.
                DebugLog.Write("Could not detach CoreWebView2 events: {0}", exception);
            }
        }

        private bool IsWidgetVisible()
        {
            XboxGameBarWidget widget = _gameBarWidget;
            if (widget == null)
            {
                return true;
            }

            try
            {
                return widget.Visible;
            }
            catch (Exception exception)
            {
                // Game Bar is a separate process that can restart. Treat an
                // unreadable state as visible: that keeps the normal memory target
                // rather than letting a timer or browser callback crash the widget.
                PlaybackDiagnostics.Write("widget-state-read-failed; hr=" + exception.HResult);
                return true;
            }
        }

        internal void ReleaseResources(string reason)
        {
            if (_resourcesReleased)
            {
                return;
            }

            _resourcesReleased = true;
            DebugLog.Write("Releasing widget resources after {0}.", reason);
            PlaybackDiagnostics.Write("widget-resources-released");
            _playbackPolicy.Reset();
            UpdatePlaybackActivity();
            _playbackIdleTimer.Tick -= PlaybackIdleTimer_Tick;
            _nowPlayingTimer.Stop();
            _nowPlayingTimer.Tick -= NowPlayingTimer_Tick;
            _pendingNowPlayingTitle = null;
            _notificationManager = null;
            CancelQuickLinkFallback();
            _quickLinkFallbackTimer.Tick -= QuickLinkFallbackTimer_Tick;
            _pendingStopMusicAction = null;
            _quickLinkConfirmationSource = null;

            Loaded -= MainWidget_Loaded;
            UnsubscribeFromWidgetEvents();
            DetachCoreWebViewEvents();

            MusicWebView.CoreProcessFailed -= MusicWebView_CoreProcessFailed;
            MusicWebView.CoreWebView2Initialized -= MusicWebView_CoreWebView2Initialized;
            MusicWebView.NavigationCompleted -= MusicWebView_NavigationCompleted;
            MusicWebView.NavigationStarting -= MusicWebView_NavigationStarting;

            try
            {
                // The widget has genuinely closed or navigated away at this point,
                // so releasing Chromium here cannot interrupt a merely hidden song.
                MusicWebView.Close();
            }
            catch (Exception exception)
            {
                DebugLog.Write("Could not close WebView2 cleanly: {0}", exception);
            }

            _currentMemoryUsageTargetLevel = null;
            _zoomDocumentScriptId = null;
            _gameBarWidget = null;
            _isInitialized = false;
        }

        private void ConfigureWidgetSizing(XboxGameBarWidget widget)
        {
            bool compactMode = widget.CompactModeEnabled;

            // Reassert these runtime values whenever Game Bar changes modes. Compact
            // mode can rebuild its chrome and otherwise lose the manifest defaults.
            widget.HorizontalResizeSupported = true;
            widget.VerticalResizeSupported = true;
            widget.MinWindowSize = compactMode ? CompactMinWindowSize : DesktopMinWindowSize;
            widget.MaxWindowSize = compactMode ? CompactMaxWindowSize : DesktopMaxWindowSize;
            DebugLog.Write(
                "Widget sizing configured: compact={0}, min={1:0}x{2:0}, max={3:0}x{4:0}, horizontal=true, vertical=true",
                compactMode,
                widget.MinWindowSize.Width,
                widget.MinWindowSize.Height,
                widget.MaxWindowSize.Width,
                widget.MaxWindowSize.Height);
        }

        private void GameBarWidget_VisibleChanged(XboxGameBarWidget sender, object args)
        {
            RefreshPlaybackFromGameBar();
        }

        private async void RefreshPlaybackFromGameBar()
        {
            try
            {
                // Game Bar callbacks need not arrive on the WebView's UI thread.
                await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
                {
                    // CoreDispatcher does not hand exceptions from this callback
                    // back to the awaiting caller; one that escapes here would end
                    // the whole widget process, so catch it inside the callback.
                    try
                    {
                        if (_resourcesReleased || _gameBarWidget == null)
                        {
                            return;
                        }
                        PlaybackDiagnostics.Write("widget-visible=" + IsWidgetVisible());
                        UpdatePlaybackActivity();
                        EnsureWebViewAudioOutputEnabled(MusicWebView.CoreWebView2, "Game Bar state change");
                        RequestPlaybackState();
                    }
                    catch (Exception exception)
                    {
                        PlaybackDiagnostics.Write("widget-state-refresh-failed; hr=" + exception.HResult);
                    }
                });
            }
            catch (Exception exception)
            {
                PlaybackDiagnostics.Write("widget-state-refresh-failed; hr=" + exception.HResult);
            }
        }

        private void GameBarWidget_PinnedChanged(XboxGameBarWidget sender, object args)
        {
            DebugLog.Write("Game Bar pin state changed: pinned={0}", sender.Pinned);
        }

        private void GameBarWidget_WindowBoundsChanged(XboxGameBarWidget sender, object args)
        {
            DebugLog.Write(
                "Game Bar widget bounds changed: {0:0}x{1:0}",
                sender.WindowBounds.Width,
                sender.WindowBounds.Height);
        }

        private void GameBarWidget_DisplayModeChanged(XboxGameBarWidget sender, object args)
        {
            RefreshPlaybackFromGameBar();
        }

        private async void GameBarWidget_CompactModeEnabledChanged(XboxGameBarWidget sender, object args)
        {
            try
            {
                await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
                {
                    // Catch inside the callback: see RefreshPlaybackFromGameBar.
                    try
                    {
                        if (!_resourcesReleased)
                        {
                            ConfigureWidgetSizing(sender);
                        }
                    }
                    catch (Exception exception)
                    {
                        PlaybackDiagnostics.Write("widget-sizing-failed; hr=" + exception.HResult);
                    }
                });
            }
            catch (Exception exception)
            {
                PlaybackDiagnostics.Write("widget-sizing-failed; hr=" + exception.HResult);
            }
        }
    }
}

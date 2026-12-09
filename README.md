# YouTube Music Game Bar

YouTube Music Game Bar is a genuine Xbox Game Bar UWP widget. It hosts the official [YouTube Music](https://music.youtube.com/) website in the WinUI 2 `Microsoft.UI.Xaml.Controls.WebView2` control; it does not use an unofficial YouTube API, scrape the site, or imitate Game Bar with an always-on-top desktop window.

## Architecture

- C# UWP XAML application packaged as AppX/MSIX
- Xbox Game Bar app extension: `microsoft.gameBarUIExtension`
- Widget ID: `YouTubeMusicWidget`
- `Microsoft.Gaming.XboxGameBar` activation through `ms-gamebarwidget`
- WinUI 2 WebView2 using the persistent default UWP user-data folder
- Persistent Mobile/Desktop user-agent selector; Mobile Android/Edge presentation is the default
- Scrollbars are visually hidden on every embedded page while scrolling itself remains enabled for mouse, touch, keyboard, and controller input
- Compact browser-style webpage zoom control with remembered levels from 50% through 200% and a one-click 100% reset
- One WebView instance for the widget lifetime, so resizing, pin changes, and focus changes do not deliberately reload the site
- WebView2 requests its low-memory target only while hidden and idle; visible, playing and buffering sessions use the normal target
- One Windows media session, owned by WebView2/YouTube Music, with the actual song, artwork and media-key controls; no separate generic host card
- Background-media capability plus a playback-scoped `XboxGameBarWidgetActivity` to keep Game Bar running during long listening sessions, including while its overlay is hidden
- Compact native Back, Forward, Refresh, and Go to (Home, Explore, Library, Liked music) toolbar that can be collapsed
- An optional Game Bar notification with the song and artist when a new track starts while Game Bar is closed
- Only the `internetClient` and `backgroundMediaPlayback` capabilities
- A registered Start-menu identity lets Windows label the system media card correctly; selecting it forwards directly to the Game Bar widget

The manifest's package-level proxy/stub registrations follow `Microsoft.Gaming.XboxGameBar` 7.3.2607010 metadata. The package readme incorrectly assigns `IXboxGameBarWidgetNotificationHost` the same interface ID as `IXboxGameBarWidgetHost10`; this project uses the distinct `6F68D392-E4A9-46F7-A024-5275BC2FE7BA` ID embedded in the package's private WinMD, avoiding deployment error `0x8007000D`.

## NuGet packages

| Package | Version |
| --- | ---: |
| `Microsoft.Gaming.XboxGameBar` | `7.3.2607010` |
| `Microsoft.UI.Xaml` | `2.8.7` |
| `Microsoft.Web.WebView2` | `1.0.4078.44` |
| `Microsoft.NETCore.UniversalWindowsPlatform` | `6.2.14` |

## Requirements

- Windows 11, or Windows 10 version 2004 (build 19041) or later
- Xbox Game Bar installed, updated, and enabled
- Microsoft Edge WebView2 Evergreen Runtime
- Visual Studio 2022 (17.10+) or a later version such as Visual Studio 2026
- In Visual Studio Installer, **WinUI application development** with **Universal Windows Platform tools** selected
- Windows 11 SDK 10.0.22621.0
- Developer Mode enabled in Windows when loose-file deploying

Microsoft's current documentation identifies UWP XAML as the Game Bar widget architecture and WinUI 2.8 as the stable WinUI release for UWP. Useful references:

- [Xbox Game Bar SDK](https://learn.microsoft.com/en-us/gaming/game-bar/)
- [Game Bar app activation](https://learn.microsoft.com/en-us/gaming/game-bar/guide/app-activation)
- [Get started with WinUI 2 for UWP](https://learn.microsoft.com/en-us/windows/uwp/get-started/winui2/getting-started)
- [Get started with WebView2 in WinUI 2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/get-started/winui2)
- [WebView2 user-data folders](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder)

## Build

### Visual Studio

1. Open `YouTubeMusicGameBar.sln`.
2. Select `Debug` and `x64` (or the architecture matching the target PC).
3. Restore NuGet packages when prompted.
4. Build > Build Solution.

### Command line

Run from a normal PowerShell prompt:

```powershell
.\scripts\Build.ps1 -Configuration Debug -Platform x64
```

The helper first checks for Visual Studio, the UWP XAML targets, and Windows SDK 10.0.22621.0, then restores and builds with Visual Studio MSBuild. `dotnet build` alone is not the supported build path for this traditional UWP XAML project.

For the optimized everyday build, use:

```powershell
.\scripts\Build.ps1 -Configuration Release -Platform x64
```

`Release` enables compiler optimisation and the .NET Native toolchain. Use `Debug` only while diagnosing a problem in Visual Studio.

## Branding assets

The master transparent logo is `Artwork\YouTubeMusicLogo.png`. Package tiles and both Game Bar icon variants are generated with a small transparent safe margin by running:

```powershell
.\scripts\Generate-LogoAssets.ps1
```

Pass `-Source` to use a replacement square PNG. The script regenerates the package tiles, Game Bar icons, and Windows shell target-size/unplated icon family with high-quality alpha-aware scaling. The shell variants ensure surfaces such as the taskbar and audio controls do not retain a fallback icon.

## Deploy and debug

1. In Windows Settings, enable **Developer Mode**.
2. Open the solution in Visual Studio and set the project as the startup project.
3. Select an architecture matching the machine, normally `x64`.
4. Right-click the project and select **Deploy**. This registers the app extension without opening a normal app window.
5. For Game Bar debugging, open project Properties > Debug and set **Launch application** to **No**.
6. Press F5, then press Win+G and open the widget. Visual Studio attaches when Game Bar activates it.

For a sideloadable package, right-click the project and choose **Publish/Store > Create App Packages**, select sideloading, choose the required architectures, and let Visual Studio create/sign the package. On the target machine, trust the generated certificate if needed, then run the generated `Add-AppDevPackage.ps1` as instructed by Visual Studio.

## Make an installer package

Game Bar widgets use Windows package registration, so the distributable format is an MSIX package rather than a traditional portable EXE.

1. Open `YouTubeMusicGameBar.sln` in Visual Studio.
2. Select **Release** and **x64** in the top toolbar.
3. In Solution Explorer, right-click the **YouTubeMusicGameBar project** (not the solution).
4. Select **Publish** (or **Store**) > **Create App Packages**.
5. Choose **Sideloading** when Visual Studio asks how the package will be distributed.
6. Select **Release** and **x64**. Add ARM64 only when preparing a package for an ARM-based Windows PC.
7. Create or select a signing certificate when prompted. For a private test package, Visual Studio can create a self-signed certificate whose publisher matches the manifest.
8. Select **Create**. Visual Studio writes the result under `YouTubeMusicGameBar\AppPackages`.

To install it on another PC, copy the complete generated version folder, including its `Dependencies` directory. Trust the included public certificate if Windows requests it, then right-click `Add-AppDevPackage.ps1` and select **Run with PowerShell**. Keep the certificate's private key private; recipients only need its public `.cer` certificate.

The normal build helper also emits a test MSIX. Project signing is enabled (`AppxPackageSigningEnabled`), and the certificate is selected by the `PackageCertificateThumbprint` pinned in `YouTubeMusicGameBar.csproj`, which resolves against a certificate installed on the build machine. That thumbprint refers to a local self-signed development certificate, and the matching `.pfx` is git-ignored, so a fresh clone will not reproduce a signed build until you create your own certificate and update the thumbprint. Visual Studio's **Create App Packages** wizard does this for you.

## Why there is no truly portable version

An Xbox Game Bar widget cannot run as a standalone EXE copied from a ZIP. Game Bar discovers it through the installed package manifest and app-extension registration. The closest equivalent is copying the generated MSIX folder to another PC and running its installation script; Windows still registers and installs the widget for that user.

The package also registers a **YouTube Music Game Bar** Start-menu entry. Windows uses that identity to show the app name instead of **Unknown app** in its media panel. Selecting the Start entry forwards to the real Game Bar widget; it does not open a second desktop player.

All package, shell and Game Bar logos are generated from the same transparent master artwork. The Windows media card's song artwork is supplied by YouTube Music through WebView2; the app no longer creates a second card with a generic logo.

## Playback fixes in 1.6.2.0

- Removed the duplicate generic Windows media card. WebView2 remains the sole owner of song metadata and Windows play/pause/previous/next handling.
- Added a strongly held Game Bar playback activity with no fixed playback timeout. It is released 30 seconds after playback becomes inactive, or immediately on document replacement or widget cleanup. That grace period covers normal playlist transitions without keeping an idle widget awake indefinitely.
- Track playback intent using an origin-checked, top-frame-only media-event bridge. Buffering, silence and player mute do not count as pausing; the bridge does not change the site's media session or force playback to resume.
- Keep the normal WebView2 memory target during playback, even with the overlay hidden. Idle hidden pages still request the low-memory target.
- Resynchronize playback state and host mute on app resume. Record bounded, local lifecycle diagnostics in Release builds.

The activity follows Microsoft's [Game Bar activity API](https://learn.microsoft.com/en-us/xbox/game-bar/api/xgb-widgetactivity), which supports long-running background widget scenarios. It is not a system-wide power setting and cannot prevent PC sleep, forced process termination, network loss or YouTube's own restrictions.

### Verify playback changes

Run `scripts\Test-Playback.ps1` from PowerShell (Node.js is required for the JavaScript checks). This tests the production lifetime state machine with simulated multi-hour sessions and playlist transitions, and the event bridge with a simulated DOM. It does **not** substitute for a real Game Bar soak test.

After installing the Release package, close and reopen the widget to remove the old process and its media cards. With no other YouTube Music browser tabs playing:

1. Start music. Check that Windows shows exactly one card from this app, with the current song and artwork.
2. Check Windows play/pause and previous/next. Dismiss Game Bar with Win+G; audio must remain audible.
3. Leave a playlist playing for at least 90 minutes with Game Bar hidden, including several track transitions. Then reopen it and check that the controls still respond.
4. Pause for over 30 seconds, then resume. Close/reopen the widget and test again in compact mode.
5. If a failure occurs, note its time and save `playback-diagnostics.log` and `crash-diagnostics.log` (and their `.previous.log` files if present) from `%LOCALAPPDATA%\Packages\<package-family-name>\LocalState`. Logs contain only timestamps, lifecycle/playback flags, process-failure enums, Chromium process names and error codes; crash entries add the exception type and code call stack. They never contain songs, URLs, exception messages, credentials or cookies. Each rotates at approximately 64 KiB, with one previous file retained.

## Reliability fixes in 1.6.4.0

- After the WebView2 browser process exits, **Try again** now sets up the replacement browser completely: its certificate, download, permission and popup rules, playback bridge and document scripts. Previously a replacement browser could run without those rules.
- Errors inside Game Bar visibility, compact-mode and resume callbacks are now caught and logged instead of being able to end the widget process. Reading Game Bar's visibility no longer crashes if Game Bar has restarted.
- Unhandled exceptions that reach the widget's UI thread are now written to `crash-diagnostics.log`, so most unexpected stops leave a trace. Native crashes and exceptions on background threads can still end the widget without an entry, so an empty log does not rule out a crash.
- The error screen now appears only when the browser, the page renderer or the page itself stops working. GPU, audio/utility and iframe process restarts, which the runtime recovers from by itself, are logged without covering a working player.

## Changes in 1.6.5.0

- **Now-playing notification.** When a new song starts while Game Bar is closed, a Game Bar notification shows its title, artist and cover. It appears once per song, after the song has played for two seconds, so skipping through several songs shows only the one you stay on. It never appears while the widget is on screen (open or pinned), and never for ads. Turn it off with Game Bar's own notification setting for this widget; Windows quiet hours and Game Bar's full-screen setting also apply.
- **Go to menu.** The Home button now opens a menu with Home, Explore, Library and Liked music. These pages open inside the current YouTube Music page, the way its own menu does, so the song keeps playing.
- **No accidental music stops.** Refresh and the Mobile/Desktop layout switch have to reload the page, which ends the song. While music is playing they now ask first (**Keep playing** or **Reload anyway**). A Go to page that cannot open in place falls back to a normal page load and asks the same way.

## Changes in 1.6.4.1

- Removed the Remote Media Control artwork export that 1.6.3.0 added from that separate project. The widget no longer runs a script in the page every five seconds or rewrites `LocalState\remote-artwork.json`, and it deletes any leftover `remote-artwork.json`/`.tmp` snapshot on start. Remote Media Control falls back to the normal Windows thumbnail.
- The toolbar adapts to narrow widgets. Below 480 epx the Size, UA, Zoom and Clipboard buttons fold into one **More** (…) menu with the same commands, and the site label shrinks first, so no button is cut off at the 240 epx minimum width. At the very narrowest sizes only the off-site warning icon (or the loading ring) remains of the site label.
- Mobile mode now reports the Chrome/Edge version of the installed WebView2 runtime instead of a fixed, ageing one. If that version cannot be read, the previous built-in value is used.
- New automated tests cover the Mobile user-agent builder and the `music.youtube.com` site check. `scripts\Test-Playback.ps1` runs them.

## Open in Xbox Game Bar

1. Ensure deployment succeeded and Xbox Game Bar is current.
2. Press Win+G.
3. Open **Widget Menu**.
4. Select **YouTube Music**.
5. Move, resize, or pin the widget using Game Bar's normal controls.

The initial size is 900 x 900. Desktop mode supports 240 x 300 through 1600 x 1000. In Compact mode the widget reapplies horizontal and vertical resizing with Game Bar's recommended 464-to-900 epx width range. The toolbar's **Size** menu includes a near-19.5:9 phone portrait preset, a general portrait preset, and a 900 x 900 square preset.

## Test checklist

1. **Registration:** Deploy, press Win+G, and verify YouTube Music is in Widget Menu.
2. **Website:** Open it and verify `https://music.youtube.com/` appears inside the widget.
3. **Audio:** Play a song, dismiss Game Bar with Win+G, and verify it remains audible while playing the game. Reopen Game Bar and verify playback stayed in sync.
4. **Resize:** Resize repeatedly; the page and current playback should remain loaded.
5. **Pin:** Pin the widget, close the main overlay, and verify standard Game Bar pinned behavior.
6. **Session:** Sign in where permitted, close the widget, reopen it, and verify cookies/site preferences persist.
7. **Navigation:** Test Search, every Go to entry (Home, Explore, Library, Liked music), albums, artists, playlists, and playback. With a song playing, Go to should keep it playing, and Refresh or a layout switch should ask before stopping it.
8. **Notification:** Play a playlist, close Game Bar and skip to the next song. One notification with the song and artist should appear after about two seconds. None should appear with Game Bar open, with the widget pinned, or during ads.
9. **Authentication:** Test Google sign-in. If Google rejects the embedded browser, the widget reports the failed sign-in and does not attempt a bypass.

## Security and privacy behavior

- Only encrypted `https:` navigation is permitted. Plain `http:` top-level navigation and popup requests are cancelled with an in-widget warning. This check applies to top-level navigation; HTTP subresources inside an HTTPS page are stopped by Chromium's own mixed-content blocking.
- HTTPS host navigation is left to YouTube/Google so required Google-owned supporting domains are not broken by a brittle host allowlist. Because any HTTPS host is therefore reachable, the toolbar states which one you are on: it reads **YouTube Music** only while the WebView is on `music.youtube.com`, and otherwise switches to a warning-coloured label showing the actual host. Internationalised hosts are shown in punycode so a look-alike domain cannot impersonate the real one.
- No URI is ever forwarded to another Windows application. `mailto:`, `tel:`, `intent:`, and every other non-HTTPS protocol are ignored, so page content cannot launch a mail client, dialer, or store handler.
- New HTTPS windows are redirected into the one existing WebView, and only when the popup came from a real click or keypress. A popup opened by script alone is discarded.
- TLS validation remains enabled and untouched, and a certificate error cannot be clicked through: an invalid certificate cancels the navigation rather than showing the runtime's "continue anyway" interstitial.
- Downloads are refused. The widget has no need to save files, so downloads are cancelled before the runtime's download UI appears.
- Permission requests (clipboard read, notifications, and similar) are denied without prompting. Autoplay is left at the runtime default so playback still works. Microphone, camera, and location are additionally impossible because the package never declares those capabilities.
- Native script dialogs are disabled, so a page cannot raise an `alert()`, `confirm()`, or `prompt()` box, and HTTP authentication prompts are cancelled.
- The **Go to** menu runs one fixed script in the top `music.youtube.com` page, which asks YouTube Music's own router to open Home, Explore, Library or Liked music in place. The destinations are a fixed list in the app; nothing from the page chooses them, and the fallback full navigation only goes to those `https://music.youtube.com` addresses.
- The toolbar's clipboard commands run in the host, not the page. Copy reads the current selection; paste inserts the clipboard text into the focused element through the DevTools protocol. Both act only when you choose the menu item, so page script is never granted clipboard access and no host object is exposed to make them work.
- Host objects are disabled. Fixed document-start style helpers hide scrollbar artwork and apply the user-selected page zoom. A narrow playback observer reads media-element state only on `https://music.youtube.com` in the top frame and sends a boolean to the host; both the message source and current page origin are validated. When a song starts playing, the same observer sends the title, artist and cover address that the page already gives Windows' media controls, for the now-playing notification. The host cleans and length-limits that text, passes the cover to Game Bar only if it is an HTTPS address on YouTube's and Google's image hosts (`*.ytimg.com`, `*.googleusercontent.com`, `*.ggpht.com`), keeps it in memory only and never writes it to disk or a log.
- The app does not read or log cookies, passwords, headers, tokens, or the browser profile. The only page data it reads are the text you select when you choose **Copy selection**, the playing/paused state of media elements, and the current song's title, artist and cover address for the now-playing notification.
- The default UWP WebView2 user-data folder is retained to preserve allowed cookies, local storage, and preferences.
- The **UA** menu selects Mobile or Desktop presentation and remembers the choice. Mobile reports an Android/Edge user-agent built from the installed WebView2 runtime's own Chrome/Edge major version (with a built-in fallback if that version cannot be read); Desktop restores WebView2's genuine default user-agent. Neither mode is used to bypass a Google sign-in rejection.

## Troubleshooting

### Widget is missing

- Confirm Visual Studio reported **Deploy succeeded**, not merely Build succeeded.
- Close any existing widget instance before redeploying.
- Update Xbox Game Bar in Microsoft Store, then reopen it.
- Confirm the package is installed with `Get-AppxPackage YouTubeMusicGameBar`.
- If the manifest was edited, ensure `microsoft.gameBarUIExtension` and `YouTubeMusicWidget` are unchanged.

### Manifest registration or deployment fails

- Match the selected architecture to the machine.
- Install UWP tools and Windows SDK 10.0.22621.0 through Visual Studio Installer.
- Enable Developer Mode.
- If sideloading, install/trust the package signing certificate for the current user.
- Uninstall an older package only if its publisher identity conflicts, then deploy again.

### WebView2 Runtime error or blank WebView

- Install or repair the [WebView2 Evergreen Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/).
- Update Microsoft Edge and Windows.
- Check firewalls, VPNs, DNS filters, enterprise policy, and Controlled Folder Access.
- Verify `https://music.youtube.com/` works in a normal Edge session.
- In a Debug build, inspect Visual Studio Output for lines prefixed `[YouTube Music Game Bar]`.

### Network failure

The widget shows WebView2's navigation status and offers Try again. It does not weaken certificate checks. Confirm the device clock, proxy, DNS, and internet connectivity.

### Google authentication limitation

Google controls whether an account may sign in through an embedded browser. WebView2 has a separate app profile, so it does not automatically share an existing Edge login. If Google blocks the flow, there is no supported application-side workaround; use the widget signed out or retry if Google later permits the flow. This project intentionally does not export cookies, intercept credentials, or alter Google's authentication flow.

Mobile mode overrides the browser user-agent to request YouTube Music's mobile web presentation; Desktop mode uses WebView2's genuine default value. The mobile override can change or break Google's web UI without notice and might make embedded Google sign-in less reliable. It is not a supported way to obtain the native Android YouTube Music application, and the widget does not attempt additional spoofing if authentication is refused.

Only sign in to a package that you built from this reviewed source (or obtained from a publisher you trust). A WebView host is technically capable of being modified to inspect web content or browser data. This implementation reads only the narrow page data listed under **Security and privacy behavior** and never reads cookies, credentials, tokens or the browser profile. The persistent WebView2 profile stores Google session cookies and other site data in the app's per-user UWP data folder so the session can survive widget restarts.

### Ctrl+C and Ctrl+V do nothing in the page

Xbox Game Bar's overlay can intercept accelerator keys before they reach the hosted
browser, so the page never sees the keystroke. This is a hosting-layer behaviour, not
something the widget can switch off.

Use the toolbar's clipboard button (**Copy selection** / **Paste into the page**)
instead. It does not rely on the keystroke arriving: the host reads or writes the
Windows clipboard itself and inserts the text into the focused element, which is
particularly useful for pasting a password from a password manager during sign-in.

If Windows refuses the clipboard read, the paste is abandoned silently. Windows can
deny clipboard access to a window it does not treat as foreground, and a Game Bar
overlay is not always considered one. Bring the Game Bar overlay fully to the front
and try again.

### Audio stops

- Check the Windows volume mixer for the widget process.
- Confirm the widget has not been explicitly closed with its close command. Dismissing Game Bar with Win+G is supported; closing the widget ends its WebView and playback.
- Confirm Windows media controls show one card from **YouTube Music Game Bar**, with the current song. The old generic **YouTube Music** card should no longer be present after restarting the updated widget.
- Check the local playback diagnostics for `playback-activity-started`, `app-suspending`, `browser-process-failed` or a change to `page-playback-active=False` around the failure, and `crash-diagnostics.log` for an `unhandled-exception` entry at that time. A successful build alone cannot confirm the long-session fix on your machine.
- Check YouTube Music's own playback state and account restrictions.
- Game Bar, Windows power management, games with exclusive audio modes, and YouTube policies can affect background playback independently of this app.

## Known limitations

- Google may disallow sign-in from the embedded WebView2 environment at any time.
- The WebView2 profile is app-specific and is not the user's normal Microsoft Edge profile.
- Popup-based flows are kept in the same view to prevent uncontrolled windows; a site flow that strictly requires a separate popup may not work.
- Playback availability, ads, DRM, account entitlements, regional restrictions, and YouTube Premium behavior remain controlled by YouTube.
- Full interaction with pinned widgets follows Xbox Game Bar's focus and click-through rules.

# YouTube Music Game Bar — detailed LLM handoff

## Update — 9 December 2026

Read this first; it supersedes conflicting facts in the snapshot below.

- **New location:** the project moved to `D:\Users\vigne\Documents\Project\YTM Game Bar`. Paths and links in this document have been updated to match.
- **Git:** `master` (fast-forwarded from `release/1.6.3`) has the new commits. `b2b850e` committed all previously uncommitted/untracked 1.6.2/1.6.3 work; `91d91e7` is version 1.6.4.0; `4fdb970` holds the 1.6.4.1 changes, followed by the 1.6.4.1 version bump. All are **local only**: not pushed and not merged to `master`.
- **1.6.4.0 (commit `91d91e7`):** after a browser-process crash, the replacement browser gets its full per-core event/script setup again; exceptions inside `CoreDispatcher.RunAsync` callbacks are caught and logged; reads of Game Bar's `Visible` property are guarded; Release builds write unhandled exceptions synchronously to `crash-diagnostics.log`; the error overlay is limited to browser exit, renderer exit and an unresponsive renderer.
- **1.6.4.1 (commit `4fdb970` plus the version bump):**
  - an adaptive toolbar: below 480 epx the Size, UA, Zoom and Clipboard buttons fold into one "More" (…) menu with the same commands, and the origin label shrinks, so nothing is clipped at the 240 epx minimum width;
  - the Mobile user agent is built from the installed WebView2 runtime's own Chrome/Edge major version (Android `EdgA` form, reduced `major.0.0.0` versions) instead of a hard-coded Chrome 151 string, falling back to the old string if the version cannot be read;
  - new pure C# tests for the user-agent builder and the `music.youtube.com` origin check, run by `scripts\Test-Playback.ps1`.
- **Status:** the user installed and tried the early 1.6.4.0 build (crash fixes only) and reported it works fine. Because later builds reused the 1.6.4.0 number, the final build is versioned 1.6.4.1 so Windows installs it as an update; 1.6.4.1 is built (Release x64, 0 warnings, valid signature) but not yet installed or tested in Game Bar.
- **Origin of the artwork export (resolves the unknown noted in sections 1 and 9):** Remote Media Control is the user's separate project (`D:\Users\vigne\Documents\Project\RemoteMediaControl`), a phone/tablet web remote for whatever is playing on the PC, built on Windows media sessions through a .NET `media-bridge`. On 12 September 2026 an AI agent working in that project wrote `RemoteArtwork.js` and `RemoteArtworkExport.cs`, kept copies and an `Apply-Companion.ps1` script in its `integrations\ytm-game-bar` folder, applied them to this widget, and built/installed it as 1.6.3.0.
  - Its `media-bridge\CompanionArtwork.cs` reads this widget's `LocalState\remote-artwork.json` (package family `YouTubeMusicGameBar_y786xz6mygkst`), accepts it only if `updatedAt` is under 30 seconds old and title/artist match the current Windows media session, re-checks the artwork hostname allowlist, and downloads the image (2 s timeout, 8 MiB cap) to show full-size album art instead of Chromium's ~150 px Windows thumbnail. Without the file it falls back to that thumbnail.
  - This widget never used the export itself. **The user decided to remove it, and it was removed in 1.6.4.1:** `RemoteArtwork.js`, `RemoteArtworkExport.cs` and their project entries are gone, and the widget deletes any leftover `remote-artwork.json`/`.tmp` on start. Remote Media Control keeps its own consumer code (not changed; it is a separate project) and falls back to the Windows thumbnail. Sections 9 and 13F below describe the export as it was in 1.6.3.0.
- **1.6.5.0 (requested by the user after 1.6.4.1; the user chose these two from a list of ideas and explicitly declined hotkeys, a sleep timer and a volume slider):**
  - **Now-playing notification:** `PlaybackState.js` posts `{type:'ytm-now-playing', title, artist, artwork}` on the media `playing` event (plus one 1.5 s delayed re-read), once per track, never while `.html5-video-player.ad-showing` exists (verified in a browser: ads publish Media Session metadata too). `MainWidget` dedupes with `NowPlayingTracker`, waits 2 s (`_nowPlayingTimer`) so skipping produces one notification, skips if the widget is visible, honours `XboxGameBarWidgetNotificationManager.Setting`, and retries without artwork if `TryShowAsync` returns `Error`. Artwork is passed by URI only if HTTPS on `*.ytimg.com`, `*.googleusercontent.com` or `*.ggpht.com`. Nothing is written to disk; the per-track result goes to `DebugLog` only.
  - **Go to menu and reload guard:** the Home button is now a menu (`QuickLinks.cs`: Home `FEmusic_home`, Explore `FEmusic_explore`, Library `FEmusic_library_landing`, Liked music `VLLM`). It dispatches YouTube Music's own `yt-navigate` event on `ytmusic-app` via `ExecuteScriptAsync`, which was verified in a browser in both Desktop and Mobile layouts to change pages in the same document with the same media element still playing. If `SourceChanged` does not follow within 5 s (the address only changes once the page data arrives, measured 0.15-1 s), it falls back to a full navigation; a confirmation raised by that fallback is withdrawn if the in-page switch lands late, and its action re-checks the address before navigating. Only one stop-music confirmation is open at a time. Refresh, the layout switch and that fallback call `RunUnlessItStopsMusic`, which shows the `StopMusicFlyout` confirmation while `_lastReportedPlaybackActive == true`.
  - Tests: `tests\NowPlayingTrackerTests.cs`, `tests\QuickLinksTests.cs`, and five new cases in `tests\playback-state.test.cjs`.
  - **Not yet verified in Game Bar:** whether the notification shows over games, whether Game Bar loads the remote cover, and the in-widget behaviour of Go to.
- Everything below this section is the earlier 1.6.3.0 snapshot, kept for history.

Prepared: 9 December 2026. User-facing timezone: Asia/Calcutta (IST, UTC+05:30). Application diagnostic timestamps are UTC.

This is a factual handoff, not a new instruction to implement every suggestion below. The request that produced this file was to write a thorough, detailed, unbiased Markdown handoff. The application was inspected and existing tests were rerun; application source was not changed, rebuilt, redeployed, or installed as part of preparing this document.

## 1. Read this first

The project is a real Windows Xbox Game Bar widget that embeds the official YouTube Music website in a WinUI 2 WebView2 control. It is not Electron, a replacement music service, or a WinUI 3 desktop window positioned over a game.

The whole project is located at:

```text
D:\Users\vigne\Documents\Project\YTM Game Bar
```

Open [YouTubeMusicGameBar.sln](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar.sln>) in Visual Studio.

Most important current facts:

- The working source declares **1.6.3.0**, not 1.6.2.0. Both the manifest and assembly versions agree. *(Superseded: the source now declares 1.6.4.1; see the update at the top.)*
- Windows reports **1.6.3.0 installed** for the current user.
- A signed x64 1.6.3.0 MSIX already exists locally. Its signature was valid when checked for this handoff.
- There are substantial **uncommitted and untracked application changes**. A clone of the current Git commit alone will not contain the current implementation. *(Superseded: this work was committed in `b2b850e` on `release/1.6.3`; see the update at the top.)*
- The last implementation described in the visible conversation was 1.6.2.0, addressing duplicate Windows media cards and long-session playback problems. The working tree now additionally contains a 1.6.3.0 original-artwork export for a separate application called Remote Media Control. Its originating request and implementation discussion are not present in the supplied conversation.
- The playback tests pass, but they are state-machine and mocked-DOM tests. They are not proof of real Windows media-session behavior, audio output, or an hour-long Game Bar session.
- The original cause of the reported hour-long stoppage was **not established conclusively**. The keep-alive/memory changes are implemented mitigations, not a proven diagnosis.
- Current diagnostic logs exist and contain actual playback/lifecycle activity. They were sampled, not subjected to a complete incident investigation.

Do not use old chat statements such as “the installed app has not been updated” as current facts. That was true at the end of the earlier 1.6.2.0 implementation turn, but the installed-version query now shows 1.6.3.0.

## 2. Evidence, confidence, and scope

Use the following distinctions when continuing:

| Evidence category | Meaning in this handoff |
| --- | --- |
| Verified now | Read directly from the working tree, queried from Windows, or checked by a command during this handoff. |
| Historical evidence | Present in the supplied conversation or earlier tool results; not necessarily still true. |
| Intended behavior | What the implementation is designed to do; not automatically end-to-end verified. |
| Open question / candidate risk | A reason to investigate, not a confirmed defect or instruction to change the code. |

Verified during this handoff:

- Repository location, branch, HEAD, working-tree status, source versions, package references, important implementation paths, and existing package inventory.
- Installed application identity/version through a read-only `Get-AppxPackage` query. The restricted shell initially returned access denied; a separately approved read-only query succeeded.
- `scripts\Test-Playback.ps1`: **211 C# assertions passed and 9 JavaScript tests passed**.
- `scripts\Test-Environment.ps1`: Visual Studio MSBuild, UWP XAML targets, and Windows SDK 10.0.22621.0 were found.
- `git diff --check`: no whitespace errors reported; Git emitted LF-to-CRLF normalization warnings.
- Existing 1.6.3.0 MSIX signature: **Valid**.
- Both packaged JavaScript assets, `PlaybackState.js` and `RemoteArtwork.js`, exactly match their current working-tree contents.
- Current and rotated playback log files are present under the package's LocalState directory.

Not verified during this handoff:

- A fresh full compile of 1.6.3.0 from the present tree.
- A reproducible match between all current C# source and the existing installed/package binaries. Matching packaged JS and version numbers alone does not establish that.
- A visual count of the Windows media cards after the latest update.
- Audible background playback, a 90-minute soak test, media keys, compact-mode interaction, Google sign-in, or sleep/wake behavior.
- The separate Remote Media Control consumer or its claimed validation/fallback behavior.
- A complete security audit, accessibility audit, performance benchmark, or review of every SDK private-interface registration.

No user-confirmed outcome for the duplicate-card/long-session fixes appears after the earlier implementation response in the supplied conversation.

## 3. User intent and requirements

### 3.1 Core product requirements

The original user brief is available at [pasted-text.txt](<C:/Users/vigne/.codex/attachments/ceb714f8-9175-4a70-b50f-59f3db978330/pasted-text.txt>). It is historical task context, not a new command to rebuild the project from scratch.

The principal requirements were:

- Press Win+G, open a YouTube Music widget from the Game Bar menu, and use the real site at `https://music.youtube.com/`.
- Use a genuine Game Bar app extension, C#, UWP/XAML, the Game Bar SDK, WinUI 2 WebView2, and MSIX/AppX packaging.
- Support movement, pinning, horizontal/vertical resizing, and normal Game Bar interaction over games.
- Keep one WebView instance alive across resizing, focus changes, and overlay visibility changes.
- Preserve normal permitted browser cookies, local storage, login state, and preferences across widget restarts.
- Provide a compact, collapsible native toolbar and useful loading/error UI.
- Avoid unnecessary capabilities and preserve TLS/browser security.
- Do not bypass Google authentication, DRM, ads, YouTube Premium restrictions, or other service controls.
- Do not export session cookies, intercept credentials, download music, replace the site with an unofficial API, or create a fake always-on-top Game Bar window.

### 3.2 Later preferences that supersede early suggestions

- **HTTPS-only navigation:** the user explicitly requested blocking plain HTTP rather than merely defaulting to HTTPS.
- **Mobile presentation:** the user explicitly approved a mobile user-agent override, later requested a Mobile/Desktop selector, and wanted tall phone-like window presets.
- **Size:** the later explicit launch/default request is **900 × 900**. The original brief's suggested 900 × 650 is obsolete.
- **Landscape presets:** the user asked to replace the landscape choices with a 900 × 900 choice. Current presets retain two portrait options and one square option.
- **Compact mode:** resizing must remain available in Game Bar compact mode.
- **Branding:** all app logos should have transparent backgrounds, including shell/audio-related icon variants. Do not replace transparency with white padding.
- **Scrollbars:** hide their visual artwork but retain scrolling, including controller input.
- **Zoom:** provide a tiny browser-like zoom control alongside the other controls.
- **Audio:** music must remain audible when Game Bar is dismissed while the user plays a game, and must not stop after a long listening session.
- **Windows media UI:** there should not be a duplicate generic “YouTube Music” session alongside the actual song/artwork session.
- **Performance:** the user asked about RAM/CPU/GPU optimization, initially requested an explanation before changes, and later authorized the discussed optimizations. The exact old numbered list is not fully recoverable from the visible user messages; do not invent what “0.1, 2, 3, E, and 4” meant.
- **Distribution:** the user wanted help producing an installer or portable version. The implemented route is a registered MSIX package; the project is not a portable unregistered EXE.

### 3.3 Communication preferences supported by the conversation

The user has requested both very simple explanations and concise patch notes. They have also asked for practical Visual Studio guidance, such as where Release is selected. Use plain language and exact steps when discussing installation or development tools. Do not assume they want long technical explanations in every chat response just because this handoff is intentionally detailed.

They explicitly asked for this handoff to be unbiased. Separate implementation intent from proof, acknowledge regressions and uncertainty, and do not defend earlier choices solely because a previous assistant made them.

## 4. Repository and working-tree state

Verified branch: `master`.

Verified HEAD:

```text
09261fc5bdc11e26a9899bd196867d2ed1c82dcf
```

Recent commit subjects, newest first:

```text
09261fc conflict
4934998 Harden WebView2 hosting and add clipboard commands
76a62f2 Update README.md
282e8bb Initial Git commit
```

The subject `conflict` is just a commit message. No conclusion about an unresolved merge should be drawn from that name alone.

At the start of this handoff, before this file was added, `git status --short` showed:

```text
 M README.md
 M YouTubeMusicGameBar/App.xaml.cs
 M YouTubeMusicGameBar/MainWidget.xaml.cs
 M YouTubeMusicGameBar/Package.appxmanifest
 M YouTubeMusicGameBar/Properties/AssemblyInfo.cs
 M YouTubeMusicGameBar/YouTubeMusicGameBar.csproj
?? YouTubeMusicGameBar/PlaybackActivityPolicy.cs
?? YouTubeMusicGameBar/PlaybackDiagnostics.cs
?? YouTubeMusicGameBar/PlaybackState.js
?? YouTubeMusicGameBar/RemoteArtwork.js
?? YouTubeMusicGameBar/RemoteArtworkExport.cs
?? scripts/Test-Playback.ps1
?? tests/
```

This handoff adds `LLM_HANDOFF.md` to that state. Nothing was staged or committed for this documentation request.

Important implications:

- Preserve all pre-existing changes. Their presence is not permission to discard, rewrite, or commit them.
- The 1.6.2.0 playback fixes and 1.6.3.0 artwork integration live in the working tree rather than a clean release commit.
- The project explicitly lists C# and JS inputs in its old-style project file. Omitting an untracked input when transferring/committing the project can break builds or silently omit functionality.
- A Git-only archive of HEAD is not a complete handoff of the current application.
- Build output, Visual Studio state, certificates, and some packaging artifacts are ignored. A fresh clone will need local tooling/signing setup.
- No applicable `AGENTS.md` was found in the scanned workspace or checked ancestor locations during this handoff. Recheck if instructions are added later.

## 5. Source map and where to start reading

All links below point into the current local workspace. Adjust the root if the repository is moved to another computer.

| File | Role |
| --- | --- |
| [README.md](<D:/Users/vigne/Documents/Project/YTM Game Bar/README.md>) | Build/install instructions, feature descriptions, testing checklist, security claims, known limitations. Some statements need qualification; see section 13. |
| [YouTubeMusicGameBar.sln](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar.sln>) | Visual Studio solution. |
| [YouTubeMusicGameBar.csproj](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/YouTubeMusicGameBar.csproj>) | Traditional UWP project, explicit source/content items, NuGet references, Release/.NET Native and signing configuration. |
| [Package.appxmanifest](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/Package.appxmanifest>) | Package identity, version, capabilities, app-list identity, widget extension, default dimensions, private proxy/stub registrations. |
| [App.xaml](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/App.xaml>) | Dark theme and `XamlControlsResources` for WinUI 2. |
| [App.xaml.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/App.xaml.cs>) | Game Bar activation, normal Start-menu forwarding, window close, suspend/resume/lifecycle handling. |
| [MainWidget.xaml](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/MainWidget.xaml>) | Toolbar, origin indicator, size/UA/zoom/clipboard menus, WebView2, loading/error overlays. |
| [MainWidget.xaml.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/MainWidget.xaml.cs>) | Main host logic: browser setup, navigation/security, playback activity, memory target, toolbar, resizing, cleanup. Approximately 1,300 lines. |
| [PlaybackState.js](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/PlaybackState.js>) | Document-start playback-state observer, restricted to the top-level YouTube Music origin. |
| [PlaybackActivityPolicy.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/PlaybackActivityPolicy.cs>) | Platform-independent playback lifetime/grace-period state machine. |
| [PlaybackDiagnostics.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/PlaybackDiagnostics.cs>) | Bounded local Release-build lifecycle logs. |
| [RemoteArtwork.js](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/RemoteArtwork.js>) | Reads the site's Media Session metadata and selects an allowed artwork URL. Added in current 1.6.3.0 tree. |
| [RemoteArtworkExport.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/RemoteArtworkExport.cs>) | Five-second snapshot exporter for a separate Remote Media Control consumer. |
| [DebugLog.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/DebugLog.cs>) | `Conditional("DEBUG")` diagnostic output. Not the persistent Release log. |
| [ActivationErrorPage.xaml](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/ActivationErrorPage.xaml>) and [code-behind](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/ActivationErrorPage.xaml.cs>) | Simple activation-failure screen. |
| [AssemblyInfo.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/Properties/AssemblyInfo.cs>) | Assembly/file versions, currently 1.6.3.0. |
| [Default.rd.xml](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/Properties/Default.rd.xml>) | .NET Native runtime directives. |
| [Build.ps1](<D:/Users/vigne/Documents/Project/YTM Game Bar/scripts/Build.ps1>) | Environment check, Visual Studio MSBuild discovery, restore/build. |
| [Test-Environment.ps1](<D:/Users/vigne/Documents/Project/YTM Game Bar/scripts/Test-Environment.ps1>) | Checks tooling and the configured Windows SDK. |
| [Test-Playback.ps1](<D:/Users/vigne/Documents/Project/YTM Game Bar/scripts/Test-Playback.ps1>) | Runs the pure C# policy tests and Node-based JS tests. |
| [PlaybackActivityPolicyTests.cs](<D:/Users/vigne/Documents/Project/YTM Game Bar/tests/PlaybackActivityPolicyTests.cs>) | 211 policy assertions, including simulated long playback and 100 transitions. |
| [playback-state.test.cjs](<D:/Users/vigne/Documents/Project/YTM Game Bar/tests/playback-state.test.cjs>) | Nine tests using Node's VM and a lightweight mock DOM. |
| [Generate-LogoAssets.ps1](<D:/Users/vigne/Documents/Project/YTM Game Bar/scripts/Generate-LogoAssets.ps1>) | Generates alpha-aware PNG assets from the master artwork. |
| [YouTubeMusicLogo.png](<D:/Users/vigne/Documents/Project/YTM Game Bar/Artwork/YouTubeMusicLogo.png>) | Canonical logo master in the repository. |
| [Assets](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/Assets>) | Package/shell/media/Game Bar PNG variants. |
| [AppPackages](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/AppPackages>) | Existing generated packages, including multiple old versions. |

Useful `MainWidget.xaml.cs` anchors at handoff time, subject to line-number drift:

- `ConfigureCoreWebViewAsync`: approximately line 165.
- `CoreWebView2_WebMessageReceived`: approximately line 227.
- `UpdatePlaybackActivity`: approximately line 280.
- `UpdateWebViewMemoryUsageTarget`: approximately line 371.
- `MusicWebView_CoreProcessFailed`: approximately line 662.
- `RetryButton_Click`: approximately line 877.
- Clipboard methods: approximately lines 1025 and 1054.
- `ReleaseResources`: approximately line 1179.
- `ConfigureWidgetSizing`: approximately line 1235.
- `RefreshPlaybackFromGameBar`: approximately line 1259.

Prefer searching for these method names to depending on stored line numbers.

## 6. Build environment, package identity, and distribution

### 6.1 Current source configuration

| Setting | Value |
| --- | --- |
| Language | C#, `LangVersion` 7.3 |
| Project type | Traditional UWP XAML `AppContainerExe`, not SDK-style WinUI 3 |
| Default platform | x64 |
| Other defined platforms | x86, ARM64; not validated in this handoff |
| Target SDK | 10.0.22621.0 |
| Minimum OS target | 10.0.19041.0 |
| Release | Optimization enabled, .NET Native toolchain enabled |
| Package name | `YouTubeMusicGameBar` |
| Package publisher | `CN=superdextron` |
| Package version | `1.6.3.0` |
| Application ID | `App` |
| Widget extension ID | `YouTubeMusicWidget` |
| Extension name | `microsoft.gameBarUIExtension` |
| Widget type | `Standard` |
| Installed package family | `YouTubeMusicGameBar_y786xz6mygkst` |
| Declared capabilities | `internetClient`, `backgroundMediaPlayback` |
| Automatic package revision increment | Disabled |

NuGet versions are pinned in the project:

| Package | Version |
| --- | --- |
| Microsoft.Gaming.XboxGameBar | 7.3.2607010 |
| Microsoft.UI.Xaml | 2.8.7 |
| Microsoft.Web.WebView2 | 1.0.4078.44 |
| Microsoft.NETCore.UniversalWindowsPlatform | 6.2.14 |

These are the versions in this repository, not a claim that they are the newest releases as of the handoff date. Dependency upgrades require compatibility research and testing, especially for UWP WebView2 and Game Bar.

The local environment check found:

```text
C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe
```

The build helper prefers the sibling `amd64\MSBuild.exe` when available. README text mentions Visual Studio 2022 17.10 or later, while the installed path is the `18\Community` installation; do not assume the README's product-year label exactly describes the local installation.

Node was found at `C:\Program Files\nodejs\node.exe`, reporting v26.7.0. Node is used for tests, not shipped as an application dependency.

### 6.2 Commands

Run from a fresh PowerShell session:

```powershell
Set-Location -LiteralPath 'D:\Users\vigne\Documents\Project\YTM Game Bar'
.\scripts\Test-Environment.ps1
.\scripts\Test-Playback.ps1
.\scripts\Build.ps1 -Configuration Release -Platform x64
```

For a debugging build:

```powershell
.\scripts\Build.ps1 -Configuration Debug -Platform x64
```

Build helper behavior:

- Discovers MSBuild through `vswhere.exe`.
- Verifies UWP XAML targets and SDK 10.0.22621.0.
- Normalizes inherited `Path`/`PATH` entries because duplicate differently-cased environment keys previously caused Roslyn failures in automated shells. This changes the child shell's environment, not Windows' persisted system PATH.
- Runs MSBuild with `/restore /m`, selected configuration/platform, and `/p:UseSharedCompilation=false`.
- Throws on nonzero MSBuild exit status.

Do not replace this with `dotnet build` alone without checking support for the traditional UWP/XAML build chain.

The test helper compiles policy/test source together using PowerShell `Add-Type`. If repeatedly rerunning after editing the classes, use a fresh PowerShell process to avoid already-loaded type definitions. It invokes the single Node test file directly; the earlier `node --test` invocation failed in a restricted shell with `spawn EPERM` because it attempted a child process. Direct execution passed.

### 6.3 Signing and installation

The project currently enables package signing and references this certificate thumbprint:

```text
BB1F6ADEA11C4DCA1F6F60476E7CDCE0797A2614
```

This is a public certificate identifier, not a private key. The project lists a temporary-key `.pfx`; `.pfx` and `.cer` files are ignored by Git. Do not print, export, commit, or distribute a private signing key. A new machine may need its own matching signing configuration. Do not silently change publisher identity to get a build through: identity changes affect package family, updates, registration, and app data association.

The original publisher used earlier in development was different; the current user-owned publisher is `CN=superdextron`. Preserve the current identity unless the user intentionally requests a migration.

The verified installed location is:

```text
C:\Program Files\WindowsApps\YouTubeMusicGameBar_1.6.3.0_x64__y786xz6mygkst
```

Do not edit files under WindowsApps. Edit the project, build a new package, and update/deploy normally.

Current artifact:

[YouTubeMusicGameBar_1.6.3.0_x64.msix](<D:/Users/vigne/Documents/Project/YTM Game Bar/YouTubeMusicGameBar/AppPackages/YouTubeMusicGameBar_1.6.3.0_x64_Test/YouTubeMusicGameBar_1.6.3.0_x64.msix>)

Verified artifact properties:

```text
Size:      1,764,622 bytes
Signature: Valid, signature verified on this computer
Identity:  YouTubeMusicGameBar / CN=superdextron / 1.6.3.0
SHA-256:   7D65729E95F12455144245CBE97F3DB3AB5ED7D6F73373915430DBBB24EA811F
```

The hash identifies the existing artifact inspected for this handoff. A new build may produce a different hash even with the same declared version. Signature validity on this machine is not a guarantee another computer already trusts the certificate or has the required framework dependencies.

The previous 1.6.2.0 artifact and numerous earlier Debug/Release packages remain in AppPackages. Do not delete them as cleanup without a reason and appropriate authorization.

For a later functional update, normally increment the manifest and assembly versions together. Visual Studio's Create App Packages workflow produces a sideload package plus dependencies and installation helpers. Installing a package and building it are different operations. Game Bar discovers installed registration; Visual Studio does not have to remain open for everyday use.

The installed application cannot be converted to a true copy-and-run portable EXE without changing the product architecture. It depends on Windows package/app-extension registration.

## 7. Activation and browser lifetime

### 7.1 Application activation

`App.OnActivated`:

1. Accepts protocol activation for `ms-gamebarwidget` and casts to `XboxGameBarWidgetActivatedEventArgs`.
2. Verifies the requested extension ID is `YouTubeMusicWidget`.
3. For a non-launch/repeat activation, preserves the existing widget and WebView.
4. For launch activation, creates a Frame, sets it as the current window's content, creates `XboxGameBarWidget`, stores the UI dispatcher, and navigates to `MainWidget` with the widget as parameter.
5. Registers the window's close handler and activates the window.

`App.OnLaunched` handles the normal Start-menu entry by forwarding to:

```text
ms-gamebar:/activate/<package-family>_App_YouTubeMusicWidget
```

The manifest deliberately has `AppListEntry="default"`. Historically this was added to give Windows a recognizable application identity instead of “Unknown app” in the media UI, without opening a separate desktop player window. The code implements forwarding; this handoff did not retest its visual behavior.

### 7.2 Main widget initialization

- Constructor initializes controls, loads UA/zoom settings, and subscribes Loaded and the idle-grace timer.
- `OnNavigatedTo` receives the Game Bar widget and subscribes to its events.
- `InitializeWebViewAsync` guards concurrent initialization and disposed instances, calls `EnsureCoreWebView2Async`, configures the core, then navigates home.
- It deliberately retains the default UWP WebView2 user-data folder. No incognito/temporary folder or cookie-copying mechanism is configured.
- Configuration applies settings, registers the scrollbar/zoom/playback scripts, subscribes browser events, sets the memory target, updates the origin indicator, and starts the current artwork exporter.
- WebView resize uses the existing stretched XAML control; resizing or ordinary overlay visibility changes do not intentionally reload it.

### 7.3 Cleanup and resumption

- Window close and `OnNavigatedFrom` call `MainWidget.ReleaseResources`.
- Cleanup is guarded by `_resourcesReleased`, stops/disposes the artwork exporter, resets/completes playback activity, stops/unhooks the grace timer, unsubscribes widget/browser events, and closes WebView2.
- Overlay dismissal is not treated as widget closure. Do not move destructive cleanup into a visibility-change handler.
- `OnSuspending` preserves widget state and uses a deferral to finish a lifecycle log entry.
- `OnResuming` uses the stored UI dispatcher to request playback-state resynchronization, re-evaluate the activity, and clear host mute if needed.
- Game Bar visibility/display-mode callbacks dispatch the WebView-related work to the UI thread.
- Actual PC sleep, forced process termination, lost network, or a site-imposed pause is not defeated by this design.

## 8. Playback reporting and long-session changes

### 8.1 The reported symptoms

The user supplied screenshots of two Windows media cards attributed to the app:

1. A real current-song card with artist, album art, and previous/next controls.
2. A generic “YouTube Music” card with the app logo and disabled previous/next controls.

They also reported that the widget sometimes slept or stopped working after roughly an hour. A prior issue was music becoming inaudible when the Game Bar overlay disappeared, while becoming audible again when it was shown.

Historical screenshot files, if still present:

- `C:\Users\vigne\AppData\Local\Temp\codex-clipboard-b571ca93-86f6-4792-8636-9a570ea99e11.png`
- `C:\Users\vigne\AppData\Local\Temp\codex-clipboard-cb74ba9f-ba42-4eb5-b271-58980f032246.png`

These are temporary attachments, not permanent repository assets.

### 8.2 What the earlier code did

The old host created its own `SystemMediaTransportControls.GetForCurrentView()` session, enabled play/pause, assigned the fixed title “YouTube Music” and a logo thumbnail, and dispatched play/pause JavaScript into the page. Meanwhile, WebView2/the site created the real song session. That explains the two distinct cards in the screenshots and source.

The old host also derived its playback status from `IsDocumentPlayingAudio`, which measures audible output rather than playback intent. Silence, buffering, and muting can differ from a deliberate pause. Hidden widgets requested the low-memory target even during playback.

The manual media integration had previously been introduced as part of background-audio work. Removing it is therefore a behavior-sensitive change, not merely cosmetic deletion.

### 8.3 Current ownership of the Windows media session

The manual host SMTC creation, fixed metadata, and play/pause handlers were removed in the 1.6.2.0 changes. Current source leaves the Windows media-session metadata and controls to WebView2 and YouTube Music.

There is no new host song/artwork session and no browser feature flag disabling Chromium's media integration. The 1.6.3.0 artwork export also does not create a media session or replace the site's transport handlers.

This is intended to leave one app media card. Runtime behavior still needs actual verification, especially if other YouTube Music browser windows, old processes, or other media apps are also open.

### 8.4 Playback observer protocol

`PlaybackState.js` runs at document creation but only installs when:

```javascript
window.top === window && location.origin === 'https://music.youtube.com'
```

It checks all top-document `video`/`audio` elements. Playback is considered active if any element satisfies:

```javascript
!media.paused && !media.ended && !media.error
```

It intentionally does not use volume, mute, readyState, or audible-output status as substitutes for intent. Thus buffering/silence can retain the activity while genuine pause/end/error can release it after grace.

The script:

- Captures play, playing, pause, ended, emptied, waiting, stalled, and error events on the document, allowing replacement media elements to be observed without wiring each element separately.
- Resynchronizes on DOMContentLoaded, visibilitychange, pageshow, and explicit host requests.
- Reports inactive on pagehide.
- Deduplicates unchanged states except for explicit synchronization events.
- Guards against duplicate installation using `window.__ytmPlaybackObserverInstalled`.
- Does not periodically poll and does not install a page-wide MutationObserver.
- Does not call `play()`, dismiss site dialogs, or automatically undo a user pause.

Page-to-host message:

```json
{"type":"ytm-playback-state","active":true}
```

Host-to-page synchronization string:

```text
ytm-request-playback-state
```

The host checks both the incoming message source and the current core source for HTTPS, the exact `music.youtube.com` hostname, and the default port. It rejects messages over 256 characters, malformed/non-object messages, incorrect message types, and non-boolean `active` values. It subscribes to the core's top-level WebMessageReceived event, not frame message events.

### 8.5 Playback lifetime policy

`PlaybackActivityPolicy` is a small pure C# class driven by elapsed time from a monotonic Stopwatch:

| State/event | Behavior |
| --- | --- |
| Never played | No keep-alive and no idle deadline. |
| Active report | Keep alive; clear any pending idle deadline. |
| First inactive report after playback | Set one deadline 30 seconds later. |
| Repeated inactive reports | Do not extend that deadline. |
| Active again within grace | Cancel deadline and continue the session. |
| Grace deadline reached | No longer keep alive. |
| Reset/close/new document/fatal browser or renderer exit | Clear playback policy immediately. |

While the policy says to keep alive, the host retains a strong reference to:

```csharp
new XboxGameBarWidgetActivity(_gameBarWidget, "YouTubeMusicPlayback")
```

It calls `Complete()` when the activity is no longer needed. A DispatcherTimer is used for the pending grace deadline, not as a periodic playback watchdog. Active sessions do not have a fixed one-hour or two-hour cutoff in this code.

The official API is intended for long-running Game Bar background scenarios. That does not establish that every possible playback stoppage is a Game Bar lifetime failure; see the uncertainty discussion below.

### 8.6 Memory policy and mute handling

Current WebView2 memory target:

| Visibility/playback condition | Requested target |
| --- | --- |
| Visible | Normal |
| Hidden, active or still in grace | Normal |
| Hidden and idle after grace | Low |

The setter is deduplicated and wrapped in exception handling for unsupported runtimes. `Low` is a memory-usage target, not a call to suspend the browser. There is no evidence from the reported incident proving that the old Low target caused the hour-long failure.

`EnsureWebViewAudioOutputEnabled` clears `CoreWebView2.IsMuted` on applicable events. Its intent is to counter host/overlay muting while leaving the site's player mute and Windows mixer volume alone. If a future feature intentionally uses `CoreWebView2.IsMuted`, this unconditional unmute policy will conflict with that feature and must be reconsidered.

Normal memory use while playing can be higher than the previous hidden-Low policy. No measured RAM/CPU/GPU improvement or regression is established by this handoff.

### 8.7 What remains uncertain about the long-session issue

No precise hour-long reproduction or confirmed root cause appears in the supplied conversation. Reasonable alternative explanations include host suspension, browser/renderer failure, site pause/error, buffering/network failure, power management, or audio-routing behavior. These are hypotheses, not established diagnoses.

An earlier unanswered question was whether simply reopening Game Bar restores playback, or whether the page/widget must be reloaded/reopened. That distinction remains useful if the user reports the problem again.

The current code does not implement an automatic reload loop or force a paused song to restart. That avoids resetting queues, interrupting intended pauses, or overriding service/user behavior merely because audio is temporarily silent.

## 9. Current 1.6.3.0 Remote Media Control artwork handoff

This feature is present in current source, README, project item lists, packaged JS, and installed version. Its original discussion is outside the supplied conversation. Preserve it as existing work; do not assume it was unwanted, and do not assume every README claim about its consumer was independently verified.

### 9.1 Producer behavior in this repository

`MainWidget.ConfigureCoreWebViewAsync` creates a `RemoteArtworkExport` instance. `ReleaseResources` disposes it.

`RemoteArtworkExport`:

- Holds the current `CoreWebView2` reference.
- Starts a UI DispatcherTimer with a five-second interval.
- Skips overlapping reads via `_reading` and stops future ticks when disposed.
- Checks that the current core source is HTTPS `music.youtube.com` on its default port.
- Loads `RemoteArtwork.js` from installed package content once, then caches the script text.
- Executes the script and accepts a JSON object result only if the returned string is at most 12,000 characters.
- Adds `updatedAt` as UTC Unix milliseconds.
- Writes `remote-artwork.tmp`, then renames/replaces it as `remote-artwork.json` in package-local LocalState. The implementation's intent is atomic publication of one current snapshot.
- Swallows exceptions to avoid disrupting playback.

`RemoteArtwork.js`:

- Returns null unless running in the top frame on the exact YouTube Music origin.
- Reads `navigator.mediaSession.metadata`.
- Requires a nonempty title and rejects a title that is just “YouTube Music”.
- Examines the metadata artwork array and chooses the allowed entry with the largest declared pixel area. It does not download/decode the image to measure its real resolution.
- Allows only HTTPS image URLs without credentials or a non-default port and with one of these exact hostnames:

```text
lh3.googleusercontent.com
lh3.ggpht.com
i.ytimg.com
img.youtube.com
```

- Returns only title, artist, and artworkUrl. The native exporter adds the timestamp.

Illustrative schema, not real listening data:

```json
{
  "title": "Example track",
  "artist": "Example artist",
  "artworkUrl": "https://i.ytimg.com/example.jpg",
  "updatedAt": 1796810000000
}
```

### 9.2 Integration boundary and privacy

The README says a corresponding Remote Media Control bridge validates source/title/artist/timestamp/image host before fetching the original image and falls back to Windows artwork when needed. That consumer is not in this workspace and was not inspected for this handoff. Do not claim its validation is proven based on the producer README alone.

Unlike the playback diagnostics, **remote-artwork.json intentionally contains listening metadata**: current/last exported title, artist, and artwork URL. This is not a credentials/cookie export, but it is still user data. Do not copy its actual contents into chat or a handoff unless relevant and requested.

The exporter in this repository does not itself fetch the artwork image. The external consumer is expected to do that. There is no network listener, authentication protocol, or separate-app source shown here.

Important observed limitations:

- This feature adds five-second polling and repeated file writes, even though the playback-state observer itself is event-driven.
- It can refresh an unchanged song snapshot every tick. That may be needed for consumer freshness checks; understand the consumer contract before introducing deduplication or longer intervals.
- It does not delete the last JSON snapshot on pause, navigation away, missing metadata, disposal, or an export error. Freshness and title/artist validation in the consumer are important.
- “Largest declared artwork” is not necessarily the actual largest available original image. Entries with absent/unparseable `sizes` receive area zero.
- The C# layer checks source, size, and JSON-object parsing but does not independently revalidate every expected field and hostname after script execution. Any external consumer must treat the file as untrusted input and enforce its own contract.
- Exceptions are swallowed with no dedicated exporter diagnostics, so failed exports may appear only as stale/missing data to the consumer.
- Dispose stops the timer, but already-started async work is not represented by a cancellation token. There are disposal checks around significant steps; shutdown races still deserve testing.
- No dedicated tests for this feature were found in the current tests directory.

These are review points, not instructions to remove or redesign the feature without understanding its use.

## 10. UI, preferences, and branding

### 10.1 Size and compact-mode behavior

Manifest initial size: **900 × 900**.

Runtime ranges:

| Mode | Minimum | Maximum |
| --- | --- | --- |
| Desktop Game Bar | 240 × 300 | 1600 × 1000 |
| Compact Game Bar | 464 × 300 | 900 × 1000 |

Both horizontal and vertical resize flags are explicitly reapplied when configuring sizing/compact mode.

Size menu:

- Phone portrait: 464 × 1000, roughly a modern tall-phone aspect ratio while fitting the chosen compact-mode limits.
- Portrait: 600 × 900.
- Square: 900 × 900.

The host uses `TryResizeWindowAsync` and logs acceptance/failure in Debug. These values are Game Bar/XAML sizing values, not a promise of exact physical-pixel content dimensions on every DPI setting/display. Game Bar may restore or constrain window geometry. The code does not force the square preset on every visibility change.

### 10.2 User agent

Preference key: `UserAgentMode` in `ApplicationData.Current.LocalSettings.Values`.

- Stored `desktop` selects the runtime's original/default UA.
- Mobile is the default otherwise, including settings-read failure.
- Mobile UA is currently hard-coded to an Android 10 / Chrome 151 / Edge Android 151-shaped string.
- Switching modes saves the preference and reloads the page if the mode changed.
- The portrait preset does not imply an iPhone/Safari user agent; the current mobile UA is Android-shaped.
- This is a presentation request, not an authentication workaround or an implementation of the native mobile app.

The hard-coded browser version can become stale. Do not assume it matches the installed WebView2 runtime or guarantees that YouTube will keep serving the same UI.

### 10.3 Zoom and scrollbar behavior

Preference key: `ZoomPercentage`.

Supported percentages:

```text
50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200
```

Default is 100%. Values are mapped to the closest supported level. The native percentage button exposes minus/reset/plus controls.

This uses a top-frame CSS `zoom` style applied at document start and immediately when changed. It is not a `CoreWebView2Controller.ZoomFactor` implementation, and may differ from full browser zoom in layout/accessibility behavior. Built-in zoom control is disabled in settings to avoid competing behavior. A prior implementation investigation found the necessary controller API was not exposed through this WinUI 2 host; recheck supported APIs before claiming that remains an immutable platform limitation.

Scrollbar CSS hides scrollbar artwork without setting overflow hidden. It applies broadly to elements and does not deliberately prevent wheel, touch, keyboard, or controller scrolling.

### 10.4 Toolbar and clipboard

- Dark native toolbar is 36 units high and can be collapsed/reopened.
- Back, Forward, Refresh, Home, current-origin label, Size, UA, Zoom, clipboard, and hide controls are present.
- A small overlay button restores the toolbar when hidden.
- Clipboard actions were added because Game Bar can intercept Ctrl+C/Ctrl+V.
- Copy explicitly reads the current input/textarea selection or window selection and writes it to the Windows clipboard.
- Paste explicitly reads Windows clipboard text and sends it through the DevTools protocol `Input.insertText` to the focused page element, with JSON escaping.
- Page-level clipboard permission remains denied; these are user-initiated host operations.
- Paste may fail when Windows does not consider the widget foreground. Failure is logged in Debug rather than bypassing OS permission checks.

Do not describe the host as technically incapable of reading page data: copy reads selected page text, the playback bridge reads media state, and the artwork exporter reads metadata. The relevant distinction is narrow, intentional access rather than general credential/session extraction.

### 10.5 Logos

The canonical source is the repository's `Artwork\YouTubeMusicLogo.png`. The originally supplied image was at `D:\Users\vigne\Pictures\Youtube-Music-Logo-PNG-Pic.png`; prefer the repository master for reproducible generation.

`Generate-LogoAssets.ps1` creates 32-bit ARGB PNGs, clears the destination to transparent, and uses high-quality scaling. The default fill ratio is 0.88. It generates:

- Base Square150x150, Square44x44, and StoreLogo.
- A 512 × 512 MediaThumbnail asset, with a smaller centered logo and transparent margins.
- Shell target-size variants, including unplated and light-unplated forms.
- Game Bar light/dark icon variants in the widget public-folder path.

The current WebView-owned song card uses site artwork, not the old generic MediaThumbnail assignment. That asset remains generated/packaged but its historical host-SMTC assignment was removed. Do not confuse opaque album artwork supplied by the site with an accidentally white-backed app logo.

The generator was read, not rerun, and every PNG's alpha channel was not re-audited during this handoff. Preserve the transparent-background user requirement.

## 11. Security and authentication boundaries

Implemented host behavior:

- Top-level navigation permits HTTPS; malformed, plain HTTP, and other schemes are cancelled.
- New-window requests are marked handled; only user-initiated HTTPS popups are redirected into the existing WebView. Non-user-initiated popups are refused.
- Page-origin protocol requests are not forwarded to external Windows handlers.
- Certificate-error handling selects Cancel; there is no host “continue anyway” bypass.
- Downloads are cancelled.
- Browser permission requests are denied except Autoplay, which is left at runtime default.
- Host objects are disabled.
- Native JavaScript alert/confirm/prompt UI is disabled.
- HTTP Basic Authentication requests are cancelled.
- DevTools UI is enabled in Debug and disabled in Release; explicit host DevTools-protocol clipboard insertion is still used.
- Only internetClient/backgroundMediaPlayback capabilities are declared. No microphone, camera, or broad-filesystem capability is added by these features.

Important qualifications:

- The navigation policy is **HTTPS-only, not a Google-domain allowlist**. Any HTTPS host can be reached if navigation leads there. This avoids brittle sign-in/domain restrictions but makes origin clarity important.
- The toolbar shows a warning-colored actual host for non-YouTube-Music origins, using punycode for internationalized domains. It is not a guarantee that a site is safe merely because it uses HTTPS.
- The toolbar can be hidden by the user; its origin indication is then also hidden. That is a usability/security tradeoff to consider if sign-in behavior is revisited.
- The custom navigation handler is not a blanket firewall for every subresource/request. It does not install a global WebResourceRequested filter. Chromium's normal mixed-content and transport behavior applies to subresources. Avoid claiming the app independently verifies every network request as HTTPS.
- The default WebView profile is app-specific and persistent. It is not the user's ordinary Edge profile. Do not inspect, export, reset, or delete its cookies/credentials as routine troubleshooting.
- Google decides whether embedded sign-in is allowed. The error handling presents a possible sign-in limitation on failed accounts.google.com navigation; it is not a complete semantic detector of every Google rejection page, some of which may load successfully.
- No code review can justify an unconditional “safe to log in” guarantee. A modified browser host could inspect content. Package provenance, trusted publisher, runtime updates, origin verification, and the actual source matter.
- The original brief's prohibition on credential interception remains important. The explicit clipboard commands can handle sensitive text chosen by the user; do not add background capture or log clipboard contents.
- The new artwork file changes the data-handling story: the app now intentionally writes current-track metadata locally. Do not repeat older blanket claims that it never reads or stores any page data.

## 12. Diagnostics and testing

### 12.1 Local data paths

Current package-local data root:

```text
C:\Users\vigne\AppData\Local\Packages\YouTubeMusicGameBar_y786xz6mygkst\LocalState
```

Known relevant children:

```text
EBWebView\                         Persistent WebView2 browser profile; sensitive.
playback-diagnostics.log            Current bounded lifecycle log.
playback-diagnostics.previous.log   One rotated prior log.
remote-artwork.json                 Current/last exported song/artwork metadata.
remote-artwork.tmp                  Temporary export file, possibly left after interruption.
```

Presence of a listed path can depend on whether its feature has run. The two playback log files were verified present. Browser-profile contents and actual artwork snapshot contents were not read for this handoff.

### 12.2 Persistent playback logs

`PlaybackDiagnostics` uses a SemaphoreSlim to serialize writes and a maximum of 16 pending writes. Further calls can be dropped rather than building an unbounded queue. It rotates at approximately 64 KiB, retains one previous log, and catches storage failures so logging does not interrupt playback. A file can slightly exceed the threshold by one entry before the next rotation.

Entries include:

```text
browser-ready; native WebView2 media session only
page-playback-active=True / False
playback-activity-started
playback-activity-completed
playback-activity-failed; hr=...
audio-audible=True / False
memory-target=Normal / Low
host-mute-cleared
widget-visible=True / False
app-entered-background
app-leaving-background
app-suspending
app-resuming
browser-process-failed; kind=...; reason=...
state-request-failed; hr=...
resume-refresh-failed; hr=...
widget-state-refresh-failed; hr=...
widget-resources-released
```

These logs are intended to avoid titles, artwork URLs, cookies, credentials, and exception message text. The separate artwork JSON is not subject to that no-song-metadata claim.

A tail sample during this handoff showed overlay visibility transitions, audible-output transitions, and a short inactive-to-active playback-state transition. That supports the narrow conclusion that the logging/playback bridge has been exercised. It does not prove audio was audible to the user or that a controlled long-session test passed. Duplicate `widget-visible` entries can arise because both visibility and display-mode callbacks call the same helper; duplicate lines alone do not prove a leaked handler.

`DebugLog` writes to Visual Studio Output only in DEBUG builds. Its call sites sometimes include full exceptions or origin/host information. Do not assume it has the same strictly bounded schema as the Release playback log.

### 12.3 Automated coverage

C# policy tests check:

- Initial idle behavior.
- Immediate keep-alive on play.
- Simulated two-hour and 48-hour active periods.
- Grace period and exact expiry.
- Repeated inactive reports not extending grace.
- Resumption after expiry and cancellation of pending release.
- 100 simulated playlist transitions.
- Reset/close during active playback and during grace.

JavaScript tests check:

- Initial idle/play/pause reporting.
- Buffering, mute, zero volume, and visibility behavior.
- Replacement media elements and multiple elements.
- Error then recovery.
- Event deduplication and explicit host query.
- Pagehide/pageshow synchronization.
- Ignoring non-media-element events.
- Exclusion of other origins, HTTP, non-default ports, and child frames.
- Duplicate installation and not modifying the mock Media Session metadata.

Limitations of those tests:

- They do not instantiate XboxGameBarWidgetActivity, WebView2, a real browser DOM, UWP dispatcher/timers, SMTC, or Windows audio output.
- The 48-hour result is a time-input assertion, not 48 hours of actual execution.
- They do not test the C# WebMessageReceived JSON/origin boundary directly.
- They do not exercise real YouTube DOM/shadow-root changes, real navigation/process-failure orderings, or media element detach behavior.
- They do not cover RemoteArtworkExport/RemoteArtwork.js, signing/install flows, clipboard, logos, UI layout, or Google sign-in.

### 12.4 Recommended real-world validation before asserting resolution

This is a proposed checklist, not a claim these checks have run:

1. Record installed package version, Windows version, Game Bar version, WebView2 Runtime version, compact/desktop mode, pin state, and whether a debugger is attached.
2. Use a Release build without Visual Studio debugging attached when checking background lifetime; debugging can change lifecycle behavior.
3. Close old widget instances and distinguish other browser/player sessions before counting Windows media cards. Do not kill unrelated browser processes.
4. Start a song. Verify exactly one card from this app with the actual title/artist/artwork.
5. Test Windows/media-key play, pause, previous, and next; verify the command affects the intended player once.
6. Dismiss Game Bar with Win+G. Verify audio remains audible while playing a game, both pinned and unpinned where applicable.
7. Leave a playlist running at least 90 minutes, including multiple track transitions. Record actual start/end times and any interruption time.
8. Reopen the overlay and check responsiveness, page state, current track, and controls without a reload.
9. Pause for more than 30 seconds. Verify activity completion/idle memory policy, then resume and verify a new activity is acquired.
10. Repeat critical checks in compact mode and across a mode change.
11. Distinguish normal silence/buffering/site mute from pause. Confirm no automatic override of a deliberate pause.
12. Test close/reopen and normal sleep/wake as separate scenarios; do not expect playback through actual device sleep.
13. For another failure, correlate UTC log entries with the user's local time and describe observed recovery: reopen overlay, press play, refresh page, or reopen widget.
14. Validate artwork export/consumer freshness independently; it is not a replacement for the audio-lifetime test.

Capture only the data needed to diagnose the problem. Do not request the entire WebView profile or publish listening history.

## 13. Open issues, caveats, and review candidates

The following are deliberately framed as findings or review candidates, not asserted bugs unless the evidence is direct.

### A. End-to-end playback outcome remains unconfirmed

Source and tests support the intended duplicate-card removal and lifetime behavior. There is still no documented controlled runtime verification of the fix in this conversation. If asked for status, say “implemented and unit-tested; long-session outcome not yet established here,” not “permanently fixed.”

### B. Native media-session/background eligibility deserves careful regression testing

The prior manual SMTC integration was partly motivated by UWP background-audio requirements. The current approach relies on WebView2's own session plus Game Bar activity and the package capability. A real hidden-overlay test is essential. Reintroducing a second generic SMTC without an ownership design would recreate the duplicate-card problem.

### C. Browser/renderer crash recovery is limited

`MusicWebView_CoreProcessFailed` logs and displays an error. Fatal browser/renderer exit resets playback activity. `RetryButton_Click` generally reloads or attempts initialization. It does not implement a fully separate core/control replacement and event-rebind workflow for each failure kind.

Potential issues to investigate if a crash is actually observed:

- Is a dead browser core still non-null, causing a reload attempt on an unusable object?
- Do event-subscription flags and script IDs belong to the correct core after retry?
- Is a fresh RemoteArtworkExport created without disposing an older instance on a repeated configuration path?
- Does every ProcessFailed kind warrant the same blocking overlay, including recoverable subprocess events?

Do not add automatic repeated page reloads solely because audio becomes silent.

### D. Close/suspend races and cleanup deserve targeted tests

The main cleanup path is idempotent, but several event-removal/property operations occur outside individual exception guards. A disconnected COM object could interrupt cleanup before later steps. The compact-mode callback does not have the same resources-released guard/catch structure as the playback callback helper. These are candidate race-handling tests, not failures reproduced here.

Microsoft's sample lifecycle discussion previously noted that closing the last CoreWindow may use suspension rather than a normal close callback. Current `OnSuspending` intentionally preserves state. Check the actual Game Bar behavior before making either blanket assumption—“always release on suspend” or “close cleanup always ran.”

### E. The event-only playback bridge has boundaries

It queries top-document media elements and relies on captured media events. A future site architecture using inaccessible shadow roots, child frames, or unusual detachment behavior may not be covered. An element permanently stalled with `paused == false` and no error can keep the activity alive; there is no bounded network-stall watchdog. These tradeoffs favor not interrupting legitimate buffering but should be understood.

There is no document nonce or explicit per-document generation ID in the playback message protocol. SourceChanged resets the policy and origin checks constrain messages, but ordering across same-origin full navigation deserves a test if stale activity state is suspected.

### F. Artwork integration adds costs and data retention

Five-second polling and rewriting are a change from the event-driven playback design. The separate consumer may rely on the refreshed timestamp. Measure and inspect the contract before optimizing it. Stale snapshot retention, missing exporter diagnostics, and schema validation are concrete areas for review. No need to assume an exploitable vulnerability or malfunction without additional evidence.

### G. Some documentation is broader than the implementation

README statements that the implementation does not inspect web content/browser data are too broad when taken literally: user-initiated copy reads selection; playback reads media state; 1.6.3.0 reads and writes title/artist/artwork metadata. More accurate wording would distinguish permitted narrow features from credential/token/session extraction.

Similarly, “only HTTPS navigation” is directly implemented for top-level navigation/popups, but a claim that all possible plaintext subresources are independently blocked by application code would overstate it. The actual runtime's normal mixed-content behavior must be described accurately.

These wording issues were not edited during the handoff request. This document records the distinctions for the next maintainer.

### H. Private proxy/stub registrations are compatibility-sensitive

The user previously encountered deployment error DEP0700 / 0x80073CF6 with inner 0x8007000D saying a ProxyStub CLSID was already associated with interface `{3284F0E0-F506-481F-88D3-9DDF6C02B56B}`.

The current manifest uses the metadata-based proxy stub CLSID `00000355-0000-0000-C000-000000000046`. README states that the SDK readme duplicated the Host10 IID for NotificationHost and that the project corrected NotificationHost to `6F68D392-E4A9-46F7-A024-5275BC2FE7BA` based on the package's private WinMD.

That history explains why the manifest must not be casually replaced with an old sample. The entire private-interface list was not independently re-audited during this handoff. If changing SDK versions, verify the actual package metadata rather than preserving or inventing GUIDs by analogy.

### I. Remaining presentation and performance questions

- CSS zoom is not identical to browser engine zoom; test layout/input/accessibility rather than assuming equivalence.
- The toolbar has many fixed-width controls, while desktop minimum width is only 240. Narrow-width clipping/overflow deserves a visual check; no new defect was demonstrated in this handoff.
- Hidden scrollbar CSS can be affected by site changes and shadow DOM boundaries.
- Mobile UA may change site behavior or authentication reliability; desktop fallback should remain available.
- No trustworthy before/after CPU/GPU/RAM measurements are recorded here. Avoid invented savings or promises of zero functionality tradeoff.

## 14. Recommended continuation plan

Only undertake the following when aligned with the user's next request:

1. Read this file, inspect current `git status`, and reread the relevant source. The working tree may have advanced again.
2. Confirm which issue the user wants addressed now. The latest request that produced this document was documentation, not another feature implementation.
3. If working on playback, ask for the current symptom and recovery pattern, then correlate a short relevant diagnostic interval. Check installed version rather than assuming the latest local package is running.
4. Establish an actual hidden-overlay baseline before refactoring media ownership.
5. Re-run existing tests and a full Release x64 build after application changes. Add targeted tests where the old coverage does not exercise the fix.
6. If changing artwork export, locate and inspect the actual Remote Media Control consumer with the user’s scope/permission. It is not available merely because the README mentions it.
7. Keep HTTPS/TLS handling, persistent user data, current publisher identity, transparent branding, preferred size/UA/zoom behavior, and single media-session ownership intact unless the user explicitly wants a change.
8. Report separately: source changed, tests passed/failed, package built/signed, package installed/not installed, and manual runtime outcomes. These are different milestones.
9. If the user requests Git cleanup or a commit, review all modified/untracked files, include the required new inputs, and exclude private keys/generated artifacts. Do not commit automatically from this handoff request.

Avoid blind “fixes” such as deleting the browser profile, uninstalling the app, disabling Windows security/power management globally, bypassing Google restrictions, killing all WebView2 processes, or introducing unbounded reload/poll loops.

## 15. Historical sequence, without inventing version mappings

The visible conversation supports this approximate order:

1. User supplied a detailed specification for a genuine Game Bar WebView2 host.
2. User installed Visual Studio Community and built the project; they reported the private proxy/stub registration error noted above.
3. User requested HTTPS-only behavior and asked about Google sign-in safety.
4. User requested mobile presentation, supplied a YouTube Music logo, asked for compact-mode resizing, and iterated size/UA selectors.
5. User settled on a 900 × 900 square/default size while retaining portrait choices.
6. User reported music becoming inaudible when the overlay disappeared. Background-audio/media-control and host-mute handling were introduced during the earlier work.
7. User discussed optimization tradeoffs and installer instructions, asked to hide scrollbars, and reported “Unknown app”/logo-background issues in Windows media UI.
8. Transparent asset variants, application identity handling, and zoom controls were added over the development history. The user also asked about WinUI 2 versus WinUI 3; no WinUI 3 migration is implemented or authorized merely by that question.
9. A repository commit added further WebView2 hardening and clipboard commands. Not every step of that implementation is visible in the provided chat.
10. User later supplied the duplicate media-card screenshots and described roughly hour-long stoppages.
11. The earlier assistant implemented 1.6.2.0: removed host SMTC duplication, added playback activity/policy/observer, changed hidden-active memory behavior, added lifecycle logging/resume handling and tests, and built/signed an installer. Historical Release builds reported zero warnings/errors. It explicitly did not install the new package in that turn and acknowledged the missing real soak test.
12. Current workspace/installed state has advanced to 1.6.3.0 with the artwork export. The handoff verified that state rather than assuming the earlier conversation was complete.
13. User requested a detailed unbiased handoff, confirmed the project location, and asked to continue writing this file.

Do not infer exact historical patch notes for every package directory from this sequence. Versioned artifact names alone do not establish their feature sets.

## 16. Reference material

These links were part of prior implementation research or the repository documentation. They were not all freshly revalidated online when writing this handoff; consult current official documentation before relying on an API/compatibility claim for a new change.

- [Xbox Game Bar SDK documentation](https://learn.microsoft.com/en-us/gaming/game-bar/)
- [Game Bar app activation](https://learn.microsoft.com/en-us/gaming/game-bar/guide/app-activation)
- [XboxGameBarWidgetActivity](https://learn.microsoft.com/en-us/xbox/game-bar/api/xgb-widgetactivity)
- [Microsoft XboxGameBarSamples](https://github.com/microsoft/XboxGameBarSamples)
- [Official foreground-worker sample application lifecycle code](https://github.com/microsoft/XboxGameBarSamples/blob/master/Samples/WidgetForegroundWorkerSampleCS/App.xaml.cs)
- [UWP background media playback requirements](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/background-audio)
- [WinUI 2 for UWP setup](https://learn.microsoft.com/en-us/windows/uwp/get-started/winui2/getting-started)
- [WebView2 in WinUI 2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/get-started/winui2)
- [WebView2 user-data folders](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/user-data-folder)

Do not confuse `XboxGameBarWidgetActivity`, which is the lifetime mechanism used here, with the separate foreground-worker API for operations that need foreground UI such as pickers. The current app does not use a foreground worker to keep music alive.

## 17. Suggested first response from the next assistant

If the user simply asks you to take over, a concise accurate opening would be:

> I’ve read the handoff. The current source and installed widget are 1.6.3.0, and the project still has uncommitted playback and artwork-export changes. The automated playback tests pass, but the long-session fix has not been conclusively verified in a controlled real-world test in the available record. What would you like to work on next?

If the user supplies a concrete task, act on that task instead of asking an unnecessary broad question. In either case, recheck current state before claiming the snapshot in this document is still current.

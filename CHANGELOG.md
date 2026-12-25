# Changelog

## 0.1.9-whatgrew.3 (this fork)

- **Claude Code's session files are left alone.** Roomy counted them as temporary files once they were a day old, although a session can be picked up again much later. Cleanup now skips the `claude` folder in Temp completely.
- **Drive check helps you clear things safely.** Open an item to see what Roomy checked for you (when it last changed, programs running now that may use it, finished apps and signing keys inside a build folder, a game's own uninstaller), what to do, and how to fix it if you deleted it by mistake. A short guide above the list explains how to clean a whole drive. This text is in English only for now.
- **Drive check names the project.** Three different projects could all show up as `app\build`. The project's folder is now part of the name.

## 0.1.9-whatgrew.2 (this fork)

- **Drive check.** A new tab that explains the big things on a drive in plain words and says what you can do about each: what your tools can make or download again (build output, Gradle, NuGet and Cargo downloads, old NVIDIA driver installers), what's your call (games, emulators, AI models, project packages), and what to leave alone (Linux and Docker disks, the page file, Windows' installer files). It points out game folders Steam has no record of, too. It only explains, and never deletes anything.

## 0.1.9-whatgrew.1 (this fork)

- **What grew.** The Space map now shows what got bigger since an earlier scan, so you can see why a drive filled up again: a new game, an app's folder, a cache that came back or Windows' page file. Roomy keeps up to 12 earlier scans per drive (folder names and sizes only) in `%LOCALAPPDATA%\Roomy`. They never leave your PC.

Everything in 0.1.9 below is included.

## 0.1.9

- **Space map says what big virtual disks are.** In Biggest files, Docker's disk, WSL distro disks (like *Ubuntu (WSL) disk*) and Hyper-V checkpoints now say what they are and where to manage them, instead of just a folder path. Roomy still never deletes or shrinks them. Thanks to [@WinTuner](https://github.com/WinTuner) ([#28](https://github.com/krezio/roomy/pull/28)).
- **Fixed: sizes just under 1 GB showed as "1024 MB".** They now show as *1 GB*.
- **Fixed: Unplayed games could list a game you're still playing.** An old Steam library on another drive can keep a record of a game whose files are gone there, with an old "last played" date. Roomy now skips those, and if a game really is in two libraries it goes by the copy you played last. Thanks to [@harshaloza](https://github.com/harshaloza) ([#31](https://github.com/krezio/roomy/pull/31)).
- **Fixed: space report times showed as "14.00"** in Windows regions that use a dot as the time separator. Thanks to [@harshaloza](https://github.com/harshaloza) ([#30](https://github.com/krezio/roomy/pull/30)).
- **Fixed: the confirm dialog could be skipped with the keyboard.** Tab could reach the buttons behind it, and Esc didn't cancel. While it's open it's now the only thing you can use, Cancel has focus, and Esc closes it. Thanks to [@yg-roomy](https://github.com/yg-roomy) for spotting it ([#29](https://github.com/krezio/roomy/pull/29)).
- **Fixed: the Space map's progress line said "files" in English** in every language.
- **Works better with screen readers.** Icon buttons, checkboxes and list rows now have names, so Narrator and NVDA say *Show details*, *Old installers* or *Close* instead of just "button". The window buttons also show tooltips now, and the low-space fields in Settings are read out in your language.

## 0.1.8

- **Vietnamese and Brazilian Portuguese.** Roomy now speaks Tiếng Việt and Português (Brasil), following your Windows language. Thanks to [@tienoho](https://github.com/tienoho) ([#17](https://github.com/krezio/roomy/pull/17)) and [@pedros-max](https://github.com/pedros-max) ([#18](https://github.com/krezio/roomy/pull/18)).
- **Know when there's a new version.** When Roomy opens, it asks GitHub for the latest version number and shows a link on the home screen if there's a newer one. Nothing is downloaded or installed and nothing about your PC is sent. Turn it off in Settings. The Microsoft Store version doesn't check, since the Store updates it.
- **All-time total.** The home screen shows how much space Roomy has freed on your PC so far.
- **Fixed: Steam games you've never launched were missing from Unplayed games.** They now show up as *Never played*. Thanks to [@bluzername](https://github.com/bluzername) ([#20](https://github.com/krezio/roomy/pull/20)).
- **Fixed: the delete confirmation said "from your Downloads"** even when you'd picked something else, like leftovers. Thanks to [@bluzername](https://github.com/bluzername) ([#21](https://github.com/krezio/roomy/pull/21)).
- **Fixed: "Untouched for 8 months ago".** Downloads now say *Last used 8 months ago* and leftovers *last changed 3 months ago*, in English and Russian. Thanks to [@adgjmptw2](https://github.com/adgjmptw2) ([#25](https://github.com/krezio/roomy/pull/25)).
- More tests for the delete engine and cleanup totals. Thanks to [@Abolfazlrwm](https://github.com/Abolfazlrwm) ([#22](https://github.com/krezio/roomy/pull/22)).

## 0.1.7

- **Fixed: an error box when closing Roomy after a cleanup.** Cleaning temporary files could remove files that Roomy (and other single-file .NET apps) unpack into `%TEMP%\.net` and load while running. Cleanups now never touch those folders. Errors that happen while Roomy is already closing are logged without a dialog, and crash logs always use standard dates. Thanks to [@Nuermek](https://github.com/Nuermek) and [@ra5533](https://github.com/ra5533) for the reports and crash logs ([#10](https://github.com/krezio/roomy/issues/10), [#13](https://github.com/krezio/roomy/issues/13)).
- **Show the whole list.** Long categories show their first 40 items with a *Show more* / *Show less* toggle, so you can check and untick every item. Thanks to [@qonty27](https://github.com/qonty27) ([#11](https://github.com/krezio/roomy/pull/11)).
- **Fixed: the space map keeps its previous view when a rescan fails**, instead of showing the empty-state message over the old rows.
- **Fixed: the crash log stays readable after trimming.** The cut now lands at an entry boundary instead of in the middle of a line.
- **Fixed: an interrupted settings save no longer leaves a stray `settings.json.*.tmp` file** in `%LOCALAPPDATA%\Roomy`.
- The three fixes above were found by [@Abolfazlrwm](https://github.com/Abolfazlrwm) in a review of the code ([#12](https://github.com/krezio/roomy/pull/12)).

## 0.1.6

- **Fixed: Roomy crashing on startup on some Windows 10 PCs** (error `0x80131506`). .NET marks apps as compatible with the CPU's CET protection by default, and on Windows 10 builds missing a matching update the runtime refuses to start. Roomy no longer opts in. Thanks to [@littlemontana](https://github.com/littlemontana) for the report and testing ([#9](https://github.com/krezio/roomy/issues/9)).
- **Space map: open and copy paths.** Right-click any folder for *Open in File Explorer* or *Copy path*, and use the new buttons next to the folder size for the folder you're in. Thanks to [@ViktorSon](https://github.com/ViktorSon) ([#8](https://github.com/krezio/roomy/issues/8)).
- **Space map: export a report.** *Export report* saves a text file listing the biggest folders (as a tree) and files with full paths, handy for sharing or asking an assistant what's safe to remove. Thanks to [@ViktorSon](https://github.com/ViktorSon) ([#7](https://github.com/krezio/roomy/issues/7)).
- **Fits smaller screens.** The main and Settings windows now shrink to fit the screen, so the Scan button and Save button never end up under the taskbar on laptops with high display scaling. Thanks to [@croupier](https://github.com/croupier) for finding it ([#6](https://github.com/krezio/roomy/pull/6)).
- **Leftovers from uninstalled apps.** Roomy now finds folders in AppData that don't match anything installed and haven't changed in 3+ months (50 MB or more). They're always your call and never ticked, and with the Recycle Bin option on, whole folders go to the Recycle Bin. Suggested by Hyperion481 on Reddit.

## 0.1.5

- **Hibernation file.** Roomy now shows the hidden `hiberfil.sys`, often 6–16 GB, and can turn hibernation off through Windows' own `powercfg` with one admin prompt. Fast Startup turns off with it, and you can turn it back on from Settings at any time.
- **Game launcher caches.** Roomy now clears the built-in browser caches of Battle.net, the EA app, Ubisoft Connect, Riot Client and GOG Galaxy. Only Chromium cache folders are touched, never logins or game files.
- **Simplified Chinese.** Roomy now speaks 简体中文 on Simplified Chinese Windows. Thanks to [@amaoo](https://github.com/amaoo) ([#5](https://github.com/krezio/roomy/pull/5)).

## 0.1.4

- **Safer cleanup with junctions and symlinks.** Roomy now checks where every file really lives before deleting it, and skips anything reached through a junction, symlink or mount point anywhere in the path, not just inside the cleaned folder. The check and the delete use the same open file handle, so the path can't be swapped in between. Thanks to [@Anchoder](https://github.com/Anchoder) for the detailed report ([#4](https://github.com/krezio/roomy/issues/4)).
- **Clear message when Roomy can't start.** Instead of Windows' "unknown hard error", Roomy now says what went wrong and saves the details to `%LOCALAPPDATA%\Roomy\crash.log`, so problems can be reported and fixed. The file stays on your PC.

## 0.1.3

- **Russian translation.** Roomy now follows your Windows language and speaks Russian as well as English. Thanks to [@KVGeorgich](https://github.com/KVGeorgich) ([#2](https://github.com/krezio/roomy/pull/2), [#3](https://github.com/krezio/roomy/pull/3)).
- **Recycle Bin option.** In Settings, choose to send old installers and big downloads to the Recycle Bin instead of deleting them, so you can get them back. Caches are still deleted, since apps rebuild them.
- **More app caches.** Roomy now finds the Spotify, Epic Games Launcher and new Microsoft Teams caches. Spotify offline downloads are left alone.
- **Sharper look.** Badges and pill buttons no longer have distorted corners. Thanks to [@spoonkuh](https://github.com/spoonkuh) ([#1](https://github.com/krezio/roomy/pull/1)).
- The warning about Windows Update files now wraps on narrow windows.

## 0.1.2

- **Settings window.** Choose whether Roomy starts with Windows and how it checks in the background.
- **Low disk space alerts.** Optional background check that lets you know when a drive is running low.
- **Weekly cache check.** Optional reminder when at least 1 GB of temp files and app caches could be cleared. Nothing is deleted without you reviewing it.
- Only one copy of Roomy runs at a time; opening it again brings the existing window forward.
- The Settings window now shows the Roomy version.
- Clearer wording throughout the app.

## 0.1.1

- New graphite look for the app.
- Updated screenshots and demo.

## 0.1.0

- First release: scan, plain-English results, space map, biggest files and share card.

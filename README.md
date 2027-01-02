# Backshift

Runs your macro on its own Windows desktop, so you keep your mouse and keyboard.

![The Backshift window with a second desktop running in it](docs/window.png)

A macro takes over the mouse and keyboard of whatever desktop it runs on. Backshift opens a second desktop in a window, with a mouse and keyboard of its own, and starts your game and macro there. Watch it, shrink it to a corner or hide it, and use your PC for something else.

It's free and open source. There's no account, no key and no tracking. It only goes online to look for a newer version, and you can turn that off. It doesn't change your game or your macro.

> **Status: 0.1, brand new.** The window, the program handling and the logic are tested. The second desktop itself still needs testing on real PCs. If it fails on yours, please open an issue and attach the log.

## What you need

- Windows 10 or 11 Pro, Education or Enterprise. Windows Home can't open a second desktop. You can check yours under Settings > System > About.
- A password on your Windows account. A PIN alone isn't enough.
- Your own macro. Backshift doesn't include one.
- A second Roblox account, but only if you want to play Roblox yourself at the same time.

## Getting started

1. Get `Backshift.exe` from the Releases page, or [build it yourself](#building). It isn't signed, so Windows may warn that it doesn't know the app.
2. Open it and say yes when it asks to go in your Start menu. Then you can delete the download and find Backshift in Windows search. Press **Allow second desktop**. Windows asks for an administrator. You only do this once.
3. Sign out of Windows and back in. If you skip this, Windows asks for your password each time you start.
4. Press **Add program** and choose your macro's file. Bee Swarm Simulator is already on the list. Click it in the list to change or remove it, or to use a private server link.
5. Press **Start**.
6. Click the picture to use the second desktop, and start your macro there the way you always do. Click outside the picture to get your mouse back.

### With Revolution Macro

Backshift recognizes [Revolution Macro](https://revolutionmacro.com/docs/) and fills in what it needs.

1. Put `RevolutionMacro.exe` in a folder of its own, such as `C:\RevolutionMacro`. It can't save its settings in Downloads.
2. Press **Add program** and choose it. Backshift sets F1 as its start key and reopens it if it closes.
3. Say yes when Backshift offers to switch off Bee Swarm Simulator on its own list. Revolution opens Roblox, rejoins and changes servers by itself. Put your private server link in Revolution, under Settings > Game > Join.
4. Press **Start**. Revolution opens, and about 15 seconds later Backshift presses F1.

Good to know:

- To change its settings while it runs, click **Revolution settings** above the picture. Backshift pauses the macro, so it doesn't fight you for the mouse, and shows Revolution's window large. **Done, start macro** puts it back and presses the start key. While Backshift is stopped, **Change Revolution's settings** opens it on your own desktop instead. Close it before you press Start.
- If you changed Revolution's start key, choose the same one in Backshift.
- Close Revolution and any leftover Roblox on your own desktop first. If you want to play there yourself, wait until the macro is in the game.
- Install Revolution's updates before you leave it alone for the night. An update window can keep F1 from starting it.
- The clipboard isn't shared between the desktops. To paste one of Revolution's field setups, copy it from a browser inside the second desktop.
- If loading times out, raise Load Timeout in Revolution to 60 seconds, under Settings > Macro > Misc.

### Let it run by itself

- **Start key:** click your macro in the list, choose **Edit** and pick the key that starts it, such as F1. Backshift presses it each time the macro opens. It only works if your macro listens for that key while another window is in front.
- **If something closes:** a program with **Open it again if it closes** comes back by itself. Turn on **Restart it when a program before it was reopened** for your macro, and it starts fresh after the game had to be reopened. Leave that off if your macro rejoins the game itself.
- **Schedule** starts and stops everything at set times, stops after a number of hours, and can put the PC to sleep or shut it down afterwards. Keep the PC on and Backshift open.
- **Presets** keep separate lists of programs, for example one for the night and one for while you play. The schedule can pick one.
- **Notifications** tell you when something stops by itself. You can turn them off in Settings, where you can also change the colors.

To skip a program without removing it, click it in the list and untick **Open it on Start**.

### Updates

Backshift asks GitHub for a newer version when it opens and twice a day after that. When there is one, press **Update** above Schedule while nothing is running. It downloads the file, compares its checksum with the one on GitHub, replaces itself and opens again. Your programs and settings stay.

To look right away or to turn this off, open Settings. The request contains nothing about you or your macros.

### The window

**Corner** shrinks the picture to a small window that stays on top. **Hide** and the minimize button both put it out of sight while it keeps running.

## Good to know

- **It's still you.** Both desktops use the same Windows account, files and Roblox sign-in. This separates the mouse and keyboard. It isn't a sandbox, so only run macros you trust.
- **Two Roblox accounts:** start the macro's account first. Then join with your other account from a web browser on your own desktop.
- **Your startup apps stay out.** Windows would open them in there too, because it treats the second desktop as a new sign-in. Backshift switches them off while it opens, puts the switches back about 90 seconds later, and asks any that open anyway to quit normally. It never forces one, so none of them reports a crash. Choose which ones under Settings > Startup apps. If something else opens in there, go to the same place while it's open and tick it.
- **Programs that need administrator rights** may not start in the second desktop.
- **Press Stop before you shut down.** Otherwise Windows may say someone else is still using the PC.
- **Whether macros are allowed is up to each game.** Backshift can't protect your account, so check the rules first.

## If something goes wrong

| What happens | What to try |
| --- | --- |
| Windows keeps asking for a password | Sign in to Windows with your password instead of your PIN, then start Backshift. |
| The second desktop opens but your programs don't | Press Stop, then Start. Backshift switches to another way in by itself. |
| A program says "Never appeared" or keeps reopening | The file probably hands over to another program. Click it in the list, choose Edit, open More options, and enter that program's process name. |
| The macro opens but doesn't start | Check its start key under Edit, and wait a few seconds longer before pressing it. A macro that runs as administrator may ignore the key. |
| The schedule didn't start anything | Windows may have been waiting for your password. Press Start once by hand to see if it asks. |
| "Your second desktop is still open" | Backshift was closed while it kept running. It lists what's open in there. Press Start to go back to it, or Close it. |
| The macro can't find the game | Set the size in Settings to what your macro expects. The second desktop always uses 100% scaling. |
| A CrossDeviceResume error shows up in there | It comes from Windows, not from your macro. Close it. |
| Anything else | Open an issue with the files from Settings > Open log folder. They list the programs you started, so have a look before you share them. |

## What it changes on your PC

- It turns on **child sessions**, the Windows feature behind the second desktop. This doesn't let other computers connect to yours. **Settings > Turn off second desktops** undoes it.
- It sets `RemoteDesktop_SuppressWhenMinimized` under `HKCU\Software\Microsoft\Terminal Server Client`, so Windows keeps drawing remote desktops while they're minimized. The same button removes it.
- If you add it to the Start menu, it copies itself to `%LocalAppData%\Programs\Backshift` and adds itself to Windows' list of installed apps. Uninstall it there. That leaves your settings and second desktops as they are, so turn those off first if you don't want them anymore.
- It keeps its settings in `%AppData%\Backshift` and its logs in `%LocalAppData%\Backshift`.
- While the second desktop opens, it turns off your startup apps under `HKCU\...\Explorer\StartupApproved`, the same switches as in Task Manager, and then restores them. If your PC shuts down in between, opening Backshift restores them.
- If its usual way into the second desktop fails, it adds itself to `RunOnce` just before the next start. Windows deletes that entry when it runs it.

It never sees your Windows password. Windows asks for that in its own window.

## How it works

Windows has a feature called a [child session](https://learn.microsoft.com/windows/win32/termserv/child-sessions): a second desktop for the person who's already signed in, shown through the same component as Remote Desktop. Backshift opens one and shows it in its window.

A program can't normally start another one in a different session. So Backshift starts a second copy of itself with the second desktop's Explorer as its parent, which puts the copy in there too. That copy, the helper, has no window. It starts your programs, reopens the ones that close, and reports back over a named pipe that only your Windows account can open.

| Folder | What's in it |
| --- | --- |
| `src/Backshift/Core` | Logic that doesn't need Windows: settings, presets, the schedule, links, when to reopen a program |
| `src/Backshift/Windows` | Everything that talks to Windows: the second desktop, the helper, the pipe |
| `src/Backshift/App` | The window |
| `tests` | Tests for `Core` |

## Building

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10 or newer.

```
dotnet build src/Backshift -c Release
dotnet run --project tests/Backshift.Tests
```

The app ends up in `src/Backshift/bin/Release/net48/Backshift.exe`. It's a single file that runs on any up-to-date Windows 10 or 11 PC.

`Backshift.exe --preview` opens the window with a drawing in place of the second desktop. That's handy for working on the interface. Your programs then start on your normal desktop.

Pushing a tag such as `v0.2.0` to GitHub, or publishing a release with that tag on its website, builds the app and adds it to the release with a checksum. The app takes its version from the tag, and copies that are already installed offer the update. That only works while the repository is public.

## License

[MIT](LICENSE). Not affiliated with Microsoft, Roblox or the makers of any game or macro.

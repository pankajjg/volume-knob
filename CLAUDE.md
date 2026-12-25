# Volume Knob: notes for Claude

A big volume knob that sits on the desktop. The Mac app and the Windows 11 app look and work the same.

- Mac: `Sources/`, `install.sh`. It is finished and people use it.
- Windows 11: `windows/`. It is new. It is on the `windows` branch until it is tested on a real PC.
- Both use the same tick sounds in `Sounds/`.

## Rules

- Everything in this project is public. Use simple, international English in code, comments, app words, README and commit messages.
- Never put a private email, name, path, password or key in a file or a commit. Commit with the hidden GitHub email of the owner.
- The Windows app uses only what Windows 11 already has: C# 5 with the compiler in `C:\Windows\Microsoft.NET\Framework64\v4.0.30319`. No downloads, no packages.
- Do not change `main` before the owner says yes.

## Install and check on a Windows 11 PC

```powershell
powershell -ExecutionPolicy Bypass -File windows\install.ps1
powershell -ExecutionPolicy Bypass -File windows\Tests\check.ps1 quick
powershell -ExecutionPolicy Bypass -File windows\Tests\check.ps1 live
powershell -ExecutionPolicy Bypass -File windows\Tests\check.ps1 sound
```

- `quick`: numbers, ticks and pictures of all sizes. The pictures go to `windows\Tests\out\shots`.
- `live`: moves the real mouse for about one minute, with a pretend sound output. Close or minimize all windows and tell the owner first. Nobody may touch the mouse.
- `sound`: plays ticks and changes the real volume a little, then puts it back. Tell the owner first.

GitHub runs `quick`, `live` and the install on Windows 11 and Windows Server after each push to the `windows` branch. Those computers have no sound output, so `sound` needs a real PC.

## Still to do on the real PC

1. Install the app and run the three checks.
2. The owner tries it by hand: turn, click the ring, mute, scroll, arrow keys, drag, resize, all five sizes, right-click menu.
3. Listen to the tick. It must not come late, and a slow turn must sound like a real radio knob.
4. Plug in headphones. The name and the picture on the knob must change.
5. Press Windows + D two times. The knob must stay on the desktop.
6. Restart the PC. The knob must open again in the same place.
7. Fix what is wrong, then ask the owner before the `windows` branch goes into `main`.

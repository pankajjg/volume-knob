# Volume Knob

A big volume button for your desktop. Turn it with your mouse to make the sound louder or quieter. It works on Mac and on Windows 11.

![All sizes of the knob](picture.png)

## What you need

**Mac**

- A Mac with an Apple chip (M1 or newer)
- macOS 26 or newer
- Apple's free Command Line Tools. If you do not have them, open Terminal and run: `xcode-select --install`

**Windows**

- A PC with Windows 11, version 22H2 or newer
- Nothing else. Windows already has all the parts

## How to install with Claude (easy way)

1. Copy this link: `https://github.com/pankajjg/volume-knob`
2. Paste it into [Claude Code](https://claude.com/claude-code).
3. Write: **install this**

## How to install without Claude

**Mac:** Open Terminal. Copy these lines, paste them, and press Enter:

```bash
git clone https://github.com/pankajjg/volume-knob.git
cd volume-knob
./install.sh
open ~/Applications/"Volume Knob.app"
```

**Windows:** Click Start, type `powershell`, and open Windows PowerShell. Copy these lines, paste them, and press Enter:

```powershell
cd $env:TEMP
irm https://github.com/pankajjg/volume-knob/archive/refs/heads/main.zip -OutFile volume-knob.zip
Expand-Archive -Force volume-knob.zip .
powershell -ExecutionPolicy Bypass -File volume-knob-main\windows\install.ps1
```

## How to use it

| What you do | What happens |
| --- | --- |
| Hold the knob and turn it | The volume changes. You hear a small "tick" sound |
| Click on the color ring | The volume goes to that point |
| Click the center | The sound turns off. Click again to turn it on |
| Scroll, or press the arrow keys, with the mouse on the knob | The volume changes a little |
| Move the mouse onto the knob | You see where the sound plays, for example your headphones |
| Drag an empty part of the box | You move the knob to a new place |
| Drag the bottom right corner | The knob gets bigger or smaller |
| Right-click | You can change the size, turn the tick sound off, or close the app |

## Questions

**It says "No control". Why?**

On a Mac: some monitors do not let the Mac change their volume. On Windows: your PC has no speakers or headphones connected.

**How do I stop it from opening when I start my computer?**

Right-click the knob. On a Mac, click "Open at Login" to turn it off. On Windows, click "Start with Windows" to turn it off.

**Windows shows a warning, or does not open it. Why?**

This is a free app without a paid signature, so Windows does not know it. The install builds the app on your own PC from the code you see here. If "Smart App Control" is on, Windows can block the app.

**Is it safe?**

It does not use the internet. It does not ask for any special permission. You can read all the code here.

**How do I remove it?**

On a Mac: right-click the knob and click "Quit Volume Knob". Then open the Applications folder in your home folder and delete "Volume Knob".

On Windows: right-click the knob and click "Start with Windows" to turn it off. Right-click again and click "Quit Volume Knob". Then open Windows PowerShell and run these lines:

```powershell
Remove-Item -Recurse "$env:LOCALAPPDATA\Programs\Volume Knob"
Remove-Item "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Volume Knob.lnk"
```

## Tick sound

The tick sound comes from [this free recording](https://freesound.org/people/el_boss/sounds/643563/) by el_boss (CC0 license).

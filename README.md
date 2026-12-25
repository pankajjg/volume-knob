# Volume Knob

A big volume button for your Mac desktop. Turn it with your mouse to make the sound louder or quieter.

![All sizes of the knob](picture.png)

## What you need

- A Mac with an Apple chip (M1 or newer)
- macOS 26 or newer
- Apple's free Command Line Tools. If you do not have them, open Terminal and run: `xcode-select --install`

## How to install with Claude (easy way)

1. Copy this link: `https://github.com/pankajjg/volume-knob`
2. Paste it into [Claude Code](https://claude.com/claude-code).
3. Write: **install this**

## How to install without Claude

Open Terminal. Copy these lines, paste them, and press Enter:

```bash
git clone https://github.com/pankajjg/volume-knob.git
cd volume-knob
./install.sh
open ~/Applications/"Volume Knob.app"
```

## How to use it

| What you do | What happens |
| --- | --- |
| Hold the knob and turn it | The volume changes. You hear a small "tick" sound |
| Click on the color ring | The volume goes to that point |
| Click the center | The sound turns off. Click again to turn it on |
| Scroll, or press the arrow keys, with the mouse on the knob | The volume changes a little |
| Move the mouse onto the knob | You see where the sound plays, for example your headphones |
| Drag the empty part of the box | You move the knob to a new place |
| Drag the bottom right corner | The knob gets bigger or smaller |
| Right-click | You can change the size, turn the tick sound off, or close the app |

## Questions

**It says "No control". Why?**

Some monitors do not let the Mac change their volume.

**How do I stop it from opening when I start my Mac?**

Right-click the knob and click "Open at Login" to turn it off.

**Is it safe?**

It does not use the internet. It does not ask for any special permission. You can read all the code here.

**How do I remove it?**

Right-click the knob and click "Quit Volume Knob". Then open the Applications folder in your home folder and delete "Volume Knob".

## Tick sound

The tick sound comes from [this free recording](https://freesound.org/people/el_boss/sounds/643563/) by el_boss (CC0 license).

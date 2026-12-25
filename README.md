# Volume Knob

A retro volume knob for the Mac desktop, with a neon ring. It sits next to your widgets.

![All sizes of the knob](picture.png)

## What you need

- A Mac with an M-series chip and macOS 26 or newer
- Apple's Command Line Tools. If you do not have them, run `xcode-select --install`

## Install with Claude

1. Copy the link of this page.
2. Paste it into [Claude Code](https://claude.com/claude-code).
3. Say: **install this**

## Install by hand

```bash
git clone https://github.com/pankajjg/volume-knob.git
cd volume-knob
./install.sh
open ~/Applications/"Volume Knob.app"
```

The app is built on your own Mac from the code on this page. Read the code first if you like, it is short.

## How to use it

| Do this | And this happens |
| --- | --- |
| Hold the knob and go round | The knob follows your mouse, with a small tick for each 2% |
| Click on the ring | The volume goes to that place |
| Click the middle | Mute. Click again to go back |
| Scroll, or press the arrow keys, with the mouse on the tile | Small steps |
| Put the mouse on the tile | Shows where your sound is playing |
| Pull the tile outside the ring | Moves it. It snaps next to your widgets |
| Right click | Five sizes, Mute Tick Sound, Open at Login, and Quit |

Some monitors do not let the Mac change their volume. Then the knob shows "No control".

## Good to know

- It opens by itself when you log in. To stop this, right click the tile and turn off "Open at Login".
- It does not use the internet and needs no special permission.
- To remove it: right click the tile, choose Quit, then delete `Volume Knob.app` from the Applications folder in your home folder.

## Sound

The ticks are cut from [Radial knob clicks turning dial](https://freesound.org/people/el_boss/sounds/643563/) by el_boss on Freesound, which is CC0 (free for all use).

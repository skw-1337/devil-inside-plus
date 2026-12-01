# Technical notes

Target: `Devil.exe` **v1.01** (3,215,360 bytes, SHA-256 `284c62ef1898a36d92e62ae35d3014345b69fc4c345a95de88817f6716242ce8`).
The official English patch 1.01 (`di101en.zip` → `DIPatcher.exe`, executable embedded at offset `0x4DDA8`) and the
French release from Abandonware France carry the very same file: the language comes from `Config.ini` and the data,
not from the executable. Unpatched 1.00 is not supported. File offsets below are for that build; `.text` starts at VA `0x401000` / file offset `0x1000`. Every patch checks the original bytes
first and refuses to write on any other build.

## Patches

| Id | File offset | VA | Original → patched | Why |
|---|---|---|---|---|
| `horloge` | `0x1BB2A5` | `0x5BB2A5` | `74 68` → `EB 68` | The engine clock (`0x5BB290`) uses RDTSC with a frequency of `MHz × 1,000,000` computed in 32 bits: overflow above 4294 MHz (a 4.7 GHz CPU gives ~405 MHz, game ~11.6× too fast). The jump forces the existing `QueryPerformanceCounter` path. |
| `cd` | `0xA2DB9` | `0x4A2DB9` | `75 36` → `EB 36` | Skips the "insert the CD" `MessageBox` loop (MCI `STATUS_MEDIA_PRESENT` check). |
| `musique` | `0x2E5DEA` | – | `WINMM.dll` → `WinMX.dll` | Import name only: the bundled `WinMX.dll` winmm proxy plays `Music\TrackNN.ogg` as CD audio. |
| `fov` | `0x1B83D9` + cave `0x84F0`, value `0x8500` | `0x5B83D9`, `0x4084F0`, `0x408500` | `fild [ecx+0xC4]` → `call 0x4084F0; nop` | Camera projection (`0x5B83B0`): focal = `640 / (2·tan(fov/2))` for a 640x480 reference, then scaled by width, so 16:9 crops top and bottom. The cave multiplies the focal by `K = (4/3) / (W/H)` (Hor+), written at launch. Verified live: camera `0x6EE540` focal 409.6 → 307.2 at 2560x1440. |
| `fov` (shot lens) | `0x17C3C3` | `0x57C3C3` | `fild [ebx+0xBB]` → `fld [0x6A3860]` | Trajectories that start from the current camera (`0x57C320`: the slow-motion shots started by `0x47B0F0`) start and end on a lens equal to the screen width in pixels, with a field of view of `2·atan(400 / lens)`: 64° at 640x480 but 23.5° at 1920x1080. The patch loads the existing read-only `640.0` constant instead. Part of the `fov` toggle. |
| `surfaces` | `0x19186C` + cave `0x8510` | `0x59186C`, `0x408510` | `call [eax+0x64]; test eax,eax` → `call 0x408510` | `IDirectDrawSurface::Lock` after Alt+Tab returns `DDERR_SURFACELOST` and the engine throws. The cave restores with `RestoreAllSurfaces` (`0x595130`), waits 50 ms and retries, 20 times at most. |
| `surfaces` (present) | `0x195048` | `0x595048` | reload + `jmp 0x594FFD` → `xor eax,eax; jmp 0x595067` | The present function (`0x594FE0`) answers `DDERR_SURFACELOST` with `RestoreAllSurfaces` and retries the Flip forever, without processing window messages. dgVoodoo keeps the flip chain lost until the game window is the active window, so a window restored before it is activated froze for good. The patch restores once, returns 0 like a successful Flip and skips the frame; the engine's message task runs before the next one. |
| `entrees` | `0x111CD3`, `0x17E881`, `0x193C40`, `0x193D34` + caves `0x8560`, `0x8580` | `0x511CD3`, `0x57E881`, `0x593C40`, `0x593D34` | see source | DirectInput `Acquire` fails without focus (`E_ACCESSDENIED`, "cannot acquire keyboard/mouse") and is fatal. A failed per-frame read now counts as "no key, no movement" (cave `0x408560` clears the key state, cave `0x408580` the mouse state); the two buffer-flush reads leave their loop. |
| `entrees` (stuck keys) | `0x193BD0` + cave `0x85A0` | `0x593BD0`, `0x4085A0` | `je 0x593EC4` → `je 0x4085A0` | The keyboard is read as buffered DirectInput events, and the read is skipped while the game is inactive (`[0xA92BE8+0xA] = 0`). The key releases of an Alt+Tab were therefore lost and Alt and Tab stayed down in the 256-byte key state `0xBBDC9C`. On that inactive branch the cave clears the key state, then continues to the message pump. |

The caves live in the `int3` padding `0x4084E0–0x4085CF`: `fov` `0x4084F0` (13 bytes) and K `0x408500`, `surfaces`
`0x408510` (65), keyboard `0x408560` (21), mouse `0x408580` (25), stuck keys `0x4085A0` (21); `0x4085B5–0x4085CF`
is still free. The executable has no ASLR (`DllCharacteristics = 0`). It keeps a `.reloc` table, so forcing
Mandatory ASLR on `Devil.exe` (Exploit Protection) would break the patches: leave it off.

## Other findings

- **Setup crash** `0x0040497D`: `Devil Setup.exe` keeps a linked list of 16-bit display modes; the 2016 DDrawCompat
  enumerated none, and selecting a mode walked a null list. With dgVoodoo (or native DirectDraw) the setup works,
  but Windows elevates it automatically because its name contains "Setup". The launcher replaces it.
- **Second instance crash** `0x0067B2FA` (`CString` copy from address 4): reproduced by starting two `Devil.exe`;
  a single instance under a debugger raised no access violation.
- **Resolution**: `Config.ini` `Resolution = WxH` is used as is; the engine renders natively at 2560x1440. dgVoodoo
  adds the chosen resolution to its enumerated list (`ExtraEnumeratedResolutions`).
- **Floating cameras** (`FloatingCameras`, bit `0x100` of `0x6FAA48`) is a camera behaviour option, not a shake.
- **CameraEx** (action 17, default key `C`, "caméra d'exploration") is read every frame as a held key
  (`0x525F1E`, no press edge). While it reads as held and no shot is running, `0x47B0F0` starts the slow-motion shot
  ("Motion Stop", trajectory 7) on the character nearest the crosshair: camera slot 10, world speed ×0.1, about 5.5 s.
  It requires *Slow motion* (bit `0x40` of `0x6FAA48`). The game also starts trajectory shots by itself (kills, Deva,
  death). A held or stuck key therefore chains shots without end.
- **The game never pauses on focus loss**: the focus callback only mutes the sound, and the engine keeps simulating
  while minimized (present returns early, so the loop runs uncapped).
- **Freeze** ("not responding"), before 1.0.3: frozen main thread in `Sleep` inside dgVoodoo's Flip, called again and
  again from the present loop (`0x594FE0`). dgVoodoo's Flip sleeps one frame and returns `DDERR_SURFACELOST` while the
  primary is lost, and restores it only when `GetGUIThreadInfo(0).hwndActive` is the game window, which needs the
  message pump the loop never reaches.

## Launcher

- C# 5 / .NET Framework 4, WinForms, built with the Windows `csc` (`compiler.bat`).
- Layered window (`UpdateLayeredWindow`) with per-pixel alpha: the TV outline comes from the original mask
  bitmap (magenta = outside) scaled with bicubic filtering, so edges are smooth.
- Art loaded from `Devil Setup.exe` resources (`BITMAP` 136 TV, 146 mask, 180/183/184/187 knob strips,
  188 centre knob glow, 162–174 H/M/L, 145/138 Launch/Quit…). Square sprite backgrounds are cut to soft discs.
- CRT screen: content cached and redrawn only when it changes; only the scan band animates (time based, ~60 fps).
  Screen effects are masked by the glass shape found by flood-filling the bright bezel from the edges.
- `DevilInsidePlus.exe /capture file.png [page]` renders the launcher to a transparent PNG (used for `docs/`).
- The TV is sized from the primary monitor: 1.45× its Windows scale factor (`GetDpiForMonitor`) or 62 % of the work
  area height, whichever is larger, and never more than 92 % of it.

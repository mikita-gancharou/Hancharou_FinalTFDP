# Scrapyard Rallycross

Racing prototype for the TFDP final: post-apocalyptic TV-show rallycross with weighty
handling, contact damage, items with counterplay, two-player split screen and AI.

**Play it in the browser on itch.io:** https://mikitahancharou.itch.io/scrapyard-rallycross

The design lives in [Docs/GDD.md](Docs/GDD.md), including how every graded requirement
maps to a feature.

## Requirements

- Unity **6000.5.8f1** with the WebGL Build Support module
- Keyboard and/or gamepads. Split screen needs one device per player

## Open

Open the folder in Unity Hub. On first import Unity resolves the packages in
`Packages/manifest.json`; the Cinemachine, Splines, ProBuilder and MCP for Unity packages
come from the network.

Scenes are in `Assets/Game/Scenes`: `CarLab` (handling test ground), `MainMenu` and
`Junction` (the race track). The build opens on `MainMenu`. `CarLab` is in the build for
tuning but the menu does not offer it; open it from the Editor. The menus work with keyboard,
gamepad and mouse; `Tools > Racing > Build Main Menu` rebuilds the menu backdrop scene.

## CarLab

A flat test ground with asphalt, gravel, mud, a water strip, a tabletop jump, a slalom, a
skidpad ring, a bump field and a 1.4 km straight. Press Play in `CarLab` and drive.

| | Keyboard | Gamepad |
|---|---|---|
| Throttle / brake (hold brake at a stop to reverse) | W / S | RT / LT |
| Steer | A / D | Left stick |
| Handbrake | Space | A |
| Camera: chase / hood | V | Y |
| Look back | C | Right stick down |
| Recover onto the wheels | Hold R | Hold View |
| Car: Stray, Outlaw, Mule | 1 2 3 | D-pad left / right |
| Assists: Arcade, Sport, Sim | Tab | D-pad up / down |
| Back to the start | Backspace | |
| Telemetry overlay | F1 | |

Tuning lives in assets, not code: `Assets/Game/Data/Cars` (one `CarStats` per chassis),
`Data/Assists` and `Data/Surfaces`. Change them in the Inspector, even during Play.

`Tools > Racing > Build CarLab` rebuilds the scene and the placeholder car prefabs from code;
it leaves existing tuning alone. `Tools > Racing > Reset Car Tuning To Presets` writes the
starting values from `CarPresets.cs` back over the tuning assets.

## Project settings

`Tools > Racing > Apply Project Settings` re-applies everything the project depends on:
player and WebGL settings, Input System only, the controls asset as project-wide actions,
the scene list. It is safe to run at any time. From a shell:

```bash
Unity -batchmode -quit -projectPath . -executeMethod Racing.EditorTools.ProjectSetup.Apply
```

## Tests

Edit-mode tests in `Assets/Game/Tests/EditMode` check the ScriptableObject data, the car
prefabs, the tyre model, the gearbox and that every action is bound on both keyboard and
gamepad.

Play-mode tests in `Assets/Game/Tests/PlayMode` are a handling bench: each car drives
scripted runs (0-100 km/h, top speed, 100-0 braking, cornering on asphalt and gravel,
handbrake turn, reversing) in a physics scene of its own. The `Report` test prints the
numbers for tuning.

```bash
Unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults test-results.xml
Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults test-results-playmode.xml
```

## WebGL build (itch.io)

`Tools > Racing > Build WebGL` writes `Builds/WebGL`. From a shell:

```bash
Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Racing.EditorTools.BuildScript.BuildWebGL
```

The page comes from the project's own template, `Assets/WebGLTemplates/Itch`: the canvas
fills the page at pixel ratio 1, so the same build fits itch.io's 1280 × 720 frame and its
fullscreen button. The build uses gzip with decompression fallback, because itch.io does
not send `Content-Encoding` headers.

Upload with [butler](https://itch.io/docs/butler/) to the `web` channel. Copy the build
without the `*_BurstDebugInformation_DoNotShip` folder first: it is debug output, not part
of the game.

```bash
rsync -a --delete --exclude '*_DoNotShip' Builds/WebGL/ Builds/itch-web/
butler push --userversion 2026-12-04a Builds/itch-web mikitahancharou/scrapyard-rallycross:web
```

The page's art (cover, banner, screenshots) and description are in `Docs/itch`.

## Performance

`?benchmark` in the page address runs a fixed race on autopilot and logs frame times to
the browser console, for example
`http://127.0.0.1:8777/?benchmark&w=1920&h=1080&seconds=40`. [Docs/Performance.md](Docs/Performance.md)
has the method, the numbers of the December 2026 review and the switches that price each
part of the frame.

A clean WebGL build takes about six minutes and needs roughly 5 GB of memory at its peak
(IL2CPP plus the Emscripten linker). On a machine with 8 GB of RAM or less, close other
heavy programs or add swap. A build killed mid-way can leave an empty file in the build
cache; later builds then report success in seconds while shipping an empty
`WebGL.framework.js.unityweb`. If that happens, delete `Library/Bee` and build again.

The browser console shows a warning that `Edge Adaptive Spatial Upsampling` is not
supported. It is expected: FSR upscaling needs a shader model WebGL 2 lacks, so URP leaves
that one pass out. The other post-processing effects still run. Keep the URP upscaling
filter on Auto or Linear.

## Credits

Third-party assets are CC0 or OFL only; see [CREDITS.md](CREDITS.md).

- Cars: [Car Kit 3.1](https://kenney.nl/assets/car-kit) by Kenney, CC0, in
  `Assets/ThirdParty/Kenney/CarKit` (licence file there).
- Track props (barriers, bridge railing, grandstands, start gantry, flags, pylons, sign,
  tents, light poles, trees): [Racing Kit 1.2](https://kenney.nl/assets/racing-kit) by
  Kenney, CC0, in `Assets/ThirdParty/Kenney/RacingKit` (licence file there).

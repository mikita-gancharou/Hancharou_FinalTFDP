# Hancharou_FinalTFDP

Racing prototype for the TFDP final: post-apocalyptic TV-show rallycross with weighty
handling, bolted-on armor, items with counterplay, two-player split screen and AI.

The design lives in [Docs/GDD.md](Docs/GDD.md), including how every graded requirement
maps to a feature.

## Requirements

- Unity **6000.5.8f1** with the WebGL Build Support module
- Keyboard and/or gamepads. Split screen needs one device per player

## Open

Open the folder in Unity Hub. On first import Unity resolves the packages in
`Packages/manifest.json`; the Cinemachine, Splines, ProBuilder and MCP for Unity packages
come from the network.

Scenes are in `Assets/Game/Scenes`: `MainMenu`, `Junction` (the race track) and `CarLab`
(handling test ground).

## Project settings

`Tools > Racing > Apply Project Settings` re-applies everything the project depends on:
player and WebGL settings, Input System only, the controls asset as project-wide actions,
the scene list. It is safe to run at any time. From a shell:

```bash
Unity -batchmode -quit -projectPath . -executeMethod Racing.EditorTools.ProjectSetup.Apply
```

## Tests

Edit-mode tests in `Assets/Game/Tests/EditMode` check the ScriptableObject data and that
every action is bound on both keyboard and gamepad.

```bash
Unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults test-results.xml
```

## WebGL build (itch.io)

`Tools > Racing > Build WebGL` writes `Builds/WebGL`. From a shell:

```bash
Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Racing.EditorTools.BuildScript.BuildWebGL
```

The build uses gzip with decompression fallback, because itch.io does not send
`Content-Encoding` headers. Zip `index.html`, `Build/` and `TemplateData/` from
`Builds/WebGL`, upload the zip and mark it "This file will be played in the browser".
Leave out the `*_BurstDebugInformation_DoNotShip` folder: it is debug output, not part of
the game.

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

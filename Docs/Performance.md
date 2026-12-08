# Performance

A tester reported on 4 December 2026 that the web build "lags too much" in fullscreen. This is
the review that followed: how the frame was measured, where its time went, what changed and
what was tried and left out.

## Result

Same laptop, Chrome, the race benchmark below, 40 s windows, quality Fast (the web default):

| Canvas | Before | After | Frames over 33 ms, before → after |
|---|---:|---:|---:|
| 1920 × 1080 | 90.5 fps (11.1 ms) | 113.4 fps (8.8 ms) | 0–1 → 0 |
| 2560 × 1440 | 59.2 fps | 80.3 fps | 97 → 13 |
| 3840 × 2160 | 30.4 fps | 42.1 fps | 551 → 388 |

The 1080p "before" is the mean of seven runs (85.4 to 93.5 fps), the "after" of three (112.8
to 114.2). Differences under about 0.5 ms are noise on this machine.

Two changes did it, both in the track builders:

- **The terrain draws after every other opaque** (render queue 2500, `JunctionBuilder.TerrainQueue`).
  Unity sorts opaques front to back by their bounds, so terrain patches near the camera
  could be drawn before the road lying on them, and those pixels were shaded twice. Drawn
  last, the terrain is hidden by the depth buffer wherever the road, props and cars cover
  it. With Simple Lit already in, this alone is 97.7 → 113.6 fps (10.2 → 8.8 ms).
- **Rough non-metals use URP Simple Lit** (`ContentKit.Lit`, smoothness 0.3 or less, metallic
  0): the road, barriers, ballast, crates and most Kenney prop copies. At that roughness URP
  Lit's specular and reflection-probe terms are barely visible. Putting URP Lit back is
  102.5 vs 113.6 fps (9.8 vs 8.8 ms). Glossy and metal surfaces, the water and the car bodies
  keep URP Lit. The 320 × 180 frame shots of both runs look the same.

The download grew from 20.5 to 20.9 MB: Simple Lit is one more shader with its variants.

The look changes little. On the same frame of the starting grid the asphalt in the middle
distance is a little darker and warmer, (60, 50, 45) against (70, 65, 64) in 8-bit RGB: URP
Lit used to add a grey sky reflection to it at that angle. Grass, stands, barriers and the
arch match within 2.

## The "Fancy" quality level in a browser

The settings menu offers two quality levels, "Fast" and "Fancy". Until this review they kept
the names of the URP template, "Mobile" and "PC", and in the web build "PC" is three times as
expensive: 35.8 fps at 1080p and 20.7 fps at 1440p on this laptop, with 309 and 783 frames
over 33 ms. It renders at scale 1.0 with Forward+, screen-space ambient occlusion and four
cascades of soft shadows. Unity also remembers the chosen level between sessions, in the
browser's storage for the page's origin: a benchmark run with `quality=1` left the next run,
which asked for nothing, on "PC". A player on a PC who picked "PC" by its name once kept it,
and got the numbers above. The levels are now called by what they do; their settings and
render pipeline assets (`Mobile_RPAsset`, `PC_RPAsset`) are unchanged.

## Machine

- Laptop: Intel Core i5-11400H, about 7 GB of RAM, Ubuntu 26.04 with GNOME on Wayland, 144 Hz panel.
- Chrome 152 draws WebGL on the integrated Intel UHD Graphics (Tiger Lake GT1) through ANGLE
  on OpenGL ES 3.2. The laptop's NVIDIA GPU is not used by the browser, so this is close to
  the worst laptop a player is likely to bring.
- The page is served from `Builds/WebGL` by `python3 -m http.server` on 127.0.0.1.

## Method

**The benchmark.** `?benchmark` in the page address (or `-benchmark` on a desktop player's
command line) skips the menus and starts a race on Junction: one player car on autopilot,
with its camera and HUD, six AI on Normal, a fixed random seed. From the green light it
records the frames of a window and logs one line, `BENCHMARK {json}`: frame time mean, median,
p95 and p99, frames over 33 ms, main-thread time, SetPass calls, triangles, shadow casters
and, in a development player, the player-loop stages. `Assets/Game/Scripts/Runtime/Telemetry/Benchmark.cs`.

- `&w=1920&h=1080` fixes the canvas size, so a 1440p or 4K screen can be tested on any
  monitor (the window stays as it is, the canvas renders at the given size).
- `&seconds=40` shortens the window; `&quality=0` (Fast) or `1` (Fancy) picks the quality level.
- `&ablate=a,b` switches parts of the frame off at the green light (list below).
- The page counts the draw calls that reach WebGL, which a release player can't report,
  and logs `BENCHGL {"frames":…,"draws_per_frame":…}`.
- After the window the player logs a 320 × 180 JPEG of the frame as `BENCHSHOT i/n …`
  lines (Chrome cuts console lines at 4096 characters).

**Pricing the GPU.** WebGL has no GPU timers, so each part of the frame was priced by turning
it off and timing the frame without it. The shot is there to check the switch did what it
says: one early run of instanced terrain showed +38 fps because the build had stripped the
instancing variants and the terrain was simply not drawn.

**The CPU.** A development Linux player (`Tools > Racing > Build Profiling Player`) with
`-benchmark -profile path.raw` writes the Unity profiler's log for seconds 20 to 35;
`ProfileReport` turns it into a table of markers by self and total time. The Linux player
runs the Fancy level (Fast is excluded from desktop builds), so its GPU numbers don't
apply to the web; its CPU numbers do.

## Where the frame went, before

1920 × 1080 canvas, Fast quality, render scale 0.8. Base 90.5 fps, 11.05 ms.

| Switched off | fps | ms | Change |
|---|---:|---:|---:|
| Terrain (`noterrain`) | 128.6 | 7.8 | −3.3 ms |
| Render scale 0.8 → 0.5 (`scale=0.5`) | 126.4 | 7.9 | −3.2 ms |
| Terrain splat layers, base map only (`basemap`) | 98.6 | 10.1 | −0.9 ms |
| Sun shadows (`noshadows`) | 95.5 | 10.5 | −0.6 ms |
| Particles (`noparticles`) | 93.3 | 10.7 | −0.3 ms |
| Terrain shadow casting (`terrainnoshadow`) | 89.4 | 11.2 | none |
| Terrain pixel error 4 → 8 (`terrainerror=8`) | 91.9 | 10.9 | none |
| Base map from 80 m (`basemap=80`) | 90.4 | 11.1 | none |
| HUD (`nohud`) | 88.3 | 11.3 | none |
| HDR (`nohdr`) | 88.0 | 11.4 | none |

The frame was bound by pixel shading: fewer pixels or no terrain bought 3 ms each, fewer
triangles and shadows almost nothing. The terrain was the most expensive surface per frame,
and most of its cost was not its own texture work (base map only saved 0.9 ms) but pixels
it shaded and then lost to the road on top: hence the draw order.

The main thread did about 3 ms of work per frame: rendering submission 1.8–2.0 ms, UI canvas
updates 0.4 ms, physics 0.2 ms, scripts 0.4 ms. The rest of the 11 ms it waited for the GPU.
In the desktop profile the biggest script is `CarController.FixedUpdate` at 0.42 ms for 13
calls (seven cars, physics at 60 Hz). The game allocates 17 small objects, 564 bytes, per
frame; `GC.Collect` took no measurable time. None of this was worth changing.

## Tried and left out

| Change | Measured | Why it's out |
|---|---|---|
| Static batching for WebGL, every still track renderer marked static | Draw calls 225 → 150, fps unchanged (88.9 vs 90.3), render submission unchanged | No gain on either side of the frame |
| Instanced terrain | 45 fewer draw calls, about 1 fps slower (92.2 vs 93.3) | The instanced path samples a normal map per pixel |
| Terrain shadows off, pixel error 8, base map from 80 m | Within noise | Nothing to gain |
| HDR off | Within noise | Nothing to gain |
| Depth prepass ("depth priming") | Not available | URP turns it off on WebGL |
| A render resolution that drops on big canvases | Not tried | A product decision, not a fix: see below |

## What is left

At 2560 × 1440 the game holds 80 fps on this laptop; at 3840 × 2160 it is 42 fps with
frames over 33 ms. The cost follows the pixel count, and render scale 0.8 is a fixed
fraction of the canvas, so a large fullscreen canvas still costs what it costs. Capping the
internal resolution for large canvases would hold the frame rate there at the price of a
softer picture.

## Running it again

```bash
# Build and serve the web player
Unity -batchmode -projectPath . -buildTarget WebGL -executeMethod Racing.EditorTools.BuildScript.BuildWebGL
cd Builds/WebGL && python3 -m http.server 8777 --bind 127.0.0.1
```

Then open, for example:

- `http://127.0.0.1:8777/?benchmark&w=1920&h=1080&seconds=40`
- `http://127.0.0.1:8777/?benchmark&w=1920&h=1080&seconds=40&ablate=noterrain`
- `http://127.0.0.1:8777/?benchmark&w=2560&h=1440&seconds=40&quality=0`

The result is the `BENCHMARK` line in the browser console, with `BENCHGL` and the `BENCHSHOT`
lines after it. Keep the page in front and the machine idle; run the cases you compare back
to back and more than once. Pass `quality=0` explicitly after any run with `quality=1`, for
the reason above.

For the CPU profile:

```bash
Unity -batchmode -projectPath . -buildTarget Linux64 -executeMethod Racing.EditorTools.BuildScript.BuildProfile
Builds/Profile/TFDPRacing.x86_64 -benchmark -seconds 40 -profile Builds/Profile/bench.raw
Unity -batchmode -projectPath . -executeMethod Racing.EditorTools.ProfileReport.Run \
  -profileRaw Builds/Profile/bench.raw -profileOut Builds/Profile/bench.md
```

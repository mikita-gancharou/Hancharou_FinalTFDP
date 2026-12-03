# Game Design Document

Racing prototype for the TFDP final. Working title to be decided.

- **Engine:** Unity 6000.5.8f1, URP
- **Target:** WebGL build on itch.io (the build graders play); desktop builds are a by-product
- **Players:** 1–2 local players in split screen, AI fills the grid (target 8 cars, fallback 6)
- **UI language:** English
- **Input:** keyboard and gamepad, everything including menus

---

## 1. Pitch

A post-apocalyptic rallycross TV show. Welded-junk cars race short mixed-surface circuits
with jumps, contact, a scheduled train and crates dropped from the air. The cars handle like
cars: weight transfer, tyre slip, drivetrains. Weapons are a tactical layer on top of that,
never the thing that decides a race on its own.

References: FlatOut (contact, destruction, debris), Dirt Rally 2.0 (surfaces, crests, dust),
NFS Most Wanted 2005 (districts, collapsible set pieces), Nitrocross (berms, crossovers,
jumps, joker), Art of Rally (sim-ish handling under a stylized look), Crossout (silhouettes,
bolted-on armor and weapons).

### Pillars

1. **Driving skill decides races.** Items add tactics, not luck. Every attack has a counter:
   dodge it, block it, or drop something behind you.
2. **Everything has a reason in the world.** No item boxes floating in the air and no
   hop-drift. The show drops supply crates, the producers trigger hazards, the drift is a
   real slide.
3. **Weight and contact matter.** A heavy pickup shoves a hatchback around; armor is mass.
4. **Time never bends.** No slow motion or hit-stop anywhere. Big moments are sold with
   camera, sound, particles and on-screen callouts.

### Out of scope

- **Networking.** Considered (8-player LAN) and dropped: contact physics, damage and physical
  crates are the hardest things to synchronize, a browser build cannot do LAN at all, and
  split screen is a hard requirement anyway.
- **Slow motion,** see pillar 4.

---

## 2. Requirement map

The brief grades in three tiers; each tier assumes the previous ones.

| Tier | Requirement | Where it lives |
|---|---|---|
| 4 | Driving: throttle, brake, steering | §4 Driving model |
| 4 | 3D vehicles with movement feedback (wheels, suspension, acceleration) | §5 Cars, §4 |
| 4 | At least one complete circuit: road, corners, limits, start/finish | §9 Track |
| 4 | Laps and positions | §11 Race rules |
| 4 | At least one item that can be picked up and used | §7 Items |
| 4 | Two-player local split screen, one input device each | §14 UI, §12 Camera |
| 4 | UI: laps, position, time, items | §14 HUD |
| 4 | Win and finish conditions | §11 Race rules |
| 4 | ScriptableObjects for vehicles, items and AI | §16 Architecture |
| 7 | AI racers that follow the track and compete | §10 AI |
| 7 | Deeper handling: drift, progressive acceleration, exit boost, terrain | §4 (slip-based drift, torque curve, nitro meter, surfaces) |
| 7 | Offensive, defensive and mobility items | §7 |
| 7 | Item distribution through boxes or interactive elements | §7 Air drops |
| 7 | Vehicles or configurations with different stats | §5 (3 chassis × 2 armor kits) |
| 7 | Audiovisual feedback: acceleration, drift, collisions, items | §13 Audio, §15 Art |
| 7 | Full keyboard and gamepad support, menus included | §14 Controls |
| 10 | Dynamic circuits | §9 (joker, train, flooding, air drops, collapsing tower) |
| 10 | Extra navigation mechanics | §4 Jumps and air control, §9 surfaces, berms |
| 10 | Complex items: contextual, combinable, charge and throw | §7 (direction, hold to charge, position-weighted drops, combos) |
| 10 | Racer interaction: slipstream, pushing, collision effects | §8 |
| 10 | Advanced presentation for start, items, collisions, finish | §12, §13, §15 |

---

## 3. Setting

The show races in the ruins of an industrial zone. Cars are scrap welded into race machines
with bolted-on armor and roof-mounted weapons. The spirit is Crossout and Mad Max, but every
name, logo and car design is our own; no recognizable Mad Max elements.

The TV-show frame justifies the systems:

- **Supply drops:** a show plane drops crates on parachutes.
- **Producers want drama,** so most crates land near the back of the pack. Position-weighted
  distribution is a show decision, not an invisible rubber band.
- **Episodes:** the producers change the track lap by lap (§9.4).
- **Broadcast graphics:** event callouts look like TV lower-thirds (§14).

---

## 4. Driving model

A custom raycast vehicle on a `Rigidbody`. No `WheelCollider`: it is hard to tune, drift is
hard to get right with it, and it gets unstable when the frame rate dips in a browser.

### 4.1 Suspension and tyres

- Four raycast wheels with spring and damper. Forces are applied at the contact points, so
  body roll, pitch and weight transfer come from physics, not animation. Wheel load feeds tyre
  grip.
- **Lateral force** comes from slip angle through a grip curve with a peak and a fall-off
  (simplified Pacejka). Drift emerges from the model instead of being scripted.
- **Longitudinal force** comes from engine torque through the drivetrain, limited by grip:
  wheelspin and lock-up exist.
- **Drivetrain** per car: FWD understeers, RWD oversteers, AWD sits between.
- **Engine and gearbox:** torque curve, rpm, rev limiter, automatic gearbox (manual optional).
- **Handbrake** locks the rear axle to start a slide.
- **Fixed timestep** around 60–100 Hz; 8 cars × 4 rays is cheap.

### 4.2 Surfaces

Each collider maps to a `SurfaceDefinition`: grip multiplier, rolling resistance, drag,
particles, audio, skid marks. The wheel reads the surface from its own ray hit.

| Surface | Character |
|---|---|
| Asphalt / concrete | High grip, tyre squeal |
| Gravel | Lower grip, long slides, dust |
| Mud | Low grip, high drag |
| Water (ford) | Drag spike, spray, brief grip loss |

Off the racing line, gravel has loose stones: less grip for whoever tries to pass around the
outside.

### 4.3 Assists

Per player, chosen in the garage (§14.2): **Arcade**, **Sport**, **Sim**.

- Steering smoothing for digital keyboard input
- Speed-sensitive steering
- Counter-steer help
- Stability and traction control

Sim turns all of them off.

### 4.4 Nitro meter

Filled by driving well, not by pickups:

- Drifting
- Airtime with a clean landing
- Slipstream
- Near misses
- Takedowns

Spent on a strong push. This covers "exit boost" without kart-style mini-turbos.

### 4.5 Launch control

On the grid, hold the revs in a green band when the lights go out for a clean start. Over-rev
and the car bogs into wheelspin.

### 4.6 Jumps and air control

Limited pitch and roll control in the air:

- **Clean landing on four wheels:** keeps speed and adds nitro.
- **Crooked landing:** loses speed and can damage the car.

Jumps reward precision; they are never shortcuts.

---

## 5. Cars

### 5.1 Chassis

| | **Stray** | **Outlaw** | **Mule** |
|---|---|---|---|
| Archetype | 80s rally hatchback with a roll cage | 70s coupe with a V8 | Lifted 4x4 pickup |
| Drivetrain | AWD | RWD | 4x4, heavy |
| Strengths | Light, agile, best on gravel and in the chicane | Fastest on straights | Best in mud and water, best rammer, takes hits |
| Weaknesses | Fragile | Snaps sideways, needs throttle control | Slow to accelerate |
| Silhouette | Low and short, roof light bar | Long hood, supercharger, wide rear tyres | Tall, bull bar, drums and a spare in the bed |
| Engine voice | High-revving four | V8 rumble, supercharger whine | Low bass |

Silhouettes must read at a glance at race distance.

### 5.2 Armor kits

| Kit | Effect |
|---|---|
| **Scrap** | Sheet metal: lighter, faster, less durable |
| **Heavy** | Welded steel and a ram blade: heavier, tougher, slower to accelerate, hits harder |

3 chassis × 2 kits = 6 configurations, all data in `CarStats` and `ArmorKit` assets.

### 5.3 Rig

The same hierarchy for every car:

- **Car**: `Rigidbody`, car controller, reference to `CarStats`
  - **Body**: visual shell; it rolls because the rigidbody rolls
  - **Wheels ×4**: steering pivot, spinning mesh inside
  - **Armor**: `Front`, `Rear`, `Left`, `Right`. Each part has HP and mass and detaches as
    debris
  - **Mounts**: `Roof` (the held item appears here), `Exhaust` (pops, flames), `Engine`
    (smoke, fire), `Lights`

Budget: about 5–10k triangles per car including armor.

### 5.4 Telling cars apart

- **Players:** paint color, roof number, a marker above the car in the other player's view.
  Colors must be colorblind-safe; the number is the backup.
- **AI:** liveries of the show's "teams".

---

## 6. Damage

| Layer | Rule |
|---|---|
| Zones | Front, rear, left, right. Chosen from the contact point in car space |
| Armor | Parts per zone, each with HP and mass. At 0 HP the part detaches as a physics debris piece. Less armor means a lighter, faster car that is easier to hurt |
| Chassis | Takes damage once a zone's armor is gone. Thresholds: smoke and power loss, then fire, then a wreck |
| Wreck | Explosion and respawn on the track after about 3 s. The lost time is the penalty |
| Sources | Car contact (relative normal velocity × mass factor; armored fronts deal more and take less), walls, weapons, explosions, fire, bad landings |
| Takedown | Credited to whoever damaged the car last within N seconds; rewards nitro |
| Repair | Weld plates item; the repair zone inside the joker tunnel (§9) |

Visuals: detached parts, bare rusty metal under the armor, sparks, smoke, fire. No mesh
deformation in the prototype.

---

## 7. Items

### 7.1 Rules

- **Two slots.** One is active; a button swaps them.
- **Direction:** using an item while looking back fires it backward (§14.3). Forward is the
  default.
- **Hold to charge:** range, lock-on or power, depending on the item.
- **The held item is visible on the roof mount,** so rivals can see what you carry.
- **Counterplay:** nothing is unavoidable. A lock-on has a warning indicator, traps can be
  steered around, and weld plates undo damage.

### 7.2 List

| Item | Role | Forward | Backward |
|---|---|---|---|
| **Rocket** | Offense | Shot; hold to lock on | Shot backward |
| **Harpoon** | Offense and mobility | Hook the car ahead and reel yourself in | Hook a chaser and drag it back |
| **Caltrops** | Trap | Lob in an arc; hold for range | Drop under a chaser: puncture, one axle loses grip for a few seconds |
| **Oil can** | Trap | Throw | Slick puddle behind |
| **Weld plates** | Defense | Restore armor | — |
| **Nitrous bottle** | Mobility | Strong burst | — |

### 7.3 Combos (stretch goal)

| Combination | Result |
|---|---|
| Oil + rocket | Burning slick |
| Plates + plates | Temporary heavy armor |

### 7.4 Distribution: air drops

- **Delivery:** once a lap the show plane flies over and drops crates on parachutes into drop
  zones.
- **Crates are physics objects.** They bounce, roll, and can be shoved or shot.
- **Contextual odds:** each `ItemDefinition` carries a weight curve over race position. The
  back of the pack gets more offense and mobility, the leader gets more defense.
- **Placement:** most crates land toward the back of the pack.

---

## 8. Racer interaction

- **Slipstream:** a cone behind each car cuts drag for the follower and fills nitro. Shown
  with wind lines.
- **Contact by angle:**
  - Rear push (ram)
  - Side swipe: sparks and a steering kick
  - T-bone: heavy damage

  Mass and armor decide who wins.
- **Takedowns:** push a rival into a wall or off the bridge to wreck them.
- **Near misses:** passing very close fills nitro.
- **Dust:** cars on gravel leave dust clouds that cut visibility for followers.

---

## 9. Track: Junction

A disused rail yard next to a quarry, rebuilt as the show's arena.

- **Shape:** a figure eight on two levels.
- **Length:** about 1.3–1.5 km a lap, 75–85 s, 3 laps by default.
- **Surface:** roughly half asphalt and concrete, half gravel.
- **Light:** sunset with dust haze; the fog also hides draw distance.

### 9.1 Sectors

| Sector | Level | Identity |
|---|---|---|
| **Arena** | Ground | Show stage, grid, screens, crowd |
| **Quarry** | About 15 m below | Gravel, berms, water, bucket-wheel excavator |
| **Depot** | On an embankment | Concrete, rail wagons, warehouses, water tower, crane |

The depot road crosses over the quarry descent on a bridge: a crossover, Nitrocross style.

### 9.2 Lap walkthrough

| # | Feature | Notes |
|---|---|---|
| 1 | **Start/finish** | Asphalt, grid 2 × 4, show gate with start lights. Long run to T1 |
| 2 | **T1** | Wide (4 cars), double apex, heavy braking zone, asphalt to gravel on exit. First overtaking point and first-lap chaos. Destructible tyre walls |
| 3 | **Descent under the bridge** | Gravel, downhill. You see the bridge you will cross later |
| 4 | **Quarry berms** | Two banked turns, left then right: high-speed drift |
| 5 | **Ford** | Water at the bottom of the quarry: drag and spray |
| 6 | **Blind crest and bridge** | Climb out over a blind crest onto a narrow bridge (2 cars). Pushed off the bridge means wrecked |
| 7 | **Depot chicane** | Concrete between wagons, narrow (2 cars). Second overtaking point, most contact |
| 8 | **Level crossing** | The train (§9.3) |
| 9 | **Warehouse shortcut** | Shorter but tight. The gates only break at speed or with heavy armor; scraping inside costs armor |
| 10 | **Back straight and tabletop** | Fastest part of the lap (3 cars wide), slipstream and nitro. Ends in a tabletop jump, then a gravel berm and the finish |
| 11 | **Joker tunnel** | Under the tabletop, with the repair zone |
| 12 | **Water tower** | Landmark; collapses on the final lap (§9.4) |

### 9.3 Rules of the dynamic pieces

**Tabletop**
- It is on the main line and everybody takes it.
- Clearing it to the down slope keeps speed and adds nitro. Coming up short means landing on
  the table and losing speed.
- It never skips distance; the landing comes well before the next corner.

**Joker**
- Must be taken once per race; skipping it costs +5 s at the finish.
- It is longer than the main line and passes the repair zone, so when to take it is a
  decision: when damaged, when the train is coming, or to get around a pile-up.

**Train**
- Warning: lights, bell and barriers about 5 s ahead.
- It takes about 6 s to pass. Getting hit is an instant wreck.
- The period is not a multiple of the lap time, so it meets the pack at a different place each
  time.
- The schedule runs on race time, and the AI knows it.

**Debris**
- Detached armor and broken props stay on the track, so the track gets messier every lap.
- Capped by a pool for WebGL.

**Limits**
- Tyre walls (destructible), scrap piles, fences.
- Leaving the track triggers an automatic respawn on the nearest spline point; holding the
  respawn button does it manually.

### 9.4 Show episodes

| Lap | Change |
|---|---|
| 1 | Clean track. First train pass |
| 2 | Sluice opened: deeper ford, mud on the berms. Air drop |
| Final | Water tower blown: it falls across the corner by the crossing and closes the outside line. A narrow gap remains; the warehouse becomes the main way through |

### 9.5 Scope

| Core | Stretch |
|---|---|
| Figure eight with bridge and elevation, T1, berms, ford, crest, chicane, crossing and train, tabletop, joker tunnel with repair, dust, debris | Warehouse shortcut, collapsing water tower, sluice episode, excavator and other set dressing, a second configuration of the same venue (different route or reversed) |

### 9.6 How it is built

1. **Terrain first:** sculpt the quarry pit, the depot embankment and the arena. The road
   follows the land, so corners are organic, not drawn with a ruler.
2. **Road mesh** generated along Unity Splines with a few profiles: flat, berm, bridge.
3. **Greybox and drive it** with the real car before any dressing. The track is tuned to the
   handling, not the other way round.
4. **Modules:** road profiles, tabletop, chicane blocks, crossing. Reused for the second
   configuration.
5. **Segment tags** on the racing-line spline: target speed, `jump`, `narrow`, `shortcut`,
   `joker`. Read by the AI and the respawn system.

---

## 10. AI

AI cars drive the same car controller through the same `IDriverInput` as players; only the
input source differs.

- **Racing line:** follow the spline with a speed-dependent look-ahead. Brake from the
  curvature ahead and the segment target speed.
- **Avoidance and overtaking:** raycasts, plus a lateral offset from the line.
- **Items:** fire when a target is in range and in front or behind; drop traps on narrow
  segments; use weld plates when damaged.
- **Joker:** decided by damage, lap and the train schedule.
- **Train:** knows the schedule and waits if it cannot cross in time.
- **Catch-up:** mild, through the drop placement and a small speed allowance. No visible
  cheating.

`AIDriverProfile`: skill (line accuracy, braking margin, reaction time), aggression, item
usage, joker strategy, catch-up strength.

---

## 11. Race rules

- **Laps:** 3 by default, set in `RaceSettings`.
- **Position:** completed laps, then distance along the racing-line spline. The joker branch
  maps onto the main spline by distance, so positions stay honest inside it.
- **Checkpoints:** an ordered list stops cutting; the joker is an alternative branch.
- **Wrong way:** detected from movement against the spline.
- **Finish:** a car finishes after the last lap. The race ends when every player has finished
  (AI finish or get placed by progress). Joker penalties are applied, then results are shown.
- **Results:** position, car, total time, best lap, takedowns, joker penalty.

---

## 12. Camera

| View | Behavior |
|---|---|
| **Chase** (default) | Spring follow; looks partly along the velocity, not the nose, so the slide angle shows. FOV grows with speed. Shake from surface roughness and impacts; a kick on landing. Pulls in under the bridge and in the tunnel |
| **Hood / bumper** | For sim players. No cockpit model needed |
| **Look back** | Held button |
| **Event shots** | Pre-race flyover, finish orbit, fade on respawn. Per viewport, no time scaling |

**Split screen** is horizontal by default; vertical is an option. A horizontally split half is
32:9, so in split mode the FOV drops and the camera moves back to avoid a fish-eye look.
Cinemachine 3 output channels keep the two players' cameras apart.

---

## 13. Audio

### 13.1 WebGL constraints

These are from the Unity 6000.5 manual. Web audio runs on the browser's Web Audio API, not
FMOD.

- **Works:** volume, pitch, rolloff, doppler.
- **Mixer:** groups support volume only.
- **No effects:** no reverb zones, no low-pass.
- **Starts muted:** audio only after the first user input.
- **Procedural audio:** don't count on real-time synthesis; test it in a build first.

So everything is built from samples, pitch and volume. The tunnel echo is its own layer, not
an effect.

### 13.2 Car layers

- **Engine:** 4–6 loops at different rpm, on-throttle and off-throttle sets, crossfaded by rpm
  and pitched within each band. A distinct voice per chassis (§5.1)
- **Transmission:** gear whine in low gears
- **Turbo / supercharger:** whistle under load, blow-off on lift
- **Exhaust:** pops on lift and shifts, synced with a flame VFX
- **Tyres:** per surface. Squeal by slip on asphalt, gravel crunch, mud squelch, water splash
- **Suspension:** thumps on landings and bumps
- **Body:** armor rattle (more armor, more rattle), impacts graded by force, a clang when a
  part comes off, fire crackle

### 13.3 World

- **Train:** a gameplay signal. Crossing bell, horn and rumble are audible before it is
  visible.
- **Plane:** announces the air drop.
- **Show:** crowd, siren.
- **Wind** at speed.
- **Music:** CC0 or royalty-free industrial and rock; ducks during the countdown.

### 13.4 Split screen

Unity allows one `AudioListener`. Other cars and world sounds are placed relative to the
nearest of the two players. Each player's own engine plays non-positional.

Sources: CC0 samples (freesound with the CC0 filter). Fallback for engines: loops
synthesized offline into WAV by a script.

---

## 14. UI

### 14.1 Screens

| Screen | Content |
|---|---|
| **Title** | "Press any button". This press also unlocks browser audio and wakes the gamepad: browsers only see a pad after a button press |
| **Main menu** | Race, Settings, Credits (CC0 attributions), Quit (desktop only) |
| **Join** | "P1 / P2: press A or Enter". Each player claims a device |
| **Garage** | One panel per player with their own cursor: chassis, armor kit, color, stat bars (Speed, Acceleration, Weight, Handling, Armor), turntable preview, assist level |
| **Race setup** | Track and configuration, laps, AI count and difficulty |
| **Race** | Flyover, countdown, race |
| **Pause** | Pauses both players: Resume, Restart, Settings, Quit |
| **Results** | Standings (§11). Rematch, Garage, Main menu |
| **Settings** | Master, Music and SFX volume (mixer group volume works in WebGL), graphics quality, split orientation, km/h or mph, default camera, control reference |

### 14.2 HUD

Each half of the screen is wide and short. Information sits in the corners and the centre is
kept for the road and alerts.

| Area | Content |
|---|---|
| Top left | Position, lap, race time, best lap |
| Top centre | Race progress strip: every car on one line. Used instead of a minimap, which is confusing on a figure eight. Joker status under it |
| Top right | Two item slots, charge bar |
| Bottom left | Top-down car silhouette: four armor zones by color, chassis bar |
| Bottom right | Gear, speed, rpm with redline, nitro. On the grid the rpm bar shows the launch band |
| Centre | Alerts: Train incoming, Wrong way, Takedown, Wrecked, Final lap, Joker required |
| Screen edges | Incoming-threat arrow, for example a rocket from behind |
| World space | Marker over the other player's car; lock-on reticle for rocket and harpoon |

### 14.3 Controls

| Action | Gamepad | Keyboard |
|---|---|---|
| Throttle / brake and reverse | RT / LT | W / S |
| Steer | Left stick | A / D |
| Handbrake | A | Space |
| Nitro | B | Left Shift |
| Use item (hold to charge) | RB | E |
| Swap item slot | LB | Q |
| Look back | Right stick down | C |
| Camera | Y | V |
| Respawn (hold) | View | R |
| Pause | Menu | Esc |

- **Look back + use item = fire backward.** Direction needs no extra button and does not
  clash with the brake on the keyboard.
- **Devices:** one player per device. Keyboard + gamepad or two gamepads.
- **Menu navigation:** confirm with A / Enter, back with B / Esc, tabs with LB / RB or Q / E.
  A selected element always exists, so a mouse click never leaves the gamepad without focus.
  The mouse works as a bonus but is never required.
- **Prompts:** button glyphs follow each player's device (Kenney Input Prompts, CC0).

### 14.4 Style and tech

- **Style:** TV broadcast graphics with a stencilled post-apocalyptic look; events appear as
  lower-third banners.
- **Fonts (OFL):** a stencil face for headings (Saira Stencil One or Black Ops One), a
  condensed face for numbers (Teko or Rajdhani).
- **Tech:** uGUI with TextMeshPro. Per-player cursors in the garage need
  `MultiplayerEventSystem`, which is uGUI only. One canvas per player, bound to that player's
  camera.

---

## 15. Art

- **Look:** stylized low poly with grit. Rust, faded paint, decals (car numbers, the show's
  own logos), vertex ambient occlusion, dust haze.
- **One shared trim-sheet material** for cars and props (rusty metal, paint, rubber, glass):
  cheap for WebGL.
- **Cars get dirty during the race:** mud after the ford, dust after gravel. One shader
  parameter per car.
- **Sources: CC0 only.**
  - Models: Kenney, Quaternius, Poly Pizza
  - Terrain textures: Poly Haven, ambientCG
  - Fonts: OFL
  - Everything is listed in `CREDITS.md`
- **No paid packs.** Their licenses forbid a public repository.
- **Kitbash:** armor plates, pipes, corrugated sheets, drums, tyres, wagons, the water tower.
  Generated by headless Blender scripts and touched up by hand. Blender is not installed on
  the dev machine yet.

---

## 16. Architecture

### 16.1 Principles

- **One car controller,** fed through `IDriverInput`. Player, AI and replay drivers are only
  input sources.
- **Seats:** N seats, each either a local player (with a device) or AI. Two players, the rest
  AI.
- **Data in ScriptableObjects,** behavior in components. Tuning never needs a code change.

### 16.2 ScriptableObjects

| Asset | Holds |
|---|---|
| `CarStats` | Mass, center of mass, drivetrain, torque curve, rpm limits, gear ratios, brakes, handbrake, steering, suspension, tyre grip curves, chassis HP |
| `ArmorKit` | Per-zone armor HP and mass, ram multiplier |
| `ItemDefinition` | Name, icon, role, forward and backward use, hold behavior, effect parameters, drop weight over race position |
| `AIDriverProfile` | Skill, aggression, item usage, joker strategy, catch-up |
| `SurfaceDefinition` | Grip, rolling resistance, drag, particles, audio |
| `AssistProfile` | Steering smoothing, speed-sensitive steering, counter-steer help, stability and traction control |
| `RaceSettings` | Laps, AI count, joker penalty, respawn delay, train timing |

### 16.3 Project layout

```
Assets/Game/
  Scripts/Runtime/   Game.Runtime assembly: data, driving, race, items, AI, UI
  Scripts/Editor/    Game.Editor assembly: project setup, build script, tools
  Tests/EditMode/    Game.Tests.EditMode
  Input/             GameControls.inputactions
  Data/              ScriptableObject instances
  Scenes/            MainMenu, Junction, CarLab (handling test ground)
  Art/ Audio/ Prefabs/ Settings/
Docs/                this document
```

---

## 17. Production order

1. **Skeleton:** project, packages, URP, input, WebGL build and itch.io page from day one.
2. **Car:** handling on the CarLab test ground.
3. **Race loop:** greybox Junction, checkpoints, laps, positions, start and finish, HUD.
4. **Split screen, menus, garage.**
5. **Damage, items, air drops.**
6. **AI.**
7. **Dynamic track, jumps, slipstream, presentation.**
8. **Polish and release.**

A WebGL build goes to a private itch.io page at every milestone, so browser problems show up
early instead of before the deadline.

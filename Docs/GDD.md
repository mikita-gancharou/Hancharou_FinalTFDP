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
scrap-built cars, mounted weapons).

### Pillars

1. **Driving skill decides races.** Items add tactics, not luck. Every attack has a counter:
   dodge it, block it, or drop something behind you.
2. **Everything has a reason in the world.** No item boxes floating in the air and no
   hop-drift. The show drops supply crates, the producers trigger hazards, the drift is a
   real slide.
3. **Weight and contact matter.** A heavy pickup shoves a hatchback around and takes more hits
   before it wrecks.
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
| 7 | Vehicles or configurations with different stats | §5 (3 chassis with their own speed, acceleration, weight and handling) |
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
with roof-mounted weapons. The spirit is Crossout and Mad Max, but every name, logo and car
design is our own; no recognizable Mad Max elements.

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
- **Spawning:** a car placed on the grid or after a respawn starts with its springs at the
  length they reach on the ground, and the bump stop's damping is capped at three times the
  car's weight. Before the 15:42 playtest of 2026-12-04 a car put down a little low was
  thrown into the air during the countdown (the Mule went highest). A race test checks no car
  rises 0.5 m on the grid.
- **Fixed timestep** 60 Hz, so a browser runs one physics step per frame. Wheel spin is
  integrated in 10 substeps inside each step, which keeps stiff tyres stable; 8 cars × 4 rays
  × 10 substeps is still cheap.

### 4.2 Surfaces

Each collider maps to a `SurfaceDefinition`: grip multiplier, rolling resistance, drag,
particles, audio, skid marks. The wheel reads the surface from its own ray hit.

| Surface | Character |
|---|---|
| Asphalt / concrete | High grip, tyre squeal |
| Gravel | Lower grip, long slides, dust |
| Mud | Low grip, high drag |
| Water (ford) | Drag spike, spray off every wheel and a splash on the way in, brief grip loss |
| Dirt (the ground beside the road) | 0.7 grip and a drag of about 1.5 m/s² at 140 km/h, so cutting across it does not pay |

Off the racing line, gravel has loose stones: less grip for whoever tries to pass around the
outside.

### 4.3 Assists

Three profiles exist as data: **Arcade**, **Sport**, **Sim**. Since the playtest of
2026-12-04 every car, player or AI, drives with **Arcade**; the garage no longer offers a
choice, and Sport and Sim stay for the Car Lab.

Two rules hold for every profile. The front wheels always turn the way the stick points.
An aid only nudges the car, with a capped force, while something is going wrong: it never
steers against the stick and never carries the car to an angle of its own choosing.

- Steering smoothing for digital keyboard input
- Steering limit: at speed, full stick toward the turn stops near the angle where the front
  tyres grip best, so full lock on a keyboard does not scrub the front. Counter-steering into
  a slide always gets extra lock, so a slide can be caught
- Stability control: slows a slide while it keeps growing past 8°, with a yaw push of at most
  2.5 rad/s² at full strength. A slide that holds steady or shrinks is left alone
- Traction control and anti-lock brakes. While the car slides and the driver counter-steers,
  traction control steps back, since holding a drift needs wheelspin; with the stick centred
  or into the turn it keeps working and the rear grips again

- Arcade layer (Arcade 1.5 / 1 / 1, Sport 1.15 / 0.4 / 0.6, Sim off):
  - *Grip boost* multiplies every tyre's grip and the steering lock that grip allows. The
    playtester called stock grip "driving on oil", and after the playtest of 2026-12-04
    ("very long braking", "turn in harder") Arcade went from 1.35 to 1.5, its steering
    smoothing from 0.1 to 0.06 s and its yaw push from 0.85 to full. The brakes are half as
    strong again (Stray 7000, Outlaw 9300, Mule 14000 N·m), so the tyres set the stop.
  - *Brake assist* adds a pull along the car's axis, in g, while the brake pedal is down and
    the wheels are on the ground (Arcade 0.6, Sport 0.3, Sim 0). The tyres alone stopped an
    Arcade car from 100 km/h in 28-32 m, and the playtester still called it "very long
    braking"; with the assist and the higher grip it stops in 17-18 m (Sport 23-25 m, Sim
    36-41 m).
  - *Yaw assist* pushes the yaw rate toward the one the front wheels ask for, within what the
    grip can hold, with a capped push (at most 9 rad/s²). The car turns in when the stick
    goes over and straightens itself when it comes back, gravel included. It is off while
    the handbrake is held, so the handbrake still starts a slide. A drift the driver holds
    keeps most of its angle: with the stick against the yaw while the front wheels still point
    inside the front axle's path, the push drops to a fifth. Catching the slide with full
    counter-lock, or letting go of the stick, gets the whole push and straightens the car.
    Arcade grip keeps slides shallower: the heavy Mule holds about 9° on gravel, against 20° in Sim.
  - *Levelling* in the air and on one or two wheels, see §4.6.

Sim has no stability, traction or anti-lock aid. It keeps a little steering smoothing and a
loose steering limit, because those are input settings for a keyboard or a stick.

### 4.4 Nitro meter

Filled by driving well, not by pickups:

- Drifting
- Airtime with a clean landing
- Slipstream
- Near misses
- Takedowns

Spent on a strong push. This covers "exit boost" without kart-style mini-turbos.

### 4.5 Launch control

On the grid, timing is everything: press the throttle the moment the lights turn green for a
launch boost. Hold it before green and the car bogs into wheelspin.

### 4.6 Jumps and air control

In the air the Arcade profile levels the car: wheels down, nose along the flight path,
heading left alone. The stick yaws the car instead of rolling it, so a keyboard player still
holding a turn off a crest does not land on the roof; throttle and brake pitch it a little.
On one or two wheels the same aid rolls the car back onto its wheels before it tips. Sim
keeps the old free pitch and roll control.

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
| Chassis health | 120 | 150 | 200 |
| Strengths | Light, agile, best on gravel and in the chicane | Fastest on straights | Best in mud and water, best rammer, takes hits |
| Roll | | | Centre of mass 0.5 m up and stiff anti-roll bars (20000 / 13000 N/m), so full lock at 80 km/h keeps its wheels down; it rolled onto two wheels before the 15:42 playtest |
| Weaknesses | Fragile | Snaps sideways, needs throttle control | Slow to accelerate |
| Silhouette | Low and short, roof light bar | Long hood, supercharger, wide rear tyres | Tall, bull bar, drums and a spare in the bed |
| Engine voice | High-revving four | V8 rumble, supercharger whine | Low bass |

Silhouettes must read at a glance at race distance.

The stats live in `CarStats` assets; every car drives with the Arcade assist profile (§4.3).

### 5.2 Rig

The same hierarchy for every car:

- **Car**: `Rigidbody`, car controller, reference to `CarStats`
  - **Body**: visual shell; it rolls because the rigidbody rolls
  - **Wheels ×4**: steering pivot, spinning mesh inside
  - **Mounts**: `Roof` (the held item appears here), `Exhaust` (pops, flames), `Engine`
    (smoke, fire), `Lights`

Budget: about 5–10k triangles per car.

### 5.3 Telling cars apart

- **Players:** paint color, roof number, a marker above the car in the other player's view.
  Colors must be colorblind-safe; the number is the backup.
- **AI:** liveries of the show's "teams".

---

## 6. Damage

| Layer | Rule |
|---|---|
| Chassis | One health pool per car, set in `CarStats`: Stray 120, Outlaw 150, Mule 200 |
| Thresholds | Below 60%: smoke and some power loss. Below 30%: fire and more power loss. At 0: a wreck |
| Wreck | Explosion and respawn on the track after about 3 s with half health. The lost time is the penalty |
| Sources | Car contact (relative normal velocity; both cars take the hit), walls, rockets, hazards (a caltrops puncture), bad landings. The train always wrecks |
| Takedown | Credited to whoever damaged the car last within N seconds; rewards nitro |
| Repair | Repair kit item; the repair zone on the joker (§9) restores health over time |

Visuals: sparks, smoke, fire, an explosion on a wreck. No mesh deformation and no parts
coming off in the prototype.

---

## 7. Items

### 7.1 Rules

- **Two slots.** One is active; a button swaps them.
- **Direction:** using an item while looking back fires it backward (§14.3). Forward is the
  default.
- **Hold to charge:** range, lock-on or power, depending on the item.
- **The held item is visible on the roof mount,** so rivals can see what you carry.
- **Counterplay:** nothing is unavoidable. A lock-on has a warning indicator, traps can be
  steered around, and a repair kit undoes damage.

### 7.2 List

| Item | Role | Forward | Backward |
|---|---|---|---|
| **Rocket** | Offense | Shot; hold to lock on. Without a lock it bends gently (35°/s) toward the nearest car in a 20° cone ahead | Shot backward |
| **Harpoon** | Offense and mobility | Hook the car ahead and reel yourself in | Hook a chaser and drag it back |
| **Caltrops** | Trap | Dropped behind; with look-back held, lobbed ahead in an arc (hold for range) | Drop under a chaser: puncture, one axle loses grip for a few seconds |
| **Oil can** | Trap | Dropped behind; with look-back held, thrown ahead | Slick puddle |
| **Repair kit** | Defense | Restore chassis health | — |
| **Nitrous bottle** | Mobility | Strong burst; braking ends it | — |

### 7.3 Combos (stretch goal)

| Combination | Result |
|---|---|
| Oil + rocket | Burning slick |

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

  Mass decides who gets pushed aside; both cars take damage (§6).
- **Takedowns:** push a rival into a wall or off the bridge to wreck them.
- **Near misses:** passing very close fills nitro.
- **Dust:** cars on gravel leave dust clouds that cut visibility for followers.

---

## 9. Track: Junction

A disused rail yard next to a quarry, rebuilt as the show's arena.

- **Shape:** a figure eight on two levels.
- **Length:** about 1.3–1.5 km a lap, 75–85 s, 3 laps by default.
- **Surface:** asphalt with the start straight's grip almost all the way round. Gravel only on
  the straight into the ford and on the joker; concrete only on the bridge deck. Until the
  playtest of 2026-12-04 it was half gravel; the playtester found gravel undriveable and asked
  for asphalt everywhere but there.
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
| 9 | **Warehouse shortcut** | Shorter but tight. Only a fast or heavy car breaks the gates; scraping the walls inside costs chassis health |
| 10 | **Back straight** | Fastest part of the lap (3 cars wide), slipstream and nitro. Flat since the playtest of 2026-12-04 (the tabletop jump threw cars off the map), then the last berm and the finish |
| 11 | **Joker** | A gravel loop beside the back straight, with the repair zone |
| 12 | **Water tower** | Landmark; collapses on the final lap (§9.4) |

### 9.3 Rules of the dynamic pieces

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
- Broken props stay on the track, so the track gets messier every lap.
- Capped by a pool for WebGL.

**Limits**
- Tyre walls (destructible), scrap piles, fences.
- Leaving the track triggers an automatic respawn on the nearest spline point; holding the
  respawn button does it manually. A respawned car is a ghost for 3 s, and on until no other
  car overlaps it: it blinks and drives through the other cars (weapons still hit it). It
  comes back stopped, and in the 16:43 playtest a player at 100 km/h ran into one.

### 9.4 Show episodes

| Lap | Change |
|---|---|
| 1 | Clean track. First train pass |
| 2 | Sluice opened: deeper ford, mud on the berms. Air drop |
| Final | Water tower blown: it falls across the corner by the crossing and closes the outside line. A narrow gap remains; the warehouse becomes the main way through |

### 9.5 Scope

| Core | Stretch |
|---|---|
| Figure eight with bridge and elevation, T1, berms, ford, crest, chicane, crossing and train, joker loop with repair, dust, debris | Warehouse shortcut, collapsing water tower, sluice episode, excavator and other set dressing, a second configuration of the same venue (different route or reversed) |

### 9.6 How it is built

1. **Terrain first:** sculpt the quarry pit, the depot embankment and the arena. The road
   follows the land, so corners are organic, not drawn with a ruler.
2. **Road mesh** generated along Unity Splines with a few profiles: flat, berm, bridge.
3. **Greybox and drive it** with the real car before any dressing. The track is tuned to the
   handling, not the other way round.
4. **Modules:** road profiles, chicane blocks, crossing. Reused for the second
   configuration.
5. **Segment tags** on the racing-line spline: target speed, `jump`, `narrow`, `shortcut`,
   `joker`. Read by the AI and the respawn system.

### 9.7 Track look

Dressing comes from Kenney's Racing Kit (§15) and never changes the driving: everything
below is visual only, without colliders.

- **Road edges:** no kerbs. The bridge keeps its steel railing on a concrete ledge, and red
  and white blocks line two stretches: both sides of the chicane (985–1075 m) and the outside
  of the corner after the ford (760–835 m, left). The blocks that lined every edge went in the
  morning playtests of 2026-12-04: the ground beside them sat 22 cm under the road, a wheel
  dropped into that strip and the car snagged on the blocks. Now the ground meets the road
  edge and the road's collider runs 1.6 m past it as a shoulder sloping 6 cm down, past the
  blocks' feet at 1.2 m, so a car that runs wide rolls onto the verge. The 15:42 playtest cut
  the open chicane flat out and flew off the corner after the ford, so those two stretches
  got their blocks back. The chicane's apexes also moved 2 m further out: its swing had been
  no wider than the road, so a car went through it almost straight at 150 km/h. Loose cones
  on the inside of its bends lasted one playtest (16:43): cars scattered them across the
  level crossing, so the chicane has none now. A test checks that a metre off either edge the drop stays under 8 cm.
  Past 7 m off the road for 1.2 s a car is put back.
- **Ford:** murky brown-green water, mostly opaque and glossy, across the road and a strip either side, with
  a darker layer under it for depth. Past both ends it sinks under the road, so it ends at a
  waterline instead of the rim of a floating sheet.
- **Set dressing,** placed from the centre line (distance along the lap, offset past the
  road edge) and checked clear of both roads and the railway: a covered
  grandstand along the start straight, open stands at T1's exit and above the ford, the start
  gantry (the kit's overhead, carrying the start lights) with chequered flags, a paddock of
  tents and light poles inside the start straight, trees in clumps around the lap.
- **Joker mouth:** loose pylons (4 kg rigid bodies a car sends flying) along the lane's edges and both sides of the gore, green flags at the
  gore's tip and across the lane, and a lit green sign with arrows facing the cars that come up
  to the split. The repair zone further in is green too: green means joker.

---

## 10. AI

AI cars drive the same car controller through the same `IDriverInput` as players; only the
input source differs.

- **Racing line:** the track builder bakes one per path: the line of least curvature 1.5 m
  inside both edges, wide into a corner, the inside at the apex, wide out. The target speeds
  are baked on it, with a third of the berms' bank: a berm leans into its turn and holds a car
  up (counting on all of it sent the bots off at the berms). Where blocks line the road the
  line keeps 2.5 m from that edge. The driver follows it with a speed-dependent look-ahead,
  leaves more room to the edges the faster it goes (2.4 m at 150 km/h), and brakes for the
  target speed a little ahead. Until the morning playtests of 2026-12-04 the bots ran the centre line. Until
  the 15:42 playtest the line was the shortest one, 2 m inside the edges, baked without the
  banks: it ran along the inside edge through the whole of a corner, tighter than the centre
  line (21 m against 30 m in T1), and the bots took every corner 15-20 km/h slower than the
  player.
- **Avoidance and overtaking:** a lateral offset from the line when a car is ahead in the
  same lane; off the line the corners are tighter, so the target speed drops up to 10 %.
- **Items:** fire when a target is in range and in front or behind; drop traps on narrow
  segments; use a repair kit when damaged.
- **Joker:** decided by damage, lap and the train schedule.
- **Train:** knows the schedule and waits if it cannot cross in time.
- **Pace:** the corner speeds come from the track's profile (baked for 0.92 g) scaled to
  the grip the driver's own car really pulls with its assists (0.8 of its tyres' peak; the
  handling bench measures 0.73-0.78 in a steady circle, and at 0.86 the bots went off out of
  the fast exits), then by the difficulty, as a speed factor: Easy 0.82, Normal 0.92, Hard 0.94
  (Hard was 1 after the morning playtests of 2026-12-04; with the racing line of the 15:42 one
  the bots went off 21 times in two laps at 1, and 4 to 10 times at 0.96), and by the driver's skill and braking margin.
- **Braking:** the bots brake for each corner ahead from its own speed (`TrackPath.SpeedFor`),
  with the deceleration their own car can make (its braking grip plus the Arcade brake
  assist, 65 % of it, divided by the braking margin) after a reaction distance. Until the
  15:42 playtest the target speeds were baked with a fixed, gentle braking for every car, and
  the bots lifted long before every corner and looked slow on the straights.
- **Catch-up:** a speed allowance of up to 4.5 % for a driver 150 m or more behind the
  leader, plus the drop placement. No visible cheating.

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
| **Chase** (default) | Spring follow; looks partly along the velocity, not the nose, so the slide angle shows. FOV grows with speed. Shake from surface roughness and impacts; a kick on landing. Pulls in under the bridge |
| **Hood / bumper** | For sim players. No cockpit model needed. The car builder puts a `HoodCamera` mount on each car, 16 cm above the highest part of the body under it, a little over a quarter of the way back from the nose; a fixed offset sat inside the taller bodies |
| **Look back** | Held button. Pressing and releasing both cut at once, no swing. In hood view it shows the chase view turned around |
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

So everything is built from samples, pitch and volume.

### 13.2 Car layers

- **Engine:** 4–6 loops at different rpm, on-throttle and off-throttle sets, crossfaded by rpm
  and pitched within each band. A distinct voice per chassis (§5.1)
- **Transmission:** gear whine in low gears
- **Turbo / supercharger:** whistle under load, blow-off on lift
- **Exhaust:** pops on lift and shifts, synced with a flame VFX
- **Tyres:** per surface. Squeal by slip on asphalt, gravel crunch, mud squelch, water splash
- **Suspension:** thumps on landings and bumps
- **Body:** rattle of loose panels, impacts graded by force, fire crackle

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

Sources: CC0 recordings (BigSoundBank, Kenney, rubberduck; CREDITS.md), cut into loops by a
script outside the project. What the build has now:

- **Engine:** two layers per chassis instead of 4–6: an idle loop and a high loop, crossfaded
  with equal power between 1.4 and 2.4 times idle rpm. Each layer is pitched by rpm over the rpm
  it stands for. Stray: a 1-litre three-cylinder idle and a small car's rev. Outlaw: an AC Cobra
  427 idle and an Aston Martin pulling at about 3300 rpm. Mule: an Iveco diesel, whose rev
  range is squeezed (`soundRpmScale` 0.47) because the recordings stop at twice idle.
- **Tyres and surface:** squeal (real tyres), gravel crunch, wind.
- **Train:** recorded crossing bell while the warning is on, a horn as the train leaves the
  tunnel.
- **Menus:** move, change, confirm and back sounds; they play while the race is paused.
- Countdown beeps are still the synthesised tones.

---

## 14. UI

### 14.1 Screens

| Screen | Content |
|---|---|
| **Title** | "Press any button". This press also unlocks browser audio and wakes the gamepad: browsers only see a pad after a button press |
| **Main menu** | Race, Settings, Credits (CC0 attributions), Quit (desktop only) |
| **Join** | "P1 / P2: press A, Enter or click". Each player claims a device; the mouse goes with the keyboard |
| **Garage** | One panel per player, driven from their own device: Car, Paint, Ready. Stat bars (Speed, Acceleration, Weight, Handling), the car's blurb and a preview car turning on the floor. Every player drives with the Arcade assists; Sport and Sim stay as data for the CarLab |
| **Race setup** | The track, laps and AI difficulty, START RACE, Back. Always six AI drivers. Laps, difficulty and volume are kept between launches (`PlayerPrefs`) |
| **Race** | Flyover, countdown, race |
| **Pause** | Pauses both players: Resume, Restart, Garage, Main menu |
| **Results** | Standings (§11). Rematch, Garage, Main menu |
| **Settings** | Master volume, split orientation, graphics quality (Fast, the web default, or Fancy; named by what they do, so a PC player doesn't pick the heavy one by its name), and the controls as a table: action, keyboard, gamepad |
| **Credits** | The author; Kenney (CC0) for cars, track props and fonts; Unity 6. The full list of sources stays in `CREDITS.md` |

Every menu screen shares one layout: the title bar across the top, dark boxes with their
content left-aligned. No key hints on screens where the controls are plain; a hint line at
the bottom only on Join (how to join) and in a two-player Garage (each readies up on their own
device). The watch-only race (computer drivers only) and the CarLab are kept for tests and
tuning but are not offered in the menu.

### 14.2 HUD

Each half of the screen is wide and short. Information sits in the corners and the centre is
kept for the road and alerts.

| Area | Content |
|---|---|
| Top left | Position, lap, race time, best lap |
| Top centre | Race progress strip: every car on one line. Used instead of a minimap, which is confusing on a figure eight. Joker line under it: "JOKER ONCE PER RACE (+5s IF SKIPPED)", then in the last 160 m before the split a countdown with the side to take ("JOKER IN 90 M >> KEEP LEFT" or RIGHT, read from the joker path), then "IN JOKER"; once the joker is taken the line goes |
| Top right | Two item slots. Under them a line with the buttons: "E use  Q swap" on keyboard, "RB use  LB swap" on gamepad. Charge bar |
| Bottom right | A thin chassis health bar above the speedometer. Gear, speed, rpm with redline, nitro bar labelled with its button (Shift / B). |
| Centre | Alerts: Train incoming, Wrong way, Takedown, Wrecked, Final lap, Joker ahead (first lap) and Last chance: joker (final lap, if not yet taken). Air drops arrive without an alert: the plane and the horn announce them |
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
- **Menu navigation:** confirm with A / Enter, back with B / Esc, left / right changes an
  option. A selected element always exists, so a mouse click never leaves the gamepad without
  focus. The mouse works in every menu but is never required: hovering selects, a left click
  activates, a click on an option's left or right half steps it back or forward, a right click
  goes back. The cursor shows in menus and the pause menu and hides while racing.
- **Prompts:** button glyphs follow each player's device (Kenney Input Prompts, CC0).

### 14.4 Style and tech

- **Style:** TV broadcast graphics with a stencilled post-apocalyptic look; events appear as
  lower-third banners.
- **Fonts (CC0):** Kenney Vector Future for titles, buttons and big numbers, its thin cut
  for body text, hints and small labels. They load from a `Resources` folder so WebGL and
  desktop builds carry them; Unity's built-in font is the fallback.
- **Tech:** uGUI built from code (`UIKit`) with legacy `Text`. There is no EventSystem: the
  menus read the Input System directly, and the mouse is hit-tested against each row. In the
  garage each player's menu answers only to that player's devices. One HUD canvas per player,
  bound to that player's camera.

---

## 15. Art

- **Look:** stylized low poly with grit. Rust, faded paint, decals (car numbers, the show's
  own logos), vertex ambient occlusion, dust haze.
- **One shared trim-sheet material** for cars and props (rusty metal, paint, rubber, glass):
  cheap for WebGL.
- **Cars get dirty during the race:** mud after the ford, dust after gravel. One shader
  parameter per car.
- **Cars:** Kenney Car Kit 3.1 (CC0), in `Assets/ThirdParty/Kenney/CarKit` with its licence
  file. Stray is `hatchback-sports`, Outlaw `sedan-sports`, Mule `truck`. The car builder
  scales each model so its body is as long as the body collider and lines its wheel centres
  up with the physics wheels at rest; the model's wheels sit on the spinning wheel pivots,
  sized to the physics wheel radius. The whole kit is coloured from one palette texture
  (`colormap.png`, point filtered, uncompressed), so paint does not tint the material:
  `CarPaint` repaints the body's palette cells in a copy of the texture, keeping their
  shading, and leaves glass, lights, trim and tyres alone.
- **Track props:** Kenney Racing Kit 1.2 (CC0), in `Assets/ThirdParty/Kenney/RacingKit` with
  its licence file (§9.7 says what goes where). The kit's own materials use the built-in
  Standard shader, which draws pink under URP, so the Junction builder makes URP copies
  with the same colours (read from the kit's `.mat` files) in `Assets/Game/Art/Race/Kenney/`
  and gives each submesh the copy named like its source material. Sizes come from the
  measured bounds of each model, never from an assumed import scale. Props are merged per
  section and material into a few static meshes for WebGL.
- **Shaders:** rough non-metal surfaces (the road, the props, the barriers, most of the
  Kenney copies) use URP Simple Lit; glossy or metal ones, the water and the car bodies keep
  URP Lit. In a browser on a laptop GPU the frame is paid per pixel, and Simple Lit is the
  cheaper pixel with no visible loss at that roughness. `Docs/Performance.md` has the numbers.
- **Sources: CC0 only.**
  - Models: Kenney, Quaternius, Poly Pizza
  - Terrain textures: Poly Haven, ambientCG
  - Fonts: OFL
  - Everything is listed in `CREDITS.md`
- **No paid packs.** Their licenses forbid a public repository.
- **Kitbash:** scrap panels, pipes, corrugated sheets, drums, tyres, wagons, the water tower.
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
| `CarStats` | Mass, center of mass, drivetrain, torque curve, rpm limits, gear ratios, brakes, handbrake, steering, suspension, tyre grip curves, chassis health |
| `ItemDefinition` | Name, icon, role, forward and backward use, hold behavior, effect parameters, drop weight over race position |
| `AIDriverProfile` | Skill, aggression, item usage, joker strategy, catch-up |
| `SurfaceDefinition` | Grip, rolling resistance, drag, particles, audio |
| `AssistProfile` | Steering smoothing, steering limit, stability control, traction control, anti-lock brakes |
| `RaceSettings` | Laps, AI count, joker penalty, respawn delay, train timing |

### 16.3 Project layout

```
Assets/Game/
  Scripts/Runtime/   Game.Runtime assembly: data, driving, race, items, AI, UI
  Scripts/Editor/    Game.Editor assembly: project setup, build script, tools
  Tests/EditMode/    Game.Tests.EditMode: data, prefabs, tyre model, gearbox, controls
  Tests/PlayMode/    Game.Tests.PlayMode: handling bench, scripted runs per car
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

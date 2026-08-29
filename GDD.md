# Emberglide — Game Design & Technical Spec

**Working title:** Emberglide
**Store title:** Emberglide: Dragon Flight
**Platform:** Android (Google Play), **landscape only** (auto-rotate between landscape-left and landscape-right)
**Engine:** Unity 6 LTS (6000.4.0f1), Universal Render Pipeline (mobile settings)
**Developer:** Manas Joshi (MJ4410)
**Status:** Phase 1 (Flight feel) substantially built, gate **not** signed off; Phase 2 (Tech spine) and Phase 3 (Verbs) both started ahead of that sign-off by developer decision — see §12.1, §12.2 and §12.3. Last updated 2026-08-29.
**Document owner:** this file is the single source of truth. If code and this doc disagree, update this doc in the same commit.

---

## 0. Machine-readable status

For any tool or agent picking this project up cold. Everything here is duplicated in prose
further down; this block exists so the state can be read without parsing the whole document.
**Update it in the same commit as the work it describes.**

```yaml
project: Emberglide
engine: Unity 6000.4.0f1
pipeline: URP (mobile tier, plain Forward)
target: Android / ARM64 / IL2CPP / Vulkan (GLES3 fallback)
updated: 2026-08-29
branch: phase-1-flight-feel

phases:
  1_flight_feel:  in_progress   # gate NOT signed off - see §12.1
  2_tech_spine:   in_progress   # measurement stage only - see §12.2
  3_verbs:        in_progress   # gate NOT played - see §12.3
  4_growth:       not_started
  5_world:        not_started
  6_activities:   not_started
  7_polish:       not_started

blocking_gates:
  - "§5.1 criterion 1: cross the island without flapping - NOT demonstrated"
  - "§5.1 criterion 2: three outside testers, 5+ min unprompted - NOT done"
  - "§4: sustained frame rate over a 10-minute device session - NOT measured"
  - "§12.3: each verb has three distinct uses - wired, NEVER PLAYED"

scenes:
  primary_playtest: Assets/_Project/Scenes/Lake_Playtest.unity
  greybox:          Assets/_Project/Scenes/Island_2km.unity
  note: "Lake_Playtest is the Toon Fantasy Nature demo lake plus our dragon rig
         and a 3x3 terrain ring. It is where flight and verbs are judged."

editor_entry_points:            # menu items that build or rebuild scene content
  - "Emberglide/Phase 3/Build Verb Effects"   # flame, roar, puff VFX on the dragon
  - "Emberglide/Phase 3/Seed Braziers"        # Burnable targets for fire
  - "Emberglide/World/Build Water"            # water volumes, splash, ripple
  - "Emberglide/Dragon/Install Speed Lines"   # wind streaks on the render camera
  - "Emberglide/Phase 2/Add Stress Props"     # density stress test

do_not_run:                     # destructive; see §12.4
  - "Emberglide/Playtest/Expand Lake Terrain (3x3)"
  - "Emberglide/Phase 2/Build Island Terrain"
  - "Emberglide/Phase 2/Build Unity Terrain Island"
  - "Emberglide/Phase 1/Build Greybox Island"
  # These regenerate terrain from code and overwrite hand-painted splat and
  # hand-removed trees. The terrain assets on disk are AUTHORITATIVE.

conventions:
  - "Verify from disk, not from memory. An in-memory object that looks right proves
     nothing: read the .unity/.asset back and assert on it."
  - "Effect components are pure observers. They read state and draw; they never touch
     the Rigidbody, the motor, or input. See DragonSpeedLines / DragonVerbEffects."
  - "Vendor assets under Assets/<PackName>/ are never edited in place. Copy into
     Assets/_Project/ and change the copy."
  - "Untracked vendor packages stay untracked. Check scene references before staging."
```

---

## 1. One-line pitch

You are a dragon hatchling on a forgotten island. Ride thermals, breathe fire, hunt, and uncover the island's secrets — and as you explore, you grow from a house-cat-sized hatchling into an ancient wyrm whose shadow makes villagers flee.

## 2. Design pillars

Every feature must serve at least one. If it serves none, cut it.

1. **Weight and momentum.** Flight is energy management, not a joystick. Diving trades altitude for speed; pulling up trades speed for altitude. Thermals give free climb. There is no infinite boost button.
2. **The island rewards curiosity.** XP comes from discovery, not from grinding. The player who pokes at a suspicious rock formation is always progressing faster than the player who farms goats.
3. **Visible growth.** The dragon physically changes. The player can see, at a glance, how far they've come.
4. **Short sessions, long tail.** Any single meaningful action (find a landmark, run a ring race, hunt) fits in 60–180 seconds.

## 3. Non-goals (explicit cut list)

Do **not** build these. They are out of scope for v1.0 and any suggestion to add them should be rejected:

- Multiplayer or online anything
- Nest/base building
- Crafting or inventory management
- Lock-on melee combat, combo systems, or a damage-number RPG layer
- Procedurally generated terrain
- Dynamic/spreading fire simulation
- Dialogue trees, voiced NPCs, or a written story campaign
- Character creator
- Open-ended day-length simulation systems (weather sim, ecosystem sim)
- **Consumable items** (see §9 — Scales buy cosmetics only)
- **Player death, health bars, respawn** (see §5.7)

## 4. Target hardware and budgets

| Metric | Target | Hard limit |
|---|---|---|
| Frame rate | **User-selectable 30/60**, device-tier default (see §4.1) | Must be *stable* at the selected rate |
| Download size (AAB) | **Relaxed — see §4.3** | **200 MB (Google Play base-install cap)** — beyond this requires Play Asset Delivery |
| RAM | < 900 MB | 1.2 GB |
| Draw calls (per frame) | < 120 | 200 |
| Tris on screen | < 350k | 500k |
| Cold start to playable | < 6 s | 10 s |
| Battery | no thermal throttle in a 10 min session | — |

Primary market is India, so **download size and low-end device performance matter more than visual fidelity.** Every art or feature decision is subordinate to this.

### 4.1 Frame rate and quality policy

Sustained 60 fps is usually what *causes* thermal throttle on mid-range hardware, so the two §4 targets conflict if 60 is forced. Resolution:

- Flight feel is tuned at 60 fps in the editor.
- Settings exposes **Quality (Low / Medium / High)** and **Frame Rate (30 / 60)** as two independent user controls.
- On first launch both default by device tier: 60 + High on Snapdragon 8-gen class, 30 + Medium on 6-gen, 30 + Low on 4-gen.
- The hard requirement is **stability at the selected rate**, not the number itself.
- `Application.targetFrameRate` is set in code; `QualitySettings.vSyncCount = 0`.

Quality tier drives, in order of impact: fog distance, shadow distance, LOD bias, texture mip limit, particle budget, MSAA.

### 4.2 Audio quality policy

Audio source quality is **not** to be compromised for size. Size is managed through import settings instead:

- Music: Vorbis, **streaming** load type, quality ~70. A 20-minute score lands around 25 MB.
- Ambience loops: Vorbis, compressed-in-memory.
- Short one-shots (roar, wing-beat, impact): PCM or ADPCM, decompress-on-load.
- Mono for anything positional; stereo reserved for music and 2D ambience.

If the build crosses ~150 MB, move art and audio into **Play Asset Delivery** install-time packs rather than degrading quality. Flag this the moment the threshold is crossed, not at submission.

### 4.3 Download size relaxed (2026-08-21)

**Developer decision: prioritise visual quality over the 150 MB download target.** Lower-end devices get quality tiers later rather than the whole project being held to a small download. This reverses the original "download size matters more than visual fidelity" stance for the *size* half only.

What this does and does not change:

- **Relaxed:** the <150 MB AAB target. Large source assets are acceptable if they make the game look good.
- **Still hard — Google Play's 200 MB base-install cap.** This is a platform limit, not a preference. Crossing it requires **Play Asset Delivery** install-time packs (§4.2). That is a delivery-mechanism change to plan for, not something a quality slider fixes.
- **Still hard — the §4 RAM ceiling (<900 MB target, 1.2 GB limit).** Download size and memory are different constraints, and conflating them is what took the Editor down on 2026-08-21: a single 250 MB `.hdr` skybox in Ultimate Nature – Starter tried to allocate **1 GB** as an uncompressed image and crashed Unity on a 16 GB desktop. No quality tier saves an asset that cannot be loaded at all. **Assets must still be vetted for texture memory, not just file size.**
- **Still hard — fill rate on low-end GPUs.** Alpha-tested foliage and overdraw cost frame rate regardless of download size.

Practical rule going forward: import assets freely for looks, but check the **largest single texture** in any pack before importing it, and downscale or delete anything that would blow the memory ceiling.

## 5. Core mechanics

### 5.1 Flight (the movement verb)

The dragon is always in exactly one state: **Glide, Flap, Dive, Soar, Perched, Ground, Stunned**.

- **Glide** — default. Slowly loses altitude, maintains speed. Steering via virtual stick.
- **Flap** — tap/hold flap button. Consumes stamina at a rate that **scales with speed**: 35% of the stage rate at or below 0.4× cruise, ramping to the full rate at `SoarEntrySpeedRatio` (~1.15× cruise, the same ratio that triggers the speed-lines effect). Clawing up from a slow start is cheap; flapping while already streaking is expensive. Emptying the bar falls back to Glide. Stamina regenerates while gliding and instantly on a thermal.
- **Dive** — pull down past a threshold, wings tuck. Rapid altitude loss, large speed gain, wind FX and camera FOV widen. Diving is how you go fast.
- **Soar** — pull up out of a dive. Speed converts back into altitude at a favourable-but-lossy exchange rate (tune ~0.75).
- **Thermals** — invisible-but-hinted rising columns over hot rock, volcanic vents, and open fields at midday. Entering one gives free sustained climb and refills stamina. Visualised with drifting particles/heat shimmer so a skilled player can read the island's air. Columns are **~60–90 m radius**: at 18 m/s cruise a 35 m column is under four seconds of air, which makes a thermal something you fall out of rather than something you use.
- **Ridge lift** — wind hitting a cliff has nowhere to go but up, producing a band of lift hugging the face. You do not circle in it, you fly *along* it, which turns cliffs and coastline into routes rather than obstacles.
- **Perched** — land on cliffs, towers, rooftops. Landing has a small skill check (approach speed under threshold). Perching regenerates stamina fully and is where stage-up ceremonies happen.
- **Ground** — see §5.6.
- **Stunned** — see §5.7.

**What actually crosses the island (measured, not assumed).** An earlier draft claimed skilled players chain dive→soar to cross the island without flapping. Instrumented testing (see §11.6) shows that is impossible in still air, and the reason is not a bug:

| Technique, 24 s from 210 m | Distance per metre of altitude |
|---|---|
| Straight glide, hands off | **6.61 : 1** |
| Shallow dive-soar porpoise | 5.34 : 1 |
| Hard dive-soar chain | 2.35 : 1 |

Every soar returns only ~75% of the energy the dive spent, like a bouncing ball that never reaches its original height. Chaining therefore *loses* range, and rewarding it would punish the skilled player.

So the division of labour is:

- **Lift (thermals + ridge lift) buys altitude.** This is the island's only free energy and the sole reason flight is sustainable. Confirmed: gliding along a ridge band nets **+1.7 m/s climb with no flapping**, which is what makes the Phase 1 gate achievable at all.
- **Dive→soar buys speed and terrain.** Diving hits 38 m/s against an 18 m/s cruise, and a zoom-climb clears a ridge you could not have glided over. It is for *getting somewhere fast* and *getting over things*, never for range.
- **Chaining pays off only when flown through lift** — dive quickly through sinking air, pull up in rising air. That is genuine soaring technique, and it is a piloting decision the player makes by reading the sky, not something the mechanic grants automatically.

**Flight model.** Speed is integrated from pitch, not scripted per state, so the dive/soar exchange emerges from the physics rather than being faked:

```
gravityTerm = -kGravity * sin(pitch)
if climbing: gravityTerm /= soarEfficiency      // climbing costs extra speed
dragTerm    = -kDrag * (speed² - cruiseSpeed²)  // pulls toward cruise at level flight
speed      += (gravityTerm + dragTerm + flapImpulse) * dt
velocity    = forward * speed + down * glideSinkRate
```

Turning is **bank-to-turn**: the stick rolls the dragon, and yaw rate is derived from the bank angle scaled by current speed. This is what makes flight read as flight rather than as a floating camera.

**Built (flight + HUD, stamina cost curve).** Flap stamina scales with speed between `FlapCheapSpeedRatio` (0.4× cruise, 35% cost) and `SoarEntrySpeedRatio` (1.15× cruise, full cost), so a slow climb is cheap without ever being free.

This started as a hard gate — free below 1.15×, full price above — and that version was exploitable. Flap climb is a **constant vertical rate independent of speed**, while pitching up bleeds speed hard (`gravityTerm = -Gravity · sinPitch / SoarEfficiency`), so holding flap nose-up parks the dragon near `MinSpeed` — 0.33× cruise at Hatchling, permanently under the gate — and climbs ~12 m/s forever at zero cost. That is exactly the free climb button §5.1 says would collapse Pillar 1. A ramp has no floor to sit underneath: the same nose-up hold now empties the bar in 8.4 s.

Separately, exhaustion is now a **latched** flag with hysteresis. When the bar emptied, `IsExhausted` cleared after a single regen tick, so Flap→Glide→Flap toggled every physics step and read as an up-down vibration at speed; re-engage now requires ~25% regenerated (`DragonStamina.RecoverRatio`).

A uGUI stamina HUD (`Hud/StaminaHud`) shows the bar and a marker at that recovery threshold, reading the constant from `DragonStamina` rather than restating it — the marker's only claim is "you can flap again here", so a duplicated literal that drifts makes it lie about the one thing it is for. Wired to `DragonController` on the `Player` tag; replaces the Phase 1 IMGUI debug readout.

**Prototype gate (Phase 1 sign-off):** flying around a grey-box island with no art must already be fun. Falsifiable criteria:
1. I can cross the island without flapping — reading the air, working ridge lift and thermals for altitude and diving for speed — and it feels good.
2. Three outside testers fly for 5+ minutes unprompted.

If not met after three weeks, the project stops. Do not proceed to art or content until this is signed off.

### 5.2 Fire breath (the interaction verb)

- Held button, cone-shaped emitter **locked to the dragon's forward vector**, with mild auto-aim assist toward nearby `Burnable`s (unaimable on a touchscreen otherwise). Consumes a separate fire meter that regenerates over time.
- **Built (Phase 3).** The assist reaches 2.2× the cone half-angle for a single best target, and only when nothing is genuinely inside the cone — so it forgives a thumb without ever firing at something the player was not looking at. Targets are measured to their near edge rather than their pivot, and each is line-of-sight checked so the flame does not pass through hills. The meter is per-stage: Hatchling holds 100 units, spends 30/s and regenerates 10/s — 3.3 seconds of continuous flame against a 10-second recharge.
- Interacts only with objects carrying a `Burnable` component. **There is no fire spread simulation.**
- Uses: light braziers (opens gates), burn thorn walls (opens cave mouths), scorch fields (flushes out hidden creatures/collectibles), cook prey, melt ice (frost-gated content).
- Later stages: longer range, wider cone, faster regen.

### 5.3 Grab and carry (the physics verb)

- **Explicit Grab button.** Pressing it near an object with a `Carryable` component latches it to the talons; pressing again releases. Deliberate pickup and precise drops both matter too much for proximity auto-grab.
- Carry mass affects flight: heavy objects increase sink rate and reduce turn rate. Each stage raises the max carry mass (see §6.1) — a Hatchling cannot lift a goat, which is the point.
- Uses: carry goats/boats/boulders, drop objects on targets, carry a burning log to a distant unlit brazier, deliver items for challenges, fish by skimming water.
- This mechanic is cheap to implement and generates the most emergent fun per line of code. Prioritise it early.
- **Built (Phase 3).** Cargo latches to a talon anchor as a kinematic parent rather than through a joint — a sprung body at 45 m/s dive speed oscillates visibly, and precise drops need the object exactly where the player sees it. Collision between cargo and its carrier is ignored, or grabbing a boulder at speed would stun you on your own cargo (§5.7). Load feeds the flight model directly: at maximum carry mass, sink rate rises to 2.2× and yaw rate halves. Because load is normalised against the stage limit, **being fully loaded feels identical at every size** — what changes with stage is what counts as full.

### 5.4 Roar (the discovery verb)

- Short cooldown, no resource cost.
- Scatters herds (stampede), wakes stone dragons on cliffs, scares villagers indoors. At Ancient stage, the shadow alone does this.
- **Echo hint:** returns a vague directional shimmer and audio cue toward the nearest undiscovered secret within ~150 m. It says *"something is that way"* — it does **not** outline or mark the secret. A free, spammable detector would turn Pillar 2 into "hold roar while flying"; a directional nudge keeps the looking intact while giving a stuck player a recourse.

**Built (Phase 3).** The roar reaches every `RoarReceiver` inside the stage radius with an intensity that falls from 1 at the dragon to 0 at the edge, so a responder can scale its reaction to how close the dragon actually was. The echo hint returns a **flattened bearing only** — no distance, no marker, and deliberately no vertical component, because telling the player the secret is below them is most of the answer. Its 150 m radius is the same at every stage: a bigger dragon must not be better at finding secrets.

### 5.5 Elemental breath unlocks (the gating system)

Unlocked at stage-ups and at story landmarks. Each one **re-opens the whole island**:

- **Ember (default)** — burn.
- **Frost** — freeze waterfalls into climbable/passable walls, freeze water surfaces into landable and walkable platforms, chill lava crusts to walk on.
- **Storm** — charge dead pylons, which raise sunken causeways and open the sunken-city region.

This is the highest-leverage design element in the game: a ~2 km island gets meaningfully explored **three times** at three power levels. Do not cut it.

### 5.6 Ground locomotion

The dragon has **full ground locomotion**: idle, walk, run, turn-in-place, takeoff, landing. Frozen water and chilled lava crusts from §5.5 are genuinely walkable surfaces, and cave interiors can have on-foot sections.

**Built (Phase 3).** `GroundState` reports a `GroundGait` of Idle / TurnInPlace / Walk / Run, which is what the sourced model's ground animation set will be driven from. The awkwardness is authored, not accidental: speed ramps over 0.55 s, turning under way is 0.65× the on-the-spot rate, and **anything over 42° cannot be walked up**. That last rule matters — without it the ground controller quietly becomes a way to walk up the caldera wall that §5.1 wants you to work ridge lift for. Downhill on an over-steep face stays allowed, or a dragon that slid onto one would be pinned there.

Cost, recorded honestly: the sourced dragon model must ship with a **complete ground animation set in addition to the flight set**. Most rigged dragon assets have one or the other, which narrows model selection sharply. Budget roughly +1 week in Phase 3 for the ground controller and the flight↔ground transitions.

### 5.7 Failure and collision

**There is no death, no health bar, and no respawn.** Impact above a speed threshold causes a tumble, a screen shake, a brief loss of control (**Stunned**), and drops anything currently carried. Progress is never lost.

This keeps the game a relaxed exploration toy per §3, while still giving diving a consequence — you can lose your cargo and your momentum, which is the only currency that matters in a game about energy management.

## 6. Growth and XP

### 6.1 Stages

Four discrete stages. **Never lerp gameplay stats continuously with XP.**

The Hatchling is **2.0 m nose-to-tail**. Every other dimension derives from that.

| | Hatchling | Juvenile | Adult | Ancient |
|---|---|---|---|---|
| XP threshold | 0 | 600 | 2,400 | 7,000 |
| Scale | 1.0 | 1.9 | 3.2 | 5.0 |
| Body length | 2.0 m | 3.8 m | 6.4 m | 10.0 m |
| Wingspan | 2.8 m | 5.3 m | 9.0 m | 14.0 m |
| Glide cruise | 18 m/s | 22 m/s | 27 m/s | 32 m/s |
| Dive terminal | 45 m/s | 55 m/s | 65 m/s | 75 m/s |
| Yaw rate | 120°/s | 85°/s | 55°/s | 35°/s |
| Max carry | 25 kg | 120 kg | 500 kg | 2000 kg |
| Camera boom | 6 m | 10 m | 16 m | 24 m |
| Collider radius | 0.6 m | 1.1 m | 1.9 m | 3.0 m |
| Unlocks | Ember | **Frost** | **Storm** | — |

Character notes: Hatchling has a tiny turn radius and fits through narrow cave mouths and rock arches; low stamina, short fire range, low carry mass; fast and nimble. Ancient is enormous, has the widest turns, and cannot enter small spaces at all; villagers flee from the shadow.

Carry mass is doing real design work: a goat is ~40 kg, so the Hatchling carries only fish, relics and branches. Goats unlock at Juvenile; fishing boats (~800 kg) at Ancient. Progression falls out of one number.

Each stage is a `DragonStageData` ScriptableObject holding every value above plus: glide sink rate, flap impulse, max/regen stamina, soar conversion efficiency, fire range/cone/regen, roar radius.

**Within** a stage, a visual-only scale lerp from 1.0 → 1.15 across the XP band gives a sense of constant creep while all gameplay values stay stable.

### 6.2 Size is a trade-off, not a pure upgrade

The hatchling must never feel like a punishment. It is genuinely better at some things (agility, tight spaces). Design rule: **any hatchling-only space must live in the starting region and contain only cosmetic or lore rewards.** Never lock progression behind a size the player cannot return to.

Hatchling-only spaces are **permanently one-way** — there is no shrink mechanic and no stage selector. The cosmetic-only rule is the entire safeguard, and it is not negotiable.

Cave mouth sizing: 3–5 m admits Hatchling only. 8 m+ is general access. 14 m+ admits an Ancient.

### 6.3 XP sources

| Action | XP | Repeatable |
|---|---|---|
| Discover a named landmark (first time) | 150 | No |
| Find a hidden cave / secret | 100 | No |
| Collect a relic or egg | 75 | No |
| Complete a challenge (ring race, herding, cave dive) | 40 | Yes, decaying to 10 |
| First time performing a trick (barrel roll, water skim, max-altitude thermal climb, 3-chain dive-soar) | 50 | No |
| Hunt / eat prey | 10 | Yes, small |
| Chase off a rival wyvern | 30 | Yes, decaying to 10 |

Design intent: **the large numbers are all one-time.** Repeatables exist so a stuck player is never hard-blocked, but decay so farming is never the optimal path.

Tune total available island XP to roughly **130% of the 7,000 needed to reach Ancient** — enough slack to miss things, not enough to make the last stage free.

**Known risk:** these values imply roughly **70 hand-placed one-time discoveries** to reach ~9,100 available XP, against 4 weeks of evenings in Phase 5. Decision: keep the values as written, build the systems against them, and re-tune from playtest data after Phase 4. All values live in ScriptableObjects, so re-tuning is a data edit. If the authoring load proves unrealistic, the first lever is raising per-item XP (secret 200, relic 150) to halve the item count at identical pacing.

**Pacing requirement:** the first stage-up must be reachable within **10 minutes** of first launch. This is the day-1 retention hook, and it must be satisfiable entirely inside the ~400 m starting region.

### 6.4 Stage-up ceremony

Not a toast notification. The dragon lands, curls, glows/molts, camera pulls back to reveal the new silhouette, wings unfurl. ~10 seconds, skippable after first view. This is the best trailer footage in the game and the natural place for a share-screenshot prompt.

**Silhouette approach:** one rigged dragon model, scaled per §6.1, differentiated by swappable horn / spine / wing-membrane attachment props and a per-stage material variant (duller and softer at Hatchling; scarred, darker, glowing seams at Ancient). Since models are being sourced rather than commissioned, four separate models would mean four incompatible rigs and four animation sets — not viable. This gets ~80% of the silhouette change for one animation set.

## 7. The island

Bounded, **hand-crafted**, **2000 m × 2000 m**, with soft edges (storm wall / heavy sea fog) rather than invisible walls.

| Dimension | Value |
|---|---|
| Extent | 2000 × 2000 m |
| Sea level | 0 m |
| Highest peak (caldera rim) | 380 m |
| Soft flight ceiling | ~700 m |
| Storm wall | begins ~100 m past the shoreline |
| Starting region | ~400 × 400 m |
| Thermal column | ~35 m radius, ~350 m tall, +6 m/s climb |

These check out against Pillar 4: crossing the island is ~60 s at Ancient cruise and ~110 s at Hatchling cruise, so *"fly to that landmark"* is itself a 60–180 second action.

**Regions:** starting cliffs and nest → jungle basin → coastal fishing village → volcanic caldera → frozen north ridge → sunken city (Storm-gated).

**8–10 landmarks**, each with a silhouette readable from a kilometre away: a shipwreck impaled on a sea stack, a broken lighthouse, the caldera, a stone dragon graveyard, a waterfall cave, a ruined bridge, a whale-bone arch, the sunken city spires.

**Living island:**
- Goat/deer herds that scatter and stampede
- Whales that breach off the coast
- Fishing villagers who run indoors when the dragon's shadow passes (a shadow-trigger volume — cheap trick, huge feel)
- Rival wyverns: light aerial chases, strafing passes, **no lock-on combat**, and they cannot hurt you (§5.7)
- A leviathan silhouette in the deep water — **ambient threat only, permanently. Not a boss fight, not in v1.1.**

**Day/night cycle:** ~20 minute full cycle. Night reveals bioluminescent forest, different creatures, and glyphs that only glow in darkness. This is a second island for almost free. See §11.3 for how this coexists with baked lighting.

**Prey death** is a stylised poof (embers and feathers), never blood. This keeps the IARC content-rating answers clean, which in turn keeps the AdMob content rating simple — the exact failure that sank the previous submission (§10.2).

## 8. Retention layer

Repeatable 60–120 second activities, each with a leaderboard entry and a natural rewarded-ad slot:

- **Ring races** through natural arches and cave mouths
- **Herding** — drive goats into a pen
- **Brazier chains** — light N braziers before the first goes out
- **Cave dives** — navigate a cave on limited stamina/light
- **Escort** — shepherd a fishing boat past the leviathan

Plus **Photo Mode** (free camera, filters, hide UI). Costs a weekend, produces the entire store listing, trailer, and social marketing.

## 9. Monetisation

Two strictly separate currencies:

- **XP** — earned only by playing. Never sold, never boosted by ads or IAP. This is non-negotiable: the moment an ad sells XP, exploring becomes the slow path and the design collapses.
- **Scales (soft currency)** — earned from challenges and hunting, spent on **cosmetics only** (scale colours, horn shapes, wing patterns, trail FX). No consumables — that would drag an inventory in through the back door, which §3 forbids.

Ads (AdMob):
- **Rewarded** — primary format. Doubles a challenge's Scales payout, or grants a cosmetic roll. Player-initiated only.
- **Interstitial** — sparingly, on return-to-menu only. Never mid-flight.
- **No banner** during gameplay.

## 10. Google Play compliance (learn from the Plane submission)

1. **Set target age to 13+ from day one.** A dragon game will trip Google's child-appeal heuristics. Do not enrol in the Families programme.
2. **Configure the AdMob ad content rating to match the app content rating before the first upload.** A prior title was rejected for exactly this: Families Ad Format Requirements (unclear/unlabeled ads) and Ad Content (ads inconsistent with content rating).
3. Ads must be clearly labelled and closeable; no ads that could be mistaken for gameplay UI.
4. Data safety form, privacy policy URL, and AdMob/UMP consent flow (GDPR + India) configured before submission.
5. The Play developer account predates Nov 2023, so the 12-testers/14-day closed-testing gate does **not** apply. Internal testing → production directly once stable.
6. Reserve the `Emberglide` store name and the package id early (§13).

## 11. Technical architecture

### 11.1 Project setup

- **Unity 6 LTS (6000.4.0f1)**, **URP** (mobile-tier settings, **plain Forward** — not Forward+, which is the Unity 6 default — HDR off, MSAA 2x max)
- Colour space: **Linear**. Graphics API: **Vulkan** primary, GLES3 fallback.
- IL2CPP, ARM64 (+ARMv7 if size budget allows), .NET Standard 2.1
- Target frame rate set explicitly in code per §4.1; `QualitySettings.vSyncCount = 0`
- Input: **Input System** package
- **Addressables** for heavy assets (world streaming approach deferred — see §11.2)
- Physics: minimal layers, dragon on its own layer, aggressive layer collision matrix pruning
- **Git LFS** is configured and active (`.gitattributes` covers models, audio, textures, video, fonts)
- **`com.unity.pipeline` (0.5.0-exp.1)** is installed as a **development-only** dependency so the Unity CLI can drive the Editor live (build the grey-box, recompile, enter Play mode, read the console). It is an *experimental* package — remove it from `Packages/manifest.json` before the first store build.

### 11.2 World streaming — DEFERRED

**Not decided until Phase 1 signs off.** Phase 1 builds on a single throwaway grey-box mesh with no streaming at all, so the flight-feel gate is judged on its own merits.

Candidates, to be chosen at the start of Phase 2:
- **A (leading):** authored mesh terrain split into cells, loaded as Addressable prefab groups. Best low-end performance, slowest to author.
- **B:** Unity Terrain with the six §7 regions as additive scenes. Fastest to author and iterate, heavier at runtime, coarser granularity.

Constraints that apply to whichever is chosen:

- **Prefetch along the velocity vector**, not just around the current position. At 75 m/s Ancient dive terminal, a 256 m cell gives only **3.4 seconds** to async-load the next one — 512 m cells are the likelier answer.
- A **permanently-resident landmark impostor layer** (low-poly silhouettes for the 8–10 landmarks plus a coarse island shape, target 5–10k tris total) that streamed detail chunks fade in over. Without this, §7's "readable from a kilometre away" is impossible, since a 3×3 ring of 256 m cells puts the furthest loaded geometry only ~384 m away.
- Hysteresis band on cell crossing to prevent thrash at boundaries.

**Floating origin is NOT required and has been cut.** On a 2 km island centred on the origin, the maximum distance any point reaches is ~1,414 m, where float precision is entirely fine — the rebase would never fire. Revisit only if the island grows past ~4 km.

### 11.3 Rendering

- **Baked lighting** with a **single day-time bake**. The ~20-minute day/night cycle (§7) is faked: rotate the realtime directional light, and drive skybox, fog colour, ambient and a global time-of-day shader value from the cycle. Baked shadows do not move — this is almost never noticed on organic terrain, and it is the only day/night approach that survives the §4 budgets. (Two-bake blending doubles lightmap memory; realtime lighting blows the budget outright.)
- One realtime directional light, no realtime shadows beyond ~50 m (single cascade). The dragon uses a **blob shadow** so the long camera boom at Ancient scale doesn't push it outside the shadow distance.
- **GPU instancing** for all foliage and rocks. LOD groups on everything with an aggressive final billboard/impostor tier.
- Distance fog is the primary performance dial — exposed as the leading input to the §4.1 quality tier.
- No post-processing stack beyond colour grading + a cheap bloom. No SSAO, no motion blur, no depth of field (except in Photo Mode).
- Water: single custom shader, no realtime reflections (use a reflection probe / cubemap).
- Camera: **Cinemachine** (`CinemachineOrbitalFollow`, Sphere orbit), reversing the original hand-rolled spring arm — see decision 20. Boom length is still per-stage data (§6.1), fed to the orbit radius. Sphere rather than ThreeRing on purpose: ThreeRing interpolates radius between its rings, so sweeping the orbit changes the distance, which is one of the faults that prompted the switch.

### 11.4 Code structure

Feature-first folders under `Assets/_Project/`:

```
_Project/
  Art/            (Models, Materials, Textures, VFX, Audio)
  Data/           (ScriptableObject assets: stages, challenges, landmarks, loot)
  Prefabs/
  Scenes/         (Bootstrap, Menu, Greybox_Island, Island_Master)
  Scripts/
    Core/         (bootstrap, service locator, save system, performance settings)
    Dragon/       (flight state machine, stamina, fire, grab, roar, growth, camera)
    World/        (thermals, day-night, spawners, streaming)
    Progression/  (XP, stages, unlocks, discovery tracking)
    Activities/   (ring races, herding, brazier chains, cave dives)
    UI/           (HUD, menus, photo mode)
    Services/     (ads, analytics, save, audio)
    Editor/       (tooling, grey-box builders, data authoring)
  Settings/       (URP assets, quality tiers, input actions)
```

Conventions:

- `PascalCase` for types and methods, `_camelCase` for private fields, `k` prefix for constants.
- One public type per file, filename matches type name.
- All tunable numbers live in ScriptableObjects, never hard-coded in MonoBehaviours.
- Flight is a **state machine**, not a pile of booleans.
- Systems talk through a lightweight event bus or C# events — no `FindObjectOfType` in gameplay code, no singletons outside `Core/Services`.
- **All UI text uses TextMesh Pro**, English only, with one high-quality display font. Buttons wire through OnClick events.
- Object-pool everything spawned at runtime (VFX, projectiles, prey, pickups).
- Assembly definitions per top-level script folder to keep compile times low.

### 11.5 Save data

JSON to `Application.persistentDataPath`, versioned with a schema number and a migration path. Contains: XP, stage, unlocked elements, discovered landmark/secret IDs, challenge best times, Scales balance, owned cosmetics, settings.

**Local-only for v1.0.** Play Games Services (cloud save + leaderboards) is deferred until the game is clearly going in the right direction. To keep that door open at zero cost, all persistence goes through an **`ISaveBackend` interface** from day one, so PGS drops in later as an additional backend without touching the data model.

Known accepted risk: a reinstall or device change loses progress, and one-time discovery XP is unrecoverable by design.

### 11.6 Flight instrumentation

`FlightProbe` (`Scripts/Dragon/Diagnostics/`, editor-only via `#if UNITY_EDITOR`) creates a synthetic gamepad, runs a scripted input sequence against the live dragon, and reports **distance travelled per metre of altitude spent**, plus a per-tick CSV in the gitignored `Assets/_Scratch/`.

It exists because the Phase 1 gate is otherwise a matter of opinion — and because opinion got the dive→soar claim in §5.1 wrong. Any change to the flight constants should be re-run against `RunGlideBaseline` and `RunDiveSoarChain` before it is accepted.

The Unity CLI drives it headlessly, with no hands on the keyboard:

```
unity command eval --code "Emberglide.Dragon.Diagnostics.FlightProbe.RunGlideBaseline(24f);"
```

### 11.7 Profiling notes

**`get_performance_stats` reports stale draw-call and triangle counts.** Measured 2026-08-21: `drawCalls` and `triangles` returned byte-identical values with Play mode running and stopped (20,924 / 230,674), while `cpuFrameTimeMs` correctly fell from 18 ms to 0.6 ms. Only the frame timings are live. Do not tune against the draw-call figure from this API — it nearly sent a whole optimisation pass in the wrong direction.

**Trustworthy in-editor reading (2026-08-21):** CPU frame 18–22 ms, GPU frame 5–6 ms. The game is **CPU-bound with the GPU roughly three-quarters idle**, which points at draw-call submission and script cost rather than fill rate or shading. Editor overhead inflates CPU, so treat this as a shape, not a number.

For real figures use `PerformanceHud` in a device build (§11.6), which reports mean, 1% low and worst frame, and is the only source that reflects the actual target hardware.

### 11.8 Android install workflow

Sideloading a new build over an old one has produced a **package conflict**, requiring the old app to be uninstalled first (2026-08-21). Both builds carried an identical signature — the standard Android Debug certificate, from a keystore unchanged since 2022 — so a signature mismatch is ruled out. The likeliest remaining cause is the OEM ROM refusing an update that arrives from a different installer source than the original; MIUI and similar skins do this routinely.

Consequences and mitigations:

- **`bundleVersionCode` auto-increments on every Android build** (`BuildVersionIncrementer`). It was previously stuck at 1 forever, which made two APKs indistinguishable on the device, and Play rejects uploads whose version code has not increased (§10).
- **`adb install -r` over USB is the reliable path** — an in-place update that avoids installer-source checks. Browser sideload over LAN is the fallback when the phone is not tethered.
- **This becomes a real problem at Phase 4.** Once save data exists (§11.5), uninstalling in order to update wipes XP, stage and discovery progress — all of it one-time-only and unrecoverable by design. Either the install route is fixed before then, or testing needs a save-export path.
- Signing is still the **debug certificate**. A release keystore is required before any Play upload, and must be created by the developer through Unity's Keystore Manager since it carries a password.

## 12. Build order

Each phase ends in a playable build on a real mid-range Android device. Do not start a phase before the previous one is signed off.

| Phase | Weeks | Deliverable | Sign-off criteria | Status |
|---|---|---|---|---|
| 1. Flight feel | 2–3 | Grey-box island, glide/flap/dive/soar/thermals, spring-arm camera, controls | **Both §5.1 gate criteria met.** If not, stop the project. | 🟡 In progress |
| 2. Tech spine | 3 | Streaming decision, chunk streaming, impostor layer, addressables, profiled on device | Holds the selected frame rate flying at max speed across the island | ⬜ Not started |
| 3. Verbs | 2 + 1 | Grab & carry, fire breath + burnables, roar, **ground locomotion** | Each verb has at least three distinct uses in the grey-box world | 🟡 In progress |
| 4. Growth loop | 2 | XP, four stages, stage-up ceremony, one gated element (Frost) | Revisit loop demonstrably makes old areas feel new. **Re-tune §6.3 here.** | ⬜ Not started |
| 5. World build | 4 | Regions, 8–10 landmarks, wildlife, villages, day/night, lighting bake | Island readable and navigable without a minimap | ⬜ Not started |
| 6. Activities & meta | 3 | Ring races, herding, brazier chains, cave dives, Scales, cosmetics | A 3-minute session feels complete | ⬜ Not started |
| 7. Polish & ship | 2 | Audio, HUD, photo mode, ads + consent, settings, store listing, trailer | Passes compliance checklist in §10 | ⬜ Not started |

Roughly **3–4 months** of evenings and weekends alongside a full-time job.

### 12.1 Phase 1 progress

Last updated 2026-08-20. Phase 1 is **not signed off** — see the gate below.

**Built and verified:**

- ✅ Flight state machine — Glide, Flap, Dive, Soar, Perched, Ground, Stunned
- ✅ Pitch-integrated flight model; drag derived from the §6.1 table, verified exact for all four stages
- ✅ Four `DragonStageData` assets, generated from the §6.1 table
- ✅ Thermals **and** ridge lift (`ILiftSource`); ridge lift measured at +1.7 m/s climb with no flapping
- ✅ Grey-box island, 2000 × 2000 m, generated by editor menu item and regenerable
- ✅ Hand-rolled spring-arm camera with speed-driven FOV
- ✅ Collision → stun → drop cargo (§5.7); graze scrubs speed
- ✅ Desktop dev controls (keyboard + gamepad)
- ✅ **Touch controls** — virtual stick + Flap/Fire/Roar/Grab (§14). Built on the Input System's on-screen controls pointed at gamepad control paths, so touch arrives through the *same* actions as keyboard and gamepad — there is no second input path to keep in sync.

  **All four buttons now drive a verb.** Verified in Phase 1: a FLAP press drives Glide→Flap with the dragon climbing and stamina draining, and a stick drag drives 57.5° of pitch. Fire, Grab and Roar were dead until Phase 3 consumed them (§12.3); building the layout early meant the thumb positions could be judged as a whole, and Phase 3 was then only "consume an input that already arrives" rather than also a UI job. That paid off exactly as intended.
- ✅ TextMesh Pro essentials imported (§11.4)
- ✅ `FlightProbe` instrumentation (§11.6)
- ✅ Quality / frame-rate policy code (§4.1)

- ✅ **Android player settings** — IL2CPP, ARM64, Vulkan primary with GLES3 fallback, Linear colour, landscape-only (portrait rotation disabled), package id `com.lightning.android.emberglide`. The template's `com.UnityTechnologies.…` identifier was still in place and would have shipped as a Unity Technologies bundle.
- ✅ **First Android APK built** — succeeded with 0 errors. **34 MB** against the §4 target of <150 MB, so there is generous headroom for art and audio before Play Asset Delivery becomes relevant.
- ✅ Touch controls confirmed working in the Device Simulator and on a real phone (2026-08-20)
- ✅ **Free look** — right-half drag surface orbits the camera with auto-recentre (§14). Added after on-device testing showed the fixed chase camera was too restrictive for spotting landmarks.

**Still required before Phase 1 can be signed off:**

- ✅ **Free look flown on device** — confirmed good by the developer (2026-08-21). Sensitivity and recentre timing to be refined later; not blocking.
- ❌ **Gate criterion 1** — an island crossing with no flapping. Flight *feel* was confirmed good by the developer on device (2026-08-20), but the no-flap crossing itself has not been demonstrated.
- ❌ **Gate criterion 2** — three outside testers flying 5+ minutes unprompted.
- ❌ **Sustained frame rate and thermal behaviour** — §4 requires no throttle across a 10-minute session; nothing has run that long on hardware.

**Known rough edges, deliberately not yet addressed:**

- Landing needs a precise flare (bleed below 12 m/s, then level off). Works, but fussy — first tuning candidate.
- Ground-collision response at glancing angles is crude.
- `GroundState` has no animation and is untested on device. The controller itself was rebuilt in Phase 3 (§5.6); the animation set waits on a sourced model.
- Sink rate is constant regardless of speed. A real glide polar (sink rising with airspeed) would make speed management meaningful and give dive-soar chains more reason to exist — see §5.1.

### 12.2 Phase 2 approach — measure before architecting

**Phase 2 starts with a measurement, not an architecture.** §11.2 assumed chunk streaming is required, but that was never validated. A hand-crafted 2 km island at mobile-tier detail is well within what phones ship fully loaded, and chunk streaming is weeks of work plus a permanent complexity tax on every future world edit. Phase 2's own sign-off criterion — *"holds the selected frame rate flying at max speed across the island"* — is a measurement. So we take it first, and let the numbers decide whether streaming is built at all.

**The stress test** (`Emberglide/Phase 2/Add Stress Props`) populates the grey-box at roughly real island density: ~2,400 props over the land area, each with a two-tier LOD group (≈768 tris → 12 tris → culled) and a GPU-instanced material, shadows off. Total scene renderers go from 123 to ~5,000. This mirrors how foliage and rocks would actually ship (§11.3), so the number means something.

**Read the 1% low, not the mean.** A build averaging 60 fps while hitching to 20 every few seconds feels broken; the mean hides exactly the thing players notice. `PerformanceHud` reports mean, 1% low and worst frame, and ships in device builds because that is the only way to read them without a tethered profiler.

**Preliminary editor reading** (2026-08-21, High quality, *not* representative of a phone — editor overhead inflates it and desktop hardware deflates it): mean 52 fps, 1% low 28 fps. Enough to say the populated island is not free, not enough to conclude anything. The device number is the one that counts.

Decision rule once the device number is in:

- **Holds target with headroom** → skip chunk streaming entirely. Keep the world one scene, spend Phase 2 on the landmark impostor layer and LOD/batching discipline instead.
- **Close but hitching** → fix LODs, culling, batching and fog distance first. These are cheaper than streaming and usually sufficient.
- **Genuinely over budget** → build streaming, and let the profile say what granularity is needed. The §11.2 constraints still apply: velocity-vector prefetch, ~512 m cells (256 m gives only 3.4 s of warning at 75 m/s), hysteresis, and a resident landmark impostor layer.

### 12.3 Phase 3 progress

Last updated 2026-08-25. **Started ahead of the Phase 1 gate**, the same developer decision recorded for Phase 2 in §12.2, and it carries the same risk: if criterion 1 fails and the flight model has to change, the verbs are built on top of it. They are deliberately decoupled — every verb is a component driven from `DragonController`, not a flight state — so a flight retune should not reach them.

**Built:**

- ✅ **Fire breath** (§5.2) — `DragonBreath` + `Burnable`. Cone with edge-measured targets, capped multi-target, line-of-sight per target, per-stage meter with a refire threshold so an empty meter does not stutter.
- ✅ **Grab and carry** (§5.3) — `DragonCarry` + `Carryable`. Explicit toggle, mass gate against the §6.1 limit, cargo-vs-carrier collision ignored, load fed into sink and yaw.
- ✅ **Roar** (§5.4) — `DragonRoar` + `RoarReceiver` (`RoarScatter`, `RoarWake`), plus the echo hint over `Discoverable`.
- ✅ **Ground locomotion** (§5.6) — gaits, acceleration ramp, turn-in-place, 42° slope limit, coyote time into Glide.
- ✅ **Verb sandbox** (`Emberglide/Phase 3/Build Verb Sandbox`) — the nine gate uses, built as grey-box primitives.
- ✅ Debug HUD reads fire meter and target, cargo and load, roar cooldown and echo bearing, and gait.

**Two design decisions worth keeping:**

- **Verb input is latched in `Update` and consumed in `FixedUpdate`.** `WasPressedThisFrame` is a frame question; FixedUpdate may run twice in a frame or not at all. Read directly there it would eat grabs on a slow frame and double them on a fast one. Everything else the dragon does runs on the physics clock, so the presses are queued to meet it rather than the verbs being moved off it.
- **No fire-spread simulation, exactly as §5.2 says.** A `Burnable` is a switch with a fuse. The one exception is contact ignition (`ignitesOthersWithin`), which exists solely to make "carry a burning log to an unlit brazier" work, and it is proximity-based rather than collision-based because a carried log is kinematic and parented — precisely the contact case Unity does not reliably report.

**Not done:**

- ❌ **The gate itself.** The nine uses exist and are wired; none has been played. The criterion is "each verb has at least three *distinct* uses", and distinctness is a judgement that has to be made with a controller in hand.
- ✅ **Placeholder VFX and audio** (2026-08-26). Predicted here and duly necessary. `DragonVerbEffects` is a pure observer of verb state — no verb depends on it — and every effect is sized from the *same* stage data the verb uses, so what the player sees is what the code tests: measured at Hatchling, the flame cone draws at 11° against `FireConeDegrees` 22 halved, reaches 8 m against `FireRange` 8, and the roar pulse reaches 60 m against `RoarRadius` 60. Audio is synthesised at runtime (`PlaceholderAudio`) rather than sourced, so it adds no download weight and cannot be shipped by accident. Phase 7 still owns the real thing against the §4.2 quality bar.
- ❌ **Ground animation set** — blocked on sourcing a model with both flight and ground rigs (§5.6 budgets +1 week for this).
- ✅ **Talon anchor** (2026-08-26). The sourced rig supplies `L Foot`, `R Foot`, `L/R Hand` and `Finger0`, so the condition this was waiting on is met. The anchor sits at the MIDPOINT of the two feet, 0.15 m below, parented to the pelvis rather than to either foot — a raptor carries under its body between both talons, and hanging cargo off one foot would swing the load with that leg's walk cycle. `DragonCarry` finds it by name, because that component is added at runtime and so has no inspector to assign in; a missing anchor degrades to the old root behaviour rather than breaking.
- ❌ **Touch buttons untested against live verbs.** They deliver input (§12.1); nothing has confirmed the thumb layout still works when the buttons actually do something.

**Verb effects, second pass (2026-08-29).** The first pass was wired correctly and looked wrong, for reasons that were all one class of mistake: a value set in code that a human would have set through an inspector.

- `_Surface` and `_Blend` alone do **not** make a URP material transparent. They are inputs the material *inspector* reads before it writes `_SrcBlend`, `_DstBlend`, `_ZWrite` and the surface keyword, and nothing runs the inspector on a material built in code. Fire and roar were rendering fully opaque with depth write on.
- `_Blend` is an **enum**, not a boolean: `0` Alpha, `1` Premultiply, `2` Additive. Passing `1` for "yes, blend" gives premultiplied.
- The builder purged stale effects only under its own root, but reparented the flame to the head bone immediately after creating it — so every rebuild added another flame. Four had accumulated.

**The dragon model already shipped a fire breath that nothing was driving.** `FireBreath Hard` with `FireBreath Soft` nested inside it, on a `Fire Point` bone, on proper plasma materials, with `rateOverTime = 0`. `VerbEffectsBuilder` now prefers a model's own breath and only builds primitives when there is none. `DragonVerbEffects.ShapeFlameToStage` stretches **every layer** to `FireRange` / `FireConeDegrees`, each keeping its own authored lifetime — shaping only the root left the soft shell at 3.4 m while the core reached 8 m.

Malbers authored that flame on plain `URP/Unlit`, which has **no particle support**, so it ignored the UV stream feeding texture-sheet animation and every billboard sampled the whole 10×5 sheet at once. The visible symptom was square particles. Fixed by copying to a particle shader in our own folder — never by editing the vendor material, which a reimport would silently revert.

**Roar** gained a shockwave ring sized to `RoarRadius`. The motes say *something happened*; one expanding edge says *how far it reached*, which is the volume `RoarReceiver` actually tests.

**Braziers** (`Emberglide/Phase 3/Seed Braziers`) exist because Lake_Playtest contained zero `Burnable`, `Carryable` or `RoarReceiver` objects — the verbs were firing into an empty world and read as dead buttons. `BrazierVisual` shows the **fuse**, not just the result: a `Burnable` needs ~1.2 s of continuous flame, and with the cone locked to the dragon's forward vector, telling "I am hitting this" from "I am missing" is the whole skill of the verb. Spacing is set by the data — Hatchling `FireRange` is 8 m, so targets are passed one at a time, not swept.

### 12.4 Playtest world and feel work (2026-08-29)

Not a phase of its own — this is Phase 1 and Phase 3 work done in `Lake_Playtest`, recorded here because it changed scene content and world rules rather than the design.

**Speed lines** (§5.1, §11.3). `DragonSpeedLines` on the *rendering* camera. Particles, not a radial blur: §11.3 allows colour grading and a cheap bloom and nothing else, and stretched billboards cost a few hundred transparent quads and no full-screen passes. Emitted from a **ring**, so they stay in the periphery rather than covering the dragon, and the ring is **aimed at the dragon** rather than down the camera's forward axis — the rig frames the dragon high, so a ring on the camera axis converges several degrees below it and reads as belonging to something else.

**Water is no longer a floor** (§5.5). Every imported water plane was a solid `MeshCollider` on the Water layer, and `DragonMotor._groundMask` was `~0` — three independent conditions, all true, so the lake was a surface the dragon stood on. All three are fixed; fixing only the collider would have left the mask ready to make the next one a floor again. §5.5 already implied this: Frost "freezes water surfaces into landable and walkable platforms", which means nothing unless unfrozen water is not one.

`WaterVolume` is a queryable registry rather than trigger callbacks, because a trigger reports that entry happened but not **where the surface is** — at 34 m/s the dragon covers 0.57 m per frame, so a splash placed at the dragon's position on the event frame sits visibly under or over the water. `DragonWater` interpolates the crossing point between frames and emits there. It is a pure observer: water resistance is deliberately absent, because slowing the dragon is the flight model's business and there is no swim state in this document to hang it off.

Measured basin depths: centre lake **2.19 m**, Lake1_E **2.00 m**, Puddle_W **−6.66 m** — the puddle's plane is buried inside the hill and will do nothing until that basin is carved.

**Two placeholder-art lessons worth not repeating:**

- **`Mathf.SmoothStep` is not GLSL `smoothstep`.** Unity's interpolates *between* its first two arguments, so `SmoothStep(0.28, 0.62, 0)` returns `0.28`. Used as an edge function it never reaches 0 or 1: the droplet texture came out with alpha 219 at its centre and 97 in its corners, a near-flat wash that drew the particle quad as a visible rectangle. `PlaceholderArt.Ramp` is the real edge function.
- **Particle textures get no mipmaps.** A 64×64 sprite drawn at a few pixels selects a high mip, where a small bright shape on a clear background has averaged into a dim uniform block covering the quad.

**Terrain.** The 3×3 ring around the authored centre tile is stitched by `TerrainGroupStitcher`, because `Terrain.SetNeighbors` is runtime-only state that is never serialised — a one-shot editor script appears to work and comes back empty on reload. Two ring tiles (W, E) have been replaced with terrain from other demo scenes. **The terrain assets on disk are authoritative and hand-edited; the generators must not be re-run.**

## 13. Naming

If `Emberglide` is taken on the Play Store or as a package name, fall back in this order: **Wyrmwind**, **Ashwing**, **Skyhatch**, **Windborne Isle**.

Package id: `com.lightning.android.emberglide` (lowercased — Play package ids are case-sensitive and conventionally all-lowercase).

## 14. Controls

Landscape, two thumbs:

| Control | Placement | Action |
|---|---|---|
| Virtual stick | Left thumb | Steer. Pull down past threshold → Dive. Pull up out of a dive → Soar. |
| Flap | Right thumb | Climb + speed burst, costs stamina |
| Fire | Right thumb | Held; fire cone |
| Roar | Right thumb | Scatter / scare / echo hint |
| Grab | Right thumb | Explicit grab / release |
| Free look | Right half of screen, drag on empty space | Orbits the camera around the dragon. Camera-only — it never affects flight. Auto-recentres ~1.1 s after release, because a player who glances sideways must never be left flying blind. The drag surface sits *behind* the button cluster, so a press that lands on a button goes to the button. |

**Tilt steering ships post-launch**, not at v1.0. It needs its own calibration, dead-zone, recentre and accessibility handling, and it competes with the four-button layout. The stick feel must be locked first.

Editor/desktop bindings for development: WASD or left stick to steer, Space to flap, LMB to fire, R to roar, E to grab.

## 15. Decisions log

Closed questions, with the reasoning that closed them. Do not reopen without a new reason.

| # | Question | Decision |
|---|---|---|
| 1 | Day/night vs baked lighting | Single bake + driven sky/fog/ambient + rotating sun (§11.3) |
| 2 | Four stage silhouettes | One rigged model, scaled, + attachment props + material variants (§6.4) |
| 3 | World streaming tech | Deferred to start of Phase 2 (§11.2) |
| 4 | Fail state | No death; hard impact = tumble, stun, drop cargo (§5.7) |
| 5 | Frame rate vs thermals | User-selectable Quality + FPS, device-tier default (§4.1) |
| 6 | Control layout / grab | Stick + 4 buttons, explicit grab (§14) |
| 7 | XP economy scope | Keep as written, re-tune from playtest data after Phase 4 (§6.3) |
| 8 | Cloud save / leaderboards | Local-only now, behind `ISaveBackend` for later PGS (§11.5) |
| 9 | Ground locomotion | Full walk / run / turn (§5.6) |
| 10 | Tilt controls | Post-launch (§14) |
| 11 | Roar echo ping | Directional hint only, ~150 m, no outline (§5.4) |
| 12 | Localisation | English only, TMP, one strong display font (§11.4) |
| 13 | Hatchling scale | 2.0 m nose-to-tail; island 2000 × 2000 m (§6.1, §7) |
| 14 | Prey death | Stylised poof, no blood (§7) |
| 15 | Audio vs size budget | Quality uncompromised; size managed via import settings and PAD (§4.2) |
| 16 | Leviathan | Ambient forever, never a boss (§7) |
| 17 | Consumables | Cut; Scales buy cosmetics only (§9) |
| 18 | Floating origin | Cut — unnecessary at 2 km (§11.2) |
| 19 | Landmark visibility | Resident impostor layer added (§11.2) |
| 20 | Camera | **Reversed 2026-08-26.** Was a hand-rolled spring arm; now Cinemachine (`CinemachineOrbitalFollow`, Sphere orbit). The hand-rolled boom worked, but its free-look orbit did not: it was built from the dragon's forward axis, so once the dragon tilted onto slopes the orbit canted with it, and its collision handling shortened the boom mid-sweep. Auto-recentre (§14) and speed-driven FOV (§11.3) stay ours in `DragonCameraLook` — Cinemachine has no opinion on either. |
| 21 | Hatchling-only spaces | Permanently one-way; cosmetic-only rule is the safeguard (§6.2) |
| 22 | Orientation | Landscape, both directions (header) |
| 23 | Dive-soar cannot beat gliding for range | Add rising air rather than fudge the physics: ridge lift along cliffs + wider thermals. Chains buy speed and terrain; lift buys altitude (§5.1) |
| 24 | Flap stamina at low speed | **Ramp, never a gate.** Cost scales from 35% at 0.4× cruise to full at 1.15×. A free band below a threshold is exploitable: flap climb is a constant vertical rate independent of speed while pitching up bleeds speed hard, so a nose-up hold parks near `MinSpeed` — permanently under any threshold — and climbs ~12 m/s for nothing (§5.1) |
| 25 | Speed effect | Peripheral ring of stretched particles aimed at the dragon, not a radial blur. §11.3 forbids extra full-screen passes; the ring keeps the dragon readable (§12.4) |
| 26 | Water | Not walkable. Volumes are a queryable registry, entry is splash + ripple only, and **no water resistance** — slowing the dragon belongs to the flight model, and there is no swim state (§12.4) |
| 27 | Imported pack assets | Never edited in place. Copy into `Assets/_Project/` and change the copy; a package reimport silently reverts in-place edits and the fix is invisible to anyone reading this project's art (§12.3) |

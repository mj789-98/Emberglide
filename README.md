# Emberglide

A dragon flight game for Android, built in Unity 6 with URP.

You are a dragon hatchling on a forgotten island. Ride thermals, breathe fire, and uncover the island's secrets. The full design has you growing from a hatchling into an ancient wyrm as you explore.

**[Watch the gameplay video (18 seconds)](https://github.com/mj789-98/Emberglide/releases/tag/gameplay-video)**

> **Status: in-development prototype.** Flight, fire breath, grab and roar are playable. Growth, the full island and activities are designed but not built yet. Some effects and sounds are placeholders.

## What's in the prototype

- **Flight built on momentum.** Diving trades height for speed, and pulling up trades speed back for height. Flapping costs stamina. Thermals and ridge lift give free climb.
- **State-driven dragon.** Glide, Flap, Dive, Soar, Perched, Ground and Stunned are separate states on top of a physics-based motor.
- **Three verbs.** Fire breath burns targets, grab carries objects whose weight affects flight, and roar triggers reactions in the world and hints at undiscovered things nearby.
- **Water.** The dragon can enter water, with splash and spray effects.
- **Mobile controls.** On-screen stick and buttons, plus a drag area for free look.
- **Performance options.** Selectable 30/60 fps and quality tiers.

## Controls

| Action | Touch | Keyboard / mouse | Gamepad |
|---|---|---|---|
| Steer | Left stick | WASD or arrow keys | Left stick |
| Dive | Pull the stick down | S or down arrow | Left stick down |
| Flap | FLAP | Space | South button (A / Cross) |
| Fire | Hold FIRE | Hold left mouse button | Right trigger |
| Roar | ROAR | R | North button (Y / Triangle) |
| Grab / release | GRAB | E | East button (B / Circle) |
| Sprint | - | Left Shift | Left stick press |
| Free look | Drag the right half of the screen | - | - |

Pull up out of a dive to soar.

## Getting started

**You need:** Unity `6000.6.0f1` with Android Build Support (for device builds), and [Git LFS](https://git-lfs.com).

The game is on the `phase-1-flight-feel` branch. `main` only has the initial Unity template.

```bash
git lfs install
git clone -b phase-1-flight-feel https://github.com/mj789-98/Emberglide.git
```

Open the folder in Unity Hub, then open a scene from `Assets/_Project/Scenes`:

| Scene | What it is |
|---|---|
| `Lake_Playtest` | Main playtest scene. **Needs an extra asset pack, see below.** |
| `Island_2km` | 2 km island test scene |
| `Island_Forest` | Forest island scene |
| `Greybox_Island` | Early grey-box island for flight testing |

**`Lake_Playtest` won't look right from a fresh clone.** It uses the Toon Fantasy Nature pack, which isn't in this repository. Import your own copy to `Assets/Toon Fantasy Nature`, or start with one of the other scenes.

## Project layout

```text
Assets/_Project/
  Art/        Environment art, materials, shaders, post-processing
  Data/       Tuning data for each dragon growth stage
  Scenes/     Playable and test scenes
  Scripts/
    Core/     Shared types, performance and quality settings
    Dragon/   Input, flight motor, states, stamina, verbs, effects
    World/    Thermals, ridge lift, water, interactive objects
    UI/       Touch controls and HUD
    Editor/   Scene and asset building tools
GDD.md        Full design and technical spec
```

Some tools in the **Emberglide** editor menu regenerate terrain and overwrite hand-made work. Check the `do_not_run` list in [GDD.md](GDD.md) before using them.

## Third-party assets

Other folders under `Assets/` contain third-party packs, including Malbers Animations, Fantasy landscape, Polytope Studio and Stylized Water Shader Pack. `Assets/_Project` also includes models from the Kenney Nature Kit.

These belong to their respective creators and remain under their own licences. Their presence here doesn't give you permission to reuse or redistribute them. Please get them from the original source.

## Licence

No open-source licence has been granted for this project.

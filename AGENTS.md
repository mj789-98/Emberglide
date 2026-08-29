# Emberglide — agent guide

Unity 6 (6000.4.0f1) Android dragon-flight game, URP mobile tier.

## Read this first

**[GDD.md](GDD.md) is the single source of truth.** Section 0 is a machine-readable status
block: phases, blocking gates, scenes, editor entry points, and what must not be run. Read it
before planning anything. If code and the GDD disagree, the GDD is wrong — **update it in the
same commit as the code**, not afterwards.

Section numbers (§5.1, §11.3, …) are stable and used throughout the codebase's comments. When
you make a decision that closes a question, add a row to the §15 decisions log.

## The one rule that matters most here

**Verify from disk. An in-memory object that looks right proves nothing.**

This project has been bitten repeatedly by editor scripts that reported success while writing
nothing: an AnimatorController saved with zero states, a volume profile with five null
overrides, a component whose `AddComponent` + `SaveScene` both returned cleanly and left no
trace in the `.unity` file. Every one of those was reported as done before anyone read the file.

After any editor-side mutation, read the artefact back and assert on it:

```csharp
EditorSceneManager.SaveScene(scene);
string guid = AssetDatabase.AssetPathToGUID(scriptPath);
int hits = File.ReadLines(Path.GetFullPath(scene.path)).Count(l => l.Contains(guid));
if (hits == 0) Debug.LogError("SAVE DID NOT PERSIST");
```

The same applies to measurement generally: state numbers you have actually read, and say plainly
when something was not verified.

## Do not run

**The island and lake terrain generators** (`LakeTerrainExpander`, `IslandTerrainBuilder`,
`IslandUnityTerrainBuilder`). The terrain assets on disk carry hand-painted splat and
hand-removed trees. Regenerating destroys work that is not reproducible from code.

## Conventions

- **Effect components are pure observers.** They read state and draw. They never touch the
  Rigidbody, the motor, or input — flight feel is tuned against the flight model alone, and an
  effect that can nudge speed makes that impossible. See `DragonSpeedLines`, `DragonVerbEffects`,
  `DragonWater`.
- **Never edit vendor assets in place.** Anything under `Assets/<PackName>/` is asset-store
  material a reimport will silently revert. Copy into `Assets/_Project/` and change the copy.
- **Untracked vendor packages stay untracked.** Check scene references before staging a vendor
  folder; unused packs are not committed.
- **Comments explain why, not what.** Especially where a value looks arbitrary — record the
  measurement or the failure that produced it.

## Unity-specific traps already paid for

Each of these cost real debugging time. They are documented at their call sites too.

| Trap | Reality |
|---|---|
| `material.SetFloat("_Surface"/"_Blend")` | Inputs the material *inspector* reads. Nothing runs the inspector on a code-built material — set `_SrcBlend`/`_DstBlend`/`_ZWrite` and the keyword yourself. |
| `_Blend` value | An enum: 0 Alpha, 1 Premultiply, 2 Additive. Not a boolean. |
| `Mathf.SmoothStep(a, b, t)` | Interpolates *between a and b*. It is not GLSL `smoothstep` and is wrong as an edge function. |
| Particle textures with mipmaps | Drawn at a few pixels, a high mip averages the shape into a uniform block. Generate with `mipChain: false`. |
| `URP/Unlit` on particles | No particle support: texture-sheet animation is ignored and every quad samples the whole sheet. Use `URP/Particles/Unlit`. |
| `Terrain.SetNeighbors` | Runtime-only state, never serialised. Use `TerrainGroupStitcher`. |
| `AssetDatabase.CreateAsset` | Leaves TerrainData half-born — `SetAlphamaps`/`SetTreeInstances` silently no-op until `SaveAssets`. |
| `AssetDatabase.DeleteAsset` | Deferred. Creating at the same path in the same frame races it. |
| `[SerializeField]` default changes | Do not reach already-serialised components. Re-add or set explicitly. |
| Editor-created `ParticleSystem` | Ships with Unity's built-in `Default-ParticleSystem` material. Not null, so a null guard skips and it renders wrong under URP. |
| `GrabPass` | Does not exist in URP. Use `_CameraOpaqueTexture` (opt-in per pipeline asset). |

## Working with the Editor

An MCP bridge drives the Unity Editor directly (`execute_code`, `read_console`, menu items).
It **does not respond while the Editor is in play mode** — if calls time out, that is usually
why. Ask for play mode to be stopped rather than retrying.

Editor entry points that build scene content are listed in GDD.md §0.

## Layout

```
Assets/_Project/
  Scripts/Core Dragon World Progression Activities UI Services Editor
  Art/ Data/ Prefabs/ Scenes/ Settings/
```

Assembly definitions: `Emberglide.Core`, `.Dragon`, `.World`, `.UI`, `.Editor`.

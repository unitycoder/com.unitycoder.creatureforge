<img src="https://img.shields.io/badge/VibeCoded-100%25-green" alt="AI Generated Content"/>

# Creature Forge for Unity

<img width="2553" height="965" alt="image" src="https://github.com/user-attachments/assets/31f4e362-e2f9-4f0f-97cf-6ab7b46ee73b" />

A Spore-style creature editor that runs inside Unity: in the Scene view, at runtime as an in-game customizer, or as a one-click bake to a standalone prefab. It is a C# port of the Creature Forge web tool, so it builds the same SDF body, surface-nets mesh, auto-rig and skin weights, and it uses the same `.json` design format.

Requires **Unity 6 + URP**. The bundled preview shader is URP-only. With Built-in RP, assign your own vertex-colour material.

## Install (UPM)

The package lives in the `Packages/com.unitycoder.creatureforge` folder of this repo, so the git URL needs the `?path=` argument.

**Package Manager:** *Window ▸ Package Manager ▸ + ▸ Install package from git URL…* and paste:

```
https://github.com/unitycoder/com.unitycoder.creatureforge.git?path=/Packages/com.unitycoder.creatureforge
```

**Or** add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.unitycoder.creatureforge": "https://github.com/unitycoder/com.unitycoder.creatureforge.git?path=/Packages/com.unitycoder.creatureforge"
  }
}
```

To pin a release, put the tag after the path, e.g. `https://github.com/unitycoder/com.unitycoder.creatureforge.git?path=/Packages/com.unitycoder.creatureforge#v1.0.0`.

To update, click **Update** in the Package Manager, or delete the `com.unitycoder.creatureforge` entry from the `lock` section of `Packages/packages-lock.json`.

```
<repo root>
└─ Packages/
   └─ com.unitycoder.creatureforge/
      ├─ package.json
      ├─ Runtime/                         UnityCoder.CreatureForge.asmdef
      │  ├─ CreatureForge.cs              the live creature component (design → mesh + bones)
      │  ├─ CreatureRuntimeCustomizer.cs  in-game editor (IMGUI, works with old and new Input System)
      │  ├─ CreatureProceduralAnimator.cs procedural Idle/Walk, driven by movement speed
      │  ├─ CreatureLook.cs               head and eyes follow a target or the camera
      │  ├─ CreatureWander.cs             demo mover (wander, or WASD)
      │  ├─ CreatureDesign.cs · CreatureDesignAsset.cs   data, presets, .json import/export
      │  ├─ CreatureSdf.cs · CreatureMesher.cs · CreatureBuilder.cs · CreatureGenerator.cs · CreatureEditOps.cs
      │  └─ Resources/CreatureForgeVertexColor.shader
      └─ Editor/                          UnityCoder.CreatureForge.Editor.asmdef
         ├─ CreatureForgeEditor.cs        inspector + Scene-view sculpting
         └─ CreatureBaker.cs              Bake Prefab
```

Scripts are in the `UnityCoder.CreatureForge` namespace (`using UnityCoder.CreatureForge;`).

---

## 1. Make a creature (editor)

Choose **GameObject ▸ 3D Object ▸ Creature Forge Creature**, or add the **Creature Forge** component to an empty GameObject. You get a random creature to start from.

With the creature selected and **Sculpt in Scene View** on:

| Action | What it does |
|---|---|
| Drag the body | Pull the nearest spine node (the spine stays in the x = 0 plane) |
| Drag a yellow handle | Move a spine node |
| Drag a pink handle | Slide a part's root over the body surface |
| Drag a cyan handle | Move one joint. **Shift** moves it and everything after it |
| Mouse wheel over the body or a handle | Thickness of that node or joint. **Shift** scales the whole part |
| Part button, then click the body | Place a leg, arm, eye, horn, beak or spike. **Shift** places several |
| **Delete** / **Esc** | Delete the selection / cancel placing or deselect |

The inspector also has spine buttons (+Head, +Tail, Split, Remove), selection actions (Mirror, Duplicate, Delete), Blend, resolution, paint colours and pattern, Random / Blob, presets, and .json import/export. Undo works for everything.

Turn **Sculpt** off when you want normal Scene-view clicks to select other objects.

Notes:
- The live mesh is regenerated when the scene loads and is never saved into it. The generated bones *are* saved, so you can parent props to them (e.g. `Arm1_L_Palm`). When a bone survives a rebuild, its children stay attached. When a bone is removed, its children move to `Root`.
- The component builds its own child objects, so it can't run on a prefab *instance* until you unpack it. Edit in a scene or in Prefab Mode, or bake.

## 2. Bake a standalone prefab

Open the inspector's **Bake Prefab (standalone)** section, set a name and folder, then press **BAKE PREFAB**. It writes the following to `Assets/CreatureForgeBaked/<Name>/`:

- `<Name>_Mesh.asset`: skinned mesh with vertex colours, 4 weights per vertex
- `<Name>_Mat.mat`: uses a *copy* of the shader saved in `Assets/CreatureForgeBaked/Shaders`
- `<Name>.prefab`: Root bones plus Body (SkinnedMeshRenderer)
- `<Name>.creature.json`: the design, so you can re-import it later and bake again

What else goes in depends on the **Animation** setting:

- **Baked Clips** (default): adds `<Name>_Idle.anim`, `<Name>_Walk.anim` and `<Name>.controller` (a 1D blend tree on float **Speed**, where 0 = idle and 1 = walk). Nothing in it references the package, so the prefab keeps working even if you remove Creature Forge. Drive Speed from your own code:
  ```csharp
  animator.SetFloat("Speed", Mathf.Clamp01(currentSpeed / 0.8f), 0.15f, Time.deltaTime);
  ```
  The walk clip covers one stride (0.9 m) at 0.8 m/s. If you move faster, scale `animator.speed`.
- **Procedural Scripts**: adds `CreatureProceduralAnimator` (and optionally `CreatureLook`) from this package. The walk adapts to any speed, but the prefab depends on these scripts.
- **None**: you get only the rig.

Re-baking with the same name overwrites the assets in place and keeps their GUIDs, so anything already referencing them stays valid.

## 3. Runtime customizer (in-game creature creator)

1. Put a creature in the scene: a **Creature Forge** component, plus **Creature Procedural Animator** if you want the walk preview.
2. Add **Creature Runtime Customizer** to the same object. It uses `Camera.main`, or whichever camera you assign.
3. Press Play.

Players can then:
- pull the body, drag handles, scroll to fatten, and place parts;
- paint with HSV sliders and switch patterns;
- generate random creatures from a seed;
- preview the walk;
- undo and redo;
- save and load slots (`Application.persistentDataPath/creature_slotN.json`).

The camera orbits with right-drag and zooms with the wheel.

**Finish** invokes `onFinished`. With *Freeze On Finish* on, it then turns the creature into a plain skinned character: it keeps the mesh and bones, removes `CreatureForge` and the customizer, and switches the procedural animator back to following movement. Add `CreatureWander` (or your own controller) to make it move.

To build your own UI instead, call the API directly:

```csharp
var forge = GetComponent<CreatureForge>();
forge.Randomize(1234);                          // or forge.LoadJson(json) / forge.LoadPreset(asset)
forge.design.paint.skin = Color.red; forge.Rebuild();
string json = forge.ToJson();                   // same format as the web tool
forge.Freeze();                                 // done editing → plain SkinnedMeshRenderer + bones
```

`CreatureEditOps` holds the same operations the editor tools use: Place, AddEnd, Split, RemoveNode, DuplicatePart, DeletePart, Scale, SlideRoot and DragTo.

Rebuilding at runtime takes roughly 20–150 ms, depending on resolution and CPU, because the mesher runs on worker threads. Keep `resolution` at 48–72 for runtime use. WebGL falls back to a single thread.

## 4. Web tool ⇄ Unity

Designs move between the web tool and Unity both ways:
- https://tools.unitycoder.com/CreatureForgeSDFcreaturegenerator/
- Web tool **Save .json** → in Unity, inspector **Presets & JSON ▸ Import .json…** (or `CreatureDesign.FromWebJson`).
- In Unity, **Export .json…** → web tool **Load .json**.

Coordinates are converted automatically: glTF +X is the creature's left, while in Unity the left is −X.

## 5. Rig reference

The rig is identical to the web tool's GLB export, so the GLB workflow and these scripts are interchangeable.

```
Creature
├─ Body                        SkinnedMeshRenderer, one material
└─ Root                        on the ground under the pelvis (walk bob)
   └─ Pelvis
      ├─ Spine1 … Neck ─ Head
      ├─ Tail1 … TailN
      └─ parts, parented to the spine bone they sit on:
         Leg1_L_UpperLeg ─ LowerLeg ─ Foot ─ Toe
         Arm1_L_UpperArm ─ ForeArm ─ Hand ─ Palm
         Eye1_L_Eye · Horn1_R_Horn ─ HornMid ─ HornTip · Beak1_C_Beak ─ BeakTip · Spike1_C_Spike ─ SpikeTip
```

- The creature faces +Z, and its left is −X (`_L`). `_C` marks a centred part.
- Each bone's local +Y points down its chain. For an eye bone, +Y is the gaze direction.

# Changelog

## [1.0.2] - 2026-12-06
### Fixed
- Heavy GC while dragging/scrolling: `BoxDist` used `Mathf.Max(a, b, c)`, which is Unity's `params float[]` overload and allocated on every call in the hottest loop.
- Mesher reuses its field, cell and per-thread slice buffers, and skin-weight sorting no longer allocates per vertex.

## [1.0.1] - 2026-12-06
### Fixed
- Unity 6.5+ statics analyzer warnings (UAL0010/UAL0013): types with static caches/lookup tables are marked `[NoAutoStaticsCleanup]`. A no-op fallback attribute keeps Unity 6.0–6.4 compiling.

## [1.0.0] - 2026-12-06
### Added
- `CreatureForge` component: SDF body from a Catmull-Rom spine, legs, arms, eyes, horns, beaks and spikes, surface-nets meshing, auto-rig and 4-bone skinning, vertex-colour paint with patterns.
- Scene-view sculpting, inspector tools, presets (`CreatureDesignAsset`), undo.
- Bake Prefab: standalone mesh, material, Idle/Walk clips and Animator Controller.
- `CreatureRuntimeCustomizer`: in-game creature editor with save slots and Finish/freeze.
- `CreatureProceduralAnimator`, `CreatureLook`, `CreatureWander`.
- `.json` import/export compatible with the Creature Forge web tool.

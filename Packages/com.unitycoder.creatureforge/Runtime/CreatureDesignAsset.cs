// Creature Forge — a saved design preset (Assets ▸ Create ▸ Creature Forge ▸ Creature Design,
// or the "Save Preset" button on the CreatureForge inspector).
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    [CreateAssetMenu(menuName = "Creature Forge/Creature Design", fileName = "CreatureDesign")]
    public class CreatureDesignAsset : ScriptableObject
    {
        public CreatureDesign design = new CreatureDesign();
    }
}

using UnityEngine;

namespace Duello
{
    /// Kemiklere eklenen trigger collider; oyuncu, asker ve vahsi hayvanlar icin vurus bolgesini belirtir.
    public class HitZone : MonoBehaviour
    {
        public HitZoneType Zone;
        public bool IsShield;
        public CombatController Owner;
        public ArmySoldier Soldier;
        public WildAnimal Animal;
    }
}

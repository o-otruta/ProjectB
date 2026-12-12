using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Data.Combat
{
    /// <summary>
    /// Weapon of an enemy shooter that can carry an element (22.4i). A shot with an element puts that element's status
    /// on the hero it hits, by the shared rules, and touches the puddles and clouds where it lands, as the hero's imbued
    /// shots do; it never spills new puddles. A shooter may give each shot its own element (the goblin shaman takes the
    /// element of the puddle under it). Plain <see cref="WeaponData"/> enemy weapons shoot physical shots, as before.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyWeaponData", menuName = "ProjectB/Data/Combat/EnemyWeaponData")]
    public class EnemyWeaponData : WeaponData
    {
        [Header("Element (22.4i)")]
        [Tooltip("Element of the shots: the status they put on the hero and the puddles they touch where they land. " +
                 "None = a physical shot")]
        public Element element = Element.None;

        /// <summary>Element of the shots of <paramref name="weapon"/>; None for a plain <see cref="WeaponData"/>.</summary>
        public static Element ElementOf(WeaponData weapon) => weapon is EnemyWeaponData enemyWeapon ? enemyWeapon.element : Element.None;
    }
}

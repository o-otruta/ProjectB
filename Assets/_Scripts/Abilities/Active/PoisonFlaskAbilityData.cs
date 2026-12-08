using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewPoisonFlaskAbility", menuName = "ProjectB/Data/Abilities/Poison Flask Ability")]
    public class PoisonFlaskAbilityData : ActiveAbilityData
    {
        [Header("Poison Flask Specs")]
        public GameObject flaskPrefab;
        public Material puddleMaterial;
        public float puddleRadius = 2.5f;
        [Tooltip("How long the poison surface stays (Sprint 21.7c: enemies in it are Poisoned, fire explodes it).")]
        public float puddleDuration = 4f;
        public int flaskCount = 1;
        public float throwRange = 10f;
        public float flightDuration = 0.45f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<PoisonFlaskAbility>();
        }
    }
}

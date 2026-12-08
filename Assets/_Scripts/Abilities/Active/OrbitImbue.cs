using System.Collections.Generic;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Sprint 21.7d: imbue for things that circle the hero (Orbital Sword, Guardian Shield). Each instance takes the
    /// element of a puddle it passes through and keeps it for <see cref="ReactionConfig.orbitalImbueDuration"/>
    /// seconds after leaving it (the timer refreshes while it stays inside), tinted in the element colour.
    /// Instances are added and removed at the end of the list, the way the abilities spawn them.
    /// </summary>
    internal sealed class OrbitImbue
    {
        private readonly List<Element> elements = new List<Element>(8);
        private readonly List<float> holdUntil = new List<float>(8);
        private readonly List<ElementTint> tints = new List<ElementTint>(8);

        public int Count => elements.Count;

        /// <summary>Matches the entries to the instances after a spawn or a removal.</summary>
        public void Sync(List<Transform> instances)
        {
            while (elements.Count > instances.Count)
            {
                int last = elements.Count - 1;
                elements.RemoveAt(last);
                holdUntil.RemoveAt(last);
                tints.RemoveAt(last);
            }
            for (int i = elements.Count; i < instances.Count; i++)
            {
                elements.Add(Element.None);
                holdUntil.Add(0f);
                tints.Add(instances[i] != null ? new ElementTint(instances[i].gameObject) : null);
            }
        }

        /// <summary>Element instance <paramref name="index"/> hits with now.</summary>
        public Element ElementOf(int index) => index >= 0 && index < elements.Count ? elements[index] : Element.None;

        public void Tick(ElementalSystem system, List<Transform> instances, float now)
        {
            int count = Mathf.Min(elements.Count, instances.Count);
            ElementConfig config = system != null ? system.ElementConfig : null;
            float hold = system != null ? system.ReactionConfig.orbitalImbueDuration : 0f;
            for (int i = 0; i < count; i++)
            {
                Element current = now < holdUntil[i] ? elements[i] : Element.None;
                if (system != null && system.HasEnvironment && instances[i] != null)
                {
                    Vector3 position = instances[i].position;
                    Element found = ElementImbue.ElementAt(system, position);
                    if (found != Element.None)
                    {
                        Element resolved = ElementImbue.Resolve(system, position, current);
                        if (resolved == found) holdUntil[i] = now + hold;
                        current = resolved;
                    }
                }

                if (current == elements[i]) continue;
                elements[i] = current;
                tints[i]?.Show(current, config);
            }
        }
    }
}

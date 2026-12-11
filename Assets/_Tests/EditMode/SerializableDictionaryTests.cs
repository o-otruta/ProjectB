using NUnit.Framework;
using UnityEngine;
using ProjectB.Meta;

namespace ProjectB.Tests.EditMode
{
    public class SerializableDictionaryTests
    {
        [System.Serializable]
        private class Wrapper
        {
            public SerializableDictionary<string, int> map = new SerializableDictionary<string, int>();
        }

        [Test]
        public void JsonRoundTrip_PreservesEntries()
        {
            var original = new Wrapper();
            original.map["hero_hp"] = 3;
            original.map["hero_damage"] = 5;

            string json = JsonUtility.ToJson(original);
            var restored = JsonUtility.FromJson<Wrapper>(json);

            Assert.AreEqual(2, restored.map.Count);
            Assert.IsTrue(restored.map.TryGetValue("hero_hp", out int hpLevel));
            Assert.AreEqual(3, hpLevel);
            Assert.IsTrue(restored.map.TryGetValue("hero_damage", out int dmgLevel));
            Assert.AreEqual(5, dmgLevel);
        }

        [Test]
        public void CorruptedMismatchedCounts_DoesNotThrowAndTruncatesSafely()
        {
            const string corruptedJson = "{\"map\":{\"keys\":[\"a\",\"b\",\"c\"],\"values\":[10]}}";

            Wrapper restored = null;
            Assert.DoesNotThrow(() => restored = JsonUtility.FromJson<Wrapper>(corruptedJson));
            Assert.AreEqual(1, restored.map.Count);
            Assert.IsTrue(restored.map.TryGetValue("a", out int valA));
            Assert.AreEqual(10, valA);
            Assert.IsFalse(restored.map.ContainsKey("b"));
        }

        [Test]
        public void Remove_RebuildsIndicesCorrectly()
        {
            var dict = new SerializableDictionary<string, int>();
            dict["first"] = 1;
            dict["second"] = 2;
            dict["third"] = 3;

            Assert.IsTrue(dict.Remove("first"));
            Assert.IsFalse(dict.ContainsKey("first"));
            Assert.AreEqual(2, dict["second"]);
            Assert.AreEqual(3, dict["third"]);
        }

        [Test]
        public void Foreach_VisitsEveryEntryInOrder_WithoutAllocating()
        {
            var dict = new SerializableDictionary<string, int>();
            dict["a"] = 1;
            dict["b"] = 0;
            dict["c"] = 3;

            var seen = new System.Text.StringBuilder();
            foreach (var kvp in dict) seen.Append(kvp.Key).Append(kvp.Value);
            Assert.AreEqual("a1b0c3", seen.ToString());

            // Through the interface (LINQ, IEnumerable callers) it still enumerates the same entries.
            Assert.AreEqual(4, System.Linq.Enumerable.Sum(dict, kvp => kvp.Value));

            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder must see a known allocation");
            int sum = 0;
            GcAllocs.Begin();
            for (int pass = 0; pass < 10; pass++)
            {
                foreach (var kvp in dict) sum += kvp.Value;
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(40, sum);
            Assert.AreEqual(0, allocations, "foreach over SerializableDictionary must use the struct enumerator");
        }
    }
}

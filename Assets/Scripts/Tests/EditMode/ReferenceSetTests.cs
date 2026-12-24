using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Rendering.URP;

namespace EditorTests
{
    public sealed class ReferenceSetTests
    {
        [Test]
        public void AddAndRemove_InAnyOrder_KeepWhatIsLeftOnce()
        {
            List<object> all = Enumerable.Range(0, 9).Select(_ => new object()).ToList();
            ReferenceSet<object> set = new();
            foreach (object item in all)
                Assert.IsTrue(set.Add(item));

            Assert.IsFalse(set.Add(all[3]), "in already");

            // The first, one in the middle, the last, then one that was moved to fill a gap.
            foreach (int gone in new[] { 0, 4, 8, 7 })
            {
                Assert.IsTrue(set.Remove(all[gone]));
                Assert.IsFalse(set.Remove(all[gone]), "gone already");
            }

            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 5, 6 }.Select(i => all[i]), Enumerable.Range(0, set.Count).Select(i => set[i]));
            Assert.IsTrue(set.Add(all[0]), "may come back");
            set.Clear();
            Assert.AreEqual(0, set.Count);
            Assert.IsTrue(set.Add(all[1]));
        }
    }
}

using System.Collections.Generic;
using System.Linq;

namespace Artemis.Core
{
    public sealed class SectionPrewarm
    {
        private readonly Queue<ArtemisScreen> remaining;

        public SectionPrewarm(IEnumerable<ArtemisScreen> visibleSections)
        {
            remaining = new Queue<ArtemisScreen>(visibleSections.Where(screen => screen != ArtemisScreen.Home && screen != ArtemisScreen.Library));
        }

        public bool HasNext => remaining.Count > 0;

        public ArtemisScreen? TakeNext() => HasNext ? remaining.Dequeue() : (ArtemisScreen?)null;

        public void Stop() => remaining.Clear();
    }
}

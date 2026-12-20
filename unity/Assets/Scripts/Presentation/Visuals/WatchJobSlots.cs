using System.Runtime.CompilerServices;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Multiple armies can leave the same site in the same second. Keep their models
    // independent even when the jobs list is reordered or a column starts a new leg.
    internal sealed class WatchJobSlots
    {
        sealed class Slot { internal int First; }
        readonly ConditionalWeakTable<RealmJob,Slot> slots=new ConditionalWeakTable<RealmJob,Slot>();
        int next=20000000;

        internal int First(RealmJob job)
        {
            if(!slots.TryGetValue(job,out var slot))
            {
                slot=new Slot{First=next};
                // 12 attackers, 3 defenders and a spare slot, outside pawn and worker IDs.
                next=next>int.MaxValue-32 ? 20000000 : next+16;
                slots.Add(job,slot);
            }
            return slot.First;
        }
    }
}

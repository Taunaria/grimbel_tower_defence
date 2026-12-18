using System;
using System.Collections.Generic;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    internal enum Gesture { None, Wipe, Doze, Measure, Shake, Tap }

    // One director per visible board. Each view supplies its own clock and actors. Nothing queues.
    internal sealed class GestureDirector<TActor> where TActor : class
    {
        const int Hz=SimulationTime.StepsPerSecond;
        readonly Dictionary<Gesture,long> ready=new();
        Random random=new(Guid.NewGuid().GetHashCode());
#if GRIMBEL_PLAYTEST
        internal void Seed(int seed) => random=new Random(seed);
#endif
        long next, start;
        int duration;
        internal Gesture Active { get; private set; }
        internal TActor Owner { get; private set; }
#if UNITY_EDITOR
        internal Func<Gesture,bool> Select;
#endif

        internal void Reset()
        {
            Cancel();
            ready.Clear();
            next=0;
        }

        internal void Cancel()
        {
            Owner=null;
            Active=Gesture.None;
        }

        internal void Tick(long step,bool blocked)
        {
            if (blocked || step-start>=duration) Cancel();
        }

        internal void Offer(Gesture motif,TActor actor,long step,int ticks)
        {
            if (Owner!=null || step<next || ready.TryGetValue(motif,out long due) && step<due) return;
#if UNITY_EDITOR
            if (Select!=null ? !Select(motif) : random.Next(5)!=0) return;
#else
            if (random.Next(5)!=0) return;
#endif
            Owner=actor;
            Active=motif;
            start=step;
            duration=ticks;
            next=step+18*Hz;
            ready[motif]=step+60*Hz;
        }

        internal float Phase(long step,float fraction) => (step-start+fraction)/duration;
    }
}

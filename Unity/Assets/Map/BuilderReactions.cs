using Grimbel.Simulation;

namespace Grimbel.Map
{
    // One frame's candidates, highest rank wins. Never queue old events for later.
    internal enum BuilderEvent { None, Build, Shortage, Frost, Attack, Thaw, Victory, Defeat }

    internal sealed class BuilderReactions
    {
        static readonly string[][] Lines = {
            null,
            new[] { "Wo ist mein Hammer? Ach, da!", "Erst klopfen. Dann messen." },
            new[] { "Der Beutel hat ein Echo.", "Ich hab noch zwei Knöpfe." },
            new[] { "Mir friert der Helm am Ohr fest!", "Wer hat den Sommer verbuddelt?" },
            new[] { "Da kommen sie! Deckel auf den Kessel!", "Die wollen an die Suppe!" },
            new[] { "Das Eis taut! Runter da!" },
            new[] { "Der Kessel lebt! Wer hat Brot?", "Ha! Und nur drei Schrauben übrig!" },
            new[] { "Ich hol schon mal den Bauplan.", "Diesmal messen wir vorher." }
        };

        readonly int[] variant=new int[Lines.Length];
        BuilderEvent pending,active;
        MissionPhase? previous;
        bool ice,warning,baseline,ended;
        double idleSince,poseUntil,lineUntil,nextLine=double.NegativeInfinity;
        internal string Line { get; private set; }
        internal int Pose { get; private set; }
        internal bool Important => pending>=BuilderEvent.Shortage || active>=BuilderEvent.Shortage;

        internal void Reset(double now)
        {
            baseline=false;
            pending=active=BuilderEvent.None;
            Line=null;
            Pose=0;
            Wake(now);
        }

        internal void Wake(double now) => idleSince=now;

        internal void Offer(BuilderEvent candidate)
        {
            if (candidate>pending) pending=candidate;
        }

        internal void Frame(double now,MissionPhase? phase,bool frozen,bool thaw,bool hidden,bool speak)
        {
            bool final=phase is MissionPhase.Victory or MissionPhase.Defeat;
            if (baseline && !hidden)
            {
                if (frozen && !ice) Offer(BuilderEvent.Frost);
                if (phase==MissionPhase.Attack && previous!=phase) Offer(BuilderEvent.Attack);
                if (thaw && !warning) Offer(BuilderEvent.Thaw);
                if (final && !ended) Offer(phase==MissionPhase.Victory ? BuilderEvent.Victory : BuilderEvent.Defeat);
            }
            else pending=BuilderEvent.None;
            previous=phase;
            ended=final;
            ice=frozen;
            warning=thaw;
            baseline=true;

            if (!speak || hidden || now>=lineUntil) Line=null;
            if (hidden || now>=poseUntil) active=BuilderEvent.None;
            if (pending>active)
            {
                active=pending;
                poseUntil=now+(final ? 4 : active==BuilderEvent.Build ? 2 : 3);
                Line=null;
                if (speak && (final || now>=nextLine))
                {
                    int i=(int)active;
                    Line=Lines[i][variant[i]];
                    variant[i]=(variant[i]+1)%Lines[i].Length;
                    lineUntil=now+4;
                    if (!final) nextLine=now+20;
                }
            }
            pending=BuilderEvent.None;
            if (hidden || phase!=MissionPhase.Planning || thaw) Wake(now);
            Pose=active switch {
                BuilderEvent.Build=>2, BuilderEvent.Shortage=>3,
                BuilderEvent.Attack or BuilderEvent.Thaw=>4, BuilderEvent.Frost=>5,
                BuilderEvent.Victory=>6, BuilderEvent.Defeat=>7,
                _=>now-idleSince>=60 ? 8 : 0
            };
        }
    }
}

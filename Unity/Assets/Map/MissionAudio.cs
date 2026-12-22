using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Grimbel.Map
{
    // One bank per mission. The visual event is the only trigger. Over a long
    // frame retain just the latest contact per voice, never a queue of sounds.
    internal sealed class MissionAudio : IDisposable
    {
        enum Sound { Scrape, Hammer, Lock, Snap, Draw, Hit }
        struct Voice
        {
            public AudioSource Source;
            public AudioClip Pending;
            public Vector3 Position;
            public int Variant;
            public long Step;
        }

        readonly Voice[] voices = new Voice[6];
        readonly AudioClip[] clips = new AudioClip[6];
        int hit;

        public MissionAudio(Transform root)
        {
            var bank=new GameObject("Werkstattklänge");
            bank.transform.SetParent(root,false);
            for (int i=0;i<voices.Length;i++)
            {
                var source=bank.AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.spatialBlend=0;
                voices[i].Source=source;
            }
            // Sum of the six possible simultaneous peaks <= 0.96 at full gain.
            clips[0]=Make(Sound.Scrape,.21f,.12f);
            clips[1]=Make(Sound.Hammer,.14f,.14f);
            clips[2]=Make(Sound.Lock,.29f,.22f);
            clips[3]=Make(Sound.Snap,.12f,.15f);
            clips[4]=Make(Sound.Draw,.37f,.09f);
            clips[5]=Make(Sound.Hit,.21f,.18f);
        }

        public void Emit(MissionEffects.Kind kind,long step,Vector3 at,Vector3 source,bool upgraded)
        {
            void Cue(int slot,Sound sound,Vector3 position)
            {
                voices[slot].Pending=clips[(int)sound];
                voices[slot].Position=position;
                voices[slot].Step=step;
            }

            switch (kind)
            {
                case MissionEffects.Kind.Earth: Cue(0,Sound.Scrape,at); break;
                case MissionEffects.Kind.Wood: Cue(0,Sound.Hammer,at); break;
                case MissionEffects.Kind.Board: Cue(1,Sound.Lock,at); break;
                case MissionEffects.Kind.Bolt:
                    Cue(2,Sound.Snap,source);
                    if (upgraded) Cue(3,Sound.Draw,source);
                    goto case MissionEffects.Kind.Strike;
                case MissionEffects.Kind.Strike:
                    Cue(4+hit,Sound.Hit,at);
                    hit=1-hit;
                    break;
            }
        }

#if GRIMBEL_PLAYTEST
        internal int Plays { get; private set; }
#endif
        public void Flush(Camera camera,long step,float level)
        {
            if (level<=0) { Reset(); return; }
            for (int i=0;i<voices.Length;i++)
            {
                ref var v=ref voices[i];
                var s=v.Source;
                s.volume=level;
                if (!v.Pending) continue;
                // Drop events older than their visible impulse after a stall.
                if (step-v.Step>=3) { v.Pending=null; continue; }
                float x=camera.WorldToViewportPoint(v.Position).x;
                s.panStereo=.24f*Mathf.Clamp(2*x-1,-1,1);
                v.Variant=(v.Variant+1)%3;
                s.pitch=1+(v.Variant-1)*.035f;
                s.clip=v.Pending;
                v.Pending=null;
                s.Play();
#if GRIMBEL_PLAYTEST
                Plays++;
#endif
            }
        }

        public void Reset()
        {
            hit=0;
            for (int i=0;i<voices.Length;i++)
            {
                ref var v=ref voices[i];
                v.Pending=null;
                v.Variant=0;
                if (v.Source && v.Source.isPlaying) v.Source.Stop();
            }
        }

        public void Dispose()
        {
            Reset();
            foreach (var clip in clips) Object.Destroy(clip);
        }

        // Original procedural Foley for Grimbel. No recordings, external samples
        // or game RNG. Damped resonances, filtered grit and a swept string.
        internal static AudioClip Sample() => Make(Sound.Hammer,.14f,.14f);

        static AudioClip Make(Sound sound,float seconds,float peak)
        {
            const int rate=24000;
            var data=new float[Mathf.RoundToInt(rate*seconds)];
            uint seed=947;
            float low=0,mid=0,max=0;
            static float Tone(float t,float hz)=>Mathf.Sin(2*Mathf.PI*hz*t);
            static float Knock(float t,float hz)=>t<0 ? 0 :
                Mathf.Exp(-32*t)*(Tone(t,hz)+.5f*Tone(t,2.63f*hz)+.26f*Tone(t,4.91f*hz));
            for (int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                seed=unchecked(seed*1664525u+1013904223u);
                float noise=(seed>>8)/8388608f-1;
                low+=.075f*(noise-low);
                mid+=.42f*(noise-mid);
                float grit=mid-low;
                float attack=noise*Mathf.Exp(-280*t);
                float draw=Mathf.Max(0,t-.06f);
                float value=sound switch
                {
                    Sound.Scrape => (3*low+.65f*grit)*(1+.26f*Tone(t,37)+.19f*Tone(t,89))*
                        Mathf.Sin(Mathf.PI*Mathf.Pow(t/seconds,.65f))+.25f*Knock(t,114),
                    Sound.Hammer => Knock(t,354)+1.4f*attack+.45f*Knock(t,740),
                    Sound.Lock => .7f*Knock(t,502)+1.3f*Knock(t-.045f,166)+
                        .7f*Knock(t-.052f,303)+2*low*Mathf.Exp(-14*t),
                    Sound.Snap => (Tone(t,990-2900*t)+.5f*Tone(t,2060-6900*t)+grit)*Mathf.Exp(-34*t)+attack,
                    // The rope tightens during the visible rebound, never before a shot.
                    Sound.Draw => Mathf.Sin(Mathf.PI*draw/(seconds-.06f))*
                        (.45f*Tone(draw,157+460*draw+1.6f*Tone(draw,31))+low+.24f*grit),
                    _ => Knock(t,124)+2.5f*low*Mathf.Exp(-24*t)+.45f*attack
                };
                data[i]=value*Mathf.Clamp01(i/16f)*Mathf.Clamp01((data.Length-1-i)/240f);
                max=Mathf.Max(max,Mathf.Abs(data[i]));
            }
            for (int i=0;i<data.Length;i++) data[i]*=peak/max;
            var clip=AudioClip.Create(sound.ToString(),data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }
    }
}

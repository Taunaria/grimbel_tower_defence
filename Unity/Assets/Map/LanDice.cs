using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        const string DiceLine="Das war natürlich Absicht. Der Würfel musste sich erst aufwärmen.";
        readonly System.Random diceMotion=new();
        double diceStart, nextDrop=double.NegativeInfinity;
        bool fumble, quip;
        Sprite restingBuilder;

        // Local decoration only. A preview is already visible when a throw starts.
        void ThrowDice(bool miss)
        {
            diceStart=Now;
            fumble=!Reduced && miss && diceStart>=nextDrop;
            quip=fumble && Speech;
            // The same cooldown covers both the missed catch and its optional line.
            if (fumble) nextDrop=diceStart+60;
        }

        string DiceCard()
        {
            float age=(float)(clock-diceStart);
            bool drop=!Reduced && fumble && age>=.72f && age<2.8f;
            if (Reduced || !Speech || age>=4.8f) quip=false;
            bool talking=quip && age>=.8f;
            if (Reduced && poses[6])
            {
                // Cell zero of the same transparent sheet as the two action poses.
                if (!restingBuilder)
                    restingBuilder=Sprite.Create(poses[6].texture,new Rect(0,836,418,418),
                        Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
                Element(panels,images++,Area(127,149,167,167),Color.white).sprite=restingBuilder;
            }
            else if (poses[6])
                Element(panels,images++,Area(127,153,167,167),Color.white).sprite=poses[drop ? 4 : 6];
            else Plate(Art.Baumeister,135,161,151,131);

            for (int i=0;i<2;i++)
            {
                float t=Reduced ? 0 : Mathf.Repeat(age/.88f+i*.5f,1);
                float arc=4*t*(1-t);
                float x=i==0 ? 150-19*arc : 276+19*arc;
                float y=201-56*arc;
                float spin=360*t+i*50;
                if (Reduced) { x=i==0 ? 120 : 299; y=245; }
                else if (drop && i==1)
                {
                    float fall=Mathf.Clamp01((age-.72f)/.38f);
                    float bounce=Mathf.Clamp01((age-1.10f)/.26f);
                    x=293+21*fall;
                    y=152+110*fall*fall-56*bounce*(1-bounce);
                    spin=130+255*fall+35*bounce;
                }
                Element(panels,images++,Area(x-19,y-19,38,38),Color.white).Pose(WorkshopImage.Layer.Die,spin);
            }
            return talking ? DiceLine : null;
        }
    }
}

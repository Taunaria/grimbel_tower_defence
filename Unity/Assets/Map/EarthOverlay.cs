#if GTD_G7
using System;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Map.Words;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal EarthSurvey Survey;
        void EarthControls(MissionView view,float y)
        {
            void Adjust(float x,float w,string caption,bool breadth)
            {
                Button(x,y+3,38,37,"−",()=>view.ResizeEarth(-1,breadth));
                Label(x+39,y+10,w-78,caption,16,Paper,true,true);
                Button(x+w-38,y+3,38,37,"+",()=>view.ResizeEarth(1,breadth));
            }
            if(view.BrushTool==Brush.Graben)
            {
                Adjust(left+587,197,T("survey.width",("n",view.Breadth)),true);
                Adjust(left+790,196,T("survey.depth",("cm",view.Measure*25)),false);
            }
            else Adjust(left+590,394,T("survey.level",("cm",view.Measure*25)),false);
        }

        void SurveyPanel(MissionView view)
        {
            var q=Survey.Quote;
            var earth=view.Earth;
            var r=Survey.Result;
            float x=left+5, y=113;
            const float span=260;
            Panel(x,y,span,382);
            void Line(string value,Color tint)
            {
                Label(x+15,y,span-30,value,16,tint,true);
                y+=23;
            }
            y+=12;
            Line(T("survey.title"),Gold);
            int min=q.Parts.Min(p=>p.Height)*25, max=q.Parts.Max(p=>p.Height)*25;
            Line(T("survey.level",("cm",min==max ? min.ToString() : min+"–"+max)),Paper);
            Line(T("survey.balance",("out",q.Yield+q.FillYield),("in",q.Cost+q.FillCost)),Paper);
            Line(T("survey.stock"),Soft);
            Line(T("survey.soil",("free",earth.Free),("held",earth.Reserved),("need",q.Cost)),q.Cost>earth.Free ? Coral : Paper);
            Line(T("survey.fill",("free",earth.FreeFill),("held",earth.Fill-earth.FreeFill),("need",q.FillCost)),q.FillCost>earth.FreeFill ? Coral : Paper);
            if(Survey.Supports.Count>0) Line(T("survey.support",("n",Survey.Supports.Count)),Coral);
            if(Survey.Steep.Count>0) Line(T("missionView.too.steep.level.first"),Coral);
            if(r==null) return;
            y+=4;
            if(r.Opening>=0)
            {
                Line(T(r.Inlet ? "survey.inlet" : "survey.finish",("seconds",(r.Opening-r.Start)*.1)),Gold);
                Line(T("survey.wet",("seconds",(r.End-r.Opening)*.1),("n",r.Wet.Count)),Paper);
            }
            else Line(T("survey.partial"),Coral);
            for(int i=0;i<2;i++)
            {
                bool changed=!r.Before[i].SequenceEqual(r.After[i]);
                string route=r.After[i].Length==0 ? T("survey.closed") :
                    !changed ? T("survey.same") : r.After[i].Length>r.Before[i].Length ? T("survey.detour") : T("survey.changed");
                Line(T(i==0 ? "survey.walk" : "survey.climb",("route",route)),changed ? Gold : Paper);
            }
            if(r.NoAccess.Count>0) Line("× "+T("missionView.no.access.route"),Coral);
            Line(T("survey.sites",("n",r.Sites.Count)),r.Sites.Count>0 ? Coral : Paper);
            if(r.ReturnLost>=0) Line(T("survey.lost"),Coral);
            else if(r.Incomplete) Line(T("survey.uncertain"),Gold);
            else Line(T(r.LongerReturn ? "survey.longer" : "survey.safe"),Mint);
            Line(T("survey.legend"),Soft);
            Line(T("survey.workers"),Mint);
        }

        void SurveyMap(LastGap map,Understory plants)
        {
            Vector2 At(int cell) => Project(MissionModels.Point(cell,map));
            void Segment(Vector2 a,Vector2 b,Color tint,float weight=2)
            {
                var mid=(a+b)*.5f;
                if(mid.y<header || mid.y>dock || shields.Exists(area=>area.Contains(mid))) return;
                var d=b-a;
                var bar=Box(0,0,d.magnitude,weight,tint).rectTransform;
                bar.pivot=Vector2.one*.5f;
                bar.anchoredPosition=new Vector2(mid.x,-mid.y);
                bar.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg);
            }
            void Arrow(Vector2 a,Vector2 b,Color tint)
            {
                var along=(b-a).normalized;
                var side=new Vector2(-along.y,along.x);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var tail=b-along*7+sign*side*5;
                    Segment(tail,b,Ink,5);
                    Segment(tail,b,tint,2);
                }
            }
            void Trail(int[] cells,Color tint,int shift,bool dashed,bool arrow=false)
            {
                for(int i=1;i<cells.Length;i++)
                {
                    Vector2 offset=new(0,shift);
                    var a=At(cells[i-1])+offset;
                    var b=At(cells[i])+offset;
                    if(dashed) b=Vector2.Lerp(a,b,.62f);
                    Segment(a,b,Ink,4);
                    Segment(a,b,tint,2);
                    if(arrow && i==cells.Length-1) Arrow(a,b,tint);
                }
            }
            var r=Survey.Result;
            if(r!=null)
            {
                for(int i=0;i<2;i++)
                {
                    Color tint=i==0 ? Paper : Gold;
                    if(i==0 || !r.Before[i].SequenceEqual(r.Before[0]))
                        Trail(r.Before[i],tint,-3-i*5,false);
                    if(i==0 || !r.After[i].SequenceEqual(r.After[0]))
                        Trail(r.After[i],Gold,4+i*5,true,true);
                    if(i==0 || !r.Approach[i].SequenceEqual(r.Approach[0]))
                        Trail(r.Approach[i].ToArray(),Mint,-12,false,true);
                    if(i==0 || !r.Returns[i].SequenceEqual(r.Returns[0]))
                        Trail(r.Returns[i],Mint,12,true,true);
                }
                foreach(int cell in r.Wet)
                {
                    plants.Reserve(cell);
                    var p=At(cell);
                    for(int i=-2;i<2;i++)
                    {
                        var a=p+new Vector2(5*i,i%2==0 ? 2 : -2);
                        var b=p+new Vector2(5*i+5,i%2==0 ? -2 : 2);
                        Segment(a,b,Ink,6);
                        Segment(a,b,Color.cyan,3);
                    }
                }
                foreach(var part in Survey.Quote.Parts)
                {
                    if(!r.Inlet) break;
                    int bank=part.Cell;
                    foreach(int d in new[]{-1,1,-Width,Width})
                    {
                        if(!Slopes.Neighbours(bank,bank+d) || !Pond(bank+d) || !r.Wet.Contains(bank)) continue;
                        var a=At(bank+d);
                        var b=At(bank);
                        Segment(a,b,Ink,6);
                        Segment(a,b,Color.cyan,3);
                        Arrow(a,b,Color.cyan);
                        break;
                    }
                }
                foreach(int cell in r.Sites)
                {
                    var p=At(cell);
                    for(int i=-1;i<=1;i+=2)
                    {
                        var a=p+new Vector2(-8,8*i);
                        var b=p+new Vector2(8,-8*i);
                        Segment(a,b,Ink,7);
                        Segment(a,b,Coral,4);
                    }
                }
            }
            foreach(var part in Survey.Quote.Parts)
            {
                plants.Reserve(part.Cell);
                var center=MissionModels.Point(part.Cell,map);
                Vector2 Corner(float x,float z) => Project(center+new Vector3(x,0,z));
                Color tint=Survey.Steep.Contains(part.Cell) || Survey.Short ? Coral : Paper;
                for(int i=-1;i<=1;i+=2)
                {
                    Segment(Corner(-.5f,.5f*i),Corner(.5f,.5f*i),tint);
                    Segment(Corner(.5f*i,-.5f),Corner(.5f*i,.5f),tint);
                }
                int sign=part.Returned+part.FillReturned>0 ? 1 : -1;
                for(int i=-1;i<=1;i++)
                    Segment(Corner(i*.24f-.12f,-.35f*sign),Corner(i*.24f+.12f,.35f*sign),tint);
            }
            foreach(var (high,foot) in Survey.Supports)
            {
                Vector3 a=MissionModels.Point(high,map),b=MissionModels.Point(foot,map);
                var edge=Vector3.Cross(b-a,Vector3.up)*.5f;
                Segment(Project((a+b)*.5f-edge),Project((a+b)*.5f+edge),Coral,6);
            }
        }
    }
}
#endif

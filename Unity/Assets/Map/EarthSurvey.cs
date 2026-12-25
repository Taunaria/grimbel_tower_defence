#if GTD_G7
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Grimbel.Simulation;
using static Grimbel.Simulation.LastGap;
using static Grimbel.Map.Words;

namespace Grimbel.Map
{
    internal sealed class EarthSurvey
    {
        internal readonly List<(int high,int foot)> Supports=new();
        internal readonly HashSet<int> Steep=new();
        internal readonly MissionEarth.Quote Quote;
        internal readonly int Revision;
        internal readonly long Step;
        internal readonly int Sequence;
        internal readonly bool Short;
        internal readonly Task<EarthForecast> Task;
        readonly CancellationTokenSource stop=new();
        internal EarthForecast Result => Task?.Status==TaskStatus.RanToCompletion ? Task.Result : null;

        internal EarthSurvey(MissionEarth earth,MissionEarth.Quote quote,int id,int sequence)
        {
            Quote=quote;
            Revision=earth.Revision;
            Sequence=sequence;
            Step=earth.Game.Step;
            foreach(var part in quote.Parts)
                if(earth.Game.Construction.SlopeBlock(part.Cell,part.Profile,Supports)==WorkState.TooSteep)
                    Steep.Add(part.Cell);
            Short=quote.Cost>earth.Free || quote.FillCost>earth.FreeFill;
            if(Short) return;
            var copy=earth.ProjectOrder(quote,id,sequence);
            var token=stop.Token;
            Task=System.Threading.Tasks.Task.Run(()=>EarthForecast.Run(copy,id,token),token);
        }

        internal void Cancel() => stop.Cancel();
    }

    public sealed partial class MissionView
    {
        internal EarthSurvey Survey { get; private set; }
        int depth=3, breadth=1, level=6;
        internal int Measure => BrushTool==Brush.Graben ? depth : BrushTool==Brush.Planieren ? level : 0;
        internal int Breadth => breadth;
        bool SurveyReady => Survey?.Step==Game.Step && Survey.Sequence==sequence &&
            Survey.Result is { Cancelled:false } && !dragging;

        void ClearSurvey()
        {
            Survey?.Cancel();
            Survey=null;
        }

        internal void MarkEarth(int[] cells)
        {
            ClearSurvey();
            proposal=cells;
            estimate=null;
        }

        internal void ResizeEarth(int delta,bool width=false)
        {
            if(width) breadth=Math.Clamp(breadth+delta,1,3);
            else if(BrushTool==Brush.Graben) depth=Math.Clamp(depth+delta,1,4);
            else level=Math.Clamp(level+delta,2,20);
            ClearSurvey();
        }

        // Two tiles expand towards positive coordinates. Keep the elbow joined
        // when the direction changes and bill each touched tile exactly once.
        int[] Footprint()
        {
            if(BrushTool!=Brush.Graben || breadth==1) return proposal;
            var result=new List<int>();
            var seen=new HashSet<int>();
            for(int i=0;i<proposal.Length;i++)
            {
                int cell=proposal[i];
                void Add(int offset)
                {
                    if(seen.Add(cell+offset)) result.Add(cell+offset);
                }
                Add(0);
                void Widen(int neighbour)
                {
                    int axis=Math.Abs(neighbour-cell)==1 ? Width : 1;
                    Add(axis);
                    if(breadth==3) Add(-axis);
                }
                if(i>0) Widen(proposal[i-1]);
                if(i+1<proposal.Length) Widen(proposal[i+1]);
                if(proposal.Length==1) Widen(cell+1);
            }
            return result.ToArray();
        }

        (string,string,bool) EarthOffer()
        {
            if(BrushTool==Brush.Stützmauer) return SupportOffer(proposal);
            string label=BrushName(BrushTool);
            if(proposal.Length==0)
            {
                ClearSurvey();
                return (label,Earth.Error ?? noticeText?.Invoke() ?? T("missionView.only.finished.excavation.is.available"),false);
            }
            if(Survey?.Step!=Game.Step || Survey.Sequence!=sequence)
            {
                ClearSurvey();
                try
                {
                    var quote=Earth.Preview(BrushTool,Footprint(),Measure,inspect:true);
                    Survey=new EarthSurvey(Earth,quote,nextId+1,sequence);
                }
                catch(InvalidDataException e) { return (label,Words.Reason(e)(),false); }
            }
            var q=Survey.Quote;
            label=T("missionView.earth.tiles",("tool",label),("count",q.Parts.Length));
            if(Survey.Short)
                return (label,q.Cost>Earth.Free ? T("missionEarth.need.more.soil",("amount",q.Cost-Earth.Free)) :
                    T("missionEarth.need.more.fill",("amount",q.FillCost-Earth.FreeFill)),false);
            if(Survey.Task.IsFaulted) return (label,T("survey.failed"),false);
            var result=Survey.Result;
            if(result==null) return (label,T(Game.Paused ? "survey.busy" : "survey.pause"),false);
            string note=result.Cancelled ? T("missionEarth.ground.changed.replan") :
                result.Incomplete ? T("survey.partial") :
                T("missionView.s.work",("seconds",q.Parts.Sum(p=>p.Work)*.1));
            if(proposal.Contains(SurfaceWater.Outlet)) label+=T("missionView.drainage");
            return (label,note,SurveyReady);
        }
    }
}
#endif

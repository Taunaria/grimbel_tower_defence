using System;
using System.Collections.Generic;

namespace Grimbel.Map
{
    // One frame per open page. Controls belong only to the last rendered top page.
    internal sealed class MenuFlow
    {
        internal enum Page { Workshop, TextSize, Preview, Dialog, Solo, Profiles, Saves, Backups, Settings, Bind, Conflict, Display, Discard, HomeError, Main, FreePlay, Challenges, Endless, Lessons, Campaigns, Region, Briefing, Market }

        sealed class Frame
        {
            public Page Page;
            public string Focus, Selection;
        }

        readonly Stack<Frame> pages=new();
        readonly List<(string id,Action run)> controls=new();
        public bool FromMain { get; private set; }
        public bool Open => pages.Count!=0;
        public Page Top => pages.Peek().Page;
        public string Focus => pages.Peek().Focus;
        public string Selection => pages.Peek().Selection;
        public void Select(string id) => pages.Peek().Selection=id;

        public void Push(Page page,string focus,string selection=null)
        {
            controls.Clear();
            if (!Open) FromMain=page==Page.Main;
            pages.Push(new Frame { Page=page, Focus=focus, Selection=selection });
        }

        public void Back()
        {
            controls.Clear();
            pages.Pop();
            if (!Open) FromMain=false;
        }

        public void Clear()
        {
            controls.Clear();
            pages.Clear();
            FromMain=false;
        }

        public void BeginLayout() => controls.Clear();

        int Find(string id) => controls.FindIndex(c=>c.id==id);

        public void Register(string id,Action action)
        {
            if (Find(id)>=0) throw new InvalidOperationException("Duplicate menu control "+id);
            controls.Add((id,action));
        }

        public void EndLayout()
        {
            if (Find(Focus)<0 && controls.Count>0) pages.Peek().Focus=controls[0].id;
        }

        public void Move(bool reverse)
        {
            int n=controls.Count;
            if (n==0) return;
            int index=Find(Focus);
            pages.Peek().Focus=controls[(index+n+(reverse ? -1 : 1))%n].id;
        }

        public void Activate(string id)
        {
            int index=Find(id);
            if (index<0) return;
            pages.Peek().Focus=id;
            controls[index].run();
        }
    }
}

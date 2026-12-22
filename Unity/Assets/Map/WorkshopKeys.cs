using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // Local to the player and save slot. A binding follows a site, never its position in the list.
    internal sealed class WorkshopKeys
    {
        readonly List<int> sites = new();
        string prefix;
        int cell = -1;
        public int Cell => cell;
        public string Name => Describe(cell);
        public string Binding => string.Join(", ", Enumerable.Range(1,9).Where(n=>Get(n)==cell));
        static string Describe(int i) => i switch {
            Tower => T("workshopKeys.watchtower"), Goal => T("workshopKeys.cauldron"), Construction.Home => T("workshopKeys.workshop"),
            -1 => T("workshopKeys.free"), _ => T("workshopKeys.wall", ("x", i%Width), ("y", i/Width))
        };

        public void Refresh(GameSimulation game, ConstructionSnapshot board, string role)
        {
            prefix = $"LastGap.{game.RuleVersion}.{role}.site.";
            sites.Clear();
            sites.AddRange(new[]{Tower, Construction.Home, Goal});
            foreach (var s in board.Sections)
                if (s.State==WorkState.Done && s.Order.Kind==WorkKind.Wall) sites.Add(s.Order.Cell);
            if (!sites.Contains(cell)) Clear();
        }

        int Get(int n) => PlayerPrefs.GetInt(prefix+n,-1);
        public void Clear() => cell=-1;
        public bool Focus(int site)
        {
            if (!sites.Contains(site)) return false;
            cell=site;
            return true;
        }

        public void Cycle(bool reverse)
        {
            int i=sites.IndexOf(cell);
            cell=sites[i<0 ? (reverse ? sites.Count-1 : 0) : (i+(reverse ? -1 : 1)+sites.Count)%sites.Count];
        }

        public void Assign(int number, Action<string,Action> confirm)
        {
            int target=cell, old=Get(number);
            if (target<0) return;
            void Save()
            {
                if (old==target) PlayerPrefs.DeleteKey(prefix+number);
                else PlayerPrefs.SetInt(prefix+number,target);
                PlayerPrefs.Save();
            }
            if (old<0 || old==target) Save();
            else confirm(T("workshopKeys.move.key.from.to", ("number", number), ("oldSite", Describe(old)), ("site", Name)),Save);
        }

        public void Read(Action<int> tool, Action<string,Action> confirm, Func<KeyCode,bool> down, Func<KeyCode,bool> held,KeyCode[] bindings=null)
        {
            down ??= Input.GetKeyDown;
            held ??= Input.GetKey;
            bool ctrl=held(KeyCode.LeftControl) || held(KeyCode.RightControl);
            bool alt=held(KeyCode.LeftAlt) || held(KeyCode.RightAlt);
            if (!ctrl && !alt && bindings!=null)
            {
                if (down(bindings[4])) Cycle(held(KeyCode.LeftShift) || held(KeyCode.RightShift));
                else if (down(bindings[3])) Focus(Tower);
                else for (int i=0;i<3;i++)
                    if (down(bindings[i])) { tool(i+1); return; }
                for (int i=4;i<=5;i++)
                    if (!bindings.Contains((KeyCode)((int)KeyCode.Alpha0+i)) && down((KeyCode)((int)KeyCode.Alpha0+i))) tool(i);
                return;
            }
            if (down(KeyCode.Tab))
                Cycle(held(KeyCode.LeftShift) || held(KeyCode.RightShift));
            for (int n=1;n<=9;n++)
            {
                if (!down((KeyCode)((int)KeyCode.Alpha0+n))) continue;
                if (held(KeyCode.LeftControl) || held(KeyCode.RightControl))
                    Assign(n,confirm);
                else if (held(KeyCode.LeftAlt) || held(KeyCode.RightAlt))
                    Focus(Get(n));
                else tool(n);
            }
        }
    }
}

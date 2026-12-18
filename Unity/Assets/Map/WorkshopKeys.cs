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
            Tower => "Wachturm", Goal => "Kessel", Construction.Home => "Bauhütte",
            -1 => "frei", _ => $"Mauer {i%Width}/{i/Width}"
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
                PlayerPrefs.SetInt(prefix+number,old==target ? -1 : target);
                PlayerPrefs.Save();
            }
            if (old<0 || old==target) Save();
            else confirm($"Taste {number} von {Describe(old)} auf {Name} legen?",Save);
        }

        public void Read(Action<int> tool, Action<string,Action> confirm)
        {
            if (Input.GetKeyDown(KeyCode.Tab))
                Cycle(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            for (int n=1;n<=9;n++)
            {
                if (!Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0+n))) continue;
                if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    Assign(n,confirm);
                else if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
                    Focus(Get(n));
                else tool(n);
            }
        }
    }
}

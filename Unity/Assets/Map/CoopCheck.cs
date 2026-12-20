#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // One driver in each player. Files are only barriers and evidence, never gameplay input.
    public sealed class CoopCheck : MonoBehaviour
    {
        private MissionView view;
        private CoopSession session;
        private string folder, role, other;
        private readonly WaitForEndOfFrame rendered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Environment.GetCommandLineArgs().Contains("-checkCoop")) return;
            Application.logMessageReceived += (_, _, type) =>
            {
                if (type is LogType.Exception or LogType.Error or LogType.Assert) Application.Quit(1);
            };
            Camera.main.gameObject.AddComponent<CoopCheck>();
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("CoopCheck: " + detail);
        }

        private IEnumerator Until(Func<bool> ready, string name)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            while (!ready())
            {
                Require(Time.realtimeSinceStartup < deadline, "timeout " + name);
                yield return null;
            }
        }

        private string Route(AttackerKind kind)
        {
            int cell = Entrance;
            var route = new StringBuilder();
            for (int i = 0; i < Count && cell != Goal; i++)
            {
                route.Append(cell).Append(',');
                cell = view.Game.Mission.NextCell(cell, kind);
                Require(cell >= 0, "route interrupted");
            }
            Require(cell == Goal, "route loop");
            return route.Append(Goal).ToString();
        }

        private string Fingerprint()
        {
            using var sha = SHA256.Create();
            string data = JsonUtility.ToJson(view.Game.Capture()) + JsonUtility.ToJson(view.Board)
                + (view.Game.IsHome ? string.Join("|",session.Current.Seals)
                    : Route(AttackerKind.Walker) + "|" + Route(AttackerKind.Climber));
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data))).Replace("-", "");
        }

        private IEnumerator Checkpoint(string name, bool closed = false)
        {
            yield return rendered;
            var game = view.Game;
            var state = session.Current;
            var job = view.Board.Sections.Single();
            var free = view.Board.Free;
            var total = job.Reserved + job.Used;
            int fork = Cell(4, 7);
            int walker = game.Mission.NextCell(fork, AttackerKind.Walker);
            int climber = game.Mission.NextCell(fork, AttackerKind.Climber);
            Require(job.Order.Kind == WorkKind.Wall && free.Equals(default(Materials)) &&
                total.Equals(new Materials(6, 2)) && view.Models.Gate.activeSelf == closed &&
                walker == (closed ? fork - Width : fork + 1) && climber == fork + 1, name);
            Require(state.Snapshot.Mission.Commands.Length + state.Snapshot.Pending.Length == 1, "command count");
            string digest = Fingerprint();
            string owner = CoopOrders.Owner(state.Snapshot, job.Order.OrderId);
            Debug.Log($"CoopCheck {role} {name} step={game.Step} owner={owner} host={state.HostResult} guest={state.GuestResult} " +
                $"free={free.Stone}/{free.Wood} reserved={job.Reserved.Stone}/{job.Reserved.Wood} " +
                $"used={job.Used.Stone}/{job.Used.Wood} wall={job.Progress}/600 fork={walker}/{climber} sha256={digest}");
            yield return Evidence(name, digest);
        }

        private IEnumerator Evidence(string name, string digest, string parkedPlacement = null)
        {
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
            File.WriteAllBytes(Path.Combine(folder, role + "-" + name + ".jpg"), image.EncodeToJPG(90));
            Destroy(image);
            string mine = Path.Combine(folder, role + "-" + name + ".sha");
            string theirs = Path.Combine(folder, other + "-" + name + ".sha");
            string placement = parkedPlacement ?? view.Plants.Fingerprint();
            Debug.Log($"T3 {role} {name} placement={placement}");
            digest += "|" + placement;
            File.WriteAllText(mine + ".tmp", digest);
            File.Move(mine + ".tmp", mine);
            yield return Until(() => File.Exists(theirs), name);
            Require(File.ReadAllText(theirs) == digest, "different states " + name);
        }

        private IEnumerator VillagePoint(string name)
        {
            view.Frame();
            yield return rendered;
            string digest = Fingerprint();
            Require(view.Hud.Builder.Line==null,"speech during visit");
            Debug.Log($"Village {role} {name} step={view.Game.Step} sections={view.Board.Sections.Length} " +
                $"free={view.Board.Free.Stone}/{view.Board.Free.Wood} seals={session.Current.Seals.Length} " +
                $"guest={session.Current.GuestResult} sha256={digest}");
            yield return Evidence(name,digest);
        }

        private IEnumerator VisitCheck()
        {
            bool host = session.Host;
            int wall = Cell(16, 8), extra = Cell(17, 8);
            Require(view.Game.IsHome && view.Game.Mission == null, "expected village");
            string empty = Fingerprint();
            if (!host) view.Place(WorkKind.Wall, wall); // Bypass the visitor UI.
            yield return Until(() => session.Current.GuestResult == "Nur Ansicht", "visitor denied");
            Require(Fingerprint() == empty, "visitor changed village");
            yield return VillagePoint("denied");
            if (host)
            {
                view.Place(WorkKind.Trench, Cell(13,7), Cell(14,7), Cell(15,7));
                view.Place(WorkKind.Wall, wall);
                view.Begin();
                view.Advance(TimeSpan.FromSeconds(110));
            }
            yield return Until(() => view.Game.Step == 1100, "building");
            Require(view.Game.Construction.IsWall(wall) && view.Game.Construction.IsTrench(Cell(14,7))
                && view.Board.Free.Equals(new Materials(54,18)), "earth and building");
            yield return VillagePoint("built");
            string village = JsonUtility.ToJson(view.Game.Capture());
            // Only the host switches scenes. Compare the parked village to the guest's live village.
            string villagePlacement = view.Plants.Fingerprint();
            if (host) view.SwitchVillage();
            yield return Until(() => session.Current.Event == "Gastgeber auf Mission", "park village");
            if (!host) Require(village == JsonUtility.ToJson(view.Game.Capture()), "guest left village");
            yield return rendered;
            using (var sha = SHA256.Create())
                yield return Evidence("away", BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(village))),
                    host ? villagePlacement : null);
            if (host)
            {
                for (int attempt=0; attempt<2; attempt++)
                {
                    if (attempt > 0) view.SwitchVillage();
                    Require(view.Game.Mission != null && !view.Game.Construction.IsWall(wall)
                        && !view.Game.Construction.IsTrench(Cell(14,7)), "separate mission");
                    view.Place(WorkKind.Wall, Gap);
                    view.Begin();
                    view.Advance(TimeSpan.FromSeconds(120));
                    Require(view.Game.Mission.Phase == MissionPhase.Victory, "mission failed");
                    Debug.Log($"Village mission win {attempt+1} {view.Game.MapId} step={view.Game.Step}");
                    view.SwitchVillage();
                    Require(session.Error == null && session.Current.Seals.Length == 1, "duplicate seal");
                }
            }
            yield return Until(() => session.Current.Seals.Length == 1, "reward");
            Require(village == JsonUtility.ToJson(view.Game.Capture()), "changed on return");
            yield return VillagePoint("returned");
            Require(view.Plants.Fingerprint() == villagePlacement, "village placement changed on return");
            string epoch = session.Current.Epoch;
            if (host)
            {
                view.Place(WorkKind.Wall, extra);
                view.Advance(TimeSpan.FromSeconds(50));
                Require(view.Game.Construction.IsWall(extra), "extra wall");
                view.SaveOrLoad(true);
                Require(session.Error == null, "load village");
            }
            yield return Until(() => session.Current.Epoch != epoch, "village reloaded");
            Require(village == JsonUtility.ToJson(view.Game.Capture()) &&
                session.Current.Seals.Single() == Id, "wrong village after load");
            yield return VillagePoint("loaded");
            if (!host) session.Disconnect();
            yield return Until(() => !session.Connected, "leave village");
            yield return Until(() => session.Connected, "rejoin village");
            if (!host) view.Place(WorkKind.Trench, extra);
            yield return Until(() => session.Current.GuestResult == "Nur Ansicht", "rejoin denied");
            Require(village == JsonUtility.ToJson(view.Game.Capture()), "visitor wrote after reconnect");
            yield return VillagePoint("rejoined");
            if (host)
            {
                view.Place(WorkKind.Wall, extra);
                view.Advance(TimeSpan.FromSeconds(50));
            }
            yield return Until(() => view.Game.Construction.IsWall(extra), "live change");
            Require(view.Board.Free.Equals(new Materials(48,16)), "second cost");
            yield return VillagePoint("updated");
        }

        private IEnumerator WeatherCheck()
        {
            var reference = new System.Collections.Generic.Dictionary<long,string>();
            int thaw = session.ThawStep;
            foreach (string run in new[] { "direct", "reload" })
            {
                if (run == "reload")
                {
                    if (session.Host) view.Restart();
                    yield return Until(() => view.Game.Step == 0, "weather restart");
                    yield return rendered;
                    yield return Evidence("restart", Fingerprint());
                }
                foreach (long step in view.WeatherSteps)
                {
                    view.Hud.TestTime+=21;
                    // The guest must advance its test clock before receiving the event.
                    // Otherwise the 21 s jump can expire the new pose before inspection.
                    string ready = Path.Combine(folder, $"guest-{run}-{step}.ready");
                    if (session.Host)
                    {
                        yield return Until(() => File.Exists(ready), "guest clock " + step);
                        view.NextWeatherStep();
                    }
                    else File.WriteAllText(ready, string.Empty);
                    yield return Until(() => view.Game.Step == step, "weather step " + step);
                    if (run == "reload" && (step == MissionRules.FrostStep-1 || step == thaw-1))
                    {
                        string epoch = session.Current.Epoch;
                        string before = Fingerprint();
                        yield return rendered;
                        yield return Evidence("before-load-" + step, before);
                        if (session.Host)
                        {
                            view.SaveOrLoad(false);
                            Require(session.Error == null, "save weather");
                            view.NextWeatherStep();
                            view.SaveOrLoad(true);
                            Require(session.Error == null, "load weather");
                        }
                        yield return Until(() => session.Current.Epoch != epoch, "new weather epoch");
                        Require(view.Game.Step == step && before == Fingerprint(), "weather save mismatch");
                    }
                    view.Frame();
                    yield return rendered;
                    var game = view.Game;
                    var builder=view.Hud.Builder;
                    if (step==MissionRules.FrostStep) Require(builder.Pose==5 && builder.Line!=null,"frost");
                    if (step==thaw-1)
                        Require(run=="direct" ? builder.Pose==4 && builder.Line=="Das Eis taut! Runter da!" :
                            builder.Pose==0 && builder.Line==null,"warning and reload");
                    var job = view.Board.Sections.Single();
                    var unit = game.Mission.Capture().Attackers.Single();
                    var workers = view.Board.Workers;
                    var phase = game.Construction.CrossingState;
                    bool ice = step >= MissionRules.FrostStep && step < thaw;
                    var scenery=GameObject.Find("Fichten und Tümpel").GetComponent<Renderer>().sharedMaterial;
                    Require(scenery.GetFloat("_Frozen")==(!ice ? 0 : step==thaw-1 ? 2 : 1),
                        "crossing display " + step);
                    Require((phase == Crossing.Ice) == ice && unit.Active && workers.Length == 2 &&
                        job.Order.OrderId == 1 && job.State != WorkState.Cancelled &&
                        view.Board.Free.Equals(new Materials(6,2)), "lost state " + step);
                    var attack = MissionHud.WeatherPath(game, unit.Cell, -1).ToArray();
                    var work = MissionHud.WeatherPath(game, workers[0].Cell, 0).ToArray();
                    Require(attack.Last() == Goal && work.Length < Count, "invalid weather path");
                    if (step <= 27)
                        Require(work.Contains(Gap) == ice && attack.Contains(Gap) == ice, "frost routes");
                    if (step == thaw-1)
                        Require(thaw == 51 ? workers.All(w => w.Cell == Gap) : unit.Cell == Gap, "empty ice");
                    if (step >= thaw)
                        Require(work.Skip(1).All(c => c != Gap) && attack.Skip(1).All(c => c != Gap), "new entry");
                    if (step >= thaw+5)
                        Require(work[0] != Gap && unit.Cell != Gap, "stranded");
                    if (step == 85) Require(job.Progress > 0, "work not resumed");
                    string paths = string.Join(",",work) + "|" + string.Join(",",attack);
                    using var sha = SHA256.Create();
                    string digest = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                        Fingerprint() + "|" + phase + "|" + paths))).Replace("-", "");
                    if (run == "direct") reference.Add(step,digest);
                    else Require(reference[step] == digest, "weather replay " + step);
                    Debug.Log($"Weather {role} {run} step={step} phase={phase} job={job.Order.OrderId} " +
                        $"progress={job.Progress} workers={workers[0].Cell},{workers[1].Cell} enemy={unit.Cell} " +
                        $"paths={paths} sha256={digest}");
                    yield return Evidence(run + "-" + step, digest);
                    if (step==thaw-1)
                    {
                        // Keep the normal capture above. Also check the warning
                        // with both routes, the selection and grid over the ice.
                        var land=GetComponent<GapView>();
                        view.Hud.ToggleDiagnostic();
                        land.ShowGrid(true);
                        land.Aim(Gap);
                        view.Frame();
                        yield return rendered;
                        Require(scenery.GetFloat("_Grid")==1 && scenery.GetFloat("_Frozen")==2,
                            "warning with grid");
                        yield return Evidence(run+"-routes-"+step,digest);
                        land.Aim(-1);
                        land.ShowGrid(false);
                        view.Hud.ToggleDiagnostic();
                        view.Frame();
                    }
                }
            }
        }

        private IEnumerator Start()
        {
            Time.timeScale = 0; // Advance only the host, in exact steps between comparisons.
            yield return rendered;
            view = GetComponent<GapView>().Mission;
            session = view.Coop;
            view.Hud.TestTime=100;
            view.Hud.Speech=true;
            view.Hud.Reduced=false;
            bool host = session.Host;
            role = host ? "host" : "guest";
            other = host ? "guest" : "host";
            folder = Path.GetDirectoryName(Application.consoleLogPath);
            Debug.Log($"CoopCheck {role} v{Application.version} build={Application.buildGUID} seed={view.Game.Seed} " +
                $"map={view.Game.MapId} rules={view.Game.RuleVersion}");
            yield return Until(() => session.Connected, "connect");
            Require(!view.Hud.Diagnostic,"unexpected diagnostic");
            if (host)
            {
                string before=Fingerprint();
                view.Hud.ToggleDiagnostic();
                view.Frame();
                Require(view.Hud.Diagnostic && before==Fingerprint(),"host diagnostic changed snapshot");
            }
            yield return rendered;
            Require(view.Hud.Diagnostic==host,"diagnostic crossed connection");
            if (host) view.Hud.ToggleDiagnostic();
            yield return rendered;
            string initial=Fingerprint();
            var hud=view.Hud;
            bool visitor=session.Visit && !host;
            if (visitor)
            {
                float scale=Mathf.Min(Screen.width/1220f,Screen.height/720f);
                view.HandleHud(new Vector3(Screen.width/2f+570*scale,Screen.height-30*scale),true);
                yield return rendered;
                view.HandleHud(new Vector3(Screen.width/2f+120*scale,Screen.height/2f+54*scale),true);
            }
            else hud.BookKey(KeyCode.F1);
            yield return rendered;
            hud.CheckBook(session.Visit ? 1 : 2,0,visitor);
            if (session.ThawStep>0)
            {
                hud.BookKey(KeyCode.RightArrow);
                yield return rendered;
                hud.CheckBook(2,1);
            }
            Require(view.HandleHud(Vector3.zero,true) && Fingerprint()==initial,"book changed game");
            yield return Evidence("book",initial);
            hud.BookKey(KeyCode.Escape);
            yield return rendered;
            Require(hud.HasBookFocus && hud.Modal==visitor,"book return");
            if (visitor) hud.BookKey(KeyCode.Escape);
            yield return rendered;
            Require(!hud.Modal,"book menu");
            Debug.Log($"Field book passed {role} {Screen.width}x{Screen.height}");
            if (session.Visit)
            {
                yield return VisitCheck();
                Debug.Log($"CoopCheck passed {role} visit {Application.buildGUID}");
                Application.Quit(0);
                yield break;
            }
            if (session.ThawStep > 0)
            {
                yield return WeatherCheck();
                Debug.Log($"CoopCheck passed {role} weather thaw={session.ThawStep} {Application.buildGUID}");
                Application.Quit(0);
                yield break;
            }
            view.Place(WorkKind.Wall, Gap);
            yield return Until(() => !string.IsNullOrEmpty(session.Current.HostResult) &&
                !string.IsNullOrEmpty(session.Current.GuestResult), "collision");
            Require(view.Game.Step == 0 && session.Current.HostResult == "angenommen" &&
                session.Current.GuestResult.Contains("Feld belegt"), "same plot");
            yield return Checkpoint("collision");
            if (!host) view.Place(WorkKind.TowerUpgrade, Tower);
            yield return Until(() => session.Current.GuestResult.Contains("Material fehlt"), "materials");
            yield return Checkpoint("materials");
            Require(view.Hud.Builder.Pose==(host ? 2 : 3),"local order result");
            var duration = TimeSpan.FromTicks(SimulationTime.StepDuration.Ticks * 210);
            if (host)
            {
                view.Begin();
                view.Advance(duration);
                view.SaveOrLoad(false);
            }
            yield return Until(() => session.Current.Event == "Gespeichert", "save");
            string saved = Fingerprint();
            Require(view.Board.Sections.Single().Progress is > 0 and < 600, "unfinished wall");
            yield return Checkpoint("saved");
            int sounds=view.Models.Audio.Plays;
            if (!host) session.Disconnect();
            yield return Until(() => !session.Connected, "disconnect");
            Debug.Log($"CoopCheck {role} disconnected at {view.Game.Step}");
            if (host) view.Advance(duration);
            yield return Until(() => session.Connected && view.Game.Step == 420, "reconnect");
            string complete = Fingerprint();
            yield return Checkpoint("reconnected", true);
            Require(view.Hud.Builder.Pose==0 && view.Hud.Builder.Line==null,"reconnect replay");
            Require(host || view.Models.Audio.Plays==sounds,"guest audio replay");
            sounds=view.Models.Audio.Plays;
            if (host) view.SaveOrLoad(true);
            yield return Until(() => session.Current.Event == "Geladen", "load");
            Require(saved == Fingerprint(), "save mismatch");
            yield return Checkpoint("loaded");
            Require(view.Models.Audio.Plays==sounds,"load audio replay");
            Require(view.Hud.Builder.Pose==0 && view.Hud.Builder.Line==null,"load replay");
            if (host) view.Advance(duration);
            yield return Until(() => view.Game.Step == 420, "rebuild");
            Require(complete == Fingerprint(), "replay mismatch");
            yield return Checkpoint("rebuilt", true);
            Debug.Log($"CoopCheck passed {role} {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif

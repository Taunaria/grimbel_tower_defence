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
                + Route(AttackerKind.Walker) + "|" + Route(AttackerKind.Climber);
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

        private IEnumerator Evidence(string name, string digest)
        {
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
            File.WriteAllBytes(Path.Combine(folder, role + "-" + name + ".jpg"), image.EncodeToJPG(90));
            Destroy(image);
            string mine = Path.Combine(folder, role + "-" + name + ".sha");
            string theirs = Path.Combine(folder, other + "-" + name + ".sha");
            File.WriteAllText(mine + ".tmp", digest);
            File.Move(mine + ".tmp", mine);
            yield return Until(() => File.Exists(theirs), name);
            Require(File.ReadAllText(theirs) == digest, "different states " + name);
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
                    if (session.Host) view.NextWeatherStep();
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
                    var job = view.Board.Sections.Single();
                    var unit = game.Mission.Capture().Attackers.Single();
                    var workers = view.Board.Workers;
                    var phase = game.Construction.CrossingState;
                    bool ice = step >= MissionRules.FrostStep && step < thaw;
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
                }
            }
        }

        private IEnumerator Start()
        {
            Time.timeScale = 0; // Advance only the host, in exact steps between comparisons.
            yield return rendered;
            view = GetComponent<GapView>().Mission;
            session = view.Coop;
            bool host = session.Host;
            role = host ? "host" : "guest";
            other = host ? "guest" : "host";
            folder = Path.GetDirectoryName(Application.consoleLogPath);
            Debug.Log($"CoopCheck {role} v{Application.version} build={Application.buildGUID} seed={view.Game.Seed} " +
                $"map={view.Game.MapId} rules={view.Game.RuleVersion}");
            yield return Until(() => session.Connected, "connect");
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
            if (!host) session.Disconnect();
            yield return Until(() => !session.Connected, "disconnect");
            Debug.Log($"CoopCheck {role} disconnected at {view.Game.Step}");
            if (host) view.Advance(duration);
            yield return Until(() => session.Connected && view.Game.Step == 420, "reconnect");
            string complete = Fingerprint();
            yield return Checkpoint("reconnected", true);
            if (host) view.SaveOrLoad(true);
            yield return Until(() => session.Current.Event == "Geladen", "load");
            Require(saved == Fingerprint(), "save mismatch");
            yield return Checkpoint("loaded");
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

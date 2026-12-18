using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed class CoopSession : IDisposable
    {
        [Serializable]
        internal sealed class State
        {
            public string Epoch;
            public SimulationSnapshot Snapshot;
            public int Walking, Shot = -1;
            public string HostResult, GuestResult;
            public string Event;
        }

        public readonly bool Host;
        public readonly int ThawStep;
        private readonly CoopLink link;
        private readonly string savePath;
        private readonly bool previousBackground;
        private CoopRequest outgoing;
        private bool dirty;
        private float retry;
        public State Current { get; private set; } = new();
        public bool Connected => link.Connected && Current.Epoch != null && retry == 0;
        public string Error { get; private set; }
        public string Role => Host ? CoopOrders.Host : CoopOrders.Guest;

        public static CoopSession Open()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool host = args.Contains("-coopHost");
            if (!host && !args.Contains("-coopGuest")) return null;
            // Keep the automated run away from a player's own save.
            string path = args.Contains("-checkCoop") ? Path.GetDirectoryName(Application.consoleLogPath)
                : Application.persistentDataPath;
            int thaw = args.Contains("-weather") ? (args.Contains("-lateThaw") ? 61 : 51) : 0;
            return new CoopSession(host, Path.Combine(path, thaw == 0 ? "last-gap-coop.json" :
                $"last-gap-weather-{thaw}.json"), thaw);
        }

        private CoopSession(bool host, string path, int thaw)
        {
            ThawStep = thaw;
            Host = host;
            savePath = path;
            link = new CoopLink(host);
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
        }

        public void Reset(GameSimulation game)
        {
            Current = new State { Epoch = Host ? Guid.NewGuid().ToString("N") : null, Snapshot = game.Capture() };
            dirty = Host;
        }

        public void Publish(GameSimulation game, int walking, int shot)
        {
            Current.Snapshot = game.Capture();
            Current.Walking = walking;
            Current.Shot = shot;
            dirty = true;
        }

        private void Decide(GameSimulation game, string author, CoopRequest request)
        {
            var result = CoopOrders.Submit(game, Current.Epoch, author, request);
            string message = result switch
            {
                OrderResult.Accepted => "angenommen",
                OrderResult.Occupied => "abgelehnt · Feld belegt",
                OrderResult.Insufficient => "abgelehnt · Material fehlt",
                OrderResult.NotOwner => "abgelehnt · fremder Auftrag",
                OrderResult.Stale => "abgelehnt · alter Spielstand",
                _ => "abgelehnt · ungültig"
            };
            if (author == CoopOrders.Host) Current.HostResult = message;
            else Current.GuestResult = message;
            Current.Snapshot = game.Capture();
            dirty = true;
        }

        public void Submit(GameSimulation game, CoopRequest request)
        {
            Error = null;
            request.Epoch = Current.Epoch;
            if (Host) Decide(game, Role, request);
            else if (!Connected) Error = "Getrennt · Eingabe verworfen";
            else if (outgoing != null) Error = "Bitte Auftrag erneut senden";
            else outgoing = request;
        }

        public void Disconnect()
        {
            link.Disconnect();
            outgoing = null;
            retry = Time.unscaledTime + .5f;
        }

        // A guest can replace its view only from a complete, validated host snapshot.
        // On reconnect there is no replay of unconfirmed inputs.
        public void Pump(GameSimulation game, Action<State, GameSimulation> replace)
        {
            try
            {
                if (!link.Connected)
                {
                    if (Time.unscaledTime < retry) return;
                    link.Connect();
                    if (!link.Connected) return;
                    dirty = Host;
                    if (Host) retry = 0;
                    else retry = float.PositiveInfinity;
                }
                string frame = link.Poll();
                if (frame != null)
                {
                    if (Host) Decide(game, CoopOrders.Guest, JsonUtility.FromJson<CoopRequest>(frame));
                    else
                    {
                        Restore(frame, replace);
                        retry = 0;
                        Error = null;
                    }
                }
                if (Host && dirty && link.TrySend(JsonUtility.ToJson(Current))) dirty = false;
                if (!Host && outgoing != null && link.TrySend(JsonUtility.ToJson(outgoing))) outgoing = null;
            }
            catch (Exception ex) when (ex is IOException or SocketException or ArgumentException or InvalidDataException)
            {
                Disconnect();
                if (ex is not (EndOfStreamException or SocketException))
                    Debug.LogWarning("Koop: " + ex.Message);
            }
        }

        private void Restore(string json, Action<State, GameSimulation> replace)
        {
            var state = JsonUtility.FromJson<State>(json);
            if (state?.Snapshot?.Mission?.Rules == null || state.Snapshot.Mission.Rules.ThawStep != ThawStep ||
                string.IsNullOrEmpty(state.Epoch))
                throw new InvalidDataException("Kein Koop-Spielstand");
            var game = GameSimulation.Restore(state.Snapshot, LastGapMission.Version);
            if (Host)
            {
                state.Epoch = Guid.NewGuid().ToString("N");
                state.Event = "Geladen";
                dirty = true;
            }
            Current = state;
            replace(state, game);
        }

        public void SaveOrLoad(bool load, Action<State, GameSimulation> replace)
        {
            if (!Host) return;
            try
            {
                Error = null;
                if (load) Restore(File.ReadAllText(savePath), replace);
                else
                {
                    File.WriteAllText(savePath + ".tmp", JsonUtility.ToJson(Current));
                    if (File.Exists(savePath)) File.Replace(savePath + ".tmp", savePath, null);
                    else File.Move(savePath + ".tmp", savePath);
                    Current.Event = "Gespeichert";
                    dirty = true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                Error = load ? "Laden fehlgeschlagen" : "Speichern fehlgeschlagen";
                Debug.LogWarning(Error + " · " + ex.Message);
            }
        }

        public void Dispose()
        {
            link.Dispose();
            Application.runInBackground = previousBackground;
        }
    }
}

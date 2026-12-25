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
            public string Epoch, Ground;
            public SimulationSnapshot Snapshot;
            public int Walking, Shot = -1;
            public string HostResult, GuestResult;
            public string Event;
            public string[] Seals = Array.Empty<string>();
        }

        internal const string Shortage="coop.shortage";
        public readonly bool Host;
        public readonly int ThawStep;
        public readonly bool Visit;
#if GTD_G7
        MissionEarth guestGround;
#endif
        private bool unreadable;
        private readonly CoopLink link;
        internal readonly LanRoom Room;
        private readonly string savePath;
        private readonly bool previousBackground;
        private CoopRequest outgoing;
        private bool dirty;
        private float retry;
        public State Current { get; private set; } = new();
        public bool Connected => (Room?.Online ?? link.Connected) && Current.Epoch != null && retry == 0;
        public string ErrorKey { get; private set; }
        internal string Error => ErrorKey==null ? null : Words.T(ErrorKey);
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
            bool visit = args.Contains("-visit");
            return new CoopSession(host, Path.Combine(path, visit ? "home-1.json" : thaw == 0 ? "last-gap-coop.json" :
                $"last-gap-weather-{thaw}.json"), thaw, visit);
        }

        private CoopSession(bool host, string path, int thaw, bool visit)
        {
            Visit = visit;
            ThawStep = visit ? 0 : thaw;
            Host = host;
            savePath = path;
            link = new CoopLink(host);
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
        }

        internal CoopSession(LanRoom room)
        {
            Room = room;
            Host = room.Host;
            if (!Host) return;
            Archive = room.ResumeArchive ?? OpenArchive(room);
            if (room.Resuming) SetLoaded(room.Saved);
            room.BeforeLeave = SaveOnExit;
            Application.wantsToQuit += SaveOnExit;
        }

        internal static LanArchive OpenArchive(LanRoom room)
        {
            string root = Application.persistentDataPath;
#if GRIMBEL_PLAYTEST
            if (Words.Isolated)
                root = Path.GetDirectoryName(Application.consoleLogPath);
#endif
            return new LanArchive(Path.Combine(root,"Lan"), Application.version, room,
                save => JsonUtility.ToJson(save), JsonUtility.FromJson<LanSave>);
        }

        internal readonly LanArchive Archive;
        internal string SaveErrorKey { get; private set; }
        internal string SaveError => SaveErrorKey==null ? null : Words.T(SaveErrorKey);

        internal bool Store(SaveReason reason, string name = null)
        {
            if (Archive == null) return false;
            try
            {
                Archive.Save(Current.Snapshot, Current.Walking, Current.Shot, reason, name, Current.Ground);
                SaveErrorKey = null;
                Current.Event = reason == SaveReason.Manual ? "coop.saved" : "coop.autosaved";
                dirty = true;
                return true;
            }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                SaveErrorKey = "coopSession.save.failed.f.for.older";
                Debug.LogWarning(SaveError+" · "+ex.Message);
                return false;
            }
        }

        internal bool BeforeControlChange() => Store(SaveReason.Control);
        bool SaveOnExit() => Current.Snapshot == null || Store(SaveReason.Exit);

        internal bool Load(LanArchive.Entry entry, Action<State,GameSimulation> replace, bool confirmReplacement)
        {
            if (Archive == null) return false;
            LanSave save;
            GameSimulation game;
            if (confirmReplacement && !BeforeControlChange()) return false;
            try { save = Archive.Load(entry, out game, confirmReplacement); }
            catch (Exception ex) when (LanArchive.FileError(ex))
            {
                SaveErrorKey = "coopSession.load.failed.f.for.older";
                Debug.LogWarning(SaveError+" · "+ex.Message);
                return false;
            }
            SetLoaded(save);
            replace(Current, game);
            return true;
        }

        void SetLoaded(LanSave save)
        {
            Current = new State { Epoch=Guid.NewGuid().ToString("N"), Snapshot=save.Snapshot, Ground=save.Ground,
                Walking=save.Walking, Shot=save.Shot, Event="coop.loaded" };
            dirty = true;
            SaveErrorKey = ErrorKey = null;
        }

        public void Reset(GameSimulation game)
        {
            if (Current.Snapshot != null) Archive?.NewParty();
            SaveErrorKey = null;
            Current = new State { Epoch = Host ? Guid.NewGuid().ToString("N") : null };
            Capture(game);
            dirty = Host;
        }

        void Capture(GameSimulation game)
        {
            Current.Snapshot = game.Capture();
#if GTD_G7
            if (Room != null && game.Construction.Earth is MissionEarth earth)
                Current.Ground = earth.Packet();
#endif
        }

        public void Publish(GameSimulation game, int walking, int shot)
        {
            Capture(game);
            Current.Walking = walking;
            Current.Shot = shot;
            dirty = true;
        }

        private void Decide(GameSimulation game, string author, CoopRequest request)
        {
            if (Archive != null && !Archive.CanOrder(author == CoopOrders.Host ? CoopSeat.Host : CoopSeat.Guest))
                return;
            var result = CoopOrders.Submit(game, Current.Epoch, author, request);
            string message = result switch
            {
                OrderResult.ReadOnly => "coop.read",
                OrderResult.Accepted => "coop.accepted",
                OrderResult.Occupied => "coop.occupied",
                OrderResult.Insufficient => Shortage,
                OrderResult.NotOwner => "coop.owner",
                OrderResult.Stale => "coop.stale",
                OrderResult.Changed => "coop.changed",
                _ => "coop.invalid"
            };
            if (Room != null) Current.Event = null;
            if (author == CoopOrders.Host)
            {
                if (Visit) Current.Event = null;
                Current.HostResult = message;
            }
            else Current.GuestResult = message;
            Capture(game);
            dirty = true;
        }

        public void Submit(GameSimulation game, CoopRequest request)
        {
            if (unreadable) return;
            ErrorKey = null;
            request.Epoch ??= Current.Epoch;
            if (Host) Decide(game, Role, request);
            else if (!Connected) ErrorKey = "coopSession.disconnected.input.discarded";
            else if (outgoing != null) ErrorKey = "coopSession.please.resend.your.order";
            else outgoing = request;
        }

        public void Disconnect()
        {
            if (Room != null)
            {
                Room.Disconnect();
                outgoing = null;
                return;
            }
            link.Disconnect();
            outgoing = null;
            retry = Time.unscaledTime + .5f;
        }

        // A guest can replace its view only from a complete, validated host snapshot.
        // On reconnect there is no replay of unconfirmed inputs.
        public void Pump(GameSimulation game, Action<State, GameSimulation> replace)
        {
            if (Room != null)
            {
                Room.Tick(Time.unscaledTimeAsDouble, frame =>
                {
                    if (Host) Decide(game, CoopOrders.Guest, JsonUtility.FromJson<CoopRequest>(frame));
                    else
                    {
                        Restore(frame, replace);
                        ErrorKey = null;
                    }
                }, () => Host ? (dirty ? JsonUtility.ToJson(Current) : null) :
                    outgoing == null ? null : JsonUtility.ToJson(outgoing),
                    () => { dirty = false; outgoing = null; });
                if (!Room.Online)
                {
                    dirty = Host;
                    outgoing = null;
                    if (!Host) Current.Epoch = null;
                }
                return;
            }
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
                        ErrorKey = null;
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
            if (string.IsNullOrEmpty(state?.Epoch)) throw new InvalidDataException("Kein Koop-Spielstand");
            GameSimulation game;
            if (Visit)
                game = HomeVillage.RestoreSerialized(new HomeVillage { Village = state.Snapshot, Seals = state.Seals });
            else
            {
                if (state.Snapshot?.Mission?.Rules == null || state.Snapshot.Mission.Rules.ThawStep != ThawStep)
                    throw new InvalidDataException("Keine Koop-Mission");
                if (state.Snapshot.Allies != (Room?.Lineup.Allies ?? default) ||
                    state.Snapshot.Construction?.Separate != (Room?.Lineup.Separate ?? false))
                    throw new InvalidDataException("Dorfwahl passt nicht zur Partie.");
#if GTD_G7
                if (Room != null)
                {
                    bool same = Current.Epoch == state.Epoch && Current.Ground == state.Ground &&
                        Current.Snapshot?.Mission?.Commands?.Length == state.Snapshot.Mission.Commands?.Length &&
                        Current.Snapshot?.Pending?.Length == state.Snapshot.Pending?.Length;
                    try
                    {
                        game = MissionEarth.RestoreLan(state.Snapshot,state.Ground,same ? guestGround : null);
                        guestGround = (MissionEarth)game.Construction.Earth;
                        guestGround.Viewer = CoopOrders.Guest;
                    }
                    catch (Exception ex) when (LanArchive.FileError(ex))
                    {
                        throw new InvalidDataException("Incompatible LAN terrain.",ex);
                    }
                }
                else
#endif
                    game = GameSimulation.Restore(state.Snapshot, LastGapMission.Version);
            }
            if (Host)
            {
                state.Epoch = Guid.NewGuid().ToString("N");
                state.Event = "coop.loaded";
                dirty = true;
            }
            state.HostResult=Words.FeedbackKey(state.HostResult);
            state.GuestResult=Words.FeedbackKey(state.GuestResult);
            state.Event=Words.FeedbackKey(state.Event);
            Current = state;
            replace(state, game);
        }

        public GameSimulation OpenHome()
        {
            var game = HomeVillage.Create();
            Reset(game);
            if (Host && File.Exists(savePath)) SaveOrLoad(true, (_, restored) => game = restored);
            return game;
        }

        private void Write(string json)
        {
            File.WriteAllText(savePath + ".tmp", json);
            if (File.Exists(savePath)) File.Replace(savePath + ".tmp", savePath, null);
            else File.Move(savePath + ".tmp", savePath);
        }

        public bool SaveHome(GameSimulation home, GameSimulation result = null)
        {
            if (!Host || !Visit || unreadable) return false;
            try
            {
                var next = HomeVillage.Capture(home, Current.Seals, result);
                Write(JsonUtility.ToJson(next));
                ErrorKey = null;
                Current.Event = next.Seals.Length > Current.Seals.Length ? "coop.seal" : "coop.homeSaved";
                Current.Seals = next.Seals;
                Current.Snapshot = next.Village;
                dirty = true;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorKey = "coopSession.save.failed";
                Debug.LogWarning(Error + " · " + ex.Message);
                return false;
            }
        }

        public void SaveOrLoad(bool load, Action<State, GameSimulation> replace)
        {
            if (!Host || Room != null) return;
            try
            {
                ErrorKey = null;
                if (Visit)
                {
                    var save = JsonUtility.FromJson<HomeVillage>(File.ReadAllText(savePath));
                    var game = HomeVillage.RestoreSerialized(save);
                    Reset(game);
                    Current.Seals = save.Seals;
                    Current.Event = "coop.homeLoaded";
                    unreadable = false;
                    replace(Current, game);
                }
                else if (load) Restore(File.ReadAllText(savePath), replace);
                else
                {
                    Write(JsonUtility.ToJson(Current));
                    Current.Event = "coop.saved";
                    dirty = true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                if (Visit && File.Exists(savePath)) unreadable = true;
                ErrorKey = load ? "coopSession.load.failed" : "coopSession.save.failed";
                Debug.LogWarning(Error + " · " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (Room != null)
            {
                if (Archive != null)
                {
                    Room.BeforeLeave = null;
                    Application.wantsToQuit -= SaveOnExit;
                }
                return;
            }
            link.Dispose();
            Application.runInBackground = previousBackground;
        }
    }
}

using static Grimbel.Map.Words;
using Grimbel.Simulation;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        enum BookMode { Classic, Ground, Home, Weather }
        enum Chapter { Basics, Building, Ice, Earth }
        enum Reader { Solo, Host, Guest }

        string ChapterName(Chapter chapter) => chapter switch {
            Chapter.Building=>T("book.buildings"),
            Chapter.Earth=>T("survey.earth"),
            Chapter.Ice=>T("book.weather"),
            _=>T("book.basics")
        };

        string Stock(Materials m) => T("book.stone.and.wood", ("stone", m.Stone), ("wood", m.Wood));

        void BuildingPage()
        {
            var wall=WorkCommand.Build(1,WorkKind.Wall,Gap).Cost;
            var tower=WorkCommand.Build(1,WorkKind.TowerUpgrade,Tower).Cost;
            bool one=stock.Equals(wall) && stock.Equals(tower);
            Cover(T("book.the.ballista"),
                T("book.seal.the.gap.or.defend"));
            Heading(T("book.wall.or.ballista"));
            Rule(0,Art.Mauer,T("book.wall",("key",Shortcut(1))),
                T("book.blocks.walkers.at.the.gap", ("cost", Stock(wall))));
            Rule(1,Art.Balliste,T("book.ballista",("key",Shortcut(2))),
                T("book.fires.from.the.watchtower.the", ("cost", Stock(tower))));
            Rule(2,Art.Sanduhr,T("book.starting.stock", ("stock", Stock(stock))),
                T("book.allow.for.travel.and.queued"));
            Note(one ? T("book.i.counted.twice.enough.for") :
                T("book.count.first.build.second"));
        }

        void EarthPage()
        {
            Cover(T("survey.cut"),T("survey.check"));
            Heading(T("survey.cross"));
            Rule(0,Art.Graben,T("survey.shallow"),T("survey.wade",
                ("cm",wading.Shallow/10000d),("cost",wading.ShallowCost)));
            Rule(1,Art.Tauwetter,T("survey.deep"),T("survey.limit",
                ("cm",wading.Limit/10000d),("cost",wading.DeepCost)));
            Rule(2,Art.Mauer,T("missionView.retaining.wall"),T("survey.wall"));
            Note(T("survey.note"));
        }

        void IcePage()
        {
            Cover(T("book.the.icy.ditch"),
                T("book.frost.turns.the.ditch.into"));
            Heading(T("book.who.can.cross"));
            Rule(0,Art.Graben,T("book.water"),
                T("book.the.crossing.is.one.tile"));
            Rule(1,Art.Frost,T("book.frost"),
                T("book.workers.and.attackers.can.walk"));
            Rule(2,Art.Tauwetter,T("book.thaw"),
                T("book.no.new.crossings.units.on"));
            Note(T("book.ice.holds.even.for.the"));
        }

        void BasicsPage()
        {
            bool home=mode==BookMode.Home, weather=mode==BookMode.Weather;
            Cover(home ? T("book.home.village") : weather ? T("book.weather.trial") :
                    T("book.the.last.gap"),
                home ? T(reader==Reader.Solo ? "home.hint" : "book.watch.the.host.s.village") :
                weather ? T("book.watch.the.crossing.at.the") :
                    T("book.protect.the.cauldron.for.two"));
            Heading(visitor ? T("book.visiting") : weather ? T("book.follow.the.route") :
                T("book.your.first.order"));
            Rule(0,Art.Sonne,T("book.look.around"),
                T("book.rotate.with.q.e.zoom"));
            if (visitor)
            {
                Rule(1,Art.Feldbuch,T("book.explore.the.village"),
                    T("book.watch.the.host.s.work"));
                Rule(2,Art.Optionen,T("book.connection"),
                    T("book.guest.reconnect"));
                Note(T("book.make.yourself.at.home"));
                return;
            }
            if (weather)
            {
                Rule(1,Art.Frost,T("book.routes"),
                    T("book.enable.routes.in.the.gear"));
                Rule(2,Art.Sanduhr,T("book.next.step"),reader==Reader.Host ?
                    T("book.weather.advance") :
                    T("book.the.host.advances.the.trial"));
                Note(T("book.watch.both.banks"));
                return;
            }
            Rule(1,Art.Graben,T("book.construction"),
                T("book.pick.a.tool.check.the"));
            Rule(2,Art.Bauplatz,T("book.buildings"),
                T("book.tab.and.shift.tab.cycle",("key",Shortcut(4)),("tower",Shortcut(3))));
            Note(home ? T(reader==Reader.Solo ? "home.return" : "book.press.h.for.the.mission") :
                T("book.use.routes.in.the.gear"));
        }
    }
}

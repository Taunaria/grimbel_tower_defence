using Grimbel.Simulation;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        enum BookMode { Classic, Ground, Home, Weather }
        enum Chapter { Basics, Building, Ice }
        enum Reader { Solo, Host, Guest }

        // German is the workshop language. The book can also be read in English
        // without changing the controls, the save or the other player's UI.
        bool english;
        string Local(string de,string en) => english ? en : de;
        string ChapterName(Chapter chapter) => chapter switch {
            Chapter.Building=>Local("Gebäude","Buildings"),
            Chapter.Ice=>Local("Wetter","Weather"),
            _=>Local("Grundlagen","Basics")
        };

        string Stock(Materials m) => Local($"{m.Stone} Stein und {m.Wood} Holz",$"{m.Stone} stone and {m.Wood} wood");

        void BuildingPage()
        {
            var wall=WorkCommand.Build(1,WorkKind.Wall,Gap).Cost;
            var tower=WorkCommand.Build(1,WorkKind.TowerUpgrade,Tower).Cost;
            bool one=stock.Equals(wall) && stock.Equals(tower);
            Cover(Local("Die Balliste","The ballista"),
                Local("Vorn dichtmachen oder vom Turm aus verteidigen?","Seal the gap or defend from the tower?"));
            Heading(Local("Mauer oder Balliste?","Wall or ballista?"));
            Rule(0,Art.Mauer,Local("Mauer · 2","Wall · 2"),
                Local($"Schließt die Lücke für Fußgänger. Kletterer kommen hinüber. Kostet {Stock(wall)}.",
                      $"Blocks walkers at the gap. Climbers get across. Costs {Stock(wall)}."));
            Rule(1,Art.Balliste,Local("Balliste · 3","Ballista · 3"),
                Local($"Schießt vom Wachturm aus. Der kurze Weg bleibt offen. Kostet {Stock(tower)}.",
                      $"Fires from the watchtower. The short route stays open. Costs {Stock(tower)}."));
            Rule(2,Art.Sanduhr,Local($"Startvorrat · {Stock(stock)}",$"Starting stock · {Stock(stock)}"),
                Local("Prüfe vor dem Bestätigen, wie lange Anmarsch und geplante Arbeiten dauern.",
                      "Allow for travel and queued work before confirming."));
            Note(one ? Local("Ich hab zweimal nachgezählt. Es reicht einmal.","I counted twice. Enough for one.") :
                Local("Erst zählen, dann bauen!","Count first, build second!"));
        }

        void IcePage()
        {
            Cover(Local("Der Eisgraben","The icy ditch"),
                Local("Bei Frost wird der Graben zur Abkürzung.","Frost turns the ditch into a shortcut."));
            Heading(Local("Wer kommt hinüber?","Who can cross?"));
            Rule(0,Art.Graben,Local("Wasser","Water"),
                Local("Der Übergang ist ein Feld breit. Bei offenem Wasser nehmen beide Seiten den Umweg.",
                      "The crossing is one tile wide. Open water forces both sides to take the long way."));
            Rule(1,Art.Frost,Local("Frost","Frost"),
                Local("Arbeitsgoblins und Angreifer können direkt über das Eis laufen.",
                      "Workers and attackers can walk straight across the ice."));
            Rule(2,Art.Tauwetter,Local("Tauwetter","Thaw"),
                Local("Einstieg gesperrt. Vom Eis geht es ans Ufer. Wer erst losgeht, plant vom letzten bestätigten Feld neu.",
                      "No new crossings. Units on the ice can reach the bank. Those about to step onto it reroute from their last confirmed tile."));
            Note(Local("Eis trägt. Leider auch die anderen.","Ice holds. Even for the other side."));
        }

        void BasicsPage()
        {
            bool home=mode==BookMode.Home, weather=mode==BookMode.Weather;
            Cover(home ? Local("Heimatdorf","Home village") : weather ? Local("Wetterprobe","Weather trial") :
                    Local("Die letzte Lücke","The last gap"),
                home ? Local("Hier wächst das Dorf des Gastgebers.","Watch the host’s village grow.") :
                weather ? Local("Beobachte den Übergang am Graben.","Watch the crossing at the ditch.") :
                    Local("Schütze den Kessel zwei Wellen lang.","Protect the cauldron for two waves."));
            Heading(visitor ? Local("Zu Besuch","Visiting") : weather ? Local("Den Weg verfolgen","Follow the route") :
                Local("Der erste Auftrag","Your first order"));
            Rule(0,Art.Sonne,Local("Überblick","Look around"),
                Local("Q/E dreht die Karte. Mit dem Mausrad zoomst du. G zeigt das Raster.",
                      "Rotate with Q/E. Zoom with the wheel. G toggles the grid."));
            if (visitor)
            {
                Rule(1,Art.Feldbuch,Local("Das Dorf erkunden","Explore the village"),
                    Local("Du siehst die Arbeiten des Gastgebers. Auf Mission lässt er das Dorf angehalten zurück.",
                          "Watch the host’s work. While the host is on a mission, the village stays paused."));
                Rule(2,Art.Optionen,Local("Verbindung","Connection"),
                    Local("Mit F8 verbindest du dich nach dem Schließen des Buchs neu.","Close the book and press F8 to reconnect."));
                Note(Local("Schau dich ruhig um!","Make yourself at home!"));
                return;
            }
            if (weather)
            {
                Rule(1,Art.Frost,Local("Wege","Routes"),
                    Local("Schalte im Zahnradmenü die Wege ein. Vergleiche die Routen vor und nach dem Frost.",
                          "Enable routes in the gear menu. Compare the paths before and after the freeze."));
                Rule(2,Art.Sanduhr,Local("Nächster Schritt","Next step"),reader==Reader.Host ?
                    Local("Schließe das Buch und drücke die Leertaste für den nächsten Wetterstand.",
                          "Close the book and press Space to advance the weather.") :
                    Local("Der Gastgeber schaltet die Wetterprobe weiter.","The host advances the trial."));
                Note(Local("Schau auf beide Ufer!","Watch both banks!"));
                return;
            }
            Rule(1,Art.Graben,Local("Bauauftrag","Construction"),
                Local("Werkzeug wählen, Ziel und Kosten prüfen, bestätigen. Bei geschlossenem Buch verwirft Esc oder Rechtsklick die Vorschau.",
                      "Pick a tool, check the target and cost, then confirm. With the book closed, right-click or press Esc to cancel the preview."));
            Rule(2,Art.Bauplatz,Local("Gebäude","Buildings"),
                Local("Tab und Umschalt+Tab wechseln Gebäude. Strg+1–9 belegt oder löst einen Platz. Alt+Ziffer ruft ihn ab.",
                      "Tab and Shift+Tab cycle sites. Ctrl+1–9 binds or clears a slot. Alt+number recalls it."));
            Note(home ? Local("Mit H geht’s zur Mission.","Press H for the mission.") :
                Local("Im Zahnradmenü siehst du unter „Wege“ die Lauf- und Kletterrouten.",
                      "Use Wege in the gear menu to see walking and climbing routes."));
        }
    }
}

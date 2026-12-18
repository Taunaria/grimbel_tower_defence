# G4 · Die letzte Lücke mit veränderlichem Gelände

## Spielen

Die G4-Kopie der SampleScene startet mit der klassischen Mission. Im Zahnradmenü wechseln **Gelände spielen** und **Klassisch** nach Bestätigung die
Variante und beginnen eine neue Partie. Die Geländevariante verwendet den Boden der
L5-Karte `flat`. Kessel, Mauer, Zugänge, Hang, Teich und Bauplätze stammen
aus „Die letzte Lücke“. Die exportierte Testmauer ist kein Missionsgebäude.

- Werkzeug und Länge wählen. „Mehr Werkzeuge“ öffnet Planieren, Glätten, Tausch und Bauplatz. Auf das erste Feld klicken. Der Streifen
  verläuft ein bis vier Felder nach Osten. Die Markierung und das Angebot
  verbrauchen nichts. Bei aktiven „Wegen“ zeigen weiße Punkte den erwarteten Fußweg. Escape verwirft die Auswahl. „Bauen“ bestätigt sie.
- Der Graben trägt drei Schichten ab. Ein ganzes Feld liefert 27 Erdzellen.
  Ein Erdwall kostet 18 Erdzellen pro Feld. Die Rampe steigt von Höhe 31
  auf 33, Planieren setzt die Grundhöhe 32. Glätten liest auch Nachbarn.
  Tausch ersetzt Erde im Höhenintervall [31,33) durch Füllung. Der Startvorrat
  enthält 36 Füllzellen. Der Filter schützt fremdes Material.
- Ein Erdauftrag kann mehrere Abschnitte haben. Erst nach Abschluss oder
  Abbruch ist der nächste Erdauftrag möglich. Der Gesamtbedarf wird reserviert.
  Erst der abgeschlossene Abschnitt liefert Aushub. Beim Abbruch bleibt die
  gebaute Strecke erhalten. Die beiden Goblins übernehmen auch Bauaufträge.
- Leertaste startet oder pausiert. In der Auftragsliste wechseln die Pfeile
  den ausgewählten Auftrag. Vorrang, Auftragspause und Abbruch wirken ab dem
  nächsten Takt. Mit Q/E drehen, mit dem Mausrad zoomen und mit G das Raster
  einblenden. R startet nach Bestätigung neu.
- Sichern und Laden stehen im Zahnradmenü. F5 speichert den Befehlsverlauf separat in `last-gap-ground-1.json`.
  F9 spielt ihn auf einer frischen L5-Karte bis zum gesicherten Takt nach
  und pausiert. Der begrenzte Prototyp unterstützt bis zu 100.000 Takte
  und 10.000 Eingaben. Bestehende Karten oder Spielstände werden nicht migriert.
- Nach Welle eins wird der Turm einmal beschädigt. „Reparieren“ nutzt
  ein eigenes Stück Holz. Der Turm behält seine Funktion und die Balliste.
  Erst die Arbeit vor Ort stellt ihn wieder her.

## Automatisch prüfen

Bash im Stamm des GTD-Repositorys auf dem Build-Mac mit vorhandenen
LFS-Inhalten, Grafikgerät und Unity 6000.3.21f1. Die lokalen Kits sind
unveröffentlicht. Das Skript prüft die Übergaben, erstellt eine eigene
Projektkopie mit V5 und setzt dort `GTD_V5`. Der reguläre Unity-Stand
und der V4-Test bleiben separat. Die beiden Laufzeitbibliotheken für
VoxelNexus und VoxelLab müssen zur Lieferung aus #815 passen.

```bash
set -eo pipefail
U=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
B=/Volumes/Development/source/taunaria.dev/VoxelNexus/artifacts/terrain-813-2dad438c
L=/Volumes/Unity/source/VoxelLab/.artifacts/778/.artifacts/GTD
D=/Volumes/Unity/source/VoxelLab/.artifacts/815/.artifacts/delivery
export GTD_L5="$D/GTD"
P=$(python3 Tests/Trench/prepare.py --benchmark "$B" "$L" --delivery "$D")
echo "$P"
"$U" -batchmode -quit -projectPath "$P" -executeMethod L5Check.Run -logFile "$P/l5.log"
"$U" -batchmode -quit -projectPath "$P" -executeMethod MissionCheck.Run -logFile "$P/classic.log"
"$U" -batchmode -projectPath "$P" -executeMethod GroundCheck.Run -logFile "$P/ground.log"
"$U" -batchmode -quit -projectPath "$P" -executeMethod MacPlaytest.Run -logFile "$P/build.log"
APP="$P/Builds/Grimbel.app/Contents/MacOS/Grimbel Tower Defence"
"$APP" -ground816 "$P" -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$P/ground-player.log"
"$APP" -checkLastGap -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$P/classic-player.log"
```

Der zusätzliche Zeitvergleich wiederholt die T1-Geometrie mit Rand aus #812.
Dabei wird das V5-Paket gegen denselben Graben und dieselbe synchrone Variante
gemessen. Die interaktive Karte hat kleinere Darstellungskacheln und eine
andere Randgeometrie. Ihre Kachelzahlen und Laufzeiten sind separat zu lesen.

```bash
"$U" -batchmode -projectPath "$P" -executeMethod LandscapeCheck.Trench812 -logFile "$P/editor.log"
"$APP" -trench812 "$P" -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$P/player.log"
python3 Tests/Trench/summarize.py "$P/editor.log" "$P/player.log"
```

## Sichtprüfung nach Veröffentlichung

Mit „Gelände spielen“ wechseln und bestätigen. Für den Vergleich das Raster einschalten
und einen vier Felder langen Graben ab Feld (12,8) beauftragen. Das erste Feld
liegt direkt östlich der Mauer, eine Reihe oberhalb des geraden Wegs in
positiver Z-Richtung. Beim Drehen sollen Kontur und Kollision zusammenpassen.
Bei 54 Erde pausieren und speichern. Nach Laden, Abbruch und Fortsetzen
bleiben zwei Abschnitte erhalten. Erneut laden und durchlaufen lassen.
Der Graben soll ohne Stufe über die Mitte reichen und 108 Erde liefern.

Neu starten, Balliste wählen, den Bau bestätigen und starten. Nach Welle eins sollen der Schaden
am Turm und das eigene Reparaturholz sichtbar sein. Reparieren lassen.
Nach dem Anmarsch soll der Turm wieder intakt sein und die Balliste behalten.
Die klassische Mission bleibt über „Klassisch“ erreichbar. Dort sollen Mauer und
Balliste getrennt mit 2/3 bzw. 3/3 Kesselpunkten gewinnen.

## G5 · Drei Wege durch zwei Wellen

Die lokale Test-App `Builds/Grimbel.app` in der oben erzeugten Projektkopie
im Finder öffnen. Die klassische Mission startet pausiert. Jeweils nur
**Mauer → Mauer bauen** oder **Balliste → Balliste bauen** bestätigen
und mit der Leertaste starten. Nach dem Sieg mit 2/3 bzw. 3/3 Kesselpunkten
über **Neustart** und Bestätigung eine frische Partie beginnen.

**Gelände spielen** öffnet nach Bestätigung die dritte Variante. Der Wechsel setzt die Partie
zurück. Auch hier laufen zwei Wellen, die erste beginnt nach 45 Sekunden.
Ein Takt dauert 0,1 Sekunden. Alle Werte beziehen sich auf Spielzeit.
Die Vorschau schätzt die Dauer einschließlich Anmarsch anhand der Aufträge bei Auswahl.

1. Oben **Graben zeigen**, dann **Graben bauen** wählen. Mit der
   Leertaste starten. Nach Abschluss jedes Auftrags kann man wieder pausieren.
   Vier Felder ab (12,7) liefern zusammen 108 Erde.
2. **Wege** einschalten, **Erdwall zeigen** und die weißen Punkte mit dem mintfarbenen Fußweg
   vergleichen. **Bauen** bestätigt den Wall bei (16,7) für 18 Erde.
   Nach Abschluss nehmen Fußgänger den langen Weg am Turm vorbei.
   Kletterer können die Steigung überwinden und der goldenen Linie folgen.
3. **Rampe zeigen** und **Bauen** bei (12,6), anschließend **Bauplatz zeigen**
   und **Bauen** bei (13,6). Pausen jeweils aufheben. Die Rampe steigt von
   West nach Ost zur ebenen Fläche an. Der Bauplatz formt den Boden auf
   eine Viertelmeterstufe über der Ausgangshöhe. Gebäude bleiben an ihre
   festen Standorte gebunden. Die Vorschläge gelten für diese Reihenfolge.
   Wer anders baut, kann frei weiterspielen oder mit R neu beginnen.
4. Beim Turmschaden nach Welle eins pausieren. F5 sichert die Atempause,
   F9 lädt sie pausiert. **Reparieren** und mit der Leertaste fortsetzen.
   Der Turm bleibt auch beschädigt schussfähig. Die Reparatur verbraucht
   ein separates Holz. Nach der Arbeit verschwindet die Schadensmeldung.
   Bei sofortiger Auftragsfolge ist das Gelände nach 13,2 s fertig.
   Die Fußstrecke wächst von 19 auf 29 Felder. Nach der Reparatur
   bleiben 81 Erde, 36 Füllung, 6 Stein und 2 Holz. Erwartet wird ein Sieg
   nach 67,2 s mit 3/3 Kesselpunkten.
5. Als Gegenprobe mit R neu beginnen und ohne Auftrag starten. Nach der
   Niederlage muss der Neustart wieder 3/3 Kesselpunkte, 45 Sekunden,
   intakten Turm, leere Auftragsliste und den ursprünglichen Boden zeigen.

Für die persönliche Spielprobe nach Bereitstellung des Teststands beurteilen,
ob die Wege verständlich sind, die Zeit zum Reagieren reicht und der Nutzen
von Graben und Erdwall gegenüber dem direkten Weg erkennbar ist.

### Automatische Wiederholung im gebauten Player

Nach dem Mac-Build mit den oben gesetzten Variablen ausführen. Die Prüfungen
verwenden eigene Ausgabeverzeichnisse und überschreiben keinen Spielstand
aus dem Finder-Start.

```bash
for run in 1 2 3; do
    out="$P/run$run"
    mkdir -p "$out"
    "$APP" -ground817 "$out" -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$out/ground.log"
    grep 'G5 PASS' "$out/ground.log"
    "$APP" -checkLastGap -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$out/classic.log"
    grep 'PlaytestCheck passed' "$out/classic.log"
done
```

Die Geländeprüfung nutzt die Spielbefehle der Ansicht und feste Takte.
Sie kontrolliert Kollision und Wegkosten nach jeder Bauetappe und vergleicht
die Zustände der zweiten Welle mit und ohne Laden. Bilder und Spielstand
liegen unter `proof/OSXPlayer`, die klassischen Vergleichsbilder unter `LastGap`.

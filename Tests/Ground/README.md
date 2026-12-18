# G4 · Die letzte Lücke mit veränderlichem Gelände

## Spielen

Die G4-Kopie der SampleScene startet mit der klassischen Mission. **F4**
wechselt zwischen der Vergleichsmission und der Geländevariante und beginnt
jeweils eine neue Partie. Die Geländevariante verwendet den Boden der
L5-Karte `flat`. Kessel, Mauer, Zugänge, Hang, Teich und Bauplätze stammen
aus „Die letzte Lücke“. Die exportierte Testmauer ist kein Missionsgebäude.

- Werkzeug und Länge wählen. Auf das erste Feld klicken. Der Streifen
  verläuft ein bis vier Felder nach Osten. Die Markierung und das Angebot
  verbrauchen nichts. Weiße Punkte zeigen den erwarteten Fußweg. Escape verwirft die Auswahl. „Bauen“ bestätigt sie.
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
  einblenden. R startet neu.
- F5 speichert den Befehlsverlauf separat in `last-gap-ground-1.json`.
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

Mit F4 die Geländevariante öffnen. Für den Vergleich das Raster einschalten
und einen vier Felder langen Graben ab Feld (12,8) beauftragen. Das erste Feld
liegt direkt östlich der Mauer, eine Reihe oberhalb des geraden Wegs in
positiver Z-Richtung. Beim Drehen sollen Kontur und Kollision zusammenpassen.
Bei 54 Erde pausieren und speichern. Nach Laden, Abbruch und Fortsetzen
bleiben zwei Abschnitte erhalten. Erneut laden und durchlaufen lassen.
Der Graben soll ohne Stufe über die Mitte reichen und 108 Erde liefern.

Neu starten, Balliste wählen und starten. Nach Welle eins sollen der Schaden
am Turm und das eigene Reparaturholz sichtbar sein. Reparieren lassen.
Nach dem Anmarsch soll der Turm wieder intakt sein und die Balliste behalten.
Die klassische Mission bleibt über F4 erreichbar. Dort sollen Mauer und
Balliste getrennt mit 2/3 bzw. 3/3 Kesselpunkten gewinnen.

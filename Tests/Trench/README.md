# GTD #779 · VoxelLab-Graben

Automatischer Integrationstest für Unity 6000.3.21f1 auf dem Build-Mac mit
Grafikgerät, Python 3 und ausgecheckten LFS-Dateien. Der Test braucht die
lokalen Übergaben aus VNX #776 und VLB #778 einschließlich TerrainReader.app.
Die dortige Unity-Bibliothek und das V4-Archiv werden per SHA-256 geprüft.
Die Kopie übernimmt Assets, Packages und ProjectSettings aus dem Arbeitsbaum.
Vorher lokale Änderungen prüfen. Das Hauptprojekt bleibt auf rc.1.

## Start im Repository-Stamm

```sh
set -e
V=/Volumes/Development/source/taunaria.dev/VoxelNexus/artifacts/terrain-776-0fa33fad
G=/Volumes/Unity/source/VoxelLab/.artifacts/778/.artifacts/GTD
UNITY=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
P=$(python3 Tests/Trench/prepare.py "$V" "$G")
echo "$P"
"$UNITY" -batchmode -quit -projectPath "$P" -executeMethod LandscapeCheck.Trench779 -logFile "$P/suite.log"
grep '^779 ' "$P/suite.log"
grep -q '^779 passed T2' "$P/suite.log"
"$UNITY" -batchmode -quit -projectPath "$P" -executeMethod MissionCheck.Run -logFile "$P/mission.log"
grep 'MissionCheck passed' "$P/mission.log"
```

Die .NET-Regression mit beiden Wellen steht im Haupt-README. Für die
Sichtprüfung am veröffentlichten Stand in der Testkopie **Grimbel → Trench 779**
ausführen. Dabei wird SampleScene geöffnet. Unter `artifacts/770` in der
Kopie die Bilder mit Präfix `779-` vergleichen. In start und pan bleibt der
Boden eben. In half endet der Graben an der Mitte. In final verläuft er
ohne Stufe über die Kachelgrenze und ist doppelt so lang wie in half.

## Vergleich und Grenzen

* Der Lauf liest beide Exportverzeichnisse mit RuntimeExport. Die zwei
  zulässigen SFDI-Bodenwerte werden verlustfrei auf Luft und Boden abgebildet.
  Für die Oberflächenprüfung aus #770 ergänzen zwölf flache Randkacheln die
  vier Exportkacheln. Verglichen wird nur der Boden. Bauwerksinstanzen sind
  eine getrennte Ebene und gehen nicht in die Geländekosten ein.
* Der unveränderte Simulationskern #756 beauftragt zwei Goblins auf den
  vier Feldern (12 bis 15, 8) von LastGap. Die Abschnittsnummer ordnet
  jedem Feld einen drei Voxel breiten Streifen ab X = −6 zu. Nach jeder
  Bestätigung prüft der Test die Wegkosten von Norden gegen die Simulation.
  Der Kontrolllauf verwendet dieselben Befehle ohne Schwenk oder Laden.
* Die Grabenplanung ist eine Vorschau. Die Übernahme verwendet je Abschnitt
  die absolute Zielhöhe 29. Nach Abschnitt zwei liegen unter `artifacts/779`
  der Testkopie der Spielstand job.json und 16 GTD1-Kacheln. Der Test lädt
  getrennt für Abbruch und Fortsetzung. Er prüft keine Absturzsicherheit.
* Der Schlussvergleich prüft Voxel, gerichtete Wegkosten, Dreiecke, Normalen
  und Collider gegen den komplett neu aufgebauten Editor-Export. T2 beginnt
  wieder auf start. Die Zeiten im Log sind Editor-Millisekunden. gridBytes
  schätzt das erweiterte Raster, peakRSS erfasst den gesamten Editorprozess.

## #812 · Lokaler Neuaufbau für den V4-Graben

Nach dem Referenzlauf oben eine eigene Kopie für Editor und macOS-Player
erstellen. Die Variablen `V`, `G` und `UNITY` aus dem ersten Block gelten
weiter. Beide Varianten verwenden den V4-Stand aus #776 und den T1-Export
aus #778. Beide Messreihen auf demselben Mac nacheinander laufen lassen.
Die asynchrone Editormethode beendet Unity selbst, daher dort kein `-quit`.

```sh
set -e
B=$(python3 Tests/Trench/prepare.py --benchmark "$V" "$G")
echo "$B"
"$UNITY" -batchmode -quit -projectPath "$B" -executeMethod MissionCheck.Run -logFile "$B/mission.log"
grep 'MissionCheck passed' "$B/mission.log"
"$UNITY" -batchmode -projectPath "$B" -executeMethod LandscapeCheck.Trench812 -logFile "$B/editor.log"
grep '^812 passed' "$B/editor.log"
"$UNITY" -batchmode -quit -projectPath "$B" -executeMethod MacPlaytest.Run -logFile "$B/build.log"
grep 'MacPlaytest built' "$B/build.log"
APP="$B/Builds/Grimbel.app"
EXE=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$APP/Contents/Info.plist")
GAME="$APP/Contents/MacOS/$EXE"
"$GAME" -checkLastGap -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$B/play.log"
grep 'PlaytestCheck passed' "$B/play.log"
"$GAME" -trench812 "$B" -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$B/player.log"
grep '^812 passed' "$B/player.log"
python3 Tests/Trench/summarize.py "$B/editor.log" "$B/player.log"
```

Der Player braucht den absoluten Pfad der Testkopie für Karten, Bilder
und Spielstand. Die unvollständige Kopie muss vor der Simulation scheitern.
Bei anderen Fehlern die erste Ausnahme im betreffenden Log prüfen.
Die .NET-Tests für beide Wellen stehen im Haupt-README.

### Was geprüft wird

* Import und Laden prüfen vor dem Aufbau das gesamte Volumen auf
  durchgehend gefüllte binäre Säulen mit Höhe 1 bis 34. Bei Hohlräumen,
  Überhängen oder ungeeigneter Höhe bricht der Test vor der Buchung ab.
  Beide Aufbaupfade teilen dieses Höhenmodell. Einziger Schreiber ist
  die Testsimulation mit absoluten Zielhöhen 29 und 34.
* Für jeden Versuch entstehen eigene Kopien des eingelesenen Starts.
  Vier Goblinabschlüsse buchen je 27 Zellen. Nach dem zweiten wird
  gespeichert, geladen und die letzte Bestätigung wiederholt. Jeder
  übernommene Stand wird mit einem vollständigen Aufbau verglichen.
  Die Referenz verwendet denselben Mesher, für Zwischenstände ein
  unabhängiges Vollraster, für das Ende den Export `edited`.
* Die lokale Variante übernimmt nur tatsächlich bestätigte Änderungen.
  Sie berücksichtigt drei Abtastpunkte in jede Richtung einschließlich
  der Diagonalen. Der Hintergrund liest eine private Höhenkopie.
  Netz, Kollision und Wegkosten wechseln zusammen auf dem Hauptthread.
  Schnelle Folgeaufträge werden ohne Wartezeit gebucht. Der erste
  überholte Aufbau rechnet zu Ende, nur die vereinigte Änderung wird
  übernommen. Laden und Abbruch verwerfen die alte Berechnung und
  stellen den bestätigten Stand mit 54 entfernten Zellen vollständig her.
  T2 prüft vier Eckkacheln auf frischem Boden.
* Für die spätere Sichtprüfung im veröffentlichten Teststand unter
  `artifacts/770` die Bilder mit Präfix `812-OSXPlayer-` vergleichen.
  In `start` und `pan` bleibt der Boden eben. In `half`, `reload` und
  `cancel` endet der Graben an derselben Stelle in der Mitte. In `final`
  ist er doppelt so lang und überquert die Naht ohne Stufe oder Riss.

### Messgrenzen

Runde 0 wärmt beide Varianten auf und erzeugt die Bilder. Danach folgen
zehn Paare in wechselnder Reihenfolge. Jede Zeile `812 row` enthält einen
abgeschlossenen Abschnitt. `block` ist der längste zusammenhängende
Hauptthreadabschnitt, `main` die Summe aktiver Abschnitte. `latency` reicht
vom Bestätigen einschließlich Planung und Buchung bis zur gemeinsamen
Übernahme in Millisekunden. Vollvergleiche, Initialisierung, Speichern,
Laden, Bilder und die gesonderten Fehlerfälle liegen außerhalb der Messung.
Die Teilzeiten können sich überlappen. Das Skript meldet je Abschnitt
Median, p95 und Maximum. Bei zehn Werten fällt p95 nach der aufgerundeten
Rangmethode mit dem Maximum zusammen.

`gridBytes` schätzt den Rasterbedarf. `meshBytes` erfasst die aktiven
Unity-Netze, bei fehlendem Zähler erscheint `n/a`. `snapshotBytes` zählt
nur die kopierten Höhenbytes. `peakRSS` ist der bisherige Spitzenwert
des Gesamtprozesses einschließlich Referenzen und beider Varianten.
Der Test misst weder Bildrate noch die Kosten einer V5-Spielintegration.

# GTD #770 · Gelände und Bauwerke mit VoxelNexus Unity 0.2.0-rc.2

Der Test verwendet eine Wegwerfkopie im Verzeichnis `artifacts/` auf demselben
Volume. Im ursprünglichen Projekt bleibt rc.1 eingetragen. Ausgangspunkt ist
ein Checkout mit den Git-LFS-Inhalten, Python 3, Unity 6000.3.21f1 mit
Grafikgerät und bestehendem Lesezugriff auf die Taunaria-Registry. Die Kopie
übernimmt den aktuellen Inhalt von Assets, Packages und ProjectSettings.
Vorher lokale Änderungen prüfen. Die Kopie nicht gleichzeitig im Hub öffnen.

## Start aus dem Repository-Stamm

```sh
set -e
UNITY=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
P=$(python3 Tests/Landscape/prepare.py)
echo "$P"
"$UNITY" -batchmode -quit -projectPath "$P" -executeMethod LandscapeCheck.Suite -logFile "$P/suite.log"
python3 Tests/Landscape/verify.py "$P"
grep -E '^770 |passed' "$P/suite.log"
grep -q 'Landscape suite passed' "$P/suite.log"
```

Die Suite führt GapCheck, PilotCheck und KitCheck aus, dann dreimal den
Geländetest mit Seed 770. ProjectCheck prüft jeweils die Ausgangsszene.
Für einen einzelnen Lauf `LandscapeCheck.Run` als Methode verwenden und
auf `LandscapeCheck passed` prüfen. In der separaten Kopie ist der Einzellauf
auch über **Grimbel → Landscape 770** erreichbar. Er öffnet SampleScene neu.
Die .NET-Regressionen separat gemäß README im Repository-Stamm ausführen.

Unity löst die geänderte Manifestversion selbst auf. Bei einer fehlenden
Abhängigkeit die Paketmeldung in der Logdatei prüfen. Keine Zugangsdaten
weitergeben. verify.py prüft Manifest, Lockdatei, tatsächlich geladenes Paket
und die sechs DLLs gegen deren mitgelieferte Build-Manifeste. Diese interne
Prüfung kann die Herkunft eines unsignierten Pakets nicht bestätigen.

## Was wird verglichen?

* 64 × 64 Meterfelder mit 3 × 3 Säulen pro Feld, 25 cm Höhe je Voxel,
  4 × 4 Kacheln mit je 48 × 128 × 48 Voxeln, Bandstart 16 und Bandhöhe 32.
  Der lokale X/Z-Ursprung liegt in der Welt bei (−96,−96) und im Master bei
  (7,11). Das Raster bleibt während der Simulation vollständig geladen.
* Ein eigener dichter Lauf wendet absolute Zielhöhen auf volle Kacheln an.
  Der kompakte Lauf bereitet berührte Kacheln getrennt vor und prüft vor der
  Übernahme ihre Revisionen. Erst danach schreibt er seriell und bucht die
  Mengen. Die Vorschau besteht nur aus Auftragsdaten. Der Test lässt das
  Laden der vierten Plateau-Kachel scheitern und erzeugt danach eine
  veraltete Revision über eine zweite Sicht. Er vergleicht jeden Fehlversuch
  mit dem letzten Stand und den Erfolg mit einer einmaligen Ausführung.
* Der Test vergleicht alle Voxel, Dreiecke und Normalen je Kachel, 4.096
  senkrechte Collider-Treffer und 16.384 gerichtete Wegkosten. Das Wegmodell
  dieser Testkarte sperrt das Bauwerk und Stufen über einem Meter und
  verteuert Gräben. Die 22 × 16 Felder von LastGap bleiben unabhängig.
  Das Höhenprofil setzt geschlossene Säulen voraus. Höhlen, Überhänge,
  Wassersimulation und die Außenwände am Kartenrand sind nicht Gegenstand
  der Oberflächenprüfung.
* Die IFF-Dateien unter `$P/artifacts/770/save-*/` verwenden den Byte-Codec
  GTD1. Die feste Testvorlage und der zugehörige Spielstand liegen getrennt.
  Der Test prüft fehlgeschlagenes Entladen, einen vollständigen Neustart des
  Rasters und die Rückkomprimierung der reparierten Kachel. Er simuliert
  keinen Prozessabsturz während des Schreibens eines mehrteiligen Spielstands.

## Sichtprüfung und Messwerte

Unter `$P/artifacts/770/` die PNGs aus dem letzten Durchlauf vergleichen.
In before und rotated müssen die vier markierten Felder beim Kameraschwenk
am selben Ort auf dem Boden bleiben. In foundation bilden sie das Plateau
an der Viererecke. In gate und reloaded steht dieselbe zweiteilige Mauer
über der Naht. Auch aus der zweiten Richtung in side dürfen keine Risse
entstehen. removed muss wieder wie foundation aussehen. Der Bildvergleich
für das Laden und den Abriss erfolgt zusätzlich automatisch.

Die Zeilen mit Präfix 770 enthalten Millisekunden. meshMs erfasst die
Geometrieerzeugung samt Unity-Mesh, meshColliderMs zusätzlich den Aufbau
des Höhenprofils und die Zuweisung an Kollision und Darstellung. Die dichte
Referenz baut alle Kacheln neu auf. gridBytes und denseBytes sind Schätzungen
der Speicherdiagnose einschließlich Verwaltungsdaten. peakRSS ist der
bisherige Spitzenwert des gesamten Editorprozesses mit beiden Varianten.
stagedTiles zählt getrennt bearbeitete Kacheln, snapshotCalls zusätzlich
die zweite Entnahme zur Revisionsprüfung. Die Warmup-Zeile bei der
Auswertung überspringen. Das Protokoll enthält keine Echtzeitgarantie.

## #783 · Lokale Änderungen im Editor und im macOS-Player

Für diese Messung eine **zweite** Kopie mit eigenem Laufzeiteinstieg
verwenden. Vorher die obige #770-Suite und die .NET-Tests im Haupt-README
prüfen. Andere Messläufe beenden lassen. Auf demselben Mac mit Grafikgerät
und unveränderten Energieeinstellungen nacheinander ausführen. Die Shell
bleibt im Repository-Stamm. Die Variable UNITY entspricht der Angabe oben.

```sh
set -e
B=$(python3 Tests/Landscape/prepare.py --benchmark)
echo "$B"
"$UNITY" -batchmode -quit -projectPath "$B" -executeMethod MissionCheck.Run -logFile "$B/mission.log"
grep 'MissionCheck passed' "$B/mission.log"
python3 Tests/Landscape/verify.py "$B"
"$UNITY" -batchmode -quit -projectPath "$B" -executeMethod MacPlaytest.Run -logFile "$B/build.log"
grep 'MacPlaytest built' "$B/build.log"
APP="$B/Builds/Grimbel.app"
EXE=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$APP/Contents/Info.plist")
GAME="$APP/Contents/MacOS/$EXE"
"$GAME" -checkLastGap -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$B/play.log"
grep 'PlaytestCheck passed' "$B/play.log"
"$UNITY" -batchmode -projectPath "$B" -executeMethod LandscapeCheck.Benchmark -logFile "$B/editor.log"
"$GAME" -landscape783 -screen-fullscreen 0 -screen-width 1440 -screen-height 900 -logFile "$B/player.log"
python3 Tests/Landscape/summarize.py "$B/editor.log" "$B/player.log"
```

Der Editor beendet sich nach dem letzten asynchronen Schritt selbst.
Bei Benchmark **kein** `-quit` angeben. Der Zahlenvergleich verwendet
MeshFilter und MeshCollider ohne zusätzliche Geländedarstellung.
Für die Sichtprüfung am veröffentlichten Teststand den dafür gebauten
Mac-Player mit `-landscape783 -view783` starten. Die Kamera schwenkt
automatisch. Die Geländeoberfläche an den inneren Kachelgrenzen soll
geschlossen bleiben. Die Mauer soll durchgehend auf dem Plateau stehen
und beim Abriss vollständig verschwinden. Das Fundament bleibt stehen.
Die reparierte Grube und die letzte Änderung dürfen nicht zurückspringen.
Der Sichtlauf endet automatisch und liefert keine Zeitreihe.

### Vergleich und Bedeutung der Messwerte

Pro Umgebung läuft ein Aufwärmdurchgang (trial 0), danach zehn Paare
mit wechselnder Reihenfolge. Die Karte und der Auftragssatz sind fest.
Je Durchgang entstehen zwei neue kompakte Welten und ein unabhängiges
dichtes Raster. Die vollständige dichte Oberfläche je Zielzustand wird
einmal aufgebaut und für die folgenden Vergleiche aufbewahrt. Jede Zeile
`783 row` folgt erst nach dem Vergleich aller Voxel, Dreiecke, Normalen,
Kollisionsstrahlen und gerichteten Wegkosten. Die Referenz teilt den
Mesher, nicht die Auswahl der betroffenen Gebiete. Die Messung endet
vor dem Vergleich. Das Skript verlangt alle Paare und bei der Grube
jedes Mal weniger Kacheln, weniger Dreiecke und kürzere Blockade.

* before erweitert wie #770 die vom Raster gemeldeten Kacheln (raw)
  um sämtliche Nachbarn. local nimmt die tatsächlich geänderten
  X/Z-Säulen, beim festen Bauwerk auch den Grundriss, und erweitert sie
  um drei Abtastpunkte je Richtung. Jede geschnittene Kachel erhält
  genau ein Netz. Alle Schreibvorgänge laufen seriell über den Testtreiber.
  Andere Schreiber oder neue Karten erfordern eine vollständige
  Aktualisierung. Die Höhenannahmen aus #770 gelten unverändert.
* burst überschreibt einen Teil des ersten Auftrags und ändert ein
  weiteres Feld. Die erste lokale Berechnung arbeitet auf einer privaten
  Kopie. Nur die gemeinsame letzte Revision darf sichtbar werden.
  tiles und triangles enthalten verworfene Arbeit, published zählt
  übernommene Netze, discarded die überholten Aufträge. Der Test lässt
  auch die verworfene Berechnung fertig laufen.
* Zeiten in ms. select erfasst die Auswahl, field das Auslesen des
  Höhenprofils und die lokale Kopie einschließlich Bauwerksdaten.
  mesh umfasst die Geometrie samt internen Abfragen des Abtastfelds
  und die Koordinatenumrechnung, upload den Aufruf von ToMesh,
  collider die Zuweisung, Freigabe und Physiksynchronisation, paths die
  Wegkosten. main summiert aktive Hauptthreadabschnitte, block ist der
  längste zusammenhängende Abschnitt, latency die Zeit vom Auftragsstart
  einschließlich Buchung und Wartezeit bis zur gemeinsamen Übernahme.
  Keine GPU- oder Bildzeitmessung. Die Zeiten überlappen sich.
* gridBytes ist die Rasterschätzung. meshBytes nutzt Unitys Speicherangabe
  für die aktiven Meshes, die je nach Player-Konfiguration null sein kann.
  snapshotBytes summiert die kopierten Höhenbytes ohne Objektverwaltung
  und Bauwerksdaten. peakRSS ist die bisherige Spitze des ganzen Prozesses
  inklusive Referenzen und beider Varianten.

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

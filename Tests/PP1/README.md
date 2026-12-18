# Die letzte Lücke · Vergleich für PP1, PP2 und PP3

Im klassischen Einzelspiel schalten F6, F7 und F8 zwischen A, B und C um.
A ist die Startansicht. Die Auswahl wird nicht gespeichert. Für beide Folgetests
immer C als Ausgangspunkt verwenden und die Referenz mit demselben Build neu
aufnehmen. Während des Vergleichs jeweils nur den neuen Effekt umschalten.

| Taste | Bild | Einstellungen |
| --- | --- | --- |
| F6 | A | SampleSceneProfile unverändert, Neutral, Bloom 0,25 bei Schwelle 1, Streuung 0,5, Vignette 0,2. Das betrifft bisher auch die UI. |
| F7 | B | Neutral, feste +0,14 EV, Kontrast +6, Sättigung +12, Temperatur +6. Vignette und Bloom aus. |
| F8 | C | B mit Bloom, Schwelle 1,05, Intensität 0,18, Streuung 0,32, Begrenzung 3, maximal vier Stufen, hohe Filterqualität. |

Die RGB-Gewichte und Helligkeitskorrekturen in SummerLook sind für Schatten
(0,89 / 0,96 / 1 / 0), Mitteltöne (1 / 0,99 / 0,94 / 0) und Lichter
(1 / 0,98 / 0,95 / −0,05) fest. Alle übrigen Werte kommen aus dem
vorhandenen URP-Projekt. B und C zeichnen die Welt mit vorhandener
Umgebungsverdeckung und anschließendem Postprocessing. InkCamera zeichnet
Raster und Markierungen mit der Tiefe der Welt und ohne Postprocessing auf
demselben Gelände. Die Bildschirmoberfläche mit Feldbuch, Vorschau, Texten
und Warnungen kommt zuletzt. Transparente Bereiche lassen die Welt durch.
Der Zeitvergleich A zu B umfasst auch diesen geänderten Aufbau.
B zu C isoliert den zusätzlichen Bloom.

## Automatischer Mac-Vergleich

Unity 6000.3.21f1, URP 17.3.0, Metal. Geschlossene Projektkopie mit
vollständigen LFS-Inhalten auf dem Unity-Volume verwenden. Im Repository
starten und P auf den Ordner mit Assets, Packages und ProjectSettings setzen.

```sh
set -eu
P="$PWD/Unity"
OUT="$PWD/artifacts/PP1"
mkdir -p "$OUT"
EDITOR=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
"$EDITOR" -batchmode -quit -projectPath "$P" -buildTarget osxuniversal \
  -executeMethod MacPlaytest.Run -logFile "$OUT/build.log"
APP="$P/Builds/Grimbel.app"
EXE=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$APP/Contents/Info.plist")
for w in 1280 1920; do
  h=$((w*9/16))
  "$APP/Contents/MacOS/$EXE" -checkLastGap -pp1 -screen-fullscreen 0 \
    -screen-width "$w" -screen-height "$h" -logFile "$OUT/capture-$w.log"
  grep 'PP1 captures passed' "$OUT/capture-$w.log"
done
for w in 1280 1920; do
  h=$((w*9/16))
  "$APP/Contents/MacOS/$EXE" -checkLastGap -pp1 -timings -screen-fullscreen 0 \
    -screen-width "$w" -screen-height "$h" -logFile "$OUT/timing-$w.log"
  grep 'PP1 timings passed' "$OUT/timing-$w.log"
  grep 'PP1 ms' "$OUT/timing-$w.log"
done
LAYOUT="$PWD/Tests/PP1/compare.swift"
(cd "$OUT/LastGap" && swift "$LAYOUT")
```

Fenstergröße im Protokoll prüfen. Keine parallelen Builds oder Aufnahmen
während der Zeitmessungen. Die PNG-Originale liegen neben den Protokollen in
LastGap. Die beiden ABC-Tafeln zeigen beide Auflösungen auf je gleich großen
Flächen. Für Details die Originale öffnen. UI, Raster, Drehung und back sind
Kontrollbilder.

## Fester Ablauf

* Startwert 758, sechs Steine, zwei Holz, zwei Arbeiter. Solo, keine
  Wetterprobe, Wege und Raster aus. Normale Bewegung und Sprache an.
  Zufall der Gesten im Test auf 758 setzen. Testzeiger nach jedem Klick
  außerhalb der Werkbank halten. Keine Echtzeiteingaben zwischen den Bildern.
* Kamera orthografisch, Neigung 47°, Drehung −12°, Zoom 1, Seitenverhältnis
  16:9. MissionHud.FrameCamera legt den Ausschnitt fest. Die tatsächliche
  Position, Rotation und halbe Höhe stehen unter „PP1 camera“ im Protokoll.
* Planung bei Schritt 0 in Pause. Mauer bei (480,72) in den logischen
  Werkbankkoordinaten auswählen. Die Vorschau vor der Bestätigung zeigen.
  Werkbankzeit 1 s, Weltzeit 0 s.
* Für den Angriff denselben Start wiederholen. Auftrag bei (810,41)
  bestätigen, starten und 470 Schritte à 100 ms ausführen. Weltzeit 47 s,
  Werkbankzeit 48 s. Mindestens ein aktiver Angreifer wird vorausgesetzt.
  Dorf, Wasser, Wind, Einheiten und Effekte hängen am unveränderten Schritt.
* LookCheck stoppt das reguläre Update und führt zwischen den Varianten
  keine Simulationsschritte aus. Je Motiv A, B, C und erneut A mit je
  14 Bildern je Preset. Bild 8 mit festem Zufallsstart 758 für die
  Rauschtextur der Umgebungsverdeckung aufnehmen, dann den Zufallszustand
  zurücksetzen. Der volle Siebenerzyklus gilt auch mit zusätzlicher Kamera. Kamerawerte und serialisierten Zustand
  prüfen. Beide A-PNGs müssen identisch sein. Feldbuch vor isoliertem
  Hintergrund bei Werkbankzeit 1,5 s für B und C bytegleich prüfen.
  Raster in Pause und Drehung auf 20° bei Zoom 0,8 separat aufnehmen.
* Zeitlauf ohne Bildauslese und PNG-Schreiben. VSync 0, kein Bildratenlimit.
  Reihenfolge ABC, BCA, CAB. Jeweils Neustart und 235 Schritte Aufwärmen,
  dann 200 reale Bildabstände am Frameende für Schritte 236 bis 435.
  Median aus Rang 100 und 101, P95 aus Rang 190, Maximum mit Schritt
  und Einzelwert für den Mauerabschluss bei 326. Keine isolierte GPU-Zeit.

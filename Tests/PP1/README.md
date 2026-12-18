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

## PP3 · Selektive Unschärfe

Im klassischen Einzelspiel **Umschalt** halten und F6 (A, scharf), F7 (B,
dezent), F8 (C, Vorschau) oder F10 (Maske) drücken. Alle vier bauen auf
PP1-C auf. Ohne Umschalt gelten weiter die PP1-Tasten. Der Spielstart bleibt
unverändert. Beim Öffnen der Netzwerkansicht endet der Vergleich.

Nach der Farbkorrektur und Bloom zeichnet die Rasterkamera vor den Linien
nur die windbewegten Nadelkronen mit identischer Tiefe und Windphase in
eine Maske. Schwarz schützt die Welt, hellere Graustufen erhöhen den Anteil
der Unschärfe. Raster, Markierungen und HUD erscheinen darüber in Farbe.
Nur sichtbare Nadelpixel liefern Farben an andere Nadelpixel. Der Effekt
steigt zwischen 32 und 93 Prozent der halben Kartenausdehnung entlang
der horizontalen Blickrichtung weich an. B mischt bis zu 48 Prozent mit
einer Standardabweichung von 3,5 cm, C bis zu 100 Prozent mit 10 cm.
Die Standardabweichung entspricht je nach Zoom 0,5 bis 3,5 Bildpunkten.
Ohne Zwischenbild oder mit MSAA bleibt die Welt scharf.

Für den automatischen Vergleich den Mac-Ablauf oben mit eigenem OUT,
`-pp3` anstelle von `-pp1` und dem Log-Präfix PP3 verwenden. An den
Swift-Aufruf ebenfalls `-pp3` anhängen. Zusätzlich im Repository ausführen
(Python 3 mit Pillow, die PNG-Dateien bleiben unverändert).

```sh
python3 Tests/PP1/check_focus.py "$OUT/LastGap"
```

Der Player prüft zusätzlich die Bewegung in Pause von −12° bis 20° bei
Zoom 1 bis 0,8 und nimmt Serien mit Raster und beim Eintritt des ersten
Gegners auf. Im isolierten UI-Vergleich müssen A, B und C übereinstimmen.
Für die Beurteilung von Säumen und fließenden Übergängen im Spiel drehen,
zoomen und pausieren. Die Tannenkronen sollen innen weicher werden, ohne
dass die Kanten der Spielfiguren, Warnungen oder Bauhilfen verschwimmen.

## PP2 · Farbige Innenkonturen

Im klassischen Einzelspiel **Option/Alt** halten und F6 (A, PP1-C), F7
(B, alle Modelle) oder F8 (C, selektiv) drücken. Alle drei Varianten
deaktivieren die Unschärfe. Der Spielstart bleibt unverändert.

B und C zeichnen nach Farbkorrektur und Bloom eine Maske mit der erhaltenen
Welttiefe. Nur sichtbare Modellpixel mit abweichenden Nachbarn werden innen
abgedunkelt. Die lokale lineare RGB-Farbe bleibt zu mindestens 62 Prozent
erhalten. Bei 720p wirkt ein Pixel, bei 1080p ein zweiter mit halbem Gewicht.
Körper und Ausrüstung teilen eine Kennung. B umfasst auch die Vegetation
des Landschaftsmeshs, Laubbäume, Karren und Fels. C beschränkt sich auf
Figuren, Bauwerke, Baustellen, Balliste und Kessel. Gelände, Wasser und
kurzlebige Partikel bleiben außen vor. Raster und Oberfläche folgen danach.
Der Vergleich benötigt wie PP3 ein Zwischenbild ohne MSAA.

Für den automatischen Mac-Vergleich oben ein eigenes OUT anlegen,
`-pp1` durch `-pp2` ersetzen, die Logzeilen mit PP2 prüfen und beim
Swift-Aufruf `-pp2` anhängen. Zusätzlich im Repository ausführen
(Python 3 mit Pillow).

```sh
python3 Tests/PP1/check_contours.py "$OUT/LastGap"
```

Der Player nimmt zusätzlich die Drehung mit Raster in Pause bei 33 Posen
von −12° bis 20° und Zoom 1 bis 0,8 auf. Der Bildtest prüft die isolierte
Oberfläche, die Rückkehr zu A, unerwartete Aufhellungen und die Anzahl
abgedunkelter Pixel je Pose. Die Detailtafel zeigt unskalierte Ausschnitte
von Schritt 470. Für die menschliche Abnahme die Figuren beim Angriff
beobachten, mit Q/E drehen, mit dem Mausrad zoomen und pausieren. Auf
Flimmern, Säume und verdeckte Einheiten achten. Raster (G), Werkbank,
Feldbuch (F1), Warnungen und Texte sollen klar bleiben.

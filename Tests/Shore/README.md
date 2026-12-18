# Uferläufer · isolierte Bewegungsprobe #948

Die drei Molche sind gegliederte **Testfiguren** aus lokalen Grundformen.
Die zwei Briefboten durchqueren das Wasser, der dritte schiebt einen Karren
über die Brücke. Das sind feste Vergleichswege ohne KI. Die Szene verwendet
die Wasser- und Eisflächen des Highland-Shaders. Sie hat kein eigenes Audio.
Für eine finale Abnahme fehlen Molchmodell, Skelett, Oberflächen und Clips.

## Kopie und Prüflauf

Im Repository mit lokalen LFS-Inhalten und aufgelösten Unity-Paketen starten.
Das Skript legt pro Aufruf eine eigene Projektkopie unter `artifacts/` an.
Es übernimmt den aktuellen Stand von Assets, Packages und ProjectSettings.
Die Testdateien gelangen nur in diese Kopie.

```sh
P=$(python3 Tests/Shore/prepare.py)
echo "$P"
EDITOR=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
"$EDITOR" -batchmode -quit -projectPath "$P" -executeMethod ShoreCheck.Run -logFile "$P/shore.log"
grep '^ShoreCheck ' "$P/shore.log"
```

Der Lauf benötigt ein Grafikgerät. Erwartet werden Exitcode 0, „ShoreCheck
passed“ und fünf JPGs in `$P/artifacts/948/`. Die Spielansicht entspricht
dem Winkel und dem stärksten normalen Zoom aus MissionHud und MissionView
bei 16:9. Die Kamera zentriert die neue Strecke. Die Nahansicht folgt dem
ersten Boten. Die Bilddateien zeigen die Welt ohne Bedienhinweise.

## Ausschütteln nach dem Landgang (#960)

Nach dem Abstützen darf ein schwimmender Bote im Weiterlaufen Kopf und
Schultern schütteln. Der Schwanz folgt bis zur Spitze, von der sich ein
letzter Tropfen löst. Pro Ausstieg gibt es höchstens einen Versuch mit
20 % Chance. Beide Boten teilen sich die Pausen aus der Gestenauswahl
der Karte (18 s allgemein, 60 s für dasselbe Motiv). Ein Wegwechsel
bricht die Geste ab. Auf Eis und auf der Brücke entfällt sie. Die Probe
liest beim Start die Einstellung „Bewegung reduzieren“ der Werkstatt.
Die Kontaktprüfung oben blendet die Zusatzgeste für ihren Vergleich aus.

Für den gezielten Vergleich in derselben Kopie ohne Kamerazoom ausführen.

```sh
"$EDITOR" -batchmode -quit -projectPath "$P" -executeMethod ShakeCheck.Run -logFile "$P/shake.log"
grep '^ShakeCheck ' "$P/shake.log"
```

Erwartet werden „ShakeCheck passed“ und unter `$P/artifacts/960/` je elf
Spielkamerabilder mit 1280×720 und 1920×1080 Pixeln. Die letzte Zahl im
Namen gibt Hundertstelsekunden an. Bei „Umkehr“ wechselt der vordere
Bote bei 7,65 s die Richtung. Danach dürfen weder Ausschütteln noch
Schlusstropfen zu sehen sein. Unter `normal/` folgt ein durchgängiger
120-Sekunden-Lauf bei 720p mit zehn Bildern pro Sekunde und normaler
Zufallsauswahl. Anzahl und Zeitpunkt variieren. Die gezielte Auswahl und
Umkehr stehen ausschließlich dem Editorprüflauf zur Verfügung.

## Wiedergabe im Editor

Die Kopie mit Unity 6000.3.21f1 öffnen. In `Assets/Scenes/Uferprobe.unity`
Play starten. Ohne vorherigen Prüflauf erzeugt **Grimbel → Uferprobe erstellen**
die Szene. Der Befehl ersetzt in der Kopie eine bestehende Uferprobe.

- Die beiden Boten gehen versetzt, senken den Körper ab und stoßen sich
  am flachen Ufer ab. Im Wasser bleiben Kopf und Post oben. Beim Ausstieg
  stützen sich beide Hände ab. Am Ende wenden die Figuren und laufen zurück.
- **C** schaltet die Nähe um. Auf den seitlichen Schwanzschlag und wenige
  Tropfen am Wasserkontakt achten. Die Spur soll am Ufer auslaufen.
- **Leertaste** hält die Wiedergabe samt Wasser und Tropfen an und setzt
  sie fort. **R** stellt den Anfang her und behält Pause und Ansichtsoptionen.
- **I** wechselt zu tragendem Eis und zurück. Die Boten gehen auf dem Eis.
  **F** schaltet Tropfen und Kielspur um. Auf Eis, trockenem Boden und
  beim Karren gibt es auch mit eingeschalteten Effekten keine Spritzer.

## Messung

Der Kontaktvergleich tastet Hinweg, Wende und Rückweg alle 10 ms ab.
Er vergleicht die gesetzten Sohlen und Hände mit der Uferhöhe und der
vorigen Position. Die Drehung auf der Stelle zählt nicht als Standphase.
Die Wasserhöhe ist y = 0. Die Spitze der gegliederten Schwanzkette wird
relativ zur Hüfte gemessen. Die beiden Boten haben getrennte Phasen.

Für jede Auflösung laufen vier gleich lange Durchgänge ohne, mit, mit
und ohne Effekte. Nach zwölf Aufwärmbildern werden je 180 Bilder der
gleichen Überquerung bei 1/30 s Wiedergabeschritt gemessen. Die Zeit
umfasst Posen, Kamerarendering und synchrones Rücklesen eines Pixels.
Das Log nennt Median und 95. Perzentil je Lauf in Millisekunden. Das ist
ein Editorvergleich mit Wartezeit auf die Grafik, keine Player-FPS-Prognose.

# GTD-Profil für VoxelLab

Die Geländevariante von „Die letzte Lücke“ liest den VoxelLab-Export L5/1
mit dem Adapter gtd/1. Das Projekt- und Layoutprofil heißt full-cells/1.
Die Materialwerte haben das Schema SFDI, Version 1, acht Bytes pro Zelle.
Der VoxelLab-Leser prüft dieses Schema für alle Speicherformen. Die alte
Karte enthält LAND- und FULL-Kacheln. Aus einer anderen Speicherform lässt
sich keine zusätzliche Materialzuordnung ableiten.

| Profil, jeweils Version 1 | Zellkante X / Y / Z in Metern | Ursprung in Weltzellen | Kachelgröße in Zellen | Faktoren |
| --- | --- | --- | --- | --- |
| full-cells | ⅓ / ¼ / ⅓ | (−48, 0, −48) | 48 × 128 × 48 | 1 |
| gtd-quarter-metre, deaktivierter Vergleich | ¼ / ¼ / ¼ | (−64, 0, −64) | 64 × 128 × 64 | 1, 2, 4, 8, 16 als Kandidaten |

X/Z bilden die Grundfläche, Y zeigt nach oben. Bezugspunkt ist die untere
Zellecke. Der Platzierungsversatz beträgt null, das Planungsraster einen
Meter. Kachelschlüssel verwenden abgerundete Weltkoordinaten geteilt durch
die Kachelbreite in Weltzellen. An der Naht zwischen −1 und 0 beginnt die
Kachel 0. Alte Karten und Spielstände verwenden weiter ihr ursprüngliches Raster.

Die fünf Beispielzuordnungen in `Program.cs` prüfen Gelände, Erdarbeiten,
Bauwerk, Acker und Wasser. SFDI kann den Boden und das Material einer
Erdarbeit beschreiben. Für Bauwerksinstanzen, Ackerzustand und Wassermengen
ist der Import deaktiviert. Ein passender Speicherumfang reicht dafür nicht.

Nach Bereitstellung der privaten Pakete und der L5-Karte mit .NET 10 ausführen:

```sh
sh Tests/VoxelProfile/check.sh
```

Der Test lädt die alte Karte mit dem Laufzeitleser und verändert für die
Fehlerfälle eine temporäre Kopie. Die Prüfsummen im Exportmarker werden für
jeden Fall neu berechnet.

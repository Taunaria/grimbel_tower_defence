# G3 · Erdarbeiten mit zwei Arbeitsgoblins

Dieser Vergleich läuft getrennt von der spielbaren Szene und der normalen
.NET-Lösung. Er braucht .NET SDK 10, die .NET-Standard-2.1-Referenz des
Simulationsprojekts und das lokale V5-Kit aus VNX #813. Der Test verwendet
nur den Core und dessen Abhängigkeit MathToad. Aus dem Repository-Stamm
auf dem Build-Mac starten.

```bash
bash DotNet/Terrain/check.sh /Volumes/Development/source/taunaria.dev/VoxelNexus/artifacts/terrain-813-2dad438c
```

Der erste Parameter ist der absolute Kit-Pfad. Die Prüfsummenliste,
die Paketversion im Projekt und die Lockdatei gehören zusammen. Die
Offline-Konfiguration gilt nur für diesen Aufruf. Bei fehlenden Paketen
oder einem Unterschied zur Referenz stoppt der Lauf. Der letzte Abschnitt
meldet bei Erfolg `PASS G3`. Auf macOS folgen die Prozesswerte von
`/usr/bin/time -l`. Für die beiden Wellen zusätzlich die Befehle in
[Zwei Wellen ohne Grafik prüfen](../../README.md#zwei-wellen-ohne-grafik-prüfen)
ausführen.

## Ergebnis am veröffentlichten Teststand beurteilen

Den obigen Vergleich starten und den Verlauf in der Ausgabe prüfen.

- Der halbe Graben liefert 54 Zellen. Nach Laden und wiederholter
  Bestätigung bleibt es bei 54. Vier fertige Streifen ergeben 108 Zellen
  oder 3 m³. Die Wegkosten von Norden steigen je fertigem Feld von 24 auf 45.
- Der Wall reserviert 32 dieser Zellen. Nach dem ersten Abschnitt und
  zweimaligem Abbruch bleiben 16 verbaut und 92 frei.
- Die Rampen verlaufen auf beiden Achsen spiegelbildlich von 31 bis 33.
  Nach einmaligem Glätten liegen fünf Felder auf Höhe 33, nach zweimaligem
  nur die Mitte. Der Materialtausch gewinnt vier Einheiten Boden und
  verbraucht vier Einheiten Füllung. Alle 19 V5-Fälle müssen übereinstimmen.

## Umfang des Versuchs

Ein Team arbeitet jeweils an einem Streifen. GTD wählt den Auftrag nach
Dringlichkeit, Priorität und Eingabereihenfolge. Die Arbeitsverteilung aus
#756 übernimmt Anmarsch, Arbeit vor Ort und Unterbrechung. 0 % sperrt das
Team. Bei Mangel kommt eine andere ausführbare Arbeit zum Zug. Die beiden
Bodenarten haben getrennte Bestände in Vollzellen. Der Versuch reserviert
den gesamten offenen Bedarf eines Auftrags und verbraucht nur die
bestätigte Teilmenge. Ein Sofortauftrag kann unverbautes Material von
niedrigeren Prioritäten übernehmen, wenn die ganze Menge verfügbar ist.

Die vier Kacheln entsprechen den Testdaten aus #813. Je 3 × 3 Spalten
bilden ein LastGap-Feld wie bei #779. Die gerundete mittlere Höhenänderung
bestimmt den Höhenunterschied. Ab drei Schichten Abtrag gilt der
Grabenzuschlag. Erst ein erfolgreicher V5-Schritt veröffentlicht diese
Änderung. Bei Konflikten bleibt die Reservierung erhalten. Der Test
bricht den betroffenen Auftrag ab und plant neu. Stempel werden nur
gegen die Referenz geprüft.

Die Spielstände enthalten Eingaben, Takt, absolute Zielwerte, Arbeiter,
Bestände und Buchungsjournal. Beim Laden entsteht der Zustand durch
deterministische Wiederholung auf einer frischen Karte mit anschließendem
Abgleich. Das ist auf kleine Testszenarien bis 100.000 Takte begrenzt.
Extern eingespielte Konflikte sind reine Fehlerproben. Dieser Vergleich
umfasst weder eine Migration von Spielständen noch Grafikausgabe oder
einen Test des Unity-Players.

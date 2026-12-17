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

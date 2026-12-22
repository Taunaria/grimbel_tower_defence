# Tüftlerwerkstatt und Kran

In Unity 6000.3.21f1 mit ausgecheckten LFS-Dateien die Szene
`Assets/TinkerPreview/TinkerGallery.unity` öffnen und Play starten.
Die Galerie hält die Mission auf Tick 0. Die Bauhütte an der Startposition,
die gespeicherten Spielstände und die Liste der Spielszenen bleiben unverändert.

| Taste | Funktion |
| --- | --- |
| Q / E | Um 90° drehen |
| Tab | Zwischen Detailansicht und Missionskamera wechseln |
| B / V / C | Werkbank mit Werkzeugwand, Vordach oder Kran einzeln abnehmen und aufsetzen |
| Leertaste | Den sechs Sekunden langen Hub anhalten oder fortsetzen |

Die Detailansicht blendet andere Missionsmodelle aus und begrenzt den Vordergrund.
Die Spielkamera zeigt die gesamte Karte. Das große Schild und die Werkzeugwand
lassen sich in der Detailansicht beurteilen.

## Module austauschen

Der Ursprung von `Tinker` liegt auf Bodenhöhe im Zentrum der 3×2 Felder.
Die Tür zeigt nach +Z. Aus der Frontansicht liegt die Werkbank rechts bei
negativem X. Die eigenen Prefabs am jeweiligen Anschluss mit lokaler
Position und Drehung null und Skalierung eins einsetzen. Beim Austausch
im Editor auch die Objektverweise an `TinkerGallery` neu zuweisen.

| Anschluss | X | Z | Zweck |
| --- | ---: | ---: | --- |
| HouseSocket | 0,5 | 0 | Grundhaus mit Portal |
| Entrance | 0,5 | 1 | Eingang freihalten |
| BankSocket | −0,735 | 0,45 | Bank und Werkzeugwand |
| CanopySocket | −0,735 | 0,45 | Freistehendes Vordach |
| CraneSocket | −1 | −0,55 | Kran mit freier Hubzone an der Außenkante |

`TinkerHoist.Pose` nimmt einen Hubanteil von 0 bis 1 entgegen.
Die Last hebt sich um 0,76 Einheiten. Nur die Seillänge verändert sich.
Die Rolle dreht in der Nahansicht. In den beiden kleineren Detailstufen
ist sie mit dem Mast verbunden. Haken und Last bewegen sich in allen Stufen.

## Automatische Prüfung

Nur zur Neugenerierung aus dem Repository-Stamm mit Blender 5.3
`blender -b --factory-startup --disable-autoexec --python-exit-code 1 -P Tools/GrimbelSet/workshop.py`
ausführen. Das Skript nutzt die Formen von B1 und ersetzt nur die B2-FBX.
Mit geschlossenem Unity-Projekt und Grafikgerät aus dem Stamm
`"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" -executeMethod TinkerCheck.RebuildAndRun`
aufrufen. Das ersetzt die vier Galerie-Prefabs und die separate Szene.

Zum Prüfen vorhandener Dateien stattdessen `TinkerCheck.Run` und danach
`KitCheck.Run` als einzelne Editoraufrufe verwenden. Galerieaufnahmen landen
unter `Unity/artifacts/1104/`. Turn0 bis Turn3 zeigen vier Blickrichtungen,
Rest die untere Endlage, Bare das Haus ohne Anbauten. Before und Mission
zeigen den Platz ohne und mit Werkstatt in der Missionskamera.

`TinkerBuild.MacCheck` baut einen separaten lokalen Development-Player
unter `Unity/Builds/TinkerCheck.app`. Mit `-checkTinker -screen-fullscreen 0
-screen-width 1280 -screen-height 720 -logFile /absoluter/pfad/player720.log`
starten, für 1920×1080 entsprechend ändern. Das Log enthält je Bild
den Abstand in ms, die Zeichenaufrufe und die Dreiecke der Szene.

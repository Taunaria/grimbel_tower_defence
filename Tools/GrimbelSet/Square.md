# Kesselplatz B5

Die Modellbühne liegt unter `Unity/Assets/SquarePreview/SquareGallery.unity`.
Q und E drehen die Ansicht, Tab schaltet zur Detailansicht. Die Figuren
verwenden das vorhandene Worker-Rig. Der Korb hängt an der Hand. Der
Rührstab verbindet den Griff mit der Suppe und folgt der vorhandenen
Arbeitsbewegung. Der Platz selbst hat keine Collider.

`cauldron_square.py` erzeugt die sieben einzelnen Modelle und ein
zusammengefasstes Bühnenmodell mit drei Detailstufen. `square_kettle.py`
erzeugt aus dem bestehenden Kessel die drei getrennten Kesselstufen und
den Rührstab. Beide Skripte laufen aus dem Repository-Stamm mit Blender 5.3.
Anschließend erstellt `SquareBuild.Run` die Prefabs und die Galerie.
`SquareCheck.BuildAndRun` prüft Import, Handkontakt, Detailstufen und
das Geometriebudget und schreibt Galerieaufnahmen nach
`Unity/artifacts/1109/`.

In der Mission ergänzt nur der Steinkranz das bestehende Ziel. Er fügt
keinen Collider hinzu und beansprucht keine Nachbarzelle. Bei verändertem
Nachbargelände wird er ausgeblendet und nach Wiederherstellung wieder gezeigt.
Die übrigen
Module und Figuren stehen auf der getrennten Modellbühne.
`SquareMissionCheck.Run` erzeugt gepaarte Missionsaufnahmen und misst
die CPU-Zeit von `Camera.Render`. Das ist keine GPU-Zeitmessung.

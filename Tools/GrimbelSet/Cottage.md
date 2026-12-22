# Pilz-Wohnhäuser in der Unity-Galerie

Mit ausgecheckten LFS-Dateien in Unity 6000.3.21f1 die Szene
`Assets/CottagePreview/CottageGallery.unity` öffnen und Play starten.
Die Galerie beginnt mit Stufe I auf der stehenden Karte „Die letzte Lücke“.
Die Startszene und die Liste der Spielszenen bleiben unverändert.

| Taste | Funktion |
| --- | --- |
| Leertaste | Weiter zu II, III, freiem Platz und wieder I |
| Q / E | Kamera um 90° drehen |
| Tab | Zwischen Detailansicht und Missionskamera wechseln |
| Z | Zwischen normalem und nahem Zoom wechseln |
| G | Raster ein- und ausblenden |
| A | Holzunterstand für II und III an- und absetzen |

Der Mittelpunkt des 2×2-Grundbaus liegt auf Bodenhöhe. Die Tür zeigt
lokal nach +Z. Der Anschluss `Side` liegt an der +X-Kante. Der Unterstand
überlappt dort den Grundbau und braucht zusätzlich 1×2 freie Felder.
`Side/Woodstore` trägt nur den Unterstand. Das Obergeschoss bleibt beim
Abnehmen erhalten. Die Galerie hält die sechs Felder frei von Pflanzen.
Sie simuliert keine Bauentscheidung und prüft keine Belegung im Spiel.

## Erzeugen und prüfen

Nur nach einer Geometrieänderung im Repository-Stamm mit Blender 5.3
`blender -b --factory-startup --disable-autoexec --python-exit-code 1 -P Tools/GrimbelSet/cottage.py`
ausführen. Das Skript ersetzt ausschließlich die FBX-Bibliothek von B1.
Anschließend mit geschlossenem Projekt und Grafikgerät aus demselben
Verzeichnis den Unity-Editor starten. `UNITY` bezeichnet den Editorpfad.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" -executeMethod CottageBuild.Run
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" -executeMethod CottageCheck.Run
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" -executeMethod KitCheck.Run
```

Der erste Aufruf ersetzt die drei Vorschau-Prefabs und die Galerieszene.
Zum Prüfen bestehender Assets genügen die letzten beiden Aufrufe.
Die Vergleichstafeln unter `Unity/artifacts/1105/` zeigen je Zeile eine
Blickrichtung und von links nach rechts den freien Platz und Stufe I bis III.
Normal und Near verwenden die Missionskamera, Gallery die Detailansicht.
Die im Editor protokollierten Zeiten enthalten synchrones Auslesen.

Für separate Mac-Messungen erzeugt `CottageBuild.MacCheck` einen lokalen
Development-Player unter `Unity/Builds/CottageCheck.app`. Mit
`-checkCottage -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile /absoluter/pfad/player720.log`
starten, für 1920×1080 entsprechend anpassen. Das Log enthält je Bild
den Abstand in Millisekunden, Zeichenaufrufe und Dreiecke. Die Rasterbilder
liegen daneben. Der Player beendet sich nach der Prüfung selbst.

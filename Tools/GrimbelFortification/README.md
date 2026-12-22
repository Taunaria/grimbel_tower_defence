# Befestigungsset B3

Die Galerie `Assets/FortificationPreview/FortificationGallery.unity` zeigt die einzelnen Module in einer Vergleichsszene. Leertaste schaltet das Set um, Q/E dreht die Ansicht, R blendet das Turmdach ein oder aus und Tab wechselt zur Nahansicht. Die Besatzung ist eine separate vorhandene Figur; sie gehört nicht zum Turm-Prefab.

Die Blender-Skripte erzeugen FBX-Dateien im als letztes Argument angegebenen Ausgabeverzeichnis. Für eine Neuerzeugung zunächst `models.py` ausführen und die Ergebnisse nach `Unity/Assets/Kit/Fortification` übernehmen, danach `lod.py` und anschließend `split_tower.py` in derselben Weise. Die Skripte verwenden die bestehenden Pilotmodelle und `Tools/GrimbelSet/models.py`. `FortificationBuild.BuildGallery` im Unity-Editor erzeugt daraus die Prefabs und die Galerie; `FortificationCheck.RenderPreview`, `FortificationCheck.CheckGallery` und `FortificationCheck.Regression` führen die automatisierten Prüfungen aus.

`FortificationTerrain.Fit` passt ausschließlich visuelle Meshkopien an einen Terrain-MeshCollider an. Die aufrufende Stelle besitzt die zurückgegebenen Meshes und muss sie nach Verwendung freigeben. Collider, Wegdaten und Spielregeln werden dadurch nicht verändert. Die Hangprüfung verwendet diese Anpassung; die Galerie selbst verändert das Missionsgelände nicht.

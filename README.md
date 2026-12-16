# Grimbel Tower Defence

Für „Die letzte Lücke“ liegt das Editorprojekt in `Unity/`. Die externe
.NET-Lösung in `DotNet/` lässt sich ohne Unity-Installation bauen und testen.
Alle Befehle starten im Stamm dieses Repositorys.

## C# bauen und testen

Getestet mit .NET SDK 10.0.105 auf macOS arm64. Der erste Restore benötigt
Zugriff auf NuGet oder einen vollständigen Paketcache.

```sh
dotnet restore DotNet/Grimbel.slnx --locked-mode
dotnet build DotNet/Grimbel.slnx -c Release --no-restore
dotnet test DotNet/Grimbel.slnx -c Release --no-build
```

Die Bibliothek für .NET Standard 2.1 kompiliert dieselben C#-Dateien aus
`Unity/Assets/Simulation/` wie die Unity-Assembly `Grimbel.Simulation`.
Neue Regeln gehören in diesen Ordner, Tests nach `DotNet/Simulation.Tests/`.
Die Assembly-Definition schließt Engine-Verweise aus. Szenen und Editorcode
bleiben außerhalb der Simulation.

## Simulationsszenario wiederholen

Nach dem Build lässt sich der Szenariotest einzeln starten.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --no-build --filter FullyQualifiedName~ScenarioTests
```

`ScenarioTests.cs` enthält die Kartenkennung `die-letzte-luecke`, die
Regelversion `planning-1`, den Startwert 754 und fünf Planungsbefehle.
Der Test vergleicht alle 20 Schritte bei 30 und 144 simulierten Bildern pro
Sekunde, jeweils mit und ohne Speichern und Laden nach Schritt 7. Bei einer
Abweichung nennt er den ersten betroffenen Schritt und die Eingaben.

`GameSimulation` startet pausiert. Mit `Schedule` lassen sich auch in der
Pause Befehle für zukünftige Schritte einreihen. Pro Schritt muss `Order`
über alle Urheber und Siedlungen hinweg eindeutig sein. Der zuletzt
angewandte Befehl bestimmt den aktuellen Planungsschwerpunkt der Siedlung.
Die Karte dient im Test als Kennung. Bauarbeiten und Wegfindung sind separat.

Nach `Paused = false` verarbeitet `Advance(TimeSpan)` je 100 ms einen
Schritt und liefert pro Schritt ein Ereignis mit den Planänderungen und
einem reproduzierbaren Zufallswert. Der Aufrufer übergibt die Zeitdifferenz.
Zeit während der Pause verfällt. `Capture()` hält auch angebrochene Schritte
und ausstehende Befehle fest. Beim JSON-Export mit System.Text.Json
`IncludeFields = true` setzen. `Restore` prüft Format und erwartete Regelversion.

## Unity öffnen und prüfen

In Unity Hub den Ordner `Unity/` mit Editor 6000.3.21f1 öffnen. Beim ersten
Start die Paketauflösung und den Import abwarten. Die Szene
`Assets/Scenes/SampleScene.unity` enthält Kamera, Licht und ein globales
Volume der URP-Vorlage. Die Universal Render Pipeline ist auf 17.3.0 festgelegt.
Für die Karte bezieht Unity `com.taunaria.voxelnexus.unity` 0.2.0-rc.1
aus der privaten Taunaria-Registry. Der Erstimport benötigt bestehenden
Lesezugriff oder einen vollständigen Paketcache.

Für die automatisierte Prüfung das Projekt im Editor schließen. Den Pfad
zur Unity-Anwendung bei abweichender Installation anpassen.

```sh
UNITY=/Volumes/Development/apps/UnityHub/Editors/6000.3.21f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD/Unity" \
  -executeMethod ProjectCheck.Run -logFile "$PWD/Unity/project-check.log"
grep 'Project check passed' Unity/project-check.log
```

Erwartet werden Exitcode 0 und die Bestätigung mit Szenenname, aktivem
URP-Profil und `Grimbel.Simulation`. Die Prüfung lädt die Szene und
kontrolliert die Assembly-Verweise. Die Bildausgabe wird dabei nicht bewertet.

## Die letzte Lücke

Im Play-Modus startet die Kartenansicht in `SampleScene`. Mit Q/E drehen
und mit G das Raster einblenden. Die goldenen Kreise markieren die drei
Bauplätze. Vom Start links führt der kurze Weg durch die Mauerlücke zum
Kessel. Der längere Weg passiert den Turmplatz.

Abtragen, Aufschütten oder Graben wählen und mit der linken Maustaste
über die gewünschten Felder ziehen. Enter bestätigt im Kartenwerkzeug
den Abschluss genau eines Abschnitts in Markierungsreihenfolge. Der spätere
Arbeiterablauf kann dafür `LastGap.Complete` aufrufen. „Plan verwerfen“
entfernt die restlichen Markierungen. Speichern und Laden verwenden
`die-letzte-luecke.map` unter `Application.persistentDataPath`. Der
Kartenstand enthält die offene Arbeit und ist vom Missionsstand getrennt.

Ein Feld umfasst einen Meter in X/Z, die Höhe zählt Viertelmeter.
`LastGap.TravelCost` liefert für gesperrte Übergänge −1. Die Karte
liefert die Kosten für die Wegsuche, die Simulation bleibt Unity-frei.
Der Adapter übergibt die bestätigten Höhen an den VoxelNexus HybridMesher.
Raster und Auswahl verwenden dieselben Weltkoordinaten wie das Kollisionsnetz.

Mit Grafikgerät und geschlossenem Editor lässt sich die Karte automatisch prüfen.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" \
  -executeMethod GapCheck.Run -logFile "$PWD/Unity/gap-check.log"
grep 'GapCheck passed' Unity/gap-check.log
```

Die Prüfung schreibt Kamerabilder ohne Bedienleiste und eine Testkarte
unter `Unity/artifacts/755/`. Sie vergleicht vor und nach dem Laden die
Höhen, Übergänge, vorgemerkten Abschnitte und das gerenderte Bild.

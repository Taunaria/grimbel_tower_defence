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

Der Test prüft, dass zehn Simulationsschritte genau eine Sekunde ergeben.
Die Bibliothek für .NET Standard 2.1 kompiliert dieselben C#-Dateien aus
`Unity/Assets/Simulation/` wie die Unity-Assembly `Grimbel.Simulation`.
Neue Regeln gehören in diesen Ordner, Tests nach `DotNet/Simulation.Tests/`.
Die Assembly-Definition schließt Engine-Verweise aus. Szenen und Editorcode
bleiben außerhalb der Simulation.

## Unity öffnen und prüfen

In Unity Hub den Ordner `Unity/` mit Editor 6000.3.21f1 öffnen. Beim ersten
Start die Paketauflösung und den Import abwarten. Die Szene
`Assets/Scenes/SampleScene.unity` enthält Kamera, Licht und ein globales
Volume der URP-Vorlage. Die Universal Render Pipeline ist auf 17.3.0 festgelegt.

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

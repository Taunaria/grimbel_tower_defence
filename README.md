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

## Bauaufträge ohne Editor prüfen

Nach dem Release-Build im Abschnitt „C# bauen und testen“ zeigt dieser
Befehl die einzelnen Fälle für zwei Arbeitsgoblins auf „Die letzte Lücke“.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --no-build --filter FullyQualifiedName~ConstructionTests --logger "console;verbosity=normal"
```

Bei `UrgentTransferSurvivesLoadingAndRepeatedCancellation` bleiben zwei
Steine im Turm verbaut. Von vier reservierten Steinen gehen drei an die
dringendere Mauer. Nach Laden und Abbruch beider Aufträge sind genau vier
Steine frei. `ZeroShareStopsUrgentAssignmentBeforeAnyTransfer` prüft, dass
bei 0 % weder Goblins wechseln noch Steine umgebucht werden.

`GameSimulation.CreateLastGap("construction-1", 756, new Materials(6, 2))`
startet die Testkarte mit sechs Steinen, zwei Holz und zwei Goblins an der
Werkstatt. Pro Abschnitt einen `PlanCommand` mit `WorkAction.Add` im Feld
`Work` einreihen. Die gleiche positive `OrderId` verbindet Abschnitte einer
Art für Pause, Fortsetzung, Prioritätswechsel und Abbruch. Turmstufen folgen
aufeinander. `WorkSteps` zählt Arbeitsschritte eines einzelnen Goblins.
Ein Helfer leistet im Test einen weiteren Schritt pro Takt. Der Weg zum
Arbeitsplatz kommt hinzu. Die Ressourcenaufgabe `Delivery` erprobt die
Verteilung ohne Nachschub oder Produktionsketten.

`Construction.Capture()` liefert die Abschnitte in Annahmereihenfolge.
`StepCompleted.CompletedSections` meldet deren nullbasierte Indizes im
Abschlusstakt. Für die aktuellen Übergänge `Construction.TravelCost` nutzen.
Beim Speichern der ganzen Partie enthält `GameSimulation.Capture()` auch
Karte, Material, Arbeitszeitbilanz und Laufwege. Die separate Kartenansicht
im Editor steuert diese Simulation noch nicht.

## Zwei Wellen ohne Grafik prüfen

Nach „C# bauen und testen“ zeigt dieser Befehl für beide Bauentscheidungen
den Bauabschluss, die Angriffsschritte, die Zahl der Schüsse und die
verbleibenden Kesselpunkte.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --no-build --filter FullyQualifiedName~MissionTests --logger "console;verbosity=detailed"
```

In `SameWavesExposeRouteAndDamageDifferences` starten beide Varianten mit
demselben Vorrat, Startwert 758 und zwei Arbeitsgoblins. In Welle 1 kommt
ein Fußgänger, in Welle 2 zusätzlich ein Kletterer. Die fertige Mauer
lenkt die Fußgänger zum Wachturm um. Der Kletterer kommt durch und trifft
den Kessel einmal. Mit dem Turmausbau bleibt die Lücke offen, aber der
besetzte Turm trifft stärker. Erwartet sind zwei Siege mit **2 von 3**
Kesselpunkten beim Mauerbau und **3 von 3** beim Turmausbau. Ohne Auftrag
zerstört der dritte Treffer den Kessel. Die Werte dienen dem Regressionstest.

`GameSimulation.CreateMission(758, new Materials(6, 2))` startet pausiert.
Wie bei den Bauaufträgen Befehle mit `Schedule` einreihen und die Pause
aufheben. `MissionRules` erlaubt unter anderem eine andere Aufbauzeit
(Standard 45 Sekunden) und Erholung (5 Sekunden). Die Wellen beginnen
jeweils am Ende dieser Frist. Ein überlebender Angreifer trifft einen
Schritt nach Ankunft einmal und scheidet aus dem Angriff aus.

`StepCompleted.Mission` liefert die Einheiten und den Kesselzustand je
Schritt. `ShotTarget` ist der Index des getroffenen Gegners oder −1.
`Capture()` speichert unter `Mission.Commands` alle verarbeiteten Befehle.
`Pending` enthält die übrigen. Nach `Restore` mit `LastGapMission.Version`
keine Befehle erneut einreihen. `RestartMission()` liefert eine neue
pausierte Partie mit den ursprünglichen Regeln, Vorräten und leerem Protokoll.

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

## Modellvergleich auf der Hybridkarte

Die drei FBX-Modelle und ihre Texturen unter `Unity/Assets/Resources/Pilot`
benötigen Git LFS mit dem für dieses Repository vorgesehenen Taunaria-Endpunkt.
Der Vergleich benötigt weder ein Tripo-Konto noch einen neuen Generierungslauf.

In SampleScene mit **P** den Modellvergleich öffnen. Mit **Q/E** drehen und
mit der **Leertaste** das mittlere Mauerstück ein- und ausblenden. Die beiden
Arbeiter verwenden dasselbe Skelett und einen lokal in Blender animierten
Gehzyklus. Die rote und die blaue Kapuze sollen aus Spielhöhe erkennbar sein.
Die Mauer verläuft quer zum Weg. Der Turm steht für die Kontaktprüfung am
Hang. Die Vorschau läuft auf einer eigenen Instanz von „Die letzte Lücke“.
**P** kehrt zur bisherigen Karte einschließlich vorgemerkter Arbeiten zurück.
Die Vorschau verändert weder Wegkosten noch Baufortschritt.

Automatischer Vergleich mit Grafikgerät und dem oben angegebenen Editor
bei geschlossenem Projekt, aus dem Repository-Stamm gestartet.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" \
  -executeMethod PilotCheck.Run -logFile "$PWD/Unity/pilot.log"
grep 'PilotCheck passed' Unity/pilot.log
```

Der Test prüft Geometrie, drei Texturen pro Motiv, sichtbare Bildanteile,
Bewegungsrichtung, Maueranschlüsse, Hangkontakt und die Rückkehr zur
Ausgangskarte. Vergleichsbilder landen unter `Unity/artifacts/757/`.
Die Dämmerung ist eine Beleuchtungsvariante im automatisierten Vergleich.

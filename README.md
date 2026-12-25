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

## Sprache im Spiel und Übersetzungen

In der Mission öffnet **F1** das Feldbuch. Rechts **English** oder
**Deutsch** anklicken oder mit **Tab** anwählen und mit **Enter** wechseln.
Der Wechsel gilt sofort für diesen Client. Die Wahl bleibt lokal unter
`Grimbel.TextLanguage` gespeichert. Beim Start hat die gespeicherte Sprache
Vorrang vor der unterstützten Systemsprache. Sonst gilt Deutsch. Die
Testsprachen enthalten keine Sprachaufnahmen. In der Werkstatt lassen
sich Text und Untertitel unabhängig wählen.

### Einstellungen der Werkstatt

Über **O → Einstellungen** oder das Zahnrad lassen sich sieben Kategorien
öffnen. Ein Klick auf einen Wert schaltet zur nächsten Wahl. Tab wechselt
im Menü den Fokus, Enter aktiviert die Auswahl. Änderungen bleiben beim
Wechsel der Kategorie erhalten. **Standardwerte** betrifft nur die aktuelle
Kategorie. Die Sprachvorschau wechselt sofort. **Zurück** bietet bei
offenen Änderungen Weiterbearbeiten oder Verwerfen an. **Übernehmen**
speichert lokal. Eine neue Anzeige muss innerhalb von 15 Sekunden bestätigt
werden. Sonst kehrt das alte Bild auch bei angehaltener Partie zurück.

**Steuerung** verwendet anfangs 1 für den Graben, 2 für die Mauer, 3 für
die Balliste, W für den Wachturm und Tab zum Durchblättern. Zum Umbelegen
die gewünschte Taste anklicken und eine freie Taste drücken oder den
angebotenen Tausch prüfen. Esc bricht ab. Die Wachturm-Taste markiert
immer den vorhandenen Turm. Die Balliste wählt den Ausbau zur Vorschau.
Strg und Alt mit Ziffern bleiben für lokale Bauplätze verfügbar.

**Ton testen** verwendet einen Hammerschlag. Nur der Geräuschkanal hat
im aktuellen Spiel Klangquellen. Die anderen Pegel werden vorgemerkt.
Die Untertitel in **Sprache** und **Barrierefreiheit** teilen sich einen
Schalter. Ein Spruch erscheint höchstens einmal. Die optionale automatische
Sicherung setzt ein eigenes aktives Soloprofil voraus und zählt Spielzeit.

Für den automatisierten Test im Mac-Prüfbuild beim unten beschriebenen
Aufruf mit `-checkLastGap` zusätzlich `-settingsOnly` und einen frischen
Protokollordner angeben. Beim zweiten Start zusätzlich `-verifySettings`
und eine zweite Logdatei im selben Ordner wählen. Die Testdaten liegen
neben dem Protokoll. Die erwarteten Meldungen lauten „M6 settings passed“
und „M6 restart passed“. Die Aufnahmen liegen in `LastGap/M6-*.jpg`.

### Werkstattmenü und Schriftgröße

In der Partie öffnet das Zahnrad oder **O** die Werkstatt. Mit **Tab** und
**Umschalt+Tab** den mintfarbenen Fokus bewegen. **Enter**, **Leertaste**
oder ein Klick aktivieren den Eintrag. Unter **Menüschrift** 100 % oder 125 %
wählen. Gold markiert die Auswahl. **English** bzw. **Deutsch** wechselt
die Sprache sofort, ohne Auswahl oder Fokus zu verschieben. **Vorschau**
zeigt ein Beispiel. **Übernehmen** öffnet die Rückfrage mit dem Fokus auf
**Abbrechen**. Bestätigen ändert die Schrift des Werkstattmenüs für die
aktuelle Sitzung. Die übrigen Spielanzeigen behalten ihre bisherige Größe.

**Escape** verlässt jeweils nur den obersten Dialog oder die aktuelle
Menüebene. Im Spiel öffnet **Enter** die Werkstatt wieder, solange das
Zahnrad fokussiert ist. Die Simulation folgt währenddessen den bisherigen
Pausenregeln.

Der Mac-Prüfbuild unterstützt `-checkLastGap -menuOnly` mit denselben
Fenster- und Protokolloptionen wie der vollständige Prüflauf. Für 1280 × 720,
1440 × 900 und 1920 × 1080 jeweils ein eigenes Protokollverzeichnis verwenden.
Der Lauf prüft beide Sprachen, Rückwege, Dialogsperre, Fokus und Textgrenzen
mit 100 % und 125 % sowie künstlich verlängerten Texten. Er schreibt
`Menu-*.jpg` und `Workshop-*.jpg` in den Unterordner `LastGap`.

### Lokale Profile und Spielstände

In der klassischen Solomission „Die letzte Lücke“ öffnet **O → Einzelspieler**
die Profil- und Spielstandverwaltung. **P** öffnet die Profilwahl, **F5**
das Einzelspielermenü und **F9** die Spielstandauswahl. Beim ersten Mal
zuerst einen Namen eintippen und eine Figur anklicken. **Übernehmen** speichert
Profil und Figur. **Esc** verwirft die Vorschau. Die Nummer unterscheidet
gleichnamige Profile. Die Figur ist rein kosmetisch.

**Spiel speichern** legt einen neuen Stand an. Die Liste zeigt je Partie
den neuesten Stand. Unter **Sicherungen** stehen ältere Stände derselben
Partie. Eine Auswahl ändert nur die Vorschau. **Spiel laden** ersetzt
die laufende Partie einschließlich ungesicherter Änderungen. Bei einem
defekten Stand eine gültige Sicherung wählen. **Esc** kehrt jeweils eine
Ebene zurück. Während der Solo-Auswahl bleibt die Missionszeit stehen.

Nach einem Profilwechsel gehört die laufende Partie weiter dem bisherigen
Profil. Zum Speichern zurückwechseln oder für das neue Profil eine eigene
Partie laden bzw. neu starten. Die Daten liegen unter
`Application.persistentDataPath/Solo`. Jede Sicherung behält den bisherigen
Simulationszustand als JSON und legt Bild und Prüfsummen separat ab.
Die lokale Profilwahl ändert keine LAN-Identität. Ältere Dateien ohne
Profilbindung, Kampagnen und die separaten Geländeversuche sind ausgenommen.

Für den automatisierten Mac-Prüflauf die unten dokumentierte App mit
`-checkLastGap -soloOnly` und jeweils einem frischen Protokollordner
starten. Der Lauf nutzt nur Testdaten neben dem Protokoll. Er prüft
Profilwechsel und Rückwege, öffnet das Archiv erneut, beschädigt den
neuesten Teststand und vergleicht den Baufortschritt nach Laden der
Sicherung. Die Bilder liegen unter `LastGap/Profile-*.jpg` und
`LastGap/Saves-*.jpg`. Im Protokoll muss „Solo check passed“ stehen.

### Eigenes Heimatdorf

**F5 → Heimatdorf** öffnet das Dorf des aktiven Profils. Beim ersten
Besuch stehen 60 Stein und 20 Holz bereit. Ein freies Feld wählen,
**Mauer bauen** bestätigen und mit der Leertaste die Arbeiter starten.
**Esc** schließt zuerst offene Dialoge. Im Dorf speichert Esc auch
noch ausstehende Aufträge und kehrt zum fokussierten Menüeintrag zurück.
Bei einem Schreibfehler bleibt das Dorf zum erneuten Versuch geöffnet.
Ein unlesbarer Stand wird nicht ersetzt.

Für das Hauptmenü (#1073) im bestehenden `MissionHud` den Aufruf
`() => OpenCampaignHome(view)` als Aktion eines `Control` registrieren.
Der lokale `MissionView` bleibt dabei erhalten. Beispiel in
`SoloMenu.cs` unter `DrawLocalGame`, Einstieg in `CampaignHome.cs`.
Ohne aktives Profil öffnet sich die Profilwahl. Pro Profil liegt ein
Kampagnendorf unter `Solo/<Profil-ID>/campaign.home`. Der eigenständige
Koop-Besuchsstand `home-1.json` hat keine Profilzuordnung und bleibt separat.

Im Mac-Prüfbuild zweimal `-checkLastGap -homeOnly` bei 1280 × 720
ausführen, beim zweiten Start zusätzlich `-verifyHome`. Zwei verschiedene
Logdateien im **selben, anfangs leeren Testordner** verwenden. Der zweite
Lauf beschädigt gezielt das dort erzeugte Testdorf B. Beide Logs müssen
„Campaign home passed“ melden. Bilder liegen in `LastGap/Home-*.jpg`.

### Texte ergänzen

1. Im Ordner `Unity/Assets/Resources/Language/` die UTF-8-Tabellen
   `de.txt` und `en.txt` gemeinsam bearbeiten. Eine Zeile je Aussage.
   Tabulatoren trennen Schlüssel, Kontext, Standardform und optional die
   Einzahl. Zeilen mit `#` sind Kommentare. Schlüssel wie
   `builder.shortage.echo` bleiben bei Textkorrekturen unverändert.
   Für die Übersetzung die Situation und bei Sprüchen die Pointe beschreiben.
   Beim leeren Beutel soll das Echo den Geldmangel verraten.
2. In beiden Sprachen dieselben benannten Parameter und Formate verwenden.
   Ihre Reihenfolge ist frei. Beispiel für die Anzeigezeit
   `Words.T("display.remaining", ("count", seconds))`. Die ganze Zahl 1
   wählt die Einzahl, 0 und 2 die Standardform. Datumswerte wie `{time:G}`
   und Zahlen wie `{seconds:0.0}` erst bei der Ausgabe formatieren.
   Keine Tabulatoren, Zeilenumbrüche oder ungebundenen geschweiften Klammern
   im Text. Spieler- und Speichernamen als Werte übergeben.
3. Fehlende Einträge meldet das Spiel einmal pro Sprache und Schlüssel als `Missing translation`.
   Bei fehlendem Englisch erscheint die deutsche Fassung. Fehlt auch diese,
   bleibt der Schlüssel in eckigen Klammern sichtbar. Fehler vor der
   Übernahme mit dem strengen Katalogtest beheben.
4. Zum Prüfen im Repository-Stamm ausführen. Die Tests laden beide
   Originaltabellen als eingebettete Ressourcen und nutzen für den
   Spielstandtest den lokalen LAN-Port. Andere LAN-Prüfungen vorher beenden.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --filter FullyQualifiedName~Catalog
```

Der unten beschriebene Mac-Prüflauf mit `-checkLastGap` erfasst im Ordner
`LastGap` die Bilder `Ballista.jpg`, `Ballista-EN.jpg` und
`Ballista-Expanded.jpg`. Für den Belastungsfall das Fenster auf 1280 × 720
setzen. Das Feldbuch verwendet dann in der künstlich verlängerten Fassung
eine breite Einzelseite und 125 % Absatzschrift. Die Verlängerung betrifft
nur die Textvorlage, keine eingesetzten Werte. `Tools/check-lan.sh` startet
einen deutschen Gastgeber und einen englischen Gast. Die automatischen
Prüfläufe speichern ihre Testsprachwahl nicht.

### Glossar

| Deutsch | English | Verwendung |
| --- | --- | --- |
| Grimbel, Miefburg | Grimbel, Miefburg | Eigennamen beibehalten |
| Pilzdorf | Mushroom Village | Zweites Dorf im Koop |
| Die letzte Lücke | The last gap | Anzeigename der Karte |
| Feldbuch | Field guide | Hilfe während der Partie |
| Kessel | cauldron | Schutzobjekt |
| Mauer, Stützmauer | wall, retaining wall | Verteidigung, Hangbefestigung |
| Balliste, Wachturm | ballista, watchtower | Ausbau, Gebäude |
| Graben | trench | Bauwerkzeug |
| Gastgeber, Gast | host, guest | Rollen in der Anzeige |

Karten-IDs, Rollen für Berechtigungen, Speicherpfade und Tastenbelegungen
bleiben sprachunabhängig. Koop-Meldungen verwenden gemeinsame Ereigniscodes.
Jeder Teilnehmer löst sie lokal auf. Alte deutsche Meldungen werden beim
Lesen zugeordnet. Ein manuell „Automatisch“ genannter Stand bleibt unter
diesem Namen erhalten, da der Speichergrund die automatische Sicherung kennzeichnet.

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

Vor dem ersten Öffnen die privaten Lieferungen #813 und #815 im regulären
Projekt bereitstellen. Auf dem Build-Mac genügen die folgenden Befehle.

```sh
python3 Tools/prepare_ground.py
python3 Tools/prepare_ground.py --check
```

Auf einem anderen Rechner beim ersten Befehl mit `--kit` den Ordner
`terrain-813-2dad438c` und mit `--delivery` den Ordner mit `GTD` und
`TerrainReader.app` angeben. Das Skript prüft SHA-256 und installiert das
lokale Unity-Archiv 0.2.0-v5.813.gdec16da.2dad438c, VoxelLab.Content und
die Karte L5 flat. Diese Eingaben liegen außerhalb von Git. Bei abweichenden
Prüfsummen bricht das Skript ab. Der zweite Befehl prüft die installierten
Dateien ohne Zugriff auf die Lieferordner.

In Unity Hub den Ordner `Unity/` mit Editor 6000.3.21f1 öffnen. Beim ersten
Start die Paketauflösung und den Import abwarten. Die Szene
`Assets/Scenes/SampleScene.unity` enthält Kamera, Licht und ein globales
Volume der URP-Vorlage. Die Universal Render Pipeline ist auf 17.3.0 festgelegt.
Unity liest VoxelNexus über den relativen Archivpfad im Paketmanifest.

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

Die Mission startet in der SampleScene mit angehaltener Uhr. Das Feldbuch
unten links öffnet die Hilfe. Q/E dreht die Kamera, das Mausrad zoomt, G
schaltet das Raster um. Das Zahnrad oben rechts öffnet die Optionen für
Raster und Wege. Bei aktiven Wegen sieht man Fußweg und Kletterroute. Weiß
zeigt den erwarteten Fußweg bei einer verfügbaren Bauvorschau.

- 1 wählt den Graben. Mit gedrückter linker Maustaste über freie Felder ziehen.
  Am fertigen seitlichen Seeanschluss fließt im Einzelspiel Wasser
  schrittweise in tiefer liegende Abschnitte und Senken. Diagonaler Kontakt
  reicht nicht. Waten kostet zusätzliche Zeit. Über 30 cm Tiefe sperrt
  das Wasser den Weg auch für Kletterer.
- 2 wählt die Mauer für die Lücke, 3 die Balliste für den Wachturm.
  Beide benötigen jeweils den ganzen Startvorrat von 6 Stein und 2 Holz.
- Ziel und Kosten prüfen und den Bau unten bestätigen. Rechtsklick oder
  Escape verwirft die Vorschau. Die geschätzte Bauzeit berücksichtigt den
  Anmarsch und die aktuell geplanten Arbeiten. Eine Umplanung kann sie ändern.
- Tab und Umschalt+Tab wählen Gebäude in beiden Richtungen. Strg+1 bis 9
  belegt einen Platz, dieselbe Kombination am selben Gebäude löst ihn.
  Alt+Ziffer ruft das Ziel auf. Die Zuordnung gilt lokal pro Rolle und
  Spielvariante für den jeweiligen Bauplatz. Sie bleibt beim Ausbau erhalten.
- Im Einzelspiel und im LAN öffnet **Weitere Erdarbeiten** die Werkzeuge Abtragen,
  Aufschütten, Erdwall, Rampe, Planieren und Glätten. Wie beim Graben
  Felder anklicken oder mit Richtungswechseln ziehen, dann bestätigen.
  Das Ufer ist erreichbar, der See und feste Bauplätze bleiben geschützt.
  Ein Grabenfeld liefert 27 Erdzellen. Abtragen und Aufschütten ändern
  die Höhe um 25 cm (9 Zellen), ein Erdwall kostet 18. Die Rampe führt
  von West nach Ost über die Ebene. Planieren setzt die Ebene auf 1,50 m.
  Glätten bezieht Nachbarhöhen ein. Die Vorschau zeigt Zu- und Abgänge
  sowie die reine Arbeitszeit für einen Goblin. Nur fertiger Aushub ist
  verfügbar. Abbruch erhält fertige Abschnitte und löst den Rest der
  Reservierung. Im Heimatdorf gelten weiterhin die bisherigen Regeln.
- Der automatische Playerlauf mit `-checkLastGap` prüft auch den Übergang
  über die Kachelgrenze bei (14,7), das Ufer und Abbrüche (`G7 PASS`).
  Nach Graben, Erdwall, Rampe, Uferdurchstich und Planieren vergleicht
  er für alle 352 Felder die Auswahl, die Trefferhöhe und die Wegkosten
  vor und nach einem Kamerawechsel. Pro Schritt prüft er zusätzlich, ob
  die Karte nach dem Laden dieselben Bytes und Wegkosten liefert.
  Im Protokoll stehen fünf `T5`-Zeilen und am Ende `PlaytestCheck passed`.
  Die [frühere Vergleichsprobe](Tests/Ground/README.md) beschreibt den
  getrennten Test für Reparatur und Speichern.

### Geländespielstände im Einzelspiel (G12)

Mit aktivem Profil in „Die letzte Lücke“ pausieren, mit **F5 → Spiel speichern**
sichern und über **F9** den Stand auswählen und laden. Unter **Sicherungen**
bleiben frühere Zeitpunkte derselben Partie erhalten. Bei einem Ladefehler
bleibt die aktuelle Partie erhalten. Eine ältere gültige Sicherung kann
über die Liste gewählt werden.

Für die Sichtprüfung **Wege** einblenden. Bei jedem der folgenden Punkte
speichern, weiterspielen, laden und mit denselben Aufträgen bis zum Ende
beider Wellen fortsetzen. Pegel, Material, Wege, Einheiten, Baufortschritt
und Kessel sollen zum selben Spielzeitpunkt übereinstimmen.

1. Den trockenen Knick (14,7) → (14,8) → (13,8) ausheben. Beim Graben
   auf (15,8) kurz vor Abschluss pausieren. Erst nach Abschluss fließt Wasser.
2. Während sich die Arme füllen, erneut sichern. Der Pegel steigt nach
   dem Fortsetzen weiter. Nach etwa 21 Spielsekunden einen Erdwall auf
   (15,8) errichten.
3. Direkt nach Fertigstellung des Walls sichern. Das abgetrennte Wasser
   bleibt erhalten. Der Zulauf beginnt beim Laden nicht erneut.
4. In einer frischen Partie eine Stützmauer von (14,6) nach (13,6) bauen.
   Mitten im Bau sichern. Die Stütze trägt erst nach Abschluss. Auch
   mehrmaliges Laden und Abbrechen darf keine zusätzlichen Vorräte erzeugen.
   Ein Neustart stellt den ursprünglichen Boden und Wasserstand wieder her.

Neue Solo-Sicherungen enthalten neben `game.json` die gemeinsam geprüfte
Datei `ground.bin` (L5, Version 1). Die neun Bodenhöhen je Feld stehen
bereits im Wasserstand. Die zweite Datei ergänzt Füllschichten, Bestände,
Reservierungen und den Zeitrest des Players. Die Karte im Format 3 enthält
auch die letzten Kantenflüsse und den Ruhezustand des Wassers. Format 2
bleibt lesbar. Ältere integrierte Solostände ohne Zusatzdatei und Aufträge
mit noch offenem Glätten rekonstruieren die ursprüngliche Planung aus dem
Befehlsverlauf. Das kann bei langen Partien länger dauern. Die getrennte
V5-Probe, klassische Karten ohne Wasser, LAN und Kampagne behalten ihre
eigenen Speicherwege. Ältere Programmversionen können neue Stände nicht lesen.

Den lokalen Mac-Player wie unten bauen und im Repository-Stamm ausführen.
Die Prüfung verwendet ein eigenes Verzeichnis. Sie vergleicht jeden Takt
bei simulierten 30 und 60 Bildern pro Sekunde, prüft zusätzlich Abbruch,
beschädigte Daten und Neustart und meldet bei Erfolg `G12 PASS`.

```sh
mkdir -p artifacts
out=$(mktemp -d "$PWD/artifacts/G12-XXXXXX")
"Unity/Builds/Grimbel.app/Contents/MacOS/Grimbel Tower Defence" \
  -checkLastGap -earthSavesOnly -screen-fullscreen 0 -screen-width 1440 \
  -screen-height 900 -logFile "$out/player.log" && grep 'G12 PASS' "$out/player.log"
```

### Bauvorschau im Einzelspiel (G11)

**Graben** wählen und den Verlauf ziehen. Mit − und + an der Werkbank
die Breite (1–3 m) und die Tiefe (25–100 cm) einstellen. Bei zwei Metern
kommt die zweite Reihe in positiver Achsenrichtung hinzu. Bei drei Metern
liegt der Strich in der Mitte. **Planieren** verwendet eine gemeinsame
Zielhöhe. Die Stellschritte entsprechen jeweils einer Schicht von 25 cm.
Die bisherigen 27 Erdzellen pro Grabenfeld gelten für 75 cm Tiefe.

Schraffuren unterscheiden Abtrag und Auftrag. Die Tafel trennt freie
Vorräte, Reservierungen und Bedarf. Eine markierte Stützkante benötigt
eine fertige Mauer. Die Wellenlinie zeigt erwartetes Wasser, das Kreuz
eine betroffene Baustelle. Durchgezogene Linien zeigen die bisherigen
Angriffswege, gestrichelte die Prognose. Auch die Wege der Arbeiter
zur Baustelle und zurück sind eingezeichnet. Das Feldbuch erklärt die
Wassertiefen unter **Gelände**. Erst die Bestätigung erteilt den Auftrag.
Rechtsklick oder Esc verwirft den Entwurf bei geschlossenem Buch.

Die Simulation rechnet ohne weitere Eingriffe bis 21 Spielsekunden nach
dem Zulauf oder dem letzten fertigen Teilstück. Bei einem früheren Ende
gilt die angezeigte Zeit. Der Planungshorizont für die Arbeit beträgt
60 Sekunden. Eine unvollständige Ausführung ist entsprechend markiert.
Änderungen an Auswahl, Befehlen oder Spieltakt verwerfen alte Ergebnisse.
Für eine ruhige Ansicht bei laufender Partie mit der Leertaste pausieren.

Zum Vergleich den trockenen Knick aus G9 bauen, (15,8) markieren und
25 cm mit 75 cm vergleichen. Erst bei der tieferen dieser beiden Varianten
liegt die Sohle unter dem See. Der Mac-Prüfplayer mit
`-checkLastGap -surveyOnly` speichert in `LastGap/` neben der Protokolldatei
die Bilder `G11-before.jpg`, `G11-preview.jpg`, `G11-after.jpg` und
`G11-book.jpg`. Für 1280 × 720 und 1920 × 1080 separate Protokollordner
verwenden. Bei Erfolg steht `G11 PASS` mit Vergleichstakten im Protokoll.

### Wege am Wasser im Einzelspiel (G10)

Im Menü „Wege“ einschalten. Auf der folgenden G9-Strecke vor dem Dammbau
warten, bis der Graben nahezu voll ist. Erst wird der Umweg schneller,
dann kann der Damm durch verdrängtes Wasser die Abkürzung ganz sperren.
Nach dem Öffnen des Ablaufs wird sie wieder begehbar und bei weiter
sinkendem Pegel auch wieder schneller. Bei Gleichstand bleibt ein
begonnener Schritt erhalten. Goblins arbeiten von einem erreichbaren
Nachbarfeld aus. Beim Durchstich bleibt die verbundene Senke vorsorglich
aus dem Rückweg zur Werkstatt ausgeschlossen. Bei fehlendem Zugang bleiben
Fortschritt und Material erhalten. Nach anderer erreichbarer Arbeit setzen
die Goblins den Abschnitt gemäß Priorität fort.

Testwerte in `MissionRules.Wading` für alle drei Einheitentypen. Maßgeblich
ist die tiefste der vier Proben zwischen zwei Feldmitten, einschließlich
beider Mitten. Unter 500 µm kostet der unsichtbare Film nichts. Bis 15 cm
einschließlich kommen 10 Wegpunkte hinzu, bis 30 cm einschließlich 30.
Das entspricht einem bzw. drei ebenen Straßenfeldern. Der normale Graben
mit rund 29 cm bleibt watbar. Zum Vergleich sperren 10/20 cm als Schwellen
denselben Graben. Die Werte in `Shallow` und `Limit` stehen in µm.
`ShallowCost` und `DeepCost` verändern die Zeit unabhängig von der Sperre.

Eine Einheit auf einem neu gesperrten Feld darf ihre eigene Feldhälfte
zum begehbaren Nachbarufer verlassen. Wer erst eintreten wollte, plant
vom letzten bestätigten Feld um. Ohne Ausgang bleibt die Einheit vor Ort.
Nach 100 durchgehend blockierten Takten (10 Sekunden, `RetreatTicks`)
brechen Angreifer ab. Rückkehrer laufen zum Eingang oder warten sichtbar
auf einen freien Rückweg. Die nächste Welle kann beginnen. Beim endgültigen
Missionsende stoppt wie bisher die Spielzeit, auch für Rückkehrer.

`WadingTests` prüft beide Grenzwerte und die gesperrten Wege.
`SurfaceWaterTests` vergleicht den Graben bei 30 und 60 Bildern/s.
Die Karte ohne G9 und der Koop-Frostversuch behalten ihre eigenen Regeln.

### Wasser im Einzelspiel (G9)

1. Auf „Die letzte Lücke“ den Graben von (14,7) über (14,8) nach
   (13,8) ausheben. Der Knick neben dem See bleibt trocken.
2. (15,8) ausheben. Erst der fertige Durchstich speist beide Arme.
   Leertaste hält auch die Pegel an. Mit Q/E die Kachelgrenze bei z=8
   prüfen. Zwischen den Wasserflächen darf keine Lücke zu sehen sein.
3. Auf (15,8) einen Erdwall errichten. Die Krone soll nach dem Abfließen
   trocken sein, in der abgetrennten Senke steht weiter Wasser.
4. Den Graben bis (14,6) erweitern. Unter der Feldmitte liegt ein
   Testablauf, der ab einer Bodenhöhe von 75 cm offen ist. Der Pegel
   sinkt. Eine andere, geschlossene Vertiefung verteilt Wasser nur um.

Der See hält für den Vergleich mit G6 einen konstanten Spiegel von
1,04 m. Es gibt keine Annahme über sein Gesamtvolumen. Auf der Ebene
(1,50 m) ergibt ein drei Schichten tiefer Graben bei Ruhe etwa 29 cm
Wassertiefe. Die bestätigten 3 × 3 Bodenproben je Feld tragen jeweils
eine Wassersäule. Aufschütten hebt sie zunächst an. Ohne Gefälle zum
Auslass oder zum See bleibt ihre Menge auf der Karte. Wetter, Koop
und tiefenabhängige Wegkosten gehören nicht zu diesem Versuch.

Pro 100 ms rechnet `SurfaceWater` viermal mit jeweils demselben
Ausgangsstand für alle Seiten eines Teilschritts. Je gemeinsamer Seite
fließt höchstens ein Viertel der über der Schwelle verfügbaren
Pegeldifferenz und maximal 10 mm je Teilschritt. Der Ablauf entnimmt
höchstens 10 mm pro Teilschritt. Die Einheit ist 1 µm über 1/9 m².
Filme unter 0,5 mm bleiben in der Bilanz, sind aber unsichtbar.
Der Spielkern speichert Mengen, Bodenprofile und Flüsse im Kartenformat 3.
Die bisherige Vergleichskarte verwendet weiter Format 1.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --filter FullyQualifiedName~SurfaceWaterTests --logger "console;verbosity=detailed"
```

Die Ausgabe zeigt an Bauabschlüssen und alle 25 Takte die Summen für
Zufluss, Rücklauf und Ablauf sowie die Pegel der mittleren Bodenproben.
Die beiden Zahlen in Klammern geben den Durchfluss über die Kanten
in Richtung +X und +Z an. Negative Werte bedeuten Gegenrichtung.
Der Mac-Prüflauf `-checkLastGap` schreibt vier Bilder mit Präfix
`G9-` und bei Erfolg `G9 PASS` ins Protokoll.

### Böschungen und Stützmauern im Einzelspiel (G8)

**Weitere Erdarbeiten → Stützmauer** wählen. Vom künftigen hohen Feld
auf das direkt benachbarte tiefe Feld ziehen und bestätigen. Die Reihenfolge
bestimmt, welche Seite die Mauer stützt. Ein Stück belegt die gemeinsame
Kante. Der Bau hat einen eigenen Auftrag im Bereich Gebäude. Einstecken,
Anmarsch und Teilbau tragen noch keine Last. Bei „Stütze fehlt“ können die
Goblins an anderen erreichbaren Abschnitten weiterarbeiten. Bei „Zu steil“
zuerst abflachen oder die Planung ändern. Geschützte Felder bleiben gesperrt.

**Veränderbare Spieltestwerte** in `Unity/Assets/Simulation/Slopes.cs`.
Die reguläre Mission verwendet die mittlere, auf 25 cm gerundete Höhe
der neun Säulen eines Meterfelds wie die Wegfindung. Geprüft werden die
vier direkten Nachbarn, auch über Kachelgrenzen. Die Grenzen gelten für
die Feldhöhen, nicht für einzelne Dreiecke oder die ⅓-m-Säulen der V5-Probe.

| Material der hohen Seite | ohne Stütze | mit fertiger Stütze |
| --- | ---: | ---: |
| Erde oder gemischte Schichten | 75 cm (36,9°) | 150 cm |
| durchgehend Füllung über dem Fußpunkt | 150 cm (56,3°) | 225 cm |

Gleichheit ist zulässig. Natürlich steilere Kanten dürfen erhalten bleiben.
Ein Mauerstück kostet 2 Stein und 30 Arbeitstakte zuzüglich Anmarsch.
Es konkurriert um den Startvorrat mit Wehrmauer und Balliste.
**Füllung** hebt ein Feld um 50 cm und verbraucht 18 der 36 separaten
Startzellen (`MissionEarth.cs`). Beim Abtragen wird das gewonnene Material
sortenrein gutgeschrieben. Ein dünner Deckbelag verstärkt die Erde darunter
nicht. Bei Abbruch bleiben bereits verbaute Materialien verbraucht.

**Stützenverlust.** Beim fertigen Auftrag ist „Stütze abreißen“ erst nach
Entlastung möglich. Der Simulationsfall `DamageSupport` lässt unter Last
einen Mauerrest stehen. Er hält die bestehende Böschung bis zur Abflachung
oder bis zum fertigen Ersatz. Es gibt keinen automatischen Erdrutsch,
keine Rückerstattung und derzeit keinen Angriff, der diesen Schaden auslöst.
Die .NET-Tests `SlopeTests` prüfen diese Regel. `-checkLastGap` protokolliert
den Vergleich beider Bauweisen bei Fertigstellung und zur ersten Welle
mit `G8 narrow=` und prüft die Materialrückgabe.

### Aufträge steuern

Mit den Pfeilen durch die Aufträge blättern. Vorrang, Pause, Weiter und
Abbruch gelten jeweils für den gewählten Auftrag einschließlich aller
Grabenfelder. Ein dringender Auftrag kann reservierte, noch unverbaute
Vorräte übernehmen. Fehlende Materialien können den Wechsel verhindern.
Die Leertaste startet, pausiert und setzt fort. Im Koop steuert der Gastgeber die Zeit. Beide Wellen überstehen, um zu gewinnen.
R fordert die Bestätigung für den Neustart an. Für den Vergleich aus #758 einmal nur
die Mauer schließen und einmal nur die Balliste bauen.

Automatischer Editorvergleich bei geschlossenem Projekt mit Grafikgerät
und der oben gesetzten Unity-Variablen.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" \
  -executeMethod MissionCheck.Run -logFile "$PWD/Unity/mission.log"
grep 'MissionCheck passed' Unity/mission.log
```

Der Test spielt beide Varianten mit 30 und 60 simulierten Bildern pro
Sekunde ab, vergleicht jeden Schritt mit dem Spielkern und speichert
Kamerabilder unter `Unity/artifacts/760/`.

### Gemeinsame Testpakete für macOS und Windows x64

Auf dem Mac werden Python ab 3.12, Git LFS mit lokal ausgecheckten
Spieldateien, das .NET SDK und Unity einschließlich Windows Build Support
(Mono) wie unten beschrieben benötigt. Bei einem anderen Editorpfad
`UNITY` exportieren. Im Repository-Stamm eine positive Buildnummer angeben,
für einen neuen Teststand eine neue Nummer wählen.

```sh
python3 Tools/playtest_packages.py 42
```

Der Befehl nimmt den aktuellen **Commit** (`HEAD`). Lokale Änderungen am
Spiel bleiben außen vor. Die großen Dateien müssen zu seinen LFS-Prüfsummen
passen. Nur in der Kopie wird die Standalone-Buildnummer gesetzt. Der Ablauf
führt Restore mit Paketbindung, .NET-Build und alle Simulationstests aus,
prüft die Testergebnisse und startet den unten beschriebenen Unity-Ablauf.
Die Spielversion kommt aus den Unity-Projekteinstellungen. Version, Nummer
und Commit-Kürzel bilden die gemeinsame Kennung.

Nur bei Exitcode 0 den zuletzt als **Geprüfte Testpakete** ausgegebenen
Ordner `artifacts/playtest-…/packages/` verwenden. Darin liegen

- je eine ZIP-Datei für Windows x64 und macOS, jeweils mit `manifest.json`
  (Kennung, Version, Buildnummer, vollständiger Commit und Plattform),
- `SHA256SUMS` für `shasum -a 256 -c SHA256SUMS` im Paketordner und
- `report.json` mit gemeinsamem Prüfergebnis, Test- und Dateizahlen.

Beide ZIPs werden getrennt in leere Ordner entpackt und Datei für Datei
mit der Buildausgabe verglichen. Unity-Diagnoseordner mit der Endung
`_DoNotShip` bleiben draußen. Geprüft werden außerdem die Pflichtdateien,
die Spielversion in den Unity-Daten und bei der Mac-App die Bundle-Version,
das Ausführungsrecht und die Signatur. Das prüft keinen Spielstart und
keine Freigabe durch Gatekeeper. Die Windows-EXE zeigt in ihren
Dateieigenschaften gegebenenfalls die Editorversion.

Jeder Aufruf erzeugt ein neues Arbeitsverzeichnis. Bei einem Fehler gibt
es für diesen Lauf keinen fertigen Paketordner. Die .NET-Ergebnisse unter
`source/tests/` und die Unity-Protokolle unter
`source/artifacts/Windows-x64-…/` bleiben zur Fehlersuche erhalten.
Eine Wiederholung mit gleicher Nummer und gleichem Commit hat dieselbe
Kennung. Die ZIP-Prüfsummen können sich durch Unity-Builddaten und
Zeitstempel unterscheiden. Für eine Prüfung der Fehlerfälle ohne Unity
`python3 -B Tools/test_playtest_packages.py -v` ausführen.

### Geprüfte Testpakete im Mac-Ordner „Downloads“ ablegen

Nach dem Build den ausgegebenen Paketordner einsetzen. Der erste Aufruf
prüft beide ZIPs, ihre Manifeste, den Bericht und die Prüfsummen lokal.
Der zweite wiederholt die Prüfung und legt eine Kopie an.

```sh
pakete=artifacts/playtest-1b7iqiab/packages
python3 -B Tools/playtest_transfer.py "$pakete"
python3 -B Tools/playtest_transfer.py "$pakete" --downloads
```

Im Finder **Downloads → Grimbel** öffnen und den ausgegebenen Ordner
wählen. Sein Name enthält die Buildkennung und die ersten zwölf Zeichen
der Prüfsumme von `report.json`. So bleiben verschiedene Läufe mit
derselben Buildnummer getrennt. Das passende ZIP endet auf `-macOS.zip`
oder `-Windows-x64.zip`. Daneben liegen `report.json` und `SHA256SUMS`.

Erst nach erfolgreichem SHA-256-Vergleich aller vier Dateien wird der
Ordner sichtbar. Eine erneute Ablage prüft eine vorhandene Kopie und
bricht bei Abweichungen ab. Die Originale bleiben unverändert.
Es werden keine Pakete hochgeladen.

### Windows-x64-Spieltest auf dem Mac

Für Unity 6000.3.21f1 im [Unity Hub](https://docs.unity.com/en-us/hub)
unter **Installs → Zahnrad am Editor → Add modules → Windows Build
Support (Mono) → Install** das Spielermodul hinzufügen. Die
Standalone-Einstellung für das Skript-Backend muss auf Mono stehen.
Nach „C# bauen und testen“ im Repository-Stamm ausführen. Für einen
anderen Installationspfad vorher `UNITY` wie oben setzen und exportieren.

```sh
dotnet test DotNet/Grimbel.slnx -c Release --no-build --filter FullyQualifiedName~ScenarioTests
bash Tools/windows-playtest.sh
```

Fehlen der x64-Spieler, die UnityPlayer.dll oder die Mono-Laufzeit im
Modul, endet das Skript vor dem Editorstart mit Code 2.
Sonst gibt es den Pfad einer neuen Projektkopie unter
`artifacts/Windows-x64-…` aus. Nur dort wechselt Unity das aktive Ziel.
Beide Builds verwenden `ProjectCheck`, die SampleScene und `GRIMBEL_PLAYTEST`.

1. `-buildTarget win64 -executeMethod PlaytestBuild.Windows` erzeugt
   `Builds/Windows-x64/Grimbel.exe`. Die EXE mit `Grimbel_Data`,
   `UnityPlayer.dll`, `MonoBleedingEdge`, `D3D12`, `UnityCrashHandler64.exe`
   und allen weiteren Abhängigkeiten zusammenhalten. Der Diagnoseordner
   `*_BurstDebugInformation_DoNotShip` bleibt auf dem Build-Mac. In `windows.log`
   erscheint „Windows playtest built“ erst nach erfolgreichem BuildReport
   ohne Fehler und Prüfung der zentralen Spielerdateien.
2. Anschließend baut `-buildTarget osxuniversal -executeMethod MacPlaytest.Run`
   die Mac-App in derselben Kopie unter `Builds/Grimbel.app`. In `mac.log`
   muss „MacPlaytest built“ stehen. Beide Protokolle liegen im Stamm der Kopie.

Der Start auf Windows wird separat in W4 geprüft.

### Lokaler Mac-Spieltest

Bei geschlossenem Projekt nach den .NET-Tests mit Unity 6000.3.21f1
und dem oben gesetzten `UNITY` aus dem Repository-Stamm bauen.
Die Ausgabe unter `Unity/Builds/Grimbel.app` ist für den lokalen Test.
Ein erneuter Build ersetzt diese Ausgabe.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" \
  -executeMethod MacPlaytest.Run -logFile "$PWD/Unity/mac-build.log"
```

**Zwei Runden spielen.** Öffne Grimbel.app im Finder. In der Planung
steht die Uhr. Wähle Mauer → Mauer bauen oder Balliste → Balliste
bauen. Starte mit der Leertaste. Beobachte die beiden Arbeiter und die
über „Wege“ zugeschalteten Routen bis zum Ergebnis. Wähle „Neustart“ und bestätige. Die Uhr sollte
wieder bei 45 Sekunden stehen, der Kessel bei 3/3, der Vorrat bei
6 Stein und 2 Holz. Die Auftragsliste sollte leer und die Lücke offen
sein. Spiele jetzt die andere Variante. Ein Start ohne Auftrag dient
als zusätzliche Kontrolle für eine Niederlage.

Erst nach beiden Runden besprechen

- Warum haben die Goblins ihren ersten Auftrag gewählt?
- Wann hat sich welcher Weg geändert oder blieb gleich? Woran war das erkennbar?
- Was hat dich zu einem zweiten Versuch motiviert oder davon abgehalten?
  Was wolltest du anders machen?

**Automatischer Vergleich.** Nur mit `-checkLastGap` spielt die App
Mauer, Balliste und die Kontrolle ohne Auftrag selbständig durch.
Der Test braucht ein Grafikgerät. Lass das Fenster unverändert und
benutze währenddessen keine Spielsteuerung. Die Spielzeit läuft mit
einem Simulationsschritt pro Bild. Die gemessenen Sekunden sind Spielzeit.

```sh
APP="$PWD/Unity/Builds/Grimbel.app"
EXE=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$APP/Contents/Info.plist")
"$APP/Contents/MacOS/$EXE" -checkLastGap -screen-fullscreen 0 \
  -screen-width 1440 -screen-height 900 -logFile "$PWD/Unity/Builds/playtest.log" &&
  grep 'PlaytestCheck passed' Unity/Builds/playtest.log
```

Erwartet werden Exitcode 0, die Bestätigung im Log und neun Bilder in
`Unity/Builds/LastGap/`. Die Mauer lenkt Fußgänger erst nach Fertigstellung
um. Der Kletterer kommt durch. Mit Balliste bleibt der kurze Weg offen.
Am Ende bleiben 2/3 bzw. 3/3 Kesselpunkte, ohne Auftrag 0/3.
Nach jedem Ergebnis prüft die App den Neustart gegen den ersten Spielstand.

### Erdarbeiten im LAN-Koop (G13)

In „Die letzte Lücke“ startet jedes Dorf mit 36 Einheiten Füllmaterial.
Bei einem gemeinsamen Dorf teilen sich beide diesen Vorrat. **Füllung**
kostet 18 pro Feld. Ein Abbruch vor Arbeitsbeginn gibt die Reservierung frei.
Beide Seiten brauchen die neue LAN-Version. Ältere LAN-Spielstände (Format 1)
bleiben auf der Festplatte, lassen sich aber nicht in Format 2 laden.

Mit beiden Lagerarten prüfen. Der Gastgeber gräbt von (14,7) über (14,8)
nach (13,8). Nach Fertigstellung pausieren und auf beiden Seiten gleichzeitig
bei (15,8) graben. Ein Auftrag wird angenommen, der andere mit Begründung
abgelehnt. Nach Fertigstellung erhält das zuständige Dorf einmal 27 Erde.
Beim Zufluss pausieren, speichern und laden. Der Gast verbindet sich mit
**F8** erneut. Pegel, Wege und Baustellen müssen bei gleichem Spielstand
übereinstimmen. Der automatische Vergleich startet zwei lokale Mac-Player
und legt die Bilder und Zustandsprotokolle im ausgegebenen Ordner ab.

```sh
bash Tools/check-lan.sh "$PWD/Unity/Builds/Grimbel.app" --earth
```

### LAN-Partie speichern und laden

Im Netzwerkspiel speichert der Gastgeber mit **F5**, einem Namen (bis zu
24 Zeichen) und **Enter**. Auch bei gleichem Namen entsteht ein eigener
Stand. Mit **F9** und den Pfeiltasten einen Stand wählen, mit **Enter** für
beide laden. **Esc** bricht ab. Die Befehle stehen auch am Zahnrad.
Beim Laden geht der ungesicherte Fortschritt der laufenden Partie verloren.

Nach einem Neustart im Netzwerkmenü **Partie fortsetzen** wählen.
Pro Partie ist der letzte gültige Stand markiert. **Ältere Spielstände**
zeigt die einzelnen Sicherungen der gewählten Partie. Tab oder Pfeiltasten
bewegen den Fokus, Enter wählt die Zeile oder betätigt eine Schaltfläche.
**Zur Lobby** übernimmt Karte, Regeln und Dörfer. Mit Esc zurückgehen.
Beschädigte, inkompatible oder nicht zuordenbare Stände lassen sich nicht
öffnen. Vor dem Start wird der gewählte Stand erneut geprüft.

Der ursprüngliche Gastgeber öffnet die Lobby. Der Gast wählt unter
**Spiel beitreten** die reservierte Partie und meldet sich mit dem
zugeordneten Profil an. Erst nach erneuter Bereitschaft des Gastes
kann der Gastgeber mit **Partie fortsetzen** die Spielzeit weiterlaufen
lassen. Ein vorhandener KI-Mitspieler ersetzt keinen fehlenden Gast.
Nur mit vertrauten Teilnehmern im LAN spielen. Beide benötigen einen
Build mit der Fortsetzungslobby.

Beim ersten Beitritt oder Öffnen einer Lobby entsteht unter
`Application.persistentDataPath` das persönliche `LanProfile.key`. Diese
private Datei vertraulich behandeln und nicht mit Spielständen weitergeben.
Name und IP-Adresse dürfen sich ändern. Die Verbindungsdetails in der Lobby
zeigen die eigene kurze Profilkennung zum Abgleichen. Bei Verbindungsverlust
bleibt der Gastplatz der laufenden Partie reserviert.

Nach Verlust des Gastprofils zuerst mit dem neuen Profil eine passende Partie
beim bisherigen Gastgeber starten. Beim Laden über F9 beide Profilkennungen
vergleichen. **Esc** bricht den Wechsel ab. **Tab** wählt „Neu zuordnen und
laden“, **Enter** bestätigt. Damit gilt das neue Profil für alle Stände dieser
Partie, auch ältere manuelle Sicherungen. Der ursprüngliche Inhaber bleibt
gespeichert. Andere Partien behalten ihre bisherige Zuordnung. Der Gastgeber
bleibt an sein eigenes Profil gebunden.

Den gesamten Partieordner aufbewahren. `guest.binding` enthält die gültige
Gastzuordnung, `victory.credit` hält die beteiligten Profile beim ersten Sieg
fest. Erneutes Laden vergibt keinen weiteren persönlichen Abschluss. Stände
ohne prüfbare Profilzuordnung, auch aus früheren Builds, werden übersprungen
und bleiben unverändert.

Unter `Application.persistentDataPath/Lan` hat jede Partie einen eigenen
Ordner. Fünf automatische Stände rotieren getrennt von den benannten.
Die Uhr zählt nur laufende Spielzeit. Gesichert wird alle fünf Minuten,
am Wellenende und beim geordneten Verlassen. Bleibt ein Schreibversuch
erfolglos, Speicherplatz und Schreibzugriff prüfen und erneut sichern.
F9 überspringt beschädigte oder unpassende Dateien. Die alten Einzeldateien
`last-gap-lan*.json` bleiben unberührt und werden nicht importiert.

Der automatische Vergleich verwendet einen eigenen Speicherort neben
den Prüflogs. Alle anderen LAN-Testfenster vorher schließen.

```sh
bash Tools/check-lan.sh "$PWD/Unity/Builds/Grimbel.app" --saves
```

Der erste Durchgang speichert bei laufender Welle und unfertiger Mauer
und spielt weiter. Nach Ende beider Prozesse lädt der zweite Durchgang
genau den benannten Stand. `LAN restart passed` erfordert identische
Protokolle von Gastgeber und Gast für die Schritte 460 bis 520 in beiden
Durchgängen. Mit `--continue` anstelle von `--saves` verwendet der zweite
Durchgang die Spielstandauswahl und LAN-Suche, prüft die erneute Bereitschaft
und vergleicht die manuelle Sicherung anschließend bytegenau per SHA-256.
Mit `--profiles` anstelle von `--saves` folgen zwei weitere
Durchgänge mit neuem Gastprofil. Der erste prüft Abbruch und Bestätigung,
der zweite lädt denselben alten Stand ohne erneute Rückfrage. Ohne Option
läuft die bisherige LAN-Prüfung. Die Testprofile im Ausgabeordner sind
getrennt vom persönlichen Profil. Keine Schlüsseldateien weitergeben.

### Lokaler Koop-Test mit zwei Fenstern

Nach dem Mac-Build im Repository-Stamm ausführen. Für einen abweichenden
Buildpfad das App-Verzeichnis als erstes Argument angeben.

```sh
bash Tools/coop.sh
```

Die beiden Prozesse laufen auf demselben Mac. Der Gastgeber
(`-coopHost`) hört nur auf 127.0.0.1, Port 24762. Der Gast
(`-coopGuest`) verbindet sich automatisch. Nur ein Paar gleichzeitig
starten. Der Test setzt einen vertrauenswürdigen lokalen Rechner voraus.
Ein normaler Start ohne Rollenargument bleibt ein Einzelspiel.

1. In beiden Fenstern auf „verbunden“ warten. Vor dem Start in beiden
   „Mauer bauen“ wählen. Der Gastgeber nimmt den ersten eingetroffenen
   Auftrag an. Beide sehen denselben Urheber, eine Ablehnung und einmal
   6 Stein und 2 Holz reserviert. Noch die Balliste versuchen. Dafür fehlt
   das Material. Nur der Urheber kann seinen Auftrag ändern oder abbrechen.
2. Beim Gastgeber mit der Leertaste starten. Während des Baus F5 drücken.
   Beim Gast trennt F8 die Verbindung kurz. Die Uhr läuft beim Gastgeber
   weiter. Nach der Rückkehr sollen beide Fenster denselben Baufortschritt,
   Vorrat und Weg zeigen. Getrennte Eingaben werden nicht nachgesendet.
3. Nach Mauerschluss geht Türkis am Turm vorbei, Gold weiter durch die
   Lücke. F9 beim Gastgeber lädt für beide den unfertigen Bau. Der kurze
   Weg ist wieder offen, bis die Mauer erneut fertig ist. Es fallen keine
   weiteren Kosten an. R beim Gastgeber beginnt eine neue Partie.

F5 ersetzt den lokalen Koop-Spielstand `last-gap-coop.json` im
Unity-Speicherverzeichnis. F9 verwirft den Fortschritt seit dem Speichern.
Für die automatische Wiederholung ohne Spielereingaben und mit separatem
Testspielstand beide Fenster erst schließen, dann ausführen

```sh
bash Tools/coop.sh "$PWD/Unity/Builds/Grimbel.app" --check
```

Beide Prozesse müssen mit „CoopCheck passed“ enden. Im ausgegebenen
Verzeichnis stehen host.log und guest.log, Bilder und SHA-256-Vergleiche
von Simulation, Auftragsansicht und vollständigen Wegen beider Gegnertypen.
Die Prüfdateien synchronisieren nur die Prüfpunkte. Die Spielstände laufen
über die lokale TCP-Verbindung.

### Wettertest im lokalen Koop

Für den begrenzten Versuch auf „Die letzte Lücke“ beide anderen Koop-Fenster
schließen. Das fertige Grabenfeld in der Mauerlücke ist mit Wasser gefüllt.
Die beiden Arbeiter haben ab Schritt 23 denselben Auftrag am Westufer.
Die Einheit der ersten Welle hat für diesen Versuch erhöhte Lebenspunkte.
Bauaufträge und Wetterfolge sind fest vorgegeben.

```sh
bash Tools/coop.sh "$PWD/Unity/Builds/Grimbel.app" --weather
```

In beiden Fenstern „Wege“ einschalten. Beim Gastgeber mit der Leertaste von Halt zu Halt
gehen. Vor jedem Weiterschalten denselben Schritt in beiden Fenstern
abwarten. Gold zeigt den gemeinsamen Weg der Arbeitsgoblins, Türkis den
des Angreifers.

1. Schritt 25 zeigt den Umweg. Bei 26 öffnet Frost die Abkürzung für beide.
2. Bei 50 stehen die Arbeiter auf dem Eis. F5 ersetzt nur den Wetterspielstand
   `last-gap-weather-51.json`. Mit der Leertaste zu 51 gehen. Der Angreifer
   nimmt wieder den Umweg. **Testannahme** für das einzelne Feld ist, dass
   Einheiten auf dem Eis ihren Weg ans Ufer fortsetzen dürfen. Wer den
   Einstieg erst begonnen hat, muss vom letzten bestätigten Feld umplanen.
3. Mit F9 zurück zu Schritt 50 laden und wieder bis 85 weitergehen. In beiden
   Fenstern müssen dieselben Wege erscheinen und der Auftrag muss Fortschritt
   zeigen. R startet nach Bestätigung neu.

Für den automatisierten Vergleich mit und ohne Laden nacheinander ausführen

```sh
bash Tools/coop.sh "$PWD/Unity/Builds/Grimbel.app" --check-weather
bash Tools/coop.sh "$PWD/Unity/Builds/Grimbel.app" --check-weather-enemy
```

Der zweite Lauf verschiebt das Tauen auf Schritt 61, wenn der Angreifer
auf dem Eis steht. Beide Läufe vergleichen acht Haltepunkte je Durchgang.
Der zweite Durchgang lädt vor Frost und vor dem Tauen. Bilder, Spielstand,
Prüfsummen und Protokolle liegen im jeweils ausgegebenen Testverzeichnis.

### Heimatdorf mit Besuch

Nach dem Mac-Build beide Fenster im Projektstamm starten. Andere lokale
Koop-Fenster vorher schließen, da sie denselben Port nutzen.

```sh
bash Tools/coop.sh Unity/Builds/Grimbel.app --visit
```

1. Im Fenster **Gastgeber** mit „Graben“ freie Felder markieren und den Bau bestätigen.
   „Mauer“ wählen, auf ein weiteres freies Feld klicken und bestätigen. Auch außerhalb
   der Missionslücke ist Platz für Mauern. Die Balliste gehört auf den
   Wachturm. Die Leertaste startet die Arbeiter. Der Dorfvorrat reicht
   für zehn kostenpflichtige Bauabschnitte. Gräben kosten nur Arbeitszeit.
2. Mit **H** das Dorf sichern und „Die letzte Lücke“ starten. Der Gast
   kann das pausierte Dorf weiter ansehen. In der Mission die Lücke per
   Mauer schließen und die Leertaste drücken. Nach dem Sieg mit **H**
   zurückkehren. Die Mauer aus der Mission bleibt dort. Das Dorf behält
   seine eigenen Arbeiten und erhält für diese Mission genau ein Siegel,
   auch nach einem weiteren Sieg. Vorzeitige Rückkehr beendet die Mission
   ohne Belohnung.
3. **F5** speichert das Dorf in `home-1.json` im Unity-Speicherverzeichnis.
   **F9** verwirft Änderungen seit der letzten Sicherung. Beim Start lädt
   der Gastgeber den letzten Stand. Vor dem Schließen neue Arbeiten mit
   F5 sichern. Missionsstart und Rückkehr speichern automatisch.
4. Im Gastfenster mit **Q/E** drehen, per Mausrad zoomen und mit **F8**
   neu verbinden. Weitere Bauten des Gastgebers erscheinen in beiden
   Fenstern. Der Gast sieht das Dorf ohne Bauaktionen.

Für den automatisierten Vergleich `--check-visit` statt `--visit`
verwenden. Der Prüflauf nutzt einen eigenen Speicherort neben den beiden
Protokollen. Beide Spieler vergleichen ihre Zustände nach abgelehntem
Gastauftrag, Bauabschluss, zweimaligem Sieg, Laden, Wiederverbindung
und weiterem Bau. Die Bilder und Prüfsummen liegen im ausgegebenen
`coop.*`-Ordner.

### A2-Werkbank

Die sechs Rahmen werden aus `Resources/A2/Atlas.png` mit neun Bereichen
gezeichnet. `WorkshopArt.cs` enthält die Ausschnitte und Randbreiten in
Quellpixeln aus #896. Nur der Baumeister stammt aus der bisherigen
A2-Vorlage `Workshop.png`. Gold markiert das gewählte Werkzeug, die
mintgrüne Kontur den Tastaturfokus. Ein Kreuz mit Grund sperrt einen
Platz für Maus und Ziffer. Das Zahnrad bietet im Gelände und für den
Koop-Gastgeber auch Sichern und Laden an.

Die beiden statischen Schriftschnitte stammen aus
[google/fonts, Lora](https://github.com/google/fonts/tree/main/ofl/lora)
und [Nunito](https://github.com/google/fonts/tree/main/ofl/nunito).
Mit fontTools wurde je die Achse `wght=700` festgesetzt. Der von Lora
abgeleitete Schnitt heißt wegen des reservierten Namens Grimbel Serif.
Die beiden Lizenztexte liegen neben den Schriften in `Resources/A2/`.

`-checkLastGap` prüft im Mac-Prüfbuild zusätzlich die Werkbank mit
simulierten Zeigerzuständen und Tastencodes. Die Tests speisen Tastendruck
und Modifikatoren in dieselben Abfragen wie die Player-Eingabe ein.
Sie speichern Bilder neben dem Protokoll im Unterordner `LastGap`.
Die physische Tastatur und die Beurteilung der Lesbarkeit bleiben Teil
der Nutzerprüfung.

### Separates Kartenwerkzeug

Im Editor, Entwicklungsbuild und lokalen Mac-Prüfbuild schaltet F3 die
Diagnose für das eigene Fenster um. F2 und F4 wechseln im normalen Spiel
keine Variante. Nur im expliziten Einzelvergleich mit dem Startargument
`-compareLastGap` gilt die folgende Bedienung.

F2 verlässt die Mission und verwirft den Lauf. Erneut F2 startet eine
frische Mission. Die Modellvergleiche P und M sind aus dem Kartenwerkzeug
erreichbar. Mit Q/E drehen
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

## Grimbel-Modelle und Bewegungen

In der Kartenansicht von SampleScene öffnet **M** die Modellbühne. **M**
führt zur Karte zurück. **Tab** wechselt zwischen Übersicht, Arbeit,
Gegnern und Turm. Mit **Q/E** drehen, mit **T** zwischen Hammer und
Schaufel wechseln, mit **Leertaste** die Balliste aufsetzen oder abnehmen.
**Links/Rechts** zeigt nacheinander Arbeit, Stehen, Gehen, Rennen,
Treffer, Fallen und Klettern. Die Clips laufen zur Begutachtung in
Schleifen. Der Gehzyklus bewegt die Figur auf der Bühne auf der Stelle.

Die 16 Spielmodelle liegen unter `Unity/Assets/Resources/Grimbel`.
`Showcase` ist der Sockel für die Vorschau. Die Figuren teilen sich
das geprüfte Skelett und die Texturen des Piloten. `GrimbelActor.Sample`
erwartet die Aktion und ihren Fortschritt von 0 bis 1. Die Simulation
bestimmt Position und Zeitpunkt. Für die Balliste am Anschluss `Upgrade`
die lokale Skalierung auf eins setzen, da der Turm den Maßstab vorgibt.

Mit geschlossenem Unity-Projekt und einem Grafikgerät führt dieser Befehl
die Import-, Material-, Bewegungs- und Anschlussprüfungen aus. Vergleichsbilder
entstehen in `Unity/artifacts/759/`.

```sh
"$UNITY" -batchmode -quit -projectPath "$PWD/Unity" \
  -executeMethod KitCheck.Run -logFile "$PWD/Unity/kit.log"
grep 'KitCheck passed' Unity/kit.log
```

Nur für die Neugenerierung mit Blender 5.3 aus dem Repository-Stamm
die folgenden Schritte ausführen. Die ersten beiden Befehle überschreiben
die entsprechenden FBX-Dateien. Danach in Unity **Grimbel → Rebuild model
prefabs** aufrufen und KitCheck erneut ausführen. Der dritte Befehl rendert
den Blender-Vergleich. Kein Zugang zur Tripo-API erforderlich.

```sh
BLENDER=/Applications/Blender.app/Contents/MacOS/Blender
"$BLENDER" -b --factory-startup --disable-autoexec --python-exit-code 1 \
  -P Tools/GrimbelSet/models.py -- Unity/Assets/Kit/Models
"$BLENDER" -b --factory-startup --disable-autoexec --python-exit-code 1 \
  -P Tools/GrimbelSet/motion.py -- Unity/Assets/Kit/Models
"$BLENDER" -b --factory-startup --disable-autoexec --python-exit-code 1 \
  -P Tools/GrimbelSet/compare.py -- Unity/Assets Unity/artifacts/759/Blender.jpg
```

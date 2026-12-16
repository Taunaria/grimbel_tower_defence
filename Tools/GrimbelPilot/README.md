# Grimbel-Pilot · GTD #752

Kostenfreie Vorbereitung für #757 nach GTD #150 v4, #151 v3 und #152 v3.
Die PNGs bleiben in CTF. Die drei Einzelbilder aus #752 unverändert in
`Tools/GrimbelPilot/references/` ablegen. Das Verzeichnis ist lokal ignoriert.
`offline.py` kontrolliert die SHA-256-Werte der Bilder im tatsächlichen Plan.

## Größenblatt und Bildauswahl

G ist der Abstand von der Stiefelsohle bis zur Kapuze. Als Testwert gilt
1 G = 1 Blender-Einheit. Rasterweite und endgültiger Weltmaßstab bleiben offen.
Alle drei Einzelbilder zeigen das ganze Motiv auf ruhigem Grund. Perspektive
und Bildfüllung unterscheiden sich. Die Maße kommen daher aus #152.

| Motiv und Quelle | Sollmaß | Auswertung und Vorgaben für die Modellprüfung |
| --- | --- | --- |
| Worker · #1547 · GTD-Goblin-Referenz-01.png | 1 G hoch | Geeignet. Breite Ohren, rote Kapuze, gelbe Schultern, Flicken und große Stiefel. Hände frei und abgesetzt in leichter A-Pose. Finger, Achseln, Schürze und Beine auf Verklebungen prüfen. Werkzeug separat. Zweite Instanz über Kapuze und Flicken unterscheiden. |
| Watchtower · #1548 · GTD-Wachturm-Referenz-01.png | 4 G hoch | Geeignet. Schiefes Pilzdach mit hellen Flecken und Eisenklammern, Laterne, Banner, Leiter und vier Steinfüße erhalten. Offene Plattform und Sicht auf den Arbeitsplatz aus vier Richtungen prüfen. Stand am Hang kontrollieren. |
| Wall · #1549 · GTD-Mauer-Referenz-01.png | 1,2 G hoch × 2,4 G lang | Als Form- und Farbvorlage geeignet. Sockel, rotes Ersatzbrett, Querholz und Beschläge erhalten. Schleife nach vorn versetzen, gemeinsam genutzte Pfosten an den Stößen nur einmal setzen. Gerade Anschlüsse bei X = ±1,2 G. Drei Instanzen bei X = 0 / 2,4 / 4,8 G müssen auch am Hang bündig schließen. |

#1550 · GTD-Spielszene-Referenz-01.png liefert die gemeinsamen Licht- und
Farbwerte. Die Mauer in der späteren Karte quer zum kurzen Weg ausrichten.
Die Szene dient nur zum Vergleich. Rückseiten bleiben in den Vorlagen offen.
Spätere Kontrolle bei 1080p, 40° abwärts und 45° Drehung, Tag und Dämmerung.
Goblin in 64 / 40 / 24 Pixel Höhe vergleichen. Bei 40 px müssen Tätigkeit,
Richtung und Team, bei 24 px Umriss und Bewegungsrichtung erkennbar bleiben.

| Haut | Kapuze, Dach, Reparatur | Stoff, Licht | Holz | Eisen | Stein | Kesseleffekt |
| --- | --- | --- | --- | --- | --- | --- |
| #95A345 | #AD4432 | #DBA139 | #915831 | #43434A | #737980 | #C2E340 |

## Kostenplan in API-Credits

#752 verbraucht 0. Die folgenden Beträge sind Schätzungen für #757 nach #151.
Die lokale Preistabelle im Skill stammt vom 16.07.2026. Vor jedem späteren
Auftrag Preise und verfügbares Guthaben der Entwickler-API neu prüfen.
Studio-Guthaben ist getrennt. Keine automatische Aufladung.

| Stufe | Beispiel #151 | Mit vorhandenen Bildern |
| --- | ---: | ---: |
| Referenzen, bei Bedarf 3 × 10 | 30 | 0 |
| Erster Versuch je Motiv, 3 × (30 Standardtextur + 10 Smart Low-poly) | 120 | 120 |
| Nur bei Befund weitere 2 + 2 + 1 Versuche zu 40 | 200 | 200 |
| Rig Check über native Task-ID, erst nach Sichtprüfung | 0 | 0 |
| Ein Biped-Rig nach erfolgreichem Check | 25 | 25 |
| Idle, Walk, Run, je 10 | 30 | 30 |
| Optional einmal Smart-Retopologie v2.0 | 30 | 30 |
| Optional bis zu drei erweiterte Konvertierungen zu 10 | 30 | 30 |
| Gesamt | 465 | 435 |
| Abstand zur harten Grenze 500 | 35 | 65 |

Nur die erste Modellrunde ist im Manifest enthalten. H3.1 mit Standardtextur,
PBR und Smart Low-poly, 5.000 Flächen als Testlimit. Je Motiv folgen Warten
und Download. Der Offline-Lauf plant diese Schritte ausschließlich.
Die 465 sind eine konservative Kalkulation. Die separate Retopologie ist
eine Alternative bei einem Versuch ohne Smart Low-poly. Retopologie und
Clipübertragung sind experimentell, vor einer Serie einzeln abzusichern.
Lokale Korrekturen und Konvertierungen zuerst versuchen. Geometrie, Pivot und
Maßstab vor dem Rig abschließen. Animierte Modelle unverändert übernehmen.

Bei späteren Läufen alle Versuche einschließlich verworfener Ergebnisse
mit Task-ID, Parametern, Original und tatsächlichem Verbrauch erfassen.
Verfügbarer Rest = 500 − bisher verbraucht − noch reserviert. Unbekannte
Preise, ungeklärte Buchungen oder zu wenig Rest stoppen den nächsten Auftrag.
Dafür den neuen Plan auf den Rest begrenzen und seinen Hash erneut prüfen.
Der Manifestdeckel gilt pro Lauf. Der Skill führt kein gemeinsames Konto über
unabhängige Läufe. Bei Abbruch das Journal abgleichen und fortsetzen.
Die weiteren 2.500 Credits aus #151 bleiben der getrennten Produktion nach
positiver Pilotabnahme vorbehalten.

## Reproduktion auf dem Mac

Ab Repository-Stamm mit Python 3.14.0, Tripo Asset Pipeline 0.9.2 und
Blender 5.3.1 (6dba84d904e6). Kein Konto oder API-Schlüssel erforderlich.

```sh
cd Tools/GrimbelPilot
SKILL="$HOME/.codex/plugins/cache/tripo-asset-pipeline/tripo-asset-pipeline/0.9.2/skills/tripo-asset-pipeline"
python3 -B -m unittest -v test_offline
python3 -B offline.py "$SKILL/scripts/tripo_asset.py"
BLENDER=/Applications/Blender.app/Contents/MacOS/Blender
"$BLENDER" -b -t 2 --factory-startup --disable-autoexec --python-exit-code 1 --python blender_check.py -- --self-test
```

Der lokale Plan und der Dry-Run müssen denselben Hash und 120 Credits
ergeben. Referenzhash am angegebenen Checkout unter
`/Volumes/Unity/source/grimbel_tower_defence` mit Laufverzeichnis `pilot-first`
ist `b99ebc15ed5e0c903c76fe581ba2f5269dcf00cde83c9cfa3bd10d7285997b48`.
Absolute Bildpfade gehen in den Plan ein. Nach einem Umzug erneut abgleichen.
`--spent` und `--reserved` simulieren Vorverbrauch und offene Reservierungen
(jeweils 0 im ersten Plan). Der Prüfer gibt keine Ausführungsflags weiter.

Blender erzeugt zwei temporäre Testmeshes mit eingebetteter Textur, exportiert
GLB und importiert in eine leere Szene. Erwartet werden Exitcode 0,
`GTD_QA` mit leeren Fehler- und Differenzlisten sowie `GTD_NEGATIVE_OK`
nach absichtlich eingebauten Fehlern. Eine lokale USD-Warnung zur
Cache-Zeilengröße trat auch beim Versionsaufruf auf.

Später für ein statisches Modell aus #757 den Selbsttest ersetzen, zum Beispiel

```sh
"$BLENDER" -b -t 2 --factory-startup --disable-autoexec --python-exit-code 1 --python blender_check.py -- --kind Wall --source /pfad/Wall.glb
```

Mit `--reimport /pfad/Wall.fbx` die tatsächlich exportierte Datei statt
des temporären GLB vergleichen. FBX mit zugehörigen Texturen in einem
Arbeitsverzeichnis prüfen. `--kind Worker|Watchtower|Wall`, `--unit` in
Blender-Einheiten pro G. `--require` je bekanntem Mesh-Namen wiederholen.
Namen erst aus dem gesichteten Bestand übernehmen.

`GTD_QA` vergleicht Hierarchie, Mesh-Namen, Dreiecke, verwendete Materialien,
verknüpfte Bildnamen und Auflösungen, UV-Lagen und Weltgrenzen. Prüft aktive
UVs auf ungültige oder kollabierte Flächen, Flächenausrichtung an gemeinsamen
Kanten und Vorzeichen des Volumens bei geschlossenem Mesh. Prüfkopie verbindet
deckungsgleiche Nahtpunkte. Ein Wurzelobjekt am Ursprung, Boden bei Z = 0,
Toleranz 0,001 G für Positionen und Anschlussmaße, 2 % für die Höhe.
Abweichungen führen zu einem Fehler und erfordern einen Vergleich. Auch
Umbenennungen können anschlagen. Fehlende Details innerhalb eines einzigen
Meshes, einzelne invertierte Teilkörper, Farbtreue, verdeckte Flächen und
die Lage des Drehpunkts unter den Füßen bleiben Sichtprüfungen in #757.

# Grimbel im LAN · Jürgen und Alex

Spielt den Ablauf zweimal auf zwei echten Geräten im selben privaten Netz.
Lasst das LAN verbunden. Ihr braucht weder Steam noch Internet. Ändert keine
Routereinstellungen und gebt keine Ports frei.

| Runde | Gastgeber | Gast |
| --- | --- | --- |
| A | Jürgen am Mac | Alex unter Windows |
| B | Alex unter Windows | Jürgen am Mac |

## Vor der ersten Runde

Nehmt die vollständig entpackten Testpakete **Grimbel-0.1.0-95501-963701b8d988**.
Jürgen öffnet **Grimbel.app** aus dem macOS-Paket in Downloads/Grimbel.
Alex öffnet **Grimbel.exe** aus dem Windows-x64-W4-Paket nach dem Einzeltest.
**Pruefen.cmd** startet nur die Einzelprüfung. Schließt andere Spielfenster.

## In jeder Runde

1. **Finden.** **N** öffnet „Netzwerkspiel“, falls ihr noch im Einzelspiel seid.
   Der Gastgeber wählt **Spiel bereitstellen**.
   Der Gast wählt **Spiel beitreten** und beim gefundenen Spiel **Beitreten**.
   Beide sehen in der Lobby „Die letzte Lücke“ und „Team Blau 2/2“.
   Bleibt die Liste trotz freiem Platz leer, ist die Suche fehlgeschlagen.
   Lasst die Lobby offen. Probiert den Adressweg aus Schritt 5 und
   macht bei Schritt 2 weiter.
2. **Start freigeben.** Der Gast wählt **Bereit**, **Zurücknehmen**, **Bereit**.
   Beide sehen den Wechsel. Nur während der Gast bereit ist, kann der
   Gastgeber **Spiel starten** wählen. Startet jetzt. Die Uhr steht zunächst.
3. **Zusammen bauen.** Beide wählen mit **2** die Mauer und bestätigen unten
   möglichst gleichzeitig. Erwartet genau einen Auftrag. Die gemeinsamen
   6 Stein und 2 Holz sind einmal reserviert, frei bleiben 0 und 0.
   „Feld belegt“ beim zweiten Auftrag ist hier richtig.
   Der Gastgeber startet mit der **Leertaste**. Vergleicht den Bau und den
   ersten Angriff. Sobald „Welle 2/2“ erscheint, pausiert der Gastgeber mit
   der Leertaste. Mauer, Vorräte, Welle und Kesselpunkte müssen übereinstimmen.
4. **Verbindung unterbrechen.** Der Gast schließt offene Menüs und drückt
   **F8** (ggf. **Fn + F8**). Der Gastgeber sieht den Verbindungsverlust,
   die Partie bleibt stehen. Der Gast wählt **Erneut verbinden**. Beide
   sehen wieder denselben Stand wie vor der Trennung, ohne zweite Abbuchung.
5. **Aussteigen und direkt beitreten.** Der Gast wählt am Zahnrad
   **Partie verlassen**. Der Gastgeber wählt am Verbindungsbildschirm
   **Partie verlassen**, dann **Spiel bereitstellen**. Unter
   **Verbindungsdetails** nennt er dem Gast die lokale IPv4-Adresse des
   gemeinsamen Netzes. Der Gast wählt **Spiel beitreten → Adresse eingeben**,
   gibt diese Adresse ein und wählt **Beitreten**. Die neue Lobby zeigt
   wieder beide Spieler. Der Gast muss erneut **Bereit** wählen. Der
   Gastgeber startet zur Kontrolle. Verlasst die Partie wie zuvor.
6. **Versionskonflikt.** Nur mit einer bereits verfügbaren, nachweislich
   inkompatiblen Spielversion versuchen. Der Gastgeber öffnet mit Build
   95501 eine neue Lobby. Der Gast tritt mit der anderen Version per Adresse
   bei. Erwartet „Andere Spielversion. Startet beide dieselbe Version.“
   Ein gemeinsamer Start muss gesperrt bleiben. Eine andere Paketnummer
   allein garantiert keinen Konflikt. Fehlt die Vergleichsversion, bleibt
   dieser Schritt **Nicht geprüft**. Danach wieder beide mit 95501 spielen.

Nach A wechselt ihr die Rollen und beginnt B bei Schritt 1.

## Rückmeldung zu #958

Je Runde genügt **Bestanden**, **Fehlgeschlagen** oder **Nicht geprüft**.
Bei einer Abweichung gilt **Fehlgeschlagen**, bei unvollständiger Prüfung
ohne bekannten Fehler **Nicht geprüft**. Ein kurzer Fehlerhinweis ist
freiwillig. Ihr müsst keine Dateien oder technischen Daten liefern.

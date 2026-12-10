using Scheduling.Timeline;

namespace Scheduling.Locales;

// Deutsch (de): its own class, so that an app that uses only some languages carries only theirs.
internal static class GermanWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("de", "Deutsch",
        "Sonntag|Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag", "So|Mo|Di|Mi|Do|Fr|Sa",
        "Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember", "Jan|Feb|Mär|Apr|Mai|Jun|Jul|Aug|Sep|Okt|Nov|Dez",
        DayOfWeek.Monday, true,
        """
        Ressource
        {0} Zeile|{0} Zeilen
        {0} von {1} Zeile|{0} von {1} Zeilen
        Woche ab {0}
        KW
        Q
        Jetzt
        Beginnt {0}
        Endet {0}
        {0} Std. Arbeit
        Meilenstein
        {0} % erledigt
        Frist
        überschritten um
        nicht erfüllt
        Wiederholt sich: {0}
        Eigener Kalender: {0}
        Priorität {0}
        Ziehen, um den Fortschritt zu setzen
        {0} Std.
        {0} Min.
        {0} Tag|{0} Tage
        Nicht vor {0}
        Fixieren am {0}
        Beginnt {0}, gleiches Ende
        Endet {0}
        Teil {0} beginnt {1}
        Neuer Termin · {0}
        Auf einen anderen Termin ziehen, damit er auf diesen wartet (linke Hälfte: sein Beginn; rechte Hälfte: sein Ende)
        Auf einen anderen Termin ziehen, um ihn an den Beginn dieses Termins zu binden
        Neuer Name
        Ergäbe eine Schleife
        Schon verknüpft
        Vom Beginn: auf die Beginn- oder Ende-Hälfte eines Termins ziehen
        Vom Ende: auf die Beginn- oder Ende-Hälfte eines Termins ziehen
        Ende zu Beginn
        Beginn zu Beginn
        Ende zu Ende
        Beginn zu Ende
        Sichtbare Zeit: Links und Rechts verschieben, Umschalt weiter, + und - zoomen
        wartet auf {0}, {1} warten darauf
        Mit {0} weiteren Ressource
        Mit {0} weiteren Ressourcen
        aufwandsgesteuert
        Aufwandsgesteuert
        in {0} Teilen
        Puffer
        Fixiert
        Bricht die Verknüpfung mit „{0}“ um {1}
        Auf dem kritischen Pfad
        Puffer {0}
        Überschneidet sich mit einem anderen Termin dieser Ressource
        Beginn nicht früher als
        Beginn nicht später als
        Ende nicht früher als
        Ende nicht später als
        Muss beginnen am
        Muss enden am
        So spät wie möglich
        So früh wie möglich
        Ressourcen-Zeitleiste
        Ressourcen-Zeitleiste. Einen Termin anklicken, dann verschieben ihn die Pfeiltasten, mit Umschalt weiter, + und - ändern seine Arbeit, Komma und Punkt den Fortschritt, [ und ] gehen zu den Nachbarn, L und dann Enter verknüpft ihn, F2 benennt ihn um, Entf löscht ihn. Strg+Klick oder Umschalt+Ziehen wählt mehrere; Strg+C, Strg+X und Strg+V kopieren, schneiden aus und fügen ein. Auf freier Fläche ziehen legt einen Termin an, Alt+Klick einen Meilenstein.
        Ressourcen-Zeitleiste, schreibgeschützt. Einen Termin anklicken, um ihn auszuwählen; [ und ] gehen zu den Nachbarn, Enter holt ihn ins Bild.
        Ressourcen
        Ziehen, um die Tabelle zu verbreitern
        Ziehen, um die Spalte zu verbreitern
        Sortieren nach {0}
        Tabelle auf die erste Spalte einklappen
        Alle Spalten der Tabelle zeigen
        Gebuchte Stunden
        Termine
        Übersicht
        {0} seiner Termine überschneiden sich
        Bis zu {0} Termine überschneiden sich hier; sie liegen in {0} Spuren
        {0} Std. gebucht von {1} Std. verfügbar im Bild
        Histogramm (H)
        Gebuchte Zeit gegen Kapazität unter dieser Zeile (H)
        Einklappen
        Ausklappen
        {0} einklappen
        {0} ausklappen
        {0}, Gruppe
        (keine)
        Pausen
        {0} Tage pro Woche
        „{0}“ kann seine Regel nicht mehr halten ({1}): Vorgänger schieben ihn später.
        Regel entfernen
        „{0}“ verliert seine Datumsregel und folgt seinen Verknüpfungen.
        Am Datum fixieren
        „{0}“ bleibt am {1}; die Verknüpfung, die ihn schiebt, ist gebrochen und gestrichelt.
        „{0}“ ist fixiert, daher ist „{1}“, das auf „{2}“ wartet, um {3} Std. Arbeit gebrochen.
        Verknüpfung lösen
        „{0}“ wartet nicht mehr auf „{1}“.
        „{0}“ überschneidet sich jetzt mit {1} auf {2}.
        einem anderen Termin
        „{0}“
        {0} ausgleichen
        Was sich auf {0} überschneidet, wird verschoben, bis nichts mehr kollidiert.
        Abbrechen
        Die Änderung wird zurückgenommen; sonst ändert sich nichts.
        Abgebrochen: {0}
        „{0} → {1}“ gelöst und „{1} → {2}“ verknüpft
        Würde „{0}“ auf „{1}“ warten, entstünde eine Schleife: {2}.
        „{0} → {1}“ lösen
        Diese Verknüpfung entfällt, „{1}“ wartet nicht mehr auf „{0}“ und „{2}“ wartet auf „{1}“.
        Es wird keine Verknüpfung angelegt.
        Nicht verknüpft: Es wäre eine Schleife entstanden.
        Regeln von „{0}“ geändert
        „{0}“ darf überallhin
        „{0}“ muss {1} bleiben
        „{0}“ ist gesperrt
        „{0}“ kann zeitlich nicht verschoben werden
        „{0}“ bleibt auf {1}
        die Arbeit von „{0}“ ist fest
        der Beginn von „{0}“ ist fest
        „{0}“ würde „{1}“ überschneiden
        nach {0}
        vor {0}
        auf {0}
         oder {0}
        in seiner Arbeitszeit
        Die Zeitleiste ist schreibgeschützt: nichts kann geändert werden.
        Nicht erlaubt: {0}.
        {0}: 1 Termin geändert. Engine {1} ms, Darstellung {2} ms.
        {0}: {3} Termine geändert. Engine {1} ms, Darstellung {2} ms.
        Einen Balken ziehen verschiebt ihn (hoch und runter wechselt die Ressource), seine Kanten ziehen ändert Beginn oder Arbeit, auf freier Fläche ziehen legt einen Termin an.
        Wischen zum Blättern. Einen Balken antippen zeigt seine Griffe, halten verschiebt ihn; auf freier Fläche halten legt einen Termin an.
        „{0}“ kann nicht auf sich selbst warten.
        „{0}“ wartet schon auf „{1}“.
        Nicht verknüpft: „{0}“ würde mit dem Warten auf „{1}“ eine Schleife bilden ({2}).
        Verknüpft ({0}): „{1}“ wartet auf „{2}“{3}
        „{0}“ wartet auf „{1}“, {2}
        ohne Verzögerung
        Gelöst: „{0}“ wartet nicht mehr auf „{1}“ (Strg+Z stellt die Verknüpfung wieder her)
        Verknüpfen ab „{0}“: zum Termin gehen, der darauf warten soll ([ ] oder Pfeiltasten), dann Enter. Esc bricht ab.
        Verknüpfen ab „{0}“: zum Termin gehen, der darauf warten soll, dann Enter.
        Enter lässt „{0}“ auf „{1}“ warten; Esc bricht ab.
        Erst zu einem anderen Termin gehen: „{0}“ kann nicht auf sich selbst warten.
        Verknüpfung gewählt ({0}): „{1}“ wartet auf „{2}“{3}
        .
        . Entf löscht sie.
        . Entf löscht sie, Enter bearbeitet sie.
        {0} Termine gewählt. Einen ziehen oder die Pfeiltasten verschieben alle; Entf löscht sie; Strg+C kopiert sie.
        „{0}“ gewählt.
        „{0}“ gewählt. Pfeiltasten verschieben ihn, + und - ändern seine Arbeit, [ und ] gehen zu den Nachbarn, F2 benennt ihn um.
        Nichts gewählt.
        Erst einen Termin wählen: Strg+A wählt alle Termine seiner Ressource.
        Der Rahmen hat keinen Termin berührt.
        {0} Termine verschoben
        {0} Termine gelöscht (Strg+Z holt sie zurück)
        Erst Termine zum Kopieren wählen.
        „{0}“ kopiert: Strg+V fügt ihn unter dem Zeiger ein.
        {0} Termine und {1} Verknüpfungen zwischen ihnen kopiert: Strg+V fügt sie unter dem Zeiger ein.
        {0} Termin ausgeschnitten: Strg+V fügt ihn unter dem Zeiger ein.
        {0} Termine ausgeschnitten: Strg+V fügt sie unter dem Zeiger ein.
        Nichts einzufügen: Strg+C kopiert die gewählten Termine.
        1 Termin{0} auf {1} eingefügt (ein Strg+Z nimmt ihn weg)
        {2} Termine{0} auf {1} eingefügt (ein Strg+Z nimmt sie weg)
         und 1 Verknüpfung
         und {0} Verknüpfungen
        „{0}“ ist zu {1} % erledigt
        „{0}“ bearbeitet
        „{0}“ ist auch auf {1}
        „{0}“ ist nicht mehr auf {1}
        „{0}“ belegt {1} % von {2}
        „{0}“: {1}
        „{0}“ ist aufwandsgesteuert
        „{0}“ hat eine feste Dauer
        „{0}“ am {1} geteilt
        „{0}“ ist wieder ein Stück
        „{0}“: {1} Std. davor, {2} Std. danach
        „{0}“ hat Priorität {1}
        Mit diesen Optionen gibt es nichts auszugleichen
        Ausgeglichen: {0} verschoben; das Projekt endet {1} (vorher {2})
        , {0} geteilt
        „{0}“ ist schon auf {1}
        „{0}“ auf {1} verschoben
        Zwei Teile von „{0}“ verbunden
        Teil {0} von „{1}“ verschoben
        {0} hinzugefügt
        {0} in {1} umbenannt
        {0} hat {1} Termin: erst verschieben oder sagen, wohin er kommt.
        {0} hat {1} Termine: erst verschieben oder sagen, wohin sie kommen.
        {0} entfernt
        Histogramm von {0} gezeigt (H in seiner Zeile blendet es aus).
        Histogramm von {0} ausgeblendet.
        Alle Histogramme gezeigt.
        Alle Histogramme ausgeblendet.
        Zeilen in ihrer eigenen Reihenfolge.
        Zeilen nach {0} sortiert, aufsteigend.
        Zeilen nach {0} sortiert, absteigend.
        {0} eingeklappt: {1} Zeilen. Letztes Einklappen {2} ms.
        {0} ausgeklappt: {1} Zeilen. Letztes Ausklappen {2} ms.
        {0} eingeklappt. Letztes Einklappen {1} ms.
        {0} ausgeklappt. Letztes Ausklappen {1} ms.
        Auswahl: Termine antippen, um sie hinzuzufügen oder herauszunehmen; zum Beenden auf freie Fläche tippen.
        „{0}“ ziehen: Er wird dort fixiert, wo du ihn ablegst.
        „{0}“ ziehen: Der ganze Termin bewegt sich, alle Teile.
        Der Host hat das Verschieben gestoppt.
        Der Host hat die Größenänderung gestoppt.
        {0} – {1} auf {2} gewählt.
        Heute ({0}) liegt außerhalb des gültigen Bereichs.
        Heute ({0}) liegt außerhalb dieses Plans.
        Heute, {0}.
        Zeiten werden in {0} gezeigt.
        Kalender geändert, neu geplant
        „{0}“ nach {1} verschoben
        „{0}“ nicht mehr fixiert
        „{0}“ am {1} fixiert (Strg+Z hebt das auf)
        Kalender seiner Ressource
        eigener Kalender
        Frist {0}
        keine Frist
        „{0}“ auf {1} Std. Arbeit gesetzt
        „{0}“ auf {1} Std. Arbeit geändert
        „{0}“ beginnt {1}, {2} Std. Arbeit
        Meilenstein „{0}“ auf {1} angelegt, {2} (F2 benennt ihn um)
        „{0}“ auf {1} angelegt, {2}, {3} Std. (F2 benennt ihn um)
        „{0}“ gelöscht (Strg+Z holt ihn zurück)
        „{0}“ in „{1}“ umbenannt
        „{0}“ umbenennen: Enter übernimmt den neuen Namen, Esc lässt ihn.
        „{0}“ auf {1} gefunden. Pfeiltasten verschieben ihn, + und - ändern seine Arbeit.
        Kein Termin enthält „{0}“ im Namen.
        Nichts überschneidet sich: nichts auszugleichen
        {0} sich überschneidende Termine ausgeglichen, {1} verschoben; das Projekt endet {2} (vorher {3})
        „{0}“ rückgängig gemacht
        „{0}“ wiederhergestellt
        Keine Verknüpfung angelegt.
        „{0}“ kann nicht früher beginnen: Er steht am Projektbeginn.
        „{0}“ kann nicht früher beginnen: Er wartet auf „{1}“.
        „{0}“ nach {1} verschieben
        die Arbeit von „{0}“ ändern
        den Beginn von „{0}“ verschieben
        einen Termin auf {0} anlegen
        „{0}“ löschen
        „{0}“ auf „{1}“ warten lassen
        die Verknüpfung von „{0}“ zu „{1}“ lösen
        den Fortschritt von „{0}“ ändern
        „{0}“ umbenennen
        Hier einen Meilenstein anlegen
        Hier einfügen
        Mehrere wählen
        Umbenennen
        Bearbeiten…
        Beim nächsten Ablegen fixieren
        Fixierung lösen
        Als Nächstes den ganzen Termin bewegen
        Kopieren
        Ausschneiden
        Löschen
        Termin
        Beginn
        Ende
        Arbeit (Std.)
        Erledigt (%)
        Plan
        Der Plan als Bild
        Der Plan als Bild, Teil {0} von {1}
        Neuer Termin
        Seite {0} von {1}
        Ganztägig
        +{0} weiterer|+{0} weitere
        Woche
        Tag
        Monat
        KW {0}
        KW
        {0} bis {1}
        {0} {1}
        {0}.
        Angezeigt: {0}
        „{0}“ beginnt jetzt {1}
        „{0}“ endet jetzt {1}
        „{0}“ endet {1}: Das Ende liegt jetzt am Ende der Arbeitszeit
        „{0}“ ist jetzt ganztägig am {1}
        {0} liegt außerhalb der Daten, die angezeigt werden dürfen
        Termine am {0}
        Schließen
        Keine Termine
        {0} Termin|{0} Termine
        Kalender
        Pfeiltasten wechseln Tag und Uhrzeit, Eingabe fügt hinzu oder öffnet, Bild auf und Bild ab blättern zurück und vor
        Liste
        Heute
        Morgen
        Tag {0} von {1}
        Ab {0}
        Bis {0}
        Pfeil hoch und runter wechseln zwischen Terminen, Eingabe öffnet einen, Bild auf und Bild ab blättern zurück und vor
        Jahr
        {0}: {1}, {2}
        Weniger
        Mehr
        Pfeiltasten wechseln den Tag, Eingabe öffnet ihn, Bild auf und Bild ab wechseln das Jahr
        {0} Tag|{0} Tage
        {0} Woche|{0} Wochen
        Keine Termine passen
        Ein Termin: {0}
        {0} Termin|{0} Termine
        Keine freie Zeit von {0} oder mehr
        Ein freier Zeitraum: {0}
        {0} freier Zeitraum von {1} oder mehr: {2}|{0} freie Zeiträume von {1} oder mehr, der erste {2}
        {0} Std. gebucht von {1} Std. ({2} %)
        Überlastet: {0} (bis zu {1} Tage)
        Niemand ist überlastet
        Keine Konflikte
        {0} Konflikt|{0} Konflikte
        „{0}“ und „{1}“ überschneiden sich bei {2}
        „{0}“ beginnt, bevor „{1}“ es zulässt, um {2}
        „{0}“ endet {1}, nach seiner Frist {2}
        „{0}“ kann seine Datumsregel nicht halten: {1}
        „{0}“ liegt außerhalb der erlaubten Daten
        „{0}“ liegt außerhalb seines erlaubten Bereichs
        {0} Termin auf dem kritischen Pfad; das Projekt endet {1}|{0} Termine auf dem kritischen Pfad; das Projekt endet {1}
        Kein kritischer Pfad
        Nichts geändert
        {0} Termin geändert|{0} Termine geändert
        hinzugefügt
        entfernt
        verschoben von {0}
        endet jetzt {0} (vorher {1})
        verschoben von {0} zu {1}
        umbenannt von „{0}“
        „{0}“ läuft von {1} bis {2}
        Er darf nicht vor {0} beginnen
        Seine Datumsregel: {0}
        Er ist fixiert auf {0}
        Er wartet auf „{0}“ ({1})
        Er beginnt mit dem Projektbeginn
        Er wartet bis {1} auf Arbeitszeit im Kalender von {0}
        Seine {0} Arbeit erstrecken sich über {1}, mit der freien Zeit dazwischen
        Er kann sich um {0} verschieben, bevor sich das Projektende verschiebt
        Er liegt auf dem kritischen Pfad: Jede Verzögerung verschiebt das Projektende
        Er hält {0} auf
        Er hält seine Frist {0} ein
        Er verpasst seine Frist {0} um {1}
        Konflikt: {0}
        {0} % erledigt
        nicht begonnen
        in Arbeit
        erledigt
        verspätet
        gefährdet
        „{0}“ auf {1} verschieben
        „{0}“ an {1} geben
        „{0}“ auf {1} ändern
        „{0}“ für {1} am {2} hinzufügen
        „{0}“ entfernen
        {0} Termin ausgleichen|{0} Termine ausgleichen
        „{0}“ in die freie Zeit am {1} verschieben
        {0} weiterer Termin bewegt sich mit|{0} weitere Termine bewegen sich mit
        löst {0} Konflikt|löst {0} Konflikte
        schafft {0} neuen Konflikt|schafft {0} neue Konflikte
        Nicht möglich: {0}
        der Plan ist schreibgeschützt
        „{0}“ ist gesperrt
        „{0}“ kann zeitlich nicht verschoben werden
        „{0}“ bleibt bei {1}
        die Dauer von „{0}“ ist fest
        die Anwendung erlaubt es nicht
        es läge außerhalb der erlaubten Daten
        es brächte „{0}“ außerhalb seines erlaubten Bereichs
        „{0}“ darf keinen anderen Termin überschneiden
        Es gibt keinen Termin {0}
        Es gibt keine Ressource {0}
        Nichts auszugleichen
        Nichts zu lösen
        Wartet darauf, dass die Person zustimmt
        Angenommen: {0}
        Abgelehnt: {0}
        Es gibt keinen Vorschlag zum Annehmen
        Vorgeschlagen
        Mein Plan
        Als Nächstes
        Beginnt in {0}
        Endet in {0}
        Läuft
        Frei {0}
        Nichts geplant
        Heute nichts mehr
        An diesem Tag nichts
        Freier Tag
        Urlaub
        Wartet auf Antwort
        Genehmigt
        Abgelehnt
        Beginnen
        Erledigt
        „{0}“ begonnen
        „{0}“ erledigt
        „{0}“ zu {1} % erledigt
        Notiz
        Notiz zu „{0}“ gespeichert
        Speichern
        Abbrechen
        Schließen
        Tausch anfragen
        Tausch für „{0}“ angefragt
        Tausch: {0}
        Verstanden
        Gesehen: „{0}“
        Neu
        Verschoben
        Vorher {0}
        Entfällt: „{0}“
        1 Änderung seit deinem letzten Blick
        {0} Änderung seit deinem letzten Blick|{0} Änderungen seit deinem letzten Blick
        Keine Änderungen seit deinem letzten Blick
        Alle als gesehen markieren
        Alle Änderungen gesehen
        Urlaub beantragen
        Grund
        Senden
        Urlaub beantragt: {0}
        {0} verplant
        Vorige Woche
        Nächste Woche
        Voriger Monat
        Nächster Monat
        Agenda
        3 Tage
        Fortschritt
        Von
        Bis
        „{0}“ beginnt in {1}
        Jetzt
        Mit {0}
        Vorbei
        {0}: {1}
        Heute, die Woche und der Monat. Wische über die Wochenleiste, um die Woche zu wechseln; tippe auf einen Termin, um zu sehen, was du tun kannst.
        Nicht erlaubt: „{0}“
        """, dayMonth: "{d}. {m}", dayTick: "{w} {d}.");
}

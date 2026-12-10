using Scheduling.Timeline;

namespace Scheduling.Locales;

// Nederlands (nl): its own class, so that an app that uses only some languages carries only theirs.
internal static class DutchWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("nl", "Nederlands",
        "zondag|maandag|dinsdag|woensdag|donderdag|vrijdag|zaterdag", "zo|ma|di|wo|do|vr|za",
        "januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december", "jan|feb|mrt|apr|mei|jun|jul|aug|sep|okt|nov|dec",
        DayOfWeek.Monday, true,
        """
        Middel
        {0} rij|{0} rijen
        {0} van {1} rij|{0} van {1} rijen
        Week van {0}
        W
        K
        Nu
        Begint {0}
        Eindigt {0}
        {0} u werk
        Mijlpaal
        {0}% klaar
        Uiterste datum
        overschreden met
        niet gehaald
        Herhaalt: {0}
        Eigen agenda: {0}
        prioriteit {0}
        Sleep om de voortgang in te stellen
        {0} u
        {0} min
        {0} dag|{0} dagen
        Niet vóór {0}
        Vastzetten op {0}
        Begint {0}, zelfde einde
        Eindigt {0}
        Deel {0} begint {1}
        Nieuwe afspraak · {0}
        Sleep naar een andere afspraak om die op deze te laten wachten (linkerhelft: het begin; rechterhelft: het einde)
        Sleep naar een andere afspraak om die aan het begin van deze te koppelen
        Nieuwe naam
        Zou een lus maken
        Al gekoppeld
        Vanaf het begin: laat los op de begin- of eindhelft van een afspraak
        Vanaf het einde: laat los op de begin- of eindhelft van een afspraak
        einde naar begin
        begin naar begin
        einde naar einde
        begin naar einde
        Zichtbare tijd: Links en Rechts schuiven, Shift verder, + en - zoomen
        wacht op {0}, {1} wachten erop
        Met nog {0} middel
        Met nog {0} middelen
        inspanningsgestuurd
        Inspanningsgestuurd
        in {0} delen
        buffers
        Vastgezet
        Breekt de koppeling met ‘{0}’ met {1}
        Op het kritieke pad
        Speling {0}
        Overlapt een andere afspraak op dit middel
        Begin niet vóór
        Begin niet na
        Einde niet vóór
        Einde niet na
        Moet beginnen op
        Moet eindigen op
        Zo laat mogelijk
        Zo vroeg mogelijk
        planning van middelen
        Planning van middelen. Klik op een afspraak: de pijltjestoetsen verplaatsen hem, Shift verder, + en - veranderen het werk, komma en punt de voortgang, [ en ] gaan naar de buren, L en dan Enter koppelt hem aan een andere, F2 hernoemt hem, Delete verwijdert hem. Ctrl+klik of Shift+slepen kiest er meerdere; Ctrl+C, Ctrl+X en Ctrl+V kopiëren, knippen en plakken. Sleep op een lege plek om een afspraak toe te voegen, Alt+klik voor een mijlpaal.
        Planning van middelen, alleen-lezen. Klik op een afspraak om hem te kiezen; [ en ] gaan naar de buren, Enter brengt hem in beeld.
        Middelen
        Sleep om de tabel breder of smaller te maken
        Sleep om de kolom breder of smaller te maken
        Sorteren op {0}
        Tabel inklappen tot de eerste kolom
        Alle kolommen van de tabel tonen
        Geboekte uren
        Afspraken
        Overzicht
        {0} van zijn afspraken overlappen een andere
        Tot {0} afspraken overlappen hier; ze liggen op {0} banen
        {0} u geboekt van {1} u beschikbaar in beeld
        Histogram (H)
        Geboekte tijd tegenover capaciteit onder deze rij (H)
        Inklappen
        Uitklappen
        {0} inklappen
        {0} uitklappen
        {0}, groep
        (geen)
        pauzes
        {0} dagen per week
        ‘{0}’ kan zijn regel niet meer houden ({1}): waar hij op wacht, duwt hem later.
        Regel weghalen
        ‘{0}’ verliest zijn datumregel en gaat waar zijn koppelingen hem zetten.
        Vastzetten op zijn datum
        ‘{0}’ blijft op {1}; de koppeling die hem duwt is verbroken, gestippeld.
        ‘{0}’ is vastgezet, dus ‘{1}’, dat op ‘{2}’ wacht, is verbroken met {3} u werk.
        Koppeling weghalen
        ‘{0}’ wacht niet meer op ‘{1}’.
        ‘{0}’ overlapt nu {1} op {2}.
        een andere afspraak
        ‘{0}’
        {0} egaliseren
        Wat op {0} overlapt, wordt uitgesteld tot niets meer overlapt.
        Annuleren
        De wijziging wordt teruggedraaid; verder verandert er niets.
        Geannuleerd: {0}
        ‘{0} → {1}’ weggehaald en ‘{1} → {2}’ gekoppeld
        Als ‘{0}’ op ‘{1}’ wacht, sluit dat een lus: {2}.
        ‘{0} → {1}’ weghalen
        Die koppeling verdwijnt: ‘{1}’ wacht niet meer op ‘{0}’, en ‘{2}’ wacht op ‘{1}’.
        Er wordt geen koppeling gemaakt.
        Niet gekoppeld: dat had een lus gesloten.
        Regels van ‘{0}’ gewijzigd
        ‘{0}’ mag overal heen
        ‘{0}’ moet {1} blijven
        ‘{0}’ is vergrendeld
        ‘{0}’ kan niet in de tijd verschuiven
        ‘{0}’ blijft op {1}
        het werk van ‘{0}’ ligt vast
        het begin van ‘{0}’ ligt vast
        ‘{0}’ zou ‘{1}’ overlappen
        na {0}
        vóór {0}
        op {0}
         of {0}
        binnen zijn werktijden
        De planning is alleen-lezen: er kan niets veranderen.
        Niet toegestaan: {0}.
        {0}: 1 afspraak gewijzigd. Engine {1} ms, tekenen {2} ms.
        {0}: {3} afspraken gewijzigd. Engine {1} ms, tekenen {2} ms.
        Sleep een balk om hem te verplaatsen (op en neer wisselt het middel), sleep zijn randen om begin of werk te veranderen, sleep op een lege plek om een afspraak toe te voegen.
        Veeg om te scrollen. Tik op een balk voor zijn grepen, houd hem vast om hem te verplaatsen; houd een lege plek vast om een afspraak toe te voegen.
        ‘{0}’ kan niet op zichzelf wachten.
        ‘{0}’ wacht al op ‘{1}’.
        Niet gekoppeld: als ‘{0}’ op ‘{1}’ wacht, ontstaat een lus ({2}).
        Gekoppeld ({0}): ‘{1}’ wacht op ‘{2}’{3}
        ‘{0}’ wacht op ‘{1}’, {2}
        zonder vertraging
        Ontkoppeld: ‘{0}’ wacht niet meer op ‘{1}’ (Ctrl+Z zet de koppeling terug)
        Koppelen vanaf ‘{0}’: ga naar de afspraak die erop moet wachten ([ ] of de pijltjes), dan Enter. Esc annuleert.
        Koppelen vanaf ‘{0}’: ga naar de afspraak die erop moet wachten, dan Enter.
        Enter laat ‘{0}’ op ‘{1}’ wachten; Esc annuleert.
        Ga eerst naar een andere afspraak: ‘{0}’ kan niet op zichzelf wachten.
        Koppeling gekozen ({0}): ‘{1}’ wacht op ‘{2}’{3}
        .
        . Delete haalt hem weg.
        . Delete haalt hem weg, Enter bewerkt hem.
        {0} afspraken gekozen. Sleep er een of gebruik de pijltjes om ze allemaal te verplaatsen; Delete verwijdert ze; Ctrl+C kopieert ze.
        ‘{0}’ gekozen.
        ‘{0}’ gekozen. De pijltjes verplaatsen hem, + en - veranderen het werk, [ en ] gaan naar de buren, F2 hernoemt hem.
        Niets gekozen.
        Kies eerst een afspraak: Ctrl+A kiest alle afspraken van zijn middel.
        Het kader raakte geen afspraak.
        {0} afspraken verplaatst
        {0} afspraken verwijderd (Ctrl+Z haalt ze terug)
        Kies eerst afspraken om te kopiëren.
        ‘{0}’ gekopieerd: Ctrl+V plakt hem onder de aanwijzer.
        {0} afspraken en {1} koppelingen ertussen gekopieerd: Ctrl+V plakt ze onder de aanwijzer.
        {0} afspraak geknipt: Ctrl+V plakt hem onder de aanwijzer.
        {0} afspraken geknipt: Ctrl+V plakt ze onder de aanwijzer.
        Niets te plakken: Ctrl+C kopieert de gekozen afspraken.
        1 afspraak{0} geplakt op {1} (één Ctrl+Z haalt hem weg)
        {2} afspraken{0} geplakt op {1} (één Ctrl+Z haalt ze weg)
         en 1 koppeling
         en {0} koppelingen
        ‘{0}’ is voor {1}% klaar
        ‘{0}’ bewerkt
        ‘{0}’ staat ook op {1}
        ‘{0}’ staat niet meer op {1}
        ‘{0}’ gebruikt {1}% van {2}
        ‘{0}’: {1}
        ‘{0}’ is inspanningsgestuurd
        ‘{0}’ heeft een vaste duur
        ‘{0}’ gesplitst op {1}
        ‘{0}’ is weer één stuk
        ‘{0}’: {1} u ervoor, {2} u erna
        ‘{0}’ heeft prioriteit {1}
        Niets te egaliseren met deze opties
        Geëgaliseerd: {0} verplaatst; het project eindigt {1} (was {2})
        , {0} gesplitst
        ‘{0}’ staat al op {1}
        ‘{0}’ verplaatst op {1}
        Twee delen van ‘{0}’ samengevoegd
        Deel {0} van ‘{1}’ verplaatst
        {0} toegevoegd
        {0} hernoemd tot {1}
        {0} heeft {1} afspraak: verplaats die eerst, of zeg waar hij heen gaat.
        {0} heeft {1} afspraken: verplaats ze eerst, of zeg waar ze heen gaan.
        {0} verwijderd
        Histogram van {0} getoond (H op zijn rij verbergt het).
        Histogram van {0} verborgen.
        Alle histogrammen getoond.
        Alle histogrammen verborgen.
        Rijen in hun eigen volgorde.
        Rijen gesorteerd op {0}, oplopend.
        Rijen gesorteerd op {0}, aflopend.
        {0} ingeklapt: {1} rijen. Laatste inklappen {2} ms.
        {0} uitgeklapt: {1} rijen. Laatste uitklappen {2} ms.
        {0} ingeklapt. Laatste inklappen {1} ms.
        {0} uitgeklapt. Laatste uitklappen {1} ms.
        Kiezen: tik op afspraken om ze toe te voegen of weg te halen; tik op een lege plek als je klaar bent.
        Sleep ‘{0}’: hij wordt vastgezet waar je hem loslaat.
        Sleep ‘{0}’: de hele afspraak gaat mee, elk deel.
        De app heeft die verplaatsing gestopt.
        De app heeft die maatwijziging gestopt.
        {0} – {1} op {2} gekozen.
        Vandaag ({0}) valt buiten het geldige bereik.
        Vandaag ({0}) valt buiten deze planning.
        Vandaag, {0}.
        Tijden worden getoond in {0}.
        Agenda’s gewijzigd, opnieuw gepland
        ‘{0}’ verplaatst naar {1}
        ‘{0}’ niet meer vastgezet
        ‘{0}’ vastgezet op {1} (Ctrl+Z draait het terug)
        de agenda van zijn middel
        een eigen agenda
        uiterste datum {0}
        geen uiterste datum
        ‘{0}’ ingesteld op {1} u werk
        ‘{0}’ aangepast tot {1} u werk
        ‘{0}’ begint {1}, {2} u werk
        Mijlpaal ‘{0}’ toegevoegd op {1}, {2} (F2 hernoemt hem)
        ‘{0}’ toegevoegd op {1}, {2}, {3} u (F2 hernoemt hem)
        ‘{0}’ verwijderd (Ctrl+Z haalt hem terug)
        ‘{0}’ hernoemd tot ‘{1}’
        ‘{0}’ hernoemen: Enter houdt de nieuwe naam, Esc laat hem zoals hij was.
        ‘{0}’ gevonden op {1}. De pijltjes verplaatsen hem, + en - veranderen het werk.
        Geen afspraaknaam bevat ‘{0}’.
        Niets overlapt: niets te egaliseren
        {0} overlappende afspraken geëgaliseerd door {1} uit te stellen; het project eindigt {2} (was {3})
        ‘{0}’ ongedaan gemaakt
        ‘{0}’ opnieuw gedaan
        Geen koppeling gemaakt.
        ‘{0}’ kan niet eerder beginnen: hij staat aan het begin van het project.
        ‘{0}’ kan niet eerder beginnen: hij wacht op ‘{1}’.
        ‘{0}’ naar {1} verplaatsen
        het werk van ‘{0}’ veranderen
        het begin van ‘{0}’ verplaatsen
        een afspraak toevoegen op {0}
        ‘{0}’ verwijderen
        ‘{0}’ op ‘{1}’ laten wachten
        de koppeling van ‘{0}’ naar ‘{1}’ weghalen
        de voortgang van ‘{0}’ veranderen
        ‘{0}’ hernoemen
        Hier een mijlpaal toevoegen
        Hier plakken
        Meerdere kiezen
        Hernoemen
        Bewerken…
        Vastzetten waar ik hem loslaat
        Losmaken
        De hele afspraak verplaatsen
        Kopiëren
        Knippen
        Verwijderen
        Afspraak
        Begin
        Einde
        Werk (u)
        Klaar (%)
        Planning
        De planning als afbeelding
        De planning als afbeelding, deel {0} van {1}
        Nieuwe afspraak
        Pagina {0} van {1}
        Hele dag
        +{0} meer
        Week
        Dag
        Maand
        Week {0}
        Wk
        {0} tot {1}
        {0} {1}
        {0}
        Toont {0}
        ‘{0}’ begint nu {1}
        ‘{0}’ eindigt nu {1}
        ‘{0}’ eindigt {1}: het einde is verplaatst naar het einde van de werktijd
        ‘{0}’ duurt nu de hele dag op {1}
        {0} valt buiten de datums die getoond mogen worden
        Afspraken op {0}
        Sluiten
        Geen afspraken
        {0} afspraak|{0} afspraken
        agenda
        Pijltjestoetsen wisselen van dag en tijd, Enter voegt toe of opent, Page Up en Page Down gaan terug en verder
        Lijst
        Vandaag
        Morgen
        Dag {0} van {1}
        Vanaf {0}
        Tot {0}
        Omhoog en omlaag gaan van afspraak naar afspraak, Enter opent er een, Page Up en Page Down gaan terug en verder
        Jaar
        {0}: {1}, {2}
        Minder
        Meer
        Pijltjes wisselen van dag, Enter opent de dag, Page Up en Page Down wisselen van jaar
        {0} dag|{0} dagen
        {0} week|{0} weken
        Geen afspraken gevonden
        Eén afspraak: {0}
        {0} afspraak|{0} afspraken
        Geen vrije tijd van {0} of meer
        Eén vrij moment: {0}
        {0} vrij moment van {1} of meer: {2}|{0} vrije momenten van {1} of meer, het eerste {2}
        {0} u geboekt van {1} u ({2}%)
        Overbelast: {0} (tot {1} dagen)
        Niemand is overbelast
        Geen conflicten
        {0} conflict|{0} conflicten
        ‘{0}’ en ‘{1}’ overlappen op {2}
        ‘{0}’ begint eerder dan ‘{1}’ toestaat, met {2}
        ‘{0}’ eindigt {1}, na de deadline {2}
        ‘{0}’ kan zich niet aan de datumregel houden: {1}
        ‘{0}’ valt buiten de toegestane data
        ‘{0}’ valt buiten het toegestane gebied
        {0} afspraak op het kritieke pad; het project eindigt {1}|{0} afspraken op het kritieke pad; het project eindigt {1}
        Geen kritiek pad
        Niets veranderd
        {0} afspraak veranderd|{0} afspraken veranderd
        toegevoegd
        verwijderd
        verplaatst van {0}
        eindigt nu {0} (was {1})
        verplaatst van {0} naar {1}
        hernoemd van ‘{0}’
        ‘{0}’ loopt van {1} tot {2}
        Hij mag niet beginnen vóór {0}
        De datumregel: {0}
        Hij is vastgezet op {0}
        Hij wacht op ‘{0}’ ({1})
        Hij begint als het project begint
        Hij wacht tot {1} op werktijd in de agenda van {0}
        De {0} werk beslaat {1}, met de vrije tijd ertussen
        Hij kan {0} uitlopen voordat het projecteinde verschuift
        Hij ligt op het kritieke pad: elke vertraging verschuift het projecteinde
        Hij houdt {0} op
        Hij haalt de deadline {0}
        Hij mist de deadline {0} met {1}
        Conflict: {0}
        {0}% klaar
        niet begonnen
        bezig
        klaar
        te laat
        in gevaar
        ‘{0}’ verplaatsen naar {1}
        ‘{0}’ aan {1} geven
        ‘{0}’ {1} laten duren
        ‘{0}’ toevoegen voor {1} op {2}
        ‘{0}’ verwijderen
        {0} afspraak nivelleren|{0} afspraken nivelleren
        ‘{0}’ verplaatsen naar de vrije tijd op {1}
        Nog {0} afspraak schuift mee|Nog {0} afspraken schuiven mee
        lost {0} conflict op|lost {0} conflicten op
        maakt {0} nieuw conflict|maakt {0} nieuwe conflicten
        Niet mogelijk: {0}
        de planning is alleen-lezen
        ‘{0}’ is vergrendeld
        ‘{0}’ kan niet in de tijd verschuiven
        ‘{0}’ blijft bij {1}
        de duur van ‘{0}’ ligt vast
        de toepassing staat het niet toe
        het zou buiten de toegestane data vallen
        het zou ‘{0}’ buiten het toegestane gebied brengen
        ‘{0}’ mag geen andere afspraak overlappen
        Er is geen afspraak {0}
        Er is geen middel {0}
        Niets te nivelleren
        Niets op te lossen
        Wacht tot de persoon akkoord gaat
        Aanvaard: {0}
        Afgewezen: {0}
        Er is geen voorstel om te aanvaarden
        Voorgesteld
        Mijn rooster
        Hierna
        Begint over {0}
        Eindigt over {0}
        Bezig
        Vrij {0}
        Niets gepland
        Vandaag niets meer
        Niets op deze dag
        Vrije dag
        Verlof
        Wacht op antwoord
        Goedgekeurd
        Afgewezen
        Beginnen
        Klaar
        ‘{0}’ begonnen
        ‘{0}’ klaar
        ‘{0}’ voor {1}% klaar
        Notitie
        Notitie opgeslagen bij ‘{0}’
        Opslaan
        Annuleren
        Sluiten
        Ruil vragen
        Ruil gevraagd voor ‘{0}’
        Ruil: {0}
        Begrepen
        Gezien: ‘{0}’
        Nieuw
        Verplaatst
        Eerst {0}
        Vervallen: ‘{0}’
        1 wijziging sinds je laatste bezoek
        {0} wijziging sinds je laatste bezoek|{0} wijzigingen sinds je laatste bezoek
        Geen wijzigingen sinds je laatste bezoek
        Alles als gezien markeren
        Alle wijzigingen gezien
        Verlof aanvragen
        Reden
        Versturen
        Verlof aangevraagd: {0}
        {0} ingepland
        Vorige week
        Volgende week
        Vorige maand
        Volgende maand
        Agenda
        3 dagen
        Voortgang
        Van
        Tot
        ‘{0}’ begint over {1}
        Nu
        Met {0}
        Voorbij
        {0}: {1}
        Vandaag, de week en de maand. Veeg over de weekstrook om van week te wisselen; tik op een afspraak om te zien wat je kunt doen.
        Niet toegestaan: ‘{0}’
        """);
}

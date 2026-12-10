using Scheduling.Timeline;

namespace Scheduling.Locales;

// Svenska (sv): its own class, so that an app that uses only some languages carries only theirs.
internal static class SwedishWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("sv", "Svenska",
        "söndag|måndag|tisdag|onsdag|torsdag|fredag|lördag", "sön|mån|tis|ons|tor|fre|lör",
        "januari|februari|mars|april|maj|juni|juli|augusti|september|oktober|november|december", "jan|feb|mar|apr|maj|jun|jul|aug|sep|okt|nov|dec",
        DayOfWeek.Monday, true,
        """
        Resurs
        {0} rad|{0} rader
        {0} av {1} rad|{0} av {1} rader
        Vecka från {0}
        v.
        K
        Nu
        Börjar {0}
        Slutar {0}
        {0} tim arbete
        Milstolpe
        {0} % klart
        Slutdatum
        missat med
        inte uppfyllt
        Upprepas: {0}
        Egen kalender: {0}
        prioritet {0}
        Dra för att ange hur mycket som är klart
        {0} tim
        {0} min
        {0} dag|{0} dagar
        Inte före {0}
        Fäst {0}
        Börjar {0}, samma slut
        Slutar {0}
        Del {0} börjar {1}
        Ny händelse · {0}
        Dra till en annan händelse så att den väntar på den här (vänster halva: dess start; höger halva: dess slut)
        Dra till en annan händelse för att knyta den till den här händelsens start
        Nytt namn
        Skulle bli en slinga
        Redan länkad
        Från starten: släpp på en händelses start- eller sluthalva
        Från slutet: släpp på en händelses start- eller sluthalva
        slut till start
        start till start
        slut till slut
        start till slut
        Synlig tid: Vänster och Höger panorerar, Skift längre, + och - zoomar
        väntar på {0}, {1} väntar på den
        Med {0} resurs till
        Med {0} resurser till
        insatsstyrd
        Insatsstyrd
        i {0} delar
        buffertar
        Fäst
        Bryter länken till ”{0}” med {1}
        På den kritiska linjen
        Marginal {0}
        Överlappar en annan händelse på den här resursen
        Starta tidigast
        Starta senast
        Sluta tidigast
        Sluta senast
        Måste starta
        Måste sluta
        Så sent som möjligt
        Så tidigt som möjligt
        resurstidslinje
        Resurstidslinje. Klicka på en händelse: piltangenterna flyttar den, Skift längre, + och - ändrar arbetet, komma och punkt hur mycket som är klart, [ och ] går till grannarna, L och sedan Enter länkar den till en annan, F2 byter namn, Delete tar bort den. Ctrl+klick eller Skift+dra väljer flera; Ctrl+C, Ctrl+X och Ctrl+V kopierar, klipper ut och klistrar in. Dra på en tom yta för att lägga till en händelse, Alt+klick för en milstolpe.
        Resurstidslinje, skrivskyddad. Klicka på en händelse för att välja den; [ och ] går till grannarna, Enter visar den.
        Resurser
        Dra för att ändra tabellens bredd
        Dra för att ändra kolumnens bredd
        Sortera efter {0}
        Fäll ihop tabellen till första kolumnen
        Visa tabellens alla kolumner
        Bokade timmar
        Händelser
        Översikt
        {0} av dess händelser överlappar en annan
        Upp till {0} händelser överlappar här; de ligger i {0} spår
        {0} tim bokade av {1} tim tillgängliga på skärmen
        Histogram (H)
        Bokad tid mot kapacitet under den här raden (H)
        Fäll ihop
        Fäll ut
        Fäll ihop {0}
        Fäll ut {0}
        {0}, grupp
        (ingen)
        raster
        {0} dagar i veckan
        ”{0}” kan inte längre hålla sin regel ({1}): det den väntar på skjuter den senare.
        Ta bort regeln
        ”{0}” förlorar sin datumregel och hamnar där länkarna sätter den.
        Fäst på sitt datum
        ”{0}” stannar {1}; länken som skjuter den bryts och ritas streckad.
        ”{0}” är fäst, så ”{1}”, som väntar på ”{2}”, bryts med {3} tim arbete.
        Ta bort länken
        ”{0}” väntar inte längre på ”{1}”.
        ”{0}” överlappar nu {1} på {2}.
        en annan händelse
        ”{0}”
        Jämna ut {0}
        Det som överlappar på {0} skjuts upp tills inget överlappar.
        Avbryt
        Ändringen tas tillbaka; inget annat ändras.
        Avbrutet: {0}
        Tog bort ”{0} → {1}” och länkade ”{1} → {2}”
        Om ”{0}” väntade på ”{1}” skulle det sluta en slinga: {2}.
        Ta bort ”{0} → {1}”
        Den länken försvinner: ”{1}” väntar inte längre på ”{0}”, och ”{2}” väntar på ”{1}”.
        Ingen länk skapas.
        Inte länkad: det skulle ha slutit en slinga.
        Reglerna för ”{0}” ändrade
        ”{0}” får hamna var som helst
        ”{0}” måste stanna {1}
        ”{0}” är låst
        ”{0}” kan inte flyttas i tid
        ”{0}” stannar på {1}
        arbetet för ”{0}” är fast
        starten för ”{0}” är fast
        ”{0}” skulle överlappa ”{1}”
        efter {0}
        före {0}
        på {0}
         eller {0}
        inom sin arbetstid
        Tidslinjen är skrivskyddad: inget kan ändras.
        Inte tillåtet: {0}.
        {0}: 1 händelse ändrad. Motor {1} ms, ritning {2} ms.
        {0}: {3} händelser ändrade. Motor {1} ms, ritning {2} ms.
        Dra en stapel för att flytta den (upp och ner byter resurs), dra i kanterna för att ändra start eller arbete, dra på en tom yta för att lägga till en händelse.
        Svep för att rulla. Tryck på en stapel för dess handtag, håll den för att flytta den; håll på en tom yta för att lägga till en händelse.
        ”{0}” kan inte vänta på sig själv.
        ”{0}” väntar redan på ”{1}”.
        Inte länkad: om ”{0}” väntade på ”{1}” skulle det bli en slinga ({2}).
        Länkade ({0}): ”{1}” väntar på ”{2}”{3}
        ”{0}” väntar på ”{1}”, {2}
        utan fördröjning
        Länk borttagen: ”{0}” väntar inte längre på ”{1}” (Ctrl+Z sätter tillbaka länken)
        Länkar från ”{0}”: gå till händelsen som ska vänta på den ([ ] eller piltangenterna), tryck sedan Enter. Esc avbryter.
        Länkar från ”{0}”: gå till händelsen som ska vänta på den, tryck sedan Enter.
        Enter låter ”{0}” vänta på ”{1}”; Esc avbryter.
        Gå först till en annan händelse: ”{0}” kan inte vänta på sig själv.
        Länk vald ({0}): ”{1}” väntar på ”{2}”{3}
        .
        . Delete tar bort den.
        . Delete tar bort den, Enter redigerar den.
        {0} händelser valda. Dra en eller använd piltangenterna för att flytta alla; Delete tar bort dem; Ctrl+C kopierar dem.
        ”{0}” vald.
        ”{0}” vald. Piltangenterna flyttar den, + och - ändrar arbetet, [ och ] går till grannarna, F2 byter namn.
        Inget valt.
        Välj en händelse först: Ctrl+A väljer alla på dess resurs.
        Rutan rörde ingen händelse.
        {0} händelser flyttade
        {0} händelser borttagna (Ctrl+Z tar tillbaka dem)
        Välj händelser att kopiera först.
        ”{0}” kopierad: Ctrl+V klistrar in den under pekaren.
        {0} händelser och {1} länkar mellan dem kopierade: Ctrl+V klistrar in dem under pekaren.
        {0} händelse urklippt: Ctrl+V klistrar in den under pekaren.
        {0} händelser urklippta: Ctrl+V klistrar in dem under pekaren.
        Inget att klistra in: Ctrl+C kopierar de valda händelserna.
        1 händelse{0} inklistrad på {1} (ett Ctrl+Z tar bort den)
        {2} händelser{0} inklistrade på {1} (ett Ctrl+Z tar bort dem)
         och 1 länk
         och {0} länkar
        ”{0}” är klar till {1} %
        ”{0}” redigerad
        ”{0}” finns också på {1}
        ”{0}” finns inte längre på {1}
        ”{0}” tar {1} % av {2}
        ”{0}”: {1}
        ”{0}” är insatsstyrd
        ”{0}” har fast varaktighet
        ”{0}” delad {1}
        ”{0}” är ett stycke igen
        ”{0}”: {1} tim före, {2} tim efter
        ”{0}” har prioritet {1}
        Inget att jämna ut med de här valen
        Utjämnat: {0} flyttade; projektet slutar {1} (var {2})
        , {0} delade
        ”{0}” finns redan på {1}
        ”{0}” flyttad på {1}
        Två delar av ”{0}” sammanfogade
        Del {0} av ”{1}” flyttad
        {0} tillagd
        {0} bytte namn till {1}
        {0} har {1} händelse: flytta den först, eller säg vart den ska.
        {0} har {1} händelser: flytta dem först, eller säg vart de ska.
        {0} borttagen
        Histogram för {0} visas (H på dess rad döljer det).
        Histogram för {0} dolt.
        Alla histogram visas.
        Alla histogram dolda.
        Rader i sin egen ordning.
        Rader sorterade efter {0}, stigande.
        Rader sorterade efter {0}, fallande.
        {0} hopfälld: {1} rader. Senaste hopfällning {2} ms.
        {0} utfälld: {1} rader. Senaste utfällning {2} ms.
        {0} hopfälld. Senaste hopfällning {1} ms.
        {0} utfälld. Senaste utfällning {1} ms.
        Väljer: tryck på händelser för att lägga till eller ta bort dem; tryck på en tom yta när du är klar.
        Dra ”{0}”: den fästs där du släpper den.
        Dra ”{0}”: hela händelsen flyttas, varje del.
        Appen stoppade den flytten.
        Appen stoppade den storleksändringen.
        Valde {0} – {1} på {2}.
        I dag ({0}) ligger utanför det giltiga intervallet.
        I dag ({0}) ligger utanför den här planen.
        I dag, {0}.
        Tiderna visas i {0}.
        Kalendrar ändrade, omplanerat
        ”{0}” flyttad till {1}
        ”{0}” inte längre fäst
        ”{0}” fäst {1} (Ctrl+Z ångrar)
        resursens kalender
        en egen kalender
        slutdatum {0}
        inget slutdatum
        ”{0}” satt till {1} tim arbete
        ”{0}” ändrad till {1} tim arbete
        ”{0}” börjar {1}, {2} tim arbete
        Milstolpen ”{0}” tillagd på {1}, {2} (F2 byter namn)
        ”{0}” tillagd på {1}, {2}, {3} tim (F2 byter namn)
        ”{0}” borttagen (Ctrl+Z tar tillbaka den)
        ”{0}” bytte namn till ”{1}”
        Byter namn på ”{0}”: Enter behåller det nya namnet, Esc låter det vara.
        ”{0}” hittad på {1}. Piltangenterna flyttar den, + och - ändrar arbetet.
        Ingen händelse har ”{0}” i namnet.
        Inget överlappar: inget att jämna ut
        Jämnade ut {0} överlappande händelser genom att skjuta upp {1}; projektet slutar {2} (var {3})
        Ångrade ”{0}”
        Gjorde om ”{0}”
        Ingen länk skapad.
        ”{0}” kan inte börja tidigare: den ligger vid projektets start.
        ”{0}” kan inte börja tidigare: den väntar på ”{1}”.
        flytta ”{0}” till {1}
        ändra arbetet för ”{0}”
        flytta starten för ”{0}”
        lägga till en händelse på {0}
        ta bort ”{0}”
        låta ”{0}” vänta på ”{1}”
        ta bort länken från ”{0}” till ”{1}”
        ändra hur mycket av ”{0}” som är klart
        byta namn på ”{0}”
        Lägg till en milstolpe här
        Klistra in här
        Välj flera
        Byt namn
        Redigera…
        Fäst där jag släpper den
        Lossa
        Flytta hela händelsen
        Kopiera
        Klipp ut
        Ta bort
        Händelse
        Start
        Slut
        Arbete (tim)
        Klart (%)
        Plan
        Planen som bild
        Planen som bild, del {0} av {1}
        Ny händelse
        Sida {0} av {1}
        Heldag
        +{0} till
        Vecka
        Dag
        Månad
        Vecka {0}
        V.
        {0}–{1}
        {0} {1}
        {0}
        Visar {0}
        ”{0}” börjar nu {1}
        ”{0}” slutar nu {1}
        ”{0}” slutar {1}: slutet flyttades till där arbetstiden slutar
        ”{0}” är nu heldag den {1}
        {0} ligger utanför datumen som får visas
        Händelser {0}
        Stäng
        Inga händelser
        {0} händelse|{0} händelser
        kalender
        Piltangenterna byter dag och tid, Retur lägger till eller öppnar, Page Up och Page Down bläddrar bakåt och framåt
        Lista
        I dag
        I morgon
        Dag {0} av {1}
        Från {0}
        Till {0}
        Upp och ned flyttar mellan händelser, Enter öppnar en, Page Up och Page Down går bakåt och framåt
        År
        {0}: {1}, {2}
        Mindre
        Mer
        Pilarna byter dag, Enter öppnar dagen, Page Up och Page Down byter år
        {0} dag|{0} dagar
        {0} vecka|{0} veckor
        Inga händelser matchar
        En händelse: {0}
        {0} händelse|{0} händelser
        Ingen ledig tid på {0} eller mer
        En ledig tid: {0}
        {0} ledig tid på {1} eller mer: {2}|{0} lediga tider på {1} eller mer, den första {2}
        {0} h bokade av {1} h ({2} %)
        Överbelastade: {0} (upp till {1} dagar)
        Ingen är överbelastad
        Inga konflikter
        {0} konflikt|{0} konflikter
        ”{0}” och ”{1}” överlappar på {2}
        ”{0}” börjar innan ”{1}” tillåter det, med {2}
        ”{0}” slutar {1}, efter sin deadline {2}
        ”{0}” kan inte hålla sin datumregel: {1}
        ”{0}” ligger utanför tillåtna datum
        ”{0}” ligger utanför sitt tillåtna område
        {0} händelse på den kritiska linjen; projektet slutar {1}|{0} händelser på den kritiska linjen; projektet slutar {1}
        Ingen kritisk linje
        Inget har ändrats
        {0} händelse ändrades|{0} händelser ändrades
        tillagd
        borttagen
        flyttad från {0}
        slutar nu {0} (var {1})
        flyttad från {0} till {1}
        omdöpt från ”{0}”
        ”{0}” pågår från {1} till {2}
        Den får inte börja före {0}
        Dess datumregel: {0}
        Den är fäst vid {0}
        Den väntar på ”{0}” ({1})
        Den börjar när projektet börjar
        Den väntar på arbetstid i {0}s kalender till {1}
        Dess {0} arbete sträcker sig över {1} med ledig tid emellan
        Den kan glida {0} innan projektets slut flyttas
        Den ligger på den kritiska linjen: varje försening flyttar projektets slut
        Den håller upp {0}
        Den håller sin deadline {0}
        Den missar sin deadline {0} med {1}
        Konflikt: {0}
        {0} % klart
        inte påbörjad
        pågår
        klar
        försenad
        i riskzonen
        Flytta ”{0}” till {1}
        Ge ”{0}” till {1}
        Låt ”{0}” ta {1}
        Lägg till ”{0}” för {1} {2}
        Ta bort ”{0}”
        Jämna ut {0} händelse|Jämna ut {0} händelser
        Flytta ”{0}” till den lediga tiden {1}
        {0} händelse till flyttas med|{0} händelser till flyttas med
        löser {0} konflikt|löser {0} konflikter
        skapar {0} ny konflikt|skapar {0} nya konflikter
        Inte möjligt: {0}
        schemat är skrivskyddat
        ”{0}” är låst
        ”{0}” kan inte flyttas i tid
        ”{0}” stannar på {1}
        längden på ”{0}” är fast
        programmet tillåter det inte
        det skulle hamna utanför tillåtna datum
        det skulle sätta ”{0}” utanför sitt tillåtna område
        ”{0}” får inte överlappa en annan händelse
        Det finns ingen händelse {0}
        Det finns ingen resurs {0}
        Inget att jämna ut
        Inget att lösa
        Väntar på att personen godkänner
        Godkänt: {0}
        Avböjt: {0}
        Det finns inget förslag att godkänna
        Föreslaget
        Mitt schema
        Härnäst
        Börjar om {0}
        Slutar om {0}
        Pågår
        Ledig {0}
        Inget inbokat
        Inget mer i dag
        Inget den här dagen
        Ledig dag
        Ledighet
        Väntar på svar
        Godkänd
        Nekad
        Börja
        Klar
        ”{0}” påbörjad
        ”{0}” klar
        ”{0}” är {1} % klar
        Anteckning
        Anteckning sparad för ”{0}”
        Spara
        Avbryt
        Stäng
        Be om byte
        Bad om byte av ”{0}”
        Byte: {0}
        Uppfattat
        Sett: ”{0}”
        Ny
        Flyttad
        Förut {0}
        Borttagen: ”{0}”
        1 ändring sedan du tittade sist
        {0} ändring sedan du tittade sist|{0} ändringar sedan du tittade sist
        Inga ändringar sedan du tittade sist
        Markera allt som sett
        Alla ändringar sedda
        Be om ledighet
        Anledning
        Skicka
        Bad om ledighet: {0}
        {0} inbokat
        Förra veckan
        Nästa vecka
        Förra månaden
        Nästa månad
        Agenda
        3 dagar
        Framsteg
        Från
        Till
        ”{0}” börjar om {1}
        Nu
        Med {0}
        Slut
        {0}: {1}
        I dag, veckan och månaden. Svep över veckoremsan för att byta vecka; tryck på en händelse för att se vad du kan göra.
        Inte tillåtet: ”{0}”
        """);
}

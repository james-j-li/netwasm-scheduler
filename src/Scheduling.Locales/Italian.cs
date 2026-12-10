using Scheduling.Timeline;

namespace Scheduling.Locales;

// Italiano (it): its own class, so that an app that uses only some languages carries only theirs.
internal static class ItalianWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("it", "Italiano",
        "domenica|lunedì|martedì|mercoledì|giovedì|venerdì|sabato", "dom|lun|mar|mer|gio|ven|sab",
        "gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre", "gen|feb|mar|apr|mag|giu|lug|ago|set|ott|nov|dic",
        DayOfWeek.Monday, true,
        """
        Risorsa
        {0} riga|{0} righe
        {0} di {1} riga|{0} di {1} righe
        Settimana del {0}
        S
        T
        Adesso
        Inizia {0}
        Finisce {0}
        {0} h di lavoro
        Traguardo
        {0}% fatto
        Scadenza
        mancata di
        non rispettato
        Si ripete: {0}
        Calendario proprio: {0}
        priorità {0}
        Trascina per impostare l’avanzamento
        {0} h
        {0} min
        {0} giorno|{0} giorni
        Non prima di {0}
        Fissa al {0}
        Inizia {0}, stessa fine
        Finisce {0}
        La parte {0} inizia {1}
        Nuovo evento · {0}
        Trascina su un altro evento perché aspetti questo (metà sinistra: il suo inizio; metà destra: la sua fine)
        Trascina su un altro evento per legarlo all’inizio di questo
        Nuovo nome
        Creerebbe un ciclo
        Già collegato
        Dall’inizio: rilascia sulla metà di inizio o di fine di un evento
        Dalla fine: rilascia sulla metà di inizio o di fine di un evento
        fine-inizio
        inizio-inizio
        fine-fine
        inizio-fine
        Tempo visibile: Sinistra e Destra scorrono, Maiusc più lontano, + e - zoomano
        aspetta {0}, {1} lo aspettano
        Con {0} altra risorsa
        Con {0} altre risorse
        guidato dall’impegno
        Guidato dall’impegno
        in {0} parti
        margini
        Fissato
        Rompe il collegamento con «{0}» di {1}
        Sul percorso critico
        Margine {0}
        Si sovrappone a un altro evento su questa risorsa
        Inizio non prima del
        Inizio non dopo il
        Fine non prima del
        Fine non dopo il
        Deve iniziare il
        Deve finire il
        Il più tardi possibile
        Il prima possibile
        cronoprogramma delle risorse
        Cronoprogramma delle risorse. Fai clic su un evento: le frecce lo spostano, Maiusc più lontano, + e - cambiano il lavoro, virgola e punto l’avanzamento, [ e ] vanno ai vicini, L e poi Invio lo collega a un altro, F2 lo rinomina, Canc lo elimina. Ctrl+clic o Maiusc+trascina ne seleziona diversi; Ctrl+C, Ctrl+X e Ctrl+V copiano, tagliano e incollano. Trascina su uno spazio vuoto per aggiungere un evento, Alt+clic per un traguardo.
        Cronoprogramma delle risorse, in sola lettura. Fai clic su un evento per selezionarlo; [ e ] vanno ai vicini, Invio lo porta in vista.
        Risorse
        Trascina per ridimensionare la tabella
        Trascina per ridimensionare la colonna
        Ordina per {0}
        Riduci la tabella alla prima colonna
        Mostra tutte le colonne della tabella
        Ore prenotate
        Eventi
        Panoramica
        {0} dei suoi eventi si sovrappongono a un altro
        Fino a {0} eventi si sovrappongono qui; sono impilati su {0} corsie
        {0} h prenotate su {1} h disponibili a schermo
        Istogramma (H)
        Tempo prenotato rispetto alla capacità sotto questa riga (H)
        Comprimi
        Espandi
        Comprimi {0}
        Espandi {0}
        {0}, gruppo
        (nessuno)
        pause
        {0} giorni a settimana
        «{0}» non può più rispettare la sua regola ({1}): ciò che aspetta lo sposta più tardi.
        Togli il vincolo
        «{0}» perde la regola di data e va dove lo portano i collegamenti.
        Fissalo alla sua data
        «{0}» resta il {1}; il collegamento che lo spinge è rotto, tratteggiato.
        «{0}» è fissato, quindi «{1}», che aspetta «{2}», è rotto di {3} h di lavoro.
        Togli il collegamento
        «{0}» non aspetta più «{1}».
        «{0}» ora si sovrappone a {1} su {2}.
        un altro evento
        «{0}»
        Livella {0}
        Ciò che si sovrappone su {0} viene ritardato finché nulla si sovrappone.
        Annulla
        La modifica viene annullata; nient’altro cambia.
        Annullato: {0}
        Tolto «{0} → {1}» e collegato «{1} → {2}»
        Se «{0}» aspettasse «{1}», si chiuderebbe un ciclo: {2}.
        Togli «{0} → {1}»
        Quel collegamento sparisce: «{1}» non aspetta più «{0}», e «{2}» aspetta «{1}».
        Nessun collegamento creato.
        Non collegato: avrebbe chiuso un ciclo.
        Regole di «{0}» modificate
        «{0}» può andare ovunque
        «{0}» deve restare {1}
        «{0}» è bloccato
        «{0}» non può spostarsi nel tempo
        «{0}» resta su {1}
        il lavoro di «{0}» è fisso
        l’inizio di «{0}» è fisso
        «{0}» si sovrapporrebbe a «{1}»
        dopo il {0}
        prima del {0}
        su {0}
         o {0}
        nel suo orario di lavoro
        Il cronoprogramma è in sola lettura: non si può cambiare nulla.
        Non consentito: {0}.
        {0}: 1 evento modificato. Motore {1} ms, disegno {2} ms.
        {0}: {3} eventi modificati. Motore {1} ms, disegno {2} ms.
        Trascina una barra per spostarla (su e giù cambiano la risorsa), i suoi bordi per cambiarne inizio o lavoro, uno spazio vuoto per aggiungere un evento.
        Scorri per spostarti. Tocca una barra per le maniglie, tienila premuta per spostarla; tieni premuto uno spazio vuoto per aggiungere un evento.
        «{0}» non può aspettare sé stesso.
        «{0}» aspetta già «{1}».
        Non collegato: se «{0}» aspettasse «{1}», si formerebbe un ciclo ({2}).
        Collegato ({0}): «{1}» aspetta «{2}»{3}
        «{0}» aspetta «{1}», {2}
        senza ritardo
        Scollegato: «{0}» non aspetta più «{1}» (Ctrl+Z rimette il collegamento)
        Collegamento da «{0}»: vai all’evento che deve aspettarlo ([ ] o le frecce), poi Invio. Esc annulla.
        Collegamento da «{0}»: vai all’evento che deve aspettarlo, poi Invio.
        Invio fa aspettare «{0}» dopo «{1}»; Esc annulla.
        Vai prima a un altro evento: «{0}» non può aspettare sé stesso.
        Collegamento selezionato ({0}): «{1}» aspetta «{2}»{3}
        .
        . Canc lo elimina.
        . Canc lo elimina, Invio lo modifica.
        {0} eventi selezionati. Trascinane uno o usa le frecce per spostarli tutti; Canc li elimina; Ctrl+C li copia.
        «{0}» selezionato.
        «{0}» selezionato. Le frecce lo spostano, + e - cambiano il lavoro, [ e ] vanno ai vicini, F2 lo rinomina.
        Nessuna selezione.
        Seleziona prima un evento: Ctrl+A seleziona tutti quelli della sua risorsa.
        Il riquadro non ha toccato nessun evento.
        {0} eventi spostati
        {0} eventi eliminati (Ctrl+Z li ripristina)
        Seleziona prima gli eventi da copiare.
        «{0}» copiato: Ctrl+V lo incolla sotto il puntatore.
        {0} eventi e {1} collegamenti tra loro copiati: Ctrl+V li incolla sotto il puntatore.
        {0} evento tagliato: Ctrl+V lo incolla sotto il puntatore.
        {0} eventi tagliati: Ctrl+V li incolla sotto il puntatore.
        Niente da incollare: Ctrl+C copia gli eventi selezionati.
        1 evento{0} incollato su {1} (un Ctrl+Z lo toglie)
        {2} eventi{0} incollati su {1} (un Ctrl+Z li toglie)
         e 1 collegamento
         e {0} collegamenti
        «{0}» è fatto al {1}%
        «{0}» modificato
        «{0}» è anche su {1}
        «{0}» non è più su {1}
        «{0}» occupa il {1}% di {2}
        «{0}»: {1}
        «{0}» è guidato dall’impegno
        «{0}» ha durata fissa
        «{0}» diviso il {1}
        «{0}» è di nuovo un pezzo unico
        «{0}»: {1} h prima, {2} h dopo
        «{0}» ha priorità {1}
        Niente da livellare con queste opzioni
        Livellato: {0} spostati; il progetto finisce {1} (prima {2})
        , {0} divisi
        «{0}» è già su {1}
        «{0}» spostato su {1}
        Due parti di «{0}» unite
        Parte {0} di «{1}» spostata
        {0} aggiunto
        {0} rinominato in {1}
        {0} ha {1} evento: spostalo prima, o di’ dove va.
        {0} ha {1} eventi: spostali prima, o di’ dove vanno.
        {0} rimosso
        Istogramma di {0} mostrato (H sulla sua riga lo nasconde).
        Istogramma di {0} nascosto.
        Tutti gli istogrammi mostrati.
        Tutti gli istogrammi nascosti.
        Righe nel loro ordine.
        Righe ordinate per {0}, crescente.
        Righe ordinate per {0}, decrescente.
        {0} compresso: {1} righe. Ultima compressione {2} ms.
        {0} espanso: {1} righe. Ultima espansione {2} ms.
        {0} compresso. Ultima compressione {1} ms.
        {0} espanso. Ultima espansione {1} ms.
        Selezione: tocca gli eventi per aggiungerli o toglierli; tocca uno spazio vuoto per finire.
        Trascina «{0}»: resta fissato dove lo rilasci.
        Trascina «{0}»: si sposta l’intero evento, ogni parte.
        L’applicazione ha fermato lo spostamento.
        L’applicazione ha fermato il ridimensionamento.
        Selezionato {0} – {1} su {2}.
        Oggi ({0}) è fuori dall’intervallo valido.
        Oggi ({0}) è fuori da questo cronoprogramma.
        Oggi, {0}.
        Gli orari sono mostrati in {0}.
        Calendari modificati, ripianificato
        «{0}» spostato su {1}
        «{0}» non è più fissato
        «{0}» fissato al {1} (Ctrl+Z lo annulla)
        il calendario della sua risorsa
        il proprio calendario
        scadenza {0}
        nessuna scadenza
        «{0}» impostato a {1} h di lavoro
        «{0}» ridimensionato a {1} h di lavoro
        «{0}» inizia {1}, {2} h di lavoro
        Traguardo «{0}» aggiunto su {1}, {2} (F2 lo rinomina)
        «{0}» aggiunto su {1}, {2}, {3} h (F2 lo rinomina)
        «{0}» eliminato (Ctrl+Z lo ripristina)
        «{0}» rinominato in «{1}»
        Rinomina di «{0}»: Invio conferma il nuovo nome, Esc lo lascia com’era.
        «{0}» trovato su {1}. Le frecce lo spostano, + e - cambiano il lavoro.
        Nessun nome di evento contiene «{0}».
        Niente si sovrappone: niente da livellare
        {0} eventi sovrapposti livellati ritardandone {1}; il progetto finisce {2} (prima {3})
        Annullato «{0}»
        Ripristinato «{0}»
        Nessun collegamento creato.
        «{0}» non può iniziare prima: è all’inizio del progetto.
        «{0}» non può iniziare prima: aspetta «{1}».
        spostare «{0}» su {1}
        cambiare il lavoro di «{0}»
        spostare l’inizio di «{0}»
        aggiungere un evento su {0}
        eliminare «{0}»
        far aspettare «{0}» dopo «{1}»
        togliere il collegamento da «{0}» a «{1}»
        cambiare l’avanzamento di «{0}»
        rinominare «{0}»
        Aggiungi un traguardo qui
        Incolla qui
        Seleziona diversi
        Rinomina
        Modifica…
        Fissa dove lo rilascio
        Togli il fissaggio
        Sposta l’intero evento
        Copia
        Taglia
        Elimina
        Evento
        Inizio
        Fine
        Lavoro (h)
        Fatto (%)
        Cronoprogramma
        Il cronoprogramma come immagine
        Il cronoprogramma come immagine, parte {0} di {1}
        Nuovo evento
        Pagina {0} di {1}
        Tutto il giorno
        +{0} altro|+{0} altri
        Settimana
        Giorno
        Mese
        Settimana {0}
        Sett.
        {0} – {1}
        {0} {1}
        {0}
        Visualizzato: {0}
        «{0}» ora inizia {1}
        «{0}» ora finisce {1}
        «{0}» finisce {1}: la fine è stata spostata dove termina il suo orario di lavoro
        «{0}» ora dura tutto il giorno il {1}
        {0} è fuori dalle date che si possono mostrare
        Eventi del {0}
        Chiudi
        Nessun evento
        {0} evento|{0} eventi
        calendario
        Le frecce cambiano giorno e ora, Invio aggiunge o apre, Pagina su e Pagina giù vanno indietro e avanti
        Elenco
        Oggi
        Domani
        Giorno {0} di {1}
        Dalle {0}
        Fino alle {0}
        Su e giù passano da un impegno all’altro, Invio ne apre uno, Pag su e Pag giù vanno indietro e avanti
        Anno
        {0}: {1}, {2}
        Meno
        Più
        Le frecce cambiano giorno, Invio apre il giorno, Pag su e Pag giù cambiano anno
        {0} giorno|{0} giorni
        {0} settimana|{0} settimane
        Nessun evento corrisponde
        Un evento: {0}
        {0} evento|{0} eventi
        Nessun tempo libero di {0} o più
        Una fascia libera: {0}
        {0} fascia libera di {1} o più: {2}|{0} fasce libere di {1} o più, la prima {2}
        {0} h prenotate su {1} h ({2} %)
        Sovraccarico: {0} (fino a {1} giorni)
        Nessuno è sovraccarico
        Nessun conflitto
        {0} conflitto|{0} conflitti
        «{0}» e «{1}» si sovrappongono su {2}
        «{0}» inizia prima di quanto «{1}» consenta, di {2}
        «{0}» finisce {1}, dopo la sua scadenza {2}
        «{0}» non può rispettare la sua regola di data: {1}
        «{0}» è fuori dalle date consentite
        «{0}» è fuori dalla sua area consentita
        {0} evento sul percorso critico; il progetto finisce {1}|{0} eventi sul percorso critico; il progetto finisce {1}
        Nessun percorso critico
        Non è cambiato niente
        {0} evento cambiato|{0} eventi cambiati
        aggiunto
        rimosso
        spostato da {0}
        ora finisce {0} (prima {1})
        spostato da {0} a {1}
        rinominato da «{0}»
        «{0}» va da {1} a {2}
        Non può iniziare prima di {0}
        La sua regola di data: {0}
        È fissato a {0}
        Aspetta «{0}» ({1})
        Inizia all’inizio del progetto
        Aspetta l’orario di lavoro nel calendario di {0} fino a {1}
        Le sue {0} di lavoro coprono {1} con il tempo libero in mezzo
        Può slittare di {0} prima che la fine del progetto si sposti
        È sul percorso critico: ogni ritardo sposta la fine del progetto
        Trattiene {0}
        Rispetta la sua scadenza {0}
        Manca la sua scadenza {0} di {1}
        Conflitto: {0}
        {0} % fatto
        non iniziato
        in corso
        fatto
        in ritardo
        a rischio
        Spostare «{0}» a {1}
        Dare «{0}» a {1}
        Far durare «{0}» {1}
        Aggiungere «{0}» per {1} il {2}
        Rimuovere «{0}»
        Livellare {0} evento|Livellare {0} eventi
        Spostare «{0}» nel tempo libero del {1}
        {0} altro evento si sposta con esso|Altri {0} eventi si spostano con esso
        risolve {0} conflitto|risolve {0} conflitti
        crea {0} nuovo conflitto|crea {0} nuovi conflitti
        Non possibile: {0}
        il piano è di sola lettura
        «{0}» è bloccato
        «{0}» non può spostarsi nel tempo
        «{0}» resta su {1}
        la durata di «{0}» è fissa
        l’applicazione non lo consente
        sarebbe fuori dalle date consentite
        porterebbe «{0}» fuori dalla sua area consentita
        «{0}» non può sovrapporsi a un altro evento
        Non esiste l’evento {0}
        Non esiste la risorsa {0}
        Niente da livellare
        Niente da risolvere
        In attesa che la persona accetti
        Accettato: {0}
        Rifiutato: {0}
        Non c’è nessuna proposta da accettare
        Proposto
        La mia agenda
        Prossimo
        Inizia tra {0}
        Finisce tra {0}
        In corso
        Libero {0}
        Niente in programma
        Nient’altro oggi
        Niente in questo giorno
        Giorno libero
        Assenza
        In attesa di risposta
        Approvato
        Rifiutato
        Inizia
        Fatto
        «{0}» iniziato
        «{0}» finito
        «{0}» al {1}%
        Nota
        Nota salvata per «{0}»
        Salva
        Annulla
        Chiudi
        Chiedi uno scambio
        Scambio chiesto per «{0}»
        Scambio: {0}
        Ho capito
        Visto: «{0}»
        Nuovo
        Spostato
        Prima {0}
        Rimosso: «{0}»
        1 modifica dall’ultima visita
        {0} modifica dall’ultima visita|{0} modifiche dall’ultima visita
        Nessuna modifica dall’ultima visita
        Segna tutto come visto
        Tutte le modifiche viste
        Chiedi un’assenza
        Motivo
        Invia
        Assenza chiesta: {0}
        {0} occupate
        Settimana precedente
        Settimana successiva
        Mese precedente
        Mese successivo
        Agenda
        3 giorni
        Avanzamento
        Dal
        Al
        «{0}» inizia tra {1}
        Adesso
        Con {0}
        Passato
        {0}: {1}
        Oggi, la settimana e il mese. Scorri la striscia della settimana per cambiarla; tocca un evento per vedere cosa puoi fare.
        Non consentito: «{0}»
        """);
}

using Scheduling.Timeline;

namespace Scheduling.Locales;

/// <summary>
/// 0.7.0 part 3: the shipped languages. <see cref="RegisterAll"/> adds them to <see cref="TimelineLocale.Find"/>; a host
/// overrides one by registering its own under the same name.
/// </summary>
public static class TimelineLocales
{
    // Each language: its words in one line each ("|" between), in the order of Make's parameters.
    private static TimelineLocale Make(string name, string native, string days, string shortDays, string months, string shortMonths,
        DayOfWeek first, bool clock24, string words, string drag, string dayMonth = "{d} {m}", string monthYear = "{m} {y}", string dayTick = "{w} {d}",
        string ampm = "AM|PM", TimelineDirection direction = TimelineDirection.Ltr)
    {
        var w = words.Split('|');
        return new TimelineLocale
        {
            Name = name, NativeName = native, Days = days.Split('|'), ShortDays = shortDays.Split('|'), Months = months.Split('|'),
            ShortMonths = shortMonths.Split('|'), FirstDayOfWeek = first, Clock24 = clock24, AmPm = ampm.Split('|'), Direction = direction,
            DayMonthPattern = dayMonth, MonthYearPattern = monthYear, DayTickPattern = dayTick,
            Resource = w[0], Rows = w[1], RowsOf = w[2], WeekOf = w[3], WeekShort = w[4], QuarterShort = w[5], Now = w[6], Starts = w[7], Ends = w[8],
            HoursOfWork = w[9], Milestone = w[10], Done = w[11], Deadline = w[12], MissedBy = w[13], NotMet = w[14], Repeats = w[15],
            OwnCalendar = w[16], Priority = w[17], DragDone = w[18], Hours = w[19], Drag = drag.Split('|'),
        };
    }

    public static TimelineLocale German { get; } = Make("de", "Deutsch",
        "Sonntag|Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag", "So|Mo|Di|Mi|Do|Fr|Sa",
        "Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember", "Jan|Feb|Mär|Apr|Mai|Jun|Jul|Aug|Sep|Okt|Nov|Dez",
        DayOfWeek.Monday, true,
        "Ressource|{0} Zeilen|{0} von {1} Zeilen|Woche ab {0}|KW|Q|Jetzt|Beginnt {0}|Endet {0}|{0} Std. Arbeit|Meilenstein|{0} % erledigt|Frist|überschritten um|nicht erfüllt|Wiederholt: {0}|Eigener Kalender: {0}|Priorität {0}|Ziehen, um den Fortschritt zu setzen|{0} Std.",
        "Nicht vor {0}|Fixieren am {0}|Beginnt {0}, gleiches Ende|Endet {0}|Teil {0} beginnt {1}|Neuer Termin · {0}", dayMonth: "{d}. {m}", dayTick: "{w} {d}.");

    public static TimelineLocale French { get; } = Make("fr", "Français",
        "dimanche|lundi|mardi|mercredi|jeudi|vendredi|samedi", "dim.|lun.|mar.|mer.|jeu.|ven.|sam.",
        "janvier|février|mars|avril|mai|juin|juillet|août|septembre|octobre|novembre|décembre", "janv.|févr.|mars|avr.|mai|juin|juil.|août|sept.|oct.|nov.|déc.",
        DayOfWeek.Monday, true,
        "Ressource|{0} lignes|{0} sur {1} lignes|Semaine du {0}|S|T|Maintenant|Début {0}|Fin {0}|{0} h de travail|Jalon|{0} % fait|Échéance|dépassée de|non respectée|Se répète : {0}|Calendrier propre : {0}|priorité {0}|Faites glisser pour régler l’avancement|{0} h",
        "Pas avant {0}|Fixer au {0}|Début {0}, même fin|Fin {0}|Partie {0} commence {1}|Nouvel événement · {0}");

    public static TimelineLocale Spanish { get; } = Make("es", "Español",
        "domingo|lunes|martes|miércoles|jueves|viernes|sábado", "dom|lun|mar|mié|jue|vie|sáb",
        "enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|octubre|noviembre|diciembre", "ene|feb|mar|abr|may|jun|jul|ago|sept|oct|nov|dic",
        DayOfWeek.Monday, true,
        "Recurso|{0} filas|{0} de {1} filas|Semana del {0}|S|T|Ahora|Empieza {0}|Termina {0}|{0} h de trabajo|Hito|{0} % hecho|Fecha límite|superada por|no cumplida|Se repite: {0}|Calendario propio: {0}|prioridad {0}|Arrastra para indicar el avance|{0} h",
        "No antes de {0}|Fijar el {0}|Empieza {0}, mismo fin|Termina {0}|La parte {0} empieza {1}|Nuevo evento · {0}", dayMonth: "{d} {m}");

    public static TimelineLocale Italian { get; } = Make("it", "Italiano",
        "domenica|lunedì|martedì|mercoledì|giovedì|venerdì|sabato", "dom|lun|mar|mer|gio|ven|sab",
        "gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre", "gen|feb|mar|apr|mag|giu|lug|ago|set|ott|nov|dic",
        DayOfWeek.Monday, true,
        "Risorsa|{0} righe|{0} di {1} righe|Settimana del {0}|S|T|Adesso|Inizia {0}|Finisce {0}|{0} h di lavoro|Traguardo|{0}% fatto|Scadenza|mancata di|non rispettato|Si ripete: {0}|Calendario proprio: {0}|priorità {0}|Trascina per impostare l’avanzamento|{0} h",
        "Non prima di {0}|Fissa al {0}|Inizia {0}, stessa fine|Finisce {0}|La parte {0} inizia {1}|Nuovo evento · {0}");

    public static TimelineLocale Portuguese { get; } = Make("pt", "Português",
        "domingo|segunda-feira|terça-feira|quarta-feira|quinta-feira|sexta-feira|sábado", "dom|seg|ter|qua|qui|sex|sáb",
        "janeiro|fevereiro|março|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro", "jan|fev|mar|abr|mai|jun|jul|ago|set|out|nov|dez",
        DayOfWeek.Sunday, true,
        "Recurso|{0} linhas|{0} de {1} linhas|Semana de {0}|S|T|Agora|Começa {0}|Termina {0}|{0} h de trabalho|Marco|{0}% feito|Prazo|ultrapassado em|não cumprida|Repete: {0}|Calendário próprio: {0}|prioridade {0}|Arraste para definir o progresso|{0} h",
        "Não antes de {0}|Fixar em {0}|Começa {0}, mesmo fim|Termina {0}|A parte {0} começa {1}|Novo evento · {0}", dayMonth: "{d} de {m}");

    public static TimelineLocale Dutch { get; } = Make("nl", "Nederlands",
        "zondag|maandag|dinsdag|woensdag|donderdag|vrijdag|zaterdag", "zo|ma|di|wo|do|vr|za",
        "januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december", "jan|feb|mrt|apr|mei|jun|jul|aug|sep|okt|nov|dec",
        DayOfWeek.Monday, true,
        "Resource|{0} rijen|{0} van {1} rijen|Week van {0}|W|K|Nu|Begint {0}|Eindigt {0}|{0} u werk|Mijlpaal|{0}% klaar|Deadline|overschreden met|niet gehaald|Herhaalt: {0}|Eigen agenda: {0}|prioriteit {0}|Sleep om de voortgang in te stellen|{0} u",
        "Niet voor {0}|Vastzetten op {0}|Begint {0}, zelfde einde|Eindigt {0}|Deel {0} begint {1}|Nieuwe afspraak · {0}");

    public static TimelineLocale Swedish { get; } = Make("sv", "Svenska",
        "söndag|måndag|tisdag|onsdag|torsdag|fredag|lördag", "sön|mån|tis|ons|tor|fre|lör",
        "januari|februari|mars|april|maj|juni|juli|augusti|september|oktober|november|december", "jan|feb|mar|apr|maj|jun|jul|aug|sep|okt|nov|dec",
        DayOfWeek.Monday, true,
        "Resurs|{0} rader|{0} av {1} rader|Vecka från {0}|v.|K|Nu|Börjar {0}|Slutar {0}|{0} h arbete|Milstolpe|{0} % klart|Deadline|missad med|inte uppfyllt|Upprepas: {0}|Egen kalender: {0}|prioritet {0}|Dra för att ange hur mycket som är klart|{0} h",
        "Inte före {0}|Fäst {0}|Börjar {0}, samma slut|Slutar {0}|Del {0} börjar {1}|Ny händelse · {0}");

    public static TimelineLocale ChineseSimplified { get; } = Make("zh-Hans", "简体中文",
        "星期日|星期一|星期二|星期三|星期四|星期五|星期六", "周日|周一|周二|周三|周四|周五|周六",
        "一月|二月|三月|四月|五月|六月|七月|八月|九月|十月|十一月|十二月", "1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月",
        DayOfWeek.Monday, true,
        "资源|{0} 行|{1} 行中的 {0} 行|{0} 起的一周|第|季|现在|开始于 {0}|结束于 {0}|{0} 小时工作|里程碑|已完成 {0}%|截止日期|超出|未满足|重复：{0}|自有日历：{0}|优先级 {0}|拖动以设置完成程度|{0} 小时",
        "不早于 {0}|固定于 {0}|开始于 {0}，结束不变|结束于 {0}|第 {0} 部分开始于 {1}|新事件 · {0}", dayMonth: "{m}{d}日", monthYear: "{y}年{m}", dayTick: "{d}日 {w}");

    public static TimelineLocale Japanese { get; } = Make("ja", "日本語",
        "日曜日|月曜日|火曜日|水曜日|木曜日|金曜日|土曜日", "日|月|火|水|木|金|土",
        "1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月", "1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月",
        DayOfWeek.Sunday, true,
        "リソース|{0} 行|{1} 行中 {0} 行|{0} の週|第|Q|現在|開始 {0}|終了 {0}|作業 {0} 時間|マイルストーン|{0}% 完了|期限|超過|未達|繰り返し: {0}|固有のカレンダー: {0}|優先度 {0}|ドラッグして進捗を設定|{0} 時間",
        "{0} 以降|{0} に固定|開始 {0}（終了は同じ）|終了 {0}|パート {0} の開始 {1}|新しい予定 · {0}", dayMonth: "{m}{d}日", monthYear: "{y}年{m}", dayTick: "{d}日({w})");

    public static TimelineLocale Arabic { get; } = Make("ar", "العربية",
        "الأحد|الاثنين|الثلاثاء|الأربعاء|الخميس|الجمعة|السبت", "أحد|اثنين|ثلاثاء|أربعاء|خميس|جمعة|سبت",
        "يناير|فبراير|مارس|أبريل|مايو|يونيو|يوليو|أغسطس|سبتمبر|أكتوبر|نوفمبر|ديسمبر", "يناير|فبراير|مارس|أبريل|مايو|يونيو|يوليو|أغسطس|سبتمبر|أكتوبر|نوفمبر|ديسمبر",
        DayOfWeek.Saturday, false,
        "المورد|{0} صفوف|{0} من {1} صفوف|أسبوع {0}|أ|ر|الآن|يبدأ {0}|ينتهي {0}|{0} ساعة عمل|معلم|تم {0}٪|الموعد النهائي|متأخر بمقدار|لم يتحقق|يتكرر: {0}|تقويم خاص: {0}|الأولوية {0}|اسحب لتحديد نسبة الإنجاز|{0} س",
        "ليس قبل {0}|تثبيت في {0}|يبدأ {0}، النهاية نفسها|ينتهي {0}|الجزء {0} يبدأ {1}|حدث جديد · {0}", ampm: "ص|م", direction: TimelineDirection.Rtl);

    /// <summary>English and the ten shipped languages, in this order: en, de, fr, es, it, pt, nl, sv, zh-Hans, ja, ar.</summary>
    public static IReadOnlyList<TimelineLocale> All { get; } =
        [TimelineLocale.English, German, French, Spanish, Italian, Portuguese, Dutch, Swedish, ChineseSimplified, Japanese, Arabic];

    /// <summary>Registers every shipped language with <see cref="TimelineLocale.Register"/> (a host's own registered later wins).</summary>
    public static void RegisterAll()
    {
        foreach (var l in All)
        {
            if (l != TimelineLocale.English && TimelineLocale.Find(l.Name) is null)
            {
                TimelineLocale.Register(l);
            }
        }
    }
}

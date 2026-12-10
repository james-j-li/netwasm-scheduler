using Scheduling.Timeline;

namespace Scheduling.Locales;

// Português (pt): its own class, so that an app that uses only some languages carries only theirs.
internal static class PortugueseWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("pt", "Português",
        "domingo|segunda-feira|terça-feira|quarta-feira|quinta-feira|sexta-feira|sábado", "dom|seg|ter|qua|qui|sex|sáb",
        "janeiro|fevereiro|março|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro", "jan|fev|mar|abr|mai|jun|jul|ago|set|out|nov|dez",
        DayOfWeek.Sunday, true,
        """
        Recurso
        {0} linha|{0} linhas
        {0} de {1} linha|{0} de {1} linhas
        Semana de {0}
        S
        T
        Agora
        Começa {0}
        Termina {0}
        {0} h de trabalho
        Marco
        {0}% feito
        Prazo
        ultrapassado em
        não cumprida
        Repete: {0}
        Calendário próprio: {0}
        prioridade {0}
        Arraste para definir o progresso
        {0} h
        {0} min
        {0} dia|{0} dias
        Não antes de {0}
        Fixar em {0}
        Começa {0}, mesmo fim
        Termina {0}
        A parte {0} começa {1}
        Novo evento · {0}
        Arraste para outro evento para que ele espere por este (metade esquerda: o início; metade direita: o fim)
        Arraste para outro evento para prendê-lo ao início deste
        Novo nome
        Criaria um ciclo
        Já ligado
        Do início: solte na metade de início ou de fim de um evento
        Do fim: solte na metade de início ou de fim de um evento
        fim para início
        início para início
        fim para fim
        início para fim
        Tempo visível: Esquerda e Direita deslocam, Shift mais longe, + e - ampliam
        espera por {0}, {1} esperam por ele
        Com mais {0} recurso
        Com mais {0} recursos
        guiado pelo esforço
        Guiado pelo esforço
        em {0} partes
        folgas
        Fixado
        Quebra a ligação com “{0}” em {1}
        No caminho crítico
        Folga {0}
        Sobrepõe-se a outro evento neste recurso
        Começar não antes de
        Começar não depois de
        Terminar não antes de
        Terminar não depois de
        Tem de começar em
        Tem de terminar em
        O mais tarde possível
        O mais cedo possível
        cronograma de recursos
        Cronograma de recursos. Clique num evento: as setas movem-no, Shift mais longe, + e - mudam o trabalho, vírgula e ponto o progresso, [ e ] vão para os vizinhos, L e depois Enter liga-o a outro, F2 muda o nome, Delete apaga-o. Ctrl+clique ou Shift+arrastar seleciona vários; Ctrl+C, Ctrl+X e Ctrl+V copiam, cortam e colam. Arraste num espaço vazio para adicionar um evento, Alt+clique para um marco.
        Cronograma de recursos, só de leitura. Clique num evento para o selecionar; [ e ] vão para os vizinhos, Enter mostra-o.
        Recursos
        Arraste para ajustar a largura da tabela
        Arraste para ajustar a largura da coluna
        Ordenar por {0}
        Recolher a tabela à primeira coluna
        Mostrar todas as colunas da tabela
        Horas reservadas
        Eventos
        Visão geral
        {0} dos seus eventos se sobrepõem a outro
        Até {0} eventos se sobrepõem aqui; estão empilhados em {0} faixas
        {0} h reservadas de {1} h disponíveis no ecrã
        Histograma (H)
        Tempo reservado face à capacidade sob esta linha (H)
        Recolher
        Expandir
        Recolher {0}
        Expandir {0}
        {0}, grupo
        (nenhum)
        pausas
        {0} dias por semana
        “{0}” já não pode cumprir a sua regra ({1}): o que espera atrasa-o.
        Remover a restrição
        “{0}” perde a regra de data e vai para onde as ligações o põem.
        Fixar na data
        “{0}” fica em {1}; a ligação que o empurra fica quebrada, tracejada.
        “{0}” está fixado, por isso “{1}”, que espera por “{2}”, fica quebrado em {3} h de trabalho.
        Remover a ligação
        “{0}” já não espera por “{1}”.
        “{0}” sobrepõe-se agora a {1} em {2}.
        outro evento
        “{0}”
        Nivelar {0}
        O que se sobrepõe em {0} é atrasado até nada se sobrepor.
        Cancelar
        A alteração é desfeita; mais nada muda.
        Cancelado: {0}
        Removido “{0} → {1}” e ligado “{1} → {2}”
        Se “{0}” esperasse por “{1}”, fecharia um ciclo: {2}.
        Remover “{0} → {1}”
        Essa ligação sai: “{1}” já não espera por “{0}”, e “{2}” espera por “{1}”.
        Nenhuma ligação é criada.
        Não ligado: teria fechado um ciclo.
        Regras de “{0}” alteradas
        “{0}” pode ir para qualquer lado
        “{0}” tem de ficar {1}
        “{0}” está bloqueado
        “{0}” não pode mover-se no tempo
        “{0}” fica em {1}
        o trabalho de “{0}” é fixo
        o início de “{0}” é fixo
        “{0}” sobrepor-se-ia a “{1}”
        depois de {0}
        antes de {0}
        em {0}
         ou {0}
        no seu horário de trabalho
        O cronograma é só de leitura: nada pode ser alterado.
        Não permitido: {0}.
        {0}: 1 evento alterado. Motor {1} ms, desenho {2} ms.
        {0}: {3} eventos alterados. Motor {1} ms, desenho {2} ms.
        Arraste uma barra para a mover (cima e baixo mudam o recurso), as suas pontas para mudar o início ou o trabalho, um espaço vazio para adicionar um evento.
        Deslize para percorrer. Toque numa barra para ver as pegas, mantenha-a premida para a mover; mantenha premido um espaço vazio para adicionar um evento.
        “{0}” não pode esperar por si próprio.
        “{0}” já espera por “{1}”.
        Não ligado: se “{0}” esperasse por “{1}”, formar-se-ia um ciclo ({2}).
        Ligado ({0}): “{1}” espera por “{2}”{3}
        “{0}” espera por “{1}”, {2}
        sem desfasamento
        Desligado: “{0}” já não espera por “{1}” (Ctrl+Z repõe a ligação)
        A ligar a partir de “{0}”: vá ao evento que deve esperar por ele ([ ] ou as setas) e prima Enter. Esc cancela.
        A ligar a partir de “{0}”: vá ao evento que deve esperar por ele e prima Enter.
        Enter faz “{0}” esperar por “{1}”; Esc cancela.
        Vá primeiro a outro evento: “{0}” não pode esperar por si próprio.
        Ligação selecionada ({0}): “{1}” espera por “{2}”{3}
        .
        . Delete remove-a.
        . Delete remove-a, Enter edita-a.
        {0} eventos selecionados. Arraste um ou use as setas para os mover a todos; Delete apaga-os; Ctrl+C copia-os.
        “{0}” selecionado.
        “{0}” selecionado. As setas movem-no, + e - mudam o trabalho, [ e ] vão para os vizinhos, F2 muda o nome.
        Nada selecionado.
        Selecione primeiro um evento: Ctrl+A seleciona todos os do seu recurso.
        A caixa não tocou em nenhum evento.
        {0} eventos movidos
        {0} eventos apagados (Ctrl+Z recupera-os)
        Selecione primeiro os eventos a copiar.
        “{0}” copiado: Ctrl+V cola-o sob o ponteiro.
        {0} eventos e {1} ligações entre eles copiados: Ctrl+V cola-os sob o ponteiro.
        {0} evento cortado: Ctrl+V cola-o sob o ponteiro.
        {0} eventos cortados: Ctrl+V cola-os sob o ponteiro.
        Nada para colar: Ctrl+C copia os eventos selecionados.
        1 evento{0} colado em {1} (um Ctrl+Z retira-o)
        {2} eventos{0} colados em {1} (um Ctrl+Z retira-os)
         e 1 ligação
         e {0} ligações
        “{0}” está {1}% feito
        “{0}” editado
        “{0}” também está em {1}
        “{0}” já não está em {1}
        “{0}” ocupa {1}% de {2}
        “{0}”: {1}
        “{0}” é guiado pelo esforço
        “{0}” tem duração fixa
        “{0}” dividido em {1}
        “{0}” volta a ser uma só peça
        “{0}”: {1} h antes, {2} h depois
        “{0}” tem prioridade {1}
        Nada para nivelar com estas opções
        Nivelado: {0} movidos; o projeto termina {1} (antes {2})
        , {0} divididos
        “{0}” já está em {1}
        “{0}” movido em {1}
        Duas partes de “{0}” unidas
        Parte {0} de “{1}” movida
        {0} adicionado
        {0} renomeado para {1}
        {0} tem {1} evento: mova-o primeiro ou diga para onde vai.
        {0} tem {1} eventos: mova-os primeiro ou diga para onde vão.
        {0} removido
        Histograma de {0} mostrado (H na sua linha esconde-o).
        Histograma de {0} escondido.
        Todos os histogramas mostrados.
        Todos os histogramas escondidos.
        Linhas na sua própria ordem.
        Linhas ordenadas por {0}, ascendente.
        Linhas ordenadas por {0}, descendente.
        {0} recolhido: {1} linhas. Última recolha {2} ms.
        {0} expandido: {1} linhas. Última expansão {2} ms.
        {0} recolhido. Última recolha {1} ms.
        {0} expandido. Última expansão {1} ms.
        Seleção: toque nos eventos para os juntar ou retirar; toque num espaço vazio para terminar.
        Arraste “{0}”: fica fixado onde o largar.
        Arraste “{0}”: o evento inteiro move-se, todas as partes.
        A aplicação parou esse movimento.
        A aplicação parou esse redimensionamento.
        Selecionado {0} – {1} em {2}.
        Hoje ({0}) está fora do intervalo válido.
        Hoje ({0}) está fora deste cronograma.
        Hoje, {0}.
        As horas são mostradas em {0}.
        Calendários alterados, replaneado
        “{0}” movido para {1}
        “{0}” já não está fixado
        “{0}” fixado em {1} (Ctrl+Z desfaz)
        o calendário do seu recurso
        o seu próprio calendário
        prazo {0}
        sem prazo
        “{0}” definido para {1} h de trabalho
        “{0}” redimensionado para {1} h de trabalho
        “{0}” começa {1}, {2} h de trabalho
        Marco “{0}” adicionado em {1}, {2} (F2 muda o nome)
        “{0}” adicionado em {1}, {2}, {3} h (F2 muda o nome)
        “{0}” apagado (Ctrl+Z recupera-o)
        “{0}” renomeado para “{1}”
        A mudar o nome de “{0}”: Enter guarda o novo nome, Esc deixa-o como estava.
        “{0}” encontrado em {1}. As setas movem-no, + e - mudam o trabalho.
        Nenhum nome de evento contém “{0}”.
        Nada se sobrepõe: nada para nivelar
        {0} eventos sobrepostos nivelados ao atrasar {1}; o projeto termina {2} (antes {3})
        Desfeito “{0}”
        Refeito “{0}”
        Nenhuma ligação criada.
        “{0}” não pode começar mais cedo: está no início do projeto.
        “{0}” não pode começar mais cedo: espera por “{1}”.
        mover “{0}” para {1}
        mudar o trabalho de “{0}”
        mover o início de “{0}”
        adicionar um evento em {0}
        apagar “{0}”
        fazer “{0}” esperar por “{1}”
        remover a ligação de “{0}” para “{1}”
        mudar o progresso de “{0}”
        mudar o nome de “{0}”
        Adicionar um marco aqui
        Colar aqui
        Selecionar vários
        Mudar o nome
        Editar…
        Fixar onde o largar
        Desafixar
        Mover o evento inteiro
        Copiar
        Cortar
        Apagar
        Evento
        Início
        Fim
        Trabalho (h)
        Feito (%)
        Cronograma
        O cronograma como imagem
        O cronograma como imagem, parte {0} de {1}
        Novo evento
        Página {0} de {1}
        Dia inteiro
        +{0} mais
        Semana
        Dia
        Mês
        Semana {0}
        Sem.
        {0} a {1}
        {0} de {1}
        {0}
        Mostrando {0}
        “{0}” começa agora {1}
        “{0}” termina agora {1}
        “{0}” termina {1}: o fim passou para onde termina o seu horário de trabalho
        “{0}” ocupa agora o dia inteiro em {1}
        {0} está fora das datas que podem ser mostradas
        Eventos em {0}
        Fechar
        Sem eventos
        {0} evento|{0} eventos
        calendário
        As setas mudam de dia e de hora, Enter adiciona ou abre, Page Up e Page Down recuam e avançam
        Lista
        Hoje
        Amanhã
        Dia {0} de {1}
        A partir das {0}
        Até às {0}
        Cima e baixo passam de um evento a outro, Enter abre um, Page Up e Page Down recuam e avançam
        Ano
        {0}: {1}, {2}
        Menos
        Mais
        As setas mudam de dia, Enter abre o dia, Page Up e Page Down mudam de ano
        {0} dia|{0} dias
        {0} semana|{0} semanas
        Nenhum evento corresponde
        Um evento: {0}
        {0} evento|{0} eventos
        Sem tempo livre de {0} ou mais
        Um intervalo livre: {0}
        {0} intervalo livre de {1} ou mais: {2}|{0} intervalos livres de {1} ou mais, o primeiro {2}
        {0} h reservadas de {1} h ({2} %)
        Sobrecarga: {0} (até {1} dias)
        Ninguém está sobrecarregado
        Sem conflitos
        {0} conflito|{0} conflitos
        “{0}” e “{1}” sobrepõem-se em {2}
        “{0}” começa antes de “{1}” o permitir, por {2}
        “{0}” termina {1}, depois do seu prazo {2}
        “{0}” não pode cumprir a sua regra de data: {1}
        “{0}” está fora das datas permitidas
        “{0}” está fora da sua área permitida
        {0} evento no caminho crítico; o projeto termina {1}|{0} eventos no caminho crítico; o projeto termina {1}
        Sem caminho crítico
        Nada mudou
        {0} evento mudou|{0} eventos mudaram
        adicionado
        removido
        movido de {0}
        agora termina {0} (antes {1})
        movido de {0} para {1}
        renomeado de “{0}”
        “{0}” vai de {1} a {2}
        Não pode começar antes de {0}
        A sua regra de data: {0}
        Está fixado em {0}
        Espera por “{0}” ({1})
        Começa quando o projeto começa
        Espera por horário de trabalho no calendário de {0} até {1}
        As suas {0} de trabalho estendem-se por {1} com o tempo livre pelo meio
        Pode atrasar {0} antes de o fim do projeto mudar
        Está no caminho crítico: qualquer atraso move o fim do projeto
        Atrasa {0}
        Cumpre o seu prazo {0}
        Falha o seu prazo {0} por {1}
        Conflito: {0}
        {0} % feito
        não iniciado
        em curso
        feito
        atrasado
        em risco
        Mover “{0}” para {1}
        Dar “{0}” a {1}
        Fazer “{0}” durar {1}
        Adicionar “{0}” para {1} em {2}
        Remover “{0}”
        Nivelar {0} evento|Nivelar {0} eventos
        Mover “{0}” para o tempo livre de {1}
        Mais {0} evento move-se com ele|Mais {0} eventos movem-se com ele
        resolve {0} conflito|resolve {0} conflitos
        cria {0} novo conflito|cria {0} novos conflitos
        Não é possível: {0}
        o plano é só de leitura
        “{0}” está bloqueado
        “{0}” não pode mover-se no tempo
        “{0}” fica em {1}
        a duração de “{0}” é fixa
        a aplicação não o permite
        ficaria fora das datas permitidas
        poria “{0}” fora da sua área permitida
        “{0}” não pode sobrepor-se a outro evento
        Não existe o evento {0}
        Não existe o recurso {0}
        Nada para nivelar
        Nada para resolver
        À espera de que a pessoa aceite
        Aceite: {0}
        Recusado: {0}
        Não há proposta para aceitar
        Proposto
        Minha agenda
        A seguir
        Começa em {0}
        Termina em {0}
        Em andamento
        Livre {0}
        Nada marcado
        Nada mais hoje
        Nada neste dia
        Dia de folga
        Ausência
        Aguardando resposta
        Aprovado
        Recusado
        Começar
        Concluído
        “{0}” começado
        “{0}” concluído
        “{0}” com {1}% feito
        Nota
        Nota salva para “{0}”
        Salvar
        Cancelar
        Fechar
        Pedir troca
        Troca pedida para “{0}”
        Troca: {0}
        Entendi
        Visto: “{0}”
        Novo
        Movido
        Antes {0}
        Removido: “{0}”
        1 mudança desde a sua última visita
        {0} mudança desde a sua última visita|{0} mudanças desde a sua última visita
        Nenhuma mudança desde a sua última visita
        Marcar tudo como visto
        Todas as mudanças vistas
        Pedir ausência
        Motivo
        Enviar
        Ausência pedida: {0}
        {0} ocupadas
        Semana anterior
        Próxima semana
        Mês anterior
        Próximo mês
        Agenda
        3 dias
        Progresso
        De
        Até
        “{0}” começa em {1}
        Agora
        Com {0}
        Encerrado
        {0}: {1}
        Hoje, a semana e o mês. Deslize a faixa da semana para mudar de semana; toque num evento para ver o que pode fazer.
        Não permitido: “{0}”
        """, dayMonth: "{d} de {m}", plurals: PluralRule.OneUpToTwo);
}

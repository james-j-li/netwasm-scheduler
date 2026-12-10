using Scheduling.Timeline;

namespace Scheduling.Locales;

// Español (es): its own class, so that an app that uses only some languages carries only theirs.
internal static class SpanishWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("es", "Español",
        "domingo|lunes|martes|miércoles|jueves|viernes|sábado", "dom|lun|mar|mié|jue|vie|sáb",
        "enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|octubre|noviembre|diciembre", "ene|feb|mar|abr|may|jun|jul|ago|sept|oct|nov|dic",
        DayOfWeek.Monday, true,
        """
        Recurso
        {0} fila|{0} filas
        {0} de {1} fila|{0} de {1} filas
        Semana del {0}
        S
        T
        Ahora
        Empieza {0}
        Termina {0}
        {0} h de trabajo
        Hito
        {0} % hecho
        Fecha límite
        superada por
        no cumplida
        Se repite: {0}
        Calendario propio: {0}
        prioridad {0}
        Arrastra para indicar el avance
        {0} h
        {0} min
        {0} día|{0} días
        No antes de {0}
        Fijar el {0}
        Empieza {0}, mismo fin
        Termina {0}
        La parte {0} empieza {1}
        Nuevo evento · {0}
        Arrastra a otro evento para que espere a este (mitad izquierda: su inicio; mitad derecha: su fin)
        Arrastra a otro evento para atarlo al inicio de este
        Nombre nuevo
        Formaría un bucle
        Ya enlazado
        Desde el inicio: suelta en la mitad de inicio o de fin de un evento
        Desde el fin: suelta en la mitad de inicio o de fin de un evento
        fin a inicio
        inicio a inicio
        fin a fin
        inicio a fin
        Tiempo visible: Izquierda y Derecha desplazan, Mayús más lejos, + y - acercan
        espera a {0}, {1} lo esperan
        Con {0} recurso más
        Con {0} recursos más
        según esfuerzo
        Según esfuerzo
        en {0} partes
        márgenes
        Fijado
        Rompe el enlace con «{0}» por {1}
        En la ruta crítica
        Holgura {0}
        Se solapa con otro evento de este recurso
        Empezar no antes del
        Empezar no después del
        Terminar no antes del
        Terminar no después del
        Debe empezar el
        Debe terminar el
        Lo más tarde posible
        Lo antes posible
        cronograma de recursos
        Cronograma de recursos. Haz clic en un evento: las flechas lo mueven, Mayús más lejos, + y - cambian su trabajo, coma y punto su avance, [ y ] van a sus vecinos, L y luego Intro lo enlaza con otro, F2 lo renombra, Supr lo borra. Ctrl+clic o Mayús+arrastrar selecciona varios; Ctrl+C, Ctrl+X y Ctrl+V copian, cortan y pegan. Arrastra en un espacio vacío para añadir un evento, Alt+clic para un hito.
        Cronograma de recursos, de solo lectura. Haz clic en un evento para seleccionarlo; [ y ] van a sus vecinos, Intro lo trae a la vista.
        Recursos
        Arrastra para cambiar el ancho de la tabla
        Arrastra para cambiar el ancho de la columna
        Ordenar por {0}
        Plegar la tabla a su primera columna
        Mostrar todas las columnas de la tabla
        Horas reservadas
        Eventos
        Vista general
        {0} de sus eventos se solapan con otro
        Hasta {0} eventos se solapan aquí; se apilan en {0} carriles
        {0} h reservadas de {1} h disponibles en pantalla
        Histograma (H)
        Tiempo reservado frente a capacidad bajo esta fila (H)
        Plegar
        Desplegar
        Plegar {0}
        Desplegar {0}
        {0}, grupo
        (ninguno)
        pausas
        {0} días por semana
        «{0}» ya no puede cumplir su regla ({1}): lo que espera lo retrasa.
        Quitar la restricción
        «{0}» pierde su regla de fecha y va donde lo ponen sus enlaces.
        Fijarlo en su fecha
        «{0}» se queda el {1}; el enlace que lo empuja se rompe y se dibuja discontinuo.
        «{0}» está fijado, así que «{1}», que espera a «{2}», se rompe por {3} h de trabajo.
        Quitar el enlace
        «{0}» ya no espera a «{1}».
        «{0}» ahora se solapa con {1} en {2}.
        otro evento
        «{0}»
        Nivelar {0}
        Lo que se solapa en {0} se retrasa hasta que nada se solape.
        Cancelar
        Se deshace el cambio; nada más cambia.
        Cancelado: {0}
        Quitado «{0} → {1}» y enlazado «{1} → {2}»
        Si «{0}» esperara a «{1}», cerraría un bucle: {2}.
        Quitar «{0} → {1}»
        Ese enlace se va: «{1}» ya no espera a «{0}», y «{2}» espera a «{1}».
        No se crea ningún enlace.
        No enlazado: habría cerrado un bucle.
        Reglas de «{0}» cambiadas
        «{0}» puede ir a cualquier parte
        «{0}» debe quedarse {1}
        «{0}» está bloqueado
        «{0}» no puede moverse en el tiempo
        «{0}» se queda en {1}
        el trabajo de «{0}» es fijo
        el inicio de «{0}» es fijo
        «{0}» se solaparía con «{1}»
        después del {0}
        antes del {0}
        en {0}
         o {0}
        en su horario laboral
        El cronograma es de solo lectura: no se puede cambiar nada.
        No permitido: {0}.
        {0}: 1 evento cambiado. Motor {1} ms, renderizado {2} ms.
        {0}: {3} eventos cambiados. Motor {1} ms, renderizado {2} ms.
        Arrastra una barra para moverla (arriba y abajo cambian el recurso), sus bordes para cambiar su inicio o su trabajo, o un espacio vacío para añadir un evento.
        Desliza para desplazarte. Toca una barra para ver sus asas, mantenla pulsada para moverla; mantén pulsado un espacio vacío para añadir un evento.
        «{0}» no puede esperarse a sí mismo.
        «{0}» ya espera a «{1}».
        No enlazado: si «{0}» esperara a «{1}», se formaría un bucle ({2}).
        Enlazado ({0}): «{1}» espera a «{2}»{3}
        «{0}» espera a «{1}», {2}
        sin desfase
        Enlace quitado: «{0}» ya no espera a «{1}» (Ctrl+Z vuelve a poner el enlace)
        Enlazando desde «{0}»: ve al evento que debe esperarlo ([ ] o las flechas) y pulsa Intro. Esc cancela.
        Enlazando desde «{0}»: ve al evento que debe esperarlo y pulsa Intro.
        Intro hace que «{0}» espere a «{1}»; Esc cancela.
        Ve antes a otro evento: «{0}» no puede esperarse a sí mismo.
        Enlace seleccionado ({0}): «{1}» espera a «{2}»{3}
        .
        . Supr lo quita.
        . Supr lo quita, Intro lo edita.
        {0} eventos seleccionados. Arrastra uno o usa las flechas para moverlos todos; Supr los borra; Ctrl+C los copia.
        «{0}» seleccionado.
        «{0}» seleccionado. Las flechas lo mueven, + y - cambian su trabajo, [ y ] van a sus vecinos, F2 lo renombra.
        Nada seleccionado.
        Selecciona antes un evento: Ctrl+A selecciona todos los de su recurso.
        El recuadro no tocó ningún evento.
        {0} eventos movidos
        {0} eventos borrados (Ctrl+Z los recupera)
        Selecciona antes los eventos que quieres copiar.
        «{0}» copiado: Ctrl+V lo pega bajo el puntero.
        {0} eventos y {1} enlaces entre ellos copiados: Ctrl+V los pega bajo el puntero.
        {0} evento cortado: Ctrl+V lo pega bajo el puntero.
        {0} eventos cortados: Ctrl+V los pega bajo el puntero.
        Nada que pegar: Ctrl+C copia los eventos seleccionados.
        1 evento{0} pegado en {1} (un Ctrl+Z lo quita)
        {2} eventos{0} pegados en {1} (un Ctrl+Z los quita)
         y 1 enlace
         y {0} enlaces
        «{0}» está hecho al {1} %
        «{0}» editado
        «{0}» también está en {1}
        «{0}» ya no está en {1}
        «{0}» ocupa el {1} % de {2}
        «{0}»: {1}
        «{0}» va según esfuerzo
        «{0}» tiene duración fija
        «{0}» dividido el {1}
        «{0}» vuelve a ser una sola pieza
        «{0}»: {1} h antes, {2} h después
        «{0}» tiene prioridad {1}
        Nada que nivelar con estas opciones
        Nivelado: {0} movidos; el proyecto termina {1} (antes {2})
        , {0} divididos
        «{0}» ya está en {1}
        «{0}» movido en {1}
        Dos partes de «{0}» unidas
        Parte {0} de «{1}» movida
        {0} añadido
        {0} renombrado como {1}
        {0} tiene {1} evento: muévelo antes o di adónde va.
        {0} tiene {1} eventos: muévelos antes o di adónde van.
        {0} quitado
        Histograma de {0} mostrado (H en su fila lo oculta).
        Histograma de {0} oculto.
        Todos los histogramas mostrados.
        Todos los histogramas ocultos.
        Filas en su propio orden.
        Filas ordenadas por {0}, ascendente.
        Filas ordenadas por {0}, descendente.
        {0} plegado: {1} filas. Último plegado {2} ms.
        {0} desplegado: {1} filas. Último desplegado {2} ms.
        {0} plegado. Último plegado {1} ms.
        {0} desplegado. Último desplegado {1} ms.
        Seleccionando: toca eventos para añadirlos o quitarlos; toca un espacio vacío al terminar.
        Arrastra «{0}»: queda fijado donde lo sueltes.
        Arrastra «{0}»: se mueve el evento entero, todas sus partes.
        La aplicación detuvo ese movimiento.
        La aplicación detuvo ese cambio de tamaño.
        Seleccionado {0} – {1} en {2}.
        Hoy ({0}) está fuera del rango válido.
        Hoy ({0}) está fuera de este cronograma.
        Hoy, {0}.
        Las horas se muestran en {0}.
        Calendarios cambiados, replanificado
        «{0}» movido a {1}
        «{0}» ya no está fijado
        «{0}» fijado el {1} (Ctrl+Z lo deshace)
        el calendario de su recurso
        su propio calendario
        fecha límite {0}
        sin fecha límite
        «{0}» puesto en {1} h de trabajo
        «{0}» redimensionado a {1} h de trabajo
        «{0}» empieza {1}, {2} h de trabajo
        Hito «{0}» añadido en {1}, {2} (F2 lo renombra)
        «{0}» añadido en {1}, {2}, {3} h (F2 lo renombra)
        «{0}» borrado (Ctrl+Z lo recupera)
        «{0}» renombrado como «{1}»
        Renombrando «{0}»: Intro guarda el nombre nuevo, Esc lo deja como estaba.
        «{0}» encontrado en {1}. Las flechas lo mueven, + y - cambian su trabajo.
        Ningún nombre de evento contiene «{0}».
        Nada se solapa: nada que nivelar
        {0} eventos solapados nivelados retrasando {1}; el proyecto termina {2} (antes {3})
        Deshecho «{0}»
        Rehecho «{0}»
        No se creó ningún enlace.
        «{0}» no puede empezar antes: está al inicio del proyecto.
        «{0}» no puede empezar antes: espera a «{1}».
        mover «{0}» a {1}
        cambiar el trabajo de «{0}»
        mover el inicio de «{0}»
        añadir un evento en {0}
        borrar «{0}»
        hacer que «{0}» espere a «{1}»
        quitar el enlace de «{0}» a «{1}»
        cambiar el avance de «{0}»
        renombrar «{0}»
        Añadir un hito aquí
        Pegar aquí
        Seleccionar varios
        Renombrar
        Editar…
        Fijar donde lo suelte
        Quitar fijación
        Mover el evento entero
        Copiar
        Cortar
        Borrar
        Evento
        Inicio
        Fin
        Trabajo (h)
        Hecho (%)
        Cronograma
        El cronograma como imagen
        El cronograma como imagen, parte {0} de {1}
        Nuevo evento
        Página {0} de {1}
        Todo el día
        +{0} más
        Semana
        Día
        Mes
        Semana {0}
        Sem.
        {0} al {1}
        {0} {1}
        {0}
        Mostrando {0}
        «{0}» ahora empieza {1}
        «{0}» ahora termina {1}
        «{0}» termina {1}: el final se movió a donde termina su horario de trabajo
        «{0}» ahora dura todo el día el {1}
        {0} está fuera de las fechas que se pueden mostrar
        Eventos del {0}
        Cerrar
        Sin eventos
        {0} evento|{0} eventos
        calendario
        Las flechas cambian de día y de hora, Intro añade o abre, Re Pág y Av Pág retroceden y avanzan
        Lista
        Hoy
        Mañana
        Día {0} de {1}
        Desde las {0}
        Hasta las {0}
        Arriba y abajo pasan de una cita a otra, Intro abre una, Re Pág y Av Pág retroceden y avanzan
        Año
        {0}: {1}, {2}
        Menos
        Más
        Las flechas cambian de día, Intro abre el día, Re Pág y Av Pág cambian de año
        {0} día|{0} días
        {0} semana|{0} semanas
        Ningún evento coincide
        Un evento: {0}
        {0} evento|{0} eventos
        No hay tiempo libre de {0} o más
        Un hueco libre: {0}
        {0} hueco libre de {1} o más: {2}|{0} huecos libres de {1} o más, el primero {2}
        {0} h reservadas de {1} h ({2} %)
        Sobrecarga: {0} (hasta {1} días)
        Nadie está sobrecargado
        Sin conflictos
        {0} conflicto|{0} conflictos
        «{0}» y «{1}» se solapan en {2}
        «{0}» empieza antes de lo que «{1}» permite, por {2}
        «{0}» termina {1}, después de su plazo {2}
        «{0}» no puede cumplir su regla de fecha: {1}
        «{0}» está fuera de las fechas permitidas
        «{0}» está fuera de su zona permitida
        {0} evento en la ruta crítica; el proyecto termina {1}|{0} eventos en la ruta crítica; el proyecto termina {1}
        Sin ruta crítica
        No ha cambiado nada
        {0} evento cambió|{0} eventos cambiaron
        añadido
        eliminado
        movido desde {0}
        ahora termina {0} (antes {1})
        movido de {0} a {1}
        renombrado desde «{0}»
        «{0}» va de {1} a {2}
        No puede empezar antes de {0}
        Su regla de fecha: {0}
        Está fijado en {0}
        Espera a «{0}» ({1})
        Empieza cuando empieza el proyecto
        Espera horas laborables en el calendario de {0} hasta {1}
        Sus {0} de trabajo abarcan {1} con el tiempo libre entre medias
        Puede retrasarse {0} antes de que se mueva el fin del proyecto
        Está en la ruta crítica: cualquier retraso mueve el fin del proyecto
        Retiene {0}
        Cumple su plazo {0}
        Incumple su plazo {0} por {1}
        Conflicto: {0}
        {0} % hecho
        sin empezar
        en curso
        hecho
        retrasado
        en riesgo
        Mover «{0}» a {1}
        Dar «{0}» a {1}
        Hacer que «{0}» dure {1}
        Añadir «{0}» para {1} el {2}
        Eliminar «{0}»
        Nivelar {0} evento|Nivelar {0} eventos
        Mover «{0}» al tiempo libre del {1}
        {0} evento más se mueve con él|{0} eventos más se mueven con él
        resuelve {0} conflicto|resuelve {0} conflictos
        crea {0} conflicto nuevo|crea {0} conflictos nuevos
        No es posible: {0}
        la planificación es de solo lectura
        «{0}» está bloqueado
        «{0}» no puede moverse en el tiempo
        «{0}» se queda en {1}
        la duración de «{0}» es fija
        la aplicación no lo permite
        quedaría fuera de las fechas permitidas
        dejaría «{0}» fuera de su zona permitida
        «{0}» no puede solaparse con otro evento
        No existe el evento {0}
        No existe el recurso {0}
        Nada que nivelar
        Nada que resolver
        Esperando a que la persona acepte
        Aceptado: {0}
        Rechazado: {0}
        No hay ninguna propuesta que aceptar
        Propuesto
        Mi agenda
        A continuación
        Empieza en {0}
        Termina en {0}
        En curso
        Libre {0}
        Nada previsto
        Nada más hoy
        Nada este día
        Día libre
        Ausencia
        Esperando respuesta
        Aprobado
        Rechazado
        Empezar
        Hecho
        «{0}» empezado
        «{0}» terminado
        «{0}» al {1} %
        Nota
        Nota guardada para «{0}»
        Guardar
        Cancelar
        Cerrar
        Pedir un cambio
        Cambio pedido para «{0}»
        Cambio: {0}
        Entendido
        Visto: «{0}»
        Nuevo
        Movido
        Antes {0}
        Eliminado: «{0}»
        1 cambio desde tu última visita
        {0} cambio desde tu última visita|{0} cambios desde tu última visita
        Ningún cambio desde tu última visita
        Marcar todo como visto
        Todos los cambios vistos
        Pedir una ausencia
        Motivo
        Enviar
        Ausencia pedida: {0}
        {0} ocupadas
        Semana anterior
        Semana siguiente
        Mes anterior
        Mes siguiente
        Agenda
        3 días
        Progreso
        Desde
        Hasta
        «{0}» empieza en {1}
        Ahora
        Con {0}
        Pasado
        {0}: {1}
        Hoy, la semana y el mes. Desliza la franja de la semana para cambiar de semana; toca un evento para ver qué puedes hacer.
        No permitido: «{0}»
        """, dayMonth: "{d} {m}");
}

<p align="center"><img src="docs/logo.png" width="128" alt="GlucoWin"></p>

<h1 align="center">GlucoWin <sup>Beta pública</sup></h1>
<p align="center"><a href="README.md">English</a> · <b>Español</b></p>

<p align="center"><b>Tu glucosa siempre a la vista en el PC con Windows.</b></p>
<p align="center">🌐 <a href="https://glucowin.macuha.com/"><b>Sitio web: glucowin.macuha.com</b></a> (en inglés)</p>

> [!NOTE]
> **GlucoWin es un fork de [Jaam196/GlucoPC](https://github.com/Jaam196/GlucoPC)**, el GlucoPC original creado por Jaam196. Todo el mérito de la aplicación original es de ese proyecto. Este fork también se llamaba GlucoPC hasta la versión 2.8.0, cuando pasó a llamarse GlucoWin para que no se confunda con el original (consulta [Si vienes de GlucoPC](#si-vienes-de-glucopc)).
>
> Este fork lo mantiene por separado [marhgilbm](https://github.com/marhgilbm). Añade correcciones de seguridad, un instalador integrado con actualizaciones automáticas, un Panel rediseñado con nuevos gráficos y estadísticas, historial durante el tiempo que quieras, exportación a CSV y PDF, traducción al filipino y más: consulta **[Novedades de este fork](#novedades-de-este-fork)**. Las correcciones de seguridad y del instalador también se han ofrecido al proyecto original en la [pull request #3](https://github.com/Jaam196/GlucoPC/pull/3).
>
> Las descargas de esta página son las versiones propias de este fork. Para la versión original, consulta [las versiones del proyecto original](https://github.com/Jaam196/GlucoPC/releases).

> [!WARNING]
> **GlucoWin está en beta pública.** Las lecturas pueden llegar tarde o faltar, y las alertas pueden fallar. Sigue usando la app oficial de tu MCG o tu receptor. No dependas de GlucoWin para decisiones de tratamiento ni para alertas de emergencia.

<p align="center">
<a href="../../releases/latest"><b>⬇ Descargar GlucoWin (beta pública)</b></a>
<br><sub><a href="#-beta-pública-límites-conocidos">Límites conocidos</a> · <a href="https://glucowin.macuha.com/terms/">Términos y condiciones (en inglés)</a> · <a href="https://glucowin.macuha.com/privacy/">Política de privacidad (en inglés)</a> · <a href="../../issues">Ayuda y comentarios</a></sub>
<br><sub>⚠ Sin firma digital: Windows o tu antivirus pueden avisarte. <a href="#si-windows-o-tu-antivirus-avisan">Qué hacer</a> · 🛡 <a href="https://www.virustotal.com/gui/url/1bccfa249907ecdd3ec806c432aa6ddd241c477536ab7107c034c8fb2d2dcb39/detection">Análisis de URL en VirusTotal</a></sub>
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="El overlay de GlucoWin: el número de glucosa se anima cuando la glucosa está alta"></p>

## 🧪 Beta pública: límites conocidos

GlucoWin aún está en desarrollo y se mantiene en el tiempo libre del mantenedor.

- **Las lecturas pueden llegar tarde o faltar.** Dependen de tu conexión, de tu PC y de los servicios de glucosa, que pueden cambiar o bloquear su conexión sin aviso.
- **Las alertas pueden fallar.** Dependen del sonido, las notificaciones, la suspensión y la energía de Windows. Mantén activadas las alarmas de tu app oficial o tu receptor, sobre todo de noche.
- **Los informes son estimaciones,** no resultados de laboratorio.
- **La ayuda se da en la medida de lo posible,** sin plazos de respuesta ni servicio de emergencias. En una emergencia, llama a los servicios de emergencia de tu zona.
- **Antes de usarlo,** GlucoWin te pide leer y aceptar sus [Términos y condiciones](https://glucowin.macuha.com/terms/) (en inglés; ver también la [Política de privacidad](https://glucowin.macuha.com/privacy/)). No se inicia nada hasta que aceptas.

Informa de problemas e ideas en [Issues](../../issues). No incluyas contraseñas, datos personales, lecturas de glucosa ni capturas con información de salud. Para problemas de seguridad, usa el [aviso privado](SECURITY.md).

## ⭐ Lo más destacado

- 🩸 **Siempre a la vista**: un pequeño overlay muestra tu glucosa, la tendencia y la hora encima de juegos, vídeos y trabajo, sin tener que coger el móvil.
- 🔔 **Alarmas que se notan**: bajadas, subidas, cambios rápidos y falta de datos, con sonido, animaciones llamativas en el overlay, o ambas cosas.
- 📊 **Un Panel completo**: historial de hasta un año o más, tiempo en rango, media por hora, GMI y variabilidad, todas las lecturas por día o por intervalo de fechas, y las cifras exactas al pasar el ratón.
- 🖨️ **Informes en PDF listos para imprimir**: guarda cualquier informe en PDF, con el gráfico en una página blanca y su tabla de datos a continuación, listo para imprimir, enviar por correo o llevar a tu consulta de diabetes.
- 📡 **Funciona con tu sensor**: FreeStyle Libre (LibreLinkUp), Dexcom Share, Medtrum y Nightscout (también Juggluco y xDrip+).
- 👨‍👩‍👧 **Sigue a varias personas**: cada una con su cuenta, su historial y sus alarmas. Elige a una persona en el Panel para ver sus lecturas, estadísticas e informes, y ve a todas a la vez en el overlay.
- 🔄 **Se actualiza sola**: la copia instalada comprueba al abrirse, como mucho una vez al día, y pregunta antes de instalar una versión nueva.
- 🔒 **Privada**: tus datos se quedan en tu PC. GlucoWin lee tus lecturas del servicio en el que inicias sesión y las guarda solo en tu ordenador: nunca las sube ni las comparte con nadie más, y no envía datos de uso. Las contraseñas se cifran con tu cuenta de Windows, y tu historial de glucosa también, por defecto. Además, no aparece cuando compartes pantalla en Teams, Zoom o Discord. [Detalles](#-política-de-privacidad)
- 🌍 **13 idiomas** y **15 temas**, gratis y de código abierto.

---

## 👋 Una herramienta nueva: ¡pruébala y cuéntanos!

GlucoWin es una **herramienta nueva** y gratuita, hecha con cariño para quienes pasamos muchas horas delante del ordenador (trabajando, estudiando o jugando) y queremos ver la glucosa **sin coger el móvil**.

Nos encantaría que la probaras. Todas las opiniones son bienvenidas, y no hace falta saber programar para ayudar:

- 💬 **Ideas, dudas o simplemente contarnos qué tal**: abre un [Issue](../../issues/new/choose). Elige **Idea o mejora** para ideas, o un *issue* en blanco para dudas.
- 🐞 **Si algo falla**: abre un [Issue](../../issues/new/choose) diciendo tu versión de Windows, tu fuente de datos (LibreLinkUp, Dexcom, Nightscout…) y qué ha pasado. **Nunca pongas tu contraseña ni datos personales.**
- 🌍 **Traducciones**: si ves un texto raro en tu idioma, dínoslo o mejóralo tú.

¡Gracias por probarla! 💙

---

## 🙏 Gracias a GlucoDataHandler

GlucoWin existe gracias a **[GlucoDataHandler](https://github.com/pachi81/GlucoDataHandler)**, la app de Android de **Michael Pach ([@pachi81](https://github.com/pachi81))**, que es el **creador original** de la idea y de la forma de leer los datos de LibreLinkUp, Dexcom Share, Medtrum y Nightscout.
GlucoWin **no es una app oficial** de GlucoDataHandler: es una versión **para PC (Windows)** hecha desde cero e inspirada en ella. Si usas Android, usa y apoya GlucoDataHandler. ¡Muchas gracias, pachi81! 💙

## 🤖 Hecho con Claude

Esta aplicación se creó conversando con **Claude** (Anthropic), sin escribir el código a mano. Es una aplicación **terminada y funcional**, pero **se puede mejorar**: cualquiera puede descargarla, estudiarla, modificarla y crear su propia versión. Las mejoras, traducciones y correcciones son bienvenidas (*issues* y *pull requests*).

## 🔍 Auditado de forma independiente por ChatGPT

El código de GlucoWin lo revisa **otra IA**: **ChatGPT** (OpenAI) audita el código fuente que escribe Claude. Hasta ahora, eso son varias rondas de auditorías de seguridad y privacidad y tres rondas de auditorías de los cálculos.

**Por qué importa auditar.** GlucoWin maneja cosas delicadas: tus lecturas de glucosa, las contraseñas de tus cuentas de glucosa y cifras como el GMI y el tiempo en rango que puedes mirar para entender tu diabetes. Un fallo ahí no es solo una molestia: podría exponer tus datos o mostrar un número equivocado. Un código que funciona cuando lo pruebas puede fallar en situaciones que nadie probó, así que alguien más tiene que buscarlas a propósito.

**Por qué otra IA.** Quien escribe el código, sea una persona o una IA, suele pasar por alto las mismas cosas al revisarlo, porque lo revisa con las mismas suposiciones con las que lo escribió. Una IA entrenada de otra forma, por otra empresa, tiene otros puntos ciegos y se hace otras preguntas. Funciona como una segunda opinión de otro médico: es más útil cuando no viene del que dio la primera.

**Cómo funciona:**
1. ChatGPT revisa el código fuente y anota cada problema que encuentra.
2. Claude reproduce cada hallazgo antes de corregirlo, para no "arreglar" nada que no estuviera roto de verdad. Luego añade una prueba automática que fallaría si el problema volviera. GlucoWin tiene ya unas 3.000 de estas comprobaciones, que se ejecutan con cada cambio.
3. Las correcciones vuelven a ChatGPT en la siguiente ronda de auditoría.

Los informes son públicos en [docs/dev](docs/dev): qué se encontró, cómo se corrigió y cómo se probó.

**Lo que esto no significa.** Estas auditorías las hace una IA, no una empresa profesional de seguridad. No son una certificación, no pueden garantizar que la app no tenga fallos y no son una validación clínica de sus cifras. GlucoWin sigue siendo una **beta pública** y una pantalla complementaria: tu app del MCG, tu receptor o tu glucómetro siguen siendo la referencia.

## ✨ Funciones

### Novedades de este fork

**Informes** (una tarjeta con una lista desplegable de informes, con sus propias fechas, aparte de las de la tarjeta Estadísticas, una explicación ⓘ, cifras al pasar el ratón, ⤢ ampliar, ↓ exportar a CSV y guardar como PDF)

| | |
|---|---|
| 📅 **Lecturas por día / por intervalo de fechas** | Todas las lecturas de un día o entre dos fechas cualesquiera, sin promedios, elegidas en un calendario con los colores del tema. |
| 📈 **GMI por día** | Cómo cambia tu GMI de 14 días de un día a otro ("Datos insuficientes" si no hay lecturas suficientes). |
| 🩺 **Perfil de glucosa (AGP)** | Tu día típico: la mediana y la dispersión de tus lecturas a cada hora, el informe que usan las consultas de diabetes. |
| 📉 **Bajas y altas por día** | Cuántas veces al día la glucosa estuvo baja o alta durante al menos 15 minutos, y cuánto tiempo. |
| 🕒 **En rango por hora del día** | Barras apiladas de bajo / en rango / alto para cada hora: a qué horas suelen ocurrir las bajadas y las subidas. |
| 📆 **Por día de la semana** | Las mismas barras apiladas para cada día de la semana, con la media y el número de lecturas. |
| ⏰ **Media por hora del día** | La media de la glucosa de cada hora en cualquier intervalo de fechas. |
| 📶 **Rango diario** | Una barra por día de la lectura más baja a la más alta, en los colores del rango, con una marca en la media. |
| 📊 **Distribución** | Un histograma de tus lecturas por valor, con tu rango objetivo sombreado. |

**Panel**

| | |
|---|---|
| 🧭 **Diseño renovado** | Una columna de Estadísticas junto al Historial, con Estadísticas e Informes de tamaño parecido, y todo cabe en la ventana sin desplazarse. |
| 🍩 **Estadísticas** | Un anillo de tiempo en rango, media, GMI (% y mmol/mol), variabilidad y desviación estándar, cada una con su explicación ⓘ, con su propio periodo de 3 horas a todo. |
| 📉 **Gráfico del historial más largo** | Periodos de hasta 1 año o todo, con los periodos largos promediados de forma que las bajadas y subidas sigan viéndose. |
| 🖱️ **Cifras al pasar el ratón** | Señala cualquier gráfico para ver el valor exacto, la hora o el número de lecturas. |
| 📄 **Exportar a CSV** | Guarda las lecturas del gráfico del historial, o las cifras de cualquier informe, para Excel o tu médico. |
| 🖨️ **Guardar un informe en PDF** | El informe en una página blanca, listo para imprimir o llevar a la consulta, con su tabla de datos en las páginas siguientes. |
| ☰ **Menú lateral plegable** | Pliega el menú a solo iconos para tener más espacio. |
| 🖱️ **Doble clic en el overlay** | Abre el Panel directamente. |

**Datos, instalación y actualizaciones**

| | |
|---|---|
| 🗂️ **Historial durante el tiempo que quieras** | Días, meses, años o ilimitado, en lugar de 8 días fijos, en un archivo de historial más rápido. |
| 🏷️ **Nombre y logo nuevos** | GlucoPC ahora se llama GlucoWin y tiene su propio logo, para que no se confunda con el original. Un GlucoPC instalado se traslada solo, con toda su configuración y su historial ([Si vienes de GlucoPC](#si-vienes-de-glucopc)). |
| 📦 **Instalador integrado** | Se instala en tu carpeta de usuario y aparece en las aplicaciones instaladas de Windows; sin scripts que los antivirus marquen. |
| 🔄 **Actualizaciones automáticas** | Una comprobación diaria que pregunta primero, y luego descarga, verifica e instala la versión nueva por sí sola, y vuelve a abrirse en el Panel. |
| 🔒 **Seguridad** | Actualizaciones automáticas firmadas, historial de glucosa cifrado con copia de seguridad y restauración, usuarios y tokens cifrados, comprobaciones más seguras de Nightscout y de los servidores, un historial aparte cuando cambias de cuenta, un borrado del historial que dice exactamente qué hizo, y ningún valor de glucosa, contraseña ni nombre en los registros. |
| 📖 **[Guía de configuración de fuentes](docs/SOURCES.md)** | Configuración paso a paso de cada servicio compatible, incluido Ottai mediante Nightscout (en inglés). |

**Idiomas**

| | |
|---|---|
| 🇵🇭 **Traducción al filipino** | 13 idiomas en total, con todas las pantallas e informes nuevos traducidos. |
| 🌐 **Mejoras de idioma** | Lista de idiomas en orden alfabético, "Automático" muestra el idioma real de Windows, GlucoWin se vuelve a abrir en el idioma nuevo, y se tradujeron los textos que seguían en español. |

### Overlay

- **Flotando encima de todo**: juegos en modo ventana sin bordes, vídeos, trabajo.
- **Fácil de manejar**: se mueve arrastrando, **doble clic para abrir el Panel**, se bloquea o deja pasar los clics.
- **Muestra lo que elijas**: flecha de tendencia, delta, tiempo, IOB/COB, la otra unidad, un mini gráfico y un **reloj de 12/24 h**.
- **A tu gusto**: transparencia general y del fondo, tamaño, esquinas, colores, contorno, **tipos de letra distintos** para los números, los textos y el reloj, y tu propia **imagen de fondo**.
- **Animaciones por nivel**: cuando la glucosa baja o sube de los niveles que elijas, el overlay late, tiembla, rebota, brilla o parpadea. **Combina dos animaciones**, con color, intensidad y velocidad, y anima **solo el número** o todo el overlay.

### Alarmas

- **Muy baja, baja, alta, muy alta, sin datos, subida rápida y bajada rápida.**
- **Sonido propio** (wav/mp3), repetición, periodo inactivo y posponer.
- **Tipo de aviso por alarma**: *Sonido y animación*, *Solo sonido* o *Solo animación (sin sonido)*. La animación dura mientras siga la alarma.
- **Modo notificación (sin sonido)**: un solo ajuste cambia **todas** las alarmas a solo animación, desde *Alarmas* o el icono de la bandeja.
- **9 animaciones de alarma**: parpadeo, sirena, franjas de peligro, escáner, latido rojo, terremoto, arcoíris, borde de neón e interferencia.
- **Las alarmas de solo animación se ven aunque el overlay esté apagado**, o si lo apagas durante una alarma: se abre en su lugar una ventana de alarma sin sonido, que se cierra cuando termina la alarma.
- **Solo avisan las lecturas actuales**: una lectura con hora en el futuro (por ejemplo, por un reloj del PC mal puesto), una lectura antigua descargada más tarde o una de una conexión que acabas de cambiar nunca hace sonar una alarma ni llega al móvil. Un problema con el reloj se muestra como aviso.
- La alarma **sin datos** cuenta desde la primera lectura: no suena para una conexión que todavía no ha recibido ninguna.

### Panel y estadísticas

- **Valor actual grande** con tendencia, delta, fuente y estado de la conexión.
- **Gráfico del historial** de 3 horas a 1 año, o todo; pasa el ratón para ver el valor y la hora de cada lectura.
- **Estadísticas** con su propio periodo a elegir:
  - un **anillo de tiempo en rango** (muy alta, alta, en rango, baja, muy baja), como partes del tiempo que cubren tus lecturas; pasa el ratón para ver cuánto del periodo no tuvo datos;
  - **media, GMI** (en % y mmol/mol), **variabilidad (CV)**, **desviación estándar** y número de lecturas (también cuánto del periodo tiene datos: "80 de 90 días", o "3 de 24 h" en periodos más cortos), cada una con su explicación ⓘ. El GMI solo aparece si el periodo abarca al menos 14 días naturales y las lecturas cubren al menos el 70 % de su tiempo; si no, dice "Datos insuficientes".
- **Lecturas por día o por intervalo de fechas**: todas las lecturas entre las fechas que elijas, con un calendario en los colores del tema.
- **GMI por día**: un gráfico de líneas con el GMI de cada día de un intervalo de fechas, calculado con los 14 días naturales hasta ese día incluido, con la misma regla del 70 % ("Datos insuficientes" si no); el día de hoy se marca como parcial.
- **Media por hora del día**: una barra por cada hora del día con la media de la glucosa de esa hora en un intervalo de fechas, en los colores de los valores sobre tu rango objetivo; pasa el ratón por una barra para ver su media y el número de lecturas.
- **Perfil de glucosa (AGP)**: todas las lecturas de un intervalo de fechas puestas sobre un solo día de 24 horas: la línea de la mediana con bandas para el 50 % y el 90 % centrales de las lecturas, la misma vista que usan las consultas de diabetes; pasa el ratón para ver las cifras de cada media hora, de cuántos días y lecturas sale, y un aviso cuando es limitado (datos de menos de 2 días).
- **Bajas y altas por día**: para cada día de un intervalo de fechas, cuántas veces la glucosa estuvo por debajo o por encima de tu rango objetivo durante al menos 15 minutos; un hueco en los datos termina un episodio; pasa el ratón por un día para ver los episodios y su duración total.
- **En rango por hora del día**: una barra apilada por cada hora del día en un intervalo de fechas, como partes del tiempo, que muestra a qué horas suelen ocurrir las bajadas y las subidas.
- **Por día de la semana**: una barra apilada por cada día de la semana en un intervalo de fechas, como partes del tiempo, con la media y el número de lecturas al pasar el ratón.
- **Rango diario**: una barra por cada día de un intervalo de fechas desde su lectura más baja hasta la más alta, en los colores de por debajo, dentro y por encima de tu rango objetivo, con una marca en la media.
- **Distribución**: un histograma de las lecturas de un intervalo de fechas por valor (franjas de 10 mg/dL o 0,5 mmol/L, cada una con su límite inferior incluido y el superior no), en los colores de los valores, con tu rango objetivo sombreado.
- **Ampliar**: el botón ⤢ arriba a la derecha de la tarjeta **Informes** la abre en una ventana grande en el centro de la pantalla, con las mismas vistas, fechas y valores al pasar el ratón. Ciérrala, pulsa Esc o haz clic en su hueco del panel para devolverla.
- **Exportar a CSV**: el periodo del gráfico del historial, y las cifras de cada informe con el botón de descarga junto a ⤢ en la tarjeta **Informes** (las lecturas, o la tabla del gráfico, para las fechas elegidas).
- **Guardar como PDF**: el botón PDF de la tarjeta **Informes** (también en la ventana ampliada) guarda el informe que se ve, en papel Carta o A4 apaisado según tu región. La página 1 es el gráfico en una página blanca con colores de impresión, sea cual sea tu tema, con el nombre del informe, sus fechas y la fecha en que se hizo. Las páginas siguientes muestran las mismas cifras que la exportación CSV. Igual que una exportación CSV, el archivo **no está cifrado**.
- **Cabe en la ventana**: sin desplazarse en tamaños normales.

**Cómo se calculan las cifras**

- Cada lectura representa el tiempo hasta la siguiente, si esta llega en menos del doble del intervalo habitual de tus lecturas; si no, un intervalo habitual. Los huecos más largos cuentan como "sin datos", nunca como bajo, en rango o alto.
- Las partes en rango (el anillo, *En rango por hora del día* y *Por día de la semana*) son partes de ese tiempo cubierto, así que un sensor que envía una lectura por minuto no pesa más que uno que la envía cada 5 o 15 minutos. La media, el GMI, la variabilidad, la desviación estándar, el perfil de glucosa y el número de lecturas siguen usando cada lectura una vez.
- Ese intervalo habitual se estima a partir de tus lecturas guardadas, porque ninguna fuente de datos indica cada cuánto se registró su historial. Por eso las cifras de cobertura (la regla del 70 % del GMI, los textos al pasar el ratón y las exportaciones) se marcan como *estimadas*: los huecos regulares pueden hacer que parezca mayor de lo que fue.
- Las medias en mmol/L se convierten antes de redondear, también los puntos promediados de un gráfico de Historial largo, y las exportaciones usan la coma o el punto decimal de tu región.
- Una lectura justo al final de un periodo cuenta en el siguiente, igual en Estadísticas, GMI por día y todos los informes.
- En el perfil de glucosa, los días que se muestran son las fechas reales de las lecturas. Una media hora se marca como limitada si sus lecturas vienen de menos de 2 días, o de una sola noche cerca de medianoche.
- Todas las páginas de un informe en PDF salen de los datos de un mismo momento. Si la persona, las fechas o el historial cambian mientras se guarda, no se escribe nada y GlucoWin te pide que lo exportes de nuevo.
- Los días y las horas siguen la hora local de tu PC, con los cambios de hora: el día del cambio tiene 23 o 25 horas.
- Un valor justo en un límite pertenece a una sola franja: tu rango objetivo incluye sus dos extremos, muy baja es por debajo de 54 mg/dL (3,0 mmol/L) y muy alta por encima de 250 mg/dL (13,9 mmol/L).
- Las versiones anteriores contaban lecturas en lugar de tiempo y usaban límites algo distintos, así que las cifras de las mismas fechas pueden diferir un poco de lo que mostraba una versión anterior.
- Estas cifras son solo informativas. No están validadas clínicamente; tu app del MCG, receptor o glucómetro sigue siendo la referencia.

### Datos y personas

- **Fuentes de datos**: LibreLinkUp, Dexcom Share, Medtrum EasyFollow, Nightscout (también el servidor web de Juggluco / xDrip+) y modo demostración. **[Guía de configuración paso a paso](docs/SOURCES.md)** (en inglés; incluye Ottai).
- **Historial durante el tiempo que quieras**: ilimitado por defecto, o los días (mínimo 8), meses o años que elijas (*General → Datos*).
- **Varias personas a la vez** (opcional): familia, hijos, pareja… cada una con su propia cuenta o servidor, su historial y sus alarmas. El overlay las muestra a todas a la vez (una línea por persona); con el mini gráfico activado, haz clic en un nombre para ver el gráfico de esa persona (su nombre aparece subrayado). El icono de la bandeja las enumera a todas. En el Panel, **Persona:** elige de quién ves la lectura actual, el gráfico de Historial, las Estadísticas y los Informes, también sus exportaciones a PDF y CSV, y la ventana ampliada de Informes indica de quién es el informe (por ejemplo *Informes - Anna*). La lista solo aparece si hay alguien más configurado además de ti.
- **Cambiar una conexión nunca mezcla las lecturas de dos personas**:
  - Los cambios en **Fuente de datos** y **Personas** solo se aplican al pulsar **Guardar y conectar**. Si cierras la ventana o sales de la página, GlucoWin pregunta antes, y la conexión actual sigue funcionando (y avisando) mientras editas.
  - Si cambias el servicio, la cuenta, el servidor, el paciente, o la dirección, el API secret o el token de Nightscout, GlucoWin pregunta qué hacer con el historial actual: **empezar un historial nuevo** (recomendado; el anterior se queda en tu PC, sin usar), **seguir usándolo** solo si confirmas que es la misma persona, o **empezar uno nuevo y borrar el anterior** (se confirma aparte).
  - Una contraseña nueva para la misma cuenta mantiene el historial, sin preguntar.
  - **La unidad de Medtrum**: Medtrum no indica si envía mmol/L o mg/dL. Al configurar una conexión de Medtrum, GlucoWin muestra el valor que está enviando Medtrum y cómo lo leería, y pregunta si coincide con tu app de Medtrum. Puedes volver a comprobarlo o cambiarlo cuando quieras (*Unidad de los valores de Medtrum* y *Comprobar con mi app...* en **Fuente de datos**, y para cada persona en **Personas**). Hasta que la unidad esté confirmada o elegida, una conexión nueva, o una cambiada a otra cuenta o paciente, no muestra lecturas. Las conexiones creadas antes de la versión 2.10.7 siguen leyendo mmol/L y se pregunta una vez. Una unidad equivocada nunca muestra un valor falso: no muestra ninguno, y GlucoWin ofrece comprobar la unidad.
  - **LibreLinkUp y Medtrum** recuerdan a qué persona sigue la cuenta. Si la única persona de esa cuenta pasa a ser otra, GlucoWin deja de guardar lecturas y te pide elegir el paciente de nuevo; nunca las añade al historial de la primera persona.
- **Borrar historial** (*General → Datos*) borra las lecturas de todas las personas de este PC, también los historiales que ya no usa ninguna conexión, y te dice exactamente qué se borró. Si un archivo está en uso, lo dice y termina más tarde, incluso después de reiniciar. Hasta que el borrado termina del todo, ese historial no guarda lecturas nuevas ni admite restauraciones, así que no se pierde nada nuevo cuando GlucoWin lo completa. Las lecturas borradas no se vuelven a descargar.
- **Copia de la configuración** (*General → Datos*): el archivo exportado no contiene contraseñas, tokens ni datos de inicio de sesión. Al importarlo, GlucoWin muestra qué va a cambiar antes de guardar nada, Una conexión importada solo usa un historial existente si se puede comprobar que es la misma cuenta y el mismo servidor; como un archivo exportado no lleva nombres de usuario, secrets ni tokens, al importarlo se empieza un historial nuevo para cada conexión, y el anterior se queda en este PC, sin usar.
- **Ver la glucosa en un móvil Android** (opcional): envía la glucosa y las alarmas a un móvil viejo convertido en pantalla con [PhoneBox](https://github.com/ersinkoc/phonebox). [Cómo se hace →](docs/PHONEBOX.es.md)

### Aspecto, idiomas y uso diario

- **15 temas** (oscuros y claros, entre ellos cuatro temas claros aptos para daltonismo: Cielo, Niebla, Lavanda y Papel), colores, tipo de letra y **fondos personalizables**, animaciones en toda la app.
- **Tema Neón Mecha**: estilo de panel de control futurista (morado y verde neón, esquinas cortadas, hexágonos, franjas de peligro, pantalla de arranque animada y transiciones de escáner). También cambia el overlay.
- **13 idiomas**, con el idioma de Windows detectado automáticamente: español, English, português, français, Deutsch, italiano, Nederlands, polski, Türkçe, русский, 中文, 日本語, Filipino.
- **Icono en la bandeja** con el valor: clic para el *modo ajuste* rápido, clic derecho para el menú. Un valor más antiguo que *Valor antiguo tras* sale gris en el icono y en el panel rápido, y con ⌛ en la descripción emergente.
- **Arranca con Windows**, se actualiza sola y no necesita instalar nada más.

## 📸 Capturas

*(Las capturas usan datos de demostración y la interfaz en inglés.)*

| Panel | Overlay animado |
|---|---|
| ![Panel](docs/panel.png) | ![Overlay](docs/overlay-animado.png) |

| Apariencia | Ajustes del overlay |
|---|---|
| ![Apariencia](docs/apariencia.png) | ![Overlay](docs/overlay.png) |

**Varias personas**

![Varias personas](docs/personas.png)

*Elige la persona en el Panel: todo lo que muestra sigue a esa persona.*

**Tema Neón Mecha**

![Tema Neón Mecha](docs/tema-mecha.png)

**Un informe guardado en PDF** (página 1, con datos de ejemplo)

![Página 1 de un informe Perfil de glucosa (AGP) guardado en PDF: el gráfico en una página blanca con el nombre del informe, sus fechas y una nota](docs/pdf-report.png)

## ⬇ Instalación

**Requisitos:** Windows 10 u 11. No hay que instalar nada más: GlucoWin usa .NET Framework 4.8, que ya viene con Windows. No necesita permisos de administrador.

### Descargar

Descarga **`GlucoWin.exe`** de la [página de versiones](https://github.com/marhgilbm/GlucoWin/releases) ([última versión](https://github.com/marhgilbm/GlucoWin/releases/latest)).

> ⚠ **GlucoWin no tiene firma de código.** Windows SmartScreen o tu antivirus pueden avisarte al descargarlo o abrirlo. Consulta [Si Windows o tu antivirus avisan](#si-windows-o-tu-antivirus-avisan) antes de permitirlo.

### Si tu navegador bloquea la descarga

Chrome, Edge y otros navegadores basados en Chromium pueden detener la descarga porque GlucoWin «no se descarga con frecuencia». Las capturas están en inglés; en un navegador en español, los botones se llaman **Conservar** y **Conservar de todos modos**, y el texto puede variar un poco según el navegador.

1. La lista de descargas muestra un aviso de que el archivo no se descarga con frecuencia:

   <img src="docs/browser-warning.png" width="456" alt="Aviso del navegador: GlucoWin.exe no se descarga con frecuencia">

2. Pulsa **⋯** (más opciones) junto al aviso y luego **Keep** (Conservar). Si quieres, pulsa antes **Report this file as safe** (Notificar que este archivo es seguro): cada informe ayuda a que Microsoft sepa que GlucoWin es seguro, y el aviso aparecerá menos para todos.

   <img src="docs/browser-keep.png" width="257" alt="Menú de la descarga con Delete, Keep, Report this file as safe, Learn more y Copy download link">

3. Un cuadro te pide que te asegures de que confías en el archivo. Pulsa la flecha junto a **Delete** (Eliminar) y luego **Keep anyway** (Conservar de todos modos). «Publisher: Unknown» (editor desconocido) es normal, porque GlucoWin no está firmado. Aquí también puedes pulsar **Report this app as safe**.

   <img src="docs/browser-keep-anyway.png" width="400" alt="Cuadro para confirmar que confías en GlucoWin.exe, con el menú de Delete abierto mostrando Keep anyway">

El archivo se guarda entonces en tu carpeta Descargas.

### Instalar

1. Descarga **`GlucoWin.exe`** de la [última versión](../../releases/latest). Descárgalo siempre de esta página, no de otras webs.
2. Abre `GlucoWin.exe`.
3. GlucoWin muestra primero sus **Términos y condiciones** y la Política de privacidad. Léelos, marca las dos casillas y pulsa **Aceptar y continuar**. No se inicia nada hasta que lo hagas.
4. Después, GlucoWin pregunta **«¿Instalar GlucoWin en este PC?»**. Pulsa **Sí**. GlucoWin entonces:
   - se copia en `%LOCALAPPDATA%\Programs\GlucoWin`;
   - crea accesos directos en el menú Inicio y en el escritorio;
   - arranca con Windows (aparece en *Administrador de tareas → Aplicaciones de arranque*);
   - aparece en *Configuración de Windows → Aplicaciones → Aplicaciones instaladas*.

   La copia instalada se abre sola. Puedes borrar el `GlucoWin.exe` que descargaste.
5. En **Fuente de datos**, elige tu servicio, escribe tu usuario y contraseña y pulsa **Guardar y conectar**.

> ¿Pulsaste **No**? GlucoWin funciona desde donde está y no vuelve a preguntar. Para instalarlo más tarde: **General → Inicio → Instalar en este PC → Instalar**.

### Si Windows o tu antivirus avisan

Hay dos tipos de aviso muy distintos. Trátalos de forma distinta.

**1. Avisos de «editor desconocido»: hablan de reputación, no de una detección.** Tu navegador dice que el archivo «no se descarga con frecuencia», o Windows SmartScreen dice «Windows protegió su PC». Aparecen porque `GlucoWin.exe` no está firmado con un certificado de firma de código y lo descarga relativamente poca gente. No significan que se haya encontrado nada en el archivo. Si lo descargaste de la [página de versiones](../../releases/latest) de este repositorio y [lo comprobaste](#comprueba-una-descarga-antes-de-abrirla):

- **Navegador** (Chrome, Edge y similares): pulsa **Conservar** y luego **Conservar de todos modos**. Mira [Si tu navegador bloquea la descarga](#si-tu-navegador-bloquea-la-descarga), con capturas.
- **Windows SmartScreen**: pulsa **Más información → Ejecutar de todas formas**.

**2. Una detección de Microsoft Defender u otro antivirus** (por ejemplo `Trojan:Win32/Wacatac.H!ml`). Aquí el antivirus cree que el archivo puede ser dañino. Los nombres que acaban en `!ml` vienen del aprendizaje automático, que a menudo marca por error programas nuevos y sin firma, pero eso no se puede dar por hecho con ningún archivo concreto. Así que:

1. **No ejecutes el archivo**, ni lo restaures, permitas o le añadas una excepción, aunque su suma de comprobación coincida. Que la suma coincida solo demuestra que es el archivo publicado aquí, no que sea seguro.
2. **Notifícalo** con la suma SHA-256 del archivo (la muestran los detalles del antivirus, o `Get-FileHash`, ver abajo) y el nombre de la detección:
   - al fabricante del antivirus para que lo analice (Microsoft: [enviar un archivo](https://www.microsoft.com/wdsi/filesubmission); la mayoría tiene un formulario para «enviar una muestra»);
   - y aquí, en una [incidencia de GitHub](../../issues), solo con la suma, el nombre de la detección y la versión de GlucoWin; sin datos personales.
3. **Úsalo solo cuando ese archivo exacto quede aclarado**: el análisis del fabricante del antivirus dice que está limpio y la detección se retira. Mientras tanto, puedes [compilar GlucoWin tú mismo](#-compilar) desde el código.

Nunca desactives el antivirus, ni añadas una excepción para toda una carpeta, por GlucoWin.

### Comprueba una descarga antes de abrirla

1. Descárgalo solo desde la [página de versiones](../../releases/latest) de este repositorio, nunca desde otras webs.
2. Compara su suma SHA-256 con la que indica la versión. En PowerShell:

   ```powershell
   Get-FileHash "$env:USERPROFILE\Downloads\GlucoWin.exe"
   ```

   El código largo debe coincidir con el de la versión (da igual mayúsculas o minúsculas). Si no coincide, borra el archivo.
3. Para una comprobación más fuerte, confirma que GitHub lo compiló a partir del código de este repositorio, con la [CLI de GitHub](https://cli.github.com):

   ```powershell
   gh attestation verify "$env:USERPROFILE\Downloads\GlucoWin.exe" --repo marhgilbm/GlucoWin --signer-workflow marhgilbm/GlucoWin/.github/workflows/release.yml
   ```

   Debe indicar una atestación verificada hecha por `.github/workflows/release.yml`.
4. O sáltate la descarga y [compílalo tú mismo](#-compilar).

### Qué demuestra cada comprobación, y qué no

| Comprobación | Demuestra | No demuestra |
|---|---|---|
| **Suma SHA-256** (en cada versión) | Que el archivo es exactamente el publicado en esa versión: no se dañó ni se cambió por el camino. | Quién lo hizo, ni que sea seguro. La suma se publica en la misma página, y con la misma cuenta, que el archivo. |
| **Atestación de compilación** (GitHub) | Que el archivo se compiló en los servidores de GitHub con el flujo de publicación de este repositorio, a partir de un commit concreto. | Que el código de ese commit sea inofensivo. Depende de GitHub y de la cuenta de GitHub. |
| **Manifiesto de actualización firmado** (actualizaciones automáticas) | Que una actualización se aprobó con la clave de publicación del responsable, que se guarda fuera de GitHub. GlucoWin la comprueba con la clave pública que lleva la copia que ya tienes. | Nada sobre tu **primera** descarga: esa copia trae la clave consigo, así que compruébala como arriba. Tampoco te protege si alguna vez roban la propia clave de publicación. |
| **Certificado de firma de código** (Authenticode) | Haría que Windows mostrara un editor verificado. **GlucoWin no lo tiene**: el `.exe` no está firmado con Authenticode. | Aun así, un certificado de editor no demuestra que el programa sea inofensivo. |

Ninguna de ellas demuestra por sí sola que un archivo no tenga malware.

🛡 **Análisis de URL en VirusTotal:** [resultados del enlace de descarga](https://www.virustotal.com/gui/url/1bccfa249907ecdd3ec806c432aa6ddd241c477536ab7107c034c8fb2d2dcb39/detection). Es un análisis del **enlace** (URL), tal como estaba en la fecha del análisis, no de un archivo concreto, y cada versión nueva es un archivo nuevo. Para comprobar el archivo que tienes, busca su SHA-256 o súbelo en [virustotal.com](https://www.virustotal.com).

### Actualizar a una versión nueva

**Automático (copias instaladas de todas las versiones de GlucoWin, y GlucoPC 2.6.3 y posteriores):** la primera vez que GlucoWin se abre cada día, consulta las versiones publicadas de este proyecto en GitHub (si dejas GlucoWin abierto varios días, vuelve a consultar la próxima vez que se abra). Si hay una nueva, te pregunta; si dices que no, vuelve a preguntar en la consulta del día siguiente. Pulsa **Sí** y la descarga, la comprueba, la instala y vuelve a abrirse. Puedes desactivar la comprobación diaria, o comprobar al momento, en **General → Actualizaciones**. Una copia que usas sin instalar no busca actualizaciones ni tiene la sección *Actualizaciones*: descarga las versiones nuevas a mano.

- **GlucoWin 2.9.0 y posteriores** solo instalan una actualización que lleva una firma válida hecha con la clave de publicación del responsable, y cuyo tamaño y suma SHA-256 coinciden. Una versión sin firma solo se anuncia, con un enlace para descargarla a mano; una cuya firma, tamaño o suma no coincide se rechaza y no se instala.
- **Las versiones anteriores** aún no tienen la clave de publicación, así que se actualizan como siempre: comparando la suma SHA-256 publicada con la versión. Eso detecta una descarga dañada, pero no una versión cambiada por alguien que se hiciera con la cuenta de GitHub. A partir de 2.9.0, la firma protege cada actualización siguiente. Con una versión anterior puedes actualizar a mano, con una descarga que hayas [comprobado](#comprueba-una-descarga-antes-de-abrirla).

**A mano:**

1. Descarga el nuevo `GlucoWin.exe`, [compruébalo](#comprueba-una-descarga-antes-de-abrirla) y ábrelo. No hace falta cerrar GlucoWin antes.
2. GlucoWin pregunta **«Hay una versión nueva de GlucoWin… ¿Actualizar ahora?»** y muestra la versión instalada y la nueva. Pulsa **Sí**.

GlucoWin cierra la copia abierta, sustituye la versión instalada y abre la nueva. Tu configuración, tus cuentas, tu historial y tu elección de arranque con Windows se conservan. Puedes comprobar la versión en **General → Acerca de**.

> Si abres un `GlucoWin.exe` de la misma versión que la instalada (o más antigua), no pregunta nada: simplemente abre el GlucoWin instalado. GlucoWin nunca sustituye una versión más nueva por una más antigua.

> **No uses una versión antigua con los mismos datos.** Las versiones anteriores a la 2.10.4 no conocen los nuevos registros de historiales y pacientes, y podrían mostrar o añadir lecturas en el historial equivocado. Si tienes que volver atrás, haz antes una copia del historial (*General → Datos*) y usa la versión antigua con otra carpeta de datos. GlucoWin no puede impedir que un programa antiguo ignore estos registros.

### Si vienes de GlucoPC

Hasta la versión 2.7.0 esta aplicación se llamaba GlucoPC. Si tienes instalado GlucoPC 2.5.1 o posterior, no tienes que hacer nada especial:

- **Actualizaciones automáticas** (GlucoPC 2.6.3 y posteriores): te ofrecen GlucoWin como cualquier otra actualización. Pulsa **Sí**.
- **A mano:** descarga `GlucoWin.exe`, ábrelo y pulsa **Sí** cuando te ofrezca actualizar.

GlucoWin sustituye entonces a GlucoPC y lo traslada todo por sí mismo:

- tu configuración, tus cuentas, tus alarmas y tu historial de glucosa, de `%APPDATA%\GlucoPC` a `%APPDATA%\GlucoWin`;
- el programa, de `%LOCALAPPDATA%\Programs\GlucoPC` a `%LOCALAPPDATA%\Programs\GlucoWin`;
- los accesos directos del menú Inicio y del escritorio, el inicio con Windows (incluida una elección que hicieras en el Administrador de tareas) y la entrada en las aplicaciones instaladas de Windows.

GlucoPC desaparece de tu PC; no hay que volver a configurar nada.

### Si tenías GlucoPC 2.5 o anterior (instalado con `Instalar.bat`)

Esas versiones de GlucoPC usaban un instalador por script y no se pueden cerrar automáticamente:

1. Cierra GlucoPC: clic derecho en su icono junto al reloj de Windows → **Salir**.
2. Abre `GlucoWin.exe`. Cuando pregunte si quieres actualizar, pulsa **Sí**.

GlucoWin sustituye la instalación antigua de GlucoPC, borra los archivos del script y añade GlucoWin a las aplicaciones instaladas de Windows. Tu configuración y tu historial se trasladan, como se explica en [Si vienes de GlucoPC](#si-vienes-de-glucopc).

### Desinstalar

*Configuración de Windows → Aplicaciones → Aplicaciones instaladas → GlucoWin → Desinstalar.* GlucoWin se cierra solo y quita el programa, los accesos directos, el arranque con Windows y su entrada en Aplicaciones instaladas.

Después pregunta si también quieres borrar de este PC tu configuración, las contraseñas guardadas y el historial de glucosa. Responde **No** (la opción por defecto) para conservarlos en `%APPDATA%\GlucoWin` por si lo vuelves a instalar, o **Sí** para borrarlos; lo borrado no se puede recuperar.

### Usarlo sin instalar

También puedes usar GlucoWin directamente desde el archivo descargado, sin instalarlo (una copia "portable"):

1. La primera vez que abras `GlucoWin.exe`, acepta los Términos (marca las dos casillas y pulsa **Aceptar y continuar**). Cuando después pregunte **"¿Instalar GlucoWin en este PC?"**, pulsa **No**.
2. Guarda `GlucoWin.exe` en la carpeta que quieras, por ejemplo *Documentos* o un USB, y ábrelo desde ahí cada vez que quieras usarlo.

Conviene saber:

- **La configuración y el historial se guardan en este PC, no junto a `GlucoWin.exe`.** Van en la carpeta `%APPDATA%\GlucoWin`, la misma que usa una copia instalada. Así que si llevas GlucoWin en un USB a otro PC, tendrás que configurarlo de nuevo allí.
- **No arranca con Windows salvo que lo configures.** Abre GlucoWin y ve a **General → Inicio → Iniciar al encender el PC**. En una copia portátil nueva ese interruptor puede aparecer ya activado sin que haya nada registrado: desactívalo y vuelve a activarlo para que Windows registre esta copia. Después, deja `GlucoWin.exe` donde está: si lo mueves, lo borras o desconectas el USB, Windows no podrá iniciarlo.
- **No se actualiza sola.** Solo una copia instalada busca versiones nuevas; descarga un `GlucoWin.exe` nuevo a mano.
- **Puedes instalarlo más tarde:** **General → Inicio → Instalar en este PC → Instalar**.

## 🛠 Compilar

Puedes compilar `GlucoWin.exe` tú mismo a partir de este código, por ejemplo si prefieres no ejecutar un `.exe` descargado.

**Qué necesitas:** Windows 10 u 11. Nada más: Windows ya incluye .NET Framework 4.8 y su compilador de C#. Sin Visual Studio, sin otras descargas y sin permisos de administrador.

### Paso a paso

1. **Descarga el código.** En la página de GitHub de este proyecto, pulsa el botón verde **Code** y luego **Download ZIP**.
   (Si usas Git, puedes ejecutar `git clone https://github.com/marhgilbm/GlucoWin.git` y saltarte el paso 2.)
2. **Descomprime el ZIP.** Clic derecho en el `GlucoWin-main.zip` descargado → **Extraer todo…** → **Extraer**.
3. **Abre la carpeta descomprimida** en el Explorador de archivos: la carpeta `GlucoWin-main` que contiene `build.bat`.
4. **Abre un Símbolo del sistema en esa carpeta.** Haz clic en la barra de direcciones del Explorador (donde se ve la ruta de la carpeta), escribe `cmd` y pulsa **Intro**. Se abre una ventana negra del Símbolo del sistema, ya situada en esa carpeta.
5. **Compílalo.** En el Símbolo del sistema, escribe `build.bat` y pulsa **Intro**.
6. **Espera unos segundos** hasta que aparezca `GlucoWin.exe creado correctamente.`
7. **Listo.** `GlucoWin.exe` ya está en la misma carpeta. Ábrelo y funciona igual que una copia descargada: te ofrece instalarse (consulta [Instalar](#instalar)). Como lo has compilado en tu propio PC, normalmente Windows no muestra los avisos de "archivo desconocido" descritos más arriba.

> Hacer doble clic en `build.bat` también lo compila, pero su ventana se cierra en cuanto termina y no puedes ver si ha funcionado. Ejecutarlo desde el Símbolo del sistema (pasos 4 y 5) deja el resultado en pantalla.

### Si no funciona

- **`ERROR al compilar`**: las líneas de encima indican qué archivo y qué línea tienen el problema. Con el código sin cambios no debería pasar; vuelve a descargar el ZIP por si algún archivo se dañó.
- **`El sistema no puede encontrar la ruta especificada`** o no se encuentra `csc.exe`: falta .NET Framework 4.8, algo que puede pasar en instalaciones antiguas de Windows 10. Instálalo desde [la página de .NET Framework 4.8 de Microsoft](https://dotnet.microsoft.com/download/dotnet-framework/net48) y vuelve a intentarlo.
- **`"build.bat" no se reconoce como un comando interno o externo`**: el Símbolo del sistema no está en la carpeta correcta. Vuelve al paso 3 y asegúrate de que la carpeta que abres contiene `build.bat`.

### Conviene saber

- **Actualizaciones:** una copia compilada por ti y abierta desde su carpeta de compilación no busca actualizaciones. Si la instalas (se ofrece a instalarse), la copia instalada consulta una vez al día las versiones publicadas de este proyecto y te ofrece las versiones oficiales más nuevas; desactívalo en **General → Actualizaciones** si quieres seguir usando tu propia compilación.
- **Dónde está cada cosa:** `src/` contiene el código (C# / WinForms), `lang/` las traducciones y `tools/make_icon.ps1` genera el logo y el icono.
- **Para añadir un idioma:** copia `lang/en.txt` a `lang/xx.txt` (`xx` = el código del idioma), traduce el texto que va después del `|` en cada línea (sin cambiar los números), añade el idioma a la lista `Languages` de `src/I18n.cs` y vuelve a compilar.

Las versiones oficiales las compila GitHub Actions a partir del código de este repositorio ([`.github/workflows/release.yml`](.github/workflows/release.yml)), no un ordenador personal.

## 🔒 Política de privacidad

Este programa no transfiere información a otros sistemas en red salvo que lo pida expresamente el usuario o quien lo instala o maneja. GlucoWin solo se conecta con:

- el servicio de datos de glucosa que el usuario elige y en el que inicia sesión (LibreLinkUp, Dexcom Share, Medtrum EasyFollow o Nightscout), para leer sus propios datos de glucosa;
- PhoneBox en el mismo PC (`127.0.0.1`), solo si el usuario activa *Enviar al móvil (PhoneBox)*;
- GitHub (`api.github.com`, `github.com` y los servidores de descarga de GitHub), una vez al día cuando se abre una copia instalada, para ver si hay una versión nueva de GlucoWin, y para descargarla solo si el usuario acepta. Se puede desactivar en *General → Actualizaciones*; una copia que se usa sin instalar nunca consulta. La consulta solo lleva el número de versión de GlucoWin, sin datos personales ni de glucosa; como cualquier web, GitHub ve la dirección IP del PC.

No envía analíticas ni datos de uso. La configuración, las credenciales cifradas y el historial de glucosa se quedan en el PC del usuario, en `%APPDATA%\GlucoWin`. El historial de glucosa se cifra con la cuenta de Windows del usuario (se puede desactivar en *General → Datos*), así que solo puede leerse en ese PC y con esa cuenta. Si el cifrado no se puede usar (por ejemplo, después de que un administrador restablezca la contraseña de Windows), GlucoWin nunca pasa a texto sin cifrar sin avisar: *General → Datos → Estado del historial* y el icono de la bandeja muestran un aviso, las lecturas nuevas esperan en memoria y GlucoWin pregunta una vez si quieres guardarlas sin cifrar hasta que el cifrado vuelva a funcionar. Las alarmas siguen funcionando en cualquier caso.

**Qué significa «tus datos se quedan en tu PC»:** GlucoWin descarga tus lecturas del servicio que elegiste (que ya las tiene) y las guarda solo en tu ordenador. Nunca sube, envía ni comparte esas lecturas con nadie más: ni con los desarrolladores de GlucoWin, ni con GitHub, ni con ninguna otra empresa. Las lecturas solo salen de GlucoWin cuando tú lo eliges:

- una **exportación CSV o PDF** o una **copia del historial** (*General → Datos → Guardar copia…*) guarda un archivo donde tú elijas. Esos archivos **no están cifrados**, así que guárdalos en un lugar seguro;
- **Enviar al móvil** las pasa a PhoneBox, que se ejecuta en tu propio PC.

**Restaurar una copia** (*General → Datos → Restaurar…*) muestra primero cada persona del archivo, cuántas lecturas tiene y a dónde irán. No cambia nada hasta que confirmas, las coincidencias dudosas hay que elegirlas u omitirlas, y solo se añaden las lecturas que falten.

**Borrar el historial** (*General → Datos → Borrar historial*) quita las lecturas de este PC. Por cada historial borrado, GlucoWin guarda un archivo pequeño (`.deleted.json`) con la hora hasta la que se borraron las lecturas, para que el servicio no las vuelva a enviar; no contiene lecturas. Cuando cambias de cuenta y empiezas un historial nuevo, el anterior se queda en el PC, sin usar, hasta que lo borres: *Borrar historial* y las copias del historial lo incluyen.

**Compartir pantalla:** de forma predeterminada, GlucoWin pide a Windows que deje sus ventanas fuera de las pantallas compartidas, grabaciones y capturas (Teams, Zoom, Discord y similares; Windows 10 versión 2004 o posterior). Es un esfuerzo razonable, no una garantía: depende de Windows y de cómo capture la pantalla el otro programa, así que no siempre ocultará GlucoWin. Se desactiva en *General → Datos → Ocultar al compartir pantalla*.

El archivo de registro (`log.txt`, en la misma carpeta) ayuda a resolver problemas. Está pensado para no contener nunca valores de glucosa, contraseñas ni tokens, y se quitan de él los nombres y direcciones de correo (los registros de versiones anteriores pueden contener nombres o mensajes del servidor); puedes borrarlo en *General → Datos*. El botón *Donar con PayPal* solo abre la página de PayPal en tu navegador; GlucoWin no envía nada a PayPal.

## 🛡 Informar de un problema de seguridad

Por favor, no abras una incidencia pública para un problema de seguridad. Infórmalo en privado en GitHub: pestaña **Security** → **Report a vulnerability**. Mira [SECURITY.md](SECURITY.md).

## ⚠ Aviso

**GlucoWin es una pantalla informativa complementaria e independiente.** No está diseñada ni pensada para diagnosticar, tomar decisiones de tratamiento, ser la monitorización principal de la glucosa ni dar alertas de emergencia. Sigue usando la app oficial de tu MCG, tu receptor o tu medidor. LibreLinkUp, Dexcom y Medtrum no ofrecen una conexión oficial para PC, así que GlucoWin entra como lo hacen sus propias apps. Los fabricantes pueden cambiarlo o bloquearlo en cualquier momento, lo que detendría lecturas y alarmas sin aviso, y puede ir en contra de sus condiciones de uso. No uses GlucoWin como tu única alarma, sobre todo de noche.

## 📄 Licencia

[MIT](LICENSE) — libre para usar, copiar, modificar y compartir. Ver también [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) (GlucoDataHandler, MIT © 2023 Michael Pach).


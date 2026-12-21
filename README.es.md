<p align="center"><img src="docs/logo.png" width="128" alt="GlucoWin"></p>

<h1 align="center">GlucoWin</h1>
<p align="center"><a href="README.md">English</a> · <b>Español</b></p>

<p align="center"><b>Tu glucosa siempre a la vista en el PC con Windows.</b></p>
<p align="center">🌐 <a href="https://glucowin.macuha.com/"><b>Sitio web: glucowin.macuha.com</b></a> (en inglés)</p>

> [!NOTE]
> **GlucoWin es un fork de [Jaam196/GlucoPC](https://github.com/Jaam196/GlucoPC)**, el GlucoPC original creado por Jaam196. Todo el mérito de la aplicación original es de ese proyecto. Este fork también se llamaba GlucoPC hasta la versión 2.8.0, cuando pasó a llamarse GlucoWin para que no se confunda con el original (consulta [Si vienes de GlucoPC](#si-vienes-de-glucopc)).
>
> Este fork lo mantiene por separado [marhgilbm](https://github.com/marhgilbm). Añade correcciones de seguridad, un instalador integrado con actualizaciones automáticas, un Panel rediseñado con nuevos gráficos y estadísticas, historial durante el tiempo que quieras, exportación a CSV, traducción al filipino y más: consulta **[Novedades de este fork](#novedades-de-este-fork)**. Las correcciones de seguridad y del instalador también se han ofrecido al proyecto original en la [pull request #3](https://github.com/Jaam196/GlucoPC/pull/3).
>
> Las descargas de esta página son las versiones propias de este fork. Para la versión original, consulta [las versiones del proyecto original](https://github.com/Jaam196/GlucoPC/releases).

<p align="center">
<a href="../../releases/latest"><b>⬇ Descargar GlucoWin.exe (Windows)</b></a>
<br><sub>⚠ Sin firma digital: Windows o tu antivirus pueden avisarte. <a href="#si-windows-o-tu-antivirus-avisan">Qué hacer</a> · 🛡 <a href="https://www.virustotal.com/gui/url/af1a1735a70d0236539313e6bc7ff9b2a7f7bb86ca42789c82e227d5c18b704c/detection">Análisis de VirusTotal</a></sub>
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="El overlay de GlucoWin: el número de glucosa se anima cuando la glucosa está alta"></p>

## ⭐ Lo más destacado

- 🩸 **Siempre a la vista**: un pequeño overlay muestra tu glucosa, la tendencia y la hora encima de juegos, vídeos y trabajo, sin tener que coger el móvil.
- 🔔 **Alarmas que se notan**: bajadas, subidas, cambios rápidos y falta de datos, con sonido, animaciones llamativas en el overlay, o ambas cosas.
- 📊 **Un Panel completo**: historial de hasta un año o más, tiempo en rango, media por hora, GMI y variabilidad, todas las lecturas por día o por intervalo de fechas, y las cifras exactas al pasar el ratón.
- 📡 **Funciona con tu sensor**: FreeStyle Libre (LibreLinkUp), Dexcom Share, Medtrum y Nightscout (también Juggluco y xDrip+).
- 👨‍👩‍👧 **Sigue a varias personas**: cada una con su cuenta, su historial y sus alarmas.
- 🔄 **Se actualiza sola**: comprueba una vez al día y pregunta antes de instalar una versión nueva.
- 🔒 **Privada**: tus datos se quedan en tu PC. GlucoWin lee tus lecturas del servicio en el que inicias sesión y las guarda solo en tu ordenador: nunca las sube ni las comparte con nadie más, y no envía datos de uso. Las contraseñas y tu historial de glucosa se cifran con tu cuenta de Windows. Además, no aparece cuando compartes pantalla en Teams, Zoom o Discord.
- 🌍 **13 idiomas** y **11 temas**, gratis y de código abierto.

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

## ✨ Funciones

### Novedades de este fork

**Informes** (una tarjeta con una lista desplegable de informes, cada uno con sus fechas, una explicación ⓘ, cifras al pasar el ratón, ⤢ ampliar y ↓ exportar a CSV)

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
| ☰ **Menú lateral plegable** | Pliega el menú a solo iconos para tener más espacio. |
| 🖱️ **Doble clic en el overlay** | Abre el Panel directamente. |

**Datos, instalación y actualizaciones**

| | |
|---|---|
| 🗂️ **Historial durante el tiempo que quieras** | Días, meses, años o ilimitado, en lugar de 8 días fijos, en un archivo de historial más rápido. |
| 🏷️ **Nombre y logo nuevos** | GlucoPC ahora se llama GlucoWin y tiene su propio logo, para que no se confunda con el original. Un GlucoPC instalado se traslada solo, con toda su configuración y su historial ([Si vienes de GlucoPC](#si-vienes-de-glucopc)). |
| 📦 **Instalador integrado** | Se instala en tu carpeta de usuario y aparece en las aplicaciones instaladas de Windows; sin scripts que los antivirus marquen. |
| 🔄 **Actualizaciones automáticas** | Una comprobación diaria que pregunta primero, y luego descarga, verifica e instala la versión nueva por sí sola, y vuelve a abrirse en el Panel. |
| 🔒 **Seguridad** | Actualizaciones automáticas firmadas, historial de glucosa cifrado con copia de seguridad y restauración, usuarios y tokens cifrados, comprobaciones más seguras de Nightscout y de los servidores, y ningún valor de glucosa, contraseña ni nombre en los registros. |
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

### Panel y estadísticas

- **Valor actual grande** con tendencia, delta, fuente y estado de la conexión.
- **Gráfico del historial** de 3 horas a 1 año, o todo; pasa el ratón para ver el valor y la hora de cada lectura.
- **Estadísticas** con su propio periodo a elegir:
  - un **anillo de tiempo en rango** (muy alta, alta, en rango, baja, muy baja);
  - **media, GMI** (en % y mmol/mol), **variabilidad (CV)**, **desviación estándar** y número de lecturas, cada una con su explicación ⓘ.
- **Lecturas por día o por intervalo de fechas**: todas las lecturas entre las fechas que elijas, con un calendario en los colores del tema.
- **GMI por día**: un gráfico de líneas con el GMI de cada día de un intervalo de fechas, calculado con los 14 días de lecturas hasta ese día ("Datos insuficientes" si no hay lecturas suficientes).
- **Media por hora del día**: una barra por cada hora del día con la media de la glucosa de esa hora en un intervalo de fechas, en los colores de los valores sobre tu rango objetivo; pasa el ratón por una barra para ver su media y el número de lecturas.
- **Perfil de glucosa (AGP)**: todas las lecturas de un intervalo de fechas puestas sobre un solo día de 24 horas: la línea de la mediana con bandas para el 50 % y el 90 % centrales de las lecturas, la misma vista que usan las consultas de diabetes; pasa el ratón para ver las cifras de cada media hora.
- **Bajas y altas por día**: para cada día de un intervalo de fechas, cuántas veces la glucosa estuvo por debajo o por encima de tu rango objetivo durante al menos 15 minutos; pasa el ratón por un día para ver los episodios y su duración total.
- **En rango por hora del día**: una barra apilada por cada hora del día en un intervalo de fechas, que muestra a qué horas suelen ocurrir las bajadas y las subidas.
- **Por día de la semana**: una barra apilada por cada día de la semana en un intervalo de fechas, con la media y el número de lecturas al pasar el ratón.
- **Rango diario**: una barra por cada día de un intervalo de fechas desde su lectura más baja hasta la más alta, en los colores de por debajo, dentro y por encima de tu rango objetivo, con una marca en la media.
- **Distribución**: un histograma de las lecturas de un intervalo de fechas por valor (franjas de 10 mg/dL o 0,5 mmol/L), en los colores de los valores, con tu rango objetivo sombreado.
- **Ampliar**: el botón ⤢ arriba a la derecha de la tarjeta **Informes** la abre en una ventana grande en el centro de la pantalla, con las mismas vistas, fechas y valores al pasar el ratón. Ciérrala, pulsa Esc o haz clic en su hueco del panel para devolverla.
- **Exportar a CSV**: el periodo del gráfico del historial, y las cifras de cada informe con el botón de descarga junto a ⤢ en la tarjeta **Informes** (las lecturas, o la tabla del gráfico, para las fechas elegidas).
- **Cabe en la ventana**: sin desplazarse en tamaños normales.

### Datos y personas

- **Fuentes de datos**: LibreLinkUp, Dexcom Share, Medtrum EasyFollow, Nightscout (también el servidor web de Juggluco / xDrip+) y modo demostración. **[Guía de configuración paso a paso](docs/SOURCES.md)** (en inglés; incluye Ottai).
- **Historial durante el tiempo que quieras**: ilimitado por defecto, o los días (mínimo 8), meses o años que elijas (*General → Datos*).
- **Varias personas a la vez** (opcional): familia, hijos, pareja… cada una con su propia cuenta o servidor, su historial y sus alarmas, en el Panel, en el overlay (una línea por persona) y en el icono de la bandeja.
- **Ver la glucosa en un móvil Android** (opcional): envía la glucosa y las alarmas a un móvil viejo convertido en pantalla con [PhoneBox](https://github.com/ersinkoc/phonebox). [Cómo se hace →](docs/PHONEBOX.es.md)

### Aspecto, idiomas y uso diario

- **11 temas** (oscuros y claros), colores, tipo de letra y **fondos personalizables**, animaciones en toda la app.
- **Tema Neón Mecha**: estilo de panel de control futurista (morado y verde neón, esquinas cortadas, hexágonos, franjas de peligro, pantalla de arranque animada y transiciones de escáner). También cambia el overlay.
- **13 idiomas**, con el idioma de Windows detectado automáticamente: español, English, português, français, Deutsch, italiano, Nederlands, polski, Türkçe, русский, 中文, 日本語, Filipino.
- **Icono en la bandeja** con el valor: clic para el *modo ajuste* rápido, clic derecho para el menú.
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

**Tema Neón Mecha**

![Tema Neón Mecha](docs/tema-mecha.png)

## ⬇ Instalación

**Requisitos:** Windows 10 u 11. No hay que instalar nada más: GlucoWin usa .NET Framework 4.8, que ya viene con Windows. No necesita permisos de administrador.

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
3. La primera vez, GlucoWin pregunta **«¿Instalar GlucoWin en este PC?»**. Pulsa **Sí**. GlucoWin entonces:
   - se copia en `%LOCALAPPDATA%\Programs\GlucoWin`;
   - crea accesos directos en el menú Inicio y en el escritorio;
   - arranca con Windows (aparece en *Administrador de tareas → Aplicaciones de arranque*);
   - aparece en *Configuración de Windows → Aplicaciones → Aplicaciones instaladas*.

   La copia instalada se abre sola. Puedes borrar el `GlucoWin.exe` que descargaste.
4. En **Fuente de datos**, elige tu servicio, escribe tu usuario y contraseña y pulsa **Guardar y conectar**.

> ¿Pulsaste **No**? GlucoWin funciona desde donde está y no vuelve a preguntar. Para instalarlo más tarde: **General → Inicio → Instalar en este PC → Instalar**.

### Si Windows o tu antivirus avisan

GlucoWin es gratuito y de código abierto, pero el `.exe` **no está firmado digitalmente**: un certificado de firma de código cuesta dinero cada año, y GlucoWin es un proyecto personal y gratuito. Windows y algunos antivirus tratan los programas sin firma como desconocidos, así que pueden avisarte o bloquear el archivo. Normalmente el aviso se debe a la falta de firma, no a algo encontrado en el código de GlucoWin, pero no lo des por hecho: comprueba antes el archivo.

**Antes de permitirlo, asegúrate de que el archivo es auténtico:**

1. Descárgalo solo desde la [página de versiones](../../releases/latest) de este repositorio, nunca desde otras webs.
2. Opcional pero recomendable: compara su suma de comprobación. Cada versión indica la suma SHA-256 del archivo. En PowerShell, ejecuta:

   ```powershell
   Get-FileHash "$env:USERPROFILE\Downloads\GlucoWin.exe"
   ```

   El código largo que muestra debe coincidir con el de la versión (da igual mayúsculas o minúsculas). Si no coincide, borra el archivo y no lo abras.

   Que la suma coincida demuestra que el archivo no se dañó ni se cambió por el camino. No demuestra quién lo hizo: la suma está en la misma página que el archivo.

Las actualizaciones automáticas van más allá: GlucoWin solo instala automáticamente una actualización que lleva una **firma hecha con la clave de publicación del responsable**. La clave pública correspondiente va dentro de GlucoWin y la clave privada se guarda fuera de GitHub, así que ni siquiera alguien que se hiciera con este repositorio de GitHub podría publicar una actualización. La firma cubre la versión, el tamaño y la suma SHA-256, y GlucoWin comprueba las tres. Una versión nueva sin firma válida solo se anuncia, con un enlace para descargarla a mano.

🛡 **Comprobación independiente:** consulta el [análisis de VirusTotal](https://www.virustotal.com/gui/url/af1a1735a70d0236539313e6bc7ff9b2a7f7bb86ca42789c82e227d5c18b704c/detection), donde decenas de antivirus revisaron lo que servía el enlace de descarga en el momento del análisis. Cada versión nueva es un archivo nuevo, así que mira la fecha del análisis. También puedes analizar tú mismo el archivo descargado en [virustotal.com](https://www.virustotal.com).

**Después:**

- **Tu navegador** (Chrome, Edge y similares) dice que el archivo «no se descarga con frecuencia»: pulsa **Conservar** y luego **Conservar de todos modos**. Mira [Si tu navegador bloquea la descarga](#si-tu-navegador-bloquea-la-descarga), con capturas.
- **Windows SmartScreen** («Windows protegió su PC»): pulsa **Más información → Ejecutar de todas formas**.
- **Seguridad de Windows (Microsoft Defender)** elimina la descarga como amenaza, a menudo con el nombre `Trojan:Win32/Wacatac.H!ml`: el «!ml» indica una estimación por aprendizaje automático sobre un archivo nuevo y sin firma, no un malware conocido encontrado dentro. Se ha enviado a Microsoft para su revisión. Para permitirlo:
  1. Abre **Seguridad de Windows → Protección antivirus y contra amenazas → Historial de protección**.
  2. Haz clic en la entrada de GlucoWin, comprueba que su archivo viene de la página de versiones de este repositorio (`github.com/marhgilbm/GlucoWin` o `release-assets.githubusercontent.com`) y elige **Acciones → Permitir en el dispositivo** (o **Restaurar**).
  3. Si se eliminó, vuelve a descargarlo y compara su suma de comprobación como se indica arriba antes de abrirlo.
- **Antivirus (p. ej. ESET)** bloquea la descarga o el archivo: normalmente porque el archivo es nuevo y no está firmado. Antes de permitir el archivo, comprueba que viene de la [página de versiones](../../releases/latest) de este repositorio. Después tu antivirus puede restaurarlo o añadirle una excepción. Por favor, notifícalo también como falso positivo al fabricante de tu antivirus (la mayoría tiene en su web un formulario para «enviar una muestra» o «falso positivo»). Así ayudas a todos.
- Si prefieres no fiarte de un `.exe` descargado, **compílalo tú mismo** desde este código: mira [Compilar](#-compilar), son unos minutos y no hay que instalar nada.

### Actualizar a una versión nueva

**Automático (todas las versiones de GlucoWin, y GlucoPC 2.6.3 y posteriores):** la primera vez que GlucoWin se abre cada día, consulta las versiones publicadas de este proyecto en GitHub. Si hay una nueva, te pregunta una sola vez. Pulsa **Sí** y la descarga, comprueba su firma, su tamaño y su suma SHA-256, la instala y vuelve a abrirse. Puedes desactivar la comprobación diaria, o comprobar al momento, en **General → Actualizaciones**.

**A mano:**

1. Descarga el nuevo `GlucoWin.exe` y ábrelo. No hace falta cerrar GlucoWin antes.
2. GlucoWin pregunta **«Hay una versión nueva de GlucoWin… ¿Actualizar ahora?»** y muestra la versión instalada y la nueva. Pulsa **Sí**.

GlucoWin cierra la copia abierta, sustituye la versión instalada y abre la nueva. Tu configuración, tus cuentas, tu historial y tu elección de arranque con Windows se conservan. Puedes comprobar la versión en **General → Acerca de**.

> Si abres un `GlucoWin.exe` de la misma versión que la instalada (o más antigua), no pregunta nada: simplemente abre el GlucoWin instalado. GlucoWin nunca sustituye una versión más nueva por una más antigua.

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

*Configuración de Windows → Aplicaciones → Aplicaciones instaladas → GlucoWin → Desinstalar.* GlucoWin se cierra solo y quita el programa, los accesos directos y el arranque con Windows.

Tu configuración y tu historial de glucosa se quedan en `%APPDATA%\GlucoWin`, por si lo vuelves a instalar. Borra esa carpeta si quieres eliminarlos también.

### Usarlo sin instalar

También puedes usar GlucoWin directamente desde el archivo descargado, sin instalarlo (una copia "portable"):

1. La primera vez que abras `GlucoWin.exe`, pregunta **"¿Instalar GlucoWin en este PC?"**. Pulsa **No**.
2. Guarda `GlucoWin.exe` en la carpeta que quieras, por ejemplo *Documentos* o un USB, y ábrelo desde ahí cada vez que quieras usarlo.

Conviene saber:

- **La configuración y el historial se guardan en este PC, no junto a `GlucoWin.exe`.** Van en la carpeta `%APPDATA%\GlucoWin`, la misma que usa una copia instalada. Así que si llevas GlucoWin en un USB a otro PC, tendrás que configurarlo de nuevo allí.
- **No arranca con Windows salvo que lo actives.** Abre GlucoWin y activa **General → Inicio → Iniciar al encender el PC**. Después, deja `GlucoWin.exe` donde está: si lo mueves, lo borras o desconectas el USB, Windows no podrá iniciarlo.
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

- **Actualizaciones:** una copia compilada por ti también consulta una vez al día las versiones publicadas de este proyecto y te ofrece las versiones oficiales más nuevas. Desactívalo en **General → Actualizaciones** si quieres seguir usando tu propia compilación.
- **Dónde está cada cosa:** `src/` contiene el código (C# / WinForms), `lang/` las traducciones y `tools/make_icon.ps1` genera el logo y el icono.
- **Para añadir un idioma:** copia `lang/en.txt` a `lang/xx.txt` (`xx` = el código del idioma), traduce el texto que va después del `|` en cada línea (sin cambiar los números), añade el idioma a la lista `Languages` de `src/I18n.cs` y vuelve a compilar.

Las versiones oficiales las compila GitHub Actions a partir del código de este repositorio ([`.github/workflows/release.yml`](.github/workflows/release.yml)), no un ordenador personal.

## 🛡 Informar de un problema de seguridad

Por favor, no abras una incidencia pública para un problema de seguridad. Infórmalo en privado en GitHub: pestaña **Security** → **Report a vulnerability**. Mira [SECURITY.md](SECURITY.md).

## ⚠ Aviso

**GlucoWin no es un dispositivo médico.** No tomes decisiones de tratamiento solo con estos datos. Usa siempre tu medidor o la app oficial de tu sensor. LibreLinkUp, Dexcom y Medtrum no ofrecen una conexión oficial para PC, así que GlucoWin entra como lo hacen sus propias apps. Los fabricantes pueden cambiarlo o bloquearlo en cualquier momento, lo que detendría lecturas y alarmas sin aviso, y puede ir en contra de sus condiciones de uso. No uses GlucoWin como tu única alarma, sobre todo de noche.

## 📄 Licencia

[MIT](LICENSE) — libre para usar, copiar, modificar y compartir. Ver también [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) (GlucoDataHandler, MIT © 2023 Michael Pach).


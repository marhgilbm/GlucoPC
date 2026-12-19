<p align="center"><img src="docs/logo.png" width="128" alt="GlucoPC"></p>

<h1 align="center">GlucoPC</h1>
<p align="center"><a href="README.md">English</a> · <b>Español</b></p>

<p align="center"><b>Tu glucosa siempre a la vista en el PC con Windows, como un contador de FPS.</b>
</p>

> [!NOTE]
> **Esto es un fork de [Jaam196/GlucoPC](https://github.com/Jaam196/GlucoPC)**, el GlucoPC original creado por Jaam196. Todo el mérito de la aplicación es del proyecto original.
>
> Este fork lo mantiene por separado [marhgilbm](https://github.com/marhgilbm). Añade correcciones de seguridad, un instalador integrado con actualizaciones automáticas (menos avisos del antivirus), versiones compiladas con GitHub Actions y correcciones de traducción. Estos cambios también se han ofrecido al proyecto original en la [pull request #3](https://github.com/Jaam196/GlucoPC/pull/3).
>
> Las descargas de esta página son las versiones propias de este fork. Para la versión original, consulta [las versiones del proyecto original](https://github.com/Jaam196/GlucoPC/releases).

<p align="center">
<a href="../../releases/latest"><b>⬇ Descargar GlucoPC.exe (Windows)</b></a>
<br><sub>⚠ Sin firma digital: Windows o tu antivirus pueden avisarte. <a href="#si-windows-o-tu-antivirus-avisan">Qué hacer</a></sub>
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="El overlay de GlucoPC: el número de glucosa se anima cuando la glucosa está alta"></p>

---

## 👋 Una herramienta nueva: ¡pruébala y cuéntanos!

GlucoPC es una **herramienta nueva** y gratuita, hecha con cariño para quienes pasamos muchas horas delante del ordenador (trabajando, estudiando o jugando) y queremos ver la glucosa **sin coger el móvil**.

Nos encantaría que la probaras. Todas las opiniones son bienvenidas, y no hace falta saber programar para ayudar:

- 💬 **Ideas, dudas o simplemente contarnos qué tal**: abre un [Issue](../../issues/new/choose). Elige **Idea o mejora** para ideas, o un *issue* en blanco para dudas.
- 🐞 **Si algo falla**: abre un [Issue](../../issues/new/choose) diciendo tu versión de Windows, tu fuente de datos (LibreLinkUp, Dexcom, Nightscout…) y qué ha pasado. **Nunca pongas tu contraseña ni datos personales.**
- 🌍 **Traducciones**: si ves un texto raro en tu idioma, dínoslo o mejóralo tú.

¡Gracias por probarla! 💙

---

## 🙏 Gracias a GlucoDataHandler

GlucoPC existe gracias a **[GlucoDataHandler](https://github.com/pachi81/GlucoDataHandler)**, la app de Android de **Michael Pach ([@pachi81](https://github.com/pachi81))**, que es el **creador original** de la idea y de la forma de leer los datos de LibreLinkUp, Dexcom Share, Medtrum y Nightscout.
GlucoPC **no es una app oficial** de GlucoDataHandler: es una versión **para PC (Windows)** hecha desde cero e inspirada en ella. Si usas Android, usa y apoya GlucoDataHandler. ¡Muchas gracias, pachi81! 💙

## 🤖 Hecho con Claude

Esta aplicación se creó conversando con **Claude** (Anthropic), sin escribir el código a mano. Es una aplicación **terminada y funcional**, pero **se puede mejorar**: cualquiera puede descargarla, estudiarla, modificarla y crear su propia versión. Las mejoras, traducciones y correcciones son bienvenidas (*issues* y *pull requests*).

## ✨ Funciones

- **Overlay flotante** encima de todo (juegos en modo ventana sin bordes, vídeos, trabajo):
  - se mueve arrastrando, **doble clic para abrir el Panel**, se bloquea o deja pasar los clics;
  - transparencia general y del fondo, tamaño, esquinas, colores, contorno;
  - **tipos de letra distintos** para los números, los textos y el reloj;
  - flecha de tendencia, delta, tiempo, IOB/COB, otra unidad, mini gráfico y **reloj 12/24 h**;
  - **imagen de fondo** propia dentro del overlay;
  - **animaciones por nivel**: cuando la glucosa baja o sube de los niveles que elijas, el overlay late, tiembla, rebota, brilla, parpadea… (se pueden **combinar dos animaciones**, con color, intensidad y velocidad);
  - puedes animar **solo el número de glucosa** o todo el overlay.
- **Tipo de aviso por alarma**: cada alarma (muy baja, baja, alta, muy alta…) puede ser *Sonido y animación*, *Solo sonido* o *Solo animación (sin sonido)*. La animación dura mientras siga la alarma.
- **Modo notificación (sin sonido)**: ajuste general que cambia **todas** las alarmas a solo animación. Se activa en *Alarmas* o desde el icono de la bandeja, y cada alarma avisa de que está activo.
- **Ver la glucosa en un móvil Android** (opcional, desactivado por defecto): envía la glucosa y las alarmas a un móvil viejo convertido en pantalla con [PhoneBox](https://github.com/ersinkoc/phonebox). [Cómo se hace →](docs/PHONEBOX.es.md)
- **Varias personas a la vez** (opcional, desactivado por defecto): añade tantas personas como quieras (familia, hijos, pareja...), cada una con su propia cuenta o servidor, su historial y sus alarmas. Se ven en el panel, en el overlay (una línea por persona) y en el icono de la bandeja.
- **Fuentes de datos**: LibreLinkUp, Dexcom Share, Medtrum EasyFollow, Nightscout (también el servidor web de Juggluco / xDrip+) y modo demostración. **[Guía de configuración paso a paso](docs/SOURCES.md)** (en inglés; incluye Ottai).
- **Alarmas**: muy baja, baja, alta, muy alta, sin datos, subida y bajada rápida; sonido propio (wav/mp3), repetición, periodo inactivo y posponer.
- **Panel** con valor grande, gráfico (3 h – 7 días, y hasta 1 año o todo con un historial más largo; pasa el ratón por encima para ver el valor y la hora de cada lectura) y una columna de estadísticas (anillo de tiempo en rango y gráfico de barras de la media por hora del día, ambos con sus cifras al pasar el ratón; media, GMI, CV) con los mismos periodos a elegir, un gráfico de **lecturas por día o por intervalo de fechas** (todas las lecturas, sin promedios) con calendarios para elegir las fechas, todo visible sin desplazarse, y **exportación a CSV** del periodo elegido en el gráfico, para Excel o tu médico.
- **Historial durante el tiempo que quieras**: 8 días por defecto, o los días, meses o años que elijas, o ilimitado (*General → Datos*).
- **Icono en la barra de notificaciones** con el valor; clic = *modo ajuste* rápido, clic derecho = menú.
- **11 temas** (oscuros y claros), colores, tipo de letra y **fondos personalizables**, animaciones en toda la app.
- **Tema Neón Mecha**: estilo de panel de control futurista (morado y verde neón, esquinas cortadas, hexágonos, franjas de peligro, pantalla de arranque animada, transiciones de escáner y aviso animado cuando la glucosa está alta o baja). También cambia el overlay.
- **9 animaciones de alarma** para el overlay: parpadeo, sirena, franjas de peligro, escáner, latido rojo, terremoto, arcoíris, borde de neón e interferencia.
- **13 idiomas** (detecta el idioma de Windows automáticamente): español, English, português, français, Deutsch, italiano, Nederlands, polski, Türkçe, русский, 中文, 日本語, Filipino.
- Arranca con Windows, contraseñas cifradas con tu usuario de Windows (DPAPI), sin instalar nada más.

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

**Requisitos:** Windows 10 u 11. No hay que instalar nada más: GlucoPC usa .NET Framework 4.8, que ya viene con Windows. No necesita permisos de administrador.

### Si tu navegador bloquea la descarga

Chrome, Edge y otros navegadores basados en Chromium pueden detener la descarga porque GlucoPC «no se descarga con frecuencia». Las capturas están en inglés; en un navegador en español, los botones se llaman **Conservar** y **Conservar de todos modos**, y el texto puede variar un poco según el navegador.

1. La lista de descargas muestra un aviso de que el archivo no se descarga con frecuencia:

   <img src="docs/browser-warning.png" width="436" alt="Aviso del navegador: GlucoPC.exe no se descarga con frecuencia">

2. Pulsa **⋯** (más opciones) junto al aviso y luego **Keep** (Conservar). Si quieres, pulsa antes **Report this file as safe** (Notificar que este archivo es seguro): cada informe ayuda a que Microsoft sepa que GlucoPC es seguro, y el aviso aparecerá menos para todos.

   <img src="docs/browser-keep.png" width="250" alt="Menú de la descarga con Delete, Keep, Report this file as safe, Learn more y Copy download link">

3. Un cuadro te pide que te asegures de que confías en el archivo. Pulsa la flecha junto a **Delete** (Eliminar) y luego **Keep anyway** (Conservar de todos modos). «Publisher: Unknown» (editor desconocido) es normal, porque GlucoPC no está firmado. Aquí también puedes pulsar **Report this app as safe**.

   <img src="docs/browser-keep-anyway.png" width="400" alt="Cuadro para confirmar que confías en GlucoPC.exe, con el menú de Delete abierto mostrando Keep anyway">

El archivo se guarda entonces en tu carpeta Descargas.

### Instalar

1. Descarga **`GlucoPC.exe`** de la [última versión](../../releases/latest). Descárgalo siempre de esta página, no de otras webs.
2. Abre `GlucoPC.exe`.
3. La primera vez, GlucoPC pregunta **«¿Instalar GlucoPC en este PC?»**. Pulsa **Sí**. GlucoPC entonces:
   - se copia en `%LOCALAPPDATA%\Programs\GlucoPC`;
   - crea accesos directos en el menú Inicio y en el escritorio;
   - arranca con Windows (aparece en *Administrador de tareas → Aplicaciones de arranque*);
   - aparece en *Configuración de Windows → Aplicaciones → Aplicaciones instaladas*.

   La copia instalada se abre sola. Puedes borrar el `GlucoPC.exe` que descargaste.
4. En **Fuente de datos**, elige tu servicio, escribe tu usuario y contraseña y pulsa **Guardar y conectar**.

> ¿Pulsaste **No**? GlucoPC funciona desde donde está y no vuelve a preguntar. Para instalarlo más tarde: **General → Inicio → Instalar en este PC → Instalar**.

### Si Windows o tu antivirus avisan

GlucoPC es gratuito y de código abierto, pero el `.exe` **no está firmado digitalmente**: un certificado de firma de código cuesta dinero cada año, y GlucoPC es un proyecto personal y gratuito. Windows y algunos antivirus tratan los programas sin firma como desconocidos, así que pueden avisarte o bloquear el archivo. Es un falso positivo.

**Antes de permitirlo, asegúrate de que el archivo es auténtico:**

1. Descárgalo solo desde la [página de versiones](../../releases/latest) de este repositorio, nunca desde otras webs.
2. Opcional pero recomendable: compara su suma de comprobación. Cada versión indica la suma SHA-256 del archivo. En PowerShell, ejecuta:

   ```powershell
   Get-FileHash "$env:USERPROFILE\Downloads\GlucoPC.exe"
   ```

   El código largo que muestra debe coincidir con el de la versión (da igual mayúsculas o minúsculas). Si no coincide, borra el archivo y no lo abras.

Las actualizaciones automáticas hacen esta comprobación por ti: GlucoPC solo instala una actualización cuya suma coincide con la publicada en la versión.

**Después:**

- **Tu navegador** (Chrome, Edge y similares) dice que el archivo «no se descarga con frecuencia»: pulsa **Conservar** y luego **Conservar de todos modos**. Mira [Si tu navegador bloquea la descarga](#si-tu-navegador-bloquea-la-descarga), con capturas.
- **Windows SmartScreen** («Windows protegió su PC»): pulsa **Más información → Ejecutar de todas formas**.
- **Antivirus (p. ej. ESET)** bloquea la descarga o el archivo: es un falso positivo. Antes de permitir el archivo, comprueba que viene de la [página de versiones](../../releases/latest) de este repositorio. Después tu antivirus puede restaurarlo o añadirle una excepción. Por favor, notifícalo también como falso positivo al fabricante de tu antivirus (la mayoría tiene en su web un formulario para «enviar una muestra» o «falso positivo»). Así ayudas a todos.
- Si prefieres no fiarte de un `.exe` descargado, **compílalo tú mismo** desde este código: mira [Compilar](#-compilar). Es un solo comando.

### Actualizar a una versión nueva

**Automático (2.6.3 y posteriores):** la primera vez que GlucoPC se abre cada día, consulta las versiones publicadas de este proyecto en GitHub. Si hay una nueva, te pregunta una sola vez. Pulsa **Sí** y la descarga, la comprueba con la suma SHA-256 publicada, la instala y vuelve a abrirse. Puedes desactivar la comprobación diaria, o comprobar al momento, en **General → Actualizaciones**.

**A mano:**

1. Descarga el nuevo `GlucoPC.exe` y ábrelo. No hace falta cerrar GlucoPC antes.
2. GlucoPC pregunta **«Hay una versión nueva de GlucoPC… ¿Actualizar ahora?»** y muestra la versión instalada y la nueva. Pulsa **Sí**.

GlucoPC cierra la copia abierta, sustituye la versión instalada y abre la nueva. Tu configuración, tus cuentas, tu historial y tu elección de arranque con Windows se conservan. Puedes comprobar la versión en **General → Acerca de**.

> Si abres un `GlucoPC.exe` de la misma versión que la instalada (o más antigua), no pregunta nada: simplemente abre el GlucoPC instalado. GlucoPC nunca sustituye una versión más nueva por una más antigua.

### Si tenías la versión 2.5 o anterior (instalada con `Instalar.bat`)

Las versiones antiguas usaban un instalador por script y no se pueden cerrar automáticamente:

1. Cierra GlucoPC: clic derecho en su icono junto al reloj de Windows → **Salir**.
2. Abre el nuevo `GlucoPC.exe`. Cuando pregunte si quieres actualizar, pulsa **Sí**.

Sustituye la instalación antigua, borra los archivos del script y añade GlucoPC a las aplicaciones instaladas de Windows. Tu configuración se conserva.

### Desinstalar

*Configuración de Windows → Aplicaciones → Aplicaciones instaladas → GlucoPC → Desinstalar.* GlucoPC se cierra solo y quita el programa, los accesos directos y el arranque con Windows.

Tu configuración y tu historial de glucosa se quedan en `%APPDATA%\GlucoPC`, por si lo vuelves a instalar. Borra esa carpeta si quieres eliminarlos también.

### Usarlo sin instalar

Pulsa **No** cuando pregunte y guarda `GlucoPC.exe` donde quieras (por ejemplo, en un USB). La configuración se guarda igualmente en `%APPDATA%\GlucoPC`. Para que arranque con Windows de todos modos, activa **General → Inicio → Iniciar al encender el PC**.

## 🛠 Compilar

No hace falta Visual Studio: usa el compilador de C# que ya trae Windows.

```bat
build.bat
```

- `src/` código (C# / WinForms) · `lang/` traducciones (`keys.txt` + un archivo por idioma) · `tools/make_icon.ps1` genera el logo.
- Para añadir un idioma: copia `lang/en.txt` a `lang/xx.txt`, traduce las líneas (`número|texto`) y añádelo a la lista de `src/I18n.cs`.

## ⚠ Aviso

**GlucoPC no es un dispositivo médico.** No tomes decisiones de tratamiento solo con estos datos. Usa siempre tu medidor o la app oficial de tu sensor. Las APIs de LibreLinkUp, Dexcom y Medtrum no son oficiales y pueden cambiar.

## 📄 Licencia

[MIT](LICENSE) — libre para usar, copiar, modificar y compartir. Ver también [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) (GlucoDataHandler, MIT © 2023 Michael Pach).


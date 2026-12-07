# Clippo

<img src="src/Clippo.Windows/Assets/Clippo.png" width="64" height="64" alt="Icono de Clippo">

Un portapapeles de código abierto para Windows. Abre tu historial con **Win + V**, busca lo que copias y vuelve a pegarlo desde un panel compacto que sigue el tema de Windows.

**[Instalador para Windows](https://github.com/R4ckDev/clippo-app/releases/download/v0.1.5/Clippo-v0.1.5-setup.exe)** · [Versión portátil](https://github.com/R4ckDev/clippo-app/releases/download/v0.1.5/Clippo-v0.1.5-windows.zip) · [Contribuir](CONTRIBUTING.md)

## Qué puedes hacer

- Guardar textos, enlaces e imágenes entre reinicios.
- Buscar por contenido, título, aplicación, carpetas y etiquetas.
- Organizar favoritos que no caducan.
- Revisar y editar un elemento antes de pegarlo; ampliar imágenes desde el icono del ojo y guardarlas en PNG desde el botón inferior.
- Elegir entre 3.963 emojis de Unicode 18.0 a color y 221 símbolos.
- Buscar GIF animados en Wikimedia Commons sin clave API y copiar el archivo para pegarlo.
- Pegar texto sin formato, cambiar mayúsculas o quitar espacios.
- Pausar la captura y ajustar el tamaño y la duración del historial.

Las imágenes se buscan por título, dimensiones, carpeta y etiquetas; no incluye reconocimiento de texto dentro de ellas. Clippo guarda las nuevas copias mientras está abierto y no importa el historial anterior de Windows.

## Instalar y empezar

1. Ejecuta **Clippo-v0.1.5-setup.exe** y sigue el asistente.
2. Al terminar la instalación, Clippo se inicia en la bandeja del sistema.
3. Copia texto, un enlace o una imagen y pulsa **Win + V**.
4. Haz clic en un elemento para pegarlo en la aplicación donde estabas trabajando.

El instalador es para tu usuario, no requiere permisos de administrador y propone instalar en `%LOCALAPPDATA%\Programs\Clippo`. Incluye el runtime de .NET: no necesitas instalar .NET por separado. La opción **Iniciar con Windows** aparece activada en el asistente y se puede cambiar en los ajustes.

También puedes extraer el ZIP portátil en una carpeta y ejecutar `Clippo.exe`. En esta modalidad el inicio automático comienza desactivado y puedes activarlo desde Ajustes.

## Uso

| Control | Acción |
| --- | --- |
| **Win + V** | Abrir Clippo junto al mouse con el ajuste inicial |
| **Arrastrar la cabecera** | Mover el panel mientras está abierto |
| **Atajo configurable** | Elegir Win + V, Ctrl + Mayús + V, Alt + Mayús + V o Ctrl + V en Ajustes |
| **↑ / ↓** | Elegir un elemento del historial |
| **Enter** | Pegar el elemento seleccionado |
| **Ctrl + Enter** | Pegar la selección como texto sin formato |
| **Esc** | Ocultar el panel |

El menú **…** de cada tarjeta permite editar, organizar, copiar, marcar como favorito o eliminar. Si abres el panel desde la bandeja, seleccionar una tarjeta copia su contenido para pegarlo después.

Cerrar el panel deja Clippo en la bandeja, junto al reloj. Para terminar la aplicación, elige **Salir** en su icono. Al salir vuelve a funcionar el **Win + V de Windows**. El reemplazo del atajo no desactiva el historial de Windows ni cambia sus políticas.

## Ajustes y datos

Desde **Ajustes** puedes controlar el inicio con Windows, elegir o desactivar el atajo, pausar la captura y ajustar la conservación del historial. Por defecto conserva hasta 1.000 elementos ordinarios durante 30 días; los favoritos se mantienen hasta que los elimines.

El historial y sus ajustes se guardan en `%LOCALAPPDATA%\Clippo`, cifrados para tu cuenta mediante la protección de datos de Windows (DPAPI), con una copia de recuperación cifrada. El historial permanece en este equipo, sin cuentas ni sincronización. La búsqueda de GIF envía solo la palabra que escribes a Wikimedia Commons y requiere conexión; los emojis y símbolos funcionan sin internet.

Clippo respeta las marcas de exclusión que proporcionan algunas aplicaciones. Puedes pausar la captura antes de copiar contenido que no quieras conservar. El cifrado protege los archivos almacenados; una sesión abierta de tu cuenta puede acceder a su contenido.

Las copias normales admiten hasta 1 MB de texto o 10 MB por imagen; el historial ordinario limita las imágenes a 200 MB en total. Las miniaturas usan una caché de 32 elementos y las listas cargan solo las filas visibles. Los GIF descargados pueden ocupar una carpeta temporal limitada a 128 MB después de unos minutos. Cada GIF muestra un enlace a su página de origen para revisar la licencia. Algunas fuentes de Windows pueden tardar en mostrar los emojis más nuevos.

La conservación del formato depende de las aplicaciones de origen y destino. Windows puede impedir el pegado automático hacia una aplicación ejecutada como administrador; en ese caso puedes pegar manualmente el elemento que quedó en el portapapeles.

## Requisitos y desinstalación

- Windows 10 u 11 de 64 bits.
- El instalador y el ZIP incluyen .NET 10 para ejecutar la aplicación.
- Para compilar desde el código se necesita el **SDK de .NET 10** en Windows.

Puedes desinstalar Clippo desde **Configuración de Windows → Aplicaciones**. El historial personal se conserva en `%LOCALAPPDATA%\Clippo`; elimina esa carpeta si también quieres borrar los datos, después de salir de la aplicación.

## Compilar y probar

Desde PowerShell, en la raíz del repositorio:

~~~powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\run.ps1 -Show -NoBuild
~~~

La aplicación completa queda en `build/windows/app/Clippo.exe`. Sin `-Show`, el script de ejecución la inicia en la bandeja.

Las pruebas ordinarias comprueban almacenamiento, búsqueda, catálogos Unicode, respuestas GIF y la política de atajos. Para incluir las pruebas del portapapeles y el pegado:

~~~powershell
.\scripts\test.ps1 -Integration
~~~

Estas pruebas adicionales abren su propia ventana, usan contenido sintético y restauran el portapapeles al terminar. La ventana de prueba debe tener el foco para validar el pegado.

## Generar distribuciones

~~~powershell
.\scripts\package.ps1
.\packaging\windows\build-installer.ps1 -CompilerPath "C:\ruta\a\ISCC.exe"
~~~

El ZIP y el instalador se generan en `dist/windows/`. Para crear el instalador necesitas tener instalado Inno Setup; el proyecto no lo instala automáticamente.

## Organización

| Carpeta | Contenido |
| --- | --- |
| `src/Clippo.Windows/` | Aplicación WPF e integración con Windows |
| `tests/` | Pruebas de almacenamiento, atajos y escritorio |
| `scripts/` | Compilación, pruebas, ejecución y ZIP portátil |
| `packaging/windows/` | Asistente y compilación del instalador |
| `docs/` | Arquitectura y documentación |
| `build/` | Salidas de compilación, ignoradas por Git |
| `dist/` | Paquetes de distribución, ignorados por Git |

La solución es `Clippo.sln`. Consulta [CONTRIBUTING.md](CONTRIBUTING.md) y [la arquitectura](docs/architecture.md) para trabajar en el código.

## Licencia

Clippo se distribuye bajo la [licencia MIT](LICENSE), copyright 2026 R4ckDev. Los componentes de .NET incluidos en las distribuciones conservan sus propias licencias y avisos en la carpeta `licenses/`.

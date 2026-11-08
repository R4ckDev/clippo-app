# Contribuir a Clippo

Las correcciones y mejoras son bienvenidas. Para cambios grandes, acuerda el alcance con el mantenedor antes de implementarlos.

## Preparar el entorno

Trabaja en Windows con Git y el SDK de .NET 10. Desde la raíz:

~~~powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\run.ps1 -Show -NoBuild
~~~

La compilación publica una aplicación de Windows x64 con su runtime en `build/windows/app/`. El proyecto no utiliza paquetes externos para la interfaz ni para las pruebas. El SDK puede descargar los componentes oficiales de .NET necesarios para publicar si no están en su caché.

## Organización

- `src/Clippo.Windows/`: aplicación, modelos, servicios nativos y ventanas WPF.
- `tests/Clippo.Windows.Tests/`: persistencia cifrada, recuperación y búsqueda.
- `tests/Clippo.Windows.HotkeyTests/`: política de atajos con eventos simulados.
- `tests/Clippo.Windows.IntegrationTests/`: portapapeles y pegado en una ventana de prueba.
- `scripts/`: herramientas de desarrollo y publicación.
- `packaging/windows/`: instalador para el usuario actual.
- `docs/`: decisiones y funcionamiento del proyecto.

Consulta [docs/architecture.md](docs/architecture.md) antes de modificar la captura, el almacenamiento o los atajos.

## Validar un cambio

Ejecuta `scripts/test.ps1` para las comprobaciones de almacenamiento y atajos. Si modificas el portapapeles, el pegado o la integración de escritorio, ejecuta también:

~~~powershell
.\scripts\test.ps1 -Integration
~~~

Las pruebas nativas requieren acceso al escritorio y al portapapeles. Hacen las comprobaciones con contenido sintético, restauran el portapapeles original y nunca deben guardar contenido personal en sus resultados. Da el foco a su ventana cuando se solicite.

Comprueba manualmente los flujos de interfaz que cambies, incluido el tema claro u oscuro y el uso del teclado. No instales una versión de pruebas sobre una instalación personal para comprobar el asistente: utiliza el modo de pruebas que ofrece el script del instalador.

En cada cambio explica el problema, el comportamiento resultante y cómo lo verificaste. Incluye una captura cuando cambies la interfaz. Mantén los cambios centrados en su objetivo y evita incluir compilaciones, historiales, registros o distribuciones en Git.

## Crear paquetes

~~~powershell
.\scripts\package.ps1
.\packaging\windows\build-installer.ps1 -CompilerPath "C:\ruta\a\ISCC.exe"
~~~

El paquete portátil contiene la aplicación, su runtime, la documentación y las licencias correspondientes. El asistente se compila con Inno Setup instalado por el desarrollador. Las salidas están en `dist/windows/`.

Las contribuciones se publican bajo la licencia MIT del proyecto.

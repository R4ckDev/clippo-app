# Arquitectura de Clippo

Clippo es una aplicación WPF de Windows x64 sobre .NET 10. Funciona en el escritorio del usuario y permanece en la bandeja. No necesita un servicio de Windows ni permisos de administrador.

## Flujo de una copia

`ClipboardMonitor` recibe notificaciones de Windows, lee los formatos compatibles y crea un `ClipboardEntry`. Conserva texto Unicode, HTML y RTF cuando existen; las imágenes se normalizan a PNG.

Las marcas de exclusión y las escrituras realizadas por Clippo se omiten antes de crear una entrada. La captura admite hasta 1 MB de texto y 10 MB por imagen, con un máximo de 30 millones de píxeles.

`ClipboardStore` deduplica por contenido y conserva el título, las etiquetas, la carpeta y el estado de favorito. Aplica el límite y la caducidad a las entradas ordinarias; los favoritos quedan fuera de esa limpieza. La búsqueda consulta texto y metadatos sin distinguir mayúsculas o acentos.

## Historial persistente

`AppState` reúne las entradas, las carpetas y los ajustes. `ClipboardStore` serializa el estado y usa DPAPI para cifrarlo con la cuenta de Windows actual.

Los archivos están en `%LOCALAPPDATA%\Clippo`. El guardado reemplaza el archivo de forma atómica y conserva una copia de seguridad cifrada. Si la copia principal no puede leerse, intenta recuperar la copia de seguridad. Si ninguna puede recuperarse, bloquea las escrituras para conservar los originales y la aplicación pausa la captura.

El cifrado no proporciona sincronización entre equipos ni aislamiento frente a otra aplicación que ya se ejecute dentro de la misma cuenta.

## Atajo y pegado

`KeyboardService` instala un hook de teclado mientras Clippo está abierto. La política de atajos distingue las pulsaciones físicas de la entrada inyectada para evitar que el pegado genere un bucle. Win + V abre Clippo; Ctrl + V mantiene el pegado habitual por defecto.

Al abrir el panel desde el atajo se conserva la ventana de destino. `PasteService` espera a que se suelten los modificadores, escribe los formatos seleccionados y solicita devolver el foco a esa ventana. Solo envía el pegado si confirma que el destino sigue siendo la ventana activa. Si no puede comprobarlo, informa del fallo y evita escribir en otra aplicación.

Al salir se retiran el hook, el oyente del portapapeles y el icono de la bandeja. No se cambia la configuración del historial integrado de Windows.

## Interfaz e inicio

`App` coordina la instancia única, la bandeja, la captura y los guardados. `MainWindow` presenta el historial, los filtros y la edición. `WindowsAppearance` aplica colores claros u oscuros y adapta el contraste a Windows. Los iconos de la interfaz utilizan geometría vectorial.

`StartupService` gestiona el inicio para el usuario actual. La instalación por usuario vive en `%LOCALAPPDATA%\Programs\Clippo`, mientras que el historial se conserva en una carpeta distinta.

## Compilación y distribución

`scripts/build.ps1` publica en `build/windows/app/` con el runtime de .NET incluido. Copia las licencias de los paquetes oficiales de runtime restaurados por el SDK. `scripts/package.ps1` añade la documentación y crea el ZIP portátil. El asistente se define en `packaging/windows/` y utiliza la misma aplicación publicada.

Las pruebas ordinarias comprueban almacenamiento y política de atajos sin inyectar teclas reales. Las pruebas de integración usan un escritorio Windows, contenido sintético y una ventana propia para comprobar captura y pegado.

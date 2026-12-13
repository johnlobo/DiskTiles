# DiskTiles

Analizador de espacio en disco para Windows, macOS y Linux. La interfaz en español está hecha con Avalonia en `avalonia/`. Windows también dispone de una edición clásica en Windows Forms. Ambas comparten la lógica de `Core.cs` y `Platform.cs`.

## Capturas

Interfaz de Avalonia en los tres sistemas con la misma carpeta de ejemplo.

### Windows

![Mapa de rectángulos en Windows](docs/mapa-windows.png)

![Contenido de una carpeta en Windows](docs/contenido-windows.png)

### Linux

![Mapa de rectángulos en Linux](docs/mapa-linux.png)

![Contenido de una carpeta en Linux](docs/contenido-linux.png)

### Mac

![Mapa de rectángulos en Mac](docs/mapa-mac.png)

![Contenido de una carpeta en Mac](docs/contenido-mac.png)

## Características

- **Análisis de una unidad o carpeta**: elige una unidad (fijas y extraíbles), tu carpeta de usuario o cualquier carpeta con «Examinar…», o escribe la ruta. El análisis se hace en segundo plano, muestra el progreso y se puede detener (los resultados parciales se conservan).
- **Árbol de carpetas** ordenado por tamaño, con el tamaño de cada carpeta y su porcentaje respecto a la carpeta superior.
- **Vistas del análisis** (también disponibles en la edición clásica de Windows):
  - *Contenido de la carpeta*: subcarpetas y ficheros de la carpeta seleccionada, con tamaño, barra de porcentaje, tipo y fecha de modificación.
  - *Ficheros más grandes*: los 500 ficheros más grandes de todo el análisis, con la carpeta en la que están.
  - *Por tipo de fichero*: espacio y número de ficheros por extensión (hasta 300 extensiones).
- **Listas ordenables** haciendo clic en las cabeceras de columna; iconos y nombres de tipo del propio Windows.
- **Marcado con la tecla Insert**: marca o desmarca la fila actual y baja a la siguiente, para seleccionar varios elementos con el teclado. `Esc` quita las marcas.
- **Envío a la papelera**: botón, tecla `Supr` o menú contextual. Pide confirmación y muestra el tamaño total; si entre los elementos hay carpetas de Windows, de programas instalados o datos de aplicaciones (AppData / ProgramData), pide una segunda confirmación. Tras borrar, el árbol y las listas se actualizan sin repetir el análisis. Para liberar el espacio hay que vaciar la papelera.
- **Menú contextual** en las listas: abrir, mostrar en el Explorador, ir a su carpeta en el árbol, copiar la ruta y enviar a la papelera. También hay menú en el árbol.
- **Botón «subir»** (o tecla Retroceso) para ir a la carpeta superior.
- **Información de la unidad** en la barra de estado (espacio libre y total) y aviso de las carpetas a las que no se ha podido acceder o que han dado errores de lectura.
- Ignora uniones y enlaces simbólicos para evitar bucles, y cuenta como 0 bytes los ficheros de OneDrive que están solo en la nube.
- Cuenta lo que ocupa cada fichero en disco, no lo que dice medir: los ficheros dispersos (discos de máquinas virtuales) o comprimidos no se inflan. Si la diferencia pasa de 100 MB, el nombre muestra el tamaño nominal.
- Compatible con pantallas de alta densidad (DPI).

## Uso

Ejecuta `DiskTiles.exe`. También se puede pasar una ruta como argumento para que analice esa carpeta nada más abrir:

```powershell
.\DiskTiles.exe C:\Users
```

Algunas carpetas del sistema solo se pueden leer con permisos de administrador; en ese caso la aplicación las marca como «[sin acceso]» y te lo indica al terminar el análisis.

## Compilar

Requisitos: Windows con .NET Framework 4.x (viene incluido) y PowerShell. No hace falta Visual Studio.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

El script usa `csc.exe` de `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319` y genera `DiskTiles.exe` en la misma carpeta. Si existe `disco.ico`, se usa como icono de la aplicación.

## Versión para Windows, macOS y Linux

En `avalonia/` hay una segunda interfaz, hecha con Avalonia, que usa la misma lógica (`Core.cs` y `Platform.cs`). Necesita el SDK de .NET 10.

```powershell
dotnet run --project avalonia -c Release
```

Para generar una aplicación que no necesite .NET instalado (cambiando `linux-x64` por `win-x64`, `osx-arm64` u `osx-x64`):

```powershell
dotnet publish avalonia -c Release -r linux-x64 --self-contained
```

La interfaz tiene cinco pestañas. **Resumen** ocupa todo el ancho y muestra las cifras del análisis, los elementos más grandes y una vista previa del mapa. **Mapa**, **Contenido**, **Archivos más grandes** y **Tipos** comparten el árbol lateral. Al pulsar un rectángulo o una fila, el árbol despliega su ruta y selecciona el elemento. En **Tipos** selecciona el archivo más grande de la extensión elegida. En el mapa, un doble clic permite entrar en una carpeta y Retroceso permite subir.

**Archivos más grandes** y **Tipos** abarcan todo el análisis. **Contenido** y **Mapa** se centran en la carpeta que estás explorando.

Otras diferencias con la versión de Windows Forms: los iconos y los nombres de tipo de fichero son propios (no los de Windows), la barra espaciadora marca igual que Insert y en Mac se envía a la papelera con Cmd+Retroceso.

## Ficheros

| Fichero | Descripción |
|---|---|
| `Program.cs` | Interfaz (con los iconos y tipos de Windows) |
| `Platform.cs` | Papelera, discos, abrir ficheros y textos de cada sistema |
| `Core.cs` | Modelo, escáner, rutas, carpetas protegidas y cambios en el árbol |
| `build.ps1` | Script de compilación |
| `disco.ico` | Icono de la aplicación |

## Descargar

Las compilaciones están en la sección [Releases](../../releases) del repositorio. Las compilaciones son autónomas. Los paquetes de macOS llevan una firma local y se distribuyen sin notarización.

| Fichero | Sistema |
|---|---|
| `DiskTiles-windows-x64.zip` | Windows, interfaz nueva (con mapa) |
| `DiskTiles-clasico.exe` | Windows, versión clásica de Windows Forms |
| `DiskTiles-linux-x64.tar.gz` | Linux de 64 bits con escritorio |
| `DiskTiles-mac-AppleSilicon.zip` | Mac con procesador Apple |
| `DiskTiles-mac-Intel.zip` | Mac con procesador Intel |

- **Windows**: descomprime y ejecuta `DiskTiles.exe`. Si SmartScreen avisa, «Más información» y «Ejecutar de todas formas».
- **Linux**: `tar xzf DiskTiles-linux-x64.tar.gz` y `./DiskTiles/DiskTiles`.
- **Mac**: descomprime, y antes de abrirlo por primera vez ejecuta `xattr -cr DiskTiles.app` en la Terminal.

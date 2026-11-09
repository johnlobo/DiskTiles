# EspacioDisco

Analizador de espacio en disco para Windows, escrito en C# con Windows Forms (.NET Framework 4.x). Todo el código está en un único fichero, `Program.cs`, y no necesita instalar nada: se compila con el compilador de C# que ya incluye Windows.

La interfaz está en español.

## Características

- **Análisis de una unidad o carpeta**: elige una unidad (fijas y extraíbles), tu carpeta de usuario o cualquier carpeta con «Examinar…», o escribe la ruta. El análisis se hace en segundo plano, muestra el progreso y se puede detener (los resultados parciales se conservan).
- **Árbol de carpetas** ordenado por tamaño, con el tamaño de cada carpeta y su porcentaje respecto a la carpeta superior.
- **Tres pestañas**:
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
- Compatible con pantallas de alta densidad (DPI).

## Uso

Ejecuta `EspacioDisco.exe`. También se puede pasar una ruta como argumento para que analice esa carpeta nada más abrir:

```powershell
.\EspacioDisco.exe C:\Users
```

Algunas carpetas del sistema solo se pueden leer con permisos de administrador; en ese caso la aplicación las marca como «[sin acceso]» y te lo indica al terminar el análisis.

## Compilar

Requisitos: Windows con .NET Framework 4.x (viene incluido) y PowerShell. No hace falta Visual Studio.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

El script usa `csc.exe` de `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319` y genera `EspacioDisco.exe` en la misma carpeta. Si existe `disco.ico`, se usa como icono de la aplicación.

## Ficheros

| Fichero | Descripción |
|---|---|
| `Program.cs` | Código fuente de la aplicación |
| `build.ps1` | Script de compilación |
| `disco.ico` | Icono de la aplicación |

## Descargar

El ejecutable ya compilado está en la sección [Releases](../../releases) del repositorio.

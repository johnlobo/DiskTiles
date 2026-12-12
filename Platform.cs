// DiskTiles - Lo que cambia de un sistema a otro: papelera, discos, abrir ficheros y textos.
// No depende de Windows Forms. La rama de Windows usa la API nativa; las de macOS y Linux, órdenes del sistema.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EspacioDisco
{
    class Command
    {
        public string Exe;
        public string Args;

        public Command(string exe, params string[] args)
        {
            Exe = exe;
            string[] quoted = new string[args.Length];
            for (int i = 0; i < args.Length; i++) quoted[i] = Quote(args[i]);
            Args = string.Join(" ", quoted);
        }

        // Reglas de entrecomillado de la línea de órdenes de .NET: un nombre de fichero puede
        // contener espacios, comillas o barras invertidas y debe llegar tal cual
        public static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new char[] { ' ', '\t', '\n', '\v', '"' }) < 0) return arg;
            StringBuilder b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') b.Append('\\', slashes * 2 + 1);
                else b.Append('\\', slashes);
                slashes = 0;
                b.Append(c);
            }
            b.Append('\\', slashes * 2);
            return b.Append('"').ToString();
        }
    }

    static class Platform
    {
        // ---------------------------------------------------------- Textos

        public static string ShowLabel
        {
            get { return !PathUtil.Unix ? "Mostrar en el Explorador" : PathUtil.Mac ? "Mostrar en Finder" : "Abrir la carpeta que lo contiene"; }
        }

        public static string TrashFullName
        {
            get { return !PathUtil.Unix ? "la Papelera de reciclaje" : "la papelera"; }
        }

        public static string DriveWord { get { return PathUtil.Unix ? "Disco" : "Unidad"; } }

        public static string SystemWarning
        {
            get
            {
                string what = !PathUtil.Unix ? "a Windows, a programas instalados o a datos de aplicaciones (AppData / ProgramData)"
                    : PathUtil.Mac ? "a macOS, a aplicaciones instaladas o a sus datos (Library)"
                    : "al sistema, a programas instalados o a datos de aplicaciones (.config / .local)";
                return "⚠ ATENCIÓN\n\nAlgunos de los elementos pertenecen " + what + ".\n\nBorrarlos puede hacer que " +
                    (!PathUtil.Unix ? "Windows" : "el sistema") + " o algún programa deje de funcionar correctamente.\n\n¿Seguro que quieres continuar?";
            }
        }

        // Cómo ver las carpetas a las que no se ha podido entrar
        public static string DeniedHint(int count)
        {
            string see = count == 1 ? "verla" : "verlas";
            if (!PathUtil.Unix) return "ejecuta como administrador para " + see;
            if (PathUtil.Mac) return "da a la aplicación acceso total al disco para " + see;
            return "hacen falta más permisos para " + see;
        }

        // ---------------------------------------------------------- Espacio ocupado

        // Un fichero disperso (p. ej. el disco de una máquina virtual) o comprimido ocupa menos de lo que mide
        public static long SizeOnDisk(FileInfo f, long length)
        {
            try
            {
                if (Path.DirectorySeparatorChar == '/') return AllocatedUnix(f.FullName, length);
                // En Windows solo se consulta cuando los atributos lo anuncian: es una llamada más por fichero
                if ((f.Attributes & (FileAttributes.SparseFile | FileAttributes.Compressed)) == 0) return length;
                string path = f.FullName;
                if (path.Length >= 260 && !path.StartsWith("\\\\")) path = "\\\\?\\" + path;
                uint high;
                uint low = GetCompressedFileSize(path, out high);
                if (low == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0) return length;
                return ((long)high << 32) | low;
            }
            catch { return length; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSize(string path, out uint high);

        // Linux: statx, cuya estructura es igual en todos los procesadores
        [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
        static extern int Statx(int dirfd, byte[] path, int flags, uint mask, byte[] buffer);

        // macOS: en Intel la estructura actual es «lstat$INODE64»; en Apple Silicon, «lstat»
        [DllImport("libc", EntryPoint = "lstat$INODE64", SetLastError = true)]
        static extern int LstatIntel(byte[] path, byte[] buffer);

        [DllImport("libc", EntryPoint = "lstat", SetLastError = true)]
        static extern int LstatArm(byte[] path, byte[] buffer);

        static int macStat;    // 0 sin decidir, 1 Intel, 2 Apple Silicon

        static long AllocatedUnix(string path, long length)
        {
            byte[] name = Encoding.UTF8.GetBytes(path + "\0");
            byte[] buffer = new byte[256];
            int sizeAt, blocksAt;
            if (PathUtil.Mac)
            {
                if (macStat == 0)
                {
                    try { LstatIntel(name, buffer); macStat = 1; }
                    catch (EntryPointNotFoundException) { macStat = 2; }
                }
                if ((macStat == 1 ? LstatIntel(name, buffer) : LstatArm(name, buffer)) != 0) return length;
                sizeAt = 96; blocksAt = 104;
            }
            else
            {
                const int AT_FDCWD = -100, AT_SYMLINK_NOFOLLOW = 0x100;
                const uint STATX_SIZE = 0x200, STATX_BLOCKS = 0x400;
                if (Statx(AT_FDCWD, name, AT_SYMLINK_NOFOLLOW, STATX_SIZE | STATX_BLOCKS, buffer) != 0) return length;
                sizeAt = 40; blocksAt = 48;
            }
            // Si el tamaño leído no coincide con el conocido, no se está interpretando bien la estructura
            if (BitConverter.ToInt64(buffer, sizeAt) != length) return length;
            return BitConverter.ToInt64(buffer, blocksAt) * 512;    // como «du»
        }

        // ---------------------------------------------------------- Abrir

        public static Command OpenCommand(string path)
        {
            return new Command(PathUtil.Mac ? "open" : "xdg-open", path);
        }

        public static Command ShowCommand(string path)
        {
            if (PathUtil.Mac) return new Command("open", "-R", path);
            int cut = path.TrimEnd('/').LastIndexOf('/');
            return new Command("xdg-open", cut > 0 ? path.Substring(0, cut) : "/");
        }

        public static void Open(string path)
        {
            if (!PathUtil.Unix) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else Start(OpenCommand(path));
        }

        public static void ShowInFileManager(string path)
        {
            if (!PathUtil.Unix) Process.Start("explorer.exe", "/select,\"" + path + "\"");
            else Start(ShowCommand(path));
        }

        static void Start(Command c)
        {
            Process.Start(new ProcessStartInfo(c.Exe, c.Args) { UseShellExecute = false });
        }

        // ---------------------------------------------------------- Papelera

        // Órdenes que se prueban en orden. Ninguna borra de forma definitiva.
        public static List<Command> TrashCommands(string path, bool isLink)
        {
            List<Command> list = new List<Command>();
            if (PathUtil.Mac)
            {
                list.Add(new Command("/usr/bin/trash", path));     // incluida desde macOS 15
                // Para versiones anteriores, se le pide a Finder. «as alias» sigue los enlaces
                // simbólicos, así que con un enlace enviaría a la papelera su destino: no se usa
                if (!isLink)
                    list.Add(new Command("osascript", "-e", "on run argv",
                        "-e", "tell application \"Finder\" to delete (POSIX file (item 1 of argv) as alias)",
                        "-e", "end run", path));
            }
            else
            {
                list.Add(new Command("gio", "trash", "--", path));
                list.Add(new Command("trash-put", "--", path));    // paquete trash-cli
            }
            return list;
        }

        // Devuelve null o el motivo del primer error. Quien llama comprueba qué se ha borrado.
        public static string MoveToTrash(IList<string> paths, IntPtr owner)
        {
            if (!PathUtil.Unix) { RecycleWindows(paths, owner); return null; }

            string firstError = null;
            foreach (string path in paths)
            {
                bool isLink = false;
                try { isLink = (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; } catch { }
                string error = TryTrash(TrashCommands(path, isLink));
                if (firstError == null) firstError = error;
            }
            return firstError;
        }

        static string TryTrash(List<Command> commands)
        {
            string error = null;
            foreach (Command c in commands)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(c.Exe, c.Args);
                    psi.UseShellExecute = false;
                    psi.RedirectStandardError = true;
                    using (Process p = Process.Start(psi))
                    {
                        string text = p.StandardError.ReadToEnd().Trim();
                        p.WaitForExit();
                        if (p.ExitCode == 0) return null;
                        error = text.Length > 0 ? text : c.Exe + " terminó con el código " + p.ExitCode;
                    }
                }
                catch (Win32Exception) { }     // la orden no está instalada
            }
            return error ?? "No se ha encontrado ninguna herramienta para usar la papelera (en Linux, instala gio o trash-cli).";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags;
            public int fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
        }

        const uint FO_DELETE = 3;
        const ushort FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_WANTNUKEWARNING = 0x4000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        static void RecycleWindows(IList<string> paths, IntPtr owner)
        {
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
            op.hwnd = owner;
            op.wFunc = FO_DELETE;
            string[] all = new string[paths.Count];
            paths.CopyTo(all, 0);
            op.pFrom = string.Join("\0", all) + "\0";
            op.fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING);
            SHFileOperation(ref op);
        }

        // ---------------------------------------------------------- Discos

        public static List<string> MountNames()
        {
            List<string> list = new List<string>();
            try { foreach (DriveInfo d in DriveInfo.GetDrives()) list.Add(d.Name); }
            catch { }
            return list;
        }

        // En macOS y Linux, DriveInfo devuelve también montajes internos: solo se ofrecen estos
        public static bool IsUserMount(string name)
        {
            if (name == "/") return true;
            if (PathUtil.Mac) return name.StartsWith("/Volumes/", StringComparison.Ordinal);
            if (name.StartsWith("/mnt/wsl", StringComparison.Ordinal)) return false;    // internos de WSL
            if (name == "/home") return true;
            foreach (string prefix in new string[] { "/home/", "/media/", "/mnt/", "/run/media/" })
                if (name.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        // Unidades o discos que se ofrecen para analizar
        public static List<string> UserDrives()
        {
            List<string> list = new List<string>();
            if (PathUtil.Unix)
            {
                foreach (string name in MountNames())
                    if (IsUserMount(name) && Directory.Exists(name)) list.Add(name);
                return list;
            }
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                        list.Add(d.Name);
                }
                catch { }
            }
            return list;
        }

        // El montaje que contiene la ruta: el más largo que coincida
        public static string MountOf(string path, IList<string> mounts)
        {
            string best = null;
            foreach (string m in mounts)
                if ((PathUtil.SamePath(path, m) || PathUtil.IsUnder(path, m)) && (best == null || m.Length > best.Length))
                    best = m;
            return best;
        }

        // Montajes que cuelgan de la carpeta analizada. Al analizar no se entra en ellos: son otros
        // discos, sistemas virtuales (/proc, /sys) o, en macOS, una segunda vista de los mismos datos
        public static HashSet<string> MountsUnder(string root, IList<string> mounts)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string m in mounts)
                if (!PathUtil.SamePath(m, root) && PathUtil.IsUnder(m, root)) set.Add(m);
            return set;
        }

        public static DriveInfo DriveFor(string path)
        {
            if (!PathUtil.Unix) return new DriveInfo(Path.GetPathRoot(path));
            return new DriveInfo(MountOf(path, MountNames()) ?? "/");
        }

        // Unidad donde un borrado puede ser definitivo (solo Windows; las órdenes de macOS y Linux
        // fallan en lugar de borrar)
        public static bool MayLackTrash(string path)
        {
            if (PathUtil.Unix) return false;
            try { return new DriveInfo(Path.GetPathRoot(path)).DriveType != DriveType.Fixed; }
            catch { return true; }   // rutas de red (\\servidor\recurso): DriveInfo no las admite y no hay papelera
        }
    }
}

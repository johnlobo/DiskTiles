// DiskTiles - Lógica sin interfaz: modelo, escáner, rutas, carpetas protegidas y cambios en el árbol.
// No depende de Windows Forms ni de llamadas nativas.

using System;
using System.Collections.Generic;
using System.IO;

namespace EspacioDisco
{
    // ------------------------------------------------------------------ Modelo

    class DirNode
    {
        public string Path;
        public string Name;
        public long Size;
        public long FileCount;
        public bool Denied;          // sin permiso de lectura
        public string Error;         // otro error al leer la carpeta (E/S, ruta demasiado larga…)
        public DateTime Modified;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
        public List<FileRec> Files = new List<FileRec>();   // ficheros directos de la carpeta
        public object View;          // elemento que lo representa en la interfaz (p. ej. el nodo del árbol)
    }

    class FileRec
    {
        public string Name;
        public long Size;            // lo que ocupa en disco
        public long Nominal;         // lo que dice medir (mayor en ficheros dispersos o comprimidos)
        public DateTime Modified;
    }

    class FileEntry
    {
        public string Path;
        public long Size;
        public long Nominal;
        public DateTime Modified;
    }

    class ExtStat
    {
        public string Ext;
        public long Size;
        public long Count;
    }

    class ItemInfo
    {
        public string Path;      // null = no es un elemento del disco (p. ej. estadística de extensión)
        public string Name;
        public long Size;
        public double Pct;
        public bool IsDir;
        public DirNode Dir;
        public DateTime Modified;
        public string Type = "";
        public string Folder = "";
        public long Count;
        public int Icon = -1;
    }

    // ------------------------------------------------------------------ Escáner

    class Scanner
    {
        // Ficheros de OneDrive "solo en la nube": no ocupan espacio real en disco
        // (FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | FILE_ATTRIBUTE_RECALL_ON_OPEN)
        public const FileAttributes CloudOnly = (FileAttributes)0x400000 | (FileAttributes)0x40000;
        const int TopKeep = 500;

        public volatile bool Cancel;
        public long FilesScanned;
        public long BytesScanned;
        public volatile string CurrentPath = "";
        public int DeniedCount;
        public int ErrorCount;
        public List<FileEntry> TopFiles = new List<FileEntry>();
        public Dictionary<string, ExtStat> Exts = new Dictionary<string, ExtStat>(StringComparer.OrdinalIgnoreCase);
        long topThreshold = 0;
        HashSet<string> skip;    // montajes en los que no se entra (solo macOS y Linux)

        public DirNode Scan(string root)
        {
            skip = PathUtil.Unix ? Platform.MountsUnder(root, Platform.MountNames()) : null;
            DirNode node = new DirNode();
            node.Path = root;
            node.Name = root;
            ScanDir(node);
            TrimTop();
            return node;
        }

        void ScanDir(DirNode node)
        {
            if (Cancel) return;
            CurrentPath = node.Path;
            FileInfo[] files;
            DirectoryInfo[] dirs;
            try
            {
                DirectoryInfo di = new DirectoryInfo(node.Path);
                files = di.GetFiles();
                dirs = di.GetDirectories();
            }
            catch (UnauthorizedAccessException)
            {
                node.Denied = true;
                DeniedCount++;
                return;
            }
            catch (System.Security.SecurityException)
            {
                node.Denied = true;
                DeniedCount++;
                return;
            }
            catch (Exception ex)
            {
                // Rutas demasiado largas, errores de E/S, carpetas que desaparecen durante el análisis…
                node.Error = ex.Message;
                ErrorCount++;
                return;
            }

            foreach (FileInfo f in files)
            {
                long len, nominal;
                DateTime mod = DateTime.MinValue;
                try
                {
                    bool cloud = (f.Attributes & CloudOnly) != 0;
                    nominal = f.Length;
                    len = cloud ? 0 : Platform.SizeOnDisk(f, nominal);
                }
                catch { continue; }
                try { mod = f.LastWriteTime; } catch { }
                FileRec rec = new FileRec();
                rec.Name = f.Name;
                rec.Size = len;
                rec.Nominal = nominal;
                rec.Modified = mod;
                node.Files.Add(rec);
                node.Size += len;
                node.FileCount++;
                FilesScanned++;
                BytesScanned += len;
                AddExt(f.Extension, len);
                ConsiderTop(f.FullName, len, nominal, mod);
            }

            foreach (DirectoryInfo d in dirs)
            {
                if (Cancel) break;
                // Evita bucles con uniones/enlaces simbólicos
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (skip != null && skip.Contains(d.FullName)) continue;
                DirNode child = new DirNode();
                child.Path = d.FullName;
                child.Name = d.Name;
                child.Parent = node;
                try { child.Modified = d.LastWriteTime; } catch { }
                node.Children.Add(child);
                ScanDir(child);
                node.Size += child.Size;
                node.FileCount += child.FileCount;
            }
            node.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
        }

        void ConsiderTop(string path, long len, long nominal, DateTime mod)
        {
            if (TopFiles.Count < TopKeep || len > topThreshold)
            {
                FileEntry e = new FileEntry();
                e.Path = path;
                e.Size = len;
                e.Nominal = nominal;
                e.Modified = mod;
                TopFiles.Add(e);
                if (TopFiles.Count >= TopKeep * 2) TrimTop();
            }
        }

        // Rehace la lista de ficheros más grandes a partir del árbol (p. ej. después de borrar)
        public void RebuildTop(DirNode root)
        {
            TopFiles.Clear();
            topThreshold = 0;
            Stack<DirNode> pending = new Stack<DirNode>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                DirNode n = pending.Pop();
                foreach (FileRec f in n.Files)
                    if (TopFiles.Count < TopKeep || f.Size > topThreshold)
                        ConsiderTop(System.IO.Path.Combine(n.Path, f.Name), f.Size, f.Nominal, f.Modified);
                foreach (DirNode c in n.Children) pending.Push(c);
            }
            TrimTop();
        }

        // Descuenta un fichero borrado de la estadística por extensión
        public void RemoveExt(string fileName, long len)
        {
            string ext;
            try { ext = System.IO.Path.GetExtension(fileName) ?? ""; } catch { return; }
            ExtStat s;
            if (!Exts.TryGetValue(ext, out s)) return;
            s.Size -= len;
            s.Count--;
            if (s.Count <= 0) Exts.Remove(ext);
        }

        void AddExt(string ext, long len)
        {
            if (string.IsNullOrEmpty(ext)) ext = "";
            ExtStat s;
            if (!Exts.TryGetValue(ext, out s))
            {
                s = new ExtStat();
                s.Ext = ext.ToLowerInvariant();
                Exts[ext] = s;
            }
            s.Size += len;
            s.Count++;
        }

        void TrimTop()
        {
            TopFiles.Sort((a, b) => b.Size.CompareTo(a.Size));
            if (TopFiles.Count > TopKeep) TopFiles.RemoveRange(TopKeep, TopFiles.Count - TopKeep);
            if (TopFiles.Count >= TopKeep) topThreshold = TopFiles[TopFiles.Count - 1].Size;
        }
    }

    // ------------------------------------------------------------------ Rutas

    static class PathUtil
    {
        // No son de solo lectura para poder probar el comportamiento de otro sistema
        public static char Sep = Path.DirectorySeparatorChar;
        public static bool Unix = Path.DirectorySeparatorChar == '/';
        public static bool Mac = Path.DirectorySeparatorChar == '/' &&
                                 Directory.Exists("/System/Library") && Directory.Exists("/Applications");

        // Windows y macOS no distinguen mayúsculas en los nombres (en su configuración normal); Linux sí
        public static StringComparison Comparison
        {
            get { return Unix && !Mac ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; }
        }

        public static bool SamePath(string a, string b)
        {
            if (a == null || b == null) return false;
            return string.Equals(a.TrimEnd(Sep), b.TrimEnd(Sep), Comparison);
        }

        public static bool IsUnder(string path, string dir)
        {
            if (path == null || dir == null) return false;
            return path.StartsWith(dir.TrimEnd(Sep) + Sep, Comparison);
        }

        // Convierte lo que escribe el usuario en una ruta completa
        public static string Expand(string text)
        {
            string path = (text ?? "").Trim().Trim('"');
            if (!Unix && path.Length == 2 && path[1] == ':') path += Sep;
            try { path = Path.GetFullPath(path); } catch { }
            return path;
        }

        // Quita la barra final, salvo en la raíz («C:\» o «/»)
        public static string TrimDir(string path)
        {
            return Path.GetPathRoot(path) != path ? path.TrimEnd(Sep) : path;
        }
    }

    // ------------------------------------------------------------------ Carpetas protegidas

    // Elementos cuyo borrado pide una segunda confirmación
    static class ProtectedPaths
    {
        public static string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static bool IsProtected(string p)
        {
            return PathUtil.Unix ? IsProtectedUnix(p) : IsProtectedWindows(p);
        }

        // Protegido si está dentro de una carpeta del sistema o si la contiene
        static bool Touches(string p, string folder)
        {
            return PathUtil.SamePath(p, folder) || PathUtil.IsUnder(p, folder) || PathUtil.IsUnder(folder, p);
        }

        static bool IsProtectedWindows(string p)
        {
            Environment.SpecialFolder[] sys = {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData
            };
            foreach (Environment.SpecialFolder f in sys)
            {
                string r = Environment.GetFolderPath(f);
                if (string.IsNullOrEmpty(r)) continue;
                if (Touches(p, r)) return true;
            }
            if (PathUtil.SamePath(p, Home)) return true;
            string root = Path.GetPathRoot(p);
            if (root != null && PathUtil.SamePath(p, root)) return true;
            string name = (Path.GetFileName(p.TrimEnd(PathUtil.Sep)) ?? "").ToLowerInvariant();
            string[] names = { "pagefile.sys", "hiberfil.sys", "swapfile.sys", "dumpstack.log.tmp", "$recycle.bin",
                               "system volume information", "recovery", "bootmgr", "$windows.~ws", "$winreagent" };
            return Array.IndexOf(names, name) >= 0;
        }

        static bool IsProtectedUnix(string p)
        {
            List<string> sys = new List<string>(new string[] { "/bin", "/sbin", "/usr", "/etc", "/var", "/dev", "/opt" });
            if (PathUtil.Mac)
                sys.AddRange(new string[] { "/System", "/Library", "/Applications", "/private" });
            else
                sys.AddRange(new string[] { "/boot", "/lib", "/lib32", "/lib64", "/proc", "/sys", "/run", "/root" });
            if (!string.IsNullOrEmpty(Home))
            {
                // Datos de aplicaciones del usuario
                string h = Home.TrimEnd('/');
                if (PathUtil.Mac) sys.Add(h + "/Library");
                sys.Add(h + "/.config");
                sys.Add(h + "/.local/share");
                if (PathUtil.SamePath(p, Home)) return true;
            }
            if (p == "/") return true;
            foreach (string r in sys)
                if (Touches(p, r)) return true;
            return false;
        }
    }

    // ------------------------------------------------------------------ Cambios en el árbol

    static class TreeOps
    {
        public static DirNode Find(DirNode root, string path)
        {
            if (root == null || path == null) return null;
            if (PathUtil.SamePath(path, root.Path)) return root;
            if (!PathUtil.IsUnder(path, root.Path)) return null;
            string rel = path.Substring(root.Path.TrimEnd(PathUtil.Sep).Length).Trim(PathUtil.Sep);
            DirNode n = root;
            foreach (string part in rel.Split(PathUtil.Sep))
            {
                DirNode next = null;
                foreach (DirNode c in n.Children)
                    if (string.Equals(c.Name, part, PathUtil.Comparison)) { next = c; break; }
                if (next == null) return null;
                n = next;
            }
            return n;
        }

        // Quita del árbol una carpeta borrada y actualiza totales y estadística por tipo
        public static void RemoveDir(DirNode d, Scanner scanner)
        {
            DirNode parent = d.Parent;
            parent.Children.Remove(d);
            for (DirNode p = parent; p != null; p = p.Parent) { p.Size -= d.Size; p.FileCount -= d.FileCount; }
            parent.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
            // Descontar de la estadística por tipo todos los ficheros que contenía la carpeta
            Stack<DirNode> pending = new Stack<DirNode>();
            pending.Push(d);
            while (pending.Count > 0)
            {
                DirNode n = pending.Pop();
                foreach (FileRec f in n.Files) scanner.RemoveExt(f.Name, f.Size);
                foreach (DirNode c in n.Children) pending.Push(c);
            }
        }

        // Quita un fichero borrado; owner es la carpeta que lo contenía (puede ser null)
        public static void RemoveFile(DirNode owner, string path, long size, Scanner scanner)
        {
            if (owner != null)
            {
                string name = Path.GetFileName(path);
                owner.Files.RemoveAll(f => string.Equals(f.Name, name, PathUtil.Comparison));
            }
            for (DirNode p = owner; p != null; p = p.Parent) { p.Size -= size; p.FileCount--; }
            scanner.RemoveExt(path, size);
        }
    }

    // ------------------------------------------------------------------ Formato

    static class Fmt
    {
        public static double Pct(long part, long whole) { return whole <= 0 ? 0 : 100.0 * part / whole; }

        // Nombre del tipo de fichero cuando el sistema no lo proporciona
        public static string TypeName(string ext)
        {
            return ext.Length > 0 ? "Archivo " + ext.TrimStart('.').ToUpperInvariant() : "Archivo";
        }

        // Avisa en el nombre cuando un fichero ocupa bastante menos de lo que dice medir
        const long NotableGap = 100L * 1024 * 1024;

        public static string FileName(string name, long size, long nominal)
        {
            return nominal - size < NotableGap ? name : name + "  [tamaño nominal " + Size(nominal) + "]";
        }

        public static string Size(long b)
        {
            if (b < 1024) return b + " B";
            string[] u = { "KB", "MB", "GB", "TB" };
            double v = b;
            int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            return v.ToString(v < 10 ? "0.00" : v < 100 ? "0.0" : "0") + " " + u[i];
        }
    }
}

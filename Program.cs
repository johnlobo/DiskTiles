// EspacioDisco - Analizador de espacio en disco para Windows
// Compilar con build.ps1 (usa el compilador de C# incluido en Windows / .NET Framework 4.x)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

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
        public TreeNode TreeNode;
    }

    class FileRec
    {
        public string Name;
        public long Size;
        public DateTime Modified;
    }

    class FileEntry
    {
        public string Path;
        public long Size;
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

        public DirNode Scan(string root)
        {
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
                long len;
                DateTime mod = DateTime.MinValue;
                try { len = (f.Attributes & CloudOnly) != 0 ? 0 : f.Length; }
                catch { continue; }
                try { mod = f.LastWriteTime; } catch { }
                FileRec rec = new FileRec();
                rec.Name = f.Name;
                rec.Size = len;
                rec.Modified = mod;
                node.Files.Add(rec);
                node.Size += len;
                node.FileCount++;
                FilesScanned++;
                BytesScanned += len;
                AddExt(f.Extension, len);
                ConsiderTop(f.FullName, len, mod);
            }

            foreach (DirectoryInfo d in dirs)
            {
                if (Cancel) break;
                // Evita bucles con uniones/enlaces simbólicos
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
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

        void ConsiderTop(string path, long len, DateTime mod)
        {
            if (TopFiles.Count < TopKeep || len > topThreshold)
            {
                FileEntry e = new FileEntry();
                e.Path = path;
                e.Size = len;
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
                        ConsiderTop(System.IO.Path.Combine(n.Path, f.Name), f.Size, f.Modified);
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

    // ------------------------------------------------------------------ Ordenación de listas

    class ItemComparer : System.Collections.IComparer
    {
        public int Col = 1;
        public bool Asc = false;

        public int Compare(object x, object y)
        {
            ItemInfo a = (ItemInfo)((ListViewItem)x).Tag;
            ItemInfo b = (ItemInfo)((ListViewItem)y).Tag;
            int r;
            switch (Col)
            {
                case 0: r = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); break;
                case 1:
                case 2: r = a.Size.CompareTo(b.Size); break;
                case 3: r = string.Compare(a.Type, b.Type, StringComparison.CurrentCultureIgnoreCase); break;
                case 4: r = (a.Count != b.Count) ? a.Count.CompareTo(b.Count) : a.Modified.CompareTo(b.Modified); break;
                default: r = string.Compare(a.Folder, b.Folder, StringComparison.CurrentCultureIgnoreCase); break;
            }
            return Asc ? r : -r;
        }
    }

    // ------------------------------------------------------------------ Llamadas a Windows

    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEOPSTRUCT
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

        public const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_TYPENAME = 0x400;
        public const uint FO_DELETE = 3;
        public const ushort FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_WANTNUKEWARNING = 0x4000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint attr, ref SHFILEINFO psfi, uint cb, uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr h);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
    }

    // ------------------------------------------------------------------ Ventana principal

    class MainForm : Form
    {
        ComboBox cboPath;
        Button btnBrowse, btnScan, btnDelete, btnUp;
        ToolTip tips = new ToolTip();
        SplitContainer split;
        TreeView tree;
        TabControl tabs;
        TabPage tabContent, tabTop, tabExt;
        ListView lvContent, lvTop, lvExt;
        StatusStrip status;
        ToolStripStatusLabel lblStatus, lblSel, lblDrive;
        System.Windows.Forms.Timer timer;
        ImageList images;
        ContextMenuStrip listMenu, treeMenu;

        Scanner scanner;
        Thread scanThread;
        DirNode root;
        DirNode currentDir;
        DateTime scanStart;
        Control lastSource;
        Dictionary<ListView, int[]> baseWidths = new Dictionary<ListView, int[]>();
        HashSet<ListView> userSized = new HashSet<ListView>();   // listas cuyas columnas ha cambiado el usuario
        bool fitting;
        ListView insList;        // lista en la que se está marcando con la tecla Insert
        bool selPending;
        float scale = 1f;
        string initialPath;

        Dictionary<string, int> iconIdx = new Dictionary<string, int>();
        Dictionary<string, string> typeNames = new Dictionary<string, string>();
        int folderIcon;
        string folderType;

        static readonly Color BarColor = Color.FromArgb(0, 120, 212);
        static readonly Color BarTrack = Color.FromArgb(225, 225, 225);

        int S(int px) { return (int)Math.Round(px * scale); }

        public MainForm(string startPath)
        {
            initialPath = startPath;
            Text = "Espacio en disco";
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            Size = new Size(S(1250), S(780));
            MinimumSize = new Size(S(800), S(500));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            images = new ImageList();
            images.ColorDepth = ColorDepth.Depth32Bit;
            images.ImageSize = new Size(S(16), S(16));
            folderIcon = GetIcon("", true, out folderType);

            BuildTopBar();
            BuildMain();
            BuildStatus();
            BuildMenus();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 200;
            timer.Tick += (s, e) => UpdateProgress();

            Shown += (s, e) =>
            {
                split.SplitterDistance = S(420);
                FitColumns(lvContent);
                FitColumns(lvTop);
                FitColumns(lvExt);
                if (!string.IsNullOrEmpty(initialPath)) StartScan();
            };
            FormClosing += (s, e) => { if (scanner != null) scanner.Cancel = true; };
        }

        // ---------------------------------------------------------- Construcción de la interfaz

        void BuildTopBar()
        {
            TableLayoutPanel top = new TableLayoutPanel();
            top.Dock = DockStyle.Top;
            top.AutoSize = true;
            top.ColumnCount = 5;
            top.RowCount = 1;
            top.Padding = new Padding(S(6));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Label lbl = new Label();
            lbl.Text = "Unidad o carpeta:";
            lbl.AutoSize = true;
            lbl.Anchor = AnchorStyles.Left;

            cboPath = new ComboBox();
            cboPath.Dock = DockStyle.Fill;
            cboPath.DropDownStyle = ComboBoxStyle.DropDown;
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                        cboPath.Items.Add(d.Name);
                }
                catch { }
            }
            string userDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            cboPath.Items.Add(userDir);
            cboPath.Text = !string.IsNullOrEmpty(initialPath) ? initialPath : (cboPath.Items.Count > 0 ? cboPath.Items[0].ToString() : "C:\\");
            cboPath.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; StartScan(); } };
            cboPath.SelectedIndexChanged += (s, e) => UpdateDriveLabel(cboPath.Text);

            btnBrowse = MakeButton("Examinar…");
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Elige la carpeta que quieres analizar";
                    if (Directory.Exists(cboPath.Text)) dlg.SelectedPath = cboPath.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        cboPath.Text = dlg.SelectedPath;
                        StartScan();
                    }
                }
            };

            btnScan = MakeButton("Analizar");
            btnScan.Click += (s, e) =>
            {
                if (scanThread != null && scanThread.IsAlive) scanner.Cancel = true;
                else StartScan();
            };

            btnDelete = MakeButton("Enviar a la papelera");
            btnDelete.Enabled = false;
            btnDelete.Click += (s, e) => DeleteFrom(lastSource ?? lvContent);

            top.Controls.Add(lbl, 0, 0);
            top.Controls.Add(cboPath, 1, 0);
            top.Controls.Add(btnBrowse, 2, 0);
            top.Controls.Add(btnScan, 3, 0);
            top.Controls.Add(btnDelete, 4, 0);
            Controls.Add(top);
        }

        Button MakeButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Padding = new Padding(S(6), S(2), S(6), S(2));
            return b;
        }

        void BuildMain()
        {
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;

            tree = new TreeView();
            tree.Dock = DockStyle.Fill;
            tree.HideSelection = false;
            tree.ImageList = images;
            tree.ImageIndex = folderIcon;
            tree.SelectedImageIndex = folderIcon;
            tree.ItemHeight = S(20);
            SetDoubleBuffered(tree);
            tree.BeforeExpand += (s, e) => Materialize(e.Node);
            tree.AfterSelect += (s, e) =>
            {
                DirNode d = e.Node.Tag as DirNode;
                if (d == null) return;
                ShowContent(d);
                if (e.Action != TreeViewAction.Unknown) tabs.SelectedTab = tabContent;
            };
            tree.NodeMouseClick += (s, e) => { if (e.Button == MouseButtons.Right) tree.SelectedNode = e.Node; };
            tree.Enter += (s, e) => lastSource = tree;
            tree.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) DeleteFrom(tree); };
            split.Panel1.Controls.Add(tree);

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;

            lvContent = MakeList(new string[] { "Nombre", "Tamaño", "% de la carpeta", "Tipo", "Modificado" },
                                 new int[] { 300, 90, 170, 170, 130 });
            lvTop = MakeList(new string[] { "Nombre", "Tamaño", "% del total", "Tipo", "Modificado", "Carpeta" },
                             new int[] { 260, 90, 150, 150, 130, 420 });
            lvExt = MakeList(new string[] { "Extensión", "Tamaño", "% del total", "Tipo", "Nº de ficheros" },
                             new int[] { 120, 90, 170, 260, 110 });

            lvContent.DoubleClick += (s, e) => OpenSelectedInApp(lvContent);
            lvContent.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Back) GoUp();
                if (e.KeyCode == Keys.Enter) OpenSelectedInApp(lvContent);
            };
            lvTop.DoubleClick += (s, e) => GoToSelected(lvTop);

            tabContent = AddTab("Contenido de la carpeta", lvContent);
            tabTop = AddTab("Ficheros más grandes", lvTop);
            tabExt = AddTab("Por tipo de fichero", lvExt);
            tabs.SelectedIndexChanged += (s, e) =>
            {
                if (tabs.SelectedTab != null && tabs.SelectedTab.Controls.Count > 0)
                    FitColumns(tabs.SelectedTab.Controls[0] as ListView);
                if (tabs.SelectedTab == tabContent) lastSource = lvContent;
                else if (tabs.SelectedTab == tabTop) lastSource = lvTop;
            };
            split.Panel2.Controls.Add(tabs);

            // Botón «subir a la carpeta superior», colocado a la derecha de la fila de pestañas
            btnUp = new Button();
            btnUp.FlatStyle = FlatStyle.Flat;
            btnUp.FlatAppearance.BorderSize = 0;
            btnUp.TabStop = false;
            btnUp.Enabled = false;
            btnUp.Cursor = Cursors.Hand;
            btnUp.Paint += PaintUpArrow;
            btnUp.Click += (s, e) => GoUp();
            tips.SetToolTip(btnUp, "Subir a la carpeta superior (Retroceso)");
            split.Panel2.Controls.Add(btnUp);
            btnUp.BringToFront();
            split.Panel2.Resize += (s, e) => PlaceUpButton();
            tabs.SizeChanged += (s, e) => PlaceUpButton();
            PlaceUpButton();

            Controls.Add(split);
            split.BringToFront();
        }

        void PlaceUpButton()
        {
            if (btnUp == null || tabs.TabCount == 0) return;
            int h;
            try { h = tabs.GetTabRect(0).Height; } catch { h = S(22); }
            h = Math.Max(S(18), h - S(2));
            btnUp.Size = new Size(h + S(8), h);
            btnUp.Location = new Point(0, S(1));
            // Las pestañas empiezan a la derecha del botón
            int x = btnUp.Width + S(2);
            tabs.Dock = DockStyle.None;
            tabs.Bounds = new Rectangle(x, 0, Math.Max(0, split.Panel2.ClientSize.Width - x), split.Panel2.ClientSize.Height);
        }

        void PaintUpArrow(object sender, PaintEventArgs e)
        {
            Button b = (Button)sender;
            Color c = b.Enabled ? Color.FromArgb(0, 90, 170) : SystemColors.GrayText;
            int top = S(3), bottom = b.Height - S(3);
            int half = Math.Max(S(4), (bottom - top) / 2);
            int cx = half; // el borde izquierdo de la flecha coincide con el del botón (y del panel)
            int stem = Math.Max(1, S(2));
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush br = new SolidBrush(c))
            {
                // Punta de flecha y astil
                e.Graphics.FillPolygon(br, new Point[] {
                    new Point(cx, top), new Point(cx + half, top + half), new Point(cx - half, top + half) });
                e.Graphics.FillRectangle(br, cx - stem, top + half - 1, stem * 2, bottom - (top + half) + 1);
            }
        }

        void GoUp()
        {
            if (currentDir == null || currentDir.Parent == null) return;
            SelectInTree(currentDir.Parent);
            tabs.SelectedTab = tabContent;
            lvContent.Focus();
        }

        TabPage AddTab(string text, Control c)
        {
            TabPage p = new TabPage(text);
            p.Controls.Add(c);
            tabs.TabPages.Add(p);
            return p;
        }

        ListView MakeList(string[] cols, int[] widths)
        {
            ListView lv = new ListView();
            lv.Dock = DockStyle.Fill;
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.MultiSelect = true;
            lv.SmallImageList = images;
            for (int i = 0; i < cols.Length; i++)
            {
                ColumnHeader h = lv.Columns.Add(cols[i], S(widths[i]));
                if (i == 1) h.TextAlign = HorizontalAlignment.Right;
            }
            baseWidths[lv] = widths;
            // Las columnas se reparten el ancho de la lista mientras el usuario no cambie ninguna a mano
            lv.ColumnWidthChanged += (s, e) => { if (!fitting && lv.IsHandleCreated) userSized.Add(lv); };
            lv.Resize += (s, e) => FitColumns(lv);
            lv.ListViewItemSorter = new ItemComparer();
            lv.ColumnClick += (s, e) =>
            {
                ItemComparer c = (ItemComparer)lv.ListViewItemSorter;
                if (c.Col == e.Column) c.Asc = !c.Asc;
                else { c.Col = e.Column; c.Asc = (e.Column == 0 || e.Column == 3 || e.Column == 5); }
                lv.Sort();
            };
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += (s, e) => { e.DrawDefault = true; };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += DrawSubItem;
            lv.Enter += (s, e) => { lastSource = lv; QueueSelectionLabel(); };
            lv.KeyDown += (s, e) =>
            {
                if (HandleMarkKeys(lv, e)) return;
                if (e.KeyCode == Keys.Delete) DeleteFrom(lv);
                if (e.KeyCode == Keys.A && e.Control) { foreach (ListViewItem it in lv.Items) it.Selected = true; }
            };
            // Un clic con el ratón vuelve al modo de selección normal
            lv.MouseDown += (s, e) => { if (insList == lv) insList = null; };
            lv.SelectedIndexChanged += (s, e) => QueueSelectionLabel();
            lv.GotFocus += (s, e) => lv.Invalidate();
            lv.LostFocus += (s, e) => lv.Invalidate();
            SetDoubleBuffered(lv);
            return lv;
        }

        // Todas las columnas se dibujan a mano para que se vea siempre qué fila tiene el foco
        // (necesario al marcar con Insert, donde el foco y la selección van por separado).
        // Reparte el ancho visible entre las columnas, en proporción a sus anchos iniciales,
        // para que no haga falta desplazarse en horizontal
        void FitColumns(ListView lv)
        {
            if (lv == null || userSized.Contains(lv) || !lv.IsHandleCreated || lv.Width <= 0) return;
            int[] w;
            if (!baseWidths.TryGetValue(lv, out w) || w.Length != lv.Columns.Count) return;
            // Se reserva siempre el hueco de la barra vertical para que su aparición no provoque scroll horizontal
            int avail = lv.Width - SystemInformation.VerticalScrollBarWidth - SystemInformation.Border3DSize.Width * 2 - 1;
            int sum = w.Sum();
            if (avail <= 0 || sum <= 0) return;
            fitting = true;
            try
            {
                lv.BeginUpdate();
                int used = 0;
                for (int i = 0; i < w.Length; i++)
                {
                    int cw = i == w.Length - 1 ? avail - used : (int)((long)avail * w[i] / sum);
                    cw = Math.Max(S(30), cw);
                    lv.Columns[i].Width = cw;
                    used += cw;
                }
            }
            finally
            {
                lv.EndUpdate();
                fitting = false;
            }
        }

        void DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            ListView lv = e.Item.ListView;
            if (e.ColumnIndex >= lv.Columns.Count) { e.DrawDefault = true; return; }
            ItemInfo info = e.Item.Tag as ItemInfo;
            Rectangle r = e.Bounds;
            // En la columna 0, Bounds abarca toda la fila: se recorta al ancho de la columna
            r.Width = lv.Columns[e.ColumnIndex].Width;
            bool sel = e.Item.Selected;
            bool active = lv.Focused;
            // Filas marcadas con Insert: verde (en lugar del azul de la selección normal)
            Color selColor = insList == lv ? Color.FromArgb(0, 140, 60) : SystemColors.Highlight;
            Color back = sel ? (active ? selColor : (insList == lv ? Color.FromArgb(190, 230, 200) : SystemColors.ControlLight)) : lv.BackColor;
            Color fore = sel && active ? SystemColors.HighlightText : lv.ForeColor;
            using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, r);

            if (e.ColumnIndex == 2)
            {
                double pct = info != null ? info.Pct : 0;
                int textW = S(52);
                Rectangle track = new Rectangle(r.X + S(4), r.Y + S(4), Math.Max(0, r.Width - textW - S(8)), Math.Max(2, r.Height - S(8)));
                using (SolidBrush b = new SolidBrush(BarTrack)) e.Graphics.FillRectangle(b, track);
                int fillW = (int)Math.Round(track.Width * Math.Min(100, Math.Max(0, pct)) / 100.0);
                if (fillW > 0)
                    using (SolidBrush b = new SolidBrush(BarColor)) e.Graphics.FillRectangle(b, new Rectangle(track.X, track.Y, fillW, track.Height));
                Rectangle tr = new Rectangle(r.Right - textW, r.Y, textW - S(2), r.Height);
                TextRenderer.DrawText(e.Graphics, pct.ToString("0.0") + " %", lv.Font, tr, fore,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else
            {
                Rectangle tr = r;
                if (e.ColumnIndex == 0)
                {
                    int pad = S(2);
                    Size isz = images.ImageSize;
                    if (e.Item.ImageIndex >= 0 && e.Item.ImageIndex < images.Images.Count)
                        images.Draw(e.Graphics, r.X + pad, r.Y + (r.Height - isz.Height) / 2, e.Item.ImageIndex);
                    tr = new Rectangle(r.X + isz.Width + pad * 2, r.Y, Math.Max(0, r.Width - isz.Width - pad * 2), r.Height);
                }
                tr = new Rectangle(tr.X + S(2), tr.Y, Math.Max(0, tr.Width - S(6)), tr.Height);
                TextFormatFlags fl = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                     TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                fl |= lv.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                string text = e.SubItem != null ? e.SubItem.Text : "";
                TextRenderer.DrawText(e.Graphics, text, lv.Font, tr, fore, fl);
            }

            // Marco de foco: líneas punteadas arriba y abajo en cada columna, y a los lados en la primera y la última
            if (e.Item.Focused && active)
            {
                using (Pen pen = new Pen(sel ? SystemColors.HighlightText : SystemColors.ControlDarkDark))
                {
                    pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dot;
                    int x1 = r.X, x2 = r.Right - 1, y1 = r.Y, y2 = r.Bottom - 1;
                    e.Graphics.DrawLine(pen, x1, y1, x2, y1);
                    e.Graphics.DrawLine(pen, x1, y2, x2, y2);
                    if (e.ColumnIndex == 0) e.Graphics.DrawLine(pen, x1, y1, x1, y2);
                    if (e.ColumnIndex == lv.Columns.Count - 1) e.Graphics.DrawLine(pen, x2, y1, x2, y2);
                }
            }
        }

        // ---------------------------------------------------------- Marcado con Insert

        // Insert marca o desmarca la fila con el foco y baja a la siguiente. Mientras se marca,
        // las flechas, Re Pág/Av Pág e Inicio/Fin mueven el foco sin perder lo marcado.
        // Esc quita todas las marcas. Un clic con el ratón vuelve al modo normal.
        bool HandleMarkKeys(ListView lv, KeyEventArgs e)
        {
            if (lv == lvExt || lv.Items.Count == 0) return false;
            if (e.KeyCode == Keys.Insert && e.Modifiers == Keys.None)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                ListViewItem it = lv.FocusedItem ?? lv.Items[0];
                if (insList != lv)
                {
                    insList = lv;
                    // Si lo único seleccionado es la fila del cursor (lo normal tras moverse con las flechas),
                    // se toma como primera marca en lugar de desmarcarla
                    if (!(it.Selected && lv.SelectedItems.Count == 1)) it.Selected = !it.Selected;
                }
                else it.Selected = !it.Selected;
                MoveFocus(lv, it.Index + 1);
                return true;
            }
            if (insList != lv || e.Modifiers != Keys.None) return false;

            int idx = lv.FocusedItem != null ? lv.FocusedItem.Index : 0;
            int rowH = Math.Max(1, lv.Items[0].Bounds.Height);
            int page = Math.Max(1, lv.ClientSize.Height / rowH - 1);
            int target;
            switch (e.KeyCode)
            {
                case Keys.Up: target = idx - 1; break;
                case Keys.Down: target = idx + 1; break;
                case Keys.PageUp: target = idx - page; break;
                case Keys.PageDown: target = idx + page; break;
                case Keys.Home: target = 0; break;
                case Keys.End: target = lv.Items.Count - 1; break;
                case Keys.Escape:
                    lv.SelectedItems.Clear();
                    insList = null;
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return true;
                default: return false;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            MoveFocus(lv, target);
            return true;
        }

        void MoveFocus(ListView lv, int idx)
        {
            if (lv.Items.Count == 0) return;
            idx = Math.Max(0, Math.Min(lv.Items.Count - 1, idx));
            ListViewItem it = lv.Items[idx];
            it.Focused = true;
            it.EnsureVisible();
        }

        // La etiqueta de selección se actualiza una sola vez aunque cambien muchas filas seguidas (p. ej. Ctrl+A)
        void QueueSelectionLabel()
        {
            if (selPending || !IsHandleCreated) return;
            selPending = true;
            BeginInvoke(new Action(UpdateSelectionLabel));
        }

        void UpdateSelectionLabel()
        {
            selPending = false;
            ListView lv = lastSource as ListView;
            if (lv == null || lv == lvExt) { lblSel.Text = ""; return; }
            List<ItemInfo> sel = GetSelected(lv);
            if (sel.Count < 2) { lblSel.Text = ""; return; }
            long total = sel.Sum(x => x.IsDir && x.Dir != null ? x.Dir.Size : x.Size);
            lblSel.Text = string.Format("{0:N0} seleccionados ({1})", sel.Count, FormatSize(total));
        }

        void BuildStatus()
        {
            status = new StatusStrip();
            lblStatus = new ToolStripStatusLabel();
            lblStatus.Spring = true;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.Text = "Elige una unidad o carpeta y pulsa «Analizar».";
            lblSel = new ToolStripStatusLabel();
            lblDrive = new ToolStripStatusLabel();
            status.Items.Add(lblStatus);
            status.Items.Add(lblSel);
            status.Items.Add(lblDrive);
            Controls.Add(status);
            UpdateDriveLabel(cboPath.Text);
        }

        void BuildMenus()
        {
            listMenu = new ContextMenuStrip();
            ToolStripMenuItem mOpen = new ToolStripMenuItem("Abrir");
            ToolStripMenuItem mShow = new ToolStripMenuItem("Mostrar en el Explorador");
            ToolStripMenuItem mGo = new ToolStripMenuItem("Ir a su carpeta en el árbol");
            ToolStripMenuItem mCopy = new ToolStripMenuItem("Copiar ruta");
            ToolStripMenuItem mDel = new ToolStripMenuItem("Enviar a la papelera");
            mDel.ShortcutKeyDisplayString = "Supr";
            listMenu.Items.AddRange(new ToolStripItem[] { mOpen, mShow, mGo, mCopy, new ToolStripSeparator(), mDel });
            listMenu.Opening += (s, e) =>
            {
                ListView lv = listMenu.SourceControl as ListView;
                bool any = lv != null && GetSelected(lv).Count > 0;
                if (!any) { e.Cancel = true; return; }
                mGo.Visible = lv != lvContent;
                mDel.Enabled = !IsScanning();
            };
            mOpen.Click += (s, e) => OpenSelectedInApp(listMenu.SourceControl);
            mShow.Click += (s, e) => ShowInExplorer(listMenu.SourceControl);
            mGo.Click += (s, e) => GoToSelected(listMenu.SourceControl as ListView);
            mCopy.Click += (s, e) => CopyPaths(listMenu.SourceControl);
            mDel.Click += (s, e) => DeleteFrom(listMenu.SourceControl);
            lvContent.ContextMenuStrip = listMenu;
            lvTop.ContextMenuStrip = listMenu;

            treeMenu = new ContextMenuStrip();
            ToolStripMenuItem tShow = new ToolStripMenuItem("Mostrar en el Explorador");
            ToolStripMenuItem tCopy = new ToolStripMenuItem("Copiar ruta");
            ToolStripMenuItem tDel = new ToolStripMenuItem("Enviar carpeta a la papelera");
            tDel.ShortcutKeyDisplayString = "Supr";
            treeMenu.Items.AddRange(new ToolStripItem[] { tShow, tCopy, new ToolStripSeparator(), tDel });
            treeMenu.Opening += (s, e) =>
            {
                if (tree.SelectedNode == null) { e.Cancel = true; return; }
                DirNode d = tree.SelectedNode.Tag as DirNode;
                tDel.Enabled = d != null && d.Parent != null && !IsScanning();
            };
            tShow.Click += (s, e) => ShowInExplorer(tree);
            tCopy.Click += (s, e) => CopyPaths(tree);
            tDel.Click += (s, e) => DeleteFrom(tree);
            tree.ContextMenuStrip = treeMenu;
        }

        static void SetDoubleBuffered(Control c)
        {
            PropertyInfo p = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) p.SetValue(c, true, null);
        }

        // ---------------------------------------------------------- Iconos y tipos

        int GetIcon(string ext, bool dir, out string typeName)
        {
            string key = dir ? "<dir>" : (ext ?? "").ToLowerInvariant();
            int idx;
            if (iconIdx.TryGetValue(key, out idx)) { typeName = typeNames[key]; return idx; }

            Native.SHFILEINFO sfi = new Native.SHFILEINFO();
            uint attr = dir ? 0x10u : 0x80u;
            string p = dir ? "carpeta" : "archivo" + key;
            Native.SHGetFileInfo(p, attr, ref sfi, (uint)Marshal.SizeOf(sfi),
                Native.SHGFI_ICON | Native.SHGFI_SMALLICON | Native.SHGFI_USEFILEATTRIBUTES | Native.SHGFI_TYPENAME);
            idx = -1;
            if (sfi.hIcon != IntPtr.Zero)
            {
                try
                {
                    using (Icon ic = Icon.FromHandle(sfi.hIcon))
                        images.Images.Add(ic.ToBitmap());
                    idx = images.Images.Count - 1;
                }
                catch { }
                Native.DestroyIcon(sfi.hIcon);
            }
            typeName = !string.IsNullOrEmpty(sfi.szTypeName) ? sfi.szTypeName
                : (key.Length > 0 ? "Archivo " + key.TrimStart('.').ToUpperInvariant() : "Archivo");
            iconIdx[key] = idx;
            typeNames[key] = typeName;
            return idx;
        }

        // ---------------------------------------------------------- Escaneo

        bool IsScanning() { return scanThread != null && scanThread.IsAlive; }

        void StartScan()
        {
            if (IsScanning()) return;
            string path = (cboPath.Text ?? "").Trim().Trim('"');
            if (path.Length == 2 && path[1] == ':') path += "\\";
            try { path = System.IO.Path.GetFullPath(path); } catch { }
            if (!Directory.Exists(path))
            {
                MessageBox.Show(this, "La carpeta «" + path + "» no existe.", "Espacio en disco", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (System.IO.Path.GetPathRoot(path) != path) path = path.TrimEnd('\\');
            cboPath.Text = path;
            UpdateDriveLabel(path);

            root = null;
            currentDir = null;
            btnUp.Enabled = false;
            tree.Nodes.Clear();
            lvContent.Items.Clear();
            lvTop.Items.Clear();
            lvExt.Items.Clear();
            tabContent.Text = "Contenido de la carpeta";

            scanner = new Scanner();
            Scanner sc = scanner;
            scanStart = DateTime.Now;
            btnScan.Text = "Detener";
            btnDelete.Enabled = false;
            btnBrowse.Enabled = false;
            cboPath.Enabled = false;
            UseWaitCursor = true;
            timer.Start();

            scanThread = new Thread(() =>
            {
                DirNode r = null;
                string error = null;
                try { r = sc.Scan(path); }
                catch (Exception ex) { error = ex.Message; }
                try { BeginInvoke(new Action(() => ScanDone(sc, r, error))); } catch { }
            });
            scanThread.IsBackground = true;
            scanThread.Start();
        }

        void UpdateProgress()
        {
            if (scanner == null) return;
            string p = scanner.CurrentPath ?? "";
            if (p.Length > 90) p = p.Substring(0, 30) + "…" + p.Substring(p.Length - 55);
            lblStatus.Text = string.Format("Analizando… {0:N0} ficheros ({1}) — {2}",
                scanner.FilesScanned, FormatSize(scanner.BytesScanned), p);
        }

        void ScanDone(Scanner sc, DirNode r, string error)
        {
            timer.Stop();
            UseWaitCursor = false;
            btnScan.Text = "Analizar";
            btnBrowse.Enabled = true;
            cboPath.Enabled = true;
            if (sc != scanner) return;
            if (r == null)
            {
                lblStatus.Text = "Error durante el análisis: " + error;
                return;
            }
            root = r;
            btnDelete.Enabled = true;

            tree.BeginUpdate();
            tree.Nodes.Add(MakeTreeNode(root));
            tree.EndUpdate();
            root.TreeNode.Expand();
            tree.SelectedNode = root.TreeNode;

            FillTopList();
            FillExtList();

            double secs = (DateTime.Now - scanStart).TotalSeconds;
            string msg = string.Format("{0} en {1:0} s · {2:N0} ficheros · {3}",
                sc.Cancel ? "Análisis detenido (resultados parciales)" : "Análisis completado",
                secs, root.FileCount, FormatSize(root.Size));
            if (sc.DeniedCount > 0)
                msg += string.Format(" · {0:N0} {1} sin acceso (ejecuta como administrador para {2})", sc.DeniedCount,
                    sc.DeniedCount == 1 ? "carpeta" : "carpetas", sc.DeniedCount == 1 ? "verla" : "verlas");
            if (sc.ErrorCount > 0)
                msg += string.Format(" · {0:N0} {1} con errores de lectura", sc.ErrorCount,
                    sc.ErrorCount == 1 ? "carpeta" : "carpetas");
            lblStatus.Text = msg;
            UpdateDriveLabel(root.Path);
        }

        // ---------------------------------------------------------- Árbol

        TreeNode MakeTreeNode(DirNode d)
        {
            TreeNode tn = new TreeNode(NodeText(d));
            tn.Tag = d;
            d.TreeNode = tn;
            if (d.Children.Count > 0) tn.Nodes.Add(new TreeNode("…"));
            return tn;
        }

        void Materialize(TreeNode tn)
        {
            if (tn.Nodes.Count == 1 && tn.Nodes[0].Tag == null)
            {
                DirNode d = (DirNode)tn.Tag;
                tree.BeginUpdate();
                tn.Nodes.Clear();
                foreach (DirNode c in d.Children) tn.Nodes.Add(MakeTreeNode(c));
                tree.EndUpdate();
            }
        }

        string NodeText(DirNode d)
        {
            string s = (d.Parent == null ? d.Path : d.Name) + "   " + FormatSize(d.Size);
            if (d.Parent != null) s += "  (" + Pct(d.Size, d.Parent.Size).ToString("0.0") + " %)";
            if (d.Denied) s += "  [sin acceso]";
            else if (d.Error != null) s += "  [error de lectura]";
            return s;
        }

        void RefreshTreeTexts(TreeNodeCollection nodes)
        {
            foreach (TreeNode tn in nodes)
            {
                DirNode d = tn.Tag as DirNode;
                if (d == null) continue;
                string t = NodeText(d);
                if (tn.Text != t) tn.Text = t;
                if (d.Children.Count == 0 && tn.Nodes.Count == 1 && tn.Nodes[0].Tag == null) tn.Nodes.Clear();
                RefreshTreeTexts(tn.Nodes);
            }
        }

        void SelectInTree(DirNode d)
        {
            List<DirNode> chain = new List<DirNode>();
            for (DirNode p = d; p != null; p = p.Parent) chain.Insert(0, p);
            foreach (DirNode p in chain)
            {
                if (p.TreeNode == null) return;
                if (p != d) p.TreeNode.Expand();
            }
            if (tree.SelectedNode == d.TreeNode) ShowContent(d);
            else tree.SelectedNode = d.TreeNode;
            d.TreeNode.EnsureVisible();
        }

        DirNode FindNode(string path)
        {
            if (root == null || path == null) return null;
            if (SamePath(path, root.Path)) return root;
            if (!IsUnder(path, root.Path)) return null;
            string rel = path.Substring(root.Path.TrimEnd('\\').Length).Trim('\\');
            DirNode n = root;
            foreach (string part in rel.Split('\\'))
            {
                DirNode next = null;
                foreach (DirNode c in n.Children)
                    if (string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) return null;
                n = next;
            }
            return n;
        }

        // ---------------------------------------------------------- Listas

        ListViewItem MakeItem(ItemInfo info, bool withFolder)
        {
            ListViewItem it = new ListViewItem(info.Name);
            it.ImageIndex = info.Icon;
            it.SubItems.Add(FormatSize(info.Size));
            it.SubItems.Add("");
            it.SubItems.Add(info.Type);
            if (info.Count > 0) it.SubItems.Add(info.Count.ToString("N0"));
            else it.SubItems.Add(info.Modified == DateTime.MinValue ? "" : info.Modified.ToString("g"));
            if (withFolder) it.SubItems.Add(info.Folder);
            it.Tag = info;
            return it;
        }

        ItemInfo FileItem(string path, long size, DateTime modified, long pctBase)
        {
            ItemInfo i = new ItemInfo();
            i.Path = path;
            i.Name = System.IO.Path.GetFileName(path);
            i.Size = size;
            i.Pct = Pct(size, pctBase);
            i.Modified = modified;
            i.Folder = System.IO.Path.GetDirectoryName(path) ?? "";
            string type;
            i.Icon = GetIcon(System.IO.Path.GetExtension(path), false, out type);
            i.Type = type;
            return i;
        }

        void ShowContent(DirNode d)
        {
            currentDir = d;
            List<ListViewItem> items = new List<ListViewItem>();
            foreach (DirNode c in d.Children)
            {
                ItemInfo i = new ItemInfo();
                i.Path = c.Path;
                i.Name = c.Denied ? c.Name + "  [sin acceso]" : c.Error != null ? c.Name + "  [error de lectura]" : c.Name;
                i.Size = c.Size;
                i.Pct = Pct(c.Size, d.Size);
                i.IsDir = true;
                i.Dir = c;
                i.Type = folderType;
                i.Icon = folderIcon;
                i.Modified = c.Modified;
                items.Add(MakeItem(i, false));
            }
            // Los ficheros salen de los datos del análisis: no se vuelve a leer el disco y los
            // porcentajes cuadran con los tamaños mostrados
            foreach (FileRec f in d.Files)
                items.Add(MakeItem(FileItem(System.IO.Path.Combine(d.Path, f.Name), f.Size, f.Modified, d.Size), false));
            if (insList == lvContent) insList = null;
            lvContent.BeginUpdate();
            lvContent.Items.Clear();
            lvContent.Items.AddRange(items.ToArray());
            lvContent.EndUpdate();
            tabContent.Text = "Contenido: " + (d.Parent == null ? d.Path : d.Name);
            btnUp.Enabled = d.Parent != null;
            btnUp.Invalidate();
        }

        void FillTopList()
        {
            if (insList == lvTop) insList = null;
            List<ListViewItem> items = new List<ListViewItem>();
            foreach (FileEntry f in scanner.TopFiles)
                items.Add(MakeItem(FileItem(f.Path, f.Size, f.Modified, root.Size), true));
            lvTop.BeginUpdate();
            lvTop.Items.Clear();
            lvTop.Items.AddRange(items.ToArray());
            lvTop.EndUpdate();
        }

        void FillExtList()
        {
            List<ListViewItem> items = new List<ListViewItem>();
            foreach (ExtStat s in scanner.Exts.Values.Where(x => x.Count > 0).OrderByDescending(x => x.Size).Take(300))
            {
                ItemInfo i = new ItemInfo();
                i.Name = s.Ext.Length > 0 ? s.Ext : "(sin extensión)";
                i.Size = s.Size;
                i.Pct = Pct(s.Size, root.Size);
                i.Count = s.Count;
                string type;
                i.Icon = GetIcon(s.Ext, false, out type);
                i.Type = type;
                items.Add(MakeItem(i, false));
            }
            lvExt.BeginUpdate();
            lvExt.Items.Clear();
            lvExt.Items.AddRange(items.ToArray());
            lvExt.EndUpdate();
        }

        List<ItemInfo> GetSelected(Control src)
        {
            List<ItemInfo> list = new List<ItemInfo>();
            ListView lv = src as ListView;
            if (lv != null)
            {
                foreach (ListViewItem it in lv.SelectedItems)
                {
                    ItemInfo info = it.Tag as ItemInfo;
                    if (info != null && info.Path != null) list.Add(info);
                }
            }
            else if (src == tree && tree.SelectedNode != null)
            {
                DirNode d = tree.SelectedNode.Tag as DirNode;
                if (d != null)
                {
                    ItemInfo i = new ItemInfo();
                    i.Path = d.Path;
                    i.Name = d.Name;
                    i.Size = d.Size;
                    i.IsDir = true;
                    i.Dir = d;
                    list.Add(i);
                }
            }
            return list;
        }

        // ---------------------------------------------------------- Acciones

        void OpenSelectedInApp(Control src)
        {
            List<ItemInfo> sel = GetSelected(src);
            if (sel.Count == 0) return;
            ItemInfo i = sel[0];
            if (i.IsDir && i.Dir != null) { SelectInTree(i.Dir); return; }
            try { Process.Start(new ProcessStartInfo(i.Path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo abrir", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void ShowInExplorer(Control src)
        {
            List<ItemInfo> sel = GetSelected(src);
            if (sel.Count == 0) return;
            try { Process.Start("explorer.exe", "/select,\"" + sel[0].Path + "\""); } catch { }
        }

        void CopyPaths(Control src)
        {
            List<ItemInfo> sel = GetSelected(src);
            if (sel.Count == 0) return;
            try { Clipboard.SetText(string.Join(Environment.NewLine, sel.Select(x => x.Path).ToArray())); } catch { }
        }

        void GoToSelected(ListView lv)
        {
            List<ItemInfo> sel = GetSelected(lv);
            if (sel.Count == 0) return;
            string target = sel[0].Path;
            DirNode d = sel[0].IsDir ? sel[0].Dir : FindNode(System.IO.Path.GetDirectoryName(target));
            if (d == null) return;
            SelectInTree(d);
            tabs.SelectedTab = tabContent;
            foreach (ListViewItem it in lvContent.Items)
            {
                ItemInfo info = (ItemInfo)it.Tag;
                it.Selected = SamePath(info.Path, target);
                if (it.Selected) it.EnsureVisible();
            }
            lvContent.Focus();
        }

        // ---------------------------------------------------------- Borrado (a la papelera)

        static bool IsProtected(string p)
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
                // Protegido si está dentro de una carpeta del sistema o si la contiene
                if (SamePath(p, r) || IsUnder(p, r) || IsUnder(r, p)) return true;
            }
            if (SamePath(p, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))) return true;
            string root = System.IO.Path.GetPathRoot(p);
            if (root != null && SamePath(p, root)) return true;
            string name = (System.IO.Path.GetFileName(p.TrimEnd('\\')) ?? "").ToLowerInvariant();
            string[] names = { "pagefile.sys", "hiberfil.sys", "swapfile.sys", "dumpstack.log.tmp", "$recycle.bin",
                               "system volume information", "recovery", "bootmgr", "$windows.~ws", "$winreagent" };
            return names.Contains(name);
        }

        void DeleteFrom(Control src)
        {
            if (root == null || IsScanning()) return;
            List<ItemInfo> sel = GetSelected(src);
            sel.RemoveAll(x => x.Dir == root);
            if (sel.Count == 0)
            {
                MessageBox.Show(this, "Selecciona primero los ficheros o carpetas que quieres borrar " +
                    "(en la lista de contenido, en «Ficheros más grandes» o en el árbol).",
                    "Enviar a la papelera", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // Si se elige una carpeta y también algo de dentro, basta con la carpeta
            sel = sel.Where(a => !sel.Any(b => b != a && b.IsDir && IsUnder(a.Path, b.Path))).ToList();

            long total = sel.Sum(x => x.IsDir && x.Dir != null ? x.Dir.Size : x.Size);
            bool risky = sel.Any(x => IsProtected(x.Path));
            bool removable = false;
            try { removable = new DriveInfo(System.IO.Path.GetPathRoot(sel[0].Path)).DriveType != DriveType.Fixed; }
            catch { removable = true; }   // rutas de red (\\servidor\recurso): DriveInfo no las admite y no hay papelera

            string list = string.Join("\n", sel.Take(12).Select(x => "  • " + x.Path + "  (" + FormatSize(x.IsDir && x.Dir != null ? x.Dir.Size : x.Size) + ")").ToArray());
            if (sel.Count > 12) list += "\n  … y " + (sel.Count - 12) + " más";

            string msg = string.Format("¿Enviar a la papelera {0} elemento{1} ({2})?\n\n{3}\n\nPodrás recuperarlos desde la Papelera de reciclaje.",
                sel.Count, sel.Count == 1 ? "" : "s", FormatSize(total), list);
            if (removable)
                msg += "\n\nAtención: esta unidad puede no tener papelera; Windows te avisará si el borrado va a ser definitivo.";
            if (MessageBox.Show(this, msg, "Enviar a la papelera", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            if (risky)
            {
                string warn = "⚠ ATENCIÓN\n\nAlgunos de los elementos pertenecen a Windows, a programas instalados " +
                    "o a datos de aplicaciones (AppData / ProgramData).\n\nBorrarlos puede hacer que Windows o algún programa " +
                    "deje de funcionar correctamente.\n\n¿Seguro que quieres continuar?";
                if (MessageBox.Show(this, warn, "Elementos del sistema", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }

            Native.SHFILEOPSTRUCT op = new Native.SHFILEOPSTRUCT();
            op.hwnd = Handle;
            op.wFunc = Native.FO_DELETE;
            op.pFrom = string.Join("\0", sel.Select(x => x.Path).ToArray()) + "\0";
            op.fFlags = (ushort)(Native.FOF_ALLOWUNDO | Native.FOF_NOCONFIRMATION | Native.FOF_WANTNUKEWARNING);
            Cursor = Cursors.WaitCursor;
            try { Native.SHFileOperation(ref op); }
            finally { Cursor = Cursors.Default; }

            // Se comprueba qué se ha borrado realmente
            int done = 0;
            long freed = 0;
            List<ItemInfo> failed = new List<ItemInfo>();
            foreach (ItemInfo i in sel)
            {
                if (File.Exists(i.Path) || Directory.Exists(i.Path)) { failed.Add(i); continue; }
                freed += i.IsDir && i.Dir != null ? i.Dir.Size : i.Size;
                ApplyRemoval(i);
                done++;
            }

            if (currentDir == null || (currentDir != root && FindNode(currentDir.Path) != currentDir))
                currentDir = root;
            if (done > 0) scanner.RebuildTop(root);
            RefreshTreeTexts(tree.Nodes);
            if (tree.SelectedNode == null || tree.SelectedNode.Tag != currentDir) SelectInTree(currentDir);
            else ShowContent(currentDir);
            FillTopList();
            FillExtList();

            string res = string.Format("Se han enviado a la papelera {0} elemento{1} ({2}). Vacía la papelera para liberar el espacio.",
                done, done == 1 ? "" : "s", FormatSize(freed));
            if (failed.Count > 0) res += string.Format(" {0} no se pudieron borrar (en uso, sin permiso o cancelado).", failed.Count);
            lblStatus.Text = res;
            UpdateDriveLabel(root.Path);
        }

        void ApplyRemoval(ItemInfo i)
        {
            if (i.IsDir)
            {
                DirNode d = i.Dir ?? FindNode(i.Path);
                if (d == null || d.Parent == null) return;
                DirNode parent = d.Parent;
                parent.Children.Remove(d);
                if (d.TreeNode != null) d.TreeNode.Remove();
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
            else
            {
                DirNode owner = FindNode(System.IO.Path.GetDirectoryName(i.Path));
                if (owner != null)
                {
                    string name = System.IO.Path.GetFileName(i.Path);
                    owner.Files.RemoveAll(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                }
                for (DirNode p = owner; p != null; p = p.Parent) { p.Size -= i.Size; p.FileCount--; }
                scanner.RemoveExt(i.Path, i.Size);
            }
        }

        // ---------------------------------------------------------- Utilidades

        void UpdateDriveLabel(string path)
        {
            try
            {
                DriveInfo di = new DriveInfo(System.IO.Path.GetPathRoot(path));
                lblDrive.Text = string.Format("Unidad {0}  {1} libres de {2}", di.Name, FormatSize(di.AvailableFreeSpace), FormatSize(di.TotalSize));
            }
            catch { lblDrive.Text = ""; }
        }

        static double Pct(long part, long whole) { return whole <= 0 ? 0 : 100.0 * part / whole; }

        static bool SamePath(string a, string b)
        {
            if (a == null || b == null) return false;
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static bool IsUnder(string path, string dir)
        {
            if (path == null || dir == null) return false;
            return path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static string FormatSize(long b)
        {
            if (b < 1024) return b + " B";
            string[] u = { "KB", "MB", "GB", "TB" };
            double v = b;
            int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            return v.ToString(v < 10 ? "0.00" : v < 100 ? "0.0" : "0") + " " + u[i];
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
                MessageBox.Show(e.Exception.Message, "Error inesperado", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Application.Run(new MainForm(args.Length > 0 ? args[0] : null));
        }
    }
}

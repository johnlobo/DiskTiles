"""Add the capture harness to a disposable checkout used by GitHub Actions."""
from pathlib import Path
import shutil

project = Path("avalonia")
shutil.copyfile(Path(__file__).with_name("Capture.cs"), project / "Capture.cs")
app = project / "App.cs"
source = app.read_text(encoding="utf-8")
entry = "desktop.MainWindow = new MainWindow(args != null && args.Length > 0 ? args[0] : null);"
if source.count(entry) != 1:
    raise SystemExit("No se encontró el punto de entrada de Avalonia.")
app.write_text(source.replace(entry, """string example = Capture.CreateExample();
                var window = new MainWindow(example);
                Capture.Attach(window, args[0], args[1], example);
                desktop.MainWindow = window;"""), encoding="utf-8")

import tkinter as tk
from tkinter import ttk, filedialog, messagebox
import subprocess
import json
import os
import re
import sys
import glob
import uuid
import tempfile
import zipfile
import struct
import logging
import webbrowser
import xml.etree.ElementTree as ET
import shutil
import ctypes
import math
import queue
import threading
from logging.handlers import RotatingFileHandler


APP_NAME = "SignDesigner"
SCAD_NAME = "Sign_Maker_Multicolor.scad"
OPENSCAD_DOWNLOAD_URL = "https://openscad.org/downloads.html"
MIN_OPENSCAD_YEAR = 2019
PREVIEW_DEBOUNCE_MS = 800
HISTORY_DEBOUNCE_MS = 500
HISTORY_LIMIT = 200


# Paths, settings and logging

# Returns the path of a bundled file, script or exe.
def resource_path(*parts):
    base = getattr(sys, "_MEIPASS", os.path.dirname(os.path.abspath(__file__)))
    return os.path.join(base, *parts)


# Returns a writable per-user data folder for the app.
def app_data_dir():
    base = os.environ.get("APPDATA") or os.path.expanduser("~")
    path = os.path.join(base, APP_NAME)
    try:
        os.makedirs(path, exist_ok=True)
    except OSError:
        path = tempfile.gettempdir()
    return path


DATA_DIR = app_data_dir()
SETTINGS_FILE = os.path.join(DATA_DIR, "settings.json")
LOG_FILE = os.path.join(DATA_DIR, "sign_designer.log")

log = logging.getLogger(APP_NAME)
try:
    _handler = RotatingFileHandler(LOG_FILE, maxBytes=500_000, backupCount=2, encoding="utf-8")
    _handler.setFormatter(logging.Formatter("%(asctime)s  %(levelname)s  %(message)s"))
    log.setLevel(logging.INFO)
    log.addHandler(_handler)
except Exception:
    pass


# Loads saved user settings from disk, or returns an empty dict.
def load_settings():
    try:
        with open(SETTINGS_FILE, "r", encoding="utf-8") as f:
            data = json.load(f)
            return data if isinstance(data, dict) else {}
    except Exception:
        return {}


# Writes the user settings dictionary to disk as JSON.
def save_settings(settings):
    try:
        with open(SETTINGS_FILE, "w", encoding="utf-8") as f:
            json.dump(settings, f, indent=2)
    except Exception as error:
        log.warning("Could not save settings: %s", error)


# Finds the bundled SCAD project file, checking the scad folder first.
def find_scad_file():
    script_dir = os.path.dirname(os.path.abspath(sys.argv[0]))
    candidates = [
        resource_path("scad", SCAD_NAME),
        resource_path(SCAD_NAME),
        os.path.join(script_dir, "scad", SCAD_NAME),
        os.path.join(script_dir, SCAD_NAME),
        #r"C:\Braille\Sign_Maker_Multicolor.scad",  # developer fallback
    ]
    for path in candidates:
        if os.path.isfile(path):
            return path
    return None


# Searches bundled, saved, PATH and install locations for openscad.exe.
def find_openscad(settings):
    script_dir = os.path.dirname(os.path.abspath(sys.argv[0]))
    candidates = [
        resource_path("openscad", "openscad.exe"),
        os.path.join(script_dir, "openscad", "openscad.exe"),
        settings.get("openscad_path"),
        shutil.which("openscad"),
    ]

    roots = [os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)"),
             r"C:\Program Files", r"C:\Program Files (x86)"]
    local = os.environ.get("LOCALAPPDATA")
    if local:
        roots.append(os.path.join(local, "Programs"))
    for root in roots:
        if root:
            candidates.extend(sorted(glob.glob(os.path.join(root, "OpenSCAD*", "openscad.exe"))))

    for path in candidates:
        if path and os.path.isfile(path):
            return path
    return None


# Returns the console openscad.com build next to the exe, if present.
def cli_path(exe):
    if exe and exe.lower().endswith(".exe"):
        com = os.path.join(os.path.dirname(exe), "openscad.com")
        if os.path.isfile(com):
            return com
    return exe


COPY_EXTS = {".scad", ".svg", ".stl", ".dxf", ".png", ".json", ".txt", ".csv", ".ttf", ".otf", ".ttc", ".off", ".amf", ".3mf"}
SKIP_DIRS = {"build", "dist", "__pycache__", ".git", "venv", ".venv"}


# Chooses which files and folders to skip when copying the project.
def _copy_ignore(dirpath, names):
    skip = []
    for name in names:
        full = os.path.join(dirpath, name)
        if os.path.isdir(full):
            if name.lower() in SKIP_DIRS or name.startswith("."):
                skip.append(name)
        elif (os.path.splitext(name)[1].lower() not in COPY_EXTS
              or name.startswith("_signdesigner")):
            skip.append(name)
    return skip


# Constants

ICONS = [
    "exit", "mens", "womens", "unisex", "wheelchair", "arrow_up", "arrow_down", "arrow_left", "arrow_right"
]

ICON_LABELS = {
    "exit": "Exit",
    "mens": "Men's",
    "womens": "Women's",
    "unisex": "Unisex",
    "wheelchair": "Wheelchair",
    "arrow_up": "Arrow up",
    "arrow_down": "Arrow down",
    "arrow_left": "Arrow left",
    "arrow_right": "Arrow right",
}
ICON_FROM_LABEL = {label: key for key, label in ICON_LABELS.items()}

ROW_ALIGNMENTS = ["left", "center", "right"]

# Fixed Customizer string variables (the text and row variables are built from the rows).
FIXED_STRINGS = ("language_mode", "layout_preset",
                 "preset_icon_1", "preset_icon_2", "preset_icon_3")

# Numeric variables and their minimum permitted values.
NUMERIC_FIELDS = {
    "icon_size": 10,
    "gap": 0,
    "row_gap": 0,
    "text_size": 4,
    "text_height": 0.2,
    "line_gap": 0,
    "base_thick": 1,
    "padding": 0,
    "corner_r": 0,
    "dot_d": 0.8,
    "dot_h": 0.2,
    "dot_sp": 1.5,
    "cell_w": 4,
}

DEFAULTS = {
    "language_mode": "english_only",
    "layout_preset": "custom",
    "preset_icon_1": "exit",
    "preset_icon_2": "mens",
    "preset_icon_3": "wheelchair",
    "row_align": "left",
    "icon_size": "40",
    "gap": "8",
    "row_gap": "8",
    "text_size": "15",
    "text_height": "0.6",
    "line_gap": "8",
    "base_thick": "2",
    "padding": "10",
    "corner_r": "4",
    "dot_d": "1.4",
    "dot_h": "0.6",
    "dot_sp": "2.4",
    "cell_w": "6.0",
}

# The SCAD project always receives at least this many text and row variables.
MIN_TEXT_VARS = 4
MIN_ROW_VARS = 8

MACRONS = {"a": "ā", "e": "ē", "i": "ī", "o": "ō", "u": "ū",
           "A": "Ā", "E": "Ē", "I": "Ī", "O": "Ō", "U": "Ū"}


# Multi-part exporting

# The SCAD file is cut at a comment line that says "multi-part sign export".
EXPORT_MARKER = "//  MULTI-PART SIGN EXPORT"
MARKER_RE = re.compile(r"//[ \t]*multi[\s_-]*part[\s_-]+sign[\s_-]+export", re.IGNORECASE)


# Returns where the export marker starts, or -1 if missing.
def find_marker(source):
    match = MARKER_RE.search(source)
    return match.start() if match else -1


BASE_GEOMETRY = """
if (len(sign_rows) > 0)
    rounded_plate(sw, sh, base_thick, corner_r);
"""

DETAIL_GEOMETRY = """
if (len(sign_rows) > 0)
    translate([0, 0, base_thick])
        union()
            for (k = [0 : len(sign_rows) - 1])
                for (i = [0 : len(sign_rows[k]) - 1]) {
                    it = sign_rows[k][i];
                    hs = row_icon_h(sign_rows[k]);
                    translate([
                        row_x(k) + item_x(sign_rows[k], i),
                        row_bottom(k) + (row_h(sign_rows[k]) - ih(it, hs)) / 2,
                        0
                    ])
                        draw_item(it, hs);
                }
"""


# Reads a binary or ASCII STL into merged vertices and triangles.
def read_stl(path):
    with open(path, "rb") as f:
        data = f.read()

    raw_triangles = []

    # Binary STL: 80-byte header, uint32 count, then 50 bytes per triangle.
    is_binary = False
    if len(data) >= 84:
        count = struct.unpack_from("<I", data, 80)[0]
        if 84 + count * 50 == len(data):
            is_binary = True

    if is_binary:
        for n in range(count):
            values = struct.unpack_from("<12f", data, 84 + n * 50)
            raw_triangles.append((tuple(values[3:6]), tuple(values[6:9]), tuple(values[9:12])))
    else:
        current = []
        for line in data.decode("utf-8", errors="replace").splitlines():
            parts = line.split()
            if len(parts) == 4 and parts[0].lower() == "vertex":
                current.append((float(parts[1]), float(parts[2]), float(parts[3])))
                if len(current) == 3:
                    raw_triangles.append(tuple(current))
                    current = []

    if not raw_triangles:
        raise ValueError("No triangles found in STL file: " + path)

    vertices = []
    index = {}
    triangles = []
    for tri in raw_triangles:
        ids = []
        for v in tri:
            if v not in index:
                index[v] = len(vertices)
                vertices.append(v)
            ids.append(index[v])
        if len(set(ids)) == 3:  # skip degenerate triangles
            triangles.append(tuple(ids))

    return vertices, triangles


# Packages the base and details STL meshes into one 3MF file.
def make_3mf(base_stl, details_stl, output_path):
    ns = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02"
    ET.register_namespace("", ns)

    model = ET.Element("{%s}model" % ns, {
        "unit": "millimeter",
        "{http://www.w3.org/XML/1998/namespace}lang": "en-US",
    })
    resources = ET.SubElement(model, "{%s}resources" % ns)
    build = ET.SubElement(model, "{%s}build" % ns)

    parts = [
        (1, "Backing panel", base_stl),
        (2, "Raised details", details_stl),
    ]

    for object_id, name, stl_path in parts:
        vertices, triangles = read_stl(stl_path)
        obj = ET.SubElement(resources, "{%s}object" % ns, {
            "id": str(object_id), "name": name, "type": "model",
        })
        mesh = ET.SubElement(obj, "{%s}mesh" % ns)
        vertices_el = ET.SubElement(mesh, "{%s}vertices" % ns)
        for x, y, z in vertices:
            ET.SubElement(vertices_el, "{%s}vertex" % ns, {
                "x": repr(float(x)), "y": repr(float(y)), "z": repr(float(z))
            })
        triangles_el = ET.SubElement(mesh, "{%s}triangles" % ns)
        for a, b, c in triangles:
            ET.SubElement(triangles_el, "{%s}triangle" % ns, {
                "v1": str(a), "v2": str(b), "v3": str(c)
            })
        ET.SubElement(build, "{%s}item" % ns, {"objectid": str(object_id)})

    model_xml = ET.tostring(model, encoding="utf-8", xml_declaration=True)

    content_types = (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="model" ContentType="application/vnd.ms-package.3dmanufacturing-3dmodel+xml"/>'
        '</Types>'
    )
    rels = (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Target="/3D/3dmodel.model" Id="rel0" '
        'Type="http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"/>'
        '</Relationships>'
    )

    with zipfile.ZipFile(output_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", content_types)
        z.writestr("_rels/.rels", rels)
        z.writestr("3D/3dmodel.model", model_xml)


# Measures each icon's real outline bounding box using OpenSCAD.
def measure_icons(openscad, workdir, env, shared_source):
    temp_dir = tempfile.mkdtemp(prefix="signicons_")
    runs = []
    boxes = {}
    try:
        for name in ICONS:
            scad = os.path.join(workdir, f"_signdesigner_icon_{name}.scad")
            stl = os.path.join(temp_dir, name + ".stl")
            with open(scad, "w", encoding="utf-8") as f:
                f.write(shared_source + f'\nlinear_extrude(1) icon_2d("{name}");\n')
            proc = subprocess.Popen(
                [cli_path(openscad), "-o", stl, scad], cwd=workdir, env=env,
                stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            runs.append((name, proc, stl, scad))
        for name, proc, stl, scad in runs:
            proc.communicate()
            if os.path.isfile(stl):
                try:
                    vertices, _ = read_stl(stl)
                except ValueError:
                    continue
                xs = [v[0] for v in vertices]
                ys = [v[1] for v in vertices]
                boxes[name] = [min(xs), min(ys), max(xs), max(ys)]
            else:
                log.warning("Could not measure icon %s", name)
    finally:
        shutil.rmtree(temp_dir, ignore_errors=True)
        for _name, _proc, _stl, scad in runs:
            try:
                os.remove(scad)
            except OSError:
                pass
    return boxes


# Builds the OpenSCAD -D arguments for the measured icon boxes.
def icon_define(boxes):
    return ["-D", "icon_bbox=" + json.dumps([[name, *box] for name, box in boxes.items()])]


# Themes and viewport

THEMES = {
    "light": dict(bg="#f7f7f8", fg="#1f2328", muted="#6b7280", accent="#111827",
                  accent_fg="white", accent_hover="#374151", view_bg="#e9ecf0",
                  card="white", border="#d1d5db", field="white", field_off="#eceef1",
                  hover="#f3f4f6", drop="#2563eb"),
    "dark": dict(bg="#1e2024", fg="#e6e8eb", muted="#9aa1ab", accent="#e6e8eb",
                 accent_fg="#111827", accent_hover="#c4c8ce", view_bg="#14161a",
                 card="#2a2d33", border="#454a52", field="#2a2d33", field_off="#24262b",
                 hover="#363a41", drop="#60a5fa"),
}

PLATE_RGB = (46, 60, 84)
DETAIL_RGB = (244, 244, 244)
LIGHT = (-0.35, 0.45, 0.82)

VIEWS = {
    "top": (0.0, 0.0),
    "angled": (math.radians(-28), math.radians(52)),
}


# Scales an RGB colour by a brightness level into hex.
def shade_hex(rgb, level):
    r, g, b = (max(0, min(255, int(c * level))) for c in rgb)
    return f"#{r:02x}{g:02x}{b:02x}"


# Rotates a mesh into view space and returns shaded screen polygons.
def project_mesh(mesh, yaw, pitch):
    vertices, triangles = mesh
    cy, sy = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)

    pv = []
    for x, y, z in vertices:
        x1 = x * cy - y * sy
        y1 = x * sy + y * cy
        pv.append((x1, y1 * cp + z * sp, -y1 * sp + z * cp))

    polys = []
    for a, b, c in triangles:
        A, B, C = pv[a], pv[b], pv[c]
        ux, uy, uz = B[0] - A[0], B[1] - A[1], B[2] - A[2]
        vx, vy, vz = C[0] - A[0], C[1] - A[1], C[2] - A[2]
        nx = uy * vz - uz * vy
        ny = uz * vx - ux * vz
        nz = ux * vy - uy * vx
        if nz <= 1e-9:
            continue
        length = math.sqrt(nx * nx + ny * ny + nz * nz)
        diffuse = max(0.0, (nx * LIGHT[0] + ny * LIGHT[1] + nz * LIGHT[2]) / length)
        polys.append((
            (A[2] + B[2] + C[2]) / 3.0,
            (A[0], A[1], B[0], B[1], C[0], C[1]),
            0.45 + 0.55 * diffuse,
        ))
    return polys, pv


# Main application window for designing and exporting signs.
class SignDesigner:
    # Sets up state, styling, interface, key bindings and startup tasks.
    def __init__(self, root):
        self.root = root
        self.root.title("Sign Designer")
        self.root.geometry("1300x800")
        self.root.minsize(900, 600)

        self.settings = load_settings()
        self.theme = self.settings.get("theme") if self.settings.get("theme") in THEMES else "light"
        self.c = THEMES[self.theme]
        self.root.configure(bg=self.c["bg"])

        self.scad_file = find_scad_file()
        self.openscad = None
        self.openscad_version = ""
        self.workdir = None
        self.ready = False
        self.last_details = ""
        self.details_button = None
        self.icon_boxes = None
        self.icon_lock = threading.Lock()

        self.status = tk.StringVar(value="Ready")
        self.note = tk.StringVar(value="")
        self.dims = tk.StringVar(value="")
        self.view_mode = tk.StringVar(value="top")

        # Dimension and alignment settings shown in the interface.
        self.setting_vars = {name: tk.StringVar(value=DEFAULTS[name])
                             for name in (*NUMERIC_FIELDS, "row_align")}

        # Row builder model: a list of rows, each a list of item dicts.
        self.rows = [[self.new_item("text")]]
        self.rows_frame = None
        self.section_open = {}

        # Undo / redo.
        self.history = [self.snapshot()]
        self.history_pos = 0
        self.history_after = None

        # Live preview state.
        self.preview_after = None
        self.preview_token = 0
        self.preview_job = None
        self.preview_queue = queue.Queue()
        self.mesh = None
        self.view_cache = {}
        self.redraw_after = None

        self.setup_style()
        self.build_interface()

        for var in self.setting_vars.values():
            var.trace_add("write", self.on_change)
        self.view_mode.trace_add("write", lambda *_: self.redraw())

        self.root.bind_all("<Control-z>", self.undo)
        self.root.bind_all("<Control-Z>", self.undo)
        self.root.bind_all("<Control-y>", self.redo)
        self.root.bind_all("<Control-Y>", self.redo)

        self.root.protocol("WM_DELETE_WINDOW", self.on_close)
        self.root.after(100, self.poll_preview_queue)
        self.root.after(200, self.startup_checks)

    # Start up

    # Locates the SCAD project and OpenSCAD, then prepares the work folder.
    def startup_checks(self):
        log.info("Starting %s", APP_NAME)
        log.info("Using SCAD file: %s", self.scad_file)

        if not self.scad_file:
            messagebox.showerror(
                "Sign project not found",
                f"Could not find {SCAD_NAME}.\n\n"
                "It should sit in the 'scad' folder next to the program. "
                "Please reinstall or re-extract the application.")
            self.note.set("SCAD project file is missing.")
            return

        try:
            self.prepare_workdir()
        except Exception as error:
            log.exception("Could not prepare work folder")
            messagebox.showerror("Error", "Could not prepare a working folder:\n\n" + str(error))
            return

        exe = find_openscad(self.settings)
        if exe:
            self.set_openscad(exe)
        else:
            self.prompt_for_openscad()

        self.ready = True
        self.schedule_preview()

    # Copies the SCAD project into a private temporary work folder.
    def prepare_workdir(self):
        self.workdir = tempfile.mkdtemp(prefix="signdesigner_work_")
        source = os.path.dirname(self.scad_file)
        shutil.copytree(source, self.workdir, dirs_exist_ok=True, ignore=_copy_ignore)

    # Builds the environment variables OpenSCAD needs for includes and fonts.
    def openscad_env(self):
        env = os.environ.copy()
        existing = env.get("OPENSCADPATH", "")
        env["OPENSCADPATH"] = self.workdir + (os.pathsep + existing if existing else "")
        fonts = os.path.join(self.workdir, "fonts")
        if os.path.isdir(fonts):
            existing_fonts = env.get("OPENSCAD_FONT_PATH", "")
            env["OPENSCAD_FONT_PATH"] = fonts + (os.pathsep + existing_fonts if existing_fonts else "")
        return env

    # Stores the OpenSCAD path in settings and checks its version.
    def set_openscad(self, path):
        self.openscad = path
        self.settings["openscad_path"] = path
        save_settings(self.settings)
        self.check_openscad_version()

    # Reads the OpenSCAD version and warns if it is too old.
    def check_openscad_version(self):
        self.openscad_version = ""
        try:
            result = subprocess.run(
                [cli_path(self.openscad), "--version"],
                capture_output=True, text=True, encoding="utf-8", errors="replace",
                timeout=20,
                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            text = (result.stdout + " " + result.stderr).strip()
            self.openscad_version = text
            log.info("OpenSCAD: %s (%s)", text, self.openscad)
            match = re.search(r"(\d{4})\.(\d{2})", text)
            if match and int(match.group(1)) < MIN_OPENSCAD_YEAR:
                messagebox.showwarning(
                    "Old OpenSCAD version",
                    f"Your OpenSCAD is version {match.group(1)}.{match.group(2)}.\n\n"
                    "This app works best with OpenSCAD 2021.01 or newer. "
                    "Previews and exports may fail or be very slow.\n\n"
                    "Download the latest version from openscad.org.")
        except Exception as error:
            log.warning("Could not read OpenSCAD version: %s", error)

    # Shows a dialog to locate or download OpenSCAD; returns True if set.
    def prompt_for_openscad(self):
        result = {"ok": False}
        dlg = tk.Toplevel(self.root)
        dlg.title("OpenSCAD required")
        dlg.configure(bg=self.c["bg"])
        dlg.transient(self.root)
        dlg.resizable(False, False)

        ttk.Label(
            dlg, wraplength=420, justify="left",
            text="Sign Designer needs the free program OpenSCAD to build signs, "
                 "and could not find it on this computer.\n\n"
                 "If it is already installed, choose 'Browse' and select openscad.exe. "
                 "Otherwise, download and install it, then choose 'Browse'."
        ).pack(padx=20, pady=(18, 10))

        buttons = ttk.Frame(dlg)
        buttons.pack(padx=20, pady=(0, 16), fill="x")

        # Lets the user pick openscad.exe and saves the chosen path.
        def browse():
            path = filedialog.askopenfilename(
                parent=dlg, title="Locate openscad.exe",
                filetypes=[("OpenSCAD", "openscad.exe openscad.com"), ("All files", "*.*")])
            if path and os.path.isfile(path):
                self.set_openscad(path)
                result["ok"] = True
                dlg.destroy()

        ttk.Button(buttons, text="Browse for openscad.exe...", command=browse).pack(side="left")
        ttk.Button(buttons, text="Download OpenSCAD",
                   command=lambda: webbrowser.open(OPENSCAD_DOWNLOAD_URL)).pack(side="left", padx=8)
        ttk.Button(buttons, text="Not now", command=dlg.destroy).pack(side="right")

        dlg.update_idletasks()
        x = self.root.winfo_rootx() + (self.root.winfo_width() - dlg.winfo_width()) // 2
        y = self.root.winfo_rooty() + (self.root.winfo_height() - dlg.winfo_height()) // 3
        dlg.geometry(f"+{max(x, 0)}+{max(y, 0)}")
        dlg.grab_set()
        self.root.wait_window(dlg)
        return result["ok"]

    # Details

    # Stores error details and enables the details button if any.
    def set_details(self, text):
        self.last_details = text or ""
        if self.details_button is not None:
            self.details_button.configure(state="normal" if self.last_details else "disabled")

    # Opens a window showing diagnostic info and the last error details.
    def show_details(self):
        c = self.c
        dlg = tk.Toplevel(self.root)
        dlg.title("Details")
        dlg.geometry("720x420")
        dlg.configure(bg=c["bg"])
        dlg.transient(self.root)

        text = tk.Text(dlg, wrap="word", font=("Consolas", 9), bg=c["card"], fg=c["fg"],
                       insertbackground=c["fg"], relief="flat")
        scroll = ttk.Scrollbar(dlg, command=text.yview)
        text.configure(yscrollcommand=scroll.set)
        info = (f"Sign Designer\n"
                f"OpenSCAD: {self.openscad}\n"
                f"Version: {self.openscad_version}\n"
                f"SCAD file: {self.scad_file}\n"
                f"Log file: {LOG_FILE}\n\n")
        text.insert("1.0", info + (self.last_details or "No details available."))

        bar = ttk.Frame(dlg)
        bar.pack(side="bottom", fill="x", padx=8, pady=8)

        # Copies the details text to the clipboard.
        def copy():
            self.root.clipboard_clear()
            self.root.clipboard_append(text.get("1.0", "end"))

        # Opens the log folder in Windows Explorer.
        def open_logs():
            try:
                os.startfile(DATA_DIR)
            except Exception:
                pass

        ttk.Button(bar, text="Copy", command=copy).pack(side="left")
        ttk.Button(bar, text="Open log folder", command=open_logs).pack(side="left", padx=6)
        ttk.Button(bar, text="Close", command=dlg.destroy).pack(side="right")
        scroll.pack(side="right", fill="y")
        text.pack(side="left", fill="both", expand=True)

    # Theme

    # Configures all ttk styles using the current theme colours.
    def setup_style(self):
        c = self.c
        style = ttk.Style()
        try:
            style.theme_use("clam")
        except tk.TclError:
            pass
        style.configure(".", background=c["bg"], foreground=c["fg"], font=("Segoe UI", 9),
                        bordercolor=c["border"], lightcolor=c["border"], darkcolor=c["border"],
                        troughcolor=c["bg"], focuscolor=c["bg"])
        style.configure("TFrame", background=c["bg"])
        style.configure("TLabel", background=c["bg"], foreground=c["fg"])
        style.configure("Muted.TLabel", foreground=c["muted"])
        style.configure("TEntry", fieldbackground=c["field"], foreground=c["fg"],
                        insertcolor=c["fg"], padding=3)
        style.map("TEntry", fieldbackground=[("disabled", c["field_off"])],
                  foreground=[("disabled", c["muted"])])
        style.configure("TCombobox", fieldbackground=c["field"], foreground=c["fg"],
                        background=c["field"], arrowcolor=c["fg"], padding=3, arrowsize=12)
        style.map("TCombobox", fieldbackground=[("readonly", c["field"]), ("disabled", c["field_off"])],
                  foreground=[("readonly", c["fg"]), ("disabled", c["muted"])],
                  selectbackground=[("readonly", c["field"])],
                  selectforeground=[("readonly", c["fg"])])
        self.root.option_add("*TCombobox*Listbox.background", c["field"])
        self.root.option_add("*TCombobox*Listbox.foreground", c["fg"])
        self.root.option_add("*TCombobox*Listbox.selectBackground", c["accent"])
        self.root.option_add("*TCombobox*Listbox.selectForeground", c["accent_fg"])
        style.configure("TButton", background=c["card"], foreground=c["fg"], padding=(8, 3))
        style.map("TButton", background=[("active", c["hover"])])
        style.configure("Accent.TButton", background=c["accent"], foreground=c["accent_fg"],
                        font=("Segoe UI", 10, "bold"), padding=(18, 9), borderwidth=0)
        style.map("Accent.TButton", background=[("active", c["accent_hover"])])
        style.configure("Toolbutton", padding=(10, 3), background=c["view_bg"], foreground=c["fg"])
        style.map("Toolbutton", background=[("selected", c["card"]), ("active", c["hover"])])
        style.configure("TSeparator", background=c["border"])
        style.configure("TScrollbar", background=c["card"], arrowcolor=c["fg"])
        style.configure("Card.TFrame", background=c["card"])
        style.configure("Card.TLabel", background=c["card"], foreground=c["fg"])
        style.configure("Tiny.TButton", padding=(4, 1), width=2)
        style.configure("Add.TMenubutton", padding=(8, 3), background=c["card"],
                        foreground=c["fg"], arrowcolor=c["fg"])
        style.map("Add.TMenubutton", background=[("active", c["hover"])])
        style.configure("Bar.TButton", padding=(8, 2), background=c["view_bg"])
        style.map("Bar.TButton", background=[("active", c["hover"])])

    # Switches between light and dark themes and rebuilds the interface.
    def toggle_theme(self):
        self.theme = "dark" if self.theme == "light" else "light"
        self.c = THEMES[self.theme]
        self.settings["theme"] = self.theme
        save_settings(self.settings)
        for child in self.root.winfo_children():
            child.destroy()
        self.root.configure(bg=self.c["bg"])
        self.setup_style()
        self.build_interface()
        self.set_details(self.last_details)
        self.redraw()

    # Widgets

    # Adds a labelled text entry bound to a setting.
    def add_entry(self, parent, label, name):
        row = parent.grid_size()[1]
        ttk.Label(parent, text=label, width=20).grid(row=row, column=0, sticky="w", pady=3)
        ttk.Entry(parent, textvariable=self.setting_vars[name]).grid(
            row=row, column=1, columnspan=2, sticky="ew", pady=3)

    # Adds a labelled read-only dropdown bound to a setting.
    def add_dropdown(self, parent, label, name, choices):
        row = parent.grid_size()[1]
        ttk.Label(parent, text=label, width=20).grid(row=row, column=0, sticky="w", pady=3)
        ttk.Combobox(parent, textvariable=self.setting_vars[name], values=choices,
                     state="readonly").grid(row=row, column=1, columnspan=2, sticky="ew", pady=3)

    # Adds a small muted heading inside a section.
    def add_subheading(self, parent, text):
        row = parent.grid_size()[1]
        ttk.Label(parent, text=text, style="Muted.TLabel").grid(
            row=row, column=0, columnspan=3, sticky="w", pady=(8, 0))

    # Creates a collapsible section and returns its body frame.
    def add_section(self, parent, title, open_=True):
        ttk.Separator(parent).pack(fill="x", pady=(10, 0))
        header = tk.Label(parent, text="", bg=self.c["bg"], fg=self.c["fg"], anchor="w",
                          cursor="hand2", font=("Segoe UI", 10, "bold"))
        header.pack(fill="x", pady=(8, 4))
        body = ttk.Frame(parent)
        body.columnconfigure(1, weight=1)
        body.columnconfigure(2, weight=1)
        self.section_open.setdefault(title, open_)

        # Updates the section header arrow and shows or hides the body.
        def refresh():
            is_open = self.section_open[title]
            header.configure(text=("\u25BE  " if is_open else "\u25B8  ") + title)
            if is_open:
                body.pack(fill="x", after=header)
            else:
                body.pack_forget()

        # Flips the section between open and closed.
        def toggle(_event=None):
            self.section_open[title] = not self.section_open[title]
            refresh()

        header.bind("<Button-1>", toggle)
        refresh()
        return body

    # Layout

    # Builds the controls panel, footer and live preview viewport.
    def build_interface(self):
        c = self.c
        self.root.columnconfigure(1, weight=1)
        self.root.rowconfigure(0, weight=1)

        # Left: controls
        left = ttk.Frame(self.root, width=470)
        left.grid(row=0, column=0, sticky="ns")
        left.grid_propagate(False)
        left.rowconfigure(0, weight=1)
        left.columnconfigure(0, weight=1)

        canvas = tk.Canvas(left, highlightthickness=0, bg=c["bg"], width=450)
        scrollbar = ttk.Scrollbar(left, orient="vertical", command=canvas.yview)
        content = ttk.Frame(canvas, padding=(18, 14, 10, 10))
        content.bind("<Configure>", lambda e: canvas.configure(scrollregion=canvas.bbox("all")))
        window_id = canvas.create_window((0, 0), window=content, anchor="nw")
        canvas.bind("<Configure>", lambda e: canvas.itemconfigure(window_id, width=e.width))
        canvas.configure(yscrollcommand=scrollbar.set)
        canvas.grid(row=0, column=0, sticky="nsew")
        scrollbar.grid(row=0, column=1, sticky="ns")

        # Scrolls the left panel when the mouse wheel is over it.
        def on_mousewheel(event):
            try:
                widget = self.root.winfo_containing(event.x_root, event.y_root)
            except (KeyError, tk.TclError):
                return
            while widget is not None and widget is not left:
                widget = getattr(widget, "master", None)
            if widget is None or content.winfo_reqheight() <= canvas.winfo_height():
                return
            canvas.yview_scroll(int(-1 * (event.delta / 120)), "units")

        self.root.bind_all("<MouseWheel>", on_mousewheel)

        header = ttk.Frame(content)
        header.pack(fill="x")
        tk.Label(header, text="Sign Designer", bg=c["bg"], fg=c["fg"],
                 font=("Segoe UI", 15, "bold")).pack(side="left")
        ttk.Button(header, text="Light mode" if self.theme == "dark" else "Dark mode",
                   command=self.toggle_theme).pack(side="right")

        self.build_rows_section(content)
        self.build_dimensions_section(content)

        footer = ttk.Frame(left, padding=(18, 10, 18, 14))
        footer.grid(row=1, column=0, columnspan=2, sticky="ew")
        footer.columnconfigure(0, weight=1)
        ttk.Label(footer, textvariable=self.status, style="Muted.TLabel").grid(
            row=0, column=0, sticky="w")
        ttk.Button(footer, text="Export 3MF", style="Accent.TButton",
                   command=self.generate_sign).grid(row=0, column=1, sticky="e")

        # Right: live viewport
        right = tk.Frame(self.root, bg=c["view_bg"])
        right.grid(row=0, column=1, sticky="nsew")
        right.rowconfigure(1, weight=1)
        right.columnconfigure(0, weight=1)

        bar = tk.Frame(right, bg=c["view_bg"])
        bar.grid(row=0, column=0, sticky="ew", padx=12, pady=(10, 0))
        tk.Label(bar, text="Preview", bg=c["view_bg"], fg=c["muted"],
                 font=("Segoe UI", 9)).pack(side="left")
        for text, value in (("Angled", "angled"), ("Top", "top")):
            ttk.Radiobutton(bar, text=text, value=value, variable=self.view_mode,
                            style="Toolbutton").pack(side="right", padx=(2, 0))

        self.viewport = tk.Canvas(right, bg=c["view_bg"], highlightthickness=0)
        self.viewport.grid(row=1, column=0, sticky="nsew", padx=12, pady=8)
        self.viewport.bind("<Configure>", self.on_viewport_resize)

        info = tk.Frame(right, bg=c["view_bg"])
        info.grid(row=2, column=0, sticky="ew", padx=14, pady=(0, 10))
        tk.Label(info, textvariable=self.note, bg=c["view_bg"], fg=c["muted"],
                 font=("Segoe UI", 9), anchor="w", justify="left",
                 wraplength=520).pack(side="left")
        tk.Label(info, textvariable=self.dims, bg=c["view_bg"], fg=c["fg"],
                 font=("Segoe UI", 9)).pack(side="right")
        self.details_button = ttk.Button(info, text="Show details", style="Bar.TButton",
                                         command=self.show_details, state="disabled")
        self.details_button.pack(side="right", padx=(0, 12))

    # Undo / redo

    # Captures the current rows and settings as a comparable tuple.
    def snapshot(self):
        rows = tuple(
            tuple((item["type"],
                   item["en"].get() if "en" in item else "",
                   item["mi"].get() if "mi" in item else "",
                   item["icon"].get() if "icon" in item else "")
                  for item in row)
            for row in self.rows)
        settings = tuple((name, var.get()) for name, var in self.setting_vars.items())
        return rows, settings

    # Restores rows and settings from a saved snapshot.
    def restore(self, snap):
        rows, settings = snap
        self.rows = [[self.new_item(kind, ICON_FROM_LABEL.get(icon, "exit"), en, mi)
                      for kind, en, mi, icon in row] for row in rows]
        for name, value in settings:
            self.setting_vars[name].set(value)
        self.root.after(1, self.render_rows)
        self.schedule_preview()

    # Schedules a debounced history save after a change.
    def queue_history(self):
        if self.history_after is not None:
            self.root.after_cancel(self.history_after)
        self.history_after = self.root.after(HISTORY_DEBOUNCE_MS, self.commit_history)

    # Saves the current state to history if it changed.
    def commit_history(self):
        if self.history_after is not None:
            self.root.after_cancel(self.history_after)
            self.history_after = None
        snap = self.snapshot()
        if snap == self.history[self.history_pos]:
            return
        del self.history[self.history_pos + 1:]
        self.history.append(snap)
        if len(self.history) > HISTORY_LIMIT:
            del self.history[0]
        self.history_pos = len(self.history) - 1

    # Steps back to the previous history state.
    def undo(self, _event=None):
        self.commit_history()
        if self.history_pos > 0:
            self.history_pos -= 1
            self.restore(self.history[self.history_pos])
        return "break"

    # Steps forward to the next history state.
    def redo(self, _event=None):
        self.commit_history()
        if self.history_pos < len(self.history) - 1:
            self.history_pos += 1
            self.restore(self.history[self.history_pos])
        return "break"

    # Handles any text, icon or setting change by updating preview and history.
    def on_change(self, *_):
        self.schedule_preview()
        self.queue_history()

    # Macrons

    # Types a macron vowel when ~ is pressed before a vowel.
    def on_text_key(self, event):
        entry = event.widget
        pending = getattr(entry, "tilde_pending", False)
        if event.keysym in ("asciitilde", "dead_tilde"):
            entry.tilde_pending = not pending
            if pending:
                self.insert_text(entry, "~")
            return "break"
        if not pending or event.keysym in (
                "Shift_L", "Shift_R", "Caps_Lock", "Control_L", "Control_R", "Alt_L", "Alt_R"):
            return None
        entry.tilde_pending = False
        char = MACRONS.get(event.keysym)
        if char:
            self.insert_text(entry, char)
            return "break"
        self.insert_text(entry, "~")
        return None

    # Inserts a character at the cursor, replacing any selection.
    def insert_text(self, entry, char):
        try:
            entry.delete("sel.first", "sel.last")
        except tk.TclError:
            pass
        entry.insert("insert", char)

    # Row builder

    # Creates a text, icon or space item with change tracing.
    def new_item(self, kind, icon="exit", en="", mi=""):
        item = {"type": kind}
        if kind == "text":
            item["en"] = tk.StringVar(value=en)
            item["mi"] = tk.StringVar(value=mi)
        elif kind == "icon":
            item["icon"] = tk.StringVar(value=ICON_LABELS[icon])
        for key in ("en", "mi", "icon"):
            if key in item:
                item[key].trace_add("write", self.on_change)
        return item

    # Translates the row builder into SCAD text and row variables.
    def sign_values(self):
        texts = []
        row_values = []
        for row in self.rows:
            tokens = []
            for item in row:
                kind = item["type"]
                if kind == "text":
                    texts.append((item["en"].get().strip(), item["mi"].get().strip()))
                    if texts[-1][0] or texts[-1][1]:
                        tokens.append(f"text{len(texts)}")
                elif kind == "icon":
                    tokens.append(ICON_FROM_LABEL.get(item["icon"].get(), "exit"))
                elif kind == "space":
                    tokens.append("space")
            if tokens:
                row_values.append(" ".join(tokens))

        values = {}
        for number in range(1, MIN_TEXT_VARS + 1):
            suffix = "" if number == 1 else f"_{number}"
            english, maori = texts[number - 1] if number <= len(texts) else ("", "")
            values[f"english_text{suffix}"] = english
            values[f"maori_text{suffix}"] = maori
        values["extra_english_texts"] = [t[0] for t in texts[MIN_TEXT_VARS:]]
        values["extra_maori_texts"] = [t[1] for t in texts[MIN_TEXT_VARS:]]
        for number in range(1, MIN_ROW_VARS + 1):
            values[f"row_{number}"] = row_values[number - 1] if number <= len(row_values) else ""
        values["extra_rows"] = row_values[MIN_ROW_VARS:]
        return values

    # Saves history, updates the preview and redraws the row widgets.
    def refresh_rows(self):
        self.commit_history()
        self.schedule_preview()
        self.root.after(1, self.render_rows)

    # Appends a new item to the given row.
    def add_item(self, row_index, kind, icon="exit"):
        self.rows[row_index].append(self.new_item(kind, icon))
        self.refresh_rows()

    # Deletes an item from a row.
    def remove_item(self, row_index, item_index):
        del self.rows[row_index][item_index]
        self.refresh_rows()

    # Moves a row to a new position.
    def reorder_rows(self, old, new):
        self.rows.insert(new, self.rows.pop(old))
        self.refresh_rows()

    # Moves an item to a new position within its row.
    def reorder_items(self, row_index, old, new):
        row = self.rows[row_index]
        row.insert(new, row.pop(old))
        self.refresh_rows()

    # Appends an empty row to the sign.
    def add_row(self):
        self.rows.append([])
        self.refresh_rows()

    # Deletes a row, keeping at least one.
    def remove_row(self, row_index):
        if len(self.rows) > 1:
            del self.rows[row_index]
            self.refresh_rows()

    # Lets a handle be dragged up or down to reorder cards.
    def enable_drag(self, handle, cards, index, on_drop):
        state = {"line": None}

        # Returns the drop index for the pointer's vertical position.
        def target(y_root):
            for n, card in enumerate(cards):
                if y_root < card.winfo_rooty() + card.winfo_height() / 2:
                    return n
            return len(cards)

        # Shows a drop indicator line while dragging.
        def motion(event):
            n = target(event.y_root)
            if state["line"] is None:
                state["line"] = tk.Frame(cards[0].master, bg=self.c["drop"], height=3)
            if n < len(cards):
                y = cards[n].winfo_y() - 2
            else:
                y = cards[-1].winfo_y() + cards[-1].winfo_height()
            state["line"].place(x=0, y=y, relwidth=1, height=3)
            state["line"].lift()

        # Removes the indicator and performs the move on release.
        def release(event):
            if state["line"] is not None:
                state["line"].destroy()
                state["line"] = None
            n = target(event.y_root)
            if n > index:
                n -= 1
            if n != index:
                on_drop(index, n)

        handle.bind("<B1-Motion>", motion)
        handle.bind("<ButtonRelease-1>", release)

    # Builds the Rows section with its alignment dropdown.
    def build_rows_section(self, parent):
        body = self.add_section(parent, "Rows")
        self.rows_frame = ttk.Frame(body)
        self.rows_frame.grid(row=0, column=0, columnspan=3, sticky="ew")
        self.render_rows()
        self.add_dropdown(body, "Row alignment", "row_align", ROW_ALIGNMENTS)

    # Redraws all row cards and their item widgets.
    def render_rows(self):
        c = self.c
        frame = self.rows_frame
        for child in frame.winfo_children():
            child.destroy()

        row_cards = []
        for r, row in enumerate(self.rows):
            if r > 0:
                ttk.Separator(frame).pack(fill="x", pady=(2, 10))
            card = ttk.Frame(frame)
            card.pack(fill="x", pady=(0, 10))
            row_cards.append(card)

            head = ttk.Frame(card)
            head.pack(fill="x", pady=(0, 3))
            grip = ttk.Label(head, text="\u2261", cursor="fleur", font=("Segoe UI", 12, "bold"))
            grip.pack(side="left", padx=(0, 6))
            self.enable_drag(grip, row_cards, r, self.reorder_rows)
            ttk.Label(head, text=f"Row {r + 1}", font=("Segoe UI", 9, "bold")).pack(side="left")
            if len(self.rows) > 1:
                ttk.Button(head, text="\u2715", style="Tiny.TButton",
                           command=lambda r=r: self.remove_row(r)).pack(side="right")

            if not row:
                ttk.Label(card, text="Empty row. Use + Add item below.",
                          style="Muted.TLabel").pack(anchor="w")

            item_boxes = []
            for i, item in enumerate(row):
                box = tk.Frame(card, bg=c["card"], highlightthickness=1,
                               highlightbackground=c["border"], highlightcolor=c["border"])
                box.pack(fill="x", pady=2)
                item_boxes.append(box)
                inner = ttk.Frame(box, style="Card.TFrame", padding=(8, 6))
                inner.pack(fill="x")
                inner.columnconfigure(1, weight=1)

                kind = item["type"]
                if kind == "text":
                    ttk.Label(inner, text="Text", style="Card.TLabel", width=8).grid(
                        row=0, column=0, sticky="w", pady=2)
                    entry = ttk.Entry(inner, textvariable=item["en"])
                    entry.bind("<Key>", self.on_text_key)
                    entry.bind("<FocusOut>", lambda e: setattr(e.widget, "tilde_pending", False))
                    entry.grid(row=0, column=1, sticky="ew", pady=2, padx=(0, 8))
                elif kind == "icon":
                    ttk.Label(inner, text="Icon", style="Card.TLabel", width=8).grid(
                        row=0, column=0, sticky="w", pady=2)
                    ttk.Combobox(inner, textvariable=item["icon"], state="readonly",
                                 values=list(ICON_LABELS.values())).grid(
                        row=0, column=1, sticky="ew", pady=2, padx=(0, 8))
                else:
                    ttk.Label(inner, text="Space", style="Card.TLabel").grid(
                        row=0, column=0, columnspan=2, sticky="w", pady=2)

                controls = ttk.Frame(inner, style="Card.TFrame")
                controls.grid(row=0, column=2, sticky="ne")
                item_grip = ttk.Label(controls, text="\u2261", style="Card.TLabel",
                                      cursor="fleur", font=("Segoe UI", 12, "bold"))
                item_grip.pack(side="left", padx=(0, 4))
                self.enable_drag(item_grip, item_boxes, i,
                                 lambda a, b, r=r: self.reorder_items(r, a, b))
                ttk.Button(controls, text="\u2715", style="Tiny.TButton",
                           command=lambda r=r, i=i: self.remove_item(r, i)).pack(side="left")

            menu_button = ttk.Menubutton(card, text="+ Add item", style="Add.TMenubutton")
            menu_style = dict(tearoff=0, bg=c["card"], fg=c["fg"],
                              activebackground=c["accent"], activeforeground=c["accent_fg"])
            menu = tk.Menu(menu_button, **menu_style)
            menu.add_command(label="Text", command=lambda r=r: self.add_item(r, "text"))
            icon_menu = tk.Menu(menu, **menu_style)
            for key, label in ICON_LABELS.items():
                icon_menu.add_command(
                    label=label, command=lambda r=r, k=key: self.add_item(r, "icon", k))
            menu.add_cascade(label="Icon", menu=icon_menu)
            menu.add_command(label="Space", command=lambda r=r: self.add_item(r, "space"))
            menu_button["menu"] = menu
            menu_button.pack(anchor="w", pady=(4, 0))

        ttk.Button(frame, text="+ Add row", command=self.add_row).pack(anchor="w", pady=(0, 6))

    # Builds the collapsible Dimensions section with all numeric fields.
    def build_dimensions_section(self, parent):
        body = self.add_section(parent, "Dimensions", open_=False)
        self.add_subheading(body, "Layout")
        self.add_entry(body, "Icon size (mm)", "icon_size")
        self.add_entry(body, "Item gap (mm)", "gap")
        self.add_entry(body, "Row gap (mm)", "row_gap")
        self.add_subheading(body, "Text")
        self.add_entry(body, "Font size (mm)", "text_size")
        self.add_entry(body, "Letter height (mm)", "text_height")
        self.add_entry(body, "Text to Braille (mm)", "line_gap")
        self.add_subheading(body, "Plate")
        self.add_entry(body, "Thickness (mm)", "base_thick")
        self.add_entry(body, "Border padding (mm)", "padding")
        self.add_entry(body, "Corner radius (mm)", "corner_r")
        self.add_subheading(body, "Braille")
        self.add_entry(body, "Dot diameter (mm)", "dot_d")
        self.add_entry(body, "Dot height (mm)", "dot_h")
        self.add_entry(body, "Dot spacing (mm)", "dot_sp")
        self.add_entry(body, "Cell spacing (mm)", "cell_w")

    # Live preview

    # Schedules a debounced preview rebuild after a change.
    def schedule_preview(self, *_):
        if not self.ready:
            return
        if self.preview_after is not None:
            self.root.after_cancel(self.preview_after)
        self.preview_after = self.root.after(PREVIEW_DEBOUNCE_MS, self.start_preview)

    # Cancels the running preview job and kills its processes.
    def cancel_preview(self):
        job = self.preview_job
        if job:
            job["cancel"].set()
            for proc in list(job["procs"]):
                try:
                    proc.kill()
                except Exception:
                    pass
        self.preview_job = None

    # Validates inputs and starts the background preview worker thread.
    def start_preview(self):
        if self.preview_after is not None:
            self.root.after_cancel(self.preview_after)
        self.preview_after = None
        self.cancel_preview()

        if not self.openscad or not os.path.isfile(self.openscad):
            self.note.set("OpenSCAD not found. It is needed for the preview and export.")
            return
        if not self.scad_file or not self.workdir:
            self.note.set("SCAD project file is missing.")
            return

        defines, errors = self.collect_defines()
        if errors:
            self.note.set(errors[0])
            return

        try:
            with open(self.scad_file, "r", encoding="utf-8") as f:
                scad_source = f.read()
        except Exception as error:
            self.note.set("Could not read SCAD file: " + str(error))
            return
        marker_pos = find_marker(scad_source)
        if marker_pos < 0:
            log.error("Export marker not found in %s", self.scad_file)
            self.note.set("Export marker not found in SCAD file: " + self.scad_file)
            return

        self.preview_token += 1
        job = {"token": self.preview_token, "cancel": threading.Event(), "procs": []}
        self.preview_job = job
        self.note.set("Updating preview...")
        threading.Thread(
            target=self.preview_worker,
            args=(job, defines, scad_source[:marker_pos], self.openscad,
                  self.workdir, self.openscad_env()),
            daemon=True,
        ).start()

    # Builds a cache key from OpenSCAD path and SCAD file stats.
    def icon_cache_key(self, openscad):
        folder = os.path.dirname(self.scad_file)
        parts = [openscad]
        for path in sorted(glob.glob(os.path.join(folder, "*.scad"))):
            info = os.stat(path)
            parts.append((os.path.basename(path), info.st_size, int(info.st_mtime)))
        return repr(parts)

    # Returns measured icon boxes, measuring once and caching the result.
    def ensure_icon_boxes(self, openscad, workdir, env, shared_source):
        with self.icon_lock:
            if self.icon_boxes is None:
                key = self.icon_cache_key(openscad)
                cached = self.settings.get("icon_bbox")
                if isinstance(cached, dict) and cached.get("key") == key and cached.get("boxes"):
                    self.icon_boxes = cached["boxes"]
                else:
                    self.icon_boxes = measure_icons(openscad, workdir, env, shared_source)
                    if self.icon_boxes:
                        self.settings["icon_bbox"] = {"key": key, "boxes": self.icon_boxes}
                        save_settings(self.settings)
            return self.icon_boxes

    # Runs OpenSCAD for base and details meshes in a background thread.
    def preview_worker(self, job, defines, shared_source, openscad, workdir, env):
        temp_dir = tempfile.mkdtemp(prefix="signpreview_")
        temp_scads = []
        token = job["token"]
        try:
            defines = defines + icon_define(self.ensure_icon_boxes(openscad, workdir, env, shared_source))
            runs = []
            for label, geometry in (("base", BASE_GEOMETRY), ("details", DETAIL_GEOMETRY)):
                if job["cancel"].is_set():
                    return
                temp_scad = os.path.join(workdir, f"_signdesigner_prev_{token}_{label}.scad")
                temp_scads.append(temp_scad)
                temp_stl = os.path.join(temp_dir, label + ".stl")
                with open(temp_scad, "w", encoding="utf-8") as f:
                    f.write(shared_source + "\n" + geometry + "\n")
                proc = subprocess.Popen(
                    [cli_path(openscad), "-o", temp_stl] + defines + [temp_scad],
                    cwd=workdir,
                    env=env,
                    stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,
                    text=True,
                    encoding="utf-8",
                    errors="replace",
                    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                )
                job["procs"].append(proc)
                runs.append((label, proc, temp_stl))

            meshes = {}
            for label, proc, stl in runs:
                out, err = proc.communicate()
                if job["cancel"].is_set():
                    return
                text = (err or out or "").strip()
                if proc.returncode != 0 and "empty" not in text.lower():
                    last = text.splitlines()[-1] if text else "unknown error"
                    log.error("Preview failed (%s): %s", label, text[-4000:])
                    self.preview_queue.put(
                        ("error", token, "Preview failed: " + last, text[-6000:]))
                    return
                meshes[label] = None
                if os.path.isfile(stl):
                    try:
                        meshes[label] = read_stl(stl)
                    except ValueError:
                        pass

            if job["cancel"].is_set():
                return
            self.preview_queue.put(("ok", token, meshes, ""))
        except Exception as error:
            if not job["cancel"].is_set():
                log.exception("Preview crashed")
                self.preview_queue.put(
                    ("error", token, "Preview failed: " + str(error), repr(error)))
        finally:
            shutil.rmtree(temp_dir, ignore_errors=True)
            for temp_scad in temp_scads:
                try:
                    os.remove(temp_scad)
                except OSError:
                    pass

    # Applies finished preview results from the worker queue to the UI.
    def poll_preview_queue(self):
        try:
            while True:
                kind, token, payload, details = self.preview_queue.get_nowait()
                if token != self.preview_token:
                    continue
                if kind == "error":
                    self.note.set(payload)
                    self.set_details(details)
                    continue
                self.set_details("")
                self.view_cache = {}
                if not payload.get("base") and not payload.get("details"):
                    self.mesh = None
                    self.dims.set("")
                    self.note.set("Nothing to preview yet. Add text or row items.")
                else:
                    self.mesh = payload
                    self.update_dims()
                    self.note.set("")
                self.redraw()
        except queue.Empty:
            pass
        self.root.after(100, self.poll_preview_queue)

    # Shows the overall sign dimensions in millimetres.
    def update_dims(self):
        xs, ys, zs = [], [], []
        for mesh in self.mesh.values():
            if mesh:
                for x, y, z in mesh[0]:
                    xs.append(x)
                    ys.append(y)
                    zs.append(z)
        if xs:
            self.dims.set("%.1f x %.1f x %.1f mm" % (
                max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs)))

    # Viewport

    # Schedules a debounced redraw when the viewport is resized.
    def on_viewport_resize(self, _event=None):
        if self.redraw_after is not None:
            self.root.after_cancel(self.redraw_after)
        self.redraw_after = self.root.after(40, self.redraw)

    # Returns cached projected polygons and bounds for a view mode.
    def get_view(self, mode):
        if mode in self.view_cache:
            return self.view_cache[mode]
        yaw, pitch = VIEWS[mode]
        base_polys, base_pv = [], []
        detail_polys, detail_pv = [], []
        if self.mesh.get("base"):
            base_polys, base_pv = project_mesh(self.mesh["base"], yaw, pitch)
        if self.mesh.get("details"):
            detail_polys, detail_pv = project_mesh(self.mesh["details"], yaw, pitch)
        detail_polys.sort(key=lambda p: p[0])
        points = base_pv + detail_pv
        bounds = (
            min(p[0] for p in points), max(p[0] for p in points),
            min(p[1] for p in points), max(p[1] for p in points),
        )
        view = {"base": base_polys, "details": detail_polys, "bounds": bounds}
        self.view_cache[mode] = view
        return view

    # Draws the shaded sign preview onto the viewport canvas.
    def redraw(self):
        self.redraw_after = None
        canvas = self.viewport
        canvas.delete("all")
        if not self.mesh:
            return

        width = max(canvas.winfo_width(), 50)
        height = max(canvas.winfo_height(), 50)
        view = self.get_view(self.view_mode.get())
        min_x, max_x, min_y, max_y = view["bounds"]
        span_x = max(max_x - min_x, 1e-6)
        span_y = max(max_y - min_y, 1e-6)
        margin = 36
        scale = min((width - 2 * margin) / span_x, (height - 2 * margin) / span_y)
        off_x = (width - span_x * scale) / 2 - min_x * scale
        off_y = (height + span_y * scale) / 2 + min_y * scale

        # Draws a list of shaded polygons in the given colour.
        def draw(polys, rgb):
            cache = {}
            for _depth, (x1, y1, x2, y2, x3, y3), level in polys:
                key = int(level * 64)
                color = cache.get(key)
                if color is None:
                    color = cache[key] = shade_hex(rgb, key / 64.0)
                canvas.create_polygon(
                    x1 * scale + off_x, off_y - y1 * scale,
                    x2 * scale + off_x, off_y - y2 * scale,
                    x3 * scale + off_x, off_y - y3 * scale,
                    fill=color, outline=color)

        # The plate is convex, so back-face culling is enough. Raised details
        # are depth-sorted and drawn on top.
        draw(view["base"], PLATE_RGB)
        draw(view["details"], DETAIL_RGB)

    # Cancels previews, deletes the work folder and closes the window.
    def on_close(self):
        self.cancel_preview()
        if self.workdir:
            shutil.rmtree(self.workdir, ignore_errors=True)
        self.root.destroy()

    # Export

    # Builds validated OpenSCAD -D arguments and a list of input errors.
    def collect_defines(self):
        defines = []
        errors = []

        strings = {name: DEFAULTS[name] for name in FIXED_STRINGS}
        strings["row_align"] = self.setting_vars["row_align"].get()
        sign = self.sign_values()
        strings.update(sign)
        sign_rows = [sign[f"row_{n}"] for n in range(1, MIN_ROW_VARS + 1)] + sign["extra_rows"]
        for name, value in strings.items():
            # JSON quoting safely escapes quotes, backslashes and Unicode.
            defines.extend(["-D", f"{name}={json.dumps(value, ensure_ascii=False)}"])

        for name, minimum in NUMERIC_FIELDS.items():
            raw = self.setting_vars[name].get().strip()
            try:
                number = float(raw)
            except ValueError:
                errors.append(f"{name}: enter a valid number.")
                continue
            if number < minimum:
                errors.append(f"{name}: must be at least {minimum}.")
                continue
            defines.extend(["-D", f"{name}={number:g}"])

        # Icons and text share one raised height.
        try:
            defines.extend(["-D", f"icon_t={float(self.setting_vars['text_height'].get()):g}"])
        except ValueError:
            pass

        allowed = set(ICONS) | {"space"}
        token_re = re.compile(r"(text|maori|english)\d+")
        for number, row in enumerate(sign_rows, 1):
            for token in re.split(r"[\s,]+", row.strip()):
                if token and token not in allowed and not token_re.fullmatch(token):
                    errors.append(f"Row {number}: '{token}' is not a recognised item.")
        return defines, errors

    # Builds the base and details meshes and saves them as a 3MF.
    def generate_sign(self):
        if not self.openscad or not os.path.isfile(self.openscad):
            if not self.prompt_for_openscad():
                return

        if not self.scad_file or not self.workdir:
            messagebox.showerror(
                "Sign project not found",
                f"Could not find {SCAD_NAME}. Please reinstall the application.")
            return

        defines, errors = self.collect_defines()
        if errors:
            messagebox.showerror("Please check your settings", "\n".join(errors))
            return

        output = filedialog.asksaveasfilename(
            title="Save your sign",
            defaultextension=".3mf",
            filetypes=[("3D Manufacturing Format", "*.3mf")],
            initialfile="MySign.3mf")
        if not output:
            return

        try:
            with open(self.scad_file, "r", encoding="utf-8") as f:
                scad_source = f.read()
        except Exception as error:
            messagebox.showerror("Error", "Could not read the SCAD file:\n\n" + str(error))
            return

        marker_pos = find_marker(scad_source)
        if marker_pos < 0:
            messagebox.showerror(
                "Marker not found",
                "Could not find the export marker in the SCAD file:\n\n" +
                self.scad_file + "\n\n"
                "Add a comment line such as:\n\n" + EXPORT_MARKER)
            return
        shared_source = scad_source[:marker_pos]

        # Stop any running preview so it does not compete for the CPU.
        self.cancel_preview()

        self.status.set("Generating 3MF... please wait.")
        self.root.config(cursor="wait")
        self.root.update_idletasks()

        env = self.openscad_env()
        temp_dir = tempfile.mkdtemp(prefix="signdesigner_")
        temp_scad_files = []
        run_id = uuid.uuid4().hex[:8]

        try:
            defines += icon_define(self.ensure_icon_boxes(self.openscad, self.workdir, env, shared_source))
            stl_paths = {}
            for label, geometry in (("base", BASE_GEOMETRY), ("details", DETAIL_GEOMETRY)):
                temp_scad = os.path.join(self.workdir, f"_signdesigner_export_{run_id}_{label}.scad")
                temp_scad_files.append(temp_scad)
                temp_stl = os.path.join(temp_dir, label + ".stl")

                with open(temp_scad, "w", encoding="utf-8") as f:
                    f.write(shared_source + "\n" + geometry + "\n")

                result = subprocess.run(
                    [cli_path(self.openscad), "-o", temp_stl] + defines + [temp_scad],
                    cwd=self.workdir,
                    env=env,
                    capture_output=True,
                    text=True,
                    encoding="utf-8",
                    errors="replace",
                    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

                if result.returncode != 0 or not os.path.isfile(temp_stl):
                    details = result.stderr.strip() or result.stdout.strip()
                    log.error("Export failed (%s): %s", label, details[-4000:])
                    self.set_details(details[-6000:])
                    raise RuntimeError(
                        "OpenSCAD could not create the " + label + " mesh.\n\n" +
                        (details[-1500:] if details else "No error details were returned.") +
                        "\n\nThe full message is saved in the log file:\n" + LOG_FILE)
                stl_paths[label] = temp_stl

            make_3mf(stl_paths["base"], stl_paths["details"], output)

            if not os.path.isfile(output):
                raise RuntimeError("The 3MF file was not created.")

            self.status.set("Export complete: " + os.path.basename(output))
            log.info("Exported %s", output)
            messagebox.showinfo("Export successful",
                                "Your sign was exported successfully:\n\n" + output)

        except Exception as error:
            log.exception("Export failed")
            self.status.set("Export failed.")
            messagebox.showerror("Export failed", str(error))

        finally:
            self.root.config(cursor="")
            shutil.rmtree(temp_dir, ignore_errors=True)
            for temp_scad in temp_scad_files:
                try:
                    os.remove(temp_scad)
                except OSError:
                    pass
            self.schedule_preview()


if __name__ == "__main__":
    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(1)
    except Exception:
        pass
    root = tk.Tk()
    app = SignDesigner(root)
    root.mainloop()

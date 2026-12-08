using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using V3 = System.Numerics.Vector3;

record Mesh(List<(float X, float Y, float Z)> V, List<int> T);

class App : Application
{
    // Registers the Fluent theme for the app.
    public override void Initialize() => Styles.Add(new FluentTheme());

    // Creates the main window once Avalonia has started.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            d.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    // Starts the Avalonia desktop app.
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

// Interactive 3D preview. A small software renderer (z-buffer + flat shading) so the raised
// text, icons and braille dots sit correctly on the plate from any angle.
//   Left-drag: orbit    Right/middle/Shift-drag: pan    Wheel: zoom    Double-click: angled <-> top view
class PreviewView : Control
{
    struct STri
    {
        public float X0, Y0, Z0, X1, Y1, Z1, X2, Y2, Z2; // screen x/y and 1/depth per vertex
        public int MinX, MaxX, MinY, MaxY;
        public int Color;
    }

    static readonly float FovY = 35f * MathF.PI / 180f;
    static readonly float TanV = MathF.Tan(FovY / 2);
    const float DefYaw = -MathF.PI / 2;
    const float DefPitch = MathF.PI / 2 - 0.002f;
    const float TopPitch = MathF.PI / 2 - 0.002f;
    static readonly V3 KeyLight = V3.Normalize(new V3(-0.45f, -0.55f, 0.75f));
    static readonly float[][] BaseColor =
    {
        new float[] { 46, 60, 84 }, // backing panel
        new float[] { 245, 245, 245 }, // raised details
    };

    // ---- mesh data (merged plate + details) ----
    Mesh[] meshes;
    float[] vx = Array.Empty<float>(),
        vy = Array.Empty<float>(),
        vz = Array.Empty<float>();
    int[] tri = Array.Empty<int>();
    byte[] triMat = Array.Empty<byte>(); // 0 plate, 1 details, 255 degenerate
    float[] tnx = Array.Empty<float>(),
        tny = Array.Empty<float>(),
        tnz = Array.Empty<float>();
    V3 center;
    float radius = 1;
    bool hasMesh;

    bool showGrid;
    float gx0, gx1, gy0, gy1, gz; // plate bounds + top surface height

    public bool ShowGrid
    {
        get => showGrid;
        set
        {
            showGrid = value;
            InvalidateVisual();
        }
    }

    int meshVersion;

    // ---- camera ----
    float yaw = DefYaw,
        pitch = DefPitch,
        dist = 100;
    V3 target;
    bool fitPending = true,
        userMoved;

    // ---- interaction ----
    bool interacting;
    int dragMode; // 1 orbit, 2 pan
    Point lastPos;

    // ---- render buffers ----
    int[] pixels = Array.Empty<int>();
    float[] zbuf = Array.Empty<float>();
    float[] camX = Array.Empty<float>(),
        camY = Array.Empty<float>(),
        camZ = Array.Empty<float>();
    STri[] tris = Array.Empty<STri>();
    readonly float[] clipIn = new float[9],
        clipOut = new float[12];
    WriteableBitmap bmp;
    (float, float, float, V3, int, int, int) lastKey;
    bool haveKey;
    FormattedText hint;

    // The meshes to show: [0] backing panel, [1] raised details (either can be null).
    public Mesh[] M
    {
        get => meshes;
        set
        {
            meshes = value;
            LoadMesh();
            InvalidateVisual();
        }
    }

    // Merges both meshes into flat arrays and computes per-triangle normals and the bounds.
    void LoadMesh()
    {
        meshVersion++;
        hasMesh = false;
        if (meshes == null)
            return;
        int nv = 0,
            nt = 0;
        foreach (var m in meshes)
            if (m != null)
            {
                nv += m.V.Count;
                nt += m.T.Count / 3;
            }
        if (nt == 0)
            return;
        vx = new float[nv];
        vy = new float[nv];
        vz = new float[nv];
        tri = new int[nt * 3];
        triMat = new byte[nt];
        tnx = new float[nt];
        tny = new float[nt];
        tnz = new float[nt];
        float x0 = float.MaxValue,
            y0 = float.MaxValue,
            z0 = float.MaxValue;
        float x1 = float.MinValue,
            y1 = float.MinValue,
            z1 = float.MinValue;
        int vo = 0,
            to = 0;
        for (int mi = 0; mi < meshes.Length; mi++)
        {
            var m = meshes[mi];
            if (m == null)
                continue;
            for (int i = 0; i < m.V.Count; i++)
            {
                var v = m.V[i];
                vx[vo + i] = v.X;
                vy[vo + i] = v.Y;
                vz[vo + i] = v.Z;
                x0 = MathF.Min(x0, v.X);
                y0 = MathF.Min(y0, v.Y);
                z0 = MathF.Min(z0, v.Z);
                x1 = MathF.Max(x1, v.X);
                y1 = MathF.Max(y1, v.Y);
                z1 = MathF.Max(z1, v.Z);
            }
            for (int k = 0; k + 2 < m.T.Count; k += 3)
            {
                int a = m.T[k] + vo,
                    b = m.T[k + 1] + vo,
                    c = m.T[k + 2] + vo;
                tri[to * 3] = a;
                tri[to * 3 + 1] = b;
                tri[to * 3 + 2] = c;
                float e1x = vx[b] - vx[a],
                    e1y = vy[b] - vy[a],
                    e1z = vz[b] - vz[a];
                float e2x = vx[c] - vx[a],
                    e2y = vy[c] - vy[a],
                    e2z = vz[c] - vz[a];
                float nx = e1y * e2z - e1z * e2y,
                    ny = e1z * e2x - e1x * e2z,
                    nz = e1x * e2y - e1y * e2x;
                float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len < 1e-12f)
                    triMat[to] = 255;
                else
                {
                    triMat[to] = (byte)mi;
                    tnx[to] = nx / len;
                    tny[to] = ny / len;
                    tnz[to] = nz / len;
                }
                to++;
            }
            vo += m.V.Count;
        }
        center = new V3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
        radius = MathF.Max(0.5f * MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0) + (z1 - z0) * (z1 - z0)), 1f);
        // Grid bounds come from the backing plate (mesh 0) when present.
        var plate = meshes[0] ?? meshes.First(m => m != null);
        gx0 = plate.V.Min(v => v.X);
        gx1 = plate.V.Max(v => v.X);
        gy0 = plate.V.Min(v => v.Y);
        gy1 = plate.V.Max(v => v.Y);
        gz = plate.V.Max(v => v.Z);
        hasMesh = true;
        // Keep the user's zoom/pan across edits; otherwise re-frame the new sign.
        if (!userMoved)
            fitPending = true;
    }

    // Frames the whole sign (bounding sphere) so it fits the view at any orbit angle.
    void Fit(float aspect)
    {
        target = center;
        float t = MathF.Min(TanV, TanV * aspect);
        dist = 1.1f * radius * MathF.Sqrt(1 + t * t) / t;
        fitPending = false;
    }

    // Camera position and orthonormal axes (right, up, forward) for the current orbit.
    void Basis(out V3 eye, out V3 r, out V3 u, out V3 f)
    {
        float cp = MathF.Cos(pitch),
            sp = MathF.Sin(pitch);
        var dir = new V3(cp * MathF.Cos(yaw), cp * MathF.Sin(yaw), sp); // target -> eye
        eye = target + dir * dist;
        f = -dir;
        r = V3.Normalize(V3.Cross(f, V3.UnitZ));
        u = V3.Cross(r, f);
    }

    // Toggles between the angled view and the original straight-down view.
    void ResetView()
    {
        if (pitch > 1.2f)
        {
            yaw = DefYaw;
            pitch = DefPitch;
        }
        else
        {
            yaw = -MathF.PI / 2;
            pitch = TopPitch;
        }
        userMoved = false;
        fitPending = true;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetCurrentPoint(this);
        if (e.ClickCount == 2 && p.Properties.IsLeftButtonPressed)
        {
            ResetView();
            e.Handled = true;
            return;
        }
        dragMode =
            p.Properties.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 2;
        lastPos = p.Position;
        interacting = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!interacting)
            return;
        var pos = e.GetPosition(this);
        float dx = (float)(pos.X - lastPos.X),
            dy = (float)(pos.Y - lastPos.Y);
        lastPos = pos;
        if (dragMode == 1)
        {
            yaw -= dx * 0.008f;
            pitch = Math.Clamp(pitch + dy * 0.008f, -TopPitch, TopPitch);
        }
        else
        {
            Basis(out _, out var r, out var u, out _);
            float k = 2 * dist * TanV / MathF.Max((float)Bounds.Height, 1f);
            target += (-r * dx + u * dy) * k;
            userMoved = true;
        }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag(null);
    }

    // Stops dragging and redraws at full quality.
    void EndDrag(IPointer pointer)
    {
        if (!interacting)
            return;
        interacting = false;
        pointer?.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        dist = Math.Clamp(dist * MathF.Pow(0.88f, (float)e.Delta.Y), radius * 0.02f, radius * 30f);
        userMoved = true;
        InvalidateVisual();
        e.Handled = true;
    }

    // Draws the 3D view (cached until the camera, size or mesh changes) plus a small hint.
    public override void Render(DrawingContext c)
    {
        var rect = new Rect(Bounds.Size);
        c.DrawRectangle(Brushes.Transparent, null, rect); // makes the whole area hit-testable
        if (!hasMesh || rect.Width < 8 || rect.Height < 8)
            return;

        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        int ss = interacting ? 1 : 2; // supersample when idle for smooth edges
        int w = Math.Max(1, (int)(rect.Width * scale * ss)),
            h = Math.Max(1, (int)(rect.Height * scale * ss));
        if (ss > 1 && (long)w * h > 8_000_000)
        {
            w = Math.Max(1, (int)(rect.Width * scale));
            h = Math.Max(1, (int)(rect.Height * scale));
        }

        if (fitPending)
            Fit((float)(rect.Width / rect.Height));

        var key = (yaw, pitch, dist, target, w, h, meshVersion);
        if (!haveKey || bmp == null || key != lastKey)
        {
            Rasterize(w, h);
            lastKey = key;
            haveKey = true;
        }

        using (
            c.PushRenderOptions(
                new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }
            )
        )
            c.DrawImage(bmp, new Rect(0, 0, w, h), rect);
        if (showGrid)
            DrawGrid(c, rect);
        hint ??= new FormattedText(
            "Drag: orbit   Right-drag: pan   Wheel: zoom   Double-click: reset",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            11,
            new SolidColorBrush(Color.FromArgb(170, 128, 128, 128))
        );
        c.DrawText(hint, new Point(8, rect.Height - hint.Height - 6));
    }

    void DrawGrid(DrawingContext c, Rect rect)
    {
        Basis(out var eye, out var r, out var u, out var f);
        double focal = rect.Height * 0.5 / TanV;
        float near = MathF.Max(0.01f, dist * 0.02f);

        // Projects a world point to screen space (false if behind the camera).
        bool Proj(float x, float y, out Point p)
        {
            var d = new V3(x, y, gz) - eye;
            float cx = V3.Dot(d, r),
                cy = V3.Dot(d, u),
                cz = V3.Dot(d, f);
            if (cz <= near)
            {
                p = default;
                return false;
            }
            p = new Point(rect.Width / 2 + cx / cz * focal, rect.Height / 2 - cy / cz * focal);
            return true;
        }

        float w = gx1 - gx0,
            h = gy1 - gy0;

        // Pick a "nice" spacing so there are roughly 10-25 lines across the longest side.
        float step = 1;
        foreach (var s in new[] { 1f, 2f, 5f, 10f, 20f, 25f, 50f, 100f, 200f, 500f })
        {
            step = s;
            if (MathF.Max(w, h) / s <= 25)
                break;
        }

        var minor = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1);
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 200, 0)), 1.5);
        var labelBrush = new SolidColorBrush(Color.FromArgb(200, 128, 128, 128));

        // Draws a world-space line if both ends are visible.
        void Line(float xa, float ya, float xb, float yb, Pen pen)
        {
            if (Proj(xa, ya, out var a) && Proj(xb, yb, out var b))
                c.DrawLine(pen, a, b);
        }

        // Draws a text label centred on a world point, nudged by (ox, oy) screen pixels.
        void Label(string text, float x, float y, double ox, double oy)
        {
            if (!Proj(x, y, out var p))
                return;
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                Typeface.Default,
                10,
                labelBrush
            );
            c.DrawText(ft, new Point(p.X - ft.Width / 2 + ox, p.Y - ft.Height / 2 + oy));
        }

        // Vertical lines (X positions), labelled along the bottom edge.
        for (float x = 0; x < w - 0.001f; x += step)
        {
            Line(gx0 + x, gy0, gx0 + x, gy1, minor);
            if (x > 0)
                Label(x.ToString("0.##", CultureInfo.InvariantCulture), gx0 + x, gy0, 0, 12);
        }
        // Horizontal lines (Y positions), labelled along the left edge.
        for (float y = 0; y < h - 0.001f; y += step)
        {
            Line(gx0, gy0 + y, gx1, gy0 + y, minor);
            if (y > 0)
                Label(y.ToString("0.##", CultureInfo.InvariantCulture), gx0, gy0 + y, -14, 0);
        }

        // Outline marking the real sign size.
        Line(gx0, gy0, gx1, gy0, edge);
        Line(gx1, gy0, gx1, gy1, edge);
        Line(gx1, gy1, gx0, gy1, edge);
        Line(gx0, gy1, gx0, gy0, edge);

        Label(
            $"{w.ToString("0.#", CultureInfo.InvariantCulture)} mm",
            (gx0 + gx1) / 2, gy1, 0, -12
        );
        Label(
            $"{h.ToString("0.#", CultureInfo.InvariantCulture)} mm",
            gx1, (gy0 + gy1) / 2, 28, 0
        );
    }

    // Projects, shades and rasterizes the whole mesh into the pixel buffer, then uploads it.
    void Rasterize(int w, int h)
    {
        Basis(out var eye, out var r, out var u, out var f);

        int nv = vx.Length;
        if (camX.Length < nv)
        {
            camX = new float[nv];
            camY = new float[nv];
            camZ = new float[nv];
        }
        for (int i = 0; i < nv; i++)
        {
            float dx = vx[i] - eye.X,
                dy = vy[i] - eye.Y,
                dz = vz[i] - eye.Z;
            camX[i] = dx * r.X + dy * r.Y + dz * r.Z;
            camY[i] = dx * u.X + dy * u.Y + dz * u.Z;
            camZ[i] = dx * f.X + dy * f.Y + dz * f.Z;
        }

        int nt = triMat.Length;
        if (tris.Length < nt * 2 + 16)
            tris = new STri[nt * 2 + 16];
        float focal = h * 0.5f / TanV;
        float near = MathF.Max(0.01f, dist * 0.02f);
        int cnt = 0;

        for (int t = 0; t < nt; t++)
        {
            byte mat = triMat[t];
            if (mat == 255)
                continue;
            int i0 = tri[t * 3],
                i1 = tri[t * 3 + 1],
                i2 = tri[t * 3 + 2];
            float ax = camX[i0],
                ay = camY[i0],
                az = camZ[i0];
            float bx = camX[i1],
                by = camY[i1],
                bz = camZ[i1];
            float qx = camX[i2],
                qy = camY[i2],
                qz = camZ[i2];

            // Back-face cull. The camera basis is left-handed, so a face looks at us when n.a > 0.
            float e1x = bx - ax,
                e1y = by - ay,
                e1z = bz - az;
            float e2x = qx - ax,
                e2y = qy - ay,
                e2z = qz - az;
            float nx = e1y * e2z - e1z * e2y,
                ny = e1z * e2x - e1x * e2z,
                nz = e1x * e2y - e1y * e2x;
            if (nx * ax + ny * ay + nz * az <= 0)
                continue;

            // Flat shading: fixed key light + a softer light from the camera.
            float key = MathF.Max(0, tnx[t] * KeyLight.X + tny[t] * KeyLight.Y + tnz[t] * KeyLight.Z);
            float fill = MathF.Max(0, -(tnx[t] * f.X + tny[t] * f.Y + tnz[t] * f.Z));
            float shade = MathF.Min(1f, 0.30f + 0.55f * key + 0.22f * fill);
            var bc = BaseColor[Math.Min((int)mat, 1)];
            int color =
                (255 << 24)
                | ((int)(bc[0] * shade) << 16)
                | ((int)(bc[1] * shade) << 8)
                | (int)(bc[2] * shade);

            bool ina = az > near,
                inb = bz > near,
                inq = qz > near;
            if (ina && inb && inq)
                Emit(ax, ay, az, bx, by, bz, qx, qy, qz, color, w, h, focal, ref cnt);
            else if (ina || inb || inq)
            {
                // Clip against the near plane (Sutherland-Hodgman), then fan-triangulate.
                clipIn[0] = ax; clipIn[1] = ay; clipIn[2] = az;
                clipIn[3] = bx; clipIn[4] = by; clipIn[5] = bz;
                clipIn[6] = qx; clipIn[7] = qy; clipIn[8] = qz;
                int n = 0;
                for (int e = 0; e < 3; e++)
                {
                    int p = e * 3,
                        q = ((e + 1) % 3) * 3;
                    bool pin = clipIn[p + 2] > near,
                        qin = clipIn[q + 2] > near;
                    if (pin)
                    {
                        clipOut[n * 3] = clipIn[p];
                        clipOut[n * 3 + 1] = clipIn[p + 1];
                        clipOut[n * 3 + 2] = clipIn[p + 2];
                        n++;
                    }
                    if (pin != qin)
                    {
                        float s = (near - clipIn[p + 2]) / (clipIn[q + 2] - clipIn[p + 2]);
                        clipOut[n * 3] = clipIn[p] + (clipIn[q] - clipIn[p]) * s;
                        clipOut[n * 3 + 1] = clipIn[p + 1] + (clipIn[q + 1] - clipIn[p + 1]) * s;
                        clipOut[n * 3 + 2] = near;
                        n++;
                    }
                }
                for (int k = 1; k + 1 < n; k++)
                    Emit(
                        clipOut[0], clipOut[1], clipOut[2],
                        clipOut[k * 3], clipOut[k * 3 + 1], clipOut[k * 3 + 2],
                        clipOut[(k + 1) * 3], clipOut[(k + 1) * 3 + 1], clipOut[(k + 1) * 3 + 2],
                        color, w, h, focal, ref cnt
                    );
            }
        }

        if (pixels.Length != w * h)
        {
            pixels = new int[w * h];
            zbuf = new float[w * h];
        }
        else
        {
            Array.Clear(pixels);
            Array.Clear(zbuf);
        }

        // Rasterize in horizontal bands in parallel; bands never share pixels.
        var ts = tris;
        var pix = pixels;
        var zb = zbuf;
        int total = cnt;
        int bands = Math.Max(1, Math.Min(Environment.ProcessorCount * 2, h / 32));
        int bh = (h + bands - 1) / bands;
        Parallel.For(
            0,
            bands,
            bi =>
            {
                int y0 = bi * bh,
                    y1 = Math.Min(h, y0 + bh);
                if (y0 < y1)
                    RasterBand(ts, total, pix, zb, w, y0, y1);
            }
        );

        if (bmp == null || bmp.PixelSize.Width != w || bmp.PixelSize.Height != h)
        {
            bmp?.Dispose();
            bmp = new WriteableBitmap(
                new PixelSize(w, h),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul
            );
        }
        using var fb = bmp.Lock();
        for (int y = 0; y < h; y++)
            System.Runtime.InteropServices.Marshal.Copy(pixels, y * w, fb.Address + y * fb.RowBytes, w);
    }

    // Projects one camera-space triangle to the screen and queues it (skips off-screen ones).
    void Emit(
        float ax, float ay, float az,
        float bx, float by, float bz,
        float cx, float cy, float cz,
        int color, int w, int h, float focal, ref int cnt
    )
    {
        float iz0 = 1 / az,
            iz1 = 1 / bz,
            iz2 = 1 / cz;
        float hw = w * 0.5f,
            hh = h * 0.5f;
        float x0 = hw + ax * iz0 * focal,
            y0 = hh - ay * iz0 * focal;
        float x1 = hw + bx * iz1 * focal,
            y1 = hh - by * iz1 * focal;
        float x2 = hw + cx * iz2 * focal,
            y2 = hh - cy * iz2 * focal;
        float minX = MathF.Min(x0, MathF.Min(x1, x2)),
            maxX = MathF.Max(x0, MathF.Max(x1, x2));
        float minY = MathF.Min(y0, MathF.Min(y1, y2)),
            maxY = MathF.Max(y0, MathF.Max(y1, y2));
        if (maxX < 0 || minX >= w || maxY < 0 || minY >= h)
            return;
        tris[cnt++] = new STri
        {
            X0 = x0, Y0 = y0, Z0 = iz0,
            X1 = x1, Y1 = y1, Z1 = iz1,
            X2 = x2, Y2 = y2, Z2 = iz2,
            MinX = (int)Math.Clamp(MathF.Floor(minX), 0, w - 1),
            MaxX = (int)Math.Clamp(MathF.Ceiling(maxX), 0, w - 1),
            MinY = (int)Math.Clamp(MathF.Floor(minY), 0, h - 1),
            MaxY = (int)Math.Clamp(MathF.Ceiling(maxY), 0, h - 1),
            Color = color,
        };
    }

    // Fills the rows [y0, y1) with every queued triangle, using a 1/depth z-buffer.
    static void RasterBand(STri[] ts, int cnt, int[] pix, float[] zb, int w, int y0, int y1)
    {
        for (int t = 0; t < cnt; t++)
        {
            ref var s = ref ts[t];
            if (s.MaxY < y0 || s.MinY >= y1)
                continue;
            float area = (s.X1 - s.X0) * (s.Y2 - s.Y0) - (s.Y1 - s.Y0) * (s.X2 - s.X0);
            if (MathF.Abs(area) < 1e-8f)
                continue;
            float inv = 1f / area;
            // Barycentric weights and their per-pixel steps.
            float b0dx = -(s.Y2 - s.Y1) * inv, b0dy = (s.X2 - s.X1) * inv;
            float b1dx = -(s.Y0 - s.Y2) * inv, b1dy = (s.X0 - s.X2) * inv;
            float b2dx = -(s.Y1 - s.Y0) * inv, b2dy = (s.X1 - s.X0) * inv;
            int ya = Math.Max(s.MinY, y0),
                yb = Math.Min(s.MaxY, y1 - 1);
            for (int y = ya; y <= yb; y++)
            {
                float py = y + 0.5f;
                // Horizontal span of the triangle on this row (keeps thin, wide triangles cheap).
                float xl = float.MaxValue,
                    xr = float.MinValue;
                Isect(s.X0, s.Y0, s.X1, s.Y1, py, ref xl, ref xr);
                Isect(s.X1, s.Y1, s.X2, s.Y2, py, ref xl, ref xr);
                Isect(s.X2, s.Y2, s.X0, s.Y0, py, ref xl, ref xr);
                if (xl > xr)
                    continue;
                int xs = Math.Max(s.MinX, (int)MathF.Ceiling(xl - 0.5f)),
                    xe = Math.Min(s.MaxX, (int)MathF.Floor(xr - 0.5f));
                if (xs > xe)
                    continue;
                float px = xs + 0.5f;
                float b0 = ((s.X2 - s.X1) * (py - s.Y1) - (s.Y2 - s.Y1) * (px - s.X1)) * inv;
                float b1 = ((s.X0 - s.X2) * (py - s.Y2) - (s.Y0 - s.Y2) * (px - s.X2)) * inv;
                float b2 = ((s.X1 - s.X0) * (py - s.Y0) - (s.Y1 - s.Y0) * (px - s.X0)) * inv;
                int idx = y * w + xs;
                for (int x = xs; x <= xe; x++, idx++)
                {
                    float z = b0 * s.Z0 + b1 * s.Z1 + b2 * s.Z2;
                    if (z > zb[idx])
                    {
                        zb[idx] = z;
                        pix[idx] = s.Color;
                    }
                    b0 += b0dx;
                    b1 += b1dx;
                    b2 += b2dx;
                }
            }
        }
    }

    // Extends [xl, xr] with where the edge a->b crosses the scanline at py.
    static void Isect(float ax, float ay, float bx, float by, float py, ref float xl, ref float xr)
    {
        if ((ay <= py && by > py) || (by <= py && ay > py))
        {
            float x = ax + (py - ay) * (bx - ax) / (by - ay);
            if (x < xl)
                xl = x;
            if (x > xr)
                xr = x;
        }
    }
}

class MainWindow : Window
{
    //matches with .scad file
    static readonly string[] Icons =
    {
        "exit",
        "mens",
        "womens",
        "unisex",
        "wheelchair",
        "arrow_up",
        "arrow_down",
        "arrow_left",
        "arrow_right",
    };

    //names displayed in the app
    static readonly string[] IconLabels =
    {
        "Exit",
        "Men's",
        "Women's",
        "Unisex",
        "Wheelchair",
        "Arrow up",
        "Arrow down",
        "Arrow left",
        "Arrow right",
    };
    // N = variable name in the .scad file (must match it), L = label shown in the app,
    static readonly (string N, string L, string D, double Min)[] Fields =
    {
        ("default_icon_size", "Icon height", "40", 10),
        ("item_gap", "Space between items", "8", 0),
        ("row_gap", "Space between rows", "8", 0),
        ("text_size", "Text size", "15", 4),
        ("text_raise_height", "Raised text height", "0.6", 0.2),
        ("text_braille_gap", "Text to braille gap", "8", 0),
        ("plate_thickness", "Base thickness", "2", 1),
        ("padding", "Border around content", "10", 0),
        ("plate_corner_radius", "Corner radius", "4", 0),
        ("braille_dot_diameter", "Braille dot diameter", "1.4", 0.8),
        ("braille_dot_height", "Braille dot height", "0.6", 0.2),
        ("braille_dot_spacing", "Braille dot spacing", "2.4", 1.5),
        ("braille_cell_spacing", "Braille cell spacing", "6.0", 4),
        ("max_sign_len", "Max sign length", "inf", 10),
        ("max_sign_wid", "Max sign width", "inf", 10),
    };
    const string BaseGeo = "if (len(sign_rows) > 0) rounded_plate(sign_width, sign_height, plate_thickness, plate_corner_radius);";
    const string DetailGeo =
        @"
if (len(sign_rows) > 0)
  translate([0, 0, plate_thickness]) union()
    for (row_index = [0 : len(sign_rows) - 1])
      for (item_index = [0 : len(sign_rows[row_index]) - 1]) {
        item = sign_rows[row_index][item_index];
        icon_h = row_icon_height(sign_rows[row_index]);
        translate([row_left_x(row_index) + item_x_offset(sign_rows[row_index], item_index),
                   row_bottom_y(row_index) + (row_height(sign_rows[row_index]) - item_height(item, icon_h)) / 2, 0])
          draw_item(item, icon_h);
      }";




    // N = variable name in the .scad file (do not change), L = label shown in the app,
//     static readonly (string N, string L, string D, double Min)[] Fields =
//     {
//         ("icon_size", "Icon height", "40", 10),
//         ("gap", "Space between items", "8", 0),
//         ("row_gap", "Space between rows", "8", 0),
//         ("text_size", "Text size", "15", 4),
//         ("text_height", "Raised text height", "0.6", 0.2),
//         ("line_gap", "Text to braille gap", "8", 0),
//         ("base_thick", "Base thickness", "2", 1),
//         ("padding", "Border around content", "10", 0),
//         ("corner_r", "Corner radius", "4", 0),
//         ("dot_d", "Braille dot diameter", "1.4", 0.8),
//         ("dot_h", "Braille dot height", "0.6", 0.2),
//         ("dot_sp", "Braille dot spacing", "2.4", 1.5),
//         ("cell_w", "Braille cell spacing", "6.0", 4),
//         ("max_sign_len", "Max sign length", "inf", 10),
//         ("max_sign_wid", "Max sign width", "inf", 10),
//     };
//     const string BaseGeo = "if (len(sign_rows) > 0) rounded_plate(sw, sh, base_thick, corner_r);";
//     const string DetailGeo =
//         @"
// if (len(sign_rows) > 0)
//   translate([0, 0, base_thick]) union()
//     for (k = [0 : len(sign_rows) - 1])
//       for (i = [0 : len(sign_rows[k]) - 1]) {
//         it = sign_rows[k][i];
//         hs = row_icon_h(sign_rows[k]);
//         translate([row_x(k) + item_x(sign_rows[k], i),
//                    row_bottom(k) + (row_h(sign_rows[k]) - ih(it, hs)) / 2, 0])
//           draw_item(it, hs);
//       }";

    class Item
    {
        public string Kind;
        public string Text = "";
        public int Icon;
    }

    record State(List<List<Item>> Rows, int Align, string[] Nums, string Font, string FontStyle);

    static readonly Regex Marker = new(
        @"//[ \t]*multi[\s_-]*part[\s_-]+sign[\s_-]+export",
        RegexOptions.IgnoreCase
    );
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    static readonly string ScadDir = Path.Combine(AppContext.BaseDirectory, "scad");
    static readonly string ScadFile = Path.Combine(ScadDir, "Sign_Maker_Multicolor.scad");
    static readonly string Exe = FindExe();
    readonly List<List<Item>> data = new()
    {
        new()
        {
            new Item { Kind = "text", Text = "Hello" },
        },
    };
    readonly StackPanel rowsPanel = new() { Spacing = 16 };
    readonly ToggleSwitch wrap = new() { Content = "Wrap text"};
    readonly ComboBox align = new()
    {
        ItemsSource = new[] { "left", "center", "right" },
        SelectedIndex = 0,
    };
    const string DefaultFont = "wickliffe sans";
    const string DefaultFontStyle = "Medium";
    readonly ComboBox fontBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBox fontStyle = new()
    {
        Text = DefaultFontStyle,
        Watermark = "e.g. Bold, Italic (optional)",
    };
    readonly Dictionary<string, TextBox> nums = new();
    readonly TextBlock status = new()
    {
        Margin = new Thickness(12),
        TextWrapping = TextWrapping.Wrap,
    };
    readonly PreviewView view = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    readonly Dictionary<string, float[]> bb = new();
    readonly Stack<string> undo = new(),
        redo = new();
    CancellationTokenSource cts;
    string last;

    // Builds the whole window
    public MainWindow()
    {
        Title = "Sign Designer";
        WindowState = WindowState.Maximized;
        var dark = new ToggleSwitch
        {
            Content = "Dark mode",
            IsChecked = Application.Current.ActualThemeVariant == ThemeVariant.Dark,
        };
        dark.IsCheckedChanged += (_, _) =>
        {
            if (dark.IsChecked == true)
                Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
            else
                Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        };
        wrap.IsCheckedChanged += (_, _) => Schedule();
        var grid = new ToggleSwitch { Content = "Show grid", IsChecked = false };
        grid.IsCheckedChanged += (_, _) => view.ShowGrid = grid.IsChecked == true;
        var size = new Slider
        {
            Minimum = 10,
            Maximum = 24,
            Value = 14,
        };
        size.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty)
                return;
            FontSize = size.Value;
            Application.Current.Resources["ControlContentThemeFontSize"] = size.Value;
        };
        align.SelectionChanged += (_, _) => Schedule();
        var dims = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6) };
        foreach (var f in Fields)
        {
            var tb = new TextBox { Text = f.D, Width = 100 };
            ToolTip.SetTip(tb, "OpenSCAD variable: " + f.N);
            tb.TextChanged += (_, _) => Schedule();
            nums[f.N] = tb;
            dims.Children.Add(
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = f.L,
                            Width = 110,
                            TextWrapping = TextWrapping.Wrap,
                            VerticalAlignment = VerticalAlignment.Center,
                        },
                        tb,
                    },
                }
            );
        }
        var fonts = new List<string> { DefaultFont };
        try
        {
            fonts.AddRange(
                FontManager
                    .Current.SystemFonts.Select(f => f.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(n => !n.Equals(DefaultFont, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            );
        }
        catch { }
        fontBox.ItemsSource = fonts;
        fontBox.SelectedIndex = 0;
        fontBox.SelectionChanged += (_, _) => Schedule();
        fontStyle.TextChanged += (_, _) => Schedule();
        var fontPanel = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new TextBlock { Text = "Font family" },
                fontBox,
                //new TextBlock { Text = " tyle" },
                //fontStyle,
            },
        };
        var left = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(12),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 0, 0, 12),
                    Children =
                    {
                        Btn("\u21B6 Undo", () => Restore(undo, redo)),
                        Btn("\u21B7 Redo", () => Restore(redo, undo)),

                        new Expander
                        {
                            Header = "Settings",
                            Content = new StackPanel
                            {
                                Spacing = 8,
                                Margin = new Thickness(8),
                                Children =
                                {
                                    dark,
                                    grid,
                                    wrap,
                                    new TextBlock { Text = "Font size" },
                                    size,
                                },
                            },
                        },
                        
                    },
                },
                Divider(),
                new TextBlock
                {
                    Text = "Rows",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 4),
                },
                rowsPanel,
                Btn(
                    "+ Add row",
                    () =>
                    {
                        data.Add(new());
                        Changed();
                    },
                    new Thickness(0, 8, 0, 0)
                ),
                Divider(),
                new TextBlock
                {
                    Text = "Row alignment",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 4),
                },
                align,
                Divider(),
                new TextBlock
                {
                    Text = "Text font",
                    FontWeight = FontWeight.Bold,
                    FontSize = 16,
                    Margin = new Thickness(0, 4, 0, 0),
                },
                fontPanel,
                Divider(),
                new Expander { Header = "Dimensions", Content = dims },
                Btn("Export 3MF", Export, new Thickness(0, 24, 0, 8)),
            },
        };
        AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
                    return;
                if (e.Key == Key.Z)
                    Restore(undo, redo);
                else if (e.Key == Key.Y)
                    Restore(redo, undo);
                else
                    return;
                e.Handled = true;
            },
            RoutingStrategies.Tunnel
        ); //380
        var scroll = new ScrollViewer { Width = 480, Content = left };
        DockPanel.SetDock(scroll, Dock.Left);
        DockPanel.SetDock(status, Dock.Bottom);
        var side = new Border
        {
            Child = scroll,
            [!Border.BackgroundProperty] = new DynamicResourceExtension(
                "SystemControlBackgroundChromeMediumLowBrush"
            ),
            [!Border.BorderBrushProperty] = new DynamicResourceExtension(
                "SystemControlForegroundBaseLowBrush"
            ),
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
        DockPanel.SetDock(side, Dock.Left);

        // Main pane: the default window background (preview + status bar).
        var main = new Border
        {
            Child = new DockPanel { Children = { status, view } },
            [!Border.BackgroundProperty] = new DynamicResourceExtension(
                "SystemControlBackgroundAltHighBrush"
            ),
        };

        Content = new DockPanel { Children = { side, main } };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Commit();
            Preview();
        };
        RenderRows();
        last = Snap();
        Schedule();
    }

    // Returns a unique icon name for an SVG path.
    static string SvgName(string path) => "svg" + (uint)path.GetHashCode() + "z";

    // Writes a copy of the SVG without light or background shapes (OpenSCAD ignores colour) and returns its path.
    static string CleanSvg(string path)
    {
        var file = Path.Combine(
            Directory
                .CreateDirectory(Path.Combine(Path.GetTempPath(), "signdesigner_svg"))
                .FullName,
            SvgName(path) + ".svg"
        );
        File.WriteAllText(
            file,
            Regex.Replace(
                File.ReadAllText(path),
                @"<(rect|path|circle|ellipse|polygon)\b[^>]*\bfill\s*[=:]\s*[""']{0,1}(none|white|transparent|#[0-9a-f]{3,6})\b[^>]*>",
                m =>
                {
                    var c = m.Groups[2].Value.TrimStart('#');
                    if (c.Length == 3)
                        c = string.Concat(c.Select(ch => "" + ch + ch));
                    if (
                        c.Length != 6
                        || (
                            Convert.ToInt32(c[..2], 16)
                            + Convert.ToInt32(c[2..4], 16)
                            + Convert.ToInt32(c[4..], 16)
                        ) / 3
                            > 128
                    )
                        return "";
                    return m.Value;
                },
                RegexOptions.IgnoreCase
            )
        );
        return file.Replace('\\', '/');
    }

    // Makes a button that runs an action when clicked.
    static Button Btn(string text, Action click, Thickness? margin = null)
    {
        var b = new Button { Content = text };
        if (margin != null)
            b.Margin = margin.Value;
        b.Click += (_, _) => click();
        return b;
    }

    // Makes a thin horizontal line used to separate sections of the side bar.
    static Border Divider() =>
        new()
        {
            Height = 1,
            Background = Brushes.Gray,
            Opacity = 0.4,
            Margin = new Thickness(0, 12),
        };

    // Makes a delete button docked to the right.
    static Button Del(Action click)
    {
        var b = Btn("\u2715", click);
        DockPanel.SetDock(b, Dock.Right);
        return b;
    }

    // Makes a menu item that runs an action when clicked.
    static MenuItem MI(string header, Action click)
    {
        var m = new MenuItem { Header = header };
        m.Click += (_, _) => click();
        return m;
    }

    // Moves the list entry at index a to index b.
    static void Move<T>(List<T> l, int a, int b)
    {
        var x = l[a];
        l.RemoveAt(a);
        l.Insert(b, x);
    }

    // Makes a drag handle that moves its item to wherever the pointer is released among the host's children.
    static Control Grip(Panel host, int from, Action<int, int> move)
    {
        var g = new TextBlock
        {
            Text = "\u2261",
            FontSize = 18,
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(g, Dock.Left);
        g.PointerPressed += (_, e) => e.Pointer.Capture(g);
        g.PointerReleased += (_, e) =>
        {
            e.Pointer.Capture(null);
            var y = e.GetPosition(host).Y;
            int to = host.Children.Count(c => c.Bounds.Center.Y < y);
            if (to > from)
                to--;
            if (to != from)
                move(from, to);
        };
        return g;
    }

    // Serialises the rows, alignment and dimension values into a JSON snapshot.
    string Snap() =>
        JsonSerializer.Serialize(
            new State(
                data,
                align.SelectedIndex,
                Fields.Select(f => nums[f.N].Text + "").ToArray(),
                fontBox.SelectedItem as string ?? DefaultFont,
                fontStyle.Text + ""
            ),
            Json
        );

    // Saves a new undo step if the state changed since the last snapshot.
    void Commit()
    {
        var s = Snap();
        if (s == last)
            return;
        undo.Push(last);
        redo.Clear();
        last = s;
    }

    // Applies the latest snapshot from one stack and pushes the current state onto the other (undo or redo).
    void Restore(Stack<string> from, Stack<string> to)
    {
        Commit();
        if (from.Count == 0)
            return;
        to.Push(last);
        last = from.Pop();
        var st = JsonSerializer.Deserialize<State>(last, Json);
        data.Clear();
        data.AddRange(st.Rows);
        align.SelectedIndex = st.Align;
        fontBox.SelectedItem = st.Font;
        fontStyle.Text = st.FontStyle;
        for (int i = 0; i < Fields.Length; i++)
            nums[Fields[i].N].Text = st.Nums[i];
        Changed();
    }

    // Redraws the row editor and schedules a preview update.
    void Changed()
    {
        RenderRows();
        Schedule();
    }

    // Restarts the preview delay timer.
    void Schedule()
    {
        timer.Stop();
        timer.Start();
    }

    // Rebuilds the row editor controls from the data.
    void RenderRows()
    {
        rowsPanel.Children.Clear();
        for (int r = 0; r < data.Count; r++)
        {
            var row = data[r];
            int ri = r;
            var itemsPanel = new StackPanel { Spacing = 4 };
            var card = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new DockPanel
                    {
                        Children =
                        {
                            Del(() =>
                            {
                                if (data.Count > 1)
                                {
                                    data.RemoveAt(ri);
                                    Changed();
                                }
                            }),
                            Grip(rowsPanel, ri, (a, b) =>
                            {
                                Move(data, a, b);
                                Changed();
                            }),
                            new TextBlock
                            {
                                Text = $"Row {r + 1}",
                                FontWeight = FontWeight.Bold,
                                VerticalAlignment = VerticalAlignment.Center,
                            },
                        },
                    },
                    itemsPanel,
                },
            };
            for (int n = 0; n < row.Count; n++)
            {
                var it = row[n];
                int ni = n;
                Control editor;
                if (it.Kind == "text")
                {
                    var tb = new TextBox { Text = it.Text, Watermark = "Text" };
                    tb.TextChanged += (_, _) =>
                    {
                        it.Text = tb.Text + "";
                        Schedule();
                    };
                    editor = tb;
                }
                else if (it.Kind == "icon")
                {
                    var cb = new ComboBox
                    {
                        ItemsSource = IconLabels,
                        SelectedIndex = it.Icon,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                    };
                    cb.SelectionChanged += (_, _) =>
                    {
                        it.Icon = cb.SelectedIndex;
                        Schedule();
                    };
                    editor = cb;
                }
                else
                {
                    var label = new TextBlock
                    {
                        Text = "Space",
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    if (it.Kind == "svg")
                        label.Text = "SVG: " + Path.GetFileName(it.Text);
                    editor = label;
                }
                itemsPanel.Children.Add(
                    new DockPanel
                    {
                        Children =
                        {
                            Grip(itemsPanel, ni, (a, b) =>
                            {
                                Move(row, a, b);
                                Changed();
                            }),
                            Del(() =>
                            {
                                row.Remove(it);
                                Changed();
                            }),
                            editor,
                        },
                    }
                );
            }
            Action<Item> add = item =>
            {
                row.Add(item);
                Changed();
            };
            var icons = new MenuItem { Header = "Icon" };
            for (int i = 0; i < Icons.Length; i++)
            {
                int k = i;
                icons.Items.Add(MI(IconLabels[i], () => add(new Item { Kind = "icon", Icon = k })));
            }
            icons.Items.Add(MI("Custom SVG...", async () =>
                {
                    var f = await StorageProvider.OpenFilePickerAsync(
                        new FilePickerOpenOptions
                        {
                            FileTypeFilter = new[]
                            {
                                new FilePickerFileType("SVG") { Patterns = new[] { "*.svg" } },
                            },
                        }
                    );
                    if (f.Count > 0 && f[0].TryGetLocalPath() is string p)
                        add(new Item { Kind = "svg", Text = p });
                }));
            var menu = new MenuFlyout();
            menu.Items.Add(MI("Text", () => add(new Item { Kind = "text" })));
            menu.Items.Add(icons);
            menu.Items.Add(MI("Space", () => add(new Item { Kind = "space" })));
            card.Children.Add(
                new Button
                {
                    Content = "+ Add item",
                    Flyout = menu,
                    Margin = new Thickness(0, 4, 0, 0),
                }
            );
            rowsPanel.Children.Add(card);
        }
    }

    static bool IsLimit(string name) => name.StartsWith("max_sign_");

    // True when the text means "no limit" (inf, infinity, empty).
    static bool IsInf(string t)
    {
        t = (t + "").Trim().ToLowerInvariant();
        return t == "" || t == "inf" || t == "infinity" || t == "\u221E";
    }

    // Reads a size limit from its box; infinity when blank, "inf" or not a valid number.
    double Limit(string name) =>
        !IsInf(nums[name].Text)
        && double.TryParse(nums[name].Text, NumberStyles.Float, Inv, out var v)
            ? v
            : double.PositiveInfinity;

    // Describes how the sign goes over the max length/width, or returns null when it fits.
    string LimitWarning(Mesh[] m)
    {
        var v = m.Where(x => x != null).SelectMany(x => x.V).ToList();
        if (v.Count == 0)
            return null;
        double w = v.Max(p => p.X) - v.Min(p => p.X);
        double h = v.Max(p => p.Y) - v.Min(p => p.Y);
        double maxLen = Limit("max_sign_len"),
            maxWid = Limit("max_sign_wid");
        var msgs = new List<string>();
        if (w > maxLen + 0.01)
            msgs.Add(
                $"The sign is {w:F1} mm long, over the max length of {maxLen:G} mm (try turning text wrap on in the settings tab)."
            );
        if (h > maxWid + 0.01)
            msgs.Add(
                $"The sign is {h:F1} mm wide, over the max width of {maxWid:G} mm (you may need to make this into 2 signs)."
            );
        return msgs.Count == 0 ? null : string.Join("\n", msgs);
    }
 
    // Shows a yes/no dialog and returns true when the person chooses to continue.
    async Task<bool> Confirm(string title, string message, string yesText)
    {
        var ok = false;
        var dlg = new Window
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height, 
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var yes = new Button { Content = yesText };
        var no = new Button { Content = "Cancel" };
        yes.Click += (_, _) =>
        {
            ok = true;
            dlg.Close();
        };
        no.Click += (_, _) => dlg.Close();
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { no, yes },
                },
            },
        };
        await dlg.ShowDialog(this);
        return ok;
    }

    // Rebuilds the OpenSCAD meshes and redraws the preview, cancelling any build still running.
    async void Preview()
    {
        if (cts != null)
            cts.Cancel();
        cts = new CancellationTokenSource();
        var ct = cts.Token;
        status.Text = "Updating preview...";
        try
        {
            var m = await Build(ct);
            if (ct.IsCancellationRequested)
                return;
            view.M = m;
            view.InvalidateVisual();
            var v = m.Where(x => x != null).SelectMany(x => x.V).ToList();
            if (v.Count == 0)
                status.Text = "Nothing to preview.";
            else
            {
                status.Text =
                    $"{v.Max(p => p.X) - v.Min(p => p.X):F1} x {v.Max(p => p.Y) - v.Min(p => p.Y):F1} x {v.Max(p => p.Z) - v.Min(p => p.Z):F1} mm";
                var warn = LimitWarning(m);
                if (warn != null)
                    status.Text += "\n\u26A0 " + warn;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
                status.Text = e.Message;
        }
    }

    // Rebuilds the meshes, warns if the sign is over the max length/width, asks for a file name and saves a 3MF.
    async void Export()
    {
        status.Text = "Building...";
        Mesh[] m;
        try
        {
            m = await Build(CancellationToken.None);
            if (m[0] == null && m[1] == null)
                throw new Exception("Nothing to export.");
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
            return;
        }
        var warn = LimitWarning(m);
        if (
            warn != null
            && !await Confirm(
                "Sign is over the size limit",
                warn + "\n\nDo you want to export it anyway?",
                "Export anyway"
            )
        )
        {
            status.Text = "Export cancelled.";
            return;
        }
        var file = await StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                SuggestedFileName = "MySign.3mf",
                DefaultExtension = "3mf",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("3MF") { Patterns = new[] { "*.3mf" } },
                },
            }
        );
        if (file == null)
        {
            status.Text = "Export cancelled.";
            return;
        }
        try
        {
            Write3mf(m, file.TryGetLocalPath());
            status.Text = "Exported " + file.TryGetLocalPath();
        }
        catch (Exception e)
        {
            status.Text = "Export failed: " + e.Message;
        }
    }

    // Converts the UI state into OpenSCAD -D arguments, throwing on invalid numbers.
    List<string> Defines()
    {
        var d = new List<string>();

        // Adds one -D argument.
        void D(string n, string v)
        {
            d.Add("-D");
            d.Add($"{n}={v}");
        }

        // Serialises a value as JSON for OpenSCAD.
        string J(object o) => JsonSerializer.Serialize(o, Json);
        var en = new List<string>();
        var rowList = new List<string>();
        foreach (var row in data)
        {
            var toks = new List<string>();
            foreach (var it in row)
                if (it.Kind == "icon")
                    toks.Add(Icons[it.Icon]);
                else if (it.Kind == "svg")
                    toks.Add(SvgName(it.Text));
                else if (it.Kind == "space")
                    toks.Add("space");
                else if (it.Text.Trim() != "")
                {
                    en.Add(it.Text.Trim());
                    toks.Add("text" + en.Count);
                }
            if (toks.Count > 0)
                rowList.Add(string.Join(' ', toks));
        }
        D("language_mode", J("english_only"));
        var family = fontBox.SelectedItem as string ?? DefaultFont;
        var style = (fontStyle.Text + "").Trim();
        D("text_font", J(style == "" ? family : $"{family}:style={style}"));
        D("row_align", J((string)align.SelectedItem));
        D("wrap_text", wrap.IsChecked == true ? "true" : "false");
        for (int i = 0; i < 4; i++)
        {
            var name = "english_text";
            if (i > 0)
                name += "_" + (i + 1);
            var text = "";
            if (i < en.Count)
                text = en[i];
            D(name, J(text));
        }
        D("extra_english_texts", J(en.Skip(4).ToArray()));
        D("extra_maori_texts", J(en.Skip(4).Select(_ => "").ToArray()));
        for (int i = 1; i <= 8; i++)
            D($"row_{i}", J(""));
        D("extra_rows", J(rowList.ToArray()));
        foreach (var f in Fields)
        {
            if (IsLimit(f.N) && IsInf(nums[f.N].Text))
                continue; // no limit: leave the .scad default (effectively infinite)
            if (!double.TryParse(nums[f.N].Text, NumberStyles.Float, Inv, out var n))
                throw new Exception($"{f.L}: enter a valid number.");
            if (n < f.Min)
                throw new Exception($"{f.L}: must be at least {f.Min}.");

            D(f.N, n.ToString("G", Inv));
            if (f.N == "text_raise_height")
                D("icon_t", n.ToString("G", Inv));


            // D(f.N, n.ToString("G", Inv));
            // if (f.N == "text_height")
            //     D("icon_t", n.ToString("G", Inv));
        }
        return d;
    }

    // Runs OpenSCAD for the plate and the raised details and returns both meshes (null when empty).
    async Task<Mesh[]> Build(CancellationToken ct)
    {
        if (Exe == null)
            throw new Exception(
                "OpenSCAD not found. Install it or set the OPENSCAD_PATH environment variable."
            );
        if (!File.Exists(ScadFile))
            throw new Exception("Missing " + ScadFile);
        var src = File.ReadAllText(ScadFile);
        var m = Marker.Match(src);
        if (!m.Success)
            throw new Exception("Export marker not found in SCAD file.");
        var shared = src[..m.Index];
        var svgs = data.SelectMany(r => r)
            .Where(i => i.Kind == "svg")
            .Select(i => i.Text)
            .Distinct()
            .ToList();
        const string Unknown = "else echo(str(\"ERROR: unknown item";
        shared = shared.Replace(
            Unknown,
            string.Concat(
                svgs.Select(p =>
                    $"else if (name == \"{SvgName(p)}\") import({JsonSerializer.Serialize(CleanSvg(p), Json)}); "
                )
            ) + Unknown
        );
        var defs = Defines();
        var missing = Icons.Concat(svgs.Select(SvgName)).Where(n => !bb.ContainsKey(n)).ToList();
        if (missing.Count > 0)
            foreach (var kv in await Measure(shared, missing))
                bb[kv.Key] = kv.Value;
        defs.Add("-D");
        defs.Add(
            "icon_bbox="
                + JsonSerializer.Serialize(
                    bb.Select(kv =>
                        new object[] { kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3] }
                    )
                )
        );
        var tmp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var jobs = new[] { BaseGeo, DetailGeo }.Select(
                async (string geo, int i) =>
                {
                    var scad = Path.Combine(tmp, i + ".scad");
                    var stl = Path.Combine(tmp, i + ".stl");
                    File.WriteAllText(scad, shared + "\n" + geo + "\n");
                    var (code, log) = await Run(new[] { "-o", stl }.Concat(defs).Append(scad), ct);
                    if (File.Exists(stl))
                        return ReadStl(stl);
                    if (code != 0 && !log.Contains("empty", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("OpenSCAD failed: " + log.Trim().Split('\n').Last());
                    return null;
                }
            );
            return await Task.WhenAll(jobs);
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    // Measures the outline of each named icon so the SCAD file can scale it.
    async Task<Dictionary<string, float[]>> Measure(string shared, List<string> names)
    {
        var result = new Dictionary<string, float[]>();
        var tmp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await Task.WhenAll(
                names.Select(async n =>
                {
                    var scad = Path.Combine(tmp, n + ".scad");
                    var stl = Path.Combine(tmp, n + ".stl");
                    File.WriteAllText(scad, shared + $"\nlinear_extrude(1) icon_2d(\"{n}\");\n");
                    await Run(new[] { "-o", stl, scad }, CancellationToken.None);
                    Mesh mesh = null;
                    if (File.Exists(stl))
                        mesh = ReadStl(stl);
                    if (mesh != null)
                        lock (result)
                            result[n] = new[]
                            {
                                mesh.V.Min(v => v.X),
                                mesh.V.Min(v => v.Y),
                                mesh.V.Max(v => v.X),
                                mesh.V.Max(v => v.Y),
                            };
                })
            );
            return result;
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    // Runs OpenSCAD with the given arguments and returns its exit code and output.
    static async Task<(int, string)> Run(IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = ScadDir,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        psi.Environment["OPENSCADPATH"] = ScadDir;
        var fonts = Path.Combine(ScadDir, "fonts");
        if (Directory.Exists(fonts))
            psi.Environment["OPENSCAD_FONT_PATH"] = fonts;
        using var p = Process.Start(psi);
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        try
        {
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                p.Kill(true);
            }
            catch { }
            throw;
        }
        return (p.ExitCode, await e + await o);
    }

    // Finds the OpenSCAD executable from OPENSCAD_PATH, PATH, Program Files or /Applications.
    static string FindExe()
    {
        var env = Environment.GetEnvironmentVariable("OPENSCAD_PATH");
        if (File.Exists(env))
            return env;
        var dirs = (Environment.GetEnvironmentVariable("PATH") + "")
            .Split(Path.PathSeparator)
            .ToList();
        foreach (
            var pf in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            }
        )
            if (Directory.Exists(pf))
                dirs.AddRange(Directory.GetDirectories(pf, "OpenSCAD*"));
        if (Directory.Exists("/Applications"))
            dirs.AddRange(
                Directory
                    .GetDirectories("/Applications", "OpenSCAD*.app")
                    .Select(a => a + "/Contents/MacOS")
            );
        var names = new[] { "openscad.com", "openscad.exe", "openscad", "OpenSCAD" };
        return dirs.Where(Directory.Exists)
            .SelectMany(d => names.Select(n => Path.Combine(d, n)))
            .FirstOrDefault(File.Exists);
    }

    // Reads a binary or ASCII STL into merged vertices and triangle indices (null when empty).
    static Mesh ReadStl(string path)
    {
        var b = File.ReadAllBytes(path);
        var pts = new List<(float, float, float)>();
        if (b.Length >= 84 && 84L + BitConverter.ToUInt32(b, 80) * 50L == b.Length)
        {
            for (int o = 84; o < b.Length; o += 50)
            for (int k = 0; k < 3; k++)
                pts.Add(
                    (
                        BitConverter.ToSingle(b, o + 12 + k * 12),
                        BitConverter.ToSingle(b, o + 16 + k * 12),
                        BitConverter.ToSingle(b, o + 20 + k * 12)
                    )
                );
        }
        else
            foreach (var l in Encoding.UTF8.GetString(b).Split('\n'))
            {
                var p = l.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                );
                if (p.Length == 4 && p[0] == "vertex")
                    pts.Add(
                        (float.Parse(p[1], Inv), float.Parse(p[2], Inv), float.Parse(p[3], Inv))
                    );
            }
        if (pts.Count == 0)
            return null;
        var index = new Dictionary<(float, float, float), int>();
        var verts = new List<(float X, float Y, float Z)>();
        var ids = pts.Select(p =>
            {
                if (!index.TryGetValue(p, out var i))
                {
                    i = verts.Count;
                    index[p] = i;
                    verts.Add(p);
                }
                return i;
            })
            .ToList();
        var tris = new List<int>();
        for (int k = 0; k + 2 < ids.Count; k += 3)
            if (ids[k] != ids[k + 1] && ids[k + 1] != ids[k + 2] && ids[k] != ids[k + 2])
                tris.AddRange(ids.GetRange(k, 3));
        if (tris.Count == 0)
            return null;
        return new Mesh(verts, tris);
    }

    // Writes the plate and details meshes to a 3MF file as two separate objects.
    static void Write3mf(Mesh[] meshes, string path)
    {
        // Formats a float for XML.
        static string F(float f) => f.ToString("R", Inv);
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);

        // Adds a text file to the zip archive.
        void W(string name, string text)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            w.Write(text);
        }
        W(
            "[Content_Types].xml",
            "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>"
                + "<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>"
                + "<Default Extension='model' ContentType='application/vnd.ms-package.3dmanufacturing-3dmodel+xml'/></Types>"
        );
        W(
            "_rels/.rels",
            "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"
                + "<Relationship Target='/3D/3dmodel.model' Id='rel0' Type='http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel'/></Relationships>"
        );
        var names = new[] { "Backing panel", "Raised details" };
        var sb = new StringBuilder(
            "<model unit='millimeter' xml:lang='en-US' xmlns='http://schemas.microsoft.com/3dmanufacturing/core/2015/02'><resources>"
        );
        for (int i = 0; i < 2; i++)
        {
            if (meshes[i] == null)
                continue;
            sb.Append($"<object id='{i + 1}' name='{names[i]}' type='model'><mesh><vertices>");
            foreach (var v in meshes[i].V)
                sb.Append($"<vertex x='{F(v.X)}' y='{F(v.Y)}' z='{F(v.Z)}'/>");
            sb.Append("</vertices><triangles>");
            for (int k = 0; k < meshes[i].T.Count; k += 3)
                sb.Append(
                    $"<triangle v1='{meshes[i].T[k]}' v2='{meshes[i].T[k + 1]}' v3='{meshes[i].T[k + 2]}'/>"
                );
            sb.Append("</triangles></mesh></object>");
        }
        sb.Append("</resources><build>");
        for (int i = 0; i < 2; i++)
            if (meshes[i] != null)
                sb.Append($"<item objectid='{i + 1}'/>");
        sb.Append("</build></model>");
        W("3D/3dmodel.model", sb.ToString());
    }
}

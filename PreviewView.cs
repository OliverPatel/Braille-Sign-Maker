using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using V3 = System.Numerics.Vector3;

// Interactive 3D preview. A small software renderer so the raised
// text, icons and braille dots sit correctly on the plate from any angle.
// This file is very math-heavy and not very readable, since it uses a lot 
// of math and coordinate variables, Sorry to anyone who adds to this file.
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
    const float DefaultYaw = -MathF.PI / 2;
    const float StraightDownPitch = MathF.PI / 2 - 0.002f; // the default view, and the steepest the camera can tilt
    static readonly V3 KeyLight = V3.Normalize(new V3(-0.45f, -0.55f, 0.75f));
    static readonly float[][] BaseColor =
    {
        new float[] { 46, 60, 84 }, // backing panel
        new float[] { 245, 245, 245 }, // raised details
    };

    // mesh data (merged plate + details) 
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
    float gridMinX, gridMaxX, gridMinY, gridMaxY, gridTopZ; // plate bounds + top surface height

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

    // camera 
    float yaw = DefaultYaw,
        pitch = StraightDownPitch,
        dist = 100;
    V3 target;
    bool fitPending = true,
        userMoved;

    // interaction 
    bool interacting;
    bool isOrbiting; // true: dragging orbits the camera, false: dragging pans it
    Point lastPos;

    // render buffers 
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
    FormattedText hint;

    // The meshes to show: [0] backing panel, [1] raised details
    public Mesh[] Meshes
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
                nv += m.Vertices.Count;
                nt += m.TriangleIndices.Count / 3;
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
        int vo = 0,
            to = 0;
        for (int mi = 0; mi < meshes.Length; mi++)
        {
            var m = meshes[mi];
            if (m == null)
                continue;
            for (int i = 0; i < m.Vertices.Count; i++)
            {
                var v = m.Vertices[i];
                vx[vo + i] = v.X;
                vy[vo + i] = v.Y;
                vz[vo + i] = v.Z;
            }
            for (int k = 0; k + 2 < m.TriangleIndices.Count; k += 3)
            {
                int a = m.TriangleIndices[k] + vo,
                    b = m.TriangleIndices[k + 1] + vo,
                    c = m.TriangleIndices[k + 2] + vo;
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
            vo += m.Vertices.Count;
        }
        var bounds = Bounds3D.Of(meshes).Value;
        center = new V3(
            (bounds.MinX + bounds.MaxX) / 2,
            (bounds.MinY + bounds.MaxY) / 2,
            (bounds.MinZ + bounds.MaxZ) / 2
        );
        radius = MathF.Max(
            0.5f * MathF.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ),
            1f
        );
        // Grid bounds come from the backing plate (mesh 0) when present.
        var plate = meshes[0] ?? meshes.First(m => m != null);
        var plateBounds = Bounds3D.Of(new[] { plate }).Value;
        gridMinX = plateBounds.MinX;
        gridMaxX = plateBounds.MaxX;
        gridMinY = plateBounds.MinY;
        gridMaxY = plateBounds.MaxY;
        gridTopZ = plateBounds.MaxZ;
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
        var dir = new V3(cp * MathF.Cos(yaw), cp * MathF.Sin(yaw), sp); // target to camera direction
        eye = target + dir * dist;
        f = -dir;
        r = V3.Normalize(V3.Cross(f, V3.UnitZ));
        u = V3.Cross(r, f);
    }

    // Goes back to the original straight-down view and re-frames the sign.
    void ResetView()
    {
        yaw = DefaultYaw;
        pitch = StraightDownPitch;
        userMoved = false;
        fitPending = true;
        InvalidateVisual();
    }

    // Mouse/touch interaction: orbit, pan, zoom, reset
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
        isOrbiting = p.Properties.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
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
        if (isOrbiting)
        {
            yaw -= dx * 0.008f;
            pitch = Math.Clamp(pitch + dy * 0.008f, -StraightDownPitch, StraightDownPitch);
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

    // Draws the 3D view (cached until the camera, size or mesh changes) 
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
        if (bmp == null || key != lastKey)
        {
            Rasterize(w, h);
            lastKey = key;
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
            var d = new V3(x, y, gridTopZ) - eye;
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

        float w = gridMaxX - gridMinX,
            h = gridMaxY - gridMinY;

        // Pick a nice spacing so there are roughly 10-25 lines across the longest side.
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
            Line(gridMinX + x, gridMinY, gridMinX + x, gridMaxY, minor);
            if (x > 0)
                Label(x.ToString("0.##", CultureInfo.InvariantCulture), gridMinX + x, gridMinY, 0, 12);
        }
        // Horizontal lines (Y positions), labelled along the left edge.
        for (float y = 0; y < h - 0.001f; y += step)
        {
            Line(gridMinX, gridMinY + y, gridMaxX, gridMinY + y, minor);
            if (y > 0)
                Label(y.ToString("0.##", CultureInfo.InvariantCulture), gridMinX, gridMinY + y, -14, 0);
        }

        // Outline marking the real sign size.
        Line(gridMinX, gridMinY, gridMaxX, gridMinY, edge);
        Line(gridMaxX, gridMinY, gridMaxX, gridMaxY, edge);
        Line(gridMaxX, gridMaxY, gridMinX, gridMaxY, edge);
        Line(gridMinX, gridMaxY, gridMinX, gridMinY, edge);

        Label(
            $"{w.ToString("0.#", CultureInfo.InvariantCulture)} mm",
            (gridMinX + gridMaxX) / 2, gridMaxY, 0, -12
        );
        Label(
            $"{h.ToString("0.#", CultureInfo.InvariantCulture)} mm",
            gridMaxX, (gridMinY + gridMaxY) / 2, 28, 0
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

            // Flat shading fixed key light and fill light. The fill light is opposite the camera
            float key = MathF.Max(0, tnx[t] * KeyLight.X + tny[t] * KeyLight.Y + tnz[t] * KeyLight.Z);
            float fill = MathF.Max(0, -(tnx[t] * f.X + tny[t] * f.Y + tnz[t] * f.Z));
            float shade = MathF.Min(1f, 0.30f + 0.55f * key + 0.22f * fill);
            var bc = BaseColor[mat];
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

        // Rasterize in horizontal bands in parallel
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

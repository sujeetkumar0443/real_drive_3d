# PROMPT_59 step 3: covers the real names in the city pictures. Reads the untouched originals from -Source (a copy of "Mega City Environment") and writes the changed pictures to -Out with the same folders, names, sizes and pixel formats.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Drawing.Text; using System.IO; using System.Runtime.InteropServices;
public class Pic {
  public Bitmap b, orig; PixelFormat fmt; Random rnd = new Random(59);
  public Pic(string path) { using (var i = new Bitmap(path)) { fmt = i.PixelFormat; b = Copy(i); orig = Copy(i); } }
  static Bitmap Copy(Image i) { var c = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppArgb); c.SetResolution(96, 96); using (var g = Graphics.FromImage(c)) { g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(i, new Rectangle(0, 0, i.Width, i.Height), new Rectangle(0, 0, i.Width, i.Height), GraphicsUnit.Pixel); } return c; }
  public void Save(string path) { Directory.CreateDirectory(Path.GetDirectoryName(path)); if (fmt == PixelFormat.Format32bppArgb) b.Save(path, ImageFormat.Png); else using (var c = b.Clone(new Rectangle(0, 0, b.Width, b.Height), PixelFormat.Format24bppRgb)) c.Save(path, ImageFormat.Png); }
  static int[] Get(Bitmap b) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var a = new int[b.Width * b.Height]; Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d); return a; }
  void Put(int[] a) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(a, 0, d.Scan0, a.Length); b.UnlockBits(d); }
  static int C(int v, int s) { return (v >> s) & 255; }
  static int Clamp(double v) { return v < 0 ? 0 : v > 255 ? 255 : (int)(v + 0.5); }
  static int Mix(int p, int q, double t) { return (int)((uint)(p & unchecked((int)0xff000000))) | Clamp(C(p, 16) * (1 - t) + C(q, 16) * t) << 16 | Clamp(C(p, 8) * (1 - t) + C(q, 8) * t) << 8 | Clamp(C(p, 0) * (1 - t) + C(q, 0) * t); }
  /// covers x0..x1,y0..y1 tile by tile with the best fitting piece of the area sx0..sx1,sy0..sy1 (soft edges)
  public void Clone(int x0, int y0, int x1, int y1, int tw, int th, int sx0, int sy0, int sx1, int sy1) {
    var a = Get(b); int W = b.Width; const int F = 4;
    for (int ty = y0; ty < y1; ty += th) for (int tx = x0; tx < x1; tx += tw) {
      int w = Math.Min(tw, x1 - tx), h = Math.Min(th, y1 - ty), L = tx - F, T = ty - F, R = tx + w + F, B = ty + h + F; double best = double.MaxValue; int bx = sx0 + F, by = sy0 + F;
      for (int sy = sy0; sy + (B - T) <= sy1 + 1; sy++) for (int sx = sx0; sx + (R - L) <= sx1 + 1; sx++) {
        double e = 0; for (int y = T; y < B && e < best; y += 2) for (int x = L; x < R; x++) { bool edge = x < tx || y < ty || y >= ty + h || (x >= tx + w && tx + w >= x1); if (!edge) continue; int p = a[y * W + x], q = a[(sy + y - T) * W + sx + x - L]; int d0 = C(p, 16) - C(q, 16), d1 = C(p, 8) - C(q, 8), d2 = C(p, 0) - C(q, 0); e += d0 * d0 + d1 * d1 + d2 * d2; }
        if (e < best) { best = e; bx = sx + F; by = sy + F; } }
      var src = (int[])a.Clone();
      for (int y = T; y < B; y++) for (int x = L; x < R; x++) { int dx = Math.Min(x - L + 1, R - x), dy = Math.Min(y - T + 1, B - y); double t = Math.Min(1.0, Math.Min(dx, dy) / (double)(F + 1)); a[y * W + x] = Mix(src[y * W + x], src[(by + y - ty) * W + bx + x - tx], t); }
    } Put(a); }
  /// every row runs from the colour left of the rectangle to the colour right of it, with a little grain
  public void HFill(int x0, int y0, int x1, int y1, double grain) {
    var a = Get(b); int W = b.Width; for (int y = y0; y < y1; y++) { double[] l = new double[3], r = new double[3]; for (int k = 0; k < 3; k++) { int s = 16 - 8 * k; for (int i = 1; i <= 4; i++) { l[k] += C(a[y * W + Math.Max(0, x0 - i)], s) / 4.0; r[k] += C(a[y * W + Math.Min(W - 1, x1 - 1 + i)], s) / 4.0; } }
      for (int x = x0; x < x1; x++) { double t = (x - x0 + 0.5) / (x1 - x0), n = (rnd.NextDouble() - 0.5) * grain; a[y * W + x] = (a[y * W + x] & unchecked((int)0xff000000)) | Clamp(l[0] + (r[0] - l[0]) * t + n) << 16 | Clamp(l[1] + (r[1] - l[1]) * t + n) << 8 | Clamp(l[2] + (r[2] - l[2]) * t + n); } } Put(a); }
  public void Grain(int x0, int y0, int x1, int y1, double grain) { var a = Get(b); int W = b.Width; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { double n = (rnd.NextDouble() - 0.5) * grain; int p = a[y * W + x]; a[y * W + x] = (p & unchecked((int)0xff000000)) | Clamp(C(p, 16) + n) << 16 | Clamp(C(p, 8) + n) << 8 | Clamp(C(p, 0) + n); } Put(a); }
  static Color Col(string s) { return ColorTranslator.FromHtml(s); }
  static Color Dim(Color c, double k) { return Color.FromArgb(c.A, Clamp(c.R * k), Clamp(c.G * k), Clamp(c.B * k)); }
  Graphics G() { var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; return g; }
  /// a flat painted surface with a soft light fall-off from top to bottom
  public void Panel(int x0, int y0, int x1, int y1, string colour, double top, double bottom) { using (var g = G()) { g.SmoothingMode = SmoothingMode.None; var r = new Rectangle(x0, y0, x1 - x0, y1 - y0); using (var br = new LinearGradientBrush(new Rectangle(x0, y0 - 1, x1 - x0, y1 - y0 + 2), Dim(Col(colour), top), Dim(Col(colour), bottom), 90f)) g.FillRectangle(br, r); } }
  /// text that fills the rectangle (keeps its shape; at most the height). angle: 0 or 90 (reads from top to bottom)
  public void Text(string s, string font, bool bold, bool italic, int x0, int y0, int x1, int y1, string colour, int angle, string shadow) {
    using (var g = G()) using (var p = new GraphicsPath()) using (var f = new FontFamily(font)) { p.AddString(s, f, (int)((bold ? FontStyle.Bold : 0) | (italic ? FontStyle.Italic : 0)), 100f, PointF.Empty, StringFormat.GenericTypographic); if (angle != 0) using (var t = new Matrix()) { t.Rotate(angle); p.Transform(t); }
      var r = p.GetBounds(); float k = Math.Min((x1 - x0) / r.Width, (y1 - y0) / r.Height); using (var m = new Matrix()) { m.Translate((x0 + x1) / 2f, (y0 + y1) / 2f); m.Scale(k, k); m.Translate(-(r.X + r.Width / 2), -(r.Y + r.Height / 2)); p.Transform(m); }
      if (shadow != null) { float o = Math.Max(1f, (y1 - y0) * 0.04f); g.TranslateTransform(o, o); using (var br = new SolidBrush(Col(shadow))) g.FillPath(br, p); g.ResetTransform(); } using (var br = new SolidBrush(Col(colour))) g.FillPath(br, p); } }
  public void Line(string colour, float width, params float[] xy) { using (var g = G()) using (var pen = new Pen(Col(colour), width) { LineJoin = LineJoin.Round }) { var p = new PointF[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new PointF(xy[2 * i], xy[2 * i + 1]); g.DrawLines(pen, p); } }
  public void Poly(string colour, params float[] xy) { using (var g = G()) using (var br = new SolidBrush(Col(colour))) { var p = new PointF[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new PointF(xy[2 * i], xy[2 * i + 1]); g.FillPolygon(br, p); } }
  public void Disc(string colour, float x, float y, float r) { using (var g = G()) using (var br = new SolidBrush(Col(colour))) g.FillEllipse(br, x - r, y - r, 2 * r, 2 * r); }
  /// a plain fuel pump, no logo
  public void PumpIcon(float x, float y, float h, string colour, string window) { float w = h * 0.55f; Poly(colour, x, y, x + w, y, x + w, y + h, x, y + h); Poly(colour, x - h * .06f, y + h * .92f, x + w + h * .06f, y + h * .92f, x + w + h * .06f, y + h, x - h * .06f, y + h); Poly(window, x + w * .18f, y + h * .12f, x + w * .82f, y + h * .12f, x + w * .82f, y + h * .4f, x + w * .18f, y + h * .4f); Line(colour, h * .07f, x + w, y + h * .5f, x + w * 1.25f, y + h * .5f, x + w * 1.25f, y + h * .8f, x + w * 1.5f, y + h * .8f, x + w * 1.5f, y + h * .25f, x + w * 1.22f, y + h * .06f); }
  /// dark shop window: glass with a soft diagonal reflection, thin frame and `panes` parts
  public void Glass(int x0, int y0, int x1, int y1, int panes) {
    var a = Get(b); int W = b.Width; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { double u = (x - x0) / (double)(x1 - x0), v = (y - y0) / (double)(y1 - y0), d = u + v * 0.55; double s = 0.55 * Math.Exp(-Math.Pow((d - 0.55) / 0.13, 2)) + 0.3 * Math.Exp(-Math.Pow((d - 0.92) / 0.05, 2)) + 0.25 * Math.Exp(-Math.Pow((d - 1.2) / 0.1, 2)), sky = Math.Pow(1 - v, 2) * 0.55, k = 1 + (rnd.NextDouble() - 0.5) * 0.05; s *= 1 - 0.55 * v;
      a[y * W + x] = unchecked((int)0xff000000) | Clamp((22 + 52 * s + 34 * sky) * k) << 16 | Clamp((31 + 62 * s + 46 * sky) * k) << 8 | Clamp((41 + 72 * s + 58 * sky) * k); } Put(a);
    Panel(x0, y0, x1, y0 + 3, "#15181C", 1, 1); Panel(x0, y1 - 4, x1, y1, "#23272C", 1, 1); for (int i = 0; i <= panes; i++) { int x = x0 + (x1 - x0 - 3) * i / panes; Panel(x, y0, x + 3, y1, "#1B1F24", 1.2, .9); } }
  static double Mean(Bitmap m, Rectangle r) { double s = 0; int n = 0; for (int y = r.Top; y < r.Bottom; y += Math.Max(1, r.Height / 60)) for (int x = r.Left; x < r.Right; x += Math.Max(1, r.Width / 60)) { var c = m.GetPixel(Math.Min(m.Width - 1, x), Math.Min(m.Height - 1, y)); s += c.R + c.G + c.B; n++; } return s / n; }
  /// this picture is the night version of `day`: takes the repainted area over, as bright as the area was at night before (gain < 0) or with a given gain
  public void FromDay(Pic day, int x0, int y0, int x1, int y1, double gain) {
    double kx = b.Width / (double)day.b.Width, ky = b.Height / (double)day.b.Height; var d = Rectangle.FromLTRB((int)Math.Floor(x0 * kx), (int)Math.Floor(y0 * ky), (int)Math.Ceiling(x1 * kx), (int)Math.Ceiling(y1 * ky)); var s = Rectangle.FromLTRB(x0, y0, x1, y1);
    if (gain < 0) gain = Math.Min(1.0, Mean(orig, d) / Math.Max(1, Mean(day.orig, s)));
    using (var g = G()) using (var ia = new ImageAttributes()) { g.PixelOffsetMode = PixelOffsetMode.Half; var m = new ColorMatrix(); m.Matrix00 = m.Matrix11 = m.Matrix22 = (float)gain; ia.SetColorMatrix(m); ia.SetWrapMode(WrapMode.TileFlipXY); g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(day.b, d, s.X, s.Y, s.Width, s.Height, GraphicsUnit.Pixel, ia); } Console.WriteLine("  night area " + d + " gain " + gain.ToString("0.00")); }
}
'@
function Open([string]$f) { New-Object Pic (Join-Path $Source $f) }
function Store($p, [string]$f) { $p.Save((Join-Path $Out $f)); "written $f" }
$sky = 'Models\SkyScrappers\'; $tex = 'Textures\'; $em = 'Textures\Emmiosions_Tex\'

# ---- towers: the louvres continue where the letters were (the night versions have no letters)
$p = Open "${sky}Building08_D.png"; $p.Clone(264, 42, 564, 112, 75, 70, 6, 34, 238, 120); Store $p "${sky}Building08_D.png"
$p = Open "${sky}Building10_D.png"; $p.Clone(300, 44, 632, 120, 83, 76, 8, 36, 264, 130); Store $p "${sky}Building10_D.png"

# ---- Houses (1024)
$p = Open "${tex}Houses.png"
$p.Panel(599, 65, 677, 84, '#D9D3C4', 1.02, .92); $p.Grain(599, 65, 677, 84, 14); $p.Text('COLD DRINKS', 'Georgia', $true, $false, 603, 69, 674, 80, '#A32A2A', 0, $null)
$p.Panel(514, 118, 565, 167, '#D9D6CC', 1, .93); $p.Panel(518, 122, 561, 163, '#8E1F2B', 1.05, .9); $p.Panel(514, 135, 565, 151, '#1F2C52', 1.1, .95); $p.Grain(514, 118, 565, 167, 12); $p.Text('GARAGE', 'Arial', $true, $false, 517, 138, 562, 148, '#E8E4D8', 0, $null)
$p.Clone(720, 280, 756, 307, 36, 27, 692, 252, 790, 284); $p.Clone(300, 422, 328, 438, 28, 16, 296, 436, 336, 474); $p.Clone(343, 422, 371, 438, 28, 16, 338, 436, 380, 474)
Store $p "${tex}Houses.png"

# ---- Market (2048) with two night versions
$p = Open "${tex}Market_Texture.png"
$p.Clone(88, 540, 158, 630, 70, 90, 160, 530, 242, 640)
$p.Panel(1423, 1514, 2036, 1588, '#CCBE22', 1.02, .97); $p.Text('TV', 'Arial', $true, $false, 1460, 1530, 1560, 1572, '#2A2A24', 0, $null); $p.Text('ELECTRONICS', 'Arial', $true, $false, 1610, 1528, 1850, 1574, '#B3201F', 0, $null); $p.Text('AUDIO', 'Arial', $true, $false, 1890, 1530, 2010, 1572, '#2A2A24', 0, $null)
$p.Panel(1647, 1606, 1873, 1696, '#F5D90D', 1, .97); $p.Text('TV & AUDIO', 'Arial', $true, $false, 1665, 1628, 1855, 1674, '#1E1E1C', 0, $null)
$cols = @(1417, 1452), @(1460, 1495), @(1503, 1538), @(1547, 1582); $rows = @(1688, 1746), @(1758, 1816), @(1830, 1890), @(1903, 1961)
foreach ($rc in @(0, 1), @(0, 3), @(1, 0), @(1, 2), @(2, 1), @(2, 3), @(3, 0), @(3, 2)) { $r = $rows[$rc[0]]; $c = $cols[$rc[1]]; $p.Panel($c[0], $r[0], $c[1], $r[1], '#F0D312', 1, .96); $p.Text('SALE', 'Arial', $true, $true, $c[0] + 3, $r[0] + 18, $c[1] - 3, $r[1] - 18, '#C0281F', 0, $null) }
$p.Panel(1766, 1751, 1824, 1842, '#F2D510', 1, .97); $p.Text('SALE', 'Arial', $true, $true, 1771, 1775, 1819, 1818, '#C0281F', 0, $null)
$p.Panel(1631, 1850, 1691, 2030, '#F2D510', 1, .97); $p.Text('OPEN', 'Arial', $true, $false, 1637, 1880, 1685, 1905, '#C0281F', 0, $null); $p.Text('7 DAYS', 'Arial', $true, $false, 1637, 1925, 1685, 1950, '#C0281F', 0, $null)
$bars = @(1883, 1905, '#17603F'), @(1909, 1927, '#E0662A'), @(1934, 1952, '#C2242F'), @(1958, 1976, '#E8B91C'), @(1982, 2001, '#C2242F'), @(2007, 2027, '#1F5FB4'); foreach ($q in $bars) { $p.Panel(979, $q[0], 1020, $q[1], $q[2], 1.05, .92) }
Store $p "${tex}Market_Texture.png"
$n = Open "${em}Market_Texture_Emmision.png"; $n.FromDay($p, 1423, 1514, 2036, 1588, -1); $n.FromDay($p, 1415, 1686, 1584, 1963, -1); $n.FromDay($p, 1764, 1748, 1826, 1844, -1); $n.FromDay($p, 1630, 1848, 1692, 2032, -1); $n.FromDay($p, 979, 1882, 1020, 2028, -1); Store $n "${em}Market_Texture_Emmision.png"
$n = Open "${em}Market_Emission.png"; $n.Panel(20, 132, 42, 160, '#000000', 1, 1); $n.FromDay($p, 1647, 1606, 1873, 1696, -1); $n.FromDay($p, 979, 1882, 1020, 2028, -1); Store $n "${em}Market_Emission.png"

# ---- Props (2048): train, ice cream shop (no names in the night version); the same picture is in the police station folder
$p = Open "${tex}Props_Tex.png"
$p.Clone(1866, 1256, 1902, 1446, 36, 95, 1858, 1110, 1908, 1252); $p.Clone(1866, 1494, 1902, 1664, 36, 85, 1858, 1668, 1908, 1900)
$p.Clone(522, 1573, 636, 1610, 114, 37, 820, 1555, 1010, 1622); $p.Text('SWEETS', 'Georgia', $true, $false, 540, 1577, 620, 1597, '#D9B64C', 0, $null); $p.HFill(1324, 1393, 1354, 1434, 5)
Store $p "${tex}Props_Tex.png"; Store $p 'Models\PoliceStation.fbm\Props_Tex.png'

# ---- fuel sign and pump, two colours
foreach ($v in @('Pump_Texture.png', 'Pump_Texture02_Emmision.png', '#7E003C', '#00F0C0', '#FFFFFF', 1.0), @('Pump_Texture 1.png', 'Pump_Texture 1_Emmision.png', '#B8000A', '#C4000E', '#DCDCDE', .8)) {
  $p = Open "$tex$($v[0])"; $w = $v[4]
  $p.Panel(1088, 57, 1982, 626, $v[2], (2 - $v[5]), $v[5]); $p.PumpIcon(1455, 100, 215, $w, $v[2]); $p.Text('FUEL', 'Arial', $true, $false, 1290, 350, 1790, 500, $w, 0, $null); $p.Panel(1195, 536, 1878, 553, $w, 1, 1); $p.Panel(1195, 562, 1878, 579, $w, 1, 1)
  $p.Panel(1088, 669, 1982, 837, $w, 1, .98); $p.Text('OPEN 24 H', 'Arial', $true, $false, 1240, 710, 1830, 796, '#151515', 0, $null)
  $p.Panel(1088, 860, 1982, 1025, $v[3], 1.04, .94); $p.Text('PREMIUM', 'Arial', $true, $false, 1240, 900, 1830, 984, $w, 0, $null)
  $p.Panel(1088, 1042, 1982, 1207, $v[2], 1.04, .94); $p.Text('REGULAR', 'Arial', $true, $false, 1240, 1082, 1830, 1166, $w, 0, $null)
  $p.Panel(1088, 1229, 1982, 1393, '#050505', 1, 1); $p.Text('DIESEL', 'Arial', $true, $false, 1240, 1269, 1830, 1353, $w, 0, $null)
  $p.HFill(100, 790, 500, 902, 2); $p.Text('FUEL', 'Arial', $true, $false, 170, 806, 430, 890, $w, 0, $null)
  $p.HFill(60, 1550, 500, 1726, 2); $p.Text('FUEL', 'Arial', $true, $false, 150, 1594, 440, 1690, $w, 0, $null)
  Store $p "$tex$($v[0])"; $n = Open "$em$($v[1])"
  foreach ($r in @(1088, 57, 1982, 626), @(1088, 669, 1982, 837), @(1088, 860, 1982, 1025), @(1088, 1042, 1982, 1207), @(1088, 1229, 1982, 1393), @(100, 790, 500, 902), @(60, 1550, 500, 1726)) { $n.FromDay($p, $r[0], $r[1], $r[2], $r[3], -1) }
  Store $n "$em$($v[1])" }

# ---- school: brick where the name was, "CITY" + the existing "HIGH SCHOOL"
$p = Open "${tex}School_Tex.png"; $p.Clone(338, 244, 692, 324, 59, 80, 262, 236, 340, 334); $p.Text('CITY', 'Arial', $true, $false, 440, 254, 588, 312, '#E9EDF2', 0, '#3A1712'); Store $p "${tex}School_Tex.png"

# ---- wash station poster (1024)
$p = Open "${tex}WashStation_Tex.png"
$p.Panel(388, 36, 634, 271, '#4F7F92', 1, .97); $p.Text('CAR CARE', 'Arial', $true, $false, 404, 52, 618, 88, '#F2CF5B', 0, $null); $p.Text('WORKSHOP', 'Arial', $true, $false, 404, 98, 618, 130, '#F2CF5B', 0, $null); $p.Panel(404, 144, 618, 147, '#E5A3A6', 1, 1); $p.Text('OIL  -  TYRES  -  BRAKES', 'Arial', $true, $false, 410, 162, 612, 180, '#F0E9DC', 0, $null); $p.Text('CLEANING AND POLISH', 'Arial', $true, $false, 410, 194, 612, 212, '#F0E9DC', 0, $null); $p.Text('OPEN EVERY DAY', 'Arial', $true, $false, 430, 232, 592, 252, '#E5A3A6', 0, $null)
Store $p "${tex}WashStation_Tex.png"; $n = Open "${em}WashStation_Emmision.png"; $n.FromDay($p, 386, 34, 636, 273, -1); Store $n "${em}WashStation_Emmision.png"

# ---- showroom (1024): dark glass for the car photos
$p = Open "${tex}Showroom_Tex.png"; $areas = @(0, 719, 121, 810, 2), @(121, 719, 245, 810, 2), @(248, 717, 391, 808, 3), @(394, 797, 541, 898, 2); foreach ($r in $areas) { $p.Glass($r[0], $r[1], $r[2], $r[3], $r[4]) }; Store $p "${tex}Showroom_Tex.png"
$n = Open "${em}Showroom_Emmision.png"; $n.Panel(0, 355, 199, 407, '#000000', 1, 1); $n.Panel(196, 396, 273, 452, '#000000', 1, 1); foreach ($r in $areas) { $n.FromDay($p, $r[0], $r[1], $r[2], $r[3], .6) }; Store $n "${em}Showroom_Emmision.png"

# ---- shops (2048)
$p = Open "${tex}BrandShops.png"
$p.HFill(1320, 47, 1812, 105, 3); $p.Text('FASHION', 'Arial', $true, $false, 1440, 54, 1800, 98, '#F2F4F6', 0, $null)
$p.Panel(344, 127, 419, 154, '#16233F', 1.1, .9); $p.Text('SHOES', 'Arial', $true, $true, 350, 131, 413, 150, '#DDE4F0', 0, $null); $p.Panel(503, 153, 526, 172, '#2A2620', 1, 1)
$p.Panel(903, 20, 1036, 96, '#9C1C26', 1.05, .92); $p.Grain(903, 20, 1036, 96, 6); $p.Text('SHOP', 'Georgia', $true, $false, 918, 38, 1021, 78, '#E6D9B8', 0, $null)
Store $p "${tex}BrandShops.png"; $n = Open "${em}BrandShops_Emmision.png"; $n.Panel(290, 2, 512, 28, '#000000', 1, 1); $n.FromDay($p, 1278, 43, 1970, 112, 1.0); Store $n "${em}BrandShops_Emmision.png"

# ---- zoo atlas (2048): the row of small shops
$p = Open "${tex}ZooBuilding_Tex.png"
$p.Panel(0, 110, 150, 142, '#D3D8DE', 1.02, .95); $p.Text('HOMES', 'Arial', $true, $false, 30, 114, 120, 138, '#A5262B', 0, $null)
$p.Panel(156, 112, 303, 135, '#B8232B', 1.05, .92); $p.Text('HAIRCUTS', 'Arial', $true, $true, 172, 115, 288, 132, '#EBC93C', 0, $null)
$p.HFill(470, 104, 606, 129, 4); $p.Panel(903, 20, 1023, 96, '#9C1C26', 1.05, .92); $p.Grain(903, 20, 1023, 96, 6); $p.Text('SHOP', 'Georgia', $true, $false, 914, 38, 1012, 78, '#E6D9B8', 0, $null)
Store $p "${tex}ZooBuilding_Tex.png"

# ---- old houses (2048): two shop signs and the letters in the windows below
$p = Open "${tex}Houses02_Tex.png"
$p.Panel(65, 1894, 253, 1919, '#E9E4E2', 1.02, .95); $p.Text('MARKET', 'Arial', $true, $false, 90, 1898, 228, 1916, '#B51F2C', 0, $null)
$p.Panel(430, 1893, 622, 1919, '#CC611F', 1.05, .94); $p.Text('HAIR SALON', 'Georgia', $true, $true, 450, 1897, 602, 1916, '#F3EBDD', 0, $null)
$p.Panel(68, 1927, 132, 1943, '#1D2230', 1.1, .9); $p.Panel(190, 1927, 250, 1947, '#1D2230', 1.1, .9); Store $p "${tex}Houses02_Tex.png"

# ---- garage posters (2048)
$p = Open "${tex}GarageBuilding.png"
$p.Panel(1060, 197, 1189, 283, '#3E97CF', 1, .95); $p.Poly('#D9CF1E', 1060, 197, 1090, 197, 1108, 283, 1060, 283); $p.Line('#17181A', 12, 1100, 197, 1116, 262, 1132, 262, 1130, 222, 1148, 218, 1170, 283); $p.Line('#D8D8D0', 1.2, 1100, 197, 1116, 262, 1132, 262, 1130, 222, 1148, 218, 1170, 283)
$p.Panel(1191, 194, 1249, 371, '#060606', 1, 1); $p.Text('RACE DAY', 'Impact', $false, $false, 1206, 204, 1236, 361, '#DAD6CC', 90, $null)
$c = @(797, 892, '#6A5AA0', '#C46A2A', 'RACE DAY'), @(895, 989, '#8E8A92', '#7E8F2C', 'SPEED'), @(991, 1087, '#5F6E88', '#B59A2A', 'RALLY')
foreach ($q in $c) { $a = $q[0]; $z = $q[1]; $w = $z - $a; $p.Panel($a, 1810, $z, 1955, $q[2], 1.1, .8); $p.Disc('#C9B98A', $a + $w * .68, 1840, 13); $p.Poly('#4B5A4A', $a, 1880, $a + $w * .3, 1852, $a + $w * .55, 1872, $z, 1850, $z, 1925, $a, 1925); $p.Poly($q[3], $a, 1890, $z, 1876, $z, 1926, $a, 1926); $p.Poly('#2B2B30', $a + $w * .50, 1880, $a + $w * .56, 1880, $a + $w * .92, 1926, $a + $w * .08, 1926); $p.Line('#CFCBBE', 1.6, $a + $w * .53, 1884, $a + $w * .5, 1926); $p.Panel($a, 1926, $z, 1955, '#B9B5AA', 1, .95); $p.Text($q[4], 'Arial', $true, $false, $a + 8, 1931, $z - 8, 1950, '#33303A', 0, $null) }
$p.Panel(892, 1810, 895, 1955, '#A9A8A2', 1, 1); $p.Panel(989, 1810, 991, 1955, '#A9A8A2', 1, 1); $p.Grain(797, 1810, 1087, 1955, 16); $p.HFill(1602, 1932, 1629, 1950, 6)
Store $p "${tex}GarageBuilding.png"

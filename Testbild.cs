using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class JungleTest : Form {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    readonly Timer timer = new Timer();
    int step;
    public JungleTest(Screen screen) {
        Text = "JungleDesktop Testbild";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen.Bounds;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(16, 24, 32);
        KeyPreview = true;
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        timer.Interval = 8;
        timer.Tick += delegate { step++; Invalidate(); };
        timer.Start();
        FormClosed += delegate { timer.Dispose(); };
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        using (Brush red = new SolidBrush(Color.FromArgb(255, 104, 83))) g.FillRectangle(red, 0, 0, 24, Height);
        using (Brush blue = new SolidBrush(Color.FromArgb(70, 168, 255))) g.FillRectangle(blue, Width - 24, 0, 24, Height);
        using (Font title = new Font("Segoe UI", 60, FontStyle.Bold)) g.DrawString("JUNGLE DESKTOP", title, Brushes.White, 70, 35);
        using (Font subtitle = new Font("Segoe UI", 25)) {
            g.DrawString("Dein erweiterter Windows-Bildschirm  |  1920 x 462", subtitle, Brushes.LightGray, 78, 157);
            g.DrawString("LINKS", subtitle, Brushes.Salmon, 78, 255);
            g.DrawString("RECHTS", subtitle, Brushes.DeepSkyBlue, Width - 265, 255);
            g.DrawString(DateTime.Now.ToString("HH:mm:ss.fff"), subtitle, Brushes.White, 780, 255);
        }
        using (Brush green = new SolidBrush(Color.FromArgb(101, 225, 160))) g.FillRectangle(green, 78 + (step * 4) % 1600, 345, 120, 12);
        using (Font note = new Font("Segoe UI", 16)) g.DrawString("Fenster vom Hauptmonitor nach unten ziehen.  |  Testbild schliessen: Esc", note, Brushes.LightGray, 78, 393);
    }
    [STAThread] static void Main() {
        SetProcessDPIAware();
        Screen target = null;
        foreach (Screen s in Screen.AllScreens) if (!s.Primary && s.Bounds.Width == 1920 && s.Bounds.Height == 462) {
            if (target != null) { MessageBox.Show("Mehrere passende Monitore. Bitte zuerst die Auswahl klaeren."); return; }
            target = s;
        }
        if (target == null) { MessageBox.Show("Der Monitor 1920 x 462 ist noch nicht aktiv."); return; }
        Application.EnableVisualStyles();
        Application.Run(new JungleTest(target));
    }
}

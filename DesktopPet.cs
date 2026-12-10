using System.IO;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal enum Pose { Idle, Sit, Sleep, Walk, Run, Jump, Play, Stretch }

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        bool check = args.Length == 1 && args[0] == "--check";
        bool smoke = args.Length == 1 && args[0] == "--smoke";
        bool created = true;
        using (var instance = check || smoke ? null : new Mutex(true, "Local\\DobermanDesktopPet", out created))
        {
            if (!created) return 0;
            var kinds = (PetKind[])Enum.GetValues(typeof(PetKind));
            var pets = new Lazy<SpriteAtlas>[kinds.Length];
            try
            {
                foreach (PetKind kind in kinds)
                {
                    PetKind selected = kind;
                    pets[(int)kind] = new Lazy<SpriteAtlas>(() => new SpriteAtlas(selected));
                }
                if (check)
                {
                    foreach (Lazy<SpriteAtlas> source in pets)
                    {
                        SpriteAtlas pet = source.Value;
                        int result = Check(pet);
                        if (result != 0) return result + 10 * (int)pet.Kind;
                    }
                    return 0;
                }

                string profileFolder = smoke ? Path.Combine(Path.GetTempPath(), "DesktopPetSmoke-" + Guid.NewGuid().ToString("N")) :
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPet");
                using (var pet = new PetWindow(pets, profileFolder))
                using (var smokeTimer = new System.Windows.Forms.Timer())
                {
                    if (smoke)
                    {
                        smokeTimer.Interval = 1100;
                        smokeTimer.Tick += delegate { smokeTimer.Stop(); pet.CheckCard(); };
                        smokeTimer.Start();
                        pet.SendToBed();
                    }
                    Application.Run(pet);
                }
            }
            finally
            {
                foreach (Lazy<SpriteAtlas> pet in pets)
                    if (pet != null && pet.IsValueCreated) pet.Value.Dispose();
            }
        }
        return 0;
    }

    private static int Check(SpriteAtlas atlas)
    {
        int[][] counts =
        {
            new[] { 7, 6, 6, 8, 8, 6, 8, 6 },
            new[] { 8, 6, 6, 8, 8, 6, 8, 6 },
            new[] { 8, 6, 7, 8, 8, 6, 8, 7 },
            new[] { 8, 8, 3, 8, 8, 8, 8, 2 },
            new[] { 8, 8, 8, 8, 8, 8, 8, 8 },
            new[] { 7, 7, 6, 7, 7, 6, 6, 7 },
            new[] { 8, 8, 8, 8, 8, 8, 8, 8 }
        };
        int[] expected = counts[(int)atlas.Kind];
        for (int row = 0; row < expected.Length; row++)
        {
            if (atlas.Frames[row].Length != expected[row]) return 1;
            foreach (Bitmap frame in atlas.Frames[row])
            {
                int opaque = 0, transparent = 0;
                foreach (int pixel in SpriteAtlas.ReadPixels(frame))
                {
                    int alpha = (byte)(pixel >> 24);
                    if (alpha > 100) opaque++;
                    if (alpha == 0) transparent++;
                }
                if (opaque < 500 || transparent < 500) return 2;
            }
        }
        var work = new Rectangle(0, 0, 1200, 800);
        if (PetWindow.CursorTarget(work, new Point(950, 460), 500, 500) != new Point(894, 500))
            return 3;
        if (PetWindow.CursorTarget(work, new Point(515, 472), 500, 500) != new Point(500, 500))
            return 4;
        if (PetWindow.CursorTarget(work, new Point(500, 825), 500, 500) != new Point(500, 744))
            return 5;
        return 0;
    }
}

internal sealed class PetWindow : Form
{
    private readonly Lazy<SpriteAtlas>[] pets;
    private SpriteAtlas atlas;
    private readonly string dogFile;
    private readonly BufferedSprite surface = new BufferedSprite();
    private readonly ChaseFollower gian = new ChaseFollower();
    private double followerX, followerFeet, followerElapsed;
    private bool hasPair { get { return atlas.Kind == PetKind.ChaseRunner; } }
    private readonly NotifyIcon tray;
    private readonly PetCard card;
    private int cardMouseButtons;
    private IntPtr lastForeground;
    private double nextTopmostRefresh;
    private readonly string chaseFile;
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Random random = new Random();
    private static readonly double[] SecondsPerFrame = { .15, .11, .34, .105, .075, .10, .13, .16 };
    private Pose pose;
    private double elapsed, previousTick, x, feet, vx, vy, sleepAt, nextAction, lastCursorMotion;
    private bool left, paused, chaseEnabled = true, goingToBed, chasing;
    private Point target, lastCursor;
    private Bitmap displayed;
    private bool displayedLeft;

    internal PetWindow(Lazy<SpriteAtlas>[] pets, string profileFolder)
    {
        this.pets = pets;
        dogFile = Path.Combine(profileFolder, "selected-dog.txt");
        chaseFile = Path.Combine(profileFolder, "cursor-chase-off");
        atlas = pets[(int)LoadPet()].Value;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = SpriteAtlas.Canvas;
        Text = "Desktop Pet";

        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        x = work.Right - Math.Min(145, work.Width / 2);
        feet = work.Bottom;
        target = Position;
        lastCursor = Cursor.Position;
        nextAction = 2;
        sleepAt = 38;

        chaseEnabled = !File.Exists(chaseFile);
        card = new PetCard(atlas, pets[(int)PetKind.ChaseChaser], profileFolder, delegate(PetKind kind) { SelectPet(kind, true); },
            delegate { paused = !paused; lastCursor = Cursor.Position; return paused; },
            ToggleCursorChase,
            delegate { paused = false; SendToBed(); card.Hide(); },
            Close);
        card.VisibleChanged += delegate { lastCursor = Cursor.Position; };
        gian.MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) ShowCard(gian.PointToScreen(e.Location));
        };
        gian.MouseDown += delegate(object sender, MouseEventArgs e) { ReactToClick(e.Button); };
        tray = new NotifyIcon { Icon = SystemIcons.Information, Text = "Desktop Pet", Visible = true };
        tray.MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) ShowCard(Cursor.Position);
        };
        Render();
        timer.Interval = 16;
        timer.Tick += Tick;
        timer.Start();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x80000 | 0x08000000 | 0x80; // Layered, no activation, tool window.
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21) // WM_MOUSEACTIVATE
        {
            message.Result = new IntPtr(3); // MA_NOACTIVATE: the pet still receives the click.
            return;
        }
        base.WndProc(ref message);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        ReactToClick(e.Button);
    }

    private void ReactToClick(MouseButtons button)
    {
        if (button != MouseButtons.Left || paused) return;
        bool wasAsleep = goingToBed || pose == Pose.Sleep;
        goingToBed = chasing = false;
        vx = vy = 0;
        sleepAt = clock.Elapsed.TotalSeconds + 40;
        target = Position;
        if (wasAsleep) SetPose(Pose.Stretch);
        else if (pose == Pose.Play) SetPose(Pose.Jump);
        else SetPose(Pose.Play);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
            ShowCard(PointToScreen(e.Location));
    }

    private PetKind LoadPet()
    {
        try
        {
            if (!File.Exists(dogFile)) return PetKind.Doberman;
            string name = File.ReadAllText(dogFile).Trim();
            if (name == "ChibiBoy") return PetKind.Shinchan;
            PetKind saved;
            if (Enum.TryParse(name, out saved) && Enum.IsDefined(typeof(PetKind), saved))
                return saved == PetKind.ChaseChaser ? PetKind.ChaseRunner : saved;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return PetKind.Doberman;
    }

    private void SelectPet(PetKind kind, bool remember)
    {
        if (kind == PetKind.ChaseChaser) kind = PetKind.ChaseRunner;
        SpriteAtlas selected = pets[(int)kind].Value;
        if (selected == atlas) return;
        if (remember)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dogFile));
                File.WriteAllText(dogFile, kind.ToString());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        atlas = selected;
        elapsed = 0;
        card.SetProfile(atlas);
        if (!hasPair) gian.Hide();
        else
        {
            followerElapsed = 0;
            UpdateFollower(0);
            if (card.Visible) card.BringToFront();
        }
        Render();
    }

    private void ShowCard(Point anchor)
    {
        if (card.Visible) return;
        Rectangle work = Screen.FromPoint(anchor).WorkingArea;
        card.ShowAt(anchor, work, paused, chaseEnabled);
        cardMouseButtons = ReadMouseButtons();
    }

    private bool ToggleCursorChase()
    {
        SetCursorChase(!chaseEnabled);
        try
        {
            if (chaseEnabled) File.Delete(chaseFile);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(chaseFile));
                File.WriteAllText(chaseFile, "");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return chaseEnabled;
    }

    private void SetCursorChase(bool enabled)
    {
        chaseEnabled = enabled;
        lastCursor = Cursor.Position;
        if (enabled || !chasing) return;
        chasing = false;
        target = Position;
        vx = vy = 0;
        SetPose(Pose.Idle);
        nextAction = clock.Elapsed.TotalSeconds + 3;
    }

    internal void CheckCard()
    {
        if (atlas.Kind != PetKind.Doberman || Array.FindAll(pets, pet => pet.IsValueCreated).Length != 1)
            Environment.Exit(26);
        ShowCard(new Point(80, 80));
        if (!card.Visible || !card.CheckLayout()) Environment.Exit(6);
        elapsed = 0;
        Render();
        foreach (PetKind kind in Enum.GetValues(typeof(PetKind)))
        {
            if (kind == PetKind.ChaseChaser) continue;
            SelectPet(kind, false);
            SpriteAtlas choice = pets[(int)kind].Value;
            if (atlas != choice || card.ProfileKind != choice.Kind ||
                displayed != choice.Frames[(int)pose][0])
                Environment.Exit(21);
        }
        SelectPet(PetKind.ChaseRunner, false);
        SetPose(Pose.Run);
        Rectangle work = Screen.FromPoint(ScreenProbe).WorkingArea;
        x = work.Left + work.Width / 2;
        left = false;
        gian.Hide();
        UpdateFollower(0);
        double firstX = followerX;
        if (!gian.Visible || followerX >= x) Environment.Exit(23);
        x += 45;
        for (int step = 0; step < 8; step++) UpdateFollower(.04);
        if (followerX <= firstX || followerX >= x ||
            !Array.Exists(pets[(int)PetKind.ChaseChaser].Value.Frames[(int)Pose.Run], frame => frame == gian.CurrentFrame))
            Environment.Exit(24);
        left = true;
        for (int step = 0; step < 30; step++) UpdateFollower(.04);
        if (followerX <= x) Environment.Exit(25);
        SelectPet(PetKind.Doberman, false);
        if (atlas != pets[(int)PetKind.Doberman].Value || card.ProfileKind != PetKind.Doberman || gian.Visible)
            Environment.Exit(22);
        cardMouseButtons = 0;
        DismissCardOnOutsidePress(1, new Point(card.Left + 40, card.Top + 40));
        if (!card.Visible) Environment.Exit(9);
        DismissCardOnOutsidePress(0, Point.Empty);
        DismissCardOnOutsidePress(1, new Point(card.Left - 10, card.Top - 10));
        if (card.Visible) Environment.Exit(10);

        chasing = true;
        vx = vy = 42;
        SetPose(Pose.Run);
        SetCursorChase(false);
        if (chasing || chaseEnabled || vx != 0 || vy != 0 || target != Position || pose != Pose.Idle)
            Environment.Exit(8);
        IntPtr foreground = Native.GetForegroundWindow();
        MaintainTopmost(clock.Elapsed.TotalSeconds);
        if ((Native.GetWindowLong(Handle, -20) & 0x8) == 0 || Native.GetForegroundWindow() != foreground)
            Environment.Exit(17);
        Close();
    }
    private Point Position { get { return new Point((int)Math.Round(x), (int)Math.Round(feet)); } }

    private Point ScreenProbe { get { return new Point(Position.X, Position.Y - 1); } }

    private void SetPose(Pose next)
    {
        if (pose == next) return;
        double stride = elapsed / SecondsPerFrame[(int)pose] % 8;
        bool keepStride = (pose == Pose.Walk || pose == Pose.Run) &&
                          (next == Pose.Walk || next == Pose.Run);
        pose = next;
        elapsed = keepStride ? stride * SecondsPerFrame[(int)next] : 0;
    }

    internal void SendToBed()
    {
        Rectangle work = Screen.FromPoint(ScreenProbe).WorkingArea;
        // A top taskbar has its resting edge at WorkingArea.Top.
        Rectangle monitor = Screen.FromPoint(ScreenProbe).Bounds;
        bool topTaskbar = work.Top > monitor.Top && work.Bottom == monitor.Bottom;
        target = new Point((int)Limit(x, work.Left + SpriteAtlas.Canvas.Width / 2, work.Right - SpriteAtlas.Canvas.Width / 2),
            topTaskbar ? work.Top + SpriteAtlas.Canvas.Height : work.Bottom);
        goingToBed = true;
        chasing = false;
        vx = vy = 0;
        if (pose != Pose.Sleep) SetPose(Pose.Walk);
    }

    private static int ReadMouseButtons()
    {
        int buttons = 0;
        if (Native.GetAsyncKeyState(0x01) < 0) buttons |= 1; // Left
        if (Native.GetAsyncKeyState(0x02) < 0) buttons |= 2; // Right
        if (Native.GetAsyncKeyState(0x04) < 0) buttons |= 4; // Middle
        if (Native.GetAsyncKeyState(0x05) < 0) buttons |= 8;
        if (Native.GetAsyncKeyState(0x06) < 0) buttons |= 16;
        return buttons;
    }

    private void DismissCardOnOutsidePress(int buttons, Point screenPoint)
    {
        int pressed = buttons & ~cardMouseButtons;
        cardMouseButtons = buttons;
        if (pressed == 0 || card.Editing) return;
        Point local = card.PointToClient(screenPoint);
        if (!card.ClientRectangle.Contains(local) || (card.Region != null && !card.Region.IsVisible(local)))
            card.Hide();
    }
    private void MaintainTopmost(double now)
    {
        IntPtr foreground = Native.GetForegroundWindow();
        if (foreground == lastForeground && now < nextTopmostRefresh) return;
        lastForeground = foreground;
        nextTopmostRefresh = now + 1;
        Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // HWND_TOPMOST; no move, size, or activation.
    }

    private void Tick(object sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Min(.05, now - previousTick);
        previousTick = now;
        if (card.Visible)
        {
            DismissCardOnOutsidePress(ReadMouseButtons(), Cursor.Position);
            return;
        }
        MaintainTopmost(now);
        if (paused) return;

        elapsed += dt;
        Point cursor = Cursor.Position;
        Rectangle work = Screen.FromPoint(ScreenProbe).WorkingArea;
        bool cursorMoved = cursor != lastCursor;
        lastCursor = cursor;
        if (cursorMoved) lastCursorMotion = now;

        bool animatedAction = pose == Pose.Play || pose == Pose.Jump || pose == Pose.Stretch || pose == Pose.Sit;
        bool sameScreen = Screen.FromPoint(cursor).Bounds.Contains(ScreenProbe);
        double cursorDistance = Distance(cursor.X - x, cursor.Y - (feet - 40));
        bool canChase = chaseEnabled && sameScreen && !goingToBed && !animatedAction &&
                        pose != Pose.Sleep;
        if (canChase && cursorMoved && cursorDistance <= 360)
            chasing = true;

        if (chasing)
        {
            target = CursorTarget(work, cursor, x, feet);
            if (!canChase || (target == Position && now - lastCursorMotion > .8))
            {
                chasing = false;
                target = Position;
                vx = vy = 0;
                nextAction = now + 1.2;
                if (pose == Pose.Run) SetPose(Pose.Idle);
            }

        }

        if (goingToBed)
        {
            if (pose == Pose.Sleep)
            {
                if (elapsed > 15)
                {
                    goingToBed = false;
                    sleepAt = now + random.Next(35, 65);
                    SetPose(Pose.Stretch);
                }
            }
            else MoveTowardTarget(dt, now);
        }
        else if (animatedAction)
        {
            double duration = SecondsPerFrame[(int)pose] * atlas.Frames[(int)pose].Length;
            if (elapsed >= duration)
            {
                SetPose(Pose.Idle);
                nextAction = now + random.NextDouble() * 2 + .6;
            }
        }
        else if (now >= sleepAt && !chasing)
        {
            SendToBed();
        }
        else if (chasing || pose == Pose.Walk || pose == Pose.Run)
        {
            MoveTowardTarget(dt, now);
        }
        else if (now >= nextAction)
        {
            ChooseAction(now, work);
        }
        if (hasPair) UpdateFollower(dt);
        Render();
    }

    private void ChooseAction(double now, Rectangle work)
    {
        int choice = random.Next(10);
        if (choice < (hasPair ? 8 : 6))
        {
            double offsetX = random.Next(100, 390) * (random.Next(2) == 0 ? -1 : 1);
            double offsetY = random.Next(-180, 181);
            target = new Point((int)Limit(x + offsetX, work.Left + SpriteAtlas.Canvas.Width / 2, work.Right - SpriteAtlas.Canvas.Width / 2),
                (int)Limit(feet + offsetY, work.Top + SpriteAtlas.Canvas.Height - 16, work.Bottom));
            SetPose(!hasPair && choice < 4 ? Pose.Walk : Pose.Run);
        }
        else
        {
            var actions = new[] { Pose.Sit, Pose.Jump, Pose.Play, Pose.Stretch };
            SetPose(actions[choice - 6]);
        }
        nextAction = now + 1;
    }

    private void MoveTowardTarget(double dt, double now)
    {
        double dx = target.X - x, dy = target.Y - feet;
        double distance = Distance(dx, dy);
        if (distance < 3)
        {
            x = target.X;
            feet = target.Y;
            vx = vy = 0;
            if (goingToBed) SetPose(Pose.Sleep);
            else
            {
                SetPose(Pose.Idle);
                if (!chasing) nextAction = Math.Max(nextAction, now + 1.2);
            }
            return;
        }

        SetPose(chasing || pose == Pose.Run ? Pose.Run : Pose.Walk);
        double speed = Math.Min(chasing ? 345 : pose == Pose.Run ? 245 : 106, distance * 6 + 12);
        double blend = 1 - Math.Exp(-10 * dt);
        vx += (dx / distance * speed - vx) * blend;
        vy += (dy / distance * speed - vy) * blend;
        x += vx * dt;
        feet += vy * dt;
        Rectangle work = Screen.FromPoint(ScreenProbe).WorkingArea;
        x = Limit(x, work.Left + SpriteAtlas.Canvas.Width / 2, work.Right - SpriteAtlas.Canvas.Width / 2);
        feet = Limit(feet, work.Top + SpriteAtlas.Canvas.Height - 16, work.Bottom);
        if (Math.Abs(vx) > 24) left = vx < 0;
    }

    private void UpdateFollower(double dt)
    {
        if (!Visible) return;
        Rectangle work = Screen.FromPoint(ScreenProbe).WorkingArea;
        double goalX = Limit(x + (left ? 96 : -96),
            work.Left + SpriteAtlas.Canvas.Width / 2, work.Right - SpriteAtlas.Canvas.Width / 2);
        double goalFeet = Limit(feet + 1, work.Top + SpriteAtlas.Canvas.Height - 16, work.Bottom);
        bool firstAppearance = !gian.Visible;
        double dx = goalX - followerX, dy = goalFeet - followerFeet;
        double distance = Distance(dx, dy);
        if (firstAppearance)
        {
            followerX = goalX;
            followerFeet = goalFeet;
            distance = 0;
        }
        else if (distance > .1)
        {
            double fraction = Math.Min(1 - Math.Exp(-9 * dt), 520 * dt / distance);
            followerX += dx * fraction;
            followerFeet += dy * fraction;
        }

        followerElapsed += dt;
        Pose followerPose = pose == Pose.Run || distance > 24 ? Pose.Run :
            pose == Pose.Walk ? Pose.Walk : pose == Pose.Play ? Pose.Play : Pose.Idle;
        Bitmap[] frames = pets[(int)PetKind.ChaseChaser].Value.Frames[(int)followerPose];
        int frame = (int)(followerElapsed / SecondsPerFrame[(int)followerPose] + 2) % frames.Length;
        bool faceLeft = Math.Abs(x - followerX) < 8 ? left : followerX > x;
        gian.Draw(frames[frame], faceLeft, (int)Math.Round(followerX), (int)Math.Round(followerFeet), this);
    }

    private void Render()
    {
        Bitmap[] frames = atlas.Frames[(int)pose];
        int frame = (int)(elapsed / SecondsPerFrame[(int)pose]) % frames.Length;
        double lift = pose == Pose.Jump ? Math.Sin(Math.PI * Math.Min(1, elapsed / .6)) * 46 : 0;
        int top = (int)Math.Round(feet - lift) - SpriteAtlas.Canvas.Height;
        int origin = (int)Math.Round(x) - SpriteAtlas.Canvas.Width / 2;
        if (displayed != frames[frame] || displayedLeft != left)
        {
            surface.Load(frames[frame], left);
            displayed = frames[frame];
            displayedLeft = left;
            surface.Show(Handle, origin, top);
        }
        else if (Left != origin || Top != top)
        {
            Native.SetWindowPos(Handle, IntPtr.Zero, origin, top, 0, 0, 0x15);
        }
    }

    internal static Point CursorTarget(Rectangle work, Point cursor, double centerX, double footY)
    {
        // Track the closest reachable point. Keep enough space to leave the pointer usable.
        double goalX = Limit(cursor.X, work.Left + SpriteAtlas.Canvas.Width / 2, work.Right - SpriteAtlas.Canvas.Width / 2);
        double goalY = Limit(cursor.Y + 40, work.Top + SpriteAtlas.Canvas.Height - 16, work.Bottom);
        double dx = goalX - centerX, dy = goalY - footY;
        double distance = Distance(dx, dy);
        double fraction = distance > 60 ? (distance - 56) / distance : 0;
        return new Point((int)Math.Round(centerX + dx * fraction),
            (int)Math.Round(footY + dy * fraction));
    }

    private static double Distance(double dx, double dy) { return Math.Sqrt(dx * dx + dy * dy); }
    private static double Limit(double value, double min, double max)
    {
        return max < min ? (min + max) / 2 : Math.Max(min, Math.Min(max, value));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tray.Dispose();
            card.Dispose();
            gian.Dispose();
            surface.Dispose();
        }
        base.Dispose(disposing);
    }
}


internal sealed class ChaseFollower : Form
{
    private readonly BufferedSprite surface = new BufferedSprite();
    private bool mirrored;
    internal Bitmap CurrentFrame { get; private set; }

    internal ChaseFollower()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = SpriteAtlas.Canvas;
        Text = "Gian";
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x80000 | 0x08000000 | 0x80;
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21)
        {
            message.Result = new IntPtr(3);
            return;
        }
        base.WndProc(ref message);
    }

    internal void Draw(Bitmap frame, bool left, int center, int feet, Form owner)
    {
        var location = new Point(center - SpriteAtlas.Canvas.Width / 2, feet - SpriteAtlas.Canvas.Height);
        if (CurrentFrame != frame || mirrored != left || !Visible)
        {
            surface.Load(frame, left);
            CurrentFrame = frame;
            mirrored = left;
            surface.Show(Handle, location.X, location.Y);
        }
        else if (Location != location)
        {
            Native.SetWindowPos(Handle, IntPtr.Zero, location.X, location.Y, 0, 0, 0x15);
        }
        if (!Visible) Show(owner);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) surface.Dispose();
        base.Dispose(disposing);
    }
}

internal static class PetCardArt
{
    internal static GraphicsPath RoundedOutline(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var shape = new GraphicsPath();
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        return shape;
    }

    internal static void DrawHeader(Bitmap bitmap, SpriteAtlas atlas, SpriteAtlas partner, DateTime now)
    {
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var banner = new Rectangle(0, 0, bitmap.Width - 1, 137);
            using (GraphicsPath shape = RoundedOutline(banner, 16))
            using (var colors = new LinearGradientBrush(banner, Color.FromArgb(137, 82, 230),
                Color.FromArgb(82, 41, 165), 20f))
                graphics.FillPath(colors, shape);
            if (partner != null) DrawPortrait(graphics, partner, 58);
            DrawPortrait(graphics, atlas, 13);
            using (var ink = new SolidBrush(Color.FromArgb(35, 29, 48)))
            using (var dateInk = new SolidBrush(Color.FromArgb(94, 87, 106)))
            using (var title = new Font("Segoe UI Semibold", 25, GraphicsUnit.Pixel))
            using (var date = new Font("Segoe UI", 14, GraphicsUnit.Pixel))
            {
                graphics.DrawString(atlas.Name, title, ink, new RectangleF(10, 161, 260, 33));
                graphics.DrawString(now.ToString("ddd, MMM d") + "  ·  " + now.ToString("t"), date, dateInk,
                    new RectangleF(13, 194, 260, 23));
                var face = new Rectangle(bitmap.Width - 126, 76, 114, 114);
                using (var inset = new LinearGradientBrush(face, Color.FromArgb(238, 231, 253), Color.White, 55f))
                    graphics.FillEllipse(inset, face);
                var center = new PointF(face.Left + face.Width / 2f, face.Top + face.Height / 2f);
                using (var tick = new Pen(Color.FromArgb(154, 139, 181), 1.1f))
                    for (int quarter = 0; quarter < 4; quarter++)
                        graphics.DrawLine(tick, ClockPoint(center, quarter / 4.0, 43),
                            ClockPoint(center, quarter / 4.0, 49));
                using (var hand = new Pen(ink, 2.6f) { EndCap = LineCap.Round })
                using (var seconds = new Pen(Color.FromArgb(136, 84, 219), 1f))
                {
                    graphics.DrawLine(hand, center, ClockPoint(center, now.TimeOfDay.TotalHours / 12, 27));
                    graphics.DrawLine(hand, center, ClockPoint(center, now.TimeOfDay.TotalMinutes / 60, 41));
                    graphics.DrawLine(seconds, center, ClockPoint(center, now.Second / 60.0, 47));
                    graphics.FillEllipse(ink, center.X - 1.7f, center.Y - 1.7f, 3.4f, 3.4f);
                }
            }
        }
    }
    private static void DrawPortrait(Graphics graphics, SpriteAtlas atlas, int x)
    {
        graphics.FillEllipse(Brushes.White, x, 96, 60, 60);
        using (var avatar = new GraphicsPath())
        using (var avatarColor = new SolidBrush(Color.FromArgb(250, 235, 230)))
        {
            avatar.AddEllipse(x + 3, 99, 54, 54);
            GraphicsState state = graphics.Save();
            graphics.SetClip(avatar);
            graphics.FillPath(avatarColor, avatar);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.DrawImage(atlas.Frames[(int)Pose.Idle][0], new Rectangle(x - 1, 94, 62, 64),
                atlas.PortraitCrop, GraphicsUnit.Pixel);
            graphics.Restore(state);
        }
    }

    private static PointF ClockPoint(PointF center, double turn, int length)
    {
        double angle = turn * 2 * Math.PI;
        return new PointF(center.X + (float)Math.Sin(angle) * length, center.Y - (float)Math.Cos(angle) * length);
    }
    internal static Bitmap LinkLogo(int index)
    {
        string[] assets = { "Brand.GitHub", "Brand.YouTube", "Brand.WhatsApp" };
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(assets[index]))
        using (var image = new Bitmap(stream))
            return new Bitmap(image);
    }
}

internal sealed class BufferedSprite : IDisposable
{
    private readonly IntPtr dc, dib, previous, pixels;
    private readonly Bitmap flipped = new Bitmap(SpriteAtlas.Canvas.Width, SpriteAtlas.Canvas.Height,
        PixelFormat.Format32bppPArgb);
    private readonly byte[] buffer = new byte[SpriteAtlas.Canvas.Width * SpriteAtlas.Canvas.Height * 4];

    internal BufferedSprite()
    {
        Size size = SpriteAtlas.Canvas;
        var info = new Native.BitmapInfo
        {
            Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
        };
        dc = Native.CreateCompatibleDC(IntPtr.Zero);
        dib = Native.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
        if (dc == IntPtr.Zero || dib == IntPtr.Zero)
        {
            if (dib != IntPtr.Zero) Native.DeleteObject(dib);
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            throw new InvalidOperationException("Could not allocate the sprite surface.");
        }
        previous = Native.SelectObject(dc, dib);
    }

    internal void Load(Bitmap frame, bool mirror)
    {
        if (mirror)
        {
            using (Graphics graphics = Graphics.FromImage(flipped))
            {
                graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                graphics.TranslateTransform(flipped.Width, 0);
                graphics.ScaleTransform(-1, 1);
                graphics.DrawImageUnscaled(frame, 0, 0);
            }
            frame = flipped;
        }
        var bounds = new Rectangle(Point.Empty, SpriteAtlas.Canvas);
        BitmapData bits = frame.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (int y = 0; y < bounds.Height; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), buffer,
                    y * bounds.Width * 4, bounds.Width * 4);
            Marshal.Copy(buffer, 0, pixels, buffer.Length);
        }
        finally { frame.UnlockBits(bits); }
    }

    internal void Show(IntPtr window, int x, int y)
    {
        var destination = new Point(x, y);
        var source = Point.Empty;
        var size = SpriteAtlas.Canvas;
        var blend = new Native.BlendFunction { Opacity = 255, AlphaFormat = 1 };
        if (!Native.UpdateLayeredWindow(window, IntPtr.Zero, ref destination, ref size, dc,
                ref source, 0, ref blend, 2))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Dispose()
    {
        Native.SelectObject(dc, previous);
        Native.DeleteObject(dib);
        Native.DeleteDC(dc);
        flipped.Dispose();
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        internal int Size, Width, Height;
        internal short Planes, BitCount;
        internal int Compression, ImageSize, XPixels, YPixels, ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct BlendFunction
    {
        internal byte Operation, Flags, Opacity, AlphaFormat;
    }

    [DllImport("user32.dll")]
    internal static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string text);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    internal static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y,
        int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc,
        ref Point destination, ref Size size, IntPtr sourceDc, ref Point source, int key,
        ref BlendFunction blend, int flags);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage,
        out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    internal static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    internal static extern bool DeleteDC(IntPtr dc);
}











































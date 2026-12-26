// SPDX-License-Identifier: GPL-3.0-only
using System.Windows.Media.Imaging;
using System.IO;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using F = System.Windows.Forms;

partial class ToastFlow : Window
{
    class Note
    {
        public string id;
        public IconPair logo;
        public string app, title, body, time;
        public string[] originalLines;
        public uint systemId;
        public long createdTicks;
        public Note(string a, string t, string b, string when)
        {
            id = "demo:" + a;
            app = a;
            title = t;
            body = b;
            time = when;
        }
    }

    List<Note> notes = new List<Note>();
    readonly Border[] lips = new Border[2];
    Border[] layers = new Border[30];
    Canvas deck = new Canvas();
    F.NotifyIcon tray = new F.NotifyIcon();
    F.ToolStripMenuItem listen;
    DispatcherTimer hide = new DispatcherTimer(), poll = new DispatcherTimer();
    int pos, epoch;
    bool expanded, busy, live;
    double? drag;
    HashSet<string> seen;
    UserNotificationListener listener;
    static readonly Dictionary<string, Brush> palette = new Dictionary<string, Brush>();
    static Brush Ink(string c)
    {
        Brush brush;
        if (palette.TryGetValue(c, out brush)) return brush;
        brush = (Brush)new BrushConverter().ConvertFromString(c);
        brush.Freeze();
        return palette[c] = brush;
    }

    static void Put(Canvas p, UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        p.Children.Add(e);
    }

    static TextBlock Txt(string s, double size, string color, int width)
    {
        return new TextBlock
        {
            Text = s,
            FontSize = size,
            Foreground = Ink(color),
            Width = width,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        };
    }

    static void Move(Animatable a, DependencyProperty k, double v)
    {
        // Keep the destination as the base value so duplicate layouts cannot restart a tween.
        if ((double)a.GetAnimationBaseValue(k) == v) return;
        double from = (double)a.GetValue(k);
        a.SetValue(k, v);
        if (!SystemParameters.ClientAreaAnimation || from == v)
        {
            a.BeginAnimation(k, null);
            return;
        }
        a.BeginAnimation(k, new DoubleAnimation(from, v, TimeSpan.FromMilliseconds(210))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    const string Pref = @"HKEY_CURRENT_USER\Software\ToastFlow";
    int hold = 18;
    string tone = "";
    bool paused;
    F.ToolStripMenuItem status = new F.ToolStripMenuItem("尚未接入 Windows 通知")
    {
        Enabled = false
    };
    F.ToolStripMenuItem keyMenu = new F.ToolStripMenuItem(), audioMenu = new F.ToolStripMenuItem();
    string KeyTitle()
    {
        return ((F.Keys)hold).ToString().Replace("ControlKey", "Ctrl").Replace("ShiftKey", "Shift").Replace("Menu", "Alt");
    }

    void SaveChoice(string key, object value)
    {
        try
        {
            Microsoft.Win32.Registry.SetValue(Pref, key, value);
        }
        catch (Exception)
        {
            MessageBox.Show("无法保存设置，本次仍然生效。", "ToastFlow");
        }
    }

    F.ToolStripMenuItem showCards = new F.ToolStripMenuItem("查看卡片"), clearCards = new F.ToolStripMenuItem("清空本地卡片");
    void UpdateCount()
    {
        showCards.Enabled = clearCards.Enabled = notes.Count > 0;
        showCards.Text = notes.Count == 0 ? "暂无卡片" : "查看卡片（" + notes.Count + "）";
        status.Text = !live ? "尚未接入 Windows 通知" : paused ? "已暂停 · 由 Windows 显示横幅" : collectOnly ? "仅收集 · " + notes.Count + " 张本地卡片" : notes.Count == 0 ? "接管中 · 等待新通知" : "接管中 · " + notes.Count + " 张本地卡片";
        tray.Text = "ToastFlow · " + status.Text;
    }

    void RefreshMenu()
    {
        keyMenu.Text = "单条关闭 · 按住 " + KeyTitle();
        audioMenu.Text = "提示音 · " + (tone == "" ? "静音" : tone == "system" ? "Windows 默认通知音" : Path.GetFileName(tone));
        foreach (F.ToolStripMenuItem item in keyMenu.DropDownItems)
            item.Checked = item.Tag != null && (int)item.Tag == hold;
        UpdateCount();
    }

    void ChangeKey(int key)
    {
        hold = key;
        SaveChoice("HoldKey", key);
        SetAlt(false);
        RefreshMenu();
    }

    void ChooseKey()
    {
        using (var dialog = new F.Form
        {
            Text = "按一下要使用的键 · Esc 取消",
            Width = 355,
            Height = 130,
            StartPosition = F.FormStartPosition.CenterScreen,
            TopMost = true,
            KeyPreview = true,
            MaximizeBox = false,
            MinimizeBox = false
        }

        )
        {
            dialog.Controls.Add(new F.Label { Text = "请按一个键，例如 Alt、Shift 或 F8。", Dock = F.DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter });
            dialog.KeyDown += (s, e) =>
            {
                e.SuppressKeyPress = true;
                if (e.KeyCode != F.Keys.Escape)
                    ChangeKey(e.KeyValue);
                dialog.Close();
            };
            dialog.ShowDialog();
        }
    }

    DateTime lastSound = DateTime.MinValue;
    static string SystemTone()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"AppEvents\Schemes\Apps\.Default\Notification.Default\.Current"))
            {
                if (k != null)
                    return Environment.ExpandEnvironmentVariables(k.GetValue("", "") as string ?? "");
            }
        }
        catch (Exception)
        {
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Notify System Generic.wav");
    }

    System.Media.SoundPlayer player;
    void Chime()
    {
        if (tone == "" || testing || DateTime.UtcNow - lastSound < TimeSpan.FromSeconds(2))
            return;
        string path = tone == "system" ? SystemTone() : tone;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || path.StartsWith(@"\\") || !File.Exists(path))
            return;
        lastSound = DateTime.UtcNow;
        try
        {
            if (player == null || !String.Equals(player.SoundLocation, path, StringComparison.OrdinalIgnoreCase))
            {
                if (player != null)
                    player.Dispose();
                player = new System.Media.SoundPlayer(path);
                player.Load();
            }

            player.Play();
        }
        catch (Exception)
        {
            if (player != null)
                player.Dispose();
            player = null;
        }
    }

    void SetTone(string val)
    {
        tone = val;
        SaveChoice("Tone", val);
        RefreshMenu();
        lastSound = DateTime.MinValue;
        Chime();
    }

    void Options(F.ContextMenuStrip menu)
    {
        if (!testing)
        {
            object value = Microsoft.Win32.Registry.GetValue(Pref, "HoldKey", 18);
            if (value is int && (int)value > 0 && (int)value < 255)
                hold = (int)value;
            tone = Microsoft.Win32.Registry.GetValue(Pref, "Tone", "") as string ?? "";
        }

        menu.Items.Add(status);
        InitNative(menu);
        InitCenter(menu);
        menu.Items.Add("打开系统通知设置", null, (s, e) => System.Diagnostics.Process.Start("ms-settings:notifications"));
        menu.Items.Add(new F.ToolStripSeparator());
        int[] codes =
        {
            18,
            17,
            16,
            119
        };
        string[] names =
        {
            "Alt",
            "Ctrl",
            "Shift",
            "F8"
        };
        for (int i = 0; i < codes.Length; i++)
        {
            int v = codes[i];
            keyMenu.DropDownItems.Add(names[i], null, (s, e) => ChangeKey(v)).Tag = v;
        }

        keyMenu.DropDownItems.Add("自定义按键…", null, (s, e) => ChooseKey());
        audioMenu.DropDownItems.Add("静音", null, (s, e) => SetTone(""));
        audioMenu.DropDownItems.Add("Windows 默认通知音", null, (s, e) => SetTone("system"));
        audioMenu.DropDownItems.Add("选择本地 WAV 文件…", null, (s, e) =>
        {
            using (var d = new F.OpenFileDialog
            {
                Filter = "WAV 音频|*.wav",
                RestoreDirectory = true
            }

            )
            {
                if (d.ShowDialog() != F.DialogResult.OK)
                    return;
                try
                {
                    if (d.FileName.StartsWith(@"\\") || new FileInfo(d.FileName).Length > 5242880)
                        throw new Exception();
                    using (var player = new System.Media.SoundPlayer(d.FileName))
                    {
                        player.Load();
                    }

                    SetTone(d.FileName);
                }
                catch (Exception)
                {
                    MessageBox.Show("请选择不超过 5 MB 的本地 WAV 文件。");
                }
            }
        });
        menu.Items.Add(keyMenu);
        menu.Items.Add(audioMenu);
        menu.Opening += (s, e) => RefreshMenu();
        RefreshMenu();
    }

    bool Dnd()
    {
        if (!Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent("Windows.UI.Notifications.ToastNotificationManagerForUser", "NotificationMode"))
            throw new NotSupportedException("系统缺少请勿打扰状态接口，已保留原生通知。");
        return ToastNotificationManager.GetDefault().NotificationMode.ToString() == "PriorityOnly";
    }

    public ToastFlow(bool test)
    {
        testing = test;
        Title = "ToastFlow";
        Width = 388;
        Height = Math.Min(4110, SystemParameters.WorkArea.Height - 4);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = SystemFonts.MessageFontFamily;
        Content = deck;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        // Empty rims cannot leak content through the translucent front card.
        for (int i = 2; i > 0; i--)
        {
            double width = 364 * (1 - i * .032);
            var rim = lips[i-1] = new Border {
                Width = width, Height = 6, CornerRadius = new CornerRadius(6,6,0,0),
                BorderThickness = new Thickness(1,1,1,0), Visibility = Visibility.Collapsed
            };
            Put(deck, rim, 12 + (364 - width) / 2, 0);
        }
        for (int i = layers.Length - 1; i >= 0; i--)
        {
            var g = new TranslateTransform();
            var b = layers[i] = new Border
            {
                Width = 364,
                Height = 109,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = Ink("#445068"),
                Background = Ink(i == 0 ? "#192336" : "#273449"),
                SnapsToDevicePixels = false,
                RenderTransform = g,
                ClipToBounds = true
            };
            Put(deck, b, 12, 311);
            b.MouseLeftButtonDown += (s, e) =>
            {
                var pt = e.GetPosition(this);
                pressed = b.Tag as Note;
                drag = pt.X;
                pressY = pt.Y;
                deck.CaptureMouse();
                e.Handled = true;
            };
        }

        deck.MouseEnter += (s, e) => Expand(true);
        deck.MouseLeave += (s, e) =>
        {
            if (!drag.HasValue)
                Expand(false);
        };
        deck.PreviewMouseDown += (s, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                Clear();
            }
        };
        deck.MouseWheel += (s, e) => Step(e.Delta > 0 ? -1 : 1);
        deck.MouseLeftButtonUp += (s, e) =>
        {
            var pt = e.GetPosition(this);
            Release(pt.X, pt.Y);
        };
        deck.LostMouseCapture += (s, e) =>
        {
            drag = null;
            pressed = null;
        };
        hide.Interval = BannerDuration();
        hide.Tick += (s, e) => { if (!expanded) Fly(true); };
        poll.Interval = TimeSpan.FromMilliseconds(650);
        poll.Tick += async (s, e) => await Read();
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        tray.Text = "ToastFlow · 点击查看卡片";
        var m = new F.ContextMenuStrip();
        Options(m);
        AddTimeout(m);
        SetupScreen(m);
        SetupStacking();
        altTimer.Interval = TimeSpan.FromMilliseconds(40);
        altTimer.Tick += (s, e) => { SettleOnInput(); SetAlt(AltDown()); };
        IsVisibleChanged += (s, e) =>
        {
            if (IsVisible && !testing)
            {
                altTimer.Start();
                SetAlt(AltDown());
            }
            else
                altTimer.Stop();
        };
        m.Items.Add("取消所有应用的临时静音", null, (s, e) => mutedUntil.Clear());
        showCards.Click += (s, e) => Open();
        m.Items.Add(showCards);
        m.Items.Add("示例通知", null, (s, e) => Demo());
        listen = new F.ToolStripMenuItem("开启接管…");
        listen.Click += (s, e) =>
        {
            if (live)
                Stop();
            else
                ShowGuide(false);
        };
        m.Items.Add(listen);
        m.Items.Add("通知授权引导…", null, (s, e) => ShowGuide(true));
        clearCards.Click += (s, e) => Clear();
        m.Items.Add(clearCards);
        m.Items.Add("退出", null, (s, e) => Application.Current.Shutdown());
        tray.ContextMenuStrip = m;
        m.AutoClose = true;
        m.KeyDown += (s, e) =>
        {
            if (e.KeyCode == F.Keys.Escape)
            {
                m.Close();
                e.Handled = true;
            }
        };
        WatchAppearance(m);
        tray.MouseClick += (s, e) =>
        {
            if (e.Button != F.MouseButtons.Left)
                return;
            if (m.Visible)
                m.Close();
            else
                Open();
        };
        Application.Current.Exit += (s, e) =>
        {
            if (player != null)
                player.Dispose();
            tray.Visible = false;
            tray.Dispose();
        };
    }

    int shown;
    Note pressed;
    double pressY;
    double BottomEdge
    {
        get
        {
            return canvasHeight - 12;
        }
    }

    static bool ValidApp(string id)
    {
        return !String.IsNullOrWhiteSpace(id) && id.Length <= 1024 && !id.StartsWith(@"\") && !id.Contains("..") && id.IndexOfAny(new char[] { ':', '/', '"', '\r', '\n', '\0' }) < 0;
    }

    void ActivateNote(Note note)
    {
        if (note == null || !notes.Contains(note) || !live)
            return;
        if (locateOnClick) { QueueCenter(note); return; }
        if (centerOnClick) { QueueCenter(); return; }
        if (!TryOpenNote(note, ExistingWindow.Focus))
        {
            NoTarget();
            return;
        }
        if (notes.Count == 0) Dismiss();
        Draw(0);
    }

    bool TryOpenNote(Note note, Func<string,bool> open)
    {
        if (note == null || !notes.Contains(note) || !ValidApp(note.id)) return false;
        try { if (!open(note.id)) return false; }
        catch (Exception) { return false; }
        RemoveMatching(x => x == note);
        return true;
    }

    void NoTarget()
    {
        if (!IsVisible) return;
        var hint = new ToolTip {
            Content = "未能确认已切换到已有窗口。已保留卡片，可按 Win + N 查看原通知。",
            PlacementTarget = deck,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
            IsHitTestVisible = false, StaysOpen = true
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (s, e) => { timer.Stop(); hint.IsOpen = false; };
        hint.IsOpen = true;
        timer.Start();
    }

    void Release(double x, double y)
    {
        if (!drag.HasValue)
            return;
        double d = x - drag.Value, dy = y - pressY;
        var note = pressed;
        drag = null;
        pressed = null;
        if (deck.IsMouseCaptured)
            deck.ReleaseMouseCapture();
        if (Math.Abs(d) > 32)
            Step(d < 0 ? 1 : -1);
        else if (Math.Abs(d) < 6 && Math.Abs(dy) < 6)
            ActivateNote(note);
        if (!deck.IsMouseOver)
            Expand(false);
    }

    void Expand(bool yes)
    {
        hover = yes;
        Layout();
    }

    double Offset(int i)
    {
        double result = 0;
        // Each card is bottom-aligned. Sum only the cards BELOW it.
        for (int k = 0; k < i; k++)
            result += layers[k].Height + 8;
        return result;
    }

    void Layout()
    {
        bool wasExpanded = expanded;
        expanded = hover || single || menuOpen;
        if (expanded && compositor != null && compositor.Active)
            ResetFlight();
        hide.Stop();
        if (!expanded && IsVisible)
            hide.Start();
        deck.Background = expanded ? Ink("#01000000") : null;
        double top = BottomEdge - Offset(shown);
        deck.Clip = expanded ? new RectangleGeometry(new Rect(0, Math.Max(0, top), 388, canvasHeight)) : null;
        for (int j = 0; j < lips.Length; j++)
        {
            lips[j].Visibility = !expanded && shown > j + 1 ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetTop(lips[j], BottomEdge - layers[0].Height - 6 * (j + 1));
        }
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i].Visibility = i < shown && (expanded || i == 0) ? Visibility.Visible : Visibility.Collapsed;
            if (i >= shown)
                continue;
            // Hidden cards have no visible scale transition; only animate expansion.
            if (i == 0) continue;
            var shift = (TranslateTransform)layers[i].RenderTransform;
            double target = expanded ? -Offset(i) : 0;
            if (!expanded || wasExpanded || testing)
            {
                // Reflow immediately when heights change during scrolling or dismissal.
                shift.BeginAnimation(TranslateTransform.YProperty, null);
                shift.Y = target;
            }
            else Move(shift, TranslateTransform.YProperty, target);
        }
    }

    void Step(int d)
    {
        if (notes.Count < 2)
            return;
        pos = (pos + d + notes.Count) % notes.Count;
        Draw(Math.Sign(d));
    }

    bool single, hover, menuOpen, testing;
    DispatcherTimer altTimer = new DispatcherTimer();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    bool AltDown()
    {
        return (GetAsyncKeyState(hold) & 0x8000) != 0;
    }

    void SetAlt(bool value)
    {
        if (single == value)
            return;
        single = value;
        if (notes.Count > 0)
            Draw(0);
    }

    readonly Dictionary<string, DateTime> mutedUntil = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    bool Muted(Note n)
    {
        DateTime end;
        if (!mutedUntil.TryGetValue(n.id, out end))
            return false;
        if (end > DateTime.UtcNow)
            return true;
        mutedUntil.Remove(n.id);
        return false;
    }

    void Mute(Note n, int minutes)
    {
        mutedUntil[n.id] = DateTime.UtcNow.AddMinutes(minutes);
        RemoveMatching(x => String.Equals(x.id, n.id, StringComparison.OrdinalIgnoreCase));
        if (notes.Count == 0)
        {
            Clear();
            return;
        }

        pos = Math.Min(pos, notes.Count - 1);
        Draw(0);
    }

    void CloseNote(Note note)
    {
        if (!single)
        {
            Clear();
            return;
        }

        int index = notes.IndexOf(note);
        if (index < 0)
            return;
        notes.RemoveAt(index);
        if (notes.Count == 0)
        {
            Clear();
            return;
        }

        if (index < pos)
            pos--;
        if (pos >= notes.Count)
            pos = 0;
        Draw(0);
        Expand(deck.IsMouseOver);
    }

    bool dark, themeReady;
    string fg, muted, accent;
    void Theme()
    {
        bool nextDark = DarkMode();
        if (themeReady && nextDark == dark) return;
        themeReady = true;
        dark = nextDark;
        fg = dark ? "#FFFFFF" : "#191919";
        muted = dark ? "#D2D2D2" : "#5A5A5A";
        accent = dark ? "#66CEFF" : "#0067C0";
        var background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(dark ? "#FD303030" : "#FDF9F9F9"), (Color)ColorConverter.ConvertFromString(dark ? "#FC272727" : "#FCF1F3F7"), 80);
        var stroke = Ink(dark ? "#505050" : "#D3D5DA");
        var shadow = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 8,
            ShadowDepth = 3,
            Direction = 270,
            Opacity = dark ? .32 : .16
        };
        background.Freeze();
        stroke.Freeze();
        shadow.Freeze();
        foreach (var rim in lips) { rim.Background = background; rim.BorderBrush = stroke; }
        foreach (var b in layers)
        {
            b.Background = background;
            b.BorderBrush = stroke;
            b.Effect = shadow;
        }
    }

    static TextBlock Glyph(string glyph, double size, string color, int width)
    {
        var t = Txt(glyph, size, color, width);
        t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        t.TextAlignment = TextAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
        return t;
    }

    void Btn(Canvas p, string glyph, string tip, int x, int y, Action fn)
    {
        var b = new Border
        {
            Width = 29,
            Height = 28,
            CornerRadius = new CornerRadius(5),
            Background = Brushes.Transparent,
            Child = Glyph(glyph, 13, fg, 29),
            ToolTip = tip,
            Cursor = Cursors.Hand
        };
        b.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            fn();
        };
        b.MouseEnter += (s, e) => b.Background = Ink(dark ? "#19FFFFFF" : "#10000000");
        b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
        Put(p, b, x, y);
    }

    void More(Note n)
    {
        var m = new ContextMenu
        {
            FontFamily = FontFamily,
            FontSize = 13,
            MinWidth = 202
        };
        if (live)
        {
            var route = new MenuItem { Header = "尝试直达原消息（实验性）", IsEnabled = !routeBusy };
            route.ToolTip = "仅本次核对来源应用的通知历史。打开链接前会请求确认。";
            route.Click += (s,e) => TryDirect(n);
            m.Items.Add(route);
            var locate = new MenuItem { Header = "定位原通知 / 回复（实验性）" };
            locate.Click += (s,e) => QueueCenter(n);
            m.Items.Add(locate);
            var center = new MenuItem { Header = "打开系统通知中心（Win + N）" };
            center.Click += (s,e) => QueueCenter();
            m.Items.Add(center);
            m.Items.Add(new Separator());
        }
        AddNativeAction(m, n);
        m.Items.Add(new MenuItem { Header = "暂停提醒 · " + n.app, IsEnabled = false });
        foreach (int minutes in new int[]
        {
            5,
            15,
            30,
            60,
            120
        }

        )
        {
            int duration = minutes;
            var opt = new MenuItem
            {
                Header = duration + " 分钟内不通知"
            };
            opt.Click += (s, e) => Mute(n, duration);
            m.Items.Add(opt);
        }

        m.Items.Add(new Separator());
        var custom = new MenuItem
        {
            Header = "自定义分钟数…"
        };
        custom.Click += (s, e) =>
        {
            var box = new TextBox
            {
                Text = "20",
                Margin = new Thickness(16, 12, 16, 6),
                FontSize = 15
            };
            var ok = new Button
            {
                Content = "确定",
                IsDefault = true,
                Margin = new Thickness(16, 5, 16, 12),
                Height = 28
            };
            var panel = new StackPanel();
            panel.Children.Add(box);
            panel.Children.Add(ok);
            var win = new Window
            {
                Title = "暂停提醒（1–1440 分钟）",
                Content = panel,
                SizeToContent = SizeToContent.Height,
                Width = 260,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                ResizeMode = ResizeMode.NoResize
            };
            ok.Click += (o, a) =>
            {
                int v;
                if (int.TryParse(box.Text, out v) && v >= 1 && v <= 1440)
                {
                    win.DialogResult = true;
                    Mute(n, v);
                }
                else
                {
                    box.SelectAll();
                    box.Focus();
                }
            };
            win.Loaded += (o, a) =>
            {
                box.Focus();
                box.SelectAll();
            };
            menuOpen = true;
            Layout();
            if(dark) {
                win.Background=Ink("#282828");
                box.Background=Ink("#383838");
                box.Foreground=Brushes.White;
                box.CaretBrush=Brushes.White;
            }
            win.ShowDialog();
            menuOpen = false;
            Expand(deck.IsMouseOver);
        };
        m.Items.Add(custom);
        m.Opened += (s, e) =>
        {
            menuOpen = true;
            Layout();
        };
        m.Closed += (s, e) =>
        {
            menuOpen = false;
            if (IsVisible)
                Expand(deck.IsMouseOver);
        };
        MenuPalette(m,dark);
        m.IsOpen = true;
    }

    void Draw(int dir)
    {
        UpdateCount();
        Theme();
        shown = 0;
        bool full = false;
        double used = 24;
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if ((full || i >= notes.Count) && layer.Child == null && layer.Visibility == Visibility.Collapsed)
                continue;
            layer.Child = null;
            // Visibility is applied once, after measuring, in Layout().
            layer.Tag = null;
            if (full || i >= notes.Count)
                continue;
            int j = (pos + i) % notes.Count;
            var n = notes[j];
            var p = new Canvas();
            layer.Child = p;
            if (n.logo != null)
            {
                var icon = new Image
                {
                    Source = n.logo.For(dark),
                    Width = 16,
                    Height = 16,
                    Stretch = Stretch.Uniform,
                    SnapsToDevicePixels = true
                };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                Put(p, icon, 15, 14);
            }
            else if (live)
            {
                var letter = String.IsNullOrWhiteSpace(n.app) ? "?" : System.Globalization.StringInfo.GetNextTextElement(n.app.Trim()).ToUpperInvariant();
                var label = Txt(letter, 12, fg, 16);
                label.TextAlignment = TextAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                Put(p, new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Child = label, ToolTip = n.app }, 15, 14);
            }
            else
            {
                string glyph = live ? "\uE7F4" : n.app == "日历" ? "\uE787" : n.app == "文件传输" ? "\uE8B7" : n.app == "邮件" ? "\uE715" : n.app == "天气" ? "\uE753" : "\uE823";
                Put(p, new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Child = Glyph(glyph, 14, accent, 16) }, 15, 14);
            }

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            var name = Txt(n.app, 12, fg, 180);
            name.Width = double.NaN;
            name.MaxWidth = 228;
            row.Children.Add(name);
            name.ToolTip = n.time;
            Put(p, row, 39, 13);
            var title = Txt(n.title, 14, fg, 330);
            title.FontWeight = FontWeights.Normal;
            title.ToolTip = n.title;
            Put(p, title, 15, 49);
            var body = Txt(n.body, 14, muted, 330);
            body.TextWrapping = TextWrapping.Wrap;
            body.LineHeight = 19;
            body.MaxHeight = 38;
            body.ToolTip = n.body;
            Put(p, body, 15, 68);
            body.Measure(new Size(330, 38));
            layer.Height = string.IsNullOrWhiteSpace(n.body) ? 90 : body.DesiredSize.Height > 21 ? 128 : 109;
            if (i > 0 && !Placement.Fits(used, layer.Height, canvasHeight))
            {
                full = true;
                layer.Child = null;
                continue;
            }

            shown++;
            used += layer.Height + 8;
            layer.Tag = n;
            layer.Cursor = live ? Cursors.Hand : Cursors.Arrow;
            Canvas.SetTop(layer, BottomEdge - layer.Height);
            Btn(p, "\uE712", "暂停此应用的提醒", single || i == 0 ? 282 : 322, 8, () => More(n));
            if (single || i == 0)
                Btn(p, "\uE711", single ? "仅关闭这条通知" : "关闭全部卡片", 322, 8, () => CloseNote(n));
            if (i == 0 && dir != 0 && SystemParameters.ClientAreaAnimation)
            {
                // Move the card as a unit, not the text inside its shadow.
                var tr = (TranslateTransform)layer.RenderTransform;
                tr.BeginAnimation(TranslateTransform.XProperty, null);
                tr.X = dir * 24;
                Move(tr, TranslateTransform.XProperty, 0);
                layer.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(170)) { FillBehavior = FillBehavior.Stop });
            }
        }

        Layout();
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface Factory
    {
        [System.Runtime.InteropServices.PreserveSig]
        int GetImage(System.Drawing.Size size, uint flags, out IntPtr bitmap);
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
    static extern int SHCreateItemFromParsingName(string name, IntPtr ctx, ref Guid iid, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out Factory factory);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr handle);
    static BitmapSource ShellLogo(string id)
    {
        if (!ValidApp(id))
            return null;
        Factory factory = null;
        IntPtr h = IntPtr.Zero;
        try
        {
            Guid iid = typeof(Factory).GUID;
            if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + id, IntPtr.Zero, ref iid, out factory) < 0 || factory == null)
                return null;
            if (factory.GetImage(new System.Drawing.Size(48, 48), 4, out h) < 0 || h == IntPtr.Zero)
                return null;
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (h != IntPtr.Zero)
                DeleteObject(h);
            if (factory != null)
                System.Runtime.InteropServices.Marshal.ReleaseComObject(factory);
        }
    }

    readonly Dictionary<string, IconPair> icons = new Dictionary<string, IconPair>(StringComparer.OrdinalIgnoreCase);
    async System.Threading.Tasks.Task Logo(Note note, UserNotification n)
    {
        if (icons.TryGetValue(note.id, out note.logo)) return;
        string root = null;
        if (note.id.Contains("!"))
        {
            try { root = n.AppInfo.Package.InstalledLocation.Path; }
            catch (Exception) { }
        }
        IconPair pair = null;
        try { pair = await System.Threading.Tasks.Task.Run(() => ResolveIcon(root, note.id)); }
        catch (Exception) { }
        if (pair == null)
        {
            try
            {
                var logo = n.AppInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(48, 48));
                using (var stream = await logo.OpenReadAsync())
                using (var input = stream.AsStreamForRead())
                using (var data = new MemoryStream())
                {
                    await input.CopyToAsync(data);
                    data.Position = 0;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = data;
                    bmp.DecodePixelWidth = 48;
                    bmp.EndInit();
                    bmp.Freeze();
                    pair = Prepare(bmp, null);
                }
            }
            catch (Exception)
            {
            }
        }

        if (pair == null) return;
        if (icons.Count >= 96) icons.Clear();
        icons[note.id] = note.logo = pair;
    }

    void Clear()
    {
        Dismiss();
        notes.Clear();
        pos = 0;
        Draw(0);
    }

    void Dismiss()
    {
        hide.Stop();
        Hide();
        ResetFlight();
        hide.Stop();
        single = hover = expanded = false;
        deck.Background = null;
        deck.Clip = null;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool ReadParameter(uint action, uint parameter, out uint result, uint flags);
    TimeSpan BannerDuration()
    {
        if (bannerSeconds > 0) return TimeSpan.FromSeconds(bannerSeconds);
        uint seconds;
        if (ReadParameter(0x2016, 0, out seconds, 0) && seconds >= 1 && seconds <= 86400)
            return TimeSpan.FromSeconds(seconds);
        int value;
        if (int.TryParse(Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility", "MessageDuration", null)), out value) && value >= 1 && value <= 86400)
            return TimeSpan.FromSeconds(value);
        return TimeSpan.FromSeconds(5);
    }

    bool warmed;
    void WarmCards()
    {
        if (warmed || testing || IsVisible || live || notes.Count != 0) return;
        warmed = true;
        // Prepare the hidden HWND and text layout at idle. Never show a test card.
        try { Place(false); }
        catch (System.ComponentModel.Win32Exception) { return; }
        PrepareFlight();
        var sample = new Note("ToastFlow", "通知", "Aa 文字", "");
        try
        {
            notes.Add(sample);
            Draw(0);
            deck.Measure(new Size(deck.Width, deck.Height));
            deck.Arrange(new Rect(0, 0, deck.Width, deck.Height));
        }
        finally
        {
            notes.Remove(sample);
            Draw(0);
        }
    }

    void Open()
    {
        hide.Interval = BannerDuration();
        FontFamily = SystemFonts.MessageFontFamily;
        if (notes.Count == 0)
        {
            UpdateCount();
            return;
        }

        Place(false);
        Draw(0);
        Fly(false);
        Show();
        SettleOnInput();
        RaiseCards();
        Expand(deck.IsMouseOver);
    }

    void Demo()
    {
        if (live)
        {
            MessageBox.Show("请先从托盘菜单停止接收，再查看示例。");
            return;
        }

        Clear();
        notes.Add(new Note("日历", "设计评审", "10 分钟后开始 · 会议室 302", "刚刚"));
        notes.Add(new Note("文件传输", "已接收 3 个文件", "已保存到“下载”文件夹。", "1 分钟前"));
        notes.Add(new Note("专注时钟", "休息一下吧", "本次专注 25 分钟，休息 5 分钟吧。", "3 分钟前"));
        notes.Add(new Note("邮件", "周报已发送", "已发送给项目组。", "4 分钟前"));
        notes.Add(new Note("天气", "出行提醒", "傍晚有雨，记得带伞。", "5 分钟前"));
        notes.RemoveAll(Muted);
        Open();
    }

    void Stop()
    {
        epoch++;
        live = false;
        poll.Stop();
        listen.Text = "开启接管…";
        ResetHistory();
        Clear();
        RefreshMenu();
    }

    async System.Threading.Tasks.Task Connect()
    {
        listen.Enabled = false;
        try
        {
            listener = UserNotificationListener.Current;
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
                throw new Exception("未获得通知读取权限。");
            Clear();
            live = true;
            listen.Text = "停止接管并清空本地卡片";
            await Read();
            if (live)
            {
                poll.Start();
                RefreshMenu();
            }
        }
        catch (Exception ex)
        {
            Stop();
            Error(ex);
        }
        finally
        {
            listen.Enabled = true;
        }
    }

    void Error(Exception e)
    {
        if (testing)
        {
            return;
        }

        MessageBox.Show("未能接入 Windows 通知。请检查 Windows 的通知访问权限。若此设备不允许便携版监听，可在托盘使用示例模式。\n" + e.Message, "ToastFlow");
    }

    async System.Threading.Tasks.Task Read()
    {
        if (busy || !live)
            return;
        busy = true;
        int token = epoch;
        try
        {
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
                throw new Exception("访问已关闭。");
            if (!Dnd())
            {
                PauseLocal();

                return;
            }

            if (paused)
            {
                paused = false;
                RefreshMenu();
            }

            var all = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (token != epoch) return;
            if (!Dnd()) { PauseLocal(); return; }
            RefreshPriority();
            var keys = new HashSet<string>();
            var sources = new Dictionary<Note, UserNotification>();
            long now = historyTime.ElapsedMilliseconds;
            var fresh = SelectBatch(all, seen, keys,
                n => n.Id + ":" + n.CreationTime.UtcDateTime.Ticks,
                n => n.CreationTime, n =>
                {
                    try
                    {
                        var info = n.AppInfo;
                        if (PriorityMatch(profile,info.AppUserModelId)) return null;
                        var b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                        if (b == null) return null;
                        var lines = b.GetTextElements().Select(x => x.Text).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
                        if (lines.Length == 0) return null;
                        var note = new Note(info.DisplayInfo.DisplayName ?? "应用", lines[0],
                            string.Join("  ", lines.Skip(1)), n.CreationTime.ToLocalTime().ToString("HH:mm"));
                        note.originalLines = lines;
                        note.systemId = n.Id;
                        note.createdTicks = n.CreationTime.UtcDateTime.Ticks;
                        if (!String.IsNullOrWhiteSpace(info.AppUserModelId)) note.id = info.AppUserModelId;
                        if (SkipLocal(note)) return null;
                        sources.Add(note, n);
                        return note;
                    }
                    catch (System.Runtime.InteropServices.COMException) { return null; }
                }, key => RecentlyMissing(key, now));
            foreach (var note in fresh)
            {
                await Logo(note, sources[note]);
                if (token != epoch) return;
            }
            if (!Dnd())
            {
                PauseLocal();
                return;
            }
            CommitSnapshot(keys, historyTime.ElapsedMilliseconds);
            fresh.RemoveAll(SkipLocal);
            if (fresh.Count == 0)
                return;
            PresentBatch(fresh, Chime);
        }
        catch (Exception ex)
        {
            if (token == epoch)
            {
                Stop();
                Error(ex);
            }
        }
        finally
        {
            busy = false;
        }
    }

    bool CheckMixedCards()
    {
        canvasHeight = 820;
        notes.Add(new Note("A", "Two lines", "First line\nSecond line", ""));
        notes.Add(new Note("B", "One line", "Short", ""));
        notes.Add(new Note("C", "No body", "", ""));
        Expand(true);
        for (int turn = 0; turn < 3; turn++)
        {
            Draw(0);
            if (shown != 3 || layers.Take(3).Select(x => x.Height).Distinct().Count() != 3) return false;
            double lowerTop = BottomEdge + 8;
            for (int i = 0; i < shown; i++)
            {
                var shift = (TranslateTransform)layers[i].RenderTransform;
                double y = Canvas.GetTop(layers[i]) + shift.Y;
                if (Math.Abs(lowerTop - (y + layers[i].Height) - 8) > .01) return false;
                lowerTop = y;
            }
            Step(1);
        }
        var first = notes[0];
        var second = notes[1];
        RouteNative(first);
        if (notes.Count != 2 || !SkipLocal(first) || SkipLocal(second)) return false;
        nativeOnly.Clear();
        if (SkipLocal(first)) return false;
        Clear();
        return true;
    }

    [STAThread]
    static int Main(string[] args)
    {
        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };
        var w = new ToastFlow(args.Contains("--test"));
        if (args.Contains("--test"))
        {
            w.testing = true;
            if (!w.CheckMixedCards()) return 13;
            w.Demo();
            w.Expand(true);
            if (w.canvasHeight >= 601 && w.shown != 5)
                return 12;
            w.SetAlt(true);
            w.SetAlt(false);
            w.Expand(true);
            w.Step(-1);
            if (w.pos != 4 || !w.expanded)
                return 1;
            w.Step(1);
            if (w.pos != 0)
                return 2;
            foreach (int count in new int[]
            {
                3,
                1,
                8
            }

            )
            {
                w.Demo();
                while (w.notes.Count < count)
                    w.notes.Add(w.notes[0]);
                w.notes.RemoveRange(count, w.notes.Count - count);
                w.Draw(0);
                w.Expand(count != 1);
                var close = ((Canvas)w.layers[0].Child).Children.OfType<Border>().Single(b => Equals(b.ToolTip, "关闭全部卡片"));
                close.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                if (w.IsVisible || w.notes.Count != 0)
                    return 4;
            }

            w.Demo();
            w.canvasHeight = 650;
            w.notes.RemoveRange(3, 2);
            w.SetAlt(true);
            w.Step(-1);
            foreach (int idx in new int[]
            {
                1,
                0,
                0
            }

            )
            {
                int before = w.notes.Count;
                var target = w.notes[(w.pos + idx) % before];
                w.Expand(true);
                var btn = ((Canvas)w.layers[idx].Child).Children.OfType<Border>().Single(b => Equals(b.ToolTip, "仅关闭这条通知"));
                btn.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                if (w.notes.Contains(target) || w.notes.Count != before - 1 || w.IsVisible != (before > 1))
                    return 5;
            }

            w.Demo();
            w.Expand(true);
            w.layers[1].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Middle) { RoutedEvent = Mouse.PreviewMouseDownEvent });
            if (w.IsVisible || w.notes.Count != 0)
                return 3;
            w.Demo();
            var one = w.notes[0];
            var two = w.notes[1];
            w.Mute(one, 15);
            if (!w.Muted(one) || w.Muted(two) || w.notes.Count != 4)
                return 6;
            w.mutedUntil[one.id] = DateTime.UtcNow.AddSeconds(-1);
            if (w.Muted(one))
                return 7;
            w.SetAlt(true);
            w.SetAlt(false);
            if (w.single)
                return 8;
            w.Clear();
            w.live = true;
            w.Open();
            if (w.tray.ContextMenuStrip.Visible || w.showCards.Enabled || w.clearCards.Enabled || !w.status.Text.Contains("等待新通知"))
                return 9;
            w.live = false;
            w.Demo();
            if (!w.showCards.Enabled || !w.clearCards.Enabled)
                return 10;
            w.clearCards.PerformClick();
            w.showCards.PerformClick();
            if (w.tray.ContextMenuStrip.Visible || w.IsVisible || w.notes.Count != 0)
                return 11;
            app.Shutdown();
            return 0;
        }

        bool first;
        using (var mutex = new System.Threading.Mutex(true, @"Local\ToastFlow18", out first))
        {
            if (!first)
            {
                MessageBox.Show("ToastFlow 已在托盘运行，请先退出旧版。");
                return 0;
            }

            w.tray.Visible = true;
            if (args.Contains("--demo"))
                w.Demo();
            else
                app.Startup += (s, e) =>
                {
                    w.ShowGuide(args.Contains("--guide"));
                    w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(w.WarmCards));
                };
            return app.Run();
        }
    }
}